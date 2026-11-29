using System.Text;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class MsbtTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsTextWithTagsAndBraces(bool wide)
    {
        var encoding = wide ? Encoding.Unicode : Encoding.UTF8;
        // The parameters hold zero bytes, which must not end the text.
        byte[] tagged = [.. SyntheticMsbt.Tag(0, 3, [0, 0], wide), .. encoding.GetBytes("Héllo {you}\nthere")];
        var messages = MsbtReader.Read(SyntheticMsbt.Write([("Greeting", tagged), ("Empty", [])], wide));
        Assert.Equal(new[] { "Greeting", "Empty" }, messages.Select(message => message.Label));
        Assert.Equal("{0:3:0000}Héllo {{you}}\nthere", messages[0].Text);
        Assert.Equal("", messages[1].Text);
    }

    [Fact]
    public void RejectsATagThatRunsPastItsText()
    {
        byte[] cut = [0x0E, 1, 0, 1, 0, 0xFF, 0x00];
        Assert.Throws<ImportException>(() => MsbtReader.Read(SyntheticMsbt.Write([("Cut", cut)])));
    }
}
