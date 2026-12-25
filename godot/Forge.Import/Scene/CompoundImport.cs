using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// Bringing a body over from another file, such as another map's: its shape's block of data and its material entries.
/// <c>docs/formats/collision-edits.md</c>, "Bringing a shape from another map's file".
/// </summary>
internal sealed partial class CompoundFile
{
    /// <summary>
    /// Items that hold a mesh's raw data: vertices, indices, and quantised boxes. Nothing in them refers anywhere, and
    /// their bytes can read as anything.
    /// </summary>
    static readonly HashSet<string> Raw = new(StringComparer.Ordinal)
    {
        "hkUint8", "hkUint16", "hkUint32", "hknpMeshShape::GeometrySection::Primitive", "hknpAabb8TreeNode",
    };

    /// <summary>A shape's block: where it is in its compound's data, and its items.</summary>
    sealed record Block(int Start, int Length, IReadOnlyList<(string Type, int Flags, int Offset, int Count)> Items);

    /// <summary>Shapes and material runs already brought over, so that several new bodies share them.</summary>
    readonly Dictionary<(CompoundFile Source, int Compound, long Shape, int Into), long> _shapes = [];
    readonly Dictionary<(CompoundFile Source, uint First, uint Count), uint> _materials = [];

    /// <summary>
    /// Another file's bodies made ready to add to this one with <see cref="Add"/>: each goes to the compound here that
    /// holds this file's bodies of the same layer, with a copy of its shape and material entries. Nothing is changed
    /// when one of them cannot be brought.
    /// </summary>
    /// <exception cref="ImportException">A body's shape or layer cannot be brought into this file.</exception>
    public IReadOnlyList<Body> Import(CompoundFile source, IReadOnlyList<Body> bodies)
    {
        // Everything is looked up before anything is changed.
        var plan = new List<(Body Body, int Into, Block Block)>();
        foreach (var body in bodies)
        {
            int into = -1;
            for (int i = 0; i < _bodies.Count && into < 0; i++)
                if (_bodies[i][4] == body.Record[4] && _bodies[i][5] == body.Record[5]) into = _placed[i].Compound;
            if (into < 0)
                throw new ImportException("this part of the map has nothing of a kind of collision it has, so there is "
                    + "nowhere to put that");
            var block = source.BlockOf(body.Compound, body.Shape);
            var known = Types(_compounds[into]);
            foreach (string type in block.Items.Select(item => item.Type).Distinct())
                if (known.Count(name => name == type) != 1)
                    throw new ImportException($"this part of the map does not describe the data of its shape ({type})");
            uint first = U32(body.Record, 0x0C), count = U32(body.Record, 0x10);
            foreach (var (file, section) in new[] { (source, 4), (source, 5), (this, 4), (this, 5) })
            {
                // Each file counts the entries of both lists.
                if (file._sections[section].Length != 16L * U32(file._head, CountsAt + 4 * (section + 2))
                    || (file == source && (first + (long)count) * 16 > file._sections[section].Length))
                    throw new ImportException("a material list is not laid out as this writer knows");
            }
            if (_sections[4].Length != _sections[5].Length)
                throw new ImportException("a material list is not laid out as this writer knows");
            plan.Add((body, into, block));
        }

        var brought = new List<Body>();
        foreach (var (body, into, block) in plan)
        {
            var from = (source, body.Compound, body.Shape, into);
            if (!_shapes.TryGetValue(from, out long shape))
                _shapes.Add(from, shape = Append(source, body.Compound, block, into));
            var record = (byte[])body.Record.Clone();
            Put(record, 0x0C, Materials(source, U32(record, 0x0C), U32(record, 0x10)));
            brought.Add(body with { Record = record, Compound = into, Shape = shape });
        }
        return brought;
    }

    /// <summary>
    /// A shape runs from its own item to the next shape's. It can be brought elsewhere when nothing in it reaches
    /// outside it: everything in the data refers to other places by the distance to them.
    /// </summary>
    Block BlockOf(int compound, long shape)
    {
        var from = _compounds[compound];
        var items = Items(from);
        int start = checked((int)shape);
        string? type = from.Items.GetValueOrDefault(start);
        if (type is null || !IsShape(type) || type == "hknpCompoundShape")
            throw new ImportException($"its shape is a {type ?? "thing"} this writer does not bring over");
        int end = items.Where(item => item.Offset > start && IsShape(item.Type)).Select(item => item.Offset)
            .DefaultIfEmpty(from.DataLength).Min();
        var inside = items.Where(item => item.Offset >= start && item.Offset < end && item.Count > 0).ToList();
        var starts = items.Where(item => item.Count > 0).Select(item => (long)item.Offset).ToHashSet();
        var ordered = inside.OrderBy(item => item.Offset).ToList();
        var data = _sections[from.Section].AsSpan(from.DataAt, from.DataLength);
        for (int at = start, next = 0; at + 8 <= end; at += 8)
        {
            while (next < ordered.Count && ordered[next].Offset <= at) next++;
            if (next > 0 && Raw.Contains(ordered[next - 1].Type)) continue;
            long distance = unchecked((long)Bin.U64(data, at));
            if (distance == 0 || distance < -data.Length || distance > data.Length) continue;
            long to = at + distance;
            if ((to < start || to >= end) && starts.Contains(to))
                throw new ImportException($"its shape, a {type}, uses data it shares with others");
        }
        return new Block(start, end - start, inside);

        static bool IsShape(string name) => name.StartsWith("hknp", StringComparison.Ordinal)
            && name.EndsWith("Shape", StringComparison.Ordinal) && !name.Contains("::", StringComparison.Ordinal);
    }

