using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class BfresGeometryWriterTests
{
    [Fact]
    public void ATriangleWrittenIntoAShapeReadsBack()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var shape = BfresGeometryWriter.Shapes(tree).FirstOrDefault(item => item.VertexCount >= 3 && item.IndexCapacity.All(room => room >= 3));
        Assert.NotNull(shape);
        WriteVertex V(double x, double y, double z, double u, double v) =>
            new(new Vec3(x, y, z), new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec2(u, v));
        byte[] written = BfresGeometryWriter.Replace(tree, shape, [V(0, 0, 0, 0, 1), V(1, 0, 0, 1, 1), V(0, 2, 0, 0, 0)], [0, 1, 2]);

        // (in place: same length, and the reader, which knows nothing of the writer, finds the one triangle)
        Assert.Equal(tree.Length, written.Length);
        var part = BfresReader.Read(written)[0].Parts.First(item => item.Lod == 0 && item.Indices.Count == 3);
        Assert.Equal([0, 1, 2], part.Indices);
        Assert.Equal(1.0, part.Positions[1].X, 2);
        Assert.Equal(2.0, part.Positions[2].Y, 2);
    }

    [Fact]
    public void GeometryThatDoesNotFitIsRefused()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var shape = BfresGeometryWriter.Shapes(tree)[0];
        var many = Enumerable.Range(0, shape.VertexCount + 1)
            .Select(_ => new WriteVertex(default, new Vec3(0, 1, 0), new Vec3(1, 0, 0), default)).ToList();
        Assert.Throws<ImportException>(() => BfresGeometryWriter.Replace(tree, shape, many, [0, 1, 2]));
        Assert.Throws<ImportException>(() => BfresGeometryWriter.Replace(tree, shape, many.Take(3).ToList(), [0, 1, 5]));
    }

    /// <summary>A grid of quads, <paramref name="side"/> squared vertices, one metre across, raised by <paramref name="up"/>.</summary>
    static (List<WriteVertex> Vertices, List<int> Indices) Grid(int side, double up)
    {
        var vertices = new List<WriteVertex>();
        var indices = new List<int>();
        for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
                vertices.Add(new WriteVertex(new Vec3(x / (side - 1.0), up, z / (side - 1.0)), new Vec3(0, 1, 0), new Vec3(1, 0, 0),
                    new Vec2(x / (side - 1.0), z / (side - 1.0))));
        for (int z = 0; z + 1 < side; z++)
            for (int x = 0; x + 1 < side; x++)
            {
                int a = z * side + x;
                indices.AddRange([a, a + side, a + 1, a + 1, a + side, a + side + 1]);
            }
        return (vertices, indices);
    }

    [Fact]
    public void GeometryBiggerThanTheShapeGrowsTheFile()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var shape = BfresGeometryWriter.Shapes(tree)[0];
        int side = (int)Math.Ceiling(Math.Sqrt(shape.VertexCount * 4.0)) + 2;
        var (vertices, indices) = Grid(side, 5);
        byte[] written = BfresGeometryWriter.Write(tree, shape, vertices, indices);

        // (grown, by whole 4 KiB pages; the header says its new length and its relocation table's new place)
        Assert.True(written.Length > tree.Length);
        Assert.Equal(0, (written.Length - tree.Length) % 0x1000);
        Assert.Equal((uint)written.Length, BitConverter.ToUInt32(written, 0x1C));
        // (the tree has no relocation table, so it grows at its end; a game file's table moves on: the harness on the pots)
        Assert.Equal(0u, BitConverter.ToUInt32(written, 0x18));

        // (the reader, which knows nothing of the writer, finds every vertex and triangle in the new buffers)
        var part = BfresReader.Read(written)[0].Parts.First(item => item.Lod == 0 && item.Indices.Count == indices.Count);
        Assert.Equal(vertices.Count, part.Positions.Count);
        Assert.Equal(indices, part.Indices);
        Assert.Equal(5.0, part.Positions[^1].Y, 2);
        Assert.Equal(1.0, part.Positions[^1].X, 2);
        // (the tree's two shapes share one FVTX, so the other one reads the new vertices too: Sharing says so)
        Assert.Equal(2, shape.Sharing);
        Assert.All(BfresReader.Read(written)[0].Parts.Where(item => item.Lod == 0),
            item => Assert.Equal(vertices.Count, item.Positions.Count));
    }

    [Fact]
    public void AnEmptiedShapeDrawsOneEmptyTriangleAndKeepsItsVertices()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var shape = BfresGeometryWriter.Shapes(tree)[0];
        byte[] written = BfresGeometryWriter.Empty(tree, shape);
        Assert.Equal(tree.Length, written.Length);
        var before = BfresReader.Read(tree)[0].Parts.First(item => item.Lod == 0);
        var part = BfresReader.Read(written)[0].Parts.First(item => item.Lod == 0 && item.Name == before.Name);
        Assert.Equal([0, 0, 0], part.Indices);
        Assert.Equal(before.Positions.Count, part.Positions.Count);
    }

    [Fact]
    public void AShapeOfOneInfluenceOffersNoVertexAndInPlaceWritesSetTheBounds()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var shape = BfresGeometryWriter.Shapes(tree)[0];
        // (one bone index a vertex, no weights: where such a shape keeps its places is not known, so it offers none)
        Assert.Equal(1, shape.SkinCount);
        Assert.Empty(BfresGeometryWriter.OneBoneVertices(tree, shape));
        // (in place, the shape's bounds are the new vertices' too: the sphere's centre is the triangle's box's)
        WriteVertex V(double x, double y) => new(new Vec3(x, y, 0), new Vec3(0, 0, 1), new Vec3(1, 0, 0), default);
        byte[] written = BfresGeometryWriter.Replace(tree, shape, [V(0, 0), V(4, 0), V(0, 6)], [0, 1, 2], template: 0);
        // (nor can it take bone weights: a skinned mesh needs a part of two influences or more)
        var skinned = new WriteVertex(default, new Vec3(0, 0, 1), new Vec3(1, 0, 0), default, [(0, 1.0)]);
        Assert.Throws<ImportException>(() => BfresGeometryWriter.Replace(tree, shape, [skinned, skinned, skinned], [0, 1, 2]));
        int sphere = (int)BitConverter.ToInt64(written, shape.At + 0x40);
        if (sphere != 0)
        {
            Assert.Equal(2f, BitConverter.ToSingle(written, sphere));
            Assert.Equal(3f, BitConverter.ToSingle(written, sphere + 4));
        }
    }
}
