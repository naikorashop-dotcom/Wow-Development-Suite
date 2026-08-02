using System.Diagnostics;
using PDS.Models;

namespace PDS.Services;

public sealed class ToolchainService
{
    private sealed record ToolDefinition(
        string Id,
        string Name,
        string Category,
        string Requirement,
        string Website,
        string[] Aliases,
        Func<AppConfig, ProjectProfile, string> FallbackPath,
        Func<ProjectProfile, bool> RequiredWhen,
        string PurposeDe,
        string PurposeEn,
        string PurposeFr,
        string PurposeRu);

    public IReadOnlyList<ToolchainStatusItem> Scan(
        AppConfig config,
        ProjectProfile project,
        IEnumerable<QuickLaunchItemConfig> quickLaunchItems,
        string? language)
    {
        List<QuickLaunchItemConfig> launchItems = quickLaunchItems.ToList();
        List<ToolchainStatusItem> result = [];

        foreach (ToolDefinition definition in Definitions())
        {
            string path = ResolvePath(definition, config, project, launchItems);
            bool available = IsAvailable(path);
            bool required = definition.RequiredWhen(project);

            result.Add(new ToolchainStatusItem
            {
                Id = definition.Id,
                Name = definition.Name,
                Category = definition.Category,
                Requirement = required
                    ? Local(language, "Erforderlich", "Required", "Requis", "Обязательно")
                    : definition.Requirement,
                Purpose = Local(
                    language,
                    definition.PurposeDe,
                    definition.PurposeEn,
                    definition.PurposeFr,
                    definition.PurposeRu),
                Path = path,
                Version = available ? DetectVersion(path) : string.Empty,
                Status = available
                    ? Local(language, "Bereit", "Ready", "Prêt", "Готово")
                    : required
                        ? Local(language, "Fehlt", "Missing", "Manquant", "Отсутствует")
                        : Local(language, "Nicht eingerichtet", "Not configured", "Non configuré", "Не настроено"),
                Website = definition.Website,
                IsAvailable = available,
                IsRequired = required
            });
        }

        return result
            .OrderByDescending(item => item.IsRequired)
            .ThenBy(item => item.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static IEnumerable<ToolDefinition> Definitions()
    {
        yield return new(
            "WowOriginal", "WoW Original", "Clients", "Recommended", "",
            ["wow original", "original client"],
            (config, _) => config.WowOriginalExe,
            _ => false,
            "Unveränderter Referenz- und Vergleichsclient.",
            "Untouched reference and comparison client.",
            "Client de référence non modifié.",
            "Оригинальный клиент для сравнения.");

        yield return new(
            "WowDev", "WoW Dev-Client", "Clients", "Required", "",
            ["wow dev", "dev-client", "development client"],
            (config, project) => ValueOrFallback(project.DevClientRoot, config.WowDevExe),
            _ => true,
            "Getrennter Testclient für Patches und Kartenänderungen.",
            "Separate test client for patches and map changes.",
            "Client de test séparé pour les patches et cartes.",
            "Отдельный тестовый клиент для патчей и карт.");

        yield return new(
            "NoggitRed", "Noggit Red", "Mapping", "Recommended", "https://github.com/Marlamin/noggit-red",
            ["noggit red", "noggitred"],
            (config, _) => config.NoggitRedExe,
            _ => false,
            "Terrain, Texturen, Wasser, Objekte und ADT/WDT-Workflows.",
            "Terrain, textures, water, objects and ADT/WDT workflows.",
            "Terrain, textures, eau, objets et workflow ADT/WDT.",
            "Ландшафт, текстуры, вода, объекты и ADT/WDT.");

        yield return new(
            "Noggit3", "Noggit 3", "Mapping", "Recommended", "https://github.com/wowdev/noggit3",
            ["noggit 3", "noggit"],
            (config, _) => config.Noggit3Exe,
            _ => false,
            "Alternative Noggit-Installation und klassischer Mapping-Workflow.",
            "Alternative Noggit installation and classic mapping workflow.",
            "Installation Noggit alternative et workflow classique.",
            "Альтернативный Noggit и классический workflow.");

        yield return new(
            "WowExport", "wow.export", "Assets", "Recommended", "https://www.kruithne.net/wow.export",
            ["wow.export", "wow export"],
            (_, _) => string.Empty,
            _ => false,
            "Exportiert Modelle, Texturen, Sounds und Karten aus Client oder CDN.",
            "Exports models, textures, sounds and maps from a client or CDN.",
            "Exporte modèles, textures, sons et cartes depuis le client ou CDN.",
            "Экспорт моделей, текстур, звуков и карт из клиента или CDN.");

        yield return new(
            "Blender", "Blender", "Assets", "Recommended", "https://www.blender.org/",
            ["blender"],
            (config, _) => config.BlenderExe,
            _ => false,
            "3D-Bearbeitung, Retopologie, UVs, Animationen und Exportvorbereitung.",
            "3D editing, retopology, UVs, animation and export preparation.",
            "Édition 3D, retopologie, UV, animation et préparation export.",
            "3D-редактирование, UV, анимация и подготовка экспорта.");

        yield return new(
            "WowBlenderStudio", "WoW Blender Studio", "Assets", "Recommended", "https://gitlab.com/skarnproject/blender-wow-studio",
            ["wow blender studio", "blender wow studio", "wmo addon"],
            (_, _) => DetectBlenderAddon(),
            _ => false,
            "Blender-Umgebung für WMO-, M2- und ADT-Dateien.",
            "Blender environment for WMO, M2 and ADT files.",
            "Environnement Blender pour fichiers WMO, M2 et ADT.",
            "Среда Blender для WMO, M2 и ADT.");

        yield return new(
            "MpqEditor", "MPQ Editor", "Client Build", "Optional", "",
            ["mpq editor", "mpqeditor"],
            (config, _) => config.MpqEditorExe,
            project => project.ClientStorageMode.Equals("MPQ", StringComparison.OrdinalIgnoreCase),
            "Erstellt MPQ-Patches für ältere WoW-Clients wie 3.3.5a.",
            "Builds MPQ patches for older WoW clients such as 3.3.5a.",
            "Crée des patches MPQ pour les anciens clients comme 3.3.5a.",
            "Создаёт MPQ-патчи для старых клиентов, например 3.3.5a.");

        yield return new(
            "CASCExplorer", "CASC Explorer", "Client Build", "Optional", "https://github.com/WoW-Tools/CASCExplorer",
            ["casc explorer", "cascexplorer"],
            (config, _) => config.CascExplorerExe,
            project => project.ClientStorageMode.Equals("CASC", StringComparison.OrdinalIgnoreCase),
            "Untersucht CASC-basierte Clientdaten moderner Versionen.",
            "Inspects CASC-based client data used by modern versions.",
            "Inspecte les données client CASC des versions modernes.",
            "Просмотр CASC-данных современных клиентов.");

        yield return new(
            "BLPConverter", "BLP Converter", "Assets", "Recommended", "",
            ["blp converter", "blpconverter"],
            (config, _) => config.BlpConverterExe,
            _ => false,
            "Konvertiert Texturen zwischen BLP und üblichen Bildformaten.",
            "Converts textures between BLP and common image formats.",
            "Convertit les textures BLP et formats d’image courants.",
            "Конвертация BLP и обычных форматов изображений.");

        yield return new(
            "WarcraftXL", "WarcraftXL", "Client Runtime", "Optional", "https://github.com/WarcraftXL",
            ["warcraftxl", "warcraft xl"],
            (config, _) => config.WarcraftXLExe,
            _ => false,
            "Erweiterte Client-Interoperabilität und neue Asset-Typen.",
            "Extended client interoperability and newer asset types.",
            "Interopérabilité client étendue et nouveaux types d’assets.",
            "Расширенная совместимость клиента и новые типы ресурсов.");

        yield return new(
            "Keira3", "Keira3", "Database", "Optional", "https://www.azerothcore.org/Keira3/",
            ["keira3", "keira"],
            (_, _) => string.Empty,
            project => project.CoreType.Equals("AzerothCore", StringComparison.OrdinalIgnoreCase),
            "GUI-Editor für AzerothCore-Weltdatenbanken und SQL-Erzeugung.",
            "GUI editor for AzerothCore world databases and SQL generation.",
            "Éditeur GUI AzerothCore et génération SQL.",
            "GUI-редактор AzerothCore и генерация SQL.");

        yield return new(
            "HeidiSQL", "HeidiSQL", "Database", "Recommended", "https://www.heidisql.com/",
            ["heidisql", "heidi sql"],
            (config, _) => config.HeidiSqlExe,
            _ => false,
            "Verwaltung von World-, Auth- und Character-Datenbanken.",
            "Manages world, auth and character databases.",
            "Gestion des bases world, auth et characters.",
            "Управление базами world, auth и characters.");

        yield return new(
            "MySQL", "MySQL", "Database", "Recommended", "https://dev.mysql.com/downloads/",
            ["mysql"],
            (config, _) => config.MySqlExe,
            _ => false,
            "Datenbankserver und Kommandozeile für Emulator-Cores.",
            "Database server and CLI for emulator cores.",
            "Serveur de base de données et CLI pour les cores.",
            "Сервер базы данных и CLI для эмуляторов.");

        yield return new(
            "CoreRoot", "Server Core", "Server", "Optional", "https://trinitycore.org/",
            ["trinitycore", "azerothcore", "server core"],
            (_, project) => project.CoreRoot,
            _ => false,
            "Quellcode oder Build-Verzeichnis des ausgewählten Server-Cores.",
            "Source or build directory of the selected server core.",
            "Sources ou build du core serveur sélectionné.",
            "Исходники или сборка выбранного серверного ядра.");

        yield return new(
            "TrinityBuild", "Core Build Script", "Server", "Optional", "https://trinitycore.info/",
            ["trinitycore build", "core build"],
            (config, _) => config.TrinityBuildScript,
            _ => false,
            "Automatisiert Build- und Server-Entwicklungsaufgaben.",
            "Automates core build and server development tasks.",
            "Automatise le build du core et le développement serveur.",
            "Автоматизация сборки ядра и серверной разработки.");

        yield return new(
            "ServerExtractors", "Server Data Extractors", "Server", "Recommended",
            "https://trinitycore.info/en/install/Server-Setup",
            ["server extractors", "mapextractor", "vmap4extractor", "mmaps_generator"],
            (_, project) => project.ExtractorRoot,
            project => !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase),
            "Verwaltet Map-, VMap-, MMap- und DBC/DB2-Extractor-Daten für Server-Cores.",
            "Manages map, VMap, MMap and DBC/DB2 extractor data for server cores.",
            "Gère les données des extracteurs maps, VMap, MMap et DBC/DB2.",
            "Управляет данными экстракторов maps, VMap, MMap и DBC/DB2.");

        yield return new(
            "WowListfile", "WoW Community Listfile", "Data", "Recommended",
            "https://github.com/wowdev/wow-listfile",
            ["wow listfile", "listfile", "community listfile"],
            (_, project) => project.ListfilePath,
            _ => false,
            "Löst Dateinamen und Pfade für Archive, CASC, Noggit und Asset-Werkzeuge auf.",
            "Resolves file names and paths for archives, CASC, Noggit and asset tools.",
            "Résout les noms et chemins pour archives, CASC, Noggit et outils d’assets.",
            "Разрешает имена и пути файлов для архивов, CASC, Noggit и инструментов.");

        yield return new(
            "WDBXEditor", "WDBX Editor", "Data", "Recommended",
            "https://github.com/WowDevTools/WDBXEditor",
            ["wdbx editor", "wdbxeditor"],
            (_, _) => string.Empty,
            _ => false,
            "Bearbeitet und untersucht DBC-, DB2-, WDB-, ADB- und DBCache-Dateien.",
            "Edits and inspects DBC, DB2, WDB, ADB and DBCache files.",
            "Édite et inspecte les fichiers DBC, DB2, WDB, ADB et DBCache.",
            "Редактирует и анализирует DBC, DB2, WDB, ADB и DBCache.");

        yield return new(
            "VisualStudio", "Visual Studio", "Development", "Recommended",
            "https://visualstudio.microsoft.com/",
            ["visual studio", "devenv"],
            (config, _) => config.VisualStudioExe,
            project => !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase),
            "IDE für C++-Core-Anpassungen, Debugging und Windows-Builds.",
            "IDE for C++ core changes, debugging and Windows builds.",
            "IDE pour modifications C++, débogage et builds Windows.",
            "IDE для C++-ядра, отладки и Windows-сборок.");

        yield return new(
            "VSCode", "Visual Studio Code", "Development", "Optional",
            "https://code.visualstudio.com/",
            ["vs code", "visual studio code", "vscode"],
            (config, _) => config.VsCodeExe,
            _ => false,
            "Leichter Editor für Lua, SQL, JSON, Dokumentation und Skripte.",
            "Lightweight editor for Lua, SQL, JSON, documentation and scripts.",
            "Éditeur léger pour Lua, SQL, JSON, documentation et scripts.",
            "Лёгкий редактор для Lua, SQL, JSON, документации и скриптов.");

        yield return new(
            "CMake", "CMake", "Development", "Recommended",
            "https://cmake.org/",
            ["cmake"],
            (_, _) => FindOnPath("cmake.exe") ?? FindOnPath("cmake") ?? string.Empty,
            project => !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase),
            "Konfiguriert reproduzierbare C++-Builds für TrinityCore und AzerothCore.",
            "Configures reproducible C++ builds for TrinityCore and AzerothCore.",
            "Configure des builds C++ reproductibles pour TrinityCore et AzerothCore.",
            "Настраивает воспроизводимые C++-сборки TrinityCore и AzerothCore.");

