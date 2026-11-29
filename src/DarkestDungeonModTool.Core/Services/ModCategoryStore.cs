using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>分类配置读写（CustomData/mod-categories.json）。</summary>
public static class ModCategoryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public sealed class LoadResult
    {
        public required ModCategoryData Data { get; init; }
        public bool WasCreated { get; init; }
        public string? Warning { get; init; }
    }

    public static LoadResult Load()
    {
        if (!File.Exists(AppPaths.ModCategoryPath))
        {
            return new LoadResult { Data = ModCategoryDefaults.CreateDefaultData(), WasCreated = true };
        }
        try
        {
            var text = File.ReadAllText(AppPaths.ModCategoryPath);
            if (string.IsNullOrWhiteSpace(text))
                return new LoadResult { Data = ModCategoryDefaults.CreateDefaultData(), WasCreated = true };
            var data = JsonSerializer.Deserialize<ModCategoryData>(text, Options)
                       ?? ModCategoryDefaults.CreateDefaultData();
            Normalize(data);
            return new LoadResult { Data = data };
        }
        catch (Exception ex)
        {
            LogService.Warn($"分类配置读取失败，已使用默认分类：{ex.Message}");
            return new LoadResult
            {
                Data = ModCategoryDefaults.CreateDefaultData(),
                WasCreated = true,
                Warning = $"分类配置已损坏，已恢复默认分类：{ex.Message}",
            };
        }
    }

    public static void Save(ModCategoryData data)
    {
        Normalize(data);
        var json = JsonSerializer.Serialize(data, Options);
        var temp = AppPaths.ModCategoryPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.ModCategoryPath, overwrite: true);
    }

    /// <summary>修复分类数据：保证 Id 唯一、名称非空、未分类存在且位于末尾、Order 连续。</summary>
    private static void Normalize(ModCategoryData data)
    {
        if (data.Categories is null) data.Categories = new List<ModCategoryDefinition>();
        if (data.Assignments is null) data.Assignments = new Dictionary<string, string>(StringComparer.Ordinal);

        // 去重 Id
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cleaned = new List<ModCategoryDefinition>();
        foreach (var category in data.Categories)
        {
            if (category is null) continue;
            if (string.IsNullOrWhiteSpace(category.Id)) category.Id = Guid.NewGuid().ToString("N");
            if (!seen.Add(category.Id)) continue;
            if (string.IsNullOrWhiteSpace(category.Name)) category.Name = category.Id;
            category.Name = category.Name.Trim();
            cleaned.Add(category);
        }

        // 确保“未分类”存在且最后
        var uncategorized = cleaned.FirstOrDefault(c => c.Id == ModCategoryDefaults.UncategorizedId);
        if (uncategorized is null)
        {
            uncategorized = ModCategoryDefaults.CreateDefaultCategories()
                .First(c => c.Id == ModCategoryDefaults.UncategorizedId);
            cleaned.Add(uncategorized);
        }
        cleaned.Remove(uncategorized);
        cleaned.Add(uncategorized);
        data.Categories = cleaned;

        // 重新排序
        for (var i = 0; i < data.Categories.Count; i++) data.Categories[i].Order = i;

        // 清理指向已不存在分类的映射
        var validIds = new HashSet<string>(data.Categories.Select(c => c.Id), StringComparer.Ordinal);
        foreach (var key in data.Assignments.Keys.ToList())
        {
            if (!validIds.Contains(data.Assignments[key]))
                data.Assignments.Remove(key);
        }
    }
}
