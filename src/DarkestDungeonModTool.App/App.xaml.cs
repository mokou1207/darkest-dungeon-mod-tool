using System.IO;
using System.Windows;
using System.Windows.Threading;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.Views;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

namespace DarkestDungeonModTool.App;

public partial class App : Application
{
    public static SettingsService.LoadResult? StartupConfig { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppPaths.Initialize(AppContext.BaseDirectory);
        LogService.Initialize(AppContext.BaseDirectory);

        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.ActivateExisting();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogService.Error("未观察到的任务异常", args.Exception);
            args.SetObserved();
        };

        try
        {
            StartupConfig = SettingsService.Load();
            ThemeService.Apply(StartupConfig.Settings.Theme);
            var mainWindow = new MainWindow(StartupConfig);
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            LogService.Error("启动失败", ex);
            MessageBox.Show($"程序启动失败：{ex.Message}\n\n日志：{LogService.LogFile}", "启动失败",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogService.Error("界面线程未处理异常", e.Exception);
        try
        {
            DialogService.Error("出现未处理的错误", e.Exception.Message +
                "\n\n程序会尽量继续运行，详细信息已写入日志：\n" + LogService.LogFile);
            e.Handled = true;
        }
        catch
        {
            // 忽略对话框错误
        }
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogService.Error("应用域未处理异常", ex);
            try
            {
                File.AppendAllText(AppPaths.ErrorLogPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
            }
            catch
            {
                // 忽略
            }
        }
    }
}
