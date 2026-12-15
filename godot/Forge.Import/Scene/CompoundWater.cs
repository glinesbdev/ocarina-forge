using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// A box of water in a map's static compound file: the space the player swims in, below a surface. Water planes only
/// draw the surface; these boxes are the water. <c>docs/formats.md</c>, "Water boxes", has the layout.
/// </summary>
/// <param name="Group">The water body it belongs to when its level can change (such as <c>0x22e4</c>), or 0.</param>
/// <param name="Size">Its size along its own axes, in metres. Down from the surface for Y.</param>
/// <param name="Rotation">Its turn, as Euler angles in radians.</param>
/// <param name="Position">The middle of its top, the water's surface.</param>
/// <param name="Kind">What fills it: <c>0x1c</c> water, others such as <c>0x2b</c> and <c>0x1f</c> seen too.</param>
/// <param name="Hash">The placement of the water plane it is for, or 0.</param>
/// <param name="GroupHash">Its water body's hash, or 0.</param>
/// <param name="Weight">A float that is 1 in every box seen.</param>
/// <param name="Index">The u16 after the group. Not read.</param>
/// <param name="Extra">The four bytes after it: 0, or a float such as 10 in some of Death Mountain's. Not read.</param>
public sealed record WaterBox(ushort Group, float[] Size, float[] Rotation, float[] Position, uint Kind, ulong Hash,
    ulong GroupHash, float Weight = 1, ushort Index = 0, uint Extra = 0)
{
    public const int Length = 0x48;

    public static WaterBox Read(byte[] data)
    {
        float F(int at) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at));
        return new WaterBox(BinaryPrimitives.ReadUInt16LittleEndian(data), [F(0x0C), F(0x10), F(0x14)],
            [F(0x18), F(0x1C), F(0x20)], [F(0x24), F(0x28), F(0x2C)], BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x30)),
            BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(0x38)), BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(0x40)),
            F(0x08), BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2)),
            BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)));
    }

    public byte[] Write()
    {
        var data = new byte[Length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, Group);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), Index);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), Extra);
        void F(int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        F(0x08, Weight);
        for (int i = 0; i < 3; i++)
        {
            F(0x0C + 4 * i, Size[i]);
            F(0x18 + 4 * i, Rotation[i]);
            F(0x24 + 4 * i, Position[i]);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x30), Kind);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0x38), Hash);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0x40), GroupHash);
        return data;
    }
}

/// <summary>Reads and replaces the water boxes of a static compound file.</summary>
public static class CompoundWater
{
    /// <summary>The file's water boxes, or null when it has none and no place for them that is known.</summary>
    public static IReadOnlyList<WaterBox>? Read(byte[] raw) => CompoundFile.Parse(raw).Water();

    /// <summary>The file with these water boxes in place of its own, or null when it has no place for them.</summary>
    public static byte[]? Replace(byte[] raw, IEnumerable<WaterBox> boxes)
    {
        var file = CompoundFile.Parse(raw);
        return file.ReplaceWater(boxes) ? file.Write() : null;
    }
}

internal sealed partial class CompoundFile
{
    /// <summary>The total of water boxes, and of those in no group.</summary>
    const int WaterCountAt = 0xCFB0, LooseWaterAt = 0xC54A;

    /// <summary>The water bodies whose level can change: 0x28 bytes each, their group at +0x18, box count at +0x1A.</summary>
    const int GroupsAt = 0xC558, GroupLength = 0x28, GroupEnd = 0xCF28;

    /// <summary>The water section is the one after the compounds, which follow the seven tables and three empty slots.</summary>
    int WaterSection => 10 + _compounds.Count;

    List<byte[]>? _water;

    /// <summary>The water boxes, or null when the file has none and the section after the compounds holds something else.</summary>
    public IReadOnlyList<WaterBox>? Water()
    {
        var records = WaterRecords();
        return records?.Select(record => WaterBox.Read(record)).ToList();
    }

    List<byte[]>? WaterRecords()
    {
        if (_water is not null) return _water;
        int total = checked((int)Bin.U32(_head, WaterCountAt));
        if (WaterSection >= _sections.Count) return null;
        var section = _sections[WaterSection];
        if (section.Length != Aligned((long)WaterBox.Length * total) || (total == 0 && section.Length != 0)) return null;
        _water = [.. Enumerable.Range(0, total).Select(i => section.AsSpan(i * WaterBox.Length, WaterBox.Length).ToArray())];
        return _water;
    }

    /// <summary>
    /// Puts these boxes in place of the file's own, and counts them where the file does: each group's boxes, those in
    /// no group, and all. False when the file has no water section that is known.
    /// </summary>
    public bool ReplaceWater(IEnumerable<WaterBox> boxes)
    {
        if (WaterRecords() is null) return false;
        _water = [.. boxes.Select(box => box.Write())];
        return true;
    }

    /// <summary>Writes the water boxes and their counts, when they were replaced.</summary>
    void WriteWater(List<byte[]> sections, byte[] head)
    {
        if (_water is null) return;
        sections[WaterSection] = Join(_water, Aligned((long)WaterBox.Length * _water.Count));
        Put(head, WaterCountAt, (uint)_water.Count);
        var groups = _water.Select(record => BinaryPrimitives.ReadUInt16LittleEndian(record)).ToList();
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(LooseWaterAt), (ushort)groups.Count(group => group == 0));
        for (int at = GroupsAt; at + GroupLength <= GroupEnd; at += GroupLength)
        {
            ushort group = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(at + 0x18));
            if (group == 0xFFFF) break;
            if (group == 0) continue;
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(at + 0x1A), (ushort)groups.Count(item => item == group));
        }
    }
}
