using static OcarinaForge.Import.HavokTagfile;
using static OcarinaForge.Import.NavigationFile;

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
        var file = NavigationFile.Read(raw);
        if (file.Vertices.Any(v => Math.Abs(v.X) > 125.1 || Math.Abs(v.Z) > 125.1))
            throw new ImportException("navigation vertex is outside its tile");
        var polygons = new int[file.Faces.Length][];
        for (int i = 0; i < polygons.Length; i++)
        {
            var (first, count) = file.Faces[i];
            var polygon = polygons[i] = new int[count];
            // Godot's 3D navigation server uses opposite winding.
            for (int j = 0; j < count; j++) polygon[count - 1 - j] = file.Edges[first + j].A;
        }
        return new(new(source, file.Vertices, polygons), file.Faces, file.Edges, file.Connections);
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
}
