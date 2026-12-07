using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GeradorDiplomas.Models;
using GeradorDiplomas.Services;
using Microsoft.Win32;

namespace GeradorDiplomas;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly JacadApiService _jacad;
    private readonly DiplomaOutputService _output = new();
    private readonly HistoryDatabaseService _historyDb;
    private readonly DiplomaFolderOrganizerService _organizer;

    private AppSettings _settings;
    private List<JacadCursoIngressoDto> _lastSearchResults = [];
    private HashSet<string> _issuedNormalizedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly ObservableCollection<DiplomaRecord> _lote = [];
    private readonly ObservableCollection<CoursePrintGroup> _printGroups = [];
    private readonly ObservableCollection<CourseMapping> _coursesConfigObs = [];

    private bool _loadingReviewFields;
    private bool _loadingHistFilters;
    private bool _isBusy;
    private bool _isJacadOffline;

    public MainWindow()
    {
        InitializeComponent();
        FitWindowToWorkArea();
        _jacad = new JacadApiService(_settingsService);
        _historyDb = new HistoryDatabaseService(_settingsService);
        _organizer = new DiplomaFolderOrganizerService(_historyDb);
        _settings = _settingsService.Load();

        if (!string.IsNullOrWhiteSpace(_settings.AppWindowTitle))
        {
            Title = _settings.AppWindowTitle;
            TxtAppTitleHeader.Text = _settings.AppWindowTitle;
        }

        LstLote.ItemsSource = _lote;
        IcGruposImpressao.ItemsSource = _printGroups;
        LstCursosConfig.ItemsSource = _coursesConfigObs;
    }

    private void FitWindowToWorkArea()
    {
        var wa = SystemParameters.WorkArea;
        if (wa.Width <= 0 || wa.Height <= 0) return;

        MinWidth = Math.Min(900, Math.Max(640, wa.Width - 24));
        MinHeight = Math.Min(540, Math.Max(460, wa.Height - 24));

        Width = Math.Min(1340, Math.Max(MinWidth, wa.Width - 32));
        Height = Math.Min(840, Math.Max(MinHeight, wa.Height - 32));

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = wa.Left + Math.Max(0, (wa.Width - Width) / 2.0);
        Top = wa.Top + Math.Max(0, (wa.Height - Height) / 2.0);

        // Em telas compactas ou com escala DPI alta (ex.: 1366×768 ou 1080p @ 150%), abre maximizado
        // mantendo a barra de título (Minimizar / Restaurar / Fechar) e a barra de tarefas 100% visíveis
        if (wa.Width <= 1360 || wa.Height <= 760)
            WindowState = WindowState.Maximized;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PopulateConfigUi();
        LoadPrinters();

        // Conecta ao PostgreSQL remoto se DATABASE_URL estiver configurado (senão usa SQLite local)
        await ConnectDatabaseAsync(silent: true);

        RefreshHistoryFilterDropdowns();
        RefreshHistoryView();
        UpdateHeaderCounters();

        if (!string.IsNullOrWhiteSpace(_settings.PlainToken) && !string.IsNullOrWhiteSpace(_settings.JacadBaseUrl))
        {
            bool connected = await LoadCoursesDropdownAsync();
            if (connected && _jacad.TotalCidadesEmCache == 0)
                await SyncLocalitiesAsync(silent: true);
        }
        else
        {
            SetJacadOfflineState("API JACAD não configurada (.env ou aba Configurações). Modo Manual liberado.");
            SetStatus("API JACAD não configurada — você pode usar o Modo Manual normalmente.");
        }
    }

    private async Task ConnectDatabaseAsync(bool silent = false)
    {
        var (ok, msg) = await _historyDb.ConfigureRemoteAsync(_settings.PlainDatabaseUrl);
        UpdateDbStatusBadges(msg);
        if (!silent)
            MessageBox.Show(msg, ok ? "PostgreSQL Remoto Conectado" : "Aviso — Banco de Dados",
                MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void UpdateDbStatusBadges(string? detailMsg = null)
    {
        if (_historyDb.IsRemoteActive)
        {
            BadgeDbStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 83, 45));
            TxtDbStatusHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 252, 231));
            TxtDbStatusHeader.Text = "● DB: PostgreSQL Remoto";
            TxtHistDbEngine.Text = "Motor ativo: PostgreSQL Remoto (+ backup SQLite local)";
        }
        else
        {
            BadgeDbStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 95));
            TxtDbStatusHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(226, 232, 240));
            TxtDbStatusHeader.Text = _historyDb.IsRemoteConfigured ? "⚠ DB: SQLite (Fallback)" : "● DB: SQLite Local";
            TxtHistDbEngine.Text = _historyDb.IsRemoteConfigured
                ? $"Motor ativo: SQLite Local (fallback — servidor indisponível: {_historyDb.LastRemoteError})"
                : "Motor ativo: SQLite Local";
        }

        TxtStatusDbConfig.Text = $"{detailMsg ?? TxtHistDbEngine.Text}\nCache local SQLite: {_historyDb.LocalDatabasePath}";
    }

    private void SetJacadOnlineState()
    {
        _isJacadOffline = false;
        BadgeJacadStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 83, 45));
        TxtJacadStatusHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 252, 231));
        TxtJacadStatusHeader.Text = "● JACAD Online";
        BannerJacadOffline.Visibility = Visibility.Collapsed;
    }

    private void SetJacadOfflineState(string? reason = null)
    {
        _isJacadOffline = true;
        BadgeJacadStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 83, 9));
        TxtJacadStatusHeader.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 243, 199));
        TxtJacadStatusHeader.Text = "⚠ JACAD Indisponível";
        BannerJacadOffline.Visibility = Visibility.Visible;

        TxtJacadOfflineDetalhe.Text = string.IsNullOrWhiteSpace(reason)
            ? "A API do JACAD não está disponível no momento. Você pode inserir os alunos manualmente — eles serão revisados, impressos e salvos no banco de dados normalmente."
            : $"A API do JACAD não está disponível ({reason}). Você pode inserir os alunos manualmente — eles serão revisados, impressos e salvos no banco de dados normalmente.";
    }

    private void SetBusy(bool busy, string? message = null)
    {
        _isBusy = busy;
        PbStatus.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BtnBuscar.IsEnabled = !busy;
        BtnAdicionarSelecionados.IsEnabled = !busy;
        BtnImportarOrganizar.IsEnabled = !busy;
        if (message != null) TxtStatusBar.Text = message;
    }

    private void SetStatus(string message) => TxtStatusBar.Text = message;

    private void UpdateHeaderCounters()
    {
        var stats = _historyDb.GetStats();
        _issuedNormalizedNames = _historyDb.GetAllIssuedNormalizedNames();

        TxtHistHeader.Text = $"Histórico: {stats.TotalRegistros}";
        TxtLoteHeader.Text = $"Lote: {_lote.Count} aluno(s)";
        BtnIrRevisao.Content = $"Ir para Revisão do Lote ({_lote.Count}) →";
        TxtRevisaoContagem.Text = $"{_lote.Count} aluno(s) no lote  •  {_lote.Count(a => a.TemPendencias)} com pendência(s)";

        int pend = _lote.Count(a => a.TemPendencias);
        TxtRevisaoAlerta.Text = _lote.Count == 0
            ? "Adicione alunos na aba 1 ou aba 4 para revisar."
            : pend > 0
                ? $"⚠ {pend} aluno(s) ainda têm campos em branco. Confira antes de imprimir."
                : "✓ Todos os alunos do lote estão completos e prontos para impressão!";

        var keys = new HashSet<string>(_lote.Select(a => a.ChaveUnica));
        foreach (var r in _lastSearchResults)
        {
            r.JaNoLote = keys.Contains(r.ChaveUnica);
            r.JaEmitidoHistorico = _issuedNormalizedNames.Contains(HistoryEntry.NormalizeForSearch(r.NomeFormatado));
        }
        GridResultados.Items.Refresh();
    }

    private async Task<bool> LoadCoursesDropdownAsync()
    {
        try
        {
            SetBusy(true, "Conectando à API do JACAD...");
            var cursos = await _jacad.GetCursosBaseAsync(_settings);
            var list = new List<JacadCursoBaseDto> { new() { IdCursoBase = 0, NomeImpressao = "Todos os cursos" } };
            list.AddRange(cursos);
            CmbFiltroCurso.ItemsSource = list;
            CmbFiltroCurso.SelectedIndex = 0;
            SetJacadOnlineState();
            SetBusy(false, $"Conectado ao JACAD ({cursos.Count} cursos carregados).");
            return true;
        }
        catch (Exception ex)
        {
            SetJacadOfflineState(ex.Message);
            SetBusy(false, "API do JACAD indisponível — você pode inserir alunos manualmente.");
            return false;
        }
    }

    private async Task SyncLocalitiesAsync(bool silent = false)
    {
        try
        {
            var progress = new Progress<string>(SetStatus);
            SetBusy(true, "Sincronizando cidades e estados do JACAD...");
            await _jacad.SyncLocalitiesCacheAsync(_settings, progress);
            TxtStatusJacadConfig.Text = $"Cache atualizado com {_jacad.TotalEstadosEmCache} estados e {_jacad.TotalCidadesEmCache:N0} cidades.";
            SetBusy(false, $"Cache sincronizado ({_jacad.TotalCidadesEmCache:N0} cidades).");
            if (!silent)
                MessageBox.Show($"Sincronização concluída!\n{_jacad.TotalEstadosEmCache} estados e {_jacad.TotalCidadesEmCache:N0} cidades salvos no cache local.",
                    "Cache Sincronizado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Erro ao sincronizar localidades: {ex.Message}");
            if (!silent) MessageBox.Show($"Erro ao sincronizar cidades/estados:\n{ex.Message}", "Erro JACAD", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnReconectarJacad_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        bool ok = await LoadCoursesDropdownAsync();
        if (ok)
        {
            MessageBox.Show("✓ Conexão com a API do JACAD restabelecida!", "JACAD Online", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else if (MessageBox.Show("A API do JACAD continua indisponível.\n\nDeseja inserir os dados dos alunos manualmente agora?",
                "API JACAD Indisponível", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            OpenManualEntryDialog(TxtBuscaAluno.Text?.Trim());
        }
    }

    private void BadgeJacadStatus_Click(object sender, MouseButtonEventArgs e) => BtnReconectarJacad_Click(sender, e);

    private void BadgeDbStatus_Click(object sender, MouseButtonEventArgs e)
    {
        MainTabs.SelectedItem = TabConfig;
        ConfigSubTabs.SelectedItem = SubTabDb;
    }

    private void BtnInserirManualAba1_Click(object sender, RoutedEventArgs e) => OpenManualEntryDialog(TxtBuscaAluno.Text?.Trim());

    private void OpenManualEntryDialog(string? initialName = null)
    {
        string? nameHint = (!string.IsNullOrWhiteSpace(initialName) && initialName.Any(char.IsLetter)) ? initialName : null;
        var dlg = new ManualDiplomaDialog(_settings, TxtProtocoloLotePrint.Text.Trim(), _isJacadOffline, nameHint) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.CreatedItems.Count == 0) return;

        DiplomaRecord? lastAdded = null;
        int savedInDb = 0;

        foreach (var item in dlg.CreatedItems)
        {
            _lote.Add(item.Record);
            lastAdded = item.Record;

            if (item.SalvarImediatamenteNoBanco)
            {
                var hist = HistoryEntry.FromDiplomaRecord(
                    item.Record,
                    tipoRegistro: item.TipoRegistro,
                    remessaProtocolo: item.Protocolo,
                    origemArquivo: _isJacadOffline ? "Cadastro Manual (API indisponível)" : "Cadastro Manual",
                    observacoes: item.Observacoes,
                    statusJacad: _isJacadOffline ? "Cadastro Manual (API offline)" : "Cadastro Manual");

                _historyDb.UpsertImportedEntry(hist);
                savedInDb++;
            }
        }

        var lastProto = dlg.CreatedItems.Last().Protocolo;
        if (!string.IsNullOrWhiteSpace(lastProto)) TxtProtocoloLotePrint.Text = lastProto;

        RefreshHistoryFilterDropdowns();
        RefreshHistoryView();
        UpdateHeaderCounters();

        MainTabs.SelectedItem = TabRevisao;
        if (lastAdded != null) LstLote.SelectedItem = lastAdded;

        SetStatus(savedInDb > 0
            ? $"✓ {dlg.CreatedItems.Count} aluno(s) inserido(s) manualmente e {savedInDb} salvo(s) no Banco ({_historyDb.ActiveEngineLabel})!"
            : $"✓ {dlg.CreatedItems.Count} aluno(s) inserido(s) manualmente no lote.");
    }

    // ==================== ABA 1: BUSCA ====================

    private async void BtnBuscar_Click(object sender, RoutedEventArgs e) => await ExecuteSearchAsync();
    private async void TxtBuscaAluno_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) await ExecuteSearchAsync(); }

    private async Task ExecuteSearchAsync()
    {
        if (_isBusy) return;
        var termo = TxtBuscaAluno.Text?.Trim();
        int? idCurso = (CmbFiltroCurso.SelectedItem as JacadCursoBaseDto)?.IdCursoBase;
        if (idCurso == 0) idCurso = null;
        string? status = (CmbFiltroStatus.SelectedItem as ComboBoxItem)?.Content?.ToString();

        if (string.IsNullOrWhiteSpace(termo) && !idCurso.HasValue)
        {
            MessageBox.Show("Informe parte do nome, RA ou CPF do aluno, ou selecione um Curso no filtro.", "Filtro de Busca", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            SetBusy(true, "Consultando alunos no JACAD...");
            var results = await _jacad.SearchStudentsAsync(_settings, termo, idCurso, status);
            var existingKeys = new HashSet<string>(_lote.Select(a => a.ChaveUnica));
            foreach (var r in results)
            {
                r.JaNoLote = existingKeys.Contains(r.ChaveUnica);
                r.JaEmitidoHistorico = _issuedNormalizedNames.Contains(HistoryEntry.NormalizeForSearch(r.NomeFormatado));
                r.Selecionado = false;
            }

            _lastSearchResults = results;
            GridResultados.ItemsSource = _lastSearchResults;
            SetJacadOnlineState();
            TxtResultadosResumo.Text = $"{results.Count} registro(s) encontrado(s). Marque os desejados ou dê duplo clique.";
            SetBusy(false, $"Busca concluída: {results.Count} registro(s).");
        }
        catch (Exception ex)
        {
            SetJacadOfflineState(ex.Message);
            SetBusy(false, "API do JACAD indisponível — modo manual liberado.");
            if (MessageBox.Show(
                $"A API do JACAD não está disponível no momento.\n\nDetalhe: {ex.Message}\n\n" +
                $"Deseja inserir os dados do aluno manualmente agora?\nEle será adicionado ao lote, impresso em 32,00 × 21,40 cm e salvo no Banco de Dados normalmente.",
                "API do JACAD Indisponível", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                OpenManualEntryDialog(termo);
            }
        }
    }

    private void BtnSelecionarTodosBusca_Click(object sender, RoutedEventArgs e) { foreach (var r in _lastSearchResults) r.Selecionado = true; GridResultados.Items.Refresh(); }
    private void BtnDesmarcarTodosBusca_Click(object sender, RoutedEventArgs e) { foreach (var r in _lastSearchResults) r.Selecionado = false; GridResultados.Items.Refresh(); }

    private async void BtnAdicionarSelecionados_Click(object sender, RoutedEventArgs e)
    {
        var selected = _lastSearchResults.Where(r => r.Selecionado).ToList();
        if (selected.Count == 0 && GridResultados.SelectedItem is JacadCursoIngressoDto single) selected.Add(single);
        if (selected.Count == 0)
        {
            MessageBox.Show("Marque ao menos um aluno na tabela para adicionar ao lote.", "Nenhum selecionado", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await AddStudentsToBatchAsync(selected);
    }

    private async void GridResultados_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!_isBusy && GridResultados.SelectedItem is JacadCursoIngressoDto item)
            await AddStudentsToBatchAsync([item]);
    }

    private async Task AddStudentsToBatchAsync(List<JacadCursoIngressoDto> items)
    {
        var existingKeys = new HashSet<string>(_lote.Select(a => a.ChaveUnica));
        var toFetch = items.Where(i => !existingKeys.Contains(i.ChaveUnica)).ToList();
        if (toFetch.Count == 0) { SetStatus("Os alunos selecionados já estão no lote."); return; }

        try
        {
            SetBusy(true, $"Carregando dados completos de {toFetch.Count} aluno(s)...");
            var progress = new Progress<string>(SetStatus);
            int added = 0;

            for (int i = 0; i < toFetch.Count; i++)
            {
                var item = toFetch[i];
                SetStatus($"Buscando perfil ({i + 1}/{toFetch.Count}): {item.NomeFormatado}...");
                var rec = await _jacad.BuildDiplomaRecordAsync(_settings, item, progress);
                _lote.Add(rec);
                item.Selecionado = false;
                added++;
                if (i + 1 < toFetch.Count) await Task.Delay(120);
            }

            UpdateHeaderCounters();
            SetBusy(false, $"{added} aluno(s) adicionado(s) ao lote!");
        }
        catch (Exception ex)
        {
            UpdateHeaderCounters();
            SetJacadOfflineState(ex.Message);
            SetBusy(false, "API do JACAD indisponível ao buscar perfil.");
            if (MessageBox.Show($"A API do JACAD não respondeu ({ex.Message}).\n\nDeseja inserir os dados manualmente agora?",
                "API JACAD Indisponível", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                OpenManualEntryDialog(toFetch.FirstOrDefault()?.NomeFormatado);
        }
    }

    private void BtnIrRevisao_Click(object sender, RoutedEventArgs e)
    {
        MainTabs.SelectedItem = TabRevisao;
        if (_lote.Count > 0 && LstLote.SelectedItem == null) LstLote.SelectedIndex = 0;
    }
    private void BadgeLote_Click(object sender, MouseButtonEventArgs e) => BtnIrRevisao_Click(sender, e);
    private void BadgeHistorico_Click(object sender, MouseButtonEventArgs e) => MainTabs.SelectedItem = TabHistorico;

    // ==================== ABA 2: REVISÃO ====================

    private DiplomaRecord? SelectedBatchStudent => LstLote.SelectedItem as DiplomaRecord;
    private void LstLote_SelectionChanged(object sender, SelectionChangedEventArgs e) => LoadStudentIntoReviewForm(SelectedBatchStudent);

    private void LoadStudentIntoReviewForm(DiplomaRecord? rec)
    {
        _loadingReviewFields = true;
        try
        {
            if (rec == null)
            {
                PanelEdicaoAluno.IsEnabled = false;
                TxtRaCpfEdit.Text = ""; ChkEdSegundaVia.IsChecked = false;
                EdNome.Text = ""; EdCurso.Text = ""; EdGrau.Text = ""; EdPTitulo.Text = ""; EdPronome.SelectedIndex = -1;
                EdPortador.Text = ""; EdRG.Text = ""; EdUF.Text = ""; EdEstado.Text = "";
                EdNascimento.Text = ""; EdConclusao.Text = ""; EdColacao.Text = ""; EdExpedicao.Text = "";
                ImgRevisaoPreview.Source = null;
                return;
            }

            PanelEdicaoAluno.IsEnabled = true;
            TxtRaCpfEdit.Text = $"RA: {(string.IsNullOrWhiteSpace(rec.RA) ? "—" : rec.RA)}  •  CPF: {(string.IsNullOrWhiteSpace(rec.CPF) ? "—" : rec.CPF)}  •  Natural: {(string.IsNullOrWhiteSpace(rec.NaturalidadeResumo) ? "—" : rec.NaturalidadeResumo)}";

            ChkEdSegundaVia.IsChecked = rec.SegundaVia;
            EdNome.Text = rec.Nome; EdCurso.Text = rec.Curso; EdGrau.Text = rec.Grau; EdPTitulo.Text = rec.PTitulo;
            EdPronome.SelectedIndex = rec.Pronome.Equals("a", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            EdPortador.Text = rec.Portador; EdRG.Text = rec.RG; EdUF.Text = rec.NaturalidadeUF; EdEstado.Text = rec.EstadoExtenso;
            EdNascimento.Text = rec.NascimentoExtenso; EdConclusao.Text = rec.ConclusaoExtenso; EdColacao.Text = rec.ColacaoExtenso; EdExpedicao.Text = rec.ExpedicaoExtenso;
        }
        finally { _loadingReviewFields = false; }
        RefreshReviewPreview();
    }

    private void ChkEdSegundaVia_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingReviewFields || SelectedBatchStudent is not DiplomaRecord rec) return;
        rec.SegundaVia = ChkEdSegundaVia.IsChecked == true;
        RefreshReviewPreview();
    }

    private void ReviewField_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loadingReviewFields || SelectedBatchStudent is not DiplomaRecord rec) return;
        rec.SetSilently(() =>
        {
            rec.Nome = EdNome.Text; rec.Curso = EdCurso.Text; rec.PTitulo = EdPTitulo.Text; rec.Portador = EdPortador.Text;
            rec.RG = EdRG.Text; rec.EstadoExtenso = EdEstado.Text; rec.NascimentoExtenso = EdNascimento.Text;
            rec.ConclusaoExtenso = EdConclusao.Text; rec.ColacaoExtenso = EdColacao.Text; rec.ExpedicaoExtenso = EdExpedicao.Text;
        });
        UpdateHeaderCounters();
        RefreshReviewPreview();
    }

    private void ReviewUf_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loadingReviewFields || SelectedBatchStudent is not DiplomaRecord rec) return;
        rec.NaturalidadeUF = EdUF.Text.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(rec.EstadoExtenso))
        {
            _loadingReviewFields = true; EdEstado.Text = rec.EstadoExtenso; _loadingReviewFields = false;
        }
        UpdateHeaderCounters();
        RefreshReviewPreview();
    }

    private void ReviewCombo_Changed(object sender, SelectionChangedEventArgs e) { if (!_loadingReviewFields && SelectedBatchStudent is DiplomaRecord rec) ApplyCombosToRecord(rec); }
    private void ReviewCombo_LostFocus(object sender, RoutedEventArgs e) { if (!_loadingReviewFields && SelectedBatchStudent is DiplomaRecord rec) ApplyCombosToRecord(rec); }

    private void ApplyCombosToRecord(DiplomaRecord rec)
    {
        rec.Grau = (EdGrau.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? EdGrau.Text;
        rec.Pronome = (EdPronome.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "o";
        _loadingReviewFields = true; EdPTitulo.Text = rec.PTitulo; EdPortador.Text = rec.Portador; _loadingReviewFields = false;
        UpdateHeaderCounters();
        RefreshReviewPreview();
    }

    private void PreviewMode_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) RefreshReviewPreview(); }

    private void RefreshReviewPreview()
    {
        if (SelectedBatchStudent is not DiplomaRecord rec) { ImgRevisaoPreview.Source = null; return; }
        try
        {
            bool guides = ChkPrevGuias.IsChecked == true;
            ImgRevisaoPreview.Source = RbPrevVerso.IsChecked == true
                ? _output.RenderVersoPreview(ResolveCourseMappingForRecord(rec), _settings, 120, guides)
                : _output.RenderFrontPreview(rec, _settings, 120, guides);
        }
        catch (Exception ex) { SetStatus($"Erro na pré-visualização: {ex.Message}"); }
    }

    private CourseMapping ResolveCourseMappingForRecord(DiplomaRecord rec) =>
        _settingsService.FindCourseMapping(_settings, rec.IdCursoJacad, rec.Curso, rec.Grau)
        ?? new CourseMapping { NomeDiploma = rec.Curso, GrauPadrao = rec.Grau, VersoCursoTitulo = rec.Curso, VersoGrauTitulo = rec.Grau, VersoPortarias = "(Portarias de verso não configuradas — configure em Configurações → Cursos & Versos.)" };

    private void BtnAmpliarPreview_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBatchStudent is not DiplomaRecord rec) return;
        bool isVerso = RbPrevVerso.IsChecked == true;
        var courseCfg = ResolveCourseMappingForRecord(rec);
        string title = isVerso
            ? $"Verso — {courseCfg.VersoCursoTitulo} ({courseCfg.VersoGrauTitulo}) — 32,00 × 21,40 cm"
            : $"Frente — {rec.Nome} {(rec.SegundaVia ? "[2ª VIA] " : "")}({rec.ChaveGrupoCurso}) — 32,00 × 21,40 cm";

        new PreviewZoomWindow(title, guides => isVerso
            ? _output.RenderVersoPreview(courseCfg, _settings, 180, guides)
            : _output.RenderFrontPreview(rec, _settings, 180, guides)) { Owner = this }.ShowDialog();
    }

    private async void BtnRecarregarAlunoJacad_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || SelectedBatchStudent is not DiplomaRecord rec) return;
        string query = !string.IsNullOrWhiteSpace(rec.RA) ? rec.RA : rec.Nome;
        if (string.IsNullOrWhiteSpace(query)) return;

        try
        {
            SetBusy(true, $"Recarregando {rec.Nome} no JACAD...");
            var found = await _jacad.SearchStudentsAsync(_settings, query, rec.IdCursoJacad);
            var match = found.FirstOrDefault(f => rec.IdAluno.HasValue && f.IdAluno == rec.IdAluno && (!rec.IdCursoJacad.HasValue || f.IdCurso == rec.IdCursoJacad)) ?? found.FirstOrDefault();
            if (match == null) { SetBusy(false, "Registro não encontrado no JACAD."); return; }

            bool keep2Via = rec.SegundaVia, keepDil = rec.EhDiligencia;
            var fresh = await _jacad.BuildDiplomaRecordAsync(_settings, match);
            fresh.SegundaVia = keep2Via; fresh.EhDiligencia = keepDil;
            int idx = _lote.IndexOf(rec);
            if (idx >= 0) { _lote[idx] = fresh; LstLote.SelectedIndex = idx; }
            SetJacadOnlineState();
            UpdateHeaderCounters();
            SetBusy(false, "Dados recarregados do JACAD.");
        }
        catch (Exception ex)
        {
            SetJacadOfflineState(ex.Message);
            SetBusy(false, "API do JACAD indisponível — continue editando manualmente.");
            MessageBox.Show($"A API do JACAD não está disponível ({ex.Message}).\nContinue editando os dados manualmente nesta tela.",
                "API JACAD Indisponível", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnAdicionarManual_Click(object sender, RoutedEventArgs e) => OpenManualEntryDialog();

    private void BtnRemoverAlunoLote_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBatchStudent is not DiplomaRecord rec) return;
        int idx = LstLote.SelectedIndex;
        _lote.Remove(rec);
        if (_lote.Count > 0) LstLote.SelectedIndex = Math.Min(idx, _lote.Count - 1);
        else LoadStudentIntoReviewForm(null);
        UpdateHeaderCounters();
    }

    private void BtnLimparLote_Click(object sender, RoutedEventArgs e)
    {
        if (_lote.Count == 0) return;
        if (MessageBox.Show($"Remover todos os {_lote.Count} alunos do lote atual?", "Limpar Lote", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _lote.Clear();
            LoadStudentIntoReviewForm(null);
            UpdateHeaderCounters();
        }
    }

    private void BtnAvancarImpressao_Click(object sender, RoutedEventArgs e)
    {
        if (_lote.Count == 0) { MessageBox.Show("Adicione ao menos um aluno ao lote.", "Lote vazio", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        int pend = _lote.Count(a => a.TemPendencias);
        if (pend > 0 && MessageBox.Show($"Existem {pend} aluno(s) com campos em branco.\nAvançar mesmo assim?", "Pendências", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        if (_lote.All(a => a.EhDiligencia))
        {
            CmbTipoLotePrint.SelectedIndex = 1;
            var fp = _lote.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a.ProtocoloRemessa))?.ProtocoloRemessa;
            if (!string.IsNullOrWhiteSpace(fp)) TxtProtocoloLotePrint.Text = fp;
        }
        else if (_lote.All(a => a.SegundaVia)) CmbTipoLotePrint.SelectedIndex = 2;

        MainTabs.SelectedItem = TabImpressao;
    }

    // ==================== ABA 3: IMPRESSÃO ====================

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || !ReferenceEquals(e.Source, MainTabs)) return;
        if (MainTabs.SelectedItem == TabRevisao)
        {
            if (_lote.Count > 0 && LstLote.SelectedItem == null) LstLote.SelectedIndex = 0;
            else RefreshReviewPreview();
        }
        else if (MainTabs.SelectedItem == TabImpressao)
        {
            RebuildPrintGroups();
            RefreshPrinterPrefsSummary();
        }
        else if (MainTabs.SelectedItem == TabHistorico) { RefreshHistoryFilterDropdowns(); RefreshHistoryView(); }
    }

    private void LoadPrinters()
    {
        var printers = _output.GetInstalledPrinters();
        CmbImpressora.ItemsSource = printers;
        string target = !string.IsNullOrWhiteSpace(_settings.ImpressoraPadrao) && printers.Contains(_settings.ImpressoraPadrao) ? _settings.ImpressoraPadrao : _output.GetDefaultPrinterName();
        if (!string.IsNullOrWhiteSpace(target) && printers.Contains(target)) CmbImpressora.SelectedItem = target;
        else if (printers.Count > 0) CmbImpressora.SelectedIndex = 0;
        RefreshPrinterPrefsSummary();
    }

    private void RefreshPrinterPrefsSummary()
    {
        if (TxtPrinterPrefsSummary == null) return;
        string p = SelectedPrinterName;
        TxtPrinterPrefsSummary.Text = string.IsNullOrWhiteSpace(p)
            ? "Selecione uma impressora para ver as preferências ativas."
            : $"🖨 Preferências ativas: {_output.GetActivePrinterPreferencesSummary(p)}";
        if (BtnResetPrefsImpressora != null)
            BtnResetPrefsImpressora.Visibility = _output.HasSessionPreferencesOverride(p) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnAtualizarImpressoras_Click(object sender, RoutedEventArgs e)
    {
        _output.ClearSessionPreferencesOverride(SelectedPrinterName);
        LoadPrinters();
        SetStatus("Lista de impressoras e preferências do Windows recarregadas.");
    }

    private void BtnPreferenciasImpressora_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SelectedPrinterName))
        {
            MessageBox.Show("Selecione uma impressora primeiro.", "Impressora", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (_output.OpenPrinterPreferencesDialog(hwnd, SelectedPrinterName))
            {
                RefreshPrinterPrefsSummary();
                SetStatus($"✓ Preferências atualizadas para {SelectedPrinterName}: {_output.GetActivePrinterPreferencesSummary(SelectedPrinterName)}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Não foi possível abrir as preferências da impressora:\n{ex.Message}", "Preferências", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnResetPrefsImpressora_Click(object sender, RoutedEventArgs e)
    {
        _output.ClearSessionPreferencesOverride(SelectedPrinterName);
        RefreshPrinterPrefsSummary();
        SetStatus($"Preferências de {SelectedPrinterName} sincronizadas novamente com o padrão do Windows.");
    }

    private void CmbImpressora_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbImpressora.SelectedItem is string p) _settings.ImpressoraPadrao = p;
        RefreshPrinterPrefsSummary();
    }
    private string SelectedPrinterName => CmbImpressora.SelectedItem as string ?? "";

    private void RebuildPrintGroups()
    {
        var prev = _printGroups.ToDictionary(g => g.ChaveGrupo, g => (g.FrenteImpressa, g.VersoImpresso));
        _printGroups.Clear();
        foreach (var g in _lote.GroupBy(a => a.ChaveGrupoCurso, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key))
        {
            var alunos = g.OrderBy(a => a.Nome).ToList();
            var first = alunos[0];
            var pg = new CoursePrintGroup
            {
                ChaveGrupo = first.ChaveGrupoCurso, CursoNome = first.Curso, Grau = first.Grau,
                CourseConfig = _settingsService.FindCourseMapping(_settings, first.IdCursoJacad, first.Curso, first.Grau),
                Alunos = alunos, CopiasVerso = alunos.Count
            };
            if (prev.TryGetValue(pg.ChaveGrupo, out var st)) { pg.FrenteImpressa = st.FrenteImpressa; pg.VersoImpresso = st.VersoImpresso; }
            _printGroups.Add(pg);
        }
        PanelSemGrupos.Visibility = _printGroups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RegisterBatchInHistoryIfEnabled(IEnumerable<DiplomaRecord> alunos, string origemArquivo = "")
    {
        if (ChkAutoRegistrarHistorico.IsChecked != true) return;
        string tipoGlobal = (CmbTipoLotePrint.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Remessa";
        string protoGlobal = string.IsNullOrWhiteSpace(TxtProtocoloLotePrint.Text) ? $"{tipoGlobal} {DateTime.Now:yyyy-MM-dd}" : TxtProtocoloLotePrint.Text.Trim();

        foreach (var a in alunos)
        {
            string tipo = a.EhDiligencia ? "Diligência" : (a.SegundaVia && tipoGlobal == "Remessa" ? "2ª Via" : tipoGlobal);
            string proto = !string.IsNullOrWhiteSpace(a.ProtocoloRemessa) && a.EhDiligencia ? a.ProtocoloRemessa : protoGlobal;
            _historyDb.UpsertImportedEntry(HistoryEntry.FromDiplomaRecord(a, tipo, proto, origemArquivo, a.MotivoDiligencia, a.CamposAlteradosJson, a.EhDiligencia ? "Pendente atualizar no JACAD" : "—"));
        }
        UpdateHeaderCounters();
        UpdateDbStatusBadges();
    }

    private void BtnImprimirFrentesGrupo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CoursePrintGroup group) return;
        if (string.IsNullOrWhiteSpace(SelectedPrinterName)) { MessageBox.Show("Selecione uma impressora.", "Impressora", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (group.TemPendencias && MessageBox.Show($"{group.QuantidadePendencias} aluno(s) têm campos em branco. Imprimir mesmo assim?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        string prefsDesc = _output.GetActivePrinterPreferencesSummary(SelectedPrinterName);
        if (MessageBox.Show($"Imprimir FRENTE de {group.QuantidadeAlunos} diploma(s) — {group.ChaveGrupo}\nImpressora: {SelectedPrinterName}\nPreferências: {prefsDesc}\nOrientação: Paisagem", "Passo 1 — Frentes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            SetBusy(true, $"Enviando {group.QuantidadeAlunos} frente(s) para {SelectedPrinterName}...");
            bool sent = _output.PrintFrontBatch(group.Alunos, _settings, SelectedPrinterName, $"Diplomas Frente - {group.ChaveGrupo}");
            if (!sent)
            {
                SetBusy(false, "Impressão cancelada pelo usuário.");
                return;
            }
            group.FrenteImpressa = true;
            RegisterBatchInHistoryIfEnabled(group.Alunos, $"Impresso em {SelectedPrinterName}");
            SetBusy(false, $"Frentes enviadas! Vire as {group.QuantidadeAlunos} folha(s) para o Passo 2 (Verso).");
            MessageBox.Show($"✓ {group.QuantidadeAlunos} frente(s) enviadas e registradas no Histórico ({_historyDb.ActiveEngineLabel})!\n\nVire as folhas e clique em \"Imprimir Verso ({group.CopiasVerso}x)\".", "Frentes Enviadas", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { SetBusy(false, "Erro ao imprimir."); MessageBox.Show($"Erro ao imprimir frentes:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnImprimirVersosGrupo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CoursePrintGroup group) return;
        if (string.IsNullOrWhiteSpace(SelectedPrinterName)) { MessageBox.Show("Selecione uma impressora.", "Impressora", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var cfgCourse = group.CourseConfig ?? new CourseMapping { NomeDiploma = group.CursoNome, GrauPadrao = group.Grau, VersoCursoTitulo = group.CursoNome, VersoGrauTitulo = group.Grau };
        if (string.IsNullOrWhiteSpace(cfgCourse.VersoPortarias) && MessageBox.Show($"O curso {group.ChaveGrupo} não possui Portarias de Verso configuradas. Imprimir mesmo assim?", "Aviso", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        string prefsDesc = _output.GetActivePrinterPreferencesSummary(SelectedPrinterName);
        if (MessageBox.Show($"Imprimir VERSO — {group.ChaveGrupo}\nCópias: {group.CopiasVerso}\nImpressora: {SelectedPrinterName}\nPreferências: {prefsDesc}", "Passo 2 — Versos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            SetBusy(true, $"Enviando {group.CopiasVerso} verso(s) para {SelectedPrinterName}...");
            bool sent = _output.PrintVerso(cfgCourse, _settings, SelectedPrinterName, group.CopiasVerso);
            if (!sent)
            {
                SetBusy(false, "Impressão cancelada pelo usuário.");
                return;
            }
            group.VersoImpresso = true;
            SetBusy(false, $"Versos ({group.CopiasVerso}x) enviados com sucesso!");
        }
        catch (Exception ex) { SetBusy(false, "Erro ao imprimir versos."); MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnPdfFrentesGrupo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CoursePrintGroup group) return;
        var dlg = new SaveFileDialog { Title = "Salvar PDF Frentes", Filter = "PDF (*.pdf)|*.pdf", FileName = $"Frentes_{BrazilianTextRules.SanitizeFileName(group.ChaveGrupo)}_{DateTime.Now:yyyyMMdd}.pdf", InitialDirectory = EnsureOutputFolder() };
        if (dlg.ShowDialog() != true) return;
        try { _output.ExportFrontBatchPdf(group.Alunos, _settings, dlg.FileName); RegisterBatchInHistoryIfEnabled(group.Alunos, dlg.FileName); OpenFileOrFolder(dlg.FileName); }
        catch (Exception ex) { MessageBox.Show($"Erro ao gerar PDF:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnPdfVersoGrupo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CoursePrintGroup group) return;
        var cfgCourse = group.CourseConfig ?? new CourseMapping { NomeDiploma = group.CursoNome, GrauPadrao = group.Grau, VersoCursoTitulo = group.CursoNome, VersoGrauTitulo = group.Grau };
        var dlg = new SaveFileDialog { Title = "Salvar PDF Verso", Filter = "PDF (*.pdf)|*.pdf", FileName = $"Verso_{BrazilianTextRules.SanitizeFileName(group.ChaveGrupo)}.pdf", InitialDirectory = EnsureOutputFolder() };
        if (dlg.ShowDialog() != true) return;
        try { _output.ExportVersoPdf(cfgCourse, _settings, dlg.FileName, 1); OpenFileOrFolder(dlg.FileName); }
        catch (Exception ex) { MessageBox.Show($"Erro ao gerar PDF:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnVerVersoGrupo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CoursePrintGroup group) return;
        var cfgCourse = group.CourseConfig ?? new CourseMapping { NomeDiploma = group.CursoNome, GrauPadrao = group.Grau, VersoCursoTitulo = group.CursoNome, VersoGrauTitulo = group.Grau, VersoPortarias = "(Sem portarias configuradas)" };
        new PreviewZoomWindow($"Verso — {group.ChaveGrupo}", guides => _output.RenderVersoPreview(cfgCourse, _settings, 180, guides)) { Owner = this }.ShowDialog();
    }

    private void BtnExportarTodosPdfsIndividuais_Click(object sender, RoutedEventArgs e)
    {
        if (_lote.Count == 0) return;
        try
        {
            string baseDir = EnsureOutputFolder();
            string proto = TxtProtocoloLotePrint.Text.Trim();
            string targetDir = string.IsNullOrWhiteSpace(proto) ? baseDir : Path.Combine(baseDir, BrazilianTextRules.SanitizeFileName(proto));
            var files = _output.ExportIndividualFrontPdfs(_lote, _settings, targetDir);
            RegisterBatchInHistoryIfEnabled(_lote, targetDir);
            MessageBox.Show($"✓ {files.Count} PDF(s) individuais gerados em:\n{targetDir}", "PDFs Exportados", MessageBoxButton.OK, MessageBoxImage.Information);
            OpenFileOrFolder(targetDir);
        }
        catch (Exception ex) { MessageBox.Show($"Erro:\n{ex.Message}", "Erro PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnAbrirPastaPdfs_Click(object sender, RoutedEventArgs e) => OpenFileOrFolder(EnsureOutputFolder());
    private void BtnVoltarBusca_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedItem = TabBusca;
    private string EnsureOutputFolder() { string d = string.IsNullOrWhiteSpace(_settings.PastaSaidaPdf) ? @"C:\Diplomas\PDFs" : _settings.PastaSaidaPdf; Directory.CreateDirectory(d); return d; }
    private static void OpenFileOrFolder(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }

    // ==================== ABA 4: HISTÓRICO ====================

    private void RefreshHistoryFilterDropdowns()
    {
        _loadingHistFilters = true;
        try
        {
            string? curRem = CmbHistRemessa.SelectedItem as string;
            string? curCurso = CmbHistCurso.SelectedItem as string;

            var remessas = new List<string> { "TODAS" };
            remessas.AddRange(_historyDb.GetDistinctRemessas());
            CmbHistRemessa.ItemsSource = remessas;
            CmbHistRemessa.SelectedItem = (curRem != null && remessas.Contains(curRem)) ? curRem : "TODAS";

            var cursos = new List<string> { "TODOS" };
            cursos.AddRange(_historyDb.GetDistinctCursos());
            CmbHistCurso.ItemsSource = cursos;
            CmbHistCurso.SelectedItem = (curCurso != null && cursos.Contains(curCurso)) ? curCurso : "TODOS";
        }
        finally { _loadingHistFilters = false; }
    }

    private void RefreshHistoryView()
    {
        var stats = _historyDb.GetStats();
        StatTotalRegistros.Text = stats.TotalRegistros.ToString("N0");
        StatAlunosUnicos.Text = stats.AlunosUnicos.ToString("N0");
        StatRemessas.Text = stats.TotalRemessas.ToString("N0");
        StatDiligencias.Text = stats.TotalDiligencias.ToString("N0");
        StatPendentesJacad.Text = stats.PendentesJacad.ToString("N0");

        var items = _historyDb.Query(
            TxtBuscaHistorico.Text?.Trim(),
            (CmbHistTipo.SelectedItem as ComboBoxItem)?.Content?.ToString(),
            CmbHistRemessa.SelectedItem as string,
            CmbHistCurso.SelectedItem as string);
        GridHistorico.ItemsSource = items;
        TxtHistResumoLista.Text = $"Exibindo {items.Count} de {stats.TotalRegistros} registro(s). Duplo clique para reemitir ou abrir como Diligência.";
        UpdateDbStatusBadges();
    }

    private void HistFilter_Changed(object sender, EventArgs e) { if (IsLoaded && !_loadingHistFilters) RefreshHistoryView(); }

    private async void BtnImportarOrganizar_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        string root = string.IsNullOrWhiteSpace(_settings.PastaHistoricoDiplomas) ? @"C:\Diplomas" : _settings.PastaHistoricoDiplomas;
        if (MessageBox.Show($"Analisar pastas e ZIPs em:\n{root}\n\n• Importará todos os diplomas para o banco ({_historyDb.ActiveEngineLabel}) sem duplicar.\n• Organizará pastas apenas para Diligências e Remessas com protocolo (Curso → Aluno).\n• Os ZIPs originais NÃO serão apagados.\n\nContinuar?",
                "Sincronizar & Organizar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            SetBusy(true, $"Analisando e organizando {root}...");
            var summary = await Task.Run(() => _organizer.ImportAndOrganize(root, true, new Progress<string>(SetStatus)));
            RefreshHistoryFilterDropdowns(); RefreshHistoryView(); UpdateHeaderCounters();
            SetBusy(false, $"Sincronização concluída: {summary.NovosRegistrosBanco} novos registros.");
            MessageBox.Show($"Concluído!\n\n• Arquivos analisados: {summary.ArquivosAnalisados}\n• Novos registros no banco: {summary.NovosRegistrosBanco}\n• Já existentes: {summary.JaExistentesBanco}\n• Remessas organizadas: {summary.PastasRemessaCriadas}\n• Diligências organizadas: {summary.PastasDiligenciaCriadas}\n• Arquivos organizados: {summary.ArquivosOrganizados}",
                "Sincronização Concluída", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { SetBusy(false, "Erro ao sincronizar."); MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void GridHistorico_MouseDoubleClick(object sender, MouseButtonEventArgs e) { if (GridHistorico.SelectedItem is HistoryEntry entry) _ = HandleOpenHistoryStudentAsync(entry); }
    private void BtnAbrirHistoricoSelecionado_Click(object sender, RoutedEventArgs e) { if (GridHistorico.SelectedItem is HistoryEntry entry) _ = HandleOpenHistoryStudentAsync(entry); }

    private async Task HandleOpenHistoryStudentAsync(HistoryEntry entry)
    {
        var resp = MessageBox.Show(
            $"Gerar novamente o diploma de:\n{entry.Nome} ({entry.CursoGrau})\nOrigem: {entry.RemessaProtocolo}\n\nEste pedido é uma DILIGÊNCIA?\n\n• SIM: editar dados corrigidos e enviar/registrar correção ao JACAD.\n• NÃO: recarregar modelo na Revisão (reimpressão ou 2ª Via).",
            "Reemitir / Diligência", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (resp == MessageBoxResult.Cancel) return;

        if (resp == MessageBoxResult.No)
        {
            var rec = entry.ToDiplomaRecord(false);
            _lote.Add(rec);
            UpdateHeaderCounters();
            MainTabs.SelectedItem = TabRevisao;
            LstLote.SelectedItem = rec;
            return;
        }

        var dlg = new DiligenciaDialog(entry, _jacad, _settings) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultRecord == null) return;

        var corrected = dlg.ResultRecord;
        var changes = dlg.Changes;
        string diffJson = changes.Count > 0 ? JsonSerializer.Serialize(changes) : "";
        string statusJacad = changes.Count > 0 ? "Pendente atualizar no JACAD" : "Sem alterações";

        if (dlg.ShouldSendToJacad && changes.Count > 0)
        {
            SetBusy(true, "Enviando correção de Diligência para o JACAD...");
            var (sentOk, jacadMsg) = await _jacad.SendDiligenciaCorrectionAsync(_settings, corrected, changes);
            SetBusy(false, sentOk ? "Correção enviada!" : "Diligência registrada.");
            if (sentOk) { statusJacad = "Enviado ao JACAD"; MessageBox.Show($"✓ {jacadMsg}", "JACAD Atualizado", MessageBoxButton.OK, MessageBoxImage.Information); }
            else
            {
                string report = BuildCorrectionSummaryText(corrected, changes, dlg.ProtocoloDiligencia, dlg.MotivoDiligencia);
                try { Clipboard.SetText(report); } catch { }
                MessageBox.Show($"{jacadMsg}\n\nResumo copiado:\n\n{report}", "Aviso — JACAD", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        _historyDb.InsertEntry(HistoryEntry.FromDiplomaRecord(corrected, "Diligência",
            string.IsNullOrWhiteSpace(dlg.ProtocoloDiligencia) ? "Diligência" : dlg.ProtocoloDiligencia,
            "Gerado via Diligência no App", dlg.MotivoDiligencia, diffJson, statusJacad, entry.Id));

        _lote.Add(corrected);
        RefreshHistoryFilterDropdowns(); RefreshHistoryView(); UpdateHeaderCounters();
        MainTabs.SelectedItem = TabRevisao;
        LstLote.SelectedItem = corrected;
    }

    private static string BuildCorrectionSummaryText(DiplomaRecord rec, List<FieldChangeItem> changes, string protocolo, string motivo)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"CORREÇÃO DE DILIGÊNCIA — {protocolo}");
        sb.AppendLine($"Aluno: {rec.Nome} | Curso: {rec.ChaveGrupoCurso}");
        if (!string.IsNullOrWhiteSpace(rec.RA) || !string.IsNullOrWhiteSpace(rec.CPF)) sb.AppendLine($"RA: {rec.RA} | CPF: {rec.CPF}");
        if (!string.IsNullOrWhiteSpace(motivo)) sb.AppendLine($"Motivo: {motivo}");
        sb.AppendLine("Alterações:");
        foreach (var c in changes) sb.AppendLine($"  • {c.Campo}: \"{c.ValorAnterior}\" → \"{c.ValorNovo}\"");
        return sb.ToString().TrimEnd();
    }

    private async void BtnValidarJacadHistorico_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || GridHistorico.SelectedItem is not HistoryEntry entry) return;
        try
        {
            SetBusy(true, $"Validando {entry.Nome} no JACAD...");
            var (synced, summary, _) = await _jacad.ValidateAgainstJacadAsync(_settings, entry);
            SetJacadOnlineState();
            if (synced) { _historyDb.UpdateJacadStatus(entry.Id, "✓ Validado no JACAD"); RefreshHistoryView(); UpdateHeaderCounters(); }
            SetBusy(false, synced ? "Validado!" : "Divergências encontradas.");
            MessageBox.Show(summary, synced ? "Validado no JACAD" : "Divergências", MessageBoxButton.OK, synced ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) { SetJacadOfflineState(ex.Message); SetBusy(false, "API JACAD indisponível."); MessageBox.Show($"API JACAD indisponível:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void BtnMarcarAtualizadoJacad_Click(object sender, RoutedEventArgs e)
    {
        if (GridHistorico.SelectedItem is not HistoryEntry entry) return;
        _historyDb.UpdateJacadStatus(entry.Id, "✓ Atualizado no JACAD");
        RefreshHistoryView(); UpdateHeaderCounters();
    }

    private void BtnCopiarCorrecoesHistorico_Click(object sender, RoutedEventArgs e)
    {
        if (GridHistorico.SelectedItem is not HistoryEntry entry) return;
        Clipboard.SetText($"Aluno: {entry.Nome} | Curso: {entry.CursoGrau} | Origem: {entry.RemessaProtocolo}\nRG: {entry.RG} | Nascimento: {entry.NascimentoExtenso} | Estado: {entry.EstadoExtenso}\nConclusão: {entry.ConclusaoExtenso} | Colação: {entry.ColacaoExtenso} | Expedição: {entry.ExpedicaoExtenso}\n{entry.ResumoAlteracoes}".Trim());
        SetStatus("Dados copiados.");
    }

    private void BtnAbrirPastaDiplomas_Click(object sender, RoutedEventArgs e)
    {
        string d = string.IsNullOrWhiteSpace(_settings.PastaHistoricoDiplomas) ? @"C:\Diplomas" : _settings.PastaHistoricoDiplomas;
        if (Directory.Exists(d)) OpenFileOrFolder(d);
    }

    private void BtnExcluirHistorico_Click(object sender, RoutedEventArgs e)
    {
        if (GridHistorico.SelectedItem is not HistoryEntry entry) return;
        if (MessageBox.Show($"Excluir do banco de dados o registro de:\n{entry.Nome} ({entry.RemessaProtocolo})?", "Excluir", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            _historyDb.DeleteEntry(entry.Id);
            RefreshHistoryFilterDropdowns(); RefreshHistoryView(); UpdateHeaderCounters();
        }
    }

    // ==================== ABA 5: CONFIGURAÇÕES ====================

    private void PopulateConfigUi()
    {
        CfgDatabaseUrl.Password = _settings.PlainDatabaseUrl;
        CfgJacadUrl.Text = _settings.JacadBaseUrl;
        CfgJacadToken.Password = _settings.PlainToken;
        CfgJacadUpdateUrl.Text = _settings.JacadUpdateEndpointUrl;

        CfgInstL1.Text = _settings.InstituicaoLinha1;
        CfgInstL2.Text = _settings.InstituicaoLinha2;
        CfgDiretoriaTexto.Text = _settings.DiretoriaTexto;
        CfgCidadeExp.Text = _settings.CidadeExpedicao;
        CfgSecNome.Text = _settings.SecretarioNome;
        CfgSecCargo.Text = _settings.SecretarioCargo;
        CfgDirNome.Text = _settings.DiretorNome;
        CfgDirCargo.Text = _settings.DiretorCargo;

        CfgVInst.Text = _settings.VersoInstituicaoNome;
        CfgVMant.Text = _settings.VersoMantenedora;
        CfgVCnpj.Text = _settings.VersoCnpj;
        CfgVRec1.Text = _settings.VersoRecredenciamentoLinha1;
        CfgVRec2.Text = _settings.VersoRecredenciamentoLinha2;

        CfgVRegTit.Text = _settings.VersoRegUniversidade;
        CfgVRegSub1.Text = _settings.VersoRegSub1;
        CfgVRegSub2.Text = _settings.VersoRegSub2;
        CfgVRegPro.Text = _settings.VersoRegProReitoria;
        CfgVRegRes.Text = _settings.VersoRegResolucao;
        CfgVRegCid.Text = _settings.VersoRegCidadeData;
        CfgVRegDir.Text = _settings.VersoRegDiretoraNome;
        CfgVRegCargo.Text = _settings.VersoRegDiretoraCargo;
        CfgVRegSetor.Text = _settings.VersoRegSetor;
        CfgVRegPort.Text = _settings.VersoRegPortaria;

        CfgFrenteOffX.Text = _settings.FrenteOffsetXMm.ToString("0.##", CultureInfo.InvariantCulture);
        CfgFrenteOffY.Text = _settings.FrenteOffsetYMm.ToString("0.##", CultureInfo.InvariantCulture);
        CfgVersoOffX.Text = _settings.VersoOffsetXMm.ToString("0.##", CultureInfo.InvariantCulture);
        CfgVersoOffY.Text = _settings.VersoOffsetYMm.ToString("0.##", CultureInfo.InvariantCulture);
        CfgPastaHistorico.Text = _settings.PastaHistoricoDiplomas;
        CfgPastaPdf.Text = _settings.PastaSaidaPdf;

        _coursesConfigObs.Clear();
        foreach (var c in _settings.Cursos) _coursesConfigObs.Add(c);
        if (_coursesConfigObs.Count > 0) LstCursosConfig.SelectedIndex = 0;

        if (_jacad.TotalCidadesEmCache > 0)
            TxtStatusJacadConfig.Text = $"Cache local ativo: {_jacad.TotalEstadosEmCache} estados e {_jacad.TotalCidadesEmCache:N0} cidades.";
    }

    private void ReadConfigUiIntoSettings()
    {
        _settings.PlainDatabaseUrl = CfgDatabaseUrl.Password.Trim();
        _settings.JacadBaseUrl = CfgJacadUrl.Text.Trim();
        _settings.PlainToken = CfgJacadToken.Password.Trim();
        _settings.JacadUpdateEndpointUrl = CfgJacadUpdateUrl.Text.Trim();

        _settings.InstituicaoLinha1 = CfgInstL1.Text.Trim();
        _settings.InstituicaoLinha2 = CfgInstL2.Text.Trim();
        _settings.DiretoriaTexto = CfgDiretoriaTexto.Text.Trim();
        _settings.CidadeExpedicao = CfgCidadeExp.Text.Trim();
        _settings.SecretarioNome = CfgSecNome.Text.Trim();
        _settings.SecretarioCargo = CfgSecCargo.Text.Trim();
        _settings.DiretorNome = CfgDirNome.Text.Trim();
        _settings.DiretorCargo = CfgDirCargo.Text.Trim();

        _settings.VersoInstituicaoNome = CfgVInst.Text.Trim();
        _settings.VersoMantenedora = CfgVMant.Text.Trim();
        _settings.VersoCnpj = CfgVCnpj.Text.Trim();
        _settings.VersoRecredenciamentoLinha1 = CfgVRec1.Text.Trim();
        _settings.VersoRecredenciamentoLinha2 = CfgVRec2.Text.Trim();

        _settings.VersoRegUniversidade = CfgVRegTit.Text.Trim();
        _settings.VersoRegSub1 = CfgVRegSub1.Text.Trim();
        _settings.VersoRegSub2 = CfgVRegSub2.Text.Trim();
        _settings.VersoRegProReitoria = CfgVRegPro.Text.Trim();
        _settings.VersoRegResolucao = CfgVRegRes.Text.Trim();
        _settings.VersoRegCidadeData = CfgVRegCid.Text.Trim();
        _settings.VersoRegDiretoraNome = CfgVRegDir.Text.Trim();
        _settings.VersoRegDiretoraCargo = CfgVRegCargo.Text.Trim();
        _settings.VersoRegSetor = CfgVRegSetor.Text.Trim();
        _settings.VersoRegPortaria = CfgVRegPort.Text.Trim();

        _settings.FrenteOffsetXMm = ParseDouble(CfgFrenteOffX.Text);
        _settings.FrenteOffsetYMm = ParseDouble(CfgFrenteOffY.Text);
        _settings.VersoOffsetXMm = ParseDouble(CfgVersoOffX.Text);
        _settings.VersoOffsetYMm = ParseDouble(CfgVersoOffY.Text);
        _settings.PastaHistoricoDiplomas = CfgPastaHistorico.Text.Trim();
        _settings.PastaSaidaPdf = CfgPastaPdf.Text.Trim();

        ApplySelectedCourseEdits();
        _settings.Cursos = _coursesConfigObs.ToList();
    }

    private static double ParseDouble(string text) =>
        double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0;

    private async void BtnSalvarConfig_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        _settingsService.Save(_settings);
        await ConnectDatabaseAsync(silent: true);
        RefreshReviewPreview();
        RebuildPrintGroups();
        RefreshHistoryFilterDropdowns();
        RefreshHistoryView();
        UpdateHeaderCounters();
        SetStatus("Configurações salvas com sucesso (credenciais protegidas via Windows DPAPI).");
        MessageBox.Show("Configurações salvas com sucesso!", "Configurações", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void BtnTestarDbRemoto_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        _settingsService.Save(_settings);
        SetBusy(true, "Testando conexão com PostgreSQL remoto...");
        await ConnectDatabaseAsync(silent: false);
        RefreshHistoryFilterDropdowns();
        RefreshHistoryView();
        UpdateHeaderCounters();
        SetBusy(false, _historyDb.ActiveEngineLabel);
    }

    private async void BtnMigrarLocalParaRemoto_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        _settingsService.Save(_settings);
        if (!_historyDb.IsRemoteActive)
            await ConnectDatabaseAsync(silent: true);

        if (!_historyDb.IsRemoteActive)
        {
            MessageBox.Show($"Conecte primeiro ao servidor PostgreSQL remoto antes de migrar.\n{_historyDb.LastRemoteError}", "Servidor Desconectado", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            SetBusy(true, "Enviando registros locais para o servidor PostgreSQL...");
            var (enviados, existentes) = await _historyDb.SyncLocalToRemoteAsync(new Progress<string>(SetStatus));
            RefreshHistoryFilterDropdowns(); RefreshHistoryView(); UpdateHeaderCounters();
            SetBusy(false, $"Migração concluída: {enviados} enviado(s), {existentes} já existia(m).");
            MessageBox.Show($"✓ Migração para o PostgreSQL remoto concluída!\n\n• Novos registros enviados: {enviados}\n• Já existentes no servidor (sem duplicar): {existentes}",
                "Migração Concluída", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { SetBusy(false, "Erro na migração."); MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void BtnBaixarRemotoParaLocal_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        if (!_historyDb.IsRemoteActive) await ConnectDatabaseAsync(silent: true);
        if (!_historyDb.IsRemoteActive) { MessageBox.Show("Servidor PostgreSQL remoto não está conectado.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        try
        {
            SetBusy(true, "Baixando backup do servidor PostgreSQL para o SQLite local...");
            var (baixados, existentes) = await _historyDb.PullRemoteToLocalAsync(new Progress<string>(SetStatus));
            SetBusy(false, $"Backup local atualizado ({baixados} novos).");
            MessageBox.Show($"✓ Cache local atualizado!\n\n• Novos registros baixados: {baixados}\n• Já existentes localmente: {existentes}", "Backup Atualizado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { SetBusy(false, "Erro ao baixar backup."); MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void BtnTestarConexao_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        _settingsService.Save(_settings);
        SetBusy(true, "Testando conexão com a API V3 do JACAD...");
        var (ok, msg) = await _jacad.TestConnectionAsync(_settings);
        SetBusy(false, msg);
        if (ok) { SetJacadOnlineState(); await LoadCoursesDropdownAsync(); MessageBox.Show(msg, "Conexão OK", MessageBoxButton.OK, MessageBoxImage.Information); }
        else { SetJacadOfflineState(msg); MessageBox.Show($"API do JACAD indisponível:\n\n{msg}\n\nVocê ainda pode usar o cadastro manual normalmente.", "API JACAD Indisponível", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void BtnSyncCidades_Click(object sender, RoutedEventArgs e) { ReadConfigUiIntoSettings(); _settingsService.Save(_settings); await SyncLocalitiesAsync(false); }

    private void LstCursosConfig_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstCursosConfig.SelectedItem is not CourseMapping c) { PanelCursoConfigEdicao.IsEnabled = false; return; }
        PanelCursoConfigEdicao.IsEnabled = true;
        CfgCurNome.Text = c.NomeDiploma; CfgCurGrau.Text = c.GrauPadrao; CfgCurIds.Text = c.JacadCursoIds;
        CfgCurVersoTitulo.Text = c.VersoCursoTitulo; CfgCurVersoGrau.Text = c.VersoGrauTitulo; CfgCurPortarias.Text = c.VersoPortarias;
    }

    private void ApplySelectedCourseEdits()
    {
        if (LstCursosConfig.SelectedItem is not CourseMapping c) return;
        c.NomeDiploma = CfgCurNome.Text.Trim(); c.GrauPadrao = CfgCurGrau.Text.Trim(); c.JacadCursoIds = CfgCurIds.Text.Trim();
        c.VersoCursoTitulo = CfgCurVersoTitulo.Text.Trim(); c.VersoGrauTitulo = CfgCurVersoGrau.Text.Trim(); c.VersoPortarias = CfgCurPortarias.Text.Trim();
        c.Chave = $"{c.NomeDiploma}|{c.GrauPadrao}";
    }

    private void BtnAplicarCursoConfig_Click(object sender, RoutedEventArgs e) { ApplySelectedCourseEdits(); LstCursosConfig.Items.Refresh(); SetStatus("Curso atualizado."); }

    private void BtnNovoCursoConfig_Click(object sender, RoutedEventArgs e)
    {
        var novo = new CourseMapping { Chave = "Novo Curso|Bacharelado", NomeDiploma = "Novo Curso", GrauPadrao = "Bacharelado", VersoCursoTitulo = "Novo Curso", VersoGrauTitulo = "Bacharelado" };
        _coursesConfigObs.Add(novo);
        LstCursosConfig.SelectedItem = novo;
    }

    private void BtnRemoverCursoConfig_Click(object sender, RoutedEventArgs e)
    {
        if (LstCursosConfig.SelectedItem is CourseMapping c && MessageBox.Show($"Remover '{c.NomeDiploma} ({c.GrauPadrao})'?", "Remover", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _coursesConfigObs.Remove(c);
    }

    private void BtnPreviewCursoConfig_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        if (LstCursosConfig.SelectedItem is not CourseMapping c) return;
        new PreviewZoomWindow($"Verso — {c.VersoCursoTitulo} ({c.VersoGrauTitulo})", guides => _output.RenderVersoPreview(c, _settings, 180, guides)) { Owner = this }.ShowDialog();
    }

    private void BtnImprimirTesteFrente_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        if (string.IsNullOrWhiteSpace(SelectedPrinterName)) { MessageBox.Show("Selecione uma impressora na aba 3.", "Impressora", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var sample = new DiplomaRecord();
        sample.SetSilently(() =>
        {
            sample.Nome = "Maria Exemplo da Silva";
            sample.Curso = "Direito";
            sample.Grau = "Bacharelado";
            sample.PTitulo = "Bacharela";
            sample.Pronome = "a";
            sample.Portador = "portadora";
            sample.EstadoExtenso = "do Paraná";
            sample.NascimentoExtenso = "15 de maio de 1998";
            sample.ConclusaoExtenso = "15 de dezembro de 2025";
            sample.ColacaoExtenso = "20 de dezembro de 2025";
            sample.ExpedicaoExtenso = "10 de janeiro de 2026";
            sample.RG = "00.000.000-0";
        });
        try { _output.PrintFrontBatch([sample], _settings, SelectedPrinterName, "Teste Calibração Frente 32x21.4cm"); SetStatus($"Teste Frente enviado para {SelectedPrinterName}."); }
        catch (Exception ex) { MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnImprimirTesteVerso_Click(object sender, RoutedEventArgs e)
    {
        ReadConfigUiIntoSettings();
        if (string.IsNullOrWhiteSpace(SelectedPrinterName)) { MessageBox.Show("Selecione uma impressora na aba 3.", "Impressora", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var sampleCourse = _settings.Cursos.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.VersoPortarias)) ?? AppSettings.CreateDefaultCourses()[0];
        try { _output.PrintVerso(sampleCourse, _settings, SelectedPrinterName, 1); SetStatus($"Teste Verso enviado para {SelectedPrinterName}."); }
        catch (Exception ex) { MessageBox.Show($"Erro:\n{ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
