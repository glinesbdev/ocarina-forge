using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class DialogueTests
{
    [Theory]
    [InlineData("", 0u)]
    [InlineData("hello", 0x248BFA47u)]
    [InlineData("The quick brown fox jumps over the lazy dog", 0x2E4FF723u)]
    public void HashesAFlagName(string text, uint expected) => Assert.Equal(expected, Murmur3.Hash32(text));

    [Fact]
    public void SplitsPagesAndShowsColoursAndValues()
    {
        // An emotion, a highlighted word, a pause, a new page, and a value named "Coins".
        string text = "{3:0:000000}A {0:3:0000}red{0:3:ffff} [box] {{x}}{5:1:}{0:4:}\n"
            + "You have {2:1:0500436f696e73ffff}.{201:13:}";
        Assert.Equal(new[] { "A [color=#ff7a59]red[/color] [lb]box] {x}", "You have 7." },
            MessageMarkup.Pages(text, name => name == "Coins" ? "7" : null));
        Assert.Equal("You have (Coins).", MessageMarkup.Pages(text)[1]);
    }

    [Fact]
    public void ClosesAColourAtThePageEndAndDropsEmptyPages() =>
        Assert.Equal(new[] { "[color=#7ec8ff]blue[/color]", "plain" },
            MessageMarkup.Pages("{0:3:0100}blue{0:4:}{0:4:}plain"));

    [Fact]
    public void ReadsABigEndianByml()
    {
        // A dictionary { "N": 5 } with one key in its key table.
        byte[] data =
        [
            (byte)'B', (byte)'Y', 0, 7, 0, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0, 32,
            0xC2, 0, 0, 1, 0, 0, 0, 12, 0, 0, 0, 14, (byte)'N', 0, 0, 0,
            0xC1, 0, 0, 1, 0, 0, 0, 0xD1, 0, 0, 0, 5,
        ];
        var root = Assert.IsType<Dictionary<string, object?>>(Byml.Load(data));
        Assert.Equal(5, root["N"]);
    }
}
