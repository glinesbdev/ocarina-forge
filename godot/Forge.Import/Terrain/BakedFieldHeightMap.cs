using System.Buffers.Binary;
using System.Numerics;
using static OcarinaForge.Import.HavokTagfile;

namespace OcarinaForge.Import;

/// <summary>A one-metre sampling of the Hyrule Field ground meshes, in dump world coordinates.</summary>
public sealed class BakedFieldHeightMap
{
    const int TileSize = 250;
    const int TileCount = 16;
    public const int Origin = -2000;
    public const int Size = TileCount * TileSize + 1;
    public const string DictionaryPack = "Pack/ZsDic.pack.zs";

    public float[] Samples { get; } = new float[Size * Size];

    public double? Sample(double worldX, double worldZ)
    {
        double x = worldX - Origin;
        double z = worldZ - Origin;
        if (!double.IsFinite(x) || !double.IsFinite(z) || x < 0 || z < 0 || x > Size - 1 || z > Size - 1)
            return null;
        int left = Math.Min((int)x, Size - 2);
        int top = Math.Min((int)z, Size - 2);
        int index = top * Size + left;
        double u = x - left;
        double v = z - top;
        // Follow the same diagonal as TerrainMesh. A corner with zero weight
        // contributes nothing even when that sample is a hole.
        double sum = WeightedSample(index + 1, u + v <= 1 ? u : 1 - v)
            + WeightedSample(index + Size, u + v <= 1 ? v : 1 - u);
        sum += u + v <= 1
            ? WeightedSample(index, 1 - u - v)
            : WeightedSample(index + Size + 1, u + v - 1);
        return double.IsFinite(sum) ? sum : null;
    }

    double WeightedSample(int index, double weight) => weight > 0 ? Samples[index] * weight : 0;

    public static string[] Sources(DumpFolder dump, string banc)
    {
        string name = Path.GetFileName(banc);
        string age = name.StartsWith("HyruleField_Child_", StringComparison.Ordinal) ? "Child"
            : name.StartsWith("HyruleField_Adult_", StringComparison.Ordinal) ? "Adult" : "";
        if (age.Length == 0) return [];

        var sources = new List<string>(TileCount * TileCount);
        const string folder = "Phive/StaticCompoundBody/HyruleField";
        for (int z = 0; z < TileCount; z++)
        for (int x = 0; x < TileCount; x++)
        {
            string path = $"{folder}/HyruleField_{age}_X{x}_Z{z}.Nin_Ounce_NVN2.bphsc";
            if (dump.Exists(path + ".zs")) sources.Add(path + ".zs");
            else if (dump.Exists(path)) sources.Add(path);
            else sources.Add("");
        }
        if (sources.All(string.IsNullOrEmpty)) return [];
        return sources.ToArray();
    }

    public static BakedFieldHeightMap Read(DumpFolder dump, IReadOnlyList<string> sources)
    {
        if (sources.Count != TileCount * TileCount)
            throw new ArgumentException("a Hyrule Field ground bake needs 256 ordered tiles", nameof(sources));

        var map = new BakedFieldHeightMap();
        Array.Fill(map.Samples, float.NaN);
        for (int i = 0; i < sources.Count; i++)
        {
            if (sources[i].Length == 0) continue;
            try
            {
                map.ReadTile(dump.Read(sources[i]), i % TileCount * TileSize, i / TileCount * TileSize);
            }
            catch (ImportException error)
            {
                throw new ImportException($"{sources[i]}: {error.Message}");
            }
        }
        return map;
    }

    void ReadTile(ReadOnlySpan<byte> bake, int x, int z)
    {
        if (bake.Length < 0x68 || !bake.StartsWith("Phive"u8))
            throw new ImportException("invalid Phive header");
        // The section at +0x2c comes after the actor/body tables. The following
        // sections can be empty or have preambles, so advance by TAG0 chunk length.
        int cursor = (int)U32(bake, 0x2c);
        if (cursor < 0x68 || cursor >= bake.Length) throw new ImportException("invalid Phive section start");
        int meshes = 0;
        while (cursor < bake.Length)
        {
            int magic = bake[cursor..].IndexOf("TAG0"u8);
            if (magic < 0) break;
            int start = cursor + magic - 4;
            if (start < cursor || bake.Length - start < 24)
                throw new ImportException("truncated Havok TAG0");
            var tag = ChunkAt(bake, start);
            cursor = start + tag.Length;
            var sdk = FindChunk(tag[8..], "SDKV"u8);
            if (!sdk.SequenceEqual("20250200"u8))
                throw new ImportException("unsupported Havok version");
            var data = FindChunk(tag[8..], "DATA"u8);
            var type = FindChunk(tag[8..], "TYPE"u8);
            var items = FindChunk(FindChunk(tag[8..], "INDX"u8), "ITEM"u8);
            if (items.Length < 24 || U32(items, 16) != 0 || U32(items, 20) != 1)
                throw new ImportException("invalid Havok root item");
            string[] names = TypeNames(type);
            if (ItemName(names, items, 12) != "hknpMeshShape") continue;
            if (meshes++ == 0) ReadGroundMesh(data, items, names, x, z);
        }
        if (meshes != 2) throw new ImportException($"expected two standalone ground meshes, found {meshes}");
    }

