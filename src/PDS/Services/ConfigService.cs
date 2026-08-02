using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ConfigService
{
    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PDS");

    private string ConfigPath => Path.Combine(_folder, "config.json");

    public AppConfig Load()
    {
        Directory.CreateDirectory(_folder);

        if (!File.Exists(ConfigPath))
            return Normalize(new AppConfig());

        try
        {
            string json = File.ReadAllText(ConfigPath);
            AppConfig config =
                JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();

            return Normalize(config);
        }
        catch (Exception ex)
        {
            try
            {
                string backup = Path.Combine(
                    _folder,
                    $"config_invalid_{DateTime.Now:yyyyMMdd_HHmmss}.json");

                File.Copy(ConfigPath, backup, true);
            }
            catch
            {
                // Ignore backup failures and continue with defaults.
            }

            App.WriteLog(
                "Die vorhandene Konfiguration war ungültig. Standardwerte werden verwendet.",
                ex);

            return Normalize(new AppConfig());
        }
    }

    public void Save(AppConfig config)
    {
        Directory.CreateDirectory(_folder);
        AppConfig normalized = Normalize(config);

        File.WriteAllText(
            ConfigPath,
            JsonSerializer.Serialize(
                normalized,
                new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Reset()
    {
        if (File.Exists(ConfigPath))
            File.Delete(ConfigPath);
    }

    private static AppConfig Normalize(AppConfig config)
    {
        AppConfig defaults = new();

        config.Language = Localization.Normalize(config.Language);
        config.ActiveProjectId = config.ActiveProjectId?.Trim() ?? string.Empty;
        config.SetupVersion = config.SetupVersion?.Trim() ?? string.Empty;
        config.CommandPaletteRecentIds ??= [];
        config.CommandPaletteRecentIds = config.CommandPaletteRecentIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();
        config.AutoSaveIntervalSeconds =
            config.AutoSaveIntervalSeconds is >= 15 and <= 300
                ? config.AutoSaveIntervalSeconds
                : defaults.AutoSaveIntervalSeconds;
        config.WowVersion = ValueOrDefault(config.WowVersion, defaults.WowVersion);

        config.WorkspaceRoot = ValueOrDefault(config.WorkspaceRoot, defaults.WorkspaceRoot);
        config.ProjectRoot = ValueOrDefault(config.ProjectRoot, defaults.ProjectRoot);
        config.AssetRoot = ValueOrDefault(config.AssetRoot, defaults.AssetRoot);
        config.MapRoot = ValueOrDefault(config.MapRoot, config.AssetRoot);
        config.ExportRoot = ValueOrDefault(config.ExportRoot, defaults.ExportRoot);
        config.BackupRoot = ValueOrDefault(config.BackupRoot, defaults.BackupRoot);
        config.PatchRoot = ValueOrDefault(config.PatchRoot, defaults.PatchRoot);

        config.WowOriginalExe = ValueOrDefault(config.WowOriginalExe, defaults.WowOriginalExe);
        config.WowDevExe = ValueOrDefault(config.WowDevExe, defaults.WowDevExe);
        config.NoggitRedExe = ValueOrDefault(config.NoggitRedExe, defaults.NoggitRedExe);
        config.Noggit3Exe = ValueOrDefault(config.Noggit3Exe, defaults.Noggit3Exe);
        config.WarcraftXLExe = ValueOrDefault(config.WarcraftXLExe, defaults.WarcraftXLExe);
        config.MpqEditorExe = ValueOrDefault(config.MpqEditorExe, defaults.MpqEditorExe);
        config.BlenderExe = ValueOrDefault(config.BlenderExe, defaults.BlenderExe);
        config.VsCodeExe = ValueOrDefault(config.VsCodeExe, defaults.VsCodeExe);
        config.VisualStudioExe = ValueOrDefault(config.VisualStudioExe, defaults.VisualStudioExe);
        config.HeidiSqlExe = ValueOrDefault(config.HeidiSqlExe, defaults.HeidiSqlExe);
        config.MySqlExe = ValueOrDefault(config.MySqlExe, defaults.MySqlExe);
        config.CascExplorerExe = ValueOrDefault(config.CascExplorerExe, defaults.CascExplorerExe);
        config.BlpConverterExe = ValueOrDefault(config.BlpConverterExe, defaults.BlpConverterExe);
        config.TrinityBuildScript = ValueOrDefault(
            config.TrinityBuildScript,
            defaults.TrinityBuildScript);

        config.QuickLaunchItems = config.QuickLaunchItems is null
            ? CreateDefaultQuickLaunchItems(config)
            : NormalizeQuickLaunchItems(config.QuickLaunchItems);

        config.ServerHost = ValueOrDefault(config.ServerHost, defaults.ServerHost);
        config.ServerName = ValueOrDefault(config.ServerName, defaults.ServerName);
        config.ProjectName = ValueOrDefault(config.ProjectName, defaults.ProjectName);
        config.ProjectSubtitle = ValueOrDefault(
            config.ProjectSubtitle,
            defaults.ProjectSubtitle);
        config.PatchVersion = ValueOrDefault(
            config.PatchVersion,
            defaults.PatchVersion);

        config.AiProvider = ValueOrDefault(config.AiProvider, defaults.AiProvider);
        config.OpenAiModel = ValueOrDefault(
            config.OpenAiModel,
            defaults.OpenAiModel);
        config.GeminiModel = ValueOrDefault(
            config.GeminiModel,
            defaults.GeminiModel);
        config.OllamaModel = ValueOrDefault(
            config.OllamaModel,
            defaults.OllamaModel);

        config.ServerPort = config.ServerPort is > 0 and <= 65535
            ? config.ServerPort
            : defaults.ServerPort;

        config.MapId = config.MapId > 0 ? config.MapId : defaults.MapId;
        config.Tasks = config.Tasks?
            .Where(task => task is not null)
            .Select(task => new TaskData(
                task.Title ?? string.Empty,
                task.IsDone))
            .Where(task => !string.IsNullOrWhiteSpace(task.Title))
            .ToList()
            ?? defaults.Tasks;

        return config;
    }

    private static List<QuickLaunchItemConfig> CreateDefaultQuickLaunchItems(
        AppConfig config) =>
    [
        new("WowOriginal", "WoW Original", config.WowOriginalExe, "GameClients"),
        new("WowDev", "WoW Dev-Client", config.WowDevExe, "GameClients"),
        new("NoggitRed", "Noggit Red", config.NoggitRedExe, "Tools"),
        new("Noggit3", "Noggit 3", config.Noggit3Exe, "Tools"),
        new("WarcraftXL", "WarcraftXL", config.WarcraftXLExe, "Tools"),
        new("WowExport", "wow.export", string.Empty, "Tools"),
        new("MpqEditor", "MPQ Editor", config.MpqEditorExe, "Tools"),
        new("Blender", "Blender", config.BlenderExe, "Tools"),
        new("CASCExplorer", "CASC Explorer", config.CascExplorerExe, "Tools"),
        new("BLPConverter", "BLP Converter", config.BlpConverterExe, "Tools"),
        new("VSCode", "VS Code", config.VsCodeExe, "Development"),
        new("VisualStudio", "Visual Studio", config.VisualStudioExe, "Development"),
        new("HeidiSQL", "HeidiSQL", config.HeidiSqlExe, "Development"),
        new("MySQL", "MySQL", config.MySqlExe, "Development"),
        new("TrinityBuild", "TrinityCore Build", config.TrinityBuildScript, "Development")
    ];

    private static List<QuickLaunchItemConfig> NormalizeQuickLaunchItems(
        IEnumerable<QuickLaunchItemConfig?> items)
    {
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        List<QuickLaunchItemConfig> result = [];

        foreach (QuickLaunchItemConfig? source in items)
        {
            if (source is null) continue;

            string id = string.IsNullOrWhiteSpace(source.Id)
                ? Guid.NewGuid().ToString("N")
                : source.Id.Trim();

            while (!ids.Add(id))
                id = Guid.NewGuid().ToString("N");

            string path = source.Path?.Trim() ?? string.Empty;
            string fallbackName = string.IsNullOrWhiteSpace(path)
                ? "Program"
                : Path.GetFileNameWithoutExtension(path);

            result.Add(new QuickLaunchItemConfig
            {
                Id = id,
                Name = ValueOrDefault(source.Name, fallbackName),
                Path = path,
                Category = NormalizeQuickLaunchCategory(source.Category),
                Arguments = source.Arguments?.Trim() ?? string.Empty,
                IsEnabled = source.IsEnabled
            });
        }

        return result;
    }

    private static string NormalizeQuickLaunchCategory(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "gameclients" or "game clients" or "clients" => "GameClients",
            "development" or "dev" => "Development",
            _ => "Tools"
        };

    private static string ValueOrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
