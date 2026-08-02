using PDS.Models;

namespace PDS.Services;

public enum WikiBlockKind
{
    Section,
    Bullets,
    Steps,
    Note,
    Warning,
    Code,
    Discord,
    Website,
    Release
}

public sealed record WikiTopicSummary(string Key, string Title);

public sealed record WikiBlock(
    WikiBlockKind Kind,
    string Title = "",
    string Text = "",
    IReadOnlyList<string>? Items = null,
    string Url = "");

public sealed record WikiPageContent(
    string Title,
    string Lead,
    IReadOnlyList<WikiBlock> Blocks);

public static class WikiContentService
{
    private static readonly string[] TopicKeys =
    [
        "quickstart", "about", "patchhistory", "requirements", "setup", "projects", "professional",
        "quicklaunch", "assets", "files", "noggit", "models", "textures",
        "patch", "backups", "tasks", "ai", "checks", "map", "discord", "websites"
    ];

    public static string HandbookTitle(string? language) =>
        Localization.Normalize(language) switch
        {
            "en" => "PROJECT-X HANDBOOK",
            "fr" => "MANUEL PROJECT-X",
            "ru" => "РУКОВОДСТВО PROJECT-X",
            _ => "PROJECT-X HANDBUCH"
        };

    public static string HandbookSubtitle(string? language) =>
        Localization.Normalize(language) switch
        {
            "en" => "Guide, workflows and community",
            "fr" => "Guide, workflows et communauté",
            "ru" => "Инструкции, рабочие процессы и сообщества",
            _ => "Anleitung, Workflows und Community"
        };

    public static IReadOnlyList<WikiTopicSummary> GetTopics(string? language)
    {
        string code = Localization.Normalize(language);
        return TopicKeys.Select(key => new WikiTopicSummary(key, Title(code, key))).ToList();
    }

    public static WikiPageContent GetPage(
        string? language,
        string key,
        ProjectProfile project)
    {
        string code = Localization.Normalize(language);

        if (key.Equals(
                "patchhistory",
                StringComparison.OrdinalIgnoreCase))
        {
            return PatchHistoryPage(code);
        }

        return code switch
        {
            "en" => English(key, project),
            "fr" => French(key, project),
            "ru" => Russian(key, project),
            _ => German(key, project)
        };
    }

    private static string Title(string language, string key) =>
        language switch
        {
            "en" => key switch
            {
                "quickstart" => "Quick start", "about" => "What is PDS?",
                "patchhistory" => "Program patch history",
                "requirements" => "System requirements", "setup" => "Initial setup",
                "projects" => "Project profiles", "professional" => "Professional Modding Hub", "quicklaunch" => "Manage Quick Launch",
                "assets" => "Assets & wow.export", "files" => "Files & folder structure",
                "noggit" => "Noggit workflow", "models" => "WMO / M2 assets",
                "textures" => "BLP textures", "patch" => "Patch Builder",
                "backups" => "Backups & releases", "tasks" => "Tasks & GM commands",
                "ai" => "AI assistant", "checks" => "Project checks & logs",
                "map" => "Maps & world IDs", "discord" => "Discord communities",
                "websites" => "Useful websites", _ => "PDS documentation"
            },
            "fr" => key switch
            {
                "quickstart" => "Démarrage rapide", "about" => "Qu’est-ce que PDS ?",
                "patchhistory" => "Historique des versions",
                "requirements" => "Configuration requise", "setup" => "Configuration initiale",
                "projects" => "Profils de projet", "professional" => "Modding Hub professionnel", "quicklaunch" => "Gérer Quick Launch",
                "assets" => "Assets & wow.export", "files" => "Fichiers & dossiers",
                "noggit" => "Workflow Noggit", "models" => "Assets WMO / M2",
                "textures" => "Textures BLP", "patch" => "Patch Builder",
                "backups" => "Sauvegardes & releases", "tasks" => "Tâches & commandes GM",
                "ai" => "Assistant IA", "checks" => "Contrôles & journaux",
                "map" => "Cartes & World IDs", "discord" => "Communautés Discord",
                "websites" => "Sites utiles", _ => "Documentation PDS"
            },
            "ru" => key switch
            {
                "quickstart" => "Быстрый старт", "about" => "Что такое PDS?",
                "patchhistory" => "История версий программы",
                "requirements" => "Системные требования", "setup" => "Первоначальная настройка",
                "projects" => "Профили проектов", "professional" => "Профессиональный Modding Hub", "quicklaunch" => "Настройка Quick Launch",
                "assets" => "Ресурсы и wow.export", "files" => "Файлы и папки",
                "noggit" => "Рабочий процесс Noggit", "models" => "Ресурсы WMO / M2",
                "textures" => "Текстуры BLP", "patch" => "Patch Builder",
                "backups" => "Копии и релизы", "tasks" => "Задачи и GM-команды",
                "ai" => "ИИ-ассистент", "checks" => "Проверки и журналы",
                "map" => "Карты и World ID", "discord" => "Discord-сообщества",
                "websites" => "Полезные сайты", _ => "Документация PDS"
            },
            _ => key switch
            {
                "quickstart" => "Schnellstart", "about" => "Was ist PDS?",
                "patchhistory" => "Programm-Patch-Historie",
                "requirements" => "Systemvoraussetzungen", "setup" => "Ersteinrichtung",
                "projects" => "Projektprofile", "professional" => "Professional Modding Hub", "quicklaunch" => "Quick Launch verwalten",
                "assets" => "Assets & wow.export", "files" => "Dateien & Ordnerstruktur",
                "noggit" => "Noggit Workflow", "models" => "WMO / M2 Assets",
                "textures" => "BLP Texturen", "patch" => "Patch Builder",
                "backups" => "Backups & Releases", "tasks" => "Aufgaben & GM-Befehle",
                "ai" => "KI-Assistent", "checks" => "Projektprüfung & Logs",
                "map" => "Maps & World-IDs", "discord" => "Discord-Community",
                "websites" => "Nützliche Webseiten", _ => "PDS Dokumentation"
            }
        };

    private static WikiPageContent German(string key, ProjectProfile p) => key switch
    {
        "quickstart" => Page("Schnellstart", "Die Suite in wenigen Minuten für dein aktuelles Projekt einrichten.",
            Steps("Ablauf", $"Wähle oben das Projekt „{p.Name}“ oder erstelle unter EINSTELLUNGEN ein neues Profil.", "Trage WoW-Version, Projektpfade, Serverdaten, Map-ID und Patch-Version ein.", "Füge WoW-Client, wow.export, Noggit, Blender und weitere Werkzeuge zum Quick Launch hinzu.", "Baue den Asset-Index auf, erstelle ein Backup und teste Änderungen zuerst im Dev-Client."),
            Note("Aktuelles Projekt", $"Aktiv: {p.Name} • WoW {p.WowVersion} • {p.ProjectRoot}")),
        "about" => Page("Was ist PDS?", "Eine projektunabhängige Kommandozentrale für WoW-Modding.",
            Section("Zweck", "PDS verbindet Dateien, Assets, Patch-Builds, Backups, Aufgaben, GM-Befehle, Projektprüfungen, externe Programme und KI-Unterstützung in einer Oberfläche."),
            Bullets("Funktionen", "Mehrere getrennte Projektprofile", "Frei wählbare WoW-Version pro Projekt", "Modularer Quick Launch", "Asset-Index und Patch Builder", "Backups, Aufgaben, Wiki und Logs")),
        "requirements" => Page("Systemvoraussetzungen", "Was zum Bauen und für WoW-Modding benötigt wird.",
            Bullets("PDS", "Windows 10 oder 11 x64", ".NET 9 SDK oder neuer zum Bauen", "Schreibrechte in Projekt-, Export- und Backupordnern"),
            Bullets("Modding-Werkzeuge", "Ein legaler WoW-Client der gewählten Version", "wow.export oder CASC/MPQ-Werkzeuge", "Noggit für unterstützte Kartenformate", "Blender/WoW Blender Studio für 3D-Assets", "BLP- und Patch-Werkzeuge nach Bedarf"),
            Warning("Hinweis", "PDS enthält keine Blizzard-Spieldateien und keinen Server-Core.")),
        "setup" => Page("Ersteinrichtung", "Globale Werkzeuge einmalig, projektspezifische Daten je Profil konfigurieren.",
            Steps("Empfohlen", "Sprache wählen.", "Quick Launch mit deinen Programmen einrichten.", "Projektprofil erstellen oder auswählen.", "WoW-Version und Projektpfade festlegen.", "Einstellungen speichern und Projektprüfung ausführen.")),
        "projects" => Page("Projektprofile", "Jedes Projekt wird separat gespeichert und kann unabhängig gewechselt werden.",
            Section("Gespeichert pro Projekt", "Projektname, WoW-Version, Untertitel, Map-ID, Patch-Version, Workspace, Projekt-, Asset-, Export-, Backup- und Patchpfade, Serverdaten und Aufgaben."),
            Steps("Projekt wechseln", "Projekt im Kopfbereich oder in den Einstellungen auswählen.", "Die Suite speichert das bisherige Profil.", "Dateibrowser, Assetpfade, Backups, Patch Builder, Aufgaben und Statuskarten werden auf das neue Profil umgestellt."),
            Note("Ablage", "Profile liegen getrennt unter %LOCALAPPDATA%\\PDS\\Projects.")),
        "professional" => Page("Professional Modding Hub", "Die zentrale Pipeline für ein reproduzierbares WoW-Modding-Projekt.",
            Bullets("Enthaltene Bereiche", "Toolchain-Scanner für Clients, Noggit, wow.export, Blender, Core- und Datenbanktools", "Professionelle Projektstruktur mit Quellen, Staging, Datenbank, Tests, Releases und Dokumentation", "ADT/WDT-, WMO-, Pfad-, Dateinamen- und Projektvalidierung", "Release-Builder mit Manifest, Changelog und SHA-256-Prüfsummen"),
            Steps("Empfohlener Ablauf", "Umgebung prüfen.", "Projekt-Setup und Pfade speichern.", "Profi-Struktur erstellen.", "Assets und Maps bearbeiten.", "Vollständige Validierung ausführen.", "Release erstellen und im Dev-Client testen.")),
        "quicklaunch" => Page("Quick Launch verwalten", "Programme selbst hinzufügen, sortieren, ausblenden und entfernen.",
            Bullets("Möglichkeiten", "EXE, LNK, BAT und CMD auswählen", "Programmsymbol automatisch übernehmen", "Kategorie und Startparameter festlegen", "Reihenfolge ändern", "Einträge pro Installation global nutzen")),
        "assets" => Page("Assets & wow.export", "Assets exportieren, indexieren und im aktiven Projekt wiederfinden.",
            Steps("Workflow", "Asset in wow.export suchen und exportieren.", "Dateien in Asset- oder Exportordner des aktiven Projekts sortieren.", "Unter ASSETS den Index aufbauen.", "Typfilter, Suche, Duplikate und CSV-Export verwenden."),
            Warning("Kompatibilität", $"Exports müssen zur Zielversion WoW {p.WowVersion} konvertiert und mit korrekten Clientpfaden eingebunden werden.")),
        "files" => Page("Dateien & Ordnerstruktur", "Quellen, Exporte, Builds und Releases getrennt halten.",
            Code("Beispiel", "ProjectRoot\\\n├─ Assets\\\n├─ Exports\\\n├─ Maps\\\n├─ Patches\\\n├─ Backups\\\n├─ Documentation\\\n└─ SQL\\"),
            Section("Aktives Projekt", p.ProjectRoot)),
        "noggit" => Page("Noggit Workflow", "Karten sicher bearbeiten und in einem Testpatch prüfen.",
            Steps("Workflow", "Zur WoW-Version passende Noggit-Version und Listfile verwenden.", "Vor Änderungen Backup erstellen.", "Terrain, Texturen, Wasser und Objekte bearbeiten.", "ADT/WDT-Dateien in das aktive Projekt exportieren.", "Patch bauen und im Dev-Client testen.")),
        "models" => Page("WMO / M2 Assets", "Gebäude, Weltmodelle, Doodads, Kreaturen und Effekte verwalten.",
            Bullets("Prüfliste", "Alle BLP-Abhängigkeiten mitführen", "Skin-, Animations- und Partikeldateien prüfen", "Clientpfade exakt beibehalten", "Retroports auf die Zielversion konvertieren")),
        "textures" => Page("BLP Texturen", "Texturen mit korrektem Format, Alpha und Pfad vorbereiten.",
            Bullets("Prüfliste", "Alpha-Kanal kontrollieren", "Geeignete Abmessungen verwenden", "Mipmaps und Kompression testen", "BLP im Zielclient prüfen")),
        "patch" => Page("Patch Builder", "Aus Projektdateien reproduzierbare Test- und Release-Patches bauen.",
            Steps("Workflow", "Patchprofil auswählen.", "Quelle und Ziel kontrollieren.", "Version und Beschreibung eintragen.", "Build starten und Log prüfen.", "Patch im separaten Dev-Client testen."),
            Warning("Sicherheit", "Originalclient niemals direkt als Arbeitsordner verwenden.")),
        "backups" => Page("Backups & Releases", "Projektstände sichern und nachvollziehbar veröffentlichen.",
            Bullets("Empfehlungen", "Vor großen Änderungen Backup erstellen", "Versionsnummern verwenden", "Test- und Release-Patches trennen", "Changelog und Prüfergebnis dokumentieren")),
        "tasks" => Page("Aufgaben & GM-Befehle", "Aufgaben werden pro Projekt gespeichert; die Befehlsbibliothek unterstützt Tests.",
            Section("Aufgaben", "Beim Projektwechsel wird die zugehörige Aufgabenliste geladen."),
            Section("GM-Befehle", "Doppelklick kopiert einen Befehl. Befehle müssen zum verwendeten Server-Core passen.")),
        "ai" => Page("KI-Assistent", "Gemini, OpenAI oder ein lokales Ollama-Modell für projektbezogene Hilfe verwenden.",
            Bullets("Geeignet für", "Lua-, SQL-, C#- und C++-Entwürfe", "Fehleranalyse", "Dokumentation", "Patch- und Release-Checklisten"),
            Warning("Datenschutz", "Keine Passwörter, privaten Schlüssel oder vertraulichen Serverdaten senden.")),
        "checks" => Page("Projektprüfung & Logs", "Pfade, Assets, Duplikate, Texturen und Patchbereitschaft kontrollieren.",
            Bullets("Fehlersuche", "Ersten roten Buildfehler lesen", "Logs über das Buchsymbol öffnen", "startup-crash.log bei Startfehlern prüfen", "Pfade und Schreibrechte kontrollieren")),
        "map" => Page("Maps & World-IDs", "Map-ID und Kartenworkflow gehören zum jeweiligen Projektprofil.",
            Section("Aktuelles Profil", $"{p.Name}: Map-ID {p.MapId}, WoW {p.WowVersion}."),
            Warning("Absturzgefahr", "Fehlende WDT-, ADT-, DBC- oder DB2-Daten können den Client beim Teleport schließen.")),
        "discord" => CommunityPage("Discord-Community", "Gängige Anlaufstellen der WoW-Modding- und Emulator-Szene.", "Client-Modding, Retroporting und Austausch", "Map Editing und Noggit-Red-Support", "Blender-Workflows für WoW-3D-Assets", "Asset-Export und wow.export-Support", "Server-Core und Datenbankentwicklung"),
        "websites" => WebsitePage("Nützliche Webseiten", "Dokumentation, Dateiformate und Projektseiten."),
        _ => Page("PDS Dokumentation", "Wähle links ein Thema aus.", Section("Aktives Projekt", p.DisplayName))
    };

