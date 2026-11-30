using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>The writers of changed copies of game files, on invented data.</summary>
public sealed class WriterTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepsEveryKindOfBymlValueInEitherByteOrder(bool big)
    {
        var root = new Dictionary<string, object?>
        {
            ["Narrow"] = new BymlHash32 { [9] = 1, [2] = "two", [0xFFFFFFFF] = null },
            ["Wide"] = new BymlHash64 { [0x1122334455667788] = new BymlU64(5), [3] = new List<object?> { 1.5f } },
            ["Blobs"] = new List<object?> { new byte[] { 1, 2, 3 }, new byte[] { 4, 5, 6 }, Array.Empty<byte>() },
            ["Numbers"] = new List<object?>
            {
                new BymlS64(-4), new BymlU64(ulong.MaxValue), new BymlF64(double.NaN), new BymlU32(7), -1, 2.5f, true,
                null,
            },
            // Strings that read like the parts of a description must not make two containers one.
            ["Alike"] = new List<object?>
            {
                new List<object?> { "a,", "b" }, new List<object?> { "a", ",b" }, new List<object?> { "a,", "b" },
                new Dictionary<string, object?> { ["a"] = 1 }, new List<object?> { 1 },
            },
        };
        byte[] written = BymlWriter.Dump(root, 4, big);

        Assert.Equal(big, BymlWriter.IsBigEndian(written));
        Assert.Equal(4, BymlWriter.Version(written));
        var read = (Dictionary<string, object?>)Byml.Load(written)!;
        var narrow = (BymlHash32)read["Narrow"]!;
        Assert.Equal((1, "two", null), (narrow[9], narrow[2], narrow[0xFFFFFFFF]));
        var wide = (BymlHash64)read["Wide"]!;
        Assert.Equal(new BymlU64(5), wide[0x1122334455667788]);
        Assert.Equal(1.5f, Assert.Single((List<object?>)wide[3]!));
        Assert.Equal(new[] { new byte[] { 1, 2, 3 }, [4, 5, 6], [] },
            ((List<object?>)read["Blobs"]!).Cast<byte[]>());
        Assert.Equal((List<object?>)root["Numbers"]!, (List<object?>)read["Numbers"]!);
        var alike = (List<object?>)read["Alike"]!;
        Assert.Equal(new object?[] { "a,", "b" }, (List<object?>)alike[0]!);
        Assert.Equal(new object?[] { "a", ",b" }, (List<object?>)alike[1]!);
        Assert.Equal(1, ((Dictionary<string, object?>)alike[3]!)["a"]);
        Assert.Equal(new object?[] { 1 }, (List<object?>)alike[4]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacesSomeTextsOfAMessageFileAndLeavesTheRest(bool wide)
    {
        var encoding = wide ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8;
        int unit = wide ? 2 : 1;
        byte[] file = SyntheticMsbt.Write(
        [
            ("Name", encoding.GetBytes("Tree")),
            ("Talk", [.. SyntheticMsbt.Tag(3, 0, [1, 0], wide), .. encoding.GetBytes("Hello")]),
            ("Last", encoding.GetBytes("End")),
        ], wide);
        Assert.Equal(unit, MsbtReader.Unit(file));
        // Writing the texts a file has gives the file itself.
        var same = MsbtReader.Read(file).ToDictionary(message => message.Label,
            message => MsbtWriter.Encode(message.Text, unit)!);
        Assert.Equal(file, MsbtWriter.Replace(file, same));

        string longTag = "{3:0:" + new string('a', 600) + "}A {{loud}} tree{/3:0}";
        byte[] changed = MsbtWriter.Replace(file,
            new Dictionary<string, byte[]> { ["Talk"] = MsbtWriter.Encode(longTag, unit)! });
        Assert.Equal(new[] { new Message("Name", "Tree"), new Message("Talk", longTag), new Message("Last", "End") },
            MsbtReader.Read(changed));
        Assert.Equal((uint)changed.Length, BitConverter.ToUInt32(changed, 0x12));
        Assert.Throws<ImportException>(() => MsbtWriter.Replace(file,
            new Dictionary<string, byte[]> { ["Missing"] = new byte[unit] }));
    }

    [Fact]
    public void EncodesOnlyTagsItKnowsTheNumbersOf()
    {
        Assert.Equal(MsbtWriter.Encode("{0:3:0000}x{/0:3}", 2), MsbtWriter.Encode("{tag:0.3:0000}x{/tag:0.3}", 2));
        Assert.Equal(MsbtWriter.Encode("{0:4:}", 2), MsbtWriter.Encode("{tag:0.4}", 2));
        foreach (string text in new[] { "{color:highlight}", "{page}", "{0:3:0}", "{70000:3:}", "a { b", "a }", "a\tb" })
            Assert.Null(MsbtWriter.Encode(text, 2));
    }
}
