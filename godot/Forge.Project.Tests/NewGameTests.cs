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
        // The event ends at the trip, so the one that lifts the loading screen there is named, and no exit of that map is.
        Assert.Equal((-1, NewGame.Arrive, ""), (go.Next, Value("BootEventName"), Value("EventStarterName")));
        Assert.Equal(NewGame.GoFlag(_project), ((ActionEvent)chart.Events[1]).Parameters.Single(item => item.Name == "GameDataName").Value);
        string placed = Encoding.UTF8.GetString(mod.Files.Single(file => file.Path.EndsWith($"{NewGame.Opening}_Static.bcett.byml.json")).Data);
        Assert.Contains($"\"RequestEventName\": \"{key}\"", placed);
        Assert.Equal(2, mod.Files.Count(file => file.Path.Contains("/events")));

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
            const begin = (game: FakeGame, played: number) => {
              game.setFlag(GO, 0, { kind: "bool" });
              game.setFlag("PlayReport_PlaySecond", played, { kind: "int" });
              game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12 });
            };
            const taken = (game: FakeGame) => game.logs.filter((line) => line.text.startsWith("A new game")).length;
            export default {
              "a new game goes there once": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 3);
                await game.frames(5);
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
              "a game from before the mod stays where it is": { fake: true, run: async (game, assert) => {
                await game.start();
                begin(game, 5000);
                await game.frames(400);
                assert.equal(game.flag(GO), 0);
                assert.equal(taken(game), 0);
              } },
            } satisfies Tests;

            """.Replace("GO_FLAG", NewGame.GoFlag(_project)));
    }
}
