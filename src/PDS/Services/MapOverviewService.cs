using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PDS.Models;

namespace PDS.Services;

public sealed class MapOverviewService
{
    private static readonly Regex AdtNameRegex = new(
        @"^(?<map>.+)_(?<x>\d{1,2})_(?<y>\d{1,2})(?<suffix>(?:_[^.]+)?)\.adt$",
        RegexOptions.Compiled |
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant);

    public MapScanResult Scan(
        string root,
        IProgress<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            throw new DirectoryNotFoundException(root);

        string fullRoot = Path.GetFullPath(root.Trim());
        MapScanResult result = new() { RootPath = fullRoot, ScannedAt = DateTime.Now };

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        Dictionary<string, MapBuilder> builders = new(StringComparer.OrdinalIgnoreCase);
        int processed = 0;

        foreach (string path in Directory.EnumerateFiles(fullRoot, "*.adt", options))
        {
            processed++;
            if (processed % 100 == 0)
                progress?.Report($"ADT scan: {processed:N0} files …");

            string fileName = Path.GetFileName(path);
            Match match = AdtNameRegex.Match(fileName);
            if (!match.Success ||
                !int.TryParse(match.Groups["x"].Value, out int x) ||
                !int.TryParse(match.Groups["y"].Value, out int y) ||
                x is < 0 or > 63 || y is < 0 or > 63)
            {
                result.IgnoredAdtCount++;
                continue;
            }

            string mapName = match.Groups["map"].Value;
            string suffix = match.Groups["suffix"].Value;
            string directory = Path.GetDirectoryName(path) ?? fullRoot;
            string id = directory + "|" + mapName;

            if (!builders.TryGetValue(id, out MapBuilder? builder))
            {
                builder = new MapBuilder(mapName, directory);
                builders[id] = builder;
            }

            builder.Add(path, x, y, string.IsNullOrWhiteSpace(suffix));
            result.AdtFileCount++;
        }

        foreach (MapBuilder builder in builders.Values)
            result.Maps.Add(builder.Build());

        result.Maps = result.Maps
            .OrderByDescending(map => map.OccupiedTileCount)
            .ThenBy(map => map.MapName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(map => map.DirectoryPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        progress?.Report(
            $"{result.Maps.Count:N0} map(s), {result.AdtFileCount:N0} ADT file(s) found.");
        return result;
    }

    public void ExportJson(MapSetSummary map, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        File.WriteAllText(
            destination,
            JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }),
            Encoding.UTF8);
    }

    public void ExportCsv(MapSetSummary map, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Environment.CurrentDirectory);
        StringBuilder csv = new();
        csv.AppendLine("Map;X;Y;State;HasBaseADT;FileCount;TotalBytes;BaseADT;Files");

        foreach (MapTileInfo tile in map.Tiles.Where(tile => tile.HasAnyFiles))
        {
            csv.Append(E(map.MapName)).Append(';')
               .Append(tile.X).Append(';')
               .Append(tile.Y).Append(';')
               .Append(E(tile.State)).Append(';')
               .Append(tile.HasBaseAdt).Append(';')
               .Append(tile.FileCount).Append(';')
               .Append(tile.TotalSize).Append(';')
               .Append(E(tile.BaseAdtPath)).Append(';')
               .Append(E(string.Join(" | ", tile.Files)))
               .AppendLine();
        }

        File.WriteAllText(destination, csv.ToString(), new UTF8Encoding(true));
    }

    private static string E(string? value) =>
        '"' + (value ?? string.Empty).Replace("\"", "\"\"") + '"';

    private sealed class MapBuilder
    {
        private readonly string _mapName;
        private readonly string _directory;
        private readonly Dictionary<(int X, int Y), TileBuilder> _tiles = [];
        private int _fileCount;
        private int _componentCount;
        private long _totalSize;

        public MapBuilder(string mapName, string directory)
        {
            _mapName = mapName;
            _directory = directory;
        }

        public void Add(string path, int x, int y, bool isBase)
        {
            if (!_tiles.TryGetValue((x, y), out TileBuilder? tile))
            {
                tile = new TileBuilder(x, y);
                _tiles[(x, y)] = tile;
            }

            long size = 0;
            try { size = new FileInfo(path).Length; } catch { }
            tile.Files.Add(path);
            tile.TotalSize += size;

            if (isBase)
            {
                tile.HasBase = true;
                tile.BasePath = path;
            }
            else
            {
                _componentCount++;
            }

            _fileCount++;
            _totalSize += size;
        }

        public MapSetSummary Build()
        {
            List<MapTileInfo> tiles = new(4096);
            int baseCount = 0;
            int partialCount = 0;

            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if (_tiles.TryGetValue((x, y), out TileBuilder? data))
                    {
                        string state = data.HasBase ? "Present" : "Partial";
                        if (data.HasBase) baseCount++; else partialCount++;

                        tiles.Add(new MapTileInfo
                        {
                            X = x,
                            Y = y,
                            MapName = _mapName,
                            State = state,
                            HasBaseAdt = data.HasBase,
                            BaseAdtPath = data.BasePath,
                            Files = data.Files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList(),
                            TotalSize = data.TotalSize
                        });
                    }
                    else
                    {
                        tiles.Add(new MapTileInfo
                        {
                            X = x,
                            Y = y,
                            MapName = _mapName,
                            State = "Missing"
                        });
                    }
                }
            }

            List<(int X, int Y)> occupied = _tiles.Keys.ToList();
            int minX = occupied.Count == 0 ? 0 : occupied.Min(key => key.X);
            int maxX = occupied.Count == 0 ? 0 : occupied.Max(key => key.X);
            int minY = occupied.Count == 0 ? 0 : occupied.Min(key => key.Y);
            int maxY = occupied.Count == 0 ? 0 : occupied.Max(key => key.Y);

            return new MapSetSummary
            {
                Id = _directory + "|" + _mapName,
                MapName = _mapName,
                DirectoryPath = _directory,
                WdtPath = Path.Combine(_directory, _mapName + ".wdt"),
                WdlPath = Path.Combine(_directory, _mapName + ".wdl"),
                BaseTileCount = baseCount,
                PartialTileCount = partialCount,
                MissingTileCount = 4096 - baseCount - partialCount,
                AdtFileCount = _fileCount,
                ComponentFileCount = _componentCount,
                TotalSize = _totalSize,
                MinX = minX,
                MaxX = maxX,
                MinY = minY,
                MaxY = maxY,
                Tiles = tiles
            };
        }
    }

    private sealed class TileBuilder
    {
        public TileBuilder(int x, int y) { X = x; Y = y; }
        public int X { get; }
        public int Y { get; }
        public bool HasBase { get; set; }
        public string BasePath { get; set; } = string.Empty;
        public long TotalSize { get; set; }
        public List<string> Files { get; } = [];
    }
}
