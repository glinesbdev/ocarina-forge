using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What the game's music is made of and where it is heard, and a map that sounds like another.</summary>
[Trait("Area", "Audio")]
public sealed class GameMusicTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-music");
    readonly string _project;
    readonly DumpFolder _dump;

    public GameMusicTests()
    {
        _project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(_project);
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticMusic.Add(dump);
        SyntheticMusic.AddMaps(dump);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void AMapsMusicIsItsScenerysPieceOrThatOfTheOneItIsMadeFrom()
    {
        Assert.Null(GameMusic.Known(_dump.Romfs));
        var music = GameMusic.Of(_dump);
        Assert.Same(music, GameMusic.Of(_dump));
        Assert.Same(music, GameMusic.Known(_dump.Romfs));
        Assert.Equal(["Hills_Child", "HyruleField_Child", "Town_Child"], music.Maps);
        Assert.Equal("BGM_Plain", music.Own("Hills_Child")!.Name);
        Assert.Same(music.Own("HyruleField_Child"), music.Own("Hills_Child"));
        Assert.Null(music.Own("Town_Child"));
        // The day before the night, whatever order the game has them in, and a sound that is not there is left out.
        Assert.Equal([("BGM_Plain_Daytime_01", "Day 1", 2), ("BGM_Plain_Daytime_02", "Day 2", null), ("BGM_Shop", "Shop", (double?)null)],
            music.Own("HyruleField_Child")!.Parts.OrderBy(part => part.Stream, StringComparer.Ordinal).Select(part => (part.Stream, part.Words, part.Until)));
        Assert.Empty(music.Pieces["BGM_Silence"].Parts);
        Assert.Equal([("BGM_DoorActor", false), ("BGM_ShopActor", true)], music.In("Town_Child").Select(found => (found.Actor, found.Alone)));
        var zone = music.In("Town_Child").Last();
        Assert.Equal(("BGM_ShopActor", "BGM_Shop"), (zone.Actor, Assert.Single(zone.Piece.Parts).Stream));
        Assert.Empty(music.In("HyruleField_Child"));
    }

    [Fact]
    public void WhereASoundIsHeardIsSaidInWords()
    {
        var music = GameMusic.Of(_dump);
        Assert.Equal("Hills (child) and Hyrule Field (child); areas of Town (child); a conversation", music.Where("BGM_Shop").Say());
        Assert.Equal("Hyrule Field (child); areas of Town (child); a conversation", music.Where("BGM_Shop").Say("Hills_Child"));
        Assert.Equal("the events Chest_Opened and 1 more", music.Where("BGM_Fanfare").Say());
        Assert.Equal("", music.Where("BGM_Nothing").Say());
    }

    [Theory]
    [InlineData("BGM_Shop_KokiriForest", "Shop Kokiri Forest")]
    [InlineData("BGM_Dm_HrlField_0030", "Cutscene Hyrule Field 30")]
    [InlineData("BGM_FireTemple", "Fire Temple")]
    public void ANameIsSaidInWords(string name, string words) => Assert.Equal(words, MusicWords.Of(name));

    [Fact]
    public void ThePartsOfAPieceAreSaidByWhatTellsThemApart()
    {
        Assert.Equal(["Early morning", "Morning", "Day beginning", "Day 2", "Day 10", "Night"], MusicWords.Parts(["BGM_A_Night", "BGM_A_Daytime_10", "BGM_A_Daytime_02", "BGM_A_Daytime_Intro", "BGM_A_Morning", "BGM_A_EarlyMorning"])
            .Select(part => part.Words));
        Assert.Equal([("BGM_SEQ_AR2", "Part 1"), ("BGM_SEQ_AR10", "Part 2")], MusicWords.Parts(["BGM_SEQ_AR10", "BGM_SEQ_AR2"]));
        Assert.Equal([("BGM_A", "")], MusicWords.Parts(["BGM_A"]));
        Assert.Empty(MusicWords.Parts([]));
    }

    ModOverlay.Result Export(bool gameFiles = true) => ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, "local/mine", gameFiles);

    [Fact]
    public void AMapSoundsLikeAnother()
    {
        var request = new ProjectRequest { Dump = _dump.Romfs };
        request.NewMaps.Add(new NewMapEntry { Name = "Zz01_Mine_Child", Label = "Mine", From = "HyruleField_Child" });
        ManifestStore.SaveRequest(_project, request);
        OwnMusic.SoundLike(_project, "HyruleField_Child", "Town_Child");
        OwnMusic.SoundLike(_project, "Zz01_Mine_Child", "Hills_Child");
        // The author chose what it is already, a map that was deleted, and two there never were.
        OwnMusic.SoundLike(_project, "Hills_Child", "Hills_Child");
        OwnMusic.SoundLike(_project, "Zz02_Gone_Child", "Hills_Child");
        OwnMusic.SoundLike(_project, "Nowhere", "Town_Child");
        OwnMusic.SoundLike(_project, "Town_Child", "Nowhere");
        var result = Export();
        Assert.Equal(["Nowhere does not sound like Town_Child in your mod: there is no such map.", "Town_Child does not sound like Nowhere in your mod: the game has no map Nowhere."], result.Warnings);
        var file = Assert.Single(result.Files);
        Assert.Equal(MapSounds.Patch, file.Path);
        Assert.True(string.CompareOrdinal(MapSounds.Patch, NewMapExport.TablePatch) > 0);
        var patch = JsonNode.Parse(file.Data)!;
        Assert.Equal(SyntheticMusic.Table, (string?)patch["target"]);
        Assert.Equal(["set HyruleField_Child SoundSceneryName houses", "set Zz01_Mine_Child SoundSceneryName high land"],
            patch["rows"]!.AsArray().Select(row => $"{row!["op"]} {row["key"]} {row["path"]} {row["value"]}"));

        Assert.Contains(Export(gameFiles: false).Warnings, said => said.StartsWith("Zz01_Mine_Child does not sound like Hills_Child", StringComparison.Ordinal));
        Assert.Empty(ModOverlay.Collect(_dump, _project, LongshotManifest.Json, "local/mine").Files);
    }

    [Fact]
    public void TheMapsAreInTheListWithTheMusic()
    {
        OwnMusic.SoundLike(_project, "Town_Child", "Hills_Child");
        Assert.Single(OwnMusic.Maps(_project));
        OwnMusic.Put(_project, "BGM_Field", "res://a.ogg");
        OwnMusic.SoundLike(_project, "Town_Child", "HyruleField_Child");
        Assert.Equal("""
            {
              "format": 1,
              "music": {
                "BGM_Field": "res://a.ogg"
              },
              "maps": {
                "Town_Child": "HyruleField_Child"
              }
            }

            """.ReplaceLineEndings("\n"), File.ReadAllText(OwnMusic.Path(_project)));
        ModFileChanges.Moved(_project, [("a.ogg", "b.ogg")], null);
        Assert.Equal("res://b.ogg", OwnMusic.Choices(_project)["BGM_Field"]);
        Assert.Equal("HyruleField_Child", OwnMusic.Maps(_project)["Town_Child"]);
        OwnMusic.Put(_project, "BGM_Field", null);
        Assert.True(File.Exists(OwnMusic.Path(_project)));
        OwnMusic.SoundLike(_project, "Town_Child", null);
        Assert.False(File.Exists(OwnMusic.Path(_project)));
    }
}
