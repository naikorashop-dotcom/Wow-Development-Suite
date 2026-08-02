using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PDS.Models;

namespace PDS.Services;

public sealed class AssetDependencyService
{
    private const long MaximumBinaryInspectionBytes =
        128L * 1024L * 1024L;

    private static readonly Regex TextureReferenceRegex = new(
        @"(?i)(?:[a-z0-9_ .\-]+[\\/])*[a-z0-9_ .\-]+\.blp",
        RegexOptions.Compiled |
        RegexOptions.CultureInvariant);

    private static readonly Regex WmoGroupRegex = new(
        @"^(?<root>.+)_(?<group>\d{3})\.wmo$",
        RegexOptions.Compiled |
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant);

    private static readonly Regex SkinRegex = new(
        @"^(?<root>.+?)(?<index>\d{2})\.skin$",
        RegexOptions.Compiled |
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant);

    public AssetDependencyReport Analyze(
        IReadOnlyCollection<AssetItem> assets,
        string assetRoot,
        string projectName,
        IProgress<string>? progress = null)
    {
        string normalizedRoot = NormalizeRoot(assetRoot);

        AssetDependencyReport report = new()
        {
            ProjectName = projectName,
            AssetRoot = normalizedRoot,
            GeneratedAt = DateTime.Now,
            ScannedAssetCount = assets.Count
        };

        List<AssetItem> assetList = assets
            .OrderBy(asset => asset.Type)
            .ThenBy(asset => asset.Name)
            .ToList();

        Dictionary<string, AssetItem> pathIndex = assetList
            .GroupBy(
                asset => NormalizeAbsolute(asset.FullPath),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);

        Dictionary<string, string> relativeIndex = assetList
            .Select(asset => new
            {
                Key = NormalizeReference(
                    SafeRelativePath(
                        normalizedRoot,
                        asset.FullPath)),
                asset.FullPath
            })
            .Where(item =>
                !string.IsNullOrWhiteSpace(item.Key))
            .GroupBy(
                item => item.Key,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First().FullPath,
                StringComparer.OrdinalIgnoreCase);

        Dictionary<string, List<string>> fileNameIndex = assetList
            .GroupBy(
                asset => asset.Name,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(asset => asset.FullPath)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        HashSet<string> referencedTexturePaths = new(
            StringComparer.OrdinalIgnoreCase);

        AnalyzeEmptyFiles(
            assetList,
            report);

        AnalyzeM2AndSkin(
            assetList,
            normalizedRoot,
            relativeIndex,
            fileNameIndex,
            report,
            referencedTexturePaths,
            progress);

        AnalyzeWmo(
            assetList,
            normalizedRoot,
            relativeIndex,
            fileNameIndex,
            report,
            referencedTexturePaths,
            progress);

        AnalyzeExactDuplicates(
            assetList,
            report,
            progress);

        AnalyzeUnreferencedTextures(
            assetList,
            referencedTexturePaths,
            report);

        report.Links = report.Links
            .GroupBy(link => new
            {
                Source = NormalizeAbsolute(link.SourcePath),
                Target = NormalizeAbsolute(link.TargetPath),
                link.Relation
            })
            .Select(group => group.First())
            .OrderBy(link => link.Relation)
            .ThenBy(link => link.SourceName)
            .ThenBy(link => link.TargetName)
            .ToList();

        report.Issues = report.Issues
            .OrderBy(issue => SeverityRank(issue.Severity))
            .ThenBy(issue => issue.Kind)
            .ThenBy(issue => issue.AssetName)
            .ToList();

        report.LinkCount = report.Links.Count;
        report.ErrorCount = report.Issues.Count(issue =>
            issue.Severity.Equals(
                "Error",
                StringComparison.OrdinalIgnoreCase));

        report.WarningCount = report.Issues.Count(issue =>
            issue.Severity.Equals(
                "Warning",
                StringComparison.OrdinalIgnoreCase));

        report.MissingCount = report.Issues.Count(issue =>
            issue.IsMissing);

        report.OrphanCount = report.Issues.Count(issue =>
            issue.IsOrphan);

        progress?.Report("Dependency analysis completed.");
        return report;
    }

    public void ExportJson(
        AssetDependencyReport report,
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
        AssetDependencyReport report,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination) ??
            Environment.CurrentDirectory);

