using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class MapValidationWindow : Window
{
    private readonly MapValidationReport _report;
    private readonly MapValidationService _service;
    private readonly string _language;

    public MapValidationWindow(
        MapValidationReport report,
        MapValidationService service,
        string language)
    {
        _report = report;
        _service = service;
        _language = language;

        InitializeComponent();
        Localization.Apply(this, language);

        IssueGrid.ItemsSource = _report.Issues;
        MapPathText.Text =
            $"{_report.MapName}  •  Map ID {_report.ProjectMapId}  •  WoW {_report.WowVersion}  •  {_report.MapDirectory}";

        ScoreText.Text = $"{_report.ReadinessScore} %";
        StatusText.Text = LocalStatus(_report.ReadinessStatus);
        ErrorsText.Text = _report.ErrorCount.ToString("N0");
        WarningsText.Text = _report.WarningCount.ToString("N0");
        HolesText.Text = _report.InteriorHoleCount.ToString("N0");
        IsolatedText.Text = _report.IsolatedTileCount.ToString("N0");
        ComponentsText.Text = _report.MissingComponentCount.ToString("N0");
        EmptyFilesText.Text = _report.ZeroByteFileCount.ToString("N0");

        ReportSummaryText.Text = string.Format(
            Localization.T(_language, "MapValidation.Summary"),
            _report.CheckedFileCount,
            _report.ErrorCount,
            _report.WarningCount,
            _report.InfoCount);

        FooterText.Text =
            $"{_report.GeneratedAt:yyyy-MM-dd HH:mm:ss}  •  {_report.ProjectName}  •  {_report.MapName}";

        if (_report.Issues.Count > 0)
            IssueGrid.SelectedIndex = 0;
    }

    private void IssueGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (IssueGrid.SelectedItem is not MapValidationIssue issue)
        {
            ClearSelection();
            return;
        }

        SelectedTitleText.Text = $"{issue.Icon}  {issue.Title}";
        SelectedPathText.Text = issue.FilePath;
        SelectedDetailsText.Text = issue.Details;
        SelectedActionText.Text = issue.SuggestedAction;
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        string? requestedPath =
            (IssueGrid.SelectedItem as MapValidationIssue)?.FilePath;

        string? revealPath = ResolveRevealPath(requestedPath);

        if (string.IsNullOrWhiteSpace(revealPath) ||
            !Reveal(revealPath))
        {
            FooterText.Text = Localization.T(
                _language,
                "MapValidation.RevealUnavailable");

            MessageBox.Show(
                FooterText.Text,
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        FooterText.Text =
            Localization.T(
                _language,
                "MapValidation.RevealSuccess") +
            "  •  " + revealPath;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        string clipboardText = IssueGrid.SelectedItem is
            MapValidationIssue issue
            ? BuildIssueClipboardText(issue)
            : BuildReportClipboardText();

        if (!TrySetClipboardText(clipboardText))
        {
            FooterText.Text = Localization.T(
                _language,
                "MapValidation.CopyFailed");

            MessageBox.Show(
                FooterText.Text,
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        FooterText.Text = Localization.T(
            _language,
            "MapValidation.CopySuccess");
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e)
    {
        SaveFileDialog dialog = new()
        {
            Filter = "HTML report|*.html",
            FileName = $"{SafeName(_report.MapName)}_MapValidation_{DateTime.Now:yyyyMMdd_HHmmss}.html"
        };

        if (dialog.ShowDialog() != true)
            return;

        _service.ExportHtml(_report, dialog.FileName);
        MessageBox.Show(
            Localization.T(_language, "MapValidation.ExportCreated") +
            $"\n\n{dialog.FileName}",
            Title,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void ExportJson_Click(object sender, RoutedEventArgs e)
    {
        SaveFileDialog dialog = new()
        {
            Filter = "JSON report|*.json",
            FileName = $"{SafeName(_report.MapName)}_MapValidation_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dialog.ShowDialog() != true)
            return;

        _service.ExportJson(_report, dialog.FileName);
        MessageBox.Show(
            Localization.T(_language, "MapValidation.ExportCreated") +
            $"\n\n{dialog.FileName}",
            Title,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void Close_Click(object sender, RoutedEventArgs e) =>
        Close();

    private void ClearSelection()
    {
        SelectedTitleText.Text = "–";
        SelectedPathText.Text = string.Empty;
        SelectedDetailsText.Text =
            Localization.T(_language, "MapValidation.NoSelection");
        SelectedActionText.Text = string.Empty;
    }

    private string LocalStatus(string status) => status switch
    {
        "READY" => Localization.T(_language, "MapValidation.Status.Ready"),
        "REVIEW REQUIRED" => Localization.T(_language, "MapValidation.Status.Review"),
        "CRITICAL" => Localization.T(_language, "MapValidation.Status.Critical"),
        _ => Localization.T(_language, "MapValidation.Status.NotReady")
    };

    private string? ResolveRevealPath(string? requestedPath)
    {
        if (!string.IsNullOrWhiteSpace(requestedPath))
        {
            if (File.Exists(requestedPath) ||
                Directory.Exists(requestedPath))
            {
                return requestedPath;
            }

            string? requestedFolder =
                Path.GetDirectoryName(requestedPath);

            if (!string.IsNullOrWhiteSpace(requestedFolder) &&
                Directory.Exists(requestedFolder))
            {
                return requestedFolder;
            }
        }

        if (Directory.Exists(_report.MapDirectory))
        {
            try
            {
                string? wdt = Directory
                    .EnumerateFiles(
                        _report.MapDirectory,
                        "*.wdt",
                        SearchOption.TopDirectoryOnly)
                    .FirstOrDefault();

                return !string.IsNullOrWhiteSpace(wdt)
                    ? wdt
                    : _report.MapDirectory;
            }
            catch
            {
                return _report.MapDirectory;
            }
        }

        return null;
    }

    private static bool Reveal(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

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

            string? folder = Directory.Exists(path)
                ? path
                : Path.GetDirectoryName(path);

            if (!string.IsNullOrWhiteSpace(folder) &&
                Directory.Exists(folder))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folder}\"",
                    UseShellExecute = true
                });
                return true;
            }
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Map validation file reveal failed.",
                ex);
        }

        return false;
    }

    private string BuildIssueClipboardText(
        MapValidationIssue issue)
    {
        StringBuilder text = new();
        text.AppendLine(Localization.T(
            _language,
            "MapValidation.Clipboard.Issue"));
        text.AppendLine(new string('=', 42));
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Severity")}: {issue.Severity}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Title")}: {issue.Title}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Category")}: {issue.Category}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Tile")}: {issue.Coordinate}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Details")}: {issue.Details}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Action")}: {issue.SuggestedAction}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Path")}: {issue.FilePath}");
        return text.ToString();
    }

    private string BuildReportClipboardText()
    {
        StringBuilder text = new();
        text.AppendLine(Localization.T(
            _language,
            "MapValidation.Clipboard.Report"));
        text.AppendLine(new string('=', 42));
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Project")}: {_report.ProjectName}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Map")}: {_report.MapName}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.MapId")}: {_report.ProjectMapId}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.WowVersion")}: {_report.WowVersion}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Generated")}: {_report.GeneratedAt:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Readiness")}: {_report.ReadinessScore} %");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Status")}: {LocalStatus(_report.ReadinessStatus)}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.CheckedFiles")}: {_report.CheckedFileCount}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Errors")}: {_report.ErrorCount}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Warnings")}: {_report.WarningCount}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Information")}: {_report.InfoCount}");
        text.AppendLine($"{Localization.T(_language, "MapValidation.Clipboard.Directory")}: {_report.MapDirectory}");

        if (_report.Issues.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(Localization.T(
                _language,
                "MapValidation.Clipboard.Issues"));

            foreach (MapValidationIssue issue in _report.Issues)
            {
                text.AppendLine(
                    $"- [{issue.Severity}] {issue.Title} " +
                    $"({issue.Coordinate}): {issue.Details}");
            }
        }

        return text.ToString();
    }

    private static bool TrySetClipboardText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(
                    text,
                    true);
                return true;
            }
            catch
            {
                Thread.Sleep(60);
            }
        }

        return false;
    }

    private static string SafeName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string result = new(value.Select(character =>
            invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(result) ? "Map" : result;
    }
}
