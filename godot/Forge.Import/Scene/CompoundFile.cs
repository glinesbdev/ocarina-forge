using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// A static-compound collision file taken apart far enough to give it more bodies: the actor and body tables, the
/// lookup table of actor hashes, and each compound's instances and search tree. Everything is checked as it is read,
/// so a file laid out any other way is refused. <c>docs/formats/collision.md</c>, "Static compound bakes", has the layout.
/// </summary>
/// <remarks>
/// The actor and body records, the instance transforms, and the tree boxes were documented by ToxicToucan in
/// oot-texture-tool (GPL-3.0). No code of that program is here.
/// </remarks>
internal sealed partial class CompoundFile
{
    const int OffsetsAt = 0x10, SizesAt = 0x28C, MostSections = 159, CountsAt = 0xC510;
    const int RowSize = 0x20, BodySize = 0x14, InstanceSize = 0x40, NodeSize = 128;
    const uint NoIndex = uint.MaxValue;

    /// <summary>The first shape tags the game's files use for something other than a body.</summary>
    const int MostBodies = 0xFFEE;

    /// <summary>The float Havok puts in an empty box, and its negation.</summary>
    static readonly float Far = BitConverter.UInt32BitsToSingle(0x7F7FFFEE);

    /// <summary>Instance flags for a transform: it moves, turns, or scales its shape.</summary>
    const byte HasTranslation = 0x02, HasRotation = 0x04, HasScale = 0x08;

    sealed class Compound
    {
        public required int Section;
        public required int DataAt;
        public required int DataLength;
        public required int TagLength;
        public required int InstanceStart;
        public required int NodeStart;
        /// <summary>The instances and nodes as they are now. New ones are added at the end.</summary>
        public required List<byte[]> Instances;
        /// <summary>Where in the tagfile's data each instance's shape is, in the layout that was read.</summary>
        public required List<long> Shapes;
        public required List<byte[]> Nodes;
        public required int InstancesBefore;
        public required int NodesBefore;
        /// <summary>The compound's own fields, at the start of the data.</summary>
        public required int At;
        public required Dictionary<int, string> Items;
        public uint Keys;
        public bool Grown;
        /// <summary>Shapes brought from another file, which no instance here places yet.</summary>
        public readonly HashSet<long> Imported = [];
    }

    /// <summary>One body of a placement, with the instance it places and that instance's box.</summary>
    public sealed record Body(byte[] Record, int Compound, byte[] Instance, long Shape, float[] Min, float[] Max)
    {
        public double[] Quat => Floats(Instance, 0, 4);
        public double[] Position => Floats(Instance, 0x10, 3);
        public double[] Scale => Floats(Instance, 0x20, 3);

        /// <summary>What two placements of one actor share when their collision is the same.</summary>
        public string Kind => string.Join(':', Compound, Shape, Instance[0x1C] & ~(HasTranslation | HasRotation
            | HasScale), Convert.ToHexString(Record, 4, 4), Convert.ToHexString(Record, 0x0C, 8));

        static double[] Floats(byte[] data, int at, int count) =>
            [.. Enumerable.Range(0, count).Select(i => (double)Bin.F32(data, at + 4 * i))];
    }

    /// <summary>A new body: the one it is made like, and its transform and box.</summary>
    public sealed record NewBody(Body Like, double[] Quat, double[] Position, double[] Scale, float[] Min, float[] Max);

    readonly List<byte[]> _sections = [];
    readonly byte[] _head;
    readonly List<byte[]> _rows = [];
    readonly List<byte[]> _bodies = [];
    readonly Dictionary<ulong, int> _rowOf = [];
    readonly List<Compound> _compounds = [];
    /// <summary>Which compound and instance each body places.</summary>
    readonly List<(int Compound, int Instance)> _placed = [];

    CompoundFile(byte[] head) => _head = head;

    /// <exception cref="ImportException">The file is not laid out as this reader knows.</exception>
    public static CompoundFile Parse(byte[] raw)
    {
        try
        {
            return Read(raw);
        }
        catch (Exception exc) when (exc is ArgumentException or IndexOutOfRangeException or OverflowException
            or KeyNotFoundException)
        {
            throw new ImportException("the collision file names data outside itself", exc);
        }
    }

