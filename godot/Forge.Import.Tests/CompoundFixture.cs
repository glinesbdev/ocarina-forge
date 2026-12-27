using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>
/// A synthetic static-compound collision file with everything adding a body touches: the list of sections, the actor,
/// lookup, and body tables, their counts, and one Havok tagfile holding a compound, its instances, its search tree,
/// and a shape. Nothing in it comes from the game. <see cref="Read"/> checks such a file on its own account.
/// </summary>
internal static class CompoundFixture
{
    const int HeadLength = 0xCFC0, CountsAt = 0xC510, CompoundLength = 0xC0;
    static readonly float Far = BitConverter.UInt32BitsToSingle(0x7F7FFFEE);

    /// <param name="At">Where each of the actor's bodies stands; each is in a box one metre across.</param>
    public sealed record Actor(ulong Hash, params float[][] At)
    {
        public bool Grouped { get; init; }
    }

    public sealed record Placed(float[] Position, float[] Quat, float[] Scale, byte Flags, float[] Min, float[] Max,
        byte[] Shape, uint Material);

    /// <param name="Bodies">Each placement's bodies.</param>
    public sealed record Contents(IReadOnlyDictionary<ulong, IReadOnlyList<Placed>> Bodies,
        IReadOnlyDictionary<ulong, uint> SrtHashes, int Height, int Nodes);

    public static byte[] File(params Actor[] actors) => Make(false, actors);

    /// <summary>A file whose shape has its mass, bytes of 0xCC, after a second shape: 8 bytes into it is the distance there.</summary>
    public static byte[] WithMass(params Actor[] actors) => Make(false, actors, mass: true);

    /// <summary>A file whose shape ends in an item of raw bytes, from 0x20 into it.</summary>
    public static byte[] WithRawData(params Actor[] actors) => Make(true, actors);

    static byte[] Make(bool raw, Actor[] actors, bool mass = false)
    {
        var at = actors.SelectMany(actor => actor.At).ToList();
        int count = at.Count;
        Assert.InRange(count, 1, 16);

        var leaves = Enumerable.Range(0, count).Chunk(4).ToList();
        var nodes = new List<byte[]> { Node(leaf: false, parent: 0, []) };
        var leafOf = new int[count];
        if (leaves.Count > 1)
            nodes.Add(Node(false, 0, [.. leaves.Select((chunk, i) => (Low(chunk.Select(n => at[n])),
                High(chunk.Select(n => at[n])), (uint)(i + 2)))], height: 2, held: count));
        foreach (var chunk in leaves)
        {
            foreach (int n in chunk) leafOf[n] = nodes.Count;
            nodes.Add(Node(true, leaves.Count > 1 ? 1u : 0,
                [.. chunk.Select(n => (Low([at[n]]), High([at[n]]), (uint)n))], height: 1, held: chunk.Length));
        }

        int nodeStart = CompoundLength + count * 0x40, shapeAt = nodeStart + nodes.Count * 128;
        int secondAt = shapeAt + 0x40, massAt = secondAt + 0x10;
        var data = new byte[mass ? massAt + 0x40 : secondAt];
        Put(data, 0x1C, (uint)(32 - System.Numerics.BitOperations.LeadingZeroCount((uint)count)));
        Put(data, 0x38, CompoundLength - 0x38);
        Put(data, 0x40, (uint)count);
        Put(data, 0x48, uint.MaxValue);
        Put(data, 0x4C, (uint)count);
        Put(data, 0x50, (uint)(nodeStart - 0x50));
        Put(data, 0x58, (uint)nodes.Count);
        Put(data, 0x70, (uint)count);
        Put(data, 0x74, 0x3F800101);
        var low = Low(at);
        var high = High(at);
        float[] box = [high[0], high[1], high[2], low[2], low[0], low[1]];
        for (int i = 0; i < box.Length; i++) Put(data, 0x78 + 4 * i, box[i]);
        for (int i = 0; i < count; i++)
        {
            int start = CompoundLength + i * 0x40;
            Put(data, start + 12, 1f);
            for (int axis = 0; axis < 3; axis++)
            {
                Put(data, start + 0x10 + 4 * axis, at[i][axis]);
                Put(data, start + 0x20 + 4 * axis, 1f);
            }
            // Enabled, with a translation, and the node of the tree that holds it.
            Put(data, start + 0x1C, 0x62u | ((uint)leafOf[i] << 8));
            Put(data, start + 0x2C, 0xFFFF0000u | (uint)i);
            Put(data, start + 0x30, (uint)(shapeAt - (start + 0x30)));
        }
        for (int i = 0; i < nodes.Count; i++) nodes[i].CopyTo(data, nodeStart + i * 128);
        data.AsSpan(shapeAt, 0x40).Fill(0xAB);
        if (mass)
        {
            BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(shapeAt + 8), massAt - (shapeAt + 8));
            data.AsSpan(massAt, 0x40).Fill(0xCC);
        }

