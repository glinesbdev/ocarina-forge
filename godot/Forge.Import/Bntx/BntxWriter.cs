using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// A game texture file (<c>Tex/&lt;name&gt;.bntx</c>, before zstd) of one 2D RGBA8 image of the mod's own, laid out as the
/// game's files are (read from them, 2026-12-22): header version 4.1.1, platform <c>Ounc</c>, one BRTI, the texture data
/// in a BRTD from 0x1000, a relocation table after it. Each level is block-linear in the Switch 2's GOB order (which
/// the game's 4- and 8-byte textures read smooth in, as its 16-byte ones), with a block height of one GOB, and the mip
/// chain goes down to 1x1, each level the one above it halved.
/// </summary>
public static class BntxWriter
{
    /// <summary>R8G8B8A8, its colour in sRGB (pictures) or as it is (normals, roughness and other data).</summary>
    public const int Rgba8Srgb = 0x0B06, Rgba8Unorm = 0x0B01;

    /// <summary>The most pixels a side taken, the most kept (a larger picture is halved to it), and the most bytes of a name.</summary>
    public const int MostSide = 8192, MostStored = 2048, MostName = 127;

    /// <summary>A channel's source as a BRTI names it: zero, one, red, green, blue, alpha.</summary>
    public static readonly byte[] AsItIs = [2, 3, 4, 5];

    const int Platform = 0x20, Pool = 0x58, InfoTable = 0x198, Strings = 0x1A0, NameAt = 0x1B8, DataBlock = 0xFF0,
        Data = 0x1000, TextureHead = 0xA0, GobBytes = 512;

    /// <summary>
    /// The texture file of an RGBA8 image (rows top first, 4 bytes a pixel), named <paramref name="name"/>.
    /// <paramref name="channels"/> are its channels' sources as the game's texture of that use has them (a normal map
    /// is read from red and alpha, a roughness map from red).
    /// </summary>
    public static byte[] Write(string name, bool srgb, byte[] channels, byte[] rgba, int width, int height)
    {
        if (name.Length == 0 || name.Length > MostName || name.Any(c => c is '\0' or > '~'))
            throw new ImportException($"a texture's name is 1 to {MostName} plain characters");
        if (width < 1 || height < 1 || width > MostSide || height > MostSide || rgba.Length != width * height * 4)
            throw new ImportException($"a texture is 1 to {MostSide} pixels a side");
        if (channels.Length != 4 || channels.Any(c => c > 5)) throw new ImportException("a texture names four channel sources");

        // (the levels: each one's place in the data, laid out block-linear)
        var levels = new List<byte[]>();
        var image = rgba;
        int w = width, h = height;
        // (a picture over MostStored a side is halved first: RGBA8 is not compressed)
        while (w > MostStored || h > MostStored) (image, w, h) = Halve(image, w, h, srgb);
        (width, height) = (w, h);
        while (true)
        {
            levels.Add(Tile(image, w, h));
            if (w == 1 && h == 1) break;
            (image, w, h) = Halve(image, w, h, srgb);
        }
        int dataBytes = levels.Sum(level => level.Length);
        byte[] nameBytes = Encoding.ASCII.GetBytes(name);
        int dict = Align(NameAt + 2 + nameBytes.Length + 1, 8);
        int texture = dict + 0x28;
        int levelTable = texture + TextureHead + 0x200;
        if (levelTable + 8 * levels.Count > DataBlock) throw new ImportException($"{name} is too long a texture name");
        int relocations = Align(Data + dataBytes, 0x1000);
        bool one = levels.Count == 1;
        int entries = one ? 5 : 6;
        var file = new byte[relocations + 0x10 + 2 * 0x18 + entries * 8];

        // (the file's header and the platform's block)
        Ascii(file, 0, "BNTX");
        U32(file, 0x08, 0x0004_0101);
        U16(file, 0x0C, 0xFEFF);
        file[0x0E] = 0x0C;
        file[0x0F] = 0x40;
        U32(file, 0x10, NameAt + 2);
        U16(file, 0x16, Strings);
        U32(file, 0x18, relocations);
        U32(file, 0x1C, file.Length);
        Ascii(file, Platform, "Ounc");
        U32(file, Platform + 4, 1);
        U64(file, Platform + 0x08, InfoTable);
        U64(file, Platform + 0x10, DataBlock);
        U64(file, Platform + 0x18, dict);
        U64(file, Platform + 0x20, Pool);
        U64(file, InfoTable, texture);

        // (the strings: the dictionary's empty root key, then the name)
        Ascii(file, Strings, "_STR");
        U32(file, Strings + 4, texture - Strings);
        U64(file, Strings + 8, texture - Strings);
        U32(file, Strings + 0x10, 1);
        U16(file, NameAt, nameBytes.Length);
        nameBytes.CopyTo(file, NameAt + 2);

        // (the name's dictionary: a radix tree of one key, its node testing the key's first set bit)
        Ascii(file, dict, "_DIC");
        U32(file, dict + 4, 1);
        U32(file, dict + 8, 0xFFFF_FFFF);
        U16(file, dict + 12, 1);
        U64(file, dict + 16, Strings + 0x14);
        U32(file, dict + 24, FirstBit(nameBytes));
        U16(file, dict + 30, 1);
        U64(file, dict + 32, NameAt);

        // (the texture's description)
        Ascii(file, texture, "BRTI");
        U32(file, texture + 4, DataBlock - texture);
        U64(file, texture + 8, DataBlock - texture);
        file[texture + 0x10] = 0x09;
        file[texture + 0x11] = 2;
        U16(file, texture + 0x16, levels.Count);
        U32(file, texture + 0x18, 1);
        U32(file, texture + 0x1C, srgb ? Rgba8Srgb : Rgba8Unorm);
        U32(file, texture + 0x20, 0x21);
        U32(file, texture + 0x24, width);
        U32(file, texture + 0x28, height);
        U32(file, texture + 0x2C, 1);
        U32(file, texture + 0x30, 1);
        U32(file, texture + 0x38, 0x0001_00C9);
        U32(file, texture + 0x50, dataBytes);
        U32(file, texture + 0x54, 0x200);
        channels.CopyTo(file, texture + 0x58);
        file[texture + 0x5C] = 1;
        U64(file, texture + 0x60, NameAt);
        U64(file, texture + 0x68, Platform);
        U64(file, texture + 0x70, levelTable);
        U64(file, texture + 0x80, texture + TextureHead);
        U64(file, texture + 0x88, texture + TextureHead + 0x100);
        int at = Data;
        for (int level = 0; level < levels.Count; level++)
        {
            U64(file, levelTable + 8 * level, at);
            levels[level].CopyTo(file, at);
            at += levels[level].Length;
        }
        Ascii(file, DataBlock, "BRTD");
        U64(file, DataBlock + 8, relocations - DataBlock);

        // (the relocation table: the pointers before the data in one section, the data's in another)
        int r = relocations;
        Ascii(file, r, "_RLT");
        U32(file, r + 4, relocations);
        U32(file, r + 8, 2);
        U32(file, r + 0x1C, levelTable + 8 * levels.Count);
        U32(file, r + 0x24, 4);
        U32(file, r + 0x30, DataBlock);
        U32(file, r + 0x34, relocations - DataBlock);
        U32(file, r + 0x38, 4);
        U32(file, r + 0x3C, one ? 1 : 2);
        int entry = r + 0x40;
        void Entry(int from, int structs, int pointers, int skip)
        {
            U32(file, entry, from);
            U16(file, entry + 4, structs);
            file[entry + 6] = (byte)pointers;
            file[entry + 7] = (byte)skip;
            entry += 8;
        }
        Entry(Platform + 0x08, 2, 1, (InfoTable - Platform - 0x08) / 8 - 1);
        Entry(Platform + 0x18, 2, 2, (texture + 0x80 - Platform - 0x18) / 8 - 2);
        Entry(dict + 16, 2, 1, 1);
        Entry(texture + 0x60, 1, 3, 0);
        if (one) Entry(Platform + 0x10, 2, 1, (levelTable - Platform - 0x10) / 8 - 1);
        else
        {
            Entry(Platform + 0x10, 1, 1, 0);
            Entry(levelTable, 1, levels.Count, 0);
        }
        return file;
    }

