using DarkestDungeonModTool.Core.Dson;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>存档（persist.game.json）的读取、Mod 列表修改与安全写入。</summary>
public static class SaveGameService
{
    /// <summary>扫描存档根目录下所有存档（支持根目录本身就是某个 profile 目录的情况）。</summary>
    public static List<SaveGameInfo> ScanSaves(string? saveRoot)
    {
        var result = new List<SaveGameInfo>();
        if (string.IsNullOrWhiteSpace(saveRoot) || !Directory.Exists(saveRoot))
            return result;

        var candidates = new List<string>();
        var direct = Path.Combine(saveRoot, DdConstants.SaveFileName);
        if (File.Exists(direct)) candidates.Add(direct);

        foreach (var dir in SafeEnumerateDirectories(saveRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("backup", StringComparison.OrdinalIgnoreCase)) continue;
            var file = Path.Combine(dir, DdConstants.SaveFileName);
            if (File.Exists(file)) candidates.Add(file);
        }

        foreach (var file in candidates)
        {
            try
            {
                result.Add(Load(file));
            }
            catch (Exception ex)
            {
                LogService.Warn($"读取存档失败：{file}：{ex.Message}");
            }
        }

        return result
            .OrderByDescending(s => s.LastWriteTime)
            .ToList();
    }

    private static IEnumerable<string> SafeEnumerateDirectories(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path);
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>读取一个 persist.game.json。</summary>
    public static SaveGameInfo Load(string persistGamePath)
    {
        var doc = DsonDocument.Load(persistGamePath);
        var file = new FileInfo(persistGamePath);
        return FromDocument(doc, persistGamePath, file.LastWriteTime);
    }

    /// <summary>从内存字节数组解析 persist.game.json（用于备份差异对比等）。</summary>
    public static SaveGameInfo LoadFromBytes(byte[] bytes, string virtualPath = "persist.game.json", DateTime lastWriteTime = default)
    {
        var doc = DsonDocument.Parse(bytes);
        return FromDocument(doc, virtualPath, lastWriteTime);
    }

    private static SaveGameInfo FromDocument(DsonDocument doc, string persistGamePath, DateTime lastWriteTime)
    {
        var root = doc.Root;
        var folder = Path.GetDirectoryName(persistGamePath) ?? string.Empty;
        var estateName = GetString(root, "estatename");
        if (string.IsNullOrWhiteSpace(estateName))
            estateName = Path.GetFileName(folder);

        return new SaveGameInfo
        {
            FilePath = persistGamePath,
            FolderPath = folder,
            FolderName = Path.GetFileName(folder),
            EstateName = estateName ?? string.Empty,
            GameMode = GetString(root, "game_mode") ?? "base",
            GameTime = GetString(root, "date_time"),
            InRaid = GetBool(root, "inraid") ?? false,
            RaidDungeon = GetString(root, "raiddungeon"),
            Mods = ReadMods(doc),
            Dlcs = ReadDlcs(doc),
            PersistentModCount = CountPersistentMods(root),
            LastWriteTime = lastWriteTime,
        };
    }

