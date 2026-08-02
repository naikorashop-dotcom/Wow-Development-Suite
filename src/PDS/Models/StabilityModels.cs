namespace PDS.Models;

public sealed class HealthCheckItem
{
    public string Severity { get; set; } = "Info";
    public string Area { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;

    public string Icon => Severity.ToUpperInvariant() switch
    {
        "OK" => "✓",
        "ERROR" => "✕",
        "WARNING" => "!",
        _ => "i"
    };
}

public sealed class RecoverySnapshot
{
    public string SuiteVersion { get; set; } = "3.1.0";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public AppConfig Config { get; set; } = new();
    public ProjectProfile Project { get; set; } = new();
}
