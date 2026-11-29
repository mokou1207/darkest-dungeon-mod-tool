using System.Windows;
using System.Windows.Controls;
using DarkestDungeonModTool.App.ViewModels;

namespace DarkestDungeonModTool.App.Infrastructure;

/// <summary>“存档 Mod”列表同时包含分类标题与 Mod 行，用选择器套用不同 DataTemplate。</summary>
public sealed class ActiveItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? HeaderTemplate { get; set; }
    public DataTemplate? ModTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        => item is ModCategoryGroup ? HeaderTemplate : ModTemplate;
}
