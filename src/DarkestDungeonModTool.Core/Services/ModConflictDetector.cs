using System.Collections.Concurrent;
using System.Text;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>
/// Mod 文件冲突检测引擎：
/// 按加载顺序扫描已启用 Mod 目录中的实际游戏资源文件，识别多个 Mod 覆写同一相对路径的情况。
/// 在《暗黑地牢》中，加载顺序靠前（序号更小）的 Mod 优先级更高，会覆盖靠后的同名文件。
/// </summary>
public static class ModConflictDetector
{
    private static readonly HashSet<string> IgnoredRootFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "project.xml",
        "workshop.vdf",
        "modfiles.txt",
        "preview_icon.png",
        "preview_icon.jpg",
        "preview.png",
        "preview.jpg",
        "readme.txt",
        "readme.md",
        "changelog.txt",
        "license.txt",
        ".ds_store",
        "thumbs.db",
        "desktop.ini",
    };

    private static readonly HashSet<string> IgnoredExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bak",
        ".tmp",
        ".orig",
        ".log",
    };

    public sealed record OrderedMod(int LoadOrder, string Identifier, string Title, ModSource Source, string FolderPath);

    public sealed class FileConflictItem
    {
        public required string RelativePath { get; init; }
        public required List<OrderedMod> Mods { get; init; }
        public OrderedMod Winner => Mods[0];
        public int ModCount => Mods.Count;
        public string WinnerSummary => $"#{Winner.LoadOrder:00} {Winner.Title}";
        public string OverriddenSummary => string.Join("、", Mods.Skip(1).Select(m => $"#{m.LoadOrder:00} {m.Title}"));
        public string CategoryHint => ClassifyPath(RelativePath);
    }

    public sealed class ModConflictPair
    {
        public required OrderedMod Winner { get; init; }
        public required OrderedMod Loser { get; init; }
        public required List<string> Files { get; init; }
        public int FileCount => Files.Count;
        public string Summary => $"#{Winner.LoadOrder:00} {Winner.Title}  覆盖  #{Loser.LoadOrder:00} {Loser.Title}";
        public string SampleFiles => string.Join("，", Files.Take(3)) + (Files.Count > 3 ? $" 等 {Files.Count} 个文件" : string.Empty);
    }

    public sealed class ConflictReport
    {
        public int ScannedModCount { get; init; }
        public int MissingModCount { get; init; }
        public int TotalFilesIndexed { get; init; }
        public TimeSpan Elapsed { get; init; }
        public required List<FileConflictItem> FileConflicts { get; init; }
        public required List<ModConflictPair> ModPairs { get; init; }

        public int ConflictingFileCount => FileConflicts.Count;
        public int ConflictingModCount => FileConflicts.SelectMany(f => f.Mods).Select(m => m.LoadOrder).Distinct().Count();

        public string BuildTextReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"暗黑地牢 Mod 文件冲突检测报告（生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}）");
            sb.AppendLine($"已扫描 Mod：{ScannedModCount} 个 | 缺失跳过：{MissingModCount} 个 | 索引文件：{TotalFilesIndexed} 个 | 耗时：{Elapsed.TotalMilliseconds:0} ms");
            sb.AppendLine($"发现冲突文件：{ConflictingFileCount} 个 | 涉及 Mod：{ConflictingModCount} 个 | Mod 覆盖对：{ModPairs.Count} 组");
            sb.AppendLine("注：在《暗黑地牢》中，加载序号更小的 Mod 优先加载并覆盖序号更大的 Mod。");
            sb.AppendLine();
            sb.AppendLine("===== 按 Mod 覆盖关系汇总 =====");
            foreach (var pair in ModPairs)
            {
                sb.AppendLine($"[覆盖 {pair.FileCount} 个文件] {pair.Summary}");
                foreach (var file in pair.Files.Take(10))
                    sb.AppendLine($"    - {file}");
                if (pair.Files.Count > 10)
                    sb.AppendLine($"    ... 以及其余 {pair.Files.Count - 10} 个文件");
            }
            sb.AppendLine();
            sb.AppendLine("===== 按冲突文件明细 =====");
            foreach (var item in FileConflicts)
            {
                sb.AppendLine($"{item.RelativePath} [{item.CategoryHint}]");
                sb.AppendLine($"    生效（优先）：{item.WinnerSummary}");
                sb.AppendLine($"    被覆盖：{item.OverriddenSummary}");
            }
            return sb.ToString();
        }
    }

    /// <summary>按给定的加载顺序列表并发扫描并生成冲突报告。</summary>
    public static ConflictReport Analyze(IReadOnlyList<OrderedMod> orderedMods, int missingModCount = 0, CancellationToken token = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var perModFiles = new List<string>[orderedMods.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
            CancellationToken = token,
        };

        Parallel.For(0, orderedMods.Count, options, i =>
        {
            perModFiles[i] = EnumerateModContentFiles(orderedMods[i].FolderPath, token);
        });

        var fileMap = new Dictionary<string, List<OrderedMod>>(StringComparer.OrdinalIgnoreCase);
        var totalIndexed = 0;

        for (var i = 0; i < orderedMods.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var mod = orderedMods[i];
            var files = perModFiles[i];
            totalIndexed += files.Count;
            foreach (var rel in files)
            {
                if (!fileMap.TryGetValue(rel, out var list))
                {
                    list = new List<OrderedMod>(2);
                    fileMap[rel] = list;
                }
                list.Add(mod);
            }
        }

        var conflicts = new List<FileConflictItem>();
        var pairMap = new Dictionary<(int WinnerOrder, int LoserOrder), (OrderedMod Winner, OrderedMod Loser, List<string> Files)>();

        foreach (var (rel, mods) in fileMap)
        {
            if (mods.Count < 2) continue;
            conflicts.Add(new FileConflictItem
            {
                RelativePath = rel,
                Mods = mods,
            });
            var winner = mods[0];
            for (var j = 1; j < mods.Count; j++)
            {
                var loser = mods[j];
                var key = (winner.LoadOrder, loser.LoadOrder);
                if (!pairMap.TryGetValue(key, out var pair))
                {
                    pair = (winner, loser, new List<string>());
                    pairMap[key] = pair;
                }
                pair.Files.Add(rel);
            }
        }

        conflicts.Sort((a, b) =>
        {
            var cmp = b.ModCount.CompareTo(a.ModCount);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath);
        });

        var pairs = pairMap.Values
            .Select(p =>
            {
                p.Files.Sort(StringComparer.OrdinalIgnoreCase);
                return new ModConflictPair { Winner = p.Winner, Loser = p.Loser, Files = p.Files };
            })
            .OrderByDescending(p => p.FileCount)
            .ThenBy(p => p.Winner.LoadOrder)
            .ToList();

        sw.Stop();
        return new ConflictReport
        {
            ScannedModCount = orderedMods.Count,
            MissingModCount = missingModCount,
            TotalFilesIndexed = totalIndexed,
            Elapsed = sw.Elapsed,
            FileConflicts = conflicts,
            ModPairs = pairs,
        };
    }

    private static List<string> EnumerateModContentFiles(string folderPath, CancellationToken token)
    {
        var files = new List<string>();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return files;

        try
        {
            foreach (var fullPath in Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories))
            {
                token.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(folderPath, fullPath).Replace('\\', '/');
                var fileName = Path.GetFileName(fullPath);

                // 忽略根目录元数据文件与常见临时文件
                if (!relative.Contains('/') && IgnoredRootFiles.Contains(fileName)) continue;
                var ext = Path.GetExtension(fileName);
                if (!string.IsNullOrEmpty(ext) && IgnoredExtensions.Contains(ext)) continue;

                // 忽略隐藏目录（如 .git）
                if (relative.StartsWith(".", StringComparison.Ordinal) || relative.Contains("/.", StringComparison.Ordinal)) continue;

                files.Add(relative);
            }
        }
        catch
        {
            // 无法访问的子目录忽略
        }
        return files;
    }

    private static string ClassifyPath(string relativePath)
    {
        var slash = relativePath.IndexOf('/');
        var top = slash > 0 ? relativePath[..slash].ToLowerInvariant() : string.Empty;
        return top switch
        {
            "localization" => "汉化/文本",
            "heroes" => "英雄/皮肤",
            "monsters" => "怪物/Boss",
            "trinkets" => "饰品",
            "shared" => "核心数值/规则",
            "campaign" => "城镇/战役",
            "dungeons" => "地牢/区域",
            "raid" => "战斗/探索",
            "audio" => "音效",
            "fx" or "panels" or "fe_flow" or "overlays" or "fonts" => "UI/特效/字体",
            "curios" => "遗物/互动",
            "scripts" => "脚本",
            _ => "资源文件",
        };
    }
}
