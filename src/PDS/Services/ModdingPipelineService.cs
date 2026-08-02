using System.Net;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ModdingPipelineService
{
    private readonly ProjectValidationService _validation = new();
    private readonly AssetService _assets = new();
    private readonly AssetDependencyService _dependencies = new();
    private readonly MapOverviewService _maps = new();
    private readonly MapValidationService _mapValidation = new();
    private readonly ProjectChangeTrackerService _changes = new();

    public ModdingPipelineReport Analyze(
        ProjectProfile project,
        AppConfig config,
        string language,
        IProgress<ModdingPipelineProgress>? progress,
        CancellationToken cancellationToken)
    {
        const int total = 9;
        ModdingPipelineReport report = new()
        {
            ProjectName = project.Name,
            WowVersion = project.WowVersion,
            ProjectRoot = project.ProjectRoot,
            GeneratedAt = DateTime.Now
        };

        void Step(int number, string stage, string message)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ModdingPipelineProgress
            {
                Current = number,
                Total = total,
                Stage = stage,
                Message = message
            });
        }

        Step(1, L(language, "Projektstruktur", "Project structure", "Structure du projet", "Структура проекта"), L(language, "Ordner, Manifest und Schreibzugriff werden geprüft …", "Checking folders, manifest and write access …", "Vérification des dossiers, du manifeste et de l’accès …", "Проверка папок, манифеста и доступа …"));
        report.Stages.Add(CheckStructure(project, config, language));

        Step(2, L(language, "Toolchain", "Toolchain", "Chaîne d’outils", "Инструменты"), L(language, "Modding-Werkzeuge und Clients werden geprüft …", "Checking modding tools and clients …", "Vérification des outils et clients …", "Проверка инструментов и клиентов …"));
        report.Stages.Add(CheckToolchain(project, config, language));

        Step(3, L(language, "Quellen und Exporte", "Sources and exports", "Sources et exports", "Исходники и экспорт"), L(language, "Quell- und Exportdateien werden gezählt …", "Counting source and export files …", "Comptage des fichiers source et export …", "Подсчёт исходных и экспортированных файлов …"));
        report.Stages.Add(CheckSources(project, language));

        Step(4, L(language, "Assets", "Assets", "Assets", "Ресурсы"), L(language, "Asset-Index und Abhängigkeiten werden analysiert …", "Analyzing asset index and dependencies …", "Analyse de l’index et des dépendances …", "Анализ индекса и зависимостей ресурсов …"));
        ModdingPipelineStage assetStage = CheckAssets(project, language, report);
        report.Stages.Add(assetStage);

        Step(5, L(language, "Mapping", "Mapping", "Mapping", "Карты"), L(language, "ADT/WDT-Kartenstruktur wird geprüft …", "Checking ADT/WDT map structure …", "Vérification de la structure ADT/WDT …", "Проверка структуры ADT/WDT …"));
        ModdingPipelineStage mapStage = CheckMapping(project, language, report);
        report.Stages.Add(mapStage);

        Step(6, L(language, "Datenbank", "Database", "Base de données", "База данных"), L(language, "SQL- und Core-Bedarf wird geprüft …", "Checking SQL and core requirements …", "Vérification SQL et core …", "Проверка SQL и ядра …"));
        report.Stages.Add(CheckDatabase(project, language));

        Step(7, L(language, "Änderungsverfolgung", "Change tracking", "Suivi des changements", "Отслеживание изменений"), L(language, "Baseline und Projektänderungen werden geprüft …", "Checking baseline and project changes …", "Vérification de la baseline et des changements …", "Проверка baseline и изменений …"));
        report.Stages.Add(CheckChanges(project, language));

        Step(8, L(language, "Sicherung", "Backup", "Sauvegarde", "Резервная копия"), L(language, "Aktualität der Sicherungen wird geprüft …", "Checking backup freshness …", "Vérification de la fraîcheur des sauvegardes …", "Проверка актуальности резервных копий …"));
        report.Stages.Add(CheckBackup(project, language));

        Step(9, L(language, "Patch und Release", "Patch and release", "Patch et release", "Патч и релиз"), L(language, "Staging, Patch und Release-Ziel werden geprüft …", "Checking staging, patch and release targets …", "Vérification du staging, du patch et de la release …", "Проверка staging, патча и релиза …"));
        report.Stages.Add(CheckRelease(project, language, report.Stages));

        report.ReadyCount = report.Stages.Count(stage => stage.Status == "Ready");
        report.WarningCount = report.Stages.Count(stage => stage.Status == "Warning");
        report.BlockedCount = report.Stages.Count(stage => stage.Status == "Blocked");
        report.ReadinessScore = report.Stages.Count == 0
            ? 0
            : (int)Math.Round(report.Stages.Average(stage => stage.Score));

        progress?.Report(new ModdingPipelineProgress
        {
            Current = total,
            Total = total,
            Stage = L(language, "Abgeschlossen", "Completed", "Terminé", "Завершено"),
            Message = L(language, "Pipeline-Analyse abgeschlossen.", "Pipeline analysis completed.", "Analyse de la pipeline terminée.", "Анализ pipeline завершён.")
        });

        return report;
    }

    public IReadOnlyList<string> ApplySafePreparation(ProjectProfile project)
    {
        List<string> created = [];
        foreach (string path in RequiredDirectories(project))
        {
            if (string.IsNullOrWhiteSpace(path) || Directory.Exists(path))
                continue;

            Directory.CreateDirectory(path);
            created.Add(path);
        }

        string reportRoot = Path.Combine(
            string.IsNullOrWhiteSpace(project.DocumentationRoot)
                ? project.ProjectRoot
                : project.DocumentationRoot,
            "Reports",
            "Pipeline");

        if (!Directory.Exists(reportRoot))
        {
            Directory.CreateDirectory(reportRoot);
            created.Add(reportRoot);
        }

        return created;
    }

    public void ExportJson(ModdingPipelineReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        File.WriteAllText(destination, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
    }

    public void ExportHtml(ModdingPipelineReport report, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        StringBuilder html = new();
        html.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>PDS Modding Pipeline</title>");
        html.AppendLine("<style>body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:28px}h1,h2{color:#91ff46}.muted{color:#829488}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(145px,1fr));gap:10px;margin:20px 0}.card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}.n{font-size:27px;color:#91ff46;font-weight:600}table{width:100%;border-collapse:collapse;background:#030806}th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}th{color:#91ff46;background:#07150a}.Ready{color:#91ff46}.Warning{color:#f0d05c}.Blocked{color:#ff806f}code{color:#74ddf5;word-break:break-all}</style></head><body>");
        html.AppendLine($"<h1>PDS Modding Pipeline</h1><div class=\"muted\">{H(report.ProjectName)} · WoW {H(report.WowVersion)} · {report.GeneratedAt:yyyy-MM-dd HH:mm}</div><div class=\"muted\"><code>{H(report.ProjectRoot)}</code></div>");
        html.AppendLine("<div class=\"cards\">");
        Card(html, "Readiness", report.ReadinessScore + "%");
        Card(html, "Ready", report.ReadyCount.ToString());
        Card(html, "Warnings", report.WarningCount.ToString());
        Card(html, "Blockers", report.BlockedCount.ToString());
        Card(html, "Assets", report.AssetCount.ToString("N0"));
        Card(html, "Map readiness", report.MapReadinessScore + "%");
        html.AppendLine("</div><table><thead><tr><th>#</th><th>Status</th><th>Stage</th><th>Score</th><th>Summary</th><th>Details</th><th>Next step</th><th>Path</th></tr></thead><tbody>");
        foreach (ModdingPipelineStage stage in report.Stages)
            html.AppendLine($"<tr><td>{stage.Order}</td><td class=\"{H(stage.Status)}\">{H(stage.Status)}</td><td>{H(stage.Title)}</td><td>{stage.Score}%</td><td>{H(stage.Summary)}</td><td>{H(stage.Details)}</td><td>{H(stage.SuggestedAction)}</td><td><code>{H(stage.PrimaryPath)}</code></td></tr>");
        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private ModdingPipelineStage CheckStructure(ProjectProfile project, AppConfig config, string language)
    {
        IReadOnlyList<ValidationIssue> issues = _validation.Validate(project, config, language);
        List<ValidationIssue> structural = issues.Where(issue => issue.Category is "Project" or "Structure" or "Metadata").ToList();
        int errors = structural.Count(issue => issue.Severity == "Error");
        int warnings = structural.Count(issue => issue.Severity == "Warning");
        int missing = RequiredDirectories(project).Count(path => !string.IsNullOrWhiteSpace(path) && !Directory.Exists(path));
        string status = errors > 0 ? "Blocked" : warnings > 0 || missing > 0 ? "Warning" : "Ready";
        return Stage(1, "structure", L(language,"Projektstruktur","Project structure","Structure du projet","Структура проекта"), L(language,"Ordner, Manifest und Schreibzugriff","Folders, manifest and write access","Dossiers, manifeste et accès","Папки, манифест и доступ"), status,
            L(language,$"{missing} fehlende Ordner, {errors} Fehler, {warnings} Warnungen",$"{missing} missing folders, {errors} errors, {warnings} warnings",$"{missing} dossiers manquants, {errors} erreurs, {warnings} avertissements",$"Нет папок: {missing}, ошибок: {errors}, предупреждений: {warnings}"),
            string.Join(Environment.NewLine, structural.Take(8).Select(issue => $"{issue.Icon} {issue.Title}: {issue.Details}")),
            status == "Ready" ? L(language,"Keine Aktion erforderlich.","No action required.","Aucune action requise.","Действия не требуются.") : L(language,"Sichere Vorbereitung ausführen oder den Setup Wizard öffnen.","Run safe preparation or open the Setup Wizard.","Exécuter la préparation sûre ou ouvrir l’assistant.","Запустите безопасную подготовку или мастер настройки."),
            project.ProjectRoot, errors, warnings, missing > 0);
    }

    private static ModdingPipelineStage CheckToolchain(ProjectProfile project, AppConfig config, string language)
    {
        List<(string Name,string Path,bool Required)> tools =
        [
            ("Development client", config.WowDevExe, true),
            ("Noggit Red", config.NoggitRedExe, false),
            ("Noggit 3", config.Noggit3Exe, false),
            ("wow.export", FindWowExport(config.WorkspaceRoot), false),
            ("MPQ Editor", config.MpqEditorExe, project.ClientStorageMode.Equals("MPQ", StringComparison.OrdinalIgnoreCase)),
            ("Blender", config.BlenderExe, false),
            ("Core build", config.TrinityBuildScript, !project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase))
        ];
        int missingRequired = tools.Count(tool => tool.Required && !File.Exists(tool.Path));
        int ready = tools.Count(tool => File.Exists(tool.Path));
        int optionalMissing = tools.Count - ready - missingRequired;
        string status = missingRequired > 0 ? "Blocked" : ready < 2 ? "Warning" : "Ready";
        return Stage(2,"toolchain",L(language,"Toolchain","Toolchain","Chaîne d’outils","Инструменты"),L(language,"Clients, Editoren und Konverter","Clients, editors and converters","Clients, éditeurs et convertisseurs","Клиенты, редакторы и конвертеры"),status,
            L(language,$"{ready}/{tools.Count} Werkzeuge gefunden",$"{ready}/{tools.Count} tools found",$"{ready}/{tools.Count} outils trouvés",$"Найдено инструментов: {ready}/{tools.Count}"),
            string.Join(Environment.NewLine, tools.Select(tool => $"{(File.Exists(tool.Path) ? "✓" : tool.Required ? "✕" : "!")} {tool.Name}: {tool.Path}")),
            status == "Ready" ? L(language,"Toolchain ist einsatzbereit.","Toolchain is ready.","La chaîne d’outils est prête.","Инструменты готовы.") : L(language,"Fehlende Pflichtwerkzeuge in Einstellungen oder Setup Wizard eintragen.","Configure missing required tools in Settings or the Setup Wizard.","Configurer les outils requis manquants.","Укажите обязательные инструменты в настройках."),
            config.WowDevExe, missingRequired, optionalMissing, false);
    }

    private static ModdingPipelineStage CheckSources(ProjectProfile project, string language)
    {
        int source = CountFiles(project.SourceRoot);
        int exports = CountFiles(project.ExportRoot);
        string status = source + exports == 0 ? "Warning" : "Ready";
        return Stage(3,"sources",L(language,"Quellen und Exporte","Sources and exports","Sources et exports","Исходники и экспорт"),L(language,"Eingangsdateien für die Modding-Pipeline","Input files for the modding pipeline","Fichiers d’entrée de la pipeline","Входные файлы pipeline"),status,
            L(language,$"{source} Quelldateien, {exports} Exporte",$"{source} source files, {exports} exports",$"{source} fichiers source, {exports} exports",$"Исходников: {source}, экспортов: {exports}"),
            $"Source: {project.SourceRoot}{Environment.NewLine}Exports: {project.ExportRoot}",
            status == "Ready" ? L(language,"Dateien stehen für die nächsten Schritte bereit.","Files are ready for the next stages.","Les fichiers sont prêts.","Файлы готовы.") : L(language,"Mit wow.export oder einem anderen Werkzeug Assets exportieren.","Export assets with wow.export or another tool.","Exporter des assets avec wow.export ou un autre outil.","Экспортируйте ресурсы через wow.export или другой инструмент."),
            Directory.Exists(project.ExportRoot) ? project.ExportRoot : project.SourceRoot, 0, status == "Warning" ? 1 : 0, false);
    }

    private ModdingPipelineStage CheckAssets(ProjectProfile project, string language, ModdingPipelineReport report)
    {
        List<AssetItem> assets = _assets.Scan(project.AssetRoot);
        report.AssetCount = assets.Count;
        if (assets.Count == 0)
            return Stage(4,"assets",L(language,"Assets","Assets","Assets","Ресурсы"),L(language,"Index und Abhängigkeiten","Index and dependencies","Index et dépendances","Индекс и зависимости"),"Warning",L(language,"Keine unterstützten Assets gefunden.","No supported assets found.","Aucun asset pris en charge.","Поддерживаемые ресурсы не найдены."),project.AssetRoot,L(language,"Asset-Ordner wählen und Index aufbauen.","Select the asset folder and build the index.","Sélectionner le dossier et créer l’index.","Выберите папку ресурсов и создайте индекс."),project.AssetRoot,0,1,false);

        AssetDependencyReport dependencies = _dependencies.Analyze(assets, project.AssetRoot, project.Name);
        string status = dependencies.ErrorCount > 0 ? "Blocked" : dependencies.WarningCount > 0 ? "Warning" : "Ready";
        return Stage(4,"assets",L(language,"Assets","Assets","Assets","Ресурсы"),L(language,"Index und Abhängigkeiten","Index and dependencies","Index et dépendances","Индекс и зависимости"),status,
            L(language,$"{assets.Count:N0} Assets, {dependencies.ErrorCount} Fehler, {dependencies.WarningCount} Warnungen",$"{assets.Count:N0} assets, {dependencies.ErrorCount} errors, {dependencies.WarningCount} warnings",$"{assets.Count:N0} assets, {dependencies.ErrorCount} erreurs, {dependencies.WarningCount} avertissements",$"Ресурсов: {assets.Count:N0}, ошибок: {dependencies.ErrorCount}, предупреждений: {dependencies.WarningCount}"),
            string.Join(Environment.NewLine, dependencies.Issues.Take(10).Select(issue => $"{issue.Icon} {issue.Kind}: {issue.Details}")),
            status == "Ready" ? L(language,"Asset-Pipeline ist bereit.","Asset pipeline is ready.","La pipeline d’assets est prête.","Pipeline ресурсов готов.") : L(language,"Assets-Seite öffnen und Abhängigkeiten korrigieren.","Open Assets and resolve dependency issues.","Ouvrir Assets et corriger les dépendances.","Откройте Assets и исправьте зависимости."),
            project.AssetRoot, dependencies.ErrorCount, dependencies.WarningCount, false);
    }

    private ModdingPipelineStage CheckMapping(ProjectProfile project, string language, ModdingPipelineReport report)
    {
        if (!Directory.Exists(project.MapRoot))
            return Stage(5,"mapping",L(language,"Mapping","Mapping","Mapping","Карты"),L(language,"ADT/WDT-Struktur und Tile-Bereitschaft","ADT/WDT structure and tile readiness","Structure ADT/WDT et tuiles","Структура ADT/WDT и тайлы"),"Warning",L(language,"Kartenordner fehlt.","Map folder is missing.","Le dossier des cartes manque.","Папка карт отсутствует."),project.MapRoot,L(language,"Kartenordner im Projektprofil festlegen.","Configure the map folder in the project profile.","Configurer le dossier des cartes.","Укажите папку карт."),project.MapRoot,0,1,true);

        MapScanResult scan;
        try { scan = _maps.Scan(project.MapRoot); }
        catch (Exception ex) { return Stage(5,"mapping",L(language,"Mapping","Mapping","Mapping","Карты"),L(language,"ADT/WDT-Struktur und Tile-Bereitschaft","ADT/WDT structure and tile readiness","Structure ADT/WDT et tuiles","Структура ADT/WDT и тайлы"),"Blocked",L(language,"Kartenscan fehlgeschlagen.","Map scan failed.","L’analyse des cartes a échoué.","Сканирование карт не удалось."),ex.Message,L(language,"Kartenpfad und Dateirechte prüfen.","Check the map path and permissions.","Vérifier le chemin et les droits.","Проверьте путь и права."),project.MapRoot,1,0,false); }

        MapSetSummary? map = scan.Maps.OrderByDescending(item => item.OccupiedTileCount).FirstOrDefault();
        if (map is null)
            return Stage(5,"mapping",L(language,"Mapping","Mapping","Mapping","Карты"),L(language,"ADT/WDT-Struktur und Tile-Bereitschaft","ADT/WDT structure and tile readiness","Structure ADT/WDT et tuiles","Структура ADT/WDT и тайлы"),"Warning",L(language,"Keine ADT-Karte gefunden.","No ADT map found.","Aucune carte ADT trouvée.","ADT-карта не найдена."),project.MapRoot,L(language,"ADT-Dateien exportieren oder den Kartenordner korrigieren.","Export ADT files or correct the map folder.","Exporter les ADT ou corriger le dossier.","Экспортируйте ADT или исправьте папку."),project.MapRoot,0,1,false);

        MapValidationReport validation = _mapValidation.Validate(map, project.MapId, project.WowVersion, project.Name);
        report.MapReadinessScore = validation.ReadinessScore;
        string status = validation.ErrorCount > 0 ? "Blocked" : validation.WarningCount > 0 ? "Warning" : "Ready";
        return Stage(5,"mapping",L(language,"Mapping","Mapping","Mapping","Карты"),L(language,"ADT/WDT-Struktur und Tile-Bereitschaft","ADT/WDT structure and tile readiness","Structure ADT/WDT et tuiles","Структура ADT/WDT и тайлы"),status,
            L(language,$"{map.MapName}: {validation.ReadinessScore}% Readiness",$"{map.MapName}: {validation.ReadinessScore}% readiness",$"{map.MapName} : préparation {validation.ReadinessScore}%",$"{map.MapName}: готовность {validation.ReadinessScore}%"),
            string.Join(Environment.NewLine, validation.Issues.Take(10).Select(issue => $"{issue.Icon} {issue.Title}: {issue.Details}")),
            status == "Ready" ? L(language,"Karte ist für Tests bereit.","Map is ready for testing.","La carte est prête pour les tests.","Карта готова к тестированию.") : L(language,"Map Validation Center öffnen und Hinweise beheben.","Open Map Validation Center and resolve issues.","Ouvrir le centre de validation et corriger les problèmes.","Откройте центр проверки карт и исправьте проблемы."),
            map.DirectoryPath, validation.ErrorCount, validation.WarningCount, false);
    }

    private static ModdingPipelineStage CheckDatabase(ProjectProfile project, string language)
    {
        if (project.CoreType.Equals("None", StringComparison.OrdinalIgnoreCase))
            return Stage(6,"database",L(language,"Datenbank","Database","Base de données","База данных"),L(language,"SQL- und Serveränderungen","SQL and server changes","SQL et changements serveur","SQL и серверные изменения"),"Ready",L(language,"Für dieses Projekt ist kein Server-Core erforderlich.","This project does not require a server core.","Ce projet ne nécessite pas de core serveur.","Для проекта серверное ядро не требуется."),string.Empty,L(language,"Keine Aktion erforderlich.","No action required.","Aucune action requise.","Действия не требуются."),project.DatabaseRoot,0,0,false);
        int sql = CountFiles(project.DatabaseRoot, ".sql");
        string status = Directory.Exists(project.CoreRoot) ? (sql > 0 ? "Ready" : "Warning") : "Blocked";
        return Stage(6,"database",L(language,"Datenbank","Database","Base de données","База данных"),L(language,"SQL- und Serveränderungen","SQL and server changes","SQL et changements serveur","SQL и серверные изменения"),status,
            L(language,$"Core: {project.CoreType}, SQL-Dateien: {sql}",$"Core: {project.CoreType}, SQL files: {sql}",$"Core : {project.CoreType}, fichiers SQL : {sql}",$"Ядро: {project.CoreType}, SQL-файлов: {sql}"),
            $"Core: {project.CoreRoot}{Environment.NewLine}Database: {project.DatabaseRoot}",
            status == "Ready" ? L(language,"Server-Inhalte sind vorbereitet.","Server content is prepared.","Le contenu serveur est préparé.","Серверный контент подготовлен.") : L(language,"Core-Pfad einrichten und SQL-Änderungen dokumentieren.","Configure the core path and document SQL changes.","Configurer le core et documenter les changements SQL.","Укажите путь ядра и документируйте SQL."),
            Directory.Exists(project.DatabaseRoot) ? project.DatabaseRoot : project.CoreRoot, status == "Blocked" ? 1 : 0, status == "Warning" ? 1 : 0, false);
    }

    private ModdingPipelineStage CheckChanges(ProjectProfile project, string language)
    {
        ProjectChangeBaselineInfo baseline = _changes.GetBaselineInfo(project.Id);
        string status = baseline.Exists ? "Ready" : "Warning";
        return Stage(7,"changes",L(language,"Änderungsverfolgung","Change tracking","Suivi des changements","Отслеживание изменений"),L(language,"SHA-256-Baseline vor Patch und Release","SHA-256 baseline before patch and release","Baseline SHA-256 avant patch et release","SHA-256 baseline перед патчем и релизом"),status,
            baseline.Exists
                ? L(language,$"Baseline mit {baseline.FileCount:N0} Dateien vom {baseline.CreatedAt:dd.MM.yyyy HH:mm}",$"Baseline with {baseline.FileCount:N0} files from {baseline.CreatedAt:yyyy-MM-dd HH:mm}",$"Baseline de {baseline.FileCount:N0} fichiers du {baseline.CreatedAt:dd/MM/yyyy HH:mm}",$"Baseline: {baseline.FileCount:N0} файлов, {baseline.CreatedAt:dd.MM.yyyy HH:mm}")
                : L(language,"Keine Baseline vorhanden.","No baseline exists.","Aucune baseline disponible.","Baseline отсутствует."),
            baseline.SnapshotPath,
            baseline.Exists ? L(language,"Änderungen vor dem Release vergleichen.","Compare changes before release.","Comparer les changements avant la release.","Сравните изменения перед релизом.") : L(language,"Im Change Tracker eine Baseline erstellen.","Create a baseline in Change Tracker.","Créer une baseline dans Change Tracker.","Создайте baseline в Change Tracker."),
            baseline.SnapshotPath,0,status == "Warning" ? 1 : 0,false);
    }

    private static ModdingPipelineStage CheckBackup(ProjectProfile project, string language)
    {
        DateTime? latest = LatestEntry(project.BackupRoot);
        string status;
        string summary;
        if (latest is null) { status = "Warning"; summary = L(language,"Kein Backup gefunden.","No backup found.","Aucune sauvegarde trouvée.","Резервная копия не найдена."); }
        else { double age = (DateTime.Now - latest.Value).TotalDays; status = age > 7 ? "Warning" : "Ready"; summary = L(language,$"Letztes Backup: {latest:dd.MM.yyyy HH:mm}",$"Latest backup: {latest:yyyy-MM-dd HH:mm}",$"Dernière sauvegarde : {latest:dd/MM/yyyy HH:mm}",$"Последняя копия: {latest:dd.MM.yyyy HH:mm}"); }
        return Stage(8,"backup",L(language,"Sicherung","Backup","Sauvegarde","Резервная копия"),L(language,"Wiederherstellbarer Stand vor Build und Release","Recoverable state before build and release","État récupérable avant build et release","Восстанавливаемое состояние перед сборкой"),status,summary,project.BackupRoot,status == "Ready" ? L(language,"Backup ist aktuell.","Backup is current.","La sauvegarde est actuelle.","Резервная копия актуальна.") : L(language,"Vor dem nächsten Build ein Backup erstellen.","Create a backup before the next build.","Créer une sauvegarde avant le prochain build.","Создайте резервную копию перед сборкой."),project.BackupRoot,0,status == "Warning" ? 1 : 0,false);
    }

    private static ModdingPipelineStage CheckRelease(ProjectProfile project, string language, IReadOnlyCollection<ModdingPipelineStage> prior)
    {
        int blockers = prior.Count(stage => stage.IsBlocking);
        bool releaseWritable = CanWrite(project.ReleaseRoot);
        bool patchContent = CountFiles(project.PatchRoot) > 0 || CountFiles(project.StagingRoot) > 0 || CountFiles(project.ExportRoot) > 0;
        string status = blockers > 0 || !releaseWritable ? "Blocked" : !patchContent ? "Warning" : "Ready";
        return Stage(9,"release",L(language,"Patch und Release","Patch and release","Patch et release","Патч и релиз"),L(language,"Staging, Paketinhalt und Release-Ziel","Staging, package content and release target","Staging, contenu et destination","Staging, содержимое и папка релиза"),status,
            L(language,$"{blockers} Blocker, Paketinhalt: {(patchContent ? "vorhanden" : "leer")}",$"{blockers} blockers, package content: {(patchContent ? "present" : "empty")}",$"{blockers} blocages, contenu : {(patchContent ? "présent" : "vide")}",$"Блокеров: {blockers}, содержимое: {(patchContent ? "есть" : "пусто")}"),
            $"Staging: {project.StagingRoot}{Environment.NewLine}Patch: {project.PatchRoot}{Environment.NewLine}Release: {project.ReleaseRoot}",
            status == "Ready" ? L(language,"Release Readiness Center kann gestartet werden.","Release Readiness Center can be started.","Le centre de release peut être lancé.","Можно запускать проверку релиза.") : L(language,"Blocker lösen und Paketquellen vorbereiten.","Resolve blockers and prepare package sources.","Résoudre les blocages et préparer le package.","Устраните блокеры и подготовьте пакет."),
            project.ReleaseRoot,status == "Blocked" ? Math.Max(1, blockers) : 0,status == "Warning" ? 1 : 0,false);
    }

    private static ModdingPipelineStage Stage(int order,string id,string title,string description,string status,string summary,string details,string action,string path,int errors,int warnings,bool safeFix)
    {
        int score = status switch { "Ready" => 100, "Warning" => 68, "Blocked" => 20, _ => 0 };
        return new ModdingPipelineStage { Order=order, Id=id, Title=title, Description=description, Status=status, Summary=summary, Details=details, SuggestedAction=action, PrimaryPath=path, Score=score, ErrorCount=errors, WarningCount=warnings, IsBlocking=status=="Blocked", HasSafeFix=safeFix };
    }

    private static IEnumerable<string> RequiredDirectories(ProjectProfile project) =>
    [ project.ProjectRoot, project.SourceRoot, project.AssetRoot, project.MapRoot, project.ExportRoot, project.StagingRoot, project.DatabaseRoot, project.PatchRoot, project.BackupRoot, project.ReleaseRoot, project.DocumentationRoot ];

    private static int CountFiles(string path, string? extension = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return 0;
        try
        {
            EnumerationOptions options = new() { RecurseSubdirectories=true, IgnoreInaccessible=true, AttributesToSkip=FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(path,"*",options).Count(file => extension is null || file.EndsWith(extension,StringComparison.OrdinalIgnoreCase));
        }
        catch { return 0; }
    }

    private static DateTime? LatestEntry(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return null;
        try { return Directory.EnumerateFileSystemEntries(path).Select(entry => File.GetLastWriteTime(entry)).OrderByDescending(date => date).Cast<DateTime?>().FirstOrDefault(); }
        catch { return null; }
    }

    private static bool CanWrite(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try { Directory.CreateDirectory(path); string test=Path.Combine(path,$".projectx_write_{Guid.NewGuid():N}.tmp"); File.WriteAllText(test,"ok"); File.Delete(test); return true; }
        catch { return false; }
    }

    private static string FindWowExport(string workspace)
    {
        if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace)) return string.Empty;
        try { return Directory.EnumerateFiles(workspace,"wow.export.exe",SearchOption.AllDirectories).FirstOrDefault() ?? string.Empty; }
        catch { return string.Empty; }
    }

    private static string L(string language,string de,string en,string fr,string ru) => language.ToLowerInvariant() switch { "en"=>en, "fr"=>fr, "ru"=>ru, _=>de };
    private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    private static void Card(StringBuilder html,string label,string value) => html.AppendLine($"<div class=\"card\"><div class=\"muted\">{H(label)}</div><div class=\"n\">{H(value)}</div></div>");
}
