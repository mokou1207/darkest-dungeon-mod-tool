namespace DarkestDungeonModTool.Core.Services;

/// <summary>应用的数据目录（相对 exe 所在目录，和旧版保持一致）。</summary>
public static class AppPaths
{
    public static string BaseDir { get; private set; } = AppContext.BaseDirectory;

    public static string CustomDataDir => Path.Combine(BaseDir, "CustomData");
    public static string SaveBakDir => Path.Combine(BaseDir, "SaveBak");
    public static string LogsDir => Path.Combine(BaseDir, "Logs");
    public static string PresetPath => Path.Combine(CustomDataDir, "Preset.json");
    public static string PresetModListPath => Path.Combine(CustomDataDir, "PresetModList.json");
    public static string SettingsPath => Path.Combine(CustomDataDir, "settings.json");
    public static string ModCategoryPath => Path.Combine(CustomDataDir, "mod-categories.json");
    public static string BackupIndexPath => Path.Combine(CustomDataDir, "backup-index.json");
    public static string InfoPath => Path.Combine(CustomDataDir, "info.json");
    public static string ErrorLogPath => Path.Combine(BaseDir, "error.log");

    public static void Initialize(string baseDir)
    {
        BaseDir = Path.GetFullPath(baseDir);
    }

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(CustomDataDir);
        Directory.CreateDirectory(SaveBakDir);
    }
}
