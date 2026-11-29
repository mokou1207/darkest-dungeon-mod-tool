using System.Text;

namespace DarkestDungeonModTool.Core.Services;

public static class LogService
{
    private static readonly object Sync = new();
    private static string? _logFile;

    public static string? LogFile => _logFile;

    public static void Initialize(string baseDir)
    {
        var dir = Path.Combine(baseDir, "Logs");
        Directory.CreateDirectory(dir);
        _logFile = Path.Combine(dir, "app.log");
        RotateIfNeeded();
        Info($"===== {Models.AppMetadata.Title} v{Models.AppMetadata.Version} 启动 =====");
    }

    private static void RotateIfNeeded()
    {
        try
        {
            if (_logFile is null || !File.Exists(_logFile)) return;
            if (new FileInfo(_logFile).Length < 2 * 1024 * 1024) return;
            var old = _logFile + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(_logFile, old);
        }
        catch
        {
            // 日志轮转失败不影响主流程
        }
    }

    public static void Info(string message) => Write("INFO ", message, null);
    public static void Warn(string message) => Write("WARN ", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            var builder = new StringBuilder();
            builder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            builder.Append(" [").Append(level).Append("] ").Append(message);
            if (ex is not null)
            {
                builder.AppendLine();
                builder.Append("        ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
                if (ex.StackTrace is not null)
                    builder.AppendLine().Append(ex.StackTrace);
            }
            lock (Sync)
            {
                if (_logFile is not null)
                    File.AppendAllText(_logFile, builder.ToString() + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // 忽略日志写入错误
        }
    }
}
