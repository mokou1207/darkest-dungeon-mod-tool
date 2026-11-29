using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using DarkestDungeonModTool.Core.Models;

namespace DarkestDungeonModTool.Core.Services;

/// <summary>存档备份（SaveBak/*.zip）的创建、列表、恢复、清理。</summary>
public static class BackupService
{
    private static readonly object Sync = new();
    private static readonly Regex BackupNameRegex = new(
        "^(?<name>.+)_\\d{4}-\\d{2}-\\d{2}-\\d{2}-\\d{2}-\\d{2}(?:_\\d+)?\\.zip$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly JsonSerializerOptions IndexOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public sealed class RestoreResult
    {
        public required BackupRecord PreRestoreBackup { get; init; }
        public int RestoredFileCount { get; init; }
        public int ModCount { get; init; }
    }

    /// <summary>为当前存档创建整目录 zip 备份，并登记到索引。</summary>
    public static BackupRecord CreateBackup(SaveGameInfo save)
    {
        if (!Directory.Exists(save.FolderPath))
            throw new DirectoryNotFoundException($"存档目录不存在：{save.FolderPath}");

        Directory.CreateDirectory(AppPaths.SaveBakDir);
        var saveName = SanitizeFileName(save.EstateName);
        if (string.IsNullOrWhiteSpace(saveName)) saveName = "save";
        var stamp = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");

        lock (Sync)
        {
            var fileName = $"{saveName}_{stamp}.zip";
            var path = Path.Combine(AppPaths.SaveBakDir, fileName);
            var counter = 1;
            while (File.Exists(path))
            {
                fileName = $"{saveName}_{stamp}_{counter++}.zip";
                path = Path.Combine(AppPaths.SaveBakDir, fileName);
            }

            ZipFile.CreateFromDirectory(save.FolderPath, path, CompressionLevel.Optimal, includeBaseDirectory: false);
            var record = new BackupRecord
            {
                FileName = fileName,
                SaveName = save.EstateName,
                SaveFolderName = save.FolderName,
                CreatedAt = DateTime.Now,
                Difficulty = save.GameMode,
                ModCount = save.ModCount,
                ToolVersion = AppMetadata.Version,
                SizeBytes = new FileInfo(path).Length,
            };
            var index = LoadIndex();
            index.RemoveAll(r => string.Equals(r.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            index.Add(record);
            SaveIndex(index);
            LogService.Info($"已创建存档备份：{fileName}（{record.DisplaySize}）");
            return record;
        }
    }

    /// <summary>列出 SaveBak 中的所有备份（索引 + 文件系统合并）。</summary>
    public static List<BackupRecord> ListBackups()
    {
        if (!Directory.Exists(AppPaths.SaveBakDir))
            return new List<BackupRecord>();

        lock (Sync)
        {
            var index = LoadIndex().ToDictionary(r => r.FileName, StringComparer.OrdinalIgnoreCase);
            var records = new List<BackupRecord>();
            foreach (var file in Directory.EnumerateFiles(AppPaths.SaveBakDir, "*.zip"))
            {
                var fileName = Path.GetFileName(file);
                var info = new FileInfo(file);
                if (index.TryGetValue(fileName, out var record))
                {
                    record.SizeBytes = info.Length;
                    if (record.CreatedAt == default) record.CreatedAt = info.LastWriteTime;
                }
                else
                {
                    var match = BackupNameRegex.Match(fileName);
                    record = new BackupRecord
                    {
                        FileName = fileName,
                        SaveName = match.Success ? match.Groups["name"].Value : null,
                        CreatedAt = info.LastWriteTime,
                        SizeBytes = info.Length,
                        ToolVersion = null,
                    };
                }
                records.Add(record);
            }
            return records.OrderByDescending(r => r.CreatedAt).ToList();
        }
    }

    /// <summary>把指定备份恢复到目标存档目录（恢复前会先自动备份当前存档）。</summary>
    public static RestoreResult Restore(BackupRecord backup, SaveGameInfo target)
    {
        var zipPath = Path.Combine(AppPaths.SaveBakDir, backup.FileName);
        if (!File.Exists(zipPath))
            throw new FileNotFoundException($"备份文件不存在：{backup.FileName}", zipPath);
        if (!Directory.Exists(target.FolderPath))
            throw new DirectoryNotFoundException($"目标存档目录不存在：{target.FolderPath}");

        var preRestore = CreateBackup(target);

        var tempDir = Path.Combine(Path.GetTempPath(), "ddmodtool-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var zipRoot = Path.GetFullPath(tempDir) + Path.DirectorySeparatorChar;
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.FullName)) continue;
                    var destination = Path.GetFullPath(Path.Combine(tempDir, entry.FullName));
                    if (!destination.StartsWith(zipRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("备份压缩包包含非法路径，已中止恢复。");
                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                }
            }

            var extractedSave = Path.Combine(tempDir, DdConstants.SaveFileName);
            if (!File.Exists(extractedSave))
                throw new InvalidDataException("备份中不包含 persist.game.json，不是有效的存档备份。");
            var restoredInfo = SaveGameService.Load(extractedSave); // 验证备份可解析

            var count = 0;
            foreach (var source in Directory.EnumerateFiles(tempDir, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(tempDir, source);
                var destination = Path.Combine(target.FolderPath, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, overwrite: true);
                count++;
            }

            var finalSave = Path.Combine(target.FolderPath, DdConstants.SaveFileName);
            var finalInfo = SaveGameService.Load(finalSave); // 恢复后再次验证
            LogService.Info($"已从备份 {backup.FileName} 恢复存档 {target.EstateName}，共 {count} 个文件。");
            return new RestoreResult
            {
                PreRestoreBackup = preRestore,
                RestoredFileCount = count,
                ModCount = finalInfo.ModCount,
            };
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // 临时目录清理失败忽略
            }
        }
    }

    public static void Delete(BackupRecord backup)
    {
        lock (Sync)
        {
            var path = Path.Combine(AppPaths.SaveBakDir, backup.FileName);
            if (File.Exists(path)) File.Delete(path);
            var index = LoadIndex();
            index.RemoveAll(r => string.Equals(r.FileName, backup.FileName, StringComparison.OrdinalIgnoreCase));
            SaveIndex(index);
            LogService.Info($"已删除存档备份：{backup.FileName}");
        }
    }

    /// <summary>清理超过指定天数的备份，返回删除数量。</summary>
    public static int CleanupOld(int days)
    {
        if (days <= 0) return 0;
        if (!Directory.Exists(AppPaths.SaveBakDir)) return 0;
        var cutoff = DateTime.Now.AddDays(-days);
        var deleted = 0;
        lock (Sync)
        {
            var index = LoadIndex();
            foreach (var record in ListBackups())
            {
                if (record.CreatedAt >= cutoff) continue;
                try
                {
                    var path = Path.Combine(AppPaths.SaveBakDir, record.FileName);
                    if (File.Exists(path)) File.Delete(path);
                    index.RemoveAll(r => string.Equals(r.FileName, record.FileName, StringComparison.OrdinalIgnoreCase));
                    deleted++;
                }
                catch (Exception ex)
                {
                    LogService.Warn($"清理备份失败：{record.FileName}：{ex.Message}");
                }
            }
            if (deleted > 0)
            {
                SaveIndex(index);
                LogService.Info($"已清理 {deleted} 个超过 {days} 天的存档备份。");
            }
        }
        return deleted;
    }

    public static string FormatSaveName(BackupRecord backup)
    {
        if (!string.IsNullOrEmpty(backup.SaveName)) return backup.SaveName;
        var match = BackupNameRegex.Match(backup.FileName);
        return match.Success ? match.Groups["name"].Value : backup.FileName;
    }

    private static List<BackupRecord> LoadIndex()
    {
        try
        {
            if (!File.Exists(AppPaths.BackupIndexPath)) return new List<BackupRecord>();
            var text = File.ReadAllText(AppPaths.BackupIndexPath);
            if (string.IsNullOrWhiteSpace(text)) return new List<BackupRecord>();
            return JsonSerializer.Deserialize<List<BackupRecord>>(text, IndexOptions) ?? new List<BackupRecord>();
        }
        catch (Exception ex)
        {
            LogService.Warn($"备份索引读取失败：{ex.Message}");
            return new List<BackupRecord>();
        }
    }

    private static void SaveIndex(List<BackupRecord> records)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.CustomDataDir);
            var json = JsonSerializer.Serialize(records, IndexOptions);
            var temp = AppPaths.BackupIndexPath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, AppPaths.BackupIndexPath, overwrite: true);
        }
        catch (Exception ex)
        {
            LogService.Warn($"备份索引写入失败：{ex.Message}");
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars).Trim().TrimEnd('.');
    }
}
