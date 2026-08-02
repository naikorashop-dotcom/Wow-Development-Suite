using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class ReleaseService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public async Task<ReleaseBuildResult> BuildAsync(
        ProjectProfile project,
        string version,
        string releaseNotes,
        IProgress<string>? progress = null)
    {
        string normalizedVersion = string.IsNullOrWhiteSpace(version)
            ? string.IsNullOrWhiteSpace(project.PatchVersion)
                ? "v0.1.0"
                : project.PatchVersion.Trim()
            : version.Trim();

        string releaseRoot = string.IsNullOrWhiteSpace(project.ReleaseRoot)
            ? Path.Combine(project.ProjectRoot, "06_Releases")
            : project.ReleaseRoot;

        Directory.CreateDirectory(releaseRoot);

        string safeProject = MakeSafeFileName(project.Name);
        string safeVersion = MakeSafeFileName(normalizedVersion);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        DateTime builtAt = DateTime.Now;
        string tempRoot = Path.Combine(
            Path.GetTempPath(),
            $"PDS_Release_{Guid.NewGuid():N}");
        string packageRoot = Path.Combine(
            tempRoot,
            $"{safeProject}_{safeVersion}");

        Directory.CreateDirectory(packageRoot);

        try
        {
            progress?.Report("Preparing release staging...");

            CopyIfExists(
                project.PatchRoot,
                Path.Combine(packageRoot, "Client"),
                progress);
            CopyIfExists(
                project.DatabaseRoot,
                Path.Combine(packageRoot, "Database"),
                progress);
            CopyIfExists(
                project.DocumentationRoot,
                Path.Combine(packageRoot, "Documentation"),
                progress,
                skipReports: true);

            string notesPath = Path.Combine(
                packageRoot,
                "RELEASE_NOTES.md");

            await File.WriteAllTextAsync(
                notesPath,
                $"# {project.Name} {normalizedVersion}\n\n" +
                $"- WoW version: {project.WowVersion}\n" +
                $"- Core: {project.CoreType}\n" +
                $"- Client storage: {project.ClientStorageMode}\n" +
                $"- Built: {builtAt:yyyy-MM-dd HH:mm}\n\n" +
                (string.IsNullOrWhiteSpace(releaseNotes)
                    ? "No release notes provided.\n"
                    : releaseNotes.Trim() + "\n"));

            List<string> contentFiles = Directory
                .EnumerateFiles(
                    packageRoot,
                    "*",
                    SearchOption.AllDirectories)
                .ToList();

            long contentBytes = contentFiles.Sum(file =>
            {
                try
                {
                    return new FileInfo(file).Length;
                }
                catch
                {
                    return 0L;
                }
            });

            var internalManifest = new
            {
                project.Id,
                project.Name,
                project.WowVersion,
                project.CoreType,
                project.ClientStorageMode,
                project.MapId,
                Version = normalizedVersion,
                BuiltAt = builtAt,
                ContentFileCount = contentFiles.Count,
                ContentBytes = contentBytes
            };

            string internalManifestPath = Path.Combine(
                packageRoot,
                "release-manifest.json");

            await File.WriteAllTextAsync(
                internalManifestPath,
                JsonSerializer.Serialize(
                    internalManifest,
                    JsonOptions));

            progress?.Report("Calculating SHA-256 checksums...");

            List<string> filesToHash = Directory
                .EnumerateFiles(
                    packageRoot,
                    "*",
                    SearchOption.AllDirectories)
                .Where(file =>
                    !Path.GetFileName(file).Equals(
                        "SHA256SUMS.txt",
                        StringComparison.OrdinalIgnoreCase))
                .OrderBy(
                    file => Path.GetRelativePath(packageRoot, file),
                    StringComparer.OrdinalIgnoreCase)
                .ToList();

            StringBuilder checksumFile = new();

            foreach (string file in filesToHash)
            {
                string hash = await CalculateHashAsync(file);
                string relative = Path
                    .GetRelativePath(packageRoot, file)
                    .Replace('\\', '/');

                checksumFile.AppendLine($"{hash}  {relative}");
            }

            string checksumPath = Path.Combine(
                packageRoot,
                "SHA256SUMS.txt");

            await File.WriteAllTextAsync(
                checksumPath,
                checksumFile.ToString());

            string archivePath = Path.Combine(
                releaseRoot,
                $"{safeProject}_{safeVersion}_{stamp}.zip");

            if (File.Exists(archivePath))
                File.Delete(archivePath);

            progress?.Report("Creating release archive...");

            ZipFile.CreateFromDirectory(
                packageRoot,
                archivePath,
                CompressionLevel.Optimal,
                false);

            string archiveHash = await CalculateHashAsync(archivePath);
            string externalChecksumPath = archivePath + ".sha256";

            await File.WriteAllTextAsync(
                externalChecksumPath,
                $"{archiveHash}  {Path.GetFileName(archivePath)}{Environment.NewLine}");

            string externalManifestPath = Path.Combine(
                releaseRoot,
                $"{safeProject}_{safeVersion}_{stamp}.manifest.json");

            var externalManifest = new
            {
                project.Id,
                project.Name,
                project.WowVersion,
                project.CoreType,
                project.ClientStorageMode,
                project.MapId,
                Version = normalizedVersion,
                BuiltAt = builtAt,
                Archive = Path.GetFileName(archivePath),
                ArchiveSha256 = archiveHash,
                ArchiveBytes = new FileInfo(archivePath).Length,
                ContentFileCount = filesToHash.Count + 1,
                ContentBytes = contentBytes
            };

            await File.WriteAllTextAsync(
                externalManifestPath,
                JsonSerializer.Serialize(
                    externalManifest,
                    JsonOptions));

            progress?.Report($"Release created: {archivePath}");

            return new ReleaseBuildResult
            {
                ArchivePath = archivePath,
                ManifestPath = externalManifestPath,
                FileCount = filesToHash.Count + 1,
                TotalBytes = new FileInfo(archivePath).Length,
                CreatedAt = builtAt
            };
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }
            catch
            {
                // Temporary cleanup failure is non-fatal.
            }
        }
    }

    private static void CopyIfExists(
        string source,
        string target,
        IProgress<string>? progress,
        bool skipReports = false)
    {
        if (string.IsNullOrWhiteSpace(source) ||
            !Directory.Exists(source))
        {
            return;
        }

        progress?.Report($"Copying {source}...");

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (string file in Directory.EnumerateFiles(
                     source,
                     "*",
                     options))
        {
            string relative = Path.GetRelativePath(source, file);

            if (skipReports &&
                relative.StartsWith(
                    "Reports",
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string destination = Path.Combine(target, relative);

            Directory.CreateDirectory(
                Path.GetDirectoryName(destination) ?? target);

            File.Copy(file, destination, true);
        }
    }

    private static async Task<string> CalculateHashAsync(
        string path)
    {
        await using FileStream stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream);
        return Convert.ToHexString(hash);
    }

    private static string MakeSafeFileName(
        string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();

        string cleaned = new(
            value.Select(character =>
                invalid.Contains(character)
                    ? '_'
                    : character)
            .ToArray());

        return string.IsNullOrWhiteSpace(cleaned)
            ? "Project"
            : cleaned.Trim();
    }
}
