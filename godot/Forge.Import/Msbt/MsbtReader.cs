using System.Text;

namespace OcarinaForge.Import;

/// <summary>One labelled text of a message file, with control tags written as markers.</summary>
public sealed record Message(string Label, string Text);

/// <summary>
/// Little-endian MSBT (<c>MsgStdBn</c>) with <c>LBL1</c> and <c>TXT2</c>, in UTF-8 or UTF-16.
/// A control tag becomes <c>{group:type:hex}</c>, a closing tag <c>{/group:type}</c>, and a literal brace is doubled.
/// </summary>
public static class MsbtReader
{
    const byte OpenTag = 0x0E, CloseTag = 0x0F;

    public static List<Message> Read(byte[] data)
    {
        var (unit, texts, found) = Parse(data);
        uint count = Bin.U32(texts, 0);
        return found.OrderBy(item => item.Index).Select(item =>
        {
            long start = Bin.U32(texts, 4 + (int)item.Index * 4);
            long end = item.Index + 1 < count ? Bin.U32(texts, 8 + (int)item.Index * 4) : texts.Length;
            if (start > end || end > texts.Length) throw new ImportException($"message text {item.Label} is outside its section");
            return new Message(item.Label, Decode(texts.AsSpan((int)start, (int)(end - start)), unit, item.Label));
        }).ToList();
    }

    /// <summary>The place of each label's text in the file's table of texts.</summary>
    public static Dictionary<string, uint> Labels(byte[] data)
    {
        var found = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var (index, label) in Parse(data).Found) found[label] = index;
        return found;
    }

    /// <summary>The bytes of a character: 1 for a UTF-8 file, 2 for a UTF-16 one.</summary>
    public static int Unit(byte[] data) => Parse(data).Unit;

    static (int Unit, byte[] Texts, List<(uint Index, string Label)> Found) Parse(byte[] data)
    {
        if (data.Length < 0x20 || !data.AsSpan(0, 8).SequenceEqual("MsgStdBn"u8))
            throw new ImportException("not a message file");
        if (data[8] != 0xFF || data[9] != 0xFE) throw new ImportException("only little-endian message files are supported");
        int unit = data[0x0C] switch
        {
            0 => 1,
            1 => 2,
            var other => throw new ImportException($"unsupported message encoding {other}"),
        };
        var labels = Array.Empty<byte>();
        var texts = Array.Empty<byte>();
        int sections = Bin.U16(data, 0x0E);
        long at = 0x20;
        for (int i = 0; i < sections; i++)
        {
            if (at + 16 > data.Length) throw new ImportException("message section is outside the file");
            long size = Bin.U32(data, (int)at + 4);
            if (at + 16 + size > data.Length) throw new ImportException("message section is outside the file");
            var magic = data.AsSpan((int)at, 4);
            if (magic.SequenceEqual("LBL1"u8)) labels = data.AsSpan((int)at + 16, (int)size).ToArray();
            else if (magic.SequenceEqual("TXT2"u8)) texts = data.AsSpan((int)at + 16, (int)size).ToArray();
            at = (at + 16 + size + 15) & ~15L;
        }
        if (labels.Length < 4 || texts.Length < 4) throw new ImportException("message file has no labels or no texts");

        uint count = Bin.U32(texts, 0);
        if (4 + count * 4L > texts.Length) throw new ImportException("message text table is outside its section");
        uint groups = Bin.U32(labels, 0);
        if (4 + groups * 8L > labels.Length) throw new ImportException("message label table is outside its section");
        var found = new List<(uint Index, string Label)>();
        for (int group = 0; group < groups; group++)
        {
            uint entries = Bin.U32(labels, 4 + group * 8);
            long entry = Bin.U32(labels, 8 + group * 8);
            for (uint i = 0; i < entries; i++)
            {
                if (entry >= labels.Length || entry + 1 + labels[(int)entry] + 4 > labels.Length)
                    throw new ImportException("message label is outside its section");
                int length = labels[(int)entry];
                string label = Encoding.UTF8.GetString(labels, (int)entry + 1, length);
                uint index = Bin.U32(labels, (int)entry + 1 + length);
                if (index >= count) throw new ImportException($"message label {label} names no text");
                found.Add((index, label));
                entry += 1 + length + 4;
            }
        }
        return (unit, texts, found);
    }

    static string Decode(ReadOnlySpan<byte> data, int unit, string label)
    {
        var encoding = unit == 1 ? Encoding.UTF8 : Encoding.Unicode;
        var output = new StringBuilder();
        int run = 0, at = 0;
        while (at + unit <= data.Length)
        {
            int code = unit == 1 ? data[at] : Bin.U16(data, at);
            if (code is not (0 or OpenTag or CloseTag))
            {
                at += unit;
                continue;
            }
            Literal(data[run..at]);
            if (code == 0) return output.ToString();
            at += unit;
            int header = code == OpenTag ? 6 : 4;
            if (at + header > data.Length) break;
            int group = Bin.U16(data, at), type = Bin.U16(data, at + 2);
            int size = code == OpenTag ? Bin.U16(data, at + 4) : 0;
            at += header;
            if (at + size > data.Length) break;
            if (code == OpenTag)
                output.Append('{').Append(group).Append(':').Append(type).Append(':')
                    .Append(Convert.ToHexString(data.Slice(at, size)).ToLowerInvariant()).Append('}');
            else output.Append("{/").Append(group).Append(':').Append(type).Append('}');
            at += size;
            run = at;
        }
        throw new ImportException($"message text {label} is cut short");

        void Literal(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length > 0) output.Append(encoding.GetString(bytes).Replace("{", "{{").Replace("}", "}}"));
        }
    }
}
