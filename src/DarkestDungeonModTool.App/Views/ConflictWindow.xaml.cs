using System.IO;
using System.Windows;
using System.Windows.Controls;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.Core.Services;
using Microsoft.Win32;

namespace DarkestDungeonModTool.App.Views;

public partial class ConflictWindow : Window
{
    private readonly ModConflictDetector.ConflictReport _report;

    public ConflictWindow(ModConflictDetector.ConflictReport report)
    {
        InitializeComponent();
        _report = report;
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");

        ScannedChipText.Text = $"已扫描 Mod：{report.ScannedModCount} 个（共索引 {report.TotalFilesIndexed:N0} 个资源文件）";
        ConflictFileChipText.Text = $"冲突文件：{report.ConflictingFileCount} 个";
        ConflictPairChipText.Text = $"覆盖关系：{report.ModPairs.Count} 组（涉及 {report.ConflictingModCount} 个 Mod）";
        ElapsedChipText.Text = $"耗时：{report.Elapsed.TotalMilliseconds:0} ms";

        ApplyFilter(string.Empty);
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        => ApplyFilter(FilterBox.Text?.Trim() ?? string.Empty);

    private void ApplyFilter(string filter)
    {
        IEnumerable<ModConflictDetector.ModConflictPair> pairs = _report.ModPairs;
        IEnumerable<ModConflictDetector.FileConflictItem> files = _report.FileConflicts;

        if (!string.IsNullOrEmpty(filter))
        {
            pairs = pairs.Where(p =>
                p.Summary.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || p.Files.Any(f => f.Contains(filter, StringComparison.OrdinalIgnoreCase)));
            files = files.Where(f =>
                f.RelativePath.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || f.CategoryHint.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || f.Mods.Any(m => m.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                || m.Identifier.Contains(filter, StringComparison.OrdinalIgnoreCase)));
        }

        var pairList = pairs.ToList();
        var fileList = files.ToList();

        PairList.ItemsSource = pairList;
        FileList.ItemsSource = fileList;

        EmptyPairsHint.Visibility = pairList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyFilesHint.Visibility = fileList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = string.IsNullOrEmpty(filter)
            ? $"共 {pairList.Count} 组覆盖关系、{fileList.Count} 个冲突文件"
            : $"筛选结果：{pairList.Count} 组覆盖关系、{fileList.Count} 个冲突文件";
    }

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_report.BuildTextReport());
            StatusText.Text = "冲突报告已复制到剪贴板";
        }
        catch (Exception ex)
        {
            DialogService.Error("复制失败", ex.Message);
        }
    }

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出 Mod 冲突报告",
            Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
            FileName = $"Mod冲突报告_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, _report.BuildTextReport());
            StatusText.Text = $"已导出报告：{Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            DialogService.Error("导出失败", ex.Message);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
