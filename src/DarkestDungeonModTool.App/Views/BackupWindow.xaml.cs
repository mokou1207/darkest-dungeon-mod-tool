using System.Windows;
using System.Windows.Controls;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.ViewModels;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

namespace DarkestDungeonModTool.App.Views;

public partial class BackupWindow : Window
{
    private readonly MainViewModel _viewModel;

    public BackupWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        BackupList.ItemsSource = viewModel.Backups;
        AutoBackupCheck.IsChecked = viewModel.Settings.AutoBackup;
        RetentionBox.Text = viewModel.Settings.BackupRetentionDays.ToString();
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        Loaded += (_, _) => _viewModel.RefreshBackups();
    }

    private BackupRecord? Selected => BackupList.SelectedItem as BackupRecord;

    private void BackupList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        StatusText.Text = Selected is null ? string.Empty : $"已选择：{Selected.FileName}";
    }

    private void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        var record = _viewModel.CreateBackupNow();
        if (record is not null) StatusText.Text = $"已创建备份：{record.FileName}";
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        if (selected is null)
        {
            DialogService.Info("对比差异", "请先在列表中选择要对比的备份。");
            return;
        }
        if (_viewModel.SelectedSave is null)
        {
            DialogService.Info("对比差异", "请先在主界面选择一个存档。");
            return;
        }
        try
        {
            var diff = BackupService.CompareWithSave(selected, _viewModel.SelectedSave);
            var lines = new List<string>
            {
                $"备份文件：{diff.BackupFileName}",
                $"备份存档：{diff.BackupSave.EstateName}（{diff.BackupSave.DifficultyLabel}）· {diff.BackupSave.ModCount} 个 Mod",
                $"当前存档：{_viewModel.SelectedSave.EstateName}（{_viewModel.SelectedSave.DifficultyLabel}）· {_viewModel.SelectedSave.ModCount} 个 Mod",
                $"共同 Mod：{diff.CommonCount} 个　|　加载顺序：{(diff.OrderChanged ? "有变化" : "完全一致")}",
            };
            if (diff.OnlyInBackup.Count == 0 && diff.OnlyInCurrent.Count == 0 && !diff.OrderChanged)
            {
                lines.Add(string.Empty);
                lines.Add("该备份与当前存档的 Mod 列表及顺序完全一致。");
            }
            else
            {
                if (diff.OnlyInBackup.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add($"【恢复后将多出 / 仅在备份中】({diff.OnlyInBackup.Count} 个)：");
                    foreach (var m in diff.OnlyInBackup.Take(12))
                        lines.Add("  + " + _viewModel.FormatModDisplayName(m));
                    if (diff.OnlyInBackup.Count > 12)
                        lines.Add($"  … 以及其余 {diff.OnlyInBackup.Count - 12} 个");
                }
                if (diff.OnlyInCurrent.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add($"【恢复后将移除 / 仅在当前存档中】({diff.OnlyInCurrent.Count} 个)：");
                    foreach (var m in diff.OnlyInCurrent.Take(12))
                        lines.Add("  - " + _viewModel.FormatModDisplayName(m));
                    if (diff.OnlyInCurrent.Count > 12)
                        lines.Add($"  … 以及其余 {diff.OnlyInCurrent.Count - 12} 个");
                }
            }
            DialogService.Info("备份与当前存档 Mod 差异", string.Join("\n", lines));
        }
        catch (Exception ex)
        {
            DialogService.Error("对比失败", ex.Message);
        }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        if (selected is null)
        {
            DialogService.Info("恢复备份", "请先在列表中选择要恢复的备份。");
            return;
        }
        await _viewModel.RestoreBackupAsync(selected);
        StatusText.Text = "恢复操作完成";
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        if (selected is null)
        {
            DialogService.Info("删除备份", "请先在列表中选择要删除的备份。");
            return;
        }
        _viewModel.DeleteBackup(selected);
        StatusText.Text = "备份已删除";
    }

    private void Cleanup_Click(object sender, RoutedEventArgs e)
    {
        var count = _viewModel.CleanupBackups();
        StatusText.Text = count > 0 ? $"已清理 {count} 个旧备份" : "没有需要清理的旧备份";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => _viewModel.OpenFolder(AppPaths.SaveBakDir);

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshBackups();
        StatusText.Text = $"共 {_viewModel.Backups.Count} 个备份";
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        _viewModel.Settings.AutoBackup = AutoBackupCheck.IsChecked == true;
        try { SettingsService.SaveSettings(_viewModel.Settings); } catch { /* 忽略 */ }
    }

    private void ApplySettings_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(RetentionBox.Text.Trim(), out var days) && days >= 1 && days <= 3650)
        {
            _viewModel.Settings.BackupRetentionDays = days;
            _viewModel.Settings.AutoBackup = AutoBackupCheck.IsChecked == true;
            try { SettingsService.SaveSettings(_viewModel.Settings); } catch { /* 忽略 */ }
            StatusText.Text = $"已保存设置：自动备份{(_viewModel.Settings.AutoBackup ? "开启" : "关闭")}，保留 {days} 天";
        }
        else
        {
            DialogService.Warning("保留天数", "请输入 1 ~ 3650 之间的整数天数。");
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
