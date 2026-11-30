using System.Text;

namespace OcarinaForge.Import;

/// <summary>Builds a small message file from invented text, for the synthetic dump and the unit tests.</summary>
public static class SyntheticMsbt
{
    /// <summary>A control tag as it sits inside a text: the marker byte, group, type, and parameters.</summary>
    public static byte[] Tag(int group, int type, byte[] parameters, bool wide = false)
    {
        var bytes = new List<byte> { 0x0E };
        if (wide) bytes.Add(0);
        foreach (int word in new[] { group, type, parameters.Length }) bytes.AddRange(BitConverter.GetBytes((ushort)word));
        bytes.AddRange(parameters);
        return bytes.ToArray();
    }

    /// <summary>Each text is already encoded and has no terminator. <paramref name="wide"/> selects UTF-16.</summary>
    public static byte[] Write(IReadOnlyList<(string Label, byte[] Text)> messages, bool wide = false)
    {
        var labels = new List<byte>();
        U32(labels, 1);
        U32(labels, (uint)messages.Count);
        U32(labels, 12);
        for (int i = 0; i < messages.Count; i++)
        {
            byte[] name = Encoding.UTF8.GetBytes(messages[i].Label);
            labels.Add((byte)name.Length);
            labels.AddRange(name);
            U32(labels, (uint)i);
        }
        var texts = new List<byte>();
        U32(texts, (uint)messages.Count);
        int offset = 4 + 4 * messages.Count;
        foreach (var (_, text) in messages)
        {
            U32(texts, (uint)offset);
            offset += text.Length + (wide ? 2 : 1);
        }
        foreach (var (_, text) in messages)
        {
            texts.AddRange(text);
            texts.AddRange(new byte[wide ? 2 : 1]);
        }
        var file = new List<byte>("MsgStdBn"u8.ToArray()) { 0xFF, 0xFE, 0, 0, (byte)(wide ? 1 : 0), 3, 2, 0 };
        file.AddRange(new byte[0x20 - file.Count]);
        Section("LBL1"u8, labels);
        Section("TXT2"u8, texts);
        byte[] bytes = file.ToArray();
        // The header holds the file's length.
        BitConverter.GetBytes((uint)bytes.Length).CopyTo(bytes, 0x12);
        return bytes;

        void Section(ReadOnlySpan<byte> magic, List<byte> body)
        {
            file.AddRange(magic.ToArray());
            U32(file, (uint)body.Count);
            file.AddRange(new byte[8]);
            file.AddRange(body);
            while (file.Count % 16 != 0) file.Add(0xAB);
        }
    }

    static void U32(List<byte> target, uint value) => target.AddRange(BitConverter.GetBytes(value));
}
