namespace DarkestDungeonModTool.Core.Dson;

/// <summary>存档 DSON 数据损坏/格式不支持时抛出。</summary>
public sealed class DsonFormatException : Exception
{
    public DsonFormatException(string message) : base(message) { }
    public DsonFormatException(string message, Exception inner) : base(message, inner) { }
}
