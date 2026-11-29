using System.Text.RegularExpressions;
using System.Xml.Linq;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>扫描本地 Mod 与创意工坊 Mod。</summary>
public static class ModScanner
{
    private static readonly Regex TitleRegex = new("<Title>(.*?)</Title>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VdfTitleRegex = new("\"title\"\\s*\"([^\"]+)\"", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex VdfPreviewRegex = new("\"preview\"\\s*\"([^\"]+)\"", RegexOptions.Singleline | RegexOptions.Compiled);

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

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in EnumerateModDirectories(dirPath, result))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var meta = ReadModMetadata(dir, isSteam: false);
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
                });
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"读取本地 Mod 失败：{Path.GetFileName(dir)}（{ex.Message}）");
            }
        }
    }

    private static void ScanSteam(string? dirPath, ModScanResult result, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in EnumerateModDirectories(dirPath, result))
        {
            token.ThrowIfCancellationRequested();
            var id = Path.GetFileName(dir);
            if (!seen.Add(id))
            {
                result.DuplicateSteamCount++;
                continue;
            }
            try
            {
                var meta = ReadModMetadata(dir, isSteam: true);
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
                });
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"读取创意工坊 Mod 失败：{id}（{ex.Message}）");
            }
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

        var list = new List<string>();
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
        // 数字命名的创意工坊目录优先按数字排序，本地 Mod 按名称排序；最终列表还会整体排序。
        return list.OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
    }

    private static (string Title, string? PreviewImagePath)? ReadModMetadata(string dir, bool isSteam)
    {
        var projectFile = FindFileIgnoreCase(dir, "project.xml");
        string? title = null;
        string? previewName = null;

        if (projectFile is not null)
        {
            var text = ReadAllTextShared(projectFile);
            try
            {
                var doc = XDocument.Parse(text);
                var titleElement = doc.Root?.Elements().FirstOrDefault(e =>
                    e.Name.LocalName.Equals("Title", StringComparison.OrdinalIgnoreCase));
                if (titleElement is not null)
                    title = titleElement.Value;
                var previewElement = doc.Root?.Elements().FirstOrDefault(e =>
                    e.Name.LocalName.Equals("PreviewIconFile", StringComparison.OrdinalIgnoreCase));
                if (previewElement is not null && !string.IsNullOrWhiteSpace(previewElement.Value))
                    previewName = previewElement.Value.Trim();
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

        return (title ?? string.Empty, previewPath);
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
