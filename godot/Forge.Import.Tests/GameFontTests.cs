using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>The game's fonts, from ones that are made up: nothing here is of the game's.</summary>
public sealed class GameFontTests : IDisposable
{
    readonly string _dump = Path.Combine(Path.GetTempPath(), "forge-fonts-" + Guid.NewGuid().ToString("N"));

    static readonly byte[] Font = [.. "OTTO"u8, 1, 2, 3, 4, 5, 6, 7];

    public void Dispose()
    {
        if (Directory.Exists(_dump)) Directory.Delete(_dump, recursive: true);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x01020304u)]
    [InlineData(0xDEADBEEFu)]
    public void AFontIsReadWhateverItsKey(uint key)
    {
        byte[] file = GameFontReader.Close(Font, key);
        Assert.Equal(8 + 12, file.Length); // (words of four bytes)
        Assert.Equal(Font, GameFontReader.Open(file));
    }

    [Fact]
    public void WhatIsNoFontIsSaid()
    {
        Assert.Contains("words of four bytes", Assert.Throws<ImportException>(() => GameFontReader.Open(new byte[13])).Message);
        Assert.Contains("size", Assert.Throws<ImportException>(() => GameFontReader.Open([.. Enumerable.Range(0, 32).Select(i => (byte)i)])).Message);
        Assert.Contains("no OpenType font", Assert.Throws<ImportException>(() => GameFontReader.Open(GameFontReader.Close([.. "WOFF"u8, 0, 0, 0, 0], 7))).Message);
    }

    [Fact]
    public void AFontIsFoundByItsNameAlone()
    {
        string folder = Path.Combine(_dump, "romfs", GameFontReader.Folder);
        Directory.CreateDirectory(folder);
        foreach (string file in new[] { "Plain-Regular.bfotf.zs", "Plain-RegularWide.bfotf.zs", "Plain-Regular.txt" }) File.WriteAllBytes(Path.Combine(folder, file), []);
        var dump = DumpFolder.Open(_dump);
        Assert.Equal("Plain-Regular.bfotf.zs", Path.GetFileName(GameFontReader.FileOf(dump, "Plain-Regular")));
        Assert.Null(GameFontReader.FileOf(dump, "Plain"));
    }
}
