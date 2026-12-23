using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// Pictures whose pixels are see-through by BC1's own marking: in a block whose first colour is not the larger one,
/// index 3 is no colour at all. Godot draws every BC1 pixel solid, so such a picture is stored as BC3, which has an
/// alpha of its own. The colours stay as they are, except that a pixel half way between a block's two is a third.
/// </summary>
public static class SeeThrough
{
    /// <summary>Goes into the hash of a picture that is stored as BC3, so a project from before then writes it again.</summary>
    public const string Version = "bc1-alpha-1";

    public static bool Has(CompressedTexture image)
    {
        if (image.Codec != GpuCodec.Bc1) return false;
        for (int at = 0; at + 8 <= image.Blocks.Length; at += 8)
        {
            var block = image.Blocks.AsSpan(at, 8);
            if (!ThreeColours(block)) continue;
            uint indices = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
            // Both bits of an index are set.
            if ((indices & (indices >> 1) & 0x55555555) != 0) return true;
        }
        return false;
    }

    /// <summary>The picture as Godot draws it right: BC3 when it has see-through pixels, else the one given.</summary>
    public static CompressedTexture ForGodot(CompressedTexture image)
    {
        if (!Has(image)) return image;
        var blocks = new byte[image.Blocks.Length / 8 * 16];
        for (int i = 0; i < blocks.Length / 16; i++)
            Block(image.Blocks.AsSpan(i * 8, 8), blocks.AsSpan(i * 16, 16));
        return new CompressedTexture
        {
            Name = image.Name,
            Width = image.Width,
            Height = image.Height,
            FormatId = image.FormatId - 0x1A00 + 0x1C00,
            Codec = GpuCodec.Bc3,
            Srgb = image.Srgb,
            BlockW = 4,
            BlockH = 4,
            BytesPerBlock = 16,
            Blocks = blocks,
            MipCount = image.MipCount,
            Layer = image.Layer,
            Note = image.Note,
        };
    }

    static bool ThreeColours(ReadOnlySpan<byte> block) =>
        BinaryPrimitives.ReadUInt16LittleEndian(block) <= BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);

    static void Block(ReadOnlySpan<byte> from, Span<byte> to)
    {
        // Alpha: index 0 is 255 and index 1 is 0, three bits a pixel.
        to[0] = 255;
        from[..4].CopyTo(to[8..]);
        uint indices = BinaryPrimitives.ReadUInt32LittleEndian(from[4..]);
        if (ThreeColours(from))
        {
            uint colours = 0;
            ulong alpha = 0;
            for (int i = 0; i < 16; i++)
            {
                uint index = indices >> (i * 2) & 3;
                if (index == 3)
                {
                    // It keeps a colour of the block, so the picture's edge does not darken.
                    alpha |= 1ul << (i * 3);
                    index = 0;
                }
                // Half way: BC3 has a third of the way from either end, taken in turns.
                else if (index == 2) index += (uint)(i + i / 4) & 1;
                colours |= index << (i * 2);
            }
            indices = colours;
            for (int i = 0; i < 6; i++) to[2 + i] = (byte)(alpha >> (i * 8));
        }
        BinaryPrimitives.WriteUInt32LittleEndian(to[12..], indices);
    }
}
