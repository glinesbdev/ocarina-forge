using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class MeshTextureTests
{
    [Fact]
    public void ATextureFileHoldsTheImageBlockLinearWithItsMipChain()
    {
        // (a 16 by 8 picture whose every pixel is its own)
        var rgba = new byte[16 * 8 * 4];
        for (int i = 0; i < rgba.Length; i++) rgba[i] = (byte)(i * 7);
        byte[] file = BntxWriter.Write("Forge_A1B2C3D4_Alb", true, [2, 5, 0, 1], rgba, 16, 8);

        Assert.Equal("BNTX", Encoding.ASCII.GetString(file, 0, 4));
        Assert.Equal(0x0004_0101u, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8)));
        Assert.Equal("Ounc", Encoding.ASCII.GetString(file, 0x20, 4));
        Assert.Equal(file.Length, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x1C)));
        var texture = BntxReader.Read(file).Single();
        Assert.Equal(("Forge_A1B2C3D4_Alb", 16, 8, BntxWriter.Rgba8Srgb), (texture.Name, texture.Width, texture.Height, texture.FormatId));
        Assert.Equal(5, texture.MipCount);
        int brti = (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(0x28))));
        Assert.Equal(new byte[] { 2, 5, 0, 1 }, file.AsSpan(brti + 0x58, 4).ToArray());

        // (the first level at 0x1000, in the Switch 2's GOB order: the pixels read back as they were)
        var level = BlockLinear.Deswizzle(16, 8, 1, 1, 4, 0, 0, file.AsSpan(0x1000), BlockLinear.Switch2);
        Assert.Equal(rgba, level);
    }

    [Fact]
    public void ALargePictureIsHalvedAndSrgbIsAveragedInLinearLight()
    {
        // (4096 across: halved once to the most kept; black and white columns average to sRGB 188, not 128)
        var rgba = new byte[4096 * 2 * 4];
        for (int x = 0; x < 4096; x++)
            for (int y = 0; y < 2; y++)
                for (int c = 0; c < 4; c++) rgba[(y * 4096 + x) * 4 + c] = x % 2 == 0 ? (byte)0 : (byte)255;
        byte[] file = BntxWriter.Write("Forge_Wide_Picture", true, BntxWriter.AsItIs, rgba, 4096, 2);
        var texture = BntxReader.Read(file).Single();
        Assert.Equal((BntxWriter.MostStored, 1), (texture.Width, texture.Height));
        var level = BlockLinear.Deswizzle(2048, 1, 1, 1, 4, 0, 0, file.AsSpan(0x1000), BlockLinear.Switch2);
        Assert.Equal(new byte[] { 188, 188, 188, 128 }, level.AsSpan(0, 4).ToArray());

        Assert.Throws<ImportException>(() => BntxWriter.Write("", true, BntxWriter.AsItIs, new byte[4], 1, 1));
        Assert.Throws<ImportException>(() => BntxWriter.Write("x", true, BntxWriter.AsItIs, new byte[3], 1, 1));
    }

    [Fact]
    public void APngIsReadThroughEachRowFilterAndItsPalette()
    {
        // (three rows of RGB, filtered Sub, Up and Paeth; then a palette image with a see-through colour)
        byte[][] rows =
        [
            [10, 20, 30, 40, 50, 60],
            [11, 22, 33, 44, 55, 66],
            [200, 100, 0, 1, 2, 3],
        ];
        var (rgba, width, height) = PngImage.Decode(Png(2, 3, 2, rows, [1, 2, 4]));
        Assert.Equal((2, 3), (width, height));
        Assert.Equal(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255, 11, 22, 33, 255, 44, 55, 66, 255, 200, 100, 0, 255, 1, 2, 3, 255 }, rgba);

        var palette = Png(2, 1, 3, [[1, 0]], [0], plte: [9, 9, 9, 250, 128, 7], trns: [0]);
        Assert.Equal(new byte[] { 250, 128, 7, 255, 9, 9, 9, 0 }, PngImage.Decode(palette).Rgba);

        Assert.Throws<ImportException>(() => PngImage.Decode([1, 2, 3]));
    }

    [Fact]
    public void ATextureNameIsChangedInPlaceInTheModelsStringTable()
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var (renamed, done) = BfresStrings.Rename(tree, new Dictionary<string, string> { ["Bark_Alb"] = "Forg_Alb", ["Nothing"] = "Nothin2" });
        Assert.Equal(["Bark_Alb"], done);
        Assert.Equal(tree.Length, renamed.Length);
        var textures = BfresReader.Read(renamed)[0].Parts.SelectMany(part => part.Binds).Select(bind => bind.Texture).ToList();
        Assert.Contains("Forg_Alb", textures);
        Assert.DoesNotContain("Bark_Alb", textures);
        Assert.Throws<ImportException>(() => BfresStrings.Rename(tree, new Dictionary<string, string> { ["Bark_Alb"] = "Longer_Alb" }));
    }

    [Fact]
    public void AModelsCopyIsGivenANameOfItsOwnInPlace()
    {
        var model = new byte[0x60];
        "FRES"u8.CopyTo(model);
        model[0x20] = 0x40;
        model[0x40] = 13;
        "Obj_Zz.Obj_Zz"u8.CopyTo(model.AsSpan(0x42));
        Assert.Equal("Obj_Zz.Obj_Zz", BfresStrings.FileName(model));
        byte[] first = BfresStrings.OwnFileName(model, "Forge_Obj_Zz")!, second = BfresStrings.OwnFileName(model, "Forge_Obj_Yy")!;
        Assert.Matches(@"\AF[0-9A-F]{5}\.Obj_Zz\z", BfresStrings.FileName(first)!);
        Assert.NotEqual(BfresStrings.FileName(first), BfresStrings.FileName(second));
        Assert.Equal(first, BfresStrings.OwnFileName(model, "Forge_Obj_Zz"));
        Assert.Equal(model.Length, first.Length);
        Assert.Equal(model[0x48..], first[0x48..]);
        // (too short a project's name, and no name)
        model[0x40] = 6;
        "Zz.Zzz"u8.CopyTo(model.AsSpan(0x42));
        Assert.Null(BfresStrings.OwnFileName(model, "Forge_Zz"));
        Assert.Null(BfresStrings.OwnFileName(new byte[0x60], "Forge_Zz"));
    }

    /// <summary>A PNG of rows (each colour type's samples), each row filtered with its filter.</summary>
    static byte[] Png(int width, int height, byte type, byte[][] rows, byte[] filters, byte[]? plte = null, byte[]? trns = null)
    {
        int bpp = type == 2 ? 3 : 1;
        var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(filters[y]);
            for (int i = 0; i < rows[y].Length; i++)
            {
                int left = i >= bpp ? rows[y][i - bpp] : 0, up = y > 0 ? rows[y - 1][i] : 0, corner = y > 0 && i >= bpp ? rows[y - 1][i - bpp] : 0;
                int p = left + up - corner, pa = Math.Abs(p - left), pb = Math.Abs(p - up), pc = Math.Abs(p - corner);
                int predicted = filters[y] switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => pa <= pb && pa <= pc ? left : pb <= pc ? up : corner,
                    _ => 0,
                };
                raw.WriteByte((byte)(rows[y][i] - predicted));
            }
        }
        var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw.ToArray());
        var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string kind, byte[] body)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
            png.Write(length);
            png.Write(Encoding.ASCII.GetBytes(kind));
            png.Write(body);
            png.Write(new byte[4]);
        }
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = type;
        Chunk("IHDR", header);
        if (plte is not null) Chunk("PLTE", plte);
        if (trns is not null) Chunk("tRNS", trns);
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        return png.ToArray();
    }
}
