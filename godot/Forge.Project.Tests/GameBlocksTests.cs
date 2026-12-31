using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Trigger areas, time, songs, saves, what Link has, Navi, sounds, messages, travel and the mod's own actors in blocks.</summary>
[Trait("Area", "Blocks")]
public sealed class GameBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-blocks");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Wait(string seconds) => new("wait", Number: seconds);

    /// <summary>One rule of each new kind, as the real project's trial and the fake game use them.</summary>
    internal static List<BlockRow> OneOfEach() =>
    [
        When("enter", "Gate", Say("in {area:name}"), new BlockAction("message", "At {area:name}, {link:hearts} hearts", Number: "2")),
        When("leave", "Gate", Say("out {area:name}")),
        When("after", "3", Say("after {timer:seconds}")),
        When("every", "2", Say("every {timer:times}")),
        When("time", "6", Say("morning")),
        When("song", "sariasSong", Say("saria {song:played}")),
        When("song", "", Say("song {song:name}")),
        When("saved", "", Say("saved")),
        When("loaded", "", Say("loaded {save:number} on {map:file}")),
        When("hearts", "2", Say("hearts {level:before} {level:now} {level:way}")),
        When("magic", "", Say("magic {level:now}")),
        When("rupees", "100", Say("rupees {level:way}")),
        When("lifted", "Obj_Pot_A_01", Say("lifted {actor:file}")),
        When("thrown", "", Say("thrown {actor:file}")),
        When("map", "slow-field", Say("one"), Wait("2"), Say("two"), Wait("1"), Say("three")),
        When("map", "sound-field", new BlockAction("sound", Name: "sounds/chime.wav", Number: "50"), new BlockAction("sound", Name: "sounds/hum.wav", Op: "loop"),
            new BlockAction("navi", Name: "Happy_01"), Wait("1"), new BlockAction("sound", Name: "sounds/hum.wav", Op: "stop")),
        When("map", "night-field", Say("night {time:hour}")) with { And = [BlockCondition.Of("any", new("time:hour", "", "ge", "18"), new("time:hour", "", "lt", "6"))] },
        When("map", "gate-field", Say("there")) with { And = [new("area", "", "eq", "Gate"), new("world", "openForest", "false", "")] },
        When("map", "far-field", new BlockAction("travel", Name: "KokiriForest_Child")),
    ];

    [Fact]
    public void EachNewBlockSaysWhatItDoesInWords()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); return Blocks.Describe(row); }
        Assert.Equal("When Link enters Gate, write to the log", Words(When("enter", "Gate", Say("x"))));
        Assert.Equal("When Saria's Song is played, have Navi call out Happy_01", Words(When("song", "sariasSong", new BlockAction("navi", Name: "Happy_01"))));
        Assert.Equal("Every 2.5 seconds of play, play sounds/a.ogg again and again", Words(When("every", "2.5", new BlockAction("sound", Name: "sounds/a.ogg", Op: "loop"))));
        Assert.Equal("When Link's hearts reach 0.5, wait 2 seconds, then show a message",
            Words(When("hearts", "0.5", Wait("2"), new BlockAction("message", "Low"))));
        Assert.Equal("When a save has loaded, if the time of day is at least 18, take Link to A",
            Words(When("loaded", "", new BlockAction("travel", Name: "A")) with { And = [Blocks.NewTest("time:hour")] }));
        Assert.Equal("When PaleWolf appears, if the trigger area Link is in is not Gate, make PaleWolf appear 2 metres in front of Link",
            Words(When("actor", ":PaleWolf", new BlockAction("spawn", Name: ":PaleWolf", At: new BlockPlace())) with { And = [new("area", "", "ne", "Gate")] }));
        // Every new kind of thing is said to be one that no game has shown yet.
        Assert.All(OneOfEach(), row => Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row)));
        Assert.All(OneOfEach(), row => Assert.Empty(Blocks.ProblemsOf(row)));
    }

    [Fact]
    public void WhatIsMissingOrWrongIsSaidOnTheCard()
    {
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        string Action(BlockAction action) => Only(When("saved", "", action, Say("x")));
        Assert.Contains("trigger area", Only(When("enter", "", Say("x"))));
        Assert.Contains("from 0.1", Only(When("every", "0", Say("x"))));
        Assert.Contains("from 0 to 24", Only(When("time", "25", Say("x"))));
        Assert.Contains("not Sarias", Only(When("song", "Sarias", Say("x"))));
        Assert.Contains("quarters", Only(When("hearts", "2.1", Say("x"))));
        Assert.Contains("whole", Only(When("rupees", "2.5", Say("x"))));
        Assert.Contains("from 0.1", Action(Wait("0")));
        Assert.Contains("comes after the wait", Only(When("saved", "", Say("x"), Wait("2"))));
        Assert.Contains("Navi's lines", Action(new BlockAction("navi", Name: "hey")));
        Assert.Contains(".wav, .ogg or .mp3", Action(new BlockAction("sound", Name: "../a.ogg")));
        Assert.Contains("from 0 to 200", Action(new BlockAction("sound", Name: "a.ogg", Number: "300")));
        Assert.Contains("says", Action(new BlockAction("message")));
        Assert.Contains("from 1 to 10", Action(new BlockAction("message", "a", Number: "20")));
        Assert.Contains("{hit:amount} is not known here", Action(new BlockAction("message", "{hit:amount}")));
        Assert.Contains("name the map", Action(new BlockAction("travel")));
        Assert.Contains("area", Only(When("saved", "", Say("x")) with { And = [Blocks.NewTest("area")] }));
        Assert.Contains("state", Only(When("saved", "", Say("x")) with { And = [new("world", "nothing", "true", "")] }));
        Assert.Contains("actor's file", Only(When("actor", ":Pale Wolf", Say("x"))));
    }

    /// <summary>What a script asks for is only what its rules use.</summary>
    [Fact]
    public void EachBlockAsksForWhatItNeeds()
    {
        List<string> Needs(BlockRow row) => ModScripts.Detect(Blocks.Compile([row]).Whole());
        Assert.Equal(["navi", "state.read"], Needs(When("song", "", new BlockAction("navi", Name: "Happy_01"))));
        Assert.Equal(["audio", "state.read"], Needs(When("saved", "", new BlockAction("sound", Name: "a.ogg"))));
        Assert.Equal(["state.read", "ui.hud"], Needs(When("saved", "", new BlockAction("message", "a"))));
        Assert.Equal(["state.read", "storage"], Needs(When("loaded", "", Say("x"))));
        Assert.Equal(["state.read", "state.write"], Needs(When("saved", "", new BlockAction("travel", Name: "A"))));
        Assert.All(OneOfEach().SelectMany(Needs), permission => Assert.Contains(ModScripts.Catalog, item => item.Name == permission));
    }

    [Fact]
    public void WhatComesAfterAWaitIsInsideIt()
    {
        string text = Blocks.Compile([When("saved", "", Say("a"), Wait("2"), Say("b"), Wait("0.5"), Say("c"))]).Text;
        Assert.Contains("""
            saveWriting.on((e) => {
              log.info(`a`);
              wait(2, () => {
                log.info(`b`);
                wait(0.5, () => {
                  log.info(`c`);
                });
              });
            });
            """.ReplaceLineEndings("\n"), text);
    }

    /// <summary>A limit given by a function's input was written into the code as words, which stopped the whole script.</summary>
    [Fact]
    public void ALiveSpawnLimitIsHeldToTheMost()
    {
        var made = Blocks.NewFunction("make some") with
        {
            Inputs = [new BlockInput("most", "")],
            Then = [new BlockAction("spawn", Name: "Enemy_Octorok", Number: "{most}", Op: "total", At: new BlockPlace())],
        };
        string code = Blocks.Compile([made, When("rupees", "", new BlockAction("run", Name: "make some", Inputs: new() { ["most"] = "{level:now}" }))]).Whole();
        Assert.Contains("most = Math.min(Math.floor(most), 64);", code);
        Assert.DoesNotContain("MostSpawned", code);
    }

    [Fact]
    public void OwnActorsGoByTheirNameInTheGame()
    {
        OwnActors.Set(Project, "PaleWolf", OwnActors.From, "Enemy_Wolfos");
        OwnActors.Set(Project, "PaleWolf", OwnActors.Name, "Pale Wolf");
        Assert.Equal([("PaleWolf", "Enemy_Wolfos", "Pale Wolf")], Blocks.OwnNames(Project));
        var rule = Blocks.NewRule() with { From = ":PaleWolf", Then = [Say("bitten")] };
        var rows = new List<BlockRow>
        {
            When("hit", ":PaleWolf", new BlockAction("actor", "health", ":PaleWolf", "1", "sub"), new BlockAction("spawn", Name: ":PaleWolf", At: new BlockPlace())),
            When("link-hit", ":PaleWolf", Say("x")) with { And = [new("hit:owner", "", "ne", ":PaleWolf")] },
        };
        var code = Blocks.Compile(rows, [rule], BlockProject.Of(Project));
        Assert.Empty(code.Warnings);
        Assert.Contains("}, { file: own(\"PaleWolf\") });", code.Text);
        Assert.Contains("if ((e.ownerType === own(\"PaleWolf\") || e.sourceType === own(\"PaleWolf\")) && e.ownerType !== own(\"PaleWolf\")) {", code.Text);
        Assert.Contains("actors.list({ file: own(\"PaleWolf\"), limit: 1024 })", code.Text);
        Assert.Contains("source: { owner: own(\"PaleWolf\") }", code.Text);
        // (Longshot itself finds one of the mod's own by its id where an actor is made)
        Assert.Contains("spawnAt(\":PaleWolf\"", code.Text);
        Assert.Contains("{ PaleWolf: \"Enemy\" }", code.Helpers);
        Assert.Contains("import { self } from \"longshot/mods\";", code.Helpers);
        // One the project does not have is said, and the script still holds.
        Assert.Contains("no actor of its own called PaleWolf", Assert.Single(Blocks.Compile(rows, [rule]).Warnings));
        // Without one nothing of this is in the code.
        Assert.DoesNotContain("own(", Blocks.Compile([When("hit", "Enemy_Wolfos", Say("x"))]).Whole());
    }

    /// <summary>An own actor's new id goes into every box that holds an actor, and into no other that says the same.</summary>
    [Fact]
    public void AnOwnActorsNewIdIsTakenWhereverABoxHoldsAnActorAndNowhereElse()
    {
        const string old = ":PaleWolf", other = ":WolfCub";
        var function = Blocks.NewFunction("make") with
        {
            Inputs = [new BlockInput("who", old), new BlockInput("words", old)],
            Then = [new BlockAction("spawn", Name: "{who}", At: new BlockPlace()), Say("{words}")],
        };
        // (each trigger that waits for an actor)
        string[] waits = [.. BlockEvents.All.Where(item => item.Arg == "actor").Select(item => item.Kind)];
        Assert.Contains("hit", waits);
        List<BlockRow> rows =
        [
            function, .. waits.Select(kind => When(kind, old, Say(old))),
            When("map", old, new BlockAction("spawn", Name: old, At: new BlockPlace()), new BlockAction("actor", "health", old, "1", "sub"),
                new BlockAction("spawn", Name: other, At: new BlockPlace()), new BlockAction("set-flag", Name: old, Number: "1"),
                new BlockAction("run", Name: "make", Inputs: new() { ["who"] = old, ["words"] = old })) with
            {
                And = [new("hit:source", "", "eq", old), BlockCondition.Of("any", new("hit:owner", "", "ne", old), new("hit:owner", "", "ne", other)), new("flag", old, "eq", "1")],
            },
        ];
        var rule = Blocks.NewRule() with { From = old, Target = old, Then = [new BlockAction("spawn", Name: old, At: new BlockPlace())] };
        Blocks.Save(Project, rows, [rule], [new ActorTuning(old, "attack", "mul", "2"), new ActorTuning(other, "attack", "mul", "2")]);
        Assert.True(Blocks.NamesOwn(Project, "PaleWolf"));
        Assert.False(Blocks.NamesOwn(Project, "Pale"));

        Assert.NotNull(Blocks.RenameOwn(Project, "PaleWolf", "Fang"));
        var kept = Blocks.Read(Project);
        Assert.Equal([":Fang", old], kept.Rows[0].AllInputs.Select(input => input.Value));
        Assert.All(kept.Rows.Skip(1).Take(waits.Length), row => Assert.Equal((":Fang", old), (row.When.Arg, row.Then[0].Text)));
        var last = kept.Rows[^1];
        Assert.Equal(old, last.When.Arg);
        Assert.Equal([":Fang", ":Fang", other, old, "make"], last.Then.Select(action => action.Name));
        Assert.Equal((":Fang", old), (last.Then[4].Inputs!["who"], last.Then[4].Inputs!["words"]));
        Assert.Equal([":Fang", ":Fang", other, "1"], Blocks.Tests(last.And).Select(test => test.Value));
        Assert.Equal(old, Blocks.Tests(last.And).Last().Arg);
        var after = Assert.Single(kept.AllRules);
        Assert.Equal((":Fang", ":Fang", ":Fang"), (after.From, after.Target, after.AllThen[0].Name));
        Assert.Equal([":Fang", other], kept.AllTunings.Select(item => item.Actor));
        Assert.False(Blocks.NamesOwn(Project, "PaleWolf"));
        Assert.Null(Blocks.RenameOwn(Project, "PaleWolf", "Other"));
    }

    [Fact]
    public void ARuleThatNamesAnAreaBringsItsScript()
    {
        Blocks.Save(Project, [When("enter", "Gate", Say("x"))]);
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(Project), TriggerAreas.Generated)));
    }

    [Fact]
    public void AnOlderFileReadsAsItWasAndIsWrittenNewWhenSaved()
    {
        string file = Path.Combine(ModOverlay.Path(Project), Blocks.Folder, Blocks.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        const string old = """
            { "format": 7, "rows": [ { "when": { "kind": "map", "arg": "" }, "if": { "op": "any", "value": "0" }, "and": [], "then": [ { "kind": "log", "text": "{map:file}" } ] } ], "written": null, "rules": [], "tunings": [] }
            """;
        File.WriteAllText(file, old);
        var kept = Blocks.Read(Project);
        Assert.Equal("{map:file}", Assert.Single(kept.Rows).Then[0].Text);
        Blocks.Refresh(Project);
        Assert.Equal(old, File.ReadAllText(file));
        Blocks.Save(Project, kept.Rows, kept.AllRules, kept.AllTunings);
        Assert.Equal(12, Blocks.Format);
        Assert.Contains("12", File.ReadAllText(file).Split('\n')[1]);
    }

    [Fact]
    public void TheModsSoundFilesAreOffered()
    {
        foreach (string file in new[] { "sounds/chime.ogg", "hum.wav", "music/song.ogg", "src/a.ogg", ".blocks/b.ogg", "sounds/note.txt", "romfs/c.wav" })
        {
            string path = Path.Combine(Project, "mod", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        Assert.Equal(["hum.wav", "sounds/chime.ogg"], GameBlocks.SoundFiles(Project));
    }

    // ---- flags kept in the save ----

    [Fact]
    public void AKeptFlagHasAScriptThatTheRulesGoThrough()
    {
        string script = Path.Combine(ModScripts.Path(Project), KeptFlags.Generated);
        var rule = When("map", "", new BlockAction("set-flag", Name: "Seen", Number: "1")) with { And = [new("flag", "Seen", "false", "")] };
        ProjectFlags.Put(Project, new ProjectFlag("Seen"));
        Blocks.Save(Project, [rule]);
        Assert.False(File.Exists(script));
        string helpers = Path.Combine(ModScripts.Path(Project), Blocks.GeneratedHelpers);
        Assert.DoesNotContain("kept", File.ReadAllText(helpers));

        ProjectFlags.Put(Project, new ProjectFlag("Seen", Kept: true));
        Assert.True(Assert.Single(ProjectFlags.Read(Project).Flags).Kept);
        Assert.Contains("\"Seen\": flag(false, 0),", File.ReadAllText(script));
        Assert.Contains("if (kept.has(flag)) return kept.get(flag);", File.ReadAllText(helpers));
        Assert.Contains($"import \"./{KeptFlags.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry)));
        Assert.Contains("storage", ModScripts.Permissions(Project));
        Assert.False(KeptFlags.ChangedByHand(Project));

        // No longer kept: the script stays for what imports it, and does nothing.
        ProjectFlags.Put(Project, new ProjectFlag("Seen"));
        Assert.DoesNotContain("storage\"", File.ReadAllText(script));
        Assert.DoesNotContain("kept", File.ReadAllText(helpers));
        // One changed by hand is left as it is.
        File.AppendAllText(script, "// mine\n");
        ProjectFlags.Put(Project, new ProjectFlag("Seen", Kept: true));
        Assert.EndsWith("// mine\n", File.ReadAllText(script));
        Assert.True(KeptFlags.ChangedByHand(Project));
    }

    [LongshotFact]
    public void AKeptFlagLastsWithTheSaveInLongshotsFakeGame()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Seen", Kept: true));
        ProjectFlags.Put(Project, new ProjectFlag("Count", Number: true, Default: 3, Kept: true));
        Blocks.Save(Project,
        [
            When("map", "first-field", new BlockAction("set-flag", Name: "Seen", Number: "1"), new BlockAction("set-flag", Name: "Count", Number: "7")),
            When("map", "ask-field", Say("seen")) with { And = [new("flag", "Seen", "true", "")] },
            When("map", "ask-field", Say("not seen")) with { And = [new("flag", "Seen", "false", "")] },
            When("flag", "Seen", Say("Seen {flag:previous} -> {flag:value}")),
        ]);
        Checked();
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "keeps it in the slot": { fake: true, run: async (game, assert) => {
                await game.start();
                const said = async (map) => {
                  const from = game.logs.length;
                  game.setState({ mode: "loading" });
                  await game.frames(1);
                  game.enterMap(map);
                  await game.frames(6);
                  return game.logs.slice(from).filter((l) => l.text !== "my script started").map((l) => l.text).join("; ");
                };
                const forget = async () => {
                  // (what the game does as it starts: the mod's flags are at their first values)
                  game.toTitle();
                  await game.frames(2);
                  game.setFlag("Seen", 0, { kind: "bool" });
                  game.setFlag("Count", 3, { kind: "int" });
                  await game.frames(2);
                };
                await forget();
                assert.equal(await said("ask-field"), "not seen");
                assert.equal(await said("first-field"), "Seen 0 -> 1");
                assert.equal(game.flag("Seen"), 1);
                assert.equal(game.flag("Count"), 7);
                game.saveGame(2);
                await game.frames(2);
                // Another save was never there: it has the first values.
                await forget();
                game.loadSlot(5);
                assert.equal(await said("ask-field"), "not seen");
                assert.equal(game.flag("Count"), 3);
                await forget();
                game.loadSlot(2);
                assert.equal(await said("ask-field"), "seen", JSON.stringify(game.logs) + JSON.stringify(game.storedData("save", 2)));
                assert.equal(game.flag("Seen"), 1);
                assert.equal(game.flag("Count"), 7);
                // What the game or another script writes is kept too, and what is not saved is gone with a reload.
                game.setFlag("Seen", 0, { kind: "bool" });
                assert.equal(await said("ask-field"), "Seen 1 -> 0; not seen");
                game.reload();
                assert.equal(await said("ask-field"), "seen");
              } },
            };
            """);
    }

    // ---- in Longshot's fake game ----

    void Checked()
    {
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }

    [LongshotFact]
    public void EachNewBlockDoesWhatItSaysInLongshotsFakeGame()
    {
        TriggerAreas.Put(Project, "res://maps/a/Test.tscn", [new("Gate", "test-field", 0, 1, 0, 4, 2, 2), new("Gate", "gate-field", 0, 1, 0, 4, 2, 2)]);
        Blocks.Save(Project, OneOfEach());
        Checked();
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const told = (game, from) => game.logs.slice(from).map((l) => l.text).filter((t) => !t.startsWith("every") && t !== "my script started").join("; ");
            const enter = async (game, map, options, frames = 4) => {
              const from = game.logs.length;
              game.setState({ mode: "loading" });
              await game.frames(1);
              game.enterMap(map, options);
              await game.frames(frames);
              return told(game, from);
            };
            const doing = async (game, what, frames = 4) => {
              const from = game.logs.length;
              what();
              await game.frames(frames);
              return told(game, from);
            };
            export default {
              "areas and messages": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ life: 12, maxLife: 12, rupees: 50, position: { x: 50, y: 0, z: 0 } });
                assert.equal(await enter(game, "test-field"), "");
                assert.equal(await doing(game, () => game.setPlayer({ position: { x: 0, y: 1, z: 0 } })), "in Gate");
                assert.equal(await doing(game, () => game.setPlayer({ position: { x: 50, y: 0, z: 0 } })), "out Gate");
                assert.equal(await enter(game, "gate-field"), "");
                game.setPlayer({ position: { x: 0, y: 1, z: 0 } });
                await enter(game, "test-field");
                assert.ok((await enter(game, "gate-field")).includes("there"));
              } },
              "a journey opens the map of its place": { fake: true, run: async (game, assert) => {
                await game.start();
                const marks = ["KokiriForest", "KakarikoVillage"].map((place) => `IsVisitLocation.${place}`);
                for (const mark of marks) game.setFlag(mark, 0, { kind: "bool" });
                await enter(game, "far-field");
                assert.equal(game.flag(marks[0]), 0, "not before he is there");
                // The rule names the child's map, and the game takes a grown Link to his.
                await enter(game, "KokiriForest_Adult");
                assert.equal(game.flag(marks[0]), 1);
                await enter(game, "KakarikoVillage_Child");
                assert.equal(game.flag(marks[1]), 0, "a place he came to by himself is the game's");
              } },
              "seconds of play": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ position: { x: 50, y: 0, z: 0 } });
                game.enterMap("other-field");
                await game.frames(10, { dt: 0.1 });
                game.setState({ mode: "movie" });
                await game.frames(50, { dt: 0.1 });
                assert.ok(!game.logs.some((l) => l.text === "after 3" || l.text.startsWith("every")), "a cutscene does not count");
                game.setState({ mode: "play" });
                await game.frames(55, { dt: 0.1 });
                assert.equal(game.logs.filter((l) => l.text === "after 3").length, 1);
                assert.deepEqual(game.logs.filter((l) => l.text.startsWith("every")).map((l) => l.text), ["every 1", "every 2", "every 3"]);
              } },
              "a wait": { fake: true, run: async (game, assert) => {
                await game.start();
                const said = () => game.logs.map((l) => l.text).filter((t) => ["one", "two", "three"].includes(t)).join(" ");
                game.setState({ mode: "loading" });
                await game.frames(1);
                game.enterMap("slow-field");
                await game.frames(15, { dt: 0.1 });
                assert.equal(said(), "one");
                await game.frames(8, { dt: 0.1 });
                assert.equal(said(), "one two");
                await game.frames(12, { dt: 0.1 });
                assert.equal(said(), "one two three");
                game.enterMap("other-field");
                await game.frames(2);
                game.setState({ mode: "loading" });
                await game.frames(1);
                game.enterMap("slow-field");
                await game.frames(3, { dt: 0.1 });
                game.toTitle();
                await game.frames(3);
                game.enterMap("other-field");
                await game.frames(40, { dt: 0.1 });
                assert.equal(said(), "one two three one", "the title screen ends a wait");
              } },
              "the time of day": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ position: { x: 50, y: 0, z: 0 } });
                assert.equal(await enter(game, "test-field", { timeOfDay: 5.9 }), "");
                assert.equal(await doing(game, () => game.setState({ timeOfDay: 5.95 })), "");
                assert.equal(await doing(game, () => game.setState({ timeOfDay: 6.01 })), "morning");
                assert.equal(await doing(game, () => game.setState({ timeOfDay: 7 })), "");
                await doing(game, () => game.setState({ timeOfDay: 18 }));
                assert.equal(await doing(game, () => game.setState({ timeOfDay: 6 })), "morning", "a night skipped");
                assert.equal(await enter(game, "night-field", { timeOfDay: 6 }), "");
                assert.equal(await enter(game, "test-field", { timeOfDay: 20 }), "");
                assert.equal(await enter(game, "night-field", { timeOfDay: 20.256 }), "night 20.26");
              } },
              "songs and saves": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ position: { x: 50, y: 0, z: 0 } });
                await enter(game, "test-field");
                assert.equal(await doing(game, () => game.playSong("sariasSong", { source: "microphone" })), "saria microphone; song sariasSong");
                assert.equal(await doing(game, () => game.playSong("sunsSong")), "song sunsSong");
                assert.equal(await doing(game, () => game.saveGame(1)), "saved");
                game.toTitle();
                await game.frames(2);
                game.loadSlot(1);
                assert.equal(await enter(game, "test-field"), "loaded 1 on test-field");
              } },
              "what Link has": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ position: { x: 50, y: 0, z: 0 } });
                game.setFlag("PlayerStatus.MP", 100, { kind: "int" });
                game.setPlayer({ life: 12, maxLife: 12, rupees: 50 });
                assert.equal(await enter(game, "test-field"), "");
                assert.equal(await doing(game, () => game.setPlayer({ life: 9 })), "");
                assert.equal(await doing(game, () => game.setPlayer({ life: 6 })), "hearts 2.25 1.5 down");
                assert.equal(await doing(game, () => game.setPlayer({ life: 8 })), "hearts 1.5 2 up");
                assert.equal(await doing(game, () => game.setPlayer({ life: 12, rupees: 120 })), "rupees up");
                assert.equal(await doing(game, () => game.setFlag("PlayerStatus.MP", 90)), "magic 90");
                game.toTitle();
                await game.frames(2);
                game.setPlayer({ life: 4, maxLife: 12, rupees: 10 });
                assert.equal(await enter(game, "test-field"), "", "what a save loads with is no change");
              } },
              "things lifted": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setActor("pot", { type: "Pot", file: "Obj_Pot_A_01", lift: "free", position: { x: 0, y: 0, z: 0 } });
                await enter(game, "test-field");
                assert.equal(await doing(game, () => game.setActor("pot", { lift: "lifting" })), "lifted Obj_Pot_A_01");
                assert.equal(await doing(game, () => game.setActor("pot", { lift: "thrown" })), "thrown Obj_Pot_A_01");
              } },
              "sounds and Navi": { fake: true, run: async (game, assert) => {
                await game.start();
                game.map.naviLines(["Happy_01"]);
                game.setState({ mode: "loading" });
                await game.frames(1);
                game.enterMap("sound-field");
                await game.frames(5, { dt: 0.1 });
                assert.deepEqual(game.map.naviSaid.map((s) => s.line), ["Happy_01"]);
                assert.deepEqual(game.audio.plays.map((p) => [p.sound, p.volume]), [["sounds/chime.wav", 0.5], ["sounds/hum.wav", 1]]);
                await game.frames(10, { dt: 0.1 });
                assert.ok(!game.logs.some((l) => l.level === "warn" || l.level === "error"), JSON.stringify(game.logs));
              } },
            };
            """, more: mod =>
            {
                Directory.CreateDirectory(Path.Combine(mod, "sounds"));
                foreach (string name in new[] { "chime.wav", "hum.wav" }) File.WriteAllBytes(Path.Combine(mod, "sounds", name), Silence());
            });
    }

    /// <summary>The blocks from before that no test had run in the fake game: they still do what their words say.</summary>
    /// <remarks>The fake game has no world states to turn on: its world.setState writes nothing.</remarks>
    [LongshotFact]
    public void TheOlderBlocksDoWhatTheySayInLongshotsFakeGame()
    {
        static BlockAction Link(string what, string number, string op) => new("link", Name: what, Number: number, Op: op);
        var rows = new List<BlockRow>
        {
            When("map", "test-field", Say("switch")) with { And = [new("flag", "Try_Switch", "true", "")] },
            When("map", "test-field", Say("counter")) with { And = [new("flag", "Try_Counter", "ge", "3")] },
            When("map", "", Say("in shop")) with { And = [new("map:file", "", "eq", "test-shop")] },
            When("map", "test-field", Say("grown")) with { And = [new("link:age", "", "eq", "adult")] },
            When("map", "test-field", Say("rich")) with { And = [new("link:rupees", "", "gt", "10"), new("link:magic", "", "ge", "100"), new("link:maxHearts", "", "eq", "3"), new("link:maxRupees", "", "eq", "99"), new("link:maxMagic", "", "eq", "480")] },
            When("map", "test-field", Say("armed")) with { And = [new("item:count", "Item_Bomb", "ge", "5"), new("item:total", "Item_Bomb", "eq", "30"), new("item:total", "Item_DekuNut", "eq", "0")] },
            When("item", "Item_Bomb", Say("got {item:got} {item:file}")),
            When("map", "test-shop", new BlockAction("set-flag", Name: "Try_Counter", Number: "2"), new BlockAction("take-item", Name: "Item_Bomb", Number: "2"),
                Link("rupees", "20", "add"), Link("hearts", "1", "sub")),
        };
        Assert.All(rows, row => Assert.Empty(Blocks.ProblemsOf(row)));
        Blocks.Save(Project, rows);
        Checked();
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            import items from "longshot/items";
            const enter = async (game, map, options) => {
              const from = game.logs.length;
              game.setState({ mode: "loading" });
              await game.frames(1);
              game.enterMap(map, options);
              await game.frames(5);
              return game.logs.slice(from).map((l) => l.text).filter((t) => t !== "my script started").join("; ");
            };
            export default {
              "conditions and changes": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setFlag("Try_Switch", 0, { kind: "bool" }).setFlag("Try_Counter", 0, { kind: "int" }).setFlag("PlayerStatus.MP", 50, { kind: "int" })
                  .setFlag("PlayerStatus.MPMax", 480, { kind: "int" }).setFlag("PouchContentMaxNum.Bomb", 30, { kind: "int" });
                game.setPlayer({ life: 12, maxLife: 12, rupees: 5, maxRupees: 99 });
                assert.equal(await enter(game, "test-field", { age: "child" }), "");
                game.setFlag("Try_Switch", 1, { kind: "bool" }).setFlag("Try_Counter", 3, { kind: "int" }).setFlag("PlayerStatus.MP", 100, { kind: "int" });
                game.setPlayer({ rupees: 11 });
                game.setHeld("Item_Bomb", 6);
                assert.equal(await enter(game, "test-field", { age: "adult" }), "switch; counter; grown; rich; armed");
                assert.equal(await enter(game, "test-shop"), "in shop");
                assert.equal(game.flag("Try_Counter"), 2);
                assert.equal(items.held("Item_Bomb"), 4);
                assert.equal(game.player()?.rupees, 31);
                assert.equal(game.player()?.life, 8);
              } },
              "an item given": { fake: true, run: async (game, assert) => {
                await game.start();
                await enter(game, "other-field");
                const from = game.logs.length;
                await game.give("Item_Bomb", 2);
                await game.frames(3);
                assert.equal(game.logs.slice(from).map((l) => l.text).join("; "), "got 2 Item_Bomb");
              } },
            };
            """);
    }

    /// <summary>A second of nothing: 16-bit sound of one channel, 8000 samples a second.</summary>
    static byte[] Silence()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        const int bytes = 16000;
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(8000); writer.Write(16000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes); writer.Write(new byte[bytes]);
        return stream.ToArray();
    }

    [LongshotFact]
    public void OwnActorsAreFoundInLongshotsFakeGame()
    {
        OwnActors.Set(Project, "PaleWolf", OwnActors.From, "Enemy_Wolfos");
        var here = new BlockPlace();
        Blocks.Save(Project,
        [
            When("actor", ":PaleWolf", Say("a pale wolf")),
            When("hit", ":PaleWolf", Say("hit {hit:amount}"), new BlockAction("actor", "health", ":PaleWolf", "1", "sub") { Which = "event" }),
            When("map", "wolf-field", new BlockAction("spawn", Name: ":PaleWolf", At: here)),
        ]);
        Checked();
        string name = OwnActors.GameName("local/test", OwnActors.All(Project)[0]);
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            export default {
              "own actors": { fake: true, run: async (game, assert) => {
                await game.start();
                game.setPlayer({ life: 12, maxLife: 12, position: { x: 0, y: 0, z: 0 } });
                game.setActor("one", { type: "{{name}}", file: "{{name}}", life: 9, maxLife: 9, position: { x: 1, y: 0, z: 0 } });
                game.setActor("two", { type: "Wolfos", file: "Enemy_Wolfos", life: 9, maxLife: 9, position: { x: 1, y: 0, z: 0 } });
                game.enterMap("test-field");
                await game.frames(5);
                assert.equal(game.logs.filter((l) => l.text === "a pale wolf").length, 1, JSON.stringify(game.logs));
                game.damage({ target: "one", hit: 2 });
                game.damage({ target: "two", hit: 2 });
                await game.frames(5);
                assert.equal(game.logs.filter((l) => l.text.startsWith("hit ")).length, 1, JSON.stringify(game.logs));
                assert.equal(game.actorWrites.length, 1);
                game.setState({ mode: "loading" });
                await game.frames(1);
                game.enterMap("wolf-field");
                // (the game makes it up to a second after it is asked for)
                await game.frames(75);
                assert.equal(game.spawned.live.length, 1, JSON.stringify(game.logs));
                assert.equal(game.spawned.live[0].type, "{{name}}");
              } },
            };
            """, "import { actor } from \"longshot/content\";\nactor({ id: \"PaleWolf\", from: \"Enemy_Wolfos\" });\n");
    }
}
