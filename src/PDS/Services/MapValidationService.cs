using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PDS.Models;

namespace PDS.Services;

public sealed class MapValidationService
{
    private static readonly Regex TileNameRegex = new(
        @"^(?<map>.+)_(?<x>\d{1,3})_(?<y>\d{1,3})(?<suffix>(?:_[^.]+)?)\.adt$",
        RegexOptions.Compiled |
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant);

    public MapValidationReport Validate(
        MapSetSummary map,
        int projectMapId,
        string wowVersion,
        string projectName,
        IProgress<string>? progress = null)
    {
        MapValidationReport report = new()
        {
            ProjectName = projectName,
            MapName = map.MapName,
            MapDirectory = map.DirectoryPath,
            WowVersion = wowVersion,
            ProjectMapId = projectMapId,
            GeneratedAt = DateTime.Now,
            CheckedFileCount = map.AdtFileCount +
                (map.HasWdt ? 1 : 0) +
                (map.HasWdl ? 1 : 0)
        };

        progress?.Report("Validating map metadata …");
        ValidateMetadata(map, projectMapId, report);

        progress?.Report("Validating WDT and WDL files …");
        ValidateWorldFiles(map, report);

        progress?.Report("Validating ADT tiles …");
        ValidateTiles(map, report);

        progress?.Report("Validating split components …");
        ValidateSplitComponents(map, report);

        progress?.Report("Validating filenames and file sizes …");
        ValidateFiles(map, report);

        report.Issues = report.Issues
            .OrderBy(issue => SeverityRank(issue.Severity))
            .ThenBy(issue => issue.Category)
            .ThenBy(issue => issue.X ?? int.MaxValue)
            .ThenBy(issue => issue.Y ?? int.MaxValue)
            .ThenBy(issue => issue.Title)
            .ToList();

        report.ErrorCount = report.Issues.Count(issue =>
            issue.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        report.WarningCount = report.Issues.Count(issue =>
            issue.Severity.Equals("Warning", StringComparison.OrdinalIgnoreCase));
        report.InfoCount = report.Issues.Count(issue =>
            issue.Severity.Equals("Info", StringComparison.OrdinalIgnoreCase));

        CalculateScore(report);

        progress?.Report("Map validation completed.");
        return report;
    }

    public void ExportJson(
        MapValidationReport report,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination) ??
            Environment.CurrentDirectory);

