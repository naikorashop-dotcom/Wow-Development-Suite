using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ProjectChangeTrackerService
{
    private static readonly HashSet<string> IgnoredDirectoryNames = new(
        StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        ".idea",
        ".projectx",
        "bin",
        "obj",
        "node_modules",
        "temp",
        "tmp"
    };

    private static readonly HashSet<string> IgnoredFileNames = new(
        StringComparer.OrdinalIgnoreCase)
    {
        "Thumbs.db",
        "desktop.ini",
        ".DS_Store"
    };

    private readonly string _snapshotRoot = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "PDS",
        "ChangeTracking");

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public ProjectChangeBaselineInfo GetBaselineInfo(string projectId)
    {
        string path = GetSnapshotPath(projectId);

        if (!File.Exists(path))
        {
            return new ProjectChangeBaselineInfo
            {
                Exists = false,
                SnapshotPath = path
            };
        }

        try
        {
            ProjectChangeSnapshot? snapshot = JsonSerializer.Deserialize<ProjectChangeSnapshot>(
                File.ReadAllText(path),
                _jsonOptions);

            if (snapshot is null)
            {
                return new ProjectChangeBaselineInfo
                {
                    Exists = false,
                    SnapshotPath = path
                };
            }

            return new ProjectChangeBaselineInfo
            {
                Exists = true,
                SnapshotPath = path,
                CreatedAt = snapshot.CreatedAt,
                FileCount = snapshot.Files.Count,
                ProjectRoot = snapshot.ProjectRoot
            };
        }
        catch (Exception ex)
        {
            App.WriteLog(
                $"Change-Tracker-Baseline konnte nicht gelesen werden: {path}",
                ex);

            return new ProjectChangeBaselineInfo
            {
                Exists = false,
                SnapshotPath = path
            };
        }
    }

    public async Task<ProjectChangeSnapshot> CreateBaselineAsync(
        ProjectProfile project,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ValidateProject(project);

        ScanResult scan = await ScanProjectAsync(
            project,
            progress,
            cancellationToken);

        ProjectChangeSnapshot snapshot = new()
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            ProjectRoot = Path.GetFullPath(project.ProjectRoot),
            CreatedAt = DateTime.Now,
            Files = scan.Files.Values
                .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };

        Directory.CreateDirectory(_snapshotRoot);

        string snapshotPath = GetSnapshotPath(project.Id);
        string temporaryPath = snapshotPath + ".tmp";

        await File.WriteAllTextAsync(
            temporaryPath,
            JsonSerializer.Serialize(snapshot, _jsonOptions),
            Encoding.UTF8,
            cancellationToken);

        File.Move(
            temporaryPath,
            snapshotPath,
            overwrite: true);

        progress?.Report(
            $"Baseline gespeichert: {snapshot.Files.Count:N0} Dateien");

        return snapshot;
    }

    public async Task<ProjectChangeReport> CompareAsync(
        ProjectProfile project,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ValidateProject(project);

        ProjectChangeSnapshot? baseline = LoadSnapshot(project.Id);
        string snapshotPath = GetSnapshotPath(project.Id);

        if (baseline is null)
        {
            return new ProjectChangeReport
            {
                ProjectId = project.Id,
                ProjectName = project.Name,
                ProjectRoot = project.ProjectRoot,
                BaselinePath = snapshotPath,
                BaselineExists = false,
                ComparedAt = DateTime.Now,
                Messages =
                [
                    "Für dieses Projekt existiert noch keine Baseline."
                ]
            };
        }

        ScanResult current = await ScanProjectAsync(
            project,
            progress,
            cancellationToken);

        Dictionary<string, ProjectChangeFileRecord> oldFiles = baseline.Files
            .GroupBy(
                file => NormalizeRelative(file.RelativePath),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);

        HashSet<string> paths = new(
            oldFiles.Keys,
            StringComparer.OrdinalIgnoreCase);

        paths.UnionWith(current.Files.Keys);

        List<ProjectFileChange> changes = [];

        foreach (string relativePath in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            oldFiles.TryGetValue(relativePath, out ProjectChangeFileRecord? oldFile);
            current.Files.TryGetValue(relativePath, out ProjectChangeFileRecord? newFile);

            string status;

            if (oldFile is null)
            {
                status = "New";
            }
            else if (newFile is null)
            {
                status = "Deleted";
            }
            else if (!string.Equals(
                         oldFile.Sha256,
                         newFile.Sha256,
                         StringComparison.OrdinalIgnoreCase))
            {
                status = "Modified";
            }
            else
            {
                status = "Unchanged";
            }

            changes.Add(new ProjectFileChange
            {
                Status = status,
                RelativePath = relativePath,
                FullPath = Path.Combine(
                    project.ProjectRoot,
                    relativePath.Replace('/', Path.DirectorySeparatorChar)),
                Extension = Path.GetExtension(relativePath)
                    .TrimStart('.')
                    .ToUpperInvariant(),
                OldSize = oldFile?.Size ?? 0,
                NewSize = newFile?.Size ?? 0,
                OldModifiedUtc = oldFile?.ModifiedUtc,
                NewModifiedUtc = newFile?.ModifiedUtc,
                OldHash = oldFile?.Sha256 ?? string.Empty,
                NewHash = newFile?.Sha256 ?? string.Empty
            });
        }

        changes = changes
            .OrderBy(change => StatusRank(change.Status))
            .ThenBy(change => change.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ProjectChangeReport report = new()
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            ProjectRoot = Path.GetFullPath(project.ProjectRoot),
            BaselinePath = snapshotPath,
            BaselineCreatedAt = baseline.CreatedAt,
            ComparedAt = DateTime.Now,
            BaselineExists = true,
            NewCount = changes.Count(change => change.Status == "New"),
            ModifiedCount = changes.Count(change => change.Status == "Modified"),
            DeletedCount = changes.Count(change => change.Status == "Deleted"),
            UnchangedCount = changes.Count(change => change.Status == "Unchanged"),
            SkippedFileCount = current.SkippedFileCount,
            TotalDeltaBytes = changes.Sum(change => change.DeltaBytes),
            Changes = changes,
            Messages = current.Messages
        };

        progress?.Report(
            $"Vergleich abgeschlossen: {report.ChangedCount:N0} Änderungen");

        return report;
    }

    public void DeleteBaseline(string projectId)
    {
        string path = GetSnapshotPath(projectId);

        if (File.Exists(path))
            File.Delete(path);
    }

    public void ExportJson(
        ProjectChangeReport report,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination) ??
            Environment.CurrentDirectory);

        File.WriteAllText(
            destination,
            JsonSerializer.Serialize(report, _jsonOptions),
            Encoding.UTF8);
    }

    public void ExportHtml(
        ProjectChangeReport report,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination) ??
            Environment.CurrentDirectory);

        StringBuilder html = new();
        html.AppendLine("<!doctype html>");
        html.AppendLine("<html lang=\"de\"><head><meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        html.AppendLine("<title>PDS Change Tracker</title>");
        html.AppendLine(
            "<style>" +
            "body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:0;padding:28px}" +
            "h1,h2{color:#91ff46}.muted{color:#819486}code{color:#75dff5;word-break:break-all}" +
            ".cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(145px,1fr));gap:10px;margin:20px 0}" +
            ".card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}" +
            ".number{font-size:28px;font-weight:600}.new{color:#8cff3f}.modified{color:#f0d05c}.deleted{color:#ff806f}.unchanged{color:#75dff5}" +
            "table{width:100%;border-collapse:collapse;background:#030806;margin-top:12px}" +
            "th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}" +
            "th{color:#9cff43;background:#07150a}" +
            "</style></head><body>");

        html.AppendLine($"<h1>PDS Change Tracker</h1>");
        html.AppendLine(
            $"<div class=\"muted\">{H(report.ProjectName)} · Vergleich {H(report.ComparedAt.ToString("yyyy-MM-dd HH:mm:ss"))}</div>");
        html.AppendLine(
            $"<div class=\"muted\">Baseline: {H(report.BaselineCreatedAt.ToString("yyyy-MM-dd HH:mm:ss"))}</div>");
        html.AppendLine($"<div><code>{H(report.ProjectRoot)}</code></div>");

        html.AppendLine("<div class=\"cards\">");
        AppendCard(html, "Neu", report.NewCount, "new");
        AppendCard(html, "Geändert", report.ModifiedCount, "modified");
        AppendCard(html, "Gelöscht", report.DeletedCount, "deleted");
        AppendCard(html, "Unverändert", report.UnchangedCount, "unchanged");
        AppendCard(html, "Dateien gesamt", report.TotalFileCount, string.Empty);
        html.AppendLine("</div>");

        html.AppendLine("<h2>Dateiänderungen</h2>");
        html.AppendLine(
            "<table><thead><tr><th>Status</th><th>Datei</th><th>Typ</th>" +
            "<th>Alt</th><th>Neu</th><th>Differenz</th><th>Alter Hash</th><th>Neuer Hash</th></tr></thead><tbody>");

        foreach (ProjectFileChange change in report.Changes)
        {
            string css = change.Status.ToLowerInvariant();
            html.AppendLine(
                $"<tr><td class=\"{H(css)}\">{H(change.Status)}</td>" +
                $"<td><code>{H(change.RelativePath)}</code></td>" +
                $"<td>{H(change.Extension)}</td>" +
                $"<td>{H(change.OldSizeText)}</td>" +
                $"<td>{H(change.NewSizeText)}</td>" +
                $"<td>{H(change.DeltaText)}</td>" +
                $"<td><code>{H(change.OldHashShort)}</code></td>" +
                $"<td><code>{H(change.NewHashShort)}</code></td></tr>");
        }

        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private async Task<ScanResult> ScanProjectAsync(
        ProjectProfile project,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        string root = Path.GetFullPath(project.ProjectRoot);
        HashSet<string> excludedRoots = BuildExcludedRoots(project);
        Dictionary<string, ProjectChangeFileRecord> files = new(
            StringComparer.OrdinalIgnoreCase);
        List<string> messages = [];
        int skipped = 0;
        int scanned = 0;

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        IEnumerable<string> candidates;

        try
        {
            candidates = Directory.EnumerateFiles(root, "*", options);
        }
        catch (Exception ex)
        {
            throw new IOException(
                $"Der Projektordner konnte nicht gelesen werden: {root}",
                ex);
        }

        foreach (string path in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (ShouldIgnore(path, root, excludedRoots))
                continue;

            try
            {
                FileInfo info = new(path);
                string relative = NormalizeRelative(
                    Path.GetRelativePath(root, path));

                string hash = await CalculateHashAsync(
                    path,
                    cancellationToken);

                files[relative] = new ProjectChangeFileRecord
                {
                    RelativePath = relative,
                    Size = info.Length,
                    ModifiedUtc = info.LastWriteTimeUtc,
                    Sha256 = hash
                };

                scanned++;

                if (scanned % 25 == 0)
                {
                    progress?.Report(
                        $"{scanned:N0} Dateien geprüft · {relative}");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                skipped++;

                if (messages.Count < 25)
                {
                    messages.Add(
                        $"Übersprungen: {path} · {ex.Message}");
                }
            }
        }

        return new ScanResult(files, skipped, messages);
    }

    private static HashSet<string> BuildExcludedRoots(ProjectProfile project)
    {
        HashSet<string> roots = new(StringComparer.OrdinalIgnoreCase);

        AddExcludedRoot(roots, project.BackupRoot);
        AddExcludedRoot(roots, project.ReleaseRoot);

        return roots;
    }

    private static void AddExcludedRoot(
        ISet<string> roots,
        string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            roots.Add(NormalizeAbsolute(path));
        }
        catch
        {
            // Invalid optional paths are simply not excluded.
        }
    }

    private static bool ShouldIgnore(
        string filePath,
        string projectRoot,
        ISet<string> excludedRoots)
    {
        string absolute = NormalizeAbsolute(filePath);

        foreach (string excluded in excludedRoots)
        {
            if (IsBelow(absolute, excluded))
                return true;
        }

        string relative;

        try
        {
            relative = Path.GetRelativePath(projectRoot, absolute);
        }
        catch
        {
            return true;
        }

        string[] segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
            return true;

        if (IgnoredFileNames.Contains(segments[^1]))
            return true;

        return segments
            .Take(Math.Max(0, segments.Length - 1))
            .Any(IgnoredDirectoryNames.Contains);
    }

    private static bool IsBelow(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(
            root + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private ProjectChangeSnapshot? LoadSnapshot(string projectId)
    {
        string path = GetSnapshotPath(projectId);

        if (!File.Exists(path))
            return null;

        try
        {
            ProjectChangeSnapshot? snapshot = JsonSerializer.Deserialize<ProjectChangeSnapshot>(
                File.ReadAllText(path),
                _jsonOptions);

            if (snapshot is null || snapshot.SchemaVersion != 1)
                return null;

            snapshot.Files ??= [];
            return snapshot;
        }
        catch (Exception ex)
        {
            App.WriteLog(
                $"Change-Tracker-Snapshot konnte nicht geladen werden: {path}",
                ex);
            return null;
        }
    }

    private string GetSnapshotPath(string projectId)
    {
        string safeId = string.IsNullOrWhiteSpace(projectId)
            ? "unknown-project"
            : new string(projectId
                .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
                .ToArray());

        return Path.Combine(
            _snapshotRoot,
            safeId + ".json");
    }

    private static async Task<string> CalculateHashAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = new(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 1024 * 1024,
            useAsync: true);

        using SHA256 sha = SHA256.Create();
        byte[] hash = await sha.ComputeHashAsync(
            stream,
            cancellationToken);

        return Convert.ToHexString(hash);
    }

    private static void ValidateProject(ProjectProfile project)
    {
        if (string.IsNullOrWhiteSpace(project.Id))
            throw new InvalidOperationException("Das Projekt besitzt keine gültige ID.");

        if (string.IsNullOrWhiteSpace(project.ProjectRoot) ||
            !Directory.Exists(project.ProjectRoot))
        {
            throw new DirectoryNotFoundException(
                $"Der Projektordner existiert nicht: {project.ProjectRoot}");
        }
    }

    private static string NormalizeRelative(string path) =>
        path.Replace('\\', '/').TrimStart('/');

    private static string NormalizeAbsolute(string path) =>
        Path.GetFullPath(path)
            .TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);

    private static int StatusRank(string status) => status switch
    {
        "New" => 0,
        "Modified" => 1,
        "Deleted" => 2,
        _ => 3
    };

    private static void AppendCard(
        StringBuilder html,
        string title,
        int value,
        string css)
    {
        html.AppendLine(
            $"<div class=\"card\"><div class=\"muted\">{H(title)}</div>" +
            $"<div class=\"number {H(css)}\">{value:N0}</div></div>");
    }

    private static string H(string? value) =>
        WebUtility.HtmlEncode(value ?? string.Empty);

    private sealed record ScanResult(
        Dictionary<string, ProjectChangeFileRecord> Files,
        int SkippedFileCount,
        List<string> Messages);
}
