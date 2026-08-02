using System.Security.Cryptography;
using PDS.Models;

namespace PDS.Services;

public sealed class AssetService
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    { ".wmo", ".m2", ".skin", ".anim", ".bone", ".skel", ".phys",
      ".blp", ".adt", ".wdt", ".dbc", ".db2", ".sql", ".lua", ".xml",
      ".png", ".jpg", ".jpeg", ".dds", ".wav", ".mp3" };

    public List<AssetItem> Scan(string root, IProgress<int>? progress = null)
    {
        var result = new List<AssetItem>();
        if (!Directory.Exists(root)) return result;
        int count = 0;
        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (string file in Directory.EnumerateFiles(root, "*", options))
        {
            string ext = Path.GetExtension(file);
            if (!Extensions.Contains(ext)) continue;

            try
            {
                FileInfo info = new(file);
                result.Add(new AssetItem
                {
                    Name = info.Name,
                    Type = ext.TrimStart('.').ToUpperInvariant(),
                    FullPath = info.FullName,
                    Size = info.Length,
                    Modified = info.LastWriteTime
                });
            }
            catch
            {
                continue;
            }

            if (++count % 100 == 0)
                progress?.Report(count);
        }
        return result.OrderBy(a => a.Type).ThenBy(a => a.Name).ToList();
    }

    public static string CalculateHash(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