        yield return new(
            "WarcraftRs", "warcraft-rs", "Validation", "Optional", "https://github.com/wowemulation-dev/warcraft-rs",
            ["warcraft-rs", "warcraft rs"],
            (_, _) => FindOnPath("warcraft-rs.exe") ?? FindOnPath("warcraft-rs") ?? string.Empty,
            _ => false,
            "CLI zum Parsen, Konvertieren und Validieren mehrerer WoW-Dateiformate.",
            "CLI for parsing, converting and validating multiple WoW file formats.",
            "CLI pour analyser, convertir et valider plusieurs formats WoW.",
            "CLI для разбора, конвертации и проверки форматов WoW.");

        yield return new(
            "Git", "Git", "Version Control", "Recommended", "https://git-scm.com/",
            ["git"],
            (_, _) => FindOnPath("git.exe") ?? FindOnPath("git") ?? string.Empty,
            _ => false,
            "Versionsverwaltung für Quelltexte, SQL, Dokumentation und Manifeste.",
            "Version control for source, SQL, documentation and manifests.",
            "Versioning des sources, SQL, documentation et manifests.",
            "Контроль версий исходников, SQL, документации и манифестов.");

        yield return new(
            "DotNet", ".NET SDK", "Development", "Required", "https://dotnet.microsoft.com/",
            ["dotnet", ".net sdk"],
            (_, _) => FindOnPath("dotnet.exe") ?? string.Empty,
            _ => true,
            "Baut und veröffentlicht die PDS Suite.",
            "Builds and publishes the PDS Suite.",
            "Compile et publie PDS Suite.",
            "Сборка и публикация PDS Suite.");
    }

    private static string ResolvePath(
        ToolDefinition definition,
        AppConfig config,
        ProjectProfile project,
        IReadOnlyList<QuickLaunchItemConfig> quickLaunchItems)
    {
        QuickLaunchItemConfig? byId = quickLaunchItems.FirstOrDefault(item =>
            item.Id.Equals(definition.Id, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(byId?.Path))
            return byId.Path.Trim();

        QuickLaunchItemConfig? byName = quickLaunchItems.FirstOrDefault(item =>
            definition.Aliases.Any(alias =>
                item.Name.Contains(alias, StringComparison.OrdinalIgnoreCase)));

        if (!string.IsNullOrWhiteSpace(byName?.Path))
            return byName.Path.Trim();

        return definition.FallbackPath(config, project)?.Trim() ?? string.Empty;
    }

    private static bool IsAvailable(string path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (File.Exists(path) || Directory.Exists(path));

    private static string DetectVersion(string path)
    {
        try
        {
            if (File.Exists(path) &&
                Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                string? version = info.ProductVersion ?? info.FileVersion;
                if (!string.IsNullOrWhiteSpace(version))
                    return version.Split('+')[0].Trim();
            }

            if (File.Exists(path))
                return File.GetLastWriteTime(path).ToString("yyyy-MM-dd");

            if (Directory.Exists(path))
                return Directory.GetLastWriteTime(path).ToString("yyyy-MM-dd");
        }
        catch
        {
            // Version is informational only.
        }

        return string.Empty;
    }

    private static string? FindOnPath(string fileName)
    {
        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable)) return null;

        foreach (string directory in pathVariable.Split(Path.PathSeparator))
        {
            try
            {
                string candidate = Path.Combine(directory.Trim(), fileName);
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // Ignore invalid PATH entries.
            }
        }

        return null;
    }

    private static string DetectBlenderAddon()
    {
        try
        {
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Blender Foundation",
                "Blender");

            if (!Directory.Exists(root)) return string.Empty;

            foreach (string addonRoot in Directory.EnumerateDirectories(root, "addons", SearchOption.AllDirectories))
            {
                string? candidate = Directory.EnumerateDirectories(addonRoot)
                    .FirstOrDefault(directory =>
                    {
                        string name = Path.GetFileName(directory);
                        return name.Contains("wow", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("wmo", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("warcraft", StringComparison.OrdinalIgnoreCase);
                    });

                if (!string.IsNullOrWhiteSpace(candidate)) return candidate;
            }
        }
        catch
        {
            // Optional detection only.
        }

        return string.Empty;
    }

    private static string ValueOrFallback(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string Local(
        string? language,
        string de,
        string en,
        string fr,
        string ru) =>
        Localization.Normalize(language) switch
        {
            "en" => en,
            "fr" => fr,
            "ru" => ru,
            _ => de
        };
}
