using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;
using PDS.Models;
using PDS.Services;

namespace PDS;

public partial class SetupWizardWindow : Window
{
    private readonly ProjectProfile _project;
    private string _language;
    private readonly SetupPathDetectionService _pathDetectionService = new();
    private int _step;
    private bool _updatingPathFields;

    public SetupWizardWindow(
        ProjectProfile project,
        string language,
        bool autoSaveEnabled)
    {
        InitializeComponent();

        _project = project;
        _language = Localization.Normalize(language);
        SelectTag(LanguageBox, _language, "de");

        ProjectNameBox.Text = project.Name;
        SelectTag(WowVersionBox, project.WowVersion, "Any / Custom");
        SelectTag(CoreTypeBox, project.CoreType, "Universal / Custom");
        SelectTag(
            StorageModeBox,
            project.ClientStorageMode,
            "Auto");

        WorkspaceBox.Text = project.WorkspaceRoot;
        ProjectRootBox.Text = project.ProjectRoot;
        ClientRootBox.Text = project.ClientRoot;
        DevClientRootBox.Text = project.DevClientRoot;
        ListfileBox.Text = project.ListfilePath;
        AutoSaveCheck.IsChecked = autoSaveEnabled;

        Localization.Apply(this, _language);
        UpdateStep();
    }

    public bool CreateStructureRequested =>
        CreateStructureCheck.IsChecked == true;

    public bool AutoSaveEnabled =>
        AutoSaveCheck.IsChecked == true;

    public string SelectedLanguage =>
        Localization.Normalize(SelectedTag(LanguageBox, _language));

