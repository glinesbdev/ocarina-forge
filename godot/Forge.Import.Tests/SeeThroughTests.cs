using System.Buffers.Binary;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class SeeThroughTests
{
    static byte[] Block(ushort first, ushort second, uint indices)
    {
        var block = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(block, first);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(2), second);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), indices);
        return block;
    }

    static CompressedTexture Picture(params byte[][] blocks) => new()
    {
        Name = "Leaf_Alb", Width = 4 * blocks.Length, Height = 4, FormatId = 0x1A06, Codec = GpuCodec.Bc1, Srgb = true,
        BlockW = 4, BlockH = 4, BytesPerBlock = 8, Blocks = blocks.SelectMany(block => block).ToArray(),
    };

    /// <summary>A pixel's colour index and alpha in a BC3 block.</summary>
    static (uint Colour, int Alpha) Pixel(byte[] blocks, int block, int pixel)
    {
        var at = blocks.AsSpan(block * 16, 16);
        ulong alphas = BinaryPrimitives.ReadUInt64LittleEndian(at) >> 16;
        int alpha = (int)(alphas >> (pixel * 3) & 7);
        Assert.InRange(alpha, 0, 1);
        return (BinaryPrimitives.ReadUInt32LittleEndian(at[12..]) >> (pixel * 2) & 3, at[alpha]);
    }

    [Fact]
    public void ASeeThroughPixelGetsNoAlphaAndTheRestKeepTheirColours()
    {
        // The first pixels are 0, 1, 2 (half way) and 3 (see-through), and the rest are 0.
        var image = Picture(Block(0x1234, 0x5678, 0b11_10_01_00), Block(0x5678, 0x1234, 0xE4E4E4E4));
        Assert.True(SeeThrough.Has(image));
        var made = SeeThrough.ForGodot(image);

        Assert.Equal((GpuCodec.Bc3, 0x1C06, 16, true), (made.Codec, made.FormatId, made.BytesPerBlock, made.Srgb));
        Assert.Equal((image.Name, image.Width, image.Height, 32), (made.Name, made.Width, made.Height, made.Blocks.Length));
        Assert.Equal((0u, 255), Pixel(made.Blocks, 0, 0));
        Assert.Equal((1u, 255), Pixel(made.Blocks, 0, 1));
        Assert.Equal((2u, 255), Pixel(made.Blocks, 0, 2));
        Assert.Equal((0u, 0), Pixel(made.Blocks, 0, 3));
        Assert.Equal((0u, 255), Pixel(made.Blocks, 0, 15));
        // A block of four colours has nothing see-through, and is the same block.
        for (int i = 0; i < 16; i++) Assert.Equal(((uint)i % 4, 255), Pixel(made.Blocks, 1, i));
        Assert.Equal(image.Blocks[8..], made.Blocks[24..]);
    }

    [Fact]
    public void APictureWithNothingSeeThroughStaysAsItIs()
    {
        // Index 3 is a colour where the first colour is the larger one; the other block has none.
        var solid = Picture(Block(0x5678, 0x1234, 0xFFFFFFFF), Block(0x1234, 0x5678, 0xAAAAAAAA));
        Assert.False(SeeThrough.Has(solid));
        Assert.Same(solid, SeeThrough.ForGodot(solid));

        var other = new CompressedTexture { Codec = GpuCodec.Bc7, Blocks = new byte[16] };
        Assert.Same(other, SeeThrough.ForGodot(other));
    }
}
