using System.Diagnostics;
using System.IO.Compression;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class MainWindow : Window
{
    // This is a setup schema version, not the application version.
    // It is only changed when the first-start wizard data or flow changes.
    private const string CurrentSetupSchemaVersion = "2";

    private readonly ConfigService _configService = new();
    private readonly ProjectProfileService _projectService = new();
    private readonly SecretService _secrets = new();
    private readonly AssetService _assetService = new();
    private readonly AssetDependencyService _assetDependencyService = new();
    private readonly MapOverviewService _mapOverviewService = new();
    private readonly MapValidationService _mapValidationService = new();
    private readonly PatchBuilderService _patchBuilder = new();
    private readonly ToolchainService _toolchainService = new();
    private readonly ProjectScaffoldingService _scaffoldingService = new();
    private readonly ProjectValidationService _professionalValidationService = new();
    private readonly ReleaseService _releaseService = new();
    private readonly ReleaseReadinessService _releaseReadinessService = new();
    private readonly ProjectChangeTrackerService _changeTrackerService = new();
    private readonly RecoveryService _recoveryService = new();
    private readonly ProjectHealthService _healthService = new();
    private readonly DiagnosticService _diagnosticService = new();
    private readonly AiService _ai = new();
    private AppConfig _config = new();
    private readonly ObservableCollection<AssetItem> _assets = [];
    private readonly ObservableCollection<AssetDependencyIssue> _assetDependencyIssues = [];
    private readonly ObservableCollection<AssetDependencyLink> _assetDependencyLinks = [];
    private readonly ObservableCollection<MapSetSummary> _mapSets = [];
    private readonly ObservableCollection<MapTileInfo> _mapTiles = [];
    private readonly ObservableCollection<TaskViewModel> _tasks = [];
    private readonly ObservableCollection<CommandItem> _commands = [];
    private readonly ObservableCollection<ActivityItem> _activities = [];
    private readonly ObservableCollection<CheckItem> _checks = [];
    private readonly ObservableCollection<QuickLaunchItemViewModel> _quickLaunchItems = [];
    private readonly ObservableCollection<FileShortcutItem> _fileFavorites = [];
    private readonly ObservableCollection<FileShortcutItem> _fileRecentItems = [];
    private readonly Stack<string> _fileBackHistory = new();
    private readonly Stack<string> _fileForwardHistory = new();
    private string _fileCurrentDirectory = string.Empty;
    private bool _fileStatisticsDirty = true;
    private long _cachedFileFolderCount;
    private long _cachedFileCount;
    private long _cachedFileTotalSize;
    private readonly HashSet<string> _wikiFavorites = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _wikiRecentTopics = new();
    private readonly List<string> _wikiNavigationHistory = [];
    private int _wikiNavigationIndex = -1;
    private bool _wikiHistoryNavigation;
    private bool _wikiSectionNavigation;
    private string _wikiFilterMode = "all";
    private readonly ObservableCollection<ProjectProfile> _projects = [];
    private readonly ObservableCollection<ToolchainStatusItem> _toolchainItems = [];
    private readonly ObservableCollection<ValidationIssue> _professionalValidationIssues = [];
    private readonly ObservableCollection<WorkflowStage> _workflowStages = [];
    private readonly ObservableCollection<HealthCheckItem> _healthItems = [];
    private readonly ObservableCollection<CommandPaletteItem> _commandPaletteItems = [];
    private readonly List<CommandPaletteItem> _commandPaletteCatalog = [];
    private readonly DispatcherTimer _autoSaveTimer = new();
    private readonly List<ChatMessage> _chat = [];
    private readonly Dictionary<string, PatchProfile> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private string _selectedTreePath = string.Empty;
    private string _activePatchProfile = "Patch-Z";
    private string _contextPageKey = "Dashboard";
    private ProjectProfile _activeProject = new();
    private AssetDependencyReport? _assetDependencyReport;
    private MapScanResult? _mapScanResult;
    private MapSetSummary? _selectedMapSet;
    private bool _assetOperationRunning;
    private bool _switchingProject;
    private bool _uiReady;
    private bool _fullscreen;
    private bool _focusMode;
    private bool _sidebarCollapsed;
    private bool _sidebarCollapsedBeforeFocus;
    private bool _previousSessionWasUnclean;
    private bool _hasUnsavedChanges;
    private bool _suppressDirtyTracking;
    private bool _dirtyTrackingAttached;
    private CancellationTokenSource? _commandPaletteFileScanCancellation;
    private WindowState _previousWindowState;
    private WindowStyle _previousWindowStyle;

    public MainWindow()
    {
        App.WriteLog("MainWindow-Konstruktor gestartet.");

        // Während InitializeComponent können XAML-Ereignisse bereits ausgelöst
        // werden. _uiReady bleibt deshalb bis zum vollständigen Aufbau false.
        InitializeComponent();

        SourceInitialized += Window_SourceInitialized;
        Activated += Window_Activated;
        Deactivated += Window_Deactivated;

        App.WriteLog("MainWindow-XAML vollständig geladen.");

        Visibility = Visibility.Visible;
        SeedCommands();
        SeedChecks();

        CommandGrid.ItemsSource = _commands;
        DashboardCommandList.ItemsSource = _commands.Take(6).ToList();
        ActivityList.ItemsSource = _activities;
        AssistantCheckList.ItemsSource = _checks;
        AssetGrid.ItemsSource = _assets;
        DependencyIssueGrid.ItemsSource = _assetDependencyIssues;
        DependencyLinkList.ItemsSource = _assetDependencyLinks;
        MapSetCombo.ItemsSource = _mapSets;
        MapTileGrid.ItemsSource = _mapTiles;
        ToolchainGrid.ItemsSource = _toolchainItems;
        ValidationGrid.ItemsSource = _professionalValidationIssues;
        WorkflowStageList.ItemsSource = _workflowStages;
        HealthGrid.ItemsSource = _healthItems;
        CommandPaletteList.ItemsSource = _commandPaletteItems;
        UpdateAssetStatusText();
        DashboardAssetList.ItemsSource = _assets;
        FileFavoritesList.ItemsSource = _fileFavorites;
        FileRecentList.ItemsSource = _fileRecentItems;

        _uiReady = true;

        // Wiki-Themen werden dynamisch in der gewählten Sprache aufgebaut.
        RefreshWikiTopics();

        App.WriteLog("MainWindow-Konstruktor erfolgreich abgeschlossen.");
    }

    private static readonly Brush ActiveWindowBorderBrush = CreateFrozenBrush("#315A78");
    private static readonly Brush InactiveWindowBorderBrush = CreateFrozenBrush("#24324A");

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        SolidColorBrush brush = new((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyWindowFrameTheme(IsActive);
    }

    private void Window_Activated(object? sender, EventArgs e)
    {
        ApplyWindowFrameTheme(true);
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        ApplyWindowFrameTheme(false);
    }

    private void ApplyWindowFrameTheme(bool isActive)
    {
        try
        {
            Brush frameBrush = isActive
                ? ActiveWindowBorderBrush
                : InactiveWindowBorderBrush;

            WindowFrameBorder.BorderBrush = frameBrush;
            AppHeader.BorderBrush = frameBrush;

            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero)
                return;

            int darkMode = 1;
            DwmSetWindowAttribute(
                handle,
                DwmwaUseImmersiveDarkMode,
                ref darkMode,
                sizeof(int));

            int borderColor = ToColorRef(isActive ? "#315A78" : "#24324A");
            int captionColor = ToColorRef("#070B12");
            int textColor = ToColorRef("#E6EDF7");

            DwmSetWindowAttribute(
                handle,
                DwmwaBorderColor,
                ref borderColor,
                sizeof(int));
            DwmSetWindowAttribute(
                handle,
                DwmwaCaptionColor,
                ref captionColor,
                sizeof(int));
            DwmSetWindowAttribute(
                handle,
                DwmwaTextColor,
                ref textColor,
                sizeof(int));
        }
        catch (Exception ex)
        {
            App.WriteLog("Fensterrahmen-Thema konnte nicht angewendet werden.", ex);
        }
    }

    private static int ToColorRef(string hex)
    {
        Color color = (Color)ColorConverter.ConvertFromString(hex);
        return color.R | (color.G << 8) | (color.B << 16);
    }

    private void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        _suppressDirtyTracking = true;

        try
        {
            FooterStatusText.Text =
                "  ● " + T("Status.Initializing");
            SetActiveNav(DashboardNav);

            _config = _configService.Load();
            MigrateConfig();
            ReloadFileShortcutCollections();

            _previousSessionWasUnclean =
                _recoveryService.DetectPreviousUncleanSession();

            LoadProjectProfiles();
            _recoveryService.BeginSession(_activeProject.Id);

            LoadQuickLaunchItems();
            LoadConfigToUi();
            ApplyWorkspaceMode(_config.UiMode, save: false);
            ApplyDensity(_config.UiDensity, save: false);
            ApplySidebarState(_config.SidebarCollapsed, save: false);
            LoadProfessionalProjectUi();
            LoadTasks();
            RefreshCommandPaletteCatalog();

            bool setupRequired = RequiresSetup(_config);

            if (setupRequired)
            {
                bool isFirstSetup = !_config.SetupCompleted;

                App.WriteLog(
                    isFirstSetup
                        ? "Erster Start erkannt. Der Setup-Wizard wird geöffnet."
                        : "Eine ältere Setup-Konfiguration wurde erkannt. Der Setup-Wizard wird einmalig aktualisiert.");

                if (!ShowSetupWizard(firstRun: isFirstSetup))
                {
                    App.WriteLog(
                        "Der erforderliche Setup-Wizard wurde abgebrochen. PDS wird beendet und zeigt ihn beim nächsten Start erneut an.");

                    Dispatcher.BeginInvoke(
                        new Action(Close),
                        DispatcherPriority.Background);
                    return;
                }
            }

            ApplyDashboardLanguage();
            UpdateContextActionBar(DashboardPage);
            BuildPatchProfiles();
            RefreshFileTrees();
            RefreshBackups();
            RefreshStatusCards();
            RefreshWorkflowStages();
            RefreshReleaseHistory();
            RefreshProfessionalSummary();
            AddActivity(T("Activity.ProjectOpened"));

            InitializeAutoSave();

            FooterStatusText.Text =
                "  ● " + T("Status.InterfaceReady");

            _ = RunDeferredStartupTasksAsync();
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Fehler bei der Initialisierung des Hauptfensters.",
                ex);

            FooterStatusText.Text =
                "  ● " + T("Status.StartDefaults");

            MessageBox.Show(
                "Die Oberfläche wurde geöffnet, aber ein Teil der " +
                "Initialisierung ist fehlgeschlagen.\n\n" +
                ex.Message +
                "\n\nDas Programm bleibt geöffnet. Details stehen im Fehlerprotokoll.",
                "PDS – Initialisierungsfehler",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _suppressDirtyTracking = false;
        }
    }

    private async Task RunDeferredStartupTasksAsync()
    {
        try
        {
            await Task.Delay(150);

            await ScanToolchainInternalAsync(false);
            await RefreshServerStatusAsync();

            try
            {
                await IndexAssetsInternalAsync(false);
            }
            catch (Exception assetError)
            {
                App.WriteLog(
                    "Der automatische Asset-Index konnte nicht aufgebaut werden.",
                    assetError);

                AssetStatusText.Text =
                    " " + T("Status.IndexUnavailable");
            }

            RunHealthCheckInternal();
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Fehler bei den verzögerten Startaufgaben.",
                ex);
        }
        finally
        {
            FooterStatusText.Text =
                "  ● " + T("Status.Ready");
        }
    }

    private void Window_Closing(
        object? sender,
        System.ComponentModel.CancelEventArgs e)
    {
        if (!_config.AutoSaveEnabled &&
            _hasUnsavedChanges)
        {
            MessageBoxResult result = MessageBox.Show(
                T("Stability.UnsavedPrompt"),
                "PDS",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (result == MessageBoxResult.No)
            {
                _recoveryService.CompleteSession();
                return;
            }
        }

        try
        {
            RememberFilePreviewWidth();
            RememberDependencyDetailWidth();
            RememberMapTileDetailWidth();
            SaveApplicationState(createRecoverySnapshot: true);
            _config.LastSuccessfulShutdownAt = DateTime.Now;
            _configService.Save(_config);
        }
        finally
        {
            _autoSaveTimer.Stop();
            _recoveryService.CompleteSession();
        }
    }

    private void MigrateConfig()
    {
        _config.GeminiModel ??= "gemini-flash-latest";
        _config.Tasks ??= [];
        _config.CommandPaletteRecentIds ??= [];
        _config.FileFavoritePaths ??= [];
        _config.FileRecentPaths ??= [];
        _config.UiMode = string.IsNullOrWhiteSpace(_config.UiMode) ? "Standard" : _config.UiMode;
        _config.UiDensity = string.IsNullOrWhiteSpace(_config.UiDensity) ? "Comfortable" : _config.UiDensity;
        _config.SetupVersion ??= string.Empty;
        _config.MapRoot = string.IsNullOrWhiteSpace(_config.MapRoot)
            ? _config.AssetRoot
            : _config.MapRoot.Trim();
        _config.AutoSaveIntervalSeconds =
            _config.AutoSaveIntervalSeconds is >= 15 and <= 300
                ? _config.AutoSaveIntervalSeconds
                : 45;
        _config.FilePreviewWidth = NormalizePanelWidth(_config.FilePreviewWidth, 300, 900, 620);
        _config.DependencyDetailWidth = NormalizePanelWidth(_config.DependencyDetailWidth, 300, 650, 390);
        _config.MapTileDetailWidth = NormalizePanelWidth(_config.MapTileDetailWidth, 300, 600, 365);

        if (_config.GeminiModel.StartsWith(
                "gemini-2.",
                StringComparison.OrdinalIgnoreCase) ||
            _config.GeminiModel.Contains(
                "3.6",
                StringComparison.OrdinalIgnoreCase))
        {
            _config.GeminiModel = "gemini-flash-latest";
        }
    }

    private string T(string key) => Localization.T(_config.Language, key);

    private string SelectedLanguageCode
    {
        get
        {
            RadioButton? selected =
                new[]
                {
                    LanguageGerman,
                    LanguageEnglish,
                    LanguageFrench,
                    LanguageRussian
                }
                .FirstOrDefault(button => button.IsChecked == true);

            return Localization.Normalize(selected?.Tag?.ToString());
        }
    }

    private void SelectLanguage(string language)
    {
        string code = Localization.Normalize(language);

        LanguageGerman.IsChecked = code == "de";
        LanguageEnglish.IsChecked = code == "en";
        LanguageFrench.IsChecked = code == "fr";
        LanguageRussian.IsChecked = code == "ru";
    }

    private void LanguageChoice_Checked(
        object sender,
        RoutedEventArgs e)
    {
        if (!_uiReady || sender is not RadioButton radioButton)
            return;

        _config.Language =
            Localization.Normalize(radioButton.Tag?.ToString());

        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        Localization.Apply(this, _config.Language);

        if (AssetGrid.Columns.Count >= 5)
        {
            AssetGrid.Columns[0].Header = T("Assets.Column.Name");
            AssetGrid.Columns[1].Header = T("Assets.Column.Type");
            AssetGrid.Columns[2].Header = T("Assets.Column.Size");
            AssetGrid.Columns[3].Header = T("Assets.Column.Modified");
            AssetGrid.Columns[4].Header = T("Assets.Column.Path");
        }

        if (DependencyIssueGrid.Columns.Count >= 6)
        {
            DependencyIssueGrid.Columns[0].Header =
                T("Assets.Dependency.Column.Status");
            DependencyIssueGrid.Columns[1].Header =
                T("Assets.Dependency.Column.Severity");
            DependencyIssueGrid.Columns[2].Header =
                T("Assets.Dependency.Column.Kind");
            DependencyIssueGrid.Columns[3].Header =
                T("Assets.Dependency.Column.Asset");
            DependencyIssueGrid.Columns[4].Header =
                T("Assets.Dependency.Column.Details");
            DependencyIssueGrid.Columns[5].Header =
                T("Assets.Dependency.Column.Action");
        }

        if (CommandGrid.Columns.Count >= 3)
        {
            CommandGrid.Columns[0].Header = T("Commands.Column.Category");
            CommandGrid.Columns[1].Header = T("Commands.Column.Command");
            CommandGrid.Columns[2].Header = T("Commands.Column.Description");
        }

        if (ToolchainGrid.Columns.Count >= 7)
        {
            ToolchainGrid.Columns[0].Header = T("Hub.Column.Status");
            ToolchainGrid.Columns[1].Header = T("Hub.Column.Tool");
            ToolchainGrid.Columns[2].Header = T("Hub.Column.Category");
            ToolchainGrid.Columns[3].Header = T("Hub.Column.Requirement");
            ToolchainGrid.Columns[4].Header = T("Hub.Column.Version");
            ToolchainGrid.Columns[5].Header = T("Hub.Column.Path");
            ToolchainGrid.Columns[6].Header = T("Hub.Column.Purpose");
        }

        if (ValidationGrid.Columns.Count >= 6)
        {
            ValidationGrid.Columns[0].Header = T("Hub.Column.Status");
            ValidationGrid.Columns[1].Header = T("Hub.Column.Severity");
            ValidationGrid.Columns[2].Header = T("Hub.Column.Category");
            ValidationGrid.Columns[3].Header = T("Hub.Column.Check");
            ValidationGrid.Columns[4].Header = T("Hub.Column.Details");
            ValidationGrid.Columns[5].Header = T("Hub.Column.Path");
        }

        if (HealthGrid.Columns.Count >= 5)
        {
            HealthGrid.Columns[0].Header = T("Stability.Column.Status");
            HealthGrid.Columns[1].Header = T("Stability.Column.Area");
            HealthGrid.Columns[2].Header = T("Stability.Column.Check");
            HealthGrid.Columns[3].Header = T("Stability.Column.Details");
            HealthGrid.Columns[4].Header = T("Stability.Column.Path");
        }

        UpdateAssetStatusText();
        ApplyDashboardLanguage();
        RefreshQuickLaunchPresentation();
        RefreshWikiTopics();
        RefreshWorkflowStages();
        RefreshProfessionalSummary();
        RefreshCommandPaletteCatalog();

        if (_config.SetupCompleted)
            RunHealthCheckInternal();

        FooterStatusText.Text = "  ● " + T("Common.Ready");
    }

    private void UpdateAssetStatusText()
    {
        if (AssetStatusCountText is null ||
            AssetStatusText is null)
        {
            return;
        }

        AssetStatusCountText.Text = _assets.Count.ToString("N0");
        AssetStatusText.Text = " " + T("Assets.Indexed");
    }

    private void ApplyDashboardLanguage()
    {
        if (!_uiReady) return;
        DashboardCheckButton.ToolTip = T("Dashboard.CheckNow");
        DashboardAiButton.ToolTip = T("Dashboard.OpenAi");
        RefreshStatusCards();
        TranslateDefaultTasks();
        TranslateChecks();
        RebuildCommands();
        DashboardTaskList.Items.Refresh();
        FullTaskList.Items.Refresh();
        AssistantCheckList.Items.Refresh();
        ActivityList.Items.Refresh();
        UpdateDashboardAssetCount();
    }

    private void UpdateDashboardAssetCount()
    {
        int visible = Math.Min(4, _assets.Count);
        DashboardAssetCount.Text = _assets.Count == 0
            ? $"0 {T("Assets.Indexed")}" : $"1 - {visible} / {_assets.Count:N0} {T("Assets.Indexed")}";
    }

    private void TranslateDefaultTasks()
    {
        string[] keys = ["Task.City", "Task.Castle", "Task.Loading", "Task.Patch", "Task.Npcs", "Task.Polish"];
        foreach (TaskViewModel task in _tasks)
        {
            foreach (string key in keys)
            {
                if (!Localization.IsAnyTranslation(task.Title, key)) continue;
                task.Title = T(key);
                break;
            }
        }
    }

    private void TranslateChecks()
    {
        string[] keys = ["Check.Folders", "Check.MissingAssets", "Check.Duplicates", "Check.InvalidTextures", "Check.MpqPaths", "Check.Ready"];
        for (int index = 0; index < _checks.Count && index < keys.Length; index++)
            _checks[index].Name = T(keys[index]);
    }

    private void RebuildCommands()
    {
        _commands.Clear();
        SeedCommands();
        CommandGrid.ItemsSource = _commands;
        DashboardCommandList.ItemsSource = _commands.Take(6).ToList();
        CommandGrid.Items.Refresh();
        DashboardCommandList.Items.Refresh();
    }

    #region Window chrome/navigation
    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) ToggleMaximize(); else DragMove(); }
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private FrameworkElement[] Pages => [DashboardPage, FilesPage, AssetsPage, MappingPage, PatchPage, BackupsPage, TasksPage, CommandsPage, WikiPage, ModdingHubPage, OrganizePage, AiPage, SettingsPage];
    private Button[] NavButtons => [DashboardNav, FilesNav, AssetsNav, MappingNav, PatchNav, BackupsNav, TasksNav, CommandsNav, WikiNav, ModdingHubNav, SettingsNav, NewNav, OrganizeNav, DisplayNav, MoreNav];

    private void SetActiveNav(Button? activeButton)
    {
        foreach (Button nav in NavButtons) nav.Tag = null;
        if (activeButton is not null) activeButton.Tag = "Active";
    }
    private void ShowPage(FrameworkElement page, string status, Button? activeButton = null)
    {
        foreach (FrameworkElement p in Pages) p.Visibility = Visibility.Collapsed;
        page.Visibility = Visibility.Visible;
        SetActiveNav(activeButton);
        if (ReferenceEquals(activeButton, ModdingHubNav) ||
            ReferenceEquals(activeButton, OrganizeNav) ||
            ReferenceEquals(activeButton, SettingsNav))
        {
            AdvancedNavigationExpander.IsExpanded = true;
        }
        CurrentPageTitleText.Text = status;
        CurrentPageContextText.Text = $"{_activeProject.Name}  •  {_activeProject.WowVersion}  •  {_activeProject.CoreType}  •  {_activeProject.ProjectRoot}";
        UpdateContextActionBar(page);
        FooterStatusText.Text = "  ● " + status;
    }
    private void DashboardNav_Click(object sender, RoutedEventArgs e) => ShowPage(DashboardPage, T("Nav.Dashboard"), DashboardNav);
    private void FilesNav_Click(object sender, RoutedEventArgs e) => ShowPage(FilesPage, T("Nav.Files"), FilesNav);
    private void AssetsNav_Click(object sender, RoutedEventArgs e)
    {
        UpdateAssetRootPresentation();
        ShowPage(AssetsPage, T("Nav.Assets"), AssetsNav);
    }
    private void MappingNav_Click(object sender, RoutedEventArgs e)
    {
        RefreshMapOverviewPresentation();
        ShowPage(MappingPage, T("Nav.Mapping"), MappingNav);
    }
    private void PatchNav_Click(object sender, RoutedEventArgs e) { SyncPatchFields(true); ShowPage(PatchPage, T("Nav.Patch"), PatchNav); }
    private void BackupsNav_Click(object sender, RoutedEventArgs e) { RefreshBackups(); ShowPage(BackupsPage, T("Nav.Backups"), BackupsNav); }
    private void TasksNav_Click(object sender, RoutedEventArgs e) => ShowPage(TasksPage, T("Nav.Tasks"), TasksNav);
    private void CommandsNav_Click(object sender, RoutedEventArgs e) => ShowPage(CommandsPage, T("Nav.Commands"), CommandsNav);
    private void WikiNav_Click(object sender, RoutedEventArgs e) => ShowPage(WikiPage, T("Nav.Wiki"), WikiNav);
    private void ModdingHubNav_Click(object sender, RoutedEventArgs e)
    {
        LoadProfessionalProjectUi();
        RefreshWorkflowStages();
        RefreshReleaseHistory();
        RefreshProfessionalSummary();
        RunHealthCheckInternal();
        ShowPage(ModdingHubPage, T("Nav.ModdingHub"), ModdingHubNav);
    }
    private void SettingsNav_Click(object sender, RoutedEventArgs e) => ShowPage(SettingsPage, T("Nav.Settings"), SettingsNav);
    private void OrganizeNav_Click(object sender, RoutedEventArgs e) => ShowPage(OrganizePage, T("Nav.Organize"), OrganizeNav);
    private void AiNav_Click(object sender, RoutedEventArgs e) => ShowPage(AiPage, "KI-Assistent", MoreNav);
    private static void OpenContext(Button button) { if (button.ContextMenu is null) return; button.ContextMenu.PlacementTarget = button; button.ContextMenu.IsOpen = true; }
    private void NewMenu_Click(object sender, RoutedEventArgs e) => OpenContext((Button)sender);
    private void DisplayMenu_Click(object sender, RoutedEventArgs e) => OpenContext((Button)sender);
    private void MoreMenu_Click(object sender, RoutedEventArgs e) => OpenContext((Button)sender);
    private void ToggleQuickLaunch_Click(object sender, RoutedEventArgs e) => QuickLaunchToolsExpander.IsExpanded = !QuickLaunchToolsExpander.IsExpanded;
    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) => ApplySidebarState(!_sidebarCollapsed, save: true);
    private void ToggleFocusMode_Click(object sender, RoutedEventArgs e) => ApplyFocusMode(!_focusMode);
    private void AssetMoreActions_Click(object sender, RoutedEventArgs e) => OpenContext((Button)sender);
    private void MappingMoreActions_Click(object sender, RoutedEventArgs e) => OpenContext((Button)sender);

    private void UpdateContextActionBar(FrameworkElement page)
    {
        ContextPrimaryActionButton.Visibility = Visibility.Visible;
        ContextMoreActionsButton.Visibility = Visibility.Visible;

        if (ReferenceEquals(page, DashboardPage))
        {
            _contextPageKey = "Dashboard";
            ContextPrimaryActionButton.Content = T("Dashboard.Refresh");
        }
        else if (ReferenceEquals(page, FilesPage))
        {
            _contextPageKey = "Files";
            ContextPrimaryActionButton.Content = T("Dashboard.Refresh");
        }
        else if (ReferenceEquals(page, AssetsPage))
        {
            _contextPageKey = "Assets";
            ContextPrimaryActionButton.Content = T("Assets.BuildIndex");
        }
        else if (ReferenceEquals(page, MappingPage))
        {
            _contextPageKey = "Mapping";
            ContextPrimaryActionButton.Content = T("Mapping.Scan");
        }
        else if (ReferenceEquals(page, PatchPage))
        {
            _contextPageKey = "Patch";
            ContextPrimaryActionButton.Content = "BUILD PATCH";
        }
        else if (ReferenceEquals(page, BackupsPage))
        {
            _contextPageKey = "Backups";
            ContextPrimaryActionButton.Content = "CREATE BACKUP";
        }
        else if (ReferenceEquals(page, TasksPage))
        {
            _contextPageKey = "Tasks";
            ContextPrimaryActionButton.Content = T("Dashboard.NewTask");
        }
        else if (ReferenceEquals(page, CommandsPage))
        {
            _contextPageKey = "Commands";
            ContextPrimaryActionButton.Content = "EXPORT TXT";
        }
        else if (ReferenceEquals(page, ModdingHubPage))
        {
            _contextPageKey = "ModdingHub";
            ContextPrimaryActionButton.Content = T("Pipeline.Open");
        }
        else if (ReferenceEquals(page, SettingsPage))
        {
            _contextPageKey = "Settings";
            ContextPrimaryActionButton.Content = T("Settings.Save");
        }
        else if (ReferenceEquals(page, OrganizePage))
        {
            _contextPageKey = "Organize";
            ContextPrimaryActionButton.Content = "ANALYZE TYPES";
        }
        else
        {
            _contextPageKey = "None";
            ContextPrimaryActionButton.Visibility = Visibility.Collapsed;
            ContextMoreActionsButton.Visibility = Visibility.Collapsed;
        }
    }

    private void ContextPrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        switch (_contextPageKey)
        {
            case "Dashboard":
                RefreshStatusCards();
                RefreshBackups();
                FooterStatusText.Text = "  ● Dashboard refreshed";
                break;
            case "Files":
                RefreshFiles_Click(sender, e);
                break;
            case "Assets":
                IndexAssets_Click(sender, e);
                break;
            case "Mapping":
                ScanMaps_Click(sender, e);
                break;
            case "Patch":
                BuildPatch_Click(sender, e);
                break;
            case "Backups":
                CreateBackup_Click(sender, e);
                break;
            case "Tasks":
                NewTaskMenu_Click(sender, e);
                break;
            case "Commands":
                ExportCommands_Click(sender, e);
                break;
            case "ModdingHub":
                OpenModdingPipeline_Click(sender, e);
                break;
            case "Settings":
                SaveSettings_Click(sender, e);
                break;
            case "Organize":
                AnalyzeTypes_Click(sender, e);
                break;
        }
    }

    private static MenuItem CreateContextAction(string header, RoutedEventHandler handler)
    {
        string glyph = header.ToLowerInvariant() switch
        {
            var text when text.Contains("folder") || text.Contains("explorer") => "▱",
            var text when text.Contains("backup") || text.Contains("restore") => "▤",
            var text when text.Contains("setting") || text.Contains("setup") => "⚙",
            var text when text.Contains("export") => "⇧",
            var text when text.Contains("refresh") || text.Contains("scan") => "↻",
            var text when text.Contains("delete") => "×",
            var text when text.Contains("validate") || text.Contains("check") || text.Contains("health") => "✓",
            var text when text.Contains("new file") => "＋",
            var text when text.Contains("new folder") => "▱",
            var text when text.Contains("open") => "↗",
            _ => "›"
        };

        TextBlock icon = new()
        {
            Text = glyph,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        MenuItem item = new() { Header = header, Icon = icon };
        item.Click += handler;
        return item;
    }

    private void ContextMoreActions_Click(object sender, RoutedEventArgs e)
    {
        ContextMenu menu = new()
        {
            PlacementTarget = ContextMoreActionsButton,
            Placement = PlacementMode.Bottom
        };

        void Add(string header, RoutedEventHandler handler) =>
            menu.Items.Add(CreateContextAction(header, handler));

        void Separator() => menu.Items.Add(new Separator());

        switch (_contextPageKey)
        {
            case "Dashboard":
                Add("Open project folder", OpenProject_Click);
                Add("Open backups", OpenBackups_Click);
                Separator();
                Add("Open settings", SettingsNav_Click);
                break;
            case "Files":
                Add("New folder", NewFolder_Click);
                Add("New file", NewFile_Click);
                Separator();
                Add("Open project in Explorer", OpenProject_Click);
                Add("Open selected item", OpenSelectedInExplorer_Click);
                break;
            case "Assets":
                Add("Analyze dependencies", AnalyzeDependencies_Click);
                Add("Select asset folder", SelectAssetFolder_Click);
                Separator();
                Add("Find duplicates", FindDuplicates_Click);
                Add("Export CSV", ExportAssets_Click);
                break;
            case "Mapping":
                Add("Validate selected map", ValidateSelectedMap_Click);
                Add("Select map folder", BrowseMapRoot_Click);
                Add("Open map folder", OpenSelectedMapFolder_Click);
                Separator();
                Add("Export CSV", ExportMapCsv_Click);
                Add("Export JSON", ExportMapJson_Click);
                break;
            case "Patch":
                Add("Open patch folder", OpenPatchFolder_Click);
                break;
            case "Backups":
                Add("Refresh backups", RefreshBackups_Click);
                Add("Open backup folder", OpenBackups_Click);
                Add("Restore selected backup", RestoreBackup_Click);
                break;
            case "Tasks":
                Add("Delete completed tasks", DeleteCompletedTasks_Click);
                break;
            case "Commands":
                Add("Export command library", ExportCommands_Click);
                break;
            case "ModdingHub":
                Add("Open Client Deployment", OpenClientDeployment_Click);
                Add("Open Health Center", OpenProjectHealthCenter_Click);
                Add("Run full validation", RunFullValidation_Click);
                Separator();
                Add("Check release readiness", OpenReleaseReadiness_Click);
                break;
            case "Settings":
                Add("Open Setup Wizard", OpenSetupWizard_Click);
                break;
            case "Organize":
                Add("Find empty folders", FindEmptyFolders_Click);
                Add("Create project structure", CreateStructure_Click);
                break;
        }

        if (menu.Items.Count == 0)
            return;

        ContextMoreActionsButton.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private void SetStandardWorkspace_Click(object sender, RoutedEventArgs e) => ApplyWorkspaceMode("Standard", save: true);
    private void SetAdvancedWorkspace_Click(object sender, RoutedEventArgs e) => ApplyWorkspaceMode("Advanced", save: true);
    private void SetComfortableDensity_Click(object sender, RoutedEventArgs e) => ApplyDensity("Comfortable", save: true);
    private void SetCompactDensity_Click(object sender, RoutedEventArgs e) => ApplyDensity("Compact", save: true);

    private Button[] SidebarNavigationButtons =>
    [
        DashboardNav, FilesNav, AssetsNav, MappingNav, PatchNav,
        BackupsNav, TasksNav, CommandsNav, WikiNav,
        ModdingHubNav, OrganizeNav, SettingsNav
    ];

    private void ApplySidebarState(bool collapsed, bool save)
    {
        _sidebarCollapsed = collapsed;
        double expandedWidth = _config.UiDensity.Equals("Compact", StringComparison.OrdinalIgnoreCase) ? 226 : 252;
        SidebarColumn.Width = new GridLength(collapsed ? 76 : expandedWidth);

        foreach (TextBlock label in FindVisualChildren<TextBlock>(SidebarHost)
                     .Where(label => Equals(label.Tag, "SidebarLabel") || Equals(label.Tag, "SidebarSection")))
        {
            label.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        foreach (Button button in SidebarNavigationButtons)
        {
            button.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            button.Padding = collapsed ? new Thickness(0) : new Thickness(11, 0, 0, 0);
            button.Margin = collapsed ? new Thickness(10, 2, 10, 2) : new Thickness(8, 2, 8, 2);
        }

        CommandPaletteHeaderButton.Padding = collapsed ? new Thickness(0) : new Thickness(11, 0, 11, 0);
        CommandPaletteHeaderButton.Margin = collapsed ? new Thickness(10, 10, 10, 5) : new Thickness(10, 10, 10, 5);
        SidebarToggleButton.ToolTip = collapsed ? "Expand sidebar" : "Collapse sidebar";
        SidebarToggleIcon.Text = collapsed ? "" : "";
        Grid.SetColumnSpan(SidebarToggleButton, collapsed ? 4 : 1);
        NewNav.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        DisplayNav.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        SidebarSettingsButton.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;

        _config.SidebarCollapsed = collapsed;
        BuildQuickLaunchPanel();
        if (save) _configService.Save(_config);
    }

    private void ApplyFocusMode(bool enabled)
    {
        if (_focusMode == enabled)
            return;

        _focusMode = enabled;

        if (enabled)
        {
            _sidebarCollapsedBeforeFocus = _sidebarCollapsed;
            AppHeader.Visibility = Visibility.Collapsed;
            HeaderRow.Height = new GridLength(0);
            AppFooter.Visibility = Visibility.Collapsed;
            FooterRow.Height = new GridLength(0);
            SidebarHost.Visibility = Visibility.Collapsed;
            SidebarColumn.Width = new GridLength(0);
            WorkspaceHeader.Visibility = Visibility.Collapsed;
            MainWorkspaceGrid.Margin = new Thickness(8);
            ExitFocusModeButton.Visibility = Visibility.Visible;
        }
        else
        {
            AppHeader.Visibility = Visibility.Visible;
            HeaderRow.Height = new GridLength(86);
            AppFooter.Visibility = Visibility.Visible;
            FooterRow.Height = new GridLength(28);
            SidebarHost.Visibility = Visibility.Visible;
            WorkspaceHeader.Visibility = Visibility.Visible;
            ExitFocusModeButton.Visibility = Visibility.Collapsed;
            ApplySidebarState(_sidebarCollapsedBeforeFocus, save: false);
            ApplyDensity(_config.UiDensity, save: false);
        }
    }

    private void ApplyWorkspaceMode(string mode, bool save)
    {
        bool advanced = mode.Equals("Advanced", StringComparison.OrdinalIgnoreCase);
        AdvancedNavigationExpander.IsExpanded = advanced;
        QuickLaunchToolsExpander.IsExpanded = advanced;
        WorkspaceModeBadge.Child = new TextBlock
        {
            Text = advanced ? "ADVANCED" : "STANDARD",
            Foreground = (Brush)FindResource("Neon"),
            FontSize = 8,
            FontWeight = FontWeights.SemiBold
        };
        _config.UiMode = advanced ? "Advanced" : "Standard";
        if (save) _configService.Save(_config);
    }

    private void ApplyDensity(string density, bool save)
    {
        bool compact = density.Equals("Compact", StringComparison.OrdinalIgnoreCase);
        MainWorkspaceGrid.Margin = _focusMode
            ? new Thickness(8)
            : compact ? new Thickness(10, 7, 10, 7) : new Thickness(14, 10, 14, 10);
        SidebarColumn.Width = _focusMode
            ? new GridLength(0)
            : _sidebarCollapsed ? new GridLength(76) : compact ? new GridLength(226) : new GridLength(252);
        foreach (DataGrid grid in FindVisualChildren<DataGrid>(this))
            grid.RowHeight = compact ? 29 : 33;
        foreach (ListBox list in FindVisualChildren<ListBox>(this))
            list.FontSize = compact ? 10 : 11;
        _config.UiDensity = compact ? "Compact" : "Comfortable";
        if (save) _configService.Save(_config);
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is null) yield break;
        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            if (child is T typed) yield return typed;
            foreach (T descendant in FindVisualChildren<T>(child)) yield return descendant;
        }
    }

    private static double NormalizePanelWidth(
        double value,
        double minimum,
        double maximum,
        double fallback)
    {
        if (double.IsNaN(value) ||
            double.IsInfinity(value) ||
            value <= 0)
        {
            return fallback;
        }

        return Math.Clamp(value, minimum, maximum);
    }

    private double ResolvePanelWidth(
        double savedWidth,
        double minimum,
        double maximum,
        double fallback)
    {
        double workspaceWidth = MainWorkspaceGrid.ActualWidth > 0
            ? MainWorkspaceGrid.ActualWidth
            : Math.Max(700, ActualWidth - SidebarColumn.ActualWidth - 80);

        double responsiveMaximum = Math.Max(
            minimum,
            Math.Min(maximum, workspaceWidth * 0.52));

        return Math.Clamp(
            NormalizePanelWidth(savedWidth, minimum, maximum, fallback),
            minimum,
            responsiveMaximum);
    }

    private void ResetDetailPanelWidths_Click(
        object sender,
        RoutedEventArgs e)
    {
        _config.FilePreviewWidth = 620;
        _config.DependencyDetailWidth = 390;
        _config.MapTileDetailWidth = 365;

        if (FilePreviewPanel.Visibility == Visibility.Visible)
            FilePreviewColumn.Width = new GridLength(ResolvePanelWidth(620, 300, 900, 620));

        if (DependencyDetailPanel.Visibility == Visibility.Visible)
            DependencyDetailColumn.Width = new GridLength(ResolvePanelWidth(390, 300, 650, 390));

        if (MapTileDetailPanel.Visibility == Visibility.Visible)
            MapTileDetailColumn.Width = new GridLength(ResolvePanelWidth(365, 300, 600, 365));

        _configService.Save(_config);
        FooterStatusText.Text = "  ● Detailbreiten zurückgesetzt";
    }

    private void ToggleFullscreen_Click(object sender, RoutedEventArgs e)
    {
        if (!_fullscreen) { _previousWindowState = WindowState; _previousWindowStyle = WindowStyle; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; _fullscreen = true; }
        else { WindowStyle = _previousWindowStyle; WindowState = _previousWindowState; _fullscreen = false; }
    }
    private void CenterWindow_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Normal; Left = (SystemParameters.WorkArea.Width - Width) / 2; Top = (SystemParameters.WorkArea.Height - Height) / 2; }
    private void ResetDashboard_Click(object sender, RoutedEventArgs e) { ShowPage(DashboardPage, T("Nav.Dashboard"), DashboardNav); RefreshStatusCards(); }
    #endregion

    #region Global command palette
    private void Window_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        bool controlPressed =
            Keyboard.Modifiers.HasFlag(
                ModifierKeys.Control);

        bool shiftPressed =
            Keyboard.Modifiers.HasFlag(
                ModifierKeys.Shift);

        if (_focusMode && e.Key == Key.Escape)
        {
            ApplyFocusMode(false);
            e.Handled = true;
            return;
        }

        if (controlPressed && shiftPressed && e.Key == Key.F)
        {
            ApplyFocusMode(!_focusMode);
            e.Handled = true;
            return;
        }

        if (controlPressed && shiftPressed && e.Key == Key.D)
        {
            OpenChangeTracker(ChangeTrackerInitialAction.None);
            e.Handled = true;
            return;
        }

        if (controlPressed && shiftPressed && e.Key == Key.H)
        {
            OpenProjectHealthCenter();
            e.Handled = true;
            return;
        }

        if (controlPressed && shiftPressed && e.Key == Key.P)
        {
            OpenModdingPipeline();
            e.Handled = true;
            return;
        }

        if (controlPressed && shiftPressed && e.Key == Key.L)
        {
            OpenClientDeployment();
            e.Handled = true;
            return;
        }

        if ((controlPressed && e.Key == Key.K) ||
            e.Key == Key.F1)
        {
            if (CommandPaletteOverlay.Visibility ==
                Visibility.Visible)
            {
                CloseCommandPalette();
            }
            else
            {
                OpenCommandPalette();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape &&
            CommandPaletteOverlay.Visibility ==
            Visibility.Visible)
        {
            CloseCommandPalette();
            e.Handled = true;
        }
    }

    private void OpenCommandPalette_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenCommandPalette();

    private async void OpenCommandPalette()
    {
        RefreshCommandPaletteCatalog();

        CommandPaletteOverlay.Visibility =
            Visibility.Visible;

        CommandPaletteSearchBox.Clear();
        FilterCommandPalette();
        CommandPaletteScanText.Text =
            T("Palette.FileScan");

        await Dispatcher.InvokeAsync(
            () =>
            {
                CommandPaletteSearchBox.Focus();
                Keyboard.Focus(
                    CommandPaletteSearchBox);
            },
            DispatcherPriority.Input);

        await RefreshCommandPaletteFilesAsync();
    }

    private void CloseCommandPalette_Click(
        object sender,
        RoutedEventArgs e) =>
        CloseCommandPalette();

    private void CloseCommandPalette()
    {
        _commandPaletteFileScanCancellation?.Cancel();
        _commandPaletteFileScanCancellation?.Dispose();
        _commandPaletteFileScanCancellation = null;

        CommandPaletteOverlay.Visibility =
            Visibility.Collapsed;
        CommandPaletteScanText.Text =
            string.Empty;

        Focus();
    }

    private void CommandPaletteBackdrop_Click(
        object sender,
        MouseButtonEventArgs e)
    {
        if (ReferenceEquals(
                e.OriginalSource,
                CommandPaletteOverlay))
        {
            CloseCommandPalette();
        }
    }

    private void CommandPalettePanel_Click(
        object sender,
        MouseButtonEventArgs e) =>
        e.Handled = true;

    private void CommandPaletteSearch_Changed(
        object sender,
        TextChangedEventArgs e)
    {
        if (!_uiReady)
            return;

        FilterCommandPalette();
    }

    private void CommandPaletteSearch_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            MoveCommandPaletteSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            MoveCommandPaletteSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            _ = ExecuteSelectedCommandPaletteItemAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseCommandPalette();
            e.Handled = true;
        }
    }

    private void CommandPaletteList_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _ = ExecuteSelectedCommandPaletteItemAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseCommandPalette();
            e.Handled = true;
        }
    }

    private void CommandPaletteList_DoubleClick(
        object sender,
        MouseButtonEventArgs e) =>
        _ = ExecuteSelectedCommandPaletteItemAsync();

    private void MoveCommandPaletteSelection(
        int direction)
    {
        if (_commandPaletteItems.Count == 0)
            return;

        int current =
            CommandPaletteList.SelectedIndex;

        int next = current < 0
            ? direction > 0
                ? 0
                : _commandPaletteItems.Count - 1
            : Math.Clamp(
                current + direction,
                0,
                _commandPaletteItems.Count - 1);

        CommandPaletteList.SelectedIndex = next;
        CommandPaletteList.ScrollIntoView(
            CommandPaletteList.SelectedItem);
    }

    private void RefreshCommandPaletteCatalog()
    {
        if (!_uiReady)
            return;

        _commandPaletteCatalog.Clear();

        AddPaletteNavigation(
            "nav.dashboard",
            T("Nav.Dashboard"),
            LocalText(
                "Projektübersicht öffnen",
                "Open project dashboard",
                "Ouvrir le tableau de bord",
                "Открыть панель проекта"),
            "⌂",
            "dashboard",
            "Alt+1");

        AddPaletteNavigation(
            "nav.files",
            T("Nav.Files"),
            LocalText(
                "Dateibrowser und Vorschau",
                "File browser and preview",
                "Navigateur de fichiers et aperçu",
                "Файловый браузер и просмотр"),
            "▰",
            "files",
            "Alt+2");

        AddPaletteNavigation(
            "nav.assets",
            T("Nav.Assets"),
            LocalText(
                "Assets suchen, indexieren und prüfen",
                "Search, index and inspect assets",
                "Rechercher, indexer et inspecter les assets",
                "Поиск, индексирование и проверка ресурсов"),
            "◇",
            "assets",
            "Alt+3");

        AddPaletteNavigation(
            "nav.mapping",
            T("Nav.Mapping"),
            T("Mapping.Command.Open"),
            "⌗",
            "mapping",
            string.Empty);

        AddPaletteNavigation(
            "nav.patch",
            T("Nav.Patch"),
            LocalText(
                "Patch Builder öffnen",
                "Open Patch Builder",
                "Ouvrir le Patch Builder",
                "Открыть сборщик патчей"),
            "▧",
            "patch",
            string.Empty);

        AddPaletteNavigation(
            "nav.backups",
            T("Nav.Backups"),
            LocalText(
                "Backups verwalten",
                "Manage backups",
                "Gérer les sauvegardes",
                "Управление резервными копиями"),
            "◈",
            "backups",
            string.Empty);

        AddPaletteNavigation(
            "nav.tasks",
            T("Nav.Tasks"),
            LocalText(
                "Projektaufgaben öffnen",
                "Open project tasks",
                "Ouvrir les tâches du projet",
                "Открыть задачи проекта"),
            "✓",
            "tasks",
            string.Empty);

        AddPaletteNavigation(
            "nav.commands",
            T("Nav.Commands"),
            LocalText(
                "GM-Befehlsbibliothek öffnen",
                "Open GM command library",
                "Ouvrir la bibliothèque de commandes GM",
                "Открыть библиотеку GM-команд"),
            "⌨",
            "commands",
            string.Empty);

        AddPaletteNavigation(
            "nav.wiki",
            T("Nav.Wiki"),
            LocalText(
                "PDS-Handbuch öffnen",
                "Open the PDS handbook",
                "Ouvrir le manuel PDS",
                "Открыть руководство PDS"),
            "▤",
            "wiki",
            string.Empty);

        AddPaletteNavigation(
            "nav.hub",
            T("Nav.ModdingHub"),
            LocalText(
                "Professionellen Modding Hub öffnen",
                "Open the professional Modding Hub",
                "Ouvrir le Modding Hub professionnel",
                "Открыть профессиональный Modding Hub"),
            "⚙",
            "hub",
            string.Empty);

        AddPaletteNavigation(
            "nav.stability",
            T("Stability.Title"),
            LocalText(
                "Autosave, Recovery und Diagnose",
                "Autosave, recovery and diagnostics",
                "Sauvegarde auto, récupération et diagnostic",
                "Автосохранение, восстановление и диагностика"),
            "🛡",
            "stability",
            string.Empty);

        AddPaletteNavigation(
            "nav.settings",
            T("Nav.Settings"),
            LocalText(
                "Programme und Projekteinstellungen",
                "Programs and project settings",
                "Programmes et paramètres du projet",
                "Программы и настройки проекта"),
            "⚙",
            "settings",
            string.Empty);

        AddPaletteNavigation(
            "nav.organize",
            T("Nav.Organize"),
            LocalText(
                "Projektdateien organisieren",
                "Organize project files",
                "Organiser les fichiers du projet",
                "Организация файлов проекта"),
            "⇅",
            "organize",
            string.Empty);

        AddPaletteNavigation(
            "nav.ai",
            LocalText(
                "KI-Assistent",
                "AI Assistant",
                "Assistant IA",
                "ИИ-ассистент"),
            LocalText(
                "Projektbezogenen Assistenten öffnen",
                "Open the project-aware assistant",
                "Ouvrir l’assistant lié au projet",
                "Открыть ассистента проекта"),
            "🤖",
            "ai",
            string.Empty);

        AddPaletteAction(
            "action.newProject",
            LocalText(
                "Neues Projekt erstellen",
                "Create new project",
                "Créer un nouveau projet",
                "Создать новый проект"),
            LocalText(
                "Neues getrenntes PDS-Profil anlegen",
                "Create a separate PDS profile",
                "Créer un profil PDS séparé",
                "Создать отдельный профиль PDS"),
            "＋",
            "newProject",
            string.Empty);

        AddPaletteAction(
            "action.setupWizard",
            T("Stability.OpenWizard"),
            LocalText(
                "Projekt, Version, Core und Pfade einrichten",
                "Configure project, version, core and paths",
                "Configurer projet, version, core et chemins",
                "Настроить проект, версию, ядро и пути"),
            "✦",
            "setupWizard",
            string.Empty);

        AddPaletteAction(
            "action.indexAssets",
            LocalText(
                "Asset-Index aufbauen",
                "Build asset index",
                "Créer l’index des assets",
                "Создать индекс ресурсов"),
            LocalText(
                "Projektdateien für den Asset Browser analysieren",
                "Analyze project files for the Asset Browser",
                "Analyser les fichiers pour l’Asset Browser",
                "Проанализировать файлы для Asset Browser"),
            "◇",
            "indexAssets",
            string.Empty);

        AddPaletteAction(
            "action.assetDependencies",
            LocalText(
                "Asset-Abhängigkeiten prüfen",
                "Analyze asset dependencies",
                "Analyser les dépendances des assets",
                "Проверить зависимости ресурсов"),
            LocalText(
                "M2, SKIN, WMO, Gruppen, Texturen und Duplikate prüfen",
                "Check M2, SKIN, WMO, groups, textures and duplicates",
                "Vérifier M2, SKIN, WMO, groupes, textures et doublons",
                "Проверить M2, SKIN, WMO, группы, текстуры и дубликаты"),
            "⬡",
            "analyzeDependencies",
            string.Empty);

        AddPaletteAction(
            "action.scanMaps",
            T("Mapping.Command.Scan"),
            T("Mapping.Subtitle"),
            "⌗",
            "scanMaps",
            string.Empty);

        AddPaletteAction(
            "action.validateMap",
            T("Mapping.Command.Validate"),
            LocalText(
                "WDT, ADT, Tiles und Release-Bereitschaft prüfen",
                "Validate WDT, ADT, tiles and release readiness",
                "Valider WDT, ADT, tuiles et préparation de release",
                "Проверить WDT, ADT, тайлы и готовность к релизу"),
            "✓",
            "validateMap",
            string.Empty);

        AddPaletteAction(
            "action.validation",
            T("Hub.RunValidation"),
            LocalText(
                "ADT, WDT, WMO, M2, SQL und Pfade prüfen",
                "Validate ADT, WDT, WMO, M2, SQL and paths",
                "Valider ADT, WDT, WMO, M2, SQL et chemins",
                "Проверить ADT, WDT, WMO, M2, SQL и пути"),
            "✓",
            "fullValidation",
            string.Empty);

        AddPaletteAction(
            "action.pipeline",
            T("Pipeline.Open"),
            LocalText(
                "Export, Assets, Mapping, Backup, Patch und Release gemeinsam prüfen",
                "Check export, assets, mapping, backup, patch and release together",
                "Vérifier export, assets, mapping, sauvegarde, patch et release",
                "Проверить экспорт, ресурсы, карты, резервные копии, патч и релиз"),
            "▶",
            "openPipeline",
            "Ctrl+Shift+P");

        AddPaletteAction(
            "action.clientDeployment",
            T("Deployment.Open"),
            LocalText(
                "Patches mit Backup und Rollback in den Entwicklungsclient übertragen",
                "Deploy patches to the development client with backup and rollback",
                "Déployer les patchs vers le client de développement avec sauvegarde et rollback",
                "Развернуть патчи в клиент разработки с резервной копией и откатом"),
            "⇧",
            "openClientDeployment",
            "Ctrl+Shift+L");

        AddPaletteAction(
            "action.health",
            T("Stability.RunCheck"),
            LocalText(
                "Projektzustand und Sicherheitsfunktionen prüfen",
                "Check project health and safety functions",
                "Vérifier la santé du projet et la sécurité",
                "Проверить состояние и безопасность проекта"),
            "🛡",
            "healthCheck",
            string.Empty);

        AddPaletteAction(
            "action.toolchain",
            T("Hub.ScanToolchain"),
            LocalText(
                "Installierte Modding-Werkzeuge erkennen",
                "Detect installed modding tools",
                "Détecter les outils de modding installés",
                "Найти установленные инструменты моддинга"),
            "⚒",
            "scanToolchain",
            string.Empty);

        AddPaletteAction(
            "action.structure",
            T("Hub.CreateStructure"),
            LocalText(
                "Professionelle Projektordner und Manifest erzeugen",
                "Create professional project folders and manifest",
                "Créer les dossiers professionnels et le manifeste",
                "Создать профессиональные папки и манифест"),
            "▰",
            "createStructure",
            string.Empty);

        AddPaletteAction(
            "action.backup",
            LocalText(
                "Backup erstellen",
                "Create backup",
                "Créer une sauvegarde",
                "Создать резервную копию"),
            LocalText(
                "Aktuelles Projekt sofort sichern",
                "Back up the current project immediately",
                "Sauvegarder immédiatement le projet",
                "Немедленно сохранить текущий проект"),
            "◈",
            "createBackup",
            string.Empty);

        AddPaletteAction(
            "action.openProject",
            LocalText(
                "Projektordner öffnen",
                "Open project folder",
                "Ouvrir le dossier du projet",
                "Открыть папку проекта"),
            _activeProject.ProjectRoot,
            "▰",
            "openProject",
            string.Empty);

        AddPaletteAction(
            "action.openReleases",
            LocalText(
                "Release-Ordner öffnen",
                "Open release folder",
                "Ouvrir le dossier des releases",
                "Открыть папку релизов"),
            _activeProject.ReleaseRoot,
            "⬆",
            "openReleases",
            string.Empty);

        AddPaletteAction(
            "action.projectHealthCenter",
            T("HealthCenter.Command.Open"),
            T("HealthCenter.Subtitle"),
            "♥",
            "projectHealthCenter",
            "Ctrl+Shift+H");

        AddPaletteAction(
            "action.changeTracker",
            T("ChangeTracker.Command.Open"),
            T("ChangeTracker.Hub.Description"),
            "Δ",
            "changeTracker",
            "Ctrl+Shift+D");

        AddPaletteAction(
            "action.changeBaseline",
            T("ChangeTracker.Command.Baseline"),
            T("ChangeTracker.Hub.Benefit1"),
            "●",
            "changeBaseline",
            string.Empty);

        AddPaletteAction(
            "action.compareChanges",
            T("ChangeTracker.Command.Compare"),
            T("ChangeTracker.Hub.Benefit2"),
            "⇄",
            "compareChanges",
            string.Empty);

        AddPaletteAction(
            "action.releaseReadiness",
            LocalText(
                "Release-Freigabe prüfen",
                "Check release readiness",
                "Vérifier la préparation du release",
                "Проверить готовность релиза"),
            LocalText(
                "Projekt, Assets, Mapping, Backup und Paketquellen prüfen",
                "Check project, assets, mapping, backup and package sources",
                "Vérifier projet, assets, mapping, sauvegarde et sources",
                "Проверить проект, ресурсы, карты, резервную копию и пакет"),
            "✓",
            "releaseReadiness",
            string.Empty);

        AddPaletteAction(
            "action.openLogs",
            T("Stability.OpenLogs"),
            _diagnosticService.LogDirectory,
            "▤",
            "openLogs",
            string.Empty);

        AddPaletteAction(
            "action.fullscreen",
            LocalText(
                "Vollbild umschalten",
                "Toggle fullscreen",
                "Basculer en plein écran",
                "Переключить полный экран"),
            LocalText(
                "PDS ohne Fensterrahmen anzeigen",
                "Display PDS without a window frame",
                "Afficher PDS sans cadre",
                "Показать PDS без рамки"),
            "□",
            "toggleFullscreen",
            "F11");

        foreach (QuickLaunchItemViewModel tool in
                 _quickLaunchItems.Where(item => item.IsEnabled))
        {
            AddPaletteItem(
                new CommandPaletteItem
                {
                    Id = $"tool.{tool.Id}",
                    Title = tool.Name,
                    Subtitle = tool.Path,
                    Category = T("Palette.Category.Tool"),
                    Icon = tool.Initials,
                    ActionKind = "tool",
                    ActionValue = tool.Id
                });
        }

        foreach (ProjectProfile project in _projects)
        {
            AddPaletteItem(
                new CommandPaletteItem
                {
                    Id = $"project.{project.Id}",
                    Title = project.Name,
                    Subtitle =
                        $"{project.WowVersion}  •  " +
                        $"{project.CoreType}  •  " +
                        $"{project.ProjectRoot}",
                    Category = T("Palette.Category.Project"),
                    Icon = project.Id == _activeProject.Id
                        ? "●"
                        : "PX",
                    ActionKind = "project",
                    ActionValue = project.Id
                });
        }

        foreach (CommandItem command in _commands)
        {
            AddPaletteItem(
                new CommandPaletteItem
                {
                    Id =
                        "command." +
                        Convert.ToHexString(
                            Encoding.UTF8.GetBytes(
                                command.Command)),
                    Title = command.Command,
                    Subtitle = command.Description,
                    Category = T("Palette.Category.Command"),
                    Icon = "⌨",
                    Shortcut = "COPY",
                    ActionKind = "command",
                    ActionValue = command.Command
                });
        }

        foreach (WikiTopicSummary topic in
                 WikiContentService.GetTopics(
                     _config.Language))
        {
            AddPaletteItem(
                new CommandPaletteItem
                {
                    Id = $"wiki.{topic.Key}",
                    Title = topic.Title,
                    Subtitle = LocalText(
                        "Artikel im PDS-Handbuch",
                        "Article in the PDS handbook",
                        "Article du manuel PDS",
                        "Статья руководства PDS"),
                    Category = T("Palette.Category.Wiki"),
                    Icon = "▤",
                    ActionKind = "wiki",
                    ActionValue = topic.Key
                });
        }

        foreach (AssetItem asset in _assets
                     .OrderByDescending(item => item.Modified)
                     .Take(250))
        {
            AddPaletteItem(
                new CommandPaletteItem
                {
                    Id = $"asset.{asset.FullPath}",
                    Title = asset.Name,
                    Subtitle =
                        $"{asset.Type}  •  " +
                        $"{asset.SizeText}  •  " +
                        $"{asset.FullPath}",
                    Category = T("Palette.Category.Asset"),
                    Icon = asset.Icon,
                    ActionKind = "file",
                    ActionValue = asset.FullPath
                });
        }

        ApplyRecentRanks();
    }

    private void AddPaletteNavigation(
        string id,
        string title,
        string subtitle,
        string icon,
        string destination,
        string shortcut)
    {
        AddPaletteItem(
            new CommandPaletteItem
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                Category =
                    T("Palette.Category.Navigation"),
                Icon = icon,
                Shortcut = shortcut,
                ActionKind = "navigate",
                ActionValue = destination
            });
    }

    private void AddPaletteAction(
        string id,
        string title,
        string subtitle,
        string icon,
        string action,
        string shortcut)
    {
        AddPaletteItem(
            new CommandPaletteItem
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                Category =
                    T("Palette.Category.Action"),
                Icon = icon,
                Shortcut = shortcut,
                ActionKind = "action",
                ActionValue = action
            });
    }

    private void AddPaletteItem(
        CommandPaletteItem item)
    {
        if (_commandPaletteCatalog.Any(existing =>
                existing.Id.Equals(
                    item.Id,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        _commandPaletteCatalog.Add(item);
    }

    private void ApplyRecentRanks()
    {
        for (int index = 0;
             index < _config.CommandPaletteRecentIds.Count;
             index++)
        {
            string recentId =
                _config.CommandPaletteRecentIds[index];

            CommandPaletteItem? item =
                _commandPaletteCatalog.FirstOrDefault(
                    candidate => candidate.Id.Equals(
                        recentId,
                        StringComparison.OrdinalIgnoreCase));

            if (item is not null)
                item.RecentRank = index;
        }
    }

    private void FilterCommandPalette()
    {
        if (CommandPaletteSearchBox is null ||
            CommandPaletteList is null)
        {
            return;
        }

        string query =
            CommandPaletteSearchBox.Text.Trim();

        string[] terms = query
            .Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries)
            .Select(term => term.ToLowerInvariant())
            .ToArray();

        List<CommandPaletteItem> matches =
            _commandPaletteCatalog
                .Where(item =>
                    terms.Length == 0 ||
                    terms.All(term =>
                        item.SearchText.Contains(term)))
                .OrderBy(item =>
                    CommandPaletteScore(item, query))
                .ThenBy(item => item.Category)
                .ThenBy(item => item.Title)
                .Take(120)
                .ToList();

        _commandPaletteItems.Clear();

        foreach (CommandPaletteItem item in matches)
            _commandPaletteItems.Add(item);

        CommandPaletteResultText.Text =
            string.Format(
                T("Palette.Results"),
                matches.Count);

        CommandPaletteEmptyState.Visibility =
            matches.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (matches.Count > 0)
            CommandPaletteList.SelectedIndex = 0;
    }

    private static int CommandPaletteScore(
        CommandPaletteItem item,
        string query)
    {
        int score = item.IsRecent
            ? item.RecentRank
            : 50;

        if (string.IsNullOrWhiteSpace(query))
            return score;

        if (item.Title.Equals(
                query,
                StringComparison.OrdinalIgnoreCase))
        {
            score -= 45;
        }
        else if (item.Title.StartsWith(
                     query,
                     StringComparison.OrdinalIgnoreCase))
        {
            score -= 35;
        }
        else if (item.Title.Contains(
                     query,
                     StringComparison.OrdinalIgnoreCase))
        {
            score -= 25;
        }
        else if (item.Subtitle.Contains(
                     query,
                     StringComparison.OrdinalIgnoreCase))
        {
            score -= 10;
        }

        return score;
    }

    private async Task RefreshCommandPaletteFilesAsync()
    {
        _commandPaletteFileScanCancellation?.Cancel();
        _commandPaletteFileScanCancellation?.Dispose();

        CancellationTokenSource cancellation = new();
        _commandPaletteFileScanCancellation = cancellation;

        string root = _activeProject.ProjectRoot;
        string category = T("Palette.Category.File");

        try
        {
            List<CommandPaletteItem> fileItems =
                await Task.Run(
                    () => EnumerateCommandPaletteFiles(
                        root,
                        category,
                        cancellation.Token),
                    cancellation.Token);

            if (cancellation.IsCancellationRequested ||
                CommandPaletteOverlay.Visibility !=
                Visibility.Visible)
            {
                return;
            }

            foreach (CommandPaletteItem item in fileItems)
                AddPaletteItem(item);

            ApplyRecentRanks();
            FilterCommandPalette();
        }
        catch (OperationCanceledException)
        {
            // A closed or reopened palette cancels the previous scan.
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Projektdateien konnten nicht für die Befehlspalette geladen werden.",
                ex);
        }
        finally
        {
            if (ReferenceEquals(
                    _commandPaletteFileScanCancellation,
                    cancellation))
            {
                CommandPaletteScanText.Text =
                    string.Empty;
                _commandPaletteFileScanCancellation =
                    null;
            }

            cancellation.Dispose();
        }
    }

    private static List<CommandPaletteItem>
        EnumerateCommandPaletteFiles(
            string root,
            string category,
            CancellationToken cancellationToken)
    {
        List<CommandPaletteItem> items = [];

        if (string.IsNullOrWhiteSpace(root) ||
            !Directory.Exists(root))
        {
            return items;
        }

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip =
                FileAttributes.ReparsePoint
        };

        try
        {
            foreach (string file in Directory
                         .EnumerateFiles(
                             root,
                             "*",
                             options)
                         .Take(500))
            {
                cancellationToken
                    .ThrowIfCancellationRequested();

                FileInfo info = new(file);
                string relative = Path
                    .GetRelativePath(root, file)
                    .Replace('\\', '/');

                items.Add(
                    new CommandPaletteItem
                    {
                        Id = $"file.{file}",
                        Title = info.Name,
                        Subtitle =
                            $"{relative}  •  " +
                            $"{FormatPaletteFileSize(info.Length)}",
                        Category = category,
                        Icon = FilePaletteIcon(
                            info.Extension),
                        ActionKind = "file",
                        ActionValue = file
                    });
            }
        }
        catch
        {
            // Files collected before an inaccessible branch remain useful.
        }

        return items;
    }

    private static string FormatPaletteFileSize(
        long bytes) =>
        bytes < 1024
            ? $"{bytes} B"
            : bytes < 1_048_576
                ? $"{bytes / 1024d:0.0} KB"
                : $"{bytes / 1_048_576d:0.00} MB";

    private static string FilePaletteIcon(
        string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".adt" or ".wdt" => "⌗",
            ".wmo" => "🏰",
            ".m2" or ".skin" => "♟",
            ".blp" or ".png" or ".dds" or
            ".jpg" or ".jpeg" => "▧",
            ".dbc" or ".db2" => "▤",
            ".sql" => "◫",
            ".lua" or ".cs" or ".cpp" or
            ".h" => "⌨",
            ".mpq" => "▣",
            _ => "◇"
        };

    private async Task
        ExecuteSelectedCommandPaletteItemAsync()
    {
        if (CommandPaletteList.SelectedItem is
            not CommandPaletteItem item)
        {
            return;
        }

        CloseCommandPalette();
        RememberCommandPaletteItem(item);

        // Windows that load their own XAML resources must not be constructed
        // while the command-palette click/key event is still being processed.
        // A detached timer lets the current routed event and its resource lookup
        // finish completely before the Health Center creates its visual tree.
        if (item.ActionKind == "action" &&
            item.ActionValue == "projectHealthCenter")
        {
            OpenProjectHealthCenterDeferred();
            return;
        }

        try
        {
            switch (item.ActionKind)
            {
                case "navigate":
                    NavigateFromCommandPalette(
                        item.ActionValue);
                    break;

                case "action":
                    await ExecutePaletteActionAsync(
                        item.ActionValue);
                    break;

                case "tool":
                    ExecutePaletteTool(
                        item.ActionValue);
                    break;

                case "project":
                    await ExecutePaletteProjectAsync(
                        item.ActionValue);
                    break;

                case "command":
                    Clipboard.SetText(
                        item.ActionValue);
                    FooterStatusText.Text =
                        "  ● " +
                        T("Palette.Copied");
                    break;

                case "wiki":
                    OpenPaletteWikiTopic(
                        item.ActionValue);
                    break;

                case "file":
                    LaunchPath(
                        item.ActionValue,
                        item.Title);
                    break;
            }
        }
        catch (Exception ex)
        {
            App.WriteLog(
                $"Befehlspaletten-Aktion fehlgeschlagen: {item.Id}",
                ex);

            MessageBox.Show(
                ex.Message,
                "PDS Command Palette",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenProjectHealthCenterDeferred()
    {
        DispatcherTimer? timer = null;
        timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(175)
        };

        timer.Tick += (_, _) =>
        {
            timer.Stop();

            try
            {
                OpenProjectHealthCenter();
            }
            catch (Exception ex)
            {
                App.WriteLog(
                    "Project Health Center konnte nicht über die Befehlspalette geöffnet werden.",
                    ex);

                string message = ex.InnerException?.Message ?? ex.Message;
                MessageBox.Show(
                    message,
                    "PDS Health Center",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        };

        timer.Start();
    }

    private void RememberCommandPaletteItem(
        CommandPaletteItem item)
    {
        _config.CommandPaletteRecentIds.RemoveAll(id =>
            id.Equals(
                item.Id,
                StringComparison.OrdinalIgnoreCase));

        _config.CommandPaletteRecentIds.Insert(
            0,
            item.Id);

        if (_config.CommandPaletteRecentIds.Count > 10)
        {
            _config.CommandPaletteRecentIds =
                _config.CommandPaletteRecentIds
                    .Take(10)
                    .ToList();
        }

        _configService.Save(_config);
    }

    private void NavigateFromCommandPalette(
        string destination)
    {
        switch (destination)
        {
            case "dashboard":
                DashboardNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "files":
                FilesNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "assets":
                AssetsNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "mapping":
                MappingNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "patch":
                PatchNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "backups":
                BackupsNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "tasks":
                TasksNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "commands":
                CommandsNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "wiki":
                WikiNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "hub":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 0;
                break;
            case "stability":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 6;
                RunHealthCheckInternal();
                break;
            case "settings":
                SettingsNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "organize":
                OrganizeNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
            case "ai":
                AiNav_Click(
                    this,
                    new RoutedEventArgs());
                break;
        }
    }

    private async Task ExecutePaletteActionAsync(
        string action)
    {
        switch (action)
        {
            case "newProject":
                NewProject_Click(
                    this,
                    new RoutedEventArgs());
                break;

            case "setupWizard":
                ShowSetupWizard(
                    firstRun: false);
                break;

            case "indexAssets":
                AssetsNav_Click(
                    this,
                    new RoutedEventArgs());
                await IndexAssetsInternalAsync(true);
                break;

            case "analyzeDependencies":
                AssetsNav_Click(
                    this,
                    new RoutedEventArgs());
                AssetWorkspaceTabs.SelectedIndex = 1;
                await AnalyzeAssetDependenciesInternalAsync(
                    showMessages: true);
                break;

            case "scanMaps":
                MappingNav_Click(
                    this,
                    new RoutedEventArgs());
                await ScanMapsInternalAsync(showMessages: true);
                break;

            case "validateMap":
                MappingNav_Click(
                    this,
                    new RoutedEventArgs());
                await ValidateSelectedMapInternalAsync(showMessages: true);
                break;

            case "fullValidation":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 3;
                RunFullValidation_Click(
                    this,
                    new RoutedEventArgs());
                break;

            case "openPipeline":
                OpenModdingPipeline();
                break;

            case "openClientDeployment":
                OpenClientDeployment();
                break;

            case "healthCheck":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 6;
                RunHealthCheckInternal();
                break;

            case "scanToolchain":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 1;
                await ScanToolchainInternalAsync(true);
                break;

            case "createStructure":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 2;
                CreateProfessionalStructure_Click(
                    this,
                    new RoutedEventArgs());
                break;

            case "createBackup":
                CreateBackup_Click(
                    this,
                    new RoutedEventArgs());
                break;

            case "openProject":
                OpenFolder(
                    _activeProject.ProjectRoot);
                break;

            case "openReleases":
                OpenReleaseFolder_Click(
                    this,
                    new RoutedEventArgs());
                break;


            case "projectHealthCenter":
                OpenProjectHealthCenter();
                break;

            case "changeTracker":
                OpenChangeTracker(
                    ChangeTrackerInitialAction.None);
                break;

            case "changeBaseline":
                OpenChangeTracker(
                    ChangeTrackerInitialAction.CreateBaseline);
                break;

            case "compareChanges":
                OpenChangeTracker(
                    ChangeTrackerInitialAction.Compare);
                break;

            case "releaseReadiness":
                ModdingHubNav_Click(
                    this,
                    new RoutedEventArgs());
                ModdingHubTabs.SelectedIndex = 5;
                await ShowReleaseReadinessAsync(
                    allowBuild: false);
                break;

            case "openLogs":
                OpenLogsFolder_Click(
                    this,
                    new RoutedEventArgs());
                break;

            case "toggleFullscreen":
                ToggleFullscreen_Click(
                    this,
                    new RoutedEventArgs());
                break;
        }
    }

    private void ExecutePaletteTool(
        string toolId)
    {
        QuickLaunchItemViewModel? tool =
            _quickLaunchItems.FirstOrDefault(item =>
                item.Id.Equals(
                    toolId,
                    StringComparison.OrdinalIgnoreCase));

        if (tool is null)
            return;

        LaunchPath(
            tool.Path,
            tool.Name,
            tool.Arguments);

        AddActivity(
            tool.Name +
            " " +
            T("Activity.Started"));
    }

    private async Task ExecutePaletteProjectAsync(
        string projectId)
    {
        ProjectProfile? project =
            _projects.FirstOrDefault(item =>
                item.Id.Equals(
                    projectId,
                    StringComparison.OrdinalIgnoreCase));

        if (project is null ||
            project.Id.Equals(
                _activeProject.Id,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await SwitchProjectAsync(project);
    }

    private void OpenPaletteWikiTopic(
        string topicKey)
    {
        WikiNav_Click(
            this,
            new RoutedEventArgs());

        ListBoxItem? topic =
            WikiTopicList.Items
                .OfType<ListBoxItem>()
                .FirstOrDefault(item =>
                    string.Equals(
                        item.Tag?.ToString(),
                        topicKey,
                        StringComparison.OrdinalIgnoreCase));

        if (topic is not null)
        {
            WikiTopicList.SelectedItem = topic;
            WikiTopicList.ScrollIntoView(topic);
        }
    }
    #endregion

    #region Configuration and launchers
    private void LoadProjectProfiles()
    {
        _projects.Clear();

        foreach (ProjectProfile profile in _projectService.LoadAll(_config))
            _projects.Add(profile);

        _activeProject = _projects.FirstOrDefault(profile =>
                string.Equals(profile.Id, _config.ActiveProjectId, StringComparison.OrdinalIgnoreCase))
            ?? _projects[0];

        _activeProject.LastOpenedAt = DateTime.Now;
        ApplyProjectToConfig(_activeProject);
        BindProjectSelectors();
        _projectService.Save(_activeProject);
    }

    private void BindProjectSelectors()
    {
        bool previousSwitchState = _switchingProject;
        _switchingProject = true;
        try
        {
            HeaderProjectCombo.ItemsSource = _projects;
            ProjectProfileCombo.ItemsSource = _projects;
            HeaderProjectCombo.SelectedItem = _activeProject;
            ProjectProfileCombo.SelectedItem = _activeProject;
            HeaderProjectCombo.Items.Refresh();
            ProjectProfileCombo.Items.Refresh();
        }
        finally
        {
            _switchingProject = previousSwitchState;
        }
    }

    private void ApplyProjectToConfig(ProjectProfile project)
    {
        _config.ActiveProjectId = project.Id;
        _config.ProjectName = project.Name;
        _config.WowVersion = project.WowVersion;
        _config.ProjectSubtitle = project.Subtitle;
        _config.MapId = project.MapId;
        _config.PatchVersion = project.PatchVersion;
        _config.WorkspaceRoot = project.WorkspaceRoot;
        _config.ProjectRoot = project.ProjectRoot;
        _config.AssetRoot = project.AssetRoot;
        _config.MapRoot = project.MapRoot;
        _config.ExportRoot = project.ExportRoot;
        _config.BackupRoot = project.BackupRoot;
        _config.PatchRoot = project.PatchRoot;
        _config.ServerHost = project.ServerHost;
        _config.ServerPort = project.ServerPort;
        _config.ServerName = project.ServerName;
        _config.Tasks = project.Tasks.Select(task =>
            new TaskData(task.Title, task.IsDone)).ToList();
    }

    private void CaptureProjectFromUi(ProjectProfile project)
    {
        project.Name = string.IsNullOrWhiteSpace(SettingsProjectNameBox.Text)
            ? T("Project.DefaultName")
            : SettingsProjectNameBox.Text.Trim();
        project.WowVersion = string.IsNullOrWhiteSpace(WowVersionBox.Text)
            ? "Any / Custom"
            : WowVersionBox.Text.Trim();
        project.Subtitle = ProjectSubtitleBox.Text.Trim();
        project.MapId = int.TryParse(MapIdBox.Text, out int mapId) ? mapId : 1;
        project.PatchVersion = SettingsPatchVersionBox.Text.Trim();
        project.WorkspaceRoot = WorkspaceBox.Text.Trim();
        project.ProjectRoot = ProjectRootBox.Text.Trim();
        project.AssetRoot = AssetRootBox.Text.Trim();
        project.MapRoot = MapRootBox.Text.Trim();
        project.ExportRoot = ExportRootBox.Text.Trim();
        project.BackupRoot = BackupRootBox.Text.Trim();
        project.PatchRoot = PatchRootBox.Text.Trim();
        project.ServerHost = ServerHostBox.Text.Trim();
        project.ServerPort = int.TryParse(ServerPortBox.Text, out int port) ? port : 8085;
        project.ServerName = ServerNameBox.Text.Trim();
        CaptureProfessionalProjectFromUi(project);
        project.Tasks = _tasks.Select(task =>
            new TaskData(task.Title, task.IsDone)).ToList();
        project.LastOpenedAt = DateTime.Now;
    }

    private void SaveActiveProjectFromUi(bool showMessage)
    {
        if (string.IsNullOrWhiteSpace(_activeProject.Id))
            return;

        CaptureProjectFromUi(_activeProject);
        ApplyProjectToConfig(_activeProject);
        _projectService.Save(_activeProject);
        _configService.Save(_config);
        BindProjectSelectors();

        if (showMessage)
            MessageBox.Show(T("Project.Saved"), "PDS");
    }

    private async void ProjectSelector_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_uiReady || _switchingProject ||
            sender is not ComboBox comboBox ||
            comboBox.SelectedItem is not ProjectProfile selected ||
            string.Equals(selected.Id, _activeProject.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await SwitchProjectAsync(selected);
    }

    private async Task SwitchProjectAsync(ProjectProfile selected, bool saveCurrent = true)
    {
        _switchingProject = true;
        FooterStatusText.Text = "  ● " + T("Project.Switching");

        try
        {
            if (saveCurrent)
            {
                SaveTasksToConfig();
                SaveActiveProjectFromUi(false);
            }

            _activeProject = selected;
            _activeProject.LastOpenedAt = DateTime.Now;
            _recoveryService.BeginSession(_activeProject.Id);
            ApplyProjectToConfig(_activeProject);
            _projectService.Save(_activeProject);
            _configService.Save(_config);

            LoadConfigToUi();
            LoadProfessionalProjectUi();
            LoadTasks();
            BuildPatchProfiles();
            _assets.Clear();
            UpdateAssetStatusText();
            ClearMapOverview();
            RefreshMapOverviewPresentation();
            RefreshFileTrees();
            RefreshBackups();
            RefreshStatusCards();
            RefreshWorkflowStages();
            RefreshReleaseHistory();
            RefreshProfessionalSummary();
            _professionalValidationIssues.Clear();
            RefreshWikiTopics();
            RefreshCommandPaletteCatalog();
            BindProjectSelectors();
            AddActivity($"{T("Activity.ProjectOpened")}: {_activeProject.Name}");

            try
            {
                await IndexAssetsInternalAsync(false);
            }
            catch (Exception ex)
            {
                App.WriteLog("Asset-Index nach Projektwechsel fehlgeschlagen.", ex);
            }
        }
        finally
        {
            _switchingProject = false;
            FooterStatusText.Text = "  ● " + T("Common.Ready");
        }
    }

    private async void NewProject_Click(object sender, RoutedEventArgs e)
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        int number = 1;
        string baseName = T("Project.DefaultName");
        string name = baseName;
        while (_projects.Any(project =>
                   string.Equals(project.Name, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            number++;
            name = $"{baseName} {number}";
        }

        ProjectProfile project = _projectService.CreateNew(
            name,
            string.IsNullOrWhiteSpace(WorkspaceBox.Text)
                ? _config.WorkspaceRoot
                : WorkspaceBox.Text.Trim());

        _projects.Add(project);
        _projectService.Save(project);
        await SwitchProjectAsync(project);
        MessageBox.Show(T("Project.Created"), "PDS");
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(true);
        RefreshStatusCards();
        RefreshWikiTopics();
    }

    private async void DeleteProject_Click(object sender, RoutedEventArgs e)
    {
        if (_projects.Count <= 1)
        {
            MessageBox.Show(T("Project.LastProject"), "PDS");
            return;
        }

        if (MessageBox.Show(
                T("Project.DeleteConfirm"),
                "PDS",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        ProjectProfile deleting = _activeProject;
        ProjectProfile next = _projects.First(project => project.Id != deleting.Id);
        _projects.Remove(deleting);
        _projectService.Delete(deleting);
        await SwitchProjectAsync(next, saveCurrent: false);
        MessageBox.Show(T("Project.Deleted"), "PDS");
    }

    private void LoadProfessionalProjectUi()
    {
        if (!_uiReady || HubCoreTypeBox is null) return;

        SelectComboTag(HubCoreTypeBox, _activeProject.CoreType, "Universal / Custom");
        SelectComboTag(HubStorageModeBox, _activeProject.ClientStorageMode, "Auto");
        HubClientRootBox.Text = _activeProject.ClientRoot;
        HubDevClientRootBox.Text = _activeProject.DevClientRoot;
        HubCoreRootBox.Text = _activeProject.CoreRoot;
        HubExtractorRootBox.Text = _activeProject.ExtractorRoot;
        HubListfilePathBox.Text = _activeProject.ListfilePath;
        HubSourceRootBox.Text = _activeProject.SourceRoot;
        HubStagingRootBox.Text = _activeProject.StagingRoot;
        HubDatabaseRootBox.Text = _activeProject.DatabaseRoot;
        HubDocumentationRootBox.Text = _activeProject.DocumentationRoot;
        HubReleaseRootBox.Text = _activeProject.ReleaseRoot;
        ReleaseVersionBox.Text = string.IsNullOrWhiteSpace(_activeProject.PatchVersion)
            ? "v0.1.0"
            : _activeProject.PatchVersion;
        HubProjectTitleText.Text = _activeProject.Name;
        HubProjectVersionText.Text = $"WoW {_activeProject.WowVersion}  •  {_activeProject.CoreType}  •  {_activeProject.ClientStorageMode}";
        RefreshChangeTrackerStatus();
    }

    private void CaptureProfessionalProjectFromUi(ProjectProfile project)
    {
        if (!_uiReady || HubCoreTypeBox is null) return;

        project.CoreType = SelectedComboTag(HubCoreTypeBox, "Universal / Custom");
        project.ClientStorageMode = SelectedComboTag(HubStorageModeBox, "Auto");
        project.ClientRoot = HubClientRootBox.Text.Trim();
        project.DevClientRoot = HubDevClientRootBox.Text.Trim();
        project.CoreRoot = HubCoreRootBox.Text.Trim();
        project.ExtractorRoot = HubExtractorRootBox.Text.Trim();
        project.ListfilePath = HubListfilePathBox.Text.Trim();
        project.SourceRoot = HubSourceRootBox.Text.Trim();
        project.StagingRoot = HubStagingRootBox.Text.Trim();
        project.DatabaseRoot = HubDatabaseRootBox.Text.Trim();
        project.DocumentationRoot = HubDocumentationRootBox.Text.Trim();
        project.ReleaseRoot = HubReleaseRootBox.Text.Trim();
    }

    private static string SelectedComboTag(ComboBox comboBox, string fallback)
    {
        string typedText = comboBox.Text?.Trim() ?? string.Empty;
        ComboBoxItem? selectedItem = comboBox.SelectedItem as ComboBoxItem;
        string selectedContent = selectedItem?.Content?.ToString()?.Trim() ?? string.Empty;

        if (comboBox.IsEditable &&
            !string.IsNullOrWhiteSpace(typedText) &&
            !string.Equals(typedText, selectedContent, StringComparison.OrdinalIgnoreCase))
        {
            return typedText;
        }

        if (selectedItem?.Tag?.ToString() is string tag &&
            !string.IsNullOrWhiteSpace(tag))
        {
            return tag.Trim();
        }

        return !string.IsNullOrWhiteSpace(typedText)
            ? typedText
            : fallback;
    }

    private static void SelectComboTag(ComboBox comboBox, string? value, string fallback)
    {
        string wanted = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        foreach (ComboBoxItem item in comboBox.Items)
        {
            if (string.Equals(item.Tag?.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedItem = item;
                return;
            }
        }

        if (comboBox.IsEditable)
        {
            comboBox.SelectedItem = null;
            comboBox.Text = wanted;
            return;
        }

        comboBox.SelectedIndex = 0;
    }

    private void LoadConfigToUi()
    {
        WorkspaceBox.Text = _config.WorkspaceRoot;
        ProjectRootBox.Text = _config.ProjectRoot;
        AssetRootBox.Text = _config.AssetRoot;
        MapRootBox.Text = string.IsNullOrWhiteSpace(_activeProject.MapRoot)
            ? _config.AssetRoot
            : _activeProject.MapRoot;
        UpdateAssetRootPresentation();
        ExportRootBox.Text = _config.ExportRoot;
        BackupRootBox.Text = _config.BackupRoot;
        PatchRootBox.Text = _config.PatchRoot;

        ServerHostBox.Text = _config.ServerHost;
        ServerPortBox.Text = _config.ServerPort.ToString();
        ServerNameBox.Text = _config.ServerName;
        SettingsProjectNameBox.Text = _config.ProjectName;
        WowVersionBox.Text = _config.WowVersion;
        ProjectSubtitleBox.Text = _config.ProjectSubtitle;
        MapIdBox.Text = _config.MapId.ToString();
        SettingsPatchVersionBox.Text = _config.PatchVersion;

        SelectAiProvider(_config.AiProvider);
        AiModelBox.Text = GetAiModel(_config.AiProvider);
        UpdateAiStatus();

        SelectLanguage(_config.Language);
        ApplyLanguage();
    }

    private void LoadQuickLaunchItems()
    {
        _quickLaunchItems.Clear();

        foreach (QuickLaunchItemConfig item in
                 _config.QuickLaunchItems ?? [])
        {
            _quickLaunchItems.Add(CreateQuickLaunchViewModel(item));
        }

        QuickLaunchSettingsList.ItemsSource = _quickLaunchItems;
        RefreshQuickLaunchPresentation();

        if (_quickLaunchItems.Count > 0)
            QuickLaunchSettingsList.SelectedIndex = 0;
    }

    private QuickLaunchItemViewModel CreateQuickLaunchViewModel(
        QuickLaunchItemConfig item) =>
        new()
        {
            Id = string.IsNullOrWhiteSpace(item.Id)
                ? Guid.NewGuid().ToString("N")
                : item.Id,
            Name = item.Name,
            Path = item.Path,
            Category = NormalizeQuickLaunchCategory(item.Category),
            CategoryLabel = QuickLaunchCategoryLabel(item.Category),
            Arguments = item.Arguments,
            IsEnabled = item.IsEnabled,
            IconSource = LoadProgramIcon(item.Path)
        };

    private void SaveQuickLaunchToConfig()
    {
        CommitQuickLaunchEditor(showValidation: false);

        _config.QuickLaunchItems = _quickLaunchItems
            .Select(item => new QuickLaunchItemConfig
            {
                Id = item.Id,
                Name = item.Name.Trim(),
                Path = item.Path.Trim(),
                Category = NormalizeQuickLaunchCategory(item.Category),
                Arguments = item.Arguments.Trim(),
                IsEnabled = item.IsEnabled
            })
            .ToList();

        SyncLegacyProgramPaths();
    }

    private void SyncLegacyProgramPaths()
    {
        string PathFor(string id, string fallback) =>
            _quickLaunchItems.FirstOrDefault(item =>
                item.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?.Path ?? fallback;

        _config.WowOriginalExe = PathFor("WowOriginal", _config.WowOriginalExe);
        _config.WowDevExe = PathFor("WowDev", _config.WowDevExe);
        _config.NoggitRedExe = PathFor("NoggitRed", _config.NoggitRedExe);
        _config.Noggit3Exe = PathFor("Noggit3", _config.Noggit3Exe);
        _config.WarcraftXLExe = PathFor("WarcraftXL", _config.WarcraftXLExe);
        _config.MpqEditorExe = PathFor("MpqEditor", _config.MpqEditorExe);
        _config.BlenderExe = PathFor("Blender", _config.BlenderExe);
        _config.VsCodeExe = PathFor("VSCode", _config.VsCodeExe);
        _config.VisualStudioExe = PathFor("VisualStudio", _config.VisualStudioExe);
        _config.HeidiSqlExe = PathFor("HeidiSQL", _config.HeidiSqlExe);
        _config.MySqlExe = PathFor("MySQL", _config.MySqlExe);
        _config.CascExplorerExe = PathFor("CASCExplorer", _config.CascExplorerExe);
        _config.BlpConverterExe = PathFor("BLPConverter", _config.BlpConverterExe);
        _config.TrinityBuildScript = PathFor("TrinityBuild", _config.TrinityBuildScript);
    }

    private void RefreshQuickLaunchPresentation()
    {
        if (QuickLaunchPanel is null || QuickLaunchSettingsList is null)
            return;

        foreach (QuickLaunchItemViewModel item in _quickLaunchItems)
            item.CategoryLabel = QuickLaunchCategoryLabel(item.Category);

        QuickLaunchSettingsList.Items.Refresh();
        BuildQuickLaunchPanel();
        RefreshCommandPaletteCatalog();
    }

    private void BuildQuickLaunchPanel()
    {
        QuickLaunchPanel.Children.Clear();

        (string Category, string Key)[] categories =
        [
            ("GameClients", "Quick.Category.GameClients"),
            ("Tools", "Quick.Category.Tools"),
            ("Development", "Quick.Category.Development")
        ];

        int visibleCount = 0;

        foreach ((string category, string key) in categories)
        {
            List<QuickLaunchItemViewModel> items = _quickLaunchItems
                .Where(item => item.IsEnabled &&
                    NormalizeQuickLaunchCategory(item.Category) == category)
                .ToList();

            if (items.Count == 0) continue;

            TextBlock section = new()
            {
                Text = T(key),
                Style = FindResource("QuickLaunchSection") as Style,
                Tag = "SidebarSection",
                Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible
            };
            QuickLaunchPanel.Children.Add(section);

            foreach (QuickLaunchItemViewModel item in items)
            {
                Button button = new()
                {
                    Style = FindResource("ToolButton") as Style,
                    Tag = item.Id,
                    ToolTip = $"{item.Name}\n{item.Path}",
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                button.Click += QuickLaunch_Click;

                Grid grid = new();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = _sidebarCollapsed ? new GridLength(1, GridUnitType.Star) : new GridLength(38) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = _sidebarCollapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star) });

                Border iconFrame = new()
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromRgb(15, 24, 39)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(43, 73, 104)),
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Grid iconGrid = new();
                iconGrid.Children.Add(new TextBlock
                {
                    Text = item.Initials,
                    Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                    FontSize = 9,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });

                if (item.IconSource is not null)
                {
                    iconGrid.Children.Add(new Image
                    {
                        Source = item.IconSource,
                        Width = 23,
                        Height = 23,
                        Stretch = Stretch.Uniform
                    });
                }

                iconFrame.Child = iconGrid;
                grid.Children.Add(iconFrame);

                TextBlock label = new()
                {
                    Text = item.Name,
                    Style = FindResource("QuickLaunchLabel") as Style,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Tag = "SidebarLabel",
                    Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible
                };
                Grid.SetColumn(label, 1);
                grid.Children.Add(label);

                button.Content = grid;
                QuickLaunchPanel.Children.Add(button);
                visibleCount++;
            }
        }

        if (visibleCount == 0)
        {
            QuickLaunchPanel.Children.Add(new TextBlock
            {
                Text = T("Quick.Manager.Empty"),
                Foreground = new SolidColorBrush(Color.FromRgb(138, 151, 172)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12),
                TextAlignment = TextAlignment.Center
            });
        }
    }

    private void QuickLaunchSettingsList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (QuickLaunchSettingsList.SelectedItem is not
            QuickLaunchItemViewModel item)
        {
            ClearQuickLaunchEditor();
            return;
        }

        QuickLaunchNameBox.Text = item.Name;
        QuickLaunchPathBox.Text = item.Path;
        QuickLaunchArgumentsBox.Text = item.Arguments;
        QuickLaunchEnabledCheck.IsChecked = item.IsEnabled;
        SelectQuickLaunchCategory(item.Category);
    }

    private void ClearQuickLaunchEditor()
    {
        QuickLaunchNameBox.Text = string.Empty;
        QuickLaunchPathBox.Text = string.Empty;
        QuickLaunchArgumentsBox.Text = string.Empty;
        QuickLaunchEnabledCheck.IsChecked = true;
        SelectQuickLaunchCategory("Tools");
    }

    private bool CommitQuickLaunchEditor(bool showValidation = true)
    {
        if (QuickLaunchSettingsList.SelectedItem is not
            QuickLaunchItemViewModel item)
            return true;

        string name = QuickLaunchNameBox.Text.Trim();
        string path = QuickLaunchPathBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(path))
        {
            if (showValidation)
                MessageBox.Show(T("Quick.Validation"), "PDS");
            return false;
        }

        item.Name = name;
        item.Path = path;
        item.Category = SelectedQuickLaunchCategory();
        item.CategoryLabel = QuickLaunchCategoryLabel(item.Category);
        item.Arguments = QuickLaunchArgumentsBox.Text.Trim();
        item.IsEnabled = QuickLaunchEnabledCheck.IsChecked == true;
        item.IconSource = LoadProgramIcon(path);

        QuickLaunchSettingsList.Items.Refresh();
        BuildQuickLaunchPanel();
        return true;
    }

    private void QuickLaunchApply_Click(object sender, RoutedEventArgs e) =>
        CommitQuickLaunchEditor();

    private void QuickLaunchAdd_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog dialog = CreateProgramDialog();
        if (dialog.ShowDialog() != true) return;

        QuickLaunchItemViewModel item = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = GetFriendlyProgramName(dialog.FileName),
            Path = dialog.FileName,
            Category = SelectedQuickLaunchCategory(),
            Arguments = string.Empty,
            IsEnabled = true,
            IconSource = LoadProgramIcon(dialog.FileName)
        };
        item.CategoryLabel = QuickLaunchCategoryLabel(item.Category);

        _quickLaunchItems.Add(item);
        QuickLaunchSettingsList.SelectedItem = item;
        QuickLaunchSettingsList.ScrollIntoView(item);
        RefreshQuickLaunchPresentation();
    }

    private void QuickLaunchRemove_Click(object sender, RoutedEventArgs e)
    {
        if (QuickLaunchSettingsList.SelectedItem is not
            QuickLaunchItemViewModel item)
            return;

        MessageBoxResult result = MessageBox.Show(
            T("Quick.RemoveConfirm"),
            "PDS",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        int index = _quickLaunchItems.IndexOf(item);
        _quickLaunchItems.Remove(item);
        RefreshQuickLaunchPresentation();

        if (_quickLaunchItems.Count > 0)
            QuickLaunchSettingsList.SelectedIndex = Math.Min(index, _quickLaunchItems.Count - 1);
        else
            ClearQuickLaunchEditor();
    }

    private void QuickLaunchMoveUp_Click(object sender, RoutedEventArgs e) =>
        MoveSelectedQuickLaunch(-1);

    private void QuickLaunchMoveDown_Click(object sender, RoutedEventArgs e) =>
        MoveSelectedQuickLaunch(1);

    private void MoveSelectedQuickLaunch(int direction)
    {
        if (QuickLaunchSettingsList.SelectedItem is not
            QuickLaunchItemViewModel item)
            return;

        string category = NormalizeQuickLaunchCategory(item.Category);
        List<QuickLaunchItemViewModel> categoryItems = _quickLaunchItems
            .Where(candidate =>
                NormalizeQuickLaunchCategory(candidate.Category) == category)
            .ToList();

        int categoryIndex = categoryItems.IndexOf(item);
        int targetCategoryIndex = categoryIndex + direction;

        if (targetCategoryIndex < 0 ||
            targetCategoryIndex >= categoryItems.Count)
            return;

        QuickLaunchItemViewModel target =
            categoryItems[targetCategoryIndex];

        int oldIndex = _quickLaunchItems.IndexOf(item);
        int targetIndex = _quickLaunchItems.IndexOf(target);
        _quickLaunchItems.Move(oldIndex, targetIndex);

        QuickLaunchSettingsList.SelectedItem = item;
        RefreshQuickLaunchPresentation();
    }

    private void QuickLaunchBrowse_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog dialog = CreateProgramDialog();
        string current = QuickLaunchPathBox.Text.Trim();

        if (File.Exists(current))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(current);
            dialog.FileName = Path.GetFileName(current);
        }

        if (dialog.ShowDialog() != true) return;

        QuickLaunchPathBox.Text = dialog.FileName;
        if (string.IsNullOrWhiteSpace(QuickLaunchNameBox.Text))
            QuickLaunchNameBox.Text = GetFriendlyProgramName(dialog.FileName);
    }

    private OpenFileDialog CreateProgramDialog() =>
        new()
        {
            Title = T("Quick.Browse"),
            Filter =
                "Programs (*.exe;*.bat;*.cmd;*.com;*.lnk)|*.exe;*.bat;*.cmd;*.com;*.lnk|" +
                "All files (*.*)|*.*",
            CheckFileExists = true
        };

    private static string GetFriendlyProgramName(string path)
    {
        try
        {
            if (Path.GetExtension(path).Equals(
                    ".exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                string? description =
                    FileVersionInfo.GetVersionInfo(path).FileDescription;

                if (!string.IsNullOrWhiteSpace(description))
                    return description.Trim();
            }
        }
        catch
        {
            // Fall back to the file name.
        }

        return Path.GetFileNameWithoutExtension(path)
            .Replace('.', ' ')
            .Trim();
    }

    private string SelectedQuickLaunchCategory() =>
        (QuickLaunchCategoryBox.SelectedItem as ComboBoxItem)
            ?.Tag?.ToString() is string category
                ? NormalizeQuickLaunchCategory(category)
                : "Tools";

    private void SelectQuickLaunchCategory(string category)
    {
        string normalized = NormalizeQuickLaunchCategory(category);

        foreach (ComboBoxItem item in QuickLaunchCategoryBox.Items)
        {
            if (string.Equals(
                    item.Tag?.ToString(),
                    normalized,
                    StringComparison.OrdinalIgnoreCase))
            {
                QuickLaunchCategoryBox.SelectedItem = item;
                return;
            }
        }

        QuickLaunchCategoryBox.SelectedIndex = 1;
    }

    private static string NormalizeQuickLaunchCategory(string? category) =>
        category?.Trim().ToLowerInvariant() switch
        {
            "gameclients" or "game clients" or "clients" => "GameClients",
            "development" or "dev" => "Development",
            _ => "Tools"
        };

    private string QuickLaunchCategoryLabel(string? category) =>
        NormalizeQuickLaunchCategory(category) switch
        {
            "GameClients" => T("Quick.Category.GameClients"),
            "Development" => T("Quick.Category.Development"),
            _ => T("Quick.Category.Tools")
        };

    private string LegacyProgramPath(string key) => key switch
    {
        "WowOriginal" => _config.WowOriginalExe,
        "WowDev" => _config.WowDevExe,
        "NoggitRed" => _config.NoggitRedExe,
        "Noggit3" => _config.Noggit3Exe,
        "WarcraftXL" => _config.WarcraftXLExe,
        "MpqEditor" => _config.MpqEditorExe,
        "Blender" => _config.BlenderExe,
        "VSCode" => _config.VsCodeExe,
        "VisualStudio" => _config.VisualStudioExe,
        "HeidiSQL" => _config.HeidiSqlExe,
        "MySQL" => _config.MySqlExe,
        "CASCExplorer" => _config.CascExplorerExe,
        "BLPConverter" => _config.BlpConverterExe,
        "TrinityBuild" => _config.TrinityBuildScript,
        _ => string.Empty
    };

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitQuickLaunchEditor()) return;

        _config.Language = SelectedLanguageCode;
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        SaveQuickLaunchToConfig();
        SaveAiSettings();
        _configService.Save(_config);
        BuildPatchProfiles();
        RefreshFileTrees();
        RefreshStatusCards();
        ApplyLanguage();
        AddActivity(T("Activity.SettingsSaved"));
        MessageBox.Show(T("Settings.Saved"), "PDS");
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string textBoxName ||
            FindName(textBoxName) is not TextBox targetBox)
            return;

        OpenFolderDialog dialog = new()
        {
            Title = T("Settings.SelectFolder"),
            InitialDirectory = Directory.Exists(targetBox.Text)
                ? targetBox.Text
                : _config.WorkspaceRoot
        };

        if (dialog.ShowDialog() == true)
            targetBox.Text = dialog.FolderName;
    }

    private void QuickLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.Tag is not string key)
            return;

        QuickLaunchItemViewModel? item = _quickLaunchItems.FirstOrDefault(
            candidate => candidate.Id.Equals(
                key,
                StringComparison.OrdinalIgnoreCase));

        string path = item?.Path ?? LegacyProgramPath(key);
        string name = item?.Name ?? key;
        string arguments = item?.Arguments ?? string.Empty;

        LaunchPath(path, name, arguments);
        AddActivity(name + " " + T("Activity.Started"));
    }

    private void LaunchPath(string path, string label, string arguments = "")
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                MessageBox.Show(
                    T("Quick.NotFound") + $"\n\n{label}\n{path}",
                    "PDS");
                return;
            }

            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                Arguments = arguments,
                WorkingDirectory = Directory.Exists(path)
                    ? path
                    : Path.GetDirectoryName(path) ?? Environment.CurrentDirectory
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "PDS");
        }
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e) =>
        OpenFolder(_config.ProjectRoot);

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(
                "explorer.exe",
                $"\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int attributeValue,
        int attributeSize);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct ShellFileInfo
    {
        public IntPtr IconHandle;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SHGetFileInfo(
        string path,
        uint fileAttributes,
        ref ShellFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr iconHandle);

    private const uint ShellIcon = 0x000000100;
    private const uint ShellSmallIcon = 0x000000001;

    private static ImageSource? LoadProgramIcon(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        ShellFileInfo info = new();
        IntPtr result = SHGetFileInfo(
            path,
            0,
            ref info,
            (uint)Marshal.SizeOf<ShellFileInfo>(),
            ShellIcon | ShellSmallIcon);

        if (result == IntPtr.Zero || info.IconHandle == IntPtr.Zero)
            return null;

        try
        {
            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                info.IconHandle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(24, 24));
            source.Freeze();
            return source;
        }
        finally
        {
            DestroyIcon(info.IconHandle);
        }
    }
    #endregion

    #region Status/server
    private void RefreshStatusCards()
    {
        WowOriginalStatus.Text = File.Exists(_config.WowOriginalExe) ? T("Status.Ready") : T("Status.PathMissing");
        WowDevStatus.Text = File.Exists(_config.WowDevExe) ? T("Status.Ready") : T("Status.PathMissing");
        ServerNameText.Text = _config.ServerName;
        ProjectNameText.Text = _config.ProjectName;
        ProjectMapText.Text = $"{_config.ProjectSubtitle} • WoW {_config.WowVersion} (ID: {_config.MapId})";
        HeaderContextText.Text = $"WoW {_config.WowVersion}  •  {_activeProject.CoreType}  •  {_config.ProjectName}  •  Modding  •  Automation";
        PatchVersionText.Text = _config.PatchVersion;
        FooterPathText.Text = _config.ProjectRoot;
        LastBackupText.Text = LatestFile(_config.BackupRoot, "*.zip")?.LastWriteTime.ToString("dd.MM.yyyy HH:mm") ?? T("Status.NoBackup");
        FileInfo? patch = LatestFile(_config.PatchRoot, "*.MPQ") ?? LatestFile(_config.PatchRoot, "*.zip");
        PatchDateText.Text = patch?.LastWriteTime.ToString("dd.MM.yyyy HH:mm") ?? T("Status.NoPatch");
        FileInfo? export = LatestFile(_config.ExportRoot, "*");
        LastExportText.Text = export?.LastWriteTime.ToString("dd.MM.yyyy HH:mm") ?? T("Status.NoExport");
        if (string.IsNullOrWhiteSpace(LastBuildText.Text) || Localization.IsAnyTranslation(LastBuildText.Text, "Status.NoBuild"))
            LastBuildText.Text = T("Status.NoBuild");
        if (Localization.IsAnyTranslation(LastBuildState.Text, "Status.Ready"))
            LastBuildState.Text = T("Status.Ready");
        LastExportState.Text = T("Status.Ready") + "  ●";
        RefreshProjectOverviewMetrics();
    }

    private void RefreshProjectOverviewMetrics()
    {
        if (ProjectOverviewStatusText is null)
            return;

        int totalTasks = _tasks.Count;
        int completedTasks = _tasks.Count(task => task.IsDone);
        int openTasks = Math.Max(0, totalTasks - completedTasks);

        int modules = 0;
        if (_assets.Any(asset => asset.Type == "WMO")) modules++;
        if (_assets.Any(asset => asset.Type == "M2")) modules++;
        if (_assets.Any(asset => asset.Type is "BLP" or "PNG" or "JPG" or "JPEG" or "DDS")) modules++;
        if (_assets.Any(asset => asset.Type is "ADT" or "WDT")) modules++;
        if (_assets.Any(asset => asset.Type == "SQL")) modules++;
        if (_assets.Any(asset => asset.Type is "LUA" or "XML" or "CS" or "CPP")) modules++;

        int warnings = 0;
        string[] importantFolders =
        [
            _config.ProjectRoot,
            _config.AssetRoot,
            _config.ExportRoot,
            _config.BackupRoot,
            _config.PatchRoot
        ];
        warnings += importantFolders.Count(path =>
            string.IsNullOrWhiteSpace(path) || !Directory.Exists(path));
        warnings += _assetDependencyIssues.Count(issue =>
            !string.Equals(issue.Severity, "Info", StringComparison.OrdinalIgnoreCase));
        warnings += _professionalValidationIssues.Count(issue => !issue.IsOk);

        int taskProgress = totalTasks == 0
            ? 0
            : (int)Math.Round(completedTasks * 100d / totalTasks);
        int moduleProgress = modules * 100 / 6;
        int progress = totalTasks == 0
            ? moduleProgress
            : (int)Math.Round(taskProgress * 0.65 + moduleProgress * 0.35);
        progress = Math.Clamp(progress, 0, 100);

        string status;
        Brush statusBrush;
        if (warnings > 0)
        {
            status = "Prüfung erforderlich";
            statusBrush = Brushes.Orange;
        }
        else if (progress >= 100)
        {
            status = "Bereit";
            statusBrush = Brushes.LimeGreen;
        }
        else if (progress > 0 || modules > 0 || totalTasks > 0)
        {
            status = "In Entwicklung";
            statusBrush = Brushes.DeepSkyBlue;
        }
        else
        {
            status = "Neu";
            statusBrush = Brushes.SlateGray;
        }

        ProjectOverviewStatusText.Text = status;
        ProjectOverviewStatusDot.Fill = statusBrush;
        ProjectOverviewProgressText.Text = $"{progress} %";
        ProjectOverviewProgressFill.Width = Math.Max(
            1,
            ProjectOverviewProgressTrack.ActualWidth * progress / 100d);
        ProjectOverviewModulesText.Text = modules.ToString("N0");
        ProjectOverviewTasksText.Text = $"{openTasks:N0} offen";
        ProjectOverviewWarningsText.Text = warnings.ToString("N0");
        ProjectOverviewWarningsText.Foreground = warnings > 0
            ? Brushes.Orange
            : new SolidColorBrush(Color.FromRgb(234, 246, 255));
        ProjectOverviewProfilesText.Text = Math.Max(1, _projects.Count).ToString("N0");
    }
    private void ProjectOverviewHealth_Click(object sender, MouseButtonEventArgs e)
    {
        OpenProjectHealthCenter_Click(sender, new RoutedEventArgs());
        e.Handled = true;
    }

    private void ProjectOverviewTasks_Click(object sender, MouseButtonEventArgs e)
    {
        TasksNav_Click(sender, new RoutedEventArgs());
        e.Handled = true;
    }

    private void ProjectOverviewModules_Click(object sender, MouseButtonEventArgs e)
    {
        AssetsNav_Click(sender, new RoutedEventArgs());
        e.Handled = true;
    }

    private void ProjectOverviewProfiles_Click(object sender, MouseButtonEventArgs e)
    {
        SettingsNav_Click(sender, new RoutedEventArgs());
        e.Handled = true;
    }

    private static FileInfo? LatestFile(string folder, string pattern)
    {
        try { return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles(pattern, SearchOption.AllDirectories).OrderByDescending(x => x.LastWriteTime).FirstOrDefault() : null; } catch { return null; }
    }
    private async void RefreshServer_Click(object sender, RoutedEventArgs e) => await RefreshServerStatusAsync();
    private async Task RefreshServerStatusAsync()
    {
        ServerStatusText.Text = T("Status.Checking"); ServerStatusDot.Fill = Brushes.Gray;
        try { using TcpClient client = new(); using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2)); await client.ConnectAsync(_config.ServerHost, _config.ServerPort, cts.Token); ServerStatusText.Text = T("Status.Online"); ServerStatusDot.Fill = Brushes.Lime; }
        catch { ServerStatusText.Text = T("Status.Offline"); ServerStatusDot.Fill = Brushes.OrangeRed; }
    }
    #endregion

    #region Files
    private void RefreshFiles_Click(object sender, RoutedEventArgs e)
    {
        _fileStatisticsDirty = true;
        RefreshFileTrees();
    }

    private void FileFilter_Changed(object sender, RoutedEventArgs e)
    {
        // TextBox/ComboBox events can fire while InitializeComponent is still
        // constructing the Files page. Later named controls do not exist yet.
        if (!_uiReady || !IsLoaded || FilesTree is null)
            return;

        RefreshFilesTreeView(resetPreview: false);
    }

    private void RefreshFileTrees()
    {
        if (DashboardFileTree is null || FilesTree is null)
            return;

        DashboardFileTree.Items.Clear();

        if (!Directory.Exists(_config.ProjectRoot))
        {
            FilesTree.Items.Clear();
            FileCurrentRootText.Text = "Projektordner nicht gefunden";
            FileBrowserSummaryText.Text = "Der konfigurierte Projektordner ist derzeit nicht erreichbar.";
            FileFolderCountText.Text = "0";
            FileFileCountText.Text = "0";
            FileTotalSizeText.Text = "0 B";
            FileSelectionStatusText.Text = "Keine Auswahl";
            FileBreadcrumbPanel.Children.Clear();
            return;
        }

        if (string.IsNullOrWhiteSpace(_fileCurrentDirectory) ||
            !Directory.Exists(_fileCurrentDirectory))
        {
            _fileCurrentDirectory = Path.GetFullPath(_config.ProjectRoot);
            _fileBackHistory.Clear();
            _fileForwardHistory.Clear();
        }

        TreeViewItem dashboardRoot = CreateTreeRoot(
            _config.ProjectRoot,
            depth: 3,
            applyFilter: false);
        DashboardFileTree.Items.Add(dashboardRoot);
        dashboardRoot.IsExpanded = true;

        RefreshFilesTreeView(resetPreview: true);
        UpdateFileBrowserStatistics();
        UpdateFileNavigationState();
    }

    private void RefreshFilesTreeView(bool resetPreview)
    {
        if (FilesTree is null || !Directory.Exists(_fileCurrentDirectory))
            return;

        FilesTree.Items.Clear();

        if (resetPreview)
        {
            HideFilePreviewPanel();
            ResetSelectedFileDetails();
        }

        TreeViewItem root = CreateTreeRoot(
            _fileCurrentDirectory,
            depth: 6,
            applyFilter: true);
        FilesTree.Items.Add(root);
        root.IsExpanded = true;

        FileCurrentRootText.Text = _fileCurrentDirectory;
        BuildFileBreadcrumbs();
        UpdateFileBrowserSummary();
        UpdateFileNavigationState();
    }

    private TreeViewItem CreateTreeRoot(
        string path,
        int depth,
        bool applyFilter)
    {
        TreeViewItem root = CreateTreeNode(path, isDirectory: true, isRoot: true);
        AddTreeChildren(root, path, depth, applyFilter);
        return root;
    }

    private TreeViewItem CreateTreeNode(
        string path,
        bool isDirectory,
        bool isRoot = false)
    {
        string name = isRoot
            ? new DirectoryInfo(path).Name
            : Path.GetFileName(path);

        if (string.IsNullOrWhiteSpace(name))
            name = path;

        Grid header = new()
        {
            ToolTip = path
        };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock icon = new()
        {
            Text = GetFileIcon(path, isDirectory),
            Foreground = CreateFrozenBrush(isDirectory ? "#38BDF8" : FileIconColor(path)),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(icon);

        TextBlock label = new()
        {
            Text = name,
            Foreground = CreateFrozenBrush(isDirectory ? "#EAF8FF" : "#D7E3F4"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 520
        };
        Grid.SetColumn(label, 1);
        header.Children.Add(label);

        if (!isDirectory)
        {
            string extension = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(extension))
            {
                Border badge = new()
                {
                    Background = CreateFrozenBrush("#111A2B"),
                    BorderBrush = CreateFrozenBrush("#24324A"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = extension,
                        Foreground = CreateFrozenBrush("#8A97AC"),
                        FontSize = 8
                    }
                };
                Grid.SetColumn(badge, 2);
                header.Children.Add(badge);
            }
        }

        return new TreeViewItem
        {
            Header = header,
            Tag = path
        };
    }

    private static string GetFileIcon(string path, bool isDirectory)
    {
        if (isDirectory)
            return "▰";

        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".lua" or ".cs" or ".cpp" or ".h" or ".xml" => "⌨",
            ".sql" or ".dbc" or ".db2" or ".json" or ".csv" => "▤",
            ".blp" or ".png" or ".jpg" or ".jpeg" or ".dds" or ".tga" => "▧",
            ".m2" or ".skin" or ".wmo" => "◇",
            ".adt" or ".wdt" => "⌗",
            ".wav" or ".mp3" or ".ogg" => "♫",
            ".md" or ".txt" or ".pdf" or ".doc" or ".docx" => "▱",
            ".zip" or ".7z" or ".rar" or ".mpq" => "▣",
            _ => "◆"
        };
    }

    private static string FileIconColor(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".lua" or ".cs" or ".cpp" or ".h" or ".xml" => "#67E8F9",
            ".sql" or ".dbc" or ".db2" or ".json" or ".csv" => "#8FD9FF",
            ".blp" or ".png" or ".jpg" or ".jpeg" or ".dds" or ".tga" => "#38BDF8",
            ".m2" or ".skin" or ".wmo" => "#A5F3FC",
            ".adt" or ".wdt" => "#22D3EE",
            ".wav" or ".mp3" or ".ogg" => "#8B5CF6",
            ".zip" or ".7z" or ".rar" or ".mpq" => "#FBBF24",
            _ => "#9EACC1"
        };

    private bool AddTreeChildren(
        TreeViewItem parent,
        string path,
        int depth,
        bool applyFilter)
    {
        if (depth <= 0)
            return false;

        bool addedAny = false;

        try
        {
            foreach (string dir in Directory
                         .EnumerateDirectories(path)
                         .OrderBy(value => value)
                         .Take(200))
            {
                TreeViewItem child = CreateTreeNode(dir, isDirectory: true);
                bool childHasMatches = AddTreeChildren(
                    child,
                    dir,
                    depth - 1,
                    applyFilter);

                if (!applyFilter || ShouldIncludeDirectory(dir, childHasMatches))
                {
                    parent.Items.Add(child);
                    addedAny = true;
                }
            }

            foreach (string file in Directory
                         .EnumerateFiles(path)
                         .OrderBy(value => value)
                         .Take(500))
            {
                if (applyFilter && !FileMatchesFilter(file))
                    continue;

                parent.Items.Add(CreateTreeNode(file, isDirectory: false));
                addedAny = true;
            }
        }
        catch
        {
            // Unzugängliche Verzeichnisse werden übersprungen.
        }

        return addedAny;
    }

    private bool ShouldIncludeDirectory(
        string path,
        bool hasVisibleChildren)
    {
        string filter = GetFileTypeFilter();
        bool matchesSearch = PathMatchesFileSearch(path);

        return filter switch
        {
            "folders" => matchesSearch || hasVisibleChildren ||
                         string.IsNullOrWhiteSpace(GetFileSearchQuery()),
            "scripts" or "data" or "assets" or "docs" => hasVisibleChildren,
            _ => matchesSearch || hasVisibleChildren ||
                 string.IsNullOrWhiteSpace(GetFileSearchQuery())
        };
    }

    private bool FileMatchesFilter(string path)
    {
        if (!PathMatchesFileSearch(path))
            return false;

        string filter = GetFileTypeFilter();
        string extension = Path.GetExtension(path).ToLowerInvariant();

        return filter switch
        {
            "all" => true,
            "folders" => false,
            "scripts" => extension is ".lua" or ".xml" or ".cs" or
                ".cpp" or ".h" or ".sql" or ".json" or ".ini" or
                ".conf" or ".md" or ".txt" or ".log",
            "data" => extension is ".json" or ".ini" or ".conf" or
                ".csv" or ".dbc" or ".db2" or ".sql" or ".xml",
            "assets" => extension is ".blp" or ".png" or ".jpg" or
                ".jpeg" or ".dds" or ".tga" or ".m2" or ".skin" or
                ".wmo" or ".adt" or ".wdt" or ".wav" or ".mp3" or
                ".ogg" or ".mpq",
            "docs" => extension is ".md" or ".txt" or ".pdf" or
                ".doc" or ".docx",
            _ => true
        };
    }

    private bool PathMatchesFileSearch(string path)
    {
        string query = GetFileSearchQuery();
        if (string.IsNullOrWhiteSpace(query))
            return true;

        return path.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               Path.GetFileName(path).Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase);
    }

    private string GetFileSearchQuery() =>
        FileSearchBox?.Text?.Trim() ?? string.Empty;

    private string GetFileTypeFilter() =>
        (FileTypeFilterBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ??
        "all";

    private void UpdateFileBrowserStatistics()
    {
        if (_fileStatisticsDirty)
        {
            (_cachedFileFolderCount, _cachedFileCount, _cachedFileTotalSize) =
                ScanFileBrowserStatistics(_config.ProjectRoot);
            _fileStatisticsDirty = false;
        }

        FileFolderCountText.Text = _cachedFileFolderCount.ToString("N0");
        FileFileCountText.Text = _cachedFileCount.ToString("N0");
        FileTotalSizeText.Text = FormatPaletteFileSize(_cachedFileTotalSize);
        FileSelectionStatusText.Text = string.IsNullOrWhiteSpace(_selectedTreePath)
            ? "Keine Auswahl"
            : Path.GetFileName(_selectedTreePath);
    }

    private static (long folders, long files, long size)
        ScanFileBrowserStatistics(string rootPath)
    {
        long folders = 0;
        long files = 0;
        long size = 0;

        Stack<string> pending = new();
        pending.Push(rootPath);

        while (pending.Count > 0)
        {
            string directory = pending.Pop();

            try
            {
                foreach (string childDirectory in
                         Directory.EnumerateDirectories(directory))
                {
                    folders++;
                    pending.Push(childDirectory);
                }
            }
            catch { }

            try
            {
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    files++;
                    try { size += new FileInfo(file).Length; }
                    catch { }
                }
            }
            catch { }
        }

        return (folders, files, size);
    }

    private void UpdateFileBrowserSummary()
    {
        int folders = 0;
        int files = 0;

        if (FilesTree.Items.Count > 0 &&
            FilesTree.Items[0] is TreeViewItem root)
        {
            CountVisibleTreeItems(
                root,
                ref folders,
                ref files,
                skipRoot: true);
        }

        string mode = string.IsNullOrWhiteSpace(GetFileSearchQuery()) &&
                      GetFileTypeFilter() == "all"
            ? "Gesamtübersicht"
            : "Gefilterte Ansicht";

        FileBrowserSummaryText.Text =
            $"{mode} • {folders:N0} Ordner • {files:N0} Dateien sichtbar";
    }

    private static void CountVisibleTreeItems(
        TreeViewItem item,
        ref int folders,
        ref int files,
        bool skipRoot = false)
    {
        if (!skipRoot && item.Tag is string path)
        {
            if (Directory.Exists(path))
                folders++;
            else if (File.Exists(path))
                files++;
        }

        foreach (TreeViewItem child in item.Items.OfType<TreeViewItem>())
            CountVisibleTreeItems(child, ref folders, ref files);
    }

    private void BuildFileBreadcrumbs()
    {
        if (FileBreadcrumbPanel is null)
            return;

        FileBreadcrumbPanel.Children.Clear();

        string projectRoot = Path.GetFullPath(_config.ProjectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string current = Path.GetFullPath(_fileCurrentDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        AddFileBreadcrumbButton(
            new DirectoryInfo(projectRoot).Name,
            projectRoot,
            isLast: string.Equals(
                projectRoot,
                current,
                StringComparison.OrdinalIgnoreCase));

        if (string.Equals(projectRoot, current, StringComparison.OrdinalIgnoreCase))
            return;

        string relative = Path.GetRelativePath(projectRoot, current);
        if (relative.StartsWith("..", StringComparison.Ordinal))
        {
            AddFileBreadcrumbButton(current, current, isLast: true);
            return;
        }

        string accumulated = projectRoot;
        string[] parts = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        for (int index = 0; index < parts.Length; index++)
        {
            accumulated = Path.Combine(accumulated, parts[index]);
            AddFileBreadcrumbButton(
                parts[index],
                accumulated,
                isLast: index == parts.Length - 1);
        }
    }

    private void AddFileBreadcrumbButton(
        string label,
        string path,
        bool isLast)
    {
        if (FileBreadcrumbPanel.Children.Count > 0)
        {
            FileBreadcrumbPanel.Children.Add(new TextBlock
            {
                Text = "›",
                Foreground = CreateFrozenBrush("#65758B"),
                FontSize = 15,
                Margin = new Thickness(4, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        Button button = new()
        {
            Content = label,
            Tag = path,
            Style = FindResource(isLast ? "NeonButton" : "FlatButton") as Style,
            MinHeight = 28,
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0),
            FontSize = 10,
            ToolTip = path
        };
        button.Click += FileBreadcrumb_Click;
        FileBreadcrumbPanel.Children.Add(button);
    }

    private void FileBreadcrumb_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string path)
            NavigateFileBrowser(path, addHistory: true, addRecent: false);
    }

    private void NavigateFileBrowser(
        string path,
        bool addHistory,
        bool addRecent = true)
    {
        if (File.Exists(path))
        {
            OpenFilePath(path);
            return;
        }

        if (!Directory.Exists(path))
            return;

        string normalized = Path.GetFullPath(path);
        if (string.Equals(
                normalized,
                _fileCurrentDirectory,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (addHistory && Directory.Exists(_fileCurrentDirectory))
        {
            _fileBackHistory.Push(_fileCurrentDirectory);
            _fileForwardHistory.Clear();
        }

        _fileCurrentDirectory = normalized;
        _selectedTreePath = string.Empty;

        if (addRecent)
            AddFileRecent(normalized);

        RefreshFilesTreeView(resetPreview: true);
    }

    private void FileBack_Click(object sender, RoutedEventArgs e)
    {
        if (_fileBackHistory.Count == 0)
            return;

        if (Directory.Exists(_fileCurrentDirectory))
            _fileForwardHistory.Push(_fileCurrentDirectory);

        string destination = _fileBackHistory.Pop();
        if (Directory.Exists(destination))
        {
            _fileCurrentDirectory = destination;
            RefreshFilesTreeView(resetPreview: true);
        }
    }

    private void FileForward_Click(object sender, RoutedEventArgs e)
    {
        if (_fileForwardHistory.Count == 0)
            return;

        if (Directory.Exists(_fileCurrentDirectory))
            _fileBackHistory.Push(_fileCurrentDirectory);

        string destination = _fileForwardHistory.Pop();
        if (Directory.Exists(destination))
        {
            _fileCurrentDirectory = destination;
            RefreshFilesTreeView(resetPreview: true);
        }
    }

    private void FileUp_Click(object sender, RoutedEventArgs e)
    {
        string projectRoot = Path.GetFullPath(_config.ProjectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string current = Path.GetFullPath(_fileCurrentDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(projectRoot, current, StringComparison.OrdinalIgnoreCase))
            return;

        DirectoryInfo? parent = Directory.GetParent(_fileCurrentDirectory);
        if (parent is not null)
            NavigateFileBrowser(parent.FullName, addHistory: true);
    }

    private void FileHome_Click(object sender, RoutedEventArgs e) =>
        NavigateFileBrowser(_config.ProjectRoot, addHistory: true, addRecent: false);

    private void UpdateFileNavigationState()
    {
        if (FileBackButton is null || FileForwardButton is null ||
            FileUpButton is null)
        {
            return;
        }

        FileBackButton.IsEnabled = _fileBackHistory.Count > 0;
        FileForwardButton.IsEnabled = _fileForwardHistory.Count > 0;

        string projectRoot = Path.GetFullPath(_config.ProjectRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string current = Path.GetFullPath(_fileCurrentDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        FileUpButton.IsEnabled =
            !string.Equals(projectRoot, current, StringComparison.OrdinalIgnoreCase) &&
            Directory.GetParent(_fileCurrentDirectory) is not null;
    }

    private void FileTree_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem item ||
            item.Tag is not string path)
        {
            HideFilePreviewPanel();
            ResetSelectedFileDetails();
            return;
        }

        _selectedTreePath = path;
        SelectedFilePathText.Text = path;
        FileSelectionStatusText.Text = Path.GetFileName(path);
        ShowFilePreviewPanel();
        UpdateSelectedFavoriteButton();

        if (Directory.Exists(path))
        {
            PopulateFolderPreview(path);
            return;
        }

        if (File.Exists(path))
        {
            PopulateFilePreview(path);
            return;
        }

        ResetSelectedFileDetails();
        FilePreviewBox.Text = "Der ausgewählte Eintrag ist nicht mehr verfügbar.";
    }

    private void FileTree_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FilesTree.SelectedItem is not TreeViewItem item ||
            item.Tag is not string path)
        {
            return;
        }

        if (Directory.Exists(path))
            NavigateFileBrowser(path, addHistory: true);
        else if (File.Exists(path))
            OpenFilePath(path);

        e.Handled = true;
    }

    private void OpenSelectedFile_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_selectedTreePath))
            OpenFilePath(_selectedTreePath);
        else if (Directory.Exists(_selectedTreePath))
            NavigateFileBrowser(_selectedTreePath, addHistory: true);
    }

    private void NavigateSelectedFolder_Click(object sender, RoutedEventArgs e)
    {
        string path = Directory.Exists(_selectedTreePath)
            ? _selectedTreePath
            : Path.GetDirectoryName(_selectedTreePath) ?? string.Empty;

        if (Directory.Exists(path))
            NavigateFileBrowser(path, addHistory: true);
    }

    private void OpenFilePath(string path)
    {
        if (!File.Exists(path))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true
            });
            AddFileRecent(path);
            AddActivity("Datei geöffnet: " + Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Die Datei konnte nicht geöffnet werden.\n\n" + ex.Message,
                "PDS",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void PopulateFolderPreview(string path)
    {
        try
        {
            DirectoryInfo info = new(path);
            int childFolderCount = 0;
            int childFileCount = 0;
            try { childFolderCount = Directory.EnumerateDirectories(path).Count(); }
            catch { }
            try { childFileCount = Directory.EnumerateFiles(path).Count(); }
            catch { }

            SelectedFileNameText.Text = info.Name;
            SelectedFileTypeText.Text = "Ordner";
            SelectedFileSizeText.Text = "—";
            SelectedFileModifiedText.Text =
                info.LastWriteTime.ToString("dd.MM.yyyy HH:mm");
            SelectedFileSummaryText.Text =
                $"{childFolderCount} Unterordner • {childFileCount} Dateien";

            IEnumerable<string> sampleEntries = Enumerable.Empty<string>();
            try
            {
                sampleEntries = Directory.EnumerateFileSystemEntries(path)
                    .Select(entry => Path.GetFileName(entry) ?? string.Empty)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Take(40);
            }
            catch { }

            FilePreviewBox.Text = "Ordnerinhalt\n\n" +
                                  (sampleEntries.Any()
                                      ? string.Join(
                                          Environment.NewLine,
                                          sampleEntries)
                                      : "Dieser Ordner ist leer oder der Inhalt konnte nicht gelesen werden.");
        }
        catch (Exception ex)
        {
            FilePreviewBox.Text = ex.Message;
        }
    }

    private void PopulateFilePreview(string path)
    {
        try
        {
            FileInfo info = new(path);
            string extension = info.Extension.ToLowerInvariant();
            string category = DescribeFileCategory(extension);
            bool isTextPreview = IsTextPreviewExtension(extension);

            SelectedFileNameText.Text = info.Name;
            SelectedFileTypeText.Text = string.IsNullOrWhiteSpace(info.Extension)
                ? "Datei"
                : $"{info.Extension.ToUpperInvariant()} • {category}";
            SelectedFileSizeText.Text = FormatPaletteFileSize(info.Length);
            SelectedFileModifiedText.Text =
                info.LastWriteTime.ToString("dd.MM.yyyy HH:mm");
            SelectedFileSummaryText.Text = isTextPreview
                ? "Textvorschau aktiv"
                : "Binärdatei / Asset-Vorschau";

            FilePreviewBox.Text =
                info.Length <= 2_000_000 && isTextPreview
                    ? File.ReadAllText(path)
                    : $@"Binäre Datei

Name: {info.Name}
Typ: {info.Extension}
Kategorie: {category}
Größe: {FormatPaletteFileSize(info.Length)}
Geändert: {info.LastWriteTime:dd.MM.yyyy HH:mm}
Pfad: {info.FullName}";
        }
        catch (Exception ex)
        {
            FilePreviewBox.Text = ex.Message;
        }
    }

    private static bool IsTextPreviewExtension(string extension) =>
        extension is ".txt" or ".lua" or ".xml" or ".sql" or
            ".json" or ".ini" or ".conf" or ".cs" or ".cpp" or
            ".h" or ".md" or ".log" or ".csv";

    private static string DescribeFileCategory(string extension) =>
        extension switch
        {
            ".lua" or ".xml" or ".cs" or ".cpp" or ".h" =>
                "Script / Code",
            ".sql" or ".json" or ".ini" or ".conf" or ".csv" or
                ".dbc" or ".db2" => "Daten / Konfiguration",
            ".blp" or ".png" or ".jpg" or ".jpeg" or ".dds" or
                ".tga" => "Textur / Bild",
            ".m2" or ".skin" or ".wmo" => "3D-Asset",
            ".adt" or ".wdt" => "Map-Datei",
            ".wav" or ".mp3" or ".ogg" => "Audio",
            ".mpq" or ".zip" or ".7z" or ".rar" => "Archiv / Patch",
            ".md" or ".txt" or ".pdf" => "Dokument",
            _ => "Datei"
        };

    private void ResetSelectedFileDetails()
    {
        _selectedTreePath = string.Empty;
        SelectedFilePathText.Text = string.Empty;
        SelectedFileNameText.Text = "Keine Auswahl";
        SelectedFileTypeText.Text = "—";
        SelectedFileSizeText.Text = "—";
        SelectedFileModifiedText.Text = "—";
        SelectedFileSummaryText.Text =
            "Wähle links einen Eintrag aus, um Details und eine Vorschau zu sehen.";
        FilePreviewBox.Text = string.Empty;
        FileSelectionStatusText.Text = "Keine Auswahl";
        UpdateSelectedFavoriteButton();
    }

    private void ShowFilePreviewPanel()
    {
        FilePreviewPanel.Visibility = Visibility.Visible;
        FilePreviewSplitter.Visibility = Visibility.Visible;
        FilePreviewSplitterColumn.Width = new GridLength(8);
        FilePreviewColumn.Width = new GridLength(
            ResolvePanelWidth(_config.FilePreviewWidth, 320, 920, 620));
    }

    private void HideFilePreviewPanel()
    {
        RememberFilePreviewWidth();
        FilePreviewPanel.Visibility = Visibility.Collapsed;
        FilePreviewSplitter.Visibility = Visibility.Collapsed;
        FilePreviewSplitterColumn.Width = new GridLength(0);
        FilePreviewColumn.Width = new GridLength(0);
        SelectedFilePathText.Text = string.Empty;
        FilePreviewBox.Text = string.Empty;
    }

    private void RememberFilePreviewWidth()
    {
        if (FilePreviewPanel.Visibility != Visibility.Visible ||
            FilePreviewColumn.ActualWidth <= 0)
        {
            return;
        }

        _config.FilePreviewWidth = NormalizePanelWidth(
            FilePreviewColumn.ActualWidth,
            320,
            920,
            620);
    }

    private void FilePreviewSplitter_DragCompleted(
        object sender,
        DragCompletedEventArgs e)
    {
        RememberFilePreviewWidth();
        _configService.Save(_config);
    }

    private void CloseFilePreview_Click(object sender, RoutedEventArgs e)
    {
        if (FilesTree.SelectedItem is TreeViewItem selected)
            selected.IsSelected = false;

        ResetSelectedFileDetails();
        HideFilePreviewPanel();
        FilesTree.Focus();
    }

    private void FileTree_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            DeleteSelectedPath();
            e.Handled = true;
        }
        else if (e.Key == Key.F2)
        {
            RenameSelectedPath();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            OpenSelectedFile_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            RefreshFiles_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.C &&
                 Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            FileCopyPath_Click(sender, e);
            e.Handled = true;
        }
    }

    private string SelectedContainer() =>
        Directory.Exists(_selectedTreePath)
            ? _selectedTreePath
            : !string.IsNullOrWhiteSpace(_selectedTreePath)
                ? Path.GetDirectoryName(_selectedTreePath) ??
                  _fileCurrentDirectory
                : _fileCurrentDirectory;

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        string name = Prompt("Name des neuen Ordners:", "Neuer Ordner");
        if (string.IsNullOrWhiteSpace(name))
            return;

        Directory.CreateDirectory(
            Path.Combine(SelectedContainer(), SanitizeName(name)));
        _fileStatisticsDirty = true;
        RefreshFileTrees();
        AddActivity("Ordner erstellt: " + name);
    }

    private void NewFile_Click(object sender, RoutedEventArgs e)
    {
        string name = Prompt(
            "Dateiname inklusive Endung:",
            "Neue Datei");
        if (string.IsNullOrWhiteSpace(name))
            return;

        string file = Path.Combine(
            SelectedContainer(),
            SanitizeName(name));
        if (!File.Exists(file))
            File.WriteAllText(file, string.Empty);

        _fileStatisticsDirty = true;
        RefreshFileTrees();
        AddActivity("Datei erstellt: " + name);
    }

    private static string SanitizeName(string name) =>
        string.Concat(
                name.Where(character =>
                    !Path.GetInvalidFileNameChars().Contains(character)))
            .Trim();

    private void RenameFile_Click(object sender, RoutedEventArgs e) =>
        RenameSelectedPath();

    private void RenameSelectedPath()
    {
        if (string.IsNullOrWhiteSpace(_selectedTreePath) ||
            (!File.Exists(_selectedTreePath) &&
             !Directory.Exists(_selectedTreePath)))
        {
            return;
        }

        string oldPath = _selectedTreePath;
        string oldName = Path.GetFileName(oldPath);
        string name = Prompt("Neuer Name:", "Umbenennen", oldName);
        if (string.IsNullOrWhiteSpace(name) || name == oldName)
            return;

        string destination = Path.Combine(
            Path.GetDirectoryName(oldPath)!,
            SanitizeName(name));

        if (File.Exists(oldPath))
            File.Move(oldPath, destination);
        else
            Directory.Move(oldPath, destination);

        ReplaceFileShortcutPath(oldPath, destination);
        _selectedTreePath = destination;
        _fileStatisticsDirty = true;
        RefreshFileTrees();
        AddActivity("Umbenannt: " + oldName);
    }

    private void DeleteFile_Click(object sender, RoutedEventArgs e) =>
        DeleteSelectedPath();

    private void DeleteSelectedPath()
    {
        if (string.IsNullOrWhiteSpace(_selectedTreePath))
            return;

        string deletedPath = _selectedTreePath;
        if (MessageBox.Show(
                $"Wirklich löschen?\n{deletedPath}",
                "PDS",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            if (File.Exists(deletedPath))
                File.Delete(deletedPath);
            else if (Directory.Exists(deletedPath))
                Directory.Delete(deletedPath, true);

            RemovePathFromFileShortcuts(deletedPath);
            AddActivity("Gelöscht: " + Path.GetFileName(deletedPath));
            ResetSelectedFileDetails();
            _fileStatisticsDirty = true;
            RefreshFileTrees();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    private void OpenSelectedInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_selectedTreePath))
        {
            Process.Start(
                "explorer.exe",
                $"/select,\"{_selectedTreePath}\"");
        }
        else
        {
            OpenFolder(SelectedContainer());
        }
    }

    private void OpenSelectedInVsCode_Click(object sender, RoutedEventArgs e)
    {
        string path = string.IsNullOrWhiteSpace(_selectedTreePath)
            ? _fileCurrentDirectory
            : _selectedTreePath;

        if (!File.Exists(_config.VsCodeExe))
        {
            MessageBox.Show("VS Code Pfad fehlt.");
            return;
        }

        Process.Start(new ProcessStartInfo(
            _config.VsCodeExe,
            $"\"{path}\"")
        {
            UseShellExecute = true
        });
    }

    private void FileCopyPath_Click(object sender, RoutedEventArgs e)
    {
        string path = string.IsNullOrWhiteSpace(_selectedTreePath)
            ? _fileCurrentDirectory
            : _selectedTreePath;

        if (string.IsNullOrWhiteSpace(path))
            return;

        Clipboard.SetText(path);
        FooterStatusText.Text = "  ● Dateipfad kopiert";
    }

    private void ReloadFileShortcutCollections()
    {
        _fileFavorites.Clear();
        _fileRecentItems.Clear();

        foreach (string path in (_config.FileFavoritePaths ?? [])
                     .Where(PathExists)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Take(20))
        {
            _fileFavorites.Add(CreateFileShortcut(path));
        }

        foreach (string path in (_config.FileRecentPaths ?? [])
                     .Where(PathExists)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Take(12))
        {
            _fileRecentItems.Add(CreateFileShortcut(path));
        }
    }

    private static bool PathExists(string path) =>
        File.Exists(path) || Directory.Exists(path);

    private FileShortcutItem CreateFileShortcut(string path)
    {
        bool isDirectory = Directory.Exists(path);
        return new FileShortcutItem
        {
            Name = Path.GetFileName(path.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar)),
            Path = path,
            Icon = GetFileIcon(path, isDirectory),
            Kind = isDirectory
                ? "Ordner"
                : DescribeFileCategory(Path.GetExtension(path).ToLowerInvariant())
        };
    }

    private void AddFileFavorite_Click(object sender, RoutedEventArgs e)
    {
        string path = string.IsNullOrWhiteSpace(_selectedTreePath)
            ? _fileCurrentDirectory
            : _selectedTreePath;

        if (!PathExists(path))
            return;

        int existingIndex = _config.FileFavoritePaths.FindIndex(value =>
            value.Equals(path, StringComparison.OrdinalIgnoreCase));

        if (existingIndex >= 0)
        {
            _config.FileFavoritePaths.RemoveAt(existingIndex);
            FooterStatusText.Text = "  ● Favorit entfernt";
        }
        else
        {
            _config.FileFavoritePaths.Insert(0, path);
            if (_config.FileFavoritePaths.Count > 20)
                _config.FileFavoritePaths.RemoveRange(
                    20,
                    _config.FileFavoritePaths.Count - 20);
            FooterStatusText.Text = "  ● Zu Favoriten hinzugefügt";
        }

        SaveFileShortcuts();
        ReloadFileShortcutCollections();
        UpdateSelectedFavoriteButton();
    }

    private void RemoveFileFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (FileFavoritesList.SelectedItem is not FileShortcutItem item)
            return;

        _config.FileFavoritePaths.RemoveAll(path =>
            path.Equals(item.Path, StringComparison.OrdinalIgnoreCase));
        SaveFileShortcuts();
        ReloadFileShortcutCollections();
        UpdateSelectedFavoriteButton();
    }

    private void AddFileRecent(string path)
    {
        if (!PathExists(path))
            return;

        _config.FileRecentPaths.RemoveAll(value =>
            value.Equals(path, StringComparison.OrdinalIgnoreCase));
        _config.FileRecentPaths.Insert(0, path);

        if (_config.FileRecentPaths.Count > 12)
            _config.FileRecentPaths.RemoveRange(
                12,
                _config.FileRecentPaths.Count - 12);

        SaveFileShortcuts();
        ReloadFileShortcutCollections();
    }

    private void ClearFileRecent_Click(object sender, RoutedEventArgs e)
    {
        _config.FileRecentPaths.Clear();
        SaveFileShortcuts();
        ReloadFileShortcutCollections();
    }

    private void FileShortcut_DoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if ((sender as ListBox)?.SelectedItem is not FileShortcutItem item)
            return;

        if (Directory.Exists(item.Path))
            NavigateFileBrowser(item.Path, addHistory: true);
        else if (File.Exists(item.Path))
            OpenFilePath(item.Path);

        e.Handled = true;
    }

    private void SaveFileShortcuts()
    {
        _configService.Save(_config);
    }

    private void UpdateSelectedFavoriteButton()
    {
        if (FileFavoriteButton is null)
            return;

        string path = string.IsNullOrWhiteSpace(_selectedTreePath)
            ? _fileCurrentDirectory
            : _selectedTreePath;
        bool isFavorite = _config.FileFavoritePaths?.Any(value =>
            value.Equals(path, StringComparison.OrdinalIgnoreCase)) == true;

        FileFavoriteButton.Content = isFavorite
            ? "FAVORIT ENTFERNEN"
            : "ZU FAVORITEN";
        FileFavoriteButton.IsEnabled = PathExists(path);
    }

    private void ReplaceFileShortcutPath(string oldPath, string newPath)
    {
        ReplacePath(_config.FileFavoritePaths, oldPath, newPath);
        ReplacePath(_config.FileRecentPaths, oldPath, newPath);
        SaveFileShortcuts();
        ReloadFileShortcutCollections();
    }

    private static void ReplacePath(
        List<string> paths,
        string oldPath,
        string newPath)
    {
        for (int index = 0; index < paths.Count; index++)
        {
            if (paths[index].Equals(
                    oldPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                paths[index] = newPath;
            }
        }
    }

    private void RemovePathFromFileShortcuts(string deletedPath)
    {
        _config.FileFavoritePaths.RemoveAll(path =>
            path.Equals(deletedPath, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(
                deletedPath + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
        _config.FileRecentPaths.RemoveAll(path =>
            path.Equals(deletedPath, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(
                deletedPath + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
        SaveFileShortcuts();
        ReloadFileShortcutCollections();
    }
    #endregion

    #region Assets/statistics
    private async void IndexAssets_Click(
        object sender,
        RoutedEventArgs e) =>
        await IndexAssetsInternalAsync(
            showPageStatus: true,
            allowFolderSelection: true);

    private async Task<bool> IndexAssetsInternalAsync(
        bool showPageStatus,
        bool allowFolderSelection = false)
    {
        if (_assetOperationRunning)
            return false;

        string? assetRoot = ResolveAssetRoot(
            allowFolderSelection);

        if (string.IsNullOrWhiteSpace(assetRoot))
        {
            UpdateAssetRootPresentation();

            if (showPageStatus)
            {
                MessageBox.Show(
                    this,
                    T("Assets.RootMissing"),
                    "PDS Assets",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            return false;
        }

        List<AssetItem>? scanned = null;
        bool requestAnotherFolder = false;

        SetAssetOperationState(
            true,
            T("Assets.ScanStarted"));

        try
        {
            AssetStatusText.Text =
                T("Assets.ScanStarted");

            FooterStatusText.Text =
                "  ● " + T("Assets.ScanStarted");

            Progress<int> progress = new(count =>
            {
                string message =
                    $"{count:N0} Dateien geprüft …";

                AssetStatusText.Text = message;
                AssetOperationDetailText.Text = message;
            });

            scanned = await Task.Run(() =>
                _assetService.Scan(
                    assetRoot,
                    progress));

            _assets.Clear();

            foreach (AssetItem item in scanned)
                _assets.Add(item);

            ClearDependencyReport();
            DashboardAssetList.ItemsSource =
                _assets.Take(4).ToList();

            UpdateDashboardAssetCount();
            UpdateAssetStatusText();
            UpdateStatistics();
            UpdateAssetRootPresentation();
            RefreshWorkflowStages();
            RefreshProfessionalSummary();
            RefreshCommandPaletteCatalog();

            AssetGrid.Items.Refresh();
            AddActivity(
                T("Activity.AssetsIndexed"));

            string completed = string.Format(
                T("Assets.ScanCompleted"),
                scanned.Count);

            AssetOperationDetailText.Text = completed;

            if (scanned.Count == 0 && showPageStatus)
            {
                MessageBoxResult result = MessageBox.Show(
                    this,
                    T("Assets.EmptyFolder") +
                    "\n\n" + assetRoot +
                    "\n\n" +
                    T("Assets.SelectAnotherFolder"),
                    "PDS Assets",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                requestAnotherFolder =
                    result == MessageBoxResult.Yes;
            }
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Der Asset-Index konnte nicht aufgebaut werden.",
                ex);

            AssetStatusText.Text =
                T("Assets.ScanFailed");

            if (showPageStatus)
            {
                MessageBox.Show(
                    this,
                    T("Assets.ScanFailed") +
                    "\n\n" + ex.Message,
                    "PDS Assets",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            SetAssetOperationState(
                false,
                string.Empty);

            FooterStatusText.Text =
                "  ● " + T("Status.Ready");
        }

        if (requestAnotherFolder &&
            SelectAssetFolderInternal())
        {
            return await IndexAssetsInternalAsync(
                showPageStatus: true,
                allowFolderSelection: false);
        }

        return scanned is { Count: > 0 };
    }

    private void SelectAssetFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!SelectAssetFolderInternal())
            return;

        MessageBox.Show(
            this,
            T("Assets.FolderSaved") +
            "\n\n" + _config.AssetRoot,
            "PDS Assets",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private bool SelectAssetFolderInternal()
    {
        OpenFolderDialog dialog = new()
        {
            Title = T("Assets.SelectFolder"),
            InitialDirectory = Directory.Exists(
                _config.AssetRoot)
                ? _config.AssetRoot
                : Directory.Exists(
                    _activeProject.ProjectRoot)
                    ? _activeProject.ProjectRoot
                    : _config.WorkspaceRoot
        };

        if (dialog.ShowDialog() != true)
            return false;

        PersistAssetRoot(
            dialog.FolderName);

        ClearDependencyReport();
        _assets.Clear();
        UpdateAssetStatusText();
        UpdateDashboardAssetCount();
        AssetGrid.Items.Refresh();
        return true;
    }

    private string? ResolveAssetRoot(
        bool allowFolderSelection)
    {
        if (Directory.Exists(_config.AssetRoot))
            return _config.AssetRoot;

        string[] candidates =
        [
            _activeProject.AssetRoot,
            Path.Combine(
                _activeProject.ProjectRoot,
                "Assets"),
            Path.Combine(
                _activeProject.ProjectRoot,
                "01_Source"),
            Path.Combine(
                _activeProject.WorkspaceRoot,
                "06_Assets"),
            Path.Combine(
                _activeProject.WorkspaceRoot,
                "Assets")
        ];

        string? existing = candidates
            .Where(path =>
                !string.IsNullOrWhiteSpace(path))
            .FirstOrDefault(Directory.Exists);

        if (!string.IsNullOrWhiteSpace(existing))
        {
            PersistAssetRoot(existing);
            return existing;
        }

        if (allowFolderSelection &&
            SelectAssetFolderInternal())
        {
            return _config.AssetRoot;
        }

        string desired = string.IsNullOrWhiteSpace(
            _activeProject.AssetRoot)
            ? Path.Combine(
                _activeProject.ProjectRoot,
                "Assets")
            : _activeProject.AssetRoot;

        try
        {
            if (!string.IsNullOrWhiteSpace(desired) &&
                Path.IsPathFullyQualified(desired))
            {
                Directory.CreateDirectory(desired);
                PersistAssetRoot(desired);
                return desired;
            }
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Der Asset-Ordner konnte nicht erstellt werden.",
                ex);
        }

        return null;
    }

    private void PersistAssetRoot(string path)
    {
        string fullPath = Path.GetFullPath(
            path.Trim());

        _config.AssetRoot = fullPath;
        _activeProject.AssetRoot = fullPath;

        if (AssetRootBox is not null)
            AssetRootBox.Text = fullPath;

        _projectService.Save(
            _activeProject);

        _configService.Save(
            _config);

        UpdateAssetRootPresentation();
    }

    private void UpdateAssetRootPresentation()
    {
        if (AssetRootPathText is null ||
            AssetEmptyRootPathText is null)
        {
            return;
        }

        string path = string.IsNullOrWhiteSpace(
            _config.AssetRoot)
            ? T("Assets.RootNotConfigured")
            : _config.AssetRoot;

        AssetRootPathText.Text = path;
        AssetRootPathText.ToolTip = path;
        AssetEmptyRootPathText.Text = path;

        Brush color = Directory.Exists(
            _config.AssetRoot)
            ? AssetBrushFrom("#8FD9FF")
            : AssetBrushFrom("#D7B64A");

        AssetRootPathText.Foreground = color;
        AssetEmptyRootPathText.Foreground = color;
    }

    private static SolidColorBrush AssetBrushFrom(
        string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    private void SetAssetOperationState(
        bool isRunning,
        string details)
    {
        _assetOperationRunning = isRunning;

        if (AssetOperationOverlay is null)
            return;

        AssetOperationOverlay.Visibility =
            isRunning
                ? Visibility.Visible
                : Visibility.Collapsed;

        AssetOperationDetailText.Text =
            string.IsNullOrWhiteSpace(details)
                ? T("Assets.Operation.Wait")
                : details;

        AssetBuildIndexButton.IsEnabled = !isRunning;
        AssetAnalyzeButton.IsEnabled = !isRunning;
        AssetSelectFolderButton.IsEnabled = !isRunning;
        AssetDuplicatesButton.IsEnabled = !isRunning;
        AssetExportButton.IsEnabled = !isRunning;
        AssetEmptyBuildButton.IsEnabled = !isRunning;
        DependencyAnalyzeButton.IsEnabled = !isRunning;
    }

    private void AssetWorkspaceTabs_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_uiReady ||
            !ReferenceEquals(sender, AssetWorkspaceTabs))
        {
            return;
        }

        UpdateAssetRootPresentation();

        if (AssetWorkspaceTabs.SelectedIndex == 1 &&
            _assetDependencyReport is null)
        {
            DependencyProgressText.Text =
                _assets.Count == 0
                    ? T("Assets.Dependency.IndexRequired") +
                      "  " + T("Assets.SelectFolder")
                    : T("Assets.Dependency.NoReport");
        }
    }

    private void AssetFilter_Changed(object sender, EventArgs e)
    {
        // TextChanged und SelectionChanged können schon während
        // InitializeComponent feuern, bevor die Listen erstellt wurden.
        if (!_uiReady ||
            DashboardAssetSearch is null ||
            DashboardAssetType is null ||
            DashboardAssetList is null ||
            DashboardAssetCount is null ||
            AssetSearchBox is null ||
            AssetTypeBox is null ||
            AssetGrid is null ||
            AssetStatusText is null)
        {
            return;
        }

        bool dashboardFilter =
            ReferenceEquals(sender, DashboardAssetSearch) ||
            ReferenceEquals(sender, DashboardAssetType);

        string query = dashboardFilter
            ? DashboardAssetSearch.Text.Trim()
            : AssetSearchBox.Text.Trim();

        ComboBox sourceBox = dashboardFilter
            ? DashboardAssetType
            : AssetTypeBox;

        string type =
            (sourceBox.SelectedItem as ComboBoxItem)?.Content?.ToString()
            ?? "Alle Typen";

        List<AssetItem> filtered = _assets
            .Where(asset =>
                (string.IsNullOrWhiteSpace(query) ||
                 asset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 asset.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
                (type == "Alle Typen" ||
                 asset.Type.Equals(type, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (dashboardFilter)
        {
            DashboardAssetList.ItemsSource = filtered.Take(4).ToList();
            DashboardAssetCount.Text = $"{filtered.Count:N0} {T("Assets.Indexed")}";
        }
        else
        {
            AssetGrid.ItemsSource = filtered;
            AssetStatusText.Text = $"{filtered.Count:N0} Treffer";
        }
    }
    private void AssetList_DoubleClick(object sender, MouseButtonEventArgs e) { if (DashboardAssetList.SelectedItem is AssetItem item) PreviewAsset(item.FullPath); }
    private void AssetGrid_DoubleClick(object sender, MouseButtonEventArgs e) { if (AssetGrid.SelectedItem is AssetItem item) PreviewAsset(item.FullPath); }
    private void AssetPreview_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is string path) PreviewAsset(path); }
    private static void PreviewAsset(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }.Contains(ext))
        {
            Window window = new() { Title = Path.GetFileName(path), Width = 900, Height = 650, Background = Brushes.Black, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            try { BitmapImage bitmap = new(new Uri(path)); window.Content = new ScrollViewer { Content = new Image { Source = bitmap, Stretch = Stretch.Uniform } }; window.Show(); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }
        else MessageBox.Show($"Asset: {Path.GetFileName(path)}\nTyp: {ext}\n\nFür WMO, M2 und BLP wird ein externer Model-/BLP-Viewer benötigt. Der Ordner kann direkt geöffnet werden.", "Asset-Vorschau");
    }
    private void AssetFolder_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is string path) Process.Start("explorer.exe", $"/select,\"{path}\""); }
    private void AssetCopyPath_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is string path) { Clipboard.SetText(path); FooterStatusText.Text = "  ● Asset-Pfad kopiert"; } }
    private async void FindDuplicates_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_assets.Count == 0 &&
            !await IndexAssetsInternalAsync(
                showPageStatus: true,
                allowFolderSelection: true))
        {
            return;
        }

        var groups = _assets
            .GroupBy(asset => new
            {
                Name = asset.Name.ToLowerInvariant(),
                asset.Size
            })
            .Where(group => group.Count() > 1)
            .ToList();

        StringBuilder output = new();

        foreach (var group in groups)
        {
            AssetItem first = group.First();
            output.AppendLine(
                $"[{first.Name} | {first.Size:N0} Bytes]");

            foreach (AssetItem item in group)
                output.AppendLine("  " + item.FullPath);
        }

        OrganizeOutput.Text = groups.Count == 0
            ? "Keine möglichen Duplikate anhand Name und Größe gefunden."
            : output.ToString();

        ShowPage(
            OrganizePage,
            "Duplikate");

        AddActivity(
            $"Duplikatprüfung: {groups.Count} Gruppen");
    }

    private async void ExportAssets_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_assets.Count == 0 &&
            !await IndexAssetsInternalAsync(
                showPageStatus: true,
                allowFolderSelection: true))
        {
            MessageBox.Show(
                this,
                T("Assets.NoExport"),
                "PDS Assets",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        SaveFileDialog dialog = new()
        {
            Filter = "CSV|*.csv",
            FileName = "PDS_Assets.csv"
        };

        if (dialog.ShowDialog() != true)
            return;

        File.WriteAllLines(
            dialog.FileName,
            new[] { "Name;Typ;Größe;Geändert;Pfad" }
                .Concat(_assets.Select(asset =>
                    $"\"{asset.Name}\";{asset.Type};{asset.Size};" +
                    $"{asset.Modified:O};\"{asset.FullPath}\"")),
            Encoding.UTF8);

        AddActivity("Asset-Liste exportiert");
    }
    private async void AnalyzeDependencies_Click(
        object sender,
        RoutedEventArgs e) =>
        await AnalyzeAssetDependenciesInternalAsync(
            showMessages: true);

    private async Task AnalyzeAssetDependenciesInternalAsync(
        bool showMessages)
    {
        AssetWorkspaceTabs.SelectedIndex = 1;
        DependencyProgressText.Text =
            T("Assets.DependencyPreparing");

        if (_assets.Count == 0 &&
            !await IndexAssetsInternalAsync(
                showPageStatus: showMessages,
                allowFolderSelection: true))
        {
            DependencyProgressText.Text =
                T("Assets.Dependency.IndexRequired") +
                "  " + T("Assets.SelectFolder");
            return;
        }

        SetAssetOperationState(
            true,
            T("Assets.Dependency.Scan") + " …");

        DependencyProgressText.Text =
            T("Assets.Dependency.Scan") + " …";

        FooterStatusText.Text =
            "  ● " + T("Assets.Dependency.Scan");

        Progress<string> progress = new(message =>
            DependencyProgressText.Text = message);

        try
        {
            AssetDependencyReport report = await Task.Run(() =>
                _assetDependencyService.Analyze(
                    _assets.ToList(),
                    _config.AssetRoot,
                    _activeProject.Name,
                    progress));

            _assetDependencyReport = report;
            _assetDependencyIssues.Clear();

            foreach (AssetDependencyIssue issue in
                     report.Issues)
            {
                _assetDependencyIssues.Add(issue);
            }

            UpdateDependencyMetrics(report);

            DependencyProgressText.Text =
                T("Assets.Dependency.Completed");

            DependencyIssueGrid.Items.Refresh();

            DependencyIssueGrid.SelectedItem = null;
            ClearDependencySelection();

            AddActivity(
                $"Asset-Abhängigkeiten: " +
                $"{report.ErrorCount} Fehler, " +
                $"{report.WarningCount} Warnungen");
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Die Asset-Abhängigkeitsanalyse ist fehlgeschlagen.",
                ex);

            DependencyProgressText.Text =
                ex.Message;

            if (showMessages)
            {
                MessageBox.Show(
                    ex.Message,
                    "PDS Asset Analyzer",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            SetAssetOperationState(
                false,
                string.Empty);

            FooterStatusText.Text =
                "  ● " + T("Status.Ready");
        }
    }

    private void DependencyIssue_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DependencyIssueGrid.SelectedItem is
            not AssetDependencyIssue issue)
        {
            ClearDependencySelection();
            return;
        }

        ShowDependencyDetailsPanel();

        DependencySelectedTitle.Text =
            $"{issue.Icon}  {issue.Kind}";

        DependencySelectedPath.Text =
            issue.AssetPath;

        DependencySelectedDetails.Text =
            issue.Details;

        DependencySelectedSuggestion.Text =
            issue.SuggestedAction;

        _assetDependencyLinks.Clear();

        if (_assetDependencyReport is null)
            return;

        IEnumerable<AssetDependencyLink> links =
            _assetDependencyReport.Links.Where(link =>
                PathEquals(
                    link.SourcePath,
                    issue.AssetPath) ||
                PathEquals(
                    link.TargetPath,
                    issue.AssetPath) ||
                (!string.IsNullOrWhiteSpace(
                     issue.RelatedPath) &&
                 (PathEquals(
                      link.SourcePath,
                      issue.RelatedPath) ||
                  PathEquals(
                      link.TargetPath,
                      issue.RelatedPath))));

        foreach (AssetDependencyLink link in links)
            _assetDependencyLinks.Add(link);
    }

    private void DependencyLink_DoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (DependencyLinkList.SelectedItem is
            not AssetDependencyLink link)
        {
            return;
        }

        string path = link.Exists
            ? link.TargetPath
            : link.SourcePath;

        if (File.Exists(path))
            LaunchPath(path, Path.GetFileName(path));
        else if (Directory.Exists(
                     Path.GetDirectoryName(path)))
            Process.Start(
                "explorer.exe",
                $"/select,\"{path}\"");
    }

    private void OpenDependencyAsset_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (DependencyIssueGrid.SelectedItem is
            not AssetDependencyIssue issue)
        {
            return;
        }

        if (File.Exists(issue.AssetPath))
        {
            Process.Start(
                "explorer.exe",
                $"/select,\"{issue.AssetPath}\"");
        }
        else
        {
            string? directory =
                Path.GetDirectoryName(
                    issue.AssetPath);

            if (!string.IsNullOrWhiteSpace(directory))
                OpenFolder(directory);
        }
    }

    private void ExportDependencyHtml_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!EnsureDependencyReport())
            return;

        SaveFileDialog dialog = new()
        {
            Filter = "HTML report|*.html",
            FileName =
                $"{SafeReportName(_activeProject.Name)}_" +
                $"AssetDependencies_" +
                $"{DateTime.Now:yyyyMMdd_HHmmss}.html"
        };

        if (dialog.ShowDialog() != true)
            return;

        _assetDependencyService.ExportHtml(
            _assetDependencyReport!,
            dialog.FileName);

        MessageBox.Show(
            T("Assets.Dependency.ExportCreated") +
            $"\n\n{dialog.FileName}",
            "PDS Asset Analyzer",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void ExportDependencyJson_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!EnsureDependencyReport())
            return;

        SaveFileDialog dialog = new()
        {
            Filter = "JSON report|*.json",
            FileName =
                $"{SafeReportName(_activeProject.Name)}_" +
                $"AssetDependencies_" +
                $"{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dialog.ShowDialog() != true)
            return;

        _assetDependencyService.ExportJson(
            _assetDependencyReport!,
            dialog.FileName);

        MessageBox.Show(
            T("Assets.Dependency.ExportCreated") +
            $"\n\n{dialog.FileName}",
            "PDS Asset Analyzer",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private bool EnsureDependencyReport()
    {
        if (_assetDependencyReport is not null)
            return true;

        MessageBox.Show(
            T("Assets.Dependency.NoReport"),
            "PDS Asset Analyzer",
            MessageBoxButton.OK,
            MessageBoxImage.Information);

        return false;
    }

    private void UpdateDependencyMetrics(
        AssetDependencyReport report)
    {
        DependencyAssetsText.Text =
            report.ScannedAssetCount.ToString("N0");

        DependencyLinksText.Text =
            report.LinkCount.ToString("N0");

        DependencyErrorsText.Text =
            report.ErrorCount.ToString("N0");

        DependencyWarningsText.Text =
            report.WarningCount.ToString("N0");

        DependencyMissingText.Text =
            report.MissingCount.ToString("N0");

        DependencyOrphansText.Text =
            report.OrphanCount.ToString("N0");

        DependencyDuplicatesText.Text =
            report.DuplicateGroupCount.ToString("N0");
    }

    private void ClearDependencyReport()
    {
        _assetDependencyReport = null;
        _assetDependencyIssues.Clear();
        _assetDependencyLinks.Clear();

        if (DependencyAssetsText is null)
            return;

        DependencyAssetsText.Text = "0";
        DependencyLinksText.Text = "0";
        DependencyErrorsText.Text = "0";
        DependencyWarningsText.Text = "0";
        DependencyMissingText.Text = "0";
        DependencyOrphansText.Text = "0";
        DependencyDuplicatesText.Text = "0";
        DependencyProgressText.Text =
            T("Assets.Dependency.NoReport");

        ClearDependencySelection();
    }

    private void ClearDependencySelection()
    {
        if (DependencySelectedTitle is null)
            return;

        DependencySelectedTitle.Text = "–";
        DependencySelectedPath.Text = string.Empty;
        DependencySelectedDetails.Text =
            T("Assets.Dependency.NoSelection");
        DependencySelectedSuggestion.Text = string.Empty;
        _assetDependencyLinks.Clear();
        HideDependencyDetailsPanel();
    }

    private void ShowDependencyDetailsPanel()
    {
        DependencyDetailPanel.Visibility = Visibility.Visible;
        DependencyDetailSplitter.Visibility = Visibility.Visible;
        DependencyDetailSplitterColumn.Width = new GridLength(8);
        DependencyDetailColumn.Width = new GridLength(
            ResolvePanelWidth(_config.DependencyDetailWidth, 300, 650, 390));
    }

    private void HideDependencyDetailsPanel()
    {
        RememberDependencyDetailWidth();
        DependencyDetailPanel.Visibility = Visibility.Collapsed;
        DependencyDetailSplitter.Visibility = Visibility.Collapsed;
        DependencyDetailSplitterColumn.Width = new GridLength(0);
        DependencyDetailColumn.Width = new GridLength(0);
    }

    private void RememberDependencyDetailWidth()
    {
        if (DependencyDetailPanel.Visibility != Visibility.Visible ||
            DependencyDetailColumn.ActualWidth <= 0)
        {
            return;
        }

        _config.DependencyDetailWidth = NormalizePanelWidth(
            DependencyDetailColumn.ActualWidth,
            300,
            650,
            390);
    }

    private void DependencyDetailSplitter_DragCompleted(
        object sender,
        DragCompletedEventArgs e)
    {
        RememberDependencyDetailWidth();
        _configService.Save(_config);
    }

    private void CloseDependencyDetails_Click(
        object sender,
        RoutedEventArgs e)
    {
        DependencyIssueGrid.SelectedItem = null;
        ClearDependencySelection();
        DependencyIssueGrid.Focus();
    }

    private static bool PathEquals(
        string left,
        string right)
    {
        if (string.IsNullOrWhiteSpace(left) ||
            string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        try
        {
            return Path.GetFullPath(left).Equals(
                Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return left.Equals(
                right,
                StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string SafeReportName(
        string value)
    {
        char[] invalid =
            Path.GetInvalidFileNameChars();

        string safe = new(
            value.Select(character =>
                    invalid.Contains(character)
                        ? '_'
                        : character)
                .ToArray());

        return string.IsNullOrWhiteSpace(safe)
            ? "PDS"
            : safe.Trim();
    }

    private void UpdateStatistics()
    {
        StatWmos.Text = _assets.Count(a => a.Type == "WMO").ToString("N0"); StatM2.Text = _assets.Count(a => a.Type == "M2").ToString("N0"); StatTextures.Text = _assets.Count(a => a.Type is "BLP" or "PNG" or "JPG" or "JPEG" or "DDS").ToString("N0"); StatSql.Text = _assets.Count(a => a.Type == "SQL").ToString("N0"); StatMaps.Text = _assets.Count(a => a.Type is "ADT" or "WDT").ToString("N0"); StatScripts.Text = _assets.Count(a => a.Type is "LUA" or "XML" or "CS" or "CPP").ToString("N0"); long size = _assets.Sum(a => a.Size); ProjectSizeText.Text = size >= 1_073_741_824 ? $"{size / 1_073_741_824d:0.00} GB" : $"{size / 1_048_576d:0.00} MB";
        RefreshProjectOverviewMetrics();
    }
    #endregion

    #region Patch builder
    #region ADT map overview
    private void RefreshMapOverviewPresentation()
    {
        if (MapRootBox is null)
            return;

        string root = string.IsNullOrWhiteSpace(_activeProject.MapRoot)
            ? _activeProject.AssetRoot
            : _activeProject.MapRoot;

        if (!MapRootBox.IsKeyboardFocusWithin)
            MapRootBox.Text = root;

        MapProjectIdText.Text = _activeProject.MapId.ToString();

        if (_mapSets.Count == 0)
            MapScanStatusText.Text = T("Mapping.ScanReady");
    }

    private void MapRoot_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_uiReady || _switchingProject || MapScanStatusText is null)
            return;

        MapScanStatusText.Text = T("Mapping.ScanReady");
    }

    private void BrowseMapRoot_Click(object sender, RoutedEventArgs e)
    {
        OpenFolderDialog dialog = new()
        {
            Title = T("Mapping.Root"),
            InitialDirectory = Directory.Exists(MapRootBox.Text)
                ? MapRootBox.Text
                : _activeProject.ProjectRoot,
            Multiselect = false
        };

        if (dialog.ShowDialog() != true)
            return;

        MapRootBox.Text = dialog.FolderName;
        _activeProject.MapRoot = dialog.FolderName;
        _config.MapRoot = dialog.FolderName;
        _projectService.Save(_activeProject);
        _configService.Save(_config);
        ClearMapOverview();
    }

    private async void ScanMaps_Click(object sender, RoutedEventArgs e)
    {
        ShowGlobalBusy("MAPS WERDEN GESCANNT", "ADT-, WDT- und Karteninformationen werden analysiert.");
        try
        {
            await ScanMapsInternalAsync(showMessages: true);
        }
        finally
        {
            HideGlobalBusy();
        }
    }

    private async Task ScanMapsInternalAsync(bool showMessages)
    {
        string root = MapRootBox.Text.Trim();

        if (!Directory.Exists(root))
        {
            if (showMessages)
            {
                MessageBox.Show(
                    T("Mapping.RootMissing") + $"\n\n{root}",
                    "PDS Mapping",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            return;
        }

        MapScanButton.IsEnabled = false;
        MapScanOverlay.Visibility = Visibility.Visible;
        MapScanStatusText.Text = T("Mapping.Scanning");
        FooterStatusText.Text = "  ● " + T("Mapping.Scanning");

        Progress<string> progress = new(message =>
        {
            MapScanOverlayText.Text = message;
            MapScanStatusText.Text = message;
        });

        try
        {
            MapScanResult result = await Task.Run(() =>
                _mapOverviewService.Scan(root, progress));

            _mapScanResult = result;
            _activeProject.MapRoot = root;
            _config.MapRoot = root;
            _projectService.Save(_activeProject);
            _configService.Save(_config);

            _mapSets.Clear();
            foreach (MapSetSummary map in result.Maps)
                _mapSets.Add(map);

            MapSetCombo.Items.Refresh();

            if (_mapSets.Count == 0)
            {
                ClearMapSelection();
                MapScanStatusText.Text = T("Mapping.NoMaps");
                if (showMessages)
                {
                    MessageBox.Show(
                        T("Mapping.NoMaps"),
                        "PDS Mapping",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                return;
            }

            MapSetSummary selected = _mapSets.FirstOrDefault(map =>
                    map.MapName.Equals(_activeProject.Subtitle, StringComparison.OrdinalIgnoreCase))
                ?? _mapSets[0];

            MapSetCombo.SelectedItem = selected;
            MapScanStatusText.Text =
                $"{T("Mapping.Completed")}  {_mapSets.Count:N0} map(s), {result.AdtFileCount:N0} ADT.";
            AddActivity($"ADT map scan: {_mapSets.Count} map(s)");
            RefreshCommandPaletteCatalog();
        }
        catch (Exception ex)
        {
            App.WriteLog("ADT-Kartenübersicht konnte nicht aufgebaut werden.", ex);
            MapScanStatusText.Text = ex.Message;
            if (showMessages)
            {
                MessageBox.Show(
                    ex.Message,
                    "PDS Mapping",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            MapScanOverlay.Visibility = Visibility.Collapsed;
            MapScanButton.IsEnabled = true;
            FooterStatusText.Text = "  ● " + T("Status.Ready");
        }
    }

    private void MapSet_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || MapSetCombo.SelectedItem is not MapSetSummary map)
            return;

        _selectedMapSet = map;
        RebuildMapTileGrid();
        UpdateMapMetrics(map);
        MapGridTitleText.Text = $"{map.MapName}  •  64 × 64 ADT GRID";
        MapBoundsText.Text = map.OccupiedTileCount == 0
            ? "X 0–63  •  Y 0–63"
            : $"Bounds: X {map.MinX}–{map.MaxX}  •  Y {map.MinY}–{map.MaxY}  •  {map.DirectoryPath}";
        MapOpenWdtButton.IsEnabled = map.HasWdt;
        ClearSelectedMapTile();
    }

    private void RebuildMapTileGrid()
    {
        if (_selectedMapSet is null)
            return;

        bool flipX = MapFlipXCheck.IsChecked == true;
        bool flipY = MapFlipYCheck.IsChecked == true;

        IEnumerable<MapTileInfo> ordered = _selectedMapSet.Tiles
            .OrderBy(tile => flipY ? 63 - tile.Y : tile.Y)
            .ThenBy(tile => flipX ? 63 - tile.X : tile.X);

        MapTileInfo? selected = MapTileGrid.SelectedItem as MapTileInfo;
        _mapTiles.Clear();
        foreach (MapTileInfo tile in ordered)
            _mapTiles.Add(tile);

        if (selected is not null)
        {
            MapTileInfo? replacement = _mapTiles.FirstOrDefault(tile =>
                tile.X == selected.X && tile.Y == selected.Y);
            MapTileGrid.SelectedItem = replacement;
        }
    }

    private void MapOrientation_Changed(object sender, RoutedEventArgs e) =>
        RebuildMapTileGrid();

    private void MapTile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MapTileGrid.SelectedItem is not MapTileInfo tile)
        {
            ClearSelectedMapTile();
            return;
        }

        ShowMapTileDetailsPanel();

        MapSelectedCoordinateText.Text = tile.DisplayCoordinate;
        MapSelectedStateText.Text = tile.StateText;
        MapSelectedStateValueText.Text = tile.StateText;
        MapSelectedSizeText.Text = tile.TotalSizeText;
        MapSelectedFileCountText.Text = tile.FileCount.ToString("N0");
        MapTileFilesList.ItemsSource = tile.Files;
        MapOpenBaseButton.IsEnabled = tile.HasBaseAdt && File.Exists(tile.BaseAdtPath);

        MapSelectedStateText.Foreground = tile.State switch
        {
            "Present" => new SolidColorBrush(Color.FromRgb(145, 255, 70)),
            "Partial" => new SolidColorBrush(Color.FromRgb(228, 196, 70)),
            _ => new SolidColorBrush(Color.FromRgb(112, 128, 117))
        };
    }

    private void JumpToMapTile_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(MapJumpXBox.Text, out int x) ||
            !int.TryParse(MapJumpYBox.Text, out int y) ||
            x is < 0 or > 63 || y is < 0 or > 63)
        {
            MessageBox.Show(T("Mapping.InvalidCoordinate"), "PDS Mapping");
            return;
        }

        MapTileInfo? tile = _mapTiles.FirstOrDefault(item => item.X == x && item.Y == y);
        if (tile is null) return;
        MapTileGrid.SelectedItem = tile;
        MapTileGrid.ScrollIntoView(tile);
        MapTileGrid.Focus();
    }

    private void MapTileFile_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (MapTileFilesList.SelectedItem is string path)
            RevealMappingFileInExplorer(path);
    }

    private void OpenSelectedMapBase_Click(object sender, RoutedEventArgs e)
    {
        if (MapTileGrid.SelectedItem is not MapTileInfo tile)
            return;

        RevealMappingFileInExplorer(tile.BaseAdtPath);
    }

    private void OpenSelectedMapFolder_Click(object sender, RoutedEventArgs e)
    {
        string? folder = null;

        if (MapTileGrid.SelectedItem is MapTileInfo tile)
        {
            string? existingPath = tile.Files.FirstOrDefault(File.Exists);
            if (string.IsNullOrWhiteSpace(existingPath) && File.Exists(tile.BaseAdtPath))
                existingPath = tile.BaseAdtPath;

            folder = !string.IsNullOrWhiteSpace(existingPath)
                ? Path.GetDirectoryName(existingPath)
                : null;
        }

        folder ??= _selectedMapSet?.DirectoryPath;
        folder ??= string.IsNullOrWhiteSpace(MapRootBox.Text) ? null : MapRootBox.Text;

        if (string.IsNullOrWhiteSpace(folder))
        {
            MessageBox.Show(T("Mapping.NoFolderToOpen"), "PDS Mapping");
            return;
        }

        OpenFolder(folder);
    }

    private void CopyMapCoordinate_Click(object sender, RoutedEventArgs e)
    {
        if (MapTileGrid.SelectedItem is not MapTileInfo tile)
            return;
        Clipboard.SetText($"{tile.MapName}_{tile.X}_{tile.Y}.adt  |  X={tile.X} Y={tile.Y}  |  MapID={_activeProject.MapId}");
        FooterStatusText.Text = "  ● " + T("Mapping.CoordinateCopied");
    }

    private void OpenSelectedMapWdt_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMapSet is not null && _selectedMapSet.HasWdt)
            RevealMappingFileInExplorer(_selectedMapSet.WdtPath);
    }

    private static void RevealMappingFileInExplorer(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            MessageBox.Show(
                "Die ausgewählte Mapping-Datei wurde nicht gefunden.",
                "PDS Mapping",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{Path.GetFullPath(path)}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Die Mapping-Datei konnte nicht im Explorer angezeigt werden.",
                ex);

            MessageBox.Show(
                ex.Message,
                "PDS Mapping",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void ValidateSelectedMap_Click(
        object sender,
        RoutedEventArgs e) =>
        await ValidateSelectedMapInternalAsync(showMessages: true);

    private async Task ValidateSelectedMapInternalAsync(bool showMessages)
    {
        if (_selectedMapSet is null)
        {
            await ScanMapsInternalAsync(showMessages: showMessages);

            if (_selectedMapSet is null)
                return;
        }

        MapValidateButton.IsEnabled = false;
        MapScanOverlay.Visibility = Visibility.Visible;
        MapScanOverlayText.Text = T("MapValidation.Running");
        FooterStatusText.Text = "  ● " + T("MapValidation.Running");

        Progress<string> progress = new(message =>
            MapScanOverlayText.Text = message);

        try
        {
            MapSetSummary map = _selectedMapSet;
            int mapId = _activeProject.MapId;
            string wowVersion = _activeProject.WowVersion;
            string projectName = _activeProject.Name;

            MapValidationReport report = await Task.Run(() =>
                _mapValidationService.Validate(
                    map,
                    mapId,
                    wowVersion,
                    projectName,
                    progress));

            MapValidationWindow window = new(
                report,
                _mapValidationService,
                _config.Language)
            {
                Owner = this
            };

            window.ShowDialog();
            AddActivity(
                $"Map validation: {map.MapName} – " +
                $"{report.ReadinessScore}% / " +
                $"{report.ErrorCount} error(s)");
        }
        catch (Exception ex)
        {
            App.WriteLog("Map validation failed.", ex);

            if (showMessages)
            {
                MessageBox.Show(
                    ex.Message,
                    "PDS Map Validation",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            MapValidateButton.IsEnabled = true;
            MapScanOverlay.Visibility = Visibility.Collapsed;
            FooterStatusText.Text = "  ● " + T("Status.Ready");
        }
    }

    private void ExportMapCsv_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMapSet is null) return;
        SaveFileDialog dialog = new()
        {
            Filter = "CSV|*.csv",
            FileName = $"{_selectedMapSet.MapName}_ADT_Grid_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };
        if (dialog.ShowDialog() != true) return;
        _mapOverviewService.ExportCsv(_selectedMapSet, dialog.FileName);
        MessageBox.Show(T("Mapping.ExportCreated") + $"\n\n{dialog.FileName}", "PDS Mapping");
    }

    private void ExportMapJson_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMapSet is null) return;
        SaveFileDialog dialog = new()
        {
            Filter = "JSON|*.json",
            FileName = $"{_selectedMapSet.MapName}_ADT_Grid_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };
        if (dialog.ShowDialog() != true) return;
        _mapOverviewService.ExportJson(_selectedMapSet, dialog.FileName);
        MessageBox.Show(T("Mapping.ExportCreated") + $"\n\n{dialog.FileName}", "PDS Mapping");
    }

    private void UpdateMapMetrics(MapSetSummary map)
    {
        MapBaseTilesText.Text = map.BaseTileCount.ToString("N0");
        MapPartialTilesText.Text = map.PartialTileCount.ToString("N0");
        MapMissingTilesText.Text = map.MissingTileCount.ToString("N0");
        MapCoverageText.Text = map.WorldCoverage.ToString("0.00") + " %";
        MapBoundsCoverageText.Text = map.BoundsCoverage.ToString("0.00") + " %";
        MapFileCountText.Text = map.AdtFileCount.ToString("N0");
        MapWdtStatusText.Text = map.HasWdt ? T("Mapping.WdtPresent") : T("Mapping.WdtMissing");
        MapWdtStatusText.Foreground = map.HasWdt
            ? new SolidColorBrush(Color.FromRgb(145, 255, 70))
            : new SolidColorBrush(Color.FromRgb(228, 196, 70));
        MapProjectIdText.Text = _activeProject.MapId.ToString();
    }

    private void ClearMapOverview()
    {
        _mapScanResult = null;
        _selectedMapSet = null;
        _mapSets.Clear();
        _mapTiles.Clear();
        ClearMapSelection();
    }

    private void ClearMapSelection()
    {
        MapBaseTilesText.Text = "0";
        MapPartialTilesText.Text = "0";
        MapMissingTilesText.Text = "4096";
        MapCoverageText.Text = "0.00 %";
        MapBoundsCoverageText.Text = "0.00 %";
        MapFileCountText.Text = "0";
        MapWdtStatusText.Text = "–";
        MapGridTitleText.Text = "64 × 64 ADT GRID";
        MapBoundsText.Text = "X 0–63  •  Y 0–63";
        ClearSelectedMapTile();
    }

    private void ClearSelectedMapTile()
    {
        MapTileGrid.SelectedItem = null;
        MapSelectedCoordinateText.Text = "X -- / Y --";
        MapSelectedStateText.Text = "–";
        MapSelectedStateValueText.Text = "–";
        MapSelectedSizeText.Text = "0 B";
        MapSelectedFileCountText.Text = "0";
        MapTileFilesList.ItemsSource = null;
        MapOpenBaseButton.IsEnabled = false;
        MapOpenWdtButton.IsEnabled = _selectedMapSet?.HasWdt == true;
        HideMapTileDetailsPanel();
    }

    private void ShowMapTileDetailsPanel()
    {
        MapTileDetailPanel.Visibility = Visibility.Visible;
        MapTileDetailSplitter.Visibility = Visibility.Visible;
        MapTileDetailSplitterColumn.Width = new GridLength(8);
        MapTileDetailColumn.Width = new GridLength(
            ResolvePanelWidth(_config.MapTileDetailWidth, 300, 600, 365));
    }

    private void HideMapTileDetailsPanel()
    {
        RememberMapTileDetailWidth();
        MapTileDetailPanel.Visibility = Visibility.Collapsed;
        MapTileDetailSplitter.Visibility = Visibility.Collapsed;
        MapTileDetailSplitterColumn.Width = new GridLength(0);
        MapTileDetailColumn.Width = new GridLength(0);
    }

    private void RememberMapTileDetailWidth()
    {
        if (MapTileDetailPanel.Visibility != Visibility.Visible ||
            MapTileDetailColumn.ActualWidth <= 0)
        {
            return;
        }

        _config.MapTileDetailWidth = NormalizePanelWidth(
            MapTileDetailColumn.ActualWidth,
            300,
            600,
            365);
    }

    private void MapTileDetailSplitter_DragCompleted(
        object sender,
        DragCompletedEventArgs e)
    {
        RememberMapTileDetailWidth();
        _configService.Save(_config);
    }

    private void CloseMapTileDetails_Click(
        object sender,
        RoutedEventArgs e)
    {
        ClearSelectedMapTile();
        MapTileGrid.Focus();
    }
    #endregion

    private void BuildPatchProfiles()
    {
        _profiles.Clear(); string[] names = ["Patch-Z", "Patch-A", "Patch-B", "Patch-C", "Patch-Test", "Patch-Release"];
        foreach (string name in names) _profiles[name] = new PatchProfile { Name = name, FileName = name.Replace("Patch", "patch") + ".MPQ", Version = _config.PatchVersion, Description = name == "Patch-Z" ? "PDS Development Patch" : "PDS " + name, Source = _config.ExportRoot, Target = Path.Combine(_config.PatchRoot, name) };
        _activePatchProfile = "Patch-Z"; SyncPatchFields(false);
    }
    private void PatchProfile_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentPatchFields(); if ((sender as FrameworkElement)?.Tag is string name && _profiles.ContainsKey(name)) { _activePatchProfile = name; SyncPatchFields(false); }
    }
    private void SaveCurrentPatchFields()
    {
        if (!_profiles.TryGetValue(
                _activePatchProfile,
                out PatchProfile? profile))
        {
            return;
        }

        // Der Patch Builder befindet sich nur noch auf der vollständigen
        // Patch-Builder-Seite. Die früheren Dashboard-Felder wurden entfernt.
        profile.Version = PatchPageVersionBox.Text.Trim();
        profile.Description = PatchPageDescriptionBox.Text.Trim();
        profile.Source = PatchPageSourceBox.Text.Trim();
        profile.Target = PatchPageTargetBox.Text.Trim();
    }
    private void SyncPatchFields(bool toFullPage)
    {
        if (!_profiles.TryGetValue(
                _activePatchProfile,
                out PatchProfile? profile))
        {
            return;
        }

        PatchPageVersionBox.Text = profile.Version;
        PatchPageDescriptionBox.Text = profile.Description;
        PatchPageSourceBox.Text = profile.Source;
        PatchPageTargetBox.Text = profile.Target;
    }
    private async void BuildPatch_Click(
        object sender,
        RoutedEventArgs e)
    {
        SaveCurrentPatchFields();

        PatchProfile profile = _profiles[_activePatchProfile];

        PatchBuildLog.AppendText(
            $"[{DateTime.Now:HH:mm:ss}] Starte {profile.Name}..." +
            Environment.NewLine);

        LastBuildState.Text = "Build läuft ●";
        ShowGlobalBusy("PATCH WIRD ERSTELLT", profile.Name + " wird gebaut und geprüft.");

        try
        {
            Progress<string> progress = new(
                line =>
                {
                    PatchBuildLog.AppendText(
                        line + Environment.NewLine);
                    PatchBuildLog.ScrollToEnd();
                });

            string output = await _patchBuilder.BuildAsync(
                profile,
                _config.MpqEditorExe,
                progress);

            string now = DateTime.Now.ToString("dd.MM.yyyy HH:mm");

            LastBuildText.Text = now;
            LastBuildState.Text = "Erfolgreich ●";

            PatchBuildLog.AppendText(
                "Fertig: " + output + Environment.NewLine);
            PatchBuildLog.ScrollToEnd();

            AddActivity(profile.Name + " Build erfolgreich");
            RefreshStatusCards();
            RefreshWorkflowStages();
            RefreshProfessionalSummary();
        }
        catch (Exception ex)
        {
            LastBuildState.Text = "Fehler ●";

            PatchBuildLog.AppendText(
                "FEHLER: " + ex.Message + Environment.NewLine);
            PatchBuildLog.ScrollToEnd();

            MessageBox.Show(
                ex.Message,
                "Patch Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            AddActivity(
                profile.Name + " Build fehlgeschlagen",
                "Fehler");
        }
        finally
        {
            HideGlobalBusy();
        }
    }
    private void OpenPatchFolder_Click(object sender, RoutedEventArgs e) { SaveCurrentPatchFields(); OpenFolder(_profiles[_activePatchProfile].Target); }
    #endregion

    #region Project Change Tracker
    private void OpenChangeTracker_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenChangeTracker(ChangeTrackerInitialAction.None);

    private void CreateChangeBaseline_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenChangeTracker(ChangeTrackerInitialAction.CreateBaseline);

    private void CompareProjectChanges_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenChangeTracker(ChangeTrackerInitialAction.Compare);

    private void OpenChangeTracker(
        ChangeTrackerInitialAction initialAction)
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        ProjectChangeTrackerWindow window = new(
            _activeProject,
            _config.Language,
            initialAction)
        {
            Owner = this
        };

        window.ShowDialog();
        RefreshChangeTrackerStatus();
        RefreshCommandPaletteCatalog();
    }

    private void RefreshChangeTrackerStatus()
    {
        if (!_uiReady ||
            ChangeBaselineStatusText is null ||
            ChangeBaselinePathText is null ||
            ChangeTrackerProjectRootText is null)
        {
            return;
        }

        ProjectChangeBaselineInfo info =
            _changeTrackerService.GetBaselineInfo(
                _activeProject.Id);

        ChangeTrackerProjectRootText.Text =
            _activeProject.ProjectRoot;

        if (!info.Exists)
        {
            ChangeBaselineStatusText.Text =
                T("ChangeTracker.NoBaseline");
            ChangeBaselineStatusText.Foreground =
                new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#F0D05C"));
            ChangeBaselinePathText.Text =
                info.SnapshotPath;
            return;
        }

        string created = info.CreatedAt?
            .ToString("yyyy-MM-dd HH:mm:ss") ?? "–";

        ChangeBaselineStatusText.Text = string.Format(
            T("ChangeTracker.BaselineAvailable"),
            created,
            info.FileCount);

        ChangeBaselineStatusText.Foreground =
            new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#C2F6FC"));

        ChangeBaselinePathText.Text =
            info.SnapshotPath;
    }
    #endregion

    #region Professional Modding Hub
    private async void ScanToolchain_Click(object sender, RoutedEventArgs e) =>
        await ScanToolchainInternalAsync(true);

    private async Task ScanToolchainInternalAsync(bool showStatus)
    {
        try
        {
            if (showStatus)
                FooterStatusText.Text = "  ● " + T("Hub.Scan");

            List<QuickLaunchItemConfig> launchItems = _quickLaunchItems
                .Select(item => new QuickLaunchItemConfig
                {
                    Id = item.Id,
                    Name = item.Name,
                    Path = item.Path,
                    Category = item.Category,
                    Arguments = item.Arguments,
                    IsEnabled = item.IsEnabled
                })
                .ToList();

            IReadOnlyList<ToolchainStatusItem> scan = await Task.Run(() =>
                _toolchainService.Scan(
                    _config,
                    _activeProject,
                    launchItems,
                    _config.Language));

            _toolchainItems.Clear();
            foreach (ToolchainStatusItem item in scan)
                _toolchainItems.Add(item);

            ToolchainGrid.Items.Refresh();
            RefreshProfessionalSummary();
        }
        catch (Exception ex)
        {
            App.WriteLog("Toolchain scan failed.", ex);
            MessageBox.Show(ex.Message, "PDS Toolchain");
        }
        finally
        {
            if (showStatus)
                FooterStatusText.Text = "  ● " + T("Common.Ready");
        }
    }

    private void ConfigureToolchainSelection_Click(object sender, RoutedEventArgs e)
    {
        if (ToolchainGrid.SelectedItem is not ToolchainStatusItem selected)
        {
            MessageBox.Show("Please select a tool first.", "PDS");
            return;
        }

        if (selected.Id.Equals("CoreRoot", StringComparison.OrdinalIgnoreCase) ||
            selected.Id.Equals("ServerExtractors", StringComparison.OrdinalIgnoreCase) ||
            selected.Id.Equals("WowBlenderStudio", StringComparison.OrdinalIgnoreCase))
        {
            OpenFolderDialog folderDialog = new()
            {
                Title = selected.Name,
                InitialDirectory = Directory.Exists(selected.Path)
                    ? selected.Path
                    : _config.WorkspaceRoot
            };

            if (folderDialog.ShowDialog() != true) return;

            if (selected.Id.Equals("CoreRoot", StringComparison.OrdinalIgnoreCase))
            {
                HubCoreRootBox.Text = folderDialog.FolderName;
                _activeProject.CoreRoot = folderDialog.FolderName;
            }
            else if (selected.Id.Equals("ServerExtractors", StringComparison.OrdinalIgnoreCase))
            {
                HubExtractorRootBox.Text = folderDialog.FolderName;
                _activeProject.ExtractorRoot = folderDialog.FolderName;
            }
            else
            {
                AddOrUpdateQuickLaunchTool(selected, folderDialog.FolderName);
            }
        }
        else if (selected.Id.Equals("WowListfile", StringComparison.OrdinalIgnoreCase))
        {
            OpenFileDialog listfileDialog = new()
            {
                Title = selected.Name,
                Filter = "Listfiles (*.txt;*.csv;*.list)|*.txt;*.csv;*.list|All files (*.*)|*.*",
                CheckFileExists = true
            };

            if (File.Exists(selected.Path))
            {
                listfileDialog.InitialDirectory = Path.GetDirectoryName(selected.Path);
                listfileDialog.FileName = Path.GetFileName(selected.Path);
            }

            if (listfileDialog.ShowDialog() != true) return;

            HubListfilePathBox.Text = listfileDialog.FileName;
            _activeProject.ListfilePath = listfileDialog.FileName;
        }
        else
        {
            OpenFileDialog dialog = new()
            {
                Title = selected.Name,
                Filter = "Programs and scripts (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|All files (*.*)|*.*",
                CheckFileExists = true
            };

            if (File.Exists(selected.Path))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(selected.Path);
                dialog.FileName = Path.GetFileName(selected.Path);
            }

            if (dialog.ShowDialog() != true) return;
            AddOrUpdateQuickLaunchTool(selected, dialog.FileName);
        }

        SaveQuickLaunchToConfig();
        SaveActiveProjectFromUi(false);
        _configService.Save(_config);
        _ = ScanToolchainInternalAsync(false);
    }

    private void AddOrUpdateQuickLaunchTool(ToolchainStatusItem selected, string path)
    {
        QuickLaunchItemViewModel? existing = _quickLaunchItems.FirstOrDefault(item =>
            item.Id.Equals(selected.Id, StringComparison.OrdinalIgnoreCase) ||
            item.Name.Equals(selected.Name, StringComparison.OrdinalIgnoreCase));

        string category = selected.Category.Equals("Clients", StringComparison.OrdinalIgnoreCase)
            ? "GameClients"
            : selected.Category is "Development" or "Database" or "Server" or "Version Control"
                ? "Development"
                : "Tools";

        if (existing is null)
        {
            existing = new QuickLaunchItemViewModel
            {
                Id = selected.Id,
                Name = selected.Name,
                Path = path,
                Category = category,
                CategoryLabel = QuickLaunchCategoryLabel(category),
                IsEnabled = true,
                IconSource = LoadProgramIcon(path)
            };
            _quickLaunchItems.Add(existing);
        }
        else
        {
            existing.Path = path;
            existing.Category = category;
            existing.CategoryLabel = QuickLaunchCategoryLabel(category);
            existing.IsEnabled = true;
            existing.IconSource = LoadProgramIcon(path);
        }

        QuickLaunchSettingsList.ItemsSource = _quickLaunchItems;
        QuickLaunchSettingsList.SelectedItem = existing;
        RefreshQuickLaunchPresentation();
    }

    private void OpenToolchainSelection_Click(object sender, RoutedEventArgs e)
    {
        if (ToolchainGrid.SelectedItem is not ToolchainStatusItem selected) return;

        if (selected.IsAvailable)
            LaunchPath(selected.Path, selected.Name);
        else if (!string.IsNullOrWhiteSpace(selected.Website))
            OpenWebsite(selected.Website);
        else
            MessageBox.Show(T("Quick.NotFound") + $"\n\n{selected.Name}\n{selected.Path}", "PDS");
    }

    private void OpenToolchainFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ToolchainGrid.SelectedItem is not ToolchainStatusItem selected) return;
        string path = selected.Path;
        if (File.Exists(path)) path = Path.GetDirectoryName(path) ?? string.Empty;
        if (Directory.Exists(path)) OpenFolder(path);
    }

    private void OpenToolchainWebsite_Click(object sender, RoutedEventArgs e)
    {
        if (ToolchainGrid.SelectedItem is ToolchainStatusItem selected &&
            !string.IsNullOrWhiteSpace(selected.Website))
        {
            OpenWebsite(selected.Website);
        }
    }

    private static void OpenWebsite(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "PDS");
        }
    }

    private void BrowseHubFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string targetName ||
            FindName(targetName) is not TextBox targetBox)
            return;

        OpenFolderDialog dialog = new()
        {
            Title = T("Settings.SelectFolder"),
            InitialDirectory = Directory.Exists(targetBox.Text)
                ? targetBox.Text
                : _activeProject.ProjectRoot
        };

        if (dialog.ShowDialog() == true)
            targetBox.Text = dialog.FolderName;
    }

    private void BrowseHubFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string targetName ||
            FindName(targetName) is not TextBox targetBox)
            return;

        OpenFileDialog dialog = new()
        {
            Title = "Select listfile or project file",
            Filter = "Text and list files (*.txt;*.csv;*.list)|*.txt;*.csv;*.list|All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (File.Exists(targetBox.Text))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(targetBox.Text);
            dialog.FileName = Path.GetFileName(targetBox.Text);
        }

        if (dialog.ShowDialog() == true)
            targetBox.Text = dialog.FileName;
    }

    private void CreateProfessionalStructure_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CaptureProfessionalProjectFromUi(_activeProject);
            IReadOnlyList<string> created = _scaffoldingService.CreateProfessionalStructure(_activeProject);
            _projectService.Save(_activeProject);
            LoadProfessionalProjectUi();
            RefreshFileTrees();
            RefreshWorkflowStages();
            RefreshProfessionalSummary();
            AddActivity(T("Hub.Message.StructureCreated"));
            MessageBox.Show($"{T("Hub.Message.StructureCreated")}\n\n{created.Count} folders created.", "PDS");
        }
        catch (Exception ex)
        {
            App.WriteLog("Professional project structure could not be created.", ex);
            MessageBox.Show(ex.Message, "PDS");
        }
    }

    private void SaveProfessionalProject_Click(object sender, RoutedEventArgs e)
    {
        CaptureProfessionalProjectFromUi(_activeProject);
        _scaffoldingService.WriteManifest(_activeProject);
        SaveActiveProjectFromUi(false);
        RefreshWorkflowStages();
        RefreshProfessionalSummary();
        AddActivity(T("Hub.Message.ProfileSaved"));
        MessageBox.Show(T("Hub.Message.ProfileSaved"), "PDS");
    }

    private void OpenProfessionalManifest_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CaptureProfessionalProjectFromUi(_activeProject);
            string path = _scaffoldingService.WriteManifest(_activeProject);
            LaunchPath(path, "Project manifest");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "PDS");
        }
    }

    private async void RunFullValidation_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CaptureProfessionalProjectFromUi(_activeProject);
            SaveActiveProjectFromUi(false);
            FooterStatusText.Text = "  ● " + T("Hub.RunValidation");

            IReadOnlyList<ValidationIssue> results = await Task.Run(() =>
                _professionalValidationService.Validate(
                    _activeProject,
                    _config,
                    _config.Language));

            _professionalValidationIssues.Clear();
            foreach (ValidationIssue result in results)
                _professionalValidationIssues.Add(result);

            _activeProject.LastValidationAt = DateTime.Now;
            _projectService.Save(_activeProject);
            ValidationGrid.Items.Refresh();
            RefreshWorkflowStages();
            RefreshProfessionalSummary();
            ModdingHubTabs.SelectedIndex = 3;
            ShowPage(ModdingHubPage, T("Nav.ModdingHub"), ModdingHubNav);
            AddActivity(T("Hub.Message.ValidationFinished"));
        }
        catch (Exception ex)
        {
            App.WriteLog("Professional project validation failed.", ex);
            MessageBox.Show(ex.Message, "PDS Validation");
        }
        finally
        {
            FooterStatusText.Text = "  ● " + T("Common.Ready");
        }
    }

    private void ExportValidationReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_professionalValidationIssues.Count == 0)
            {
                foreach (ValidationIssue result in _professionalValidationService.Validate(
                             _activeProject,
                             _config,
                             _config.Language))
                    _professionalValidationIssues.Add(result);
            }

            string report = _professionalValidationService.ExportReport(
                _activeProject,
                _professionalValidationIssues.ToList(),
                _config.Language);

            LaunchPath(report, "Validation report");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "PDS Validation");
        }
    }

    private void OpenValidationFinding_Click(object sender, RoutedEventArgs e)
    {
        if (ValidationGrid.SelectedItem is not ValidationIssue issue ||
            string.IsNullOrWhiteSpace(issue.Path))
            return;

        if (File.Exists(issue.Path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{issue.Path}\"")
            {
                UseShellExecute = true
            });
        }
        else if (Directory.Exists(issue.Path))
        {
            OpenFolder(issue.Path);
        }
        else
        {
            string? parent = Path.GetDirectoryName(issue.Path);
            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                OpenFolder(parent);
        }
    }

    private static T CreateBackgroundSnapshot<T>(T source)
        where T : class
    {
        string json = JsonSerializer.Serialize(source);

        return JsonSerializer.Deserialize<T>(json)
            ?? throw new InvalidOperationException(
                $"PDS konnte keinen Hintergrund-Snapshot für {typeof(T).Name} erstellen.");
    }

    private async void OpenReleaseReadiness_Click(object sender, RoutedEventArgs e) =>
        await ShowReleaseReadinessAsync(allowBuild: false);

    private async void BuildProfessionalRelease_Click(object sender, RoutedEventArgs e)
    {
        bool buildRequested = await ShowReleaseReadinessAsync(allowBuild: true);
        if (buildRequested)
            await BuildProfessionalReleaseInternalAsync();
    }

    private async Task<bool> ShowReleaseReadinessAsync(bool allowBuild)
    {
        try
        {
            CaptureProfessionalProjectFromUi(_activeProject);
            SaveActiveProjectFromUi(false);

            string releaseVersion = string.IsNullOrWhiteSpace(ReleaseVersionBox.Text)
                ? string.IsNullOrWhiteSpace(_activeProject.PatchVersion)
                    ? "v0.1.0"
                    : _activeProject.PatchVersion.Trim()
                : ReleaseVersionBox.Text.Trim();

            // All WPF values must be captured on the UI thread before Task.Run.
            // The background worker receives immutable POCO snapshots only.
            string releaseNotes = ReleaseNotesBox.Text;
            string language = _config.Language;
            ProjectProfile projectSnapshot = CreateBackgroundSnapshot(_activeProject);
            AppConfig configSnapshot = CreateBackgroundSnapshot(_config);

            ReleaseLogBox.Clear();
            Progress<string> progress = new(message =>
            {
                ReleaseLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                ReleaseLogBox.ScrollToEnd();
            });

            FooterStatusText.Text = "  ● " + T("ReleaseReadiness.Running");
            ReleaseReadinessReport report = await Task.Run(() =>
                _releaseReadinessService.Analyze(
                    projectSnapshot,
                    configSnapshot,
                    releaseVersion,
                    releaseNotes,
                    language,
                    progress));

            ReleaseReadinessWindow window = new(
                report,
                _releaseReadinessService,
                language,
                allowBuild)
            {
                Owner = this
            };

            bool? result = window.ShowDialog();
            AddActivity($"Release readiness: {report.ReadinessScore}% / {report.BlockerCount} blocker(s)");
            return result == true && window.BuildRequested;
        }
        catch (Exception ex)
        {
            App.WriteLog("Release readiness check failed.", ex);
            ReleaseLogBox.AppendText($"ERROR: {ex.Message}\n");
            MessageBox.Show(ex.Message, "PDS Release Readiness", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            FooterStatusText.Text = "  ● " + T("Common.Ready");
        }
    }

    private async Task BuildProfessionalReleaseInternalAsync()
    {
        try
        {
            ReleaseLogBox.Clear();
            Progress<string> progress = new(message =>
            {
                ReleaseLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                ReleaseLogBox.ScrollToEnd();
            });

            string releaseVersion = string.IsNullOrWhiteSpace(ReleaseVersionBox.Text)
                ? string.IsNullOrWhiteSpace(_activeProject.PatchVersion)
                    ? "v0.1.0"
                    : _activeProject.PatchVersion.Trim()
                : ReleaseVersionBox.Text.Trim();

            // Freeze the release input before asynchronous file work begins.
            string releaseNotes = ReleaseNotesBox.Text;
            ProjectProfile releaseProject = CreateBackgroundSnapshot(_activeProject);

            FooterStatusText.Text = "  ● " + T("Hub.BuildRelease");
            ReleaseBuildResult result = await _releaseService.BuildAsync(
                releaseProject,
                releaseVersion,
                releaseNotes,
                progress);

            ReleaseVersionBox.Text = releaseVersion;
            _activeProject.PatchVersion = releaseVersion;
            _activeProject.LastReleaseAt = DateTime.Now;
            _projectService.Save(_activeProject);
            RefreshReleaseHistory();
            RefreshWorkflowStages();
            RefreshProfessionalSummary();
            AddActivity(T("Hub.Message.ReleaseCreated"));
            MessageBox.Show($"{T("Hub.Message.ReleaseCreated")}\n\n{result.ArchivePath}", "PDS");
        }
        catch (Exception ex)
        {
            App.WriteLog("Professional release build failed.", ex);
            ReleaseLogBox.AppendText($"ERROR: {ex.Message}\n");
            MessageBox.Show(ex.Message, "PDS Release");
        }
        finally
        {
            FooterStatusText.Text = "  ● " + T("Common.Ready");
        }
    }

    private void OpenReleaseFolder_Click(object sender, RoutedEventArgs e)
    {
        string path = string.IsNullOrWhiteSpace(_activeProject.ReleaseRoot)
            ? Path.Combine(_activeProject.ProjectRoot, "06_Releases")
            : _activeProject.ReleaseRoot;
        OpenFolder(path);
    }

    private void RefreshReleaseHistory()
    {
        if (ReleaseHistoryList is null) return;

        string path = string.IsNullOrWhiteSpace(_activeProject.ReleaseRoot)
            ? Path.Combine(_activeProject.ProjectRoot, "06_Releases")
            : _activeProject.ReleaseRoot;

        try
        {
            Directory.CreateDirectory(path);
            ReleaseHistoryList.ItemsSource = new DirectoryInfo(path)
                .EnumerateFiles("*.zip")
                .OrderByDescending(file => file.LastWriteTime)
                .Take(30)
                .ToList();
        }
        catch
        {
            ReleaseHistoryList.ItemsSource = null;
        }
    }

    private void RefreshWorkflowStages()
    {
        if (WorkflowStageList is null) return;

        _workflowStages.Clear();

        bool structure = Directory.Exists(_activeProject.ProjectRoot) &&
                         Directory.Exists(_activeProject.SourceRoot) &&
                         Directory.Exists(_activeProject.StagingRoot);
        bool assets = HasExtension(_activeProject.ProjectRoot, ".wmo", ".m2", ".blp", ".png", ".dds");
        bool mapping = HasExtension(_activeProject.ProjectRoot, ".adt", ".wdt", ".wdl");
        bool database = _activeProject.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                        HasExtension(_activeProject.DatabaseRoot, ".sql");
        bool patch = HasExtension(_activeProject.PatchRoot, ".mpq", ".zip");
        bool tested = _activeProject.LastValidationAt.HasValue &&
                      !_professionalValidationIssues.Any(issue => issue.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        bool released = HasExtension(_activeProject.ReleaseRoot, ".zip");

        AddWorkflowStage("01", LocalText("Projekt einrichten", "Set up project", "Configurer le projet", "Настроить проект"),
            LocalText("Pfade, Version, Core und Speicherformat festlegen.", "Configure paths, version, core and storage mode.", "Configurer chemins, version, core et stockage.", "Настроить пути, версию, ядро и хранилище."),
            "PDS", structure);
        AddWorkflowStage("02", LocalText("Assets vorbereiten", "Prepare assets", "Préparer les assets", "Подготовить ресурсы"),
            LocalText("Modelle, Texturen, Sounds und Abhängigkeiten exportieren.", "Export models, textures, sounds and dependencies.", "Exporter modèles, textures, sons et dépendances.", "Экспортировать модели, текстуры, звуки и зависимости."),
            "wow.export • Blender • BLP", assets);
        AddWorkflowStage("03", LocalText("Maps bearbeiten", "Edit maps", "Modifier les cartes", "Редактировать карты"),
            LocalText("Terrain, Wasser, Texturen, Objekte und ADT/WDT bearbeiten.", "Edit terrain, water, textures, objects and ADT/WDT.", "Modifier terrain, eau, textures, objets et ADT/WDT.", "Редактировать ландшафт, воду, текстуры, объекты и ADT/WDT."),
            "Noggit Red / Noggit 3", mapping);
        AddWorkflowStage("04", LocalText("Datenbank & Core", "Database & core", "Base de données & core", "База данных и ядро"),
            LocalText("SQL-Änderungen, Core-Anpassungen und Extractor-Daten versionieren.", "Version SQL changes, core modifications and extractor data.", "Versionner SQL, core et données d’extraction.", "Версионировать SQL, ядро и данные экстракторов."),
            "Any core • Custom core • Client-only", database);
        AddWorkflowStage("05", LocalText("Client-Build", "Client build", "Build client", "Сборка клиента"),
            LocalText("Staging prüfen und MPQ/CASC-Testpaket erzeugen.", "Validate staging and create an MPQ/CASC test package.", "Valider le staging et créer un package MPQ/CASC.", "Проверить staging и создать MPQ/CASC-пакет."),
            "MPQ Editor • CASC tools", patch);
        AddWorkflowStage("06", LocalText("Validieren & testen", "Validate & test", "Valider & tester", "Проверить и протестировать"),
            LocalText("Dateien prüfen und im getrennten Dev-Client testen.", "Validate files and test in the separate development client.", "Valider les fichiers et tester dans le client de développement.", "Проверить файлы и протестировать в отдельном клиенте."),
            "PDS Validation", tested);
        AddWorkflowStage("07", LocalText("Release erstellen", "Create release", "Créer le release", "Создать релиз"),
            LocalText("Manifest, Prüfsummen, Changelog und versioniertes Archiv erzeugen.", "Create manifest, checksums, changelog and versioned archive.", "Créer manifest, checksums, changelog et archive versionnée.", "Создать манифест, контрольные суммы, changelog и архив."),
            "PDS Release Builder", released);
    }

    private void AddWorkflowStage(
        string number,
        string name,
        string description,
        string toolHint,
        bool complete)
    {
        _workflowStages.Add(new WorkflowStage
        {
            Number = number,
            Name = name,
            Description = description,
            ToolHint = toolHint,
            Status = complete ? "Ready" : "Open",
            IsComplete = complete
        });
    }

    private void RefreshProfessionalSummary()
    {
        if (HubToolsReadyText is null) return;

        HubToolsReadyText.Text = _toolchainItems.Count(item => item.IsAvailable).ToString();
        HubToolsMissingText.Text = _toolchainItems.Count(item => item.IsRequired && !item.IsAvailable).ToString();
        HubValidationCountText.Text = _professionalValidationIssues.Count(issue => !issue.IsOk).ToString();

        string releaseRoot = string.IsNullOrWhiteSpace(_activeProject.ReleaseRoot)
            ? Path.Combine(_activeProject.ProjectRoot, "06_Releases")
            : _activeProject.ReleaseRoot;

        int releases = 0;
        try
        {
            if (Directory.Exists(releaseRoot))
            {
                releases = Directory
                    .EnumerateFiles(releaseRoot, "*.zip", SearchOption.TopDirectoryOnly)
                    .Count();
            }
        }
        catch
        {
            // The summary must never prevent the application from starting.
        }

        HubReleaseCountText.Text = releases.ToString();

        int completed = _workflowStages.Count(stage => stage.IsComplete);
        int readiness = _workflowStages.Count == 0
            ? 0
            : (int)Math.Round(completed * 100d / _workflowStages.Count);
        HubReadinessText.Text = $"{readiness} %";
        HubProjectTitleText.Text = _activeProject.Name;
        HubProjectVersionText.Text = $"WoW {_activeProject.WowVersion}  •  {_activeProject.CoreType}  •  {_activeProject.ClientStorageMode}";
    }

    private static bool HasExtension(string root, params string[] extensions)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return false;
        HashSet<string> wanted = new(extensions, StringComparer.OrdinalIgnoreCase);
        try
        {
            return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Any(file => wanted.Contains(Path.GetExtension(file)));
        }
        catch
        {
            return false;
        }
    }

    private void InitializeAutoSave()
    {
        AutoSaveCheckBox.IsChecked = _config.AutoSaveEnabled;

        _autoSaveTimer.Stop();
        _autoSaveTimer.Interval = TimeSpan.FromSeconds(
            _config.AutoSaveIntervalSeconds);
        _autoSaveTimer.Tick -= AutoSaveTimer_Tick;
        _autoSaveTimer.Tick += AutoSaveTimer_Tick;

        if (_config.AutoSaveEnabled)
            _autoSaveTimer.Start();

        if (!_dirtyTrackingAttached)
        {
            AddHandler(
                TextBox.TextChangedEvent,
                new TextChangedEventHandler(TrackedInput_Changed));

            AddHandler(
                Selector.SelectionChangedEvent,
                new SelectionChangedEventHandler(TrackedSelection_Changed));

            AddHandler(
                ToggleButton.CheckedEvent,
                new RoutedEventHandler(TrackedToggle_Changed));

            AddHandler(
                ToggleButton.UncheckedEvent,
                new RoutedEventHandler(TrackedToggle_Changed));

            _dirtyTrackingAttached = true;
        }

        UpdateAutoSavePresentation();
    }

    private void TrackedInput_Changed(
        object sender,
        TextChangedEventArgs e) =>
        MarkUnsavedChanges();

    private void TrackedSelection_Changed(
        object sender,
        SelectionChangedEventArgs e) =>
        MarkUnsavedChanges();

    private void TrackedToggle_Changed(
        object sender,
        RoutedEventArgs e) =>
        MarkUnsavedChanges();

    private void MarkUnsavedChanges()
    {
        if (!_uiReady ||
            _suppressDirtyTracking ||
            _switchingProject)
        {
            return;
        }

        _hasUnsavedChanges = true;
    }

    private void AutoSaveTimer_Tick(
        object? sender,
        EventArgs e)
    {
        if (!_config.AutoSaveEnabled ||
            !_hasUnsavedChanges)
        {
            return;
        }

        try
        {
            SaveApplicationState(createRecoverySnapshot: true);
            FooterStatusText.Text =
                $"  ● Autosave {DateTime.Now:HH:mm}";
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Automatische Speicherung fehlgeschlagen.",
                ex);
        }
    }

    private void SaveApplicationState(
        bool createRecoverySnapshot)
    {
        if (!_uiReady)
            return;

        bool previousSuppressState =
            _suppressDirtyTracking;

        _suppressDirtyTracking = true;

        try
        {
            SaveTasksToConfig();
            SaveActiveProjectFromUi(false);
            SaveAiSettings();
            SaveQuickLaunchToConfig();

            _config.LastAutoSaveAt = DateTime.Now;
            _configService.Save(_config);

            if (createRecoverySnapshot)
            {
                _recoveryService.SaveSnapshot(
                    _config,
                    _activeProject);
            }

            _hasUnsavedChanges = false;
            UpdateAutoSavePresentation();
        }
        finally
        {
            _suppressDirtyTracking =
                previousSuppressState;
        }
    }

    private void UpdateAutoSavePresentation()
    {
        if (AutoSaveCheckBox is null)
            return;

        AutoSaveCheckBox.IsChecked =
            _config.AutoSaveEnabled;

        AutoSaveMetricText.Text =
            _config.AutoSaveEnabled
                ? "AKTIV"
                : "AUS";

        AutoSaveMetricText.Foreground =
            (Brush)FindResource(
                _config.AutoSaveEnabled
                    ? "Neon"
                    : "Gold");

        AutoSaveDetailText.Text =
            _config.AutoSaveEnabled
                ? $"Intervall: {_config.AutoSaveIntervalSeconds} s" +
                  (_config.LastAutoSaveAt.HasValue
                      ? $"\nLetztes Autosave: " +
                        $"{_config.LastAutoSaveAt.Value:g}"
                      : string.Empty)
                : "Autosave ist deaktiviert.";
    }

    private void AutoSaveSetting_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (!_uiReady ||
            _suppressDirtyTracking ||
            AutoSaveCheckBox is null)
        {
            return;
        }

        _config.AutoSaveEnabled =
            AutoSaveCheckBox.IsChecked == true;

        if (_config.AutoSaveEnabled)
            _autoSaveTimer.Start();
        else
            _autoSaveTimer.Stop();

        _configService.Save(_config);
        UpdateAutoSavePresentation();
        RunHealthCheckInternal();
    }

    private void OpenSetupWizard_Click(
        object sender,
        RoutedEventArgs e)
    {
        _ = ShowSetupWizard(firstRun: false);
    }

    private static bool RequiresSetup(AppConfig config) =>
        !config.SetupCompleted ||
        !string.Equals(
            config.SetupVersion,
            CurrentSetupSchemaVersion,
            StringComparison.Ordinal);

    private static string DetectInitialSetupLanguage()
    {
        string culture = System.Globalization.CultureInfo.CurrentUICulture
            .TwoLetterISOLanguageName
            .ToLowerInvariant();

        return culture switch
        {
            "de" => "de",
            "fr" => "fr",
            "ru" => "ru",
            "en" => "en",
            _ => "en"
        };
    }

    private bool ShowSetupWizard(bool firstRun)
    {
        string wizardLanguage = firstRun
            ? DetectInitialSetupLanguage()
            : _config.Language;

        SetupWizardWindow wizard = new(
            _activeProject,
            wizardLanguage,
            _config.AutoSaveEnabled)
        {
            Owner = this
        };

        bool? result = wizard.ShowDialog();

        if (result != true)
            return false;

        _config.AutoSaveEnabled =
            wizard.AutoSaveEnabled;
        _config.Language = wizard.SelectedLanguage;
        _config.SetupCompleted = true;
        _config.SetupVersion = CurrentSetupSchemaVersion;

        ApplyProjectToConfig(_activeProject);
        _projectService.Save(_activeProject);
        _configService.Save(_config);

        if (wizard.CreateStructureRequested)
        {
            try
            {
                _scaffoldingService
                    .CreateProfessionalStructure(
                        _activeProject);
            }
            catch (Exception ex)
            {
                App.WriteLog(
                    "Die Projektstruktur konnte im Assistenten nicht erstellt werden.",
                    ex);

                MessageBox.Show(
                    ex.Message,
                    "PDS Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        SelectLanguage(_config.Language);
        ApplyLanguage();
        LoadConfigToUi();
        LoadProfessionalProjectUi();
        LoadTasks();
        BindProjectSelectors();
        RefreshFileTrees();
        RefreshStatusCards();
        RefreshWorkflowStages();
        RefreshProfessionalSummary();

        if (!firstRun)
        {
            ModdingHubTabs.SelectedIndex = 6;
            ShowPage(
                ModdingHubPage,
                T("Nav.ModdingHub"),
                ModdingHubNav);
        }

        if (!firstRun)
            InitializeAutoSave();

        RunHealthCheckInternal();
        SaveApplicationState(
            createRecoverySnapshot: true);

        return true;
    }

    private void RunHealthCheck_Click(
        object sender,
        RoutedEventArgs e) =>
        RunHealthCheckInternal();

    private void OpenModdingPipeline_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenModdingPipeline();

    private void OpenModdingPipeline()
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        ModdingPipelineWindow window = new(
            _activeProject,
            _config,
            _config.Language)
        {
            Owner = this
        };

        window.ShowDialog();
        RunHealthCheckInternal();
        RefreshProfessionalSummary();
        RefreshCommandPaletteCatalog();
    }

    private void OpenClientDeployment_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenClientDeployment();

    private void OpenClientDeployment()
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        ClientDeploymentWindow window = new(
            _activeProject,
            _config.Language)
        {
            Owner = this
        };

        window.ShowDialog();
        _projectService.Save(_activeProject);
        ApplyProjectToConfig(_activeProject);
        _configService.Save(_config);
        LoadConfigToUi();
        RefreshProfessionalSummary();
        RefreshCommandPaletteCatalog();
    }

    private void OpenProjectHealthCenter_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenProjectHealthCenter();

    private void OpenProjectHealthCenter()
    {
        SaveTasksToConfig();
        SaveActiveProjectFromUi(false);

        ProjectChangeBaselineInfo baseline =
            _changeTrackerService.GetBaselineInfo(
                _activeProject.Id);

        ProjectHealthCenterWindow window = new(
            _config,
            _activeProject,
            _previousSessionWasUnclean,
            _recoveryService.HasSnapshot(),
            baseline)
        {
            Owner = this
        };

        window.ShowDialog();
        RunHealthCheckInternal();
        RefreshProfessionalSummary();
        RefreshCommandPaletteCatalog();
    }

    private void RunHealthCheckInternal()
    {
        if (!_uiReady ||
            HealthGrid is null)
        {
            return;
        }

        IReadOnlyList<HealthCheckItem> results =
            _healthService.Check(
                _config,
                _activeProject,
                _previousSessionWasUnclean,
                _recoveryService.HasSnapshot());

        _healthItems.Clear();

        foreach (HealthCheckItem result in results)
            _healthItems.Add(result);

        int errors = results.Count(item =>
            item.Severity.Equals(
                "Error",
                StringComparison.OrdinalIgnoreCase));

        int warnings = results.Count(item =>
            item.Severity.Equals(
                "Warning",
                StringComparison.OrdinalIgnoreCase));

        int score = Math.Max(
            0,
            100 - errors * 15 - warnings * 5);

        HealthScoreText.Text = $"{score} %";
        HealthErrorText.Text = errors.ToString();
        HealthWarningText.Text = warnings.ToString();
        HealthLastCheckText.Text = DateTime.Now.ToString("g");

        RecoveryNoticeBorder.Visibility =
            _previousSessionWasUnclean
                ? Visibility.Visible
                : Visibility.Collapsed;

        RecoveryMetricText.Text =
            _previousSessionWasUnclean
                ? "PRÜFEN"
                : "OK";

        RecoveryStatusText.Text =
            _previousSessionWasUnclean
                ? T("Stability.PreviousCrash")
                : T("Stability.CleanSession");

        UpdateAutoSavePresentation();
        HealthGrid.Items.Refresh();
    }

    private void CreateRecoverySnapshot_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            SaveApplicationState(
                createRecoverySnapshot: true);

            MessageBox.Show(
                T("Stability.SnapshotCreated"),
                "PDS",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            RunHealthCheckInternal();
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Wiederherstellungspunkt konnte nicht erstellt werden.",
                ex);

            MessageBox.Show(
                ex.Message,
                "PDS Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void RestoreRecoverySnapshot_Click(
        object sender,
        RoutedEventArgs e)
    {
        RecoverySnapshot? snapshot =
            _recoveryService.LoadLatest();

        if (snapshot is null)
        {
            MessageBox.Show(
                T("Stability.NoSnapshot"),
                "PDS Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        if (MessageBox.Show(
                T("Stability.Restore") + "?",
                "PDS Recovery",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) !=
            MessageBoxResult.Yes)
        {
            return;
        }

        _suppressDirtyTracking = true;

        try
        {
            _config = snapshot.Config;
            ProjectProfile restored =
                snapshot.Project;

            ProjectProfile? existing =
                _projects.FirstOrDefault(project =>
                    string.Equals(
                        project.Id,
                        restored.Id,
                        StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
                _projects.Remove(existing);

            _projects.Add(restored);
            _activeProject = restored;

            ApplyProjectToConfig(_activeProject);
            _projectService.Save(_activeProject);
            _configService.Save(_config);

            await SwitchProjectAsync(
                _activeProject,
                saveCurrent: false);

            _previousSessionWasUnclean = false;

            MessageBox.Show(
                T("Stability.Restored"),
                "PDS Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        finally
        {
            _suppressDirtyTracking = false;
            RunHealthCheckInternal();
        }
    }

    private void CreateDiagnostics_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            RunHealthCheckInternal();

            SaveFileDialog dialog = new()
            {
                Filter = "ZIP archive|*.zip",
                FileName =
                    $"PDS_Diagnostics_" +
                    $"{DateTime.Now:yyyyMMdd_HHmmss}.zip"
            };

            if (dialog.ShowDialog() != true)
                return;

            string package =
                _diagnosticService.CreatePackage(
                    dialog.FileName,
                    _config,
                    _activeProject,
                    _healthItems.ToList(),
                    _previousSessionWasUnclean,
                    _recoveryService.SnapshotPath);

            MessageBox.Show(
                T("Stability.DiagnosticsCreated") +
                $"\n\n{package}",
                "PDS Diagnostics",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Diagnosepaket konnte nicht erstellt werden.",
                ex);

            MessageBox.Show(
                ex.Message,
                "PDS Diagnostics",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenLogsFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        Directory.CreateDirectory(
            _diagnosticService.LogDirectory);

        OpenFolder(
            _diagnosticService.LogDirectory);
    }

    private string LocalText(string de, string en, string fr, string ru) =>
        Localization.Normalize(_config.Language) switch
        {
            "en" => en,
            "fr" => fr,
            "ru" => ru,
            _ => de
        };
    #endregion

    #region Backups
    private void RefreshBackups_Click(object sender, RoutedEventArgs e) => RefreshBackups();
    private void RefreshBackups()
    {
        try { Directory.CreateDirectory(_config.BackupRoot); BackupList.ItemsSource = new DirectoryInfo(_config.BackupRoot).EnumerateFiles("*.zip").OrderByDescending(x => x.LastWriteTime).ToList(); RefreshStatusCards(); } catch { BackupList.ItemsSource = null; }
    }
    private void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        try { if (!Directory.Exists(_config.ProjectRoot)) throw new DirectoryNotFoundException(_config.ProjectRoot); Directory.CreateDirectory(_config.BackupRoot); string file = Path.Combine(_config.BackupRoot, $"{_config.ProjectName}_{DateTime.Now:yyyyMMdd_HHmmss}.zip"); ZipFile.CreateFromDirectory(_config.ProjectRoot, file, CompressionLevel.Optimal, false); RefreshBackups(); RefreshWorkflowStages(); RefreshProfessionalSummary(); AddActivity("Backup erstellt"); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Backup"); }
    }
    private void OpenBackups_Click(object sender, RoutedEventArgs e) => OpenFolder(_config.BackupRoot);
    private void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (BackupList.SelectedItem is not FileInfo backup) { MessageBox.Show("Bitte ein Backup auswählen."); return; } if (MessageBox.Show("Das Backup wird in einen neuen Wiederherstellungsordner entpackt. Fortfahren?", "Backup", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; string target = Path.Combine(_config.WorkspaceRoot, "Restore", Path.GetFileNameWithoutExtension(backup.Name)); Directory.CreateDirectory(target); ZipFile.ExtractToDirectory(backup.FullName, target, true); OpenFolder(target); AddActivity("Backup wiederhergestellt");
    }
    #endregion

    #region Tasks/commands/wiki
    private void LoadTasks() { _tasks.Clear(); foreach (TaskData t in _config.Tasks) _tasks.Add(new TaskViewModel { Title = t.Title, IsDone = t.IsDone }); DashboardTaskList.ItemsSource = _tasks; FullTaskList.ItemsSource = _tasks; RefreshProjectOverviewMetrics(); }
    private void SaveTasksToConfig() { _config.Tasks = _tasks.Select(t => new TaskData(t.Title, t.IsDone)).ToList(); RefreshProjectOverviewMetrics(); }
    private void NewTaskMenu_Click(object sender, RoutedEventArgs e) { string title = Prompt("Aufgabe:", "Neue Aufgabe"); if (string.IsNullOrWhiteSpace(title)) return; _tasks.Add(new TaskViewModel { Title = title }); SaveTasksToConfig(); AddActivity("Aufgabe hinzugefügt"); }
    private void AddTask_Click(object sender, RoutedEventArgs e) { if (string.IsNullOrWhiteSpace(NewTaskBox.Text)) return; _tasks.Add(new TaskViewModel { Title = NewTaskBox.Text.Trim() }); NewTaskBox.Clear(); SaveTasksToConfig(); AddActivity("Aufgabe hinzugefügt"); }
    private void DeleteCompletedTasks_Click(object sender, RoutedEventArgs e) { foreach (TaskViewModel task in _tasks.Where(t => t.IsDone).ToList()) _tasks.Remove(task); SaveTasksToConfig(); }
    private void DeleteTask_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is TaskViewModel task) { _tasks.Remove(task); SaveTasksToConfig(); } }
    private void TaskCheck_Click(object sender, RoutedEventArgs e) { Dispatcher.BeginInvoke(new Action(() => { SaveTasksToConfig(); _configService.Save(_config); })); }

    private void SeedCommands()
    {
        (string Command, string DescriptionKey, string CategoryKey)[] list = [
            (".lookup creature <name>", "Command.SearchCreature", "Command.Category.Creature"),
            (".lookup item <name>", "Command.SearchItem", "Command.Category.Items"),
            (".lookup object <name>", "Command.SearchObject", "Command.Category.Objects"),
            (".morph <displayId>", "Command.MorphModel", "Command.Category.Morph"),
            (".demorph", "Command.Demorph", "Command.Category.Morph"),
            (".go creature <guid>", "Command.GoCreature", "Command.Category.Teleport"),
            (".go object <guid>", "Command.GoObject", "Command.Category.Teleport"),
            (".additem <id> [anzahl]", "Command.AddItem", "Command.Category.Items"),
            (".gobject add <id>", "Command.AddObject", "Command.Category.Objects"),
            (".npc add <id>", "Command.AddNpc", "Command.Category.Creature"),
            (".tele Programmer Isle", "Command.ProgrammerIsland", "Command.Category.Teleport"),
            (".go xyz <x> <y> <z> 451", "Command.ProjectMap", "Command.Category.Teleport"),
            (".gps", "Command.Position", "Command.Category.Debug"),
            (".server info", "Command.ServerInfo", "Command.Category.Server") ];
        foreach (var item in list)
            _commands.Add(new CommandItem { Command = item.Command, Description = T(item.DescriptionKey), Category = T(item.CategoryKey) });
    }
    private void CommandSearch_Changed(
        object sender,
        TextChangedEventArgs e)
    {
        if (!_uiReady ||
            CommandSearchBox is null ||
            CommandGrid is null)
        {
            return;
        }

        string query = CommandSearchBox.Text.Trim();

        CommandGrid.ItemsSource = _commands
            .Where(command =>
                string.IsNullOrWhiteSpace(query) ||
                command.Command.Contains(
                    query,
                    StringComparison.OrdinalIgnoreCase) ||
                command.Description.Contains(
                    query,
                    StringComparison.OrdinalIgnoreCase) ||
                command.Category.Contains(
                    query,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
    private void CommandGrid_DoubleClick(object sender, MouseButtonEventArgs e) { if (CommandGrid.SelectedItem is CommandItem item) CopyCommand(item); }
    private void CommandList_DoubleClick(object sender, MouseButtonEventArgs e) { if (DashboardCommandList.SelectedItem is CommandItem item) CopyCommand(item); }
    private void CopyCommand(CommandItem item) { Clipboard.SetText(item.Command); FooterStatusText.Text = "  ● " + T("Status.CommandCopied"); }
    private void ExportCommands_Click(object sender, RoutedEventArgs e) { SaveFileDialog d = new() { Filter = "Text|*.txt", FileName = "PDS_GM_Befehle.txt" }; if (d.ShowDialog() == true) File.WriteAllLines(d.FileName, _commands.Select(c => $"{c.Command}\t{c.Description}")); }

    private void RefreshWikiTopics()
    {
        if (WikiTopicList is null || WikiViewer is null)
            return;

        string selectedKey =
            (WikiTopicList.SelectedItem as ListBoxItem)?.Tag?.ToString()
            ?? "quickstart";

        WikiHandbookTitle.Text = WikiContentService.HandbookTitle(_config.Language);
        WikiHandbookSubtitle.Text = WikiContentService.HandbookSubtitle(_config.Language);

        string query = WikiSearchBox?.Text?.Trim() ?? string.Empty;
        IEnumerable<WikiTopicSummary> topics = WikiContentService.GetTopics(_config.Language);

        if (!string.IsNullOrWhiteSpace(query))
            topics = topics.Where(topic =>
                topic.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                topic.Key.Contains(query, StringComparison.OrdinalIgnoreCase));

        topics = _wikiFilterMode switch
        {
            "favorites" => topics.Where(topic => _wikiFavorites.Contains(topic.Key)),
            "recent" => topics
                .OrderBy(topic =>
                {
                    int index = _wikiRecentTopics.ToList().FindIndex(key =>
                        string.Equals(key, topic.Key, StringComparison.OrdinalIgnoreCase));
                    return index < 0 ? int.MaxValue : index;
                })
                .Where(topic => _wikiRecentTopics.Contains(topic.Key, StringComparer.OrdinalIgnoreCase)),
            _ => topics
        };

        List<WikiTopicSummary> filteredTopics = topics.ToList();
        WikiTopicList.Items.Clear();
        ListBoxItem? selectedItem = null;

        foreach (WikiTopicSummary topic in filteredTopics)
        {
            ListBoxItem item = new()
            {
                Content = (_wikiFavorites.Contains(topic.Key) ? "★  " : string.Empty) + topic.Title,
                Tag = topic.Key,
                ToolTip = topic.Title
            };

            WikiTopicList.Items.Add(item);
            if (topic.Key == selectedKey)
                selectedItem = item;
        }

        if (WikiResultStatusText is not null)
            WikiResultStatusText.Text = filteredTopics.Count == 1
                ? "1 topic"
                : $"{filteredTopics.Count} topics";

        WikiTopicList.SelectedItem = selectedItem
            ?? WikiTopicList.Items.OfType<ListBoxItem>().FirstOrDefault();

        UpdateWikiFavoriteVisual();
    }

    private void WikiTopic_Changed(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_uiReady || WikiTopicList is null || WikiViewer is null)
            return;

        string topicKey =
            (WikiTopicList.SelectedItem as ListBoxItem)?.Tag?.ToString()
            ?? "quickstart";

        _wikiRecentTopics.Remove(topicKey);
        _wikiRecentTopics.AddFirst(topicKey);
        while (_wikiRecentTopics.Count > 10)
            _wikiRecentTopics.RemoveLast();

        if (!_wikiHistoryNavigation)
        {
            if (_wikiNavigationIndex < _wikiNavigationHistory.Count - 1)
                _wikiNavigationHistory.RemoveRange(
                    _wikiNavigationIndex + 1,
                    _wikiNavigationHistory.Count - _wikiNavigationIndex - 1);

            if (_wikiNavigationHistory.Count == 0 ||
                !string.Equals(_wikiNavigationHistory[^1], topicKey, StringComparison.OrdinalIgnoreCase))
            {
                _wikiNavigationHistory.Add(topicKey);
                _wikiNavigationIndex = _wikiNavigationHistory.Count - 1;
            }
        }

        WikiViewer.Document = BuildWikiDocument(topicKey);
        RefreshWikiSectionNavigation();
        ScrollWikiToTop();
        UpdateWikiFavoriteVisual();
        UpdateWikiNavigationControls(topicKey);
    }

    private void ScrollWikiToTop()
    {
        if (WikiViewer is null)
            return;

        WikiViewer.Dispatcher.BeginInvoke(() =>
        {
            foreach (ScrollViewer scrollViewer in FindVisualChildren<ScrollViewer>(WikiViewer))
            {
                scrollViewer.ScrollToHome();
                break;
            }
        }, DispatcherPriority.Loaded);
    }

    private void WikiBackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_wikiNavigationIndex <= 0)
            return;

        _wikiNavigationIndex--;
        OpenWikiTopicFromNavigation(_wikiNavigationHistory[_wikiNavigationIndex]);
    }

    private void WikiForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_wikiNavigationIndex < 0 ||
            _wikiNavigationIndex >= _wikiNavigationHistory.Count - 1)
            return;

        _wikiNavigationIndex++;
        OpenWikiTopicFromNavigation(_wikiNavigationHistory[_wikiNavigationIndex]);
    }

    private void WikiPreviousTopicButton_Click(object sender, RoutedEventArgs e)
        => OpenAdjacentWikiTopic(-1);

    private void WikiNextTopicButton_Click(object sender, RoutedEventArgs e)
        => OpenAdjacentWikiTopic(1);

    private void OpenAdjacentWikiTopic(int offset)
    {
        string? currentKey = (WikiTopicList.SelectedItem as ListBoxItem)?.Tag?.ToString();
        List<WikiTopicSummary> topics = WikiContentService.GetTopics(_config.Language).ToList();
        int currentIndex = topics.FindIndex(topic =>
            string.Equals(topic.Key, currentKey, StringComparison.OrdinalIgnoreCase));
        int targetIndex = currentIndex + offset;

        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= topics.Count)
            return;

        OpenWikiTopicFromNavigation(topics[targetIndex].Key);
    }

    private void OpenWikiTopicFromNavigation(string topicKey)
    {
        _wikiHistoryNavigation = true;
        try
        {
            ListBoxItem? target = WikiTopicList.Items.OfType<ListBoxItem>()
                .FirstOrDefault(item => string.Equals(
                    item.Tag?.ToString(),
                    topicKey,
                    StringComparison.OrdinalIgnoreCase));

            if (target is null)
            {
                WikiSearchBox.Text = string.Empty;
                _wikiFilterMode = "all";
                RefreshWikiTopics();
                target = WikiTopicList.Items.OfType<ListBoxItem>()
                    .FirstOrDefault(item => string.Equals(
                        item.Tag?.ToString(),
                        topicKey,
                        StringComparison.OrdinalIgnoreCase));
            }

            if (target is not null)
            {
                WikiTopicList.SelectedItem = target;
                WikiTopicList.ScrollIntoView(target);
            }
        }
        finally
        {
            _wikiHistoryNavigation = false;
        }

        UpdateWikiNavigationControls(topicKey);
    }

    private void UpdateWikiNavigationControls(string topicKey)
    {
        List<WikiTopicSummary> topics = WikiContentService.GetTopics(_config.Language).ToList();
        int topicIndex = topics.FindIndex(topic =>
            string.Equals(topic.Key, topicKey, StringComparison.OrdinalIgnoreCase));
        WikiTopicSummary? current = topicIndex >= 0 ? topics[topicIndex] : null;

        WikiBreadcrumbText.Text = current is null
            ? WikiContentService.HandbookTitle(_config.Language)
            : $"{WikiContentService.HandbookTitle(_config.Language)}  /  {current.Title}";
        WikiBreadcrumbText.ToolTip = WikiBreadcrumbText.Text;

        WikiBackButton.IsEnabled = _wikiNavigationIndex > 0;
        WikiForwardButton.IsEnabled =
            _wikiNavigationIndex >= 0 &&
            _wikiNavigationIndex < _wikiNavigationHistory.Count - 1;
        WikiPreviousTopicButton.IsEnabled = topicIndex > 0;
        WikiNextTopicButton.IsEnabled = topicIndex >= 0 && topicIndex < topics.Count - 1;

        WikiPreviousTopicButton.ToolTip = topicIndex > 0
            ? topics[topicIndex - 1].Title
            : "No previous topic";
        WikiNextTopicButton.ToolTip = topicIndex >= 0 && topicIndex < topics.Count - 1
            ? topics[topicIndex + 1].Title
            : "No next topic";
    }

    private void RefreshWikiSectionNavigation()
    {
        if (WikiSectionList is null || WikiViewer.Document is null)
            return;

        _wikiSectionNavigation = true;
        try
        {
            WikiSectionList.Items.Clear();
            foreach (Paragraph heading in WikiViewer.Document.Blocks
                         .OfType<Paragraph>()
                         .Where(paragraph => paragraph.Tag is string title && !string.IsNullOrWhiteSpace(title)))
            {
                WikiSectionList.Items.Add(new ListBoxItem
                {
                    Content = heading.Tag?.ToString() ?? string.Empty,
                    Tag = heading,
                    ToolTip = heading.Tag?.ToString()
                });
            }

            WikiSectionList.Visibility = WikiSectionList.Items.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        finally
        {
            _wikiSectionNavigation = false;
        }
    }

    private void WikiSectionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_wikiSectionNavigation || WikiSectionList.SelectedItem is not ListBoxItem item || item.Tag is not Paragraph heading)
            return;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() => heading.BringIntoView()));
    }

    private void WikiSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_uiReady)
            RefreshWikiTopics();
    }

    private void WikiClearSearch_Click(object sender, RoutedEventArgs e)
    {
        WikiSearchBox.Text = string.Empty;
        _wikiFilterMode = "all";
        RefreshWikiTopics();
    }

    private void WikiAllFilterButton_Click(object sender, RoutedEventArgs e)
    {
        _wikiFilterMode = "all";
        RefreshWikiTopics();
    }

    private void WikiFavoritesFilterButton_Click(object sender, RoutedEventArgs e)
    {
        _wikiFilterMode = "favorites";
        RefreshWikiTopics();
    }

    private void WikiRecentFilterButton_Click(object sender, RoutedEventArgs e)
    {
        _wikiFilterMode = "recent";
        RefreshWikiTopics();
    }

    private void WikiFavoriteButton_Click(object sender, RoutedEventArgs e)
    {
        string? topicKey = (WikiTopicList.SelectedItem as ListBoxItem)?.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(topicKey))
            return;

        if (!_wikiFavorites.Add(topicKey))
            _wikiFavorites.Remove(topicKey);

        RefreshWikiTopics();
    }

    private void UpdateWikiFavoriteVisual()
    {
        if (WikiFavoriteIcon is null || WikiTopicList is null)
            return;

        string? topicKey = (WikiTopicList.SelectedItem as ListBoxItem)?.Tag?.ToString();
        bool favorite = !string.IsNullOrWhiteSpace(topicKey) && _wikiFavorites.Contains(topicKey);
        WikiFavoriteIcon.Text = favorite ? "★" : "☆";
        WikiFavoriteIcon.Foreground = new SolidColorBrush(
            (Color)ColorConverter.ConvertFromString(favorite ? "#FBBF24" : "#38BDF8"));
    }

    private FlowDocument BuildWikiDocument(string topicKey)
    {
        WikiPageContent page = WikiContentService.GetPage(
            _config.Language,
            topicKey,
            _activeProject);

        FlowDocument document = new()
        {
            PagePadding = new Thickness(34, 30, 38, 38),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            LineHeight = 24,
            Foreground = new SolidColorBrush(Color.FromRgb(218, 232, 244))
        };

        AddWikiHeader(document, page.Title);
        AddWikiLead(document, page.Lead);

        foreach (WikiBlock block in page.Blocks)
        {
            switch (block.Kind)
            {
                case WikiBlockKind.Section:
                    AddWikiSection(document, block.Title, block.Text);
                    break;
                case WikiBlockKind.Bullets:
                    if (!string.IsNullOrWhiteSpace(block.Title))
                        AddWikiSection(document, block.Title, string.Empty);
                    AddWikiBullets(document, block.Items ?? []);
                    break;
                case WikiBlockKind.Steps:
                    if (!string.IsNullOrWhiteSpace(block.Title))
                        AddWikiSection(document, block.Title, string.Empty);
                    AddWikiNumberedSteps(document, block.Items ?? []);
                    break;
                case WikiBlockKind.Note:
                    AddWikiNote(document, block.Title, block.Text, false);
                    break;
                case WikiBlockKind.Warning:
                    AddWikiNote(document, block.Title, block.Text, true);
                    break;
                case WikiBlockKind.Code:
                    if (!string.IsNullOrWhiteSpace(block.Title))
                        AddWikiSection(document, block.Title, string.Empty);
                    AddWikiCodeBlock(document, block.Text);
                    break;
                case WikiBlockKind.Discord:
                    AddWikiDiscord(document, block.Title, block.Text, block.Url);
                    break;
                case WikiBlockKind.Website:
                    AddWikiWebsite(document, block.Title, block.Text, block.Url);
                    break;
                case WikiBlockKind.Release:
                    AddWikiRelease(document, block.Title, block.Text);
                    break;
            }
        }

        return document;
    }

    private static void AddWikiHeader(
        FlowDocument document,
        string title)
    {
        Paragraph heading = new(new Run(title))
        {
            Foreground = new SolidColorBrush(
                Color.FromRgb(34, 211, 238)),
            FontSize = 27,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        };

        document.Blocks.Add(heading);

        Border line = new()
        {
            Height = 1,
            Background = new SolidColorBrush(
                Color.FromRgb(47, 99, 133)),
            Margin = new Thickness(0, 0, 0, 18)
        };

        document.Blocks.Add(
            new BlockUIContainer(line));
    }

    private static void AddWikiLead(
        FlowDocument document,
        string text)
    {
        document.Blocks.Add(
            new Paragraph(new Run(text))
            {
                Foreground = new SolidColorBrush(
                    Color.FromRgb(56, 189, 248)),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 18)
            });
    }

    private static Paragraph AddWikiSection(
        FlowDocument document,
        string title,
        string body)
    {
        Paragraph heading = new(new Run(title))
        {
            Tag = title,
            Foreground = new SolidColorBrush(
                Color.FromRgb(103, 232, 249)),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 18, 0, 7)
        };
        document.Blocks.Add(heading);

        if (!string.IsNullOrWhiteSpace(body))
        {
            document.Blocks.Add(
                new Paragraph(new Run(body))
                {
                    Margin = new Thickness(0, 0, 0, 14)
                });
        }

        return heading;
    }

    private static void AddWikiBullets(
        FlowDocument document,
        IEnumerable<string> items)
    {
        System.Windows.Documents.List list = new()
        {
            MarkerStyle = TextMarkerStyle.Disc,
            Margin = new Thickness(26, 6, 0, 16)
        };

        foreach (string item in items)
        {
            list.ListItems.Add(
                new ListItem(
                    new Paragraph(new Run(item))
                    {
                        Margin = new Thickness(0, 2, 0, 2)
                    }));
        }

        document.Blocks.Add(list);
    }

    private static void AddWikiNumberedSteps(
        FlowDocument document,
        IEnumerable<string> items)
    {
        System.Windows.Documents.List list = new()
        {
            MarkerStyle = TextMarkerStyle.Decimal,
            Margin = new Thickness(30, 6, 0, 18)
        };

        foreach (string item in items)
        {
            list.ListItems.Add(
                new ListItem(
                    new Paragraph(new Run(item))
                    {
                        Margin = new Thickness(0, 3, 0, 3)
                    }));
        }

        document.Blocks.Add(list);
    }

    private static void AddWikiRelease(
        FlowDocument document,
        string title,
        string text)
    {
        Grid header = new();
        header.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
        header.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        TextBlock titleText = new()
        {
            Text = title,
            Foreground = new SolidColorBrush(
                Color.FromRgb(103, 232, 249)),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        Border badge = new()
        {
            Background = new SolidColorBrush(
                Color.FromRgb(12, 27, 45)),
            BorderBrush = new SolidColorBrush(
                Color.FromRgb(47, 99, 133)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 2, 9, 3),
            Margin = new Thickness(12, 0, 0, 0),
            Child = new TextBlock
            {
                Text = "PATCH",
                Foreground = new SolidColorBrush(
                    Color.FromRgb(125, 211, 252)),
                FontSize = 10,
                FontWeight = FontWeights.Bold
            }
        };

        Grid.SetColumn(badge, 1);
        header.Children.Add(titleText);
        header.Children.Add(badge);

        TextBlock body = new()
        {
            Text = text,
            Foreground = new SolidColorBrush(
                Color.FromRgb(207, 226, 239)),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 8, 0, 0)
        };

        StackPanel panel = new();
        panel.Children.Add(header);
        panel.Children.Add(body);

        Border card = new()
        {
            Background = new SolidColorBrush(
                Color.FromRgb(8, 20, 34)),
            BorderBrush = new SolidColorBrush(
                Color.FromRgb(36, 68, 95)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 11, 14, 12),
            Child = panel
        };

        document.Blocks.Add(
            new BlockUIContainer(card)
            {
                Margin = new Thickness(0, 0, 0, 9)
            });
    }

    private static void AddWikiNote(
        FlowDocument document,
        string title,
        string text,
        bool warning)
    {
        Color borderColor = warning
            ? Color.FromRgb(245, 158, 11)
            : Color.FromRgb(34, 211, 238);

        Color titleColor = warning
            ? Color.FromRgb(251, 191, 36)
            : Color.FromRgb(103, 232, 249);

        StackPanel content = new();
        content.Children.Add(
            new TextBlock
            {
                Text = title.ToUpperInvariant(),
                Foreground = new SolidColorBrush(titleColor),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12
            });
        content.Children.Add(
            new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(
                    Color.FromRgb(207, 226, 239)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0),
                LineHeight = 20
            });

        Border border = new()
        {
            Background = new SolidColorBrush(
                Color.FromArgb(220, 8, 20, 34)),
            BorderBrush = new SolidColorBrush(borderColor),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(14, 11, 14, 12),
            Margin = new Thickness(0, 10, 0, 14),
            Child = content
        };

        document.Blocks.Add(new BlockUIContainer(border));
    }

    private static void AddWikiCodeBlock(
        FlowDocument document,
        string text)
    {
        TextBlock code = new()
        {
            Text = text,
            FontFamily = new FontFamily("Consolas"),
            Foreground = new SolidColorBrush(
                Color.FromRgb(165, 243, 252)),
            Background = new SolidColorBrush(
                Color.FromRgb(4, 12, 22)),
            Padding = new Thickness(14),
            TextWrapping = TextWrapping.Wrap
        };

        Border border = new()
        {
            BorderBrush = new SolidColorBrush(
                Color.FromRgb(36, 68, 95)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = code,
            Margin = new Thickness(0, 8, 0, 14)
        };

        document.Blocks.Add(new BlockUIContainer(border));
    }

    private void AddWikiDiscord(
        FlowDocument document,
        string name,
        string description,
        string url)
    {
        AddWikiExternalCard(
            document,
            "DISCORD",
            name,
            description,
            url,
            Color.FromRgb(34, 211, 238));
    }

    private void AddWikiWebsite(
        FlowDocument document,
        string name,
        string description,
        string url)
    {
        AddWikiExternalCard(
            document,
            "WEB",
            name,
            description,
            url,
            Color.FromRgb(56, 189, 248));
    }

    private void AddWikiExternalCard(
        FlowDocument document,
        string type,
        string name,
        string description,
        string url,
        Color accent)
    {
        StackPanel panel = new();

        TextBlock typeText = new()
        {
            Text = type,
            Foreground = new SolidColorBrush(accent),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold
        };
        panel.Children.Add(typeText);

        TextBlock nameText = new()
        {
            Margin = new Thickness(0, 3, 0, 0),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold
        };

        Hyperlink link = new(new Run(name + "  ↗"))
        {
            Foreground = new SolidColorBrush(accent),
            TextDecorations = null,
            Tag = url,
            ToolTip = url
        };
        link.Click += WikiExternalLink_Click;
        nameText.Inlines.Add(link);
        panel.Children.Add(nameText);

        panel.Children.Add(
            new TextBlock
            {
                Text = description,
                Foreground = new SolidColorBrush(
                    Color.FromRgb(183, 205, 222)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0),
                LineHeight = 19
            });

        Border card = new()
        {
            Background = new SolidColorBrush(
                Color.FromArgb(230, 8, 20, 34)),
            BorderBrush = new SolidColorBrush(
                Color.FromArgb(150, accent.R, accent.G, accent.B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(14, 11, 14, 12),
            Margin = new Thickness(0, 5, 0, 7),
            Child = panel
        };

        document.Blocks.Add(new BlockUIContainer(card));
    }

    private void WikiExternalLink_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Hyperlink hyperlink ||
            hyperlink.Tag is not string url ||
            string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(
                new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });

            AddActivity("Externer Wiki-Link geöffnet: " + url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Der Link konnte nicht geöffnet werden.\n\n" +
                url + "\n\n" + ex.Message,
                "PDS Wiki",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
    #endregion

    #region Checks/organize
    private void SeedChecks()
    {
        _checks.Add(new CheckItem { Icon = "▰", Name = T("Check.Folders"), Value = "–" });
        _checks.Add(new CheckItem { Icon = "△", Name = T("Check.MissingAssets"), Value = "–" });
        _checks.Add(new CheckItem { Icon = "♧", Name = T("Check.Duplicates"), Value = "–" });
        _checks.Add(new CheckItem { Icon = "▧", Name = T("Check.InvalidTextures"), Value = "–" });
        _checks.Add(new CheckItem { Icon = "◇", Name = T("Check.MpqPaths"), Value = "–" });
        _checks.Add(new CheckItem { Icon = "✓", Name = T("Check.Ready"), Value = "–" });
    }
    private async void RunProjectCheck_Click(object sender, RoutedEventArgs e)
    {
        FooterStatusText.Text = "  ● " + T("Dashboard.CheckNow");
        await Task.Run(() => Thread.Sleep(250));
        string[] required = ["Assets", "Maps", "WMO", "M2", "Textures", "Sounds", "SQL", "DBC", "Scripts", "Data", "Documents", "Releases", "Backups"];
        int missingFolders = required.Count(x => !Directory.Exists(Path.Combine(_config.ProjectRoot, x)));
        int duplicates = _assets.GroupBy(a => new { a.Name, a.Size }).Count(g => g.Count() > 1);
        int invalidTextures = _assets.Count(a => a.Type == "BLP" && a.Size == 0);
        int missingAssets = _assets.Count(a => !File.Exists(a.FullPath));
        bool mpqOk = Directory.Exists(_config.PatchRoot) && (File.Exists(_config.MpqEditorExe) || Directory.Exists(_config.ExportRoot));
        SetCheck(0, missingFolders == 0 ? "OK" : missingFolders.ToString(), missingFolders == 0);
        SetCheck(1, missingAssets.ToString(), missingAssets == 0);
        SetCheck(2, duplicates.ToString(), duplicates == 0);
        SetCheck(3, invalidTextures.ToString(), invalidTextures == 0);
        SetCheck(4, mpqOk ? "OK" : T("Status.Error"), mpqOk);
        bool ready = missingFolders == 0 && missingAssets == 0 && invalidTextures == 0 && mpqOk;
        SetCheck(5, ready ? "OK" : T("Status.Check"), ready);
        AssistantCheckList.Items.Refresh();
        FooterStatusText.Text = ready ? "  ● " + T("Status.ProjectReady") : "  ● " + T("Status.CheckFinished");
        AddActivity(T("Activity.CheckFinished"));
    }
    private void SetCheck(int index, string value, bool ok) { _checks[index].Value = value; _checks[index].IsOk = ok; _checks[index].Icon = ok ? "✓" : "!"; }
    private void FindEmptyFolders_Click(object sender, RoutedEventArgs e) { if (!Directory.Exists(_config.ProjectRoot)) return; var folders = Directory.EnumerateDirectories(_config.ProjectRoot, "*", SearchOption.AllDirectories).Where(d => !Directory.EnumerateFileSystemEntries(d).Any()).ToList(); OrganizeOutput.Text = folders.Count == 0 ? "Keine leeren Ordner gefunden." : string.Join(Environment.NewLine, folders); }
    private void AnalyzeTypes_Click(object sender, RoutedEventArgs e) { var groups = _assets.GroupBy(a => a.Type).OrderByDescending(g => g.Count()); OrganizeOutput.Text = string.Join(Environment.NewLine, groups.Select(g => $"{g.Key,-8} {g.Count(),8:N0} Dateien   {g.Sum(x => x.Size) / 1_048_576d,10:0.00} MB")); }
    private void CreateStructure_Click(object sender, RoutedEventArgs e) { string[] folders = ["Assets", "Assets\\Maps", "Assets\\WMO", "Assets\\M2", "Assets\\Textures", "Assets\\Sounds", "SQL", "DBC", "Scripts", "Data", "Documents", "Releases", "Backups", "Patches"]; foreach (string folder in folders) Directory.CreateDirectory(Path.Combine(_config.ProjectRoot, folder)); RefreshFileTrees(); AddActivity("Projektstruktur erstellt"); MessageBox.Show("Projektstruktur wurde erstellt."); }
    #endregion

    #region AI
    private string SelectedAiProvider => (AiProviderBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Gemini";
    private void SelectAiProvider(string provider) { foreach (ComboBoxItem item in AiProviderBox.Items.OfType<ComboBoxItem>()) if (string.Equals(item.Content?.ToString(), provider, StringComparison.OrdinalIgnoreCase)) { AiProviderBox.SelectedItem = item; return; } AiProviderBox.SelectedIndex = 1; }
    private string GetAiModel(string provider) => provider switch { "OpenAI" => _config.OpenAiModel, "Ollama" => _config.OllamaModel, _ => _config.GeminiModel };
    private void SaveAiSettings() { string model = AiModelBox.Text.Trim(); if (SelectedAiProvider == "OpenAI") _config.OpenAiModel = model; else if (SelectedAiProvider == "Ollama") _config.OllamaModel = model; else _config.GeminiModel = model; _config.AiProvider = SelectedAiProvider; }
    private void AiProvider_Changed(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_uiReady ||
            !IsLoaded ||
            AiProviderBox is null ||
            AiModelBox is null ||
            AiStatusText is null)
        {
            return;
        }

        SaveAiSettings();
        AiModelBox.Text = GetAiModel(SelectedAiProvider);
        UpdateAiStatus();
    }
    private void UpdateAiStatus() => AiStatusText.Text = SelectedAiProvider == "Ollama" ? "Lokal · kein API-Key" : (_secrets.Load(SelectedAiProvider) is null ? "Kein API-Key" : "API-Key vorhanden");
    private void SetApiKey_Click(object sender, RoutedEventArgs e) { if (SelectedAiProvider == "Ollama") { MessageBox.Show("Ollama benötigt keinen API-Key."); return; } ApiKeyWindow dialog = new(_secrets, SelectedAiProvider) { Owner = this }; dialog.ShowDialog(); UpdateAiStatus(); }
    private void DeleteApiKey_Click(object sender, RoutedEventArgs e) { if (SelectedAiProvider != "Ollama") _secrets.Delete(SelectedAiProvider); UpdateAiStatus(); }
    private void ClearChat_Click(object sender, RoutedEventArgs e) { _chat.Clear(); AiOutput.Document.Blocks.Clear(); }
    private async void SendAi_Click(object sender, RoutedEventArgs e)
    {
        string text = AiInput.Text.Trim(); if (string.IsNullOrWhiteSpace(text)) return; string provider = SelectedAiProvider; string? key = provider == "Ollama" ? null : _secrets.Load(provider); if (provider != "Ollama" && string.IsNullOrWhiteSpace(key)) { MessageBox.Show("Bitte zuerst einen API-Key einrichten."); return; } AddChatParagraph("PDS", text, Brushes.Lime); _chat.Add(new ChatMessage("user", text)); AiInput.Clear(); AiStatusText.Text = provider + " antwortet...";
        try { string? context = AiContextCheck.IsChecked == true ? $"Workspace: {_config.WorkspaceRoot}\nProjekt: {_config.ProjectRoot}\nAssets: {_assets.Count}\nMap-ID: {_config.MapId}\nPatch: {_activePatchProfile}" : null; string reply = await _ai.SendAsync(provider, key, AiModelBox.Text.Trim(), _chat.TakeLast(14).ToList(), context, CancellationToken.None); _chat.Add(new ChatMessage("assistant", reply)); AddChatParagraph(provider.ToUpperInvariant(), reply, Brushes.LightSkyBlue); AiStatusText.Text = "Bereit"; AddActivity(provider + " Antwort erhalten"); } catch (Exception ex) { AiStatusText.Text = "Fehler"; MessageBox.Show(ex.Message, "PDS KI"); }
    }
    private void AddChatParagraph(string who, string text, Brush brush) { Paragraph paragraph = new(); paragraph.Inlines.Add(new Run(who + ":\n") { Foreground = brush, FontWeight = FontWeights.Bold }); paragraph.Inlines.Add(new Run(text) { Foreground = Brushes.Honeydew }); AiOutput.Document.Blocks.Add(paragraph); AiOutput.ScrollToEnd(); }
    #endregion

    #region Misc
    private void AddActivity(string text, string state = "OK") { _activities.Insert(0, new ActivityItem { Time = DateTime.Now.ToString("HH:mm"), Text = text, State = state }); while (_activities.Count > 100) _activities.RemoveAt(_activities.Count - 1); }
    private void ExportLog_Click(object sender, RoutedEventArgs e) { Directory.CreateDirectory(Path.Combine(_config.WorkspaceRoot, "11_Admin_Center", "Logs")); string file = Path.Combine(_config.WorkspaceRoot, "11_Admin_Center", "Logs", $"PDS_{DateTime.Now:yyyyMMdd_HHmmss}.log"); File.WriteAllLines(file, _activities.Select(a => $"{a.Time}\t{a.State}\t{a.Text}")); Process.Start("explorer.exe", $"/select,\"{file}\""); }
    private void About_Click(object sender, RoutedEventArgs e) => MessageBox.Show("PDS v6.7.9\n\nCore-independent WoW development workspace\nSupports common and custom cores\nSupports every WoW version and custom client builds\n\nDeveloper: PDS Community", "About PDS");
    private static string Prompt(string message, string title, string initial = "")
    {
        Window dialog = new() { Title = title, Width = 430, Height = 170, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(2, 5, 4)), Foreground = Brushes.Honeydew, ResizeMode = ResizeMode.NoResize };
        Grid grid = new() { Margin = new Thickness(14) }; grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition()); TextBlock label = new() { Text = message, Foreground = Brushes.LightGreen }; TextBox box = new() { Text = initial, Margin = new Thickness(0, 10, 0, 10), Padding = new Thickness(6), Background = Brushes.Black, Foreground = Brushes.Honeydew, BorderBrush = Brushes.Green }; StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; Button ok = new() { Content = "OK", Width = 90, Margin = new Thickness(4), IsDefault = true }; Button cancel = new() { Content = "ABBRECHEN", Width = 100, Margin = new Thickness(4), IsCancel = true }; ok.Click += (_, _) => dialog.DialogResult = true; buttons.Children.Add(cancel); buttons.Children.Add(ok); Grid.SetRow(box, 1); Grid.SetRow(buttons, 2); grid.Children.Add(label); grid.Children.Add(box); grid.Children.Add(buttons); dialog.Content = grid; box.Focus(); box.SelectAll(); return dialog.ShowDialog() == true ? box.Text : string.Empty;
    }
    #endregion
    private void ShowGlobalBusy(string title, string status)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ShowGlobalBusy(title, status));
            return;
        }

        GlobalBusyTitleText.Text = title;
        GlobalBusyStatusText.Text = status;
        GlobalBusyProgress.IsIndeterminate = true;
        GlobalBusyOverlay.Visibility = Visibility.Visible;
    }

    private void HideGlobalBusy()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(HideGlobalBusy);
            return;
        }

        GlobalBusyOverlay.Visibility = Visibility.Collapsed;
    }


}
