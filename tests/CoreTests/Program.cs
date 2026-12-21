using DarkestDungeonModTool.Core.Dson;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

var failures = 0;
var passes = 0;
var skips = 0;

void Check(bool condition, string name, string? detail = null)
{
    if (condition) { passes++; Console.WriteLine($"PASS  {name}"); }
    else { failures++; Console.WriteLine($"FAIL  {name}{(detail is null ? "" : " :: " + detail)}"); }
}

void Skip(string name, string reason)
{
    skips++;
    Console.WriteLine($"SKIP  {name}（{reason}）");
}

string? EnvPath(string name)
{
    var value = Environment.GetEnvironmentVariable(name);
    if (string.IsNullOrWhiteSpace(value)) return null;
    return value.Trim().Trim('"');
}

var realSave = EnvPath("DDMODTOOL_TEST_SAVE");
var presetSource = EnvPath("DDMODTOOL_TEST_PRESETS");
Console.WriteLine($"DDMODTOOL_TEST_SAVE={(realSave ?? "(未设置，跳过存档集成测试)")}");
Console.WriteLine($"DDMODTOOL_TEST_PRESETS={(presetSource ?? "(未设置，使用内置示例预设)")}");

// 0. 初始化测试沙箱
var sandbox = Path.Combine(Path.GetTempPath(), "ddmodtool-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(sandbox);
AppPaths.Initialize(sandbox);
AppPaths.EnsureCreated();
LogService.Initialize(sandbox);
Console.WriteLine($"sandbox={sandbox}");

try
{
    var hasRealSave = realSave is not null && File.Exists(realSave);
    if (!hasRealSave)
    {
        Skip("DSON 往返 / 存档写入 / 备份恢复",
            "设置环境变量 DDMODTOOL_TEST_SAVE=persist.game.json 的路径后运行");
    }
    else
    {
        // 1. DSON 逐字节往返
        var original = File.ReadAllBytes(realSave!);
        var doc = DsonDocument.Parse(original);
        var roundtrip = doc.ToBytes();
        Check(original.AsSpan().SequenceEqual(roundtrip), "DSON roundtrip byte-identical");
        if (!original.AsSpan().SequenceEqual(roundtrip))
        {
            for (var i = 0; i < Math.Min(original.Length, roundtrip.Length); i++)
            {
                if (original[i] == roundtrip[i]) continue;
                Console.WriteLine($"      first diff at 0x{i:X}: {original[i]:X2} != {roundtrip[i]:X2}");
                break;
            }
        }

        // 2. 读取存档信息
        var info = SaveGameService.Load(realSave!);
        Console.WriteLine($"      存档信息: estate={info.EstateName} mode={info.GameMode} mods={info.ModCount} persistent={info.PersistentModCount} dlcs={string.Join(",", info.Dlcs.Select(d => d.Name))}");
        Check(info.ModCount > 0, "读取存档 Mod 列表");
        Check(info.Dlcs.Count > 0, "读取存档 DLC 列表");
        Check(!string.IsNullOrEmpty(info.EstateName), "读取存档名");
        Check(info.Mods.All(m => !string.IsNullOrEmpty(m.Name)), "Mod 条目包含名称");

        // 3. 修改 Mod 列表（在副本上）
        var testDir = Path.Combine(sandbox, "profile_test");
        Directory.CreateDirectory(testDir);
        var testSave = Path.Combine(testDir, DdConstants.SaveFileName);
        File.Copy(realSave!, testSave, overwrite: true);

        var newMods = info.Mods.ToList();
        newMods.Add(new SaveModEntry { Name = "test local mod 测试", Source = DdConstants.LocalModSource });
        var size = SaveGameService.WriteMods(testSave, newMods);
        var reloaded = SaveGameService.Load(testSave);
        Check(SaveGameService.ModsEqual(reloaded.Mods, newMods), "写入后 Mod 列表一致");
        Check(reloaded.EstateName == info.EstateName && reloaded.GameMode == info.GameMode, "写入后关键字段不变");
        Check(reloaded.Dlcs.Select(d => d.Name).SequenceEqual(info.Dlcs.Select(d => d.Name)), "写入后 DLC 列表不变");
        Check(size > 0, "返回新文件大小");

        // 3.1 除 applied_ugcs_1_0 外结构必须完全一致
        var docBefore = DsonDocument.Parse(File.ReadAllBytes(realSave!));
        var docAfter = DsonDocument.Parse(File.ReadAllBytes(testSave));
        bool ExcludingApplied(DsonNode a, DsonNode b)
        {
            if (a.Name == "applied_ugcs_1_0") return true; // 跳过该子树
            if (a.Name != b.Name || a.Kind != b.Kind || a.IsObject != b.IsObject) return false;
            if (a.IsObject)
                return a.Children.Count == b.Children.Count &&
                       a.Children.Zip(b.Children).All(p => ExcludingApplied(p.First, p.Second));
            return a.Kind switch
            {
                DsonKind.Integer => Equals(a.Value, b.Value),
                DsonKind.Boolean => Equals(a.Value, b.Value),
                DsonKind.String => Equals(a.Value, b.Value),
                DsonKind.DoubleBoolean => ((bool[])a.Value!).SequenceEqual((bool[])b.Value!),
                _ => false,
            };
        }
        Check(ExcludingApplied(docBefore.Root, docAfter.Root), "写入仅改动 applied_ugcs_1_0，其余字段逐字段一致");

        // 3.2 写回空列表
        SaveGameService.WriteMods(testSave, Array.Empty<SaveModEntry>());
        Check(SaveGameService.Load(testSave).ModCount == 0, "写入空 Mod 列表");
        var docEmpty = DsonDocument.Parse(File.ReadAllBytes(testSave));
        Check(docEmpty.Root.Child("applied_ugcs_1_0") is null, "空列表时移除 applied_ugcs_1_0");

        // 3.3 恢复原列表
        SaveGameService.WriteMods(testSave, info.Mods);
        Check(SaveGameService.Load(testSave).ModCount == info.ModCount, "恢复原 Mod 列表");

        // 4. 备份 / 恢复
        var testInfo = SaveGameService.Load(testSave);
        var backup = BackupService.CreateBackup(testInfo);
        Check(File.Exists(Path.Combine(AppPaths.SaveBakDir, backup.FileName)), "创建备份文件");
        var backupList = BackupService.ListBackups();
        Check(backupList.Any(b => b.FileName == backup.FileName), "备份列表包含新备份");

        var changed = info.Mods.Take(Math.Min(3, info.Mods.Count)).ToList();
        SaveGameService.WriteMods(testSave, changed);
        Check(SaveGameService.Load(testSave).ModCount == changed.Count, "备份前修改 Mod 列表");
        var restore = BackupService.Restore(backup, SaveGameService.Load(testSave));
        Check(SaveGameService.Load(testSave).ModCount == info.ModCount, "恢复备份后 Mod 数量还原");
        Check(File.Exists(Path.Combine(AppPaths.SaveBakDir, restore.PreRestoreBackup.FileName)), "恢复前自动备份");
        BackupService.Delete(restore.PreRestoreBackup);
        Check(!File.Exists(Path.Combine(AppPaths.SaveBakDir, restore.PreRestoreBackup.FileName)), "删除恢复前备份");
    }

    // 5. 预设读写（内置示例，或通过 DDMODTOOL_TEST_PRESETS 指定旧版文件）
    var presets = new Dictionary<string, List<PresetModEntry>>();
    if (presetSource is not null && File.Exists(presetSource))
    {
        var loaded = PresetStore.Load(presetSource);
        presets = loaded.Presets;
        Console.WriteLine($"      读取旧版预设：{presetSource}，{presets.Count} 个");
    }
    if (presets.Count == 0)
    {
        presets["示例预设"] = new List<PresetModEntry>
        {
            new() { ModName = "1111555280", Source = ModSource.Steam },
            new() { ModName = "示例本地Mod", Source = ModSource.Local },
        };
    }
    Check(presets.Count > 0, "读取/生成预设数据");
    var presetOut = Path.Combine(sandbox, "CustomData", "PresetModList.roundtrip.json");
    PresetStore.Save(presetOut, presets);
    var presetReload = PresetStore.Load(presetOut);
    Check(presetReload.Presets.Count == presets.Count, "预设写入后数量一致");
    var presetContentOk = presets.All(p =>
        presetReload.Presets.TryGetValue(p.Key, out var list) &&
        list.Count == p.Value.Count &&
        list.Zip(p.Value).All(z => z.First.ModName == z.Second.ModName && z.First.Source == z.Second.Source));
    Check(presetContentOk, "预设写入后内容一致");

    // 6. 分类配置
    var categoryLoad = ModCategoryStore.Load();
    Check(categoryLoad.WasCreated, "首次加载生成默认分类");
    Check(categoryLoad.Data.Categories.Count == 14, "默认分类数量",
        string.Join(",", categoryLoad.Data.Categories.Select(c => c.Name)));
    Check(categoryLoad.Data.Categories[^1].Id == ModCategoryDefaults.UncategorizedId, "“未分类”固定在最后");
    Check(categoryLoad.Data.Categories.Select(c => c.Id).Distinct().Count() == categoryLoad.Data.Categories.Count, "分类 Id 唯一");

    categoryLoad.Data.Categories[0].Name = "Boss 强化（自定义）";
    categoryLoad.Data.Categories[0].Collapsed = true;
    categoryLoad.Data.Categories.Insert(categoryLoad.Data.Categories.Count - 1, new ModCategoryDefinition
    {
        Id = "custom_test",
        Name = "自定义测试分类",
    });
    categoryLoad.Data.Assignments[ModCategoryDefaults.Key(ModSource.Steam, "1111555280")] = "qol";
    categoryLoad.Data.Assignments[ModCategoryDefaults.Key(ModSource.Local, "本地测试Mod")] = "custom_test";
    ModCategoryStore.Save(categoryLoad.Data);
    var categoryReload = ModCategoryStore.Load();
    Check(!categoryReload.WasCreated, "分类配置重新加载");
    Check(categoryReload.Data.Categories[0].Name == "Boss 强化（自定义）", "分类名称持久化");
    Check(categoryReload.Data.Categories[0].Collapsed, "分类折叠状态持久化");
    Check(categoryReload.Data.Categories[^1].Id == ModCategoryDefaults.UncategorizedId, "重新加载后未分类仍在最后");
    Check(categoryReload.Data.Categories.Any(c => c.Id == "custom_test"), "自定义分类持久化");
    Check(categoryReload.Data.Assignments[ModCategoryDefaults.Key(ModSource.Steam, "1111555280")] == "qol", "Steam Mod 分类映射持久化");
    Check(categoryReload.Data.Assignments[ModCategoryDefaults.Key(ModSource.Local, "本地测试Mod")] == "custom_test", "本地 Mod 分类映射持久化");

    // 7. 路径识别 / Mod 扫描（本机未安装游戏时跳过）
    var detected = PathDetector.Detect();
    Console.WriteLine($"      detected: game={detected.GameDir} local={detected.LocalModPath} workshop={detected.SteamModPath} saves={detected.SaveFileDirPath}");
    if (detected.GameDir is null || detected.LocalModPath is null || detected.SteamModPath is null)
    {
        Skip("路径识别与 Mod 扫描", "未检测到 Darkest Dungeon / Steam 创意工坊目录");
    }
    else
    {
        Check(detected.GameDir is not null, "自动识别游戏目录");
        Check(detected.SteamModPath is not null, "自动识别创意工坊目录");
        if (detected.SaveFileDirPath is not null) Check(true, "自动识别存档目录");
        else Skip("自动识别存档目录", "未检测到 Steam userdata 存档目录");

        var scan = ModScanner.Scan(detected.LocalModPath, detected.SteamModPath);
        Console.WriteLine($"      scan: local={scan.LocalMods.Count} steam={scan.SteamMods.Count} warnings={scan.Warnings.Count} dupLocal={scan.DuplicateLocalCount}");
        if (Directory.Exists(detected.LocalModPath) && scan.LocalMods.Count > 0) Check(true, "扫描本地 Mod");
        else Skip("扫描本地 Mod", "本地 mods 目录为空");
        if (Directory.Exists(detected.SteamModPath) && scan.SteamMods.Count > 0) Check(true, "扫描创意工坊 Mod");
        else Skip("扫描创意工坊 Mod", "创意工坊目录为空");
        Check(scan.LocalMods.All(m => m.PreviewImagePath is null || File.Exists(m.PreviewImagePath)), "本地 Mod 预览图路径有效");
        Check(scan.SteamMods.All(m => m.Identifier.Length > 0), "创意工坊 Mod ID 有效");
    }

    // 8. Mod 文件冲突检测测试
    var modA = Path.Combine(sandbox, "mock_mod_a");
    var modB = Path.Combine(sandbox, "mock_mod_b");
    Directory.CreateDirectory(Path.Combine(modA, "shared", "buffs"));
    Directory.CreateDirectory(Path.Combine(modB, "shared", "buffs"));
    Directory.CreateDirectory(Path.Combine(modB, "heroes", "crusader"));
    File.WriteAllText(Path.Combine(modA, "project.xml"), "<project><Title>ModA</Title></project>");
    File.WriteAllText(Path.Combine(modB, "project.xml"), "<project><Title>ModB</Title></project>");
    File.WriteAllText(Path.Combine(modA, "shared", "buffs", "base.buffs.json"), "{}");
    File.WriteAllText(Path.Combine(modB, "shared", "buffs", "base.buffs.json"), "{}");
    File.WriteAllText(Path.Combine(modB, "heroes", "crusader", "crusader.info.darkest"), "");
    var conflictReport = ModConflictDetector.Analyze(new[]
    {
        new ModConflictDetector.OrderedMod(1, "mod_a", "Mod A", ModSource.Local, modA),
        new ModConflictDetector.OrderedMod(2, "mod_b", "Mod B", ModSource.Local, modB),
    });
    Check(conflictReport.ConflictingFileCount == 1, "冲突检测忽略 project.xml 且精准识别 1 个同名冲突文件");
    Check(conflictReport.FileConflicts[0].RelativePath == "shared/buffs/base.buffs.json", "冲突相对路径正确");
    Check(conflictReport.FileConflicts[0].Winner.Identifier == "mod_a", "冲突胜出者为加载顺序靠前的 Mod");
    Check(conflictReport.ModPairs.Count == 1 && conflictReport.ModPairs[0].Loser.Identifier == "mod_b", "Mod 覆盖对汇总正确");
}
finally
{
    try { Directory.Delete(sandbox, recursive: true); } catch { }
}

Console.WriteLine();
Console.WriteLine($"passed={passes} failed={failures} skipped={skips}");
return failures == 0 ? 0 : 1;
