using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ProjectScaffoldingService
{
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public IReadOnlyList<string> CreateProfessionalStructure(ProjectProfile project)
    {
        if (string.IsNullOrWhiteSpace(project.ProjectRoot))
            throw new InvalidOperationException("Project root is not configured.");

        string root = project.ProjectRoot;
        project.SourceRoot = ValueOrDefault(project.SourceRoot, Path.Combine(root, "01_Source"));
        project.StagingRoot = ValueOrDefault(project.StagingRoot, Path.Combine(root, "02_Staging"));
        project.DatabaseRoot = ValueOrDefault(project.DatabaseRoot, Path.Combine(root, "04_Database"));
        project.DocumentationRoot = ValueOrDefault(project.DocumentationRoot, Path.Combine(root, "08_Documentation"));
        project.ReleaseRoot = ValueOrDefault(project.ReleaseRoot, Path.Combine(root, "06_Releases"));

        string[] folders =
        [
            root,
            project.SourceRoot,
            Path.Combine(project.SourceRoot, "Maps"),
            Path.Combine(project.SourceRoot, "Models", "M2"),
            Path.Combine(project.SourceRoot, "Models", "WMO"),
            Path.Combine(project.SourceRoot, "Textures", "BLP"),
            Path.Combine(project.SourceRoot, "Audio"),
            Path.Combine(project.SourceRoot, "Interface"),
            Path.Combine(project.SourceRoot, "DBC_DB2"),
            Path.Combine(project.SourceRoot, "AddOns"),
            Path.Combine(project.SourceRoot, "Scripts", "Lua"),
            Path.Combine(project.SourceRoot, "Scripts", "Cpp"),
            project.StagingRoot,
            Path.Combine(project.StagingRoot, "Client", "Data"),
            Path.Combine(project.StagingRoot, "Database"),
            Path.Combine(project.StagingRoot, "Server"),
            Path.Combine(root, "03_Build"),
            Path.Combine(root, "03_Build", "Client"),
            Path.Combine(root, "03_Build", "Server"),
            Path.Combine(root, "03_Build", "Database"),
            Path.Combine(root, "03_Build", "Logs"),
            project.AssetRoot,
            project.ExportRoot,
            Path.Combine(project.ExportRoot, "wow.export"),
            Path.Combine(project.ExportRoot, "Blender"),
            Path.Combine(project.ExportRoot, "Noggit"),
            project.DatabaseRoot,
            Path.Combine(project.DatabaseRoot, "World"),
            Path.Combine(project.DatabaseRoot, "Characters"),
            Path.Combine(project.DatabaseRoot, "Auth"),
            Path.Combine(project.DatabaseRoot, "Updates"),
            project.PatchRoot,
            Path.Combine(project.PatchRoot, "Test"),
            Path.Combine(project.PatchRoot, "Release"),
            project.ReleaseRoot,
            project.BackupRoot,
            project.DocumentationRoot,
            Path.Combine(project.DocumentationRoot, "Reports"),
            Path.Combine(project.DocumentationRoot, "Screenshots"),
            Path.Combine(root, "05_Test"),
            Path.Combine(root, "07_Tools"),
            Path.Combine(root, "09_Temp")
        ];

        List<string> created = [];
        foreach (string folder in folders.Where(folder => !string.IsNullOrWhiteSpace(folder)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool existed = Directory.Exists(folder);
            Directory.CreateDirectory(folder);
            if (!existed) created.Add(folder);
        }

        WriteProjectFiles(project);
        return created;
    }

    public string WriteManifest(ProjectProfile project)
    {
        Directory.CreateDirectory(project.ProjectRoot);

        ProfessionalProjectManifest manifest = new()
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            WowVersion = project.WowVersion,
            CoreType = project.CoreType,
            ClientStorageMode = project.ClientStorageMode,
            MapId = project.MapId,
            PatchVersion = project.PatchVersion,
            UpdatedAt = DateTime.Now,
            Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ProjectRoot"] = project.ProjectRoot,
                ["SourceRoot"] = project.SourceRoot,
                ["AssetRoot"] = project.AssetRoot,
                ["ExportRoot"] = project.ExportRoot,
                ["StagingRoot"] = project.StagingRoot,
                ["DatabaseRoot"] = project.DatabaseRoot,
                ["PatchRoot"] = project.PatchRoot,
                ["BackupRoot"] = project.BackupRoot,
                ["ReleaseRoot"] = project.ReleaseRoot,
                ["DocumentationRoot"] = project.DocumentationRoot,
                ["ClientRoot"] = project.ClientRoot,
                ["DevClientRoot"] = project.DevClientRoot,
                ["CoreRoot"] = project.CoreRoot,
                ["ExtractorRoot"] = project.ExtractorRoot,
                ["ListfilePath"] = project.ListfilePath
            }
        };

        string path = Path.Combine(project.ProjectRoot, "project.manifest.json");
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, _jsonOptions));
        return path;
    }

    private void WriteProjectFiles(ProjectProfile project)
    {
        WriteManifest(project);

        WriteIfMissing(
            Path.Combine(project.ProjectRoot, "README_PROJECT.md"),
            $"# {project.Name}\n\n" +
            $"- WoW version: {project.WowVersion}\n" +
            $"- Core: {project.CoreType}\n" +
            $"- Client storage: {project.ClientStorageMode}\n" +
            $"- Map ID: {project.MapId}\n" +
            $"- Patch version: {project.PatchVersion}\n\n" +
            "This project is managed by PDS.\n");

        WriteIfMissing(
            Path.Combine(project.ProjectRoot, "CHANGELOG.md"),
            $"# Changelog\n\n## {project.PatchVersion}\n\n- Initial professional project structure.\n");

        WriteIfMissing(
            Path.Combine(project.ProjectRoot, ".gitignore"),
            "09_Temp/\n02_Staging/\n03_Build/\n05_Test/\n*.log\n*.tmp\n*.bak\n*.zip\n*.MPQ\n*.mpq\n");

        WriteIfMissing(
            Path.Combine(project.DocumentationRoot, "WORKFLOW.md"),
            "# WoW Modding Workflow\n\n" +
            "1. Export and prepare source assets.\n" +
            "2. Edit maps and models in dedicated tools.\n" +
            "3. Stage client and database changes.\n" +
            "4. Run validation.\n" +
            "5. Build a test patch.\n" +
            "6. Test in a separate development client.\n" +
            "7. Create a versioned release.\n");
    }

    private static void WriteIfMissing(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? Environment.CurrentDirectory);
        if (!File.Exists(path)) File.WriteAllText(path, content);
    }

    private static string ValueOrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
