using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.ViewModels;
using DarkestDungeonModTool.Core.Models;
using Microsoft.Win32;

namespace DarkestDungeonModTool.App.Views;

public partial class PathSettingsWindow : Window
{
    private readonly MainViewModel _viewModel;

    public PathSettingsWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        SavePathBox.Text = viewModel.Paths.SaveFileDirPath;
        LocalPathBox.Text = viewModel.Paths.LocalModPath;
        SteamPathBox.Text = viewModel.Paths.SteamModPath;
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        UpdateStates();
    }

    private void PathBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateStates();

    private void UpdateStates()
    {
        Mark(SaveStateText, SavePathBox.Text, requireDirectory: true);
        Mark(LocalStateText, LocalPathBox.Text, requireDirectory: true);
        Mark(SteamStateText, SteamPathBox.Text, requireDirectory: true);
    }

    private static void Mark(TextBlock target, string path, bool requireDirectory)
    {
        var ok = requireDirectory ? Directory.Exists(path) : File.Exists(path);
        target.Text = ok ? "✓" : "✗";
        target.Foreground = (Brush)(Application.Current.TryFindResource(ok ? "Success" : "Danger") ?? Brushes.Gray);
        target.ToolTip = ok ? "路径有效" : "路径不存在";
    }

    private static string? PickFolder(string title, string? initial)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            ValidateNames = false,
        };
        if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial))
            dialog.InitialDirectory = initial;
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private void BrowseSavePath(object sender, RoutedEventArgs e)
    {
        var path = PickFolder("选择存档文件夹（remote）", SavePathBox.Text);
        if (path is not null) SavePathBox.Text = path;
    }

    private void BrowseLocalPath(object sender, RoutedEventArgs e)
    {
        var path = PickFolder("选择本地 Mod 文件夹（DarkestDungeon/mods）", LocalPathBox.Text);
        if (path is not null) LocalPathBox.Text = path;
    }

    private void BrowseSteamPath(object sender, RoutedEventArgs e)
    {
        var path = PickFolder("选择创意工坊 Mod 文件夹（workshop/content/262060）", SteamPathBox.Text);
        if (path is not null) SteamPathBox.Text = path;
    }

    private void AutoDetect_Click(object sender, RoutedEventArgs e)
    {
        var detected = _viewModel.DetectPaths();
        var filled = 0;
        if (detected.SaveFileDirPath is not null && !Directory.Exists(SavePathBox.Text))
        {
            SavePathBox.Text = detected.SaveFileDirPath;
            filled++;
        }
        if (detected.LocalModPath is not null && !Directory.Exists(LocalPathBox.Text))
        {
            LocalPathBox.Text = detected.LocalModPath;
            filled++;
        }
        if (detected.SteamModPath is not null && !Directory.Exists(SteamPathBox.Text))
        {
            SteamPathBox.Text = detected.SteamModPath;
            filled++;
        }
        NotesText.Text = (filled > 0 ? $"已自动填入 {filled} 条路径。\n" : "未发现新的可自动填入的路径。\n")
                         + string.Join("\n", detected.Notes);
        UpdateStates();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var save = SavePathBox.Text.Trim();
        var local = LocalPathBox.Text.Trim();
        var steam = SteamPathBox.Text.Trim();

        if (!Directory.Exists(save))
        {
            DialogService.Warning("路径无效", "存档文件夹不存在，请检查路径。\n如果是 Steam 版，请选择 remote 文件夹。");
            SavePathBox.Focus();
            return;
        }
        var localOk = Directory.Exists(local);
        var steamOk = Directory.Exists(steam);
        if (!localOk && !steamOk)
        {
            DialogService.Warning("路径无效", "本地 Mod 文件夹与创意工坊文件夹至少需要有一个有效。");
            return;
        }
        if (!localOk && local.Length > 0)
            DialogService.Warning("路径提醒", "本地 Mod 文件夹不存在：\n" + local + "\n\n将只使用创意工坊 Mod。");
        if (!steamOk && steam.Length > 0)
            DialogService.Warning("路径提醒", "创意工坊文件夹不存在：\n" + steam + "\n\n将只使用本地 Mod。");

        _viewModel.ApplyPaths(new PresetPaths
        {
            SaveFileDirPath = save,
            LocalModPath = localOk ? local : string.Empty,
            SteamModPath = steamOk ? steam : string.Empty,
        });
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
