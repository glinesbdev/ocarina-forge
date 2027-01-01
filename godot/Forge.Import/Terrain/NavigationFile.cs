using System.Buffers.Binary;
using static OcarinaForge.Import.HavokTagfile;

namespace OcarinaForge.Import;

/// <summary>One Phive navigation file: a tile of Hyrule Field or the walking ground of a whole map, which are built alike.</summary>
sealed record NavigationFile(Vec3[] Vertices, NavigationFile.Edge[] Edges, NavigationFile.Face[] Faces, List<byte[]> Connections)
{
    /// <param name="OtherFace">The face on the other side, or -1 at the border.</param>
    internal readonly record struct Edge(int A, int B, int OtherFace);
    internal readonly record struct Face(int FirstEdge, int EdgeCount);
    readonly record struct Item(string Name, int Offset, int Count);

    internal static NavigationFile Read(ReadOnlySpan<byte> raw)
    {
        if (raw.Length < 0x30 || !raw.StartsWith("Phive\0"u8)
            || raw[6] != 1 || raw[7] != 0 || raw[8] != 0xff || raw[9] != 0xfe || raw[10] != 1 || raw[11] != 3)
            throw new ImportException("unsupported Phive navigation header");
        int start = checked((int)U32(raw, 0x0c));
        if (start < 0x30 || start > raw.Length - 8) throw new ImportException("invalid navigation TAG0 offset");
        var tag = ChunkAt(raw, start);
        if (!tag.Slice(4, 4).SequenceEqual("TAG0"u8) || !FindChunk(tag[8..], "SDKV"u8).SequenceEqual("20250200"u8))
            throw new ImportException("unsupported Havok navigation tagfile");
        var data = FindChunk(tag[8..], "DATA"u8);
        var names = TypeNames(FindChunk(tag[8..], "TYPE"u8));
        var index = FindChunk(FindChunk(tag[8..], "INDX"u8), "ITEM"u8);
        if (index.Length < 24 || index.Length % 12 != 0) throw new ImportException("invalid navigation ITEM index");
        var items = new Item[index.Length / 12];
        for (int i = 1; i < items.Length; i++)
        {
            int at = i * 12;
            items[i] = new Item(ItemName(names, index, at), checked((int)U32(index, at + 4)), checked((int)U32(index, at + 8)));
        }
        int meshOffset = items.FirstOrDefault(item => item.Name == "hkaiNavMesh" && item.Count == 1).Offset;
        if (items[1].Name != "hkRootLevelContainer" || meshOffset == 0)
            throw new ImportException("missing navigation mesh root");

        var faceData = ReadArray(data, items, meshOffset + 0x18, "hkaiNavMesh::Face", 12);
        var edgeData = ReadArray(data, items, meshOffset + 0x28, "hkaiNavMesh::Edge", 24);
        var vertexData = ReadArray(data, items, meshOffset + 0x38, "hkVector4", 16);
        var vertices = new Vec3[vertexData.Length / 16];
        for (int i = 0; i < vertices.Length; i++)
        {
            int at = i * 16;
            var v = new Vec3(F32(vertexData, at), F32(vertexData, at + 4), F32(vertexData, at + 8));
            if (!double.IsFinite(v.X) || !double.IsFinite(v.Y) || !double.IsFinite(v.Z))
                throw new ImportException("invalid navigation vertex");
            vertices[i] = v;
        }
        var faces = new Face[faceData.Length / 12];
        var edges = new Edge[edgeData.Length / 24];
        for (int i = 0; i < edges.Length; i++)
        {
            int at = i * 24;
            uint a = U32(edgeData, at), b = U32(edgeData, at + 4), other = U32(edgeData, at + 16);
            if (a >= vertices.Length || b >= vertices.Length) throw new ImportException("invalid navigation edge vertex");
            edges[i] = new((int)a, (int)b, other < faces.Length ? (int)other : -1);
        }
        for (int i = 0; i < faces.Length; i++)
        {
            int at = i * 12;
            uint first = U32(faceData, at);
            int count = BinaryPrimitives.ReadUInt16LittleEndian(faceData[(at + 8)..]);
            if (count < 3 || first > edges.Length - (long)count)
                throw new ImportException("invalid navigation face edge range");
            faces[i] = new((int)first, count);
            var loop = edges.AsSpan((int)first, count);
            for (int j = 0; j < count; j++)
                if (loop[j].B != loop[(j + 1) % count].A) throw new ImportException("navigation face is not a closed loop");
        }
        var connections = new List<byte[]>();
        foreach (var item in items)
            if (item.Name == "hkaiStreamingSet::NavMeshConnection" && item.Count > 0)
                connections.Add(ItemData(data, item, 16).ToArray());
        return new(vertices, edges, faces, connections);
    }

    static ReadOnlySpan<byte> ReadArray(ReadOnlySpan<byte> data, Item[] items, int field, string name, int stride)
    {
        uint item = U32(data, field);
        if (item == 0) return [];
        if (item >= items.Length || items[item].Name != name) throw new ImportException($"invalid {name} reference");
        return ItemData(data, items[item], stride);
    }

    static ReadOnlySpan<byte> ItemData(ReadOnlySpan<byte> data, Item item, int stride)
    {
        long size = (long)item.Count * stride;
        if (item.Offset < 0 || size < 0 || item.Offset + size > data.Length)
            throw new ImportException($"invalid {item.Name} length");
        return data.Slice(item.Offset, (int)size);
    }

    static float F32(ReadOnlySpan<byte> data, int offset) => BitConverter.UInt32BitsToSingle(U32(data, offset));
}
