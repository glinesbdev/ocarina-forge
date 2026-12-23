using System.Buffers.Binary;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>Where a tile's stored grids lie, and the openings its material grid cuts in the ground.</summary>
public sealed class TerrainHoleTests
{
    const int Size = TerrainMesh.Size;
    const int Stored = 260;

    /// <summary>An unpacked ground file whose picture is 260 by 260 and block-linear, as the game's are.</summary>
    static byte[] Stored4(Func<int, int, uint> value)
    {
        var linear = new byte[Stored * Stored * 4];
        for (int z = 0; z < Stored; z++)
        for (int x = 0; x < Stored; x++)
            BinaryPrimitives.WriteUInt32LittleEndian(linear.AsSpan((z * Stored + x) * 4), value(x, z));
        var block = BlockLinear.Swizzle(Stored, Stored, 1, 1, 4, 0, 4, linear);
        var payload = new byte[0x34 + block.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x2C), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), (uint)block.Length);
        block.CopyTo(payload, 0x34);
        return payload;
    }

    [Fact]
    public void AStoredGridGoesTwoSamplesPastItsTile()
    {
        var heights = TerrainMesh.DecodeHeights(Stored4((x, z) => BitConverter.SingleToUInt32Bits(1 + x + z * 1000)));
        Assert.Equal(1 + 2 + 2 * 1000, heights[0]);
        Assert.Equal(1 + 258 + 2 * 1000, heights[Size - 1]);
        Assert.Equal(1 + 258 + 258 * 1000, heights[^1]);

        var materials = TerrainMesh.ReadMate(Stored4((x, z) => (uint)(x == 2 && z == 2 ? 7 : x == 258 && z == 258 ? 8 : 5)), null)!;
        Assert.Equal(7, materials[0]);
        Assert.Equal(5, materials[1]);
        Assert.Equal(8, materials[^1]);
    }

    [Fact]
    public void TheTopBitOfEitherMaterialMeansNoGround()
    {
        // At the tile's own samples 0 to 4: both, the first, the second, no material at all, and plain ground.
        uint[] texels = [0x7F7F8483, 0x00000983, 0x00008903, 0x7F7FFFFF, 0x00000903];
        var grid = TerrainMesh.ReadMateGrid(Stored4((x, z) => z == 2 && x is >= 2 and < 7 ? texels[x - 2] : 0x00000903), null)!;

        Assert.Equal([true, true, true, true, false], grid.Holes![..5]);
        Assert.Equal(4, grid.Holes!.Count(hole => hole));
        // The rest of the number is still the material.
        Assert.Equal([3, 3, 3, -1, 3], grid.Chosen[..5]);
        Assert.Equal([4, 9, 9, -1, 9], grid.Other[..5]);
        Assert.Null(TerrainMesh.ReadMateGrid(Stored4((_, _) => 0x00000903), null)!.Holes);
    }

    static TerrainMesh.Tile Ground(string name, double edge, float height, Func<int, int, bool>? hole) => new()
    {
        Name = name,
        Edge = edge,
        Heights = Enumerable.Repeat(height, Size * Size).ToArray(),
        Layers = new int[Size * Size],
        Holes = hole is null ? null : Enumerable.Range(0, Size * Size).Select(i => hole(i % Size, i / Size)).ToArray(),
    };

    /// <summary>The faces over a place, seen from above.</summary>
    static int Over(ImportedPart part, double x, double z)
    {
        int count = 0;
        for (int i = 0; i < part.Indices.Count; i += 3)
        {
            var a = part.Positions[part.Indices[i]];
            var b = part.Positions[part.Indices[i + 1]];
            var c = part.Positions[part.Indices[i + 2]];
            double area = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
            if (Math.Abs(area) < 1e-9) continue;
            double u = ((x - a.X) * (c.Z - a.Z) - (z - a.Z) * (c.X - a.X)) / area;
            double v = ((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area;
            if (u >= 0 && v >= 0 && u + v <= 1) count++;
        }
        return count;
    }

    [Fact]
    public void GroundIsCutExactlyWhereItsGridSaysSo()
    {
        // 256 m, so a sample is a metre. The opening is 5 by 3 m and lies across the drawn cells.
        static bool Hole(int x, int z) => x is >= 62 and < 67 && z is >= 63 and < 66;
        var part = TerrainMesh.Build([Ground("a", 256, 10, Hole)], 1, 1, (0, 0, 0), null,
            new Dictionary<string, int> { ["a"] = 16 });

        for (int z = 40; z < 90; z++)
        for (int x = 40; x < 90; x++)
            Assert.Equal(Hole(x, z) ? 0 : 1, Over(part, x - 128 + 0.3, z - 128 + 0.4));
        Assert.All(part.Normals!, normal => Assert.Equal(1, normal.Y, 9));
        for (int i = 0; i < part.Indices.Count; i += 3)
        {
            var face = part.Indices.Skip(i).Take(3).ToArray();
            if (face.Select(v => (part.Positions[v].X, part.Positions[v].Z)).Distinct().Count() == 3)
                Assert.Equal([0, 1, 2], face.Select(v => part.MaterialCorner![v]).Order());
        }
    }

    [Fact]
    public void ALargerTileIsNotDrawnInASmallerOnesOpening()
    {
        // The whole small tile is open, and the large one around it does not say so.
        var part = TerrainMesh.Build([Ground("large", 1024, 10, null), Ground("small", 256, 12, (_, _) => true)], 1, 1, (0, 0, 0), null,
            new Dictionary<string, int> { ["large"] = 16, ["small"] = 16 });
        Assert.Equal(0, Over(part, 3.3, 5.4));
        Assert.Equal(1, Over(part, 300.3, 5.4));
    }

    [Fact]
    public void ATileWithoutMaterialsHasTheOpeningsOfTheTileAroundIt()
    {
        var bare = new TerrainMesh.Tile { Name = "bare", Edge = 64, Heights = Enumerable.Repeat(12f, Size * Size).ToArray() };
        // A sample of the large tile is a metre; this is its square from 4 to 5 m along x and z.
        var part = TerrainMesh.Build([Ground("large", 256, 10, (x, z) => x == 132 && z == 132), bare], 1, 1, (0, 0, 0), null,
            new Dictionary<string, int> { ["large"] = 16, ["bare"] = 16 });
        Assert.Equal(0, Over(part, 4.1, 4.2));
        Assert.Equal(0, Over(part, 4.9, 4.8));
        Assert.Equal(1, Over(part, 3.9, 4.2));
        Assert.Equal(1, Over(part, 5.1, 4.2));
    }

    [Fact]
    public void ASlopesOpeningLiesOnTheSlope()
    {
        var slope = new TerrainMesh.Tile
        {
            Name = "slope", Edge = 256, Layers = new int[Size * Size],
            Heights = Enumerable.Range(0, Size * Size).Select(i => 1 + i % Size / 4f).ToArray(),
            Holes = Enumerable.Range(0, Size * Size).Select(i => i == 100 * Size + 100).ToArray(),
        };
        var part = TerrainMesh.Build([slope], 1, 1, (0, 0, 0), null);
        double up = 1 / Math.Sqrt(1 + 1 / 16d);
        Assert.All(part.Normals!, normal => Assert.Equal(up, normal.Y, 6));
        Assert.Contains(part.Positions, at => at.X == 100 - 128 && at.Z == 100 - 128 && Math.Abs(at.Y - 26) < 1e-9);
    }

    [Fact]
    public void TheHeightsInAnOpeningDoNotPullTheGroundAroundIt()
    {
        static bool Hole(int x, int z) => x is >= 60 and < 70 && z is >= 60 and < 70;
        var tile = new TerrainMesh.Tile
        {
            Name = "a", Edge = 256, Layers = new int[Size * Size],
            // 64, 64 is a corner of four drawn cells. A point of the opening's rim still belongs to the ground.
            Heights = Enumerable.Range(0, Size * Size).Select(i => i % Size is > 60 and < 70 && i / Size is > 60 and < 70
                ? (i % 2 == 0 ? -500f : float.NaN) : 10f).ToArray(),
            Holes = Enumerable.Range(0, Size * Size).Select(i => Hole(i % Size, i / Size)).ToArray(),
        };
        var part = TerrainMesh.Build([tile], 1, 1, (0, 0, 0), null, new Dictionary<string, int> { ["a"] = 16 });

        for (int z = 40; z < 90; z++)
        for (int x = 40; x < 90; x++)
            Assert.Equal(Hole(x, z) ? 0 : 1, Over(part, x - 128 + 0.3, z - 128 + 0.4));
        Assert.All(part.Indices, v => Assert.InRange(part.Positions[v].Y, 4, 10));
    }

    [Fact]
    public void ARimSquareThatPlungesIntoAnOpeningIsLeftOut()
    {
        // The opening ends at a drawn cell's edge, and one point of its rim is as deep as the inside.
        var tile = new TerrainMesh.Tile
        {
            Name = "a", Edge = 256, Layers = new int[Size * Size],
            Heights = Enumerable.Range(0, Size * Size).Select(i => i == 64 * Size + 64 ? -90f : 10f).ToArray(),
            Holes = Enumerable.Range(0, Size * Size).Select(i => i % Size is >= 60 and < 64 && i / Size is >= 60 and < 64).ToArray(),
        };
        var part = TerrainMesh.Build([tile], 1, 1, (0, 0, 0), null, new Dictionary<string, int> { ["a"] = 16 });
        Assert.Equal(0, Over(part, 64.3 - 128, 64.4 - 128));
        Assert.Equal(1, Over(part, 65.3 - 128, 64.4 - 128));
        Assert.Equal(1, Over(part, 80.3 - 128, 64.4 - 128));
        Assert.All(part.Indices, v => Assert.InRange(part.Positions[v].Y, 4, 10));
    }

    /// <summary>The height of the drawn ground at a place, or null where there is none.</summary>
    static double? HeightAt(ImportedPart part, double x, double z)
    {
        for (int i = 0; i < part.Indices.Count; i += 3)
        {
            var a = part.Positions[part.Indices[i]];
            var b = part.Positions[part.Indices[i + 1]];
            var c = part.Positions[part.Indices[i + 2]];
            double area = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
            if (Math.Abs(area) < 1e-9) continue;
            double u = ((x - a.X) * (c.Z - a.Z) - (z - a.Z) * (c.X - a.X)) / area;
            double v = ((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area;
            if (u >= 0 && v >= 0 && u + v <= 1) return a.Y + (b.Y - a.Y) * u + (c.Y - a.Y) * v;
        }
        return null;
    }

    /// <summary>A tile of 256 m, so a sample is a metre, with a cliff of 20 m that runs across its cells aslant.</summary>
    static TerrainMesh.Tile Cliff(Func<int, int, bool>? hole = null) => new()
    {
        Name = "a", Edge = 256, Layers = new int[Size * Size],
        Heights = Enumerable.Range(0, Size * Size).Select(i => 10 + 20 * Math.Clamp((i % Size + 2 * (i / Size) - 300) / 6f, 0f, 1f)).ToArray(),
        Holes = hole is null ? null : Enumerable.Range(0, Size * Size).Select(i => hole(i % Size, i / Size)).ToArray(),
    };

    [Fact]
    public void ACliffIsDrawnAsItIsAndNotAsARowOfTeeth()
    {
        var tile = Cliff();
        var part = TerrainMesh.Build([tile], 1, 1, (0, 0, 0), null, new Dictionary<string, int> { ["a"] = 16 });
        for (int z = 81; z < 120; z += 3)
        for (int x = 65; x < 144; x += 3)
            Assert.InRange(HeightAt(part, x - 128, z - 128)!.Value - tile.Heights[z * Size + x], -4.001, 4.001);
        // Flat ground keeps its large cells: far fewer triangles than two for every sample.
        Assert.Equal(1, Over(part, 10.3 - 128, 10.4 - 128));
        Assert.InRange(part.Indices.Count / 3, 512, 40000);
        for (int i = 0; i < part.Indices.Count; i += 3)
        {
            var face = part.Indices.Skip(i).Take(3).ToArray();
            if (face.Select(v => (part.Positions[v].X, part.Positions[v].Z)).Distinct().Count() == 3)
                Assert.Equal([0, 1, 2], face.Select(v => part.MaterialCorner![v]).Order());
        }
    }

    [Fact]
    public void CellsOfDifferentSquaresMeetWithoutCracks()
    {
        // The opening gives cells of single samples among the cliff's and the flat ones.
        static bool Hole(int x, int z) => x is >= 84 and < 90 && z is >= 100 and < 104;
        var part = TerrainMesh.Build([Cliff(Hole)], 1, 1, (0, 0, 0), null, new Dictionary<string, int> { ["a"] = 16 });
        const double Aside = 1e-6;
        for (int border = 64; border <= 144; border += 16)
        for (double along = 64.35; along < 144; along += 0.7)
        {
            foreach (var (x0, z0, x1, z1) in new[]
            {
                (border - Aside, along, border + Aside, along),
                (along, border - Aside, along, border + Aside),
            })
            {
                if (Hole((int)x0, (int)z0) || Hole((int)x1, (int)z1)) continue;
                double one = HeightAt(part, x0 - 128, z0 - 128)!.Value, other = HeightAt(part, x1 - 128, z1 - 128)!.Value;
                Assert.Equal(one, other, 0.001);
            }
        }
    }
}