    private static WikiPageContent English(string key, ProjectProfile p) => key switch
    {
        "quickstart" => Page("Quick start", "Set up the suite for the active project in a few minutes.", Steps("Workflow", $"Select “{p.Name}” in the project selector or create a new profile in SETTINGS.", "Enter the WoW version, project paths, server data, map ID and patch version.", "Add the game client and tools to Quick Launch.", "Build the asset index, create a backup and test changes in a development client."), Note("Active project", $"{p.Name} • WoW {p.WowVersion} • {p.ProjectRoot}")),
        "about" => Page("What is PDS?", "A project-independent command center for WoW modding.", Section("Purpose", "PDS connects files, assets, patch builds, backups, tasks, GM commands, project checks, external tools and AI support in one interface."), Bullets("Features", "Separate project profiles", "Selectable WoW version per project", "Modular Quick Launch", "Asset index and Patch Builder", "Backups, tasks, wiki and logs")),
        "requirements" => Page("System requirements", "Requirements for building the suite and working on WoW projects.", Bullets("PDS", "Windows 10/11 x64", ".NET 9 SDK or newer for building", "Write access to project and output folders"), Bullets("Modding tools", "A legal WoW client for the selected version", "wow.export or CASC/MPQ tools", "Noggit for supported map formats", "Blender/WoW Blender Studio for 3D assets", "BLP and patch tools as required"), Warning("Notice", "PDS does not include Blizzard game files or a server core.")),
        "setup" => Page("Initial setup", "Configure global tools once and project data separately.", Steps("Recommended", "Select the interface language.", "Configure Quick Launch.", "Create or select a project profile.", "Choose the WoW version and paths.", "Save and run the project check.")),
        "projects" => Page("Project profiles", "Each project is stored separately and can be switched independently.", Section("Stored per project", "Name, WoW version, subtitle, map ID, patch version, paths, server data and tasks."), Steps("Switching", "Select a project in the header or settings.", "The current project is saved.", "Browsers, assets, backups, patches, tasks and status cards change to the selected project."), Note("Storage", "Profiles are stored in %LOCALAPPDATA%\\PDS\\Projects.")),
        "professional" => Page("Professional Modding Hub", "The central pipeline for a reproducible WoW modding project.",
            Bullets("Included areas", "Toolchain scanner for clients, Noggit, wow.export, Blender, core and database tools", "Professional source, staging, database, test, release and documentation structure", "ADT/WDT, WMO, path, file-name and project validation", "Release builder with manifest, changelog and SHA-256 checksums"),
            Steps("Recommended flow", "Scan the environment.", "Save project setup and paths.", "Create the professional structure.", "Edit assets and maps.", "Run full validation.", "Build a release and test it in the development client.")),
        "quicklaunch" => Page("Manage Quick Launch", "Add, sort, hide or remove programs.", Bullets("Options", "Select EXE, LNK, BAT or CMD files", "Read application icons automatically", "Set category and arguments", "Reorder entries", "Use the global tool list with every project")),
        "assets" => Page("Assets & wow.export", "Export, index and find assets inside the active project.", Steps("Workflow", "Find and export an asset with wow.export.", "Sort it into the project asset or export folder.", "Build the ASSETS index.", "Use search, filters, duplicate detection and CSV export."), Warning("Compatibility", $"Exports must be converted for WoW {p.WowVersion} and use correct client paths.")),
        "files" => Page("Files & folder structure", "Keep sources, exports, builds and releases separate.", Code("Example", "ProjectRoot\\\n├─ Assets\\\n├─ Exports\\\n├─ Maps\\\n├─ Patches\\\n├─ Backups\\\n└─ Documentation\\"), Section("Active project", p.ProjectRoot)),
        "noggit" => Page("Noggit workflow", "Edit maps safely and verify them in a test patch.", Steps("Workflow", "Use a Noggit build and listfile matching the client version.", "Create a backup.", "Edit terrain, textures, water and objects.", "Export ADT/WDT files to the active project.", "Build and test the patch.")),
        "models" => Page("WMO / M2 assets", "Manage buildings, world models, doodads, creatures and effects.", Bullets("Checklist", "Include BLP dependencies", "Check skins, animations and particles", "Keep client paths exact", "Convert retroports for the target version")),
        "textures" => Page("BLP textures", "Prepare textures with valid format, alpha and paths.", Bullets("Checklist", "Check alpha channels", "Use suitable dimensions", "Test mipmaps and compression", "Verify the BLP in the target client")),
        "patch" => Page("Patch Builder", "Create reproducible test and release patches.", Steps("Workflow", "Select a patch profile.", "Verify source and target.", "Enter version and description.", "Run the build and inspect the log.", "Test in a separate development client."), Warning("Safety", "Never use the original game client as a working directory.")),
        "backups" => Page("Backups & releases", "Secure project states and publish traceable releases.", Bullets("Recommendations", "Back up before major changes", "Use version numbers", "Separate test and release patches", "Document changelogs and check results")),
        "tasks" => Page("Tasks & GM commands", "Tasks are stored per project; the command library helps with testing.", Section("Tasks", "Switching projects loads the matching task list."), Section("GM commands", "Double-click copies a command. Commands must match the server core.")),
        "ai" => Page("AI assistant", "Use Gemini, OpenAI or local Ollama for project-related assistance.", Bullets("Useful for", "Lua, SQL, C# and C++ drafts", "Error analysis", "Documentation", "Patch and release checklists"), Warning("Privacy", "Do not send passwords, private keys or confidential server data.")),
        "checks" => Page("Project checks & logs", "Verify paths, assets, duplicates, textures and patch readiness.", Bullets("Troubleshooting", "Read the first red build error", "Open logs using the book icon", "Check startup-crash.log after startup failures", "Verify paths and permissions")),
        "map" => Page("Maps & world IDs", "Map ID and map workflow are stored in each project profile.", Section("Current profile", $"{p.Name}: Map ID {p.MapId}, WoW {p.WowVersion}."), Warning("Crash risk", "Missing WDT, ADT, DBC or DB2 data can close the client during teleport.")),
        "discord" => CommunityPage("Discord communities", "Common communities for WoW modding and emulation.", "Client modding, retroporting and discussion", "Map editing and Noggit Red support", "Blender workflows for WoW 3D assets", "Asset export and wow.export support", "Server core and database development"),
        "websites" => WebsitePage("Useful websites", "Documentation, formats and project resources."),
        _ => Page("PDS documentation", "Select a topic on the left.", Section("Active project", p.DisplayName))
    };

