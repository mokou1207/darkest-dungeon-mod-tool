using System.Text.Json.Serialization;

namespace DarkestDungeonModTool.Core.Models;

/// <summary>与旧版完全兼容的三条路径配置（CustomData/Preset.json）。</summary>
public sealed class PresetPaths
{
    [JsonPropertyName("local_mod_path")]
    public string LocalModPath { get; set; } = string.Empty;

    [JsonPropertyName("steam_mod_path")]
    public string SteamModPath { get; set; } = string.Empty;

    [JsonPropertyName("save_file_dir_path")]
    public string SaveFileDirPath { get; set; } = string.Empty;

    [JsonIgnore]
    public bool LooksConfigured =>
        !string.IsNullOrWhiteSpace(LocalModPath) ||
        !string.IsNullOrWhiteSpace(SteamModPath) ||
        !string.IsNullOrWhiteSpace(SaveFileDirPath);
}

/// <summary>预设中的一条 Mod 记录（与旧版 PresetModList.json 格式兼容）。</summary>
public sealed class PresetModEntry
{
    public string? ModName { get; set; }
    public ModSource Source { get; set; }

    public bool IsSteam => Source == ModSource.Steam;
}

/// <summary>预设文件的读取结果。</summary>
public sealed class PresetLoadResult
{
    public Dictionary<string, List<PresetModEntry>> Presets { get; } = new();
    public string? Warning { get; set; }
}
