using System.Buffers.Binary;

namespace OcarinaForge.Import;

internal static class HavokTagfile
{
    internal static string[] TypeNames(ReadOnlySpan<byte> type)
    {
        var table = FindChunk(type, "TST1"u8);
        string[] strings = System.Text.Encoding.ASCII.GetString(table).Split('\0');
        var catalog = FindChunk(type, "TNA1"u8);
        int cursor = 0;
        int count = VarInt(catalog, ref cursor);
        if (count < 2 || count > catalog.Length) throw new ImportException("invalid Havok type count");
        var names = new string[count];
        for (int i = 1; i < count; i++)
        {
            int name = VarInt(catalog, ref cursor);
            if ((uint)name >= strings.Length) throw new ImportException("invalid Havok type name");
            names[i] = strings[name];
            int parameters = VarInt(catalog, ref cursor);
            for (int j = 0; j < parameters; j++)
            {
                VarInt(catalog, ref cursor);
                VarInt(catalog, ref cursor);
            }
        }
        return names;
    }

    internal static string ItemName(string[] names, ReadOnlySpan<byte> items, int offset)
    {
        uint index = U32(items, offset) & 0x00ffffff;
        if (index == 0 || index >= names.Length) throw new ImportException("invalid Havok item type");
        return names[index];
    }

    static int VarInt(ReadOnlySpan<byte> bytes, ref int cursor)
    {
        if (cursor >= bytes.Length) throw new ImportException("truncated Havok type index");
        int first = bytes[cursor++];
        int extra = 0;
        while (extra < 4 && (first & (0x80 >> extra)) != 0) extra++;
        if (extra == 4 || cursor + extra > bytes.Length) throw new ImportException("invalid Havok type index");
        int value = first & (0x7f >> extra);
        for (int i = 0; i < extra; i++) value = (value << 8) | bytes[cursor++];
        return value;
    }

    internal static ReadOnlySpan<byte> FindChunk(ReadOnlySpan<byte> chunks, ReadOnlySpan<byte> name)
    {
        int start = 0;
        while (start + 8 <= chunks.Length)
        {
            var chunk = ChunkAt(chunks, start);
            if (chunk.Slice(4, 4).SequenceEqual(name)) return chunk[8..];
            start += chunk.Length;
        }
        throw new ImportException($"missing Havok {System.Text.Encoding.ASCII.GetString(name)} chunk");
    }

    internal static ReadOnlySpan<byte> ChunkAt(ReadOnlySpan<byte> chunks, int start)
    {
        int length = BinaryPrimitives.ReadInt32BigEndian(chunks[start..]) & 0x3fffffff;
        if (length < 8 || length > chunks.Length - start) throw new ImportException("invalid Havok chunk size");
        return chunks.Slice(start, length);
    }

    internal static uint U32(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 0 || offset > data.Length - 4) throw new ImportException("truncated Havok field");
        return BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    }
}
