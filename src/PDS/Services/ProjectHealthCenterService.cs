using System.Net;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ProjectHealthCenterService
{
    private static readonly HashSet<string> SupportedAssetExtensions = new(
        StringComparer.OrdinalIgnoreCase)
    {
        ".adt", ".wdt", ".wmo", ".m2", ".skin", ".blp", ".dbc",
        ".db2", ".sql", ".lua", ".xml", ".mpq", ".png", ".dds"
    };

    public ProjectHealthCenterReport Analyze(
        AppConfig config,
        ProjectProfile project,
        bool previousSessionWasUnclean,
        bool recoverySnapshotAvailable,
        ProjectChangeBaselineInfo baseline,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        string language = Localization.Normalize(config.Language);
        List<ProjectHealthCenterItem> items = [];

        progress?.Report(Local(language,
            "Programmdaten und Projektpfade werden geprüft …",
            "Checking application data and project paths …",
            "Vérification des données et chemins du projet …",
            "Проверка данных приложения и путей проекта …"));

        cancellationToken.ThrowIfCancellationRequested();
        string appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PDS");

        Add(items, TestWritable(appDataRoot), "Application",
            Local(language, "Programmdaten", "Application data", "Données de l’application", "Данные приложения"),
            Local(language,
                "Konfiguration, Logs, Baselines und Wiederherstellung müssen beschreibbar sein.",
                "Configuration, logs, baselines and recovery data must be writable.",
                "La configuration, les journaux, baselines et données de récupération doivent être accessibles en écriture.",
                "Конфигурация, журналы, baseline и данные восстановления должны быть доступны для записи."),
            appDataRoot,
            Local(language, "Schreibrechte für den PDS-Datenordner prüfen.", "Check write permissions for the PDS data folder.", "Vérifier les droits d’écriture du dossier PDS.", "Проверить права записи для папки PDS."),
            errorPenalty: 14, warningPenalty: 5);

        Add(items, !string.IsNullOrWhiteSpace(project.Name), "Project",
            Local(language, "Projektname", "Project name", "Nom du projet", "Имя проекта"),
            Local(language, "Das aktive Projekt benötigt einen eindeutigen Namen.", "The active project needs a unique name.", "Le projet actif nécessite un nom unique.", "Активному проекту требуется уникальное имя."),
            project.Name,
            Local(language, "Projektprofil im Setup Wizard vervollständigen.", "Complete the project profile in the Setup Wizard.", "Compléter le profil dans l’assistant.", "Заполнить профиль проекта в мастере."),
            errorPenalty: 12, warningPenalty: 4);

        AddDirectory(items, project.ProjectRoot, "Project",
            Local(language, "Projektordner", "Project folder", "Dossier du projet", "Папка проекта"),
            required: true, autoFix: true, language, cancellationToken);

        AddWritableDirectory(items, project.ProjectRoot, "Project",
            Local(language, "Projekt-Schreibzugriff", "Project write access", "Écriture dans le projet", "Запись в проект"),
            language);

        progress?.Report(Local(language,
            "Projektstruktur wird analysiert …",
            "Analyzing project structure …",
            "Analyse de la structure du projet …",
            "Анализ структуры проекта …"));

        cancellationToken.ThrowIfCancellationRequested();
        AddDirectory(items, project.SourceRoot, "Structure", "01_Source", false, true, language, cancellationToken);
        AddDirectory(items, project.StagingRoot, "Structure", "02_Staging", false, true, language, cancellationToken);
        AddDirectory(items, project.DatabaseRoot, "Structure", "03_Database", false, true, language, cancellationToken);
        AddDirectory(items, project.DocumentationRoot, "Structure", "Documentation", false, true, language, cancellationToken);
        AddDirectory(items, project.AssetRoot, "Assets", Local(language, "Asset-Ordner", "Asset folder", "Dossier des assets", "Папка ресурсов"), false, true, language, cancellationToken);
        AddDirectory(items, project.MapRoot, "Mapping", Local(language, "Kartenordner", "Map folder", "Dossier des cartes", "Папка карт"), false, true, language, cancellationToken);
        AddDirectory(items, project.BackupRoot, "Safety", Local(language, "Backup-Ordner", "Backup folder", "Dossier des sauvegardes", "Папка резервных копий"), false, true, language, cancellationToken);
        AddDirectory(items, project.ReleaseRoot, "Release", Local(language, "Release-Ordner", "Release folder", "Dossier des releases", "Папка релизов"), false, true, language, cancellationToken);

        progress?.Report(Local(language,
            "Clients und Toolchain werden geprüft …",
            "Checking clients and toolchain …",
            "Vérification des clients et de la toolchain …",
            "Проверка клиентов и инструментов …"));

        cancellationToken.ThrowIfCancellationRequested();
        bool originalClient = IsWowClient(project.ClientRoot) || File.Exists(config.WowOriginalExe);
        Add(items, originalClient, "Clients",
            Local(language, "Original-Client", "Original client", "Client original", "Оригинальный клиент"),
            Local(language,
                "Ein unveränderter Referenzclient schützt vor versehentlichen Änderungen am Original.",
                "An unchanged reference client protects the original installation.",
                "Un client de référence non modifié protège l’installation originale.",
                "Неизменённый эталонный клиент защищает оригинальную установку."),
            FirstExisting(project.ClientRoot, config.WowOriginalExe),
            Local(language, "Original-Client im Setup Wizard auswählen.", "Select the original client in the Setup Wizard.", "Sélectionner le client original dans l’assistant.", "Выбрать оригинальный клиент в мастере."),
            errorPenalty: 8, warningPenalty: 4, falseMeansWarning: true);

        bool devClient = IsWowClient(project.DevClientRoot) || File.Exists(config.WowDevExe);
        Add(items, devClient, "Clients",
            Local(language, "Entwicklungsclient", "Development client", "Client de développement", "Клиент разработки"),
            Local(language,
                "Tests und Client-Patches sollten in einem getrennten Entwicklungsclient erfolgen.",
                "Tests and client patches should use a separate development client.",
                "Les tests et patchs client doivent utiliser un client de développement séparé.",
                "Тесты и клиентские патчи должны использовать отдельный клиент разработки."),
            FirstExisting(project.DevClientRoot, config.WowDevExe),
            Local(language, "Entwicklungsclient im Setup Wizard auswählen.", "Select a development client in the Setup Wizard.", "Sélectionner un client de développement.", "Выбрать клиент разработки."),
            errorPenalty: 12, warningPenalty: 5);

        Add(items, File.Exists(project.ListfilePath), "Data",
            "WoW Listfile",
            Local(language,
                "Eine aktuelle Listfile verbessert interne Dateipfade in Noggit, Exportern und Asset-Tools.",
                "A current listfile improves internal paths in Noggit, exporters and asset tools.",
                "Une listfile actuelle améliore les chemins internes dans Noggit et les outils.",
                "Актуальный listfile улучшает внутренние пути в Noggit и инструментах."),
            project.ListfilePath,
            Local(language, "Aktuelle wowdev-Listfile auswählen.", "Select a current wowdev listfile.", "Sélectionner une listfile wowdev actuelle.", "Выбрать актуальный wowdev listfile."),
            errorPenalty: 7, warningPenalty: 4, falseMeansWarning: true);

        bool mappingTool = File.Exists(config.NoggitRedExe) || File.Exists(config.Noggit3Exe);
        Add(items, mappingTool, "Toolchain",
            Local(language, "Mapping-Editor", "Mapping editor", "Éditeur de cartes", "Редактор карт"),
            Local(language, "Noggit Red oder Noggit 3 sollte für Kartenarbeit verfügbar sein.", "Noggit Red or Noggit 3 should be available for map work.", "Noggit Red ou Noggit 3 doit être disponible pour les cartes.", "Для работы с картами нужен Noggit Red или Noggit 3."),
            FirstExisting(config.NoggitRedExe, config.Noggit3Exe),
            Local(language, "Pfad in Quick Launch oder Einstellungen korrigieren.", "Correct the path in Quick Launch or Settings.", "Corriger le chemin dans Quick Launch ou Paramètres.", "Исправить путь в Quick Launch или настройках."),
            errorPenalty: 7, warningPenalty: 3, falseMeansWarning: true);

        bool storageNeedsMpq = project.ClientStorageMode.Equals("MPQ", StringComparison.OrdinalIgnoreCase);
        bool mpqAvailable = !storageNeedsMpq || File.Exists(config.MpqEditorExe);
        Add(items, mpqAvailable, "Toolchain",
            "MPQ Editor",
            Local(language, "Für MPQ-Projekte muss ein MPQ-Editor erreichbar sein.", "MPQ projects require an accessible MPQ editor.", "Les projets MPQ nécessitent un éditeur MPQ accessible.", "Для MPQ-проектов нужен доступный MPQ-редактор."),
            config.MpqEditorExe,
            Local(language, "MPQ-Editor-Pfad in den Einstellungen korrigieren.", "Correct the MPQ editor path in Settings.", "Corriger le chemin de l’éditeur MPQ.", "Исправить путь к MPQ-редактору."),
            errorPenalty: 9, warningPenalty: 4,
            falseMeansWarning: !storageNeedsMpq);

        bool serverProject = !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase) &&
                             !project.CoreType.Contains("Client-only", StringComparison.OrdinalIgnoreCase);
        bool coreAvailable = !serverProject || Directory.Exists(project.CoreRoot) || File.Exists(config.TrinityBuildScript);
        Add(items, coreAvailable, "Server",
            Local(language, "Server-Core", "Server core", "Core serveur", "Серверное ядро"),
            Local(language, "Serverprojekte benötigen einen Core-Ordner oder ein Build-Skript.", "Server projects need a core folder or build script.", "Les projets serveur nécessitent un dossier core ou un script de build.", "Серверным проектам нужна папка ядра или build-скрипт."),
            FirstExisting(project.CoreRoot, config.TrinityBuildScript),
            Local(language, "Core-Pfad im Setup Wizard festlegen.", "Set the core path in the Setup Wizard.", "Définir le chemin du core dans l’assistant.", "Указать путь ядра в мастере."),
            errorPenalty: 10, warningPenalty: 4,
            falseMeansWarning: !serverProject);

        progress?.Report(Local(language,
            "Assets und Mapping-Daten werden gezählt …",
            "Counting assets and mapping data …",
            "Comptage des assets et données de mapping …",
            "Подсчёт ресурсов и данных карт …"));

        cancellationToken.ThrowIfCancellationRequested();
        int assetCount = CountFiles(project.AssetRoot, SupportedAssetExtensions, 100_000, cancellationToken);
        Add(items, assetCount > 0, "Assets",
            Local(language, "Asset-Inhalt", "Asset content", "Contenu des assets", "Содержимое ресурсов"),
            assetCount > 0
                ? Local(language, $"{assetCount:N0} unterstützte Asset-Dateien wurden gefunden.", $"{assetCount:N0} supported asset files were found.", $"{assetCount:N0} fichiers d’assets pris en charge trouvés.", $"Найдено поддерживаемых файлов ресурсов: {assetCount:N0}.")
                : Local(language, "Im Asset-Ordner wurden keine unterstützten Dateien gefunden.", "No supported files were found in the asset folder.", "Aucun fichier pris en charge dans le dossier des assets.", "В папке ресурсов нет поддерживаемых файлов."),
            project.AssetRoot,
            Local(language, "Assets exportieren oder einen anderen Asset-Ordner auswählen.", "Export assets or select another asset folder.", "Exporter des assets ou sélectionner un autre dossier.", "Экспортировать ресурсы или выбрать другую папку."),
            errorPenalty: 8, warningPenalty: 4, falseMeansWarning: true);

        int adtCount = CountFiles(project.MapRoot, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".adt" }, 100_000, cancellationToken);
        int wdtCount = CountFiles(project.MapRoot, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".wdt" }, 10_000, cancellationToken);
        bool mapDataAvailable = adtCount > 0 || wdtCount > 0;
        Add(items, mapDataAvailable, "Mapping",
            Local(language, "Kartendaten", "Map data", "Données de carte", "Данные карт"),
            mapDataAvailable
                ? Local(language, $"{adtCount:N0} ADT und {wdtCount:N0} WDT wurden gefunden.", $"Found {adtCount:N0} ADT and {wdtCount:N0} WDT files.", $"{adtCount:N0} ADT et {wdtCount:N0} WDT trouvés.", $"Найдено ADT: {adtCount:N0}, WDT: {wdtCount:N0}.")
                : Local(language, "Im Kartenordner wurden noch keine ADT- oder WDT-Dateien erkannt.", "No ADT or WDT files were detected in the map folder.", "Aucun fichier ADT ou WDT détecté.", "В папке карт нет ADT или WDT."),
            project.MapRoot,
            Local(language, "Kartenordner prüfen oder Karten mit Noggit exportieren.", "Check the map folder or export maps with Noggit.", "Vérifier le dossier ou exporter les cartes avec Noggit.", "Проверить папку карт или экспортировать карты через Noggit."),
            errorPenalty: 8, warningPenalty: 3, falseMeansWarning: true);

        progress?.Report(Local(language,
            "Sicherheits-, Backup- und Release-Status werden geprüft …",
            "Checking safety, backup and release status …",
            "Vérification de la sécurité, des sauvegardes et releases …",
            "Проверка безопасности, резервных копий и релизов …"));

        cancellationToken.ThrowIfCancellationRequested();
        Add(items, config.AutoSaveEnabled, "Safety",
            Local(language, "Autosave", "Autosave", "Sauvegarde automatique", "Автосохранение"),
            config.AutoSaveEnabled
                ? Local(language, $"Autosave ist aktiv und speichert alle {config.AutoSaveIntervalSeconds} Sekunden.", $"Autosave is active every {config.AutoSaveIntervalSeconds} seconds.", $"La sauvegarde auto est active toutes les {config.AutoSaveIntervalSeconds} secondes.", $"Автосохранение активно каждые {config.AutoSaveIntervalSeconds} секунд.")
                : Local(language, "Autosave ist deaktiviert.", "Autosave is disabled.", "La sauvegarde automatique est désactivée.", "Автосохранение отключено."),
            string.Empty,
            Local(language, "Autosave im Stabilitätszentrum aktivieren.", "Enable Autosave in the Stability Center.", "Activer la sauvegarde auto dans le centre de stabilité.", "Включить автосохранение в центре стабильности."),
            errorPenalty: 6, warningPenalty: 4, falseMeansWarning: true);

        bool sessionHealthy = !previousSessionWasUnclean || recoverySnapshotAvailable;
        Add(items, sessionHealthy, "Safety",
            Local(language, "Sitzung & Wiederherstellung", "Session & recovery", "Session et récupération", "Сессия и восстановление"),
            previousSessionWasUnclean
                ? Local(language, recoverySnapshotAvailable ? "Die letzte Sitzung war unsauber, aber ein Wiederherstellungspunkt ist vorhanden." : "Die letzte Sitzung war unsauber und es fehlt ein Wiederherstellungspunkt.", recoverySnapshotAvailable ? "The previous session was unclean, but a recovery snapshot exists." : "The previous session was unclean and no recovery snapshot exists.", recoverySnapshotAvailable ? "La session précédente était incorrecte, mais un point de récupération existe." : "La session précédente était incorrecte sans point de récupération.", recoverySnapshotAvailable ? "Предыдущая сессия завершилась некорректно, но снимок восстановления есть." : "Предыдущая сессия завершилась некорректно и снимка восстановления нет.")
                : Local(language, "Die letzte Sitzung wurde sauber beendet.", "The previous session closed cleanly.", "La session précédente s’est terminée correctement.", "Предыдущая сессия завершилась корректно."),
            string.Empty,
            Local(language, "Wiederherstellungspunkt im Stabilitätszentrum erstellen.", "Create a recovery snapshot in the Stability Center.", "Créer un point de récupération.", "Создать точку восстановления."),
            errorPenalty: 8, warningPenalty: 3,
            falseMeansWarning: recoverySnapshotAvailable);

        DateTime? newestBackup = NewestFileTimestamp(project.BackupRoot, cancellationToken);
        bool backupFresh = newestBackup.HasValue && DateTime.Now - newestBackup.Value <= TimeSpan.FromDays(7);
        Add(items, backupFresh, "Safety",
            Local(language, "Aktuelles Backup", "Current backup", "Sauvegarde récente", "Актуальная резервная копия"),
            newestBackup.HasValue
                ? Local(language, $"Neuestes Backup: {newestBackup.Value:g}.", $"Latest backup: {newestBackup.Value:g}.", $"Dernière sauvegarde : {newestBackup.Value:g}.", $"Последняя резервная копия: {newestBackup.Value:g}.")
                : Local(language, "Es wurde noch kein Backup gefunden.", "No backup has been found yet.", "Aucune sauvegarde trouvée.", "Резервная копия не найдена."),
            project.BackupRoot,
            Local(language, "Vor größeren Änderungen ein neues Backup erstellen.", "Create a new backup before major changes.", "Créer une sauvegarde avant de grandes modifications.", "Создать резервную копию перед крупными изменениями."),
            errorPenalty: 7, warningPenalty: 4, falseMeansWarning: true);

        bool validationFresh = project.LastValidationAt.HasValue && DateTime.Now - project.LastValidationAt.Value <= TimeSpan.FromDays(7);
        Add(items, validationFresh, "Quality",
            Local(language, "Projektvalidierung", "Project validation", "Validation du projet", "Проверка проекта"),
            validationFresh
                ? Local(language, $"Letzte vollständige Prüfung: {project.LastValidationAt:g}.", $"Last full validation: {project.LastValidationAt:g}.", $"Dernière validation complète : {project.LastValidationAt:g}.", $"Последняя полная проверка: {project.LastValidationAt:g}.")
                : Local(language, "Die vollständige Prüfung fehlt oder ist älter als sieben Tage.", "The full validation is missing or older than seven days.", "La validation complète manque ou date de plus de sept jours.", "Полная проверка отсутствует или старше семи дней."),
            project.ProjectRoot,
            Local(language, "Im Modding Hub die vollständige Validierung ausführen.", "Run full validation in the Modding Hub.", "Exécuter la validation complète dans le Modding Hub.", "Запустить полную проверку в Modding Hub."),
            errorPenalty: 8, warningPenalty: 4, falseMeansWarning: true);

        bool baselineFresh = baseline.Exists && baseline.CreatedAt.HasValue && DateTime.Now - baseline.CreatedAt.Value <= TimeSpan.FromDays(30);
        Add(items, baselineFresh, "Changes",
            Local(language, "Change-Tracker-Baseline", "Change Tracker baseline", "Baseline du Change Tracker", "Baseline Change Tracker"),
            baseline.Exists
                ? Local(language, $"Baseline mit {baseline.FileCount:N0} Dateien vom {baseline.CreatedAt:g}.", $"Baseline with {baseline.FileCount:N0} files from {baseline.CreatedAt:g}.", $"Baseline de {baseline.FileCount:N0} fichiers du {baseline.CreatedAt:g}.", $"Baseline: {baseline.FileCount:N0} файлов, дата {baseline.CreatedAt:g}.")
                : Local(language, "Für dieses Projekt existiert noch keine Baseline.", "No baseline exists for this project.", "Aucune baseline pour ce projet.", "Для проекта нет baseline."),
            baseline.SnapshotPath,
            Local(language, "Im Change Tracker eine neue Baseline erstellen.", "Create a new baseline in the Change Tracker.", "Créer une nouvelle baseline dans le Change Tracker.", "Создать новую baseline в Change Tracker."),
            errorPenalty: 6, warningPenalty: 3, falseMeansWarning: true);

        int openTasks = project.Tasks.Count(task => !task.IsDone);
        Add(items, openTasks == 0, "Workflow",
            Local(language, "Offene Aufgaben", "Open tasks", "Tâches ouvertes", "Открытые задачи"),
            openTasks == 0
                ? Local(language, "Alle Projektaufgaben sind abgeschlossen.", "All project tasks are complete.", "Toutes les tâches sont terminées.", "Все задачи проекта завершены.")
                : Local(language, $"{openTasks:N0} Projektaufgaben sind noch offen.", $"{openTasks:N0} project tasks are still open.", $"{openTasks:N0} tâches restent ouvertes.", $"Открытых задач: {openTasks:N0}."),
            string.Empty,
            Local(language, "Aufgaben prüfen und vor dem Release abschließen.", "Review and complete tasks before release.", "Vérifier et terminer les tâches avant la release.", "Проверить и завершить задачи перед релизом."),
            errorPenalty: 5, warningPenalty: 2, falseMeansWarning: true);

        AddDiskSpace(items, project.ProjectRoot, language);
        AddWritableDirectory(items, project.ReleaseRoot, "Release",
            Local(language, "Release-Schreibzugriff", "Release write access", "Écriture des releases", "Запись релизов"),
            language);

        ProjectHealthCenterReport report = BuildReport(project, baseline, items);
        progress?.Report(Local(language, "Gesundheitsanalyse abgeschlossen.", "Health analysis completed.", "Analyse de santé terminée.", "Анализ состояния завершён."));
        return report;
    }

    public void ExportJson(ProjectHealthCenterReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        File.WriteAllText(destination, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
    }

    public void ExportHtml(ProjectHealthCenterReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        StringBuilder html = new();
        html.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        html.AppendLine("<title>PDS Health Center</title><style>body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:0;padding:28px}h1,h2{color:#91ff46}.muted{color:#819286}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:10px;margin:20px 0}.card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}.num{font-size:27px;color:#9cff43;font-weight:650}table{width:100%;border-collapse:collapse;background:#030806}th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}th{background:#07150a;color:#91ff46}.error{color:#ff806f}.warning{color:#f0d05c}.ok{color:#91ff46}.info{color:#74ddf5}code{color:#74ddf5;word-break:break-all}</style></head><body>");
        html.AppendLine($"<h1>PDS Health Center</h1><div class=\"muted\">{H(report.ProjectName)} · WoW {H(report.WowVersion)} · {H(report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"))}</div><div class=\"muted\"><code>{H(report.ProjectRoot)}</code></div>");
        html.AppendLine("<div class=\"cards\">");
        Card(html, "Score", report.Score + "%"); Card(html, "Status", report.Status); Card(html, "Errors", report.ErrorCount); Card(html, "Warnings", report.WarningCount); Card(html, "Actions", report.ActionCount); Card(html, "Auto fixes", report.AutoFixCount);
        html.AppendLine("</div><h2>Categories</h2><table><thead><tr><th>Category</th><th>Score</th><th>Errors</th><th>Warnings</th><th>OK</th></tr></thead><tbody>");
        foreach (ProjectHealthCategorySummary category in report.Categories)
            html.AppendLine($"<tr><td>{H(category.Category)}</td><td>{category.Score}%</td><td>{category.ErrorCount}</td><td>{category.WarningCount}</td><td>{category.OkCount}</td></tr>");
        html.AppendLine("</tbody></table><h2>Checks</h2><table><thead><tr><th>Severity</th><th>Category</th><th>Check</th><th>Details</th><th>Recommended action</th><th>Path</th></tr></thead><tbody>");
        foreach (ProjectHealthCenterItem item in report.Items)
            html.AppendLine($"<tr><td class=\"{H(item.Severity.ToLowerInvariant())}\">{H(item.Severity)}</td><td>{H(item.Category)}</td><td>{H(item.Title)}</td><td>{H(item.Details)}</td><td>{H(item.SuggestedAction)}</td><td><code>{H(item.Path)}</code></td></tr>");
        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private static ProjectHealthCenterReport BuildReport(ProjectProfile project, ProjectChangeBaselineInfo baseline, List<ProjectHealthCenterItem> items)
    {
        int score = Math.Max(0, 100 - items.Sum(item => item.Penalty));
        List<ProjectHealthCategorySummary> categories = items
            .GroupBy(item => item.Category)
            .Select(group => new ProjectHealthCategorySummary
            {
                Category = group.Key,
                ErrorCount = group.Count(item => item.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase)),
                WarningCount = group.Count(item => item.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase)),
                OkCount = group.Count(item => item.Severity.Equals("OK", StringComparison.OrdinalIgnoreCase)),
                Score = Math.Max(0, 100 - group.Sum(item => item.Penalty) * 4)
            })
            .OrderBy(category => category.ErrorCount > 0 ? 0 : category.WarningCount > 0 ? 1 : 2)
            .ThenBy(category => category.Category)
            .ToList();

        int errors = items.Count(item => item.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        int warnings = items.Count(item => item.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase));
        string status = score >= 90 && errors == 0 ? "HEALTHY" : score >= 75 && errors == 0 ? "REVIEW" : score >= 50 ? "AT RISK" : "CRITICAL";

        return new ProjectHealthCenterReport
        {
            ProjectName = project.Name,
            WowVersion = project.WowVersion,
            ProjectRoot = project.ProjectRoot,
            GeneratedAt = DateTime.Now,
            Score = score,
            Status = status,
            ErrorCount = errors,
            WarningCount = warnings,
            InfoCount = items.Count(item => item.Severity.Equals("Info", StringComparison.OrdinalIgnoreCase)),
            OkCount = items.Count(item => item.Severity.Equals("OK", StringComparison.OrdinalIgnoreCase)),
            ActionCount = errors + warnings,
            AutoFixCount = items.Count(item => item.CanAutoFix && !item.Severity.Equals("OK", StringComparison.OrdinalIgnoreCase)),
            CategoryCount = categories.Count,
            ReadyCategoryCount = categories.Count(category => category.ErrorCount == 0 && category.WarningCount == 0),
            BaselineCreatedAt = baseline.CreatedAt,
            Items = items.OrderBy(item => SeverityRank(item.Severity)).ThenBy(item => item.Category).ThenBy(item => item.Title).ToList(),
            Categories = categories
        };
    }

    private static void AddDirectory(List<ProjectHealthCenterItem> items, string path, string category, string title, bool required, bool autoFix, string language, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool exists = !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);
        Add(items, exists, category, title,
            exists
                ? Local(language, "Ordner ist vorhanden.", "Folder exists.", "Le dossier existe.", "Папка существует.")
                : Local(language, "Ordner fehlt oder ist nicht konfiguriert.", "Folder is missing or not configured.", "Le dossier manque ou n’est pas configuré.", "Папка отсутствует или не настроена."),
            path,
            Local(language, "Fehlenden Ordner erstellen oder Pfad im Setup Wizard korrigieren.", "Create the missing folder or correct the path in the Setup Wizard.", "Créer le dossier manquant ou corriger le chemin.", "Создать папку или исправить путь в мастере."),
            errorPenalty: required ? 10 : 6,
            warningPenalty: required ? 5 : 3,
            falseMeansWarning: !required,
            canAutoFix: autoFix && !string.IsNullOrWhiteSpace(path),
            fixKind: "CreateDirectory");
    }

    private static void AddWritableDirectory(List<ProjectHealthCenterItem> items, string path, string category, string title, string language)
    {
        bool writable = !string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && TestWritable(path);
        Add(items, writable, category, title,
            Local(language, "PDS muss in diesem Ordner Dateien erstellen können.", "PDS must be able to create files in this folder.", "PDS doit pouvoir créer des fichiers dans ce dossier.", "PDS должен иметь возможность создавать файлы в этой папке."),
            path,
            Local(language, "Schreibrechte und Laufwerksstatus prüfen.", "Check write permissions and drive status.", "Vérifier les droits d’écriture et le lecteur.", "Проверить права записи и состояние диска."),
            errorPenalty: 10, warningPenalty: 4,
            falseMeansWarning: string.IsNullOrWhiteSpace(path) || !Directory.Exists(path));
    }

    private static void AddDiskSpace(List<ProjectHealthCenterItem> items, string projectRoot, string language)
    {
        try
        {
            string? root = Path.GetPathRoot(projectRoot);
            if (string.IsNullOrWhiteSpace(root)) return;
            DriveInfo drive = new(root);
            long freeGiB = drive.AvailableFreeSpace / 1024 / 1024 / 1024;
            bool healthy = freeGiB >= 10;
            Add(items, healthy, "System",
                Local(language, "Freier Speicher", "Free disk space", "Espace disque libre", "Свободное место"),
                Local(language, $"Auf {root} sind {freeGiB:N0} GiB frei.", $"{freeGiB:N0} GiB are free on {root}.", $"{freeGiB:N0} Gio libres sur {root}.", $"Свободно {freeGiB:N0} ГиБ на {root}."),
                root,
                Local(language, "Mindestens 10 GiB für Exporte, Backups und Releases freihalten.", "Keep at least 10 GiB free for exports, backups and releases.", "Conserver au moins 10 Gio libres pour les exports et sauvegardes.", "Оставить минимум 10 ГиБ для экспорта и резервных копий."),
                errorPenalty: freeGiB < 2 ? 12 : 6,
                warningPenalty: 4,
                falseMeansWarning: freeGiB >= 2);
        }
        catch
        {
            // Drive information is optional when the path is unavailable.
        }
    }

    private static void Add(List<ProjectHealthCenterItem> items, bool passed, string category, string title, string details, string path, string suggestedAction, int errorPenalty, int warningPenalty, bool falseMeansWarning = false, bool canAutoFix = false, string fixKind = "")
    {
        string severity = passed ? "OK" : falseMeansWarning ? "Warning" : "Error";
        int penalty = passed ? 0 : falseMeansWarning ? warningPenalty : errorPenalty;
        items.Add(new ProjectHealthCenterItem
        {
            Severity = severity,
            Category = category,
            Title = title,
            Details = details,
            Path = path ?? string.Empty,
            SuggestedAction = passed ? string.Empty : suggestedAction,
            CanAutoFix = !passed && canAutoFix,
            FixKind = !passed ? fixKind : string.Empty,
            Penalty = penalty
        });
    }

    private static bool IsWowClient(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return false;
        return File.Exists(Path.Combine(path, "Wow.exe")) ||
               File.Exists(Path.Combine(path, "Wow-64.exe")) ||
               Directory.EnumerateFiles(path, "Wow*.exe", SearchOption.TopDirectoryOnly).Any();
    }

    private static string FirstExisting(params string[] paths)
    {
        foreach (string path in paths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            if (File.Exists(path) || Directory.Exists(path)) return path;
        }
        return paths.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path)) ?? string.Empty;
    }

    private static int CountFiles(string root, IReadOnlySet<string> extensions, int maximum, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return 0;
        EnumerationOptions options = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        int count = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();
                if (!extensions.Contains(Path.GetExtension(file))) continue;
                if (++count >= maximum) break;
            }
        }
        catch { }
        return count;
    }

    private static DateTime? NewestFileTimestamp(string root, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
        EnumerationOptions options = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        DateTime? newest = null;
        int scanned = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();
                DateTime time = File.GetLastWriteTime(file);
                if (!newest.HasValue || time > newest.Value) newest = time;
                if (++scanned >= 50_000) break;
            }
        }
        catch { }
        return newest;
    }

    private static bool TestWritable(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            string test = Path.Combine(path, $".projectx_write_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(test, "PDS");
            File.Delete(test);
            return true;
        }
        catch { return false; }
    }

    private static int SeverityRank(string severity) => severity.ToUpperInvariant() switch { "ERROR" => 0, "WARNING" => 1, "INFO" => 2, _ => 3 };
    private static void Card(StringBuilder html, string title, object value) => html.AppendLine($"<div class=\"card\"><div class=\"muted\">{H(title)}</div><div class=\"num\">{H(value?.ToString())}</div></div>");
    private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    private static string Local(string language, string de, string en, string fr, string ru) => Localization.Normalize(language) switch { "en" => en, "fr" => fr, "ru" => ru, _ => de };
}