    private static WikiPageContent French(string key, ProjectProfile p) => key switch
    {
        "quickstart" => Page("Démarrage rapide", "Configurer la suite pour le projet actif en quelques minutes.", Steps("Workflow", $"Sélectionnez « {p.Name} » ou créez un nouveau profil dans PARAMÈTRES.", "Saisissez la version de WoW, les chemins, les données serveur, l’ID de carte et la version du patch.", "Ajoutez le client et les outils à Quick Launch.", "Créez l’index des assets, une sauvegarde et testez dans un client de développement."), Note("Projet actif", $"{p.Name} • WoW {p.WowVersion} • {p.ProjectRoot}")),
        "about" => Page("Qu’est-ce que PDS ?", "Un centre de commande indépendant du projet pour le modding WoW.", Section("Objectif", "PDS relie fichiers, assets, patches, sauvegardes, tâches, commandes GM, contrôles, outils externes et assistance IA."), Bullets("Fonctions", "Profils de projet séparés", "Version WoW sélectionnable", "Quick Launch modulaire", "Index d’assets et Patch Builder", "Sauvegardes, tâches, wiki et journaux")),
        "requirements" => Page("Configuration requise", "Prérequis pour compiler la suite et modifier WoW.", Bullets("PDS", "Windows 10/11 x64", ".NET 9 SDK ou plus récent", "Droits d’écriture dans les dossiers"), Bullets("Outils", "Un client WoW légal de la version choisie", "wow.export ou outils CASC/MPQ", "Noggit pour les formats compatibles", "Blender/WoW Blender Studio", "Outils BLP et patch selon les besoins"), Warning("Information", "PDS ne contient aucun fichier Blizzard ni core serveur.")),
        "setup" => Page("Configuration initiale", "Configurer les outils globaux une fois et les données par projet.", Steps("Recommandé", "Choisir la langue.", "Configurer Quick Launch.", "Créer ou sélectionner un profil.", "Choisir la version WoW et les chemins.", "Enregistrer et lancer le contrôle du projet.")),
        "projects" => Page("Profils de projet", "Chaque projet est enregistré séparément.", Section("Données par projet", "Nom, version WoW, sous-titre, ID de carte, version du patch, chemins, serveur et tâches."), Steps("Changer de projet", "Sélectionner un projet dans l’en-tête ou les paramètres.", "Le projet actuel est enregistré.", "Les fichiers, assets, sauvegardes, patches, tâches et cartes d’état sont actualisés."), Note("Stockage", "Les profils sont stockés dans %LOCALAPPDATA%\\PDS\\Projects.")),
        "professional" => Page("Modding Hub professionnel", "Pipeline central pour un projet WoW reproductible.",
            Bullets("Fonctions", "Scanner des clients et outils", "Structure sources, staging, base, tests, releases et documentation", "Validation ADT/WDT, WMO, chemins et fichiers", "Release builder avec manifest, changelog et SHA-256"),
            Steps("Workflow", "Analyser l’environnement.", "Enregistrer la configuration.", "Créer la structure professionnelle.", "Modifier assets et cartes.", "Lancer la validation.", "Créer et tester le release.")),
        "quicklaunch" => Page("Gérer Quick Launch", "Ajouter, trier, masquer ou supprimer des programmes.", Bullets("Options", "Fichiers EXE, LNK, BAT ou CMD", "Icône récupérée automatiquement", "Catégorie et paramètres", "Ordre personnalisable", "Liste globale pour tous les projets")),
        "assets" => Page("Assets & wow.export", "Exporter, indexer et retrouver les assets du projet actif.", Steps("Workflow", "Exporter avec wow.export.", "Trier dans Assets ou Exports.", "Créer l’index ASSETS.", "Utiliser recherche, filtres, doublons et export CSV."), Warning("Compatibilité", $"Les exports doivent être adaptés à WoW {p.WowVersion} et conserver les bons chemins client.")),
        "files" => Page("Fichiers & dossiers", "Séparer sources, exports, builds et releases.", Code("Exemple", "ProjectRoot\\\n├─ Assets\\\n├─ Exports\\\n├─ Maps\\\n├─ Patches\\\n├─ Backups\\\n└─ Documentation\\"), Section("Projet actif", p.ProjectRoot)),
        "noggit" => Page("Workflow Noggit", "Modifier les cartes puis les tester dans un patch.", Steps("Workflow", "Utiliser une version Noggit et une listfile compatibles.", "Créer une sauvegarde.", "Modifier terrain, textures, eau et objets.", "Exporter ADT/WDT dans le projet actif.", "Construire et tester le patch.")),
        "models" => Page("Assets WMO / M2", "Gérer bâtiments, modèles, doodads, créatures et effets.", Bullets("Contrôle", "Inclure les BLP", "Vérifier skins, animations et particules", "Conserver les chemins", "Convertir les retroports")),
        "textures" => Page("Textures BLP", "Préparer format, alpha et chemins.", Bullets("Contrôle", "Vérifier l’alpha", "Dimensions adaptées", "Mipmaps et compression", "Tester dans le client cible")),
        "patch" => Page("Patch Builder", "Créer des patches de test et de release reproductibles.", Steps("Workflow", "Choisir le profil.", "Vérifier source et cible.", "Saisir version et description.", "Construire et lire le journal.", "Tester dans un client séparé."), Warning("Sécurité", "Ne jamais utiliser le client original comme dossier de travail.")),
        "backups" => Page("Sauvegardes & releases", "Sécuriser les états du projet.", Bullets("Conseils", "Sauvegarder avant les changements", "Utiliser des versions", "Séparer test et release", "Documenter le changelog")),
        "tasks" => Page("Tâches & commandes GM", "Les tâches sont enregistrées par projet.", Section("Tâches", "Le changement de projet charge la liste correspondante."), Section("Commandes GM", "Un double-clic copie la commande. Elle doit correspondre au core serveur.")),
        "ai" => Page("Assistant IA", "Utiliser Gemini, OpenAI ou Ollama local.", Bullets("Utilisations", "Lua, SQL, C# et C++", "Analyse d’erreurs", "Documentation", "Checklists de release"), Warning("Confidentialité", "Ne transmettez pas de mots de passe ou clés privées.")),
        "checks" => Page("Contrôles & journaux", "Contrôler chemins, assets, doublons, textures et patches.", Bullets("Dépannage", "Lire la première erreur rouge", "Ouvrir les logs avec l’icône livre", "Consulter startup-crash.log", "Vérifier droits et chemins")),
        "map" => Page("Cartes & World IDs", "L’ID de carte appartient au profil de projet.", Section("Profil actuel", $"{p.Name} : ID {p.MapId}, WoW {p.WowVersion}."), Warning("Risque", "Des données WDT, ADT, DBC ou DB2 manquantes peuvent fermer le client.")),
        "discord" => CommunityPage("Communautés Discord", "Communautés courantes du modding et de l’émulation WoW.", "Modding client, retroporting et échanges", "Map editing et support Noggit Red", "Workflows Blender pour WoW", "Export d’assets et support wow.export", "Développement core et base de données"),
        "websites" => WebsitePage("Sites utiles", "Documentation, formats et projets."),
        _ => Page("Documentation PDS", "Choisissez un sujet à gauche.", Section("Projet actif", p.DisplayName))
    };

    private static WikiPageContent Russian(string key, ProjectProfile p) => key switch
    {
        "quickstart" => Page("Быстрый старт", "Настройте программу для активного проекта за несколько минут.", Steps("Порядок", $"Выберите «{p.Name}» или создайте новый профиль в НАСТРОЙКАХ.", "Укажите версию WoW, пути, сервер, ID карты и версию патча.", "Добавьте клиент и инструменты в Quick Launch.", "Постройте индекс ресурсов, создайте копию и протестируйте изменения."), Note("Активный проект", $"{p.Name} • WoW {p.WowVersion} • {p.ProjectRoot}")),
        "about" => Page("Что такое PDS?", "Независимый от проекта центр управления WoW-моддингом.", Section("Назначение", "PDS объединяет файлы, ресурсы, патчи, резервные копии, задачи, GM-команды, проверки, внешние программы и ИИ."), Bullets("Функции", "Раздельные профили проектов", "Выбор версии WoW", "Модульный Quick Launch", "Индекс ресурсов и Patch Builder", "Копии, задачи, wiki и журналы")),
        "requirements" => Page("Системные требования", "Что требуется для сборки и работы.", Bullets("PDS", "Windows 10/11 x64", ".NET 9 SDK или новее", "Права записи в папки проекта"), Bullets("Инструменты", "Легальный клиент выбранной версии WoW", "wow.export или CASC/MPQ-инструменты", "Noggit для поддерживаемых карт", "Blender/WoW Blender Studio", "BLP- и patch-инструменты"), Warning("Важно", "PDS не содержит файлов Blizzard или серверного ядра.")),
        "setup" => Page("Первоначальная настройка", "Глобальные инструменты настраиваются один раз, данные — отдельно для каждого проекта.", Steps("Рекомендуется", "Выберите язык.", "Настройте Quick Launch.", "Создайте или выберите профиль.", "Укажите версию WoW и пути.", "Сохраните и запустите проверку.")),
        "projects" => Page("Профили проектов", "Каждый проект хранится отдельно.", Section("Данные проекта", "Имя, версия WoW, подзаголовок, ID карты, версия патча, пути, сервер и задачи."), Steps("Переключение", "Выберите проект в заголовке или настройках.", "Текущий профиль сохраняется.", "Файлы, ресурсы, копии, патчи, задачи и статусы переключаются."), Note("Хранилище", "Профили находятся в %LOCALAPPDATA%\\PDS\\Projects.")),
        "professional" => Page("Профессиональный Modding Hub", "Центральный pipeline для воспроизводимого WoW-проекта.",
            Bullets("Возможности", "Поиск клиентов и инструментов", "Структура исходников, staging, базы, тестов, релизов и документации", "Проверка ADT/WDT, WMO, путей и файлов", "Release builder с манифестом, changelog и SHA-256"),
            Steps("Workflow", "Проверить среду.", "Сохранить настройки проекта.", "Создать профессиональную структуру.", "Редактировать ресурсы и карты.", "Запустить полную проверку.", "Создать и протестировать релиз.")),
        "quicklaunch" => Page("Настройка Quick Launch", "Добавляйте, сортируйте, скрывайте и удаляйте программы.", Bullets("Возможности", "EXE, LNK, BAT и CMD", "Автоматические значки", "Категории и аргументы", "Настройка порядка", "Общий список для всех проектов")),
        "assets" => Page("Ресурсы и wow.export", "Экспортируйте и индексируйте ресурсы активного проекта.", Steps("Порядок", "Экспортировать через wow.export.", "Разместить в Assets или Exports.", "Построить индекс ASSETS.", "Использовать поиск, фильтры, дубликаты и CSV."), Warning("Совместимость", $"Экспорт должен быть адаптирован к WoW {p.WowVersion} и правильным путям клиента.")),
        "files" => Page("Файлы и папки", "Разделяйте исходники, экспорт, сборки и релизы.", Code("Пример", "ProjectRoot\\\n├─ Assets\\\n├─ Exports\\\n├─ Maps\\\n├─ Patches\\\n├─ Backups\\\n└─ Documentation\\"), Section("Активный проект", p.ProjectRoot)),
        "noggit" => Page("Рабочий процесс Noggit", "Редактируйте карты безопасно и тестируйте патч.", Steps("Порядок", "Использовать совместимые Noggit и listfile.", "Создать резервную копию.", "Изменить ландшафт, текстуры, воду и объекты.", "Экспортировать ADT/WDT в активный проект.", "Собрать и протестировать патч.")),
        "models" => Page("Ресурсы WMO / M2", "Управление зданиями, моделями, doodad, существами и эффектами.", Bullets("Проверка", "Добавить BLP-зависимости", "Проверить skins, анимации и частицы", "Сохранить пути", "Конвертировать retroport")),
        "textures" => Page("Текстуры BLP", "Подготовьте формат, альфа-канал и пути.", Bullets("Проверка", "Альфа-канал", "Размеры", "Mipmaps и компрессия", "Тест в целевом клиенте")),
        "patch" => Page("Patch Builder", "Создавайте воспроизводимые тестовые и релизные патчи.", Steps("Порядок", "Выбрать профиль патча.", "Проверить источник и цель.", "Указать версию и описание.", "Собрать и проверить журнал.", "Протестировать в отдельном клиенте."), Warning("Безопасность", "Не используйте оригинальный клиент как рабочую папку.")),
        "backups" => Page("Копии и релизы", "Сохраняйте состояния проекта.", Bullets("Рекомендации", "Копия перед изменениями", "Номера версий", "Разделение test/release", "Changelog и результаты проверки")),
        "tasks" => Page("Задачи и GM-команды", "Задачи сохраняются отдельно для проекта.", Section("Задачи", "При переключении загружается соответствующий список."), Section("GM-команды", "Двойной щелчок копирует команду. Команда должна соответствовать серверному ядру.")),
        "ai" => Page("ИИ-ассистент", "Используйте Gemini, OpenAI или локальный Ollama.", Bullets("Подходит для", "Lua, SQL, C# и C++", "Анализ ошибок", "Документация", "Списки проверки"), Warning("Конфиденциальность", "Не отправляйте пароли и приватные ключи.")),
        "checks" => Page("Проверки и журналы", "Проверяйте пути, ресурсы, дубликаты, текстуры и готовность патча.", Bullets("Диагностика", "Читайте первую красную ошибку", "Открывайте журнал значком книги", "Проверяйте startup-crash.log", "Проверяйте пути и права")),
        "map" => Page("Карты и World ID", "ID карты хранится в профиле проекта.", Section("Текущий профиль", $"{p.Name}: ID карты {p.MapId}, WoW {p.WowVersion}."), Warning("Риск", "Отсутствующие WDT, ADT, DBC или DB2 могут закрыть клиент.")),
        "discord" => CommunityPage("Discord-сообщества", "Популярные сообщества WoW-моддинга и эмуляции.", "Клиентский моддинг, retroport и общение", "Редактирование карт и Noggit Red", "Blender для WoW-ресурсов", "Экспорт ресурсов и wow.export", "Разработка ядра и базы данных"),
        "websites" => WebsitePage("Полезные сайты", "Документация, форматы и проекты."),
        _ => Page("Документация PDS", "Выберите тему слева.", Section("Активный проект", p.DisplayName))
    };


