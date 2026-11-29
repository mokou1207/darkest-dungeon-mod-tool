using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.ViewModels;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;
using Microsoft.Win32;

namespace DarkestDungeonModTool.App.Views;

public partial class PresetManagerWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ObservableCollection<PresetListItem> _presetItems = new();
    private readonly ObservableCollection<PresetPreviewItem> _previewItems = new();

    public PresetManagerWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        PresetList.ItemsSource = _presetItems;
        PreviewList.ItemsSource = _previewItems;
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        RefreshPresetList();
    }

    private string? SelectedPresetName
    {
        get
        {
            if (PresetList.SelectedItem is not PresetListItem item) return null;
            return item.Name;
        }
    }

    private void RefreshPresetList(string? selectName = null)
    {
        _presetItems.Clear();
        foreach (var pair in _viewModel.Presets)
        {
            _presetItems.Add(new PresetListItem(pair.Key, pair.Value.Count));
        }
        PresetCountText.Text = $"共 {_presetItems.Count} 个";
        EmptyPresetHint.Visibility = _presetItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_presetItems.Count == 0)
        {
            RefreshPreview();
            return;
        }
        var target = selectName is null
            ? _presetItems[0]
            : _presetItems.FirstOrDefault(p => p.Name == selectName) ?? _presetItems[0];
        PresetList.SelectedItem = target;
        RefreshPreview();
    }

    private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshPreview();

    private void RefreshPreview()
    {
        _previewItems.Clear();
        var name = SelectedPresetName;
        if (name is null)
        {
            PresetSummaryText.Text = string.Empty;
            EmptyPreviewHint.Visibility = Visibility.Visible;
            return;
        }
        var resolved = _viewModel.ResolvePreset(name);
        foreach (var (entry, mod) in resolved)
        {
            _previewItems.Add(new PresetPreviewItem
            {
                Title = mod?.Title ?? entry.ModName ?? "（未知）",
                SourceLabel = entry.Source == ModSource.Steam ? "创意工坊" : "本地",
                IsMissing = mod is null,
            });
        }
        var missing = _previewItems.Count(p => p.IsMissing);
        PresetSummaryText.Text = $"共 {_previewItems.Count} 个 Mod" + (missing > 0 ? $" · 缺失 {missing} 个" : string.Empty);
        EmptyPreviewHint.Visibility = _previewItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PresetList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedPresetName is not null) ApplySelected();
    }

    private void NewPreset_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveModCount == 0)
        {
            DialogService.Warning("新建预设", "当前存档 Mod 列表为空。\n请先在主界面把要保存的 Mod 添加到“存档 Mod”列表，再新建预设。");
            return;
        }
        var name = DialogService.Prompt("新建预设", "输入预设名称（将保存当前主界面的存档 Mod 列表）：", $"预设 {DateTime.Now:MM-dd HH:mm}");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (_viewModel.Presets.ContainsKey(name) &&
            !DialogService.Confirm("覆盖预设", $"预设「{name}」已存在，是否覆盖？", "覆盖", "取消"))
            return;
        if (!_viewModel.CreatePresetFromCurrent(name, out var count)) return;
        RefreshPresetList(name);
        DialogService.Info("新建预设", $"已创建预设「{name}」（{count} 个 Mod）。");
    }

    private void RenamePreset_Click(object sender, RoutedEventArgs e)
    {
        var name = SelectedPresetName;
        if (name is null)
        {
            DialogService.Info("重命名预设", "请先选择一个预设。");
            return;
        }
        var newName = DialogService.Prompt("重命名预设", "输入新的预设名称：", name);
        if (string.IsNullOrWhiteSpace(newName)) return;
        if (_viewModel.RenamePreset(name, newName.Trim())) RefreshPresetList(newName.Trim());
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        var name = SelectedPresetName;
        if (name is null)
        {
            DialogService.Info("删除预设", "请先选择一个预设。");
            return;
        }
        if (!DialogService.Confirm("删除预设", $"确定删除预设「{name}」吗？此操作不可撤销。", "删除", "取消", DialogIcon.Warning))
            return;
        _viewModel.DeletePreset(name);
        RefreshPresetList();
    }

    private void ImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入预设文件",
            Filter = "预设文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var count = _viewModel.ImportPresets(dialog.FileName);
            RefreshPresetList();
            DialogService.Info("导入预设", $"已导入 {count} 个预设。");
        }
        catch (Exception ex)
        {
            DialogService.Error("导入失败", "预设文件无法读取：" + ex.Message);
        }
    }

    private void ExportPreset_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Presets.Count == 0)
        {
            DialogService.Info("导出预设", "当前没有可导出的预设。");
            return;
        }
        var dialog = new SaveFileDialog
        {
            Title = "导出预设文件",
            Filter = "预设文件 (*.json)|*.json",
            FileName = "DarkestDungeonModTool_预设.json",
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _viewModel.ExportPresets(dialog.FileName);
            DialogService.Info("导出预设", "预设已导出到：\n" + dialog.FileName);
        }
        catch (Exception ex)
        {
            DialogService.Error("导出失败", ex.Message);
        }
    }

    private void ApplyPreset_Click(object sender, RoutedEventArgs e) => ApplySelected();

    private void ApplySelected()
    {
        var name = SelectedPresetName;
        if (name is null)
        {
            DialogService.Info("应用预设", "请先选择一个预设。");
            return;
        }
        _viewModel.ApplyPresetEntries(name);
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

public sealed class PresetListItem
{
    public PresetListItem(string name, int count)
    {
        Name = name;
        Count = count;
    }

    public string Name { get; }
    public int Count { get; }
    public string CountText => $"{Count} 个";
}

public sealed class PresetPreviewItem
{
    public required string Title { get; init; }
    public required string SourceLabel { get; init; }
    public bool IsMissing { get; init; }
}
