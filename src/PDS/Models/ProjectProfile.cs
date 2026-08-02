using System.Text.Json.Serialization;

namespace PDS.Models;

public sealed class ProjectProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New Project";
    public string WowVersion { get; set; } = "Any / Custom";
    public string Subtitle { get; set; } = "Development Project";
    public int MapId { get; set; } = 1;
    public string PatchVersion { get; set; } = "v0.1.0";

    public string WorkspaceRoot { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public string AssetRoot { get; set; } = string.Empty;
    public string MapRoot { get; set; } = string.Empty;
    public string ExportRoot { get; set; } = string.Empty;
    public string BackupRoot { get; set; } = string.Empty;
    public string PatchRoot { get; set; } = string.Empty;

    public string ServerHost { get; set; } = "127.0.0.1";
    public int ServerPort { get; set; } = 8085;
    public string ServerName { get; set; } = "Local Development Server";

    public string CoreType { get; set; } = "Universal / Custom";
    public string ClientStorageMode { get; set; } = "Auto";
    public string ClientRoot { get; set; } = string.Empty;
    public string DevClientRoot { get; set; } = string.Empty;
    public string CoreRoot { get; set; } = string.Empty;
    public string ExtractorRoot { get; set; } = string.Empty;
    public string ListfilePath { get; set; } = string.Empty;
    public string SourceRoot { get; set; } = string.Empty;
    public string StagingRoot { get; set; } = string.Empty;
    public string DatabaseRoot { get; set; } = string.Empty;
    public string DocumentationRoot { get; set; } = string.Empty;
    public string ReleaseRoot { get; set; } = string.Empty;
    public DateTime? LastValidationAt { get; set; }
    public DateTime? LastReleaseAt { get; set; }

    public List<TaskData> Tasks { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime LastOpenedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string CompatibilitySummary => $"WoW {WowVersion}  •  {CoreType}";

    [JsonIgnore]
    public string DisplayName => $"{Name}  •  {CompatibilitySummary}";

    public override string ToString() => DisplayName;

    public ProjectProfile Clone(string newName)
    {
        return new ProjectProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = newName,
            WowVersion = WowVersion,
            Subtitle = Subtitle,
            MapId = MapId,
            PatchVersion = PatchVersion,
            WorkspaceRoot = WorkspaceRoot,
            ProjectRoot = ProjectRoot,
            AssetRoot = AssetRoot,
            MapRoot = MapRoot,
            ExportRoot = ExportRoot,
            BackupRoot = BackupRoot,
            PatchRoot = PatchRoot,
            ServerHost = ServerHost,
            ServerPort = ServerPort,
            ServerName = ServerName,
            CoreType = CoreType,
            ClientStorageMode = ClientStorageMode,
            ClientRoot = ClientRoot,
            DevClientRoot = DevClientRoot,
            CoreRoot = CoreRoot,
            ExtractorRoot = ExtractorRoot,
            ListfilePath = ListfilePath,
            SourceRoot = SourceRoot,
            StagingRoot = StagingRoot,
            DatabaseRoot = DatabaseRoot,
            DocumentationRoot = DocumentationRoot,
            ReleaseRoot = ReleaseRoot,
            LastValidationAt = LastValidationAt,
            LastReleaseAt = LastReleaseAt,
            Tasks = Tasks.Select(task => new TaskData(task.Title, task.IsDone)).ToList(),
            CreatedAt = DateTime.Now,
            LastOpenedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
    }
}
