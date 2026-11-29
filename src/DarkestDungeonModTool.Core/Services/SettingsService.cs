using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>配置读写：路径配置沿用旧版 Preset.json，新版 UI 设置写入 CustomData/settings.json。</summary>
public static class SettingsService
{
    private static readonly JsonSerializerOptions PathsWriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions PathsReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions SettingsOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public sealed class LoadResult
    {
        public PresetPaths Paths { get; set; } = new();
        public AppSettings Settings { get; set; } = new();
        public List<string> Warnings { get; } = new();
    }

    public static LoadResult Load()
    {
        AppPaths.EnsureCreated();
        var result = new LoadResult();

        if (File.Exists(AppPaths.PresetPath))
        {
            try
            {
                var text = File.ReadAllText(AppPaths.PresetPath);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var paths = JsonSerializer.Deserialize<PresetPaths>(text, PathsReadOptions);
                    if (paths is not null) result.Paths = paths;
                    // 兼容开发期间误写出的 PascalCase 字段名
                    if (!result.Paths.LooksConfigured && text.Contains("LocalModPath", StringComparison.OrdinalIgnoreCase))
                        result.Paths = ReadLegacyCasePaths(text) ?? result.Paths;
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"路径配置读取失败，已使用空配置：{ex.Message}");
                LogService.Warn(result.Warnings[^1]);
            }
        }
        else
        {
            SavePaths(result.Paths);
        }

        if (File.Exists(AppPaths.SettingsPath))
        {
            try
            {
                var text = File.ReadAllText(AppPaths.SettingsPath);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var settings = JsonSerializer.Deserialize<AppSettings>(text, SettingsOptions);
                    if (settings is not null) result.Settings = settings;
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"界面配置读取失败，已使用默认配置：{ex.Message}");
                LogService.Warn(result.Warnings[^1]);
            }
        }

        if (result.Settings.Window is null) result.Settings.Window = new WindowPlacement();
        if (result.Settings.BackupRetentionDays < 1) result.Settings.BackupRetentionDays = 15;
        if (result.Settings.Theme is not ("dark" or "light")) result.Settings.Theme = "dark";
        return result;
    }

    public static void SavePaths(PresetPaths paths)
    {
        AppPaths.EnsureCreated();
        var json = JsonSerializer.Serialize(paths, PathsWriteOptions);
        var temp = AppPaths.PresetPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.PresetPath, overwrite: true);
    }

    private static PresetPaths? ReadLegacyCasePaths(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            string Read(params string[] names)
            {
                foreach (var name in names)
                {
                    if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                        return value.GetString() ?? string.Empty;
                }
                return string.Empty;
            }
            return new PresetPaths
            {
                LocalModPath = Read("LocalModPath", "localModPath", "local_mod_path"),
                SteamModPath = Read("SteamModPath", "steamModPath", "steam_mod_path"),
                SaveFileDirPath = Read("SaveFileDirPath", "saveFileDirPath", "save_file_dir_path"),
            };
        }
        catch
        {
            return null;
        }
    }

    public static void SaveSettings(AppSettings settings)
    {
        AppPaths.EnsureCreated();
        var json = JsonSerializer.Serialize(settings, SettingsOptions);
        var temp = AppPaths.SettingsPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.SettingsPath, overwrite: true);
    }
}
