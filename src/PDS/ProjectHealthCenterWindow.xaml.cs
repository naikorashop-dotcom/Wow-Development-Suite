using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class ProjectHealthCenterWindow : Window
{
    private readonly AppConfig _config;
    private readonly ProjectProfile _project;
    private readonly bool _previousSessionWasUnclean;
    private readonly bool _recoverySnapshotAvailable;
    private readonly ProjectChangeBaselineInfo _baselineInfo;
    private readonly ProjectHealthCenterService _service = new();
    private readonly ObservableCollection<ProjectHealthCenterItem> _visibleItems = [];
    private readonly string _language;
    private ProjectHealthCenterReport? _report;
    private CancellationTokenSource? _cancellation;
    private bool _busy;
    private readonly HashSet<string> _ignoredChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<HealthFixHistoryEntry> _fixHistory = [];
    private string FixHistoryPath => Path.Combine(_project.ProjectRoot, ".projectx", "health-fix-history.json");
    private string HealthBaselinePath => Path.Combine(_project.ProjectRoot, ".projectx", "health-baseline.json");
    private HealthBaselineSnapshot? _healthBaseline;

    public ProjectHealthCenterWindow(
        AppConfig config,
        ProjectProfile project,
        bool previousSessionWasUnclean,
        bool recoverySnapshotAvailable,
        ProjectChangeBaselineInfo baselineInfo)
    {
        _config = SnapshotConfig(config);
        _project = SnapshotProject(project);
        _previousSessionWasUnclean = previousSessionWasUnclean;
        _recoverySnapshotAvailable = recoverySnapshotAvailable;
        _baselineInfo = baselineInfo;
        _language = Localization.Normalize(config.Language);

        InitializeComponent();
        Localization.Apply(this, _language);
        HealthItemGrid.ItemsSource = _visibleItems;
        ProjectPathText.Text = $"{_project.Name}  •  WoW {_project.WowVersion}  •  {_project.ProjectRoot}";
        ApplyColumnHeaders();
        BuildFilters();
        LoadFixHistory();
        LoadHealthBaseline();
        UpdateFixHistoryButtons();
        UpdateBaselinePresentation();
        ClearSelection();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e) => await ScanInternalAsync();

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_busy) return;
        MessageBoxResult result = MessageBox.Show(T("HealthCenter.CloseWhileBusy"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.No) { e.Cancel = true; return; }
        _cancellation?.Cancel();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_busy) { Close(); e.Handled = true; }
        else if (e.Key == Key.F5 && !_busy) { _ = ScanInternalAsync(); e.Handled = true; }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await ScanInternalAsync();

    private async Task ScanInternalAsync()
    {
        if (_busy) return;
        BeginOperation(T("HealthCenter.Scanning"));
        try
        {
            IProgress<string> progress = new Progress<string>(message => ProgressText.Text = message);
            CancellationToken token = _cancellation!.Token;
            ProjectHealthCenterReport report = await Task.Run(
                () => _service.Analyze(_config, _project, _previousSessionWasUnclean, _recoverySnapshotAvailable, _baselineInfo, progress, token),
                token);
            _report = report;
            UpdatePresentation();
            BuildFilters();
            ApplyFilter();
            FooterText.Text = string.Format(T("HealthCenter.ScanComplete"), report.Score, report.ActionCount);
            UpdateBaselinePresentation();
        }
        catch (OperationCanceledException) { FooterText.Text = T("HealthCenter.Cancelled"); }
        catch (Exception ex)
        {
            App.WriteLog("Project Health Center scan failed.", ex);
            FooterText.Text = ex.Message;
            MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { EndOperation(); }
    }

    private async void FixSafe_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _report is null) return;
        List<ProjectHealthCenterItem> fixable = _report.Items
            .Where(item => item.CanAutoFix && item.FixKind.Equals("CreateDirectory", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.Path))
            .ToList();
        if (fixable.Count == 0)
        {
            MessageBox.Show(T("HealthCenter.NoAutoFix"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        MessageBoxResult result = MessageBox.Show(string.Format(T("HealthCenter.FixConfirm"), fixable.Count), Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        int created = 0;
        List<string> createdPaths = [];
        foreach (ProjectHealthCenterItem item in fixable)
        {
            try
            {
                if (!Directory.Exists(item.Path))
                {
                    Directory.CreateDirectory(item.Path);
                    createdPaths.Add(item.Path);
                    created++;
                }
            }
            catch (Exception ex) { App.WriteLog($"Health Center could not create directory: {item.Path}", ex); }
        }
        if (createdPaths.Count > 0)
            RecordFix(T("HealthCenter.History.SafeFixes"), createdPaths);
        FooterText.Text = string.Format(T("HealthCenter.FixComplete"), created);
        await ScanInternalAsync();
    }

    private void SaveBaseline_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) return;
        MessageBoxResult result = MessageBox.Show(T("HealthCenter.Baseline.SaveConfirm"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _healthBaseline = HealthBaselineSnapshot.FromReport(_report);
        SaveHealthBaseline();
        UpdateBaselinePresentation();
        FooterText.Text = T("HealthCenter.Baseline.Saved");
    }

    private void CompareBaseline_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null || _healthBaseline is null)
        {
            MessageBox.Show(T("HealthCenter.Baseline.Missing"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        HealthBaselineComparison comparison = HealthBaselineComparison.Create(_healthBaseline, _report);
        StringBuilder text = new();
        text.AppendLine(string.Format(T("HealthCenter.Baseline.ComparedAt"), _healthBaseline.CreatedAt.ToString("dd.MM.yyyy HH:mm")));
        text.AppendLine();
        text.AppendLine(string.Format(T("HealthCenter.Baseline.ScoreChange"), Signed(comparison.ScoreDelta), _healthBaseline.Score, _report.Score));
        text.AppendLine(string.Format(T("HealthCenter.Baseline.ErrorChange"), Signed(comparison.ErrorDelta), _healthBaseline.ErrorCount, _report.ErrorCount));
        text.AppendLine(string.Format(T("HealthCenter.Baseline.WarningChange"), Signed(comparison.WarningDelta), _healthBaseline.WarningCount, _report.WarningCount));
        text.AppendLine(string.Format(T("HealthCenter.Baseline.NewIssues"), comparison.NewIssueKeys.Count));
        text.AppendLine(string.Format(T("HealthCenter.Baseline.ResolvedIssues"), comparison.ResolvedIssueKeys.Count));

        if (comparison.NewIssueKeys.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(T("HealthCenter.Baseline.NewIssuesTitle"));
            foreach (string key in comparison.NewIssueKeys.Take(12)) text.AppendLine("  + " + key);
        }
        if (comparison.ResolvedIssueKeys.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(T("HealthCenter.Baseline.ResolvedIssuesTitle"));
            foreach (string key in comparison.ResolvedIssueKeys.Take(12)) text.AppendLine("  ✓ " + key);
        }

        MessageBox.Show(text.ToString(), T("HealthCenter.Baseline.CompareTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void DeleteBaseline_Click(object sender, RoutedEventArgs e)
    {
        if (_healthBaseline is null) return;
        MessageBoxResult result = MessageBox.Show(T("HealthCenter.Baseline.DeleteConfirm"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;
        try { if (File.Exists(HealthBaselinePath)) File.Delete(HealthBaselinePath); }
        catch (Exception ex) { App.WriteLog("Health baseline could not be deleted.", ex); }
        _healthBaseline = null;
        UpdateBaselinePresentation();
        FooterText.Text = T("HealthCenter.Baseline.Deleted");
    }

    private void LoadHealthBaseline()
    {
        try
        {
            if (!File.Exists(HealthBaselinePath)) return;
            _healthBaseline = JsonSerializer.Deserialize<HealthBaselineSnapshot>(File.ReadAllText(HealthBaselinePath));
        }
        catch (Exception ex) { App.WriteLog("Health baseline could not be loaded.", ex); }
    }

    private void SaveHealthBaseline()
    {
        try
        {
            string? directory = Path.GetDirectoryName(HealthBaselinePath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(HealthBaselinePath, JsonSerializer.Serialize(_healthBaseline, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            App.WriteLog("Health baseline could not be saved.", ex);
            MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateBaselinePresentation()
    {
        if (BaselineStatusText is null || CompareBaselineButton is null || DeleteBaselineButton is null) return;
        bool exists = _healthBaseline is not null;
        CompareBaselineButton.IsEnabled = exists && _report is not null;
        DeleteBaselineButton.IsEnabled = exists;
        if (!exists)
        {
            BaselineStatusText.Text = T("HealthCenter.Baseline.None");
            BaselineStatusText.Foreground = (System.Windows.Media.Brush)FindResource("Muted");
            return;
        }

        string status = string.Format(T("HealthCenter.Baseline.Status"), _healthBaseline!.CreatedAt.ToString("dd.MM.yyyy HH:mm"), _healthBaseline.Score);
        if (_report is not null)
        {
            HealthBaselineComparison comparison = HealthBaselineComparison.Create(_healthBaseline, _report);
            status += "  •  " + string.Format(T("HealthCenter.Baseline.CompactDelta"), Signed(comparison.ScoreDelta), comparison.NewIssueKeys.Count, comparison.ResolvedIssueKeys.Count);
            BaselineStatusText.Foreground = comparison.ScoreDelta < 0 || comparison.NewIssueKeys.Count > 0
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(103, 232, 249));
        }
        BaselineStatusText.Text = status;
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString();

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cancellation?.Cancel();

    private void ShowFixHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_fixHistory.Count == 0)
        {
            MessageBox.Show(T("HealthCenter.History.Empty"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        StringBuilder text = new();
        foreach (HealthFixHistoryEntry entry in _fixHistory.OrderByDescending(item => item.Timestamp).Take(30))
        {
            text.AppendLine($"{entry.Timestamp:dd.MM.yyyy HH:mm:ss}  •  {entry.Description}");
            foreach (string path in entry.CreatedPaths) text.AppendLine($"    + {path}");
            if (entry.Undone) text.AppendLine("    " + T("HealthCenter.History.Undone"));
            text.AppendLine();
        }
        MessageBox.Show(text.ToString(), T("HealthCenter.History.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void UndoLastFix_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        HealthFixHistoryEntry? entry = _fixHistory
            .Where(item => !item.Undone)
            .OrderByDescending(item => item.Timestamp)
            .FirstOrDefault();
        if (entry is null)
        {
            MessageBox.Show(T("HealthCenter.History.NothingToUndo"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        MessageBoxResult result = MessageBox.Show(
            string.Format(T("HealthCenter.History.UndoConfirm"), entry.Description, entry.CreatedPaths.Count),
            Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        int removed = 0;
        int skipped = 0;
        foreach (string path in entry.CreatedPaths.OrderByDescending(value => value.Length))
        {
            try
            {
                if (!Directory.Exists(path)) continue;
                if (Directory.EnumerateFileSystemEntries(path).Any()) { skipped++; continue; }
                Directory.Delete(path, false);
                removed++;
            }
            catch (Exception ex)
            {
                skipped++;
                App.WriteLog($"Health Center undo failed: {path}", ex);
            }
        }

        entry.Undone = removed > 0 && skipped == 0;
        entry.UndoTimestamp = DateTime.Now;
        SaveFixHistory();
        UpdateFixHistoryButtons();
        FooterText.Text = string.Format(T("HealthCenter.History.UndoResult"), removed, skipped);
        await ScanInternalAsync();
    }

    private void RecordFix(string description, IEnumerable<string> createdPaths)
    {
        List<string> paths = createdPaths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (paths.Count == 0) return;
        _fixHistory.Add(new HealthFixHistoryEntry
        {
            Timestamp = DateTime.Now,
            Description = description,
            CreatedPaths = paths
        });
        SaveFixHistory();
        UpdateFixHistoryButtons();
    }

    private void LoadFixHistory()
    {
        try
        {
            if (!File.Exists(FixHistoryPath)) return;
            List<HealthFixHistoryEntry>? history = JsonSerializer.Deserialize<List<HealthFixHistoryEntry>>(File.ReadAllText(FixHistoryPath));
            if (history is null) return;
            _fixHistory.Clear();
            _fixHistory.AddRange(history.OrderBy(item => item.Timestamp).TakeLast(200));
        }
        catch (Exception ex) { App.WriteLog("Health Center fix history could not be loaded.", ex); }
    }

    private void SaveFixHistory()
    {
        try
        {
            string? directory = Path.GetDirectoryName(FixHistoryPath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            string json = JsonSerializer.Serialize(_fixHistory.TakeLast(200), new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FixHistoryPath, json);
        }
        catch (Exception ex) { App.WriteLog("Health Center fix history could not be saved.", ex); }
    }

    private void UpdateFixHistoryButtons()
    {
        if (ShowFixHistoryButton is null || UndoLastFixButton is null) return;
        ShowFixHistoryButton.IsEnabled = _fixHistory.Count > 0;
        UndoLastFixButton.IsEnabled = _fixHistory.Any(item => !item.Undone);
    }

    private sealed class HealthBaselineSnapshot
    {
        public DateTime CreatedAt { get; set; }
        public int Score { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public List<string> IssueKeys { get; set; } = [];

        public static HealthBaselineSnapshot FromReport(ProjectHealthCenterReport report) => new()
        {
            CreatedAt = DateTime.Now,
            Score = report.Score,
            ErrorCount = report.ErrorCount,
            WarningCount = report.WarningCount,
            IssueKeys = report.Items
                .Where(item => item.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase) || item.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase))
                .Select(item => $"{item.Severity}: {item.Category} — {item.Title}")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .ToList()
        };
    }

    private sealed class HealthBaselineComparison
    {
        public int ScoreDelta { get; init; }
        public int ErrorDelta { get; init; }
        public int WarningDelta { get; init; }
        public List<string> NewIssueKeys { get; init; } = [];
        public List<string> ResolvedIssueKeys { get; init; } = [];

        public static HealthBaselineComparison Create(HealthBaselineSnapshot baseline, ProjectHealthCenterReport report)
        {
            HashSet<string> oldIssues = new(baseline.IssueKeys, StringComparer.OrdinalIgnoreCase);
            HashSet<string> currentIssues = report.Items
                .Where(item => item.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase) || item.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase))
                .Select(item => $"{item.Severity}: {item.Category} — {item.Title}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new HealthBaselineComparison
            {
                ScoreDelta = report.Score - baseline.Score,
                ErrorDelta = report.ErrorCount - baseline.ErrorCount,
                WarningDelta = report.WarningCount - baseline.WarningCount,
                NewIssueKeys = currentIssues.Except(oldIssues).OrderBy(value => value).ToList(),
                ResolvedIssueKeys = oldIssues.Except(currentIssues).OrderBy(value => value).ToList()
            };
        }
    }

    private sealed class HealthFixHistoryEntry
    {
        public DateTime Timestamp { get; set; }
        public string Description { get; set; } = string.Empty;
        public List<string> CreatedPaths { get; set; } = [];
        public bool Undone { get; set; }
        public DateTime? UndoTimestamp { get; set; }
    }

    private void Filter_Changed(object sender, EventArgs e)
    {
        if (!IsLoaded) return;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_report is null)
        {
            if (FilterSummaryText is not null)
                FilterSummaryText.Text = "0 Treffer";

            return;
        }

        string search = SearchBox.Text.Trim();
        string category = (CategoryFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        string severity = (SeverityFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        IEnumerable<ProjectHealthCenterItem> items = _report.Items
            .Where(item => !_ignoredChecks.Contains(ItemKey(item)));

        if (!category.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            items = items.Where(item => item.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

        if (!severity.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            items = items.Where(item => item.Severity.Equals(severity, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
            items = items.Where(item => $"{item.Title} {item.Details} {item.SuggestedAction} {item.Path} {item.Category}".Contains(search, StringComparison.OrdinalIgnoreCase));

        _visibleItems.Clear();
        foreach (ProjectHealthCenterItem item in items)
            _visibleItems.Add(item);

        if (FilterSummaryText is not null)
        {
            string hitText = _visibleItems.Count == 1 ? "1 Treffer" : $"{_visibleItems.Count} Treffer";
            FilterSummaryText.Text = $"{hitText} von {_report.Items.Count}";
        }

        if (_visibleItems.Count > 0)
            HealthItemGrid.SelectedIndex = 0;
        else
            ClearSelection();
    }

    private void ClearFilters_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();

        if (CategoryFilter.Items.Count > 0)
            CategoryFilter.SelectedIndex = 0;

        if (SeverityFilter.Items.Count > 0)
            SeverityFilter.SelectedIndex = 0;

        ApplyFilter();
    }

    private void BuildFilters()
    {
        string selectedCategory = (CategoryFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        string selectedSeverity = (SeverityFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        CategoryFilter.Items.Clear();
        CategoryFilter.Items.Add(new ComboBoxItem { Content = T("HealthCenter.AllCategories"), Tag = "ALL" });
        if (_report is not null)
        {
            foreach (string category in _report.Items.Select(item => item.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value))
                CategoryFilter.Items.Add(new ComboBoxItem { Content = category, Tag = category });
        }
        SelectTag(CategoryFilter, selectedCategory);
        if (SeverityFilter.Items.Count == 0)
        {
            SeverityFilter.Items.Add(new ComboBoxItem { Content = T("HealthCenter.AllSeverities"), Tag = "ALL" });
            SeverityFilter.Items.Add(new ComboBoxItem { Content = T("HealthCenter.Errors"), Tag = "Error" });
            SeverityFilter.Items.Add(new ComboBoxItem { Content = T("HealthCenter.Warnings"), Tag = "Warning" });
            SeverityFilter.Items.Add(new ComboBoxItem { Content = "OK", Tag = "OK" });
            SeverityFilter.Items.Add(new ComboBoxItem { Content = "Info", Tag = "Info" });
        }
        SelectTag(SeverityFilter, selectedSeverity);
    }

    private static void SelectTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) { combo.SelectedItem = item; return; }
        }
        combo.SelectedIndex = 0;
    }

    private void HealthItemGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HealthItemGrid.SelectedItem is not ProjectHealthCenterItem item) { ClearSelection(); return; }
        SelectedTitleText.Text = $"{item.Icon}  {item.Title}";
        SelectedPathText.Text = item.Path;
        SelectedDetailsText.Text = item.Details;
        SelectedActionText.Text = item.SuggestedAction;
        OpenSelectedButton.IsEnabled = !string.IsNullOrWhiteSpace(item.Path) || !string.IsNullOrWhiteSpace(_project.ProjectRoot);
        FixSelectedButton.IsEnabled = item.CanAutoFix;
        IgnoreSelectedButton.IsEnabled = !item.Severity.Equals("OK", StringComparison.OrdinalIgnoreCase);
    }


    private async void FixSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HealthItemGrid.SelectedItem is not ProjectHealthCenterItem item || !item.CanAutoFix) return;
        if (item.FixKind.Equals("CreateDirectory", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.Path))
        {
            MessageBoxResult result = MessageBox.Show(string.Format(T("HealthCenter.FixSelectedConfirm"), item.Path), Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            try
            {
                bool existedBefore = Directory.Exists(item.Path);
                Directory.CreateDirectory(item.Path);
                if (!existedBefore)
                    RecordFix(item.Title, [item.Path]);
                FooterText.Text = T("HealthCenter.FixSelectedComplete");
                await ScanInternalAsync();
            }
            catch (Exception ex)
            {
                App.WriteLog($"Health Center selected fix failed: {item.Path}", ex);
                MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return;
        }
        MessageBox.Show(T("HealthCenter.NoAutoFix"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenSelected_Click(object sender, RoutedEventArgs e) => Reveal_Click(sender, e);

    private void IgnoreSelected_Click(object sender, RoutedEventArgs e)
    {
        if (HealthItemGrid.SelectedItem is not ProjectHealthCenterItem item) return;
        _ignoredChecks.Add(ItemKey(item));
        FooterText.Text = T("HealthCenter.IgnoredForSession");
        ApplyFilter();
    }

    private static string ItemKey(ProjectHealthCenterItem item) => $"{item.Category}|{item.Title}|{item.Path}";

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        string? requested = (HealthItemGrid.SelectedItem as ProjectHealthCenterItem)?.Path;
        string? resolved = ResolveExistingPath(requested) ?? ResolveExistingPath(_project.ProjectRoot);
        if (string.IsNullOrWhiteSpace(resolved) || !Reveal(resolved))
        {
            FooterText.Text = T("HealthCenter.RevealUnavailable");
            MessageBox.Show(FooterText.Text, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        FooterText.Text = T("HealthCenter.RevealSuccess") + "  •  " + resolved;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        string text = HealthItemGrid.SelectedItem is ProjectHealthCenterItem item ? BuildItemText(item) : BuildReportText();
        try { Clipboard.SetDataObject(text, true); FooterText.Text = T("HealthCenter.CopySuccess"); }
        catch { FooterText.Text = T("HealthCenter.CopyFailed"); MessageBox.Show(FooterText.Text, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) return;
        SaveFileDialog dialog = new() { Filter = "HTML report|*.html", FileName = $"{SafeName(_report.ProjectName)}_Health_{DateTime.Now:yyyyMMdd_HHmmss}.html" };
        if (dialog.ShowDialog() != true) return;
        _service.ExportHtml(_report, dialog.FileName);
        MessageBox.Show(T("HealthCenter.ExportCreated") + $"\n\n{dialog.FileName}", Title);
    }

    private void ExportJson_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) return;
        SaveFileDialog dialog = new() { Filter = "JSON report|*.json", FileName = $"{SafeName(_report.ProjectName)}_Health_{DateTime.Now:yyyyMMdd_HHmmss}.json" };
        if (dialog.ShowDialog() != true) return;
        _service.ExportJson(_report, dialog.FileName);
        MessageBox.Show(T("HealthCenter.ExportCreated") + $"\n\n{dialog.FileName}", Title);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdatePresentation()
    {
        if (_report is null) return;
        ScoreText.Text = $"{_report.Score} %";
        StatusText.Text = LocalStatus(_report.Status);
        ErrorsText.Text = _report.ErrorCount.ToString("N0");
        WarningsText.Text = _report.WarningCount.ToString("N0");
        ReadyCategoriesText.Text = $"{_report.ReadyCategoryCount} / {_report.CategoryCount}";
        ActionsText.Text = _report.ActionCount.ToString("N0");
        AutoFixesText.Text = _report.AutoFixCount.ToString("N0");
        FixButton.IsEnabled = _report.AutoFixCount > 0;
        CategorySummaryList.ItemsSource = _report.Categories;
        HealthItemGrid.Items.Refresh();
    }

    private void ApplyColumnHeaders()
    {
        if (HealthItemGrid.Columns.Count < 7) return;
        HealthItemGrid.Columns[0].Header = T("HealthCenter.Column.Status");
        HealthItemGrid.Columns[1].Header = T("HealthCenter.Column.Severity");
        HealthItemGrid.Columns[2].Header = T("HealthCenter.Column.Category");
        HealthItemGrid.Columns[3].Header = T("HealthCenter.Column.Check");
        HealthItemGrid.Columns[4].Header = T("HealthCenter.Column.Details");
        HealthItemGrid.Columns[5].Header = T("HealthCenter.Column.Action");
        HealthItemGrid.Columns[6].Header = T("HealthCenter.Column.Fix");
    }

    private void BeginOperation(string text)
    {
        _busy = true;
        _cancellation = new CancellationTokenSource();
        ScanButton.IsEnabled = false;
        FixButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        ProgressText.Text = text;
    }

    private void EndOperation()
    {
        _busy = false;
        _cancellation?.Dispose();
        _cancellation = null;
        ScanButton.IsEnabled = true;
        FixButton.IsEnabled = _report?.AutoFixCount > 0;
        CancelButton.Visibility = Visibility.Collapsed;
        ProgressText.Text = string.Empty;
    }

    private void ClearSelection()
    {
        if (SelectedTitleText is null) return;
        SelectedTitleText.Text = "–";
        SelectedPathText.Text = string.Empty;
        SelectedDetailsText.Text = T("HealthCenter.NoSelection");
        SelectedActionText.Text = string.Empty;
        OpenSelectedButton.IsEnabled = false;
        FixSelectedButton.IsEnabled = false;
        IgnoreSelectedButton.IsEnabled = false;
    }

    private string LocalStatus(string status) => status switch
    {
        "HEALTHY" => T("HealthCenter.Status.Healthy"),
        "REVIEW" => T("HealthCenter.Status.Review"),
        "AT RISK" => T("HealthCenter.Status.AtRisk"),
        _ => T("HealthCenter.Status.Critical")
    };

    private string BuildItemText(ProjectHealthCenterItem item) => $"{item.Severity} · {item.Category} · {item.Title}\n\n{item.Details}\n\n{item.SuggestedAction}\n\n{item.Path}";

    private string BuildReportText()
    {
        if (_report is null) return string.Empty;
        StringBuilder text = new();
        text.AppendLine("PROJECT-X HEALTH CENTER");
        text.AppendLine(new string('=', 44));
        text.AppendLine($"Project: {_report.ProjectName}");
        text.AppendLine($"WoW: {_report.WowVersion}");
        text.AppendLine($"Health: {_report.Score}% ({LocalStatus(_report.Status)})");
        text.AppendLine($"Errors: {_report.ErrorCount}");
        text.AppendLine($"Warnings: {_report.WarningCount}");
        text.AppendLine($"Ready categories: {_report.ReadyCategoryCount}/{_report.CategoryCount}");
        text.AppendLine($"Actions: {_report.ActionCount}");
        text.AppendLine($"Auto fixes: {_report.AutoFixCount}");
        text.AppendLine($"Project root: {_report.ProjectRoot}");
        text.AppendLine();
        foreach (ProjectHealthCenterItem item in _report.Items) text.AppendLine($"- [{item.Severity}] {item.Category}: {item.Title} — {item.Details}");
        return text.ToString();
    }

    private static string? ResolveExistingPath(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested)) return null;
        if (File.Exists(requested) || Directory.Exists(requested)) return requested;
        string? current = requested;
        while (!string.IsNullOrWhiteSpace(current))
        {
            current = Path.GetDirectoryName(current);
            if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current)) return current;
        }
        return null;
    }

    private static bool Reveal(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else return false;
            return true;
        }
        catch (Exception ex) { App.WriteLog("Project Health Center reveal failed.", ex); return false; }
    }

    private static AppConfig SnapshotConfig(AppConfig source) => new()
    {
        Language = source.Language,
        AutoSaveEnabled = source.AutoSaveEnabled,
        AutoSaveIntervalSeconds = source.AutoSaveIntervalSeconds,
        WowOriginalExe = source.WowOriginalExe,
        WowDevExe = source.WowDevExe,
        NoggitRedExe = source.NoggitRedExe,
        Noggit3Exe = source.Noggit3Exe,
        MpqEditorExe = source.MpqEditorExe,
        TrinityBuildScript = source.TrinityBuildScript
    };

    private static ProjectProfile SnapshotProject(ProjectProfile source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        WowVersion = source.WowVersion,
        CoreType = source.CoreType,
        ClientStorageMode = source.ClientStorageMode,
        ProjectRoot = source.ProjectRoot,
        WorkspaceRoot = source.WorkspaceRoot,
        SourceRoot = source.SourceRoot,
        StagingRoot = source.StagingRoot,
        DatabaseRoot = source.DatabaseRoot,
        DocumentationRoot = source.DocumentationRoot,
        AssetRoot = source.AssetRoot,
        MapRoot = source.MapRoot,
        BackupRoot = source.BackupRoot,
        ReleaseRoot = source.ReleaseRoot,
        PatchRoot = source.PatchRoot,
        ClientRoot = source.ClientRoot,
        DevClientRoot = source.DevClientRoot,
        CoreRoot = source.CoreRoot,
        ListfilePath = source.ListfilePath,
        LastValidationAt = source.LastValidationAt,
        LastReleaseAt = source.LastReleaseAt,
        Tasks = source.Tasks.Select(task => new TaskData(task.Title, task.IsDone)).ToList()
    };

    private static string SafeName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(value.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "PDS" : safe;
    }

    private string T(string key) => Localization.T(_language, key);
}
