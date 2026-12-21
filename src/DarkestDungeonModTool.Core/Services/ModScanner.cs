using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>并发扫描本地 Mod 与创意工坊 Mod。</summary>
public static class ModScanner
{
    private static readonly Regex TitleRegex = new("<Title>(.*?)</Title>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VdfTitleRegex = new("\"title\"\\s*\"([^\"]+)\"", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex VdfPreviewRegex = new("\"preview\"\\s*\"([^\"]+)\"", RegexOptions.Singleline | RegexOptions.Compiled);

    private readonly record struct ModMetadata(string Title, string? PreviewImagePath, IReadOnlyList<string> Tags, string? Description);

    public static ModScanResult Scan(string? localModPath, string? steamModPath, CancellationToken token = default)
    {
        var result = new ModScanResult();
        ScanLocal(localModPath, result, token);
        ScanSteam(steamModPath, result, token);

        result.LocalMods.Sort(CompareMods);
        result.SteamMods.Sort(CompareMods);
        return result;
    }

    private static int CompareMods(ModInfo a, ModInfo b)
    {
        var titleCompare = StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title);
        if (titleCompare != 0) return titleCompare;
        return StringComparer.Ordinal.Compare(a.Identifier, b.Identifier);
    }

    private static void ScanLocal(string? dirPath, ModScanResult result, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return;

        var dirs = EnumerateModDirectories(dirPath, result).ToList();
        if (dirs.Count == 0) return;

        var scanned = new (string Dir, ModMetadata? Meta, string? Error)[dirs.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
            CancellationToken = token,
        };
        Parallel.For(0, dirs.Count, options, i =>
        {
            var dir = dirs[i];
            try
            {
                scanned[i] = (dir, ReadModMetadata(dir, isSteam: false), null);
            }
            catch (Exception ex)
            {
                scanned[i] = (dir, null, ex.Message);
            }
        });

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (dir, meta, error) in scanned)
        {
            if (error is not null)
            {
                result.Warnings.Add($"读取本地 Mod 失败：{Path.GetFileName(dir)}（{error}）");
                continue;
            }
            if (meta is null)
            {
                result.Warnings.Add($"本地 Mod 缺少 project.xml 或标题为空，已跳过：{Path.GetFileName(dir)}");
                continue;
            }
            var identifier = meta.Value.Title;
            if (!seen.Add(identifier))
            {
                result.DuplicateLocalCount++;
                result.Warnings.Add($"本地 Mod 标题重复，已跳过：{identifier}（{Path.GetFileName(dir)}）");
                continue;
            }
            result.LocalMods.Add(new ModInfo
            {
                Identifier = identifier,
                Title = identifier,
                FolderPath = dir,
                Source = ModSource.Local,
                PreviewImagePath = meta.Value.PreviewImagePath,
                Tags = meta.Value.Tags,
                Description = meta.Value.Description,
            });
        }
    }

    private static void ScanSteam(string? dirPath, ModScanResult result, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return;

        var dirs = EnumerateModDirectories(dirPath, result).ToList();
        if (dirs.Count == 0) return;

        var scanned = new (string Dir, string Id, ModMetadata? Meta, string? Error)[dirs.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
            CancellationToken = token,
        };
        Parallel.For(0, dirs.Count, options, i =>
        {
            var dir = dirs[i];
            var id = Path.GetFileName(dir);
            try
            {
                scanned[i] = (dir, id, ReadModMetadata(dir, isSteam: true), null);
            }
            catch (Exception ex)
            {
                scanned[i] = (dir, id, null, ex.Message);
            }
        });

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (dir, id, meta, error) in scanned)
        {
            if (!seen.Add(id))
            {
                result.DuplicateSteamCount++;
                continue;
            }
            if (error is not null)
            {
                result.Warnings.Add($"读取创意工坊 Mod 失败：{id}（{error}）");
                continue;
            }
            var title = meta?.Title;
            if (string.IsNullOrWhiteSpace(title))
                title = $"[Mod id]: {id}";
            result.SteamMods.Add(new ModInfo
            {
                Identifier = id,
                Title = title!,
                FolderPath = dir,
                Source = ModSource.Steam,
                PreviewImagePath = meta?.PreviewImagePath,
                Tags = meta?.Tags ?? Array.Empty<string>(),
                Description = meta?.Description,
            });
        }
    }

    private static IEnumerable<string> EnumerateModDirectories(string dirPath, ModScanResult result)
    {
        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(dirPath);
        }
        catch (Exception ex)
        {
            result.Warnings.Add($"无法列出 Mod 目录：{dirPath}（{ex.Message}）");
            return Array.Empty<string>();
        }

        var list = new List<string>(dirs.Length);
        foreach (var dir in dirs)
        {
            try
            {
                var name = Path.GetFileName(dir);
                if (name.StartsWith('.') || name.StartsWith('$')) continue;
                var attrs = File.GetAttributes(dir);
                if ((attrs & FileAttributes.System) != 0) continue;
                list.Add(dir);
            }
            catch
            {
                // 无法读取属性的目录直接跳过
            }
        }
        return list.OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
    }

    private static ModMetadata? ReadModMetadata(string dir, bool isSteam)
    {
        var projectFile = FindFileIgnoreCase(dir, "project.xml");
        string? title = null;
        string? previewName = null;
        string? description = null;
        List<string>? tags = null;

        if (projectFile is not null)
        {
            var text = ReadAllTextShared(projectFile);
            try
            {
                var doc = XDocument.Parse(text);
                var root = doc.Root;
                if (root is not null)
                {
                    foreach (var el in root.Elements())
                    {
                        var localName = el.Name.LocalName;
                        if (localName.Equals("Title", StringComparison.OrdinalIgnoreCase))
                            title = el.Value;
                        else if (localName.Equals("PreviewIconFile", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(el.Value))
                            previewName = el.Value.Trim();
                        else if (localName.Equals("ItemDescription", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(el.Value))
                            description = el.Value.Trim();
                        else if (localName.Equals("Tags", StringComparison.OrdinalIgnoreCase))
                        {
                            tags = el.Elements()
                                .Select(t => t.Value.Trim())
                                .Where(v => v.Length > 0)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToList();
                        }
                    }
                }
            }
            catch
            {
                var match = TitleRegex.Match(text);
                if (match.Success)
                    title = System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
            }
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            var vdf = FindFileIgnoreCase(dir, "workshop.vdf");
            if (vdf is not null)
            {
                var text = ReadAllTextShared(vdf);
                var match = VdfTitleRegex.Match(text);
                if (match.Success)
                    title = System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
                if (string.IsNullOrWhiteSpace(previewName))
                {
                    var previewMatch = VdfPreviewRegex.Match(text);
                    if (previewMatch.Success) previewName = previewMatch.Groups[1].Value;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            if (!isSteam) return null;
            title = null;
        }

        string? previewPath = null;
        if (!string.IsNullOrWhiteSpace(previewName))
        {
            var candidate = Path.Combine(dir, previewName);
            if (File.Exists(candidate)) previewPath = candidate;
        }
        if (previewPath is null)
        {
            var icon = FindFileIgnoreCase(dir, "preview_icon.png");
            if (icon is not null) previewPath = icon;
        }

        if (description is not null && description.Length > 260)
            description = description[..260].TrimEnd() + "…";

        return new ModMetadata(
            title ?? string.Empty,
            previewPath,
            tags is { Count: > 0 } ? tags : Array.Empty<string>(),
            description);
    }

    private static string ReadAllTextShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string? FindFileIgnoreCase(string dir, string fileName)
    {
        try
        {
            var direct = Path.Combine(dir, fileName);
            if (File.Exists(direct)) return direct;
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (Path.GetFileName(file).Equals(fileName, StringComparison.OrdinalIgnoreCase))
                    return file;
            }
        }
        catch
        {
            // 忽略
        }
        return null;
    }
}
