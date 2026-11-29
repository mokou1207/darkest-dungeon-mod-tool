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
    }

    private void ApplySettings_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(RetentionBox.Text.Trim(), out var days) && days >= 1 && days <= 3650)
        {
            _viewModel.Settings.BackupRetentionDays = days;
            _viewModel.Settings.AutoBackup = AutoBackupCheck.IsChecked == true;
            StatusText.Text = $"已设置：自动备份{( _viewModel.Settings.AutoBackup ? "开启" : "关闭")}，保留 {days} 天";
        }
        else
        {
            DialogService.Warning("保留天数", "请输入 1 ~ 3650 之间的整数天数。");
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