    public static List<SaveModEntry> ReadMods(DsonDocument doc)
    {
        var mods = new List<SaveModEntry>();
        var applied = doc.Root.Child("applied_ugcs_1_0");
        if (applied is null || !applied.IsObject) return mods;
        foreach (var child in applied.Children)
        {
            if (!child.IsObject) continue;
            var name = child.Child("name")?.AsString();
            var source = child.Child("source")?.AsString();
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(source))
                mods.Add(new SaveModEntry { Name = name!, Source = source! });
        }
        return mods;
    }

    private static List<DlcInfo> ReadDlcs(DsonDocument doc)
    {
        var dlcs = new List<DlcInfo>();
        var dlc = doc.Root.Child("dlc");
        if (dlc is null || !dlc.IsObject) return dlcs;
        foreach (var child in dlc.Children)
        {
            if (!child.IsObject) continue;
            var name = child.Child("name")?.AsString();
            if (string.IsNullOrEmpty(name)) continue;
            dlcs.Add(new DlcInfo { Name = name!, Source = child.Child("source")?.AsString() ?? "dlc" });
        }
        return dlcs;
    }

    private static int CountPersistentMods(DsonNode root)
    {
        var persistent = root.Child("persistent_ugcs")?.Child("applied_ugcs_1_0");
        if (persistent is null || !persistent.IsObject) return 0;
        return persistent.Children.Count(c => c.IsObject);
    }

    public static string? GetString(DsonNode root, string name)
    {
        var node = root.Child(name);
        return node?.AsString();
    }

    public static bool? GetBool(DsonNode root, string name)
    {
        var node = root.Child(name);
        return node?.AsBool();
    }

    /// <summary>
    /// 将 Mod 列表写入存档。仅改动 applied_ugcs_1_0 节点，其余全部字段（包括未知字段和保留标志位）原样保留。
    /// 写入前会做结构自检，写入后重新读取校验。
    /// </summary>
    /// <returns>写入后的文件大小。</returns>
    public static long WriteMods(string persistGamePath, IReadOnlyList<SaveModEntry> mods)
    {
        var doc = DsonDocument.Load(persistGamePath);
        var before = FromDocument(doc, persistGamePath, File.GetLastWriteTime(persistGamePath));

        var root = doc.Root;
        var applied = root.Child("applied_ugcs_1_0");
        var defaultFlags = doc.DefaultFlags;

        if (mods.Count == 0)
        {
            if (applied is not null)
                root.Children.Remove(applied);
        }
        else
        {
            if (applied is null)
            {
                applied = DsonNode.Object("applied_ugcs_1_0") ;
                applied.Flags = defaultFlags;
                var index = root.Children.FindIndex(c => c.Name == "persistent_ugcs");
                if (index < 0)
                    root.Children.Add(applied);
                else
                    root.Children.Insert(index, applied);
            }
            applied.Children.Clear();
            for (var i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                if (string.IsNullOrEmpty(mod.Name))
                    throw new DsonFormatException($"第 {i + 1} 个 Mod 名称为空，无法写入。");
                var obj = DsonNode.Object(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                obj.Flags = defaultFlags;
                var nameNode = DsonNode.Str("name", mod.Name);
                nameNode.Flags = defaultFlags;
                var sourceNode = DsonNode.Str("source", mod.Source);
                sourceNode.Flags = defaultFlags;
                obj.Add(nameNode);
                obj.Add(sourceNode);
                applied.Children.Add(obj);
            }
        }

        // 自检：序列化再解析，结构必须完全一致
        doc.ValidateRoundTrip();
        doc.Save(persistGamePath);

        // 写入完成后重新读取，校验 Mod 列表与关键字段
        var after = Load(persistGamePath);
        if (!after.EstateName.Equals(before.EstateName, StringComparison.Ordinal) ||
            !after.GameMode.Equals(before.GameMode, StringComparison.Ordinal))
        {
            throw new DsonFormatException("写入后校验失败：存档关键字段发生变化，已中止（请从备份恢复）。");
        }
        if (!ModsEqual(after.Mods, mods))
            throw new DsonFormatException("写入后校验失败：Mod 列表与预期不一致。");

        LogService.Info($"已写入存档 Mod 列表：{Path.GetFileName(before.FolderPath)} / {before.EstateName} / {mods.Count} 个 Mod");
        return new FileInfo(persistGamePath).Length;
    }

    public static bool ModsEqual(IReadOnlyList<SaveModEntry> a, IReadOnlyList<SaveModEntry> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].Name, b[i].Name, StringComparison.Ordinal)) return false;
            if (!string.Equals(a[i].Source, b[i].Source, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    /// <summary>把扫描到的 Mod 转成存档记录（创意工坊写 ID，本地写标题）。</summary>
    public static List<SaveModEntry> ToSaveMods(IEnumerable<ModInfo> mods)
    {
        var list = new List<SaveModEntry>();
        foreach (var mod in mods)
        {
            list.Add(new SaveModEntry
            {
                Name = mod.IsSteam ? mod.Identifier : mod.Title,
                Source = mod.IsSteam ? DdConstants.SteamModSource : DdConstants.LocalModSource,
            });
        }
        return list;
    }
}
