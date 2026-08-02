namespace PDS.Models;

public sealed class CommandPaletteItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Icon { get; set; } = "◇";
    public string Shortcut { get; set; } = string.Empty;
    public string ActionKind { get; set; } = string.Empty;
    public string ActionValue { get; set; } = string.Empty;
    public int RecentRank { get; set; } = int.MaxValue;

    public bool IsRecent => RecentRank != int.MaxValue;

    public string SearchText =>
        $"{Title} {Subtitle} {Category} {ActionValue}"
            .ToLowerInvariant();
}
