using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class TextEditsTests : IDisposable
{
    const string Area = "LocationMsg/Location";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-texts-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dumpFolder;

    public TextEditsTests()
    {
        _project = Path.Combine(_root, "project");
        _dumpFolder = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Directory.CreateDirectory(_project);
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [Area + ".msbt"] = SyntheticMsbt.Write([("KokiriForest", "Kokiri Forest"u8.ToArray()),
                ("HyruleField", "Hyrule Field"u8.ToArray())]),
            ["LayoutMsg/GameOver_00.msbt"] = SyntheticMsbt.Write([("Retry", "Continue"u8.ToArray())]),
        }));
        // A second language with one of the areas only.
        Game("Mals/EUde.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [Area + ".msbt"] = SyntheticMsbt.Write([("KokiriForest", "Kokiri-Wald"u8.ToArray())]),
        }));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void ATextIsKeptSortedReplacedAndTakenOutWhenEmpty()
    {
        TextEdits.Put(_project, new OwnText("LayoutMsg/GameOver_00", "Retry", "Try again"));
        TextEdits.Put(_project, new OwnText(Area, "KokiriForest", "Forge Test Woods",
            new Dictionary<string, string> { ["de_DE"] = "Forge-Testwald" }));
        var (edits, problems) = TextEdits.Read(_project);
        Assert.Empty(problems);
        Assert.Equal(["LayoutMsg/GameOver_00:Retry", "LocationMsg/Location:KokiriForest"], edits.Select(edit => edit.Key));
        Assert.Equal("Forge-Testwald", edits[1].For("de_DE"));
        Assert.Equal("Forge Test Woods", edits[1].For("en_US"));

        TextEdits.Put(_project, new OwnText(Area, "KokiriForest", "Other Woods"));
        (edits, _) = TextEdits.Read(_project);
        Assert.Equal("Other Woods", edits.Single(edit => edit.Label == "KokiriForest").For("de_DE"));

        TextEdits.Put(_project, new OwnText(Area, "KokiriForest"));
        TextEdits.Put(_project, new OwnText("LayoutMsg/GameOver_00", "Retry"));
        Assert.False(File.Exists(TextEdits.File(_project)));
    }

    [Fact]
    public void ABrokenEntryIsLeftOutWithTheReason()
    {
        Directory.CreateDirectory(ModOverlay.Path(_project));
        File.WriteAllText(TextEdits.File(_project), """
            { "texts": [
              { "file": "../x", "label": "A", "text": "no" },
              { "file": "LocationMsg/Location", "label": "KokiriForest", "text": "Woods", "languages": { "xx_YY": "?" } },
              { "file": "LocationMsg/Location", "label": "KokiriForest", "text": "Twice" }
            ] }
            """);
        var (edits, problems) = TextEdits.Read(_project);
        Assert.Equal("Woods", Assert.Single(edits).Text);
        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, problem => problem.Contains("xx_YY", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Contains("listed twice", StringComparison.Ordinal));
    }

    [Fact]
    public void ATextBecomesAPatchInEveryLanguageThatHasItsLabelWithALanguagesOwnTextWinning()
    {
        TextEdits.Put(_project, new OwnText(Area, "KokiriForest", "Forge Test Woods",
            new Dictionary<string, string> { ["de_DE"] = "Forge-Testwald" }));
        TextEdits.Put(_project, new OwnText(Area, "HyruleField", "Wide Field"));
        TextEdits.Put(_project, new OwnText("LayoutMsg/GameOver_00", "Retry", "Try again"));
        var warnings = new List<string>();
        var files = TextEdits.Collect(DumpFolder.Open(_dumpFolder), _project, tags: true, warnings)
            .ToDictionary(file => file.Path, file => JsonDocument.Parse(file.Data).RootElement.Clone());
        // Only the note that a running game keeps the texts it has read.
        Assert.Equal([TextEdits.RestartNote], warnings);
        Assert.Equal(["patches/forge-texts/EUde/LocationMsg.Location.json", "patches/forge-texts/USen/LayoutMsg.GameOver_00.json",
            "patches/forge-texts/USen/LocationMsg.Location.json"], files.Keys.Order(StringComparer.Ordinal));

        var english = files["patches/forge-texts/USen/LocationMsg.Location.json"];
        Assert.Equal("Mals/USen.Product.110.sarc", english.GetProperty("target").GetString());
        Assert.Equal(Area + ".msbt", english.GetProperty("file").GetString());
        Assert.False(english.TryGetProperty("create", out _));
        Assert.Equal([("set", "HyruleField", "Wide Field"), ("set", "KokiriForest", "Forge Test Woods")], Ops(english));
        // The German file has no HyruleField: only its own label is set, with its own text.
        Assert.Equal([("set", "KokiriForest", "Forge-Testwald")], Ops(files["patches/forge-texts/EUde/LocationMsg.Location.json"]));
    }

    [Fact]
    public void ATextTheGameDoesNotHaveOrCannotTakeIsLeftOutWithAWarning()
    {
        TextEdits.Put(_project, new OwnText(Area, "NoSuchPlace", "Nowhere"));
        TextEdits.Put(_project, new OwnText(Area, "KokiriForest", "Red {color:highlight}Woods{/color}"));
        TextEdits.Put(_project, new OwnText(Area, "HyruleField", "A } alone"));
        var warnings = new List<string>();
        var dump = DumpFolder.Open(_dumpFolder);
        Assert.Empty(TextEdits.Collect(dump, _project, tags: false, warnings));
        // Nothing was exported, so there is no restart to ask for.
        Assert.DoesNotContain(TextEdits.RestartNote, warnings);
        Assert.Contains(warnings, warning => warning.Contains("LocationMsg/Location:NoSuchPlace is not exported. No language",
            StringComparison.Ordinal));
        // Said once for the text, not once a language.
        Assert.Single(warnings, warning => warning.Contains("KokiriForest (", StringComparison.Ordinal)
            && warning.Contains("shows as written", StringComparison.Ordinal));
        Assert.Contains(warnings, warning => warning.Contains("HyruleField (en_US) is not exported, because of a }",
            StringComparison.Ordinal));

        // A build that writes tags takes the colour.
        warnings.Clear();
        var files = TextEdits.Collect(dump, _project, tags: true, warnings);
        // ...written as the game's numbered colour tag, which builds take without knowing the name.
        Assert.Contains(files, file => Encoding.UTF8.GetString(file.Data).Contains("Red {tag:0.3:0000}Woods{tag:0.3:ffff}",
            StringComparison.Ordinal));
    }

    [Fact]
    public void TheKeyWordColourReadsByItsNameAndGoesBackToTheGamesTag()
    {
        const string game = "Head further into {0:3:0000}the Castle{0:3:ffff}. {0:4:}{0:3:0100}Other{0:3:ffff}";
        string readable = TextEdits.Readable(game);
        Assert.Equal("Head further into {color:highlight}the Castle{/color}. {0:4:}{0:3:0100}Other{/color}", readable);
        Assert.Equal(game, TextEdits.Markers(readable));
        // A doubled brace is the brace itself, not a tag.
        Assert.Equal("{{color:highlight}}", TextEdits.Markers("{{color:highlight}}"));
    }

    [Fact]
    public void TheExportHoldsThePatchesAndNotTheFile()
    {
        TextEdits.Put(_project, new OwnText(Area, "KokiriForest", "Forge Test Woods"));
        var result = ModOverlay.Collect(DumpFolder.Open(_dumpFolder), _project, LongshotManifest.Toml, "local/test");
        Assert.DoesNotContain(result.Files, file => file.Path.EndsWith(TextEdits.FileName, StringComparison.Ordinal));
        Assert.Contains(result.Files, file => file.Path == "patches/forge-texts/USen/LocationMsg.Location.json");
        Assert.Contains(result.Files, file => file.Path == "patches/forge-texts/EUde/LocationMsg.Location.json");
    }

    [Fact]
    public void GameLinesReadsTheLanguageAskedForAndListsItsFiles()
    {
        var dump = DumpFolder.Open(_dumpFolder);
        var german = new GameLines(dump, "de_DE");
        Assert.Equal("de_DE", german.Locale);
        Assert.Equal("Kokiri-Wald", german.Text(Area + ":KokiriForest"));
        var english = new GameLines(dump);
        Assert.Equal("en_US", english.Locale);
        Assert.Equal(["LayoutMsg/GameOver_00"], english.Files("LayoutMsg"));
        Assert.Equal(["LayoutMsg/GameOver_00", Area], english.Files());
    }

    static List<(string, string, string)> Ops(JsonElement patch) => patch.GetProperty("texts").EnumerateArray()
        .Select(op => (op.GetProperty("op").GetString()!, op.GetProperty("label").GetString()!,
            op.GetProperty("text").GetString()!)).ToList();

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dumpFolder, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
