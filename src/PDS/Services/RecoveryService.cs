using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class RecoveryService
{
    private readonly string _root = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "PDS",
        "Recovery");

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    private string SessionMarkerPath =>
        Path.Combine(_root, "active-session.json");

    public string SnapshotPath =>
        Path.Combine(_root, "latest-recovery.json");

    public bool DetectPreviousUncleanSession()
    {
        try
        {
            return File.Exists(SessionMarkerPath);
        }
        catch
        {
            return false;
        }
    }

    public void BeginSession(string projectId)
    {
        try
        {
            Directory.CreateDirectory(_root);

            File.WriteAllText(
                SessionMarkerPath,
                JsonSerializer.Serialize(
                    new
                    {
                        SuiteVersion = "3.1.0",
                        ProcessId = Environment.ProcessId,
                        ProjectId = projectId,
                        StartedAt = DateTime.Now
                    },
                    _jsonOptions));
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Die Wiederherstellungssitzung konnte nicht markiert werden.",
                ex);
        }
    }

    public void CompleteSession()
    {
        try
        {
            if (File.Exists(SessionMarkerPath))
                File.Delete(SessionMarkerPath);
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Die Sitzungsmarkierung konnte nicht entfernt werden.",
                ex);
        }
    }

    public string SaveSnapshot(
        AppConfig config,
        ProjectProfile project)
    {
        Directory.CreateDirectory(_root);

        RecoverySnapshot snapshot = new()
        {
            SuiteVersion = "3.1.0",
            CreatedAt = DateTime.Now,
            Config = config,
            Project = project
        };

        string temporary = SnapshotPath + ".tmp";

        File.WriteAllText(
            temporary,
            JsonSerializer.Serialize(
                snapshot,
                _jsonOptions));

        File.Move(
            temporary,
            SnapshotPath,
            true);

        return SnapshotPath;
    }

    public RecoverySnapshot? LoadLatest()
    {
        try
        {
            if (!File.Exists(SnapshotPath))
                return null;

            return JsonSerializer.Deserialize<RecoverySnapshot>(
                File.ReadAllText(SnapshotPath),
                _jsonOptions);
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Der Wiederherstellungspunkt konnte nicht geladen werden.",
                ex);

            return null;
        }
    }

    public bool HasSnapshot()
    {
        try
        {
            return File.Exists(SnapshotPath);
        }
        catch
        {
            return false;
        }
    }
}
