using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GeradorDiplomas.Models;

public class FieldChangeItem
{
    public string Campo { get; set; } = "";
    public string ValorAnterior { get; set; } = "";
    public string ValorNovo { get; set; } = "";

    public override string ToString() => $"{Campo}: \"{ValorAnterior}\" → \"{ValorNovo}\"";
}

public class HistoryEntry
{
    public long Id { get; set; }
    public string Nome { get; set; } = "";
    public string NomeNormalizado { get; set; } = "";
    public string RA { get; set; } = "";
    public string CPF { get; set; } = "";
    public int? IdAluno { get; set; }
    public int? IdPerfil { get; set; }
    public int? IdCursoJacad { get; set; }
    public string Curso { get; set; } = "";
    public string Grau { get; set; } = "Bacharelado";
    public string PTitulo { get; set; } = "";
    public string Pronome { get; set; } = "o";
    public string Portador { get; set; } = "portador";
    public string RG { get; set; } = "";
    public string NaturalidadeCidade { get; set; } = "";
    public string NaturalidadeUF { get; set; } = "";
    public string EstadoExtenso { get; set; } = "";
    public string NascimentoExtenso { get; set; } = "";
    public string ConclusaoExtenso { get; set; } = "";
    public string ColacaoExtenso { get; set; } = "";
    public string ExpedicaoExtenso { get; set; } = "";
    public bool SegundaVia { get; set; }
    public string TipoRegistro { get; set; } = "Remessa";
    public string RemessaProtocolo { get; set; } = "";
    public string OrigemArquivo { get; set; } = "";
    public DateTime DataRegistro { get; set; } = DateTime.Now;
    public string Observacoes { get; set; } = "";
    public string CamposAlteradosJson { get; set; } = "";
    public string StatusJacad { get; set; } = "—";
    public long? ParentId { get; set; }

    public string CursoGrau => string.IsNullOrWhiteSpace(Grau) ? Curso : $"{Curso} — {Grau}";
    public string SegundaViaTexto => SegundaVia ? "2ª VIA" : "—";
    public string DataRegistroCurta => DataRegistro.ToString("dd/MM/yyyy HH:mm");

    public string ResumoAlteracoes
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CamposAlteradosJson)) return Observacoes;
            try
            {
                var list = JsonSerializer.Deserialize<List<FieldChangeItem>>(CamposAlteradosJson);
                if (list == null || list.Count == 0) return Observacoes;
                return string.Join(" | ", list.Select(c => $"{c.Campo}: {c.ValorAnterior} → {c.ValorNovo}"));
            }
            catch
            {
                return Observacoes;
            }
        }
    }

    public DiplomaRecord ToDiplomaRecord(bool asDiligencia = false)
    {
        var rec = new DiplomaRecord();
        rec.SetSilently(() =>
        {
            rec.IdAluno = IdAluno;
            rec.IdPerfil = IdPerfil;
            rec.IdCursoJacad = IdCursoJacad;
            rec.RA = RA;
            rec.CPF = CPF;
            rec.Nome = Nome;
            rec.Curso = Curso;
            rec.Grau = Grau;
            rec.PTitulo = PTitulo;
            rec.Pronome = string.IsNullOrWhiteSpace(Pronome) ? "o" : Pronome;
            rec.Portador = string.IsNullOrWhiteSpace(Portador) ? (rec.Pronome == "a" ? "portadora" : "portador") : Portador;
            rec.RG = RG;
            rec.NaturalidadeCidade = NaturalidadeCidade;
            rec.NaturalidadeUF = NaturalidadeUF;
            rec.EstadoExtenso = EstadoExtenso;
            rec.NascimentoExtenso = NascimentoExtenso;
            rec.ConclusaoExtenso = ConclusaoExtenso;
            rec.ColacaoExtenso = ColacaoExtenso;
            rec.ExpedicaoExtenso = ExpedicaoExtenso;
            rec.SegundaVia = SegundaVia;
            rec.EhDiligencia = asDiligencia;
            rec.HistoricoOrigemId = Id;
            rec.ProtocoloRemessa = RemessaProtocolo;
        });
        return rec;
    }

    public static HistoryEntry FromDiplomaRecord(
        DiplomaRecord rec,
        string tipoRegistro,
        string remessaProtocolo,
        string origemArquivo = "",
        string observacoes = "",
        string camposAlteradosJson = "",
        string statusJacad = "—",
        long? parentId = null)
    {
        return new HistoryEntry
        {
            Nome = rec.Nome.Trim(),
            NomeNormalizado = NormalizeForSearch(rec.Nome),
            RA = rec.RA.Trim(),
            CPF = rec.CPF.Trim(),
            IdAluno = rec.IdAluno,
            IdPerfil = rec.IdPerfil,
            IdCursoJacad = rec.IdCursoJacad,
            Curso = rec.Curso.Trim(),
            Grau = rec.Grau.Trim(),
            PTitulo = rec.PTitulo.Trim(),
            Pronome = rec.Pronome.Trim(),
            Portador = rec.Portador.Trim(),
            RG = rec.RG.Trim(),
            NaturalidadeCidade = rec.NaturalidadeCidade.Trim(),
            NaturalidadeUF = rec.NaturalidadeUF.Trim(),
            EstadoExtenso = rec.EstadoExtenso.Trim(),
            NascimentoExtenso = rec.NascimentoExtenso.Trim(),
            ConclusaoExtenso = rec.ConclusaoExtenso.Trim(),
            ColacaoExtenso = rec.ColacaoExtenso.Trim(),
            ExpedicaoExtenso = rec.ExpedicaoExtenso.Trim(),
            SegundaVia = rec.SegundaVia,
            TipoRegistro = tipoRegistro,
            RemessaProtocolo = remessaProtocolo.Trim(),
            OrigemArquivo = origemArquivo,
            DataRegistro = DateTime.Now,
            Observacoes = observacoes.Trim(),
            CamposAlteradosJson = camposAlteradosJson,
            StatusJacad = statusJacad,
            ParentId = parentId ?? rec.HistoricoOrigemId
        };
    }

    public static string NormalizeForSearch(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var formD = input.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (char c in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return string.Join(" ", sb.ToString().Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

public class HistoryStats
{
    public int TotalRegistros { get; set; }
    public int AlunosUnicos { get; set; }
    public int TotalRemessas { get; set; }
    public int TotalDiligencias { get; set; }
    public int PendentesJacad { get; set; }
}
