using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GeradorDiplomas.Models;

namespace GeradorDiplomas.Services;

public class ImportOrganizationSummary
{
    public int ArquivosAnalisados { get; set; }
    public int NovosRegistrosBanco { get; set; }
    public int JaExistentesBanco { get; set; }
    public int PastasRemessaCriadas { get; set; }
    public int PastasDiligenciaCriadas { get; set; }
    public int ArquivosOrganizados { get; set; }
    public List<string> PastasGeradas { get; set; } = [];
    public List<string> Avisos { get; set; } = [];
}

public class DiplomaFolderOrganizerService
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static readonly Regex RxProtocolZip = new(@"^(\d+(?:\.\d+)?-\d{4})$", RegexOptions.Compiled);
    private static readonly Regex RxDiligenciaZip = new(@"^Dilig[eê]ncia\s*[-_]?\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RxRemessaDir = new(@"^Remessa\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RxDiligenciaDir = new(@"^Dilig[eê]ncia\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly HistoryDatabaseService _db;

    public DiplomaFolderOrganizerService(HistoryDatabaseService db)
    {
        _db = db;
    }

    public ImportOrganizationSummary ImportAndOrganize(string rootFolder, bool organizeFolders, IProgress<string>? progress = null)
    {
        var summary = new ImportOrganizationSummary();
        if (!Directory.Exists(rootFolder))
        {
            summary.Avisos.Add($"Pasta não encontrada: {rootFolder}");
            return summary;
        }

        var zipFiles = Directory.GetFiles(rootFolder, "*.zip", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName)
            .ToList();

        var createdRemessas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var createdDiligencias = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var zipPath in zipFiles)
        {
            string zipNameNoExt = Path.GetFileNameWithoutExtension(zipPath);
            if (zipNameNoExt.StartsWith("Oficios", StringComparison.OrdinalIgnoreCase))
                continue;

            var (tipo, label, shouldOrganize, folderName) = ClassifyZipSource(zipNameNoExt);
            progress?.Report($"Analisando {Path.GetFileName(zipPath)} ({label})...");

            try
            {
                using var archive = ZipFile.OpenRead(zipPath);
                var versoEntriesByNormCourse = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in archive.Entries)
                {
                    if (entry.Name.Equals("VERSO.docx", StringComparison.OrdinalIgnoreCase))
                    {
                        string? dir = Path.GetDirectoryName(entry.FullName);
                        string normCourse = NormalizeFolderHintToCourseFolder(dir ?? "");
                        if (!string.IsNullOrWhiteSpace(normCourse))
                            versoEntriesByNormCourse[normCourse] = entry;
                    }
                }

                var organizedCoursesInThisZip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in archive.Entries)
                {
                    if (!entry.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) continue;
                    if (entry.Name.StartsWith("~$", StringComparison.Ordinal)) continue;
                    if (entry.Name.Equals("VERSO.docx", StringComparison.OrdinalIgnoreCase)) continue;
                    if (entry.Name.Equals("modelo.docx", StringComparison.OrdinalIgnoreCase)) continue;

                    summary.ArquivosAnalisados++;
                    byte[] docxBytes;
                    using (var es = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        es.CopyTo(ms);
                        docxBytes = ms.ToArray();
                    }

                    string folderHint = Path.GetDirectoryName(entry.FullName) ?? "";
                    string fallbackName = Path.GetFileNameWithoutExtension(entry.Name);

                    var parsed = ParseDiplomaDocx(docxBytes, folderHint, fallbackName);
                    if (parsed == null) continue;

                    parsed.TipoRegistro = tipo;
                    parsed.RemessaProtocolo = label;
                    parsed.DataRegistro = entry.LastWriteTime.DateTime.Year > 2000
                        ? entry.LastWriteTime.DateTime
                        : File.GetLastWriteTime(zipPath);

                    string origem = $"{Path.GetFileName(zipPath)}!{entry.FullName}";

                    if (organizeFolders && shouldOrganize && !string.IsNullOrWhiteSpace(folderName))
                    {
                        string courseFolder = BuildCourseFolderName(parsed.Curso, parsed.Grau, folderHint);
                        string targetCourseDir = Path.Combine(rootFolder, folderName, courseFolder);
                        Directory.CreateDirectory(targetCourseDir);

                        string cleanFileName = BrazilianTextRules.SanitizeFileName(parsed.Nome) + ".docx";
                        string targetFile = Path.Combine(targetCourseDir, cleanFileName);
                        File.WriteAllBytes(targetFile, docxBytes);
                        origem = targetFile;
                        summary.ArquivosOrganizados++;
                        organizedCoursesInThisZip.Add(courseFolder);

                        if (tipo == "Diligência") createdDiligencias.Add(folderName);
                        else createdRemessas.Add(folderName);
                    }

                    parsed.OrigemArquivo = origem;

                    if (_db.UpsertImportedEntry(parsed))
                        summary.NovosRegistrosBanco++;
                    else
                        summary.JaExistentesBanco++;
                }

                if (organizeFolders && shouldOrganize && !string.IsNullOrWhiteSpace(folderName))
                {
                    foreach (var cf in organizedCoursesInThisZip)
                    {
                        if (versoEntriesByNormCourse.TryGetValue(cf, out var versoEntry))
                        {
                            string targetVerso = Path.Combine(rootFolder, folderName, cf, "VERSO.docx");
                            if (!File.Exists(targetVerso))
                            {
                                using var vs = versoEntry.Open();
                                using var fs = File.Create(targetVerso);
                                vs.CopyTo(fs);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                summary.Avisos.Add($"Erro em {Path.GetFileName(zipPath)}: {ex.Message}");
            }
        }

        foreach (var dirPath in Directory.GetDirectories(rootFolder))
        {
            string dirName = Path.GetFileName(dirPath);
            if (dirName.Equals("Versos", StringComparison.OrdinalIgnoreCase) ||
                dirName.Equals("Arquivo das planilhas", StringComparison.OrdinalIgnoreCase) ||
                dirName.Equals("PDFs", StringComparison.OrdinalIgnoreCase))
                continue;

            string tipo = "Histórico";
            string label = dirName;

            var mRem = RxRemessaDir.Match(dirName);
            var mDil = RxDiligenciaDir.Match(dirName);
            if (mRem.Success) { tipo = "Remessa"; label = $"Remessa {mRem.Groups[1].Value.Trim()}"; }
            else if (mDil.Success) { tipo = "Diligência"; label = $"Diligência {mDil.Groups[1].Value.Trim()}"; }

            progress?.Report($"Analisando pasta {dirName}...");
            foreach (var docxPath in Directory.GetFiles(dirPath, "*.docx", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(docxPath);
                if (fileName.StartsWith("~$", StringComparison.Ordinal)) continue;
                if (fileName.Equals("VERSO.docx", StringComparison.OrdinalIgnoreCase)) continue;
                if (fileName.Equals("modelo.docx", StringComparison.OrdinalIgnoreCase)) continue;

                summary.ArquivosAnalisados++;
                try
                {
                    var bytes = File.ReadAllBytes(docxPath);
                    string relDir = Path.GetDirectoryName(Path.GetRelativePath(dirPath, docxPath)) ?? "";
                    var parsed = ParseDiplomaDocx(bytes, relDir, Path.GetFileNameWithoutExtension(docxPath));
                    if (parsed == null) continue;

                    parsed.TipoRegistro = tipo;
                    parsed.RemessaProtocolo = label;
                    parsed.OrigemArquivo = docxPath;
                    parsed.DataRegistro = File.GetLastWriteTime(docxPath);

                    if (_db.UpsertImportedEntry(parsed)) summary.NovosRegistrosBanco++;
                    else summary.JaExistentesBanco++;
                }
                catch (Exception ex)
                {
                    summary.Avisos.Add($"Erro em {fileName}: {ex.Message}");
                }
            }
        }

        foreach (var docxPath in Directory.GetFiles(rootFolder, "*.docx", SearchOption.TopDirectoryOnly))
        {
            string fileName = Path.GetFileName(docxPath);
            if (fileName.StartsWith("~$", StringComparison.Ordinal)) continue;
            if (fileName.Equals("modelo.docx", StringComparison.OrdinalIgnoreCase)) continue;

            summary.ArquivosAnalisados++;
            try
            {
                var bytes = File.ReadAllBytes(docxPath);
                var parsed = ParseDiplomaDocx(bytes, "", Path.GetFileNameWithoutExtension(docxPath));
                if (parsed == null) continue;

                parsed.TipoRegistro = "Avulso";
                parsed.RemessaProtocolo = "Avulso (Raiz)";
                parsed.OrigemArquivo = docxPath;
                parsed.DataRegistro = File.GetLastWriteTime(docxPath);

                if (_db.UpsertImportedEntry(parsed)) summary.NovosRegistrosBanco++;
                else summary.JaExistentesBanco++;
            }
            catch (Exception ex)
            {
                summary.Avisos.Add($"Erro em {fileName}: {ex.Message}");
            }
        }

        summary.PastasRemessaCriadas = createdRemessas.Count;
        summary.PastasDiligenciaCriadas = createdDiligencias.Count;
        summary.PastasGeradas = createdRemessas.OrderBy(x => x).Concat(createdDiligencias.OrderBy(x => x)).ToList();
        return summary;
    }

    private static (string Tipo, string Label, bool ShouldOrganize, string FolderName) ClassifyZipSource(string zipNameNoExt)
    {
        var trimmed = zipNameNoExt.Trim();

        var mDil = RxDiligenciaZip.Match(trimmed);
        if (mDil.Success)
        {
            string proto = mDil.Groups[1].Value.Trim();
            return ("Diligência", $"Diligência {proto}", true, $"Diligencia {proto}");
        }

        var mProt = RxProtocolZip.Match(trimmed);
        if (mProt.Success)
        {
            string proto = mProt.Groups[1].Value.Trim();
            return ("Remessa", $"Remessa {proto}", true, $"Remessa {proto}");
        }

        if (trimmed.StartsWith("Diplomas Gerados", StringComparison.OrdinalIgnoreCase))
            return ("Histórico", "Diplomas Gerados", false, "");

        return ("Histórico", trimmed, false, "");
    }

    public static HistoryEntry? ParseDiplomaDocx(byte[] docxBytes, string folderHint, string fallbackName)
    {
        using var ms = new MemoryStream(docxBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var docEntry = zip.GetEntry("word/document.xml");
        if (docEntry == null) return null;

        XDocument xdoc;
        using (var s = docEntry.Open())
            xdoc = XDocument.Load(s);

        var paras = new List<string>();
        foreach (var p in xdoc.Descendants(W + "p"))
        {
            var t = string.Concat(p.Descendants(W + "t").Select(x => x.Value));
            t = Regex.Replace(t, @"\s+", " ").Trim();
            if (!string.IsNullOrWhiteSpace(t))
                paras.Add(t);
        }

        string fullText = string.Join("\n", paras);
        if (!fullText.Contains("confere o título de", StringComparison.OrdinalIgnoreCase) &&
            !fullText.Contains("outorga-lhe o presente diploma", StringComparison.OrdinalIgnoreCase))
            return null;

        string curso = "", conclusao = "", colacao = "", pTitulo = "", nome = "", pronome = "o";
        string estado = "", nascimento = "", portador = "portador", rg = "", expedicao = "";
        bool segundaVia = Regex.IsMatch(fullText, @"2[ªa]\s*VIA", RegexOptions.IgnoreCase);

        var mLinhaCurso = Regex.Match(fullText,
            @"Curso de Graduação em\s*\n?\s*(.+?)\s+em\s+(.*?)\s+e a colação de grau em\s*(.*?),",
            RegexOptions.IgnoreCase);
        if (mLinhaCurso.Success)
        {
            curso = mLinhaCurso.Groups[1].Value.Trim();
            conclusao = mLinhaCurso.Groups[2].Value.Trim();
            colacao = mLinhaCurso.Groups[3].Value.Trim();
        }

        int idxConfere = paras.FindIndex(p => p.Contains("confere o título de", StringComparison.OrdinalIgnoreCase));
        if (idxConfere >= 0)
        {
            if (idxConfere + 1 < paras.Count)
            {
                var mTit = Regex.Match(paras[idxConfere + 1], @"^(.+?)\s+em\s+(.+)$", RegexOptions.IgnoreCase);
                if (mTit.Success)
                {
                    pTitulo = mTit.Groups[1].Value.Trim();
                    string cursoLinhaTitulo = mTit.Groups[2].Value.Trim();
                    if (string.IsNullOrWhiteSpace(curso) || curso.Equals("Pendente", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(cursoLinhaTitulo) && !cursoLinhaTitulo.Equals("Pendente", StringComparison.OrdinalIgnoreCase))
                            curso = cursoLinhaTitulo;
                    }
                }
            }
            for (int k = idxConfere + 1; k < Math.Min(paras.Count - 1, idxConfere + 5); k++)
            {
                if (paras[k].Equals("a", StringComparison.OrdinalIgnoreCase))
                {
                    nome = paras[k + 1].Trim();
                    break;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(nome)) nome = fallbackName;

        var mQual = Regex.Match(fullText,
            @"brasileir([oa]),\s*natural\s+do\s+estado\s+(.+?)\s+e\s+nascid[oa]\s+no\s+dia\s+(.*?),\s*(portadora?)\s+da",
            RegexOptions.IgnoreCase);
        if (mQual.Success)
        {
            pronome = mQual.Groups[1].Value.Trim().ToLowerInvariant();
            estado = mQual.Groups[2].Value.Trim();
            nascimento = mQual.Groups[3].Value.Trim();
            portador = mQual.Groups[4].Value.Trim().ToLowerInvariant();
        }

        var mRg = Regex.Match(fullText, @"carteira de identidade n[º°]\s*(.*?),\s*e\s+outorga-lhe", RegexOptions.IgnoreCase);
        if (mRg.Success) rg = mRg.Groups[1].Value.Trim();

        // Extração genérica de "Cidade, dd de mês de aaaa" (sem depender do nome da cidade!)
        var mExp = Regex.Match(fullText, @"\n[^,\n]{2,50},\s*(\d{1,2}\s+de\s+[a-zçáéíóúãõ]+\s+de\s+\d{4})", RegexOptions.IgnoreCase);
        if (mExp.Success) expedicao = mExp.Groups[1].Value.Trim();

        curso = BrazilianTextRules.CleanCourseNameForDiploma(curso);
        if (string.IsNullOrWhiteSpace(curso) || curso.Equals("Pendente", StringComparison.OrdinalIgnoreCase))
        {
            var guessed = GuessCourseFromFolderHint(folderHint);
            if (!string.IsNullOrWhiteSpace(guessed) && guessed != "Outros") curso = guessed;
            else if (string.IsNullOrWhiteSpace(curso)) curso = "Pendente";
        }

        string grau = DeriveGrauFromPTituloAndHint(pTitulo, folderHint);
        if (string.IsNullOrWhiteSpace(pTitulo))
            pTitulo = BrazilianTextRules.DerivePTitulo(grau, pronome);

        return new HistoryEntry
        {
            Nome = nome.Trim(),
            NomeNormalizado = HistoryEntry.NormalizeForSearch(nome),
            Curso = curso,
            Grau = grau,
            PTitulo = pTitulo,
            Pronome = pronome,
            Portador = portador,
            RG = rg,
            NaturalidadeUF = GuessUfFromEstadoExtenso(estado),
            EstadoExtenso = estado,
            NascimentoExtenso = nascimento,
            ConclusaoExtenso = conclusao,
            ColacaoExtenso = colacao,
            ExpedicaoExtenso = expedicao,
            SegundaVia = segundaVia
        };
    }

    private static string DeriveGrauFromPTituloAndHint(string pTitulo, string folderHint)
    {
        var hint = folderHint ?? "";
        if (hint.Contains("2ªLIC", StringComparison.OrdinalIgnoreCase) || hint.Contains("2aLIC", StringComparison.OrdinalIgnoreCase))
            return "Segunda Licenciatura";

        var pt = pTitulo.Trim().ToLowerInvariant();
        if (pt.StartsWith("licenciad")) return "Licenciatura";
        if (pt.StartsWith("tecn")) return "Tecnólogo";
        if (pt.StartsWith("bachar")) return "Bacharelado";
        if (hint.Contains("lic", StringComparison.OrdinalIgnoreCase)) return "Licenciatura";
        return "Bacharelado";
    }

    private static string GuessCourseFromFolderHint(string hint)
    {
        var h = (hint ?? "").ToLowerInvariant();
        if (h.Contains("direito")) return "Direito";
        if (h.Contains("fisica") || h.Contains("física") || h.Contains("f¡sica")) return "Educação Física";
        if (h.Contains("farm")) return "Farmácia";
        if (h.Contains("fisio")) return "Fisioterapia";
        if (h.Contains("pedag")) return "Pedagogia";
        if (h.Contains("psico")) return "Psicologia";
        if (h.Contains("admin")) return "Administração";
        return "Outros";
    }

    private static string NormalizeFolderHintToCourseFolder(string hint)
    {
        string c = GuessCourseFromFolderHint(hint);
        if (c == "Educação Física")
        {
            if (hint.Contains("2ªLIC", StringComparison.OrdinalIgnoreCase) || hint.Contains("2aLIC", StringComparison.OrdinalIgnoreCase))
                return "Educação Física - 2ª Licenciatura";
            if (hint.Contains("lic", StringComparison.OrdinalIgnoreCase))
                return "Educação Física - Licenciatura";
            return "Educação Física - Bacharelado";
        }
        return c;
    }

    private static string BuildCourseFolderName(string curso, string grau, string folderHint)
    {
        string cleanCourse = BrazilianTextRules.SanitizeFileName(string.IsNullOrWhiteSpace(curso) ? GuessCourseFromFolderHint(folderHint) : curso);
        if (cleanCourse.Equals("Educação Física", StringComparison.OrdinalIgnoreCase))
        {
            if (grau.Contains("Segunda", StringComparison.OrdinalIgnoreCase)) return "Educação Física - 2ª Licenciatura";
            if (grau.Contains("Licenc", StringComparison.OrdinalIgnoreCase)) return "Educação Física - Licenciatura";
            return "Educação Física - Bacharelado";
        }
        return cleanCourse;
    }

    private static string GuessUfFromEstadoExtenso(string estadoExtenso)
    {
        if (string.IsNullOrWhiteSpace(estadoExtenso)) return "";
        var norm = HistoryEntry.NormalizeForSearch(estadoExtenso);
        foreach (var kv in BrazilianTextRules.EstadosBrasil)
        {
            if (norm.EndsWith(HistoryEntry.NormalizeForSearch(kv.Value.Nome), StringComparison.OrdinalIgnoreCase))
                return kv.Key;
        }
        return "";
    }
}
