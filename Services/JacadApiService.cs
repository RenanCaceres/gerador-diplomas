using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GeradorDiplomas.Models;

namespace GeradorDiplomas.Services;

public class JacadCursoBaseDto
{
    public int IdCursoBase { get; set; }
    public string? NomeImpressao { get; set; }
    public string? NomeReduzido { get; set; }
    public string? GrauAcademico { get; set; }
    public string? GrauAcademicoMasculino { get; set; }
    public string? GrauAcademicoFeminino { get; set; }
    public string? Status { get; set; }

    public string DisplayLabel => string.IsNullOrWhiteSpace(GrauAcademico)
        ? $"{NomeImpressao} (#{IdCursoBase})"
        : $"{NomeImpressao} [{BrazilianTextRules.NormalizeGrau(GrauAcademico)}]";
}

public class JacadCursoIngressoDto
{
    public int? IdAluno { get; set; }
    public int? IdPerfil { get; set; }
    public string? Nome { get; set; }
    public string? Ra { get; set; }
    public string? Cpf { get; set; }
    public string? StatusCurso { get; set; }
    public string? Turno { get; set; }
    public string? Curso { get; set; }
    public string? Matriz { get; set; }
    public int? IdCurso { get; set; }
    public int? IdMatriz { get; set; }
    public string? DataConclusao { get; set; }
    public string? DataColacao { get; set; }
    public string? DataExpedicaoDiploma { get; set; }
    public string? NomeDiploma { get; set; }
    public string? PeriodoIngresso { get; set; }

    [JsonIgnore] public string ChaveUnica => $"{IdAluno ?? 0}_{IdCurso ?? 0}_{Ra}";
    [JsonIgnore] public string NomeFormatado => BrazilianTextRules.ToTitleCasePtBr(Nome);
    [JsonIgnore] public string ConclusaoCurta => FormatShortDate(DataConclusao);
    [JsonIgnore] public string ColacaoCurta => FormatShortDate(DataColacao);
    [JsonIgnore] public string ExpedicaoCurta => FormatShortDate(DataExpedicaoDiploma);
    [JsonIgnore] public bool JaNoLote { get; set; }
    [JsonIgnore] public bool JaEmitidoHistorico { get; set; }
    [JsonIgnore] public bool Selecionado { get; set; }

    private static string FormatShortDate(string? iso)
    {
        var dt = BrazilianTextRules.ParseJacadDate(iso);
        return dt.HasValue ? dt.Value.ToString("dd/MM/yyyy") : "—";
    }
}

public class JacadPerfilDto
{
    public int IdPerfil { get; set; }
    public string? Nome { get; set; }
    public string? NomeImpressao { get; set; }
    public string? Cpf { get; set; }
    public string? Rg { get; set; }
    public string? RgOrgaoExpedidor { get; set; }
    public string? RgUf { get; set; }
    public string? UfRg { get; set; }
    public string? RgEstadoExpedidor { get; set; }
    public int? IdEstadoRg { get; set; }
    public string? DataNascimento { get; set; }
    public string? Sexo { get; set; }
    public string? Nacionalidade { get; set; }
    public int? IdCidadeNatural { get; set; }
    public int? IdCidadeEndereco { get; set; }
}

public class JacadEstadoDto
{
    public int IdEstado { get; set; }
    public string? Descricao { get; set; }
    public string? Sigla { get; set; }
    public string? Tratamento { get; set; }
}

public class JacadCidadeDto
{
    public int IdCidade { get; set; }
    public string? Descricao { get; set; }
    public int? IdEstado { get; set; }
    public string? Uf { get; set; }
    [JsonPropertyName("_estado")]
    public string? EstadoNome { get; set; }
}

public class LocalidadesCache
{
    public DateTime UpdatedAtUtc { get; set; }
    public List<JacadEstadoDto> Estados { get; set; } = [];
    public List<JacadCidadeDto> Cidades { get; set; } = [];
}

