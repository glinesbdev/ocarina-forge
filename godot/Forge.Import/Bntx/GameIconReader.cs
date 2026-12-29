using AssetRipper.TextureDecoder.Bc;
using AssetRipper.TextureDecoder.Rgb.Formats;

namespace OcarinaForge.Import;

/// <summary>A small picture of the game's as RGBA8, rows top first.</summary>
public sealed record GameIcon(string Name, int Width, int Height, byte[] Rgba);

/// <summary>
/// The game's icons as Longshot's <c>&lt;Icon&gt;</c> shows them: an item's (<c>item</c>), and the small pictures of the menus and
/// the map (<c>mapIcon</c>). Which there are, and what is done to them, is as in Longshot's <c>textures.rs</c> and <c>images.rs</c>.
/// </summary>
public static class GameIconReader
{
    public const string ItemFolder = "UI/Tex/Icon", MenuFolder = "UI/Layout2Archive";

    /// <summary>The menus' pictures with this at the start of their name are the map's, of any size. Others are icons when no side is longer than <see cref="IconSide"/>.</summary>
    public const string OfTheMap = "MapIcon";
    public const int IconSide = 256;

    /// <summary>
    /// The pieces of the menus' frames, lines and cursors that Longshot draws whole for a mod (<c>uiTexture:</c>), which are too
    /// large for icons or are cut to what is drawn as such. Longshot's <c>images.rs</c> has the same names.
    /// </summary>
    public static readonly IReadOnlyList<string> FrameNames =
    [
        "ChallengeIndexBg_01", "ChallengeSelect_00", "CmnBtnCursorGlow_00", "CmnBtnCursorLine_00", "LocationDecoLine_01", "NextActionDot_00", "NextActionWinBg_00",
        "NextActionWinBg_01", "NextActionWinBg_02", "NextActionWinDeco_00", "OptionSeparateMark_00", "SelectItemBaseGlow_00", "ValidItemBase_00", "ValidItemBase_01",
    ];

    /// <summary>The longest side Longshot shows a picture with, and the longest name.</summary>
    const int MostSide = 2048, LongestName = 63;

    /// <summary>A pixel is drawn when its alpha is above this.</summary>
    const byte Drawn = 32;

    /// <summary>The items' icons in a dump, a file each, in the order of their names.</summary>
    public static List<string> ItemFiles(DumpFolder dump) => [.. dump.Files(ItemFolder, "*.bntx*").Where(file => Takes(ItemName(file))).Order(StringComparer.Ordinal)];

    public static string ItemName(string file) => Path.GetFileName(file).Split('.')[0];

    /// <summary>The file with the menus' pictures: the newest, since a dump may have those of older versions too. Null for a dump without.</summary>
    public static string? MenuFile(DumpFolder dump) =>
        dump.Files(MenuFolder, "Common.Product.*.bntx*").OrderBy(file => int.TryParse(Path.GetFileName(file).Split('.')[2], out int version) ? version : -1).ThenBy(file => file, StringComparer.Ordinal).LastOrDefault();

    /// <summary>An item's icon, whole. Null when the file has none that Longshot shows.</summary>
    public static GameIcon? Item(byte[] bntx, string name)
    {
        foreach (var (_, width, height, plain, at) in BntxReader.Headers(bntx))
            if (plain) return width > MostSide || height > MostSide ? null : new GameIcon(name, width, height, Decode(BntxReader.ReadTexture(bntx, at)));
        return null;
    }

    /// <summary>The icons among the menus' pictures, each when it is asked for: the file has all of the menus, and most are no icons.</summary>
    public static List<(string Name, Func<GameIcon> Read)> Menus(byte[] bntx) =>
        [.. BntxReader.Headers(bntx)
            .Where(found => found.Plain && Takes(found.Name) && found.Width <= MostSide && found.Height <= MostSide
                && (found.Name.StartsWith(OfTheMap, StringComparison.Ordinal) || found.Width <= IconSide && found.Height <= IconSide))
            .DistinctBy(found => found.Name).OrderBy(found => found.Name, StringComparer.Ordinal)
            .Select(found => (found.Name, (Func<GameIcon>)(() => Trimmed(Menu(BntxReader.ReadTexture(bntx, found.At))))))];

    /// <summary>The pieces of frames among the menus' pictures (<see cref="FrameNames"/>), each with the clear margin it has.</summary>
    public static List<(string Name, Func<GameIcon> Read)> Frames(byte[] bntx) =>
        [.. BntxReader.Headers(bntx).Where(found => found.Plain && FrameNames.Contains(found.Name)).DistinctBy(found => found.Name).OrderBy(found => found.Name, StringComparer.Ordinal)
            .Select(found => (found.Name, (Func<GameIcon>)(() => Menu(BntxReader.ReadTexture(bntx, found.At)))))];

    static GameIcon Menu(CompressedTexture texture)
    {
        byte[] rgba = Decode(texture);
        // (one with a single channel is a mask, which the menus give a colour)
        if (texture.Codec == GpuCodec.Bc4)
            for (int at = 0; at < rgba.Length; at += 4)
            {
                rgba[at + 3] = rgba[at];
                rgba[at] = rgba[at + 1] = rgba[at + 2] = 255;
            }
        return new GameIcon(texture.Name, texture.Width, texture.Height, rgba);
    }

    /// <summary>A picture without the clear margin round what is drawn. One that draws nothing stays as it is.</summary>
    public static GameIcon Trimmed(GameIcon icon)
    {
        int left = icon.Width, top = icon.Height, right = -1, bottom = -1;
        for (int y = 0; y < icon.Height; y++)
            for (int x = 0; x < icon.Width; x++)
            {
                if (icon.Rgba[(y * icon.Width + x) * 4 + 3] <= Drawn) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        if (right < 0) return icon;
        int width = right - left + 1, height = bottom - top + 1;
        var cut = new byte[width * height * 4];
        for (int y = 0; y < height; y++) icon.Rgba.AsSpan(((top + y) * icon.Width + left) * 4, width * 4).CopyTo(cut.AsSpan(y * width * 4));
        return icon with { Width = width, Height = height, Rgba = cut };
    }

    /// <summary>Whether Longshot takes a name: letters, digits and <c>_</c>.</summary>
    static bool Takes(string name) => name.Length is > 0 and <= LongestName && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    static byte[] Decode(CompressedTexture texture)
    {
        if (texture.Codec == GpuCodec.Astc) return AstcPixels.DecodeMipZero(texture);
        int bytes = MipChain.LevelBytes(texture.Width, texture.Height, texture.BlockW, texture.BlockH, texture.BytesPerBlock, false);
        var blocks = texture.Blocks.AsSpan(0, bytes);
        if (texture.Codec == GpuCodec.Rgba8) return blocks.ToArray();
        var rgba = new byte[checked(texture.Width * texture.Height * 4)];
        switch (texture.Codec)
        {
            case GpuCodec.Bc1: Bc1.Decompress<ColorRGBA<byte>, byte>(blocks, texture.Width, texture.Height, rgba); break;
            case GpuCodec.Bc3: Bc3.Decompress<ColorRGBA<byte>, byte>(blocks, texture.Width, texture.Height, rgba); break;
            case GpuCodec.Bc4: Bc4.Decompress<ColorRGBA<byte>, byte>(blocks, texture.Width, texture.Height, rgba); break;
            case GpuCodec.Bc7: Bc7.Decompress<ColorRGBA<byte>, byte>(blocks, texture.Width, texture.Height, rgba); break;
            default: throw new ImportException($"{texture.Name}: a picture in {texture.Codec} is not one Forge reads");
        }
        return rgba;
    }
}
