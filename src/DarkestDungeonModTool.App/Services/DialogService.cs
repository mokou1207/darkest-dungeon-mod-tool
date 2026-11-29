using System.Windows;
using DarkestDungeonModTool.App.Views;

namespace DarkestDungeonModTool.App.Services;

/// <summary>统一的对话框入口（自定义深色样式）。</summary>
public static class DialogService
{
    public static Window? ActiveWindow()
    {
        var active = Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsActive);
        return active ?? Application.Current.MainWindow;
    }

    public static bool Confirm(string title, string message, string yes = "确定", string no = "取消", DialogIcon icon = DialogIcon.Question)
    {
        var dialog = new MessageDialog(title, message, yes, no, icon) { Owner = SafeOwner() };
        return dialog.ShowDialog() == true;
    }

    public static void Info(string title, string message)
    {
        var dialog = new MessageDialog(title, message, "知道了", null, DialogIcon.Info) { Owner = SafeOwner() };
        dialog.ShowDialog();
    }

    public static void Warning(string title, string message)
    {
        var dialog = new MessageDialog(title, message, "知道了", null, DialogIcon.Warning) { Owner = SafeOwner() };
        dialog.ShowDialog();
    }

    public static void Error(string title, string message)
    {
        try
        {
            var dialog = new MessageDialog(title, message, "知道了", null, DialogIcon.Error) { Owner = SafeOwner() };
            dialog.ShowDialog();
        }
        catch
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public static string? Prompt(string title, string label, string initialValue = "")
    {
        var dialog = new InputDialog(title, label, initialValue) { Owner = SafeOwner() };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private static Window? SafeOwner()
    {
        var window = ActiveWindow();
        // 对话框自身不能作为 Owner（例如在关闭过程中再次弹窗）
        return window is MessageDialog or InputDialog ? null : window;
    }
}
