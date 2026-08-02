using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PDS.Models;

namespace PDS.Services;

public sealed class ReleaseReadinessService
{
    private static readonly Regex VersionRegex = new(
        @"^v?\d+\.\d+(?:\.\d+)?(?:[-+][a-z0-9._-]+)?$",
        RegexOptions.Compiled |
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant);

    private readonly ProjectValidationService _projectValidation = new();
    private readonly AssetService _assetService = new();
    private readonly AssetDependencyService _assetDependencies = new();
    private readonly MapOverviewService _mapOverview = new();
    private readonly MapValidationService _mapValidation = new();

    public ReleaseReadinessReport Analyze(
        ProjectProfile project,
        AppConfig config,
        string releaseVersion,
        string releaseNotes,
        string? language,
        IProgress<string>? progress = null)
    {
        string version = string.IsNullOrWhiteSpace(releaseVersion)
            ? string.IsNullOrWhiteSpace(project.PatchVersion)
                ? "v0.1.0"
                : project.PatchVersion.Trim()
            : releaseVersion.Trim();

        ReleaseReadinessReport report = new()
        {
            ProjectName = project.Name,
            WowVersion = project.WowVersion,
            ReleaseVersion = version,
            ReleaseRoot = ResolveReleaseRoot(project),
            GeneratedAt = DateTime.Now
        };

        progress?.Report(Local(language,
            "Projekt und Release-Metadaten werden geprüft …",
            "Checking project and release metadata …",
            "Vérification du projet et des métadonnées du release …",
            "Проверка проекта и метаданных релиза …"));
        ValidateMetadata(project, version, releaseNotes, language, report);

        progress?.Report(Local(language,
            "Projektstruktur und Paketquellen werden geprüft …",
            "Checking project structure and package sources …",
            "Vérification de la structure et des sources du paquet …",
            "Проверка структуры и источников пакета …"));
        ValidatePathsAndPackage(project, language, report);

        progress?.Report(Local(language,
            "Projektvalidierung wird ausgeführt …",
            "Running project validation …",
            "Exécution de la validation du projet …",
            "Запуск проверки проекта …"));
        ValidateProject(project, config, language, report);

        progress?.Report(Local(language,
            "Backup- und Release-Sicherheit wird geprüft …",
            "Checking backup and release safety …",
            "Vérification des sauvegardes et de la sécurité du release …",
            "Проверка резервных копий и безопасности релиза …"));
        ValidateBackupAndDestination(project, language, report);

        progress?.Report(Local(language,
            "Asset-Abhängigkeiten werden geprüft …",
            "Checking asset dependencies …",
            "Vérification des dépendances des assets …",
            "Проверка зависимостей ресурсов …"));
        ValidateAssets(project, language, report);

        progress?.Report(Local(language,
            "Mapping-Release-Bereitschaft wird geprüft …",
            "Checking mapping release readiness …",
            "Vérification de la préparation du mapping …",
            "Проверка готовности карт к релизу …"));
        ValidateMaps(project, language, report);

        progress?.Report(Local(language,
            "Aufgaben und Projektstand werden geprüft …",
            "Checking tasks and project state …",
            "Vérification des tâches et de l’état du projet …",
            "Проверка задач и состояния проекта …"));
        ValidateTasks(project, language, report);

        FinalizeReport(report);
        progress?.Report(Local(language,
            "Freigabeprüfung abgeschlossen.",
            "Release readiness check completed.",
            "Vérification de release terminée.",
            "Проверка готовности релиза завершена."));
        return report;
    }

