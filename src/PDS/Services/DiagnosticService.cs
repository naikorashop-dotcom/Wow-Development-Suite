using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class DiagnosticService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string LogDirectory => Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "PDS",
        "Logs");

    public string CreatePackage(
        string destination,
        AppConfig config,
        ProjectProfile project,
        IReadOnlyList<HealthCheckItem> health,
        bool previousSessionWasUnclean,
        string recoverySnapshotPath)
    {
        string temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            $"PDS_Diagnostics_{Guid.NewGuid():N}");

        Directory.CreateDirectory(temporaryRoot);

        try
        {
            WriteSystemInformation(
                Path.Combine(temporaryRoot, "system-info.txt"),
                previousSessionWasUnclean);

            File.WriteAllText(
                Path.Combine(temporaryRoot, "health-report.json"),
                JsonSerializer.Serialize(health, JsonOptions));

            File.WriteAllText(
                Path.Combine(temporaryRoot, "active-project.json"),
                JsonSerializer.Serialize(project, JsonOptions));

            File.WriteAllText(
                Path.Combine(temporaryRoot, "config-sanitized.json"),
                JsonSerializer.Serialize(config, JsonOptions));

            CopyLogs(temporaryRoot);

            if (!string.IsNullOrWhiteSpace(recoverySnapshotPath) &&
                File.Exists(recoverySnapshotPath))
            {
                File.Copy(
                    recoverySnapshotPath,
                    Path.Combine(
                        temporaryRoot,
                        "latest-recovery.json"),
                    true);
            }

            if (File.Exists(destination))
                File.Delete(destination);

            ZipFile.CreateFromDirectory(
                temporaryRoot,
                destination,
                CompressionLevel.Optimal,
                false);

            return destination;
        }
        finally
        {
            try
            {
                if (Directory.Exists(temporaryRoot))
                    Directory.Delete(temporaryRoot, true);
            }
            catch
            {
                // Diagnostic creation has already completed.
            }
        }
    }

    private void CopyLogs(string destinationRoot)
    {
        if (!Directory.Exists(LogDirectory))
            return;

        string target = Path.Combine(destinationRoot, "Logs");
        Directory.CreateDirectory(target);

        foreach (string file in Directory
                     .EnumerateFiles(
                         LogDirectory,
                         "*",
                         SearchOption.TopDirectoryOnly)
                     .OrderByDescending(File.GetLastWriteTime)
                     .Take(20))
        {
            try
            {
                File.Copy(
                    file,
                    Path.Combine(target, Path.GetFileName(file)),
                    true);
            }
            catch
            {
                // A log may currently be locked. Other logs are still useful.
            }
        }
    }

    private static void WriteSystemInformation(
        string path,
        bool previousSessionWasUnclean)
    {
        StringBuilder report = new();

        report.AppendLine("PROJECT-X DEVELOPMENT SUITE 3.1.0");
        report.AppendLine("DIAGNOSTIC SYSTEM INFORMATION");
        report.AppendLine();
        report.AppendLine($"Created: {DateTime.Now:O}");
        report.AppendLine($"Operating system: {RuntimeInformation.OSDescription}");
        report.AppendLine($"OS architecture: {RuntimeInformation.OSArchitecture}");
        report.AppendLine($"Process architecture: {RuntimeInformation.ProcessArchitecture}");
        report.AppendLine($".NET runtime: {RuntimeInformation.FrameworkDescription}");
        report.AppendLine($"Machine: {Environment.MachineName}");
        report.AppendLine($"User interactive: {Environment.UserInteractive}");
        report.AppendLine($"Processor count: {Environment.ProcessorCount}");
        report.AppendLine($"64-bit process: {Environment.Is64BitProcess}");
        report.AppendLine($"Previous unclean session: {previousSessionWasUnclean}");
        report.AppendLine();
        report.AppendLine(
            "API keys are stored separately and are not included in this package.");

        File.WriteAllText(path, report.ToString());
    }
}
