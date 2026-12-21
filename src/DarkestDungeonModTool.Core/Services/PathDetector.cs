using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

public sealed class DetectedPaths
{
    public string? SteamRoot { get; set; }
    public string? GameDir { get; set; }
    public string? LocalModPath { get; set; }
    public string? SteamModPath { get; set; }
    public string? SaveFileDirPath { get; set; }
    public List<string> Notes { get; } = new();

    public bool HasAny =>
        !string.IsNullOrEmpty(LocalModPath) ||
        !string.IsNullOrEmpty(SteamModPath) ||
        !string.IsNullOrEmpty(SaveFileDirPath);
}

/// <summary>从 Steam 注册表 / libraryfolders.vdf / 常见安装位置自动定位游戏目录与存档目录。</summary>
public static class PathDetector
{
    private static readonly Regex VdfPathRegex = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VdfLegacyPathRegex = new("\"\\d+\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static DetectedPaths Detect()
    {
        var result = new DetectedPaths();
        var steamRoot = FindSteamRoot();
        result.SteamRoot = steamRoot;

        var libraries = new List<string>();
        if (steamRoot is not null)
        {
            libraries.Add(steamRoot);
            libraries.AddRange(FindSteamLibraries(steamRoot));
        }
        foreach (var fallback in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"),
                 })
        {
            if (Directory.Exists(fallback)) libraries.Add(fallback);
        }
        libraries = libraries.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();

        // 游戏目录
        foreach (var library in libraries)
        {
            var gameDir = Path.Combine(library, "steamapps", "common", "DarkestDungeon");
            if (DdConstants.GameExeRelativePaths.Any(rel => File.Exists(Path.Combine(gameDir, rel)))
                || Directory.Exists(Path.Combine(gameDir, DdConstants.LocalModsDirName)))
            {
                result.GameDir = gameDir;
                break;
            }
        }
        if (result.GameDir is not null)
        {
            var mods = Path.Combine(result.GameDir, DdConstants.LocalModsDirName);
            if (Directory.Exists(mods)) result.LocalModPath = mods;
            result.Notes.Add($"已找到游戏目录：{result.GameDir}");
        }
        else
        {
            result.Notes.Add("未能自动找到暗黑地牢游戏目录，请手动选择本地 Mod 文件夹。");
        }

        // 创意工坊目录
        foreach (var library in libraries)
        {
            var workshop = Path.Combine(library, "steamapps", "workshop", "content", DdConstants.SteamAppId);
            if (Directory.Exists(workshop))
            {
                result.SteamModPath = workshop;
                result.Notes.Add($"已找到创意工坊目录：{workshop}");
                break;
            }
        }
        if (result.SteamModPath is null)
            result.Notes.Add("未能自动找到创意工坊目录（workshop/content/262060），请手动选择。");

        // 存档目录
        if (steamRoot is not null)
        {
            result.SaveFileDirPath = FindUserdataRemote(steamRoot);
            if (result.SaveFileDirPath is not null)
                result.Notes.Add($"已找到存档目录：{result.SaveFileDirPath}");
        }
        if (result.SaveFileDirPath is null)
            result.Notes.Add("未能自动找到 Steam 存档目录，请手动选择 remote 文件夹。");

        return result;
    }

    public static string? FindSteamRoot()
    {
        var candidates = new List<string?>
        {
            ReadRegistryString(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            ReadRegistryString(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            ReadRegistryString(RegistryRoot.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"),
        };
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
                return candidate;
        }
        return null;
    }

    public static List<string> FindSteamLibraries(string steamRoot)
    {
        var result = new List<string>();
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) return result;
        try
        {
            var text = File.ReadAllText(vdf);
            foreach (Match match in VdfPathRegex.Matches(text))
            {
                var path = UnescapeVdf(match.Groups[1].Value);
                if (Directory.Exists(path)) result.Add(path);
            }
            foreach (Match match in VdfLegacyPathRegex.Matches(text))
            {
                var path = UnescapeVdf(match.Groups[1].Value);
                if (Directory.Exists(Path.Combine(path, "steamapps"))) result.Add(path);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"读取 Steam 库配置失败：{ex.Message}");
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string? FindUserdataRemote(string steamRoot)
    {
        var userdata = Path.Combine(steamRoot, "userdata");
        if (!Directory.Exists(userdata)) return null;

        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var account in SafeDirs(userdata))
        {
            var remote = Path.Combine(account, DdConstants.SteamAppId, DdConstants.SaveRootFolderName);
            if (!Directory.Exists(remote)) continue;
            var latest = LatestSaveTime(remote);
            if (best is null || latest > bestTime)
            {
                best = remote;
                bestTime = latest;
            }
        }
        return best;
    }

    private static DateTime LatestSaveTime(string remote)
    {
        var latest = Directory.GetLastWriteTime(remote);
        try
        {
            foreach (var file in Directory.EnumerateFiles(remote, DdConstants.SaveFileName, SearchOption.AllDirectories))
            {
                var time = File.GetLastWriteTime(file);
                if (time > latest) latest = time;
            }
        }
        catch
        {
            // 忽略
        }
        return latest;
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try { return Directory.EnumerateDirectories(path); }
        catch { return Array.Empty<string>(); }
    }

    private static string UnescapeVdf(string value) => value.Replace("\\\\", "\\");

    private enum RegistryRoot
    {
        CurrentUser,
        LocalMachine,
    }

    private static string? ReadRegistryString(RegistryRoot root, string subKey, string valueName)
    {
        var rootHandle = root == RegistryRoot.CurrentUser
            ? new IntPtr(unchecked((long)0x80000001))
            : new IntPtr(unchecked((long)0x80000002));

        IntPtr key = IntPtr.Zero;
        try
        {
            if (RegOpenKeyExW(rootHandle, subKey, 0, 0x20019 /* KEY_READ */, out key) != 0)
                return null;

            uint type;
            uint size = 0;
            if (RegQueryValueExWSize(key, valueName, IntPtr.Zero, out type, IntPtr.Zero, ref size) != 0 || type != 1 /* REG_SZ */ || size == 0)
                return null;

            var buffer = new byte[size];
            if (RegQueryValueExWBuffer(key, valueName, IntPtr.Zero, out type, buffer, ref size) != 0)
                return null;

            var text = System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size);
            return text.TrimEnd('\0');
        }
        catch
        {
            return null;
        }
        finally
        {
            if (key != IntPtr.Zero) RegCloseKey(key);
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegOpenKeyExW(IntPtr hKey, string lpSubKey, int ulOptions, int samDesired, out IntPtr phkResult);

    [DllImport("advapi32.dll", EntryPoint = "RegQueryValueExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegQueryValueExWSize(IntPtr hKey, string lpValueName, IntPtr lpReserved, out uint lpType, IntPtr lpData, ref uint lpcbData);

    [DllImport("advapi32.dll", EntryPoint = "RegQueryValueExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegQueryValueExWBuffer(IntPtr hKey, string lpValueName, IntPtr lpReserved, out uint lpType, byte[] lpData, ref uint lpcbData);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegCloseKey(IntPtr hKey);
}
