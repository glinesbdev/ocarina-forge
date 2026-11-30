using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import.Tests;

/// <summary>
/// A synthetic static-compound collision file: the actor and body tables, and one Havok tagfile holding a compound's
/// instances followed by the nodes of its search tree. Nothing in it comes from the game.
/// </summary>
internal static class CollisionFixture
{
    public const int InstanceAt = 0x80, InstanceSize = 0x40, NodeSize = 128;

    /// <summary>One box of a node: an instance's when it is a leaf, else the way to a node.</summary>
    public sealed record Lane(float[] Min, float[] Max, uint Data, bool Leaf = true);

    /// <summary>A node whose last four words say, box by box, which are leaves.</summary>
    public static byte[] Node(params Lane[] lanes)
    {
        var node = Boxes(lanes);
        for (int slot = 0; slot < lanes.Length; slot++) Put(node, 0x70 + 4 * slot, lanes[slot].Leaf ? 1u : 0u);
        return node;
    }

    /// <summary>A node with one leaf flag for all its boxes, its parent, and a leaf count.</summary>
    public static byte[] FlaggedNode(bool leaf, uint parent, params Lane[] lanes)
    {
        var node = Boxes(lanes);
        node[0x74] = leaf ? (byte)1 : (byte)0;
        Put(node, 0x78, parent);
        Put(node, 0x7C, 4);
        return node;
    }

    static byte[] Boxes(Lane[] lanes)
    {
        var node = new byte[NodeSize];
        for (int slot = 0; slot < 4; slot++)
        {
            // An unused box is inside out.
            var lane = slot < lanes.Length ? lanes[slot] : null;
            for (int axis = 0; axis < 3; axis++)
            {
                Put(node, axis * 0x20 + 4 * slot, lane?.Min[axis] ?? float.MaxValue);
                Put(node, 0x10 + axis * 0x20 + 4 * slot, lane?.Max[axis] ?? -float.MaxValue);
            }
            Put(node, 0x60 + 4 * slot, lane?.Data ?? 0u);
        }
        return node;
    }

    /// <summary>
    /// A file with one body and one instance for each actor, each in a box one metre across, under a root node.
    /// </summary>
    public static byte[] Simple(params (ulong Hash, float[] At)[] actors)
    {
        var leaves = actors.Select((actor, i) => new Lane([.. actor.At.Select(v => v - 0.5f)],
            [.. actor.At.Select(v => v + 0.5f)], (uint)i)).ToArray();
        float[] min = [.. Enumerable.Range(0, 3).Select(axis => leaves.Min(lane => lane.Min[axis]))];
        float[] max = [.. Enumerable.Range(0, 3).Select(axis => leaves.Max(lane => lane.Max[axis]))];
        return File([.. actors.Select(actor => (actor.At, new[] { 1f, 1f, 1f }))],
            [.. actors.Select((actor, i) => (actor.Hash, (uint)i, (uint)i))],
            [.. actors.Select((_, i) => (ushort)i)],
            [Node(), Node(new Lane(min, max, 2, Leaf: false)), Node(leaves)]);
    }

    public static byte[] File(IReadOnlyList<(float[] At, float[] Scale)> instances,
        IReadOnlyList<(ulong Hash, uint First, uint Last)> actors, IReadOnlyList<ushort> bodies,
        IReadOnlyList<byte[]> nodes)
    {
        int tree = InstanceAt + instances.Count * InstanceSize;
        var data = new byte[tree + nodes.Count * NodeSize + 16];
        Put(data, 0x38, (uint)(InstanceAt - 0x38));
        Put(data, 0x40, (uint)instances.Count);
        for (int i = 0; i < instances.Count; i++)
        {
            int at = InstanceAt + i * InstanceSize;
            Put(data, at + 12, 1f);
            for (int axis = 0; axis < 3; axis++)
            {
                Put(data, at + 0x10 + 4 * axis, instances[i].At[axis]);
                Put(data, at + 0x20 + 4 * axis, instances[i].Scale[axis]);
            }
            // The shape the instance places.
            Put(data, at + 0x30, 0x10u);
        }
        for (int i = 0; i < nodes.Count; i++) nodes[i].CopyTo(data, tree + i * NodeSize);

        var names = Chunk("TST1", Encoding.ASCII.GetBytes("hknpCompoundShape\0hkcdSimdTreeNamespace::Node\0"));
        // Three types with their names, none with template arguments.
        var types = Chunk("TYPE", [.. names, .. Chunk("TNA1", [3, 0, 0, 1, 0])]);
        var items = new byte[36];
        Put(items, 12, 1u);
        Put(items, 20, 1u);
        Put(items, 24, 2u);
        Put(items, 28, (uint)tree);
        Put(items, 32, (uint)nodes.Count);
        var tag = Chunk("TAG0", [.. Chunk("SDKV", "20250200"u8.ToArray()), .. Chunk("DATA", data), .. types,
            .. Chunk("INDX", Chunk("ITEM", items))]);

        int actorAt = 0x40, bodyAt = actorAt + actors.Count * 0x20, bodyEnd = bodyAt + bodies.Count * 0x14;
        var head = new byte[(bodyEnd + 15) / 16 * 16];
        "Phive\0"u8.CopyTo(head);
        Put(head, 0x10, (uint)actorAt);
        Put(head, 0x14, (uint)bodyAt);
        Put(head, 0x1C, (uint)bodyAt);
        Put(head, 0x20, (uint)bodyEnd);
        for (int i = 0; i < actors.Count; i++)
        {
            Put(head, actorAt + i * 0x20, actors[i].First);
            Put(head, actorAt + i * 0x20 + 4, actors[i].Last);
            BinaryPrimitives.WriteUInt64LittleEndian(head.AsSpan(actorAt + i * 0x20 + 8), actors[i].Hash);
        }
        for (int i = 0; i < bodies.Count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(bodyAt + i * 0x14 + 0x0A), bodies[i]);
        return [.. head, .. tag];
    }

    /// <summary>Where the tagfile's data starts, which instance and node offsets count from.</summary>
    public static int DataAt(byte[] file) => file.AsSpan().IndexOf("DATA"u8) + 4;

    public static float[] Position(byte[] file, int instance) =>
        Floats(file, DataAt(file) + InstanceAt + instance * InstanceSize + 0x10, 3);

    public static float[] Turn(byte[] file, int instance) =>
        Floats(file, DataAt(file) + InstanceAt + instance * InstanceSize, 4);

    /// <summary>A node's box, as its three low values and its three high ones.</summary>
    public static (float[] Min, float[] Max) Box(byte[] file, int instances, int node, int slot)
    {
        int at = DataAt(file) + InstanceAt + instances * InstanceSize + node * NodeSize + 4 * slot;
        return ([.. Enumerable.Range(0, 3).Select(axis => Floats(file, at + axis * 0x20, 1)[0])],
            [.. Enumerable.Range(0, 3).Select(axis => Floats(file, at + 0x10 + axis * 0x20, 1)[0])]);
    }

    static float[] Floats(byte[] data, int at, int count) =>
        [.. Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + 4 * i)))];

    static byte[] Chunk(string kind, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)chunk.Length);
        Encoding.ASCII.GetBytes(kind).CopyTo(chunk, 4);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    static void Put(byte[] data, int at, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);

    static void Put(byte[] data, int at, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
}
