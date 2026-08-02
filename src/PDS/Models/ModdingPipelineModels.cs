namespace PDS.Models;

public sealed class ModdingPipelineStage
{
    public int Order { get; set; }
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string Summary { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
    public string PrimaryPath { get; set; } = string.Empty;
    public int Score { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public bool IsBlocking { get; set; }
    public bool HasSafeFix { get; set; }

    public string Number => Order.ToString("00");
    public string StatusIcon => Status switch
    {
        "Ready" => "✓",
        "Warning" => "!",
        "Blocked" => "✕",
        "Running" => "●",
        _ => "○"
    };
}

public sealed class ModdingPipelineReport
{
    public string ProjectName { get; set; } = string.Empty;
    public string WowVersion { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public int ReadinessScore { get; set; }
    public int ReadyCount { get; set; }
    public int WarningCount { get; set; }
    public int BlockedCount { get; set; }
    public int AssetCount { get; set; }
    public int MapReadinessScore { get; set; }
    public bool CanProceed => BlockedCount == 0;
    public List<ModdingPipelineStage> Stages { get; set; } = [];
}

public sealed class ModdingPipelineProgress
{
    public int Current { get; set; }
    public int Total { get; set; }
    public string Stage { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
