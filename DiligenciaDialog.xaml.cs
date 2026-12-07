using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GeradorDiplomas.Models;
using GeradorDiplomas.Services;

namespace GeradorDiplomas;

public partial class DiligenciaDialog : Window
{
    private readonly HistoryEntry _original;
    private readonly JacadApiService _jacad;
    private readonly AppSettings _settings;
    private bool _loading;

    public DiplomaRecord? ResultRecord { get; private set; }
    public List<FieldChangeItem> Changes { get; private set; } = [];
    public bool ShouldSendToJacad => ChkEnviarJacad.IsChecked == true;
    public string ProtocoloDiligencia => TxtProtocolo.Text.Trim();
    public string MotivoDiligencia => TxtMotivo.Text.Trim();

    public DiligenciaDialog(HistoryEntry original, JacadApiService jacad, AppSettings settings)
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
        _original = original;
        _jacad = jacad;
        _settings = settings;

        TxtSubtitulo.Text = $"Registro original: {original.Nome}  •  {original.CursoGrau}  •  Origem: {original.RemessaProtocolo}";
        LoadFieldsFromOriginal();
    }

    private void LoadFieldsFromOriginal()
    {
        _loading = true;
        try
        {
            TxtProtocolo.Text = _original.TipoRegistro.Equals("Diligência", StringComparison.OrdinalIgnoreCase)
                ? _original.RemessaProtocolo : $"Diligência {DateTime.Now:yyyy}";
            TxtMotivo.Text = "";
            ChkSegundaVia.IsChecked = _original.SegundaVia;

            EdNome.Text = _original.Nome;
            EdCurso.Text = _original.Curso;
            EdGrau.Text = _original.Grau;
            EdPTitulo.Text = _original.PTitulo;
            EdPronome.SelectedIndex = _original.Pronome.Equals("a", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            EdPortador.Text = _original.Portador;
            EdRG.Text = _original.RG;
            EdUF.Text = _original.NaturalidadeUF;
            EdEstado.Text = _original.EstadoExtenso;
            EdNascimento.Text = _original.NascimentoExtenso;
            EdConclusao.Text = _original.ConclusaoExtenso;
            EdColacao.Text = _original.ColacaoExtenso;
            EdExpedicao.Text = _original.ExpedicaoExtenso;
        }
        finally { _loading = false; }
        UpdateDiffPreview();
    }

    private void AnyField_Changed(object sender, RoutedEventArgs e) { if (!_loading) UpdateDiffPreview(); }

    private void EdUF_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        var ext = BrazilianTextRules.EstadoPorExtenso(EdUF.Text);
        if (!string.IsNullOrWhiteSpace(ext)) { _loading = true; EdEstado.Text = ext; _loading = false; }
        UpdateDiffPreview();
    }

    private void AnyCombo_Changed(object sender, SelectionChangedEventArgs e) { if (!_loading) DeriveTitleAndPortador(); }
    private void AnyCombo_LostFocus(object sender, RoutedEventArgs e) { if (!_loading) DeriveTitleAndPortador(); }

    private void DeriveTitleAndPortador()
    {
        string grau = (EdGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? EdGrau.Text;
        string pron = (EdPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        _loading = true;
        EdPTitulo.Text = BrazilianTextRules.DerivePTitulo(grau, pron);
        EdPortador.Text = BrazilianTextRules.DerivePortador(pron);
        _loading = false;
        UpdateDiffPreview();
    }

    private List<FieldChangeItem> ComputeChanges()
    {
        var list = new List<FieldChangeItem>();
        void Check(string campo, string oldVal, string newVal)
        {
            var o = (oldVal ?? "").Trim();
            var n = (newVal ?? "").Trim();
            if (!o.Equals(n, StringComparison.Ordinal))
                list.Add(new FieldChangeItem { Campo = campo, ValorAnterior = o, ValorNovo = n });
        }

        string pron = (EdPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        string grau = (EdGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? EdGrau.Text;

        Check("Nome", _original.Nome, EdNome.Text);
        Check("Curso", _original.Curso, EdCurso.Text);
        Check("Grau", _original.Grau, grau);
        Check("Ptítulo", _original.PTitulo, EdPTitulo.Text);
        Check("Pronome", _original.Pronome, pron);
        Check("Portador", _original.Portador, EdPortador.Text);
        Check("RG", _original.RG, EdRG.Text);
        Check("UF", _original.NaturalidadeUF, EdUF.Text);
        Check("Estado", _original.EstadoExtenso, EdEstado.Text);
        Check("Nascimento", _original.NascimentoExtenso, EdNascimento.Text);
        Check("Conclusão", _original.ConclusaoExtenso, EdConclusao.Text);
        Check("Colação", _original.ColacaoExtenso, EdColacao.Text);
        Check("Expedição", _original.ExpedicaoExtenso, EdExpedicao.Text);
        if (_original.SegundaVia != (ChkSegundaVia.IsChecked == true))
            Check("2ª Via", _original.SegundaVia ? "Sim" : "Não", ChkSegundaVia.IsChecked == true ? "Sim" : "Não");
        return list;
    }

    private void UpdateDiffPreview()
    {
        Changes = ComputeChanges();
        if (Changes.Count == 0)
        {
            TxtDiffResumo.Text = "Nenhuma alteração feita ainda. Edite qualquer campo acima para registrar a correção.";
        }
        else
        {
            var sb = new StringBuilder();
            foreach (var c in Changes) sb.AppendLine($"• {c.Campo}: \"{c.ValorAnterior}\"  →  \"{c.ValorNovo}\"");
            TxtDiffResumo.Text = sb.ToString().TrimEnd();
        }
    }

    private async void BtnBuscarJacad_Click(object sender, RoutedEventArgs e)
    {
        BtnBuscarJacad.IsEnabled = false;
        TxtJacadInfo.Text = "Consultando dados atuais no JACAD...";
        try
        {
            var (_, summary, fresh) = await _jacad.ValidateAgainstJacadAsync(_settings, _original);
            if (fresh == null)
            {
                TxtJacadInfo.Text = summary;
                MessageBox.Show(summary, "Consulta JACAD", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            TxtJacadInfo.Text = $"Localizado no JACAD: RA {fresh.RA} | CPF {fresh.CPF} | IdPerfil {fresh.IdPerfil}";
            _original.IdAluno ??= fresh.IdAluno;
            _original.IdPerfil ??= fresh.IdPerfil;
            _original.IdCursoJacad ??= fresh.IdCursoJacad;
            if (string.IsNullOrWhiteSpace(_original.RA)) _original.RA = fresh.RA;
            if (string.IsNullOrWhiteSpace(_original.CPF)) _original.CPF = fresh.CPF;

            if (MessageBox.Show($"{summary}\n\nDeseja preencher o formulário com os dados atuais vindos do JACAD?",
                    "Comparação com o JACAD", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _loading = true;
                try
                {
                    if (!string.IsNullOrWhiteSpace(fresh.Nome)) EdNome.Text = fresh.Nome;
                    if (!string.IsNullOrWhiteSpace(fresh.Curso)) EdCurso.Text = fresh.Curso;
                    if (!string.IsNullOrWhiteSpace(fresh.Grau)) EdGrau.Text = fresh.Grau;
                    if (!string.IsNullOrWhiteSpace(fresh.PTitulo)) EdPTitulo.Text = fresh.PTitulo;
                    EdPronome.SelectedIndex = fresh.Pronome.Equals("a", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    if (!string.IsNullOrWhiteSpace(fresh.Portador)) EdPortador.Text = fresh.Portador;
                    if (!string.IsNullOrWhiteSpace(fresh.RG)) EdRG.Text = fresh.RG;
                    if (!string.IsNullOrWhiteSpace(fresh.NaturalidadeUF)) EdUF.Text = fresh.NaturalidadeUF;
                    if (!string.IsNullOrWhiteSpace(fresh.EstadoExtenso)) EdEstado.Text = fresh.EstadoExtenso;
                    if (!string.IsNullOrWhiteSpace(fresh.NascimentoExtenso)) EdNascimento.Text = fresh.NascimentoExtenso;
                    if (!string.IsNullOrWhiteSpace(fresh.ConclusaoExtenso)) EdConclusao.Text = fresh.ConclusaoExtenso;
                    if (!string.IsNullOrWhiteSpace(fresh.ColacaoExtenso)) EdColacao.Text = fresh.ColacaoExtenso;
                    if (!string.IsNullOrWhiteSpace(fresh.ExpedicaoExtenso)) EdExpedicao.Text = fresh.ExpedicaoExtenso;
                }
                finally { _loading = false; }
                UpdateDiffPreview();
            }
        }
        catch (Exception ex)
        {
            TxtJacadInfo.Text = $"API JACAD indisponível: {ex.Message}";
            MessageBox.Show($"A API do JACAD não está disponível no momento ({ex.Message}).\nVocê pode editar os campos manualmente e salvar normalmente.",
                "API JACAD Indisponível", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { BtnBuscarJacad.IsEnabled = true; }
    }

    private void BtnConfirmar_Click(object sender, RoutedEventArgs e)
    {
        Changes = ComputeChanges();
        string pron = (EdPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        string grau = (EdGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? EdGrau.Text;

        var rec = new DiplomaRecord();
        rec.SetSilently(() =>
        {
            rec.IdAluno = _original.IdAluno;
            rec.IdPerfil = _original.IdPerfil;
            rec.IdCursoJacad = _original.IdCursoJacad;
            rec.RA = _original.RA;
            rec.CPF = _original.CPF;
            rec.Nome = EdNome.Text.Trim();
            rec.Curso = EdCurso.Text.Trim();
            rec.Grau = grau.Trim();
            rec.PTitulo = EdPTitulo.Text.Trim();
            rec.Pronome = pron;
            rec.Portador = EdPortador.Text.Trim();
            rec.RG = EdRG.Text.Trim();
            rec.NaturalidadeCidade = _original.NaturalidadeCidade;
            rec.NaturalidadeUF = EdUF.Text.Trim().ToUpperInvariant();
            rec.EstadoExtenso = EdEstado.Text.Trim();
            rec.NascimentoExtenso = EdNascimento.Text.Trim();
            rec.ConclusaoExtenso = EdConclusao.Text.Trim();
            rec.ColacaoExtenso = EdColacao.Text.Trim();
            rec.ExpedicaoExtenso = EdExpedicao.Text.Trim();
            rec.SegundaVia = ChkSegundaVia.IsChecked == true;
            rec.EhDiligencia = true;
            rec.HistoricoOrigemId = _original.Id;
            rec.ProtocoloRemessa = string.IsNullOrWhiteSpace(TxtProtocolo.Text) ? "Diligência" : TxtProtocolo.Text.Trim();
            rec.MotivoDiligencia = TxtMotivo.Text.Trim();
            rec.CamposAlteradosJson = Changes.Count > 0 ? JsonSerializer.Serialize(Changes) : "";
        });

        ResultRecord = rec;
        DialogResult = true;
        Close();
    }

    private void BtnCancelar_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
}