    void ReadGroundMesh(ReadOnlySpan<byte> data, ReadOnlySpan<byte> items, string[] names, int x, int z)
    {
        var views = new Dictionary<int, (uint Count, string Name)>();
        for (int offset = 12; offset + 12 <= items.Length; offset += 12)
        {
            int start = (int)U32(items, offset + 4);
            if (!views.TryAdd(start, (U32(items, offset + 8), ItemName(names, items, offset))))
                throw new ImportException("duplicate Havok item offset");
        }
        const string sectionName = "hknpMeshShape::GeometrySection";
        Vector3 scale = FloatVector(data, 0x50);
        if (!Finite(scale) || scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0)
            throw new ImportException("invalid ground mesh quantization");
        var sections = View(data, views, 0x88, 0x40, sectionName);
        if (sections.IsEmpty) throw new ImportException("empty ground mesh");
        Span<Vector3> vertices = stackalloc Vector3[256];
        for (int offset = 0; offset < sections.Length; offset += 0x40)
        {
            int section = (int)U32(data, 0x88) + 0x88 + offset;
            var primitives = View(data, views, section + 8, 4, sectionName + "::Primitive");
            var bytes = View(data, views, section + 16, 1, "hkUint8");
            int originX = (int)U32(data, section + 32);
            int originY = (int)U32(data, section + 36);
            int originZ = (int)U32(data, section + 40);
            bool floating = originX == int.MaxValue;
            int stride = floating ? 12 : 6;
            int count = bytes.Length / stride;
            if (count > vertices.Length) throw new ImportException("invalid ground vertex count");
            for (int i = 0; i < count; i++)
            {
                int at = i * stride;
                var point = floating ? FloatVector(bytes, at) : new Vector3(
                    (BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]) + (float)originX) * scale.X,
                    (BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 2)..]) + (float)originY) * scale.Y,
                    (BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 4)..]) + (float)originZ) * scale.Z);
                if (!Finite(point) || point.X < 0 || point.X > TileSize || point.Z < 0 || point.Z > TileSize)
                    throw new ImportException("ground vertex is outside its 250 m tile");
                vertices[i] = point;
            }
            var points = vertices[..count];
            for (int i = 0; i < primitives.Length; i += 4)
            {
                int a = primitives[i], b = primitives[i + 1], c = primitives[i + 2], d = primitives[i + 3];
                if (a >= count || b >= count || c >= count || d >= count)
                    throw new ImportException("invalid ground primitive vertex index");
                Rasterize(points[a], points[b], points[c], x, z);
                if (c != d) Rasterize(points[a], points[c], points[d], x, z);
            }
        }
    }

    void Rasterize(Vector3 a, Vector3 b, Vector3 c, int tileX, int tileZ)
    {
        Vector3 ab = b - a, ac = c - a;
        double determinant = (double)ab.X * ac.Z - (double)ab.Z * ac.X;
        if (determinant >= -1e-8) return; // Downward-facing and vertical triangles are outside the ground envelope.
        int minX = (int)Math.Ceiling(Math.Min(a.X, Math.Min(b.X, c.X)));
        int maxX = (int)Math.Floor(Math.Max(a.X, Math.Max(b.X, c.X)));
        int minZ = (int)Math.Ceiling(Math.Min(a.Z, Math.Min(b.Z, c.Z)));
        int maxZ = (int)Math.Floor(Math.Max(a.Z, Math.Max(b.Z, c.Z)));
        for (int z = minZ; z <= maxZ; z++)
        for (int x = minX; x <= maxX; x++)
        {
            double dx = x - a.X, dz = z - a.Z;
            double u = (dx * ac.Z - dz * ac.X) / determinant;
            double v = (ab.X * dz - ab.Z * dx) / determinant;
            if (u < -1e-8 || v < -1e-8 || u + v > 1 + 1e-8) continue;
            float y = (float)(a.Y + u * ab.Y + v * ac.Y);
            ref float sample = ref Samples[(tileZ + z) * Size + tileX + x];
            if (float.IsNaN(sample) || y > sample) sample = y;
        }
    }

    static ReadOnlySpan<byte> View(ReadOnlySpan<byte> data, Dictionary<int, (uint, string)> views,
        int field, int stride, string name)
    {
        long start = field + (long)(int)U32(data, field);
        uint count = U32(data, field + 4);
        if (count == 0) return [];
        long length = (long)count * stride;
        if (start < 0 || start + length > data.Length || !views.TryGetValue((int)start, out var item) || item != (count, name))
            throw new ImportException($"invalid Havok {name} array");
        return data.Slice((int)start, (int)length);
    }

    static Vector3 FloatVector(ReadOnlySpan<byte> data, int offset) =>
        new(BitConverter.UInt32BitsToSingle(U32(data, offset)), BitConverter.UInt32BitsToSingle(U32(data, offset + 4)),
            BitConverter.UInt32BitsToSingle(U32(data, offset + 8)));

    static bool Finite(Vector3 vector) => float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);
}
