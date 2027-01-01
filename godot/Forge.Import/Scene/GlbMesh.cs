using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// Writes a mesh of the author's as a glTF in one file (<c>.glb</c>), which Longshot's <c>model({ gltf })</c> reads: one mesh of one
/// plain material, where it is, with its normals and texture coordinates.
/// </summary>
public static class GlbMesh
{
    public static byte[] Write(MeshGeometry mesh)
    {
        int vertices = mesh.Vertices.Count, indices = mesh.Indices.Count, points = vertices * 12, uvs = vertices * 8;
        byte[] data = new byte[points * 2 + uvs + indices * 4];
        int at = 0;
        void Put(double value)
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), (float)value);
            at += 4;
        }
        foreach (var v in mesh.Vertices) { Put(v.Position.X); Put(v.Position.Y); Put(v.Position.Z); }
        foreach (var v in mesh.Vertices) { Put(v.Normal.X); Put(v.Normal.Y); Put(v.Normal.Z); }
        foreach (var v in mesh.Vertices) { Put(v.Uv.U); Put(v.Uv.V); }
        foreach (int index in mesh.Indices)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), index);
            at += 4;
        }

        // (as single precision, which is what the positions are)
        static string Three(Vec3 v) => string.Join(",", new[] { v.X, v.Y, v.Z }.Select(n => ((float)n).ToString("R", CultureInfo.InvariantCulture)));
        string json = $$"""
            {"asset":{"version":"2.0","generator":"Ocarina Forge"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"materials":[{}],
            "meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"material":0}]}],"accessors":[
            {"bufferView":0,"componentType":5126,"count":{{vertices}},"type":"VEC3","min":[{{Three(mesh.Min)}}],"max":[{{Three(mesh.Max)}}]},
            {"bufferView":1,"componentType":5126,"count":{{vertices}},"type":"VEC3"},{"bufferView":2,"componentType":5126,"count":{{vertices}},"type":"VEC2"},
            {"bufferView":3,"componentType":5125,"count":{{indices}},"type":"SCALAR"}],"bufferViews":[
            {"buffer":0,"byteOffset":0,"byteLength":{{points}}},{"buffer":0,"byteOffset":{{points}},"byteLength":{{points}}},
            {"buffer":0,"byteOffset":{{points * 2}},"byteLength":{{uvs}}},{"buffer":0,"byteOffset":{{points * 2 + uvs}},"byteLength":{{indices * 4}}}],
            "buffers":[{"byteLength":{{data.Length}}}]}
            """.ReplaceLineEndings("");
        byte[] head = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        byte[] file = new byte[12 + 8 + head.Length + 8 + data.Length];
        "glTF"u8.CopyTo(file);
        void Number(int place, int value) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(place), value);
        Number(4, 2);
        Number(8, file.Length);
        Number(12, head.Length);
        "JSON"u8.CopyTo(file.AsSpan(16));
        head.CopyTo(file, 20);
        Number(20 + head.Length, data.Length);
        "BIN\0"u8.CopyTo(file.AsSpan(24 + head.Length));
        data.CopyTo(file, 28 + head.Length);
        return file;
    }
}