    private static WikiPageContent PatchHistoryPage(
        string language)
    {
        string title = HistoryText(
            language,
            "Programm-Patch-Historie",
            "Program patch history",
            "Historique des versions",
            "История версий программы");

        string lead = HistoryText(
            language,
            "Die vollständige dokumentierte Reise von v2.0.0 bis v6.2.0 – technisch korrekt, aber mit der nötigen Portion Selbstironie.",
            "The complete documented journey from v2.0.0 to v6.2.0 – technically accurate, with the required amount of self-irony.",
            "Le parcours documenté complet de v2.0.0 à v6.2.0 – techniquement exact, avec la dose nécessaire d’autodérision.",
            "Полная документированная история от v2.0.0 до v6.2.0 — технически точно и с необходимой самоиронией.");

        List<WikiBlock> blocks =
        [
            Note(
                HistoryText(
                    language,
                    "Hinweis des Entwicklers",
                    "Developer note",
                    "Note du développeur",
                    "Заметка разработчика"),
                HistoryText(
                    language,
                    "Neueste Versionen stehen oben. Enthalten sind alle im PDS-Quellpaket und in der Entwicklung dokumentierten Versionsstände. Keine Bugs wurden verletzt – einige wurden lediglich dauerhaft aus dem Gebäude begleitet.",
                    "Newest versions are shown first. This includes every version documented in the PDS source package and development history. No bugs were harmed; several were simply escorted out of the building permanently.",
                    "Les versions les plus récentes sont en haut. Toutes les versions documentées dans les sources et l’historique sont incluses. Aucun bug n’a été blessé ; certains ont simplement été escortés définitivement hors du bâtiment.",
                    "Новые версии находятся сверху. Включены все версии, документированные в исходниках и истории разработки. Ни один баг не пострадал — некоторых просто навсегда вывели из здания.")),
            Section(
                HistoryText(
                    language,
                    "Legende",
                    "Legend",
                    "Légende",
                    "Легенда"),
                HistoryText(
                    language,
                    "Grün steht für neue Funktionen, Gold für mutige Reparaturen und Rot für Fehler, die kurz glaubten, sie hätten gewonnen.",
                    "Green represents new features, gold represents brave repairs and red represents bugs that briefly believed they had won.",
                    "Le vert représente les fonctions, l’or les réparations courageuses et le rouge les bugs qui ont brièvement cru avoir gagné.",
                    "Зелёный — новые функции, золотой — смелые исправления, красный — баги, которые ненадолго поверили в победу.")),
            Release(
                "v5.9.0 • Dark Controls & Selection Fix",
                HistoryText(
                    language,
                    "Die zu hellen Standardzustände von ToggleButtons wurden entfernt. Dropdowns, ausgewählte ComboBox-Einträge und die Bereiche Advanced Tools sowie Quick Launch verwenden jetzt ausschließlich dunkle Midnight-Flächen mit dezenten Cyan-Akzenten. Die Oberfläche leuchtet damit nur noch dort, wo sie tatsächlich etwas zu sagen hat.",
                    "Overly bright default ToggleButton states were removed. Drop-downs, selected ComboBox items, and the Advanced Tools and Quick Launch sections now use dark Midnight surfaces with restrained cyan accents. The interface now glows only where it actually has something to say.",
                    "Les états ToggleButton par défaut trop lumineux ont été supprimés. Les listes déroulantes, les éléments ComboBox sélectionnés et les sections Advanced Tools et Quick Launch utilisent désormais des surfaces Midnight sombres avec des accents cyan discrets. L’interface ne brille plus que là où cela est utile.",
                    "Слишком яркие стандартные состояния ToggleButton удалены. Выпадающие списки, выбранные элементы ComboBox, а также разделы Advanced Tools и Quick Launch теперь используют тёмные поверхности Midnight с умеренными голубыми акцентами. Интерфейс светится только там, где это действительно нужно.")),
            Release(
                "v5.8.0 • Visual Consistency & Readability",
                HistoryText(
                    language,
                    "Das komplette Programm wurde visuell vereinheitlicht. Alle Buttons verwenden jetzt gemeinsame Grundstile, Texte sind eine Schriftstufe größer, feste Buttongrößen wurden entschärft und gekürzte Inhalte zeigen den vollständigen Text als Hinweis. Kurz gesagt: weniger UI-Wildwuchs, mehr Platz für echte Arbeit.",
                    "The complete program received a visual consistency pass. All buttons now use shared base styles, text is one size larger, rigid button dimensions were relaxed, and shortened content exposes the full text in a tooltip. In short: less UI sprawl and more room for actual work.",
                    "L’ensemble du programme a été harmonisé visuellement. Tous les boutons utilisent désormais des styles de base communs, les textes sont agrandis d’un niveau, les dimensions rigides ont été assouplies et les contenus raccourcis affichent le texte complet dans une infobulle. En bref : moins de dispersion visuelle, plus de place pour travailler.",
                    "Вся программа получила единый визуальный стиль. Все кнопки теперь используют общие базовые стили, текст увеличен на один уровень, жёсткие размеры кнопок смягчены, а сокращённый текст полностью отображается во всплывающей подсказке. Короче: меньше визуального хаоса и больше места для работы.")),
            Release(
                "v5.7.0 • Universal Project Profiles",
                HistoryText(
                    language,
                    "PDS ist jetzt sichtbar und technisch core-unabhängig. WoW-Version, Core-Name und Speicherformat können frei eingegeben werden; gängige Optionen bleiben als schnelle Auswahl erhalten. Ein Projekt darf jetzt offiziell alles sein – sogar etwas, das gestern noch niemand kompiliert hatte.",
                    "PDS is now visibly and technically core-independent. WoW version, core name and storage format can be entered freely, while common options remain available for quick selection. A project may now officially be anything—even something nobody had compiled yesterday.",
                    "PDS est désormais visiblement et techniquement indépendant du core. La version de WoW, le nom du core et le format de stockage peuvent être saisis librement, tandis que les options courantes restent disponibles. Un projet peut maintenant être officiellement n’importe quoi — même quelque chose que personne n’avait compilé hier.",
                    "PDS теперь явно и технически не зависит от ядра. Версию WoW, название ядра и формат хранения можно вводить свободно, а распространённые варианты остаются доступны для быстрого выбора. Теперь проект официально может быть чем угодно — даже тем, что вчера ещё никто не компилировал.")),
            Release(
                "v5.6.0 • Resizable Saved Detail Panels",
                HistoryText(
                    language,
                    "Dateivorschau, Asset-Hinweise und Mapping-Tile-Details lassen sich jetzt per Trennlinie in der Breite anpassen. Jede Breite wird gespeichert – PDS merkt sich nun sogar, wie viel Ellbogenfreiheit Details brauchen.",
                    "File preview, asset issue details and mapping tile details can now be resized with a splitter. Every width is saved—PDS now even remembers how much elbow room details need.",
                    "L’aperçu des fichiers, les détails des problèmes d’assets et les détails des tuiles peuvent maintenant être redimensionnés avec un séparateur. Chaque largeur est mémorisée — PDS se souvient même de l’espace nécessaire aux détails.",
                    "Предпросмотр файлов, детали проблем ассетов и сведения о тайлах теперь можно изменять по ширине разделителем. Каждая ширина сохраняется — PDS теперь помнит даже необходимое место для деталей.")),
            Release(
                "v5.5.0 • Context Details Panels",
                HistoryText(
                    language,
                    "Dateivorschau, Asset-Hinweise und Mapping-Tile-Details erscheinen jetzt nur bei einer Auswahl. Tabellen bekommen wieder Luft – die Seitenpanels haben gelernt, nicht ungefragt im Raum zu stehen.",
                    "File preview, asset issue details and mapping tile details now appear only after a selection. Tables get their space back—the side panels learned not to stand around uninvited.",
                    "L’aperçu des fichiers, les détails des problèmes d’assets et les détails des tuiles de carte n’apparaissent maintenant qu’après une sélection. Les tableaux respirent à nouveau — les panneaux latéraux ont appris à ne pas s’imposer.",
                    "Предпросмотр файлов, детали проблем ассетов и сведения о тайлах карты теперь появляются только после выбора. Таблицы снова получили место — боковые панели научились не стоять без приглашения.")),
            Release(
                "v5.4.0 • Contextual Action Bar",
                HistoryText(
                    language,
                    "Jede Seite zeigt jetzt nur noch ihre wichtigste Aktion. Seltene Funktionen wohnen im More-Menü – die Oberfläche wurde leiser, ohne dass Werkzeuge verschwunden sind.",
                    "Each page now shows only its most important action. Rarely used functions live in the More menu—the interface became quieter without losing tools.",
                    "Chaque page n’affiche désormais que son action principale. Les fonctions moins fréquentes vivent dans le menu More — l’interface est plus calme sans perdre d’outils.",
                    "Каждая страница теперь показывает только главное действие. Редкие функции переехали в меню More — интерфейс стал спокойнее, не потеряв инструменты.")),
            Release(
                "v5.3.0 • Distraction-Free Focus Mode",
                HistoryText(
                    language,
                    "Header, Seitenleiste, Seitenkopf und Footer können jetzt gemeinsam verschwinden. Mapping und Tabellen bekommen die große Bühne – PDS hat gelernt, wann es besser ist, einfach aus dem Weg zu gehen.",
                    "Header, sidebar, page header and footer can now disappear together. Mapping and tables get the full stage—PDS learned when it is better to simply get out of the way.",
                    "L’en-tête, la barre latérale, le titre de page et le pied de page peuvent maintenant disparaître ensemble. Les cartes et tableaux profitent de toute la scène — PDS sait désormais quand s’effacer.",
                    "Шапка, боковая панель, заголовок страницы и нижняя строка теперь могут исчезнуть вместе. Карты и таблицы получают всё пространство — PDS научился вовремя отходить в сторону.")),
            Release(
                "v5.2.0 • Collapsible Focus Sidebar",
                HistoryText(
                    language,
                    "Die Seitenleiste kann jetzt auf eine ruhige Symbolleiste schrumpfen. Mehr Platz für Assets und Karten, weniger Menü im Gesicht – PDS hat gelernt, sich dünn zu machen, ohne Funktionen zu verlieren.",
                    "The sidebar can now shrink into a calm icon rail. More room for assets and maps, less menu in your face—PDS learned to slim down without losing features.",
                    "La barre latérale peut maintenant se réduire en rail d’icônes. Plus de place pour les assets et les cartes, moins de menu devant les yeux — PDS sait désormais se faire discret sans perdre de fonctions.",
                    "Боковая панель теперь сворачивается в аккуратную полосу значков. Больше места для ассетов и карт, меньше меню перед глазами — PDS научился становиться компактнее без потери функций.")),
            Release(
                "v5.1.3 • Task Card Removal",
                HistoryText(
                    language,
                    "Der Projektumschalter bekam endlich genug Ellbogenfreiheit, die Fensterknöpfe zogen aus dem Entwicklerprofil aus und Dashboard-Aufgaben müssen nicht mehr in einer leeren Halle nach dem Ausgang suchen.",
                    "The project switcher finally received enough elbow room, the window controls moved out of the developer profile, and dashboard tasks no longer have to search for the exit in an empty hall.",
                    "Le sélecteur de projet a enfin obtenu assez d’espace, les boutons de fenêtre ont quitté le profil développeur et les tâches du tableau de bord ne cherchent plus la sortie dans une salle vide.",
                    "Переключатель проектов наконец получил достаточно места, кнопки окна переехали из профиля разработчика, а задачи на панели больше не ищут выход в пустом зале.")),
            Release(
                "v5.1.0 • Focused Workspace UI",
                HistoryText(
                    language,
                    "Die horizontale Menü-Autobahn wurde in eine ruhige Seitenleiste umgebaut. Dashboard, Untermenüs und Aktionen zeigen jetzt nur noch das, was gerade gebraucht wird. PDS hat offiziell gelernt, auch einmal leise zu sein.",
                    "The horizontal navigation highway became a calm sidebar. Dashboard, submenus and actions now reveal only what is needed. PDS has officially learned how to be quiet sometimes.",
                    "L’autoroute de navigation horizontale est devenue une barre latérale calme. Le tableau de bord, les sous-menus et les actions n’affichent plus que le nécessaire. PDS a officiellement appris à rester discret.",
                    "Горизонтальная магистраль навигации превратилась в спокойную боковую панель. Панель управления, подменю и действия показывают только нужное. PDS официально научился иногда молчать.")),
            Release(
                "v5.0.0 • Midnight Modern UI",
                HistoryText(
                    language,
                    "PDS wechselte vom grellen Neon-Grün zu einem ruhigeren Midnight-Design mit Navy, Cyan und klarer Statusfarbgebung. Die Benutzeroberfläche hat ihre Sonnenbrille abgelegt – die Augen der Community dürfen sich erholen.",
                    "PDS moved from bright neon green to a calmer Midnight design with navy, cyan and clear status colors. The interface removed its sunglasses so the community’s eyes can recover.",
                    "PDS est passé du vert néon intense à un design Midnight plus calme, avec du bleu nuit, du cyan et des couleurs d’état claires. L’interface a retiré ses lunettes de soleil pour reposer les yeux de la communauté.",
                    "PDS перешёл от яркого неоново-зелёного к спокойному Midnight-дизайну с тёмно-синим, голубым и понятными статусными цветами. Интерфейс снял солнечные очки, чтобы глаза сообщества отдохнули.")),
            Release(
                "v4.1.0 • Client Deployment & Rollback Center",
                HistoryText(
                    language,
                    "Patches können jetzt mit SHA-256-Vergleich, automatischem Backup und echtem Rollback in den Entwicklungsclient übertragen werden. Der Satz ‚Ich kopiere das schnell manuell‘ wurde vorsorglich in Quarantäne verschoben.",
                    "Patches can now be deployed to the development client with SHA-256 comparison, automatic backup and real rollback. The phrase ‘I will quickly copy it manually’ has been placed in quarantine.",
                    "Les patchs peuvent maintenant être déployés avec comparaison SHA-256, sauvegarde automatique et véritable rollback. La phrase « je vais le copier rapidement à la main » a été placée en quarantaine.",
                    "Патчи теперь устанавливаются в клиент разработки с SHA-256 сравнением, автоматической резервной копией и настоящим откатом. Фраза «я быстро скопирую вручную» отправлена в карантин.")),
            Release(
                "v4.0.0 • Modding Pipeline Center",
                HistoryText(
                    language,
                    "Export, Assets, Mapping, Datenbank, Baseline, Backup, Patch und Release laufen jetzt in einer gemeinsamen Pipeline-Analyse zusammen. Neun einzelne Baustellen bekamen endlich einen Raid-Leader.",
                    "Export, assets, mapping, database, baseline, backup, patch and release now meet in one pipeline analysis. Nine separate work sites finally got a raid leader.",
                    "Export, assets, mapping, base de données, baseline, sauvegarde, patch et release sont réunis dans une seule pipeline. Neuf chantiers ont enfin trouvé un chef de raid.",
                    "Экспорт, ресурсы, карты, база данных, baseline, резервная копия, патч и релиз объединены в одной pipeline. Девять отдельных задач наконец получили рейд-лидера.")),
            Release(
                "v3.9.0 • Project Health Center",
                HistoryText(
                    language,
                    "Ein zentrales Health Center bewertet jetzt Projektstruktur, Clients, Toolchain, Assets, Mapping, Backups, Releases und Change-Tracker in einer gemeinsamen Ampelübersicht. PDS kann nun offiziell besorgt schauen, bevor der Entwickler es tun muss.",
                    "A central Health Center now evaluates project structure, clients, toolchain, assets, mapping, backups, releases and the Change Tracker in one dashboard. PDS can now look concerned before the developer has to.",
                    "Un centre de santé central évalue maintenant structure, clients, outils, assets, cartes, sauvegardes, releases et Change Tracker. PDS peut désormais s’inquiéter avant le développeur.",
                    "Центр состояния теперь проверяет структуру, клиенты, инструменты, ресурсы, карты, резервные копии, релизы и Change Tracker. PDS теперь может начать беспокоиться раньше разработчика.")),
            Release(
                "v3.8.0 • Project Change Tracker",
                HistoryText(
                    language,
                    "PDS erstellt jetzt projektbezogene SHA-256-Baselines und zeigt neue, geänderte sowie gelöschte Dateien vor Patch und Release. Der Satz „Ich glaube, ich habe nur eine Datei geändert“ benötigt nun Beweise.",
                    "PDS now creates project-specific SHA-256 baselines and shows new, modified and deleted files before patch and release. The sentence ‘I think I only changed one file’ now requires evidence.",
                    "PDS crée désormais des baselines SHA-256 par projet et affiche les fichiers nouveaux, modifiés et supprimés avant le patch et la release. La phrase « je crois n’avoir modifié qu’un fichier » exige maintenant des preuves.",
                    "PDS теперь создаёт SHA-256 baseline для каждого проекта и показывает новые, изменённые и удалённые файлы перед патчем и релизом. Фраза «кажется, я изменил только один файл» теперь требует доказательств.")),
            Release(
                "v3.7.2 • Wiki History Syntax Fix",
                HistoryText(
                    language,
                    "Eine fehlende Klammer in der Patch-Historie wurde ergänzt. Der Compiler suchte sie bis v2.0.0 – sie stand aber gemütlich bei der Legende und tat unschuldig.",
                    "A missing parenthesis in the patch history was restored. The compiler searched all the way down to v2.0.0, while it was relaxing beside the legend and pretending innocence.",
                    "Une parenthèse manquante dans l’historique a été restaurée. Le compilateur l’a cherchée jusqu’à v2.0.0, alors qu’elle se reposait près de la légende en faisant l’innocente.",
                    "Пропущенная скобка в истории версий возвращена. Компилятор искал её до v2.0.0, а она спокойно сидела возле легенды и делала невинный вид.")),
            Release(
                "v3.7.1 • Release Thread Safety Fix",
                HistoryText(
                    language,
                    "Check Readiness und Build Release lesen WPF-Felder jetzt ausschließlich auf dem UI-Thread und übergeben nur eingefrorene Daten-Snapshots an die Hintergrundarbeit. Der Release-Thread darf wieder arbeiten, aber nicht mehr an den Knöpfen herumfummeln.",
                    "Check Readiness and Build Release now read WPF fields only on the UI thread and pass frozen data snapshots to background work. The release thread may work again, but it is no longer allowed to touch the buttons.",
                    "Check Readiness et Build Release lisent désormais les champs WPF uniquement sur le thread UI et transmettent des instantanés figés au travail en arrière-plan. Le thread de release peut travailler, mais plus toucher aux boutons.",
                    "Check Readiness и Build Release теперь читают поля WPF только в UI-потоке и передают фоновой задаче замороженные снимки данных. Потоку релиза снова разрешили работать, но запретили трогать кнопки.")),
            Release(
                "v3.7.0 • Wiki Patch History",
                HistoryText(
                    language,
                    "Das Wiki erinnert sich jetzt an jede dokumentierte PDS-Version. Damit kann niemand mehr behaupten, der weiße Button sei schon immer Teil des Designs gewesen.",
                    "The wiki now remembers every documented PDS version. Nobody can claim the white button was always part of the design.",
                    "Le wiki se souvient désormais de chaque version documentée de PDS. Plus personne ne pourra prétendre que le bouton blanc faisait partie du design depuis toujours.",
                    "Wiki теперь помнит каждую документированную версию PDS. Больше никто не скажет, что белая кнопка всегда была частью дизайна.")),
            Release(
                "v3.6.1 • Release Readiness Build Fix",
                HistoryText(
                    language,
                    "Der falsche Localization-Aufruf wurde ersetzt und die Versionsanzeigen wurden synchronisiert. Eine einzige fehlende Methode hatte sich kurz als Endboss beworben.",
                    "The wrong Localization call was replaced and version labels were synchronized. One missing method briefly applied for the final-boss position.",
                    "L’appel Localization incorrect a été remplacé et les versions ont été synchronisées. Une seule méthode manquante s’était brièvement prise pour le boss final.",
                    "Неверный вызов Localization заменён, версии синхронизированы. Один отсутствующий метод ненадолго решил стать финальным боссом.")),
            Release(
                "v3.6.0 • Release Readiness Center",
                HistoryText(
                    language,
                    "Projekt, Assets, Mapping, Backups und Patch-Inhalt werden vor dem Release gemeinsam geprüft. Der Release-Button verlangt jetzt Papiere, Stempel und einen halbwegs aufgeräumten Ordner.",
                    "Project, assets, mapping, backups and patch content are checked together before release. The release button now demands paperwork, stamps and a reasonably tidy folder.",
                    "Projet, assets, mapping, sauvegardes et contenu du patch sont vérifiés avant la release. Le bouton de release exige maintenant des papiers, des tampons et un dossier à peu près rangé.",
                    "Проект, ресурсы, карты, резервные копии и патч проверяются перед релизом. Кнопка релиза теперь требует документы, печати и хотя бы немного порядка.")),
            Release(
                "v3.5.1 • Map Validation Action Fix",
                HistoryText(
                    language,
                    "Datei anzeigen und Details kopieren funktionieren nun auch bei 100 Prozent Readiness. Eine fehlerfreie Karte ist kein Grund mehr, die Buttons in Urlaub zu schicken.",
                    "Reveal file and copy details now work even at 100 percent readiness. A perfect map no longer sends the buttons on vacation.",
                    "Afficher le fichier et copier les détails fonctionnent même à 100 % de readiness. Une carte parfaite n’envoie plus les boutons en vacances.",
                    "Показ файла и копирование деталей работают даже при 100% готовности. Идеальная карта больше не отправляет кнопки в отпуск.")),
            Release(
                "v3.5.0 • Map Validation Center",
                HistoryText(
                    language,
                    "WDT, ADT, Tiles, Komponenten und Release-Bereitschaft erhielten Score, Fehlerliste und Berichte. Die Karte bekommt jetzt ein Zeugnis, aber ohne Elternsprechtag.",
                    "WDT, ADT, tiles, components and release readiness gained scores, issue lists and reports. The map now receives a report card without a parent meeting.",
                    "WDT, ADT, tuiles, composants et readiness disposent maintenant d’un score et de rapports. La carte reçoit un bulletin, sans réunion des parents.",
                    "WDT, ADT, тайлы, компоненты и готовность получили оценку и отчёты. Карта теперь получает табель, но без родительского собрания.")),
            Release(
                "v3.4.3 • Mapping File Association Fix",
                HistoryText(
                    language,
                    "ADT und WDT werden im Explorer markiert statt über Windows-Dateizuordnungen gestartet. Der Windows Media Player wurde höflich aus dem Mapping-Team entlassen.",
                    "ADT and WDT files are revealed in Explorer instead of launched through Windows associations. Windows Media Player was politely removed from the mapping team.",
                    "Les fichiers ADT et WDT sont affichés dans l’Explorateur au lieu d’utiliser les associations Windows. Windows Media Player a été poliment retiré de l’équipe mapping.",
                    "ADT и WDT теперь показываются в Проводнике, а не запускаются через ассоциации Windows. Windows Media Player вежливо исключён из команды картографии.")),
            Release(
                "v3.4.2 • Mapping Open Folder & Theme Fix",
                HistoryText(
                    language,
                    "Open Folder öffnet nun tatsächlich einen Ordner und die Aktionsbuttons passen zum Neon-Theme. Eine revolutionäre Funktion, laut Forschungsabteilung.",
                    "Open Folder now actually opens a folder and the action buttons match the neon theme. A revolutionary feature according to the research department.",
                    "Open Folder ouvre désormais réellement un dossier et les boutons respectent le thème néon. Une fonction révolutionnaire selon le département recherche.",
                    "Open Folder теперь действительно открывает папку, а кнопки соответствуют неоновой теме. Революция, по версии исследовательского отдела.")),
            Release(
                "v3.4.1 • Mapping Layout Fix",
                HistoryText(
                    language,
                    "Der Mapping-Kopfbereich und das 2x2-Aktionsfeld bekamen mehr Platz. Texte dürfen seitdem wieder vollständig am Bildschirm teilnehmen.",
                    "The mapping header and 2x2 action area gained more space. Text is once again allowed to fully participate on screen.",
                    "L’en-tête mapping et la zone d’actions 2x2 ont gagné de la place. Les textes ont de nouveau le droit d’apparaître entièrement.",
                    "Шапка Mapping и блок действий 2x2 получили больше места. Текстам снова разрешили помещаться целиком.")),
            Release(
                "v3.4.0 • 64×64 ADT Map Overview",
                HistoryText(
                    language,
                    "Eine grafische 64×64-Tile-Matrix, WDT/WDL-Erkennung und Tile-Details wurden hinzugefügt. PDS konnte nun endlich Schach spielen, allerdings nur mit ADTs.",
                    "A graphical 64×64 tile matrix, WDT/WDL detection and tile details were added. PDS could finally play chess, but only with ADTs.",
                    "Une matrice graphique 64×64, la détection WDT/WDL et les détails des tuiles ont été ajoutés. PDS pouvait enfin jouer aux échecs, uniquement avec des ADT.",
                    "Добавлены матрица 64×64, поиск WDT/WDL и детали тайлов. PDS наконец научился играть в шахматы, но только файлами ADT.")),
            Release(
                "v3.3.1 • Asset Actions Function Fix",
                HistoryText(
                    language,
                    "Asset-Index, Abhängigkeitsanalyse, Duplikate und Export zeigen nun Fortschritt und verständliche Fehler. Stilles Nichtstun wurde aus der Feature-Liste entfernt.",
                    "Asset indexing, dependency analysis, duplicates and export now show progress and useful errors. Silent inactivity was removed from the feature list.",
                    "Index, dépendances, doublons et export affichent désormais la progression et les erreurs. L’inaction silencieuse a été retirée de la liste des fonctions.",
                    "Индекс, зависимости, дубликаты и экспорт теперь показывают прогресс и ошибки. Молчаливое бездействие удалено из списка функций.")),
            Release(
                "v3.3.0 • Asset Dependency Analyzer",
                HistoryText(
                    language,
                    "M2, SKIN, WMO, Gruppen, BLP-Verweise, verwaiste Dateien und SHA-256-Duplikate werden analysiert. Assets müssen sich nun gegenseitig als Freunde bestätigen.",
                    "M2, SKIN, WMO, groups, BLP references, orphaned files and SHA-256 duplicates are analyzed. Assets now have to confirm each other as friends.",
                    "M2, SKIN, WMO, groupes, références BLP, fichiers orphelins et doublons SHA-256 sont analysés. Les assets doivent maintenant se confirmer comme amis.",
                    "Анализируются M2, SKIN, WMO, группы, ссылки BLP, осиротевшие файлы и дубликаты SHA-256. Ресурсы теперь обязаны подтверждать дружбу.")),
            Release(
                "v3.2.0 • Global Command Palette",
                HistoryText(
                    language,
                    "Strg+K durchsucht Seiten, Programme, Projekte, Befehle, Wiki, Assets und Dateien. Die Suite erhielt damit ihre eigene kleine Suchmaschine ohne Werbeanzeigen.",
                    "Ctrl+K searches pages, programs, projects, commands, wiki, assets and files. The suite gained its own small search engine without advertisements.",
                    "Ctrl+K recherche pages, programmes, projets, commandes, wiki, assets et fichiers. La suite possède son petit moteur de recherche sans publicité.",
                    "Ctrl+K ищет страницы, программы, проекты, команды, wiki, ресурсы и файлы. У программы появилась собственная поисковая система без рекламы.")),
            Release(
                "v3.1.6 • Path Detection Thread Fix",
                HistoryText(
                    language,
                    "WPF-Felder werden vor Task.Run ausgelesen, statt aus dem Hintergrund-Thread angefasst zu werden. Der Thread bekam Hausverbot im UI.",
                    "WPF fields are read before Task.Run instead of touched from the worker thread. The worker thread was banned from the UI.",
                    "Les champs WPF sont lus avant Task.Run au lieu d’être touchés par le thread de fond. Le thread de travail est désormais interdit dans l’interface.",
                    "Поля WPF читаются до Task.Run, а не из фонового потока. Фоновому потоку запретили трогать интерфейс.")),
            Release(
                "v3.1.5 • Automatic Path Detection",
                HistoryText(
                    language,
                    "WoW-Clients, Workspace, Projektordner und Listfiles werden automatisch gesucht und farbig geprüft. PDS begann, auf Laufwerken Detektiv zu spielen.",
                    "WoW clients, workspace, project folders and listfiles are automatically detected and validated. PDS started playing detective across drives.",
                    "Clients WoW, workspace, dossiers de projet et listfiles sont détectés et vérifiés automatiquement. PDS a commencé à jouer au détective sur les disques.",
                    "Клиенты WoW, workspace, папки проектов и listfile автоматически ищутся и проверяются. PDS начал играть в детектива по дискам.")),
            Release(
                "v3.1.4 • Setup ComboBox Theme Fix",
                HistoryText(
                    language,
                    "Dropdowns erhielten einen echten ToggleButton und deaktivierte Schaltflächen verloren ihre weißen Flächen. WPF-Standardgrau wurde zurück in den Keller geschickt.",
                    "Dropdowns gained a real toggle button and disabled controls lost their white surfaces. Default WPF gray was sent back to the basement.",
                    "Les listes ont reçu un vrai bouton et les contrôles désactivés ont perdu leurs surfaces blanches. Le gris WPF par défaut est retourné à la cave.",
                    "Выпадающие списки получили настоящий toggle, а отключённые кнопки лишились белых поверхностей. Стандартный серый WPF отправлен в подвал.")),
            Release(
                "v3.1.3 • Wizard Dropdown & Checkbox Fix",
                HistoryText(
                    language,
                    "WoW-Versionen, gängige Cores und eigene Neon-Checkboxen wurden ergänzt. Die weißen Kästchen mussten ihre Schlüsselkarte abgeben.",
                    "WoW versions, common cores and custom neon checkboxes were added. The white boxes had to surrender their access badges.",
                    "Les versions WoW, cores courants et cases néon ont été ajoutés. Les cases blanches ont dû rendre leur badge d’accès.",
                    "Добавлены версии WoW, популярные ядра и неоновые чекбоксы. Белые квадраты сдали пропуска.")),
            Release(
                "v3.1.2 • First-Start Splash Close Fix",
                HistoryText(
                    language,
                    "Der Splashscreen wird vor Hauptfenster und Wizard vollständig geschlossen. Fünf Sekunden bedeuten seitdem wieder fünf Sekunden und nicht Festanstellung.",
                    "The splash screen now closes before the main window and wizard. Five seconds once again means five seconds, not permanent employment.",
                    "Le splash se ferme avant la fenêtre principale et l’assistant. Cinq secondes signifient à nouveau cinq secondes, pas un contrat permanent.",
                    "Заставка закрывается до главного окна и мастера. Пять секунд снова означают пять секунд, а не постоянную работу.")),
            Release(
                "v3.1.1 • Setup Wizard Theme Fix",
                HistoryText(
                    language,
                    "Weiße ComboBox-Flächen wurden in das dunkle Neon-Theme integriert. Das Setup sah danach weniger nach Druckertreiber von 2007 aus.",
                    "White ComboBox surfaces were integrated into the dark neon theme. Setup looked less like a 2007 printer driver afterward.",
                    "Les zones blanches des ComboBox ont rejoint le thème néon sombre. L’assistant ressemblait moins à un pilote d’imprimante de 2007.",
                    "Белые поля ComboBox встроены в тёмную неоновую тему. Мастер стал меньше похож на драйвер принтера 2007 года.")),
            Release(
                "v3.1.0 • Setup & Stability Center",
                HistoryText(
                    language,
                    "Einrichtungsassistent, Autosave, Recovery, Health Score und Diagnosepakete kamen hinzu. PDS lernte, nach einem Absturz so zu tun, als sei alles geplant gewesen.",
                    "Setup wizard, autosave, recovery, health score and diagnostic packages were added. PDS learned to act as if every crash had been planned.",
                    "Assistant, autosave, récupération, score de santé et diagnostics ont été ajoutés. PDS a appris à faire croire que chaque crash était prévu.",
                    "Добавлены мастер, автосохранение, восстановление, оценка состояния и диагностика. PDS научился делать вид, что каждый сбой был запланирован.")),
            Release(
                "v3.0.1 • Hub Listfile Build Fix",
                HistoryText(
                    language,
                    "Ein fehlender Steuerelementname im Modding Hub wurde korrigiert. Der Compiler bekam seinen HubListfileBox und hörte endlich auf zu schreien.",
                    "A missing control name in the Modding Hub was fixed. The compiler received its HubListfileBox and finally stopped yelling.",
                    "Un nom de contrôle manquant dans le Modding Hub a été corrigé. Le compilateur a reçu son HubListfileBox et a enfin cessé de crier.",
                    "Исправлено отсутствующее имя элемента в Modding Hub. Компилятор получил HubListfileBox и наконец перестал кричать.")),
            Release(
                "v3.0.0 • Professional Modding Workspace",
                HistoryText(
                    language,
                    "Toolchain-Scanner, Projektstruktur, Validierung, Release-Builder und professionelle Workflows wurden gebündelt. Aus dem Tool wurde offiziell eine Kommandozentrale.",
                    "Toolchain scanner, project structure, validation, release builder and professional workflows were combined. The tool officially became a command center.",
                    "Scanner d’outils, structure de projet, validation, release builder et workflows professionnels ont été réunis. L’outil est officiellement devenu un centre de commandement.",
                    "Сканер инструментов, структура проекта, проверки, релиз-сборщик и профессиональные процессы объединены. Инструмент официально стал командным центром.")),
            Release(
                "v2.6.1 • Clean Project Switcher",
                HistoryText(
                    language,
                    "Die Projektauswahl oben rechts bekam mehr Höhe, klare Informationen und saubere Abstände. Projektnamen müssen sich seitdem nicht mehr ducken.",
                    "The project selector gained more height, clearer information and cleaner spacing. Project names no longer need to crouch.",
                    "Le sélecteur de projet a gagné en hauteur, clarté et espacement. Les noms de projet n’ont plus besoin de se baisser.",
                    "Переключатель проектов получил больше высоты и ясности. Названиям проектов больше не нужно пригибаться.")),
            Release(
                "v2.6.0 • Multi-Project & Multilingual Wiki",
                HistoryText(
                    language,
                    "Projekte wurden getrennt gespeichert, WoW-Versionen frei wählbar und das Wiki mehrsprachig. PDS entdeckte Profile und wurde plötzlich sehr organisiert.",
                    "Projects were stored separately, WoW versions became selectable and the wiki became multilingual. PDS discovered profiles and became suspiciously organized.",
                    "Les projets ont été séparés, les versions WoW choisissables et le wiki multilingue. PDS a découvert les profils et est devenu étrangement organisé.",
                    "Проекты стали храниться отдельно, версии WoW выбираются, wiki стало многоязычным. PDS открыл профили и подозрительно организовался.")),
            Release(
                "v2.5.0 • Wiki Guide & Discord Hub",
                HistoryText(
                    language,
                    "Das Handbuch wurde ausgebaut und wichtige Modding-Communities wurden gesammelt. Der Hilfe-Bereich bekam Freunde, aber keine Moderatorenrechte.",
                    "The handbook was expanded and important modding communities were collected. The help section gained friends but no moderator permissions.",
                    "Le manuel a été développé et les communautés importantes regroupées. L’aide s’est fait des amis, sans droits de modération.",
                    "Руководство расширено, важные сообщества собраны. Раздел помощи нашёл друзей, но не получил права модератора.")),
            Release(
                "v2.4.5 • Wiki Foundation",
                HistoryText(
                    language,
                    "Die erste große PDS-Dokumentation zog direkt in die Oberfläche ein. README-Dateien mussten nun nicht mehr jedes Geheimnis alleine tragen.",
                    "The first major PDS documentation moved into the interface. README files no longer had to carry every secret alone.",
                    "La première grande documentation PDS a intégré l’interface. Les README n’avaient plus à porter seuls tous les secrets.",
                    "Первая большая документация PDS появилась в интерфейсе. README больше не пришлось хранить все тайны в одиночку.")),
            Release(
                "v2.4.4 • .NET 9 Build Fix",
                HistoryText(
                    language,
                    "Die Build-Skripte erkannten das installierte .NET-9-SDK korrekt. Die Nummer 9 durfte endlich am Eingang vorbei.",
                    "Build scripts correctly detected the installed .NET 9 SDK. Number nine was finally allowed through the door.",
                    "Les scripts détectaient correctement le SDK .NET 9. Le chiffre neuf a enfin été autorisé à entrer.",
                    "Скрипты сборки правильно обнаруживали .NET 9 SDK. Девятку наконец пропустили через вход.")),
            Release(
                "v2.4.3 • Splash Transparency Fix",
                HistoryText(
                    language,
                    "Schwarze Rechtecke und harte Kanten rund um das Startlogo wurden reduziert. Das Logo hörte auf, in einem schwarzen Umzugskarton anzureisen.",
                    "Black rectangles and hard edges around the startup logo were reduced. The logo stopped arriving inside a black moving box.",
                    "Les rectangles noirs et bords durs du logo ont été réduits. Le logo a cessé d’arriver dans un carton noir.",
                    "Чёрные прямоугольники и резкие края заставки уменьшены. Логотип перестал приезжать в чёрной коробке.")),
            Release(
                "v2.4.2 • Splash Soft Edge Fix",
                HistoryText(
                    language,
                    "Die Seiten des Splash-Artworks wurden weicher in den Hintergrund eingeblendet. Der Hardcut wurde wegen mangelnder Teamfähigkeit versetzt.",
                    "The splash artwork edges were blended more softly into the background. The hard cut was reassigned for poor teamwork.",
                    "Les bords du splash ont été fondus plus doucement. La coupure brutale a été mutée pour manque d’esprit d’équipe.",
                    "Края заставки стали мягче сливаться с фоном. Резкий обрез отправили в другой отдел за плохую командную работу.")),
            Release(
                "v2.4.1 • Splash Frame Fix",
                HistoryText(
                    language,
                    "PNG-Frames und transparente Startgrafiken wurden zuverlässiger geladen. Das Logo erschien nun ohne gelegentliche Tarnkappe.",
                    "PNG frames and transparent startup graphics loaded more reliably. The logo stopped occasionally wearing an invisibility cloak.",
                    "Les frames PNG et images transparentes se chargeaient mieux. Le logo a cessé de porter parfois une cape d’invisibilité.",
                    "PNG-кадры и прозрачные изображения загружались надёжнее. Логотип перестал иногда надевать плащ-невидимку.")),
            Release(
                "v2.4.0 • Animated Startup Splash",
                HistoryText(
                    language,
                    "Eine fünfsekündige animierte PDS-Startsequenz wurde eingebaut. Der Programmstart bekam mehr Drama als manche Raid-Zwischensequenz.",
                    "A five-second animated PDS startup sequence was added. Launching the program gained more drama than some raid cinematics.",
                    "Une séquence animée de cinq secondes a été ajoutée. Le démarrage est devenu plus dramatique que certaines cinématiques de raid.",
                    "Добавлена пятисекундная анимация запуска. Старт программы стал драматичнее некоторых рейдовых сцен.")),
            Release(
                "v2.3.1 • Gold Button Alignment Fix",
                HistoryText(
                    language,
                    "Goldene Buttontexte wurden vertikal sauber ausgerichtet. Die Beschriftungen hörten auf, langsam durch den Boden zu sinken.",
                    "Golden button text was vertically aligned. Labels stopped slowly sinking through the floor.",
                    "Les textes dorés ont été correctement centrés. Les libellés ont cessé de s’enfoncer lentement dans le sol.",
                    "Золотые надписи выровнены по вертикали. Текст перестал медленно проваливаться сквозь пол.")),
            Release(
                "v2.3.0 • Modular Quick Launch & Page Polish",
                HistoryText(
                    language,
                    "Quick Launch wurde modular, Programmsymbole wurden automatisch übernommen und Assets/Befehle erhielten professionellere Seiten. Die Seitenleiste bekam endlich Inventarverwaltung.",
                    "Quick Launch became modular, program icons were detected automatically and asset/command pages were polished. The sidebar finally gained inventory management.",
                    "Quick Launch est devenu modulaire, les icônes automatiques et les pages assets/commandes plus professionnelles. La barre latérale a enfin obtenu une gestion d’inventaire.",
                    "Quick Launch стал модульным, иконки определялись автоматически, страницы ресурсов и команд улучшены. Боковая панель получила управление инвентарём.")),
            Release(
                "v2.2.0 • WoW Pages & Multilanguage",
                HistoryText(
                    language,
                    "Assets, Befehle und Einstellungen wurden im neuen WoW-Stil überarbeitet und mehrere Sprachen ergänzt. PDS begann international zu leuchten.",
                    "Assets, commands and settings were redesigned in the WoW style and multiple languages were added. PDS started glowing internationally.",
                    "Assets, commandes et paramètres ont été refaits dans le style WoW et plusieurs langues ajoutées. PDS a commencé à briller à l’international.",
                    "Ресурсы, команды и настройки переработаны в стиле WoW, добавлены языки. PDS начал светиться международно.")),
            Release(
                "v2.1.0 • WoW Visual Overhaul",
                HistoryText(
                    language,
                    "Header, Navigation, Karten, Hintergründe und Panels erhielten den großen Azeroth-Neon-Umbau. Die Oberfläche wechselte von Werkzeug zu Raid-Interface.",
                    "Header, navigation, cards, backgrounds and panels received the major Azeroth neon overhaul. The interface went from tool to raid UI.",
                    "Header, navigation, cartes, fonds et panneaux ont reçu la grande refonte néon Azeroth. L’interface est passée d’outil à UI de raid.",
                    "Шапка, навигация, карточки, фон и панели получили большой неоновый стиль Азерота. Интерфейс превратился из утилиты в рейдовую панель.")),
            Release(
                "v2.0.11 • Assistant Panel Icon Fix",
                HistoryText(
                    language,
                    "Projektprüfung und KI-Assistent bekamen Schraubenschlüssel- und Robotersymbole im Panelkopf. Der Roboter bestand darauf, offiziell vorgestellt zu werden.",
                    "Project checks and the AI assistant received wrench and robot icons. The robot insisted on a formal introduction.",
                    "La vérification et l’assistant IA ont reçu des icônes clé et robot. Le robot a exigé une présentation officielle.",
                    "Проверка проекта и ИИ-ассистент получили значки ключа и робота. Робот настоял на официальном представлении.")),
            Release(
                "v2.0.10 • Dashboard Space Rebalance",
                HistoryText(
                    language,
                    "Nach dem Entfernen des Dashboard-Patch-Builders wurden Browser und Panels neu verteilt. Freier Platz wurde erfolgreich vor der spontanen Wiederbesiedlung geschützt.",
                    "After removing the dashboard Patch Builder, browsers and panels were redistributed. Empty space was protected from spontaneous recolonization.",
                    "Après le retrait du Patch Builder du dashboard, les panneaux ont été redistribués. L’espace libre a été protégé contre une recolonisation spontanée.",
                    "После удаления Patch Builder с панели пространство перераспределено. Свободное место защитили от самопроизвольного заселения.")),
            Release(
                "v2.0.9 • Dashboard Layout & Compile Fix",
                HistoryText(
                    language,
                    "Verwaiste PatchBuilder-Steuerelemente wurden aus dem Code entfernt und das neue Layout wieder kompilierbar gemacht. Zwölf Fehler verließen gleichzeitig das Gebäude.",
                    "Orphaned PatchBuilder controls were removed and the new layout compiled again. Twelve errors left the building at once.",
                    "Les contrôles PatchBuilder orphelins ont été retirés et le layout recompilait. Douze erreurs ont quitté le bâtiment ensemble.",
                    "Осиротевшие элементы PatchBuilder удалены, layout снова собирался. Двенадцать ошибок одновременно покинули здание.")),
            Release(
                "v2.0.8 • Header Log Book & Dashboard Cleanup",
                HistoryText(
                    language,
                    "Das Logbuch wanderte neben PDS in den Header und der Patch Builder verschwand aus der Übersicht, blieb aber im Menü. Das Buch bekam einen besseren Sitzplatz als manche Tools.",
                    "The log book moved beside PDS in the header and Patch Builder left the dashboard while staying in navigation. The book received a better seat than some tools.",
                    "Le livre des logs a rejoint PDS dans le header et le Patch Builder a quitté le dashboard tout en restant au menu. Le livre a obtenu une meilleure place que certains outils.",
                    "Книга логов переместилась рядом с PDS, а Patch Builder ушёл с панели, но остался в меню. Книга получила место лучше некоторых инструментов.")),
            Release(
                "v2.0.7 • Active Navigation Glow",
                HistoryText(
                    language,
                    "Der aktive Menüpunkt erhielt Unterstrich und pulsierenden Neon-Glow. Die Navigation lernte damit, eindeutig zu sagen: Du bist hier.",
                    "The active navigation item gained an underline and pulsing neon glow. Navigation learned to clearly say: you are here.",
                    "L’élément actif a reçu un soulignement et une lueur pulsante. La navigation a appris à dire clairement : vous êtes ici.",
                    "Активный пункт получил подчёркивание и пульсирующее свечение. Навигация научилась ясно говорить: вы здесь.")),
            Release(
                "v2.0.6 • Asset List Theme Fix",
                HistoryText(
                    language,
                    "Asset-Listen und ListView-Elemente wurden vollständig dunkel und neon-grün gestaltet. Die letzte weiße Spalte wurde bei Tageslicht gefasst.",
                    "Asset lists and ListView items were fully themed dark and neon green. The final white column was caught in daylight.",
                    "Les listes d’assets ont reçu le thème sombre néon complet. La dernière colonne blanche a été capturée en plein jour.",
                    "Списки ресурсов получили тёмную неоновую тему. Последнюю белую колонку поймали при дневном свете.")),
            Release(
                "v2.0.5 • Quick Launch Alignment Fix",
                HistoryText(
                    language,
                    "Icons, Programmnamen und Abstände im Quick Launch wurden sauber ausgerichtet. Jedes Werkzeug bekam seinen eigenen Parkplatz.",
                    "Icons, program names and spacing in Quick Launch were aligned. Every tool received its own parking space.",
                    "Icônes, noms et espacements de Quick Launch ont été alignés. Chaque outil a reçu sa place de parking.",
                    "Иконки, названия и интервалы Quick Launch выровнены. Каждый инструмент получил своё парковочное место.")),
            Release(
                "v2.0.4 • Dashboard Controls Fix",
                HistoryText(
                    language,
                    "Eigene Neon-Checkboxen und Scrollbars ersetzten helle WPF-Standards. Das Dashboard musste nun nicht mehr zwischen Cyberpunk und Bürosoftware wählen.",
                    "Custom neon checkboxes and scrollbars replaced bright WPF defaults. The dashboard no longer had to choose between cyberpunk and office software.",
                    "Cases et scrollbars néon ont remplacé les standards WPF clairs. Le dashboard n’avait plus à choisir entre cyberpunk et logiciel de bureau.",
                    "Неоновые чекбоксы и полосы прокрутки заменили светлые стандартные WPF. Панели больше не пришлось выбирать между киберпанком и офисной программой.")),
            Release(
                "v2.0.3 • Visual Readability Fix",
                HistoryText(
                    language,
                    "Dateibaum, ComboBoxen und Diagramme wurden lesbarer und besser skaliert. Texte erhielten offiziell das Recht, nicht abgeschnitten zu werden.",
                    "File tree, combo boxes and charts became more readable and better scaled. Text officially gained the right not to be clipped.",
                    "Arborescence, ComboBox et graphiques sont devenus plus lisibles. Le texte a officiellement obtenu le droit de ne pas être coupé.",
                    "Дерево файлов, ComboBox и диаграммы стали читабельнее. Текст официально получил право не быть обрезанным.")),
            Release(
                "v2.0.2 • XAML Start Fix",
                HistoryText(
                    language,
                    "Startprobleme aus XAML-Ereignissen wurden durch Initialisierungsprüfungen behoben. Die Oberfläche wartete erstmals, bis sie wirklich existierte.",
                    "Startup problems caused by XAML events were fixed with initialization guards. The interface finally waited until it actually existed.",
                    "Les problèmes de démarrage liés aux événements XAML ont été corrigés par des gardes d’initialisation. L’interface attendait enfin d’exister.",
                    "Проблемы запуска из-за событий XAML исправлены проверками инициализации. Интерфейс наконец ждал, пока действительно появится.")),
            Release(
                "v2.0.1 • Startup Fix",
                HistoryText(
                    language,
                    "Konfiguration, Startprotokoll und Crashbehandlung wurden robuster. PDS lernte seinen ersten wichtigen Satz: Bitte nicht sofort abstürzen.",
                    "Configuration, startup logging and crash handling became more robust. PDS learned its first important sentence: please do not crash immediately.",
                    "Configuration, journal de démarrage et gestion des crashs ont été renforcés. PDS a appris sa première phrase importante : ne plante pas tout de suite.",
                    "Конфигурация, журнал запуска и обработка сбоев стали надёжнее. PDS выучил первую важную фразу: пожалуйста, не падай сразу.")),
            Release(
                "v2.0.0 • Real WPF UI Foundation",
                HistoryText(
                    language,
                    "Die echte WPF-Suite mit Dashboard, Quick Launch, Dateien, Assets, Patch Builder, Backups, Aufgaben, Befehlen, Wiki und Einstellungen entstand. Alles begann mit viel Neon und sehr wenig Schlaf.",
                    "The real WPF suite with dashboard, Quick Launch, files, assets, Patch Builder, backups, tasks, commands, wiki and settings was born. It all started with lots of neon and very little sleep.",
                    "La vraie suite WPF avec dashboard, Quick Launch, fichiers, assets, Patch Builder, sauvegardes, tâches, commandes, wiki et paramètres est née. Tout a commencé avec beaucoup de néon et très peu de sommeil.",
                    "Появилась настоящая WPF-система с панелью, Quick Launch, файлами, ресурсами, Patch Builder, копиями, задачами, командами, wiki и настройками. Всё началось с большого количества неона и малого количества сна."))
        ];

        return new WikiPageContent(
            title,
            lead,
            blocks);
    }

