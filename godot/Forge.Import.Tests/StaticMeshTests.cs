using System.Buffers.Binary;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class StaticMeshTests
{
    /// <summary>A 2 by 2 m quad facing +Z, away from the origin, its picture the right way up.</summary>
    const string Quad = "v 4 5 1\nv 6 5 1\nv 6 7 1\nv 4 7 1\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nf 1/1 2/2 3/3 4/4\n";

    [Fact]
    public void WritesAMeshStoodOnItsBaseAndCentred()
    {
        byte[] file = StaticMesh.Write(ObjMesh.Read(Quad));

        Assert.Equal("LSMESH1\0"u8.ToArray(), file[..8]);
        Assert.Equal(16 + 4 * 48 + 6 * 4, file.Length);
        Assert.Equal(6, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12)));
        var (mesh, turns) = StaticMesh.Read(file);
        Assert.Equal(new Vec3(-1, 0, 0), mesh.Min);
        Assert.Equal(new Vec3(1, 2, 0), mesh.Max);
        // The picture's top left is the quad's top left; U grows along +X.
        var top = mesh.Vertices.Single(v => v.Position is { X: < 0, Y: > 1 });
        Assert.Equal(new Vec2(0, 0), top.Uv);
        Assert.Equal(new Vec3(0, 0, 1), top.Normal);
        Assert.Equal(1, top.Tangent.X, 5);
        // As Longshot's own writer gives the same quad.
        Assert.All(turns, turn => Assert.Equal(-1f, turn));
    }

    /// <summary>The props of a project are byte for byte what they were before a mesh could keep its place.</summary>
    [Fact]
    public void OnlyAMeshThatAsksKeepsItsPlace()
    {
        var quad = ObjMesh.Read(Quad);
        Assert.Equal("09BCF94F31DF65E33AC4BE958C68B641259064C34EE7FB753B51A900E264E802", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(StaticMesh.Write(quad))));
        var (mesh, turns) = StaticMesh.Read(StaticMesh.Write(quad, stand: false));
        Assert.Equal((new Vec3(4, 5, 1), new Vec3(6, 7, 1)), (mesh.Min, mesh.Max));
        Assert.All(turns, turn => Assert.Equal(-1f, turn));
    }

    /// <summary>A mesh as a .glb is the same corners and triangles, which a reader of them finds.</summary>
    [Fact]
    public void AMeshCanBeAGlb()
    {
        byte[] file = GlbMesh.Write(ObjMesh.Read(Quad));
        int length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12));
        using var json = System.Text.Json.JsonDocument.Parse(file.AsMemory(20, length));
        var root = json.RootElement;
        Assert.Equal(file.Length, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(8)));
        var part = root.GetProperty("meshes")[0].GetProperty("primitives")[0];
        var at = root.GetProperty("accessors")[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
        Assert.Equal((4, 6, 1), (at.GetProperty("count").GetInt32(), at.GetProperty("max")[0].GetInt32(), at.GetProperty("min")[2].GetInt32()));
        var view = root.GetProperty("bufferViews")[root.GetProperty("accessors")[part.GetProperty("indices").GetInt32()].GetProperty("bufferView").GetInt32()];
        int start = 20 + length + 8 + (view.TryGetProperty("byteOffset", out var offset) ? offset.GetInt32() : 0);
        Assert.Equal([0, 1, 2, 0, 2, 3], Enumerable.Range(0, 6).Select(i => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(start + i * 4))));
    }

    [Fact]
    public void AMirroredPictureTurnsTheHandedness()
    {
        string mirrored = Quad.Replace("vt 0 0\nvt 1 0\nvt 1 1\nvt 0 1", "vt 1 0\nvt 0 0\nvt 0 1\nvt 1 1");
        Assert.All(StaticMesh.Read(StaticMesh.Write(ObjMesh.Read(mirrored))).Turns, turn => Assert.Equal(1f, turn));
    }

    [Fact]
    public void RefusesWhatLongshotWould()
    {
        byte[] file = StaticMesh.Write(ObjMesh.Read(Quad));
        Assert.Throws<ImportException>(() => StaticMesh.Read(file.AsSpan(0, file.Length - 1)));
        Assert.Throws<ImportException>(() => StaticMesh.Read("OBJ"u8));
        byte[] bad = [.. file];
        BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(bad.Length - 4), 4);
        Assert.Throws<ImportException>(() => StaticMesh.Read(bad));
        BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(16), float.NaN);
        Assert.Throws<ImportException>(() => StaticMesh.Read(file));
        Assert.Contains("units", Assert.Throws<ImportException>(() =>
            StaticMesh.Write(ObjMesh.Read(Quad.Replace("v 6 ", "v 90000 ")))).Message);
    }

    [Fact]
    public void ThePlainPictureIsAPng()
    {
        var (rgba, width, height) = PngImage.Decode(PngImage.Plain(188, 10, 20));
        Assert.Equal((4, 4), (width, height));
        Assert.Equal(new byte[] { 188, 10, 20, 255 }, rgba[^4..]);
    }
}