    /// <summary>Puts a copy of a block at the end of a compound's data and lists its items. Returns its place.</summary>
    long Append(CompoundFile source, int sourceCompound, Block block, int into)
    {
        var from = source._compounds[sourceCompound];
        var bytes = source._sections[from.Section].AsSpan(from.DataAt + block.Start, block.Length);
        var to = _compounds[into];
        var section = _sections[to.Section];

        // The block keeps its place within 16 bytes, which what is in it was laid out for.
        int start = to.DataLength;
        while (((start - block.Start) & 15) != 0) start++;
        int length = checked((int)Aligned(start + (long)block.Length));

        var names = Types(to);
        var added = new byte[block.Items.Count * 12];
        for (int i = 0; i < block.Items.Count; i++)
        {
            var (type, flags, offset, count) = block.Items[i];
            int moved = offset - block.Start + start;
            Put(added, i * 12, (uint)names.IndexOf(type) | ((uint)flags << 24));
            Put(added, i * 12 + 4, (uint)moved);
            Put(added, i * 12 + 8, (uint)count);
            to.Items[moved] = type;
        }

        var suffix = section.AsSpan((to.DataAt + to.DataLength)..to.TagLength).ToArray();
        var index = BakedCollisionMove.Chunks(suffix, 0, suffix.Length)["INDX"];
        var table = BakedCollisionMove.Chunks(suffix, index.Start, index.End)["ITEM"];
        if (table.End != index.End || index.End != suffix.Length)
            throw new ImportException("the item list is not the last thing in the tagfile");
        var listed = new byte[suffix.Length + added.Length];
        suffix.CopyTo(listed, 0);
        added.CopyTo(listed, suffix.Length);
        ChunkLength(listed, table.Start - 8, table.End - table.Start + 8 + added.Length);
        ChunkLength(listed, index.Start - 8, index.End - index.Start + 8 + added.Length);

        int size = to.DataAt + length + listed.Length;
        var output = new byte[Aligned(size)];
        section.AsSpan(0, to.DataAt + to.DataLength).CopyTo(output);
        bytes.CopyTo(output.AsSpan(to.DataAt + start));
        listed.CopyTo(output.AsSpan(to.DataAt + length));
        ChunkLength(output, 0, size);
        ChunkLength(output, to.DataAt - 8, 8 + length);
        _sections[to.Section] = output;
        to.DataLength = length;
        to.TagLength = size;
        to.Imported.Add(start);
        to.Grown = true;
        return start;
    }

    /// <summary>Appends a run of material entries to both lists. Returns where it now starts.</summary>
    uint Materials(CompoundFile source, uint first, uint count)
    {
        if (_materials.TryGetValue((source, first, count), out uint at)) return at;
        at = (uint)(_sections[4].Length / 16);
        foreach (int section in new[] { 4, 5 })
        {
            var mine = _sections[section];
            var longer = new byte[mine.Length + count * 16];
            mine.CopyTo(longer, 0);
            source._sections[section].AsSpan((int)first * 16, (int)count * 16).CopyTo(longer.AsSpan(mine.Length));
            _sections[section] = longer;
            Put(_head, CountsAt + 4 * (section + 2), (uint)(longer.Length / 16));
        }
        _materials.Add((source, first, count), at);
        return at;
    }

    /// <summary>The names of the types a compound's tagfile describes, by the number its items use.</summary>
    List<string> Types(Compound compound)
    {
        var section = _sections[compound.Section];
        var types = BakedCollisionMove.Chunks(section, 8, compound.TagLength)["TYPE"];
        return [.. BakedCollisionMove.TypeNames(section, BakedCollisionMove.Chunks(section, types.Start, types.End))];
    }

    List<(string Type, int Flags, int Offset, int Count)> Items(Compound compound)
    {
        var section = _sections[compound.Section];
        var names = Types(compound);
        var index = BakedCollisionMove.Chunks(section, 8, compound.TagLength)["INDX"];
        var table = BakedCollisionMove.Chunks(section, index.Start, index.End)["ITEM"];
        var found = new List<(string, int, int, int)>();
        for (int at = table.Start; at + 12 <= table.End; at += 12)
        {
            int kind = (int)(U32(section, at) & 0xFFFFFF);
            found.Add((kind > 0 && kind < names.Count ? names[kind] : "", (int)(U32(section, at) >> 24),
                checked((int)U32(section, at + 4)), checked((int)U32(section, at + 8))));
        }
        return found;
    }

    /// <summary>A chunk's length is big endian, under two bits of flags.</summary>
    static void ChunkLength(byte[] bytes, int at, int length)
    {
        uint flags = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at)) & 0xC0000000;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at), flags | checked((uint)length));
    }
}
