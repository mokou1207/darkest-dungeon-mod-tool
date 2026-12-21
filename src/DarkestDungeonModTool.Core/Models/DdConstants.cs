namespace DarkestDungeonModTool.Core.Models;

public static class DdConstants
{
    public const string SteamModSource = "Steam";
    public const string LocalModSource = "mod_local_source";
    public const string SteamAppId = "262060";

    public const string LocalModsDirName = "mods";
    public const string GameExeName = "Darkest.exe";
    public static readonly string[] GameExeRelativePaths =
    {
        Path.Combine("_windows", "Darkest.exe"),
        Path.Combine("_windowsnosteam", "Darkest.exe"),
        "Darkest.exe",
        "DarkestDungeon.exe",
    };
    public static readonly string[] GameProcessNames = { "Darkest", "DarkestDungeon" };
    public const string SaveFileName = "persist.game.json";
    public const string SaveRootFolderName = "remote";
    public const string WorkshopFolderName = "workshop";
}

public static class DdText
{
    private static readonly Dictionary<string, string> DlcLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["musketeer"] = "火枪",
        ["flagellant"] = "苦修",
        ["shieldbreaker"] = "破盾",
        ["districts"] = "蓝图",
        ["crimson_court"] = "庭院",
        ["color_of_madness"] = "农庄",
        ["arena_mp"] = "竞技场",
        ["duelist"] = "决斗者",
        ["fires_edge"] = "焰刃",
        ["runaway"] = "流亡者",
    };

    public static string DlcLabel(string name) =>
        DlcLabels.TryGetValue(name, out var label) ? label : name;

    public static string DifficultyLabel(string? gameMode) => gameMode switch
    {
        "base" => "极暗",
        "radiant" => "明耀",
        "bloodmoon" => "血月",
        "new_game_plus" => "狱火",
        _ => gameMode ?? "未知",
    };

    public static string SourceLabel(string source) => source switch
    {
        DdConstants.SteamModSource => "创意工坊",
        DdConstants.LocalModSource => "本地",
        _ => source,
    };
}
