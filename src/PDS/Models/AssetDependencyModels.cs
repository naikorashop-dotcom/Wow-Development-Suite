namespace PDS.Models;

public sealed class AssetDependencyIssue
{
    public string Severity { get; set; } = "Info";
    public string Kind { get; set; } = string.Empty;
    public string AssetType { get; set; } = string.Empty;
    public string AssetPath { get; set; } = string.Empty;
    public string RelatedPath { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
    public bool IsMissing { get; set; }
    public bool IsOrphan { get; set; }
    public bool IsDuplicate { get; set; }

    public string AssetName =>
        string.IsNullOrWhiteSpace(AssetPath)
            ? string.Empty
            : Path.GetFileName(AssetPath);

    public string RelatedName =>
        string.IsNullOrWhiteSpace(RelatedPath)
            ? string.Empty
            : Path.GetFileName(RelatedPath);

    public string Icon => Severity.ToUpperInvariant() switch
    {
        "ERROR" => "✕",
        "WARNING" => "!",
        "OK" => "✓",
        _ => "i"
    };
}

public sealed class AssetDependencyLink
{
    public string SourcePath { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string Relation { get; set; } = string.Empty;
    public bool Exists { get; set; }
    public bool IsOptional { get; set; }

    public string SourceName =>
        string.IsNullOrWhiteSpace(SourcePath)
            ? string.Empty
            : Path.GetFileName(SourcePath);

    public string TargetName =>
        string.IsNullOrWhiteSpace(TargetPath)
            ? string.Empty
            : Path.GetFileName(TargetPath);

    public string StatusIcon => Exists ? "✓" : "✕";
    public string StatusText => Exists ? "OK" : "MISSING";
}

public sealed class AssetDependencyReport
{
    public string ProjectName { get; set; } = string.Empty;
    public string AssetRoot { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public int ScannedAssetCount { get; set; }
    public int LinkCount { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int MissingCount { get; set; }
    public int OrphanCount { get; set; }
    public int DuplicateGroupCount { get; set; }
    public List<AssetDependencyIssue> Issues { get; set; } = [];
    public List<AssetDependencyLink> Links { get; set; } = [];
}
