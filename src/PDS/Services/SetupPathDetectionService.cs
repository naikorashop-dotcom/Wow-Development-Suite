using PDS.Models;

namespace PDS.Services;

public sealed class SetupPathDetectionService
{
    private static readonly string[] WowExecutables =
    [
        "Wow.exe",
        "WowClassic.exe",
        "WowT.exe",
        "Wow-64.exe"
    ];

    private static readonly string[] DevelopmentKeywords =
    [
        "dev",
        "development",
        "mod",
        "modding",
        "test",
        "custom",
        "project"
    ];

    public SetupPathDetectionResult Detect(
        string? workspaceHint,
        string? projectHint,
        string? projectName)
    {
        HashSet<string> locations = new(
            StringComparer.OrdinalIgnoreCase);

        AddExistingPath(locations, workspaceHint);
        AddExistingPath(locations, projectHint);

        foreach (string path in BuildKnownLocations())
            AddExistingPath(locations, path);

        foreach (string root in locations.ToList())
        {
            foreach (string child in EnumerateInterestingChildren(root))
                AddExistingPath(locations, child);
        }

        List<string> clientCandidates = locations
            .Where(IsWowClientDirectory)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetClientPriority)
            .ThenBy(path => path.Length)
            .ToList();

        string originalClient = clientCandidates
            .FirstOrDefault(path => !LooksLikeDevelopmentClient(path))
            ?? clientCandidates.FirstOrDefault()
            ?? string.Empty;

        string developmentClient = clientCandidates
            .FirstOrDefault(path =>
                !path.Equals(
                    originalClient,
                    StringComparison.OrdinalIgnoreCase) &&
                LooksLikeDevelopmentClient(path))
            ?? clientCandidates.FirstOrDefault(path =>
                !path.Equals(
                    originalClient,
                    StringComparison.OrdinalIgnoreCase))
            ?? string.Empty;

        string workspace = ResolveWorkspace(
            workspaceHint,
            projectHint,
            locations);

        string safeProjectName = MakeSafeFolderName(
            string.IsNullOrWhiteSpace(projectName)
                ? "New Project"
                : projectName.Trim());

        string projectRoot = !string.IsNullOrWhiteSpace(projectHint)
            ? projectHint.Trim()
            : Path.Combine(workspace, safeProjectName);

        string listfile = FindListfile(
            workspace,
            projectRoot,
            locations);

