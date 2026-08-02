namespace PDS.Models;

public sealed class ProjectHealthCenterItem
{
    public string Severity { get; set; } = "Info";
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
    public string FixKind { get; set; } = string.Empty;
    public bool CanAutoFix { get; set; }
    public int Penalty { get; set; }

    public string Icon => Severity.ToUpperInvariant() switch
    {
        "OK" => "✓",
        "ERROR" => "✕",
        "WARNING" => "!",
        _ => "i"
    };

    public string AutoFixText => CanAutoFix ? "AUTO" : string.Empty;
}

public sealed class ProjectHealthCategorySummary
{
    public string Category { get; set; } = string.Empty;
    public int Score { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int OkCount { get; set; }
    public string StatusIcon => ErrorCount > 0 ? "✕" : WarningCount > 0 ? "!" : "✓";
}

public sealed class ProjectHealthCenterReport
{
    public string ProjectName { get; set; } = string.Empty;
    public string WowVersion { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public int Score { get; set; }
    public string Status { get; set; } = "CRITICAL";
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int InfoCount { get; set; }
    public int OkCount { get; set; }
    public int ActionCount { get; set; }
    public int AutoFixCount { get; set; }
    public int ReadyCategoryCount { get; set; }
    public int CategoryCount { get; set; }
    public DateTime? BaselineCreatedAt { get; set; }
    public List<ProjectHealthCenterItem> Items { get; set; } = [];
    public List<ProjectHealthCategorySummary> Categories { get; set; } = [];
}
