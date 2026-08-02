using System.Diagnostics;
using System.IO.Compression;
using PDS.Models;

namespace PDS.Services;

public sealed class PatchBuilderService
{
    public async Task<string> BuildAsync(PatchProfile profile, string? mpqEditorExe, IProgress<string>? log = null)
    {
        if (!Directory.Exists(profile.Source)) throw new DirectoryNotFoundException("Quellordner nicht gefunden: " + profile.Source);
        Directory.CreateDirectory(profile.Target);
        string output = Path.Combine(profile.Target, profile.FileName);

        if (!string.IsNullOrWhiteSpace(mpqEditorExe) && File.Exists(mpqEditorExe))
        {
            string script = Path.Combine(Path.GetTempPath(), "projectx_mpq_build.txt");
            string normalizedSource = profile.Source.TrimEnd('\\') + "\\*";
            await File.WriteAllTextAsync(script,
                $"new \"{output}\"\nadd \"{output}\" \"{normalizedSource}\" /r /auto\ncompact \"{output}\"\nexit\n");
            log?.Report("MPQEditor-Skript erstellt.");
            ProcessStartInfo psi = new(mpqEditorExe, $"/console \"{script}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using Process process = Process.Start(psi) ?? throw new InvalidOperationException("MPQEditor konnte nicht gestartet werden.");
            string std = await process.StandardOutput.ReadToEndAsync();
            string err = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (!string.IsNullOrWhiteSpace(std)) log?.Report(std);
            if (process.ExitCode != 0 || !File.Exists(output)) throw new InvalidOperationException("MPQEditor-Build fehlgeschlagen. " + err);
            return output;
        }

        string stagingZip = Path.Combine(profile.Target, Path.GetFileNameWithoutExtension(profile.FileName) + "_STAGING.zip");
        if (File.Exists(stagingZip)) File.Delete(stagingZip);
        ZipFile.CreateFromDirectory(profile.Source, stagingZip, CompressionLevel.Optimal, false);
        log?.Report("MPQEditor nicht gefunden. Es wurde ein STAGING-ZIP erzeugt, kein gültiges MPQ.");
        return stagingZip;
    }
}