    /// <summary>One level's pixels block-linear: GOBs of 64 bytes by 8 rows, one GOB a block, in the Switch 2's order.</summary>
    static byte[] Tile(byte[] pixels, int width, int height)
    {
        int rowBytes = width * 4;
        int across = (rowBytes + 63) / 64;
        var tiled = new byte[across * ((height + 7) / 8) * GobBytes];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < rowBytes; x += 4)
            {
                int gob = (y / 8) * across + x / 64;
                int inGob = (((x & 63) >> 5) << 8) | (((y & 7) >> 2) << 7) | (((x & 31) >> 4) << 6) | (((y >> 1) & 1) << 5)
                    | ((y & 1) << 4) | (x & 15);
                Buffer.BlockCopy(pixels, y * rowBytes + x, tiled, gob * GobBytes + inGob, 4);
            }
        return tiled;
    }

    /// <summary>The level below: each pixel the mean of the two by two above it, sRGB colour in linear light.</summary>
    static (byte[] Pixels, int Width, int Height) Halve(byte[] pixels, int width, int height, bool srgb)
    {
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
        var half = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                {
                    int x0 = Math.Min(2 * x, width - 1), x1 = Math.Min(2 * x + 1, width - 1);
                    int y0 = Math.Min(2 * y, height - 1), y1 = Math.Min(2 * y + 1, height - 1);
                    int a = pixels[(y0 * width + x0) * 4 + c], b = pixels[(y0 * width + x1) * 4 + c];
                    int d = pixels[(y1 * width + x0) * 4 + c], e = pixels[(y1 * width + x1) * 4 + c];
                    half[(y * w + x) * 4 + c] = srgb && c < 3
                        ? ToSrgb((Linear[a] + Linear[b] + Linear[d] + Linear[e]) / 4)
                        : (byte)((a + b + d + e + 2) / 4);
                }
        return (half, w, h);
    }

    static readonly double[] Linear = Enumerable.Range(0, 256)
        .Select(v => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4)).ToArray();

    static byte ToSrgb(double value)
    {
        value = Math.Clamp(value, 0, 1);
        double s = value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp((int)(s * 255 + 0.5), 0, 255);
    }

    /// <summary>The first bit set in a key, bit i being bit i % 8 of its byte length - 1 - i / 8 (the game's dictionaries).</summary>
    static int FirstBit(byte[] key)
    {
        for (int i = 0; i < key.Length * 8; i++)
            if (((key[key.Length - 1 - i / 8] >> (i % 8)) & 1) != 0) return i;
        throw new ImportException("a texture's name has no set bit");
    }

    static int Align(int value, int to) => (value + to - 1) / to * to;
    static void Ascii(byte[] b, int at, string text) => Encoding.ASCII.GetBytes(text).CopyTo(b, at);
    static void U16(byte[] b, int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), (ushort)value);
    static void U32(byte[] b, int at, long value) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), (uint)value);
    static void U64(byte[] b, int at, long value) => BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(at), (ulong)value);
}
