using System.Buffers.Binary;
using Xunit;

namespace OcarinaForge.Import.Tests;

public class CompoundWaterTests
{
    static WaterBox Box(ushort group, float x, ulong hash = 0) =>
        new(group, [10, 3, 10], [0, 0.5f, 0], [x, 99.9f, -4], 0x1c, hash, group == 0 ? 0 : 0xee15ul, Index: 0,
            Extra: group == 0 ? 0u : 0x41200000u);

    static byte[] GameLayout(params WaterBox[] boxes) =>
        CompoundFixture.WithWater(CompoundFixture.File(new CompoundFixture.Actor(0x51, [1, 2, 3])), boxes);

    [Fact]
    public void ReadsTheBoxesAndWritesTheFileBack()
    {
        byte[] file = GameLayout(Box(0x22e4, 1), Box(0, 2, 0xabc), Box(0x22e4, 3));
        var boxes = CompoundWater.Read(file)!;
        Assert.Equal(3, boxes.Count);
        Assert.Equal((ushort)0x22e4, boxes[0].Group);
        Assert.Equal(0xabcul, boxes[1].Hash);
        Assert.Equal([2f, 99.9f, -4f], boxes[1].Position);
        Assert.Equal(0x41200000u, boxes[2].Extra);
        Assert.Equal(file, CompoundWater.Replace(file, boxes));
    }

    [Fact]
    public void CountsTheBoxesItPuts()
    {
        byte[] file = GameLayout(Box(0x22e4, 1), Box(0x22e4, 3));
        byte[] changed = CompoundWater.Replace(file, [Box(0, 5), Box(0, 6, 0x77), Box(0x22e4, 7)])!;

        var boxes = CompoundWater.Read(changed)!;
        Assert.Equal([5f, 6f, 7f], boxes.Select(box => box.Position[0]));
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(changed.AsSpan(0xCFB0)));
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(changed.AsSpan(0xC54A)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(changed.AsSpan(0xC558 + 0x1A)));
        // The collision itself is unchanged: every section before the water's.
        int water = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x10 + 4 * 11));
        Assert.Equal(water, (int)BinaryPrimitives.ReadUInt32LittleEndian(changed.AsSpan(0x10 + 4 * 11)));
        Assert.Equal(file[0xCFC0..water], changed[0xCFC0..water]);

        byte[] none = CompoundWater.Replace(changed, [])!;
        Assert.Empty(CompoundWater.Read(none)!);
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(none.AsSpan(0xCFB0)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(none.AsSpan(0xC558 + 0x1A)));
    }

    [Fact]
    public void AFileWithNoPlaceForWaterIsLeftAlone()
    {
        // The fixture's own layout has no sections after its compound.
        byte[] file = CompoundFixture.File(new CompoundFixture.Actor(0x51, [1, 2, 3]));
        Assert.Null(CompoundWater.Read(file));
        Assert.Null(CompoundWater.Replace(file, [Box(0, 1)]));
    }
}
