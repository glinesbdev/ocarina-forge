using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// A changed copy of a message file: new texts for labels it has already. Every other byte of it, the other texts and
/// sections included, stays as it was.
/// </summary>
public static class MsbtWriter
{
    const int HeaderBytes = 0x20, SectionHeader = 16;

    /// <param name="texts">New texts by label, each as <see cref="Encode"/> returns one.</param>
    /// <exception cref="ImportException">The file is not a message file, or lacks one of the labels.</exception>
    public static byte[] Replace(byte[] file, IReadOnlyDictionary<string, byte[]> texts)
    {
        // The reader checks the layout, so what follows can trust it.
        var labels = MsbtReader.Labels(file);
        var replaced = new Dictionary<uint, byte[]>();
        foreach (var (label, text) in texts)
        {
            if (!labels.TryGetValue(label, out uint index))
                throw new ImportException($"the message file has no label {label}");
            replaced[index] = text;
        }

        var output = new List<byte>(file.Length);
        output.AddRange(file.AsSpan(0, HeaderBytes).ToArray());
        int sections = Bin.U16(file, 0x0E);
        long at = HeaderBytes;
        for (int i = 0; i < sections; i++)
        {
            int size = checked((int)Bin.U32(file, (int)at + 4));
            var header = file.AsSpan((int)at, SectionHeader).ToArray();
            var payload = file.AsSpan((int)at + SectionHeader, size).ToArray();
            if (header.AsSpan(0, 4).SequenceEqual("TXT2"u8)) payload = Texts(payload, replaced);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)payload.Length);
            output.AddRange(header);
            output.AddRange(payload);
            long end = at + SectionHeader + size;
            at = (end + 15) & ~15L;
            // Sections start on 16 bytes, padded with the bytes the file used.
            byte pad = end < file.Length ? file[end] : (byte)0xAB;
            while (output.Count % 16 != 0) output.Add(pad);
        }
        var bytes = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x12), (uint)bytes.Length);
        return bytes;
    }

    /// <summary>A text section: the count, where each text starts, and the texts one after another.</summary>
    static byte[] Texts(byte[] section, Dictionary<uint, byte[]> replaced)
    {
        uint count = Bin.U32(section, 0);
        var parts = new byte[count][];
        for (uint i = 0; i < count; i++)
        {
            int start = checked((int)Bin.U32(section, 4 + (int)i * 4));
            int end = i + 1 < count ? checked((int)Bin.U32(section, 8 + (int)i * 4)) : section.Length;
            if (start > end || end > section.Length) throw new ImportException("a message text is outside its section");
            parts[i] = replaced.TryGetValue(i, out var text) ? text : section[start..end];
        }
        int head = 4 + 4 * (int)count;
        var output = new byte[head + parts.Sum(part => part.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(output, count);
        int at = head;
        for (int i = 0; i < parts.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(4 + 4 * i), at);
            parts[i].CopyTo(output, at);
            at += parts[i].Length;
        }
        return output;
    }

    /// <summary>
    /// The bytes of a text written as <see cref="MsbtReader"/> reads one: <c>{g:t:hex}</c> a control tag,
    /// <c>{/g:t}</c> its end, and a doubled brace a brace. Longshot's <c>{tag:g.t:hex}</c> forms are read too. Null
    /// for anything else, such as a tag known only by a name.
    /// </summary>
    /// <param name="unit">The bytes of a character: 1 for UTF-8, 2 for UTF-16.</param>
    public static byte[]? Encode(string text, int unit)
    {
        var encoding = unit == 1 ? new UTF8Encoding(false) : Encoding.Unicode;
        var output = new List<byte>(text.Length * unit + unit);
        var run = new StringBuilder();
        text = text.Replace("\r\n", "\n");
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '{' or '}' && i + 1 < text.Length && text[i + 1] == c)
            {
                run.Append(c);
                i++;
            }
            else if (c == '}') return null;
            else if (c == '{')
            {
                int end = text.IndexOfAny(['{', '}'], i + 1);
                if (end < 0 || text[end] != '}') return null;
                Flush();
                if (!Tag(text[(i + 1)..end])) return null;
                i = end;
            }
            else if ((c < ' ' && c != '\n') || c == (char)0x7F) return null;
            else run.Append(c);
        }
        Flush();
        for (int i = 0; i < unit; i++) output.Add(0);
        return [.. output];

        void Flush()
        {
            if (run.Length > 0) output.AddRange(encoding.GetBytes(run.ToString()));
            run.Clear();
        }

        bool Tag(string tag)
        {
            bool closes = tag.StartsWith('/');
            if (closes) tag = tag[1..];
            if (tag.StartsWith("tag:", StringComparison.Ordinal))
            {
                int dot = tag.IndexOf('.');
                if (dot < 0) return false;
                tag = tag[4..dot] + ":" + tag[(dot + 1)..] + (closes || tag.IndexOf(':', dot) >= 0 ? "" : ":");
            }
            var parts = tag.Split(':');
            if (parts.Length != (closes ? 2 : 3) || !Number(parts[0], out ushort group)
                || !Number(parts[1], out ushort type)) return false;
            byte[] data = [];
            if (!closes)
            {
                if (parts[2].Length % 2 != 0 || parts[2].Length / 2 > ushort.MaxValue
                    || !parts[2].All(char.IsAsciiHexDigit)) return false;
                data = Convert.FromHexString(parts[2]);
            }
            Character(closes ? 0x0F : 0x0E);
            Short(group);
            Short(type);
            if (closes) return true;
            Short((ushort)data.Length);
            output.AddRange(data);
            return true;
        }

        void Character(int code)
        {
            output.Add((byte)code);
            if (unit == 2) output.Add(0);
        }

        void Short(ushort value)
        {
            output.Add((byte)value);
            output.Add((byte)(value >> 8));
        }

        static bool Number(string value, out ushort number) =>
            ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
