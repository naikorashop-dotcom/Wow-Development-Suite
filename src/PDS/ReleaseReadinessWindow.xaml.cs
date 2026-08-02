using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class ReleaseReadinessWindow : Window
{
    private readonly ReleaseReadinessReport _report;
    private readonly ReleaseReadinessService _service;
    private readonly string _language;

    public bool BuildRequested { get; private set; }

    public ReleaseReadinessWindow(
        ReleaseReadinessReport report,
        ReleaseReadinessService service,
        string? language,
        bool allowBuild)
    {
        InitializeComponent();
        _report = report;
        _service = service;
        _language = string.IsNullOrWhiteSpace(language) ? "de" : language;

        Localization.Apply(this, _language);
        ItemGrid.ItemsSource = report.Items;
        ReleasePathText.Text = $"{report.ProjectName}  •  WoW {report.WowVersion}  •  {report.ReleaseVersion}  •  {report.ReleaseRoot}";
        ScoreText.Text = $"{report.ReadinessScore} %";
        StatusText.Text = LocalStatus(report.ReadinessStatus);
        BlockersText.Text = report.BlockerCount.ToString("N0");
        ErrorsText.Text = report.ErrorCount.ToString("N0");
        WarningsText.Text = report.WarningCount.ToString("N0");
        FilesText.Text = report.PackageFileCount.ToString("N0");
        SizeText.Text = report.PackageSizeText;
        MapScoreText.Text = report.MapReadinessScore < 0 ? "–" : $"{report.MapReadinessScore} %";
        AssetErrorsText.Text = report.AssetDependencyErrors.ToString("N0");
        SummaryText.Text = string.Format(Localization.T(_language, "ReleaseReadiness.Summary"), report.OkCount, report.InfoCount, report.ErrorCount, report.WarningCount);
        FooterText.Text = report.CanBuild
            ? Localization.T(_language, "ReleaseReadiness.CanBuild")
            : Localization.T(_language, "ReleaseReadiness.Blocked");
        BuildReleaseButton.Visibility = allowBuild ? Visibility.Visible : Visibility.Collapsed;
        BuildReleaseButton.IsEnabled = report.CanBuild;

        if (report.Items.Count > 0)
            ItemGrid.SelectedIndex = 0;
    }

    private void ItemGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ItemGrid.SelectedItem is not ReleaseReadinessItem item)
        {
            ClearSelection();
            return;
        }
        SelectedTitleText.Text = $"{item.Icon}  {item.Title}";
        SelectedPathText.Text = item.Path;
        SelectedDetailsText.Text = item.Details;
        SelectedActionText.Text = item.SuggestedAction;
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        string? requested = (ItemGrid.SelectedItem as ReleaseReadinessItem)?.Path;
        string? path = ResolveRevealPath(requested);
        if (string.IsNullOrWhiteSpace(path) || !Reveal(path))
        {
            FooterText.Text = Localization.T(_language, "ReleaseReadiness.RevealUnavailable");
            MessageBox.Show(FooterText.Text, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        FooterText.Text = Localization.T(_language, "ReleaseReadiness.RevealSuccess") + "  •  " + path;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        string text = ItemGrid.SelectedItem is ReleaseReadinessItem item
            ? BuildItemText(item)
            : BuildReportText();
        try
        {
            Clipboard.SetDataObject(text, true);
            FooterText.Text = Localization.T(_language, "ReleaseReadiness.CopySuccess");
        }
        catch
        {
            FooterText.Text = Localization.T(_language, "ReleaseReadiness.CopyFailed");
            MessageBox.Show(FooterText.Text, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e)
    {
        SaveFileDialog dialog = new() { Filter = "HTML report|*.html", FileName = $"{SafeName(_report.ProjectName)}_{SafeName(_report.ReleaseVersion)}_Readiness_{DateTime.Now:yyyyMMdd_HHmmss}.html" };
        if (dialog.ShowDialog() != true) return;
        _service.ExportHtml(_report, dialog.FileName);
        MessageBox.Show(Localization.T(_language, "ReleaseReadiness.ExportCreated") + $"\n\n{dialog.FileName}", Title);
    }

    private void ExportJson_Click(object sender, RoutedEventArgs e)
    {
        SaveFileDialog dialog = new() { Filter = "JSON report|*.json", FileName = $"{SafeName(_report.ProjectName)}_{SafeName(_report.ReleaseVersion)}_Readiness_{DateTime.Now:yyyyMMdd_HHmmss}.json" };
        if (dialog.ShowDialog() != true) return;
        _service.ExportJson(_report, dialog.FileName);
        MessageBox.Show(Localization.T(_language, "ReleaseReadiness.ExportCreated") + $"\n\n{dialog.FileName}", Title);
    }

    private void BuildRelease_Click(object sender, RoutedEventArgs e)
    {
        if (!_report.CanBuild) return;
        BuildRequested = true;
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ClearSelection()
    {
        SelectedTitleText.Text = "–";
        SelectedPathText.Text = string.Empty;
        SelectedDetailsText.Text = Localization.T(_language, "ReleaseReadiness.NoSelection");
        SelectedActionText.Text = string.Empty;
    }

    private string LocalStatus(string status) => status switch
    {
        "READY" => Localization.T(_language, "ReleaseReadiness.Status.Ready"),
        "REVIEW REQUIRED" => Localization.T(_language, "ReleaseReadiness.Status.Review"),
        "BLOCKED" => Localization.T(_language, "ReleaseReadiness.Status.Blocked"),
        _ => Localization.T(_language, "ReleaseReadiness.Status.NotReady")
    };

    private string? ResolveRevealPath(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            if (File.Exists(requested) || Directory.Exists(requested)) return requested;
            string? parent = Path.GetDirectoryName(requested);
            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent)) return parent;
        }
        return Directory.Exists(_report.ReleaseRoot) ? _report.ReleaseRoot : null;
    }

    private static bool Reveal(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return true;
            }
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
                return true;
            }
        }
        catch (Exception ex) { App.WriteLog("Release readiness reveal failed.", ex); }
        return false;
    }

    private string BuildItemText(ReleaseReadinessItem item) =>
        $"{item.Severity} · {item.Category} · {item.Title}\n\n{item.Details}\n\n{item.SuggestedAction}\n\n{item.Path}";

    private string BuildReportText()
    {
        StringBuilder text = new();
        text.AppendLine("PROJECT-X RELEASE READINESS");
        text.AppendLine(new string('=', 44));
        text.AppendLine($"Project: {_report.ProjectName}");
        text.AppendLine($"WoW: {_report.WowVersion}");
        text.AppendLine($"Version: {_report.ReleaseVersion}");
        text.AppendLine($"Readiness: {_report.ReadinessScore}% ({LocalStatus(_report.ReadinessStatus)})");
        text.AppendLine($"Blockers: {_report.BlockerCount}");
        text.AppendLine($"Errors: {_report.ErrorCount}");
        text.AppendLine($"Warnings: {_report.WarningCount}");
        text.AppendLine($"Package: {_report.PackageFileCount} files / {_report.PackageSizeText}");
        text.AppendLine($"Release root: {_report.ReleaseRoot}");
        text.AppendLine();
        foreach (ReleaseReadinessItem item in _report.Items)
            text.AppendLine($"- [{item.Severity}] {item.Category}: {item.Title} — {item.Details}");
        return text.ToString();
    }

    private static string SafeName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "PDS" : safe;
    }
}
