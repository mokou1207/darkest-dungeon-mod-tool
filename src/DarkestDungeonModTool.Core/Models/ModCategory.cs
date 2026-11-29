using System.Text.Json.Serialization;

namespace DarkestDungeonModTool.Core.Models;

/// <summary>存档 Mod 列表中的一个分类（加载顺序由 Order 决定）。</summary>
public sealed class ModCategoryDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int Order { get; set; }
    public bool Collapsed { get; set; }
}

/// <summary>分类配置与“Mod → 分类”映射（CustomData/mod-categories.json）。</summary>
public sealed class ModCategoryData
{
    public int Version { get; set; } = 1;
    public List<ModCategoryDefinition> Categories { get; set; } = new();

    /// <summary>key = "steam:ID" / "local:标题"，value = 分类 Id。</summary>
    public Dictionary<string, string> Assignments { get; set; } = new(StringComparer.Ordinal);
}

public static class ModCategoryDefaults
{
    public const string UncategorizedId = "uncategorized";

    public static string Key(ModSource source, string identifier) =>
        (source == ModSource.Steam ? "steam:" : "local:") + identifier;

    public static string Key(ModInfo mod) => Key(mod.Source, mod.Identifier);

    /// <summary>按《MOD 排序参考（由上至下）》建立默认分类。</summary>
    public static List<ModCategoryDefinition> CreateDefaultCategories() => new()
    {
        new() { Id = "boss_buff", Name = "Boss 强化", Order = 0, Description = "Boss 强化 1.0 或 2.0（如果有）" },
        new() { Id = "localization", Name = "汉化类", Order = 1, Description = "包括但不限于：中文字体重做、各种汉化、女性化名称等" },
        new() { Id = "fix", Name = "修复类", Order = 2, Description = "包括但不限于：日记修复、汉化修复、贴图修复（视情况而定）以及各种补丁类 MOD" },
        new() { Id = "qol", Name = "功能类", Order = 3, Description = "包括但不限于：无光全彩、战斗加速、侦查加速、行走加速、大背包、多饰品、遗物互动提醒等" },
        new() { Id = "vanilla_hero", Name = "原版人物加强/重置", Order = 4, Description = "原版人物加强以及原版人物重置" },
        new() { Id = "dy", Name = "DY", Order = 5, Description = "DY（如果有）" },
        new() { Id = "expansion", Name = "扩充类（饰品/癖好）", Order = 6, Description = "扩充类 MOD：额外的饰品、额外的癖好" },
        new() { Id = "monster_buff", Name = "原版怪物增强", Order = 7, Description = "原版怪物增强 MOD（注意：此类 MOD 也许会跟 Boss 强化 MOD 冲突）" },
        new() { Id = "extra_monsters", Name = "额外怪物", Order = 8, Description = "额外怪物 MOD（包括但不限于：蜘蛛娘、食尸魅等）" },
        new() { Id = "extra_regions", Name = "额外区域", Order = 9, Description = "额外区域 MOD（包括但不限于：朝日群岛、鼠疫、维度劫劫、雪山等）" },
        new() { Id = "new_heroes", Name = "新人物", Order = 10, Description = "新人物 MOD（包括但不限于：圣女小姐、爬爬娘、莉莉丝等）\n注：如果新人物 MOD 有对应皮肤，需要将皮肤排在该人物之上。" },
        new() { Id = "hero_skins", Name = "原版英雄皮肤", Order = 11, Description = "原版英雄皮肤 MOD" },
        new() { Id = "visuals", Name = "贴图美化", Order = 12, Description = "贴图美化 MOD（包括但不限于：城镇 NPC 替换、原版怪物魔物娘皮肤、UI 美化或替换等）\n注：大部分纯美化 MOD 只有贴图，对排序没有硬性要求，可以根据需求任意调整位置。" },
        new() { Id = UncategorizedId, Name = "未分类", Order = 99, Description = "尚未分配到分类的 Mod。可拖拽到上方任意分类，或使用“自动归类”按关键词整理。" },
    };

    public static ModCategoryData CreateDefaultData() => new()
    {
        Categories = CreateDefaultCategories(),
        Assignments = new Dictionary<string, string>(StringComparer.Ordinal),
    };
}
