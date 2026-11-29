using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>预设文件（PresetModList.json）读写，格式与旧版完全兼容。</summary>
public static class PresetStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new PresetModEntryConverter() },
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new PresetModEntryConverter() },
    };

    public static PresetLoadResult Load(string path)
    {
        var result = new PresetLoadResult();
        if (!File.Exists(path)) return result;
        try
        {
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return result;
            var dict = JsonSerializer.Deserialize<Dictionary<string, List<PresetModEntry>>>(text, ReadOptions);
            if (dict is null) return result;
            foreach (var pair in dict)
            {
                if (string.IsNullOrEmpty(pair.Key)) continue;
                result.Presets[pair.Key] = pair.Value ?? new List<PresetModEntry>();
            }
        }
        catch (Exception ex)
        {
            result.Warning = $"预设列表文件损坏，已按空列表处理：{ex.Message}";
            LogService.Warn(result.Warning);
        }
        return result;
    }

    public static void Save(string path, IDictionary<string, List<PresetModEntry>> presets)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(presets, WriteOptions);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    public static void Export(string path, IDictionary<string, List<PresetModEntry>> presets)
        => Save(path, presets);

    public static Dictionary<string, List<PresetModEntry>> Import(string path)
    {
        var text = File.ReadAllText(path);
        var dict = JsonSerializer.Deserialize<Dictionary<string, List<PresetModEntry>>>(text, ReadOptions);
        return dict ?? new Dictionary<string, List<PresetModEntry>>();
    }
}

/// <summary>兼容旧版 {"mod_name":"...","source":0} 格式，同时兼容 mod_id 字段。</summary>
public sealed class PresetModEntryConverter : JsonConverter<PresetModEntry>
{
    public override PresetModEntry? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("预设 Mod 条目必须是对象。");

        string? modName = null;
        ModSource? source = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) break;
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "mod_name":
                case "modName":
                    modName = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                    break;
                case "mod_id":
                case "modId":
                    modName = reader.TokenType == JsonTokenType.String ? reader.GetString() : modName;
                    break;
                case "source":
                    if (reader.TokenType == JsonTokenType.Number)
                        source = (ModSource)reader.GetInt32();
                    else if (reader.TokenType == JsonTokenType.String)
                    {
                        var value = reader.GetString();
                        if (int.TryParse(value, out var number)) source = (ModSource)number;
                        else if (string.Equals(value, "Steam", StringComparison.OrdinalIgnoreCase)) source = ModSource.Steam;
                        else if (string.Equals(value, "Local", StringComparison.OrdinalIgnoreCase)) source = ModSource.Local;
                    }
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        if (source is null)
            throw new JsonException("预设 Mod 条目缺少 source 字段。");
        return new PresetModEntry { ModName = modName, Source = source.Value };
    }

    public override void Write(Utf8JsonWriter writer, PresetModEntry value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.ModName is not null)
            writer.WriteString("mod_name", value.ModName);
        writer.WriteNumber("source", (int)value.Source);
        writer.WriteEndObject();
    }
}
