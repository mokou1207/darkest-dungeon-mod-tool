using System.Collections.ObjectModel;
using DarkestDungeonModTool.App.Infrastructure;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.App.ViewModels;

/// <summary>右侧“存档 Mod”列表中的一个分类（对应一个可展开/收起的分类卡片）。</summary>
public sealed class ModCategoryGroup : ObservableObject
{
    private string _name;
    private bool _isCollapsed;
    private int _orderIndex;

    public ModCategoryGroup(ModCategoryDefinition definition)
    {
        Id = definition.Id;
        _name = string.IsNullOrWhiteSpace(definition.Name) ? definition.Id : definition.Name;
        Description = definition.Description;
        _isCollapsed = definition.Collapsed;
        Mods.CollectionChanged += (_, _) => NotifyCount();
    }

    public string Id { get; }

    public string? Description { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (!SetProperty(ref _name, value)) return;
            OnPropertyChanged(nameof(HeaderToolTip));
        }
    }

    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (!SetProperty(ref _isCollapsed, value)) return;
            OnPropertyChanged(nameof(CollapseGlyph));
        }
    }

    public bool IsUncategorized => Id == ModCategoryDefaults.UncategorizedId;

    /// <summary>容器样式用：分类标题行。</summary>
    public bool IsCategoryHeader => true;

    public ObservableCollection<ActiveModEntry> Mods { get; } = new();

    public int Count => Mods.Count;

    public string CountText => Mods.Count.ToString();

    public string CollapseGlyph => IsCollapsed ? "▸" : "▾";

    public string HeaderToolTip => string.IsNullOrWhiteSpace(Description)
        ? $"{Name}\n（{Mods.Count} 个 Mod）"
        : $"{Name}（{Mods.Count} 个 Mod）\n{Description}";

    public string OrderDisplay => IsUncategorized ? "—" : (OrderIndex + 1).ToString("00");

    /// <summary>分类标题上的排序标识，使用中文与强调色，避免与 Mod 加载序号混淆。</summary>
    public string OrderLabel => IsUncategorized ? string.Empty : $"第{OrderIndex + 1}类";

    public int OrderIndex => _orderIndex;

    public void SetOrderIndex(int index)
    {
        if (_orderIndex == index) return;
        _orderIndex = index;
        OnPropertyChanged(nameof(OrderIndex));
        OnPropertyChanged(nameof(OrderDisplay));
        OnPropertyChanged(nameof(OrderLabel));
    }

    /// <summary>分类下的 Mod 数量变化时刷新绑定。</summary>
    public void NotifyCount()
    {
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HeaderToolTip));
    }
}
