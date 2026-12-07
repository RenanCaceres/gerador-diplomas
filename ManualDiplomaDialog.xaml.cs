using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GeradorDiplomas.Models;
using GeradorDiplomas.Services;

namespace GeradorDiplomas;

public class ManualCreatedItem
{
    public required DiplomaRecord Record { get; init; }
    public required string TipoRegistro { get; init; }
    public required string Protocolo { get; init; }
    public required string Observacoes { get; init; }
    public required bool SalvarImediatamenteNoBanco { get; init; }
}

public partial class ManualDiplomaDialog : Window
{
    private static readonly CultureInfo PtBr = new("pt-BR");
    private readonly AppSettings _settings;
    private readonly bool _apiOffline;
    private bool _loading;

    public List<ManualCreatedItem> CreatedItems { get; } = [];

    public ManualDiplomaDialog(AppSettings settings, string defaultProtocolo, bool apiOffline, string? initialName = null)
    {
        InitializeComponent();
        var wa = SystemParameters.WorkArea;
        if (wa.Width > 0 && wa.Height > 0)
        {
            MinWidth = Math.Min(MinWidth, wa.Width - 24);
            MinHeight = Math.Min(MinHeight, wa.Height - 24);
            Width = Math.Min(Width, wa.Width - 24);
            Height = Math.Min(Height, wa.Height - 24);
        }
        _settings = settings;
        _apiOffline = apiOffline;

        if (!apiOffline)
        {
            BannerOrigem.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 246, 255));
            BannerOrigem.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(147, 197, 253));
            TxtTituloBanner.Text = "INSERÇÃO MANUAL DE DIPLOMA";
            TxtTituloBanner.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138));
            TxtDescBanner.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 64, 175));
        }

        _loading = true;
        try
        {
            var courseNames = _settings.Cursos
                .Select(c => c.NomeDiploma)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList();
            CmbCurso.ItemsSource = courseNames;
            if (courseNames.Count > 0) CmbCurso.SelectedIndex = 0;

            var ufs = BrazilianTextRules.EstadosBrasil.Keys.OrderBy(k => k).ToList();
            CmbUF.ItemsSource = ufs;
            CmbUF.SelectedItem = "PR";
            EdEstado.Text = "do Paraná";

            EdProtocolo.Text = string.IsNullOrWhiteSpace(defaultProtocolo)
                ? $"Remessa {DateTime.Now:yyyy-MM-dd}"
                : defaultProtocolo;

            EdExpedicao.Text = BrazilianTextRules.FormatLongDatePtBr(DateTime.Today);

            if (!string.IsNullOrWhiteSpace(initialName))
                EdNome.Text = BrazilianTextRules.ToTitleCasePtBr(initialName);
        }
        finally { _loading = false; }

        SyncCourseDefaults();
        UpdateCountLabel();
    }

    private void CmbCurso_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_loading) SyncCourseDefaults(); }

    private void SyncCourseDefaults()
    {
        string curso = (CmbCurso.SelectedItem as string) ?? CmbCurso.Text;
        var map = _settings.Cursos.FirstOrDefault(c => c.NomeDiploma.Equals(curso, StringComparison.OrdinalIgnoreCase));
        if (map != null && !string.IsNullOrWhiteSpace(map.GrauPadrao))
        {
            _loading = true;
            CmbGrau.Text = map.GrauPadrao;
            _loading = false;
        }
        UpdateDerivedGenderFields();
    }

    private void DeriveGenderFields(object sender, RoutedEventArgs e) { if (!_loading) UpdateDerivedGenderFields(); }

    private void UpdateDerivedGenderFields()
    {
        string grau = (CmbGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? CmbGrau.Text;
        string pron = (CmbPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        EdPTitulo.Text = BrazilianTextRules.DerivePTitulo(grau, pron);
        EdPortador.Text = BrazilianTextRules.DerivePortador(pron);
    }

    private void CmbUF_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string uf = ((CmbUF.SelectedItem as string) ?? CmbUF.Text ?? "").Trim().ToUpperInvariant();
        var ext = BrazilianTextRules.EstadoPorExtenso(uf);
        if (!string.IsNullOrWhiteSpace(ext)) EdEstado.Text = ext;
    }

    private void DateBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        var raw = tb.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        string[] formats = ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd"];
        if (DateTime.TryParseExact(raw, formats, PtBr, DateTimeStyles.None, out var dt))
            tb.Text = BrazilianTextRules.FormatLongDatePtBr(dt);
    }

    private bool TryCollectCurrentItem(out ManualCreatedItem? item)
    {
        item = null;
        DateBox_LostFocus(EdNascimento, new RoutedEventArgs());
        DateBox_LostFocus(EdConclusao, new RoutedEventArgs());
        DateBox_LostFocus(EdColacao, new RoutedEventArgs());
        DateBox_LostFocus(EdExpedicao, new RoutedEventArgs());

        string nome = EdNome.Text.Trim();
        string curso = ((CmbCurso.SelectedItem as string) ?? CmbCurso.Text ?? "").Trim();
        string grau = ((CmbGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? CmbGrau.Text ?? "Bacharelado").Trim();

        if (string.IsNullOrWhiteSpace(nome))
        {
            MessageBox.Show("Informe o Nome Completo do aluno.", "Campo obrigatório", MessageBoxButton.OK, MessageBoxImage.Warning);
            EdNome.Focus();
            return false;
        }
        if (string.IsNullOrWhiteSpace(curso))
        {
            MessageBox.Show("Informe o Curso do aluno.", "Campo obrigatório", MessageBoxButton.OK, MessageBoxImage.Warning);
            CmbCurso.Focus();
            return false;
        }

        string pron = (CmbPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        string uf = ((CmbUF.SelectedItem as string) ?? CmbUF.Text ?? "").Trim().ToUpperInvariant();
        string tipo = (CmbTipo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Remessa";
        string protocolo = string.IsNullOrWhiteSpace(EdProtocolo.Text) ? $"{tipo} {DateTime.Now:yyyy-MM-dd}" : EdProtocolo.Text.Trim();
        bool segundaVia = ChkSegundaVia.IsChecked == true;

        var rec = new DiplomaRecord();
        rec.SetSilently(() =>
        {
            rec.Nome = nome;
            rec.RA = EdRA.Text.Trim();
            rec.CPF = EdCPF.Text.Trim();
            rec.Curso = curso;
            rec.Grau = grau;
            rec.PTitulo = string.IsNullOrWhiteSpace(EdPTitulo.Text) ? BrazilianTextRules.DerivePTitulo(grau, pron) : EdPTitulo.Text.Trim();
            rec.Pronome = pron;
            rec.Portador = string.IsNullOrWhiteSpace(EdPortador.Text) ? BrazilianTextRules.DerivePortador(pron) : EdPortador.Text.Trim();
            rec.RG = BrazilianTextRules.FormatRgWithEmitter(EdRG.Text, EdRgOrgao.Text, ufRg: null, fallbackUf: uf);
            rec.NaturalidadeCidade = EdCidadeNat.Text.Trim();
            rec.NaturalidadeUF = uf;
            rec.EstadoExtenso = string.IsNullOrWhiteSpace(EdEstado.Text) ? BrazilianTextRules.EstadoPorExtenso(uf) : EdEstado.Text.Trim();
            rec.NascimentoExtenso = EdNascimento.Text.Trim();
            rec.ConclusaoExtenso = EdConclusao.Text.Trim();
            rec.ColacaoExtenso = EdColacao.Text.Trim();
            rec.ExpedicaoExtenso = EdExpedicao.Text.Trim();
            rec.SegundaVia = segundaVia;
            rec.EhDiligencia = tipo.Equals("Diligência", StringComparison.OrdinalIgnoreCase);
            rec.ProtocoloRemessa = protocolo;
            rec.MotivoDiligencia = EdObs.Text.Trim();
        });

        string obs = EdObs.Text.Trim();
        if (_apiOffline)
            obs = string.IsNullOrWhiteSpace(obs) ? "Inserido manualmente (API JACAD indisponível)" : $"{obs} | API JACAD indisponível";

        item = new ManualCreatedItem
        {
            Record = rec,
            TipoRegistro = segundaVia && tipo == "Remessa" ? "2ª Via" : tipo,
            Protocolo = protocolo,
            Observacoes = obs,
            SalvarImediatamenteNoBanco = ChkSalvarBancoAgora.IsChecked == true
        };
        return true;
    }

    private void ClearStudentFieldsForNext()
    {
        EdNome.Text = ""; EdRA.Text = ""; EdCPF.Text = ""; EdRG.Text = ""; EdRgOrgao.Text = ""; EdNascimento.Text = ""; EdObs.Text = "";
        ChkSegundaVia.IsChecked = false;
        EdNome.Focus();
    }

    private void UpdateCountLabel()
    {
        TxtContagemManual.Text = CreatedItems.Count == 0
            ? "Você pode adicionar um ou vários alunos manualmente."
            : $"✓ {CreatedItems.Count} aluno(s) adicionado(s) nesta sessão.";
    }

    private void BtnSalvarEOutro_Click(object sender, RoutedEventArgs e)
    {
        if (!TryCollectCurrentItem(out var item) || item == null) return;
        CreatedItems.Add(item);
        ClearStudentFieldsForNext();
        UpdateCountLabel();
    }

    private void BtnSalvarEFechar_Click(object sender, RoutedEventArgs e)
    {
        if (!TryCollectCurrentItem(out var item) || item == null) return;
        CreatedItems.Add(item);
        DialogResult = true;
        Close();
    }

    private void BtnCancelar_Click(object sender, RoutedEventArgs e) { DialogResult = CreatedItems.Count > 0; Close(); }
}