        string[] names =
        [
            "hknpCompoundShape", "hkFreeListArrayElement", "hkcdSimdTreeNamespace::Node", "hknpBoxShape", "hkUint8",
            .. mass ? ["hknpShapeMassProperties"] : Array.Empty<string>(),
        ];
        var strings = Chunk("TST1", Encoding.ASCII.GetBytes(string.Join('\0', names) + "\0"));
        var types = Chunk("TYPE", [.. strings, .. Chunk("TNA1",
            [(byte)(names.Length + 1), .. names.SelectMany((_, i) => new byte[] { (byte)i, 0 })])]);
        var listed = new List<(int, int, int)>
        {
            (1, 0, 1), (2, CompoundLength, count), (3, nodeStart, nodes.Count), (4, shapeAt, 1),
        };
        if (raw) listed.Add((5, shapeAt + 0x20, 0x20));
        if (mass) listed.AddRange([(4, secondAt, 1), (6, massAt, 1)]);
        var items = new byte[(listed.Count + 1) * 12];
        for (int i = 0; i < listed.Count; i++)
        {
            var (kind, offset, number) = listed[i];
            Put(items, (i + 1) * 12, (uint)kind);
            Put(items, (i + 1) * 12 + 4, (uint)offset);
            Put(items, (i + 1) * 12 + 8, (uint)number);
        }
        var tag = Chunk("TAG0", [.. Chunk("SDKV", "20250200"u8.ToArray()), .. Chunk("DATA", data, 0x40000000),
            .. types, .. Chunk("INDX", Chunk("ITEM", items))]);

        var rows = new byte[actors.Length * 0x20];
        var bodies = new byte[Aligned(count * 0x14)];
        var keys = new byte[actors.Length * 16];
        var values = new byte[Aligned(actors.Length * 4)];
        for (int row = 0, body = 0; row < actors.Length; row++)
        {
            Put(rows, row * 0x20, (uint)body);
            Put(rows, row * 0x20 + 4, (uint)(body + actors[row].At.Length - 1));
            BinaryPrimitives.WriteUInt64LittleEndian(rows.AsSpan(row * 0x20 + 8), actors[row].Hash);
            Put(rows, row * 0x20 + 0x10, (uint)(0x500 + row));
            if (actors[row].Grouped) Put(rows, row * 0x20 + 0x14, 7u);
            for (int i = 0; i < actors[row].At.Length; i++, body++)
            {
                Put(bodies, body * 0x14, (uint)body);
                new byte[] { 0, 6, 0, 1 }.CopyTo(bodies, body * 0x14 + 4);
                Put(bodies, body * 0x14 + 8, (uint)row | ((uint)body << 16));
                // The material is the row's, so a copy shows whose it took.
                Put(bodies, body * 0x14 + 0x0C, (uint)row);
                Put(bodies, body * 0x14 + 0x10, 1u);
            }
            int places = actors.Length * 2, place = (int)(actors[row].Hash % (ulong)places);
            while (BinaryPrimitives.ReadUInt64LittleEndian(keys.AsSpan(8 * place)) != 0) place = (place + 1) % places;
            BinaryPrimitives.WriteUInt64LittleEndian(keys.AsSpan(8 * place), actors[row].Hash);
            BinaryPrimitives.WriteUInt16LittleEndian(values.AsSpan(2 * place), (ushort)row);
        }

