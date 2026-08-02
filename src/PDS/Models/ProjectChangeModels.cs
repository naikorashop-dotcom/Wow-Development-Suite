namespace PDS.Models;

public enum ChangeTrackerInitialAction
{
    None,
    CreateBaseline,
    Compare
}

public sealed class ProjectChangeFileRecord
{
    public string RelativePath { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime ModifiedUtc { get; set; }
    public string Sha256 { get; set; } = string.Empty;
}

public sealed class ProjectChangeSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<ProjectChangeFileRecord> Files { get; set; } = [];
}

public sealed class ProjectChangeBaselineInfo
{
    public bool Exists { get; set; }
    public string SnapshotPath { get; set; } = string.Empty;
    public DateTime? CreatedAt { get; set; }
    public int FileCount { get; set; }
    public string ProjectRoot { get; set; } = string.Empty;
}

public sealed class ProjectFileChange
{
    public string Status { get; set; } = "Unchanged";
    public string RelativePath { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public long OldSize { get; set; }
    public long NewSize { get; set; }
    public DateTime? OldModifiedUtc { get; set; }
    public DateTime? NewModifiedUtc { get; set; }
    public string OldHash { get; set; } = string.Empty;
    public string NewHash { get; set; } = string.Empty;

    public long DeltaBytes => NewSize - OldSize;

    public string StatusIcon => Status switch
    {
        "New" => "+",
        "Modified" => "Δ",
        "Deleted" => "−",
        _ => "✓"
    };

    public string FileName => Path.GetFileName(RelativePath);
    public string OldSizeText => FormatBytes(OldSize);
    public string NewSizeText => FormatBytes(NewSize);
    public string DeltaText => FormatSignedBytes(DeltaBytes);
    public string OldHashShort => ShortHash(OldHash);
    public string NewHashShort => ShortHash(NewHash);

    private static string ShortHash(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? "–"
            : value.Length <= 16
                ? value
                : value[..16];

    private static string FormatBytes(long bytes)
    {
        double absolute = Math.Abs((double)bytes);

        return absolute switch
        {
            >= 1_073_741_824d => $"{bytes / 1_073_741_824d:0.00} GB",
            >= 1_048_576d => $"{bytes / 1_048_576d:0.00} MB",
            >= 1024d => $"{bytes / 1024d:0.0} KB",
            _ => $"{bytes} B"
        };
    }

    private static string FormatSignedBytes(long bytes) =>
        bytes == 0
            ? "0 B"
            : (bytes > 0 ? "+" : "−") +
              FormatBytes(Math.Abs(bytes));
}

public sealed class ProjectChangeReport
{
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public string BaselinePath { get; set; } = string.Empty;
    public DateTime BaselineCreatedAt { get; set; }
    public DateTime ComparedAt { get; set; } = DateTime.Now;
    public bool BaselineExists { get; set; }
    public int NewCount { get; set; }
    public int ModifiedCount { get; set; }
    public int DeletedCount { get; set; }
    public int UnchangedCount { get; set; }
    public int SkippedFileCount { get; set; }
    public long TotalDeltaBytes { get; set; }
    public List<ProjectFileChange> Changes { get; set; } = [];
    public List<string> Messages { get; set; } = [];

    public int ChangedCount => NewCount + ModifiedCount + DeletedCount;
    public int TotalFileCount => Changes.Count;
}