    static CompoundFile Read(byte[] raw)
    {
        if (raw.Length < CountsAt + 0x20 || !raw.AsSpan(0, 5).SequenceEqual("Phive"u8))
            throw new ImportException("not a static compound file");

        // Sections follow one another, listed by where each starts and by how long each is.
        var offsets = new List<int>();
        for (int i = 0; i < MostSections && U32(raw, OffsetsAt + 4 * i) != 0; i++)
            offsets.Add(checked((int)U32(raw, OffsetsAt + 4 * i)));
        int headLength = checked((int)U32(raw, 0x0C));
        if (offsets.Count < 8 || offsets[0] < CountsAt + 0x20 || offsets[^1] != raw.Length
            || U32(raw, SizesAt) != offsets[0] - headLength)
            throw new ImportException("the file's section list is not one this writer knows");
        for (int i = 0; i + 1 < offsets.Count; i++)
        {
            if (offsets[i + 1] < offsets[i] || offsets[i] % 16 != 0
                || U32(raw, SizesAt + 4 * (i + 1)) != offsets[i + 1] - offsets[i])
                throw new ImportException("the file's section list is not one this writer knows");
        }
        for (int i = offsets.Count; i < MostSections; i++)
            if (U32(raw, SizesAt + 4 * i) != 0)
                throw new ImportException("the file's section list is not one this writer knows");

        var file = new CompoundFile(raw.AsSpan(0, offsets[0]).ToArray());
        for (int i = 0; i + 1 < offsets.Count; i++) file._sections.Add(raw.AsSpan(offsets[i]..offsets[i + 1]).ToArray());

        uint[] counts = [.. Enumerable.Range(0, 8).Select(i => U32(raw, CountsAt + 4 * i))];
        int actors = checked((int)counts[4]), bodies = checked((int)counts[5]);
        if (actors > 0xFFFF || bodies >= MostBodies
            || file._sections[0].Length != RowSize * (long)actors
            || file._sections[1].Length != 16L * actors
            || file._sections[2].Length != Aligned(4L * actors)
            || file._sections[3].Length != Aligned((long)BodySize * bodies))
            throw new ImportException("the actor and body tables do not have the lengths their counts give");
        for (int i = 0; i < actors; i++) file._rows.Add(file._sections[0].AsSpan(i * RowSize, RowSize).ToArray());
        for (int i = 0; i < bodies; i++) file._bodies.Add(file._sections[3].AsSpan(i * BodySize, BodySize).ToArray());

        uint next = 0;
        for (int row = 0; row < actors; row++)
        {
            var record = file._rows[row];
            ulong hash = Bin.U64(record, 8);
            if (hash == 0 || !file._rowOf.TryAdd(hash, row))
                throw new ImportException("the actor table holds a hash twice, or none");
            uint first = U32(record, 0), last = U32(record, 4);
            if (first == NoIndex && last == NoIndex) continue;
            if (first != next || last < first || last >= bodies)
                throw new ImportException("the actors' bodies do not follow one another");
            for (uint body = first; body <= last; body++)
            {
                var item = file._bodies[(int)body];
                if (U32(item, 0) != body || Bin.U16(item, 8) != row || item[4] > 1)
                    throw new ImportException("a body record does not match its place");
            }
            next = last + 1;
        }
        if (next != bodies) throw new ImportException("a body belongs to no actor");
        var (keys, values) = file.Lookup();
        if (!keys.AsSpan().SequenceEqual(file._sections[1]) || !values.AsSpan().SequenceEqual(file._sections[2]))
            throw new ImportException("the table that finds an actor by its hash is not built as this writer builds it");
        int firstKind = file._bodies.Count(body => body[4] == 0);
        if (counts[0] != firstKind || counts[1] != bodies - firstKind)
            throw new ImportException("the body counts do not match the body table");

        for (int section = 7; section < file._sections.Count; section++)
            if (ReadCompound(file._sections[section], section) is { } compound) file._compounds.Add(compound);
        if (file._compounds.Count != (long)counts[2] + counts[3])
            throw new ImportException("the file does not have the compound shapes it counts");

        var placed = new (int, int)?[bodies];
        for (int c = 0; c < file._compounds.Count; c++)
        {
            var instances = file._compounds[c].Instances;
            for (int i = 0; i < instances.Count; i++)
            {
                int tag = Bin.U16(instances[i], 0x2C);
                if (tag >= bodies || placed[tag] is not null || Bin.U16(file._bodies[tag], 0x0A) != i)
                    throw new ImportException("the compound instances do not match the body table");
                placed[tag] = (c, i);
            }
        }
        foreach (var entry in placed)
            file._placed.Add(entry ?? throw new ImportException("a body has no compound instance"));
        return file;
    }