    private void LanguageBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!IsInitialized || LanguageBox.SelectedItem is null)
            return;

        _language = Localization.Normalize(
            SelectedTag(LanguageBox, _language));

        Localization.Apply(this, _language);
        UpdateStep();
    }

    private void Next_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!ValidateStep())
            return;

        _step = Math.Min(3, _step + 1);
        UpdateStep();
    }

    private void Back_Click(
        object sender,
        RoutedEventArgs e)
    {
        _step = Math.Max(0, _step - 1);
        UpdateStep();
    }

    private void Cancel_Click(
        object sender,
        RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Finish_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!ValidateStep())
            return;

        _project.Name = ProjectNameBox.Text.Trim();
        _project.WowVersion =
            SelectedTag(WowVersionBox, "Any / Custom");

        _project.CoreType =
            SelectedTag(CoreTypeBox, "Universal / Custom");
        _project.ClientStorageMode =
            SelectedTag(StorageModeBox, "Auto");

        _project.WorkspaceRoot = WorkspaceBox.Text.Trim();
        _project.ProjectRoot = ProjectRootBox.Text.Trim();
        _project.ClientRoot = ClientRootBox.Text.Trim();
        _project.DevClientRoot = DevClientRootBox.Text.Trim();
        _project.ListfilePath = ListfileBox.Text.Trim();

        ApplyDerivedPaths(_project);

        DialogResult = true;
    }

    private bool ValidateStep()
    {
        if (_step == 1 &&
            string.IsNullOrWhiteSpace(ProjectNameBox.Text))
        {
            MessageBox.Show(
                Localization.T(
                    _language,
                    "Wizard.Validation.Name"),
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            ProjectNameBox.Focus();
            return false;
        }

        if (_step >= 2 &&
            string.IsNullOrWhiteSpace(ProjectRootBox.Text))
        {
            MessageBox.Show(
                Localization.T(
                    _language,
                    "Wizard.Validation.Path"),
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            ProjectRootBox.Focus();
            return false;
        }

        if (_step == 2)
        {
            ValidateAllPaths(showNotice: true);

            if (!IsCreatableDirectoryPath(ProjectRootBox.Text))
            {
                MessageBox.Show(
                    T("Wizard.Paths.ProjectInvalid"),
                    Title,
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                ProjectRootBox.Focus();
                return false;
            }
        }

        return true;
    }

    private void UpdateStep()
    {
        WelcomeStep.Visibility =
            _step == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        ProjectStep.Visibility =
            _step == 1
                ? Visibility.Visible
                : Visibility.Collapsed;

        PathsStep.Visibility =
            _step == 2
                ? Visibility.Visible
                : Visibility.Collapsed;

        FinishStep.Visibility =
            _step == 3
                ? Visibility.Visible
                : Visibility.Collapsed;

        BackButton.IsEnabled = _step > 0;
        NextButton.Visibility =
            _step < 3
                ? Visibility.Visible
                : Visibility.Collapsed;

        FinishButton.Visibility =
            _step == 3
                ? Visibility.Visible
                : Visibility.Collapsed;

        StepCounterText.Text = string.Format(
            Localization.T(
                _language,
                "Wizard.StepCounter"),
            _step + 1);

        Border[] indicators =
        [
            StepWelcomeIndicator,
            StepProjectIndicator,
            StepPathsIndicator,
            StepFinishIndicator
        ];

        for (int index = 0;
             index < indicators.Length;
             index++)
        {
            indicators[index].Background =
                new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString(
                        index == _step
                            ? "#0E2A42"
                            : "#070B12"));

            indicators[index].BorderBrush =
                new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString(
                        index == _step
                            ? "#67E8F9"
                            : "#21415F"));
        }

        if (_step == 2)
            ValidateAllPaths(showNotice: false);

        if (_step == 3)
            UpdateSummary();
    }

    private void UpdateSummary()
    {
        SummaryText.Text =
            $"{Localization.T(_language, "Wizard.Project.Name")}: " +
            $"{ProjectNameBox.Text.Trim()}\n" +
            $"{Localization.T(_language, "Wizard.Project.WowVersion")}: " +
            $"{SelectedTag(WowVersionBox, "Any / Custom")}\n" +
            $"{Localization.T(_language, "Wizard.Project.Core")}: " +
            $"{SelectedTag(CoreTypeBox, "Universal / Custom")}\n" +
            $"{Localization.T(_language, "Wizard.Project.Storage")}: " +
            $"{SelectedTag(StorageModeBox, "Auto")}\n\n" +
            $"{Localization.T(_language, "Wizard.Paths.Project")}: " +
            $"{ProjectRootBox.Text.Trim()}\n" +
            $"{Localization.T(_language, "Wizard.Paths.Client")}: " +
            $"{ClientRootBox.Text.Trim()}\n" +
            $"{Localization.T(_language, "Wizard.Paths.DevClient")}: " +
            $"{DevClientRootBox.Text.Trim()}";
    }

    private void BrowseFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string targetName ||
            FindName(targetName) is not TextBox textBox)
        {
            return;
        }

        OpenFolderDialog dialog = new()
        {
            Title = targetName,
            InitialDirectory =
                Directory.Exists(textBox.Text)
                    ? textBox.Text
                    : Directory.Exists(WorkspaceBox.Text)
                        ? WorkspaceBox.Text
                        : Environment.GetFolderPath(
                            Environment.SpecialFolder.MyDocuments)
        };

        if (dialog.ShowDialog() == true)
        {
            textBox.Text = dialog.FolderName;
            ValidateAllPaths(showNotice: false);
        }
    }

    private void BrowseListfile_Click(
        object sender,
        RoutedEventArgs e)
    {
        OpenFileDialog dialog = new()
        {
            Title = "WoW Listfile",
            Filter =
                "Listfiles (*.txt;*.csv;*.list)|*.txt;*.csv;*.list|" +
                "All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (File.Exists(ListfileBox.Text))
        {
            dialog.InitialDirectory =
                Path.GetDirectoryName(ListfileBox.Text);
            dialog.FileName =
                Path.GetFileName(ListfileBox.Text);
        }

        if (dialog.ShowDialog() == true)
        {
            ListfileBox.Text = dialog.FileName;
            ValidateAllPaths(showNotice: false);
        }
    }

    private async void AutoDetectPaths_Click(
        object sender,
        RoutedEventArgs e)
    {
        AutoDetectPathsButton.IsEnabled = false;
        Cursor previousCursor = Cursor;
        Cursor = Cursors.Wait;

        try
        {
            // WPF controls belong to the UI thread. Read their values before
            // entering Task.Run() and pass only plain strings to the worker.
            string workspaceHint = WorkspaceBox.Text.Trim();
            string projectRootHint = ProjectRootBox.Text.Trim();
            string projectNameHint = ProjectNameBox.Text.Trim();

            SetupPathDetectionResult result = await Task.Run(() =>
                _pathDetectionService.Detect(
                    workspaceHint,
                    projectRootHint,
                    projectNameHint));

            _updatingPathFields = true;

            try
            {
                ApplyDetectedValue(
                    WorkspaceBox,
                    result.WorkspaceRoot,
                    replaceInvalidDirectory: true);

                ApplyDetectedValue(
                    ProjectRootBox,
                    result.ProjectRoot,
                    replaceInvalidDirectory: false);

                ApplyDetectedValue(
                    ClientRootBox,
                    result.OriginalClientRoot,
                    replaceInvalidDirectory: true);

                ApplyDetectedValue(
                    DevClientRootBox,
                    result.DevelopmentClientRoot,
                    replaceInvalidDirectory: true);

                if ((!File.Exists(ListfileBox.Text) ||
                     string.IsNullOrWhiteSpace(ListfileBox.Text)) &&
                    !string.IsNullOrWhiteSpace(result.ListfilePath))
                {
                    ListfileBox.Text = result.ListfilePath;
                }
            }
            finally
            {
                _updatingPathFields = false;
            }

            bool foundAnything =
                !string.IsNullOrWhiteSpace(result.OriginalClientRoot) ||
                !string.IsNullOrWhiteSpace(result.DevelopmentClientRoot) ||
                !string.IsNullOrWhiteSpace(result.ListfilePath);

            PathDetectionNoticeText.Text = foundAnything
                ? string.Format(
                    T("Wizard.Paths.Detected"),
                    result.ClientCandidateCount,
                    result.CheckedLocationCount)
                : string.Format(
                    T("Wizard.Paths.NothingDetected"),
                    result.CheckedLocationCount);

            SetNoticeState(foundAnything ? "OK" : "Warning");
            ValidateAllPaths(showNotice: false);
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Die automatische Pfaderkennung im Setup Wizard ist fehlgeschlagen.",
                ex);

            PathDetectionNoticeText.Text =
                T("Wizard.Paths.DetectionFailed") + "\n" + ex.Message;
            SetNoticeState("Error");
        }
        finally
        {
            Cursor = previousCursor;
            AutoDetectPathsButton.IsEnabled = true;
        }
    }

    private void ValidatePaths_Click(
        object sender,
        RoutedEventArgs e) =>
        ValidateAllPaths(showNotice: true);

    private void PathBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (_updatingPathFields || !IsLoaded)
            return;

        ValidateAllPaths(showNotice: false);
    }

    private void ValidateAllPaths(bool showNotice)
    {
        PathState workspaceState = ValidateDirectoryTarget(
            WorkspaceBox.Text,
            WorkspaceStatusBadge,
            WorkspaceStatusText,
            WorkspaceBox);

        PathState projectState = ValidateDirectoryTarget(
            ProjectRootBox.Text,
            ProjectRootStatusBadge,
            ProjectRootStatusText,
            ProjectRootBox);

        PathState originalClientState = ValidateClientPath(
            ClientRootBox.Text,
            ClientStatusBadge,
            ClientStatusText,
            ClientRootBox,
            optional: true);

        PathState devClientState = ValidateClientPath(
            DevClientRootBox.Text,
            DevClientStatusBadge,
            DevClientStatusText,
            DevClientRootBox,
            optional: true);

        PathState listfileState = ValidateListfilePath(
            ListfileBox.Text,
            ListfileStatusBadge,
            ListfileStatusText,
            ListfileBox);

        PathState[] states =
        [
            workspaceState,
            projectState,
            originalClientState,
            devClientState,
            listfileState
        ];

        int errors = states.Count(state => state == PathState.Error);
        int warnings = states.Count(state => state == PathState.Warning);
        int valid = states.Count(state => state == PathState.Valid);

        if (showNotice)
        {
            PathDetectionNoticeText.Text = errors == 0
                ? string.Format(
                    T("Wizard.Paths.ValidationSuccess"),
                    valid,
                    warnings)
                : string.Format(
                    T("Wizard.Paths.ValidationProblems"),
                    errors,
                    warnings);

            SetNoticeState(errors > 0 ? "Error" : warnings > 0 ? "Warning" : "OK");
        }
    }

    private PathState ValidateDirectoryTarget(
        string path,
        Border badge,
        TextBlock statusText,
        TextBox field)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Error,
                T("Wizard.Paths.StatusMissing"));
            return PathState.Error;
        }

        if (Directory.Exists(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Valid,
                T("Wizard.Paths.StatusValid"));
            return PathState.Valid;
        }

        if (IsCreatableDirectoryPath(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Warning,
                T("Wizard.Paths.StatusWillCreate"));
            return PathState.Warning;
        }

        SetPathState(
            badge,
            statusText,
            field,
            PathState.Error,
            T("Wizard.Paths.StatusInvalid"));
        return PathState.Error;
    }

    private PathState ValidateClientPath(
        string path,
        Border badge,
        TextBlock statusText,
        TextBox field,
        bool optional)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                optional ? PathState.Warning : PathState.Error,
                T("Wizard.Paths.StatusMissing"));
            return optional ? PathState.Warning : PathState.Error;
        }

        if (SetupPathDetectionService.IsWowClientDirectory(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Valid,
                T("Wizard.Paths.StatusClientValid"));
            return PathState.Valid;
        }

        SetPathState(
            badge,
            statusText,
            field,
            PathState.Error,
            T("Wizard.Paths.StatusNoWow"));
        return PathState.Error;
    }

    private PathState ValidateListfilePath(
        string path,
        Border badge,
        TextBlock statusText,
        TextBox field)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Warning,
                T("Wizard.Paths.StatusOptional"));
            return PathState.Warning;
        }

        if (File.Exists(path) &&
            new[] { ".txt", ".csv", ".list" }
                .Contains(
                    Path.GetExtension(path),
                    StringComparer.OrdinalIgnoreCase))
        {
            SetPathState(
                badge,
                statusText,
                field,
                PathState.Valid,
                T("Wizard.Paths.StatusValid"));
            return PathState.Valid;
        }

        SetPathState(
            badge,
            statusText,
            field,
            PathState.Error,
            T("Wizard.Paths.StatusInvalidListfile"));
        return PathState.Error;
    }

    private static bool IsCreatableDirectoryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            string fullPath = Path.GetFullPath(path.Trim());

            if (!Path.IsPathFullyQualified(fullPath))
                return false;

            DirectoryInfo? current = new(fullPath);

            while (current is not null && !current.Exists)
                current = current.Parent;

            if (current is null)
                return false;

            string? root = Path.GetPathRoot(fullPath);

            if (string.IsNullOrWhiteSpace(root))
                return false;

            DriveInfo drive = new(root);
            return drive.IsReady;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyDetectedValue(
        TextBox field,
        string detectedValue,
        bool replaceInvalidDirectory)
    {
        if (string.IsNullOrWhiteSpace(detectedValue))
            return;

        bool shouldReplace = string.IsNullOrWhiteSpace(field.Text) ||
            (replaceInvalidDirectory && !Directory.Exists(field.Text));

        if (shouldReplace)
            field.Text = detectedValue;
    }

    private void SetPathState(
        Border badge,
        TextBlock statusText,
        TextBox field,
        PathState state,
        string text)
    {
        string borderColor;
        string backgroundColor;
        string foregroundColor;

        switch (state)
        {
            case PathState.Valid:
                borderColor = "#67E8F9";
                backgroundColor = "#0D1728";
                foregroundColor = "#C2F6FC";
                break;

            case PathState.Warning:
                borderColor = "#B69029";
                backgroundColor = "#221C08";
                foregroundColor = "#F0D05C";
                break;

            case PathState.Error:
                borderColor = "#A83D32";
                backgroundColor = "#25100D";
                foregroundColor = "#FF7A68";
                break;

            default:
                borderColor = "#65758B";
                backgroundColor = "#101E31";
                foregroundColor = "#A9C7E8";
                break;
        }

        badge.BorderBrush = BrushFrom(borderColor);
        badge.Background = BrushFrom(backgroundColor);
        statusText.Foreground = BrushFrom(foregroundColor);
        statusText.Text = text;
        field.BorderBrush = BrushFrom(borderColor);
    }

    private void SetNoticeState(string state)
    {
        switch (state)
        {
            case "OK":
                PathDetectionNotice.BorderBrush = BrushFrom("#38BDF8");
                PathDetectionNotice.Background = BrushFrom("#0B1220");
                PathDetectionNoticeText.Foreground = BrushFrom("#CFE8F8");
                break;

            case "Error":
                PathDetectionNotice.BorderBrush = BrushFrom("#A83D32");
                PathDetectionNotice.Background = BrushFrom("#24100D");
                PathDetectionNoticeText.Foreground = BrushFrom("#FF9B8E");
                break;

            default:
                PathDetectionNotice.BorderBrush = BrushFrom("#9A7A25");
                PathDetectionNotice.Background = BrushFrom("#211B08");
                PathDetectionNoticeText.Foreground = BrushFrom("#E6C75B");
                break;
        }
    }

    private static SolidColorBrush BrushFrom(string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    private string T(string key) =>
        Localization.T(_language, key);

    private enum PathState
    {
        NotChecked,
        Valid,
        Warning,
        Error
    }

    private static string SelectedTag(
        ComboBox comboBox,
        string fallback)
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

    private static void SelectTag(
        ComboBox comboBox,
        string? value,
        string fallback)
    {
        string wanted = string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();

        foreach (ComboBoxItem item in comboBox.Items)
        {
            string? tag = item.Tag?.ToString()?.Trim();
            string? content = item.Content?.ToString()?.Trim();

            if (string.Equals(tag, wanted, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(content, wanted, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(content) &&
                 content.StartsWith(wanted + "  ", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(content) &&
                 content.StartsWith(wanted + " ", StringComparison.OrdinalIgnoreCase)))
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

    private static void ApplyDerivedPaths(
        ProjectProfile project)
    {
        string root = project.ProjectRoot;

        project.AssetRoot = ValueOrDefault(
            project.AssetRoot,
            Path.Combine(root, "01_Source"));

        project.ExportRoot = ValueOrDefault(
            project.ExportRoot,
            Path.Combine(root, "Exports"));

        project.BackupRoot = ValueOrDefault(
            project.BackupRoot,
            Path.Combine(root, "07_Backups"));

        project.PatchRoot = ValueOrDefault(
            project.PatchRoot,
            Path.Combine(root, "03_Build", "Patches"));

        project.SourceRoot = ValueOrDefault(
            project.SourceRoot,
            Path.Combine(root, "01_Source"));

        project.StagingRoot = ValueOrDefault(
            project.StagingRoot,
            Path.Combine(root, "02_Staging"));

        project.DatabaseRoot = ValueOrDefault(
            project.DatabaseRoot,
            Path.Combine(root, "04_Database"));

        project.DocumentationRoot = ValueOrDefault(
            project.DocumentationRoot,
            Path.Combine(root, "08_Documentation"));

        project.ReleaseRoot = ValueOrDefault(
            project.ReleaseRoot,
            Path.Combine(root, "06_Releases"));
    }

    private static string ValueOrDefault(
        string? value,
        string fallback) =>
        string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();
}
