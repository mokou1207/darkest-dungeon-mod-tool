namespace DarkestDungeonModTool.Core.Models;

public enum ModSource
{
    /// <summary>创意工坊 Mod（存档内 source = "Steam"，name = 创意工坊 ID）。</summary>
    Steam = 0,

    /// <summary>本地 Mod（存档内 source = "mod_local_source"，name = project.xml 的 Title）。</summary>
    Local = 1,
}

/// <summary>扫描到的一个 Mod。</summary>
public sealed class ModInfo
{
    /// <summary>存档中记录的名字：创意工坊 Mod 为数字 ID，本地 Mod 为 project.xml 的标题。</summary>
    public required string Identifier { get; init; }

    /// <summary>用于显示的标题。</summary>
    public required string Title { get; init; }

    public required string FolderPath { get; init; }

    public required ModSource Source { get; init; }

    public string? PreviewImagePath { get; init; }

    public string FolderName => Path.GetFileName(FolderPath);

    public bool IsSteam => Source == ModSource.Steam;

    public string SourceLabel => IsSteam ? "创意工坊" : "本地";

    public string? WorkshopId => IsSteam ? Identifier : null;

    public string Subline => IsSteam ? $"创意工坊 ID：{Identifier}" : $"文件夹：{FolderName}";

    public override string ToString() => Title;
}

/// <summary>扫描结果。</summary>
public sealed class ModScanResult
{
    public List<ModInfo> LocalMods { get; } = new();
    public List<ModInfo> SteamMods { get; } = new();
    public List<string> Warnings { get; } = new();
    public int DuplicateLocalCount { get; set; }
    public int DuplicateSteamCount { get; set; }
}
