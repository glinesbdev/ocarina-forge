using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class GameTextEditsTests
{
    [Fact]
    public void ReadsBackWhatForgeWritesAndWhatAnEditorRewraps()
    {
        var texts = new Dictionary<string, string> { ["A/B:One"] = "a\\b\t\"c\"\r\nd {0:3:0000}", ["A/B:Two"] = "" };
        var warnings = new List<string>();
        Assert.Equal(texts, PoFile.Read(GameText.Po("en_US", texts), warnings));
        Assert.Empty(warnings);

        string edited = string.Join('\n',
            "# a comment", "msgid \"\"", "msgstr \"\"", "\"Language: en_US\\n\"", "",
            "#: somewhere", "msgid \"\"", "\"A/B:\"", "\"One\"", "msgstr \"\"", "\"long \"", "\"line\"", "",
            "#, fuzzy", "msgid \"A/B:Two\"", "msgstr \"unsure\"", "",
            "msgctxt \"x\"", "msgid \"A/B:Three\"", "msgstr \"context\"", "",
            "#~ msgid \"A/B:Old\"", "#~ msgstr \"gone\"") + "\r\n";
        Assert.Equal(new Dictionary<string, string> { ["A/B:One"] = "long line" },
            PoFile.Read((char)0xFEFF + edited, warnings));
        Assert.Equal(2, warnings.Count);
        Assert.Contains("line 1", Assert.Throws<InvalidOperationException>(() => PoFile.Read("msgid open", [])).Message);
    }

    [Theory]
    [InlineData("plain\nline", "plain\nline")]
    [InlineData("{3:0:010000}Hi{0:4:}", "{tag:3.0:010000}Hi{tag:0.4}")]
    [InlineData("{/2:5}{{x}}", "{/tag:2.5}{{x}}")]
    [InlineData("{tag:0.3:0000}{page}{color:highlight}{/color}", "{tag:0.3:0000}{page}{color:highlight}{/color}")]
    [InlineData("a\r\nb", "a\nb")]
    public void WritesMarkersAsLongshotTags(string text, string expected) =>
        Assert.Equal(expected, GameTextEdits.ToPatchText(text, out _));

    [Theory]
    [InlineData("a { b", "starts no tag")]
    [InlineData("a } b", "ends no tag")]
    [InlineData("{wave}", "not one Forge knows")]
    [InlineData("{0:3:0}", "not one Forge knows")]
    [InlineData("{70000:3:}", "not one Forge knows")]
    [InlineData("a\tb", "control character")]
    public void RefusesTextLongshotWouldRefuse(string text, string reason)
    {
        Assert.Null(GameTextEdits.ToPatchText(text, out string problem));
        Assert.Contains(reason, problem);
    }

    [Fact]
    public void PatchesOnlyTheChangedLines()
    {
        string basePath = Path.Combine(Path.GetTempPath(), "forge-edits-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
            var dump = DumpFolder.Open(dumpPath);
            string project = Path.Combine(basePath, "project");
            var manifest = new ManifestDocument { Files = GameText.Export(dump, null, project).Files };
            Assert.Empty(GameTextEdits.Collect(dump, manifest, project).Files);
            Assert.Empty(GameTextEdits.Collect(dump, manifest, project).Files);

            // (a file found unchanged is compared again once it is written, which the changes below are found by)
            string po = ProjectPaths.Disk(project, "res://locale/en_US.po");
            File.WriteAllText(po, GameText.Po("en_US", new Dictionary<string, string>
            {
                ["ActorMsg/Tree:Name"] = "{0:3:0000}A loud tree",
                ["ActorMsg/Tree:Added"] = "new line",
                ["Mine/Signs:Welcome"] = "hello",
                ["ActorMsg/Tree:Broken"] = "{",
            }));
            var result = GameTextEdits.Collect(dump, manifest, project);
            Assert.Equal((3, 1, 1), (result.Lines, result.Languages, result.Tagged));
            Assert.Contains("ActorMsg/Tree:Broken", Assert.Single(result.Warnings));
            Assert.Equal(new[] { "patches/text/USen/ActorMsg.Tree.json", "patches/text/USen/Mine.Signs.json" },
                result.Files.Select(file => file.Path));

            using var tree = JsonDocument.Parse(result.Files[0].Data);
            Assert.Equal("Mals/USen.Product.110.sarc", tree.RootElement.GetProperty("target").GetString());
            Assert.Equal("ActorMsg/Tree.msbt", tree.RootElement.GetProperty("file").GetString());
            Assert.False(tree.RootElement.TryGetProperty("create", out _));
            var operations = tree.RootElement.GetProperty("texts").EnumerateArray().ToArray();
            Assert.Equal(new[] { "Added", "Name" }, operations.Select(item => item.GetProperty("label").GetString()));
            Assert.Equal("{tag:0.3:0000}A loud tree", operations[1].GetProperty("text").GetString());
            Assert.All(operations, item => Assert.Equal("set", item.GetProperty("op").GetString()));
            using var signs = JsonDocument.Parse(result.Files[1].Data);
            Assert.True(signs.RootElement.GetProperty("create").GetBoolean());

            // Found again by the next export, and gone once the file is as it was.
            var again = GameTextEdits.Collect(dump, manifest, project);
            Assert.Equal(result.Warnings, again.Warnings);
            Assert.Equal(result.Files.Select(file => Convert.ToHexString(file.Data)), again.Files.Select(file => Convert.ToHexString(file.Data)));
            string edited = File.ReadAllText(po);
            GameText.Export(dump, null, project);
            Assert.Empty(GameTextEdits.Collect(dump, manifest, project).Files);
            File.WriteAllText(po, edited);

            // A text patch alone is a mod.
            string mods = Path.Combine(basePath, "mods");
            Assert.True(LongshotPackage.WriteFolder(mods, "local/words", "words",
                new Dictionary<string, List<LongshotPackage.PlacementEdit>>(), patches: result.Files));
            Assert.True(File.Exists(Path.Combine(mods, "words", "patches", "text", "USen", "Mine.Signs.json")));

            // A locale file from another version of the archive is left alone.
            manifest.Files["res://locale/en_US.po"].Hash = "old";
            var stale = GameTextEdits.Collect(dump, manifest, project);
            Assert.Empty(stale.Files);
            Assert.Contains("import the game text again", Assert.Single(stale.Warnings));
        }
        finally
        {
            Directory.Delete(basePath, true);
        }
    }
}
