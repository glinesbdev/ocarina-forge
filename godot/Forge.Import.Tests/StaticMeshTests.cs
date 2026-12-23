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
