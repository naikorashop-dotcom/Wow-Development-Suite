using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PDS.Models;

namespace PDS.Services;

public sealed partial class ProjectValidationService
{
    public IReadOnlyList<ValidationIssue> Validate(
        ProjectProfile project,
        AppConfig config,
        string? language)
    {
        List<ValidationIssue> issues = [];

        AddPathCheck(
            issues,
            Directory.Exists(project.ProjectRoot),
            "Project",
            Local(language, "Projektordner", "Project root", "Dossier du projet", "Папка проекта"),
            Local(language, "Der Hauptordner des Projekts muss vorhanden sein.", "The main project folder must exist.", "Le dossier principal doit exister.", "Основная папка проекта должна существовать."),
            project.ProjectRoot,
            true);

        (string Name, string Path, bool Required)[] folders =
        [
            ("Source", project.SourceRoot, true),
            ("Assets", project.AssetRoot, true),
            ("Exports", project.ExportRoot, false),
            ("Staging", project.StagingRoot, true),
            ("Database", project.DatabaseRoot, false),
            ("Patches", project.PatchRoot, true),
            ("Backups", project.BackupRoot, true),
            ("Releases", project.ReleaseRoot, true),
            ("Documentation", project.DocumentationRoot, true)
        ];

        foreach ((string name, string path, bool required) in folders)
        {
            AddPathCheck(
                issues,
                Directory.Exists(path),
                "Structure",
                name,
                required
                    ? Local(language, "Erforderlicher Projektordner.", "Required project folder.", "Dossier de projet requis.", "Обязательная папка проекта.")
                    : Local(language, "Empfohlener Projektordner.", "Recommended project folder.", "Dossier de projet recommandé.", "Рекомендуемая папка проекта."),
                path,
                required);
        }

        AddPathCheck(
            issues,
            File.Exists(config.WowDevExe) || Directory.Exists(project.DevClientRoot),
            "Client",
            Local(language, "Entwicklungsclient", "Development client", "Client de développement", "Тестовый клиент"),
            Local(language, "Änderungen sollten in einem getrennten Testclient geprüft werden.", "Changes should be tested in a separate client.", "Les modifications doivent être testées dans un client séparé.", "Изменения следует тестировать в отдельном клиенте."),
            string.IsNullOrWhiteSpace(project.DevClientRoot) ? config.WowDevExe : project.DevClientRoot,
            true);

        if (!string.IsNullOrWhiteSpace(project.ListfilePath))
        {
            AddPathCheck(
                issues,
                File.Exists(project.ListfilePath),
                "Client",
                "Listfile",
                Local(language, "Konfigurierte Listfile muss erreichbar sein.", "The configured listfile must be accessible.", "La listfile configurée doit être accessible.", "Настроенный listfile должен быть доступен."),
                project.ListfilePath,
                false);
        }
        else
        {
            AddPathCheck(
                issues,
                false,
                "Client",
                "Listfile",
                Local(language, "Eine aktuelle Community-Listfile verbessert Pfadauflösung in Noggit, CASC- und Asset-Werkzeugen.", "A current community listfile improves path resolution in Noggit, CASC and asset tools.", "Une listfile actuelle améliore la résolution des chemins dans Noggit, CASC et les outils d’assets.", "Актуальный listfile улучшает разрешение путей в Noggit, CASC и инструментах."),
                project.ListfilePath,
                false);
        }

        bool serverProject = !project.CoreType.Equals(
            "None",
            StringComparison.OrdinalIgnoreCase);

        if (serverProject)
        {
            AddPathCheck(
                issues,
                Directory.Exists(project.CoreRoot),
                "Server",
                Local(language, "Server-Core", "Server core", "Core serveur", "Серверное ядро"),
                Local(language, "Für ein Serverprojekt muss das Core-Quell- oder Build-Verzeichnis erreichbar sein.", "A server project needs an accessible core source or build directory.", "Un projet serveur nécessite le dossier source ou build du core.", "Для серверного проекта нужна папка исходников или сборки ядра."),
                project.CoreRoot,
                true);

            AddPathCheck(
                issues,
                Directory.Exists(project.ExtractorRoot),
                "Server",
                Local(language, "Extractor-Verzeichnis", "Extractor directory", "Dossier des extracteurs", "Папка экстракторов"),
                Local(language, "Map-, VMap-, MMap- und DBC/DB2-Extractor sollten für den gewählten Core eingerichtet sein.", "Map, VMap, MMap and DBC/DB2 extractors should be configured for the selected core.", "Les extracteurs maps, VMap, MMap et DBC/DB2 doivent être configurés.", "Экстракторы maps, VMap, MMap и DBC/DB2 должны быть настроены."),
                project.ExtractorRoot,
                true);

            if (Directory.Exists(project.ExtractorRoot))
            {
                string[] extractorNames =
                [
                    "mapextractor",
                    "vmap4extractor",
                    "vmap4assembler",
                    "mmaps_generator"
                ];

                foreach (string extractorName in extractorNames)
                {
                    bool found = Directory
                        .EnumerateFiles(
                            project.ExtractorRoot,
                            "*",
                            SearchOption.TopDirectoryOnly)
                        .Any(file => Path
                            .GetFileNameWithoutExtension(file)
                            .Equals(
                                extractorName,
                                StringComparison.OrdinalIgnoreCase));

                    AddPathCheck(
                        issues,
                        found,
                        "Server",
                        extractorName,
                        Local(language, "Benötigtes Server-Datenwerkzeug.", "Required server data tool.", "Outil de données serveur requis.", "Необходимый инструмент данных сервера."),
                        project.ExtractorRoot,
                        true);
                }
            }
        }

        List<string> files = EnumerateProjectFiles(project.ProjectRoot).ToList();
        ValidateFiles(issues, files, project, language);

        bool manifestExists = File.Exists(Path.Combine(project.ProjectRoot, "project.manifest.json"));
        AddPathCheck(
            issues,
            manifestExists,
            "Metadata",
            Local(language, "Projektmanifest", "Project manifest", "Manifest du projet", "Манифест проекта"),
            Local(language, "Ein Manifest macht Builds und Releases reproduzierbar.", "A manifest makes builds and releases reproducible.", "Un manifest rend les builds reproductibles.", "Манифест делает сборки воспроизводимыми."),
            Path.Combine(project.ProjectRoot, "project.manifest.json"),
            false);

        if (issues.All(issue => issue.Severity != "Error"))
        {
            issues.Add(new ValidationIssue
            {
                Severity = "OK",
                Category = "Summary",
                Title = Local(language, "Keine kritischen Fehler", "No critical errors", "Aucune erreur critique", "Критических ошибок нет"),
                Details = Local(language, "Das Projekt kann weiter getestet werden.", "The project can proceed to testing.", "Le projet peut passer aux tests.", "Проект можно передавать на тестирование.")
            });
        }

        return issues;
    }

