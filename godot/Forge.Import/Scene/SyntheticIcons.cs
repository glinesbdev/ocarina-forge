using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>Icons made up for a test dump, in the files the game has its own in. Nothing of the game's is in them.</summary>
public static class SyntheticIcons
{
    const int Rgba8 = 0x0B06, Bc4 = 0x1D01;

    /// <summary>An item's icon, whole, 16 by 8.</summary>
    public const string Item = "Item_MoonDisc";

    /// <summary>One of the map's, 300 by 8, which is wider than a menu's may be.</summary>
    public const string Map = "MapIconWell_00";

    /// <summary>One of the menus': a mask of 8 by 8 with only its left half drawn, so 4 by 8 as an icon.</summary>
    public const string Dot = "DotMask_00";

    /// <summary>A piece of a frame, 300 by 8, with only its first 150 drawn: whole for a frame, and too wide for an icon.</summary>
    public const string Frame = "NextActionWinBg_00";

    public static void Write(string dump)
    {
        string romfs = Path.Combine(dump, "romfs"), items = Path.Combine(romfs, GameIconReader.ItemFolder), menus = Path.Combine(romfs, GameIconReader.MenuFolder);
        Directory.CreateDirectory(items);
        Directory.CreateDirectory(menus);
        File.WriteAllBytes(Path.Combine(items, Item + ".bntx"), BntxReader.WriteLinear("Whole", 16, 8, Rgba8, Plain(16, 8, 10, 20, 30)));
        // (a name that Longshot does not take)
        File.WriteAllBytes(Path.Combine(items, "Item-Odd.bntx"), BntxReader.WriteLinear("Odd", 8, 8, Rgba8, Plain(8, 8, 1, 2, 3)));
        // (the menus of an older version, which nothing is read from)
        File.WriteAllBytes(Path.Combine(menus, "Common.Product.99.Test.bntx"), Container(("Old_00", 8, 8, Rgba8, Plain(8, 8, 1, 2, 3))));
        File.WriteAllBytes(Path.Combine(menus, "Common.Product.110.Test.bntx"), Menus());
    }

    public static byte[] Menus() => Container(
        (Map, 300, 8, Rgba8, Plain(300, 8, 40, 50, 60)),
        ("Wide_00", 300, 8, Rgba8, Plain(300, 8, 1, 2, 3)),
        ("Has^Frame", 8, 8, Rgba8, Plain(8, 8, 1, 2, 3)),
        (Dot, 8, 8, Bc4, Mask()),
        (Frame, 300, 8, Rgba8, [.. Enumerable.Range(0, 300 * 8).SelectMany(at => new byte[] { 70, 80, 90, (byte)(at % 300 < 150 ? 255 : 0) })]),
        ("Clear_00", 4, 4, Rgba8, new byte[4 * 4 * 4]));

    static byte[] Plain(int width, int height, byte red, byte green, byte blue) => [.. Enumerable.Range(0, width * height).SelectMany(_ => new byte[] { red, green, blue, 255 })];

    /// <summary>Two blocks across and two down: full, and empty.</summary>
    static byte[] Mask()
    {
        byte[] full = [255, 0, 0, 0, 0, 0, 0, 0], empty = [255, 0, 0x49, 0x92, 0x24, 0x49, 0x92, 0x24];
        return [.. full, .. empty, .. full, .. empty];
    }

    /// <summary>Several textures in one file: each as <see cref="BntxReader.WriteLinear"/> has it, one after the other, and a table of all of them.</summary>
    public static byte[] Container(params (string Name, int Width, int Height, int Format, byte[] Blocks)[] textures)
    {
        var file = new List<byte>(new byte[0x40]);
        var headers = new List<long>();
        foreach (var (name, width, height, format, blocks) in textures)
        {
            byte[] one = BntxReader.WriteLinear(name, width, height, format, blocks);
            int start = file.Count, header = (int)Read(one, one.Length - 8), mips = (int)Read(one, header + 0x70);
            foreach (int at in new[] { header + 0x60, header + 0x70, mips }) BinaryPrimitives.WriteInt64LittleEndian(one.AsSpan(at), Read(one, at) + start);
            file.AddRange(one);
            headers.Add(start + header);
        }
        int table = file.Count;
        foreach (long header in headers) file.AddRange(BitConverter.GetBytes(header));
        byte[] all = [.. file];
        "BNTX"u8.CopyTo(all);
        (all[0x0C], all[0x0D]) = (0xFF, 0xFE);
        BinaryPrimitives.WriteInt32LittleEndian(all.AsSpan(0x24), textures.Length);
        BinaryPrimitives.WriteInt64LittleEndian(all.AsSpan(0x28), table);
        return all;

        static long Read(byte[] data, int at) => BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(at));
    }
}
