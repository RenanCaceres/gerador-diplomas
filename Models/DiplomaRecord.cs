using System.ComponentModel;
using System.Runtime.CompilerServices;
using GeradorDiplomas.Services;

namespace GeradorDiplomas.Models;

public class DiplomaRecord : INotifyPropertyChanged
{
    private string _nome = "";
    private string _ra = "";
    private string _cpf = "";
    private string _statusCurso = "";
    private int? _idAluno;
    private int? _idPerfil;
    private int? _idCursoJacad;
    private string _curso = "";
    private string _grau = "Bacharelado";
    private string _pTitulo = "Bacharel";
    private string _pronome = "o";
    private string _portador = "portador";
    private string _rg = "";
    private string _naturalidadeCidade = "";
    private string _naturalidadeUf = "";
    private string _estadoExtenso = "";
    private string _nascimentoExtenso = "";
    private string _conclusaoExtenso = "";
    private string _colacaoExtenso = "";
    private string _expedicaoExtenso = "";
    private string _nacionalidade = "brasileiro";
    private bool _segundaVia;
    private bool _ehDiligencia;
    private long? _historicoOrigemId;
    private string _protocoloRemessa = "";
    private string _motivoDiligencia = "";
    private string _camposAlteradosJson = "";
    private bool _isSelectedForPrint = true;
    private bool _suppressAutoDerive;

    public string ChaveUnica => $"{IdAluno ?? 0}_{IdCursoJacad ?? 0}_{RA}_{Nome}";

    public int? IdAluno { get => _idAluno; set { _idAluno = value; OnPropertyChanged(); } }
    public int? IdPerfil { get => _idPerfil; set { _idPerfil = value; OnPropertyChanged(); } }
    public int? IdCursoJacad { get => _idCursoJacad; set { _idCursoJacad = value; OnPropertyChanged(); } }
    public string RA { get => _ra; set { _ra = value; OnPropertyChanged(); } }
    public string CPF { get => _cpf; set { _cpf = value; OnPropertyChanged(); } }
    public string StatusCurso { get => _statusCurso; set { _statusCurso = value; OnPropertyChanged(); } }

    public bool SegundaVia
    {
        get => _segundaVia;
        set { _segundaVia = value; OnPropertyChanged(); OnPropertyChanged(nameof(BadgeEspecial)); }
    }

    public bool EhDiligencia
    {
        get => _ehDiligencia;
        set { _ehDiligencia = value; OnPropertyChanged(); OnPropertyChanged(nameof(BadgeEspecial)); }
    }

    public long? HistoricoOrigemId { get => _historicoOrigemId; set { _historicoOrigemId = value; OnPropertyChanged(); } }
    public string ProtocoloRemessa { get => _protocoloRemessa; set { _protocoloRemessa = value; OnPropertyChanged(); } }
    public string MotivoDiligencia { get => _motivoDiligencia; set { _motivoDiligencia = value; OnPropertyChanged(); } }
    public string CamposAlteradosJson { get => _camposAlteradosJson; set { _camposAlteradosJson = value; OnPropertyChanged(); } }

    public string BadgeEspecial
    {
        get
        {
            var tags = new List<string>();
            if (EhDiligencia) tags.Add("DILIGÊNCIA");
            if (SegundaVia) tags.Add("2ª VIA");
            return string.Join(" • ", tags);
        }
    }

    public bool IsSelectedForPrint
    {
        get => _isSelectedForPrint;
        set { _isSelectedForPrint = value; OnPropertyChanged(); }
    }

    public string Nome
    {
        get => _nome;
        set { _nome = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string Curso
    {
        get => _curso;
        set { _curso = value; OnPropertyChanged(); OnPropertyChanged(nameof(ChaveGrupoCurso)); NotifyValidation(); }
    }

    public string Grau
    {
        get => _grau;
        set
        {
            _grau = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ChaveGrupoCurso));
            if (!_suppressAutoDerive)
                PTitulo = BrazilianTextRules.DerivePTitulo(_grau, _pronome);
            NotifyValidation();
        }
    }