        return new SetupPathDetectionResult
        {
            WorkspaceRoot = workspace,
            ProjectRoot = projectRoot,
            OriginalClientRoot = originalClient,
            DevelopmentClientRoot = developmentClient,
            ListfilePath = listfile,
            ClientCandidateCount = clientCandidates.Count,
            CheckedLocationCount = locations.Count
        };
    }

    public static bool IsWowClientDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) ||
            !Directory.Exists(directory))
        {
            return false;
        }

        foreach (string executable in WowExecutables)
        {
            if (File.Exists(Path.Combine(directory, executable)))
                return true;
        }

        string[] productFolders =
        [
            "_retail_",
            "_classic_",
            "_classic_era_",
            "_ptr_",
            "_beta_"
        ];

        foreach (string productFolder in productFolders)
        {
            string nested = Path.Combine(directory, productFolder);

            foreach (string executable in WowExecutables)
            {
                if (File.Exists(Path.Combine(nested, executable)))
                    return true;
            }
        }

        return Directory.Exists(Path.Combine(directory, "Data")) &&
               Directory.EnumerateFiles(
                       directory,
                       "Wow*.exe",
                       SearchOption.TopDirectoryOnly)
                   .Any();
    }

    private static IEnumerable<string> BuildKnownLocations()
    {
        List<string> roots = [];

        AddEnvironmentFolder(
            roots,
            Environment.SpecialFolder.ProgramFiles);
        AddEnvironmentFolder(
            roots,
            Environment.SpecialFolder.ProgramFilesX86);
        AddEnvironmentFolder(
            roots,
            Environment.SpecialFolder.MyDocuments);
        AddEnvironmentFolder(
            roots,
            Environment.SpecialFolder.DesktopDirectory);
        AddEnvironmentFolder(
            roots,
            Environment.SpecialFolder.UserProfile);

        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady &&
                    drive.DriveType is DriveType.Fixed or DriveType.Removable)
                {
                    roots.Add(drive.RootDirectory.FullName);
                }
            }
        }
        catch
        {
            // Unavailable drives are ignored.
        }

        string[] relativeCandidates =
        [
            "World of Warcraft",
            Path.Combine("Games", "World of Warcraft"),
            Path.Combine("Games", "WoW"),
            "WoW",
            "WoW 3.3.5a",
            "WoW Development",
            Path.Combine("WoW Development", "01_Client"),
            Path.Combine("WoW Development", "01_Client", "Original"),
            Path.Combine("WoW Development", "01_Client", "Dev"),
            Path.Combine("WoW Development", "01_Client", "Development"),
            Path.Combine("WoW Development", "01_Client", "Original_Client"),
            Path.Combine("WoW Development", "01_Client", "Dev_Client")
        ];

        foreach (string root in roots
                     .Where(path => !string.IsNullOrWhiteSpace(path))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            yield return root;

            foreach (string relative in relativeCandidates)
                yield return Path.Combine(root, relative);
        }
    }

    private static IEnumerable<string> EnumerateInterestingChildren(
        string root)
    {
        if (!Directory.Exists(root))
            yield break;

        IEnumerable<string> children;

        try
        {
            children = Directory
                .EnumerateDirectories(
                    root,
                    "*",
                    SearchOption.TopDirectoryOnly)
                .Take(80)
                .ToList();
        }
        catch
        {
            yield break;
        }

        foreach (string child in children)
        {
            string name = Path
                .GetFileName(child)
                .ToLowerInvariant();

            if (name.Contains("wow") ||
                name.Contains("warcraft") ||
                name.Contains("client") ||
                name.Contains("game"))
            {
                yield return child;
            }
        }
    }

    private static string ResolveWorkspace(
        string? workspaceHint,
        string? projectHint,
        IEnumerable<string> locations)
    {
        if (!string.IsNullOrWhiteSpace(workspaceHint))
            return workspaceHint.Trim();

        if (!string.IsNullOrWhiteSpace(projectHint))
        {
            try
            {
                DirectoryInfo? parent =
                    Directory.GetParent(projectHint.Trim());

                if (parent is not null)
                    return parent.FullName;
            }
            catch
            {
                // Continue with detected workspace candidates.
            }
        }

        string? detected = locations.FirstOrDefault(path =>
            Directory.Exists(path) &&
            Path.GetFileName(path).Equals(
                "WoW Development",
                StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(detected))
            return detected;

        string documents = Environment.GetFolderPath(
            Environment.SpecialFolder.MyDocuments);

        return Path.Combine(documents, "WoW Development");
    }

    private static string FindListfile(
        string workspace,
        string projectRoot,
        IEnumerable<string> locations)
    {
        List<string> roots =
        [
            workspace,
            projectRoot,
            .. locations.Where(path =>
                Directory.Exists(path) &&
                (Path.GetFileName(path).Contains(
                     "Tools",
                     StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(path).Contains(
                     "Noggit",
                     StringComparison.OrdinalIgnoreCase)))
        ];

        string[] exactNames =
        [
            "community-listfile.csv",
            "community-listfile.txt",
            "wow-listfile.csv",
            "wow-listfile.txt",
            "listfile.csv",
            "listfile.txt"
        ];

        foreach (string root in roots
                     .Where(path => !string.IsNullOrWhiteSpace(path))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string found = FindFileLimited(
                root,
                exactNames,
                maximumDepth: 3);

            if (!string.IsNullOrWhiteSpace(found))
                return found;
        }

        return string.Empty;
    }

    private static string FindFileLimited(
        string root,
        IReadOnlyCollection<string> fileNames,
        int maximumDepth)
    {
        if (!Directory.Exists(root))
            return string.Empty;

        Queue<(string Directory, int Depth)> queue = new();
        queue.Enqueue((root, 0));
        int visited = 0;

        while (queue.Count > 0 && visited < 250)
        {
            (string directory, int depth) = queue.Dequeue();
            visited++;

            foreach (string fileName in fileNames)
            {
                string candidate = Path.Combine(directory, fileName);

                if (File.Exists(candidate))
                    return candidate;
            }

            if (depth >= maximumDepth)
                continue;

            try
            {
                foreach (string child in Directory
                             .EnumerateDirectories(
                                 directory,
                                 "*",
                                 SearchOption.TopDirectoryOnly)
                             .Take(50))
                {
                    queue.Enqueue((child, depth + 1));
                }
            }
            catch
            {
                // Inaccessible directories are skipped.
            }
        }

        return string.Empty;
    }

    private static bool LooksLikeDevelopmentClient(string path)
    {
        string normalized = path.ToLowerInvariant();

        return DevelopmentKeywords.Any(keyword =>
            normalized.Contains(keyword));
    }

    private static int GetClientPriority(string path)
    {
        int score = 100;
        string normalized = path.ToLowerInvariant();

        if (normalized.Contains("wow development"))
            score -= 25;
        if (normalized.Contains("01_client"))
            score -= 20;
        if (normalized.Contains("3.3.5"))
            score -= 10;
        if (LooksLikeDevelopmentClient(path))
            score += 5;

        return score;
    }

    private static void AddEnvironmentFolder(
        ICollection<string> roots,
        Environment.SpecialFolder folder)
    {
        string path = Environment.GetFolderPath(folder);

        if (!string.IsNullOrWhiteSpace(path))
            roots.Add(path);
    }

    private static void AddExistingPath(
        ISet<string> paths,
        string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string fullPath = Path.GetFullPath(path.Trim());

            if (Directory.Exists(fullPath))
                paths.Add(fullPath);
        }
        catch
        {
            // Invalid paths are ignored during detection.
        }
    }

    private static string MakeSafeFolderName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();

        string safe = new(
            value.Select(character =>
                    invalid.Contains(character)
                        ? '_'
                        : character)
                .ToArray());

        return string.IsNullOrWhiteSpace(safe)
            ? "New Project"
            : safe.Trim();
    }
}
