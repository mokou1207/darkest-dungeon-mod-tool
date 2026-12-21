using System.Diagnostics;
using System.IO;
using System.Windows;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

namespace DarkestDungeonModTool.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow(bool startWithHelp = false)
    {
        InitializeComponent();
        Title = $"关于 {AppMetadata.Title}";
        VersionText.Text = $"版本 v{AppMetadata.Version}　·　重构版　·　MITNC-1.0";
        EnglishText.Text = AppMetadata.EnglishTitle;
        OriginalNoteText.Text = AppMetadata.OriginalNote;
        FeaturesText.Text = """
            · Mod 文件冲突检测：扫描已启用 Mod 的同名覆盖文件，按加载顺序标注谁覆盖谁，支持汇总/明细/过滤/导出报告；
            · 撤销 / 重做：Ctrl+Z / Ctrl+Y，最多 50 步，覆盖添加、移除、拖拽、上下移、跨分类、清空、应用预设等操作；
            · Mod 分类：存档 Mod 列表按分类卡片管理，分类序号与 Mod 加载序号视觉区分；可新建/重命名/删除、展开收起、拖拽/右键手动归类；
            · 搜索与筛选：左侧来源筛选（全部 / 本地 / 创意工坊）、双栏实时搜索、一键清理缺失 Mod；
            · 备份差异对比：在备份管理中选择历史备份即可查看 Mod 增删与顺序变化，无需先恢复；
            · 全屏 / 窗口化：F11 切换全屏，窗口尺寸与位置自动记忆，支持任意分辨率与高 DPI。
            · 完全兼容旧版数据：Preset.json、PresetModList.json、mod-categories.json、SaveBak 备份均可直接沿用。
            · 安全的存档写入：通用 DSON 二进制引擎，写入前逐结构自检，保留全部未知字段。
            · 自动识别路径：从 Steam 注册表与 libraryfolders.vdf 定位游戏、工坊与存档目录。
            · 可视化备份管理：恢复、删除、清理、保留天数设置，恢复前自动再备份。
            · 预设管理：新建、重命名、删除、导入、导出、预览、应用。
            · 便捷操作：一键启动游戏、打开游戏/存档/Mod 目录、跳转创意工坊页面。
            · Mod 列表：拖拽排序（带插入位置指示线）、上移下移、缺失 Mod 保留与提示。
            · 明暗主题、单实例运行、错误日志、全屏窗口状态记忆。
            """;
        ChangeLogText.Text = AppMetadata.ChangeLog;
        TechText.Text = """
            存档文件 persist.game.json 实际是 DSON 二进制格式。本工具实现了完整的 DSON 解析/序列化，
            只改动 base_root.applied_ugcs_1_0（Mod 列表），其余字段按原始顺序与标志位原样写回，
            并已在真实存档上通过“解析 → 序列化”逐字节一致性验证。

            数据目录（CustomData）：
              · Preset.json：三条路径配置（旧版格式）
              · PresetModList.json：预设列表（旧版格式）
              · settings.json：新版界面设置（主题、窗口、备份策略）
              · mod-categories.json：Mod 分类与归类映射
              · backup-index.json：备份元数据索引

            提示：Mod 顺序即游戏加载顺序；若游戏正在运行，请先退出游戏再写入存档。
            """;

        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        if (startWithHelp)
        {
            Loaded += (_, _) => HelpSection.BringIntoView();
        }
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) => OpenPath(AppPaths.BaseDir);

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        var log = LogService.LogFile;
        if (log is not null && File.Exists(log)) OpenPath(log);
        else DialogService.Info("打开日志", "还没有日志文件。");
    }

    private void OpenReport_Click(object sender, RoutedEventArgs e)
    {
        var candidates = new[]
        {
            Path.Combine(AppPaths.BaseDir, "功能分析报告.md"),
            Path.Combine(AppPaths.BaseDir, "docs", "功能分析报告.md"),
            Path.Combine(AppPaths.BaseDir, "..", "功能分析报告.md"),
        };
        var report = candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
        if (report is null)
        {
            DialogService.Info("功能分析报告", "未找到《功能分析报告.md》。\n请将报告文件放在程序目录或 docs 子目录下。");
            return;
        }
        OpenPath(report);
    }

    private static void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DialogService.Error("打开失败", ex.Message);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