    private static string HistoryText(
        string language,
        string german,
        string english,
        string french,
        string russian) =>
        Localization.Normalize(language) switch
        {
            "en" => english,
            "fr" => french,
            "ru" => russian,
            _ => german
        };

    private static WikiPageContent CommunityPage(string title, string lead, string general, string noggit, string blender, string export, string server) =>
        Page(title, lead,
            Note("External communities", "Invite links can change. Follow each server’s rules and never publish credentials or protected project files."),
            Discord("WoW Modding Community", general, "https://discord.gg/Dnrztg7dCZ"),
            Discord("Noggit Red", noggit, "https://discord.gg/Tk2TpN8CaF"),
            Discord("Noggit", noggit, "https://discord.gg/UbdFHyM"),
            Discord("WoW Blender Studio", blender, "https://discord.gg/SBEDRXrSnd"),
            Discord("wow.export Support", export, "https://discord.gg/kC3EzAYBtf"),
            Discord("TrinityCore", server, "https://discord.trinitycore.org"),
            Discord("AzerothCore", server, "https://discord.gg/XUx7X3tU"),
            Discord("TSWoW", server, "https://discord.gg/M89n6TZh9x"),
            Discord("WarcraftXL", export, "https://discord.gg/549DpN5GDz"),
            Discord("WoWUIDev", "Addons, UI and Lua development", "https://discord.gg/txUg39Vhc6"));

