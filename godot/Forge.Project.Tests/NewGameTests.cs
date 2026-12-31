using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A new game that starts where the author says: the file, the event that takes Link there, and the script that asks for it once.</summary>
[Trait("Area", "Quests")]
public sealed class NewGameTests : IDisposable
{
    readonly TempFolder _root = new("forge-new-game");
    readonly string _project, _dump;

    public NewGameTests()
    {
        _project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(_dump);
        string romfs = DumpFolder.Open(_dump).Romfs, forest = Path.Combine(romfs, $"Banc/Field/{NewGame.Opening}_Static.bcett.byml");
        File.Copy(Path.Combine(romfs, SyntheticTalks.Map), forest);
        Directory.CreateDirectory(Path.Combine(romfs, "Banc/BancBasedResource"));
        File.WriteAllBytes(Path.Combine(romfs, "Banc/BancBasedResource/StartPos.byml"), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Field_Child"] = new Dictionary<string, object?> { ["Gate"] = new Dictionary<string, object?> { ["Rot"] = new List<object?> { 0f, 0f, 0f }, ["Trans"] = new List<object?> { 1f, 2f, 3f } } },
        }));
    }

    public void Dispose() => _root.Dispose();

    ModBuild Export(params (string Path, byte[] Data)[] files)
    {
        var mod = new ModBuild(DumpFolder.Open(_dump), _project, "local/test", current: true, [.. files], []);
        var part = new NewGameExport();
        if (part.Any(_project)) part.Add(mod);
        return mod;
    }

    [Fact]
    public void AnEventTakesLinkToTheStartPoint()
    {
        Assert.Empty(Export().Files);
        NewGame.Set(_project, null);
        Assert.False(File.Exists(NewGameScript.Path(_project)));
        Assert.Empty(Export().Warnings);

        var to = new NewGame("Field_Child", "Gate");
        NewGame.Set(_project, to);
        Assert.Equal(to, NewGame.Read(_project));
        Assert.Contains($"import \"./{NewGame.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(_project), ModScripts.Entry)));
        var mod = Export();
        Assert.Contains("Preview", Assert.Single(mod.Warnings));
        string key = NewGame.Key(_project);
        var chart = EventFlowReader.Read(mod.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts.Single();
        var go = Assert.IsType<ActionEvent>(chart.Events[2]);
        Assert.Equal(("Field_Child", "Gate"), (Value("NextBanc"), Value("NextStartPos")));
        // The map opens as from a loaded save: nothing is named that plays there, and no exit of that map is.
        Assert.Equal((-1, "", ""), (go.Next, Value("BootEventName"), Value("EventStarterName")));
        Assert.Equal(NewGame.GoFlag(_project), ((ActionEvent)chart.Events[1]).Parameters.Single(item => item.Name == "GameDataName").Value);
        string placed = Encoding.UTF8.GetString(mod.Files.Single(file => file.Path.EndsWith($"{NewGame.Opening}_Static.bcett.byml.json")).Data);
        Assert.Contains($"\"RequestEventName\": \"{key}\"", placed);
        Assert.Equal(2, mod.Files.Count(file => file.Path.Contains("/events")));

        // A start in the map the game begins in was seen in the game.
        NewGame.Set(_project, new NewGame(NewGame.Opening, "Gate"));
        string note = Assert.Single(Export(("patches/00-new-maps/Banc/BancBasedResource/StartPos.byml.zs.json", """{ "value": "Gate" }"""u8.ToArray())).Warnings);
        Assert.Contains("after the game's own opening", note);
        Assert.DoesNotContain("Preview", note);

        object? Value(string name) => go.Parameters.Single(item => item.Name == name).Value;
    }

    [Fact]
    public void WhatStandsInTheWayIsSaid()
    {
        void Left(string why, params (string, byte[])[] files)
        {
            var mod = Export(files);
            Assert.Contains(why, Assert.Single(mod.Warnings));
            Assert.Equal(files.Length, mod.Files.Count);
        }
        NewGame.Set(_project, new NewGame("Nowhere_Child", "Gate"));
        Left("there is no map Nowhere_Child");
        NewGame.Set(_project, new NewGame("Field_Child", "Mine"));
        Left("has no start point Mine");
        // One the mod adds to the game's table, in it whole or as a patch.
        Assert.Contains("Preview", Assert.Single(Export(("romfs/Banc/BancBasedResource/StartPos.byml", "..Mine.."u8.ToArray())).Warnings));
        Assert.Contains("Preview", Assert.Single(Export(("patches/00-new-maps/Banc/BancBasedResource/StartPos.byml.zs.json",
            """{ "ops": [{ "op": "add", "path": "/Field_Child/Mine", "value": {} }] }"""u8.ToArray())).Warnings));
        File.AppendAllText(NewGameScript.Path(_project), "// mine");
        Left("was changed by hand");
        File.WriteAllText(NewGame.Path(_project), "[");
        Left("cannot be read");
    }

    [LongshotFact]
    public void TheScriptAsksOnceAndOnlyInANewGame()
    {
        NewGame.Set(_project, new NewGame("Field_Child", "Gate"));
        FakeGame.Run(LongshotFactAttribute.Program(), _project, """
            import type { FakeGame, Tests } from "longshot/testing";
            const GO = "GO_FLAG";
            const QUEST = "Step_Meet_DekuTree";
            const VISITED = ["IsVisitLocation.KokiriForest", "IsVisitLocation.Field"];
            const begin = (game: FakeGame, played: number, step = "Step01") => {
              game.setGameDataList({ enums: { [QUEST]: ["NotReady", "Ready", "Step01", "Step02", "Step03", "Complete"] } });
              game.setFlag(QUEST, step, { kind: "enum" });
              game.setFlag(GO, 0, { kind: "bool" });
              for (const mark of VISITED) if (game.flag(mark) !== 1) game.setFlag(mark, 0, { kind: "bool" });
              game.setFlag("PlayReport_PlaySecond", played, { kind: "int" });
              game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12 });
            };
            const taken = (game: FakeGame) => game.logs.filter((line) => line.text.startsWith("A new game")).length;
            export default {
              "a new game goes there once": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 3);
                await game.frames(90);
                assert.equal(game.flag(GO), 1);
                // (the event turns it off)
                game.setFlag(GO, 0, { kind: "bool" });
                await game.frames(400);
                assert.equal(game.flag(GO), 0);
                assert.equal(taken(game), 1);
                game.saveGame(0);
                await game.frames(5);
                game.fresh();
                await game.frames(5);
                game.loadSlot(0);
                begin(game, 30);
                await game.frames(400);
                assert.equal(game.flag(GO), 0);
              } },
              "the opening is played to its end first": { fake: true, run: async (game, assert) => {
                await game.start();
                // Its first event has loaded the forest, and Link can play for a moment.
                begin(game, 3, "Ready");
                await game.frames(120);
                assert.equal(game.flag(GO), 0);
                // Its second one: it begins the quest, and goes on.
                game.setState({ mode: "movie" });
                await game.frames(60);
                game.setFlag(QUEST, "Step01", { kind: "enum" });
                await game.frames(300);
                assert.equal(game.flag(GO), 0);
                game.setState({ mode: "play" });
                await game.frames(30);
                assert.equal(game.flag(GO), 0);
                // A map that has loaded before the trip was asked for is not the trip.
                assert.equal(taken(game), 0);
                await game.frames(60);
                assert.equal(game.flag(GO), 1);
                // The event takes him: off, a load, and he is there.
                game.setFlag(GO, 0, { kind: "bool" }).setState({ mode: "loading" });
                await game.frames(30);
                assert.deepEqual(VISITED.map((mark) => game.flag(mark)), [0, 0]);
                game.enterMap("Field_Child", { age: "child" });
                await game.frames(400);
                assert.equal(game.flag(GO), 0);
                assert.equal(taken(game), 1);
                // The pause menu has the maps of the forest and of where he starts.
                assert.deepEqual(VISITED.map((mark) => game.flag(mark)), [1, 1]);
              } },
              "the save the opening ends with still goes there": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 3);
                await game.frames(10);
                game.saveGame(0);
                await game.frames(5);
                game.fresh();
                await game.frames(5);
                game.loadSlot(0);
                begin(game, 700);
                await game.frames(90);
                assert.equal(game.flag(GO), 1);
              } },
              "an opening that begins no quest is waited for too": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 3, "NotReady");
                await game.frames(500);
                assert.equal(game.flag(GO), 0);
                await game.frames(200);
                assert.equal(game.flag(GO), 1);
              } },
              "a game from before the mod stays where it is": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 5000);
                await game.frames(400);
                assert.equal(game.flag(GO), 0);
                assert.deepEqual(VISITED.map((mark) => game.flag(mark)), [0, 0]);
                assert.equal(taken(game), 0);
              } },
            } satisfies Tests;

            """.Replace("GO_FLAG", NewGame.GoFlag(_project)));
    }
}
