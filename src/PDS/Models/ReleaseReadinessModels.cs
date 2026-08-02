namespace PDS.Models;

public sealed class ReleaseReadinessItem
{
    public string Severity { get; set; } = "Info";
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool IsBlocker { get; set; }

    public string Icon => Severity.ToUpperInvariant() switch
    {
        "ERROR" => "✕",
        "WARNING" => "!",
        "OK" => "✓",
        _ => "i"
    };
}

public sealed class ReleaseReadinessReport
{
    public string ProjectName { get; set; } = string.Empty;
    public string WowVersion { get; set; } = string.Empty;
    public string ReleaseVersion { get; set; } = string.Empty;
    public string ReleaseRoot { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public int ReadinessScore { get; set; }
    public string ReadinessStatus { get; set; } = "NOT READY";
    public int BlockerCount { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int InfoCount { get; set; }
    public int OkCount { get; set; }
    public int PackageFileCount { get; set; }
    public long PackageBytes { get; set; }
    public int MapReadinessScore { get; set; } = -1;
    public int AssetDependencyErrors { get; set; }
    public int AssetDependencyWarnings { get; set; }
    public DateTime? LatestBackupAt { get; set; }
    public List<ReleaseReadinessItem> Items { get; set; } = [];

    public bool CanBuild => BlockerCount == 0 && ErrorCount == 0;

    public string PackageSizeText => PackageBytes switch
    {
        < 1024 => $"{PackageBytes:N0} B",
        < 1024L * 1024L => $"{PackageBytes / 1024d:N1} KB",
        < 1024L * 1024L * 1024L => $"{PackageBytes / 1024d / 1024d:N2} MB",
        _ => $"{PackageBytes / 1024d / 1024d / 1024d:N2} GB"
    };
}
