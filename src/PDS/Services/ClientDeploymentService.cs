using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ClientDeploymentService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mpq", ".adt", ".wdt", ".wdl", ".wmo", ".m2", ".skin", ".anim",
        ".bone", ".skel", ".phys", ".blp", ".dbc", ".db2", ".lua", ".xml",
        ".toc", ".wtf", ".txt", ".json", ".png", ".jpg", ".jpeg", ".dds",
        ".wav", ".mp3", ".ogg"
    };

    private static readonly HashSet<string> DangerousExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".bat", ".cmd", ".ps1", ".msi", ".com", ".scr"
    };

    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public ClientDeploymentPlan BuildPlan(
        ProjectProfile project,
        string sourceRoot,
        string clientRoot,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        string source = FullPath(sourceRoot);
        string client = FullPath(clientRoot);
        ValidateRoots(source, client);

        ClientDeploymentPlan plan = new()
        {
            ProjectName = project.Name,
            SourceRoot = source,
            ClientRoot = client,
            GeneratedAt = DateTime.Now
        };

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        int index = 0;
        foreach (string sourcePath in Directory.EnumerateFiles(source, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = Path.GetRelativePath(source, sourcePath);
            string extension = Path.GetExtension(sourcePath);
            string targetPath = ResolveTarget(client, relative, extension);
            FileInfo sourceInfo = new(sourcePath);

            ClientDeploymentItem item = new()
            {
                RelativePath = relative.Replace('\\', '/'),
                SourcePath = sourcePath,
                TargetPath = targetPath,
                SourceSize = sourceInfo.Length
            };

            if (DangerousExtensions.Contains(extension) || !AllowedExtensions.Contains(extension))
            {
                item.Status = "Skipped";
                item.IsSelected = false;
                item.Reason = DangerousExtensions.Contains(extension)
                    ? "Executable or script files are blocked for safe client deployment."
                    : "Unsupported client deployment file type.";
                plan.Items.Add(item);
                continue;
            }

            item.SourceHash = CalculateHash(sourcePath);
            if (!File.Exists(targetPath))
            {
                item.Status = "New";
                item.IsSelected = true;
            }
            else
            {
                FileInfo targetInfo = new(targetPath);
                item.TargetSize = targetInfo.Length;
                item.TargetHash = CalculateHash(targetPath);
                item.Status = item.SourceHash.Equals(item.TargetHash, StringComparison.OrdinalIgnoreCase)
                    ? "Unchanged"
                    : "Updated";
                item.IsSelected = item.Status == "Updated";
            }

            plan.Items.Add(item);
            if (++index % 20 == 0)
                progress?.Report($"Compared {index} files …");
        }

        plan.Items = plan.Items
            .OrderBy(item => StatusRank(item.Status))
            .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        progress?.Report($"Deployment plan ready: {plan.DeployableCount} change(s).");
        return plan;
    }

    public ClientDeploymentResult Deploy(
        ClientDeploymentPlan plan,
        string backupRoot,
        IEnumerable<ClientDeploymentItem> selectedItems,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        List<ClientDeploymentItem> items = selectedItems
            .Where(item => item.IsDeployable && item.IsSelected)
            .ToList();

        if (items.Count == 0)
            throw new InvalidOperationException("No changed files are selected for deployment.");

        string deploymentRoot = Path.Combine(
            FullPath(backupRoot),
            "ClientDeployments",
            DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        string filesRoot = Path.Combine(deploymentRoot, "Files");
        Directory.CreateDirectory(filesRoot);

        ClientDeploymentManifest manifest = new()
        {
            ProjectName = plan.ProjectName,
            SourceRoot = plan.SourceRoot,
            ClientRoot = plan.ClientRoot,
            BackupRoot = deploymentRoot,
            CreatedAt = DateTime.Now
        };

        int deployed = 0;
        foreach (ClientDeploymentItem item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(item.TargetPath)!);

            bool existed = File.Exists(item.TargetPath);
            string backupPath = Path.Combine(filesRoot, SafeRelative(item.TargetPath, plan.ClientRoot));
            string previousHash = string.Empty;

            if (existed)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                previousHash = CalculateHash(item.TargetPath);
                File.Copy(item.TargetPath, backupPath, overwrite: true);
            }

            string temporaryPath = item.TargetPath + ".projectx.tmp";
            File.Copy(item.SourcePath, temporaryPath, overwrite: true);
            File.Copy(temporaryPath, item.TargetPath, overwrite: true);
            File.Delete(temporaryPath);

            manifest.Entries.Add(new ClientDeploymentManifestEntry
            {
                RelativePath = item.RelativePath,
                TargetPath = item.TargetPath,
                BackupPath = existed ? backupPath : string.Empty,
                ExistedBefore = existed,
                PreviousHash = previousHash,
                DeployedHash = CalculateHash(item.TargetPath)
            });

            progress?.Report($"Deployed {++deployed}/{items.Count}: {item.RelativePath}");
        }

        string manifestPath = Path.Combine(deploymentRoot, "deployment-manifest.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, _jsonOptions), Encoding.UTF8);

        return new ClientDeploymentResult
        {
            DeployedCount = deployed,
            ManifestPath = manifestPath,
            BackupRoot = deploymentRoot
        };
    }

    public ClientDeploymentResult RollbackLatest(
        string backupRoot,
        string projectName,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        string? manifestPath = FindLatestManifest(backupRoot, projectName);
        if (manifestPath is null)
            throw new FileNotFoundException("No deployment manifest is available for rollback.");

        ClientDeploymentManifest manifest = JsonSerializer.Deserialize<ClientDeploymentManifest>(
            File.ReadAllText(manifestPath), _jsonOptions)
            ?? throw new InvalidDataException("The deployment manifest is invalid.");

        int restored = 0;
        int deleted = 0;
        foreach (ClientDeploymentManifestEntry entry in manifest.Entries.AsEnumerable().Reverse())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ExistedBefore)
            {
                if (!File.Exists(entry.BackupPath))
                    throw new FileNotFoundException("A rollback backup is missing.", entry.BackupPath);

                Directory.CreateDirectory(Path.GetDirectoryName(entry.TargetPath)!);
                File.Copy(entry.BackupPath, entry.TargetPath, overwrite: true);
                restored++;
            }
            else if (File.Exists(entry.TargetPath))
            {
                File.Delete(entry.TargetPath);
                deleted++;
            }

            progress?.Report($"Rollback: {entry.RelativePath}");
        }

        string completedMarker = Path.Combine(Path.GetDirectoryName(manifestPath)!, "rollback-completed.txt");
        File.WriteAllText(completedMarker, DateTime.Now.ToString("O"), Encoding.UTF8);

        return new ClientDeploymentResult
        {
            RestoredCount = restored,
            DeletedCount = deleted,
            ManifestPath = manifestPath,
            BackupRoot = Path.GetDirectoryName(manifestPath) ?? string.Empty
        };
    }

    public string? FindLatestManifest(string backupRoot, string projectName)
    {
        string root = Path.Combine(FullPath(backupRoot), "ClientDeployments");
        if (!Directory.Exists(root)) return null;

        return Directory.EnumerateFiles(root, "deployment-manifest.json", SearchOption.AllDirectories)
            .Where(path =>
            {
                try
                {
                    ClientDeploymentManifest? manifest = JsonSerializer.Deserialize<ClientDeploymentManifest>(File.ReadAllText(path), _jsonOptions);
                    return manifest is not null && manifest.ProjectName.Equals(projectName, StringComparison.OrdinalIgnoreCase)
                        && !File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "rollback-completed.txt"));
                }
                catch { return false; }
            })
            .OrderByDescending(File.GetLastWriteTime)
            .FirstOrDefault();
    }

    public void ExportJson(ClientDeploymentPlan plan, string destination) =>
        File.WriteAllText(destination, JsonSerializer.Serialize(plan, _jsonOptions), Encoding.UTF8);

    public void ExportHtml(ClientDeploymentPlan plan, string destination)
    {
        StringBuilder html = new();
        html.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>PDS Client Deployment</title>");
        html.AppendLine("<style>body{background:#020604;color:#d8e7da;font-family:Segoe UI;padding:28px}h1{color:#91ff46}.cards{display:flex;gap:12px;flex-wrap:wrap}.card{background:#07130a;border:1px solid #1f7b31;padding:12px 18px}table{width:100%;border-collapse:collapse;margin-top:20px}th,td{border:1px solid #174d22;padding:8px;text-align:left}th{color:#91ff46;background:#07150a}.new{color:#91ff46}.updated{color:#f0d05c}.skipped{color:#ff806f}code{color:#74ddf5}</style></head><body>");
        html.AppendLine($"<h1>PDS Client Deployment Plan</h1><p>{H(plan.ProjectName)} · {H(plan.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"))}</p>");
        html.AppendLine($"<p>Source: <code>{H(plan.SourceRoot)}</code><br>Client: <code>{H(plan.ClientRoot)}</code></p>");
        html.AppendLine($"<div class=\"cards\"><div class=\"card\">New: {plan.NewCount}</div><div class=\"card\">Updated: {plan.UpdatedCount}</div><div class=\"card\">Unchanged: {plan.UnchangedCount}</div><div class=\"card\">Skipped: {plan.SkippedCount}</div></div>");
        html.AppendLine("<table><thead><tr><th>Status</th><th>File</th><th>Size</th><th>Target</th><th>Reason</th></tr></thead><tbody>");
        foreach (ClientDeploymentItem item in plan.Items)
            html.AppendLine($"<tr><td class=\"{H(item.Status.ToLowerInvariant())}\">{H(item.Status)}</td><td>{H(item.RelativePath)}</td><td>{H(item.SizeText)}</td><td><code>{H(item.TargetPath)}</code></td><td>{H(item.Reason)}</td></tr>");
        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private static void ValidateRoots(string source, string client)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException($"Deployment source does not exist: {source}");
        if (!Directory.Exists(client)) throw new DirectoryNotFoundException($"Development client does not exist: {client}");
        if (source.Equals(client, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Source and development client must be different folders.");
    }

    private static string ResolveTarget(string clientRoot, string relative, string extension)
    {
        string normalized = relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (normalized.StartsWith("Data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Interface" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("WTF" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return Path.Combine(clientRoot, normalized);

        return Path.Combine(clientRoot, "Data", normalized);
    }

    private static string SafeRelative(string targetPath, string clientRoot)
    {
        string relative = Path.GetRelativePath(clientRoot, targetPath);
        return relative.StartsWith("..", StringComparison.Ordinal) ? Path.GetFileName(targetPath) : relative;
    }

    private static string CalculateHash(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string FullPath(string path) => Path.GetFullPath(path.Trim());
    private static int StatusRank(string status) => status switch { "New" => 0, "Updated" => 1, "Skipped" => 2, _ => 3 };
    private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