        File.WriteAllText(
            destination,
            JsonSerializer.Serialize(
                report,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                }),
            Encoding.UTF8);
    }

    public void ExportHtml(
        MapValidationReport report,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination) ??
            Environment.CurrentDirectory);

        StringBuilder html = new();
        html.AppendLine("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        html.AppendLine("<title>PDS Map Validation Report</title>");
        html.AppendLine("<style>body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:0;padding:28px}h1,h2{color:#91ff46}.muted{color:#839889}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(145px,1fr));gap:10px;margin:20px 0}.card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}.number{font-size:28px;color:#9cff43;font-weight:600}.error{color:#ff806f}.warning{color:#f0d05c}.info{color:#7ccfff}table{width:100%;border-collapse:collapse;background:#030806}th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}th{color:#9cff43;background:#07150a}code{color:#74ddf5;word-break:break-all}</style></head><body>");
        html.AppendLine($"<h1>PDS Map Validation Report</h1><div class=\"muted\">{H(report.ProjectName)} · {H(report.MapName)} · Map ID {report.ProjectMapId} · WoW {H(report.WowVersion)}</div><div class=\"muted\"><code>{H(report.MapDirectory)}</code></div>");
        html.AppendLine("<div class=\"cards\">");
        Card(html, "Readiness", report.ReadinessScore, "%");
        Card(html, "Errors", report.ErrorCount);
        Card(html, "Warnings", report.WarningCount);
        Card(html, "Interior holes", report.InteriorHoleCount);
        Card(html, "Isolated tiles", report.IsolatedTileCount);
        Card(html, "Missing components", report.MissingComponentCount);
        Card(html, "Zero-byte files", report.ZeroByteFileCount);
        html.AppendLine("</div>");
        html.AppendLine($"<h2>Status: {H(report.ReadinessStatus)}</h2>");
        html.AppendLine("<table><thead><tr><th>Severity</th><th>Category</th><th>Coordinate</th><th>Issue</th><th>Details</th><th>Suggested action</th><th>File</th></tr></thead><tbody>");
        foreach (MapValidationIssue issue in report.Issues)
        {
            string css = issue.Severity.ToLowerInvariant();
            html.AppendLine($"<tr><td class=\"{H(css)}\">{H(issue.Severity)}</td><td>{H(issue.Category)}</td><td>{H(issue.Coordinate)}</td><td>{H(issue.Title)}</td><td>{H(issue.Details)}</td><td>{H(issue.SuggestedAction)}</td><td><code>{H(issue.FilePath)}</code></td></tr>");
        }
        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(destination, html.ToString(), Encoding.UTF8);
    }

    private static void ValidateMetadata(
        MapSetSummary map,
        int projectMapId,
        MapValidationReport report)
    {
        if (projectMapId <= 0)
        {
            Add(report, "Error", "Metadata", "Invalid Map ID",
                "The project Map ID must be greater than zero.",
                "Set the correct Map ID in the project settings.",
                map.DirectoryPath);
        }

        if (string.IsNullOrWhiteSpace(map.MapName))
        {
            Add(report, "Error", "Metadata", "Map name is empty",
                "The internal map name could not be determined.",
                "Rename the WDT and ADT files to a consistent internal map name.",
                map.DirectoryPath);
        }
        else if (map.MapName.Any(char.IsWhiteSpace))
        {
            Add(report, "Warning", "Metadata", "Map name contains spaces",
                "Internal WoW map names normally avoid spaces.",
                "Use a compact internal name and keep the display name in Map.dbc.",
                map.DirectoryPath);
        }

        if (map.BaseTileCount == 0)
        {
            Add(report, "Error", "ADT structure", "No base ADT tiles",
                "The selected map has no complete base ADT files.",
                "Export or restore at least one MapName_X_Y.adt file.",
                map.DirectoryPath);
        }
    }

    private static void ValidateWorldFiles(
        MapSetSummary map,
        MapValidationReport report)
    {
        string expectedWdt = Path.Combine(
            map.DirectoryPath,
            map.MapName + ".wdt");

        if (!map.HasWdt)
        {
            Add(report, "Error", "WDT", "WDT file is missing",
                "A map requires its root WDT file to define the world tile table.",
                "Create or restore the matching WDT before packaging the map.",
                expectedWdt);
        }
        else
        {
            FileInfo info = new(map.WdtPath);
            if (info.Length == 0)
            {
                report.ZeroByteFileCount++;
                Add(report, "Error", "WDT", "WDT file is empty",
                    "The WDT exists but contains zero bytes.",
                    "Restore or regenerate the WDT file.",
                    map.WdtPath);
            }
        }

        if (!map.HasWdl)
        {
            Add(report, "Info", "WDL", "WDL file is missing",
                "The low-resolution world file is not present.",
                "Generate a WDL when your target workflow or client requires distant terrain.",
                Path.Combine(map.DirectoryPath, map.MapName + ".wdl"));
        }
    }

    private static void ValidateTiles(
        MapSetSummary map,
        MapValidationReport report)
    {
        HashSet<(int X, int Y)> occupied = map.Tiles
            .Where(tile => tile.HasAnyFiles)
            .Select(tile => (tile.X, tile.Y))
            .ToHashSet();

        foreach (MapTileInfo tile in map.Tiles.Where(tile => tile.State == "Partial"))
        {
            Add(report, "Error", "ADT structure", "Components without base ADT",
                "Split or component ADT files exist, but the base ADT is missing.",
                "Restore the matching MapName_X_Y.adt base file.",
                tile.Files.FirstOrDefault() ?? tile.BaseAdtPath,
                tile.X,
                tile.Y);
        }

        if (map.OccupiedTileCount == 0)
            return;

        foreach (MapTileInfo tile in map.Tiles.Where(tile => !tile.HasAnyFiles))
        {
            if (tile.X <= map.MinX || tile.X >= map.MaxX ||
                tile.Y <= map.MinY || tile.Y >= map.MaxY)
            {
                continue;
            }

            bool left = occupied.Contains((tile.X - 1, tile.Y));
            bool right = occupied.Contains((tile.X + 1, tile.Y));
            bool up = occupied.Contains((tile.X, tile.Y - 1));
            bool down = occupied.Contains((tile.X, tile.Y + 1));

            if (left && right && up && down)
            {
                report.InteriorHoleCount++;
                Add(report, "Warning", "Tile coverage", "Interior tile hole",
                    "A missing tile is completely surrounded by occupied tiles.",
                    "Verify whether this hole is intentional; otherwise restore the ADT.",
                    Path.Combine(map.DirectoryPath, $"{map.MapName}_{tile.X}_{tile.Y}.adt"),
                    tile.X,
                    tile.Y);
            }
        }

        foreach (MapTileInfo tile in map.Tiles.Where(tile => tile.HasAnyFiles))
        {
            int neighbors = 0;
            if (occupied.Contains((tile.X - 1, tile.Y))) neighbors++;
            if (occupied.Contains((tile.X + 1, tile.Y))) neighbors++;
            if (occupied.Contains((tile.X, tile.Y - 1))) neighbors++;
            if (occupied.Contains((tile.X, tile.Y + 1))) neighbors++;

            if (neighbors == 0 && map.OccupiedTileCount > 1)
            {
                report.IsolatedTileCount++;
                Add(report, "Warning", "Tile coverage", "Isolated tile",
                    "This tile has no directly adjacent map tile.",
                    "Check its coordinate and confirm that it belongs to this map.",
                    tile.BaseAdtPath.Length > 0 ? tile.BaseAdtPath : tile.Files.FirstOrDefault() ?? map.DirectoryPath,
                    tile.X,
                    tile.Y);
            }
        }
    }

    private static void ValidateSplitComponents(
        MapSetSummary map,
        MapValidationReport report)
    {
        List<MapTileInfo> baseTiles = map.Tiles
            .Where(tile => tile.HasBaseAdt)
            .ToList();

        if (baseTiles.Count == 0)
            return;

        Dictionary<string, int> suffixCounts = new(StringComparer.OrdinalIgnoreCase);

        foreach (MapTileInfo tile in baseTiles)
        {
            foreach (string file in tile.Files)
            {
                string suffix = ComponentSuffix(map.MapName, tile.X, tile.Y, file);
                if (string.IsNullOrWhiteSpace(suffix))
                    continue;

                suffixCounts[suffix] = suffixCounts.TryGetValue(suffix, out int count)
                    ? count + 1
                    : 1;
            }
        }

        int threshold = Math.Max(2, (int)Math.Ceiling(baseTiles.Count * 0.60));
        List<string> dominantSuffixes = suffixCounts
            .Where(pair => pair.Value >= threshold)
            .Select(pair => pair.Key)
            .OrderBy(value => value)
            .ToList();

        foreach (string suffix in dominantSuffixes)
        {
            foreach (MapTileInfo tile in baseTiles)
            {
                bool present = tile.Files.Any(file =>
                    ComponentSuffix(map.MapName, tile.X, tile.Y, file)
                        .Equals(suffix, StringComparison.OrdinalIgnoreCase));

                if (present)
                    continue;

                report.MissingComponentCount++;
                string expected = Path.Combine(
                    map.DirectoryPath,
                    $"{map.MapName}_{tile.X}_{tile.Y}{suffix}.adt");

                Add(report, "Warning", "Split components", $"Missing {suffix} component",
                    $"This component exists for most tiles but is missing at {tile.X}, {tile.Y}.",
                    "Re-export the tile component or confirm that it is intentionally absent.",
                    expected,
                    tile.X,
                    tile.Y);
            }
        }
    }

    private static void ValidateFiles(
        MapSetSummary map,
        MapValidationReport report)
    {
        EnumerationOptions options = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (string file in Directory.EnumerateFiles(map.DirectoryPath, "*.adt", options))
        {
            string name = Path.GetFileName(file);
            Match match = TileNameRegex.Match(name);

            if (!match.Success)
            {
                Add(report, "Warning", "Filename", "Unrecognized ADT filename",
                    "The file does not match MapName_X_Y.adt or a split-component variant.",
                    "Rename the file or verify that it belongs to the selected map.",
                    file);
                continue;
            }

            int x = int.Parse(match.Groups["x"].Value);
            int y = int.Parse(match.Groups["y"].Value);

            if (x is < 0 or > 63 || y is < 0 or > 63)
            {
                Add(report, "Error", "Coordinate", "ADT coordinate outside 0–63",
                    $"The filename encodes coordinate {x}, {y}.",
                    "Correct the tile coordinate before loading it in Noggit or the client.",
                    file,
                    x,
                    y);
            }

            try
            {
                if (new FileInfo(file).Length == 0)
                {
                    report.ZeroByteFileCount++;
                    Add(report, "Error", "File integrity", "Empty ADT file",
                        "The ADT contains zero bytes.",
                        "Restore or re-export the tile.",
                        file,
                        x,
                        y);
                }
            }
            catch
            {
                Add(report, "Warning", "File access", "ADT could not be inspected",
                    "PDS could not read the file information.",
                    "Check file permissions and whether another program locks the file.",
                    file,
                    x,
                    y);
            }
        }
    }

    private static string ComponentSuffix(
        string mapName,
        int x,
        int y,
        string file)
    {
        string stem = Path.GetFileNameWithoutExtension(file);
        string prefix = $"{mapName}_{x}_{y}";

        if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        return stem[prefix.Length..];
    }

    private static void CalculateScore(MapValidationReport report)
    {
        int score = 100;

        foreach (MapValidationIssue issue in report.Issues)
        {
            score -= issue.Severity.ToUpperInvariant() switch
            {
                "ERROR" => 14,
                "WARNING" => 4,
                _ => 0
            };
        }

        score = Math.Clamp(score, 0, 100);
        report.ReadinessScore = score;
        report.ReadinessStatus = score switch
        {
            >= 90 when report.ErrorCount == 0 => "READY",
            >= 70 => "REVIEW REQUIRED",
            >= 40 => "NOT READY",
            _ => "CRITICAL"
        };
    }

    private static void Add(
        MapValidationReport report,
        string severity,
        string category,
        string title,
        string details,
        string suggestedAction,
        string filePath,
        int? x = null,
        int? y = null)
    {
        report.Issues.Add(new MapValidationIssue
        {
            Severity = severity,
            Category = category,
            Title = title,
            Details = details,
            SuggestedAction = suggestedAction,
            FilePath = filePath,
            X = x,
            Y = y
        });
    }

    private static int SeverityRank(string severity) =>
        severity.ToUpperInvariant() switch
        {
            "ERROR" => 0,
            "WARNING" => 1,
            "INFO" => 2,
            _ => 3
        };

    private static void Card(
        StringBuilder html,
        string title,
        int value,
        string suffix = "")
    {
        html.AppendLine($"<div class=\"card\"><div class=\"muted\">{H(title)}</div><div class=\"number\">{value:N0}{H(suffix)}</div></div>");
    }

    private static string H(string? value) =>
        WebUtility.HtmlEncode(value ?? string.Empty);
}
