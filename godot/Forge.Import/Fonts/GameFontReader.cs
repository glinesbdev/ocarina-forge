using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// The game's fonts: plain OpenType files, whose words are changed with a key that the first word of the file tells. After it comes
/// the size of the font, changed the same way and with its bytes the other way round (<c>docs/formats/fonts.md</c>).
/// </summary>
public static class GameFontReader
{
    public const string Folder = "Font2/Scalable";

    /// <summary>What the first word of an open file would be.</summary>
    const uint First = 0x18029A7F;
    const int Header = 8;

    /// <summary>The file of a font in a dump, or null when it has none.</summary>
    public static string? FileOf(DumpFolder dump, string name) =>
        dump.Files(Folder, $"{name}.*").Where(file => Path.GetFileName(file).Split('.') is var parts && parts[0] == name && parts.Any(part => part is "bfotf" or "bfttf")).Order(StringComparer.Ordinal).FirstOrDefault();

    /// <summary>The OpenType file in one of the game's.</summary>
    /// <exception cref="ImportException">It is no font of the game's.</exception>
    public static byte[] Open(byte[] file)
    {
        if (file.Length < Header + 4 || file.Length % 4 != 0) throw new ImportException("a font of the game's is made of words of four bytes, and this is not");
        uint key = BinaryPrimitives.ReadUInt32LittleEndian(file) ^ First;
        uint size = BinaryPrimitives.ReverseEndianness(BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)) ^ key);
        if (size > file.Length - Header || size < 4) throw new ImportException("this is not one of the game's fonts: its size is not the file's");
        byte[] font = file[Header..];
        Change(font, key);
        if (!font.AsSpan(0, 4).SequenceEqual("OTTO"u8) && !font.AsSpan(0, 4).SequenceEqual((ReadOnlySpan<byte>)[0, 1, 0, 0])) throw new ImportException("this is not one of the game's fonts: no OpenType font is in it");
        return font[..(int)size];
    }

    /// <summary>A font as the game has its own, for a made-up dump.</summary>
    public static byte[] Close(byte[] font, uint key)
    {
        var file = new byte[Header + (font.Length + 3) / 4 * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(file, First ^ key);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), BinaryPrimitives.ReverseEndianness((uint)font.Length) ^ key);
        font.CopyTo(file, Header);
        Change(file.AsSpan(Header), key);
        return file;
    }

    static void Change(Span<byte> words, uint key)
    {
        for (int at = 0; at < words.Length; at += 4) BinaryPrimitives.WriteUInt32LittleEndian(words[at..], BinaryPrimitives.ReadUInt32LittleEndian(words[at..]) ^ key);
    }
}