    /// <summary>The section's compound, or null when the section is not a tagfile of one.</summary>
    static Compound? ReadCompound(byte[] section, int number)
    {
        if (section.Length < 16 || !section.AsSpan(4, 4).SequenceEqual("TAG0"u8)) return null;
        int size = checked((int)(BinaryPrimitives.ReadUInt32BigEndian(section) & 0x3FFFFFFF));
        if (size < 16 || size > section.Length) throw new ImportException("a tagfile does not fit its section");
        var tags = BakedCollisionMove.Chunks(section, 8, size);
        if (!tags.TryGetValue("SDKV", out var sdk) || !tags.TryGetValue("DATA", out var data)
            || !tags.TryGetValue("TYPE", out var types) || !tags.TryGetValue("INDX", out var index))
            throw new ImportException("an incomplete tagfile");
        var names = BakedCollisionMove.TypeNames(section, BakedCollisionMove.Chunks(section, types.Start, types.End));
        var inner = BakedCollisionMove.Chunks(section, index.Start, index.End);
        if (!inner.TryGetValue("ITEM", out var items)) throw new ImportException("a tagfile with no items");
        var parsed = new List<(string Name, int At, int Count)>();
        for (int item = items.Start; item + 12 <= items.End; item += 12)
        {
            int kind = (int)(U32(section, item) & 0xFFFFFF);
            parsed.Add((kind > 0 && kind < names.Count ? names[kind] : "",
                checked((int)U32(section, item + 4)), checked((int)U32(section, item + 8))));
        }
        if (parsed.Count < 2 || parsed[1].Name != "hknpCompoundShape") return null;
        if (!section.AsSpan(sdk.Start, sdk.End - sdk.Start).SequenceEqual("20250200"u8))
            throw new ImportException("a compound of another Havok version");
        // A pointer patch list would name places in the data that this writer moves.
        if (inner.ContainsKey("PTCH")) throw new ImportException("a tagfile with a pointer patch list");

        var bytes = section.AsSpan(data.Start, data.End - data.Start);
        int at = parsed[1].At;
        int instanceStart = checked(at + 0x38 + (int)U32(bytes, at + 0x38));
        int count = checked((int)U32(bytes, at + 0x40));
        int nodeStart = checked(at + 0x50 + (int)U32(bytes, at + 0x50));
        int nodeCount = checked((int)U32(bytes, at + 0x58));
        if (count is < 1 or > 0xFFFF || nodeCount is < 2 or > 1_000_000
            || U32(bytes, at + 0x44) != 0 || U32(bytes, at + 0x48) != NoIndex || U32(bytes, at + 0x4C) != count
            || U32(bytes, at + 0x5C) != 0 || U32(bytes, at + 0x1C) != Bits(count)
            || nodeStart != checked(instanceStart + count * InstanceSize)
            || parsed.Count < 4 || parsed[2].At != instanceStart || parsed[2].Count != count
            || parsed[3].At != nodeStart || parsed[3].Count != nodeCount
            || instanceStart < at + 0x90 || nodeStart + (long)nodeCount * NodeSize > bytes.Length)
            throw new ImportException("a compound shape is not laid out as this writer knows");
        // Anything else that began among the instances or nodes would be moved apart from what points at it.
        int end = nodeStart + nodeCount * NodeSize;
        for (int i = 4; i < parsed.Count; i++)
            if (parsed[i].Count > 0 && parsed[i].At < end)
                throw new ImportException("something else is stored among a compound's instances or nodes");

        var instances = new List<byte[]>();
        var shapes = new List<long>();
        for (int i = 0; i < count; i++)
        {
            int start = instanceStart + i * InstanceSize;
            var instance = bytes.Slice(start, InstanceSize).ToArray();
            long shape = checked(start + 0x30 + (long)Bin.U64(instance, 0x30));
            if (Bin.U64(instance, 0x30) == 0 || shape < end || shape >= bytes.Length)
                throw new ImportException("a compound instance has no shape that this writer knows");
            instances.Add(instance);
            shapes.Add(shape);
        }
        var nodes = new List<byte[]>();
        for (int i = 0; i < nodeCount; i++) nodes.Add(bytes.Slice(nodeStart + i * NodeSize, NodeSize).ToArray());
        var compound = new Compound
        {
            Section = number, DataAt = data.Start, DataLength = data.End - data.Start, TagLength = size,
            InstanceStart = instanceStart, NodeStart = nodeStart, Instances = instances, Shapes = shapes, Nodes = nodes,
            InstancesBefore = count, NodesBefore = nodeCount, At = at,
            Items = parsed.Where(item => item.Count > 0).DistinctBy(item => item.At)
                .ToDictionary(item => item.At, item => item.Name),
            Keys = U32(bytes, at + 0x70),
        };
        CheckTree(compound);
        return compound;
    }

    /// <summary>
    /// The tree is walked from node 1: each node knows its parent, a leaf node holds only instances, and each
    /// instance is held once, by the node it names.
    /// </summary>
    static void CheckTree(Compound compound)
    {
        var nodes = compound.Nodes;
        var seen = new bool[nodes.Count];
        var held = new bool[compound.Instances.Count];
        var open = new Stack<(int Node, int Parent)>();
        open.Push((1, 0));
        while (open.Count > 0)
        {
            var (number, parent) = open.Pop();
            var node = nodes[number];
            if (seen[number] || U32(node, 0x78) != parent || (node[0x74] & ~1) != 0)
                throw new ImportException("the search tree is not one this writer knows");
            seen[number] = true;
            int used = Used(node);
            if (used == 0 || Enumerable.Range(used, 4 - used).Any(slot => !IsEmpty(node, slot)))
                throw new ImportException("the search tree is not one this writer knows");
            for (int slot = 0; slot < used; slot++)
            {
                uint value = U32(node, 0x60 + 4 * slot);
                if (IsLeaf(node))
                {
                    if (value >= held.Length || held[value] || LeafOf(compound.Instances[(int)value]) != number)
                        throw new ImportException("the search tree does not match the instances");
                    held[value] = true;
                }
                else if (value <= number || value >= nodes.Count)
                {
                    throw new ImportException("the search tree is not one this writer knows");
                }
                else
                {
                    open.Push(((int)value, number));
                }
            }
        }
        if (held.Contains(false)) throw new ImportException("an instance is not in the search tree");
    }