    private static WikiPageContent WebsitePage(string title, string lead) =>
        Page(title, lead,
            Website("WoWDev Wiki", "Client formats and technical documentation", "https://wowdev.wiki"),
            Website("WoTLK Modding Wiki", "WotLK tutorials, workflows and communities", "https://wotlkdev.github.io/wiki/"),
            Website("WoW Modding Forum", "Tutorials, retroporting and resources", "https://www.wowmodding.net/"),
            Website("wow.export", "Official downloads and information", "https://www.kruithne.net/wow.export"),
            Website("TrinityCore", "Server core documentation and community", "https://trinitycore.org/"),
            Website("AzerothCore", "Wiki, modules and server development", "https://www.azerothcore.org/"));

    private static WikiPageContent Page(string title, string lead, params WikiBlock[] blocks) =>
        new(title, lead, blocks);
    private static WikiBlock Section(string title, string text) => new(WikiBlockKind.Section, title, text);
    private static WikiBlock Bullets(string title, params string[] items) => new(WikiBlockKind.Bullets, title, Items: items);
    private static WikiBlock Steps(string title, params string[] items) => new(WikiBlockKind.Steps, title, Items: items);
    private static WikiBlock Note(string title, string text) => new(WikiBlockKind.Note, title, text);
    private static WikiBlock Warning(string title, string text) => new(WikiBlockKind.Warning, title, text);
    private static WikiBlock Code(string title, string text) => new(WikiBlockKind.Code, title, text);
    private static WikiBlock Discord(string title, string text, string url) => new(WikiBlockKind.Discord, title, text, Url: url);
    private static WikiBlock Website(string title, string text, string url) => new(WikiBlockKind.Website, title, text, Url: url);
    private static WikiBlock Release(string title, string text) => new(WikiBlockKind.Release, title, text);
}
