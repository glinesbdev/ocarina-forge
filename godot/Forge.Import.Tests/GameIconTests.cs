using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>The game's icons as Longshot's <c>&lt;Icon&gt;</c> shows them, read from made-up files, and the remark a PNG of one has.</summary>
public sealed class GameIconTests
{
    [Fact]
    public void TheMenusFileHasTheIconsLongshotKnows()
    {
        var found = GameIconReader.Menus(SyntheticIcons.Menus());
        // (not the wide one, which is no icon of the map's, nor the one whose name Longshot does not take)
        Assert.Equal(["Clear_00", SyntheticIcons.Dot, SyntheticIcons.Map], found.Select(icon => icon.Name));
        var icons = found.ToDictionary(icon => icon.Name, icon => icon.Read());
        // A mask is white, and as clear as it is dark. What is clear round it is cut off.
        var dot = icons[SyntheticIcons.Dot];
        Assert.Equal((4, 8), (dot.Width, dot.Height));
        Assert.All(Enumerable.Range(0, 32), at => Assert.Equal([255, 255, 255, 255], dot.Rgba[(at * 4)..(at * 4 + 4)]));
        Assert.Equal((300, 8), (icons[SyntheticIcons.Map].Width, icons[SyntheticIcons.Map].Height));
        Assert.Equal([40, 50, 60, 255], icons[SyntheticIcons.Map].Rgba[..4]);
        Assert.Equal((4, 4), (icons["Clear_00"].Width, icons["Clear_00"].Height));
    }

    [Fact]
    public void OnlyWhatIsDrawnIsKept()
    {
        var rgba = new byte[5 * 4 * 4];
        void Dot(int x, int y, byte alpha) => rgba[(y * 5 + x) * 4 + 3] = alpha;
        Dot(1, 1, 255);
        Dot(3, 2, 33);
        Dot(4, 3, 32); // (too faint to count)
        var cut = GameIconReader.Trimmed(new GameIcon("A", 5, 4, rgba));
        Assert.Equal((3, 2), (cut.Width, cut.Height));
        Assert.Equal((255, 33), (cut.Rgba[3], cut.Rgba[(1 * 3 + 2) * 4 + 3]));
    }

    [Fact]
    public void ADumpHasAFileForEachItemAndTheNewestForTheMenus()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-icons-" + Guid.NewGuid().ToString("N"));
        try
        {
            SyntheticIcons.Write(root);
            var dump = DumpFolder.Open(root);
            string file = Assert.Single(GameIconReader.ItemFiles(dump));
            Assert.Equal(SyntheticIcons.Item, GameIconReader.ItemName(file));
            var item = GameIconReader.Item(dump.Read(file), "Named")!;
            Assert.Equal(("Named", 16, 8), (item.Name, item.Width, item.Height));
            Assert.Contains(".110.", GameIconReader.MenuFile(dump));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void ARemarkStaysWithThePictureItWasWrittenOf()
    {
        byte[] first = [1, 2, 3, 255, 4, 5, 6, 255], second = [9, 2, 3, 255, 4, 5, 6, 255];
        static string? Mark(byte[] png) => PngImage.MarkOf(new MemoryStream(png));
        byte[] marked = PngImage.Encode(first, 2, 1, "items/A");
        Assert.Equal("items/A", Mark(marked));
        Assert.Equal(first, PngImage.Decode(marked).Rgba);
        Assert.Null(Mark(PngImage.Encode(first, 2, 1)));
        Assert.Null(Mark([1, 2, 3]));
        Assert.Null(Mark(marked[..60]));
        // Painted over by a program that keeps the remarks of a file, it is another picture.
        byte[] other = PngImage.Encode(second, 2, 1, "items/A");
        int remark = 8 + 25, length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(marked.AsSpan(remark)) + 12;
        Assert.Null(Mark([.. marked[..(remark + length)], .. other[(remark + length)..]]));
    }
}
