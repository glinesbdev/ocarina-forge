using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Cutscenes of a mod's own: their file, what is wrong with one, the scripts made from them, and playing them in Longshot's fake game.</summary>
[Trait("Area", "Cutscenes")]
public sealed class CutscenesTests : IDisposable
{
    readonly string _project = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "forge-cutscenes-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_project, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static CutView View(double x, double y, double z, double fov = 50) => new(new CutPoint(x, y, z), new CutPoint(0, 1, 0), fov);

    static readonly Cutscene Meeting = new("Saria waits", "test-field", true, true,
    [
        new CutShot(1, View(0, 3, 8, 40), View(4, 3, 8, 40), "even", 0, [new CutLine("Saria", "Hi, \"Link\"! ${1}", 0.25, 0.5)]),
        new CutShot(1, View(-5, 2, 2, 60), null, "smooth", 0.5, [new CutLine("", "...", 0.5, 0.5)]),
    ]);

    string Script(string name) => Path.Combine(ModScripts.Path(_project), name);

    [Fact]
    public void ACutsceneIsKeptAndItsScriptsAreMade()
    {
        var (written, _) = Cutscenes.Save(_project, [Meeting]);
        Assert.True(written);
        var kept = Assert.Single(Cutscenes.Read(_project).Scenes);
        Assert.Equal(Meeting.Shots[0].From, kept.Shots[0].From);
        Assert.Equal(Meeting.Shots[0].AllLines, kept.Shots[0].AllLines);
        Assert.Null(kept.Shots[1].To);
        string code = File.ReadAllText(Script(Cutscenes.Generated));
        Assert.StartsWith(Cutscenes.Marker, code);
        Assert.Contains("\"Saria waits\": {", code);
        Assert.Contains("says: \"Hi, \\\"Link\\\"! ${1}\"", code);
        Assert.StartsWith(Cutscenes.PlayerMarker, File.ReadAllText(Script(Cutscenes.GeneratedPlayer)));
        Assert.Contains($"import \"./{Cutscenes.Generated}\";", File.ReadAllText(Script("main.ts")));
        Assert.Superset(new HashSet<string> { "camera.write", "input.write", "state.read", "state.write", "ui.hud" },
            ModScripts.Permissions(_project).ToHashSet());
        Assert.Equal(("Saria waits", "2 s · test-field"), Assert.Single(Cutscenes.Names(_project)));
        Assert.False(Cutscenes.Refresh(_project));
    }

    [Fact]
    public void AScriptChangedByHandIsNotOverwritten()
    {
        Cutscenes.Save(_project, [Meeting]);
        File.AppendAllText(Script(Cutscenes.Generated), "// mine\n");
        var (written, message) = Cutscenes.Save(_project, [Meeting with { Name = "Other" }]);
        Assert.False(written);
        Assert.Contains("changed by hand", message);
        Assert.EndsWith("// mine\n", File.ReadAllText(Script(Cutscenes.Generated)));
        Assert.Equal("Other", Assert.Single(Cutscenes.Read(_project).Scenes).Name);
        File.Delete(Script(Cutscenes.Generated));
        Assert.True(Cutscenes.Save(_project, Cutscenes.Read(_project).Scenes).Written);
    }

