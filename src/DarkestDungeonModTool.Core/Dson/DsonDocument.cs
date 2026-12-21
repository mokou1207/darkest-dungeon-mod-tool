using System.Buffers.Binary;
using System.Text;

namespace DarkestDungeonModTool.Core.Dson;

/// <summary>
/// 暗黑地牢 DSON 二进制存档的通用读写实现。
///
/// 文件结构：
///   [0..64)      Header：魔数、修订号、各区块偏移/长度
///   Meta1 区块： 每个对象 16 字节 (parentFp, meta2EntryIndex, directChildCount, allChildCount)
///   Meta2 区块： 每个字段 12 字节 (nameHash, dataOffset, fieldInfo)
///   Data 区块：  字段名(UTF-8+0) + 对齐 + 值
///
/// 该实现只依赖字段结构，不依赖具体字段模型，因此能完整保留未知字段，
/// 并已通过真实存档的逐字节往返验证。
/// </summary>
public sealed class DsonDocument
{
    public const int HeaderLength = 64;

    public byte[] Magic { get; private set; } = { 0x01, 0xB1, 0x00, 0x00 };
    public byte[] Revision { get; private set; } = { 0x00, 0x00, 0xE1, 0x6E };

    private int _reserved0;      // +12
    private long _reserved1;     // +28
    private long _reserved2;     // +36
    private int _reserved3;      // +52

    /// <summary>根对象的字段名，真实存档中为 "base_root"。</summary>
    public string RootName { get; set; } = "base_root";

    /// <summary>根对象。修改它之后调用 <see cref="ToBytes"/> 生成新文件。</summary>
    public DsonNode Root { get; set; } = DsonNode.Object("base_root");

    /// <summary>游戏新版本会给每个字段写入 0x80000000 保留标志；新建字段沿用文档的默认标志。</summary>
    public uint DefaultFlags { get; set; }

    public static DsonDocument Load(string path)
    {
        try
        {
            return Parse(File.ReadAllBytes(path));
        }
        catch (DsonFormatException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DsonFormatException($"读取存档文件失败：{ex.Message}", ex);
        }
    }

