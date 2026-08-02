using PDS.Models;

namespace PDS.Services;

public sealed class ProjectHealthService
{
    public IReadOnlyList<HealthCheckItem> Check(
        AppConfig config,
        ProjectProfile project,
        bool previousSessionWasUnclean,
        bool recoverySnapshotAvailable)
    {
        List<HealthCheckItem> items = [];

        string appDataRoot = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "PDS");

        Add(
            items,
            TestWritable(appDataRoot),
            "Application",
            Local(
                config.Language,
                "Programmdaten",
                "Application data",
                "Données de l’application",
                "Данные приложения"),
            Local(
                config.Language,
                "Konfiguration, Profile und Logs müssen beschreibbar sein.",
                "Configuration, profiles and logs must be writable.",
                "La configuration, les profils et les journaux doivent être accessibles en écriture.",
                "Конфигурация, профили и журналы должны быть доступны для записи."),
            appDataRoot,
            true);

        Add(
            items,
            !string.IsNullOrWhiteSpace(project.Name),
            "Project",
            Local(
                config.Language,
                "Projektname",
                "Project name",
                "Nom du projet",
                "Имя проекта"),
            Local(
                config.Language,
                "Das aktive Projekt benötigt einen eindeutigen Namen.",
                "The active project needs a unique name.",
                "Le projet actif nécessite un nom unique.",
                "Активному проекту требуется уникальное имя."),
            project.Name,
            true);

        AddPath(
            items,
            Directory.Exists(project.WorkspaceRoot),
            "Project",
            Local(
                config.Language,
                "Workspace",
                "Workspace",
                "Espace de travail",
                "Рабочая область"),
            project.WorkspaceRoot,
            true,
            config.Language);

        AddPath(
            items,
            Directory.Exists(project.ProjectRoot),
            "Project",
            Local(
                config.Language,
                "Projektordner",
                "Project folder",
                "Dossier du projet",
                "Папка проекта"),
            project.ProjectRoot,
            true,
            config.Language);

        AddPath(
            items,
            Directory.Exists(project.SourceRoot),
            "Structure",
            "01_Source",
            project.SourceRoot,
            false,
            config.Language);

        AddPath(
            items,
            Directory.Exists(project.StagingRoot),
            "Structure",
            "02_Staging",
            project.StagingRoot,
            false,
            config.Language);

        AddPath(
            items,
            Directory.Exists(project.ReleaseRoot),
            "Structure",
            "06_Releases",
            project.ReleaseRoot,
            false,
            config.Language);

        bool originalClient =
            Directory.Exists(project.ClientRoot) ||
            File.Exists(config.WowOriginalExe);

        Add(
            items,
            originalClient,
            "Client",
            Local(
                config.Language,
                "Original-Client",
                "Original client",
                "Client original",
                "Оригинальный клиент"),
            Local(
                config.Language,
                "Ein unveränderter WoW-Client sollte als Referenz vorhanden sein.",
                "An unchanged WoW client should be available as a reference.",
                "Un client WoW non modifié doit être disponible comme référence.",
                "Неизменённый клиент WoW должен быть доступен как эталон."),
            string.IsNullOrWhiteSpace(project.ClientRoot)
                ? config.WowOriginalExe
                : project.ClientRoot,
            false);

        bool developmentClient =
            Directory.Exists(project.DevClientRoot) ||
            File.Exists(config.WowDevExe);

        Add(
            items,
            developmentClient,
            "Client",
            Local(
                config.Language,
                "Entwicklungsclient",
                "Development client",
                "Client de développement",
                "Клиент разработки"),
            Local(
                config.Language,
                "Tests sollten in einem getrennten Entwicklungsclient erfolgen.",
                "Tests should run in a separate development client.",
                "Les tests doivent être effectués dans un client de développement séparé.",
                "Тесты следует выполнять в отдельном клиенте разработки."),
            string.IsNullOrWhiteSpace(project.DevClientRoot)
                ? config.WowDevExe
                : project.DevClientRoot,
            true);

        Add(
            items,
            File.Exists(project.ListfilePath),
            "Data",
            "WoW Listfile",
            Local(
                config.Language,
                "Eine aktuelle Listfile verbessert die Auflösung interner Dateipfade.",
                "A current listfile improves internal file path resolution.",
                "Une listfile actuelle améliore la résolution des chemins internes.",
                "Актуальный listfile улучшает разрешение внутренних путей."),
            project.ListfilePath,
            false);

        Add(
            items,
            config.AutoSaveEnabled,
            "Safety",
            Local(
                config.Language,
                "Automatische Speicherung",
                "Automatic saving",
                "Enregistrement automatique",
                "Автосохранение"),
            Local(
                config.Language,
                $"Änderungen werden alle {config.AutoSaveIntervalSeconds} Sekunden gesichert.",
                $"Changes are saved every {config.AutoSaveIntervalSeconds} seconds.",
                $"Les modifications sont enregistrées toutes les {config.AutoSaveIntervalSeconds} secondes.",
                $"Изменения сохраняются каждые {config.AutoSaveIntervalSeconds} секунд."),
            string.Empty,
            false);