public class JacadApiService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly SettingsService _settingsService;
    private List<JacadCursoBaseDto> _cursosCache = [];
    private Dictionary<int, JacadEstadoDto> _estadosById = [];
    private Dictionary<int, JacadCidadeDto> _cidadesById = [];

    public int TotalCidadesEmCache => _cidadesById.Count;
    public int TotalEstadosEmCache => _estadosById.Count;
    public DateTime? CacheUpdatedAtUtc { get; private set; }

    public JacadApiService(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        LoadLocalitiesCacheFromDisk();
    }

    private void LoadLocalitiesCacheFromDisk()
    {
        try
        {
            if (!File.Exists(_settingsService.CitiesCachePath)) return;
            var json = File.ReadAllText(_settingsService.CitiesCachePath, Encoding.UTF8);
            var cache = JsonSerializer.Deserialize<LocalidadesCache>(json, JsonOpts);
            if (cache == null) return;
            _estadosById = cache.Estados.GroupBy(e => e.IdEstado).ToDictionary(g => g.Key, g => g.First());
            _cidadesById = cache.Cidades.GroupBy(c => c.IdCidade).ToDictionary(g => g.Key, g => g.First());
            CacheUpdatedAtUtc = cache.UpdatedAtUtc;
        }
        catch { }
    }

    private async Task<string> PostQueryAsync(AppSettings settings, string endpointPath, Dictionary<string, string?> queryParams, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.JacadBaseUrl))
            throw new InvalidOperationException("URL base do JACAD não configurada (.env ou aba Configurações).");
        if (string.IsNullOrWhiteSpace(settings.PlainToken))
            throw new InvalidOperationException("Token de acesso da API JACAD não configurado (.env ou aba Configurações).");

        var baseUrl = settings.JacadBaseUrl.Trim().TrimEnd('/');
        var sb = new StringBuilder();
        sb.Append(baseUrl).Append(endpointPath);
        sb.Append("?token=").Append(Uri.EscapeDataString(settings.PlainToken.Trim()));
        sb.Append("&format=JSON");

        foreach (var kv in queryParams)
        {
            if (!string.IsNullOrWhiteSpace(kv.Value))
                sb.Append('&').Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, sb.ToString());
        using var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode || body.TrimStart().StartsWith("{\"string\":", StringComparison.OrdinalIgnoreCase))
        {
            string? jacadMsg = null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("string", out var strProp))
                    jacadMsg = strProp.GetString();
            }
            catch { }

            throw new InvalidOperationException(
                !string.IsNullOrWhiteSpace(jacadMsg)
                    ? $"JACAD: {jacadMsg}"
                    : $"Erro HTTP {(int)resp.StatusCode} ao consultar {endpointPath}.");
        }

        return body;
    }

    public async Task<(bool Ok, string Message)> TestConnectionAsync(AppSettings settings, CancellationToken ct = default)
    {
        try
        {
            var cursos = await GetCursosBaseAsync(settings, forceRefresh: true, ct);
            return (true, $"Conexão estabelecida! {cursos.Count} cursos encontrados no JACAD.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<List<JacadCursoBaseDto>> GetCursosBaseAsync(AppSettings settings, bool forceRefresh = false, CancellationToken ct = default)
    {
        if (!forceRefresh && _cursosCache.Count > 0) return _cursosCache;

        var all = new List<JacadCursoBaseDto>();
        int offset = 0;
        while (true)
        {
            var json = await PostQueryAsync(settings, "/api/v3/academico/cursos-base", new() { ["offset"] = offset.ToString() }, ct);
            var page = JsonSerializer.Deserialize<List<JacadCursoBaseDto>>(json, JsonOpts) ?? [];
            all.AddRange(page);
            if (page.Count < 300) break;
            offset += page.Count;
            await Task.Delay(120, ct);
        }

        _cursosCache = all.OrderBy(c => c.NomeImpressao).ToList();
        return _cursosCache;
    }

    public async Task SyncLocalitiesCacheAsync(AppSettings settings, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        progress?.Report("Baixando estados do JACAD...");
        var estadosJson = await PostQueryAsync(settings, "/api/v3/academico/estados/", new() { ["offset"] = "0" }, ct);
        var estados = JsonSerializer.Deserialize<List<JacadEstadoDto>>(estadosJson, JsonOpts) ?? [];

        var cidades = new List<JacadCidadeDto>();
        int offset = 0, pageNum = 0;
        while (true)
        {
            pageNum++;
            progress?.Report($"Sincronizando cidades (página {pageNum}, {cidades.Count} carregadas)...");
            var cidJson = await PostQueryAsync(settings, "/api/v3/academico/cidades/", new() { ["offset"] = offset.ToString() }, ct);
            var page = JsonSerializer.Deserialize<List<JacadCidadeDto>>(cidJson, JsonOpts) ?? [];
            if (page.Count == 0) break;
            cidades.AddRange(page);
            if (page.Count < 300) break;
            offset += page.Count;
            await Task.Delay(130, ct);
        }

        var cache = new LocalidadesCache { UpdatedAtUtc = DateTime.UtcNow, Estados = estados, Cidades = cidades };
        await File.WriteAllTextAsync(_settingsService.CitiesCachePath, JsonSerializer.Serialize(cache), Encoding.UTF8, ct);

        _estadosById = estados.GroupBy(e => e.IdEstado).ToDictionary(g => g.Key, g => g.First());
        _cidadesById = cidades.GroupBy(c => c.IdCidade).ToDictionary(g => g.Key, g => g.First());
        CacheUpdatedAtUtc = cache.UpdatedAtUtc;
        progress?.Report($"Cache sincronizado: {estados.Count} estados e {cidades.Count} cidades.");
    }

    public async Task<List<JacadCursoIngressoDto>> SearchStudentsAsync(
        AppSettings settings, string? searchText, int? idCurso = null, string? status = null, int maxResults = 300, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?> { ["offset"] = "0" };
        if (!string.IsNullOrWhiteSpace(searchText)) query["like"] = searchText.Trim();
        if (idCurso.HasValue && idCurso.Value > 0) query["idCurso"] = idCurso.Value.ToString();
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("TODOS", StringComparison.OrdinalIgnoreCase)) query["status"] = status;

        var results = new List<JacadCursoIngressoDto>();
        int offset = 0;
        while (results.Count < maxResults)
        {
            query["offset"] = offset.ToString();
            var json = await PostQueryAsync(settings, "/api/v3/academico/alunos/cursos-ingresso", query, ct);
            var page = JsonSerializer.Deserialize<List<JacadCursoIngressoDto>>(json, JsonOpts) ?? [];
            if (page.Count == 0) break;
            results.AddRange(page);
            if (page.Count < 300) break;
            offset += page.Count;
            await Task.Delay(130, ct);
        }

        return results.Take(maxResults).OrderBy(r => r.Nome).ToList();
    }

    public async Task<JacadPerfilDto?> GetPerfilAsync(AppSettings settings, int idPerfil, CancellationToken ct = default)
    {
        var json = await PostQueryAsync(settings, "/api/v3/academico/perfil", new() { ["idPerfil"] = idPerfil.ToString() }, ct);
        return JsonSerializer.Deserialize<JacadPerfilDto>(json, JsonOpts);
    }

    public async Task<DiplomaRecord> BuildDiplomaRecordAsync(
        AppSettings settings, JacadCursoIngressoDto ingresso, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (_cursosCache.Count == 0)
        {
            try { await GetCursosBaseAsync(settings, false, ct); } catch { }
        }
        if (_cidadesById.Count == 0)
            await SyncLocalitiesCacheAsync(settings, progress, ct);

        JacadPerfilDto? perfil = ingresso.IdPerfil is > 0 ? await GetPerfilAsync(settings, ingresso.IdPerfil.Value, ct) : null;
        var cursoBase = ingresso.IdCurso.HasValue ? _cursosCache.FirstOrDefault(c => c.IdCursoBase == ingresso.IdCurso.Value) : null;

        var rawGrau = cursoBase?.GrauAcademico;
        var mapping = _settingsService.FindCourseMapping(settings, ingresso.IdCurso, ingresso.Curso, rawGrau);

        var nomeCursoDiploma = !string.IsNullOrWhiteSpace(mapping?.NomeDiploma)
            ? mapping!.NomeDiploma
            : BrazilianTextRules.CleanCourseNameForDiploma(cursoBase?.NomeImpressao ?? ingresso.Curso);

        var grau = !string.IsNullOrWhiteSpace(rawGrau)
            ? BrazilianTextRules.NormalizeGrau(rawGrau)
            : (mapping?.GrauPadrao ?? "Bacharelado");

        var pronome = BrazilianTextRules.DerivePronome(perfil?.Sexo);
        var portador = BrazilianTextRules.DerivePortador(pronome);
        var pTitulo = BrazilianTextRules.DerivePTitulo(grau, pronome, cursoBase?.GrauAcademicoMasculino, cursoBase?.GrauAcademicoFeminino);

        var nomeRaw = !string.IsNullOrWhiteSpace(perfil?.NomeImpressao)
            ? perfil.NomeImpressao
            : (!string.IsNullOrWhiteSpace(perfil?.Nome) ? perfil.Nome : ingresso.Nome);

        string cidadeNat = "", ufNat = "", estadoExtenso = "";
        if (perfil?.IdCidadeNatural is int idCid && _cidadesById.TryGetValue(idCid, out var cid))
        {
            cidadeNat = cid.Descricao?.Trim() ?? "";
            ufNat = cid.Uf?.Trim().ToUpperInvariant() ?? "";
            if (cid.IdEstado.HasValue && _estadosById.TryGetValue(cid.IdEstado.Value, out var est))
            {
                estadoExtenso = BrazilianTextRules.EstadoPorExtenso(est.Sigla ?? ufNat, est.Tratamento, est.Descricao);
                if (string.IsNullOrWhiteSpace(ufNat)) ufNat = est.Sigla ?? "";
            }
            else
            {
                estadoExtenso = BrazilianTextRules.EstadoPorExtenso(ufNat);
            }
        }

        string ufEnd = "";
        if (perfil?.IdCidadeEndereco is int idCidEnd && _cidadesById.TryGetValue(idCidEnd, out var cidEnd))
        {
            ufEnd = cidEnd.Uf?.Trim().ToUpperInvariant() ?? "";
            if (string.IsNullOrWhiteSpace(ufEnd) && cidEnd.IdEstado.HasValue && _estadosById.TryGetValue(cidEnd.IdEstado.Value, out var estEnd))
                ufEnd = estEnd.Sigla?.Trim().ToUpperInvariant() ?? "";
        }

        string ufRg = perfil?.RgUf ?? perfil?.UfRg ?? perfil?.RgEstadoExpedidor ?? "";
        if (string.IsNullOrWhiteSpace(ufRg) && perfil?.IdEstadoRg is int idEstRg && _estadosById.TryGetValue(idEstRg, out var estRg))
            ufRg = estRg.Sigla?.Trim().ToUpperInvariant() ?? "";

        string rgFormatado = BrazilianTextRules.FormatRgWithEmitter(
            perfil?.Rg,
            perfil?.RgOrgaoExpedidor,
            ufRg,
            !string.IsNullOrWhiteSpace(ufNat) ? ufNat : ufEnd);

        var rec = new DiplomaRecord();
        rec.SetSilently(() =>
        {
            rec.IdAluno = ingresso.IdAluno;
            rec.IdPerfil = ingresso.IdPerfil;
            rec.IdCursoJacad = ingresso.IdCurso;
            rec.RA = ingresso.Ra?.Trim() ?? "";
            rec.CPF = ingresso.Cpf?.Trim() ?? "";
            rec.StatusCurso = ingresso.StatusCurso?.Trim() ?? "";
            rec.Nome = BrazilianTextRules.ToTitleCasePtBr(nomeRaw);
            rec.Curso = nomeCursoDiploma;
            rec.Grau = grau;
            rec.PTitulo = pTitulo;
            rec.Pronome = pronome;
            rec.Portador = portador;
            rec.RG = rgFormatado;
            rec.NaturalidadeCidade = cidadeNat;
            rec.NaturalidadeUF = ufNat;
            rec.EstadoExtenso = estadoExtenso;
            rec.NascimentoExtenso = BrazilianTextRules.FormatLongDatePtBr(BrazilianTextRules.ParseJacadDate(perfil?.DataNascimento));
            rec.ConclusaoExtenso = BrazilianTextRules.FormatLongDatePtBr(BrazilianTextRules.ParseJacadDate(ingresso.DataConclusao));
            rec.ColacaoExtenso = BrazilianTextRules.FormatLongDatePtBr(BrazilianTextRules.ParseJacadDate(ingresso.DataColacao));
            rec.ExpedicaoExtenso = BrazilianTextRules.FormatLongDatePtBr(BrazilianTextRules.ParseJacadDate(ingresso.DataExpedicaoDiploma));
            rec.Nacionalidade = pronome == "a" ? "brasileira" : "brasileiro";
        });
        return rec;
    }

    public async Task<(bool SentToApi, string Message)> SendDiligenciaCorrectionAsync(
        AppSettings settings, DiplomaRecord corrected, List<FieldChangeItem> changes, CancellationToken ct = default)
    {
        if (changes.Count == 0)
            return (false, "Nenhuma alteração de dados foi realizada.");

        if (!string.IsNullOrWhiteSpace(settings.JacadUpdateEndpointUrl))
        {
            try
            {
                string url = settings.JacadUpdateEndpointUrl.Trim()
                    .Replace("{idPerfil}", (corrected.IdPerfil ?? 0).ToString())
                    .Replace("{idAluno}", (corrected.IdAluno ?? 0).ToString());

                var payload = new
                {
                    idAluno = corrected.IdAluno,
                    idPerfil = corrected.IdPerfil,
                    idCurso = corrected.IdCursoJacad,
                    ra = corrected.RA,
                    cpf = corrected.CPF,
                    nome = corrected.Nome,
                    rg = corrected.RG,
                    sexo = corrected.Pronome.Equals("a", StringComparison.OrdinalIgnoreCase) ? "FEMININO" : "MASCULINO",
                    naturalidadeUf = corrected.NaturalidadeUF,
                    estadoExtenso = corrected.EstadoExtenso,
                    nascimentoExtenso = corrected.NascimentoExtenso,
                    conclusaoExtenso = corrected.ConclusaoExtenso,
                    colacaoExtenso = corrected.ColacaoExtenso,
                    expedicaoExtenso = corrected.ExpedicaoExtenso,
                    alteracoes = changes
                };

                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                if (!string.IsNullOrWhiteSpace(settings.PlainToken))
                    req.Headers.TryAddWithoutValidation("token", settings.PlainToken.Trim());

                using var resp = await _http.SendAsync(req, ct);
                var body = await resp.Content.ReadAsStringAsync(ct);
                if (resp.IsSuccessStatusCode)
                    return (true, "Correção enviada com sucesso para o endpoint de atualização do JACAD!");

                return (false, $"Endpoint de atualização respondeu HTTP {(int)resp.StatusCode}: {body}");
            }
            catch (Exception ex)
            {
                return (false, $"Falha ao enviar para o endpoint de atualização: {ex.Message}");
            }
        }

        return (false,
            "A API V3 padrão disponibiliza apenas consulta (leitura) para perfil e curso-ingresso. " +
            "A diligência foi salva no banco de dados com o comparativo (Antes → Depois) e copiada para a área de transferência para lançamento no sistema acadêmico. " +
            "Depois de atualizar lá, use 'Validar Correção no JACAD' no Histórico para conferir automaticamente.");
    }

    public async Task<(bool AllSynced, string Summary, DiplomaRecord? FreshJacadRecord)> ValidateAgainstJacadAsync(
        AppSettings settings, HistoryEntry entry, CancellationToken ct = default)
    {
        string query = !string.IsNullOrWhiteSpace(entry.RA) ? entry.RA
                     : !string.IsNullOrWhiteSpace(entry.CPF) ? entry.CPF
                     : entry.Nome;

        var results = await SearchStudentsAsync(settings, query, entry.IdCursoJacad, maxResults: 30, ct: ct);
        if (results.Count == 0 && !string.IsNullOrWhiteSpace(entry.Nome))
            results = await SearchStudentsAsync(settings, entry.Nome, null, maxResults: 30, ct: ct);

        var normTarget = HistoryEntry.NormalizeForSearch(entry.Nome);
        var match = results.FirstOrDefault(r =>
                        entry.IdAluno.HasValue && r.IdAluno == entry.IdAluno &&
                        (!entry.IdCursoJacad.HasValue || r.IdCurso == entry.IdCursoJacad))
                    ?? results.FirstOrDefault(r =>
                        HistoryEntry.NormalizeForSearch(r.Nome) == normTarget &&
                        BrazilianTextRules.CleanCourseNameForDiploma(r.Curso).Equals(entry.Curso, StringComparison.OrdinalIgnoreCase))
                    ?? results.FirstOrDefault(r => HistoryEntry.NormalizeForSearch(r.Nome) == normTarget)
                    ?? results.FirstOrDefault();

        if (match == null)
            return (false, "Aluno não localizado automaticamente no JACAD por Nome/RA/CPF.", null);

        var fresh = await BuildDiplomaRecordAsync(settings, match, ct: ct);
        var diffs = new List<string>();

        void Compare(string label, string histVal, string jacadVal)
        {
            if (string.IsNullOrWhiteSpace(histVal)) return;
            if (!HistoryEntry.NormalizeForSearch(histVal).Equals(HistoryEntry.NormalizeForSearch(jacadVal), StringComparison.OrdinalIgnoreCase))
                diffs.Add($"• {label}: Diploma=\"{histVal}\" | JACAD=\"{jacadVal}\"");
        }

        Compare("Nome", entry.Nome, fresh.Nome);
        Compare("RG", entry.RG, fresh.RG);
        Compare("Estado", entry.EstadoExtenso, fresh.EstadoExtenso);
        Compare("Nascimento", entry.NascimentoExtenso, fresh.NascimentoExtenso);
        Compare("Conclusão", entry.ConclusaoExtenso, fresh.ConclusaoExtenso);
        Compare("Colação", entry.ColacaoExtenso, fresh.ColacaoExtenso);
        Compare("Expedição", entry.ExpedicaoExtenso, fresh.ExpedicaoExtenso);

        if (diffs.Count == 0)
            return (true, "✓ Todos os dados conferidos estão 100% iguais aos do JACAD!", fresh);

        return (false, "Ainda existem divergências no JACAD:\n" + string.Join("\n", diffs), fresh);
    }
}