    public static DsonDocument Parse(byte[] data)
    {
        if (data.Length < HeaderLength)
            throw new DsonFormatException($"文件长度不足 {HeaderLength} 字节，不是有效的 DSON 存档。");

        var doc = new DsonDocument();
        doc.Magic = data[0..4];
        doc.Revision = data[4..8];
        int headerLen = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8, 4));
        int meta1Size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16, 4));
        int numMeta1 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(20, 4));
        int meta1Offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(24, 4));
        int numMeta2 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(44, 4));
        int meta2Offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(48, 4));
        int dataLength = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(56, 4));
        int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(60, 4));
        doc._reserved0 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12, 4));
        doc._reserved1 = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(28, 8));
        doc._reserved2 = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(36, 8));
        doc._reserved3 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(52, 4));

        if (headerLen != HeaderLength)
            throw new DsonFormatException($"DSON 头部长度异常（{headerLen}），不受支持的存档版本。");
        if (numMeta1 <= 0 || numMeta2 <= 0)
            throw new DsonFormatException("DSON 元数据条目数量异常。");
        if (meta1Offset < HeaderLength || meta1Offset > data.Length)
            throw new DsonFormatException("DSON Meta1 偏移越界。");
        if (meta1Size != numMeta1 * 16)
            throw new DsonFormatException("DSON Meta1 尺寸与条目数不一致。");
        if (meta2Offset < meta1Offset + meta1Size || meta2Offset > data.Length)
            throw new DsonFormatException("DSON Meta2 偏移越界。");
        if (dataOffset != meta2Offset + numMeta2 * 12)
            throw new DsonFormatException("DSON 数据区偏移异常。");
        if (dataOffset < 0 || dataLength < 0 || (long)dataOffset + dataLength > data.Length)
            throw new DsonFormatException("DSON 数据区越界，文件可能被截断。");

        // 读取 Meta1
        var meta1 = new (int Parent, int Meta2Index, int DirectChildren, int AllChildren)[numMeta1];
        for (int i = 0; i < numMeta1; i++)
        {
            int p = meta1Offset + i * 16;
            meta1[i] = (
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 4, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 8, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 12, 4)));
        }

        // 读取 Meta2 索引
        var raw = new RawField[numMeta2];
        for (int i = 0; i < numMeta2; i++)
        {
            int p = meta2Offset + i * 12;
            int nameHash = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p, 4));
            int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 4, 4));
            int fieldInfo = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 8, 4));
            if (offset < 0 || offset >= dataLength)
                throw new DsonFormatException($"第 {i} 个字段的数据偏移越界。");
            raw[i] = new RawField { NameHash = nameHash, Offset = offset, FieldInfo = fieldInfo };
        }

        // 计算每个字段的数据跨度（到下一个字段偏移为止，最后一个是数据区末尾）
        for (int i = 0; i < numMeta2; i++)
        {
            int end = i + 1 < numMeta2 ? raw[i + 1].Offset : dataLength;
            if (end < raw[i].Offset)
                throw new DsonFormatException($"第 {i} 个字段的数据跨度异常。");
            raw[i].Span = data.AsMemory(dataOffset + raw[i].Offset, end - raw[i].Offset);
        }

        // 解码字段
        var fields = new DecodedField[numMeta2];
        for (int i = 0; i < numMeta2; i++)
            fields[i] = DecodeField(i, raw[i]);

        if (fields.Length == 0 || !fields[0].IsObject)
            throw new DsonFormatException("DSON 根字段不是对象，格式不受支持。");
        if (meta1[0].Meta2Index != 0 || meta1[0].Parent != -1)
            throw new DsonFormatException("DSON 根对象元数据异常。");

        doc.DefaultFlags = fields[0].Flags;
        doc.RootName = fields[0].Name;

        int position = 0;
        var visited = new bool[numMeta1];

        DsonNode BuildObject(int fp)
        {
            if (fp < 0 || fp >= numMeta1 || visited[fp])
                throw new DsonFormatException("DSON 对象树引用异常（重复或越界的 Meta1 索引）。");
            visited[fp] = true;
            var m1 = meta1[fp];
            if (m1.Meta2Index != position)
                throw new DsonFormatException("DSON 对象树顺序与 Meta1 记录不一致。");
            var field = fields[position];
            position++;
            if (!field.IsObject)
                throw new DsonFormatException("DSON 对象树结构损坏（期望对象字段）。");

            var node = DsonNode.Object(field.Name);
            node.Flags = field.Flags;
            for (int c = 0; c < m1.DirectChildren; c++)
            {
                if (position >= fields.Length)
                    throw new DsonFormatException("DSON 子字段数量超出范围。");
                var child = fields[position];
                if (child.IsObject)
                {
                    node.Children.Add(BuildObject(child.Meta1Fp));
                }
                else
                {
                    node.Children.Add(CreateScalarNode(child));
                    position++;
                }
            }
            return node;
        }

        DsonNode root;
        try
        {
            root = BuildObject(0);
        }
        catch (DsonFormatException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DsonFormatException($"解析 DSON 对象树失败：{ex.Message}", ex);
        }

        if (position != fields.Length)
            throw new DsonFormatException("DSON 字段未被完整解析（尾部存在未引用的字段）。");
        for (int i = 0; i < numMeta1; i++)
            if (!visited[i])
                throw new DsonFormatException("DSON 存在未被引用的对象节点。");

        doc.Root = root;
        return doc;
    }

    private static DsonNode CreateScalarNode(DecodedField field)
    {
        var node = field.Kind switch
        {
            DsonKind.Integer => DsonNode.Int(field.Name, (int)field.Value!),
            DsonKind.Boolean => DsonNode.Bool(field.Name, (bool)field.Value!),
            DsonKind.String => DsonNode.Str(field.Name, (string)field.Value!),
            DsonKind.DoubleBoolean => DsonNode.Pair(field.Name, ((bool[])field.Value!)[0], ((bool[])field.Value!)[1]),
            _ => throw new DsonFormatException($"不支持的字段类型：{field.Kind}"),
        };
        node.Flags = field.Flags;
        return node;
    }

    private static DecodedField DecodeField(int index, RawField raw)
    {
        int fieldInfo = raw.FieldInfo;
        bool isObject = (fieldInfo & 1) != 0;
        int nameLength = (fieldInfo >> 2) & 0x1FF;
        uint flags = (uint)fieldInfo & 0xC0000002u;
        int meta1Fp = isObject ? (fieldInfo >> 11) & 0xFFFFF : 0;
        var span = raw.Span.Span;

        if (nameLength <= 0 || nameLength > span.Length)
            throw new DsonFormatException($"第 {index} 个字段名长度异常。");
        string name;
        try
        {
            name = Encoding.UTF8.GetString(span[..(nameLength - 1)]);
        }
        catch (Exception ex)
        {
            throw new DsonFormatException($"第 {index} 个字段名不是有效的 UTF-8 字符串。", ex);
        }

        if (isObject)
        {
            return new DecodedField
            {
                Name = name,
                IsObject = true,
                Kind = DsonKind.Object,
                Meta1Fp = meta1Fp,
                Flags = flags,
            };
        }

        // 布尔值：字段名之后只有一个字节，无对齐
        if (span.Length - nameLength == 1)
        {
            return new DecodedField
            {
                Name = name,
                Kind = DsonKind.Boolean,
                Value = span[nameLength] != 0,
                Flags = flags,
            };
        }

        int absolute = raw.Offset + nameLength;
        int padding = (4 - (absolute % 4)) % 4;
        int valuePos = nameLength + padding;
        if (valuePos + 4 > span.Length)
            throw new DsonFormatException($"第 {index} 个字段（{name}）数据长度不足。");

        int number = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(valuePos, 4));
        int remain = span.Length - valuePos - 4;

        if (remain == 0)
        {
            return new DecodedField { Name = name, Kind = DsonKind.Integer, Value = number, Flags = flags };
        }
        if (number == remain && number > 0)
        {
            try
            {
                string text = Encoding.UTF8.GetString(span.Slice(valuePos + 4, number - 1));
                return new DecodedField { Name = name, Kind = DsonKind.String, Value = text, Flags = flags };
            }
            catch (Exception ex)
            {
                throw new DsonFormatException($"第 {index} 个字段（{name}）字符串内容无效。", ex);
            }
        }
        if ((number == 0 || number == 1) && remain == 4)
        {
            int second = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(valuePos + 4, 4));
            return new DecodedField
            {
                Name = name,
                Kind = DsonKind.DoubleBoolean,
                Value = new[] { number == 1, second == 1 },
                Flags = flags,
            };
        }
        throw new DsonFormatException($"第 {index} 个字段（{name}）的数据类型无法识别，可能是不受支持的存档版本。");
    }

    /// <summary>将当前对象树序列化为 DSON 字节数组（并做自校验）。</summary>
    public byte[] ToBytes()
    {
        var meta1 = new List<M1Entry>();
        var entries = new List<EncodedField>();

        int Visit(DsonNode obj, int parentFp)
        {
            int fp = meta1.Count;
            int startEntries = entries.Count;
            meta1.Add(new M1Entry
            {
                Parent = parentFp,
                DirectChildren = obj.Children.Count,
                AllChildren = 0,
                Meta2Index = startEntries,
            });
            entries.Add(new EncodedField
            {
                Name = parentFp == -1 ? RootName : obj.Name,
                IsObject = true,
                Meta1Fp = fp,
                Flags = obj.Flags,
            });
            int totalDescendantFields = 0;
            foreach (var child in obj.Children)
            {
                if (child.IsObject)
                {
                    totalDescendantFields += 1 + Visit(child, fp);
                }
                else
                {
                    entries.Add(new EncodedField
                    {
                        Name = child.Name,
                        IsObject = false,
                        Kind = child.Kind,
                        Value = child.Value,
                        Flags = child.Flags,
                    });
                    totalDescendantFields++;
                }
            }
            var entry = meta1[fp];
            entry.AllChildren = totalDescendantFields;
            meta1[fp] = entry;
            return totalDescendantFields;
        }

        Visit(Root, -1);

        // 数据区
        using var dataStream = new MemoryStream();
        var offsets = new int[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            offsets[i] = (int)dataStream.Length;
            var nameBytes = Encoding.UTF8.GetBytes(e.Name);
            dataStream.Write(nameBytes);
            dataStream.WriteByte(0);
            if (e.IsObject) continue;
            if (e.Kind is DsonKind.Integer or DsonKind.String or DsonKind.DoubleBoolean)
            {
                int pad = (int)((4 - (dataStream.Length % 4)) % 4);
                for (int p = 0; p < pad; p++) dataStream.WriteByte(0);
            }
            switch (e.Kind)
            {
                case DsonKind.Integer:
                {
                    Span<byte> buf = stackalloc byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(buf, (int)e.Value!);
                    dataStream.Write(buf);
                    break;
                }
                case DsonKind.Boolean:
                    dataStream.WriteByte((bool)e.Value! ? (byte)1 : (byte)0);
                    break;
                case DsonKind.DoubleBoolean:
                {
                    var pair = (bool[])e.Value!;
                    Span<byte> buf = stackalloc byte[8];
                    BinaryPrimitives.WriteInt32LittleEndian(buf[..4], pair[0] ? 1 : 0);
                    BinaryPrimitives.WriteInt32LittleEndian(buf[4..], pair[1] ? 1 : 0);
                    dataStream.Write(buf);
                    break;
                }
                case DsonKind.String:
                {
                    var bytes = Encoding.UTF8.GetBytes((string)e.Value!);
                    Span<byte> lenBuf = stackalloc byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(lenBuf, bytes.Length + 1);
                    dataStream.Write(lenBuf);
                    dataStream.Write(bytes);
                    dataStream.WriteByte(0);
                    break;
                }
                default:
                    throw new DsonFormatException($"无法序列化字段类型：{e.Kind}");
            }
        }

        var dataBytes = dataStream.ToArray();

        // Meta2 区块
        var meta2Bytes = new byte[entries.Count * 12];
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            int nameLength = Encoding.UTF8.GetByteCount(e.Name) + 1;
            if (nameLength > 0x1FF)
                throw new DsonFormatException($"字段名过长：{e.Name}");
            if (e.IsObject && e.Meta1Fp >= 0x100000)
                throw new DsonFormatException("对象数量超出 DSON 格式限制。");
            uint fieldInfo = (e.Flags & 0xC0000002u) | (e.IsObject ? 1u : 0u);
            fieldInfo |= (uint)(nameLength << 2);
            if (e.IsObject) fieldInfo |= (uint)(e.Meta1Fp << 11);
            int p = i * 12;
            BinaryPrimitives.WriteInt32LittleEndian(meta2Bytes.AsSpan(p, 4), DsonHash.HashName(e.Name));
            BinaryPrimitives.WriteInt32LittleEndian(meta2Bytes.AsSpan(p + 4, 4), offsets[i]);
            BinaryPrimitives.WriteInt32LittleEndian(meta2Bytes.AsSpan(p + 8, 4), unchecked((int)fieldInfo));
        }

        // Meta1 区块
        var meta1Bytes = new byte[meta1.Count * 16];
        for (int i = 0; i < meta1.Count; i++)
        {
            var m = meta1[i];
            int p = i * 16;
            BinaryPrimitives.WriteInt32LittleEndian(meta1Bytes.AsSpan(p, 4), m.Parent);
            BinaryPrimitives.WriteInt32LittleEndian(meta1Bytes.AsSpan(p + 4, 4), m.Meta2Index);
            BinaryPrimitives.WriteInt32LittleEndian(meta1Bytes.AsSpan(p + 8, 4), m.DirectChildren);
            BinaryPrimitives.WriteInt32LittleEndian(meta1Bytes.AsSpan(p + 12, 4), m.AllChildren);
        }

        int meta1Offset = HeaderLength;
        int meta2Offset = meta1Offset + meta1Bytes.Length;
        int dataOffset = meta2Offset + meta2Bytes.Length;

        var output = new byte[dataOffset + dataBytes.Length];
        Magic.CopyTo(output, 0);
        Revision.CopyTo(output, 4);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(8, 4), HeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(12, 4), _reserved0);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(16, 4), meta1Bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(20, 4), meta1.Count);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(24, 4), meta1Offset);
        BinaryPrimitives.WriteInt64LittleEndian(output.AsSpan(28, 8), _reserved1);
        BinaryPrimitives.WriteInt64LittleEndian(output.AsSpan(36, 8), _reserved2);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(44, 4), entries.Count);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(48, 4), meta2Offset);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(52, 4), _reserved3);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(56, 4), dataBytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(60, 4), dataOffset);
        meta1Bytes.CopyTo(output, meta1Offset);
        meta2Bytes.CopyTo(output, meta2Offset);
        dataBytes.CopyTo(output, dataOffset);

        return output;
    }

    /// <summary>序列化后重新解析并比对结构，确保写出的存档不会损坏。</summary>
    public void ValidateRoundTrip()
    {
        byte[] bytes = ToBytes();
        DsonDocument reparsed;
        try
        {
            reparsed = Parse(bytes);
        }
        catch (Exception ex)
        {
            throw new DsonFormatException("新生成的存档无法通过自检，已中止写入。", ex);
        }
        if (!DsonComparer.StructurallyEqual(Root, reparsed.Root))
            throw new DsonFormatException("新生成的存档结构自检失败，已中止写入。");
    }

    public void Save(string path)
    {
        var bytes = ToBytes();
        var temp = path + ".ddmodtool.tmp";
        File.WriteAllBytes(temp, bytes);
        try
        {
            // 写入前再验证一次
            var check = Parse(File.ReadAllBytes(temp));
            if (!DsonComparer.StructurallyEqual(Root, check.Root))
                throw new DsonFormatException("写入前的存档自检失败。");
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* ignore */ }
        }
    }

    private struct RawField
    {
        public int NameHash;
        public int Offset;
        public int FieldInfo;
        public ReadOnlyMemory<byte> Span;
    }

    private sealed class DecodedField
    {
        public string Name = string.Empty;
        public bool IsObject;
        public DsonKind Kind;
        public object? Value;
        public int Meta1Fp;
        public uint Flags;
    }

    private sealed class EncodedField
    {
        public string Name = string.Empty;
        public bool IsObject;
        public DsonKind Kind;
        public object? Value;
        public int Meta1Fp;
        public uint Flags;
    }

    private struct M1Entry
    {
        public int Parent;
        public int Meta2Index;
        public int DirectChildren;
        public int AllChildren;
    }
}