        Add(
            items,
            !previousSessionWasUnclean,
            "Safety",
            Local(
                config.Language,
                "Letzte Sitzung",
                "Previous session",
                "Session précédente",
                "Предыдущая сессия"),
            previousSessionWasUnclean
                ? Local(
                    config.Language,
                    "Die letzte Sitzung wurde nicht sauber beendet. Ein Wiederherstellungspunkt kann verwendet werden.",
                    "The previous session did not close cleanly. A recovery snapshot may be used.",
                    "La session précédente ne s’est pas terminée correctement. Un point de récupération peut être utilisé.",
                    "Предыдущая сессия завершилась некорректно. Можно использовать точку восстановления.")
                : Local(
                    config.Language,
                    "Die letzte Sitzung wurde ordnungsgemäß beendet.",
                    "The previous session closed correctly.",
                    "La session précédente s’est terminée correctement.",
                    "Предыдущая сессия завершилась корректно."),
            recoverySnapshotAvailable ? "Recovery snapshot available" : string.Empty,
            previousSessionWasUnclean);

        bool validationFresh =
            project.LastValidationAt.HasValue &&
            DateTime.Now - project.LastValidationAt.Value <
            TimeSpan.FromDays(7);

        Add(
            items,
            validationFresh,
            "Quality",
            Local(
                config.Language,
                "Projektprüfung",
                "Project validation",
                "Validation du projet",
                "Проверка проекта"),
            validationFresh
                ? Local(
                    config.Language,
                    "Die letzte vollständige Prüfung ist aktuell.",
                    "The latest full validation is current.",
                    "La dernière validation complète est récente.",
                    "Последняя полная проверка актуальна.")
                : Local(
                    config.Language,
                    "Eine vollständige Prüfung wurde noch nicht ausgeführt oder ist älter als sieben Tage.",
                    "A full validation has not been run or is older than seven days.",
                    "La validation complète n’a pas été exécutée ou date de plus de sept jours.",
                    "Полная проверка не выполнялась или старше семи дней."),
            project.LastValidationAt?.ToString("g") ?? string.Empty,
            false);

        AddDiskSpaceCheck(items, project.ProjectRoot, config.Language);

        return items;
    }

    private static void AddDiskSpaceCheck(
        ICollection<HealthCheckItem> items,
        string projectRoot,
        string language)
    {
        try
        {
            string? root = Path.GetPathRoot(projectRoot);

            if (string.IsNullOrWhiteSpace(root))
                return;

            DriveInfo drive = new(root);
            long freeGiB = drive.AvailableFreeSpace /
                           1024 /
                           1024 /
                           1024;

            Add(
                items,
                freeGiB >= 5,
                "System",
                Local(
                    language,
                    "Freier Speicherplatz",
                    "Free disk space",
                    "Espace disque libre",
                    "Свободное место"),
                Local(
                    language,
                    $"{freeGiB:N0} GB auf {drive.Name} verfügbar. Empfohlen sind mindestens 5 GB.",
                    $"{freeGiB:N0} GB available on {drive.Name}. At least 5 GB is recommended.",
                    $"{freeGiB:N0} Go disponibles sur {drive.Name}. Au moins 5 Go sont recommandés.",
                    $"Доступно {freeGiB:N0} ГБ на {drive.Name}. Рекомендуется не менее 5 ГБ."),
                drive.Name,
                freeGiB < 2);
        }
        catch
        {
            // Disk information is optional and must not break the health check.
        }
    }

    private static void AddPath(
        ICollection<HealthCheckItem> items,
        bool exists,
        string area,
        string name,
        string path,
        bool required,
        string language)
    {
        Add(
            items,
            exists,
            area,
            name,
            exists
                ? Local(
                    language,
                    "Pfad ist erreichbar.",
                    "Path is accessible.",
                    "Le chemin est accessible.",
                    "Путь доступен.")
                : Local(
                    language,
                    "Pfad wurde nicht gefunden.",
                    "Path was not found.",
                    "Le chemin est introuvable.",
                    "Путь не найден."),
            path,
            required);
    }

    private static void Add(
        ICollection<HealthCheckItem> items,
        bool ok,
        string area,
        string name,
        string details,
        string path,
        bool required)
    {
        items.Add(
            new HealthCheckItem
            {
                Severity = ok
                    ? "OK"
                    : required
                        ? "Error"
                        : "Warning",
                Area = area,
                Name = name,
                Details = details,
                Path = path
            });
    }

    private static bool TestWritable(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(
                folder,
                $".write_test_{Guid.NewGuid():N}.tmp");

            File.WriteAllText(file, "PDS");
            File.Delete(file);
            return true;
        }
        catch
        {
            return false;
        }
    }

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
