namespace PDS.Models;

public sealed class SetupPathDetectionResult
{
    public string WorkspaceRoot { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public string OriginalClientRoot { get; set; } = string.Empty;
    public string DevelopmentClientRoot { get; set; } = string.Empty;
    public string ListfilePath { get; set; } = string.Empty;
    public int ClientCandidateCount { get; set; }
    public int CheckedLocationCount { get; set; }
}
