using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ProjectProfileService
{
    private readonly string _root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PDS",
        "Projects");

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public IReadOnlyList<ProjectProfile> LoadAll(AppConfig legacyConfig)
    {
        Directory.CreateDirectory(_root);
        List<ProjectProfile> projects = [];

        foreach (string file in Directory.EnumerateFiles(_root, "*.json"))
        {
            try
            {
                ProjectProfile? profile = JsonSerializer.Deserialize<ProjectProfile>(
                    File.ReadAllText(file),
                    _jsonOptions);

                if (profile is not null)
                    projects.Add(Normalize(profile, legacyConfig));
            }
            catch (Exception ex)
            {
                App.WriteLog($"Projektprofil konnte nicht geladen werden: {file}", ex);
            }
        }

        if (projects.Count == 0)
        {
            ProjectProfile migrated = CreateFromLegacy(legacyConfig);
            Save(migrated);
            projects.Add(migrated);
        }

        return projects
            .OrderByDescending(profile => profile.LastOpenedAt)
            .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public ProjectProfile CreateNew(string name, string workspaceRoot)
    {
        string safeName = string.IsNullOrWhiteSpace(name)
            ? "New Project"
            : name.Trim();

        string root = string.IsNullOrWhiteSpace(workspaceRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PDS Workspace")
            : workspaceRoot.Trim();

        string projectRoot = Path.Combine(root, "Projects", MakeFolderName(safeName));

        return new ProjectProfile
        {
            Name = safeName,
            WowVersion = "Any / Custom",
            Subtitle = "Development Project",
            MapId = 1,
            PatchVersion = "v0.1.0",
            WorkspaceRoot = root,
            ProjectRoot = projectRoot,
            AssetRoot = Path.Combine(projectRoot, "Assets"),
            MapRoot = Path.Combine(projectRoot, "Assets"),
            ExportRoot = Path.Combine(projectRoot, "Exports"),
            BackupRoot = Path.Combine(projectRoot, "07_Backups"),
            PatchRoot = Path.Combine(projectRoot, "03_Build", "Patches"),
            CoreType = "Universal / Custom",
            ClientStorageMode = "Auto",
            ClientRoot = string.Empty,
            DevClientRoot = string.Empty,
            CoreRoot = string.Empty,
            ExtractorRoot = string.Empty,
            ListfilePath = string.Empty,
            SourceRoot = Path.Combine(projectRoot, "01_Source"),
            StagingRoot = Path.Combine(projectRoot, "02_Staging"),
            DatabaseRoot = Path.Combine(projectRoot, "04_Database"),
            DocumentationRoot = Path.Combine(projectRoot, "08_Documentation"),
            ReleaseRoot = Path.Combine(projectRoot, "06_Releases"),
            Tasks =
            [
                new TaskData("Set up project structure", false),
                new TaskData("Configure development client", false),
                new TaskData("Create first test patch", false)
            ]
        };
    }

    public void Save(ProjectProfile profile)
    {
        Directory.CreateDirectory(_root);
        profile.UpdatedAt = DateTime.Now;

        File.WriteAllText(
            GetPath(profile.Id),
            JsonSerializer.Serialize(profile, _jsonOptions));
    }

    public void Delete(ProjectProfile profile)
    {
        string path = GetPath(profile.Id);
        if (File.Exists(path))
            File.Delete(path);
    }

    private string GetPath(string id) =>
        Path.Combine(_root, $"{id}.json");

    private static ProjectProfile CreateFromLegacy(AppConfig config) =>
        new()
        {
            Id = string.IsNullOrWhiteSpace(config.ActiveProjectId)
                ? Guid.NewGuid().ToString("N")
                : config.ActiveProjectId,
            Name = string.IsNullOrWhiteSpace(config.ProjectName)
                ? "PDS"
                : config.ProjectName,
            WowVersion = string.IsNullOrWhiteSpace(config.WowVersion)
                ? "Any / Custom"
                : config.WowVersion,
            Subtitle = config.ProjectSubtitle,
            MapId = config.MapId,
            PatchVersion = config.PatchVersion,
            WorkspaceRoot = config.WorkspaceRoot,
            ProjectRoot = config.ProjectRoot,
            AssetRoot = config.AssetRoot,
            MapRoot = string.IsNullOrWhiteSpace(config.MapRoot) ? config.AssetRoot : config.MapRoot,
            ExportRoot = config.ExportRoot,
            BackupRoot = config.BackupRoot,
            PatchRoot = config.PatchRoot,
            ServerHost = config.ServerHost,
            ServerPort = config.ServerPort,
            ServerName = config.ServerName,
            CoreType = string.IsNullOrWhiteSpace(config.TrinityBuildScript)
                ? "Universal / Custom"
                : "TrinityCore",
            ClientStorageMode = InferStorageMode(config.WowVersion),
            ClientRoot = Path.GetDirectoryName(config.WowOriginalExe) ?? string.Empty,
            DevClientRoot = Path.GetDirectoryName(config.WowDevExe) ?? string.Empty,
            CoreRoot = Path.GetDirectoryName(config.TrinityBuildScript) ?? string.Empty,
            SourceRoot = Path.Combine(config.ProjectRoot, "01_Source"),
            StagingRoot = Path.Combine(config.ProjectRoot, "02_Staging"),
            DatabaseRoot = Path.Combine(config.ProjectRoot, "04_Database"),
            DocumentationRoot = Path.Combine(config.ProjectRoot, "08_Documentation"),
            ReleaseRoot = Path.Combine(config.ProjectRoot, "06_Releases"),
            Tasks = config.Tasks.Select(task => new TaskData(task.Title, task.IsDone)).ToList(),
            CreatedAt = DateTime.Now,
            LastOpenedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };

    private static ProjectProfile Normalize(ProjectProfile profile, AppConfig defaults)
    {
        profile.Id = string.IsNullOrWhiteSpace(profile.Id)
            ? Guid.NewGuid().ToString("N")
            : profile.Id.Trim();
        profile.Name = ValueOrDefault(profile.Name, "New Project");
        profile.WowVersion = ValueOrDefault(profile.WowVersion, "Any / Custom");
        profile.Subtitle = ValueOrDefault(profile.Subtitle, "Development Project");
        profile.PatchVersion = ValueOrDefault(profile.PatchVersion, "v0.1.0");
        profile.WorkspaceRoot = ValueOrDefault(profile.WorkspaceRoot, defaults.WorkspaceRoot);
        profile.ProjectRoot = ValueOrDefault(profile.ProjectRoot, defaults.ProjectRoot);
        profile.AssetRoot = ValueOrDefault(profile.AssetRoot, Path.Combine(profile.ProjectRoot, "Assets"));
        profile.MapRoot = ValueOrDefault(profile.MapRoot, profile.AssetRoot);
        profile.ExportRoot = ValueOrDefault(profile.ExportRoot, Path.Combine(profile.ProjectRoot, "Exports"));
        profile.BackupRoot = ValueOrDefault(profile.BackupRoot, Path.Combine(profile.ProjectRoot, "Backups"));
        profile.PatchRoot = ValueOrDefault(profile.PatchRoot, Path.Combine(profile.ProjectRoot, "Patches"));
        profile.ServerHost = ValueOrDefault(profile.ServerHost, "127.0.0.1");
        profile.ServerName = ValueOrDefault(profile.ServerName, "Local Development Server");
        profile.ServerPort = profile.ServerPort is > 0 and <= 65535 ? profile.ServerPort : 8085;
        profile.MapId = profile.MapId >= 0 ? profile.MapId : 1;
        profile.CoreType = ValueOrDefault(profile.CoreType, "Universal / Custom");
        profile.ClientStorageMode = ValueOrDefault(profile.ClientStorageMode, InferStorageMode(profile.WowVersion));
        profile.ClientRoot ??= string.Empty;
        profile.DevClientRoot ??= string.Empty;
        profile.CoreRoot ??= string.Empty;
        profile.ExtractorRoot ??= string.Empty;
        profile.ListfilePath ??= string.Empty;
        profile.SourceRoot = ValueOrDefault(profile.SourceRoot, Path.Combine(profile.ProjectRoot, "01_Source"));
        profile.StagingRoot = ValueOrDefault(profile.StagingRoot, Path.Combine(profile.ProjectRoot, "02_Staging"));
        profile.DatabaseRoot = ValueOrDefault(profile.DatabaseRoot, Path.Combine(profile.ProjectRoot, "04_Database"));
        profile.DocumentationRoot = ValueOrDefault(profile.DocumentationRoot, Path.Combine(profile.ProjectRoot, "08_Documentation"));
        profile.ReleaseRoot = ValueOrDefault(profile.ReleaseRoot, Path.Combine(profile.ProjectRoot, "06_Releases"));
        profile.Tasks ??= [];
        return profile;
    }


    private static string InferStorageMode(string? wowVersion)
    {
        if (string.IsNullOrWhiteSpace(wowVersion)) return "Auto";
        string normalized = wowVersion.Trim().ToLowerInvariant();
        if (normalized.Contains("any") || normalized.Contains("custom") || normalized.Contains("other"))
            return "Auto";

        return normalized.StartsWith("1.") || normalized.StartsWith("2.") || normalized.StartsWith("3.")
            ? "MPQ"
            : "CASC";
    }

    private static string MakeFolderName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name
            .Select(character => invalid.Contains(character) ? '_' : character)
            .ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "New_Project" : cleaned.Trim();
    }

    private static string ValueOrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
