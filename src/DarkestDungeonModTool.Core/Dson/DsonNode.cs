using System.Text;

namespace DarkestDungeonModTool.Core.Dson;

/// <summary>暗黑地牢 DSON 二进制存档中的字段类型。</summary>
public enum DsonKind
{
    Object,
    Integer,
    Boolean,
    String,
    DoubleBoolean,
}

/// <summary>DSON 文档中的一个节点（对象或标量字段）。保持字段出现的原始顺序。</summary>
public sealed class DsonNode
{
    public string Name { get; set; } = string.Empty;
    public DsonKind Kind { get; }
    public object? Value { get; set; }
    public List<DsonNode> Children { get; } = new();

    /// <summary>原始 meta2 字段信息中的保留标志位（例如游戏新版本写入的 0x80000000），回写时原样保留。</summary>
    public uint Flags { get; set; }

    public bool IsObject => Kind == DsonKind.Object;

    public DsonNode(string name, DsonKind kind, object? value = null)
    {
        Name = name;
        Kind = kind;
        Value = value;
    }

    public static DsonNode Object(string name) => new(name, DsonKind.Object);
    public static DsonNode Int(string name, int value) => new(name, DsonKind.Integer, value);
    public static DsonNode Bool(string name, bool value) => new(name, DsonKind.Boolean, value);
    public static DsonNode Str(string name, string value) => new(name, DsonKind.String, value);
    public static DsonNode Pair(string name, bool first, bool second) => new(name, DsonKind.DoubleBoolean, new[] { first, second });

    public DsonNode Add(DsonNode child)
    {
        if (!IsObject) throw new InvalidOperationException("只有对象节点可以添加子节点。");
        Children.Add(child);
        return child;
    }

    public DsonNode? Child(string name) => Children.FirstOrDefault(c => c.Name == name);

    public string? AsString() => Kind == DsonKind.String ? Value as string : null;
    public int? AsInt() => Kind == DsonKind.Integer && Value is int v ? v : null;
    public bool? AsBool() => Kind == DsonKind.Boolean && Value is bool b ? b : null;

    public bool[]? AsDoubleBool() => Kind == DsonKind.DoubleBoolean && Value is bool[] arr ? arr : null;

    public override string ToString() => IsObject ? $"{Name} ({Children.Count})" : $"{Name}={Value}";
}
