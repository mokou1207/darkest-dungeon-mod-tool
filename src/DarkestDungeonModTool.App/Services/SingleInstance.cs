using System.Diagnostics;
using System.Windows;
using DarkestDungeonModTool.App.Native;

namespace DarkestDungeonModTool.App.Services;

/// <summary>单实例：重复启动时激活已有窗口。</summary>
public static class SingleInstance
{
    private const string MutexName = "DarkestDungeonModTool_v2_SingleInstance_5A0F6B4C";
    private static Mutex? _mutex;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, name: MutexName, out var createdNew);
        return createdNew;
    }

    public static void ActivateExisting()
    {
        try
        {
            var current = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcessesByName(current.ProcessName))
            {
                if (process.Id == current.Id) continue;
                var handle = process.MainWindowHandle;
                if (handle == IntPtr.Zero) continue;
                if (NativeMethods.IsIconic(handle)) NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(handle);
                break;
            }
        }
        catch
        {
            // 激活失败时静默退出
        }
    }
}
