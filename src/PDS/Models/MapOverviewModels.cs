namespace PDS.Models;

public sealed class MapTileInfo
{
    public int X { get; set; }
    public int Y { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string State { get; set; } = "Missing";
    public bool HasBaseAdt { get; set; }
    public string BaseAdtPath { get; set; } = string.Empty;
    public List<string> Files { get; set; } = [];
    public long TotalSize { get; set; }

    public int FileCount => Files.Count;
    public string Coordinate => $"{X}, {Y}";
    public string DisplayCoordinate => $"X {X:00}  /  Y {Y:00}";
    public string TotalSizeText => FormatSize(TotalSize);
    public bool HasAnyFiles => Files.Count > 0;

    public string StateText => State switch
    {
        "Present" => "BASE ADT",
        "Partial" => "COMPONENTS ONLY",
        _ => "MISSING"
    };

    public string ToolTip =>
        $"{MapName}_{X}_{Y}.adt\n" +
        $"State: {StateText}\n" +
        $"Files: {FileCount}\n" +
        $"Size: {TotalSizeText}";

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1_048_576 => $"{bytes / 1024d:0.0} KB",
        < 1_073_741_824 => $"{bytes / 1_048_576d:0.00} MB",
        _ => $"{bytes / 1_073_741_824d:0.00} GB"
    };
}

public sealed class MapSetSummary
{
    public string Id { get; set; } = string.Empty;
    public string MapName { get; set; } = string.Empty;
    public string DirectoryPath { get; set; } = string.Empty;
    public string WdtPath { get; set; } = string.Empty;
    public string WdlPath { get; set; } = string.Empty;
    public bool HasWdt => File.Exists(WdtPath);
    public bool HasWdl => File.Exists(WdlPath);
    public int BaseTileCount { get; set; }
    public int PartialTileCount { get; set; }
    public int MissingTileCount { get; set; }
    public int AdtFileCount { get; set; }
    public int ComponentFileCount { get; set; }
    public long TotalSize { get; set; }
    public int MinX { get; set; }
    public int MaxX { get; set; }
    public int MinY { get; set; }
    public int MaxY { get; set; }
    public List<MapTileInfo> Tiles { get; set; } = [];

    public int OccupiedTileCount => BaseTileCount + PartialTileCount;
    public double WorldCoverage => OccupiedTileCount / 4096d * 100d;
    public int BoundsWidth => OccupiedTileCount == 0 ? 0 : MaxX - MinX + 1;
    public int BoundsHeight => OccupiedTileCount == 0 ? 0 : MaxY - MinY + 1;
    public int BoundsArea => BoundsWidth * BoundsHeight;
    public double BoundsCoverage => BoundsArea == 0
        ? 0
        : OccupiedTileCount / (double)BoundsArea * 100d;

    public string DisplayName =>
        $"{MapName}  •  {OccupiedTileCount} Tiles";

    public string RelativeLocation => DirectoryPath;
    public string TotalSizeText => FormatSize(TotalSize);

    public override string ToString() => DisplayName;

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1_048_576 => $"{bytes / 1024d:0.0} KB",
        < 1_073_741_824 => $"{bytes / 1_048_576d:0.00} MB",
        _ => $"{bytes / 1_073_741_824d:0.00} GB"
    };
}

public sealed class MapScanResult
{
    public string RootPath { get; set; } = string.Empty;
    public DateTime ScannedAt { get; set; } = DateTime.Now;
    public int AdtFileCount { get; set; }
    public int IgnoredAdtCount { get; set; }
    public List<MapSetSummary> Maps { get; set; } = [];
}