        StringBuilder html = new();

        html.AppendLine("<!doctype html>");
        html.AppendLine("<html lang=\"en\"><head>");
        html.AppendLine("<meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        html.AppendLine("<title>PDS Asset Dependency Report</title>");
        html.AppendLine(
            "<style>" +
            "body{background:#020604;color:#d8e7da;font-family:Segoe UI,Arial;margin:0;padding:28px}" +
            "h1,h2{color:#91ff46}small,.muted{color:#7e9382}" +
            ".cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:10px;margin:20px 0}" +
            ".card{background:#07100b;border:1px solid #245f2d;border-radius:7px;padding:14px}" +
            ".number{font-size:28px;color:#9cff43;font-weight:600}" +
            "table{width:100%;border-collapse:collapse;background:#030806;margin-top:12px}" +
            "th,td{border:1px solid #174d22;padding:8px;text-align:left;vertical-align:top}" +
            "th{color:#9cff43;background:#07150a}" +
            ".error{color:#ff806f}.warning{color:#f0d05c}.info{color:#7ccfff}" +
            "code{color:#74ddf5;word-break:break-all}" +
            "</style></head><body>");

        html.AppendLine(
            $"<h1>PDS Asset Dependency Report</h1>" +
            $"<div class=\"muted\">{H(report.ProjectName)} · " +
            $"{H(report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"))}</div>" +
            $"<div class=\"muted\"><code>{H(report.AssetRoot)}</code></div>");

        html.AppendLine("<div class=\"cards\">");
        AppendCard(html, "Assets", report.ScannedAssetCount);
        AppendCard(html, "Links", report.LinkCount);
        AppendCard(html, "Errors", report.ErrorCount);
        AppendCard(html, "Warnings", report.WarningCount);
        AppendCard(html, "Missing", report.MissingCount);
        AppendCard(html, "Orphans", report.OrphanCount);
        AppendCard(
            html,
            "Duplicate groups",
            report.DuplicateGroupCount);
        html.AppendLine("</div>");

        html.AppendLine("<h2>Issues</h2>");
        html.AppendLine(
            "<table><thead><tr>" +
            "<th>Severity</th><th>Kind</th><th>Asset</th>" +
            "<th>Details</th><th>Suggested action</th>" +
            "<th>Related path</th></tr></thead><tbody>");

        foreach (AssetDependencyIssue issue in report.Issues)
        {
            string css = issue.Severity.ToLowerInvariant();

            html.AppendLine(
                $"<tr><td class=\"{H(css)}\">{H(issue.Severity)}</td>" +
                $"<td>{H(issue.Kind)}</td>" +
                $"<td><code>{H(issue.AssetPath)}</code></td>" +
                $"<td>{H(issue.Details)}</td>" +
                $"<td>{H(issue.SuggestedAction)}</td>" +
                $"<td><code>{H(issue.RelatedPath)}</code></td></tr>");
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine("<h2>Dependency links</h2>");
        html.AppendLine(
            "<table><thead><tr><th>Status</th><th>Relation</th>" +
            "<th>Source</th><th>Target</th></tr></thead><tbody>");

        foreach (AssetDependencyLink link in report.Links)
        {
            html.AppendLine(
                $"<tr><td class=\"{(link.Exists ? "info" : "error")}\">" +
                $"{(link.Exists ? "OK" : "MISSING")}</td>" +
                $"<td>{H(link.Relation)}</td>" +
                $"<td><code>{H(link.SourcePath)}</code></td>" +
                $"<td><code>{H(link.TargetPath)}</code></td></tr>");
        }

        html.AppendLine("</tbody></table></body></html>");
        File.WriteAllText(
            destination,
            html.ToString(),
            Encoding.UTF8);
    }

    private static void AnalyzeEmptyFiles(
        IEnumerable<AssetItem> assets,
        AssetDependencyReport report)
    {
        foreach (AssetItem asset in assets.Where(asset =>
                     asset.Size == 0))
        {
            AddIssue(
                report,
                "Error",
                "Empty asset",
                asset,
                string.Empty,
                "The asset file is empty.",
                "Restore or re-export the file.",
                isMissing: false,
                isOrphan: false,
                isDuplicate: false);
        }
    }

    private static void AnalyzeM2AndSkin(
        IReadOnlyCollection<AssetItem> assets,
        string root,
        IReadOnlyDictionary<string, string> relativeIndex,
        IReadOnlyDictionary<string, List<string>> fileNameIndex,
        AssetDependencyReport report,
        ISet<string> referencedTexturePaths,
        IProgress<string>? progress)
    {
        List<AssetItem> m2Files = assets
            .Where(asset => asset.Type.Equals(
                "M2",
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        List<AssetItem> skinFiles = assets
            .Where(asset => asset.Type.Equals(
                "SKIN",
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        int processed = 0;

        foreach (AssetItem m2 in m2Files)
        {
            progress?.Report(
                $"M2 dependencies: {++processed}/{m2Files.Count}");

            string directory =
                Path.GetDirectoryName(m2.FullPath) ??
                string.Empty;

            string stem =
                Path.GetFileNameWithoutExtension(
                    m2.FullPath);

            List<AssetItem> matchingSkins = skinFiles
                .Where(skin =>
                    Path.GetDirectoryName(skin.FullPath)
                        ?.Equals(
                            directory,
                            StringComparison.OrdinalIgnoreCase) ==
                        true &&
                    SkinBelongsToM2(
                        skin.Name,
                        stem))
                .ToList();

            if (matchingSkins.Count == 0)
            {
                string expected = Path.Combine(
                    directory,
                    stem + "00.skin");

                AddLink(
                    report,
                    m2.FullPath,
                    expected,
                    "M2 → SKIN",
                    false);

                AddIssue(
                    report,
                    "Error",
                    "Missing SKIN",
                    m2,
                    expected,
                    "No matching SKIN file was found for this M2 model.",
                    "Export or restore at least the matching 00.skin file.",
                    isMissing: true,
                    isOrphan: false,
                    isDuplicate: false);
            }
            else
            {
                foreach (AssetItem skin in matchingSkins)
                {
                    AddLink(
                        report,
                        m2.FullPath,
                        skin.FullPath,
                        "M2 → SKIN",
                        true);
                }
            }

            AnalyzeTextureReferences(
                m2,
                root,
                relativeIndex,
                fileNameIndex,
                report,
                referencedTexturePaths);
        }

        foreach (AssetItem skin in skinFiles)
        {
            Match match = SkinRegex.Match(skin.Name);

            if (!match.Success)
            {
                AddIssue(
                    report,
                    "Warning",
                    "Unusual SKIN name",
                    skin,
                    string.Empty,
                    "The SKIN filename does not use the usual Model00.skin pattern.",
                    "Verify that the model and skin names match the target client.",
                    isMissing: false,
                    isOrphan: false,
                    isDuplicate: false);
                continue;
            }

            string expectedM2 = Path.Combine(
                Path.GetDirectoryName(skin.FullPath) ??
                string.Empty,
                match.Groups["root"].Value +
                ".m2");

            bool exists = File.Exists(expectedM2);

            AddLink(
                report,
                skin.FullPath,
                expectedM2,
                "SKIN → M2",
                exists);

            if (!exists)
            {
                AddIssue(
                    report,
                    "Error",
                    "Orphaned SKIN",
                    skin,
                    expectedM2,
                    "This SKIN file has no matching M2 model.",
                    "Restore the M2 or remove the orphaned SKIN file.",
                    isMissing: true,
                    isOrphan: true,
                    isDuplicate: false);
            }
        }
    }

    private static void AnalyzeWmo(
        IReadOnlyCollection<AssetItem> assets,
        string root,
        IReadOnlyDictionary<string, string> relativeIndex,
        IReadOnlyDictionary<string, List<string>> fileNameIndex,
        AssetDependencyReport report,
        ISet<string> referencedTexturePaths,
        IProgress<string>? progress)
    {
        List<AssetItem> wmoFiles = assets
            .Where(asset => asset.Type.Equals(
                "WMO",
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        int processed = 0;

        foreach (AssetItem wmo in wmoFiles)
        {
            progress?.Report(
                $"WMO dependencies: {++processed}/{wmoFiles.Count}");

            string directory =
                Path.GetDirectoryName(wmo.FullPath) ??
                string.Empty;

            Match groupMatch =
                WmoGroupRegex.Match(wmo.Name);

            if (groupMatch.Success)
            {
                string rootPath = Path.Combine(
                    directory,
                    groupMatch.Groups["root"].Value +
                    ".wmo");

                bool rootExists = File.Exists(rootPath);

                AddLink(
                    report,
                    wmo.FullPath,
                    rootPath,
                    "WMO group → root",
                    rootExists);

                if (!rootExists)
                {
                    AddIssue(
                        report,
                        "Error",
                        "Missing WMO root",
                        wmo,
                        rootPath,
                        "The WMO group file has no matching root WMO.",
                        "Restore the root WMO or rename the group correctly.",
                        isMissing: true,
                        isOrphan: true,
                        isDuplicate: false);
                }
            }
            else
            {
                string rootStem =
                    Path.GetFileNameWithoutExtension(
                        wmo.FullPath);

                List<AssetItem> groups = wmoFiles
                    .Where(candidate =>
                    {
                        Match candidateMatch =
                            WmoGroupRegex.Match(
                                candidate.Name);

                        return candidateMatch.Success &&
                            Path.GetDirectoryName(
                                candidate.FullPath)
                                ?.Equals(
                                    directory,
                                    StringComparison.OrdinalIgnoreCase) ==
                                true &&
                            candidateMatch.Groups["root"].Value
                                .Equals(
                                    rootStem,
                                    StringComparison.OrdinalIgnoreCase);
                    })
                    .ToList();

                if (groups.Count == 0)
                {
                    AddIssue(
                        report,
                        "Warning",
                        "WMO without groups",
                        wmo,
                        string.Empty,
                        "No numbered WMO group files were found next to this root WMO.",
                        "Verify whether this WMO is intentionally group-less or incomplete.",
                        isMissing: false,
                        isOrphan: false,
                        isDuplicate: false);
                }
                else
                {
                    foreach (AssetItem group in groups)
                    {
                        AddLink(
                            report,
                            wmo.FullPath,
                            group.FullPath,
                            "WMO root → group",
                            true);
                    }
                }
            }

            AnalyzeTextureReferences(
                wmo,
                root,
                relativeIndex,
                fileNameIndex,
                report,
                referencedTexturePaths);
        }
    }

    private static void AnalyzeTextureReferences(
        AssetItem source,
        string root,
        IReadOnlyDictionary<string, string> relativeIndex,
        IReadOnlyDictionary<string, List<string>> fileNameIndex,
        AssetDependencyReport report,
        ISet<string> referencedTexturePaths)
    {
        foreach (string reference in
                 ExtractTextureReferences(source.FullPath))
        {
            string target = ResolveReference(
                source.FullPath,
                reference,
                root,
                relativeIndex,
                fileNameIndex);

            bool exists = File.Exists(target);

            AddLink(
                report,
                source.FullPath,
                target,
                $"{source.Type} → BLP",
                exists);

            if (exists)
            {
                referencedTexturePaths.Add(
                    NormalizeAbsolute(target));
            }
            else
            {
                AddIssue(
                    report,
                    "Error",
                    "Missing texture",
                    source,
                    target,
                    $"Referenced texture was not found: {reference}",
                    "Restore the BLP file or correct the texture path in the asset.",
                    isMissing: true,
                    isOrphan: false,
                    isDuplicate: false);
            }
        }
    }

    private static void AnalyzeExactDuplicates(
        IReadOnlyCollection<AssetItem> assets,
        AssetDependencyReport report,
        IProgress<string>? progress)
    {
        List<IGrouping<(string Name, long Size), AssetItem>>
            candidates = assets
                .Where(asset => asset.Size > 0)
                .GroupBy(asset => (
                    asset.Name.ToLowerInvariant(),
                    asset.Size))
                .Where(group => group.Count() > 1)
                .ToList();

        int candidateIndex = 0;

        foreach (IGrouping<(string Name, long Size), AssetItem>
                 candidate in candidates)
        {
            progress?.Report(
                $"Duplicate hashes: {++candidateIndex}/{candidates.Count}");

            List<(AssetItem Asset, string Hash)> hashes = [];

            foreach (AssetItem asset in candidate)
            {
                try
                {
                    hashes.Add((
                        asset,
                        CalculateHash(asset.FullPath)));
                }
                catch
                {
                    // An inaccessible file is already covered by other checks.
                }
            }

            foreach (IGrouping<string, (AssetItem Asset, string Hash)>
                     exactGroup in hashes
                         .GroupBy(
                             entry => entry.Hash,
                             StringComparer.OrdinalIgnoreCase)
                         .Where(group => group.Count() > 1))
            {
                List<AssetItem> duplicates = exactGroup
                    .Select(entry => entry.Asset)
                    .ToList();

                AssetItem canonical = duplicates[0];
                report.DuplicateGroupCount++;

                string related = string.Join(
                    Environment.NewLine,
                    duplicates
                        .Skip(1)
                        .Select(asset => asset.FullPath));

                AddIssue(
                    report,
                    "Warning",
                    "Exact duplicate",
                    canonical,
                    related,
                    $"{duplicates.Count} byte-identical files share the same name and size.",
                    "Keep one canonical file and review whether the other copies are required.",
                    isMissing: false,
                    isOrphan: false,
                    isDuplicate: true);

                foreach (AssetItem duplicate in
                         duplicates.Skip(1))
                {
                    AddLink(
                        report,
                        duplicate.FullPath,
                        canonical.FullPath,
                        "Exact duplicate of",
                        true);
                }
            }
        }
    }

    private static void AnalyzeUnreferencedTextures(
        IReadOnlyCollection<AssetItem> assets,
        ISet<string> referencedTexturePaths,
        AssetDependencyReport report)
    {
        List<AssetItem> unreferenced = assets
            .Where(asset => asset.Type.Equals(
                "BLP",
                StringComparison.OrdinalIgnoreCase))
            .Where(asset =>
                !referencedTexturePaths.Contains(
                    NormalizeAbsolute(
                        asset.FullPath)))
            .ToList();

        int maximumVisibleOrphanIssues = 300;

        foreach (AssetItem texture in unreferenced
                     .Take(maximumVisibleOrphanIssues))
        {
            AddIssue(
                report,
                "Info",
                "Unreferenced BLP",
                texture,
                string.Empty,
                "This BLP is not referenced by the scanned M2 or WMO files.",
                "It may still be used by ADT, DBC, UI or scripts; verify before deleting it.",
                isMissing: false,
                isOrphan: true,
                isDuplicate: false);
        }

        if (unreferenced.Count >
            maximumVisibleOrphanIssues)
        {
            report.Issues.Add(
                new AssetDependencyIssue
                {
                    Severity = "Info",
                    Kind = "Additional unreferenced BLP files",
                    AssetType = "BLP",
                    Details =
                        $"{unreferenced.Count - maximumVisibleOrphanIssues} additional unreferenced textures were counted but not listed individually.",
                    SuggestedAction =
                        "Use the JSON report or search the Asset Browser for a complete review.",
                    IsOrphan = true
                });
        }
    }

    private static IReadOnlyCollection<string>
        ExtractTextureReferences(string path)
    {
        if (!File.Exists(path))
            return [];

        FileInfo info = new(path);

        if (info.Length <= 0 ||
            info.Length > MaximumBinaryInspectionBytes)
        {
            return [];
        }

        byte[] data;

        try
        {
            data = File.ReadAllBytes(path);
        }
        catch
        {
            return [];
        }

        HashSet<string> references = new(
            StringComparer.OrdinalIgnoreCase);

        StringBuilder current = new();

        void ProcessCurrent()
        {
            if (current.Length < 5)
            {
                current.Clear();
                return;
            }

            string sequence = current.ToString();

            foreach (Match match in
                     TextureReferenceRegex.Matches(sequence))
            {
                string value = match.Value
                    .Trim()
                    .Trim('"', '\'', '\0');

                if (!string.IsNullOrWhiteSpace(value))
                    references.Add(value);
            }

            current.Clear();
        }

        foreach (byte value in data)
        {
            if (value is >= 32 and <= 126)
            {
                if (current.Length < 1024)
                    current.Append((char)value);
            }
            else
            {
                ProcessCurrent();
            }
        }

        ProcessCurrent();
        return references;
    }

    private static string ResolveReference(
        string sourcePath,
        string reference,
        string root,
        IReadOnlyDictionary<string, string> relativeIndex,
        IReadOnlyDictionary<string, List<string>> fileNameIndex)
    {
        string normalizedReference =
            NormalizeReference(reference);

        if (string.IsNullOrWhiteSpace(
                normalizedReference))
        {
            return reference;
        }

        string operatingSystemReference =
            normalizedReference.Replace(
                '/',
                Path.DirectorySeparatorChar);

        if (Path.IsPathFullyQualified(
                operatingSystemReference) &&
            File.Exists(operatingSystemReference))
        {
            return Path.GetFullPath(
                operatingSystemReference);
        }

        string besideSource = Path.Combine(
            Path.GetDirectoryName(sourcePath) ??
            root,
            operatingSystemReference);

        if (File.Exists(besideSource))
            return Path.GetFullPath(besideSource);

        string belowRoot = Path.Combine(
            root,
            operatingSystemReference);

        if (File.Exists(belowRoot))
            return Path.GetFullPath(belowRoot);

        if (relativeIndex.TryGetValue(
                normalizedReference,
                out string? indexedPath))
        {
            return indexedPath;
        }

        string fileName =
            Path.GetFileName(
                operatingSystemReference);

        if (!string.IsNullOrWhiteSpace(fileName) &&
            fileNameIndex.TryGetValue(
                fileName,
                out List<string>? candidates) &&
            candidates.Count == 1)
        {
            return candidates[0];
        }

        return belowRoot;
    }

    private static void AddIssue(
        AssetDependencyReport report,
        string severity,
        string kind,
        AssetItem asset,
        string relatedPath,
        string details,
        string suggestedAction,
        bool isMissing,
        bool isOrphan,
        bool isDuplicate)
    {
        report.Issues.Add(
            new AssetDependencyIssue
            {
                Severity = severity,
                Kind = kind,
                AssetType = asset.Type,
                AssetPath = asset.FullPath,
                RelatedPath = relatedPath,
                Details = details,
                SuggestedAction = suggestedAction,
                IsMissing = isMissing,
                IsOrphan = isOrphan,
                IsDuplicate = isDuplicate
            });
    }

    private static void AddLink(
        AssetDependencyReport report,
        string source,
        string target,
        string relation,
        bool exists,
        bool optional = false)
    {
        report.Links.Add(
            new AssetDependencyLink
            {
                SourcePath = source,
                TargetPath = target,
                Relation = relation,
                Exists = exists,
                IsOptional = optional
            });
    }

    private static bool SkinBelongsToM2(
        string skinFileName,
        string m2Stem)
    {
        Match match =
            SkinRegex.Match(skinFileName);

        return match.Success &&
            match.Groups["root"].Value.Equals(
                m2Stem,
                StringComparison.OrdinalIgnoreCase);
    }

    private static string CalculateHash(
        string path)
    {
        using FileStream stream =
            File.OpenRead(path);

        return Convert.ToHexString(
            SHA256.HashData(stream));
    }

    private static string NormalizeRoot(
        string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return Environment.CurrentDirectory;

        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch
        {
            return path.Trim();
        }
    }

    private static string NormalizeAbsolute(
        string path)
    {
        try
        {
            return Path
                .GetFullPath(path)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.Trim();
        }
    }

    private static string NormalizeReference(
        string value) =>
        value
            .Trim()
            .Trim('"', '\'', '\0')
            .Replace('\\', '/')
            .TrimStart('.', '/')
            .ToLowerInvariant();

    private static string SafeRelativePath(
        string root,
        string path)
    {
        try
        {
            return Path.GetRelativePath(
                root,
                path);
        }
        catch
        {
            return path;
        }
    }

    private static int SeverityRank(
        string severity) =>
        severity.ToUpperInvariant() switch
        {
            "ERROR" => 0,
            "WARNING" => 1,
            "INFO" => 2,
            _ => 3
        };

    private static void AppendCard(
        StringBuilder html,
        string title,
        int value)
    {
        html.AppendLine(
            $"<div class=\"card\"><div class=\"muted\">{H(title)}</div>" +
            $"<div class=\"number\">{value:N0}</div></div>");
    }

    private static string H(string? value) =>
        WebUtility.HtmlEncode(value ?? string.Empty);
}