    [Fact]
    public void ANewerOrBrokenFileIsSaidAndLeftAlone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Cutscenes.Path(_project))!);
        foreach (string text in new[] { "{", "{\"format\":99,\"scenes\":[]}", "{\"format\":1,\"scenes\":[{\"name\":\"a\"}]}", "{\"format\":1}" })
        {
            File.WriteAllText(Cutscenes.Path(_project), text);
            Assert.Throws<InvalidOperationException>(() => Cutscenes.Read(_project));
            Assert.Throws<InvalidOperationException>(() => Cutscenes.Save(_project, []));
            Assert.Equal(text, File.ReadAllText(Cutscenes.Path(_project)));
            Assert.Empty(Cutscenes.Names(_project));
        }
    }

    [Fact]
    public void WhatIsWrongIsSaidWithItsShotAndLeftOutOfTheScript()
    {
        Assert.Empty(Cutscenes.ProblemsOf(Meeting, [Meeting]));
        List<(int Shot, string Text)> Wrong(Cutscene scene) => Cutscenes.ProblemsOf(scene, [scene]);
        Assert.Contains(Wrong(Cutscenes.New([])), item => item.Shot == 0 && item.Text.Contains("Use this view"));
        Assert.Contains(Wrong(Meeting with { Name = "1st" }), item => item.Shot == -1);
        Assert.Contains(Wrong(Meeting with { Shots = [] }), item => item.Text == "Add a shot.");
        Cutscene With(CutShot shot) => Meeting with { Shots = [Meeting.Shots[0], shot] };
        var good = Meeting.Shots[1];
        foreach (var bad in new[]
        {
            good with { Seconds = 0 }, good with { Seconds = double.NaN }, good with { Blend = 2 }, good with { Ease = "?" },
            good with { From = new CutView(new CutPoint(0, 0, 0), new CutPoint(0, 0, 0)) }, good with { To = View(0, 0, 5, 200) },
            good with { Lines = [new CutLine("A", " ", 0, 1)] }, good with { Lines = [new CutLine("A", "b", 1, 1)] },
        })
            Assert.Contains(Wrong(With(bad)), item => item.Shot == 1);
        var twin = Meeting with { Name = "saria WAITS" };
        Assert.NotEmpty(Cutscenes.ProblemsOf(twin, [Meeting, twin]));
        string code = Cutscenes.Compile([Cutscenes.New([])]);
        Assert.Contains("My cutscene is not complete", code);
        Assert.DoesNotContain("shots:", code);
        Cutscenes.Save(_project, [Meeting, Cutscenes.New([])]);
        var warnings = new List<string>();
        Cutscenes.ExportWarnings(_project, warnings);
        Assert.Contains("left out: \"My cutscene\".", Assert.Single(warnings));
        Assert.Equal("My cutscene 2", Cutscenes.New([Cutscenes.New([])]).Name);
    }

    [Fact]
    public void ThePreviewShowsTheViewAndTheLineOfATime()
    {
        Assert.Equal(2, Cutscenes.ViewAt(Meeting, 0.5)!.At.X, 6);
        Assert.Equal(4, Cutscenes.ViewAt(Meeting, 1)!.At.X, 6); // (the second shot comes over from the first)
        Assert.Equal(-0.5, Cutscenes.ViewAt(Meeting, 1.25)!.At.X, 6);
        Assert.Equal(-5, Cutscenes.ViewAt(Meeting, 9)!.At.X, 6);
        Assert.Null(Cutscenes.LineAt(Meeting, 0.1));
        Assert.Equal("Saria", Cutscenes.LineAt(Meeting, 0.3)!.Speaker);
        Assert.Null(Cutscenes.LineAt(Meeting, 0.75));
        Assert.Equal("...", Cutscenes.LineAt(Meeting, 1.6)!.Text);
        Assert.Contains(Cutscenes.NotesOf(Meeting with { Shots = [Meeting.Shots[0] with { Lines = [new CutLine("", "a", 0.9, 1)] }] }), note => note.Contains("cut off"));
    }

    /// <summary>What a script of the mod's own does: plays the cutscene of the name it hears, and logs what comes back.</summary>
    const string Mine = """
        import { cutscenes } from "./cutscenes.generated.ts";
        import { flagChanged } from "longshot/game";
        import log from "longshot/log";
        cutscenes.ended.on((e) => log.info(`ended ${e.cutscene} ${e.how} ${cutscenes.playing()}`));
        flagChanged.on(async (e) => {
          if (e.value === 3) cutscenes.stop();
          else if (e.value) log.info(`answer ${await cutscenes.play(e.value === 2 ? "none such" : "saria waits")}`);
        }, { flag: "Go" });

        """;

    const string Start = """
        const start = async (game) => {
          game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
          game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
          game.setFlag("Go", 0);
          await game.frames(5);
        };
        const go = async (game, value = 1) => { game.setFlag("Go", 0); await game.frames(2); game.setFlag("Go", value); await game.frames(3); };
        const given = (game, assert) => {
          assert.equal(game.camera.view.overridden, false);
          assert.equal(game.hudHidden, false);
          assert.equal(game.ui.nodes().length, 0);
          game.input.setPad({ left: { x: 1, y: 0 }, buttons: { plus: false, a: false } });
          assert.equal(game.input.gameReads.left.x, 1);
          assert.equal(game.damage({ hit: 4 }).hit, 4);
        };
        const said = (game) => game.logs.map((l) => l.text);

        """;

    /// <summary>A practice rock cannot be hurt, so a hit on it is never told: the animation it plays at one starts the cutscene.</summary>
    [LongshotFact]
    public void AHitOnWhatCannotBeHurtPlaysACutsceneByItsAnimation()
    {
        string program = LongshotFactAttribute.Program();
        const string rock = "Obj_AttentionRock_A_02";
        Cutscenes.Save(_project, [Meeting]);
        Blocks.Save(_project, [Row("animation", rock, [new BlockCondition("actor:animation", "", "eq", "Damage")], Blocks.Log("{actor:file} plays {actor:animation}"), Play("Saria waits"))]);
        ModScripts.AddNeeded(_project);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, Start + """
            export default {
              "its hit animation, and no other": async (game, assert) => {
                await start(game);
                for (const [key, file] of [["rock", "Obj_AttentionRock_A_02"], ["other", "Obj_AttentionRock_A_01"]]) game.setActor(key, { type: "Object", file });
                await game.frames(3);
                game.playAnimation("rock", 0, "Wait"); game.playAnimation("other", 0, "Damage"); await game.frames(3);
                assert.equal(game.camera.view.overridden, false);
                game.playAnimation("rock", 0, "Damage"); await game.frames(3);
                assert.equal(game.camera.view.overridden, true);
                assert.deepEqual(said(game).filter((t) => t.includes(" plays ")), ["Obj_AttentionRock_A_02 plays Damage"]);
              },
            };
            """);
    }

    [LongshotFact]
    public void ACutscenePlaysAndGivesEverythingBackInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        Cutscenes.Save(_project, [Meeting, Meeting with { Name = "Elsewhere", Map = "other" }]);
        File.WriteAllText(Script("mine.ts"), Mine);
        File.AppendAllText(Script("main.ts"), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, Start + """
            export default {
              "plays": async (game, assert) => {
                await start(game); await go(game);
                assert.equal(game.camera.view.overridden, true);
                assert.equal(game.hudHidden, true);
                assert.equal(game.camera.view.fov, 40);
                game.input.setPad({ left: { x: 1, y: 0 }, buttons: { a: true } });
                await game.frames(2);
                assert.equal(game.input.gameReads.left.x, 0);
                assert.equal(game.damage({ hit: 4 }).hit, 0);
                await game.frames(200);
                assert.equal(said(game).filter((t) => t === "ended Saria waits finished null").length, 1);
                assert.equal(said(game).filter((t) => t === "answer finished").length, 1);
                given(game, assert);
                await go(game);
                assert.equal(game.camera.view.overridden, true);
              },
              "is skipped, once + is pressed anew": async (game, assert) => {
                await start(game);
                game.input.setPad({ buttons: { plus: true } });
                await go(game); await game.frames(5);
                assert.equal(game.camera.view.overridden, true);
                game.input.setPad({ buttons: { plus: false } }); await game.frames(2);
                game.input.setPad({ buttons: { plus: true } }); await game.frames(3);
                assert.ok(said(game).includes("answer skipped"));
                given(game, assert);
              },
              "stops": async (game, assert) => {
                await start(game); await go(game); await go(game, 3);
                assert.ok(said(game).includes("answer stopped"));
                given(game, assert);
              },
              "is refused": async (game, assert) => {
                await start(game); await go(game, 2);
                assert.ok(said(game).includes("answer refused"));
                given(game, assert);
              },
              "a load ends it": async (game, assert) => {
                await start(game); await go(game);
                game.enterMap("other"); await game.frames(5);
                assert.ok(said(game).includes("answer stopped"));
                given(game, assert);
              },
              "says its lines": async (game, assert) => {
                await start(game); await go(game);
                const shown = () => game.ui.nodes().map((n) => n.text).filter((t) => t);
                assert.deepEqual(shown(), ["+  Skip"]);
                await game.frames(20);
                assert.deepEqual(shown(), ["+  Skip", "Saria", "Hi, \"Link\"! ${1}"]);
                // (the picture is the whole screen: a bar at its foot, the box in the middle over it)
                const boxes = game.ui.nodes().filter((n) => n.kind === "Box").map((n) => game.ui.layout(n.id));
                assert.deepEqual(boxes.slice(0, 3).map((b) => [b.x, b.y, b.width, b.height]),
                  [[0, 0, 1920, 1080], [0, 0, 1920, 130], [0, 950, 1920, 130]]);
                const box = boxes.at(-1);
                assert.ok(box.y + box.height <= 920 && Math.abs(box.x + box.width / 2 - 960) <= 1);
                await game.frames(30);
                assert.deepEqual(shown(), ["+  Skip"]);
                await game.frames(45);
                assert.deepEqual(shown(), ["+  Skip", "..."]);
              },
            };
            """);
    }

    static BlockRow Row(string kind, string arg, List<BlockCondition> tests, params BlockAction[] then) =>
        new(new BlockTrigger(kind, arg), new ValueCondition("any", "0"), tests, [.. then]);

    static BlockAction Play(string name) => new("cutscene", Name: name);

    [Fact]
    public void ABlockPlaysACutsceneAndTheScriptItNeedsIsThere()
    {
        // A mod with no cutscene yet still has the script the block's code imports: one that is not there stops the whole mod.
        Blocks.Save(_project, [Row("map", "", [], Play("Saria waits"))]);
        string code = File.ReadAllText(Script(Blocks.Generated));
        Assert.Contains("  cutscenes.play(\"Saria waits\");", code);
        Assert.Contains($"import {{ cutscenes }} from \"./{Cutscenes.Generated}\";", code);
        Assert.True(File.Exists(Script(Cutscenes.Generated)) && File.Exists(Script(Cutscenes.GeneratedPlayer)));
        Assert.Contains("camera.write", ModScripts.Permissions(_project));
        Assert.DoesNotContain("cutscenes", Blocks.Compile([Blocks.NewRow("map", "", null)]).Text);

        Assert.Equal(["Name the cutscene to play."], Blocks.ProblemsOf(Row("map", "", [], Play(""))));
        Assert.NotEmpty(Blocks.ProblemsOf(Row("map", "", [], Play("none"))));
        Assert.NotEmpty(Blocks.ProblemsOf(Row("cutscene", "a-b", [], Play("A"))));
        Assert.NotEmpty(Blocks.ProblemsOf(Row("map", "", [new BlockCondition("cutscene:how", "", "eq", "skipped")], Play("A"))));
        var ends = Row("cutscene", "Saria waits", [new BlockCondition("cutscene:how", "", "eq", "skipped"), Blocks.NewTest("cutscene:playing")], Play("A"));
        Assert.Empty(Blocks.ProblemsOf(ends));
        Assert.Equal("When the cutscene Saria waits ends, if how it ended is skipped and the cutscene playing is none, then play the cutscene A".Replace(", then", ""),
            Blocks.Describe(ends).Replace(", then", "").Replace("none, play", "none play"));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(ends));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row("animation", "Obj_AttentionRock_A_02", [new BlockCondition("actor:animation", "", "eq", "Damage")], Play("Saria waits"))));
        Assert.Equal(4, Blocks.ChoiceOf(Blocks.NewAction("cutscene")));
    }

    [Fact]
    public void ANewNameReachesTheBlocksThatNameTheCutscene()
    {
        var given = new BlockAction("run", Name: "show", Inputs: new() { ["which"] = "Old", ["words"] = "Old" });
        Blocks.Save(_project,
        [
            Row("function", "show", [], Play("{which}"), Blocks.Log("{words}")) with { Inputs = [new BlockInput("which", "Old"), new BlockInput("words")] },
            Row("cutscene", "Old", [new BlockCondition("cutscene:playing", "", "ne", "Old")], Play("Old"), given, Blocks.Log("Old")),
            Row("moment", "Old", [new BlockCondition("cutscene:moment", "", "eq", "Old")], Blocks.Log("Old")),
        ], [Blocks.NewRule() with { Then = [Play("Old")] }]);
        Assert.True(Blocks.RenameCutscene(_project, "Old", "New"));
        var kept = Blocks.Read(_project);
        Assert.Equal(["New", ""], kept.Rows[0].AllInputs.Select(input => input.Value));
        Assert.Equal(("New", "New", "New"), (kept.Rows[1].When.Arg, kept.Rows[1].And[0].Value, kept.Rows[1].Then[0].Name));
        Assert.Equal(("New", "Old"), (kept.Rows[1].Then[1].Inputs!["which"], kept.Rows[1].Then[1].Inputs!["words"]));
        Assert.Equal("Old", kept.Rows[1].Then[2].Text);
        Assert.Equal("New", kept.AllRules[0].AllThen[0].Name);
        Assert.Equal(("New", "Old"), (kept.Rows[2].When.Arg, kept.Rows[2].And[0].Value));
        Assert.False(Blocks.RenameCutscene(_project, "Old", "New"));
    }

    [LongshotFact]
    public void ARuleRunsAtAMomentOfACutsceneInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var view = new CutView(new CutPoint(0, 3, 8), new CutPoint(0, 1, 0), 40);
        Cutscenes.Save(_project, [new Cutscene("Walk", "", true, true, [], new CutTimeline("res://cutscenes/Walk.tscn", 2, [new CutKey(0, view)], [],
            [new CutCue("moment", 0.5, Name: "early"), new CutCue("moment", 1, Name: "half way")], []))]);
        Assert.Equal(["early", "half way"], Cutscenes.Moments(_project, "Walk").Select(item => item.Name));
        Assert.Equal(2, Cutscenes.Moments(_project, "").Count);
        Assert.Empty(Cutscenes.Moments(_project, "Other"));
        Blocks.Save(_project,
        [
            Row("map", "", [], Play("Walk")),
            Row("moment", "Walk", [new BlockCondition("cutscene:moment", "", "eq", "half way")], Blocks.Log("{cutscene:name} reaches {cutscene:moment}")),
            Row("moment", "Other", [], Blocks.Log("another's")),
        ]);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, Start + """
            export default { "a rule hears a moment": async (game, assert) => {
              game.enterMap("other"); await game.frames(5);
              await start(game); await game.frames(200);
              assert.deepEqual([said(game).filter((t) => t.includes("reaches") || t.includes("another")), game.faults], [["Walk reaches half way"], []]);
              given(game, assert);
            } };
            """);
    }

    [LongshotFact]
    public void BlocksPlayACutsceneAndHearItEndInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        Cutscenes.Save(_project, [Meeting with { Map = "" }]); // (of no map: the mod's own box, no event of the game's)
        var given = new BlockAction("run", Name: "show", Inputs: new() { ["which"] = "Saria waits" });
        Blocks.Save(_project,
        [
            Row("function", "show", [], Play("{which}")) with { Inputs = [new BlockInput("which")] },
            Row("function", "say", [], Blocks.Log("given {which}"), Play("{which}")) with { Inputs = [new BlockInput("which")] },
            Row("map", "", [], given),
            Row("flag", "Go", [Blocks.NewTest("cutscene:playing") with { Op = "ne" }], Blocks.Log("during {cutscene:playing}")),
            Row("cutscene", "Saria waits", [new BlockCondition("cutscene:how", "", "eq", "skipped")], Blocks.Log("skipped {cutscene:name}, now {cutscene:playing}"),
                new BlockAction("run", Name: "say", Inputs: new() { ["which"] = "{cutscene:name}" })),
            Row("cutscene", "", [new BlockCondition("cutscene:how", "", "eq", "finished")], Blocks.Log("{cutscene:name} {cutscene:how}")),
        ]);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, Start + """
            export default { "a rule plays it": async (game, assert) => {
              game.enterMap("other"); await game.frames(5); // (the mod starts there, so it hears the next map load)
              await start(game);
              assert.deepEqual([game.camera.view.overridden, said(game), game.faults], [true, ["my script started"], []]);
              game.setFlag("Go", 1); await game.frames(3);
              assert.ok(said(game).includes("during Saria waits"));
              game.input.setPad({ buttons: { plus: true } }); await game.frames(3);
              assert.ok(said(game).includes("skipped Saria waits, now none"));
              assert.ok(said(game).includes("given Saria waits"));
              game.input.setPad({ buttons: { plus: false } }); await game.frames(200);
              assert.ok(said(game).includes("Saria waits finished"));
              game.setFlag("Go", 0); await game.frames(3);
              assert.equal(said(game).filter((t) => t.startsWith("during")).length, 1);
              given(game, assert);
            } };
            """);
    }
}
