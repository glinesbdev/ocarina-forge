using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The event of the game's behind a cutscene with lines: what an export writes, and how the camera follows it.</summary>
[Trait("Area", "Cutscenes")]
public sealed class CutsceneEventsTests : IDisposable
{
    const string Bank = "Banc/Field/Field_Child_Static.bcett.byml", FlagList = "GameData/GameDataList.Product.110.byml",
        Host = "Event/EventFlow/" + CutsceneEvents.Flow + ".bfevfl", Who = "Npc_Test";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-cutscene-events-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dump;

    public CutsceneEventsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(FlagList, BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?> { ["Bool"] = new List<object?>(), ["Int"] = new List<object?>() } }));
        foreach (string table in new[] { "EventSetting", "GameAnalyzedEventInfo" })
            Game($"RSDB/{table}.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?> { new Dictionary<string, object?> { ["__RowId"] = CutsceneEvents.Event } }));
        Game(Host, SyntheticEventFlow.Write(new EventFile(CutsceneEvents.Flow,
        [
            new Flowchart(CutsceneEvents.Flow, [new FlowActor("GameSystemActor", "", "", ["EventTalkWithSpeakerName"], [], [])],
            [
                new ActionEvent("Event5", -1, 0, "EventTalkWithSpeakerName",
                    [new("IsWaitEnd", true), new("SpeakerActor", "Somebody"), new("MessageId", CutsceneEvents.LineFile + ":Game")]),
            ], [new("CheckRestrictedDoor", 0, [])]),
        ], [])));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [CutsceneEvents.LineFile + ".msbt"] = SyntheticMsbt.Write([("Game", "x"u8.ToArray())]),
            [CutsceneEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([("Npc_Test_Name", "x"u8.ToArray())]),
        }));
        Game($"Pack/Actor/{Who}.pack.zs", [1]);
        Map(groups: true);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(DumpFolder.Open(_dump).Romfs, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    void Map(bool groups)
    {
        var bank = new Dictionary<string, object?> { ["Actors"] = new List<object?>() };
        if (groups) bank["AiGroups"] = new List<object?>();
        Game(Bank, BymlWriter.Dump(bank));
    }

    static CutView View(double x) => new(new CutPoint(x, 3, 8), new CutPoint(0, 1, 0), 40);

    static readonly Cutscene Meeting = new("Saria waits", "Field_Child", true, true,
    [
        new CutShot(1, View(0), null, "even", 0, [new CutLine(Who, "One {a}", 0.25, 0.5)]),
        new CutShot(1, View(-5), null, "even", 0, [new CutLine("The King", "Two", 0.5, 0.25)]),
    ]);

    CutsceneEvents.Result Collect(List<string> warnings, params Cutscene[] scenes)
    {
        Cutscenes.Save(_project, scenes);
        return CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
    }

    static JsonElement Json(CutsceneEvents.Result result, string name) =>
        JsonDocument.Parse(result.Files.Single(file => file.Path == $"{CutsceneEvents.PatchFolder}/{name}").Data).RootElement;

    [Fact]
    public void ALogicModuleFromNothingReadsBack()
    {
        var module = AinbFile.Read(LogicModuleWriter.FlagAsksForEvent("Mine", "Actor_1", "Go"));
        Assert.Equal(("Mine.logic.module", "Logic"), (module.Name, module.Category));
        Assert.Equal(["ActorLogicEventRequestActor", "HoldGameDataGetBoolSimple"], module.Nodes.Select(node => node.Name));
        Assert.Contains(module.Nodes[0].Params, item => item.Name == "InstanceName" && Equals(item.Value, "Actor_1"));
        Assert.Equal((1, 0), module.Nodes[0].Inputs.Where(input => input.Name == "EventRequestTrigger").Select(input => (input.From, input.Output)).Single());
        Assert.Contains(module.Nodes[1].Inputs, input => input.Name == "GameDataNameBool" && Equals(input.Value, "Go"));
        Assert.Throws<ArgumentException>(() => LogicModuleWriter.Write("x", [LogicModuleWriter.RequestActor("a", new LogicInput("b", 1.5f))]));
    }

    [Fact]
    public void AnExportHoldsTheEventItsLinesAndWhatAsksForIt()
    {
        var warnings = new List<string>();
        var result = Collect(warnings, Meeting);
        Assert.Contains("start it again", Assert.Single(warnings));
        string key = CutsceneEvents.Key(_project, Meeting), go = CutsceneEvents.GoFlag(_project, Meeting), cue = CutsceneEvents.CueFlag(_project, Meeting);
        foreach (var (path, data) in result.Files.Where(file => file.Path.EndsWith(".json")))
        {
            var found = PatchCheck.Check(DumpFolder.Open(_dump), data);
            Assert.True(found.Refused.Count + found.Warnings.Count == 0, $"{path}: {string.Join(" ", found.Refused.Concat(found.Warnings))}");
        }
        Assert.Equal(new Dictionary<uint, string> { [Murmur3.Hash32(go)] = "bool", [Murmur3.Hash32(cue)] = "int" }, result.Flags);
        Assert.Equal((key, CutsceneEvents.Event), (Json(result, "events1.json").GetProperty("rows")[0].GetProperty("key").GetString(),
            Json(result, "events0.json").GetProperty("rows")[0].GetProperty("from").GetString()));

        // The flag is taken back, then each line is said between its two cues.
        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        var said = new List<string>();
        for (int next = chart.EntryPoints[0].Event; next >= 0;)
        {
            var step = Assert.IsType<ActionEvent>(chart.Events[next]);
            object? Value(string name) => step.Parameters.Single(item => item.Name == name).Value;
            said.Add(step.Action switch
            {
                "EventWait" => $"wait {Value("Frames")}",
                "EventTalkWithSpeakerName" => $"{Value("SpeakerActor")} {Value("MessageId")}",
                "EventMoveToTargetPosCamera" => $"angle {Value("TargetFovy")}",
                _ => $"{Value("GameDataName")} {Value("Value")}",
            });
            next = step.Next;
        }
        string king = "ForgeSpeaker_" + Murmur3.Hash32("The King").ToString("x8");
        Assert.Equal(
        [
            $"{go} False", "angle 40", "wait 8", $"{cue} 1", $"{Who} {CutsceneEvents.LineFile}:{key}_00", $"{cue} 2",
            "wait 23", $"{cue} 3", $"{king} {CutsceneEvents.LineFile}:{key}_01", $"{cue} 4", "wait 8", $"{cue} 5",
        ], said);
        Assert.Equal(["One {{a}}", "Two"], Json(result, "texts/USen/lines.json").GetProperty("texts").EnumerateArray().Select(op => op.GetProperty("text").GetString()));
        var name = Json(result, "texts/USen/names.json").GetProperty("texts")[0];
        Assert.Equal((king + "_Name", "The King"), (name.GetProperty("label").GetString(), name.GetProperty("text").GetString()));

        var placed = Json(result, Bank + ".json").GetProperty("placements")[0];
        Assert.Equal(key, placed.GetProperty("value").GetProperty("Dynamic").GetProperty("RequestEventName").GetString());
        var group = Json(result, Bank + ".groups.json").GetProperty("ops")[0];
        Assert.Equal("AiGroups/-", group.GetProperty("path").GetString());
        var reference = group.GetProperty("value").GetProperty("References")[0];
        Assert.Equal(placed.GetProperty("hash").GetString(), "0x" + reference.GetProperty("Reference").GetUInt64().ToString("x16"));
        Assert.True(reference.GetProperty("Reference").GetUInt64() >> 62 == 3 && group.GetProperty("value").GetProperty("Hash").GetUInt64() >> 62 == 3);
        string module = $"ForgeCutscene_{key[^8..]}";
        Assert.Equal($"Logic/Module/ForgeCutscene/{module}.logic.module.ain", group.GetProperty("value").GetProperty("Logic").GetString());
        var tree = AinbFile.Read(result.Files.Single(file => file.Path == $"romfs/Logic/{module}.logic.module.ainb").Data);
        Assert.Contains(tree.Nodes[0].Params, item => Equals(item.Value, reference.GetProperty("Id").GetString()));
        Assert.Contains(tree.Nodes[1].Inputs, item => Equals(item.Value, go));
        Assert.Contains($"event: {{ go: \"{go}\", cue: \"{cue}\" }}", File.ReadAllText(Path.Combine(ModScripts.Path(_project), Cutscenes.Generated)));
    }

    [Fact]
    public void AMapWithoutGroupsGetsItsListOnce()
    {
        Map(groups: false);
        var result = Collect([], Meeting, Meeting with { Name = "Two" });
        var op = Json(result, Bank + ".groups.json").GetProperty("ops")[0];
        Assert.Equal(("AiGroups", 2), (op.GetProperty("path").GetString(), op.GetProperty("value").GetArrayLength()));

        // The project's own new groups make the list too: the cutscenes' then go to its end.
        var files = result.Files.Append(($"patches/{Bank}.groups.json", Encoding.UTF8.GetBytes($$"""{"target":"{{Bank}}","ops":[{"op":"add","path":"AiGroups","value":[]}]}"""))).ToList();
        CutsceneEvents.JoinGroups(files);
        Assert.Equal(["AiGroups/-", "AiGroups/-"], Json(result with { Files = files }, Bank + ".groups.json").GetProperty("ops").EnumerateArray().Select(item => item.GetProperty("path").GetString()));
    }

    [Fact]
    public void WhatHasNoEventIsSaid()
    {
        var warnings = new List<string>();
        Assert.Empty(Collect(warnings, Meeting with { Map = "" }, Meeting with { Name = "Quiet", Shots = [Meeting.Shots[0] with { Lines = [] }] }).Files);
        Assert.Empty(warnings);
        Assert.Empty(Collect(warnings, Meeting with { Map = "None" }).Files);
        Assert.Contains("which the dump does not have", Assert.Single(warnings));
        File.Delete(Path.Combine(DumpFolder.Open(_dump).Romfs, Host));
        warnings.Clear();
        Assert.Empty(Collect(warnings, Meeting).Files);
        Assert.Contains("a box of the mod's own", Assert.Single(warnings));
    }

    /// <summary>A running game takes the new script but keeps the old event: the two must not take each other for theirs.</summary>
    [Fact]
    public void OtherLinesAreAnotherEventAndAnotherViewIsNot()
    {
        string key = CutsceneEvents.Key(_project, Meeting);
        Cutscene With(CutShot shot) => Meeting with { Shots = [shot, Meeting.Shots[1]] };
        var first = Meeting.Shots[0];
        Assert.Equal(key, CutsceneEvents.Key(_project, With(first with { From = View(3), Ease = "smooth" })));
        foreach (var other in new[]
        {
            With(first with { To = View(4) }), // (the camera moves as the line ends, so there is that to wait for)
            With(first with { Seconds = 2 }), With(first with { Lines = [first.AllLines[0] with { Text = "Other" }] }),
            With(first with { Lines = [first.AllLines[0] with { Speaker = "" }] }), With(first with { Lines = [first.AllLines[0] with { Seconds = 0.25 }] }),
            With(first with { Lines = [.. first.AllLines, new CutLine("", "More", 0.8, 0.1)] }), Meeting with { Name = "Other" }, Meeting with { Map = "Other" },
        })
            Assert.NotEqual(key, CutsceneEvents.Key(_project, other));
    }

    [Fact]
    public void ASlipInACharactersNameIsSaid()
    {
        var warnings = new List<string>();
        Collect(warnings, Meeting with { Shots = [Meeting.Shots[0] with { Lines = [new CutLine("Npc_Tes", "a", 0, 0.5)] }] });
        Assert.Contains(warnings, text => text.Contains("the game has no character Npc_Tes"));
        var together = Meeting with { Shots = [Meeting.Shots[0] with { Lines = [new CutLine("", "a", 0, 0.5), new CutLine("", "b", 0, 0.5)] }] };
        Assert.Contains(Cutscenes.NotesOf(together), note => note.Contains("one after another"));
        Assert.DoesNotContain(Cutscenes.NotesOf(Meeting), note => note.Contains("one after another"));
    }

    [Fact]
    public void ALongLineIsBrokenAsTheGamesBoxTakesIt()
    {
        string text = CutsceneEvents.Wrapped(string.Join(' ', Enumerable.Repeat("word", 60)));
        Assert.Equal(2, text.Split("\n\n").Length);
        Assert.All(text.Split("\n\n"), box => Assert.True(box.Split('\n').Length <= 3));
        Assert.All(text.Split('\n'), row => Assert.True(row.Length <= 60));
        Assert.Equal("a\nb {{c}}", CutsceneEvents.Wrapped(" a \r\n\r\nb {c}"));
        Assert.NotNull(ConversationExport.Line(text, out _, out var sizes));
        Assert.Empty(sizes);
    }

    [LongshotFact]
    public void TheCameraFollowsTheEventInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var inField = Meeting with { Map = "test-field" };
        // (the owner's: a line, a cut, then two lines that both start with the second shot)
        var together = inField with { Name = "Together", Shots = [inField.Shots[0], inField.Shots[1] with { Lines = [new CutLine("", "b", 0, 0.75), new CutLine("", "c", 0, 0.75)] }] };
        // (the owner's on the Animation panel: a glide that ends in a cut just as the first line's time does)
        static CutKey Key(double time, double x) => new(time, new CutView(new CutPoint(x, 5, 0), new CutPoint(x, 5, 9)));
        var training = new Cutscene("Training", "test-field", true, true, [], new CutTimeline("res://cutscenes/Training.tscn", 6,
            [Key(0, 0), Key(2.998, 30), Key(3, 30), Key(3, 100), Key(6, 100)],
            [new CutLine("", "a", 2.5, 2.5), new CutLine("", "b", 3, 2.5), new CutLine("", "c", 3, 2.5)], [], []));
        var beside = training with { Name = "Beside", Timeline = training.Timeline! with { Lines = [.. training.Timeline.Lines.Select(line => line with { Meanwhile = true })] } };
        Cutscenes.Save(_project, [inField, together, training, beside]);
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), """
            import { cutscenes } from "./cutscenes.generated.ts";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            flagChanged.on(async (e) => {
              if (e.value === 3) cutscenes.stop();
              else if (e.value) log.info(`answer ${await cutscenes.play(e.value === 5 ? "beside" : e.value === 4 ? "training" : e.value === 2 ? "together" : "saria waits")}`);
            }, { flag: "Go" });

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), "main.ts"), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, $$"""
            const GO = "{{CutsceneEvents.GoFlag(_project, inField)}}", CUE = "{{CutsceneEvents.CueFlag(_project, inField)}}";
            const GO2 = "{{CutsceneEvents.GoFlag(_project, together)}}", CUE2 = "{{CutsceneEvents.CueFlag(_project, together)}}";
            const GO4 = "{{CutsceneEvents.GoFlag(_project, beside)}}", CUE4 = "{{CutsceneEvents.CueFlag(_project, beside)}}";
            const GO3 = "{{CutsceneEvents.GoFlag(_project, training)}}", CUE3 = "{{CutsceneEvents.CueFlag(_project, training)}}";
            const start = async (game, known = true, which = 1) => {
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              game.setFlag("Go", 0);
              if (known) { game.setFlag(GO, 0); game.setFlag(CUE, 5); } // (5: how the last time left it)
              await game.frames(5);
              game.setFlag("Go", which); await game.frames(3);
            };
            // What the game does with the request: its first step takes the flag back.
            const event = async (game) => { game.setState({ mode: "movie" }); game.setFlag(GO, 0); await game.frames(3); };
            const cue = async (game, n, frames = 60) => { game.setFlag(CUE, n); await game.frames(frames); };
            const said = (game) => game.logs.map((l) => l.text).filter((t) => t.startsWith("answer"));
            const x = (game) => game.camera.view.position.x;
            const given = (game, assert) => {
              assert.equal(game.camera.view.overridden, false);
              assert.equal(game.hudHidden, false);
              assert.equal(game.ui.nodes().length, 0);
              assert.equal(game.damage({ hit: 4 }).hit, 4);
              assert.deepEqual(game.faults, []);
            };
            export default {
              "each line waits for the player": async (game, assert) => {
                await start(game);
                assert.deepEqual([game.flag(GO), game.flag(CUE), game.camera.view.overridden], [1, 0, true]);
                game.input.setPad({ buttons: { a: true } }); await game.frames(2);
                assert.equal(!!game.input.gameReads.buttons.a, false); // (held until the event has him)
                await event(game);
                game.input.setPad({ buttons: { a: true } }); await game.frames(2);
                assert.equal(!!game.input.gameReads.buttons.a, true); // (A is the text box's)
                assert.deepEqual([game.hudHidden, game.ui.nodes().length, game.damage({ hit: 4 }).hit], [false, 0, 0]);
                await cue(game, 1, 300);
                assert.equal(x(game), 0); // (still the first shot, five seconds on)
                await cue(game, 2);
                assert.equal(x(game), -5);
                await cue(game, 3, 300); await cue(game, 4, 200);
                assert.equal(game.camera.view.overridden, true);
                await cue(game, 5, 3);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "lines of one time are said one after another": async (game, assert) => {
                game.enterMap("test-field"); game.setFlag(GO2, 0); game.setFlag(CUE2, 0);
                await start(game, true, 2);
                game.setState({ mode: "movie" }); game.setFlag(GO2, 0); await game.frames(3);
                const next = async (n, frames = 60) => { game.setFlag(CUE2, n); await game.frames(frames); };
                await next(1, 300); assert.equal(x(game), 0);
                for (const n of [2, 3, 4, 5]) { await next(n, 200); assert.deepEqual([n, x(game), game.camera.view.overridden], [n, -5, true]); }
                await next(6); await next(7, 3);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "the camera stands still while a box is open": async (game, assert) => {
                game.enterMap("test-field"); game.setFlag(GO3, 0); game.setFlag(CUE3, 0);
                await start(game, true, 4);
                game.setState({ mode: "movie" }); game.setFlag(GO3, 0); await game.frames(150);
                const next = async (n, frames = 200) => { game.setFlag(CUE3, n); await game.frames(frames); };
                await next(1, 600); assert.ok(x(game) > 25 && x(game) < 25.1, `with the box open it is at ${x(game)}`);
                await next(2, 15); assert.ok(x(game) > 27 && x(game) < 28, `a quarter of a second after it is at ${x(game)}`);
                await game.frames(20); assert.equal(x(game), 100);
                for (const n of [3, 4, 5, 6]) { await next(n); assert.equal(x(game), 100); }
                await next(7, 3);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "a cut at the end of a line that all goes on beside waits for the player": async (game, assert) => {
                game.enterMap("test-field"); game.setFlag(GO4, 0); game.setFlag(CUE4, 0);
                await start(game, true, 5);
                game.setState({ mode: "movie" }); game.setFlag(GO4, 0); await game.frames(150);
                assert.ok(x(game) > 24 && x(game) < 26, `before the line it is at ${x(game)}`);
                const next = async (n, frames = 200) => { game.setFlag(CUE4, n); await game.frames(frames); };
                await next(1, 600); assert.ok(x(game) > 29 && x(game) <= 30, `with the box open it is at ${x(game)}`);
                await next(2, 3); assert.equal(x(game), 100);
                for (const n of [3, 4, 5, 6]) { await next(n); assert.equal(x(game), 100); }
                await next(7, 3);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "an event cut short ends it": async (game, assert) => {
                await start(game); await event(game); await cue(game, 1, 5);
                game.setState({ mode: "play" }); await game.frames(60);
                assert.deepEqual(said(game), ["answer skipped"]);
                given(game, assert);
              },
              "without its event the mod shows the lines": async (game, assert) => {
                await start(game); await game.frames(250);
                assert.deepEqual([game.flag(GO), game.hudHidden, game.ui.nodes().length > 0], [0, true, true]);
                await game.frames(150);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "a flag the game does not have is no fault": async (game, assert) => {
                await start(game, false);
                assert.equal(game.hudHidden, true);
                await game.frames(200);
                assert.deepEqual(said(game), ["answer finished"]);
                given(game, assert);
              },
              "stopped before it began, the request is taken back": async (game, assert) => {
                await start(game); game.setFlag("Go", 3); await game.frames(5);
                assert.deepEqual([said(game), game.flag(GO)], [["answer stopped"], 0]);
                given(game, assert);
              },
            };
            """);
    }
}