/// <summary>DSON 与游戏使用的字段名哈希：h = h*53 + byte（32 位有符号溢出）。</summary>
public static class DsonHash
{
    public static int HashName(string name)
    {
        unchecked
        {
            int maxBytes = Encoding.UTF8.GetMaxByteCount(name.Length);
            Span<byte> buf = maxBytes <= 512 ? stackalloc byte[maxBytes] : new byte[maxBytes];
            int written = Encoding.UTF8.GetBytes(name, buf);
            int h = 0;
            for (int i = 0; i < written; i++)
                h = h * 53 + buf[i];
            return h;
        }
    }
}

/// <summary>比较两个 DSON 节点树的结构与数据是否一致。</summary>
public static class DsonComparer
{
    public static bool StructurallyEqual(DsonNode a, DsonNode b)
    {
        if (a.Name != b.Name || a.Kind != b.Kind) return false;
        if (a.IsObject)
        {
            if (a.Children.Count != b.Children.Count) return false;
            for (int i = 0; i < a.Children.Count; i++)
                if (!StructurallyEqual(a.Children[i], b.Children[i])) return false;
            return true;
        }
        return a.Kind switch
        {
            DsonKind.Integer => Equals(a.Value, b.Value),
            DsonKind.Boolean => Equals(a.Value, b.Value),
            DsonKind.String => Equals(a.Value, b.Value),
            DsonKind.DoubleBoolean => ((bool[])a.Value!).SequenceEqual((bool[])b.Value!),
            _ => false,
        };
    }
}
