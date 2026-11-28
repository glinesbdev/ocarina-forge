using System.Buffers.Binary;
using static OcarinaForge.Import.HavokTagfile;

namespace OcarinaForge.Import;

public record NavigationTileSource(string Path, int X, int Z)
{
    public string Name => $"X{X}_Z{Z}";
    public Vec3 Center => new((X - 8) * 250 + 125, 0, (Z - 8) * 250 + 125);
}

public sealed class HyruleFieldNavigation
{
    public sealed record Tile(NavigationTileSource Source, Vec3[] Vertices, int[][] Polygons);
    public sealed record Seam(Vec3 Start, Vec3 End);

    public List<Tile> Tiles { get; } = [];
    public List<Seam> Seams { get; } = [];
    public int UnpairedRecords { get; private set; }

    readonly record struct Item(string Name, int Offset, int Count);
    readonly record struct Edge(int A, int B);
    readonly record struct Face(int FirstEdge, int EdgeCount);
    sealed record TileData(Tile Tile, Face[] Faces, Edge[] Edges, List<byte[]> Connections);

    public static List<NavigationTileSource> Sources(DumpFolder dump, string banc)
    {
        string name = Path.GetFileName(banc);
        string variant = name.StartsWith("HyruleField_Adult_WithLakeHyliaDrained_", StringComparison.Ordinal) ? "Adult_WithLakeHyliaDrained"
            : name.StartsWith("HyruleField_Adult_", StringComparison.Ordinal) ? "Adult"
            : name.StartsWith("HyruleField_Child_", StringComparison.Ordinal) ? "Child" : "";
        var sources = new List<NavigationTileSource>();
        if (variant.Length == 0) return sources;
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            string path = $"Phive/StitchedNavMesh/HyruleField_{variant}/X{x}_Z{z}.Nin_Ounce_NVN2.bphnm";
            if (dump.Exists(path + ".zs")) sources.Add(new(path + ".zs", x, z));
            else if (dump.Exists(path)) sources.Add(new(path, x, z));
        }
        return sources;
    }

    public static HyruleFieldNavigation Read(DumpFolder dump, IReadOnlyList<NavigationTileSource> sources)
    {
        var result = new HyruleFieldNavigation();
        var byGrid = new Dictionary<(int X, int Z), TileData>();
        foreach (var source in sources)
        {
            try
            {
                var data = ReadTile(dump.Read(source.Path), source);
                byGrid.Add((source.X, source.Z), data);
                result.Tiles.Add(data.Tile);
                result.UnpairedRecords += data.Connections.Sum(group => group.Length / 16);
            }
            catch (ImportException error)
            {
                throw new ImportException($"{source.Path}: {error.Message}");
            }
        }
        foreach (var (key, data) in byGrid)
        {
            if (byGrid.TryGetValue((key.X + 1, key.Z), out var east)) result.Join(data, east, alongX: true);
            if (byGrid.TryGetValue((key.X, key.Z + 1), out var south)) result.Join(data, south, alongX: false);
        }
        return result;
    }

    static TileData ReadTile(ReadOnlySpan<byte> raw, NavigationTileSource source)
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
            if (!double.IsFinite(v.X) || !double.IsFinite(v.Y) || !double.IsFinite(v.Z)
                || Math.Abs(v.X) > 125.1 || Math.Abs(v.Z) > 125.1)
                throw new ImportException("navigation vertex is outside its tile");
            vertices[i] = v;
        }
        var edges = new Edge[edgeData.Length / 24];
        for (int i = 0; i < edges.Length; i++)
        {
            int at = i * 24;
            uint a = U32(edgeData, at), b = U32(edgeData, at + 4);
            if (a >= vertices.Length || b >= vertices.Length) throw new ImportException("invalid navigation edge vertex");
            edges[i] = new((int)a, (int)b);
        }
        var faces = new Face[faceData.Length / 12];
        var polygons = new int[faces.Length][];
        for (int i = 0; i < faces.Length; i++)
        {
            int at = i * 12;
            uint first = U32(faceData, at);
            int count = BinaryPrimitives.ReadUInt16LittleEndian(faceData[(at + 8)..]);
            if (count < 3 || first > edges.Length - (long)count)
                throw new ImportException("invalid navigation face edge range");
            faces[i] = new((int)first, count);
            var loop = edges.AsSpan((int)first, count);
            var polygon = new int[count];
            for (int j = 0; j < count; j++)
            {
                if (loop[j].B != loop[(j + 1) % count].A) throw new ImportException("navigation face is not a closed loop");
                polygon[count - 1 - j] = loop[j].A; // Godot's 3D navigation server uses opposite winding.
            }
            polygons[i] = polygon;
        }
        var connections = new List<byte[]>();
        foreach (var item in items)
        {
            if (item.Name == "hkaiStreamingSet::NavMeshConnection" && item.Count > 0)
                connections.Add(ItemData(data, item, 16).ToArray());
        }
        return new(new(source, vertices, polygons), faces, edges, connections);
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

    void Join(TileData a, TileData b, bool alongX)
    {
        var added = new HashSet<(int, int, int, int)>();
        foreach (byte[] group in a.Connections)
        {
            if (!b.Connections.Any(other => group.AsSpan().SequenceEqual(other))) continue;
            for (int i = 0; i < group.Length; i += 16)
            {
                int faceA = (int)U32(group, i), edgeA = (int)U32(group, i + 4);
                int faceB = (int)U32(group, i + 8), edgeB = (int)U32(group, i + 12);
                if (!OnBoundary(a, faceA, edgeA, alongX, 125) || !OnBoundary(b, faceB, edgeB, alongX, -125))
                {
                    (faceA, faceB) = (faceB, faceA);
                    (edgeA, edgeB) = (edgeB, edgeA);
                    if (!OnBoundary(a, faceA, edgeA, alongX, 125) || !OnBoundary(b, faceB, edgeB, alongX, -125))
                        continue;
                }
                if (!added.Add((faceA, edgeA, faceB, edgeB))) continue;
                var e = a.Edges[edgeA];
                var f = b.Edges[edgeB];
                double a0 = Across(a.Tile.Vertices[e.A], alongX), a1 = Across(a.Tile.Vertices[e.B], alongX);
                double b0 = Across(b.Tile.Vertices[f.A], alongX), b1 = Across(b.Tile.Vertices[f.B], alongX);
                double low = Math.Max(Math.Min(a0, a1), Math.Min(b0, b1));
                double high = Math.Min(Math.Max(a0, a1), Math.Max(b0, b1));
                if (low - high > 0.03125) continue;
                double across = (low + high) / 2;
                Seams.Add(new(Anchor(a, faceA, e, alongX, across), Anchor(b, faceB, f, alongX, across)));
                UnpairedRecords -= 2;
            }
        }
    }

    static bool OnBoundary(TileData tile, int face, int edge, bool alongX, int side)
    {
        if ((uint)face >= tile.Faces.Length) return false;
        var range = tile.Faces[face];
        if (edge < range.FirstEdge || edge >= range.FirstEdge + range.EdgeCount) return false;
        var pair = tile.Edges[edge];
        return Math.Abs(Across(tile.Tile.Vertices[pair.A], !alongX) - side) <= 0.1
            && Math.Abs(Across(tile.Tile.Vertices[pair.B], !alongX) - side) <= 0.1;
    }

    static Vec3 Anchor(TileData data, int face, Edge edge, bool alongX, double across)
    {
        var a = data.Tile.Vertices[edge.A];
        var b = data.Tile.Vertices[edge.B];
        double low = Across(a, alongX), high = Across(b, alongX);
        double t = low == high ? 0.5 : Math.Clamp((across - low) / (high - low), 0, 1);
        var edgePoint = Lerp(a, b, t);
        // A small inward offset places the link endpoint on its intended side of the seam.
        int[] polygon = data.Tile.Polygons[face];
        var center = new Vec3(polygon.Average(i => data.Tile.Vertices[i].X),
            polygon.Average(i => data.Tile.Vertices[i].Y), polygon.Average(i => data.Tile.Vertices[i].Z));
        var point = Lerp(edgePoint, center, 0.05);
        var offset = data.Tile.Source.Center;
        return new(point.X + offset.X, point.Y, point.Z + offset.Z);
    }

    static Vec3 Lerp(Vec3 a, Vec3 b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    static double Across(Vec3 point, bool alongX) => alongX ? point.Z : point.X;
    static float F32(ReadOnlySpan<byte> data, int offset) => BitConverter.UInt32BitsToSingle(U32(data, offset));
}
