using System.Buffers.Binary;
using System.Numerics;
using Xunit;

namespace OcarinaForge.Import.Tests;

public class VolumeStatsFileTests
{
    static readonly byte[] Tail = [5, 1, 2, 44];

    static VolumeStatsFile Sample()
    {
        var file = VolumeStatsFile.Create((-250, 0, -500), (2, 1, 3), (48, 6, 7), Tail);
        var random = new Random(7);
        BigInteger Bits(int width) => new BigInteger(Enumerable.Range(0, (width + 7) / 8)
            .Select(_ => (byte)random.Next(256)).ToArray(), isUnsigned: true) & ((BigInteger.One << width) - 1);
        // Blocks in three cells, two of them neighbours in one cell's tree, one at a cell's far corner.
        (int, int, int)[] places = [(-64, 0, -128), (-63, 0, -128), (-1, 63, -65), (5, 10, 63)];
        foreach (var place in places)
        {
            var block = new VolumeStatsFile.Block(Bits(48), new SortedDictionary<int, VolumeStatsFile.Part>());
            foreach (int octant in new[] { 0, 3, 7 })
            {
                var part = new VolumeStatsFile.Part(Bits(6), new SortedDictionary<int, BigInteger>());
                foreach (int leaf in new[] { 1, 2, 6 }) part.Leaves[leaf] = Bits(7);
                block.Parts[octant] = part;
            }
            file.Blocks[place] = block;
        }
        return file;
    }

    [Fact]
    public void WritesAndReadsBack()
    {
        var file = Sample();
        byte[] data = file.Write();
        var back = VolumeStatsFile.Read(data);
        Assert.Equal(file.Origin, back.Origin);
        Assert.Equal(file.Cells, back.Cells);
        Assert.Equal((48, 6, 7), back.Widths);
        Assert.Equal(file.Blocks.Keys, back.Blocks.Keys);
        foreach (var (place, block) in file.Blocks)
        {
            var other = back.Blocks[place];
            Assert.Equal(block.Record, other.Record);
            Assert.Equal(block.Parts.Keys, other.Parts.Keys);
            foreach (var (octant, part) in block.Parts)
            {
                Assert.Equal(part.Record, other.Parts[octant].Record);
                Assert.Equal(part.Leaves, other.Parts[octant].Leaves);
            }
        }
        Assert.Equal(data, back.Write());
    }

    [Fact]
    public void AnEmptyCellIsSixtyEightBytes()
    {
        var file = VolumeStatsFile.Create((0, 0, 0), (2, 4, 2), (48, 6, 7), Tail);
        byte[] data = file.Write();
        Assert.Equal(0x40 + 16 * 68 + 6, data.Length);
        Assert.Equal(32, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x40)));
        Assert.Empty(VolumeStatsFile.Read(data).Blocks);
    }

    [Fact]
    public void RefusesABlockOutsideTheGrid()
    {
        var file = VolumeStatsFile.Create((0, 0, 0), (1, 1, 1), (48, 6, 7), Tail);
        file.Blocks[(64, 0, 0)] = new VolumeStatsFile.Block(0, new SortedDictionary<int, VolumeStatsFile.Part>());
        Assert.Throws<InvalidOperationException>(() => file.Write());
    }

    [Fact]
    public void RefusesAWrongRank()
    {
        byte[] data = Sample().Write();
        // The first cell's level 1 has one mask after level 0's root: give it rank 1.
        int level1 = 0x40 + 4 + 4 + 4 + 4;
        data[level1 + 1] = 1;
        Assert.Throws<ImportException>(() => VolumeStatsFile.Read(data));
    }

    [Theory]
    [InlineData(7, 0b1000100, 4)]
    [InlineData(18, 4L << 12, 4)]
    [InlineData(227, 0, 0)]
    [InlineData(48, 4 | (63L << 42), 4)]
    public void ReadsFlags(int width, long low, int flags)
    {
        var record = width == 227 ? BigInteger.One << 223 : new BigInteger(low);
        Assert.Equal(width == 227 ? 4 : flags, VolumeStatsFile.Flags(record, width));
    }

    [Fact]
    public void FindsTheBlockOfAPoint()
    {
        Assert.Equal((0, 25, -1), VolumeStatsFile.BlockAt(0.5, 99.9, -0.1));
        Assert.Equal(3.90625, VolumeStatsFile.BlockSize);
    }
}