        var section = new byte[Aligned(tag.Length)];
        tag.CopyTo(section, 0);
        byte[][] sections =
        [
            rows, keys, values, bodies, new byte[Aligned(actors.Length * 16)], new byte[Aligned(actors.Length * 16)],
            new byte[16], section,
        ];
        var head = new byte[HeadLength];
        "Phive\0"u8.CopyTo(head);
        Put(head, 0x0C, 0x510u);
        Put(head, 0x28C, HeadLength - 0x510);
        int next = HeadLength;
        for (int i = 0; i < sections.Length; i++)
        {
            Put(head, 0x10 + 4 * i, (uint)next);
            next += sections[i].Length;
            Put(head, 0x28C + 4 * (i + 1), (uint)sections[i].Length);
        }
        Put(head, 0x10 + 4 * sections.Length, (uint)next);
        uint[] counts = [(uint)count, 0, 1, 0, (uint)actors.Length, (uint)count, (uint)actors.Length,
            (uint)actors.Length];
        for (int i = 0; i < counts.Length; i++) Put(head, CountsAt + 4 * i, counts[i]);
        return [.. head, .. sections.SelectMany(part => part)];
    }

    /// <summary>
    /// A fixture file laid out as the game lays out its own: the seven tables, three empty sections, the compound,
    /// then the water boxes, counted in the head, with one water body whose level can change.
    /// </summary>
    public static byte[] WithWater(byte[] file, params WaterBox[] boxes)
    {
        var starts = new List<int>();
        for (int i = 0; BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x10 + 4 * i)) != 0; i++)
            starts.Add((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x10 + 4 * i)));
        var sections = new List<byte[]>();
        for (int i = 0; i + 1 < starts.Count; i++) sections.Add(file[starts[i]..starts[i + 1]]);
        sections.InsertRange(7, [[], [], []]);
        var water = boxes.SelectMany(box => box.Write()).ToList();
        while (water.Count % 16 != 0) water.Add(0);
        sections.Add([.. water]);
        var head = file[..starts[0]];
        Array.Clear(head, 0x10, 0x28C - 0x10);
        Array.Clear(head, 0x290, 0x510 - 0x290);
        int next = head.Length;
        for (int i = 0; i < sections.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0x10 + 4 * i), (uint)next);
            next += sections[i].Length;
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0x28C + 4 * (i + 1)), (uint)sections[i].Length);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0x10 + 4 * sections.Count), (uint)next);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0xCFB0), (uint)boxes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(0xC54A), (ushort)boxes.Count(box => box.Group == 0));
        // The water body 0x22e4 with its box count, then the end of the list.
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(0xC558 + 0x18), 0x22e4);
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(0xC558 + 0x1A), (ushort)boxes.Count(box => box.Group == 0x22e4));
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(0xC558 + 0x28 + 0x18), 0xFFFF);
        return [.. head, .. sections.SelectMany(section => section)];
    }

    /// <summary>The same file with its shape's bytes changed, to tell it from another file's.</summary>
    public static byte[] Shaped(byte[] file, byte fill)
    {
        var changed = (byte[])file.Clone();
        changed.AsSpan(changed.AsSpan().IndexOf(Enumerable.Repeat((byte)0xAB, 0x40).ToArray()), 0x40).Fill(fill);
        return changed;
    }

    /// <summary>Where an instance of a file this made stands, without checking the rest of it.</summary>
    public static float[] Position(byte[] file, int instance) =>
        Floats(file, file.AsSpan().IndexOf("DATA"u8) + 4 + CompoundLength + instance * 0x40 + 0x10, 3);

    /// <summary>Reads a file back, failing the test when any part of it disagrees with another.</summary>
    public static Contents Read(byte[] file)
    {
        var offsets = new List<int>();
        for (int i = 0; U32(file, 0x10 + 4 * i) != 0; i++) offsets.Add((int)U32(file, 0x10 + 4 * i));
        Assert.Equal(file.Length, offsets[^1]);
        Assert.Equal((uint)(offsets[0] - 0x510), U32(file, 0x28C));
        for (int i = 0; i + 1 < offsets.Count; i++)
        {
            Assert.Equal(0, offsets[i] % 16);
            Assert.Equal((uint)(offsets[i + 1] - offsets[i]), U32(file, 0x28C + 4 * (i + 1)));
        }
        int actors = (int)U32(file, CountsAt + 16), bodies = (int)U32(file, CountsAt + 20);
        Assert.Equal((uint)bodies, U32(file, CountsAt));
        Assert.Equal(actors * 0x20, offsets[1] - offsets[0]);
        Assert.Equal(actors * 16, offsets[2] - offsets[1]);
        Assert.Equal(Aligned(actors * 4), offsets[3] - offsets[2]);
        Assert.Equal(Aligned(bodies * 0x14), offsets[4] - offsets[3]);

        int tag = offsets[7];
        Assert.Equal("TAG0", Encoding.ASCII.GetString(file, tag + 4, 4));
        int size = (int)(BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(tag)) & 0x3FFFFFFF);
        Assert.Equal(Aligned(size), offsets[8] - tag);
        int dataHead = tag + 8 + 16, data = dataHead + 8;
        Assert.Equal("DATA", Encoding.ASCII.GetString(file, dataHead + 4, 4));
        Assert.Equal(0x40000000u, BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(dataHead)) & 0xC0000000);
        int count = (int)U32(file, data + 0x40), nodeCount = (int)U32(file, data + 0x58);
        Assert.Equal(bodies, count);
        Assert.Equal((uint)count, U32(file, data + 0x4C));
        Assert.Equal((uint)count, U32(file, data + 0x70));
        Assert.Equal((uint)(32 - System.Numerics.BitOperations.LeadingZeroCount((uint)count)), U32(file, data + 0x1C));
        int instances = data + 0x38 + (int)U32(file, data + 0x38);
        int nodes = data + 0x50 + (int)U32(file, data + 0x50);
        Assert.Equal(instances + count * 0x40, nodes);

        // The items follow the arrays to where they now are.
        int items = file.AsSpan(tag, size).IndexOf("ITEM"u8) + tag + 4;
        Assert.Equal((uint)count, U32(file, items + 2 * 12 + 8));
        Assert.Equal((uint)(nodes - data), U32(file, items + 3 * 12 + 4));
        Assert.Equal((uint)nodeCount, U32(file, items + 3 * 12 + 8));
        int shapeAt = (int)U32(file, items + 4 * 12 + 4);
        Assert.Equal(nodes - data + nodeCount * 128, shapeAt);

        var boxes = new (float[] Min, float[] Max)[count];
        var held = new bool[count];
        var (low, high, height, total) = Walk(1, 0);
        Assert.Equal(count, total);
        Assert.DoesNotContain(false, held);
        Assert.Equal(new[] { high[0], high[1], high[2], low[2], low[0], low[1] }, Floats(file, data + 0x78, 6));
        float radius = BitConverter.UInt32BitsToSingle((uint)BinaryPrimitives.ReadUInt16LittleEndian(
            file.AsSpan(data + 0x76)) << 16);
        if (count > 1)
            Assert.True(radius >= 0.5f * MathF.Sqrt(high.Zip(low, (a, b) => (a - b) * (a - b)).Sum()) || radius >= 1);

        var found = new Dictionary<ulong, IReadOnlyList<Placed>>();
        var srt = new Dictionary<ulong, uint>();
        int following = 0;
        for (int row = 0; row < actors; row++)
        {
            int at = offsets[0] + row * 0x20;
            ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(at + 8));
            // Found the way the game's table is searched.
            int places = actors * 2, place = (int)(hash % (ulong)places);
            while (BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(offsets[1] + 8 * place)) != hash)
            {
                Assert.NotEqual(0UL, BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(offsets[1] + 8 * place)));
                place = (place + 1) % places;
            }
            Assert.Equal(row, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offsets[2] + 2 * place)));
            Assert.Equal((uint)following, U32(file, at));
            var list = new List<Placed>();
            for (; following <= U32(file, at + 4); following++)
            {
                int body = offsets[3] + following * 0x14;
                Assert.Equal((uint)following, U32(file, body));
                Assert.Equal(row, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(body + 8)));
                int index = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(body + 10));
                int instance = instances + index * 0x40;
                Assert.Equal(following, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(instance + 0x2C)));
                long shape = instance + 0x30 + (long)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(instance + 0x30));
                // The file's own shape follows its tree. One brought from another file comes after that.
                Assert.True(shape >= data + shapeAt && shape + 0x40 <= file.Length);
                list.Add(new Placed(Floats(file, instance + 0x10, 3), Floats(file, instance, 4),
                    Floats(file, instance + 0x20, 3), file[instance + 0x1C], boxes[index].Min, boxes[index].Max,
                    file.AsSpan((int)shape, 0x40).ToArray(), U32(file, body + 0x0C)));
            }
            found.Add(hash, list);
            srt.Add(hash, U32(file, at + 0x10));
        }
        Assert.Equal(bodies, following);
        return new Contents(found, srt, height, nodeCount);

        (float[] Min, float[] Max, int Height, int Held) Walk(int number, uint parent)
        {
            int node = nodes + number * 128;
            bool leaf = file[node + 0x74] == 1;
            Assert.Equal(parent, U32(file, node + 0x78));
            float[]? min = null, max = null;
            int below = 0, sum = 0;
            for (int slot = 0; slot < 4; slot++)
            {
                float[] from = [.. Enumerable.Range(0, 3).Select(axis => Floats(file, node + axis * 0x20 + 4 * slot, 1)[0])];
                float[] to = [.. Enumerable.Range(0, 3)
                    .Select(axis => Floats(file, node + 0x10 + axis * 0x20 + 4 * slot, 1)[0])];
                uint value = U32(file, node + 0x60 + 4 * slot);
                if (from[0] > to[0])
                {
                    Assert.Equal(leaf ? uint.MaxValue : 0u, value);
                    continue;
                }
                if (leaf)
                {
                    Assert.False(held[value]);
                    held[value] = true;
                    boxes[value] = (from, to);
                    // An instance names the node that holds it.
                    Assert.Equal(number, (int)(U32(file, instances + (int)value * 0x40 + 0x1C) >> 8));
                    sum++;
                }
                else
                {
                    Assert.True(value > number && value < nodeCount);
                    var child = Walk((int)value, (uint)number);
                    Assert.Equal(child.Min, from);
                    Assert.Equal(child.Max, to);
                    below = Math.Max(below, child.Height);
                    sum += child.Held;
                }
                min = min is null ? from : [.. min.Zip(from, Math.Min)];
                max = max is null ? to : [.. max.Zip(to, Math.Max)];
            }
            Assert.Equal(below + 1, file[node + 0x75]);
            Assert.Equal((uint)sum, U32(file, node + 0x7C));
            return (min!, max!, below + 1, sum);
        }
    }

    static byte[] Node(bool leaf, uint parent, (float[] Min, float[] Max, uint Data)[] lanes, int height = 0,
        int held = 0)
    {
        var node = new byte[128];
        bool empty = lanes.Length == 0;
        for (int slot = 0; slot < 4; slot++)
        {
            var lane = slot < lanes.Length ? lanes[slot] : default;
            for (int axis = 0; axis < 3; axis++)
            {
                Put(node, axis * 0x20 + 4 * slot, slot < lanes.Length ? lane.Min[axis] : Far);
                Put(node, 0x10 + axis * 0x20 + 4 * slot, slot < lanes.Length ? lane.Max[axis] : -Far);
            }
            Put(node, 0x60 + 4 * slot, slot < lanes.Length ? lane.Data : leaf ? uint.MaxValue : 0u);
        }
        if (empty) return node;
        node[0x74] = leaf ? (byte)1 : (byte)0;
        node[0x75] = (byte)height;
        Put(node, 0x78, parent);
        Put(node, 0x7C, (uint)held);
        return node;
    }

    static float[] Low(IEnumerable<float[]> at) =>
        [.. Enumerable.Range(0, 3).Select(axis => at.Min(point => point[axis]) - 0.5f)];

    static float[] High(IEnumerable<float[]> at) =>
        [.. Enumerable.Range(0, 3).Select(axis => at.Max(point => point[axis]) + 0.5f)];

    static int Aligned(int length) => (length + 15) / 16 * 16;

    static byte[] Chunk(string kind, byte[] payload, uint flags = 0)
    {
        var chunk = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, flags | (uint)chunk.Length);
        Encoding.ASCII.GetBytes(kind).CopyTo(chunk, 4);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    static float[] Floats(byte[] data, int at, int count) =>
        [.. Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + 4 * i)))];

    static void Put(byte[] data, int at, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);

    static void Put(byte[] data, int at, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
}
