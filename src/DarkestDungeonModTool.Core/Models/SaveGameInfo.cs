namespace DarkestDungeonModTool.Core.Models;

/// <summary>存档 applied_ugcs_1_0 中的一条 Mod 记录。</summary>
public sealed class SaveModEntry
{
    public required string Name { get; set; }
    public required string Source { get; set; }

    public bool IsLocal => Source == DdConstants.LocalModSource;
    public bool IsSteam => Source == DdConstants.SteamModSource;
}

public sealed class DlcInfo
{
    public required string Name { get; init; }
    public required string Source { get; init; }
    public string DisplayName => DdText.DlcLabel(Name);
}

/// <summary>一个存档（persist.game.json）解析后的信息。</summary>
public sealed class SaveGameInfo
{
    public required string FilePath { get; init; }
    public required string FolderPath { get; init; }
    public required string FolderName { get; init; }
    public required string EstateName { get; init; }
    public required string GameMode { get; init; }
    public string? GameTime { get; init; }
    public bool InRaid { get; init; }
    public string? RaidDungeon { get; init; }
    public List<SaveModEntry> Mods { get; init; } = new();
    public List<DlcInfo> Dlcs { get; init; } = new();
    public int PersistentModCount { get; init; }
    public DateTime LastWriteTime { get; init; }

    public string DifficultyLabel => DdText.DifficultyLabel(GameMode);
    public int ModCount => Mods.Count;
    public int EnabledDlcCount => Dlcs.Count;
    public string DisplayName => EstateName;

    public string Summary => $"{EstateName} · {DifficultyLabel} · {ModCount} 个 Mod";

    public string ItemSubline => $"存档 Mod {ModCount} 个　·　{LastWriteTime:yyyy-MM-dd HH:mm}";

    public DlcInfo? GetDlc(string name) =>
        Dlcs.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
}
