using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>Where a placement stands: its <c>Translate</c>, <c>Rotate</c> (radians), and <c>Scale</c>.</summary>
public sealed record CollisionPose(double[] Translate, double[] Rotate, double[] Scale)
{
    public static CollisionPose Of(ActorPlacement actor) => new(
        [actor.X, actor.Y, actor.Z], [actor.Rx, actor.Ry, actor.Rz], [actor.Sx, actor.Sy, actor.Sz]);
}

/// <summary>A moved placement whose map file has collision baked for it.</summary>
/// <param name="Bank">The placement's file, such as <c>Banc/Market/Market_Child_Dynamic.bcett.byml.zs</c>.</param>
public sealed record CollisionMove(string Bank, ulong Hash, string Name, CollisionPose From, CollisionPose To);

/// <param name="Files">Changed collision files, by their path in the game's RomFS.</param>
/// <param name="Moved">The moves that are in <paramref name="Files"/>.</param>
/// <param name="Failed">The moves left out, each with the reason.</param>
public sealed record MovedCollision(IReadOnlyList<(string Path, byte[] Data)> Files, IReadOnlyList<CollisionMove> Moved,
    IReadOnlyList<(CollisionMove Move, string Why)> Failed);

/// <summary>
/// Moves the baked static collision of placements: the instance transforms of the compound shapes in a map's
/// <c>.bphsc</c> files, and the boxes of the compound's search tree. The shapes themselves are not changed, and a
/// file keeps its length. <c>docs/formats/collision.md</c>, "Static compound bakes", has the layout.
/// </summary>
/// <remarks>
/// The layout was documented by ToxicToucan in oot-texture-tool (GPL-3.0). No code of that program is here.
/// </remarks>
public static class BakedCollisionMove
{
    const int ActorRow = 0x20, BodyRow = 0x14, InstanceSize = 0x40, NodeSize = 128;
    const uint NoIndex = uint.MaxValue;
    const string TreeNode = "hkcdSimdTreeNamespace::Node";

    /// <summary>
    /// The map files changed so that each moved actor's collision stands where the actor does. An actor is changed in
    /// every file that holds it, or in none.
    /// </summary>
    public static MovedCollision Build(DumpFolder dump, IEnumerable<CollisionMove> moves)
    {
        var (files, done, failed) = Apply(dump, moves);
        return new MovedCollision([.. files.Select(file => (file.Key, dump.Pack(file.Key, file.Value)))], done, failed);
    }

