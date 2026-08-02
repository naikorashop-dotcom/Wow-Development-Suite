using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class ClientDeploymentWindow : Window
{
    private readonly ProjectProfile _project;
    private readonly string _language;
    private readonly ClientDeploymentService _service = new();
    private readonly ProjectProfileService _profileService = new();
    private readonly ObservableCollection<ClientDeploymentItem> _items = [];
    private ClientDeploymentPlan? _plan;
    private CancellationTokenSource? _operationCancellation;
    private bool _busy;

    public ClientDeploymentWindow(ProjectProfile project, string language)
    {
        _project = project;
        _language = Localization.Normalize(language);
        InitializeComponent();
        Localization.Apply(this, _language);
        DeploymentGrid.ItemsSource = _items;
        SourceRootBox.Text = _project.PatchRoot;
        ClientRootBox.Text = _project.DevClientRoot;
        ProjectText.Text = $"{_project.Name}  •  WoW {_project.WowVersion}  •  {_project.ClientStorageMode}";
        ClearSelection();
        RefreshBackupInfo();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(SourceRootBox.Text) && Directory.Exists(ClientRootBox.Text))
            await BuildPlanInternalAsync(showMessages: false);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_busy) return;
        if (MessageBox.Show(T("Deployment.CloseBusy"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.No)
        { e.Cancel = true; return; }
        _operationCancellation?.Cancel();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_busy) Close();
        else if (e.Key == Key.F5 && !_busy) _ = BuildPlanInternalAsync(true);
    }

    private async void Plan_Click(object sender, RoutedEventArgs e) => await BuildPlanInternalAsync(true);

    private async Task BuildPlanInternalAsync(bool showMessages)
    {
        if (_busy) return;
        SavePaths();
        BeginOperation(T("Deployment.Planning"));
        try
        {
            string source = SourceRootBox.Text.Trim();
            string client = ClientRootBox.Text.Trim();
            ProjectProfile snapshot = SnapshotProject();
            IProgress<string> progress = new Progress<string>(message => ProgressText.Text = message);
            CancellationToken token = _operationCancellation!.Token;
            ClientDeploymentPlan plan = await Task.Run(() => _service.BuildPlan(snapshot, source, client, progress, token), token);
            _plan = plan;
            _items.Clear();
            foreach (ClientDeploymentItem item in plan.Items) _items.Add(item);
            UpdateMetrics();
            DeployButton.IsEnabled = plan.DeployableCount > 0;
            FooterText.Text = string.Format(T("Deployment.PlanReady"), plan.DeployableCount);
            RefreshBackupInfo();
        }
        catch (OperationCanceledException) { FooterText.Text = T("Deployment.Cancelled"); }
        catch (Exception ex)
        {
            App.WriteLog("Client Deployment: Plan konnte nicht erstellt werden.", ex);
            FooterText.Text = ex.Message;
            if (showMessages) MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { EndOperation(); }
    }

    private async void Deploy_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _plan is null) return;
        List<ClientDeploymentItem> selected = _items.Where(item => item.IsSelected && item.IsDeployable).ToList();
        if (selected.Count == 0) { MessageBox.Show(T("Deployment.NoSelection"), Title); return; }
        if (MessageBox.Show(string.Format(T("Deployment.Confirm"), selected.Count), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        BeginOperation(T("Deployment.Deploying"));
        try
        {
            IProgress<string> progress = new Progress<string>(message => ProgressText.Text = message);
            CancellationToken token = _operationCancellation!.Token;
            string backupRoot = string.IsNullOrWhiteSpace(_project.BackupRoot) ? Path.Combine(_project.ProjectRoot, "07_Backups") : _project.BackupRoot;
            ClientDeploymentPlan planSnapshot = _plan;
            ClientDeploymentResult result = await Task.Run(() => _service.Deploy(planSnapshot, backupRoot, selected, progress, token), token);
            FooterText.Text = string.Format(T("Deployment.Completed"), result.DeployedCount);
            MessageBox.Show(FooterText.Text + $"\n\n{result.BackupRoot}", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            await BuildPlanInternalAsync(false);
        }
        catch (OperationCanceledException) { FooterText.Text = T("Deployment.Cancelled"); }
        catch (Exception ex) { App.WriteLog("Client Deployment fehlgeschlagen.", ex); FooterText.Text = ex.Message; MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { EndOperation(); }
    }

    private async void Rollback_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string backupRoot = string.IsNullOrWhiteSpace(_project.BackupRoot) ? Path.Combine(_project.ProjectRoot, "07_Backups") : _project.BackupRoot;
        if (_service.FindLatestManifest(backupRoot, _project.Name) is null) { MessageBox.Show(T("Deployment.NoRollback"), Title); return; }
        if (MessageBox.Show(T("Deployment.RollbackConfirm"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        BeginOperation(T("Deployment.RollingBack"));
        try
        {
            IProgress<string> progress = new Progress<string>(message => ProgressText.Text = message);
            CancellationToken token = _operationCancellation!.Token;
            ClientDeploymentResult result = await Task.Run(() => _service.RollbackLatest(backupRoot, _project.Name, progress, token), token);
            FooterText.Text = string.Format(T("Deployment.RollbackDone"), result.RestoredCount, result.DeletedCount);
            MessageBox.Show(FooterText.Text, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            await BuildPlanInternalAsync(false);
        }
        catch (OperationCanceledException) { FooterText.Text = T("Deployment.Cancelled"); }
        catch (Exception ex) { App.WriteLog("Client Deployment Rollback fehlgeschlagen.", ex); FooterText.Text = ex.Message; MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { EndOperation(); }
    }

    private void BrowseSource_Click(object sender, RoutedEventArgs e) => BrowseInto(SourceRootBox);
    private void BrowseClient_Click(object sender, RoutedEventArgs e) => BrowseInto(ClientRootBox);
    private void BrowseInto(TextBox box)
    {
        OpenFolderDialog dialog = new() { Title = T("Deployment.Browse"), InitialDirectory = Directory.Exists(box.Text) ? box.Text : _project.WorkspaceRoot };
        if (dialog.ShowDialog() == true) { box.Text = dialog.FolderName; SavePaths(); }
    }

    private void SavePaths()
    {
        _project.PatchRoot = SourceRootBox.Text.Trim();
        _project.DevClientRoot = ClientRootBox.Text.Trim();
        _profileService.Save(_project);
    }

    private void Path_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _plan = null; _items.Clear(); DeployButton.IsEnabled = false; UpdateMetrics();
    }

    private void DeploymentGrid_CurrentCellChanged(object sender, EventArgs e) { DeploymentGrid.CommitEdit(); UpdateMetrics(); }
    private void DeploymentGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DeploymentGrid.SelectedItem is not ClientDeploymentItem item) { ClearSelection(); return; }
        SelectedFileText.Text = $"{item.StatusIcon}  {item.RelativePath}";
        SelectedTargetText.Text = item.TargetPath;
        SelectedStatusText.Text = string.IsNullOrWhiteSpace(item.Reason) ? item.Status : $"{item.Status}\n{item.Reason}";
    }

    private void SelectChanges_Click(object sender, RoutedEventArgs e) { foreach (ClientDeploymentItem item in _items) item.IsSelected = item.IsDeployable; DeploymentGrid.Items.Refresh(); UpdateMetrics(); }
    private void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (ClientDeploymentItem item in _items) item.IsSelected = false; DeploymentGrid.Items.Refresh(); UpdateMetrics(); }
    private void RevealSource_Click(object sender, RoutedEventArgs e) { if (DeploymentGrid.SelectedItem is ClientDeploymentItem item) Reveal(item.SourcePath); else Reveal(SourceRootBox.Text); }
    private void RevealTarget_Click(object sender, RoutedEventArgs e) { if (DeploymentGrid.SelectedItem is ClientDeploymentItem item) Reveal(File.Exists(item.TargetPath) ? item.TargetPath : Path.GetDirectoryName(item.TargetPath)); else Reveal(ClientRootBox.Text); }

    private void Reveal(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else MessageBox.Show(T("Deployment.PathMissing"), Title);
        }
        catch (Exception ex) { App.WriteLog("Deployment-Pfad konnte nicht geöffnet werden.", ex); MessageBox.Show(ex.Message, Title); }
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e) => Export(false);
    private void ExportJson_Click(object sender, RoutedEventArgs e) => Export(true);
    private void Export(bool json)
    {
        if (_plan is null) { MessageBox.Show(T("Deployment.NoPlan"), Title); return; }
        SaveFileDialog dialog = new() { Filter = json ? "JSON report|*.json" : "HTML report|*.html", FileName = $"{SafeName(_project.Name)}_ClientDeployment_{DateTime.Now:yyyyMMdd_HHmmss}.{(json ? "json" : "html")}" };
        if (dialog.ShowDialog() != true) return;
        if (json) _service.ExportJson(_plan, dialog.FileName); else _service.ExportHtml(_plan, dialog.FileName);
        FooterText.Text = T("Deployment.ReportCreated") + " " + dialog.FileName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _operationCancellation?.Cancel();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void BeginOperation(string message)
    {
        _busy = true; _operationCancellation = new CancellationTokenSource();
        PlanButton.IsEnabled = false; DeployButton.IsEnabled = false; RollbackButton.IsEnabled = false; CancelButton.Visibility = Visibility.Visible; ProgressText.Text = message;
    }
    private void EndOperation()
    {
        _busy = false; _operationCancellation?.Dispose(); _operationCancellation = null;
        PlanButton.IsEnabled = true; DeployButton.IsEnabled = _plan?.DeployableCount > 0; RollbackButton.IsEnabled = true; CancelButton.Visibility = Visibility.Collapsed; ProgressText.Text = string.Empty; RefreshBackupInfo();
    }

    private void UpdateMetrics()
    {
        NewText.Text = (_plan?.NewCount ?? 0).ToString("N0"); UpdatedText.Text = (_plan?.UpdatedCount ?? 0).ToString("N0"); UnchangedText.Text = (_plan?.UnchangedCount ?? 0).ToString("N0"); SkippedText.Text = (_plan?.SkippedCount ?? 0).ToString("N0");
        List<ClientDeploymentItem> selected = _items.Where(item => item.IsSelected && item.IsDeployable).ToList(); SelectedText.Text = selected.Count.ToString("N0"); SizeText.Text = FormatSize(selected.Sum(item => item.SourceSize));
    }

    private void RefreshBackupInfo()
    {
        string backupRoot = string.IsNullOrWhiteSpace(_project.BackupRoot) ? Path.Combine(_project.ProjectRoot, "07_Backups") : _project.BackupRoot;
        string? manifest = _service.FindLatestManifest(backupRoot, _project.Name);
        BackupInfoText.Text = manifest is null ? T("Deployment.NoRollback") : T("Deployment.RollbackAvailable") + "\n" + Path.GetDirectoryName(manifest);
    }

    private void ClearSelection() { SelectedFileText.Text = "–"; SelectedTargetText.Text = string.Empty; SelectedStatusText.Text = T("Deployment.NoFileSelected"); }
    private ProjectProfile SnapshotProject() => new() { Id = _project.Id, Name = _project.Name, WowVersion = _project.WowVersion, ClientStorageMode = _project.ClientStorageMode, ProjectRoot = _project.ProjectRoot, BackupRoot = _project.BackupRoot, PatchRoot = SourceRootBox.Text.Trim(), DevClientRoot = ClientRootBox.Text.Trim() };
    private string T(string key) => Localization.T(_language, key);
    private static string SafeName(string value) { char[] invalid = Path.GetInvalidFileNameChars(); return new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray()); }
    private static string FormatSize(long value) => value < 1024 ? $"{value} B" : value < 1024 * 1024 ? $"{value / 1024d:0.0} KB" : value < 1024L * 1024L * 1024L ? $"{value / (1024d * 1024d):0.00} MB" : $"{value / (1024d * 1024d * 1024d):0.00} GB";
}
