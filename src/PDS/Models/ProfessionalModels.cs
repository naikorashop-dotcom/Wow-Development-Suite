namespace PDS.Models;

public sealed class ToolchainStatusItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Requirement { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public bool IsAvailable { get; set; }
    public bool IsRequired { get; set; }

    public string StatusIcon => IsAvailable ? "✓" : IsRequired ? "!" : "○";
}

public sealed class ValidationIssue
{
    public string Severity { get; set; } = "Info";
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool IsOk => Severity.Equals("OK", StringComparison.OrdinalIgnoreCase);
    public string Icon => Severity.ToUpperInvariant() switch
    {
        "OK" => "✓",
        "ERROR" => "✕",
        "WARNING" => "!",
        _ => "i"
    };
}

public sealed class WorkflowStage
{
    public string Number { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ToolHint { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsComplete { get; set; }
    public string StatusIcon => IsComplete ? "✓" : "○";
}

public sealed class ReleaseBuildResult
{
    public string ArchivePath { get; set; } = string.Empty;
    public string ManifestPath { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public long TotalBytes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public sealed class ProfessionalProjectManifest
{
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string WowVersion { get; set; } = string.Empty;
    public string CoreType { get; set; } = string.Empty;
    public string ClientStorageMode { get; set; } = string.Empty;
    public int MapId { get; set; }
    public string PatchVersion { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public Dictionary<string, string> Paths { get; set; } = new();
}
