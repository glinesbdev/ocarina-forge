using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>Made-up fonts in the way of the game's, for tests: nothing of the game's is in them.</summary>
static class SyntheticFonts
{
    /// <summary>An OpenType font of our own with the ten digits, each a frame (an outline with a hole) of 400 by 700 in a line of 1000. Every one is as wide as asked.</summary>
    public static byte[] Digits(short wide)
    {
        static byte[] Two(params int[] numbers) => [.. numbers.SelectMany(number => new[] { (byte)(number >> 8), (byte)number })];
        static byte[] Four(int number) => Two(number >> 16, number & 0xffff);
        // (a dictionary's and an outline's number of two bytes, and a list of pieces)
        static byte[] Number(int number) => [28, .. Two(number)];
        static byte[] Index(params byte[][] items) => [.. Two(items.Length), 2, .. Two([1, .. items.Select((_, i) => 1 + items.Take(i + 1).Sum(item => item.Length))]), .. items.SelectMany(item => item)];
        byte[] frame = [.. Number(0), .. Number(0), 21, .. Number(400), .. Number(700), .. Number(-400), 6, .. Number(100), .. Number(-600), 21, .. Number(200), .. Number(500), .. Number(-200), 6, 14];
        byte[] Start(int glyphs) => [1, 0, 4, 2, .. Index("Own"u8.ToArray()), .. Index([.. Number(glyphs), 17]), 0, 0, 0, 0];
        byte[] cff = [.. Start(Start(0).Length), .. Index([[14], .. Enumerable.Repeat(frame, 10)])];
        byte[] cmap = [.. Two(0, 1, 3, 1), .. Four(12), .. Two(4, 32, 0, 4, 4, 1, 0, '9', 0xffff, 0, '0', 0xffff, 1 - '0', 1, 0, 0)];
        (string Name, byte[] Data)[] tables =
        [
            ("CFF ", cff), ("cmap", cmap), ("head", [.. new byte[18], .. Two(1000), .. new byte[34]]), ("hhea", [.. new byte[4], .. Two(800, -200), .. new byte[26], .. Two(1)]),
            ("hmtx", [.. Two(wide, 0), .. new byte[20]]), ("maxp", [0, 0, 0x50, 0, .. Two(11)]),
        ];
        var directory = new List<byte>([.. "OTTO"u8, .. Two(tables.Length, 0, 0, 0)]);
        var data = new List<byte>();
        foreach (var (name, table) in tables)
        {
            directory.AddRange([.. name.Select(letter => (byte)letter), 0, 0, 0, 0, .. Four(12 + tables.Length * 16 + data.Count), .. Four(table.Length)]);
            data.AddRange([.. table, .. new byte[(4 - table.Length % 4) % 4]]);
        }
        return [.. directory, .. data];
    }

    /// <summary>Puts one in a dump for each of the game's two for numbers.</summary>
    public static void WriteNumbers(string dump)
    {
        string folder = Path.Combine(dump, "romfs", GameFontReader.Folder);
        Directory.CreateDirectory(folder);
        foreach (string name in GameFonts.Numbers) File.WriteAllBytes(Path.Combine(folder, name + ".bfotf"), GameFontReader.Close(Digits(500), 0x1234567));
    }
}
