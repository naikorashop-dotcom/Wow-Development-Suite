namespace PDS.Models;

public sealed class MapValidationIssue
{
    public string Severity { get; set; } = "Info";
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public int? X { get; set; }
    public int? Y { get; set; }

    public string Coordinate => X.HasValue && Y.HasValue
        ? $"{X:00}, {Y:00}"
        : "–";

    public string Icon => Severity.ToUpperInvariant() switch
    {
        "ERROR" => "✕",
        "WARNING" => "!",
        "OK" => "✓",
        _ => "i"
    };
}

public sealed class MapValidationReport
{
    public string ProjectName { get; set; } = string.Empty;
    public string MapName { get; set; } = string.Empty;
    public string MapDirectory { get; set; } = string.Empty;
    public string WowVersion { get; set; } = string.Empty;
    public int ProjectMapId { get; set; }
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public int ReadinessScore { get; set; }
    public string ReadinessStatus { get; set; } = "NOT READY";
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int InfoCount { get; set; }
    public int InteriorHoleCount { get; set; }
    public int IsolatedTileCount { get; set; }
    public int MissingComponentCount { get; set; }
    public int ZeroByteFileCount { get; set; }
    public int CheckedFileCount { get; set; }
    public List<MapValidationIssue> Issues { get; set; } = [];
}