    public string PTitulo
    {
        get => _pTitulo;
        set { _pTitulo = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string Pronome
    {
        get => _pronome;
        set
        {
            _pronome = value;
            OnPropertyChanged();
            if (!_suppressAutoDerive)
            {
                Portador = BrazilianTextRules.DerivePortador(_pronome);
                PTitulo = BrazilianTextRules.DerivePTitulo(_grau, _pronome);
            }
            NotifyValidation();
        }
    }

    public string Portador
    {
        get => _portador;
        set { _portador = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string RG
    {
        get => _rg;
        set { _rg = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string NaturalidadeCidade
    {
        get => _naturalidadeCidade;
        set { _naturalidadeCidade = value; OnPropertyChanged(); OnPropertyChanged(nameof(NaturalidadeResumo)); }
    }

    public string NaturalidadeUF
    {
        get => _naturalidadeUf;
        set
        {
            _naturalidadeUf = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NaturalidadeResumo));
            if (!_suppressAutoDerive && !string.IsNullOrWhiteSpace(_naturalidadeUf))
            {
                var ext = BrazilianTextRules.EstadoPorExtenso(_naturalidadeUf);
                if (!string.IsNullOrWhiteSpace(ext))
                    EstadoExtenso = ext;
            }
        }
    }

    public string NaturalidadeResumo =>
        string.IsNullOrWhiteSpace(NaturalidadeCidade)
            ? NaturalidadeUF
            : string.IsNullOrWhiteSpace(NaturalidadeUF)
                ? NaturalidadeCidade
                : $"{NaturalidadeCidade}-{NaturalidadeUF}";

    public string EstadoExtenso
    {
        get => _estadoExtenso;
        set { _estadoExtenso = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string NascimentoExtenso
    {
        get => _nascimentoExtenso;
        set { _nascimentoExtenso = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string ConclusaoExtenso
    {
        get => _conclusaoExtenso;
        set { _conclusaoExtenso = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string ColacaoExtenso
    {
        get => _colacaoExtenso;
        set { _colacaoExtenso = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string ExpedicaoExtenso
    {
        get => _expedicaoExtenso;
        set { _expedicaoExtenso = value; OnPropertyChanged(); NotifyValidation(); }
    }

    public string Nacionalidade
    {
        get => _nacionalidade;
        set { _nacionalidade = value; OnPropertyChanged(); }
    }

    public string ChaveGrupoCurso => $"{Curso.Trim()} — {Grau.Trim()}";

    public List<string> ObterPendencias()
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(Nome)) list.Add("Nome");
        if (string.IsNullOrWhiteSpace(Curso)) list.Add("Curso");
        if (string.IsNullOrWhiteSpace(PTitulo)) list.Add("Título");
        if (string.IsNullOrWhiteSpace(ConclusaoExtenso)) list.Add("Conclusão");
        if (string.IsNullOrWhiteSpace(ColacaoExtenso)) list.Add("Colação");
        if (string.IsNullOrWhiteSpace(NascimentoExtenso)) list.Add("Nascimento");
        if (string.IsNullOrWhiteSpace(EstadoExtenso)) list.Add("Estado");
        if (string.IsNullOrWhiteSpace(RG)) list.Add("RG");
        if (string.IsNullOrWhiteSpace(ExpedicaoExtenso)) list.Add("Expedição");
        return list;
    }

    public bool TemPendencias => ObterPendencias().Count > 0;

    public string StatusRevisao => TemPendencias
        ? $"Pendência: {string.Join(", ", ObterPendencias())}"
        : "Pronto";

    public void SetSilently(Action setter)
    {
        _suppressAutoDerive = true;
        try { setter(); }
        finally { _suppressAutoDerive = false; }
        NotifyValidation();
    }

    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(TemPendencias));
        OnPropertyChanged(nameof(StatusRevisao));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public class CoursePrintGroup : INotifyPropertyChanged
{
    private bool _frenteImpressa;
    private bool _versoImpresso;
    private int _copiasVerso;

    public string ChaveGrupo { get; set; } = "";
    public string CursoNome { get; set; } = "";
    public string Grau { get; set; } = "";
    public CourseMapping? CourseConfig { get; set; }
    public List<DiplomaRecord> Alunos { get; set; } = [];

    public int QuantidadeAlunos => Alunos.Count;
    public int QuantidadePendencias => Alunos.Count(a => a.TemPendencias);
    public bool TemPendencias => QuantidadePendencias > 0;
    public bool TemVersoConfigurado => CourseConfig != null && !string.IsNullOrWhiteSpace(CourseConfig.VersoPortarias);
    public string ResumoNomes => string.Join("  •  ", Alunos.Select(a => a.Nome));

    public int CopiasVerso
    {
        get => _copiasVerso;
        set { _copiasVerso = Math.Max(1, value); OnPropertyChanged(); }
    }

    public bool FrenteImpressa
    {
        get => _frenteImpressa;
        set { _frenteImpressa = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusFrenteTexto)); }
    }

    public bool VersoImpresso
    {
        get => _versoImpresso;
        set { _versoImpresso = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusVersoTexto)); }
    }

    public string StatusFrenteTexto => FrenteImpressa ? "✓ Frente impressa" : "Aguardando impressão da frente";
    public string StatusVersoTexto => VersoImpresso ? "✓ Verso impresso" : "Aguardando impressão do verso";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
