namespace DarkestDungeonModTool.Core.Models;

/// <summary>一条存档备份记录。</summary>
public sealed class BackupRecord
{
    public required string FileName { get; set; }
    public string? SaveName { get; set; }
    public string? SaveFolderName { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Difficulty { get; set; }
    public int ModCount { get; set; }
    public string? ToolVersion { get; set; }
    public long SizeBytes { get; set; }

    public string DisplayTime => CreatedAt.ToString("yyyy-MM-dd HH:mm:ss");
    public string DifficultyLabel => DdText.DifficultyLabel(Difficulty);
    public string DisplaySize => SizeBytes >= 1024 * 1024
        ? $"{SizeBytes / 1024.0 / 1024.0:0.0} MB"
        : $"{Math.Max(1, SizeBytes / 1024.0):0.0} KB";
}