    public void ExportJson(ReleaseReadinessReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        File.WriteAllText(destination, JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
    }

    public void ExportHtml(ReleaseReadinessReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        StringBuilder html = new();
        html.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        html.AppendLine("<title>PDS Release Readiness</title><style>body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:0;padding:28px}h1,h2{color:#91ff46}.muted{color:#819487}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(145px,1fr));gap:10px;margin:20px 0}.card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}.number{font-size:26px;color:#9cff43;font-weight:600}table{width:100%;border-collapse:collapse;background:#030806}th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}th{color:#9cff43;background:#07150a}.Error{color:#ff806f}.Warning{color:#f0d05c}.OK{color:#91ff46}.Info{color:#7ccfff}code{color:#74ddf5;word-break:break-all}</style></head><body>");
        html.AppendLine($"<h1>PDS Release Readiness</h1><div class=\"muted\">{H(report.ProjectName)} · WoW {H(report.WowVersion)} · {H(report.ReleaseVersion)} · {report.GeneratedAt:yyyy-MM-dd HH:mm:ss}</div>");
        html.AppendLine("<div class=\"cards\">");
        Card(html, "Readiness", report.ReadinessScore, "%");
        Card(html, "Blockers", report.BlockerCount);
        Card(html, "Errors", report.ErrorCount);
        Card(html, "Warnings", report.WarningCount);
        Card(html, "Package files", report.PackageFileCount);
        Card(html, "Package MB", (int)Math.Round(report.PackageBytes / 1024d / 1024d));
        Card(html, "Map score", Math.Max(0, report.MapReadinessScore), "%");
        Card(html, "Asset errors", report.AssetDependencyErrors);
        html.AppendLine("</div>");
        html.AppendLine($"<h2>Status: {H(report.ReadinessStatus)}</h2><p class=\"muted\"><code>{H(report.ReleaseRoot)}</code></p>");
        html.AppendLine("<table><thead><tr><th>Severity</th><th>Category</th><th>Check</th><th>Details</th><th>Suggested action</th><th>Path</th></tr></thead><tbody>");
        foreach (ReleaseReadinessItem item in report.Items)
        {
            html.AppendLine($"<tr><td class=\"{H(item.Severity)}\">{H(item.Severity)}</td><td>{H(item.Category)}</td><td>{H(item.Title)}</td><td>{H(item.Details)}</td><td>{H(item.SuggestedAction)}</td><td><code>{H(item.Path)}</code></td></tr>");
        }
        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private void ValidateMetadata(ProjectProfile project, string version, string notes, string? language, ReleaseReadinessReport report)
    {
        Add(report, string.IsNullOrWhiteSpace(project.Name) ? "Error" : "OK", "Metadata",
            Local(language, "Projektname", "Project name", "Nom du projet", "Имя проекта"),
            string.IsNullOrWhiteSpace(project.Name)
                ? Local(language, "Der Projektname fehlt.", "The project name is missing.", "Le nom du projet manque.", "Имя проекта отсутствует.")
                : project.Name,
            Local(language, "Projektname in den Einstellungen ergänzen.", "Set the project name in settings.", "Définir le nom dans les paramètres.", "Укажите имя проекта в настройках."),
            project.ProjectRoot, string.IsNullOrWhiteSpace(project.Name));

        bool validVersion = VersionRegex.IsMatch(version);
        Add(report, validVersion ? "OK" : "Error", "Metadata",
            Local(language, "Release-Version", "Release version", "Version du release", "Версия релиза"),
            validVersion
                ? version
                : Local(language, "Die Version muss z. B. v1.2.3 oder 1.2.3 sein.", "Use a version such as v1.2.3 or 1.2.3.", "Utilisez une version comme v1.2.3 ou 1.2.3.", "Используйте версию вида v1.2.3 или 1.2.3."),
            Local(language, "Release-Version korrigieren.", "Correct the release version.", "Corriger la version.", "Исправьте версию релиза."),
            string.Empty, !validVersion);

        bool hasNotes = !string.IsNullOrWhiteSpace(notes);
        Add(report, hasNotes ? "OK" : "Warning", "Documentation",
            Local(language, "Release Notes", "Release notes", "Notes de release", "Примечания к релизу"),
            hasNotes
                ? Local(language, "Release Notes sind vorhanden.", "Release notes are present.", "Les notes sont présentes.", "Примечания к релизу добавлены.")
                : Local(language, "Es wurden keine Release Notes eingetragen.", "No release notes were provided.", "Aucune note de release.", "Примечания к релизу не добавлены."),
            Local(language, "Änderungen, Voraussetzungen und bekannte Probleme dokumentieren.", "Document changes, requirements and known issues.", "Documenter les changements et problèmes connus.", "Опишите изменения, требования и известные проблемы."),
            project.DocumentationRoot, false);
    }

    private void ValidatePathsAndPackage(ProjectProfile project, string? language, ReleaseReadinessReport report)
    {
        bool projectExists = Directory.Exists(project.ProjectRoot);
        Add(report, projectExists ? "OK" : "Error", "Project",
            Local(language, "Projektordner", "Project folder", "Dossier du projet", "Папка проекта"),
            projectExists ? project.ProjectRoot : Local(language, "Projektordner wurde nicht gefunden.", "Project folder was not found.", "Dossier du projet introuvable.", "Папка проекта не найдена."),
            Local(language, "Projektpfad korrigieren oder Struktur neu erstellen.", "Correct the project path or recreate the structure.", "Corriger le chemin ou recréer la structure.", "Исправьте путь или создайте структуру заново."),
            project.ProjectRoot, !projectExists);

        List<string> packageRoots = [project.PatchRoot, project.DatabaseRoot, project.DocumentationRoot];
        int files = 0;
        long bytes = 0;
        foreach (string root in packageRoots.Where(Directory.Exists))
        {
            foreach (string file in EnumerateFiles(root))
            {
                files++;
                bytes += SafeLength(file);
            }
        }
        report.PackageFileCount = files;
        report.PackageBytes = bytes;

        int clientFiles = Directory.Exists(project.PatchRoot) ? EnumerateFiles(project.PatchRoot).Count() : 0;
        Add(report, clientFiles > 0 ? "OK" : "Error", "Package",
            Local(language, "Client-/Patch-Inhalt", "Client / patch content", "Contenu client / patch", "Содержимое клиента / патча"),
            clientFiles > 0
                ? string.Format(Local(language, "{0} Dateien werden aus dem Patch-Ordner gepackt.", "{0} files will be packaged from the patch folder.", "{0} fichiers seront empaquetés.", "Файлов в папке патча: {0}."), clientFiles)
                : Local(language, "Im Patch-Ordner wurden keine Dateien gefunden.", "No files were found in the patch folder.", "Aucun fichier dans le dossier patch.", "В папке патча нет файлов."),
            Local(language, "Patch bauen oder die richtige Patch-Quelle auswählen.", "Build the patch or select the correct patch source.", "Construire le patch ou choisir la bonne source.", "Соберите патч или выберите правильную папку."),
            project.PatchRoot, clientFiles == 0);

        bool serverProject = !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase) &&
            !project.CoreType.Contains("Client-only", StringComparison.OrdinalIgnoreCase);
        int sqlFiles = Directory.Exists(project.DatabaseRoot)
            ? EnumerateFiles(project.DatabaseRoot).Count(file => file.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            : 0;
        Add(report, !serverProject || sqlFiles > 0 ? "OK" : "Warning", "Database",
            Local(language, "SQL-Paket", "SQL package", "Paquet SQL", "SQL-пакет"),
            sqlFiles > 0
                ? string.Format(Local(language, "{0} SQL-Dateien werden aufgenommen.", "{0} SQL files will be included.", "{0} fichiers SQL seront inclus.", "SQL-файлов будет включено: {0}."), sqlFiles)
                : Local(language, "Keine SQL-Dateien gefunden.", "No SQL files found.", "Aucun fichier SQL trouvé.", "SQL-файлы не найдены."),
            Local(language, "Benötigte Datenbankänderungen exportieren.", "Export required database changes.", "Exporter les changements de base nécessaires.", "Экспортируйте необходимые изменения базы данных."),
            project.DatabaseRoot, false);
    }

    private void ValidateProject(ProjectProfile project, AppConfig config, string? language, ReleaseReadinessReport report)
    {
        IReadOnlyList<ValidationIssue> issues = _projectValidation.Validate(project, config, language);
        int errors = issues.Count(issue => issue.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        int warnings = issues.Count(issue => issue.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase));
        Add(report, errors > 0 ? "Error" : warnings > 0 ? "Warning" : "OK", "Validation",
            Local(language, "Projektvalidierung", "Project validation", "Validation du projet", "Проверка проекта"),
            string.Format(Local(language, "{0} Fehler und {1} Warnungen.", "{0} errors and {1} warnings.", "{0} erreurs et {1} avertissements.", "Ошибок: {0}, предупреждений: {1}."), errors, warnings),
            Local(language, "Validierungsseite öffnen und kritische Fundstellen beheben.", "Open validation and resolve critical findings.", "Ouvrir la validation et corriger les erreurs.", "Откройте проверку и исправьте критические ошибки."),
            project.ProjectRoot, errors > 0);
    }

    private void ValidateBackupAndDestination(ProjectProfile project, string? language, ReleaseReadinessReport report)
    {
        string backupRoot = string.IsNullOrWhiteSpace(project.BackupRoot)
            ? Path.Combine(project.ProjectRoot, "07_Backups")
            : project.BackupRoot;
        FileInfo? backup = LatestFile(backupRoot, "*.zip");
        report.LatestBackupAt = backup?.LastWriteTime;
        bool recent = backup is not null && DateTime.Now - backup.LastWriteTime <= TimeSpan.FromDays(7);
        Add(report, backup is null ? "Warning" : recent ? "OK" : "Warning", "Safety",
            Local(language, "Aktuelles Backup", "Current backup", "Sauvegarde récente", "Актуальная резервная копия"),
            backup is null
                ? Local(language, "Es wurde kein Projektbackup gefunden.", "No project backup was found.", "Aucune sauvegarde trouvée.", "Резервная копия не найдена.")
                : string.Format(Local(language, "Letztes Backup: {0:g}", "Latest backup: {0:g}", "Dernière sauvegarde : {0:g}", "Последняя копия: {0:g}"), backup.LastWriteTime),
            Local(language, "Vor dem Release ein frisches Backup erstellen.", "Create a fresh backup before release.", "Créer une sauvegarde avant le release.", "Создайте свежую резервную копию перед релизом."),
            backup?.FullName ?? backupRoot, false);

        string releaseRoot = ResolveReleaseRoot(project);
        bool writable = CanWriteDirectory(releaseRoot);
        Add(report, writable ? "OK" : "Error", "Release",
            Local(language, "Release-Ziel", "Release destination", "Destination du release", "Папка релиза"),
            writable ? releaseRoot : Local(language, "Der Release-Ordner ist nicht beschreibbar.", "The release folder is not writable.", "Le dossier n’est pas accessible en écriture.", "Папка релиза недоступна для записи."),
            Local(language, "Berechtigungen oder Release-Pfad korrigieren.", "Correct permissions or the release path.", "Corriger les droits ou le chemin.", "Исправьте права или путь релиза."),
            releaseRoot, !writable);

        if (writable)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(releaseRoot)) ?? string.Empty;
                DriveInfo drive = new(root);
                long needed = Math.Max(512L * 1024L * 1024L, report.PackageBytes * 3L);
                bool enough = drive.IsReady && drive.AvailableFreeSpace >= needed;
                Add(report, enough ? "OK" : "Warning", "Release",
                    Local(language, "Freier Speicher", "Free disk space", "Espace disque libre", "Свободное место"),
                    drive.IsReady
                        ? $"{drive.AvailableFreeSpace / 1024d / 1024d / 1024d:N2} GB"
                        : Local(language, "Laufwerk nicht verfügbar.", "Drive unavailable.", "Lecteur indisponible.", "Диск недоступен."),
                    Local(language, "Mindestens das Dreifache der Paketgröße freihalten.", "Keep at least three times the package size free.", "Garder au moins trois fois la taille du paquet.", "Оставьте свободным минимум втрое больше размера пакета."),
                    releaseRoot, false);
            }
            catch { }
        }
    }

    private void ValidateAssets(ProjectProfile project, string? language, ReleaseReadinessReport report)
    {
        if (string.IsNullOrWhiteSpace(project.AssetRoot) || !Directory.Exists(project.AssetRoot))
        {
            Add(report, "Warning", "Assets",
                Local(language, "Asset-Ordner", "Asset folder", "Dossier des assets", "Папка ресурсов"),
                Local(language, "Asset-Ordner wurde nicht gefunden; die Abhängigkeitsprüfung wurde übersprungen.", "Asset folder not found; dependency analysis was skipped.", "Dossier introuvable ; analyse ignorée.", "Папка ресурсов не найдена; проверка пропущена."),
                Local(language, "Asset-Pfad prüfen.", "Check the asset path.", "Vérifier le chemin des assets.", "Проверьте путь ресурсов."),
                project.AssetRoot, false);
            return;
        }

        List<AssetItem> assets = _assetService.Scan(project.AssetRoot).ToList();
        if (assets.Count == 0)
        {
            Add(report, "Warning", "Assets",
                Local(language, "Asset-Inhalt", "Asset content", "Contenu des assets", "Содержимое ресурсов"),
                Local(language, "Keine unterstützten Asset-Dateien gefunden.", "No supported asset files were found.", "Aucun asset pris en charge.", "Поддерживаемые ресурсы не найдены."),
                Local(language, "Asset-Index und Exportpfad prüfen.", "Check the asset index and export path.", "Vérifier l’index et le chemin d’export.", "Проверьте индекс и путь экспорта."),
                project.AssetRoot, false);
            return;
        }

        AssetDependencyReport dependencies = _assetDependencies.Analyze(assets, project.AssetRoot, project.Name);
        report.AssetDependencyErrors = dependencies.ErrorCount;
        report.AssetDependencyWarnings = dependencies.WarningCount;
        Add(report, dependencies.ErrorCount > 0 ? "Error" : dependencies.WarningCount > 0 ? "Warning" : "OK", "Assets",
            Local(language, "Asset-Abhängigkeiten", "Asset dependencies", "Dépendances des assets", "Зависимости ресурсов"),
            string.Format(Local(language, "{0} Assets, {1} Fehler, {2} Warnungen.", "{0} assets, {1} errors, {2} warnings.", "{0} assets, {1} erreurs, {2} avertissements.", "Ресурсов: {0}, ошибок: {1}, предупреждений: {2}."), dependencies.ScannedAssetCount, dependencies.ErrorCount, dependencies.WarningCount),
            Local(language, "Asset-Abhängigkeitsbereich öffnen und fehlende Dateien beheben.", "Open asset dependencies and resolve missing files.", "Ouvrir les dépendances et corriger les fichiers manquants.", "Откройте зависимости ресурсов и исправьте отсутствующие файлы."),
            project.AssetRoot, dependencies.ErrorCount > 0);
    }

    private void ValidateMaps(ProjectProfile project, string? language, ReleaseReadinessReport report)
    {
        if (string.IsNullOrWhiteSpace(project.MapRoot) || !Directory.Exists(project.MapRoot))
        {
            Add(report, "Info", "Mapping",
                Local(language, "Mapping-Prüfung", "Mapping validation", "Validation du mapping", "Проверка карт"),
                Local(language, "Kein Kartenordner vorhanden; Mapping-Prüfung wurde übersprungen.", "No map folder is configured; mapping validation was skipped.", "Aucun dossier de carte ; validation ignorée.", "Папка карт не настроена; проверка пропущена."),
                Local(language, "Nur bei Mapping-Projekten erforderlich.", "Required only for mapping projects.", "Nécessaire uniquement pour les projets de mapping.", "Требуется только для проектов с картами."),
                project.MapRoot, false);
            return;
        }

        MapScanResult scan = _mapOverview.Scan(project.MapRoot);
        if (scan.Maps.Count == 0)
        {
            Add(report, "Info", "Mapping",
                Local(language, "Mapping-Inhalt", "Mapping content", "Contenu du mapping", "Содержимое карт"),
                Local(language, "Keine ADT-Karten gefunden.", "No ADT maps were found.", "Aucune carte ADT trouvée.", "Карты ADT не найдены."),
                Local(language, "Nur bei Mapping-Projekten relevant.", "Relevant only for mapping projects.", "Pertinent uniquement pour le mapping.", "Актуально только для проектов с картами."),
                project.MapRoot, false);
            return;
        }

        MapSetSummary selected = scan.Maps.OrderByDescending(map => map.OccupiedTileCount).First();
        MapValidationReport mapReport = _mapValidation.Validate(selected, project.MapId, project.WowVersion, project.Name);
        report.MapReadinessScore = mapReport.ReadinessScore;
        Add(report, mapReport.ErrorCount > 0 ? "Error" : mapReport.WarningCount > 0 ? "Warning" : "OK", "Mapping",
            Local(language, "Kartenfreigabe", "Map readiness", "Préparation de la carte", "Готовность карты"),
            string.Format(Local(language, "{0}: {1}% Readiness, {2} Fehler, {3} Warnungen.", "{0}: {1}% readiness, {2} errors, {3} warnings.", "{0} : {1}% de préparation, {2} erreurs, {3} avertissements.", "{0}: готовность {1}%, ошибок {2}, предупреждений {3}."), selected.MapName, mapReport.ReadinessScore, mapReport.ErrorCount, mapReport.WarningCount),
            Local(language, "Map Validation Center öffnen und kritische Punkte beheben.", "Open Map Validation Center and resolve critical findings.", "Ouvrir le Map Validation Center et corriger les erreurs.", "Откройте центр проверки карт и исправьте ошибки."),
            selected.DirectoryPath, mapReport.ErrorCount > 0);
    }

    private void ValidateTasks(ProjectProfile project, string? language, ReleaseReadinessReport report)
    {
        int openTasks = project.Tasks.Count(task => !task.IsDone);
        Add(report, openTasks == 0 ? "OK" : "Warning", "Workflow",
            Local(language, "Offene Aufgaben", "Open tasks", "Tâches ouvertes", "Открытые задачи"),
            openTasks == 0
                ? Local(language, "Alle Projektaufgaben sind abgeschlossen.", "All project tasks are complete.", "Toutes les tâches sont terminées.", "Все задачи проекта завершены.")
                : string.Format(Local(language, "{0} Aufgaben sind noch offen.", "{0} tasks are still open.", "{0} tâches restent ouvertes.", "Открытых задач: {0}."), openTasks),
            Local(language, "Offene Aufgaben prüfen oder bewusst in die Release Notes übernehmen.", "Review open tasks or document them in the release notes.", "Vérifier les tâches ou les documenter dans les notes.", "Проверьте задачи или укажите их в примечаниях."),
            project.ProjectRoot, false);
    }

    private static void FinalizeReport(ReleaseReadinessReport report)
    {
        report.BlockerCount = report.Items.Count(item => item.IsBlocker);
        report.ErrorCount = report.Items.Count(item => item.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        report.WarningCount = report.Items.Count(item => item.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase));
        report.InfoCount = report.Items.Count(item => item.Severity.Equals("Info", StringComparison.OrdinalIgnoreCase));
        report.OkCount = report.Items.Count(item => item.Severity.Equals("OK", StringComparison.OrdinalIgnoreCase));

        int score = 100 - report.BlockerCount * 18 - (report.ErrorCount - report.BlockerCount) * 12 - report.WarningCount * 4;
        report.ReadinessScore = Math.Clamp(score, 0, 100);
        report.ReadinessStatus = report.BlockerCount > 0
            ? "BLOCKED"
            : report.ErrorCount > 0
                ? "NOT READY"
                : report.WarningCount > 0
                    ? "REVIEW REQUIRED"
                    : "READY";

        report.Items = report.Items
            .OrderBy(item => SeverityRank(item.Severity))
            .ThenByDescending(item => item.IsBlocker)
            .ThenBy(item => item.Category)
            .ThenBy(item => item.Title)
            .ToList();
    }

    private static void Add(ReleaseReadinessReport report, string severity, string category, string title,
        string details, string suggestedAction, string path, bool blocker)
    {
        report.Items.Add(new ReleaseReadinessItem
        {
            Severity = severity,
            Category = category,
            Title = title,
            Details = details,
            SuggestedAction = suggestedAction,
            Path = path,
            IsBlocker = blocker
        });
    }

    private static IEnumerable<string> EnumerateFiles(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return [];
        try
        {
            return Directory.EnumerateFiles(root, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            }).ToList();
        }
        catch { return []; }
    }

    private static long SafeLength(string file)
    {
        try { return new FileInfo(file).Length; }
        catch { return 0; }
    }

    private static FileInfo? LatestFile(string root, string pattern)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
        try { return new DirectoryInfo(root).EnumerateFiles(pattern).OrderByDescending(file => file.LastWriteTime).FirstOrDefault(); }
        catch { return null; }
    }

    private static bool CanWriteDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            Directory.CreateDirectory(path);
            string probe = Path.Combine(path, $".projectx_write_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "PDS");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    private static string ResolveReleaseRoot(ProjectProfile project) =>
        string.IsNullOrWhiteSpace(project.ReleaseRoot)
            ? Path.Combine(project.ProjectRoot, "06_Releases")
            : project.ReleaseRoot;

    private static int SeverityRank(string severity) => severity.ToUpperInvariant() switch
    {
        "ERROR" => 0,
        "WARNING" => 1,
        "INFO" => 2,
        _ => 3
    };

    private static void Card(StringBuilder html, string title, int value, string suffix = "") =>
        html.AppendLine($"<div class=\"card\"><div class=\"muted\">{H(title)}</div><div class=\"number\">{value:N0}{H(suffix)}</div></div>");

    private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string Local(string? language, string de, string en, string fr, string ru) =>
        (language ?? "de").ToLowerInvariant() switch
        {
            "en" => en,
            "fr" => fr,
            "ru" => ru,
            _ => de
        };
}
