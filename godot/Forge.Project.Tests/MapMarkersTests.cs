using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The markers that rules put on the game's map: what the cards say, the code, the pictures the mod gets, and what they do in Longshot's fake game.</summary>
[Trait("Area", "Blocks")]
public sealed class MapMarkersTests : IDisposable
{
    readonly TempFolder _root = new("forge-markers");
    string Project => Path.Combine(_root.Path, "project");

    public MapMarkersTests() => Directory.CreateDirectory(Project);
    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Mark(string name, string which, string text = "", string? icon = null) => new("marker", text, name, Which: which, Icon: icon);
    static BlockAction At(string name, string map, string x, string z, string label = "", string? icon = null) => Mark(name, "point", icon: icon) with { At = new("point", Map: map, X: x, Y: "0", Z: z, Label: label) };
    static readonly BlockAction Gone = new("marker", Name: "Camp", Op: "remove");
    static string Only(BlockAction action, string kind = "saved") => Assert.Single(Blocks.ProblemsOf(When(kind, "", action)));

    static string Code(BlocksCode code)
    {
        Assert.Empty(code.Problems.SelectMany(said => said));
        return code.Whole();
    }

    [Fact]
    public void AMarkerIsPutMovedAndTakenAway()
    {
        string code = Code(Blocks.Compile([When("died", "", At("Camp", "KokiriForest_Child", "1.5", "-20"), Mark("Foe", "event", icon: "MapIconBoss_01")),
            When("saved", "", Mark("Camp", "link", icon: "res://pictures/tent.png"), Mark("Foe", "nearest", ":Guide"), Gone)]));
        Assert.Contains("mark(\"Camp\", { game: \"MapIconTreasure_00\" }, () => [{ map: \"KokiriForest_Child\", pos: { x: 1.5, y: 0, z: -20 } }]);", code);
        Assert.Contains("mark(\"Foe\", { game: \"MapIconBoss_01\" }, () => spotOf((() => actorsByKey(e.key, \"\"))()[0]?.position));", code);
        Assert.Contains($"mark(\"Camp\", {{ file: \"{MapMarkers.InMod("res://pictures/tent.png")}\" }}, () => spotOf(player.state()?.position));", code);
        Assert.Contains("actorsNear(own(\"Guide\"), 1000, true)", code);
        Assert.Contains("unmark(\"Camp\");", code);
        Assert.Contains("import { layer as mapLayer, pageAt } from \"longshot/map\";", code);
        Assert.Contains("map.draw", ModScripts.Detect(code));
        // Without one, nothing is said of it.
        Assert.DoesNotContain("mapLayer", Code(Blocks.Compile([When("saved", "", Blocks.Log("x"))])));
    }

    [Fact]
    public void WhatAMarkerLacksIsSaid()
    {
        Assert.Contains("Pick the point", Only(Mark("Camp", "point")));
        Assert.Contains("Give the marker a name", Only(Mark("", "link")));
        Assert.Contains("at most 24", Only(Mark("A name that is much too long for it", "link")));
        Assert.Contains("Name the trigger area", Only(Mark("Camp", "area")));
        Assert.Contains("Name the actor", Only(Mark("Camp", "nearest")));
        Assert.Contains("comes with another trigger", Only(Mark("Camp", "event")));
        Assert.Contains("comes with another trigger", Only(Mark("Camp", "dealer"), "died"));
        Assert.Contains("The picture is", Only(Mark("Camp", "link", icon: "tent.png")));
        Assert.Contains("The picture is", Only(Mark("Camp", "link", icon: "res://tent.jpg")));
        Assert.Contains("Choose to put", Only(Mark("Camp", "link") with { Op = "x" }));
        Assert.Equal(["point"], new[] { Blocks.NewAction("marker") }.Select(action => action.Which));
        foreach (string kind in new[] { "hit", "saved" })
            foreach (string place in MapMarkers.PlacesFor(kind)) Assert.Contains(MapMarkers.Places, item => item.Id == place);
        string Words(BlockAction action) => Blocks.Describe(When("died", "", action)).Split(", ")[^1];
        Assert.Equal("put the marker Camp on the map at the area Cave mouth", Words(Mark("Camp", "area", "Cave mouth")));
        Assert.Equal("put the marker Camp on the map at the event's actor", Words(Mark("Camp", "event")));
        Assert.Equal("put the marker Camp on the map at Tent in KokiriForest_Child", Words(At("Camp", "KokiriForest_Child", "1", "2", "Tent")));
        Assert.Equal("take the marker Camp off the map", Words(Gone));
        Assert.Contains("at most 40", Only(Mark("Camp", "link") with { Caption = new string('a', 41) }));
        Assert.Equal("put the marker Camp on the map where Link is with \"Our camp\"", Words(Mark("Camp", "link") with { Caption = "Our camp" }));
    }

    [Fact]
    public void AnAreaIsFoundWhereItIsNow()
    {
        TriggerAreas.Put(Project, "res://maps/a.tscn", [new("Cave", "Field", 10, 1, 20, 4, 4, 4), new("Cave", "Field", 30, 1, 20, 4, 4, 4)]);
        TriggerAreas.Put(Project, "res://maps/b.tscn", [new("Cave", "Field_Child", 11, 1, 21, 4, 4, 4)]);
        string Now() => Code(Blocks.Save(Project, [When("saved", "", Mark("Camp", "area", "Cave"))]).Code);
        Assert.Contains("mark(\"Camp\", { game: \"MapIconTreasure_00\" }, () => areaSpots(\"Cave\"));", Now());
        Assert.Contains("  \"Cave\": [{ map: \"Field\", pos: { x: 10, y: 1, z: 20 } }, { map: \"Field_Child\", pos: { x: 11, y: 1, z: 21 } }],", Now());
        TriggerAreas.Put(Project, "res://maps/b.tscn", []);
        // (the export writes the rules again)
        Assert.True(Blocks.Refresh(Project));
        Assert.DoesNotContain("Field_Child", File.ReadAllText(Path.Combine(ModScripts.Path(Project), "blocks-helpers.generated.ts")));
        Assert.Contains("No map has a trigger area called Nowhere: the marker there is not put.", Blocks.Save(Project, [When("saved", "", Mark("Camp", "area", "Nowhere"))]).Code.Warnings);
    }

    [Fact]
    public void AFunctionIsGivenTheAreaAndTheActor()
    {
        var area = Blocks.NewFunction("mark it") with { Inputs = [new("where", "Cave"), new("who", "")], Then = [Mark("Camp", "area", "{where}"), Mark("Foe", "nearest", "{who}")] };
        string code = Code(Blocks.Compile([area, When("saved", "", new BlockAction("run", Name: "mark it", Inputs: new() { ["who"] = "Enemy_N" }))]));
        Assert.Contains("areaSpots(where)", code);
        Assert.Contains("actorsNear(who, 1000, true)", code);
        Assert.Equal(["area", "actor"], new[] { "where", "who" }.Select(name => Blocks.UsesOf(area, name, [area])[0].Kind));
    }

    [Fact]
    public void APictureOfTheProjectIsInTheModAndFollowsItsName()
    {
        void Put(string path, byte[] data)
        {
            string file = Path.Combine(Project, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        Put("pictures/tent.png", PngImage.Encode(new byte[16], 2, 2));
        Put("pictures/copy.png", PngImage.Encode(new byte[16], 2, 2, "map/MapIconSign_00"));
        Blocks.Save(Project, [When("saved", "", Mark("Camp", "link", icon: "res://pictures/tent.png"), Mark("Sign", "link", icon: "res://pictures/copy.png"),
            Mark("None", "link", icon: "res://pictures/none.png"), Mark("Chest", "link"), Gone with { Icon = "res://pictures/old.png" })]);
        var mod = new ModBuild(null!, Project, "local/test", true, [], []) { Name = "test", Manifest = new() };
        var part = ModParts.All([]).Single(one => one.GetType().Name == "MarkerPicturesPart");
        Assert.True(part.Any(Project));
        part.Add(mod);
        Assert.Equal([MapMarkers.InMod("res://pictures/tent.png")], mod.Files.Select(file => file.Path));
        Assert.Equal(2, mod.Warnings.Count);
        Assert.Contains(mod.Warnings, said => said.Contains("copy.png") && said.Contains(GameIcons.NotYours));
        Assert.Contains(mod.Warnings, said => said.Contains("none.png") && said.Contains("no such file"));

        var moved = ModFileChanges.Moved(Project, [("pictures/tent.png", "pictures/camp/tent.png")], null);
        Assert.Contains("The markers of the rules in Blocks follow the new name of their picture.", moved.Done);
        Assert.Equal("res://pictures/camp/tent.png", Blocks.Read(Project).Rows[0].Then[0].Icon);
        Assert.Empty(ModFileChanges.Moved(Project, [("pictures/other.png", "pictures/another.png")], null).Done);
    }

    [LongshotFact]
    public void TheyDoWhatTheySayInLongshotsFakeGame()
    {
        TriggerAreas.Put(Project, "res://maps/a.tscn", [new("Cave", "TestField", 10, 1, 20, 4, 4, 4)]);
        TriggerAreas.Put(Project, "res://maps/b.tscn", [new("Cave", "TestOther", 11, 1, 21, 4, 4, 4)]);
        Directory.CreateDirectory(Path.Combine(Project, "pictures"));
        File.WriteAllBytes(Path.Combine(Project, "pictures/tent.png"), PngImage.Encode(new byte[16], 2, 2));
        BlockRow Go(string number, params BlockAction[] then) => When("flag", "Go", then) with { If = new("eq", number) };
        Blocks.Save(Project,
        [
            Go("1", At("Camp", "TestField", "5", "6") with { Caption = "The \"camp\"" }), Go("2", At("Camp", "TestOther", "7", "8", icon: "MapIconSign_00")), Go("3", Gone), Go("4", Mark("Hole", "area", "Cave")),
            Go("5", Mark("Me", "link", icon: "res://pictures/tent.png")), Go("6", Mark("Foe", "nearest", "Enemy_N")), Go("7", At("Camp", "TestNowhere", "1", "1")),
            // Two rules in one frame.
            Go("8", Gone), Go("8", At("Camp", "TestField", "5", "6")), Go("9", At("Camp", "TestField", "5", "6")), Go("9", Gone),
            When("died", "", Mark("Foe", "event")),
        ]);
        Assert.Empty(Blocks.Read(Project).Rows.SelectMany(Blocks.ProblemsOf));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const begin = async (game) => {
              game.setFlag("Go", 0, { kind: "int" });
              // (each map's picture: what the game's own files say of it)
              const frame = { picture: "Field", left: -500, right: 500, top: -500, bottom: 500 };
              game.contentData({ mapFrames: { TestField: frame, TestOther: frame } });
              game.map.places({ "TestField": { page: "Field" }, "TestOther": { page: "Other", floor: 2 } });
              game.enterMap("TestField").setPlayer({ position: { x: 1, y: 2, z: 3 }, life: 12, maxLife: 12 });
              await game.frames(5);
            };
            const go = async (game, value, frames = 4) => { game.setFlag("Go", value); await game.frames(frames); };
            const shown = (game) => game.map.markers.map((m) => [m.id, m.page, ...m.xz, m.floor, m.icon.game ?? "own"].join(" ")).sort();
            const texts = (game) => game.logs.map((l) => l.text).join("\n");
            export default {
              "a second rule moves it, and a third takes it away": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                assert.deepEqual(shown(game), ["Camp/Field Field 5 6  MapIconTreasure_00"], texts(game));
                game.map.open("Field");
                await game.frames(2);
                assert.equal(game.ui.findAll({ kind: "MapAnchor" }).length, 1);
                assert.ok(game.ui.findAll({ kind: "Text" }).some((t) => t.text === "The \"camp\""), JSON.stringify(game.ui.findAll({ kind: "Text" })));
                await go(game, 2);
                assert.equal(game.ui.findAll({ kind: "MapAnchor" }).length, 0, "the second has no words");
                assert.deepEqual(shown(game), ["Camp/Other Other 7 8 2 MapIconSign_00"], texts(game));
                // (the first one's second look, half a second later, does not bring it back)
                await game.frames(60);
                assert.deepEqual(shown(game), ["Camp/Other Other 7 8 2 MapIconSign_00"]);
                await go(game, 7);
                assert.equal(shown(game).length, 1, "where there is no map it stays");
                await go(game, 3);
                assert.deepEqual(shown(game), []);
                await go(game, 3);
                await go(game, 1);
                assert.equal(shown(game).length, 1, texts(game));
              } },
              "taken away and put in one frame it is there, and the other way it is not": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                await go(game, 8);
                assert.deepEqual(shown(game), ["Camp/Field Field 5 6  MapIconTreasure_00"], texts(game));
                await game.frames(60);
                assert.equal(shown(game).length, 1);
                await go(game, 9);
                assert.deepEqual(shown(game), []);
                await game.frames(60);
                assert.deepEqual(shown(game), [], "nor half a second later");
                assert.equal(game.faults.length, 0);
              } },
              "at an area, on each of its maps": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 4);
                assert.deepEqual(shown(game), ["Hole/Field Field 10 20  MapIconTreasure_00", "Hole/Other Other 11 21 2 MapIconTreasure_00"], texts(game));
              } },
              "the floor is known a moment later": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.map.places({ "TestOther": { page: "Other", floor: 0 } });
                await go(game, 2);
                game.map.places({ "TestOther": { page: "Other", floor: 3 } });
                await game.frames(60);
                assert.deepEqual(shown(game), ["Camp/Other Other 7 8 3 MapIconSign_00"], texts(game));
              } },
              "at Link, at an actor, and at one that falls": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 5);
                assert.deepEqual(shown(game), ["Me/Field Field 1 3  own"], texts(game));
                await go(game, 6);
                assert.equal(shown(game).length, 1);
                assert.ok(texts(game).includes("its place is not here"), texts(game));
                game.setActor("Enemy_N", { file: "Enemy_N", type: "Enemy_N", position: { x: 4, y: 0, z: 9 }, life: 4, maxLife: 4 });
                await go(game, 0);
                await go(game, 6);
                assert.ok(shown(game).includes("Foe/Field Field 4 9  MapIconTreasure_00"), shown(game).join() + texts(game));
                game.setActor("Enemy_N", { position: { x: 6, y: 0, z: 9 } });
                await game.frames(2);
                game.setActor("Enemy_N", { life: 0 });
                await game.frames(4);
                assert.ok(shown(game).includes("Foe/Field Field 6 9  MapIconTreasure_00"), shown(game).join() + texts(game));
                game.setState({ mode: "title" });
                await game.frames(3);
                assert.deepEqual(shown(game), []);
                assert.equal(game.faults.length, 0);
              } },
            };
            """);
    }
}
