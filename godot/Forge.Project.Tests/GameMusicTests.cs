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

    const string Adult = "HyruleField_Adult", Mine = "Zz01_Mine_Child";

    /// <summary>The adult's map says nothing of its music in its parameter file, so it has the child's.</summary>
    void AddParams()
    {
        ManifestStore.SaveRequest(_project, new ProjectRequest { Dump = _dump.Romfs });
        const string parent = "Work/Banc/GameBancParam/HyruleField_Child.game__banc__GameBancParam.gyml";
        SyntheticMusic.Put(_dump.Root, MapParams.FileOf("HyruleField_Child"), BymlWriter.Dump(new Dictionary<string, object?> { ["AreaIndex"] = 3, ["SoundSceneryName"] = "open land" }));
        SyntheticMusic.Put(_dump.Root, MapParams.FileOf(Adult), BymlWriter.Dump(new Dictionary<string, object?> { ["$parent"] = parent, ["AreaIndex"] = 4 }));
        SyntheticMusic.Put(_dump.Root, MapParams.FileOf("Town_Child"), BymlWriter.Dump(new Dictionary<string, object?> { ["SoundSceneryName"] = "houses" }));
    }

    ModBuild Export(DumpFolder? dump = null, params (string Path, byte[] Data)[] files)
    {
        var mod = new ModBuild(dump ?? _dump, _project, "local/mine", current: true, [.. files], []);
        ModParts.Add(mod, ModTurn.AfterMaps);
        return mod;
    }

    static List<string> Patch(ModBuild mod, string path, string list = "ops") =>
        [.. JsonNode.Parse(Assert.Single(mod.Files, file => file.Path == path).Data)![list]!.AsArray().Select(row => $"{row!["op"]} {(row["key"] is { } key ? key + " " : "")}{row["path"]} {row["value"]}")];

    [Fact]
    public void AMapSoundsLikeAnother()
    {
        AddParams();
        OwnMusic.SoundLike(_project, "HyruleField_Child", "Town_Child");
        // The author chose what it is already, a map that was deleted, and two there never were.
        OwnMusic.SoundLike(_project, "Hills_Child", "Hills_Child");
        OwnMusic.SoundLike(_project, "Zz02_Gone_Child", "Hills_Child");
        OwnMusic.SoundLike(_project, "Nowhere", "Town_Child");
        OwnMusic.SoundLike(_project, "Town_Child", "Nowhere");
        var mod = Export();
        Assert.Equal(["Nowhere does not sound like Town_Child in your mod: there is no such map.", "Town_Child does not sound like Nowhere in your mod: the game has no map Nowhere."], mod.Warnings);
        // The table of maps and the map's own file: with the table alone the game goes on with the map's own music.
        Assert.Equal([MapSounds.Patch, $"{MapSounds.Patches}/{Adult}.json", $"{MapSounds.Patches}/HyruleField_Child.json"], mod.Files.Select(file => file.Path));
        Assert.Equal(SyntheticMusic.Table, (string?)JsonNode.Parse(mod.Files[0].Data)!["target"]);
        Assert.Equal(["set HyruleField_Child SoundSceneryName houses"], Patch(mod, MapSounds.Patch, "rows"));
        Assert.Equal(MapParams.FileOf("HyruleField_Child"), (string?)JsonNode.Parse(mod.Files[2].Data)!["target"]);
        Assert.Equal(["set /SoundSceneryName houses"], Patch(mod, mod.Files[2].Path));
        // The choice was for the child's map, so the adult's says what it had from it.
        Assert.Equal(["add /SoundSceneryName open land"], Patch(mod, mod.Files[1].Path));
        Assert.Empty(ModOverlay.Collect(_dump, _project, LongshotManifest.Json, "local/mine").Files);
    }

    [Fact]
    public void ANewMapSoundsLikeAnother()
    {
        AddParams();
        var request = new ProjectRequest { Dump = _dump.Romfs };
        request.NewMaps.Add(new NewMapEntry { Name = Mine, Label = "Mine", From = "HyruleField_Child" });
        ManifestStore.SaveRequest(_project, request);
        OwnMusic.SoundLike(_project, Mine, "Town_Child");
        var none = Export();
        Assert.Equal([$"{Mine} does not sound like Town_Child in your mod: it is a new map, and the mod has none of those."], none.Warnings);
        Assert.Empty(none.Files);

        // To be shared: patches, which come after those that make the map.
        var dump = NewMaps.Open(request);
        Assert.True(string.CompareOrdinal(MapSounds.Patch, NewMapExport.TablePatch) > 0);
        var mod = Export(dump, (NewMapExport.TablePatch, "{}"u8.ToArray()));
        Assert.Empty(mod.Warnings);
        Assert.Equal([$"set {Mine} SoundSceneryName houses"], Patch(mod, MapSounds.Patch, "rows"));
        Assert.Equal(["set /SoundSceneryName houses"], Patch(mod, $"{MapSounds.Patches}/{Mine}.json"));
        Assert.True(string.CompareOrdinal(MapSounds.Patches, NewMapExport.Patches) > 0);

        // Whole in the mod: Longshot passes over a patch of such a file, so it is changed itself, with what else is in it.
        string whole = "romfs/" + MapParams.FileOf(Mine);
        mod = Export(dump, (NewMapExport.TablePatch, "{}"u8.ToArray()), (whole, BymlWriter.Dump(new Dictionary<string, object?> { ["AreaIndex"] = 9, ["SoundSceneryName"] = "open land" })));
        Assert.Equal([NewMapExport.TablePatch, whole, MapSounds.Patch], mod.Files.Select(file => file.Path));
        var values = (Dictionary<string, object?>)Byml.Load(mod.Files[1].Data)!;
        Assert.Equal((9, "houses"), (values["AreaIndex"], values["SoundSceneryName"]));
    }

    [Fact]
    public void WhatAMapDoesNotSayIsItsParents()
    {
        AddParams();
        Assert.Equal(("open land", 4, null), (MapParams.Value(_dump, Adult, "SoundSceneryName"), MapParams.Value(_dump, Adult, "AreaIndex"), MapParams.Value(_dump, Adult, "Nothing")));
        Assert.Null(MapParams.Value(_dump, "Nowhere", "AreaIndex"));
        Assert.Equal([Adult], MapParams.Below(_dump, "HyruleField_Child"));
        Assert.Empty(MapParams.Below(_dump, Adult));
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
