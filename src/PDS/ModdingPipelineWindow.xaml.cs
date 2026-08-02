using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class ModdingPipelineWindow : Window
{
    private readonly ProjectProfile _project;
    private readonly AppConfig _config;
    private readonly string _language;
    private readonly ModdingPipelineService _service = new();
    private readonly ObservableCollection<ModdingPipelineStage> _stages = [];
    private CancellationTokenSource? _cancellation;
    private ModdingPipelineReport? _report;

    public ModdingPipelineWindow(ProjectProfile project, AppConfig config, string language)
    {
        InitializeComponent();
        _project = project;
        _config = config;
        _language = language;
        StageGrid.ItemsSource = _stages;
        Localization.Apply(this, language);
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ProjectText.Text = $"{_project.Name}  •  WoW {_project.WowVersion}  •  {_project.ProjectRoot}";
        await RunAnalysisAsync();
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await RunAnalysisAsync();

    private async Task RunAnalysisAsync()
    {
        if (_cancellation is not null) return;
        _cancellation = new CancellationTokenSource();
        SetBusy(true);
        FooterText.Text = T("Pipeline.Running");
        try
        {
            Progress<ModdingPipelineProgress> progress = new(item =>
                FooterText.Text = $"{item.Current}/{item.Total}  •  {item.Stage}  •  {item.Message}");
            ProjectProfile project = _project;
            AppConfig config = _config;
            string language = _language;
            ModdingPipelineReport report = await Task.Run(() =>
                _service.Analyze(project, config, language, progress, _cancellation.Token), _cancellation.Token);
            _report = report;
            _stages.Clear();
            foreach (ModdingPipelineStage stage in report.Stages) _stages.Add(stage);
            ScoreText.Text = $"{report.ReadinessScore} %";
            ReadyText.Text = report.ReadyCount.ToString();
            WarningsText.Text = report.WarningCount.ToString();
            BlockersText.Text = report.BlockedCount.ToString();
            AssetsText.Text = report.AssetCount.ToString("N0");
            MapScoreText.Text = $"{report.MapReadinessScore} %";
            FooterText.Text = string.Format(T("Pipeline.Completed"), report.ReadinessScore, report.BlockedCount);
            if (_stages.Count > 0) StageGrid.SelectedIndex = 0;
        }
        catch (OperationCanceledException) { FooterText.Text = T("Pipeline.Cancelled"); }
        catch (Exception ex)
        {
            App.WriteLog("Modding Pipeline Center analysis failed.", ex);
            FooterText.Text = ex.Message;
            MessageBox.Show(ex.Message, "PDS Pipeline", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async void SafePrepare_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            IReadOnlyList<string> created = _service.ApplySafePreparation(_project);
            MessageBox.Show(created.Count == 0 ? T("Pipeline.NothingPrepared") : string.Format(T("Pipeline.Prepared"), created.Count), "PDS Pipeline", MessageBoxButton.OK, MessageBoxImage.Information);
            await RunAnalysisAsync();
        }
        catch (Exception ex)
        {
            App.WriteLog("Pipeline safe preparation failed.", ex);
            MessageBox.Show(ex.Message, "PDS Pipeline", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cancellation?.Cancel();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void StageGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageGrid.SelectedItem is not ModdingPipelineStage stage)
        {
            SelectedTitleText.Text = "–"; SelectedPathText.Text = string.Empty; SelectedSummaryText.Text = T("Pipeline.NoSelection"); SelectedDetailsText.Text = string.Empty; SelectedActionText.Text = string.Empty; return;
        }
        SelectedTitleText.Text = $"{stage.StatusIcon}  {stage.Title}  •  {stage.Score}%";
        SelectedPathText.Text = stage.PrimaryPath;
        SelectedSummaryText.Text = stage.Summary;
        SelectedDetailsText.Text = stage.Details;
        SelectedActionText.Text = stage.SuggestedAction;
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        string path = StageGrid.SelectedItem is ModdingPipelineStage stage ? stage.PrimaryPath : _project.ProjectRoot;
        RevealPath(path);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        string text;
        if (StageGrid.SelectedItem is ModdingPipelineStage stage)
            text = $"{stage.Order}. {stage.Title}\nStatus: {stage.Status}\nScore: {stage.Score}%\n{stage.Summary}\n\n{stage.Details}\n\n{stage.SuggestedAction}\n{stage.PrimaryPath}";
        else if (_report is not null)
            text = BuildSummary(_report);
        else
            text = T("Pipeline.NoReport");
        Clipboard.SetText(text);
        FooterText.Text = T("Pipeline.Copied");
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) { MessageBox.Show(T("Pipeline.NoReport")); return; }
        SaveFileDialog dialog = new() { Filter="HTML report|*.html", FileName=$"{SafeName(_project.Name)}_Pipeline_{DateTime.Now:yyyyMMdd_HHmmss}.html" };
        if (dialog.ShowDialog() == true) { _service.ExportHtml(_report, dialog.FileName); FooterText.Text = dialog.FileName; }
    }

    private void ExportJson_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) { MessageBox.Show(T("Pipeline.NoReport")); return; }
        SaveFileDialog dialog = new() { Filter="JSON report|*.json", FileName=$"{SafeName(_project.Name)}_Pipeline_{DateTime.Now:yyyyMMdd_HHmmss}.json" };
        if (dialog.ShowDialog() == true) { _service.ExportJson(_report, dialog.FileName); FooterText.Text = dialog.FileName; }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5) { _ = RunAnalysisAsync(); e.Handled = true; }
        else if (e.Key == Key.Escape) { if (_cancellation is not null) _cancellation.Cancel(); else Close(); e.Handled = true; }
    }

    private void SetBusy(bool busy)
    {
        ScanButton.IsEnabled = !busy; PrepareButton.IsEnabled = !busy; CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RevealPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) { MessageBox.Show(T("Pipeline.NoPath")); return; }
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute=true });
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute=true });
            else { string? parent = Path.GetDirectoryName(path); if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{parent}\"") { UseShellExecute=true }); else MessageBox.Show(T("Pipeline.NoPath")); }
        }
        catch (Exception ex) { App.WriteLog("Pipeline path reveal failed.", ex); MessageBox.Show(ex.Message); }
    }

    private string T(string key) => Localization.T(_language, key);
    private static string SafeName(string value) { char[] invalid=Path.GetInvalidFileNameChars(); return new string(value.Select(c=>invalid.Contains(c)?'_':c).ToArray()); }
    private static string BuildSummary(ModdingPipelineReport report)
    {
        StringBuilder b=new(); b.AppendLine($"PDS Modding Pipeline – {report.ProjectName}"); b.AppendLine($"Readiness: {report.ReadinessScore}% | Ready: {report.ReadyCount} | Warnings: {report.WarningCount} | Blockers: {report.BlockedCount}");
        foreach (ModdingPipelineStage s in report.Stages) b.AppendLine($"{s.Order}. [{s.Status}] {s.Title}: {s.Summary}"); return b.ToString();
    }
}
