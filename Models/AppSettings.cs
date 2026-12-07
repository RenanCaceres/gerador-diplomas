using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace GeradorDiplomas.Models;

public class CourseMapping : INotifyPropertyChanged
{
    private string _chave = "";
    private string _jacadCursoIds = "";
    private string _nomeDiploma = "";
    private string _grauPadrao = "Bacharelado";
    private string _versoCursoTitulo = "";
    private string _versoGrauTitulo = "";
    private string _versoPortarias = "";

    public string Chave
    {
        get => _chave;
        set { _chave = value; OnPropertyChanged(); }
    }

    public string JacadCursoIds
    {
        get => _jacadCursoIds;
        set { _jacadCursoIds = value; OnPropertyChanged(); }
    }

    public string NomeDiploma
    {
        get => _nomeDiploma;
        set { _nomeDiploma = value; OnPropertyChanged(); }
    }

    public string GrauPadrao
    {
        get => _grauPadrao;
        set { _grauPadrao = value; OnPropertyChanged(); }
    }

    public string VersoCursoTitulo
    {
        get => _versoCursoTitulo;
        set { _versoCursoTitulo = value; OnPropertyChanged(); }
    }

    public string VersoGrauTitulo
    {
        get => _versoGrauTitulo;
        set { _versoGrauTitulo = value; OnPropertyChanged(); }
    }

    public string VersoPortarias
    {
        get => _versoPortarias;
        set { _versoPortarias = value; OnPropertyChanged(); }
    }

    public bool MatchesCourseId(int? idCurso)
    {
        if (!idCurso.HasValue || string.IsNullOrWhiteSpace(JacadCursoIds))
            return false;

        var parts = JacadCursoIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Any(p => int.TryParse(p, out var parsed) && parsed == idCurso.Value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public class AppSettings
{
    public string AppWindowTitle { get; set; } = "Gerador de Diplomas";
    public string JacadBaseUrl { get; set; } = "";

    /// <summary>Token criptografado via Windows DPAPI (Base64).</summary>
    public string EncryptedApiToken { get; set; } = "";

    /// <summary>String de conexão PostgreSQL criptografada via Windows DPAPI (Base64).</summary>
    public string EncryptedDatabaseUrl { get; set; } = "";

    public string JacadUpdateEndpointUrl { get; set; } = "";

    // Dados Institucionais da Frente (carregados do .env ou configurados na aba Configurações)
    public string InstituicaoLinha1 { get; set; } = "FACULDADE DE ENSINO SUPERIOR";
    public string InstituicaoLinha2 { get; set; } = "NOME DA INSTITUIÇÃO";
    public string DiretoriaTexto { get; set; } = "O Diretor da Faculdade de Ensino Superior,";
    public string CidadeExpedicao { get; set; } = "Cidade Exemplo";
    public string SecretarioNome { get; set; } = "Nome do Secretário Geral";
    public string SecretarioCargo { get; set; } = "Secretário Geral";
    public string DiretorNome { get; set; } = "Nome do Diretor";
    public string DiretorCargo { get; set; } = "Diretor";

    // Verso - Caixa 1 (Instituição / Mantenedora)
    public string VersoInstituicaoNome { get; set; } = "FACULDADE DE ENSINO SUPERIOR EXEMPLO";
    public string VersoMantenedora { get; set; } = "MANTENEDORA: CENTRO DE ENSINO SUPERIOR EXEMPLO.";
    public string VersoCnpj { get; set; } = "CNPJ – 00.000.000/0001-00";
    public string VersoRecredenciamentoLinha1 { get; set; } = "Recredenciada através da Portaria nº 000 de 01/01/2020,";
    public string VersoRecredenciamentoLinha2 { get; set; } = "D.O.U nº 00, seção 01, pág. 00, de 02/01/2020.";

    // Verso - Caixa 3 (Instituição Registradora)
    public string VersoRegUniversidade { get; set; } = "UNIVERSIDADE REGISTRADORA EXEMPLO";
    public string VersoRegSub1 { get; set; } = "Criada pela Lei Estadual nº 00.000/2000 – Credenciada pelo";
    public string VersoRegSub2 { get; set; } = "Decreto Estadual nº 0000/2010 CNPJ 00.000.000/0001-00";
    public string VersoRegProReitoria { get; set; } = "PRÓ-REITORIA DE GRADUAÇÃO";
    public string VersoRegResolucao { get; set; } = "Resolução n.º 000/2012 – CEPE de 01/01/2012.";
    public string VersoRegCidadeData { get; set; } = "Cidade Registro, _____/_____/_______.";
    public string VersoRegDiretoraNome { get; set; } = "Prof(a). Dr(a). Nome da Direção de Registro";
    public string VersoRegDiretoraCargo { get; set; } = "Diretoria de Administração de Ensino";
    public string VersoRegSetor { get; set; } = "PROGRAD/DAE";
    public string VersoRegPortaria { get; set; } = "Port. nº 000/2026";

    // Impressão e calibração (em milímetros)
    public string ImpressoraPadrao { get; set; } = "";
    public double FrenteOffsetXMm { get; set; } = 0.0;
    public double FrenteOffsetYMm { get; set; } = 0.0;
    public double VersoOffsetXMm { get; set; } = 0.0;
    public double VersoOffsetYMm { get; set; } = 0.0;
    public string PastaSaidaPdf { get; set; } = @"C:\Diplomas\PDFs";
    public string PastaHistoricoDiplomas { get; set; } = @"C:\Diplomas";

    // Mapeamento de Cursos e Portarias de Verso (configuráveis)
    public List<CourseMapping> Cursos { get; set; } = CreateDefaultCourses();

    [JsonIgnore]
    public string PlainToken { get; set; } = "";

    [JsonIgnore]
    public string PlainDatabaseUrl { get; set; } = "";

    public static List<CourseMapping> CreateDefaultCourses() =>
    [
        new CourseMapping
        {
            Chave = "Direito|Bacharelado",
            JacadCursoIds = "",
            NomeDiploma = "Direito",
            GrauPadrao = "Bacharelado",
            VersoCursoTitulo = "Direito",
            VersoGrauTitulo = "Bacharelado",
            VersoPortarias = "Configure as portarias de autorização, reconhecimento e renovação na aba Configurações → Cursos & Versos."
        },
        new CourseMapping
        {
            Chave = "Administração|Bacharelado",
            JacadCursoIds = "",
            NomeDiploma = "Administração",
            GrauPadrao = "Bacharelado",
            VersoCursoTitulo = "Administração",
            VersoGrauTitulo = "Bacharelado",
            VersoPortarias = ""
        },
        new CourseMapping
        {
            Chave = "Pedagogia|Licenciatura",
            JacadCursoIds = "",
            NomeDiploma = "Pedagogia",
            GrauPadrao = "Licenciatura",
            VersoCursoTitulo = "Pedagogia",
            VersoGrauTitulo = "Licenciatura",
            VersoPortarias = ""
        }
    ];
}