    public string ExportReport(
        ProjectProfile project,
        IReadOnlyList<ValidationIssue> issues,
        string? language)
    {
        string reportRoot = Path.Combine(
            string.IsNullOrWhiteSpace(project.DocumentationRoot)
                ? project.ProjectRoot
                : project.DocumentationRoot,
            "Reports");

        Directory.CreateDirectory(reportRoot);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string jsonPath = Path.Combine(reportRoot, $"validation_{stamp}.json");
        string htmlPath = Path.Combine(reportRoot, $"validation_{stamp}.html");

        File.WriteAllText(
            jsonPath,
            JsonSerializer.Serialize(
                new
                {
                    project = project.DisplayName,
                    generatedAt = DateTime.Now,
                    issues
                },
                new JsonSerializerOptions { WriteIndented = true }));

        StringBuilder html = new();
        html.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>PDS Validation</title>");
        html.AppendLine("<style>body{background:#061008;color:#d7ead9;font-family:Segoe UI;margin:32px}h1{color:#7cff3e}.card{border:1px solid #286b31;padding:12px;margin:8px 0;background:#020704}.Error{border-color:#a83b3b}.Warning{border-color:#9a7a23}.OK{border-color:#3b9b47}.path{color:#8acb95;font-family:Consolas}</style></head><body>");
        html.AppendLine($"<h1>{Escape(project.Name)} – Validation</h1><p>{DateTime.Now:yyyy-MM-dd HH:mm}</p>");

        foreach (ValidationIssue issue in issues)
        {
            html.AppendLine($"<div class=\"card {Escape(issue.Severity)}\"><strong>{Escape(issue.Icon)} {Escape(issue.Title)}</strong><br>{Escape(issue.Details)}<div class=\"path\">{Escape(issue.Path)}</div></div>");
        }

        html.AppendLine("</body></html>");
        File.WriteAllText(htmlPath, html.ToString());
        return htmlPath;
    }

