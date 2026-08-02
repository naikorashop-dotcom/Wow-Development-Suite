namespace PDS.Models;

public sealed class ClientDeploymentItem
{
    public bool IsSelected { get; set; } = true;
    public string Status { get; set; } = "New";
    public string RelativePath { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public long SourceSize { get; set; }
    public long TargetSize { get; set; }
    public string SourceHash { get; set; } = string.Empty;
    public string TargetHash { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public bool IsDeployable => Status is "New" or "Updated";
    public string StatusIcon => Status switch
    {
        "New" => "+",
        "Updated" => "↻",
        "Unchanged" => "✓",
        "Skipped" => "–",
        _ => "?"
    };

    public string SizeText => FormatSize(SourceSize);
    public string TargetSizeText => TargetSize <= 0 ? "–" : FormatSize(TargetSize);

    private static string FormatSize(long value) => value switch
    {
        < 1024 => $"{value} B",
        < 1024 * 1024 => $"{value / 1024d:0.0} KB",
        < 1024L * 1024L * 1024L => $"{value / (1024d * 1024d):0.00} MB",
        _ => $"{value / (1024d * 1024d * 1024d):0.00} GB"
    };
}

public sealed class ClientDeploymentPlan
{
    public string ProjectName { get; set; } = string.Empty;
    public string SourceRoot { get; set; } = string.Empty;
    public string ClientRoot { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public List<ClientDeploymentItem> Items { get; set; } = [];

    public int NewCount => Items.Count(item => item.Status == "New");
    public int UpdatedCount => Items.Count(item => item.Status == "Updated");
    public int UnchangedCount => Items.Count(item => item.Status == "Unchanged");
    public int SkippedCount => Items.Count(item => item.Status == "Skipped");
    public int DeployableCount => Items.Count(item => item.IsDeployable);
    public long DeployableBytes => Items.Where(item => item.IsDeployable).Sum(item => item.SourceSize);
}

public sealed class ClientDeploymentManifest
{
    public string DeploymentId { get; set; } = Guid.NewGuid().ToString("N");
    public string ProjectName { get; set; } = string.Empty;
    public string SourceRoot { get; set; } = string.Empty;
    public string ClientRoot { get; set; } = string.Empty;
    public string BackupRoot { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<ClientDeploymentManifestEntry> Entries { get; set; } = [];
}

public sealed class ClientDeploymentManifestEntry
{
    public string RelativePath { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string BackupPath { get; set; } = string.Empty;
    public bool ExistedBefore { get; set; }
    public string PreviousHash { get; set; } = string.Empty;
    public string DeployedHash { get; set; } = string.Empty;
}

public sealed class ClientDeploymentResult
{
    public int DeployedCount { get; set; }
    public int RestoredCount { get; set; }
    public int DeletedCount { get; set; }
    public string ManifestPath { get; set; } = string.Empty;
    public string BackupRoot { get; set; } = string.Empty;
}
