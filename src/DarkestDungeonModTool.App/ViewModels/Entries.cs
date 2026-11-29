using DarkestDungeonModTool.App.Converters;
using DarkestDungeonModTool.App.Infrastructure;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.App.ViewModels;

/// <summary>存档 Mod 列表中的一项；未扫描到的 Mod 以“缺失”状态保留。</summary>
public sealed class ActiveModEntry : ObservableObject, ActiveModEntryLike
{
    public ActiveModEntry(SaveModEntry entry, ModInfo? mod)
    {
        Entry = entry;
        Mod = mod;
    }

    public SaveModEntry Entry { get; }
    public ModInfo? Mod { get; }
    public int Order { get; private set; }

    /// <summary>所属分类（由主 ViewModel 在重建显示列表时维护）。</summary>
    public ModCategoryGroup? Category { get; set; }

    public string Identifier => Entry.Name;
    public bool IsSteam => Entry.IsSteam;
    public bool IsMissing => Mod is null;

    /// <summary>容器样式用：区分分类标题与 Mod 行。</summary>
    public bool IsCategoryHeader => false;
    public string Title => Mod?.Title ?? Entry.Name;
    public string SourceLabel => Entry.IsSteam ? "创意工坊" : "本地";
    public string? PreviewImagePath => Mod?.PreviewImagePath;
    public string? FolderPath => Mod?.FolderPath;

    public string Subtitle => IsMissing
        ? (IsSteam ? "未找到该创意工坊 Mod（ID 仍然保留）" : "未找到该本地 Mod（标题仍然保留）")
        : (IsSteam ? $"创意工坊 ID：{Entry.Name}" : $"本地：{Mod!.FolderName}");

    public string ToolTipText => IsMissing
        ? $"存档中记录的 Mod 未在当前扫描结果中找到。\n名称：{Entry.Name}\n来源：{SourceLabel}\n\n它仍会原样写回存档；如需移除，可将其移出列表。"
        : $"名称：{Mod!.Title}\n来源：{SourceLabel}\n路径：{Mod.FolderPath}";

    public string OrderDisplay => (Order + 1).ToString("00");

    public void SetOrder(int order)
    {
        if (Order == order) return;
        Order = order;
        OnPropertyChanged(nameof(Order));
        OnPropertyChanged(nameof(OrderDisplay));
    }
}

/// <summary>DLC 状态芯片数据。</summary>
public sealed class DlcStateItem
{
    public required string Name { get; init; }
    public required string Label { get; init; }
    public required string StateText { get; init; }
    /// <summary>on / off / none，用于 XAML 触发器着色。</summary>
    public required string StateKey { get; init; }
    public string ToolTip => $"{Label}（{Name}）：{StateText}";

    public bool IsOn => StateKey == "on";
    public bool IsOff => StateKey == "off";
    public bool IsNone => StateKey == "none";
}

/// <summary>扫描结果聚合。</summary>
internal sealed class ScanBundle
{
    public required ModScanResult Scan { get; init; }
    public required List<SaveGameInfo> Saves { get; init; }
    public required List<BackupRecord> Backups { get; init; }
}