    private static void ValidateFiles(
        List<ValidationIssue> issues,
        IReadOnlyList<string> files,
        ProjectProfile project,
        string? language)
    {
        List<string> zeroByte = files.Where(file => SafeLength(file) == 0).ToList();
        AddCountIssue(
            issues,
            zeroByte.Count,
            "Files",
            Local(language, "Leere Dateien", "Empty files", "Fichiers vides", "Пустые файлы"),
            Local(language, "Dateien mit 0 Byte können unvollständige Exporte sein.", "Zero-byte files may be incomplete exports.", "Les fichiers de 0 octet peuvent être incomplets.", "Файлы нулевого размера могут быть повреждены."),
            zeroByte.FirstOrDefault() ?? string.Empty,
            "Warning");

        List<string> longPaths = files.Where(file => file.Length > 240).ToList();
        AddCountIssue(
            issues,
            longPaths.Count,
            "Files",
            Local(language, "Sehr lange Pfade", "Very long paths", "Chemins très longs", "Слишком длинные пути"),
            Local(language, "Lange Windows-Pfade können Werkzeuge und Patch-Builds stören.", "Long Windows paths can break tools and patch builds.", "Les chemins longs peuvent perturber les outils.", "Длинные пути могут ломать инструменты и сборки."),
            longPaths.FirstOrDefault() ?? string.Empty,
            "Warning");

        List<IGrouping<string, string>> duplicateNames = files
            .GroupBy(
                file => Path.GetFileName(file) ?? string.Empty,
                StringComparer.OrdinalIgnoreCase)
            .Where(group =>
                !string.IsNullOrWhiteSpace(group.Key) &&
                group.Count() > 1)
            .ToList();

        AddCountIssue(
            issues,
            duplicateNames.Count,
            "Files",
            Local(language, "Doppelte Dateinamen", "Duplicate file names", "Noms de fichiers en double", "Повторяющиеся имена файлов"),
            Local(language, "Gleiche Namen in verschiedenen Pfaden können Abhängigkeiten unübersichtlich machen.", "Matching names in different paths can make dependencies ambiguous.", "Les mêmes noms peuvent rendre les dépendances ambiguës.", "Одинаковые имена могут запутывать зависимости."),
            duplicateNames.FirstOrDefault()?.FirstOrDefault() ?? string.Empty,
            "Info");

        List<string> adtFiles = files.Where(file => file.EndsWith(".adt", StringComparison.OrdinalIgnoreCase)).ToList();
        List<string> wdtFiles = files.Where(file => file.EndsWith(".wdt", StringComparison.OrdinalIgnoreCase)).ToList();

        if (adtFiles.Count > 0 && wdtFiles.Count == 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = "Warning",
                Category = "Maps",
                Title = Local(language, "WDT fehlt", "Missing WDT", "WDT manquant", "Отсутствует WDT"),
                Details = Local(language, "ADT-Kacheln wurden gefunden, aber keine WDT-Datei.", "ADT tiles were found but no WDT file exists.", "Des ADT existent mais aucun WDT.", "Найдены ADT, но отсутствует WDT."),
                Path = project.SourceRoot
            });
        }

        List<string> invalidAdtNames = [];
        List<string> outOfRangeAdt = [];
        foreach (string adt in adtFiles)
        {
            Match match = AdtNameRegex().Match(Path.GetFileName(adt));
            if (!match.Success)
            {
                invalidAdtNames.Add(adt);
                continue;
            }

            int x = int.Parse(match.Groups["x"].Value);
            int y = int.Parse(match.Groups["y"].Value);
            if (x is < 0 or > 63 || y is < 0 or > 63)
                outOfRangeAdt.Add(adt);
        }

        AddCountIssue(
            issues,
            invalidAdtNames.Count,
            "Maps",
            Local(language, "Ungültige ADT-Namen", "Invalid ADT names", "Noms ADT invalides", "Неверные имена ADT"),
            Local(language, "Erwartet wird MapName_X_Y.adt.", "Expected naming is MapName_X_Y.adt.", "Nom attendu : MapName_X_Y.adt.", "Ожидается имя MapName_X_Y.adt."),
            invalidAdtNames.FirstOrDefault() ?? string.Empty,
            "Warning");

        AddCountIssue(
            issues,
            outOfRangeAdt.Count,
            "Maps",
            Local(language, "ADT-Koordinaten außerhalb 0–63", "ADT coordinates outside 0–63", "Coordonnées ADT hors 0–63", "Координаты ADT вне 0–63"),
            Local(language, "Normale WoW-Kartenkacheln verwenden Koordinaten von 0 bis 63.", "Standard WoW map tiles use coordinates from 0 to 63.", "Les tuiles WoW utilisent normalement 0 à 63.", "Обычные тайлы WoW используют координаты 0–63."),
            outOfRangeAdt.FirstOrDefault() ?? string.Empty,
            "Error");

        List<string> m2Files = files
            .Where(file =>
                file.EndsWith(
                    ".m2",
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        List<string> m2WithoutSkin = [];

        foreach (string m2File in m2Files)
        {
            string directory = Path.GetDirectoryName(m2File) ?? string.Empty;
            string modelName = Path.GetFileNameWithoutExtension(m2File);

            bool hasSkin = Directory.Exists(directory) &&
                Directory.EnumerateFiles(
                        directory,
                        modelName + "*.skin",
                        SearchOption.TopDirectoryOnly)
                    .Any();

            if (!hasSkin)
                m2WithoutSkin.Add(m2File);
        }

        AddCountIssue(
            issues,
            m2WithoutSkin.Count,
            "Models",
            Local(language, "M2 ohne Skin-Datei", "M2 files without skin data", "M2 sans fichier skin", "M2 без skin-файла"),
            Local(language, "Viele M2-Modelle benötigen zugehörige *.skin-Dateien im gleichen Pfad.", "Many M2 models require matching *.skin files in the same path.", "De nombreux modèles M2 nécessitent des fichiers *.skin associés.", "Многим моделям M2 нужны соответствующие файлы *.skin."),
            m2WithoutSkin.FirstOrDefault() ?? string.Empty,
            "Warning");

        List<string> wmoGroups = files
            .Where(file => WmoGroupRegex().IsMatch(Path.GetFileName(file)))
            .ToList();
        List<string> orphanGroups = [];

        foreach (string group in wmoGroups)
        {
            Match match = WmoGroupRegex().Match(Path.GetFileName(group));
            string rootName = match.Groups["root"].Value + ".wmo";
            string rootPath = Path.Combine(Path.GetDirectoryName(group) ?? string.Empty, rootName);
            if (!File.Exists(rootPath)) orphanGroups.Add(group);
        }

        AddCountIssue(
            issues,
            orphanGroups.Count,
            "Models",
            Local(language, "WMO-Gruppen ohne Root", "WMO groups without root", "Groupes WMO sans root", "WMO-группы без root"),
            Local(language, "Zu jeder *_000.wmo-Gruppe muss eine Root-WMO vorhanden sein.", "Each *_000.wmo group needs its root WMO.", "Chaque groupe *_000.wmo nécessite sa WMO root.", "Для каждой группы *_000.wmo нужен root WMO."),
            orphanGroups.FirstOrDefault() ?? string.Empty,
            "Error");

        int sqlCount = files.Count(file => file.EndsWith(".sql", StringComparison.OrdinalIgnoreCase));
        if (!project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase) && sqlCount == 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = "Info",
                Category = "Database",
                Title = Local(language, "Keine SQL-Dateien", "No SQL files", "Aucun fichier SQL", "Нет SQL-файлов"),
                Details = Local(language, "Für client-only Projekte ist das normal. Serverprojekte sollten SQL-Änderungen versionieren.", "This is normal for client-only projects. Server projects should version SQL changes.", "Normal pour un projet client-only. Les projets serveur doivent versionner SQL.", "Нормально для client-only. Серверные проекты должны хранить SQL в версиях."),
                Path = project.DatabaseRoot
            });
        }
    }

    private static IEnumerable<string> EnumerateProjectFiles(
        string root)
    {
        if (string.IsNullOrWhiteSpace(root) ||
            !Directory.Exists(root))
        {
            return [];
        }

        try
        {
            EnumerationOptions options = new()
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            return Directory
                .EnumerateFiles(root, "*", options)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static void AddPathCheck(
        List<ValidationIssue> issues,
        bool ok,
        string category,
        string title,
        string details,
        string path,
        bool required)
    {
        issues.Add(new ValidationIssue
        {
            Severity = ok ? "OK" : required ? "Error" : "Warning",
            Category = category,
            Title = title,
            Details = details,
            Path = path
        });
    }

    private static void AddCountIssue(
        List<ValidationIssue> issues,
        int count,
        string category,
        string title,
        string details,
        string path,
        string severity)
    {
        issues.Add(new ValidationIssue
        {
            Severity = count == 0 ? "OK" : severity,
            Category = category,
            Title = count == 0 ? title : $"{title}: {count}",
            Details = details,
            Path = path
        });
    }

    private static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return -1; }
    }

    private static string Escape(string value) =>
        System.Net.WebUtility.HtmlEncode(value ?? string.Empty);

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

    [GeneratedRegex(@"^(?<map>.+)_(?<x>\d{1,2})_(?<y>\d{1,2})\.adt$", RegexOptions.IgnoreCase)]
    private static partial Regex AdtNameRegex();

    [GeneratedRegex(@"^(?<root>.+)_\d{3}\.wmo$", RegexOptions.IgnoreCase)]
    private static partial Regex WmoGroupRegex();
}
