using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class ObjMeshTests
{
    [Fact]
    public void AQuadIsTwoTrianglesWithMadeNormalsAndTheGamesUvs()
    {
        // (one face of four corners, referred to from the end, with texture coordinates and no normals)
        var mesh = ObjMesh.Read("""
            # a quad lying flat, a metre across
            v 0 0 0
            v 1 0 0
            v 1 0 -1
            v 0 0 -1
            vt 0 0
            vt 1 0
            vt 1 1
            vt 0 1
            f -4/-4 -3/-3 -2/-2 -1/-1
            """);
        Assert.Equal(4, mesh.Vertices.Count);
        Assert.Equal([0, 1, 2, 0, 2, 3], mesh.Indices);
        Assert.Equal(2, mesh.Triangles);
        // (counter-clockwise seen from above: the normal made from the face is up)
        Assert.All(mesh.Vertices, vertex => Assert.Equal(1.0, vertex.Normal.Y, 6));
        // (OBJ's V is up, the game's down)
        Assert.Equal(1.0, mesh.Vertices[0].Uv.V, 6);
        Assert.Equal(0.0, mesh.Vertices[2].Uv.V, 6);
        // (tangents follow U, square to the normal)
        Assert.All(mesh.Vertices, vertex => Assert.Equal(1.0, vertex.Tangent.X, 6));
        Assert.Equal(new Vec3(0, 0, -1), mesh.Min);
        Assert.Equal(new Vec3(1, 0, 0), mesh.Max);
    }

    [Fact]
    public void AWrittenMeshReadsBack()
    {
        var positions = new List<Vec3> { new(0, 0, 0), new(1, 0, 0), new(0, 2, 0) };
        var normals = new List<Vec3> { new(0, 0, 1), new(0, 0, 1), new(0, 0, 1) };
        var uvs = new List<Vec2> { new(0, 1), new(1, 1), new(0, 0) };
        var mesh = ObjMesh.Read(ObjMesh.Write(positions, normals, uvs, [0, 1, 2], "made by a test"));
        Assert.Equal([0, 1, 2], mesh.Indices);
        Assert.Equal(2.0, mesh.Vertices[2].Position.Y, 5);
        Assert.Equal(1.0, mesh.Vertices[0].Uv.V, 5);
        Assert.Equal(1.0, mesh.Vertices[1].Normal.Z, 5);
    }

    [Fact]
    public void BoneWeightsFollowTheirPositionsIntoEveryVertex()
    {
        // (vw lines, one a position: a position used by two corners of different UVs gives both vertices its weights)
        var mesh = ObjMesh.Read("""
            v 0 0 0
            vw Waist 1
            v 1 0 0
            vw Waist 0.25 Spine_1 0.75
            v 0 1 0
            vw
            vt 0 0
            vt 1 1
            f 1/1 2/1 3/1
            f 2/2 1/1 3/1
            """);
        Assert.NotNull(mesh.Bones);
        Assert.Equal(mesh.Vertices.Count, mesh.Bones!.Count);
        Assert.Equal(4, mesh.Vertices.Count);
        Assert.Equal([("Waist", 0.25), ("Spine_1", 0.75)], mesh.Bones[1]);
        Assert.Equal(mesh.Bones[1], mesh.Bones[3]);
        Assert.Empty(mesh.Bones[2]);
        // (written and read again, the weights stay; a mesh without them has none)
        var positions = new List<Vec3> { new(0, 0, 0), new(1, 0, 0), new(0, 1, 0) };
        var again = ObjMesh.Read(ObjMesh.Write(positions, null, null, [0, 1, 2], null,
            [[("Head", 1.0)], [("Head", 0.5), ("Neck", 0.5)], []]));
        Assert.Equal([("Head", 0.5), ("Neck", 0.5)], again.Bones![1]);
        Assert.Null(ObjMesh.Read(ObjMesh.Write(positions, null, null, [0, 1, 2])).Bones);
        // (weights for some positions only are refused)
        Assert.Throws<ImportException>(() => ObjMesh.Read("v 0 0 0\nvw Waist 1\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"));
        Assert.Throws<ImportException>(() => ObjMesh.Read("v 0 0 0\nvw Waist\nf 1 1 1\n"));
    }

    [Fact]
    public void AFileThatIsNotAMeshIsRefused()
    {
        Assert.Throws<ImportException>(() => ObjMesh.Read("v 0 0 0\n"));
        Assert.Throws<ImportException>(() => ObjMesh.Read("v 0 0 0\nv 1 0 0\nf 1 2 3\n"));
        Assert.Throws<ImportException>(() => ObjMesh.Read("v 0 zero 0\n"));
    }
}
