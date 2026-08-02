using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class ProjectChangeTrackerWindow : Window
{
    private readonly ProjectProfile _project;
    private readonly string _language;
    private readonly ChangeTrackerInitialAction _initialAction;
    private readonly ProjectChangeTrackerService _service = new();
    private readonly ObservableCollection<ProjectFileChange> _visibleChanges = [];
    private ProjectChangeReport? _report;
    private CancellationTokenSource? _operationCancellation;
    private bool _busy;

    public ProjectChangeTrackerWindow(
        ProjectProfile project,
        string language,
        ChangeTrackerInitialAction initialAction = ChangeTrackerInitialAction.None)
    {
        _project = project;
        _language = Localization.Normalize(language);
        _initialAction = initialAction;

        InitializeComponent();
        Localization.Apply(this, _language);

        ChangeGrid.ItemsSource = _visibleChanges;
        ProjectPathText.Text =
            $"{_project.Name}  •  WoW {_project.WowVersion}  •  {_project.ProjectRoot}";

        ApplyColumnHeaders();
        RefreshBaselineInformation();
        ClearSelection();
    }

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        switch (_initialAction)
        {
            case ChangeTrackerInitialAction.CreateBaseline:
                await CreateBaselineInternalAsync(confirmReplacement: true);
                break;

            case ChangeTrackerInitialAction.Compare:
                await CompareInternalAsync();
                break;
        }
    }

    private void Window_Closing(
        object? sender,
        System.ComponentModel.CancelEventArgs e)
    {
        if (!_busy)
            return;

        MessageBoxResult result = MessageBox.Show(
            T("ChangeTracker.CloseWhileBusy"),
            Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.No)
        {
            e.Cancel = true;
            return;
        }

        _operationCancellation?.Cancel();
    }

    private void Window_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_busy)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.F5 && !_busy)
        {
            _ = CompareInternalAsync();
            e.Handled = true;
        }
    }

    private async void CreateBaseline_Click(
        object sender,
        RoutedEventArgs e) =>
        await CreateBaselineInternalAsync(confirmReplacement: true);

    private async Task CreateBaselineInternalAsync(
        bool confirmReplacement)
    {
        if (_busy)
            return;

        ProjectChangeBaselineInfo existing =
            _service.GetBaselineInfo(_project.Id);

        if (confirmReplacement && existing.Exists)
        {
            MessageBoxResult result = MessageBox.Show(
                T("ChangeTracker.ReplaceConfirm"),
                Title,
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return;
        }

        BeginOperation(T("ChangeTracker.Creating"));

        try
        {
            IProgress<string> progress = new Progress<string>(message =>
                ProgressText.Text = message);

            ProjectProfile projectSnapshot = SnapshotProject();
            CancellationToken token = _operationCancellation!.Token;

            ProjectChangeSnapshot snapshot = await Task.Run(
                () => _service.CreateBaselineAsync(
                    projectSnapshot,
                    progress,
                    token),
                token);

            FooterText.Text = string.Format(
                T("ChangeTracker.BaselineCreated"),
                snapshot.Files.Count);

            RefreshBaselineInformation();
            await CompareInternalAsync(startNewOperation: false);
        }
        catch (OperationCanceledException)
        {
            FooterText.Text = T("ChangeTracker.Cancelled");
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Project Change Tracker: Baseline konnte nicht erstellt werden.",
                ex);

            FooterText.Text = ex.Message;
            MessageBox.Show(
                ex.Message,
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    private async void Compare_Click(
        object sender,
        RoutedEventArgs e) =>
        await CompareInternalAsync();

    private async Task CompareInternalAsync(
        bool startNewOperation = true)
    {
        if (_busy && startNewOperation)
            return;

        if (!_service.GetBaselineInfo(_project.Id).Exists)
        {
            MessageBoxResult result = MessageBox.Show(
                T("ChangeTracker.NoBaselinePrompt"),
                Title,
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (result == MessageBoxResult.Yes)
                await CreateBaselineInternalAsync(confirmReplacement: false);

            return;
        }

        if (startNewOperation)
            BeginOperation(T("ChangeTracker.Comparing"));
        else
            ProgressText.Text = T("ChangeTracker.Comparing");

        try
        {
            IProgress<string> progress = new Progress<string>(message =>
                ProgressText.Text = message);

            ProjectProfile projectSnapshot = SnapshotProject();
            CancellationToken token = _operationCancellation?.Token ??
                CancellationToken.None;

            ProjectChangeReport report = await Task.Run(
                () => _service.CompareAsync(
                    projectSnapshot,
                    progress,
                    token),
                token);

            _report = report;
            UpdateReportPresentation();
            ApplyFilter();

            ExportHtmlButton.IsEnabled = report.BaselineExists;
            ExportJsonButton.IsEnabled = report.BaselineExists;

            FooterText.Text = string.Format(
                T("ChangeTracker.CompareComplete"),
                report.ChangedCount,
                report.TotalFileCount);
        }
        catch (OperationCanceledException)
        {
            FooterText.Text = T("ChangeTracker.Cancelled");
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Project Change Tracker: Vergleich fehlgeschlagen.",
                ex);

            FooterText.Text = ex.Message;
            MessageBox.Show(
                ex.Message,
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (startNewOperation)
                EndOperation();
        }
    }

    private void Cancel_Click(
        object sender,
        RoutedEventArgs e) =>
        _operationCancellation?.Cancel();

    private void StatusFilter_Changed(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            ApplyFilter();
    }

    private void Search_Changed(
        object sender,
        TextChangedEventArgs e)
    {
        if (IsLoaded)
            ApplyFilter();
    }

    private void ApplyFilter()
    {
        _visibleChanges.Clear();

        if (_report is null)
            return;

        string filter = (StatusFilterBox.SelectedItem as ComboBoxItem)
            ?.Tag?.ToString() ?? "Changed";

        string query = SearchBox.Text.Trim();

        IEnumerable<ProjectFileChange> items = _report.Changes;

        items = filter switch
        {
            "All" => items,
            "Changed" => items.Where(change =>
                change.Status != "Unchanged"),
            _ => items.Where(change =>
                change.Status.Equals(
                    filter,
                    StringComparison.OrdinalIgnoreCase))
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(change =>
                change.RelativePath.Contains(
                    query,
                    StringComparison.OrdinalIgnoreCase) ||
                change.Extension.Contains(
                    query,
                    StringComparison.OrdinalIgnoreCase));
        }

        foreach (ProjectFileChange change in items)
            _visibleChanges.Add(change);

        if (_visibleChanges.Count > 0)
            ChangeGrid.SelectedIndex = 0;
        else
            ClearSelection();
    }

    private void ChangeGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (ChangeGrid.SelectedItem is not ProjectFileChange change)
        {
            ClearSelection();
            return;
        }

        SelectedTitleText.Text =
            $"{change.StatusIcon}  {LocalStatus(change.Status)} · {change.FileName}";
        SelectedPathText.Text = change.RelativePath;
        SelectedSizeText.Text = string.Format(
            T("ChangeTracker.Detail.Size"),
            change.OldSizeText,
            change.NewSizeText,
            change.DeltaText);
        SelectedDateText.Text = string.Format(
            T("ChangeTracker.Detail.Date"),
            FormatDate(change.OldModifiedUtc),
            FormatDate(change.NewModifiedUtc));
        SelectedOldHashText.Text =
            T("ChangeTracker.Detail.OldHash") + ":\n" +
            EmptyDash(change.OldHash);
        SelectedNewHashText.Text =
            T("ChangeTracker.Detail.NewHash") + ":\n" +
            EmptyDash(change.NewHash);
    }

    private void ChangeGrid_DoubleClick(
        object sender,
        MouseButtonEventArgs e) =>
        RevealSelectedChange();

    private void Reveal_Click(
        object sender,
        RoutedEventArgs e) =>
        RevealSelectedChange();

    private void RevealSelectedChange()
    {
        if (ChangeGrid.SelectedItem is not ProjectFileChange change)
        {
            RevealPath(_project.ProjectRoot);
            return;
        }

        string path = change.FullPath;

        if (!RevealPath(path))
        {
            string? parent = FindExistingParent(path);

            if (string.IsNullOrWhiteSpace(parent) ||
                !RevealPath(parent))
            {
                MessageBox.Show(
                    T("ChangeTracker.RevealUnavailable"),
                    Title,
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
    }

    private void CopyDetails_Click(
        object sender,
        RoutedEventArgs e)
    {
        string text = ChangeGrid.SelectedItem is ProjectFileChange change
            ? BuildChangeDetails(change)
            : BuildReportSummary();

        try
        {
            Clipboard.SetText(text);
            FooterText.Text = T("ChangeTracker.CopySuccess");
        }
        catch (Exception ex)
        {
            App.WriteLog("Change-Tracker-Details konnten nicht kopiert werden.", ex);
            MessageBox.Show(
                T("ChangeTracker.CopyFailed"),
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void ExportHtml_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_report is null)
            return;

        SaveFileDialog dialog = new()
        {
            Filter = "HTML report|*.html",
            FileName =
                $"{SafeName(_project.Name)}_Changes_{DateTime.Now:yyyyMMdd_HHmmss}.html"
        };

        if (dialog.ShowDialog() != true)
            return;

        _service.ExportHtml(_report, dialog.FileName);
        FooterText.Text = T("ChangeTracker.ExportCreated") +
            "  •  " + dialog.FileName;
    }

    private void ExportJson_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_report is null)
            return;

        SaveFileDialog dialog = new()
        {
            Filter = "JSON report|*.json",
            FileName =
                $"{SafeName(_project.Name)}_Changes_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dialog.ShowDialog() != true)
            return;

        _service.ExportJson(_report, dialog.FileName);
        FooterText.Text = T("ChangeTracker.ExportCreated") +
            "  •  " + dialog.FileName;
    }

    private void OpenBaselineFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        ProjectChangeBaselineInfo info =
            _service.GetBaselineInfo(_project.Id);

        string? folder = Path.GetDirectoryName(info.SnapshotPath);

        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
            RevealPath(folder);
        }
    }

    private void Close_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_busy)
            Close();
    }

    private void BeginOperation(string message)
    {
        _busy = true;
        _operationCancellation?.Dispose();
        _operationCancellation = new CancellationTokenSource();

        CreateBaselineButton.IsEnabled = false;
        CompareButton.IsEnabled = false;
        ExportHtmlButton.IsEnabled = false;
        ExportJsonButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        ProgressText.Text = message;
        Cursor = Cursors.Wait;
    }

    private void EndOperation()
    {
        _busy = false;
        CreateBaselineButton.IsEnabled = true;
        CompareButton.IsEnabled = true;
        ExportHtmlButton.IsEnabled = _report?.BaselineExists == true;
        ExportJsonButton.IsEnabled = _report?.BaselineExists == true;
        CancelButton.Visibility = Visibility.Collapsed;
        ProgressText.Text = string.Empty;
        Cursor = Cursors.Arrow;

        _operationCancellation?.Dispose();
        _operationCancellation = null;
    }

    private void UpdateReportPresentation()
    {
        if (_report is null)
            return;

        NewCountText.Text = _report.NewCount.ToString("N0");
        ModifiedCountText.Text = _report.ModifiedCount.ToString("N0");
        DeletedCountText.Text = _report.DeletedCount.ToString("N0");
        UnchangedCountText.Text = _report.UnchangedCount.ToString("N0");
        ChangedCountText.Text = _report.ChangedCount.ToString("N0");
        DeltaSizeText.Text = FormatSignedBytes(_report.TotalDeltaBytes);

        RefreshBaselineInformation();
    }

    private void RefreshBaselineInformation()
    {
        ProjectChangeBaselineInfo info =
            _service.GetBaselineInfo(_project.Id);

        if (!info.Exists)
        {
            BaselineInfoText.Text = T("ChangeTracker.NoBaseline");
            FooterText.Text = T("ChangeTracker.NoBaseline");
            return;
        }

        string created = info.CreatedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "–";
        BaselineInfoText.Text = string.Format(
            T("ChangeTracker.BaselineInfo"),
            created,
            info.FileCount,
            info.SnapshotPath);
    }

    private void ClearSelection()
    {
        SelectedTitleText.Text = "–";
        SelectedPathText.Text = string.Empty;
        SelectedSizeText.Text = T("ChangeTracker.NoSelection");
        SelectedDateText.Text = string.Empty;
        SelectedOldHashText.Text = string.Empty;
        SelectedNewHashText.Text = string.Empty;
    }

    private void ApplyColumnHeaders()
    {
        if (ChangeGrid.Columns.Count < 8)
            return;

        ChangeGrid.Columns[0].Header = T("ChangeTracker.Column.Icon");
        ChangeGrid.Columns[1].Header = T("ChangeTracker.Column.Status");
        ChangeGrid.Columns[2].Header = T("ChangeTracker.Column.File");
        ChangeGrid.Columns[3].Header = T("ChangeTracker.Column.Type");
        ChangeGrid.Columns[4].Header = T("ChangeTracker.Column.Old");
        ChangeGrid.Columns[5].Header = T("ChangeTracker.Column.New");
        ChangeGrid.Columns[6].Header = T("ChangeTracker.Column.Delta");
        ChangeGrid.Columns[7].Header = T("ChangeTracker.Column.Hash");
    }

    private string BuildChangeDetails(ProjectFileChange change)
    {
        StringBuilder text = new();
        text.AppendLine("PROJECT-X CHANGE TRACKER");
        text.AppendLine(new string('=', 64));
        text.AppendLine($"{T("ChangeTracker.Column.Status")}: {LocalStatus(change.Status)}");
        text.AppendLine($"{T("ChangeTracker.Column.File")}: {change.RelativePath}");
        text.AppendLine($"{T("ChangeTracker.Column.Type")}: {change.Extension}");
        text.AppendLine(string.Format(
            T("ChangeTracker.Detail.Size"),
            change.OldSizeText,
            change.NewSizeText,
            change.DeltaText));
        text.AppendLine(string.Format(
            T("ChangeTracker.Detail.Date"),
            FormatDate(change.OldModifiedUtc),
            FormatDate(change.NewModifiedUtc)));
        text.AppendLine($"{T("ChangeTracker.Detail.OldHash")}: {EmptyDash(change.OldHash)}");
        text.AppendLine($"{T("ChangeTracker.Detail.NewHash")}: {EmptyDash(change.NewHash)}");
        text.AppendLine($"Path: {change.FullPath}");
        return text.ToString();
    }

    private string BuildReportSummary()
    {
        if (_report is null)
            return T("ChangeTracker.NoReport");

        StringBuilder text = new();
        text.AppendLine("PROJECT-X CHANGE TRACKER REPORT");
        text.AppendLine(new string('=', 64));
        text.AppendLine($"Project: {_report.ProjectName}");
        text.AppendLine($"Root: {_report.ProjectRoot}");
        text.AppendLine($"Baseline: {_report.BaselineCreatedAt:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine($"Compared: {_report.ComparedAt:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine();
        text.AppendLine($"{T("ChangeTracker.New")}: {_report.NewCount}");
        text.AppendLine($"{T("ChangeTracker.Modified")}: {_report.ModifiedCount}");
        text.AppendLine($"{T("ChangeTracker.Deleted")}: {_report.DeletedCount}");
        text.AppendLine($"{T("ChangeTracker.Unchanged")}: {_report.UnchangedCount}");
        text.AppendLine($"{T("ChangeTracker.SizeDelta")}: {FormatSignedBytes(_report.TotalDeltaBytes)}");
        return text.ToString();
    }

    private ProjectProfile SnapshotProject() => new()
    {
        Id = _project.Id,
        Name = _project.Name,
        WowVersion = _project.WowVersion,
        ProjectRoot = _project.ProjectRoot,
        BackupRoot = _project.BackupRoot,
        ReleaseRoot = _project.ReleaseRoot
    };

    private static bool RevealPath(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{path}\"",
                    UseShellExecute = true
                });
                return true;
            }

            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{path}\"",
                    UseShellExecute = true
                });
                return true;
            }
        }
        catch (Exception ex)
        {
            App.WriteLog($"Change-Tracker-Pfad konnte nicht geöffnet werden: {path}", ex);
        }

        return false;
    }

    private static string? FindExistingParent(string path)
    {
        string? current = Path.GetDirectoryName(path);

        while (!string.IsNullOrWhiteSpace(current))
        {
            if (Directory.Exists(current))
                return current;

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    private string LocalStatus(string status) => status switch
    {
        "New" => T("ChangeTracker.New"),
        "Modified" => T("ChangeTracker.Modified"),
        "Deleted" => T("ChangeTracker.Deleted"),
        _ => T("ChangeTracker.Unchanged")
    };

    private static string FormatDate(DateTime? value) =>
        value?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "–";

    private static string EmptyDash(string value) =>
        string.IsNullOrWhiteSpace(value) ? "–" : value;

    private static string FormatSignedBytes(long bytes)
    {
        string sign = bytes switch
        {
            > 0 => "+",
            < 0 => "−",
            _ => string.Empty
        };

        double absolute = Math.Abs((double)bytes);
        string value = absolute switch
        {
            >= 1_073_741_824d => $"{absolute / 1_073_741_824d:0.00} GB",
            >= 1_048_576d => $"{absolute / 1_048_576d:0.00} MB",
            >= 1024d => $"{absolute / 1024d:0.0} KB",
            _ => $"{absolute:0} B"
        };

        return sign + value;
    }

    private static string SafeName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(value
            .Select(character => invalid.Contains(character) ? '_' : character)
            .ToArray());

        return string.IsNullOrWhiteSpace(safe)
            ? "PDS"
            : safe.Trim();
    }

    private string T(string key) =>
        Localization.T(_language, key);
}
