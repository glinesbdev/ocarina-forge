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
}