    // ---- Reading ----

    /// <summary>A placement's bodies, none when the file has no collision for it.</summary>
    public IReadOnlyList<Body> BodiesOf(ulong hash)
    {
        if (!_rowOf.TryGetValue(hash, out int row)) return [];
        uint first = U32(_rows[row], 0), last = U32(_rows[row], 4);
        if (first == NoIndex) return [];
        var found = new List<Body>();
        for (uint body = first; body <= last; body++)
        {
            var (c, i) = _placed[(int)body];
            var compound = _compounds[c];
            var node = compound.Nodes[LeafOf(compound.Instances[i])];
            int slot = Enumerable.Range(0, Used(node)).First(slot => U32(node, 0x60 + 4 * slot) == i);
            var (min, max) = Box(node, slot);
            found.Add(new Body((byte[])_bodies[(int)body].Clone(), c, (byte[])compound.Instances[i].Clone(),
                compound.Shapes[i], min, max));
        }
        return found;
    }

    /// <summary>Whether the placement's row says more than its hash, as the rows of a placement group do.</summary>
    public bool Grouped(ulong hash) => _rowOf.TryGetValue(hash, out int row)
        && _rows[row].AsSpan(0x14).ContainsAnyExcept((byte)0);

    // ---- Adding ----

    /// <summary>
    /// Gives a new placement bodies, each made like one this file already has: the same shape, material, and filter,
    /// at a transform of its own. Nothing is changed when it cannot all be done.
    /// </summary>
    public void Add(ulong hash, uint srtHash, IReadOnlyList<NewBody> added)
    {
        if (hash == 0 || _rowOf.ContainsKey(hash))
            throw new ImportException($"the file already has a placement 0x{hash:x16}");
        if (added.Count == 0) throw new ImportException("there is no body to copy");
        if (_rows.Count >= 0xFFFF || _bodies.Count + added.Count >= MostBodies)
            throw new ImportException("the file has no room for another body");
        foreach (var group in added.GroupBy(body => body.Like.Compound))
        {
            var compound = _compounds[group.Key];
            int count = compound.Instances.Count + group.Count();
            if (count > 0xFFFF) throw new ImportException("a compound has no room for another instance");
            // A hit is named by a number of 32 bits, shared by the compound and the shape inside it.
            if (Bits(count) > Bits(compound.Instances.Count) && Bits(count) + compound.Shapes
                    .Concat(group.Select(body => body.Like.Shape)).Distinct().Max(shape => ShapeBits(compound, shape, 0)) > 31)
                throw new ImportException("a compound has no room to name another instance");
            if (group.Any(body => !compound.Shapes.Contains(body.Like.Shape)
                    && !compound.Imported.Contains(body.Like.Shape)))
                throw new ImportException("the shape to copy is not in this compound");
            ulong keys = compound.Keys;
            foreach (var body in group) keys += KeyCount(compound, body.Like.Shape);
            if (keys > uint.MaxValue) throw new ImportException("a compound has no room for another instance");
        }
        foreach (var body in added)
        {
            if (!body.Quat.Concat(body.Position).Concat(body.Scale).All(double.IsFinite)
                || !body.Min.Concat(body.Max).All(float.IsFinite))
                throw new ImportException("a new body has a transform that is not a number");
        }

        int row = _rows.Count;
        int first = _bodies.Count;
        var record = new byte[RowSize];
        Put(record, 0, (uint)first);
        Put(record, 4, (uint)(first + added.Count - 1));
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(8), hash);
        Put(record, 0x10, srtHash);
        _rows.Add(record);
        _rowOf.Add(hash, row);
        foreach (var body in added)
        {
            var compound = _compounds[body.Like.Compound];
            int number = _bodies.Count, instance = compound.Instances.Count;

            var item = (byte[])body.Like.Record.Clone();
            Put(item, 0, (uint)number);
            BinaryPrimitives.WriteUInt16LittleEndian(item.AsSpan(8), (ushort)row);
            BinaryPrimitives.WriteUInt16LittleEndian(item.AsSpan(0x0A), (ushort)instance);
            _bodies.Add(item);
            _placed.Add((body.Like.Compound, instance));

            var placed = (byte[])body.Like.Instance.Clone();
            Write(placed, 0, body.Quat);
            Write(placed, 0x10, body.Position);
            Write(placed, 0x20, body.Scale);
            int flags = placed[0x1C] & ~(HasTranslation | HasRotation | HasScale);
            if (Enumerable.Range(0, 3).Any(i => Bin.F32(placed, 0x10 + 4 * i) != 0)) flags |= HasTranslation;
            if (Enumerable.Range(0, 3).Any(i => Math.Abs(Bin.F32(placed, 4 * i)) > 1e-6f)) flags |= HasRotation;
            if (Enumerable.Range(0, 3).Any(i => Bin.F32(placed, 0x20 + 4 * i) != 1)) flags |= HasScale;
            placed[0x1C] = (byte)flags;
            BinaryPrimitives.WriteUInt16LittleEndian(placed.AsSpan(0x2C), (ushort)number);
            compound.Keys += KeyCount(compound, body.Like.Shape);
            compound.Instances.Add(placed);
            compound.Shapes.Add(body.Like.Shape);
            Insert(compound, instance, body.Min, body.Max);
            compound.Grown = true;
        }
    }

    // ---- Sinking ----

    /// <summary>
    /// Moves every body in the file <paramref name="depth"/> metres down, out of the player's reach, so that none of
    /// the file's collision is left where it was. Every box of the search tree moves by the same distance, so the tree
    /// still holds each instance where it now is. Bodies added afterwards stand where they are put.
    /// </summary>
    /// <param name="keep">Placements whose bodies stay where they are, such as the trigger of an exit.</param>
    public void Sink(float depth, IReadOnlySet<ulong>? keep = null)
    {
        if (!float.IsFinite(depth) || depth <= 0) throw new ArgumentOutOfRangeException(nameof(depth));
        if (keep is { Count: > 0 })
        {
            SinkExcept(depth, keep);
            return;
        }
        foreach (var compound in _compounds)
        {
            foreach (var instance in compound.Instances)
            {
                BinaryPrimitives.WriteSingleLittleEndian(instance.AsSpan(0x14), Bin.F32(instance, 0x14) - depth);
                instance[0x1C] |= HasTranslation;
            }
            foreach (var node in compound.Nodes)
            {
                for (int slot = 0; slot < Used(node); slot++)
                {
                    foreach (int at in new[] { 0x20 + 4 * slot, 0x30 + 4 * slot })
                        BinaryPrimitives.WriteSingleLittleEndian(node.AsSpan(at), Bin.F32(node, at) - depth);
                }
            }
            compound.Grown = true;
        }
    }

    /// <summary>
    /// Sinks every body but those of <paramref name="keep"/>: each sunk instance and its box in its leaf move down,
    /// then every inner node's boxes are made again from the nodes under it, from the deepest up (a node's number is
    /// always above its parent's).
    /// </summary>
    void SinkExcept(float depth, IReadOnlySet<ulong> keep)
    {
        var kept = new HashSet<(int Compound, int Instance)>();
        foreach (var row in _rows)
        {
            uint first = U32(row, 0), last = U32(row, 4);
            if (first == NoIndex || !keep.Contains(Bin.U64(row, 8))) continue;
            for (uint body = first; body <= last; body++) kept.Add(_placed[(int)body]);
        }
        for (int c = 0; c < _compounds.Count; c++)
        {
            var compound = _compounds[c];
            for (int i = 0; i < compound.Instances.Count; i++)
            {
                if (kept.Contains((c, i))) continue;
                var instance = compound.Instances[i];
                BinaryPrimitives.WriteSingleLittleEndian(instance.AsSpan(0x14), Bin.F32(instance, 0x14) - depth);
                instance[0x1C] |= HasTranslation;
                var leaf = compound.Nodes[LeafOf(instance)];
                int slot = Enumerable.Range(0, Used(leaf)).First(slot => U32(leaf, 0x60 + 4 * slot) == i);
                foreach (int at in new[] { 0x20 + 4 * slot, 0x30 + 4 * slot })
                    BinaryPrimitives.WriteSingleLittleEndian(leaf.AsSpan(at), Bin.F32(leaf, at) - depth);
            }
            for (int node = compound.Nodes.Count - 1; node >= 1; node--)
                if (!IsLeaf(compound.Nodes[node]) && Used(compound.Nodes[node]) > 0) Refresh(compound, node);
            compound.Grown = true;
        }
    }

    /// <summary>How many shape keys a hit on this shape can be named by.</summary>
    uint KeyCount(Compound compound, long shape)
    {
        var data = _sections[compound.Section].AsSpan(compound.DataAt, compound.DataLength);
        return compound.Items.GetValueOrDefault(checked((int)shape)) switch
        {
            "hknpMeshShape" => 1u << Math.Min((int)data[(int)shape + 0x1C], 31),
            "hknpCompoundShape" => U32(data, (int)shape + 0x70),
            null => throw new ImportException("a compound instance places something that is not a shape"),
            _ => 1,
        };
    }

    int ShapeBits(Compound compound, long shape, int depth)
    {
        var data = _sections[compound.Section].AsSpan(compound.DataAt, compound.DataLength);
        int at = checked((int)shape);
        switch (compound.Items.GetValueOrDefault(at))
        {
            case "hknpMeshShape": return data[at + 0x1C];
            case "hknpCompoundShape":
                if (depth > 8) throw new ImportException("compounds are nested too deeply");
                int array = checked(at + 0x38 + (int)U32(data, at + 0x38)), count = checked((int)U32(data, at + 0x40));
                int inner = 0;
                for (int i = 0; i < count; i++)
                {
                    int field = array + i * InstanceSize + 0x30;
                    long child = checked(field + (long)Bin.U64(data, field));
                    inner = Math.Max(inner, ShapeBits(compound, child, depth + 1));
                }
                return data[at + 0x1C] + inner;
            default: return 0;
        }
    }

    // ---- The search tree: four boxes a node, each leading to a node or to an instance ----

    /// <summary>
    /// Puts an instance's box in the tree: in the leaf node whose boxes grow least, which is split in two when it is
    /// full. New nodes go at the end, so a node's number stays above its parent's.
    /// </summary>
    static void Insert(Compound compound, int instance, float[] min, float[] max)
    {
        var nodes = compound.Nodes;
        var path = new List<int> { 1 };
        while (!IsLeaf(nodes[path[^1]]))
        {
            var node = nodes[path[^1]];
            int best = Enumerable.Range(0, Used(node))
                .Select(slot => (Slot: slot, Box: Box(node, slot)))
                .Select(lane => (lane.Slot, Area: Area(lane.Box.Min, lane.Box.Max),
                    Joined: Area(Low(lane.Box.Min, min), High(lane.Box.Max, max))))
                .OrderBy(lane => lane.Joined - lane.Area).ThenBy(lane => lane.Area).ThenBy(lane => lane.Slot)
                .First().Slot;
            path.Add((int)U32(node, 0x60 + 4 * best));
        }
        int leaf = path[^1];
        var target = nodes[leaf];
        int used = Used(target);
        if (used < 4)
        {
            SetLane(target, used, min, max, (uint)instance);
            Name(compound, leaf);
        }
        else
        {
            // Five boxes: sorted along the axis their middles spread most on, three stay together and two leave.
            var all = Enumerable.Range(0, 4).Select(slot => (Box: Box(target, slot), Value: U32(target, 0x60 + 4 * slot)))
                .Append((Box: (Min: min, Max: max), Value: (uint)instance)).ToList();
            int axis = Enumerable.Range(0, 3).OrderByDescending(axis =>
                all.Max(item => item.Box.Min[axis] + item.Box.Max[axis])
                - all.Min(item => item.Box.Min[axis] + item.Box.Max[axis])).First();
            all = [.. all.OrderBy(item => item.Box.Min[axis] + item.Box.Max[axis]).ThenBy(item => item.Value)];
            var near = all.Take(3).ToList();
            var far = all.Skip(3).ToList();
            int parent = path.Count > 1 ? path[^2] : 0;
            if (parent != 0 && Used(nodes[parent]) < 4)
            {
                // The parent takes the second half as another leaf node.
                Fill(target, near);
                int added = Add(compound, parent, far);
                int slot = Used(nodes[parent]);
                SetLane(nodes[parent], slot, min, max, (uint)added);
                Name(compound, leaf);
                Name(compound, added);
            }
            else
            {
                // The node itself becomes the parent of both halves.
                int one = Add(compound, leaf, near), two = Add(compound, leaf, far);
                target[0x74] = 0;
                for (int slot = 0; slot < 4; slot++) ClearLane(target, slot, 0);
                SetLane(target, 0, min, max, (uint)one);
                SetLane(target, 1, min, max, (uint)two);
                Name(compound, one);
                Name(compound, two);
                path.Add(one);
                Refresh(compound, two);
            }
        }
        // Boxes, heights, and leaf counts, from the changed nodes up to the root.
        if (path[^1] != leaf)
        {
            Refresh(compound, path[^1]);
            path.RemoveAt(path.Count - 1);
        }
        for (int i = path.Count - 1; i >= 0; i--) Refresh(compound, path[i]);

        static void Fill(byte[] node, List<((float[] Min, float[] Max) Box, uint Value)> items)
        {
            for (int slot = 0; slot < 4; slot++) ClearLane(node, slot, NoIndex);
            for (int slot = 0; slot < items.Count; slot++)
                SetLane(node, slot, items[slot].Box.Min, items[slot].Box.Max, items[slot].Value);
        }

        static int Add(Compound compound, int parent, List<((float[] Min, float[] Max) Box, uint Value)> items)
        {
            var node = new byte[NodeSize];
            node[0x74] = 1;
            node[0x75] = 1;
            Put(node, 0x78, (uint)parent);
            Put(node, 0x7C, (uint)items.Count);
            Fill(node, items);
            compound.Nodes.Add(node);
            return compound.Nodes.Count - 1;
        }

        static void Name(Compound compound, int leaf)
        {
            var node = compound.Nodes[leaf];
            for (int slot = 0; slot < Used(node); slot++)
            {
                var item = compound.Instances[(int)U32(node, 0x60 + 4 * slot)];
                item[0x1D] = (byte)leaf;
                item[0x1E] = (byte)(leaf >> 8);
                item[0x1F] = (byte)(leaf >> 16);
            }
        }
    }

    /// <summary>Makes a node's boxes hold the nodes under it, and its height and leaf count agree with them.</summary>
    static void Refresh(Compound compound, int number)
    {
        var node = compound.Nodes[number];
        int used = Used(node), height = 1;
        uint leaves = (uint)used;
        if (!IsLeaf(node))
        {
            height = 0;
            leaves = 0;
            for (int slot = 0; slot < used; slot++)
            {
                uint value = U32(node, 0x60 + 4 * slot);
                var child = compound.Nodes[(int)value];
                var (min, max) = Union(child);
                SetLane(node, slot, min, max, value);
                height = Math.Max(height, child[0x75]);
                leaves += U32(child, 0x7C);
            }
            height++;
        }
        if (height > byte.MaxValue) throw new ImportException("the search tree is too deep");
        node[0x75] = (byte)height;
        Put(node, 0x7C, leaves);
    }

    static bool IsLeaf(byte[] node) => (node[0x74] & 1) != 0;

    static int LeafOf(byte[] instance) => instance[0x1D] | (instance[0x1E] << 8) | (instance[0x1F] << 16);

    static (float[] Min, float[] Max) Box(byte[] node, int slot) => (
        [Bin.F32(node, 4 * slot), Bin.F32(node, 0x20 + 4 * slot), Bin.F32(node, 0x40 + 4 * slot)],
        [Bin.F32(node, 0x10 + 4 * slot), Bin.F32(node, 0x30 + 4 * slot), Bin.F32(node, 0x50 + 4 * slot)]);

    /// <summary>An unused box is inside out.</summary>
    static bool IsEmpty(byte[] node, int slot)
    {
        var (min, max) = Box(node, slot);
        return min[0] > max[0] || min[1] > max[1] || min[2] > max[2];
    }

    /// <summary>A node's used boxes come first.</summary>
    static int Used(byte[] node)
    {
        int used = 0;
        while (used < 4 && !IsEmpty(node, used)) used++;
        return used;
    }

    static void SetLane(byte[] node, int slot, float[] min, float[] max, uint value)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(node.AsSpan(axis * 0x20 + 4 * slot), min[axis]);
            BinaryPrimitives.WriteSingleLittleEndian(node.AsSpan(0x10 + axis * 0x20 + 4 * slot), max[axis]);
        }
        Put(node, 0x60 + 4 * slot, value);
    }

    static void ClearLane(byte[] node, int slot, uint value) =>
        SetLane(node, slot, [Far, Far, Far], [-Far, -Far, -Far], value);

    static (float[] Min, float[] Max) Union(byte[] node)
    {
        var (min, max) = Box(node, 0);
        for (int slot = 1; slot < Used(node); slot++)
        {
            var (low, high) = Box(node, slot);
            min = Low(min, low);
            max = High(max, high);
        }
        return (min, max);
    }

    static float[] Low(float[] a, float[] b) => [Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Min(a[2], b[2])];

    static float[] High(float[] a, float[] b) => [Math.Max(a[0], b[0]), Math.Max(a[1], b[1]), Math.Max(a[2], b[2])];

    static double Area(float[] min, float[] max)
    {
        double x = (double)max[0] - min[0], y = (double)max[1] - min[1], z = (double)max[2] - min[2];
        return x * y + y * z + z * x;
    }

    // ---- Writing ----

    public byte[] Write()
    {
        var sections = new List<byte[]>(_sections)
        {
            [0] = Join(_rows, Aligned((long)RowSize * _rows.Count)),
            [3] = Join(_bodies, Aligned((long)BodySize * _bodies.Count)),
        };
        (sections[1], sections[2]) = Lookup();
        foreach (var compound in _compounds.Where(compound => compound.Grown))
            sections[compound.Section] = Rebuild(compound);

        var head = (byte[])_head.Clone();
        WriteWater(sections, head);
        long at = head.Length;
        for (int i = 0; i < sections.Count; i++)
        {
            Put(head, OffsetsAt + 4 * i, checked((uint)at));
            at += sections[i].Length;
            Put(head, SizesAt + 4 * (i + 1), (uint)sections[i].Length);
        }
        Put(head, OffsetsAt + 4 * sections.Count, checked((uint)at));
        int firstKind = _bodies.Count(body => body[4] == 0);
        Put(head, CountsAt, (uint)firstKind);
        Put(head, CountsAt + 4, (uint)(_bodies.Count - firstKind));
        Put(head, CountsAt + 16, (uint)_rows.Count);
        Put(head, CountsAt + 20, (uint)_bodies.Count);

        var output = new byte[at];
        head.CopyTo(output, 0);
        long next = head.Length;
        foreach (var section in sections)
        {
            section.CopyTo(output, next);
            next += section.Length;
        }
        return output;
    }

    /// <summary>
    /// The table that finds an actor's row by its hash: twice as many places as rows, each hash at its remainder or
    /// the next free place after it, and the row's number at the same place of a second list.
    /// </summary>
    (byte[] Keys, byte[] Values) Lookup()
    {
        int places = 2 * _rows.Count;
        var keys = new ulong[places];
        var values = new byte[Aligned(2L * places)];
        for (int row = 0; row < _rows.Count; row++)
        {
            ulong hash = Bin.U64(_rows[row], 8);
            int place = (int)(hash % (ulong)places);
            while (keys[place] != 0) place = (place + 1) % places;
            keys[place] = hash;
            BinaryPrimitives.WriteUInt16LittleEndian(values.AsSpan(2 * place), (ushort)row);
        }
        var bytes = new byte[8 * places];
        for (int i = 0; i < places; i++) BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(8 * i), keys[i]);
        return (bytes, values);
    }

    /// <summary>
    /// A compound's tagfile with room made after its instances and after its nodes. Everything in the data refers to
    /// other places by the distance to them, and only the compound and its instances refer past those two places.
    /// </summary>
    byte[] Rebuild(Compound compound)
    {
        byte[] section = _sections[compound.Section];
        var data = section.AsSpan(compound.DataAt, compound.DataLength);
        int oldNodes = compound.NodeStart;
        int oldEnd = oldNodes + compound.NodesBefore * NodeSize;
        int moreInstances = (compound.Instances.Count - compound.InstancesBefore) * InstanceSize;
        int moreNodes = (compound.Nodes.Count - compound.NodesBefore) * NodeSize;
        int nodeStart = oldNodes + moreInstances;
        long Now(long old) => old < oldNodes ? old : old < oldEnd ? old + moreInstances
            : old + moreInstances + moreNodes;

        var grown = new byte[data.Length + moreInstances + moreNodes];
        data[..compound.InstanceStart].CopyTo(grown);
        data[oldEnd..].CopyTo(grown.AsSpan((int)Now(oldEnd)));
        for (int i = 0; i < compound.Instances.Count; i++)
        {
            int at = compound.InstanceStart + i * InstanceSize;
            compound.Instances[i].CopyTo(grown, at);
            BinaryPrimitives.WriteUInt64LittleEndian(grown.AsSpan(at + 0x30), (ulong)(Now(compound.Shapes[i]) - (at + 0x30)));
        }
        for (int i = 0; i < compound.Nodes.Count; i++) compound.Nodes[i].CopyTo(grown, nodeStart + i * NodeSize);

        int c = compound.At;
        var (min, max) = Union(compound.Nodes[1]);
        Put(grown, c + 0x1C, (uint)Bits(compound.Instances.Count));
        Put(grown, c + 0x40, (uint)compound.Instances.Count);
        Put(grown, c + 0x4C, (uint)compound.Instances.Count);
        Put(grown, c + 0x50, (uint)(nodeStart - (c + 0x50)));
        Put(grown, c + 0x58, (uint)compound.Nodes.Count);
        Put(grown, c + 0x70, compound.Keys);
        // The compound's own box: its highest corner, then the low corner's z, x, and y.
        float[] box = [max[0], max[1], max[2], min[2], min[0], min[1]];
        for (int i = 0; i < box.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(grown.AsSpan(c + 0x78 + 4 * i), box[i]);
        // A radius kept in the top half of a float. It is only ever raised, to at least half the box's diagonal.
        double half = 0.5 * Math.Sqrt(Enumerable.Range(0, 3).Sum(i => Math.Pow((double)max[i] - min[i], 2)));
        uint bits = BitConverter.SingleToUInt32Bits((float)half);
        uint needed = (bits >> 16) + ((bits & 0xFFFF) != 0 ? 1u : 0u);
        if (needed > Bin.U16(grown, c + 0x76))
            BinaryPrimitives.WriteUInt16LittleEndian(grown.AsSpan(c + 0x76), checked((ushort)needed));

        var suffix = section.AsSpan((compound.DataAt + compound.DataLength)..compound.TagLength).ToArray();
        var index = BakedCollisionMove.Chunks(suffix, 0, suffix.Length)["INDX"];
        var items = BakedCollisionMove.Chunks(suffix, index.Start, index.End)["ITEM"];
        for (int item = items.Start, number = 0; item + 12 <= items.End; item += 12, number++)
        {
            Put(suffix, item + 4, checked((uint)Now(U32(suffix, item + 4))));
            if (number == 2) Put(suffix, item + 8, (uint)compound.Instances.Count);
            if (number == 3) Put(suffix, item + 8, (uint)compound.Nodes.Count);
        }

        int size = compound.DataAt + grown.Length + suffix.Length;
        var output = new byte[Aligned(size)];
        section.AsSpan(0, compound.DataAt).CopyTo(output);
        grown.CopyTo(output, compound.DataAt);
        suffix.CopyTo(output, compound.DataAt + grown.Length);
        ChunkLength(output, 0, size);
        ChunkLength(output, compound.DataAt - 8, 8 + grown.Length);
        return output;
    }

    // ---- Bytes ----

    static byte[] Join(List<byte[]> records, long length)
    {
        var joined = new byte[length];
        for (int i = 0; i < records.Count; i++) records[i].CopyTo(joined, i * records[i].Length);
        return joined;
    }

    static long Aligned(long length) => (length + 15) / 16 * 16;

    static int Bits(int count) => 32 - BitOperations.LeadingZeroCount((uint)count);

    static uint U32(ReadOnlySpan<byte> data, int at) => Bin.U32(data, at);

    static void Put(byte[] data, int at, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);

    static void Write(byte[] data, int at, double[] values)
    {
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 4 * i), (float)values[i]);
    }
}
