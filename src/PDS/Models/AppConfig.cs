namespace PDS.Models;

public sealed class AppConfig
{
    private static string DocumentsRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static string LocalAppDataRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string ProgramFilesRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    private static string DefaultWorkspaceRoot =>
        Path.Combine(DocumentsRoot, "PDS Workspace");

    private static string DefaultProjectRoot =>
        Path.Combine(DefaultWorkspaceRoot, "Projects", "New Project");
    public string Language { get; set; } = "de";
    public string UiMode { get; set; } = "Standard";
    public string UiDensity { get; set; } = "Comfortable";
    public bool SidebarCollapsed { get; set; }
    public double FilePreviewWidth { get; set; } = 620;
    public double DependencyDetailWidth { get; set; } = 390;
    public double MapTileDetailWidth { get; set; } = 365;
    public string ActiveProjectId { get; set; } = string.Empty;
    public bool SetupCompleted { get; set; }
    public string SetupVersion { get; set; } = string.Empty;
    public bool AutoSaveEnabled { get; set; } = true;
    public int AutoSaveIntervalSeconds { get; set; } = 45;
    public DateTime? LastAutoSaveAt { get; set; }
    public DateTime? LastSuccessfulShutdownAt { get; set; }
    public List<string> CommandPaletteRecentIds { get; set; } = [];
    public List<string> FileFavoritePaths { get; set; } = [];
    public List<string> FileRecentPaths { get; set; } = [];
    public string WowVersion { get; set; } = "Any / Custom";
    public string WorkspaceRoot { get; set; } = DefaultWorkspaceRoot;
    public string ProjectRoot { get; set; } = DefaultProjectRoot;
    public string AssetRoot { get; set; } = Path.Combine(DefaultProjectRoot, "Assets");
    public string MapRoot { get; set; } = Path.Combine(DefaultProjectRoot, "Assets", "Maps");
    public string ExportRoot { get; set; } = Path.Combine(DefaultProjectRoot, "Exports");
    public string BackupRoot { get; set; } = Path.Combine(DefaultProjectRoot, "Backups");
    public string PatchRoot { get; set; } = Path.Combine(DefaultProjectRoot, "Patches");

    public string WowOriginalExe { get; set; } = string.Empty;
    public string WowDevExe { get; set; } = string.Empty;
    public string NoggitRedExe { get; set; } = string.Empty;
    public string Noggit3Exe { get; set; } = string.Empty;
    public string WarcraftXLExe { get; set; } = string.Empty;
    public string MpqEditorExe { get; set; } = string.Empty;
    public string BlenderExe { get; set; } = Path.Combine(ProgramFilesRoot, "Blender Foundation", "Blender", "blender.exe");
    public string VsCodeExe { get; set; } = Path.Combine(LocalAppDataRoot, "Programs", "Microsoft VS Code", "Code.exe");
    public string VisualStudioExe { get; set; } = Path.Combine(ProgramFilesRoot, "Microsoft Visual Studio", "2022", "Community", "Common7", "IDE", "devenv.exe");
    public string HeidiSqlExe { get; set; } = Path.Combine(ProgramFilesRoot, "HeidiSQL", "heidisql.exe");
    public string MySqlExe { get; set; } = string.Empty;
    public string CascExplorerExe { get; set; } = string.Empty;
    public string BlpConverterExe { get; set; } = string.Empty;
    public string TrinityBuildScript { get; set; } = string.Empty;

    public List<QuickLaunchItemConfig>? QuickLaunchItems { get; set; }

    public string ServerHost { get; set; } = "127.0.0.1";
    public int ServerPort { get; set; } = 8085;
    public string ServerName { get; set; } = "Local Development Server";
    public string ProjectName { get; set; } = "New Project";
    public string ProjectSubtitle { get; set; } = "Development Project";
    public int MapId { get; set; } = 1;
    public string PatchVersion { get; set; } = "v0.1.0";

    public string AiProvider { get; set; } = "Gemini";
    public string OpenAiModel { get; set; } = "gpt-5-mini";
    public string GeminiModel { get; set; } = "gemini-flash-latest";
    public string OllamaModel { get; set; } = "qwen2.5-coder:7b";

    public List<TaskData> Tasks { get; set; } =
    [
        new("Projektstruktur einrichten", false),
        new("Original- und Entwicklungsclient konfigurieren", false),
        new("Modding-Tools zu Quick Launch hinzufügen", false),
        new("Ersten Asset-Index erstellen", false),
        new("Ersten Patch bauen und testen", false)
    ];
}

public sealed class TaskData
{
    public TaskData() { }
    public TaskData(string title, bool done) { Title = title; IsDone = done; }
    public string Title { get; set; } = string.Empty;
    public bool IsDone { get; set; }
}


public sealed class QuickLaunchItemConfig
{
    public QuickLaunchItemConfig() { }

    public QuickLaunchItemConfig(
        string id,
        string name,
        string path,
        string category,
        string arguments = "",
        bool isEnabled = true)
    {
        Id = id;
        Name = name;
        Path = path;
        Category = category;
        Arguments = arguments;
        IsEnabled = isEnabled;
    }

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Program";
    public string Path { get; set; } = string.Empty;
    public string Category { get; set; } = "Tools";
    public string Arguments { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
}