    /// <summary>As <see cref="Build"/>, with each changed file still unpacked.</summary>
    internal static (SortedDictionary<string, byte[]> Files, List<CollisionMove> Moved,
        List<(CollisionMove Move, string Why)> Failed) Apply(DumpFolder dump, IEnumerable<CollisionMove> moves)
    {
        var current = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var changed = new SortedSet<string>(StringComparer.Ordinal);
        var tables = new Dictionary<string, HashSet<ulong>>(StringComparer.Ordinal);
        var done = new List<CollisionMove>();
        var failed = new List<(CollisionMove Move, string Why)>();
        foreach (var move in moves.OrderBy(move => move.Bank, StringComparer.Ordinal).ThenBy(move => move.Hash))
        {
            var staged = new List<(string Path, byte[] Data)>();
            string file = "";
            try
            {
                // The static and dynamic files of a map share these, so each starts from what an earlier move left.
                foreach (string path in BakedCollision.Files(dump, move.Bank))
                {
                    file = path;
                    if (!current.TryGetValue(path, out var data))
                    {
                        if (!tables.TryGetValue(path, out var held))
                        {
                            data = dump.Read(path);
                            tables[path] = held = BakedCollision.Solid(data);
                            if (!held.Contains(move.Hash)) continue;
                            current[path] = data;
                        }
                        else if (!held.Contains(move.Hash)) continue;
                        else current[path] = data = dump.Read(path);
                    }
                    if (Move(data, move.Hash, move.From, move.To) is { } moved) staged.Add((path, moved));
                }
            }
            catch (ImportException exc)
            {
                failed.Add((move, $"{file}: {exc.Message}"));
                continue;
            }
            if (staged.Count == 0)
            {
                failed.Add((move, "no collision file of its map holds it"));
                continue;
            }
            foreach (var (path, data) in staged)
            {
                current[path] = data;
                changed.Add(path);
            }
            done.Add(move);
        }
        var result = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string path in changed) result.Add(path, current[path]);
        return (result, done, failed);
    }

    internal sealed record Instance(int Offset, int Index, double[] Quat, double[] Position, double[] Scale, ulong Shape,
        Tree? Tree, bool HasTrees);

    internal sealed record Tree(int Start, int Count);

    sealed record Lane(int Node, int Slot, double[] Min, double[] Max);

    /// <summary>
    /// The file with one placement's collision moved from <paramref name="from"/> to <paramref name="to"/>, or null
    /// when the file has no body for it.
    /// </summary>
    /// <exception cref="ImportException">The file is not laid out as this reader knows, so nothing is changed.</exception>
    public static byte[]? Move(byte[] raw, ulong hash, CollisionPose from, CollisionPose to)
    {
        try
        {
            return Patch(raw, hash, from, to);
        }
        catch (Exception exc) when (exc is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new ImportException("the collision file names data outside itself", exc);
        }
    }

    static byte[]? Patch(byte[] raw, ulong hash, CollisionPose from, CollisionPose to)
    {
        if (raw.Length < 0x24 || !raw.AsSpan(0, 5).SequenceEqual("Phive"u8))
            throw new ImportException("not a Phive file");
        long actorAt = U32(raw, 0x10), actorEnd = U32(raw, 0x14), bodyAt = U32(raw, 0x1C), bodyEnd = U32(raw, 0x20);
        if (actorAt > actorEnd || actorEnd > raw.Length || bodyAt > bodyEnd || bodyEnd > raw.Length)
            throw new ImportException("the actor or body table is outside the file");

        var rows = new List<(uint First, uint Last)>();
        for (long at = actorAt; at + ActorRow <= actorEnd; at += ActorRow)
            if (Bin.U64(raw, (int)at + 8) == hash) rows.Add((U32(raw, (int)at), U32(raw, (int)at + 4)));
        if (rows.Count == 0) return null;
        if (rows.Count != 1) throw new ImportException($"placement 0x{hash:x16} is in the actor table more than once");
        var (first, last) = rows[0];
        if (first == NoIndex) return null;
        long bodies = (bodyEnd - bodyAt) / BodyRow;
        if (last < first || last >= bodies) throw new ImportException("the placement's bodies are outside the body table");

        var compounds = Compounds(raw);
        if (compounds.Count == 0) throw new ImportException("the file has no compound shape that this reader knows");
        var chosen = new Dictionary<int, Instance>();
        for (long body = first; body <= last; body++)
        {
            int index = Bin.U16(raw, (int)(bodyAt + body * BodyRow) + 0x0A);
            var instance = Pick(compounds, index, from.Translate);
            chosen.TryAdd(instance.Offset, instance);
        }

        var output = (byte[])raw.Clone();
        var allowed = new HashSet<int>();
        var refits = new Dictionary<Tree, List<(int Index, double[] Old, double[] New, double[] Position)>>();
        foreach (var instance in chosen.Values.OrderBy(item => item.Offset))
        {
            double[] before = Matrix(instance.Position, instance.Quat, instance.Scale);
            var (position, quat, scale) = Moved(instance, from, to);
            double[] after = Matrix(position, quat, scale);
            Write(output, instance.Offset, quat, allowed);
            Write(output, instance.Offset + 0x10, position, allowed);
            Write(output, instance.Offset + 0x20, scale, allowed);
            if (instance.Tree is null)
            {
                if (instance.HasTrees) throw new ImportException("the search tree cannot be matched to the instances");
                continue;
            }
            if (!refits.TryGetValue(instance.Tree, out var list)) refits.Add(instance.Tree, list = []);
            list.Add((instance.Index, before, after, instance.Position));
        }
        foreach (var (tree, updates) in refits) Refit(output, tree, updates, allowed);
        for (int i = 0; i < raw.Length; i++)
            if (raw[i] != output[i] && !allowed.Contains(i))
                throw new ImportException("a byte outside the instance transforms and tree boxes would change");
        return output;
    }

    // ---- Havok tagfiles ----

    /// <summary>The instances of every compound shape in the file's tagfiles of the SDK the game uses.</summary>
    static List<List<Instance>> Compounds(byte[] raw)
    {
        var roots = new List<(int At, List<Tree> Trees)>();
        int start = 0;
        while (true)
        {
            int at = raw.AsSpan(start).IndexOf("TAG0"u8);
            if (at < 0) break;
            at += start;
            if (at < 4)
            {
                start = at + 4;
                continue;
            }
            int size = (int)(BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(at - 4)) & 0x3FFFFFFF);
            int chunk = at - 4;
            long end = (long)chunk + size;
            if (size < 16 || end > raw.Length)
            {
                start = at + 4;
                continue;
            }
            try
            {
                var tags = Chunks(raw, at + 4, (int)end);
                if (!tags.TryGetValue("SDKV", out var sdk) || !tags.TryGetValue("DATA", out var data)
                    || !tags.TryGetValue("TYPE", out var types) || !tags.TryGetValue("INDX", out var index))
                    throw new ImportException("an incomplete tagfile");
                if (!raw.AsSpan(sdk.Start, sdk.End - sdk.Start).SequenceEqual("20250200"u8))
                {
                    start = (int)end;
                    continue;
                }
                var names = TypeNames(raw, Chunks(raw, types.Start, types.End));
                if (!Chunks(raw, index.Start, index.End).TryGetValue("ITEM", out var items))
                    throw new ImportException("a tagfile with no items");
                var parsed = new List<(string Name, int At, int Count)>();
                for (int item = items.Start; item + 12 <= items.End; item += 12)
                {
                    int kind = (int)(U32(raw, item) & 0xFFFFFF);
                    parsed.Add((kind > 0 && kind < names.Count ? names[kind] : "",
                        checked(data.Start + (int)U32(raw, item + 4)), checked((int)U32(raw, item + 8))));
                }
                if (parsed.Count > 1 && parsed[1].Name == "hknpCompoundShape")
                {
                    var trees = parsed.Where(item => item.Name == TreeNode
                            || item.Name.StartsWith(TreeNode + "<", StringComparison.Ordinal))
                        .Select(item => new Tree(item.At, item.Count)).ToList();
                    roots.Add((parsed[1].At, trees));
                }
                start = (int)end;
            }
            catch (Exception exc) when (exc is ImportException or ArgumentOutOfRangeException
                or IndexOutOfRangeException or OverflowException)
            {
                // The letters can turn up inside other data.
                start = at + 4;
            }
        }
        // A compound that cannot be read stops the move, so none of these is skipped.
        return [.. roots.Select(root => Instances(raw, root.At, root.Trees))];
    }

    /// <summary>The chunks between two offsets, by their kind: where each one's contents start and end.</summary>
    internal static Dictionary<string, (int Start, int End)> Chunks(byte[] raw, int start, int end)
    {
        var found = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        int offset = start;
        while (offset + 8 <= end)
        {
            int size = (int)(BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(offset)) & 0x3FFFFFFF);
            if (size < 8 || size > end - offset) throw new ImportException("a Havok chunk has a length that does not fit");
            found[Encoding.ASCII.GetString(raw, offset + 4, 4)] = (offset + 8, offset + size);
            offset += size;
        }
        if (end - offset > 7) throw new ImportException("a Havok chunk has a length that does not fit");
        return found;
    }

    internal static List<string> TypeNames(byte[] raw, Dictionary<string, (int Start, int End)> types)
    {
        if (!types.TryGetValue("TST1", out var text) || !types.TryGetValue("TNA1", out var list))
            throw new ImportException("a tagfile with no type names");
        var strings = Encoding.ASCII.GetString(raw, text.Start, text.End - text.Start).Split('\0');
        var (at, end) = list;

        int Next()
        {
            if (at >= end) throw new ImportException("the Havok type list ends early");
            int head = raw[at++];
            int extra = 0;
            while (extra < 5 && (head & (0x80 >> extra)) != 0) extra++;
            if (extra >= 5) throw new ImportException("a Havok type index this reader does not know");
            int value = head & (0x7F >> extra);
            for (int i = 0; i < extra; i++)
            {
                if (at >= end) throw new ImportException("the Havok type list ends early");
                value = checked((value << 8) | raw[at++]);
            }
            return value;
        }

        var names = new List<string> { "" };
        int count = Next();
        for (int i = 1; i < count; i++)
        {
            names.Add(strings[Next()]);
            for (int templates = Next(); templates > 0; templates--)
            {
                Next();
                Next();
            }
        }
        return names;
    }

    static List<Instance> Instances(byte[] raw, int compound, List<Tree> trees)
    {
        if (compound < 0 || compound + 0x48 > raw.Length) throw new ImportException("a compound shape is outside the file");
        long array = compound + 0x38L + U32(raw, compound + 0x38);
        long count = U32(raw, compound + 0x40);
        if (count > 1_000_000 || array + count * InstanceSize > raw.Length)
            throw new ImportException("a compound's instances are outside the file");
        var tree = Bind((int)(array + count * InstanceSize), trees);
        var found = new List<Instance>();
        for (int index = 0; index < count; index++)
        {
            int at = (int)array + index * InstanceSize;
            double[] quat = Floats(raw, at, 4), position = Floats(raw, at + 0x10, 3), scale = Floats(raw, at + 0x20, 3);
            if (!quat.Concat(position).Concat(scale).All(double.IsFinite))
                throw new ImportException("a compound instance has a transform that is not a number");
            found.Add(new Instance(at, index, quat, position, scale, Bin.U64(raw, at + 0x30), tree, trees.Count > 0));
        }
        return found;
    }

    /// <summary>
    /// The tree whose nodes follow this compound's instances. The tagfile's other node arrays belong to single shapes.
    /// </summary>
    static Tree? Bind(int end, List<Tree> trees)
    {
        var exact = trees.Where(tree => tree.Start == end).ToArray();
        if (exact.Length > 1) throw new ImportException("more than one search tree starts after the instances");
        var near = exact.Length == 1 ? exact : trees.Where(tree => tree.Start > end && tree.Start - end <= 16).ToArray();
        if (near.Length != 1) return null;
        var (start, count) = near[0];
        // A count that runs into the next array stops there.
        foreach (var other in trees)
            if (other.Start > start && other.Start < start + (long)count * NodeSize) count = (other.Start - start) / NodeSize;
        if (count <= 0) throw new ImportException("the search tree is empty");
        return new Tree(start, count);
    }

    static Instance Pick(List<List<Instance>> compounds, int index, double[] near)
    {
        var hits = compounds.Where(list => index < list.Count && list[index].Shape != 0).Select(list => list[index])
            .ToList();
        if (hits.Count == 0) throw new ImportException($"body instance {index} has no shape in a compound");
        if (hits.Count == 1) return hits[0];
        var close = hits.Where(item => Close(item.Position, near, 0.01)).ToList();
        return close.Count == 1 ? close[0] : throw new ImportException(
            $"body instance {index} is in {hits.Count} compounds and the actor's position does not pick one");
    }

    // ---- Transforms ----

    internal static (double[] Position, double[] Quat, double[] Scale) Moved(Instance instance, CollisionPose from,
        CollisionPose to)
    {
        var numbers = from.Translate.Concat(from.Rotate).Concat(to.Translate).Concat(to.Rotate);
        var scales = from.Scale.Concat(to.Scale).Concat(instance.Scale);
        if (!numbers.Concat(scales).All(double.IsFinite)) throw new ImportException("a position is not a number");
        if (scales.Any(value => value <= 0)) throw new ImportException("a scale that is zero or negative is not moved");
        var turn = BindPose.Euler(from.Rotate[0], from.Rotate[1], from.Rotate[2]);
        var next = BindPose.Euler(to.Rotate[0], to.Rotate[1], to.Rotate[2]);
        // An instance standing where its actor does takes the new place as it is.
        if (Close(instance.Position, from.Translate, 1e-3) && Close(instance.Scale, from.Scale, 1e-4)
            && SameTurn(instance.Quat, [turn.X, turn.Y, turn.Z, turn.W]))
            return (to.Translate, [next.X, next.Y, next.Z, next.W], to.Scale);
        // One set apart from its actor keeps its place relative to it.
        double[] old = Matrix(from.Translate, [turn.X, turn.Y, turn.Z, turn.W], from.Scale);
        double[] now = Matrix(to.Translate, [next.X, next.Y, next.Z, next.W], to.Scale);
        var moved = BindPose.Decompose(BindPose.Multiply(BindPose.Multiply(now, BindPose.Invert(old)),
            Matrix(instance.Position, instance.Quat, instance.Scale)));
        return ([moved.Px, moved.Py, moved.Pz], [moved.Rx, moved.Ry, moved.Rz, moved.Rw],
            [moved.Sx, moved.Sy, moved.Sz]);
    }

    internal static double[] Matrix(double[] position, double[] quat, double[] scale) => BindPose.Trs(
        position[0], position[1], position[2], quat[0], quat[1], quat[2], quat[3], scale[0], scale[1], scale[2]);

    internal static bool Close(double[] a, double[] b, double within) => a.Zip(b).All(pair => Math.Abs(pair.First - pair.Second) <= within);

    internal static bool SameTurn(double[] a, double[] b)
    {
        double length = Math.Sqrt(a.Sum(value => value * value) * b.Sum(value => value * value));
        return length > 1e-8 && Math.Abs(a.Zip(b).Sum(pair => pair.First * pair.Second)) / length > 0.9999;
    }

    // ---- The compound's search tree: four boxes a node, each leading to a node or to an instance ----

    enum Kind { Empty, Leaf, Child }

    /// <param name="Flagged">The node's tail holds one leaf flag, rather than a 0 or 1 for each box.</param>
    /// <param name="Base">1 when a node is named by its index plus one.</param>
    sealed record Layout(Tree Tree, bool Flagged, int Base);

    static int NodeAt(Tree tree, int node) => tree.Start + node * NodeSize;

    static Layout Read(byte[] data, Tree tree)
    {
        if (tree.Count > 1_000_000 || tree.Start < 0 || tree.Start + (long)tree.Count * NodeSize > data.Length)
            throw new ImportException("the search tree is outside the file");
        bool flagged = Enumerable.Range(0, tree.Count).Any(node =>
            Enumerable.Range(0, 4).Any(word => U32(data, NodeAt(tree, node) + 0x70 + 4 * word) > 1));
        if (!flagged) return new Layout(tree, false, 0);
        int zero = 0, one = 0;
        for (int node = 1; node < tree.Count; node++)
        {
            uint parent = U32(data, NodeAt(tree, node) + 0x78);
            if (parent >= tree.Count) continue;
            for (int slot = 0; slot < 4; slot++)
            {
                uint named = U32(data, NodeAt(tree, (int)parent) + 0x60 + 4 * slot);
                if (named == node) zero++;
                if (named == node + 1) one++;
            }
        }
        return new Layout(tree, true, one > zero ? 1 : 0);
    }

    static (double[] Min, double[] Max) Box(byte[] data, int node, int slot) => (
        [Single(data, node + 0x00 + 4 * slot), Single(data, node + 0x20 + 4 * slot), Single(data, node + 0x40 + 4 * slot)],
        [Single(data, node + 0x10 + 4 * slot), Single(data, node + 0x30 + 4 * slot), Single(data, node + 0x50 + 4 * slot)]);

    static void WriteBox(byte[] data, int node, int slot, double[] min, double[] max, HashSet<int> allowed)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            WriteSingle(data, node + axis * 0x20 + 4 * slot, min[axis], allowed);
            WriteSingle(data, node + 0x10 + axis * 0x20 + 4 * slot, max[axis], allowed);
        }
    }

    static (Kind Kind, uint Value) LaneOf(byte[] data, Layout layout, int node, int slot)
    {
        int at = NodeAt(layout.Tree, node);
        var (min, max) = Box(data, at, slot);
        // An unused box is inside out.
        if (!min.Concat(max).All(double.IsFinite) || Enumerable.Range(0, 3).Any(axis => min[axis] > max[axis]))
            return (Kind.Empty, 0);
        uint value = U32(data, at + 0x60 + 4 * slot);
        if (layout.Flagged)
        {
            byte flags = data[at + 0x74];
            if ((flags & 0x2) != 0) return (Kind.Empty, 0);
            if ((flags & 0x1) != 0) return value == NoIndex ? (Kind.Empty, 0) : (Kind.Leaf, value);
        }
        else if (U32(data, at + 0x70 + 4 * slot) != 0)
        {
            return value == NoIndex ? (Kind.Empty, 0) : (Kind.Leaf, value);
        }
        if (value is 0 or NoIndex) return (Kind.Empty, 0);
        long child = (long)value - layout.Base;
        return child < 0 || child >= layout.Tree.Count ? (Kind.Empty, 0) : (Kind.Child, (uint)child);
    }

    /// <summary>The leaf boxes of one instance: those that name it, else the one tightest around where it was.</summary>
    static List<Lane> Leaves(byte[] data, Layout layout, int instance, double[] position)
    {
        var named = new List<Lane>();
        var around = new List<(Lane Lane, double Volume)>();
        for (int node = 0; node < layout.Tree.Count; node++)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                var (kind, value) = LaneOf(data, layout, node, slot);
                if (kind != Kind.Leaf) continue;
                var (min, max) = Box(data, NodeAt(layout.Tree, node), slot);
                var lane = new Lane(node, slot, min, max);
                if (value == instance) named.Add(lane);
                else if (Enumerable.Range(0, 3).All(axis => min[axis] - 1e-3 <= position[axis]
                    && position[axis] <= max[axis] + 1e-3))
                    around.Add((lane, Math.Abs((max[0] - min[0]) * (max[1] - min[1]) * (max[2] - min[2]))));
            }
        }
        if (named.Count > 0 || around.Count == 0) return named;
        double least = around.Min(item => item.Volume);
        var tightest = around.Where(item => item.Volume <= least + 1e-6).ToList();
        return tightest.Count == 1 ? [tightest[0].Lane] : [];
    }

    /// <summary>
    /// Moves each instance's leaf box with it, then makes every box above hold what is under it. Only box numbers are
    /// written.
    /// </summary>
    static void Refit(byte[] data, Tree tree, List<(int Index, double[] Old, double[] New, double[] Position)> updates,
        HashSet<int> allowed)
    {
        var layout = Read(data, tree);
        var parents = new Dictionary<int, (int Node, int Slot)>();
        for (int node = 0; node < tree.Count; node++)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                var (kind, child) = LaneOf(data, layout, node, slot);
                if (kind == Kind.Child && !parents.TryAdd((int)child, (node, slot)))
                    throw new ImportException("a node of the search tree has two parents");
            }
        }
        var dirty = new SortedSet<int>();
        foreach (var (index, old, now, position) in updates)
        {
            var leaves = Leaves(data, layout, index, position);
            if (leaves.Count == 0) throw new ImportException($"instance {index} has no box in the search tree");
            double[] delta = BindPose.Multiply(now, BindPose.Invert(old));
            foreach (var leaf in leaves)
            {
                // Only the root, which Havok keeps in one of the first two nodes, has nothing above it.
                if (parents.Count > 0 && leaf.Node > 1 && !parents.ContainsKey(leaf.Node))
                    throw new ImportException("a leaf of the search tree has no parent");
                var corners = (from x in new[] { leaf.Min[0], leaf.Max[0] }
                               from y in new[] { leaf.Min[1], leaf.Max[1] }
                               from z in new[] { leaf.Min[2], leaf.Max[2] }
                               select BindPose.Apply(delta, x, y, z)).ToArray();
                double[] min = [corners.Min(c => c.X), corners.Min(c => c.Y), corners.Min(c => c.Z)];
                double[] max = [corners.Max(c => c.X), corners.Max(c => c.Y), corners.Max(c => c.Z)];
                if (!min.Concat(max).All(double.IsFinite)) throw new ImportException("a moved box is not a number");
                WriteBox(data, NodeAt(tree, leaf.Node), leaf.Slot, min, max, allowed);
                dirty.Add(leaf.Node);
            }
        }
        for (int pass = 0; dirty.Count > 0; pass++)
        {
            if (pass > tree.Count) throw new ImportException("the search tree does not lead back to its root");
            var next = new SortedSet<int>();
            foreach (int node in dirty)
            {
                if (!parents.TryGetValue(node, out var parent)) continue;
                double[]? min = null, max = null;
                for (int slot = 0; slot < 4; slot++)
                {
                    if (LaneOf(data, layout, node, slot).Kind == Kind.Empty) continue;
                    var (low, high) = Box(data, NodeAt(tree, node), slot);
                    min = min is null ? low : [.. min.Zip(low, Math.Min)];
                    max = max is null ? high : [.. max.Zip(high, Math.Max)];
                }
                if (min is null || max is null) throw new ImportException("a node of the search tree has no box");
                WriteBox(data, NodeAt(tree, parent.Node), parent.Slot, min, max, allowed);
                next.Add(parent.Node);
            }
            dirty = next;
        }
    }

    // ---- Bytes ----

    static uint U32(byte[] data, int at) => Bin.U32(data, at);

    static double Single(byte[] data, int at) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at, 4));

    static double[] Floats(byte[] data, int at, int count) =>
        [.. Enumerable.Range(0, count).Select(i => Single(data, at + 4 * i))];

    static void WriteSingle(byte[] data, int at, double value, HashSet<int> allowed)
    {
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at, 4), (float)value);
        for (int i = 0; i < 4; i++) allowed.Add(at + i);
    }

    static void Write(byte[] data, int at, double[] values, HashSet<int> allowed)
    {
        for (int i = 0; i < values.Length; i++) WriteSingle(data, at + 4 * i, values[i], allowed);
    }
}
