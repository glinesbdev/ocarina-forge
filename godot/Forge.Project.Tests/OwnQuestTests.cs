using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A quest of the author's own: its file, what an export makes of it, what moves it on, and the script that keeps it.</summary>
[Trait("Area", "Quests")]
public sealed class OwnQuestTests : IDisposable
{
    readonly TempFolder _root = new("forge-own-quest");
    readonly string _project, _dump;

    public OwnQuestTests()
    {
        _project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticQuests.Add(_dump);
        SyntheticItems.Write(_dump);
    }

    public void Dispose() => _root.Dispose();

    /// <summary>Three steps.</summary>
    static OwnQuest Errand() => new()
    {
        Key = "SubEvent_FTest", Title = "The Errand", End = "It was done.", OpensLog = true,
        Steps =
        [
            new() { Id = "Seek", Text = "Wren lost her hat.", Next = "Look for the hat." }, new() { Id = "Found", Text = "The hat was in the tree.", Next = "Take it to Wren." },
            new() { Id = "Thanks", Text = "Wren has her hat.", Next = "Hear what she says." },
        ],
    };

    static TalkStep Say(int id, string text) => new() { Id = id, Do = TalkDo.Say, Text = text };
    static TalkStep Move(int id, string? step) => new() { Id = id, Do = TalkDo.Quest, Quest = "Errand", Step = step };
    static TalkStep Ask(int id, QuestWhen when, string? step, TalkStep[] then, params TalkStep[] other) =>
        new() { Id = id, Do = TalkDo.If, Quest = "Errand", When = when, Step = step, Then = [.. then], Else = [.. other] };

    /// <summary>One who starts it, moves it and ends it, and says something else each time.</summary>
    static OwnTalk Wren() => new()
    {
        Steps =
        [
            Ask(1, QuestWhen.Done, null, [Say(2, "Thank you again."), new() { Id = 3, Do = TalkDo.End }]),
            Ask(4, QuestWhen.NotStarted, null, [Say(5, "My hat!"), Move(6, "Seek"), new() { Id = 7, Do = TalkDo.End }]),
            Ask(8, QuestWhen.Before, "Found", [Say(9, "No hat yet?"), Move(10, "Found"), new() { Id = 11, Do = TalkDo.End }]),
            Ask(12, QuestWhen.At, "Found", [Say(13, "My hat is back."), Move(14, "Thanks")], Say(15, "It was fun."), new TalkStep { Id = 16, Do = TalkDo.Give, Item = ":Hat" }, Move(17, null)),
        ],
    };

    void Prepare()
    {
        OwnItems.Set(_project, "Hat", OwnItems.From, SyntheticItems.Stone);
        OwnQuests.Save(_project, "Errand", Errand());
        OwnTalks.Save(_project, "Wren", Wren());
    }

    ModBuild Export(ModManifest? manifest = null)
    {
        var mod = new ModBuild(DumpFolder.Open(_dump), _project, "local/test", current: true, [], []) { Manifest = manifest ?? new() };
        new OwnQuestExport().Add(mod);
        new OwnTalkExport().Add(mod);
        return mod;
    }

    static JsonElement Json(ModBuild mod, string name) => JsonDocument.Parse(mod.Files.Single(file => file.Path == $"{OwnQuestExport.PatchFolder}/{name}").Data).RootElement;

    TalkWorld World => TalkWorld.Of(_project, DumpFolder.Open(_dump));

    [Fact]
    public void TheFileReadsBackAndAStepIsNamedByItsFirstText()
    {
        string text = Errand().Write();
        Assert.Equal(text, OwnQuest.Read(text, "x").Write());
        Assert.Contains("\"kind\": \"side\"", text);
        Assert.DoesNotContain("fromStart", text);
        foreach (var (wrong, why) in new[] { ("{ \"kind\": \"odd\" }", "could not be read"), ("{ \"format\": 9.0 }", "newer Forge"), ("[", "could not be read"), ("{ \"steps\": [ null ] }", "empty step") })
            Assert.Contains(why, Assert.Throws<InvalidOperationException>(() => OwnQuest.Read(wrong, "mod/quests/A.json")).Message);

        var quest = Errand();
        quest.Add(0);
        Assert.Equal("", quest.Steps[1].Id);
        quest.SetText(1, "Look under the old bridge, by the river.");
        Assert.Equal("LookUnderTheOldBridge", quest.Steps[1].Id);
        // Then it stays, and another step gets one of its own.
        quest.SetText(1, "Something else.");
        Assert.Equal("LookUnderTheOldBridge", quest.Steps[1].Id);
        quest.Add(1);
        quest.SetText(2, "Ready");
        quest.Add(2);
        quest.SetText(3, "seek");
        Assert.Equal(["Seek", "LookUnderTheOldBridge", "Ready2", "Seek2", "Found", "Thanks"], quest.StepIds);
        Assert.False(quest.Move(0, -1));
        Assert.True(quest.Move(0, 1));
        Assert.Equal("Seek", quest.Steps[1].Id);
    }

    [Fact]
    public void WhatIsWrongIsSaidInWordsAtItsStep()
    {
        Assert.Empty(OwnQuestCheck.Problems(Errand()));
        Assert.Empty(OwnQuestCheck.Problems(OwnQuest.New("The hat")));
        void Wrong(string why, Action<OwnQuest> change, int step, bool stops = true)
        {
            var quest = Errand();
            change(quest);
            Assert.Contains(OwnQuestCheck.Problems(quest), problem => problem.Text.Contains(why) && problem.Step == step && problem.Stops == stops);
        }
        Wrong("Give it a title", quest => quest.Title = " ", -1);
        Wrong("It has no step", quest => quest.Steps.Clear(), -1);
        Wrong("what the log says at this step", quest => quest.Steps[1].Text = "", 1);
        Wrong("what Link is to do next", quest => quest.Steps[2].Next = "", 2);
        Wrong("once it is done", quest => quest.End = "", -1);
        Wrong("because of a {", quest => quest.Steps[0].Text = "a { b", 0);
        Wrong("has 200 characters", quest => quest.Steps[0].Text = new string('a', 200), 0, stops: false);
        Wrong("Another step has the id Seek", quest => quest.Steps[1].Id = "Seek", 1);
        Wrong("a use of its own for a step called Complete", quest => quest.Steps[1].Id = "Complete", 1);
        Wrong("cannot be a step's id", quest => quest.Steps[1].Id = "a b", 1);
        Wrong("Its \"key\" is letters", quest => quest.Key = "1 2", -1);
        Wrong("The title is one line", quest => quest.Title = "a\nb", -1);
    }

    [Fact]
    public void AQuestKeepsItsNameInTheGameAndACopyGetsAnother()
    {
        string id = OwnQuests.Create(_project, "The lost hat"), key = OwnQuests.Read(_project, id).Key!;
        Assert.Equal("TheLostHat", id);
        Assert.Matches("^SubEvent_F[0-9a-f]{8}$", key);
        File.Copy(OwnQuests.File(_project, id), OwnQuests.File(_project, "Copy"));
        Assert.Empty(OwnQuests.Finished(_project));
        Assert.Contains(Export().Warnings, text => text.Contains("mod/quests/Copy.json is not exported: It has the same name in the game as mod/quests/TheLostHat.json"));
        OwnQuests.Part(_project, "Copy");
        Assert.Equal(["Copy", id], OwnQuests.Finished(_project).Select(item => item.Id));
        Assert.Equal(key, OwnQuests.Read(_project, id).Key);
        // A new quest under a renamed one's old name is not the same to a save.
        File.Move(OwnQuests.File(_project, id), OwnQuests.File(_project, "Hat"));
        Assert.Equal(id, OwnQuests.Create(_project, "The lost hat"));
        Assert.NotEqual(key, OwnQuests.Read(_project, id).Key);
    }

    [Fact]
    public void AnExportHoldsTheQuestAsTheGameKeepsItsOwn()
    {
        Prepare();
        var main = Errand();
        (main.Key, main.Kind, main.Title) = ("SubEvent_FMain", QuestKind.Main, "The Tale");
        OwnQuests.Save(_project, "Tale", main);
        var dump = DumpFolder.Open(_dump);
        var mod = Export();
        foreach (var (path, data) in mod.Files.Where(file => file.Path.StartsWith(OwnQuestExport.PatchFolder)))
        {
            var found = PatchCheck.Check(dump, data);
            if (path.EndsWith("/menu.json")) found.Warnings.RemoveAll(text => text.Contains("inside the game's packs"));
            Assert.True(found.Refused.Count + found.Warnings.Count == 0, $"{path}: {string.Join(" ", found.Refused.Concat(found.Warnings))}");
        }

        var patch = Json(mod, "quests.json");
        Assert.Equal(SyntheticQuests.Table, patch.GetProperty("target").GetString());
        var rows = patch.GetProperty("rows").EnumerateArray().ToList();
        string row = "Work/Challenge/SubEvent_FTest.game__challenge__Challenge.gyml";
        Assert.Equal((row, SyntheticQuests.Small), (rows[0].GetProperty("key").GetString(), rows[0].GetProperty("from").GetString()));
        Assert.Equal("""{"Steps/0/ForceProgressGameData":"SubEvent_FTest_Leave_Ready","Steps/1/Name":"Seek","Steps/1/ForceProgressGameData":"SubEvent_FTest_Leave_Seek"}""",
            JsonSerializer.Serialize(rows[0].GetProperty("set")));
        Assert.Equal([("Found", "SubEvent_FTest_Leave_Found"), ("Thanks", "SubEvent_FTest_Leave_Thanks")], rows.Skip(1).Take(2).Select(item => item.GetProperty("value"))
            .Select(step => (step.GetProperty("Name").GetString()!, step.GetProperty("ForceProgressGameData").GetString()!)));
        Assert.Equal(460120899u, rows[3].GetProperty("set").GetProperty("Category").GetUInt32());

        var entries = Json(mod, "menu.json").GetProperty("ops").EnumerateArray().ToList();
        Assert.Equal(["ChallengeMenuParamArray/2", "ChallengeMenuParamArray/0"], entries.Select(entry => entry.GetProperty("from").GetString()));
        Assert.Equal("""{"ChallengeShort":"SubEvent_FTest"}""", JsonSerializer.Serialize(entries[0].GetProperty("set")));
        Assert.True(entries[1].GetProperty("set").TryGetProperty("ActorPos/X", out _));

        var flags = Json(mod, "flags.json").GetProperty("flags").EnumerateArray().ToList();
        Assert.Equal(["NotReady", "Ready", "Seek", "Found", "Thanks", "Complete"], flags[0].GetProperty("values").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(("Step_SubEvent_FTest", "enum", "NotReady"), (flags[0].GetProperty("name").GetString(), flags[0].GetProperty("kind").GetString(), flags[0].GetProperty("default").GetString()));
        Assert.Equal(["Leave_Ready", "Leave_Seek", "Leave_Found", "Leave_Thanks", "At_Seek", "At_Found", "At_Thanks", "From_Seek", "From_Found", "From_Thanks", "Done"],
            flags.Skip(1).Take(11).Select(flag => flag.GetProperty("name").GetString()!["SubEvent_FTest_".Length..]));

        var texts = Json(mod, "texts/USen/Errand.json");
        Assert.Equal(("ChallengeMsg/Info_SubEvent_FTest.msbt", true), (texts.GetProperty("file").GetString(), texts.GetProperty("create").GetBoolean()));
        Assert.Equal(["Name", "Seek", "Seek_NextAction", "Found", "Found_NextAction", "Thanks", "Thanks_NextAction", "Complete"],
            texts.GetProperty("texts").EnumerateArray().Select(op => op.GetProperty("label").GetString()));
    }

    /// <summary>The lines said and the steps gone to, with the quest at a step of the game's.</summary>
    static List<string> Talk(Flowchart chart, string held)
    {
        var done = new List<string>();
        for (int next = chart.EntryPoints.Single().Event, steps = 0; next >= 0; steps++)
        {
            Assert.True(steps < 100, "It does not end.");
            object? Value(IReadOnlyList<FlowParameter> parameters, string name) => parameters.FirstOrDefault(item => item.Name == name)?.Value;
            switch (chart.Events[next])
            {
                case ActionEvent { Action: OwnTalkFlow.MoveQuest } move:
                    Assert.Equal("SubEvent_FTest", Value(move.Parameters, "ChallengeName"));
                    done.Add("to " + (held = (string)Value(move.Parameters, "StepName")!));
                    next = move.Next;
                    break;
                case ActionEvent step:
                    if (Value(step.Parameters, "MessageId") is string said) done.Add(said.Split(':')[1]);
                    next = step.Next;
                    break;
                case SubFlowEvent call:
                    if (Value(call.Parameters, "ActorName") is string item) done.Add(item);
                    next = call.Next;
                    break;
                case SwitchEvent { Query: OwnTalkFlow.StepQuery } ask:
                    Assert.Equal("Step_SubEvent_FTest", Value(ask.Parameters, "GameDataName"));
                    next = ask.Cases.Single(item => item.Value == (Equals(Value(ask.Parameters, "Value"), held) ? 0u : 1u)).Next;
                    break;
                case var other: throw new InvalidOperationException(other.ToString());
            }
        }
        return done;
    }

    [Fact]
    public void AConversationAsksForTheStepMovesItOnAndGivesAnOwnItem()
    {
        Prepare();
        Assert.DoesNotContain(OwnTalkCheck.Problems(Wren(), World), problem => problem.Stops);
        var mod = Export();
        string key = OwnTalks.Key(_project, "Wren"), hat = OwnItems.GameName("local/test", OwnItems.Read(_project, "Hat"));
        var chart = Assert.Single(EventFlowReader.Read(mod.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        foreach (string held in new[] { "NotReady", "Ready" }) Assert.Equal(["Talk_005", "to Seek"], Talk(chart, held));
        Assert.Equal(["Talk_009", "to Found"], Talk(chart, "Seek"));
        Assert.Equal(["Talk_013", "to Thanks"], Talk(chart, "Found"));
        Assert.Equal(["Talk_015", hat, "to Complete"], Talk(chart, "Thanks"));
        Assert.Equal(["Talk_002"], Talk(chart, "Complete"));

        // The game's name for the item is by the id of the project's own mod.toml, when it has one: the export keeps that id.
        byte[] own = "id = \"local/mine\"\nname = \"Mine\"\n"u8.ToArray();
        chart = Assert.Single(EventFlowReader.Read(Export(new(Own: own, OwnRead: new OwnManifest(own))).Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        Assert.Equal(["Talk_015", OwnItems.GameName("local/mine", OwnItems.Read(_project, "Hat")), "to Complete"], Talk(chart, "Thanks"));

        // A quest is never moved back, and "after" is every step behind one.
        OwnTalks.Save(_project, "Wren", new OwnTalk { Steps = [Move(1, "Found"), Ask(2, QuestWhen.After, "Seek", [Say(3, "yes")], Say(4, "no"))] });
        chart = Assert.Single(EventFlowReader.Read(Export().Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        Assert.Equal(["to Found", "Talk_003"], Talk(chart, "Ready"));
        foreach (string held in new[] { "Found", "Thanks", "Complete" }) Assert.Equal(["Talk_003"], Talk(chart, held));
    }

    [Fact]
    public void ATextWithATabOrAnOldLineBreakIsWrittenWithoutAndABraceHasToBeOneOfTwo()
    {
        var quest = Errand();
        (quest.Title, quest.Steps[0].Text, quest.Steps[0].Next, quest.End) = ("The\tErrand", "One\r\ntwo\rthree", "A {{hat}}\u0007", "\tIt was done.\r\n");
        OwnQuests.Save(_project, "Errand", quest);
        string file = System.Text.Encoding.UTF8.GetString(Export().Files.Single(file => file.Path == $"{OwnQuestExport.PatchFolder}/texts/USen/Errand.json").Data);
        foreach (string text in new[] { "\"The Errand\"", "\"One\\ntwo\\nthree\"", "\"A {{hat}}\"", "\"It was done.\"" }) Assert.Contains(text, file);
        quest.Steps[0].Next = "A {hat";
        Assert.Contains("write {{ for a brace", Assert.Single(OwnQuestCheck.Problems(quest)).Text);
    }

    [Fact]
    public void WhatAConversationNamesThatIsGoneIsSaid()
    {
        Prepare();
        void Wrong(string why, Action<OwnTalk> change, int step)
        {
            var talk = Wren();
            change(talk);
            Assert.Contains(OwnTalkCheck.Problems(talk, World), problem => problem is { Stops: true } && problem.Text.Contains(why) && problem.Step == step);
        }
        Wrong("Choose which of the mod's quests it moves on", talk => talk.Find(6)!.Quest = "", 6);
        Wrong("Choose the quest to look at", talk => talk.Find(1)!.Quest = "", 1);
        Wrong("no quest called Other", talk => talk.Find(1)!.Quest = "Other", 1);
        Wrong("has no step Lost any more", talk => talk.Find(8)!.Step = "Lost", 8);
        Wrong("Choose a step of the quest", talk => talk.Find(8)!.Step = null, 8);
        Wrong("your project has no item Cap", talk => talk.Find(16)!.Item = ":Cap", 16);
        // A quest's flags are to look at only: the script writes them.
        string flag = OwnQuests.DoneFlag("SubEvent_FTest");
        Wrong("Move the quest on in place of it", talk => talk.Steps.Insert(0, new() { Id = 30, Do = TalkDo.Set, Flag = flag }), 30);
        var looks = Wren();
        looks.Steps.Insert(0, new() { Id = 30, Do = TalkDo.If, Flag = flag, Then = [], Else = [] });
        Assert.DoesNotContain(OwnTalkCheck.Problems(looks, World), problem => problem.Stops);
        Assert.Contains(Murmur3.Hash32(flag), ConversationExport.ModFlags(DumpFolder.Open(_dump), _project).Keys);

        OwnItems.Set(_project, "Hat", OwnItems.From, SyntheticItems.Bottle);
        Wrong("bottle", _ => { }, 16);
        var quest = Errand();
        quest.Title = "";
        OwnQuests.Save(_project, "Errand", quest);
        Wrong("Errand is not finished", _ => { }, 6);
        var mod = Export();
        Assert.Contains("mod/quests/Errand.json is not exported: Give it a title.", mod.Warnings);
        Assert.DoesNotContain(mod.Files, file => file.Path.StartsWith(OwnQuestExport.PatchFolder));
    }

    [Fact]
    public void ARenamedQuestIsFollowedAndADeletedOneIsSaid()
    {
        Prepare();
        var quest = Errand();
        quest.Key = null; // (a file made by hand)
        OwnQuests.Save(_project, "Errand", quest);
        string key = OwnQuests.Key(_project, "Errand", quest);
        ModScripts.Create(_project, ModScripts.Templates[0], "mine.ts");
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), $"import {{ quests }} from \"./{OwnQuests.Generated}\";\nquests.advance(\"Errand\", \"Seek\");\n");
        File.WriteAllText(Path.Combine(_project, "Map.tscn"), $"metadata/condition = {{\"Flag\": \"{key}_At_Seek\"}}");
        Assert.Equal(["mod/talks/Wren.json", "mod/src/mine.ts"], OwnQuestUsers.Of(_project, "Errand"));
        Assert.Equal(["mod/talks/Wren.json", "mod/src/mine.ts", "Map.tscn"], OwnQuestUsers.Of(_project, "Errand", maps: true));
        Assert.Contains(ModFileSummary.Of(_project, ModFiles.Of("mod/quests/Errand.json")!, null).Lines, line => line.Contains("3 steps"));

        File.Move(OwnQuests.File(_project, "Errand"), OwnQuests.File(_project, "Hat"));
        var outcome = ModFileChanges.Moved(_project, [("mod/quests/Errand.json", "mod/quests/Hat.json")], null);
        Assert.Contains(outcome.Done, text => text.Contains("mod/talks/Wren.json follows the new name"));
        Assert.Contains(outcome.Problems, problem => problem.Why.Contains("still asked for as Errand by mod/src/mine.ts"));
        Assert.All(OwnTalks.Read(_project, "Wren").All().Where(step => step.Quest is not null), step => Assert.Equal("Hat", step.Quest));
        Assert.Equal(key, OwnQuests.Read(_project, "Hat").Key);
        Assert.Contains($"\"Hat\": quest(\"{key}\"", File.ReadAllText(OwnQuestScript.Path(_project)));

        Assert.Empty(ModFileChanges.PutBack(_project, outcome.Back).Problems);
        Assert.Contains(OwnTalks.Read(_project, "Wren").All(), step => step.Quest == "Errand");
        File.Delete(OwnQuests.File(_project, "Errand"));
        outcome = ModFileChanges.Deleted(_project, ["mod/quests/Errand.json"]);
        Assert.Contains(outcome.Problems, problem => problem.Why.Contains("mod/talks/Wren.json, mod/src/mine.ts, Map.tscn still ask for it") && problem.Files.Contains("mod/quests/Errand.json"));
    }

    [Fact]
    public void TheScriptIsWrittenImportedAndPutBackWhereItIsNeeded()
    {
        Assert.False(OwnQuestScript.Refresh(_project));
        OwnQuests.Save(_project, "Errand", Errand());
        string script = OwnQuestScript.Path(_project), text = File.ReadAllText(script);
        Assert.Contains("\"Errand\": quest(\"SubEvent_FTest\", [\"NotReady\", \"Ready\", \"Seek\", \"Found\", \"Thanks\", \"Complete\"],\n    [1471695344, 398436934, 4057176259,", text);
        Assert.Contains($"import \"./{OwnQuests.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(_project), ModScripts.Entry)));
        Assert.Empty(new[] { "state.read", "state.write", "storage" }.Except(ModScripts.Permissions(_project)));
        File.Delete(script);
        Assert.Contains(ModFileChanges.Deleted(_project, [$"mod/src/{OwnQuests.Generated}"]).Done, line => line.Contains("from the mod's quests"));
        Assert.Equal(text, File.ReadAllText(script));
        File.AppendAllText(script, "// mine\n");
        Assert.True(OwnQuestScript.ChangedByHand(_project));
        Assert.Contains(Export().Warnings, warning => warning.Contains($"{OwnQuests.Generated} was changed by hand"));
        Assert.False(OwnQuestScript.Refresh(_project));
    }

    /// <summary>
    /// What stands for the game in the fake one, which has no quests: it holds a step by its value, forgets it at a load, and
    /// leaves a step for the next one while its flag is on, passing those behind it whose flags are on too.
    /// </summary>
    const string Engine = """
        import type { FakeGame, Tests } from "longshot/testing";
        const KEY = "SubEvent_FTest", STEP = `Step_${KEY}`;
        const NAMES = ["NotReady", "Ready", "Seek", "Found", "Thanks", "Complete"];
        const VALUES = [1471695344, 398436934, 4057176259, VALUES_HERE, 1275749364];
        const on = (game: FakeGame, name: string) => game.flag(`${KEY}_${name}`) === 1;
        const held = (game: FakeGame) => NAMES[VALUES.indexOf(Number(game.flag(STEP)) >>> 0)];
        const hold = (game: FakeGame, step: string) => game.setFlag(STEP, VALUES[NAMES.indexOf(step)]!, { kind: "enum" });
        let stuck = false;
        async function run(game: FakeGame, frames: number) {
          for (let i = 0; i < frames; i++) {
            let at = NAMES.indexOf(held(game)!);
            if (at === 0) hold(game, "Ready");
            else if (!stuck && at < 5 && on(game, `Leave_${NAMES[at]}`)) {
              do at++; while (at < 5 && on(game, `Leave_${NAMES[at]}`));
              hold(game, NAMES[at]!);
            }
            await game.frames(1);
          }
        }
        // (a load has the game's flags at what they are declared with)
        function forest(game: FakeGame) {
          stuck = false;
          hold(game, "NotReady");
          for (const step of NAMES.slice(1, 5)) game.setFlag(`${KEY}_Leave_${step}`, 0, { kind: "bool" });
          for (const step of NAMES.slice(2, 5)) for (const what of ["At", "From"]) game.setFlag(`${KEY}_${what}_${step}`, 0, { kind: "bool" });
          game.setFlag(`${KEY}_Done`, 0, { kind: "bool" });
          for (const flag of ["UI_IsFinishChallengeMenuOpenEvent", "UI_IsOpenChallengeMenuOnce", "Go", "End"]) game.setFlag(flag, 0, { kind: "bool" });
          game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: -20, y: 111, z: 9 }, life: 12 });
        }
        async function again(game: FakeGame, save = true) {
          if (save) game.saveGame(0);
          await game.frames(5);
          game.fresh();
          await game.frames(5);
          game.loadSlot(0);
          forest(game);
          await run(game, 200);
        }
        // (of this session: a game that is started anew has a log of its own)
        const said = (game: FakeGame) => game.logs.map((line) => line.text).filter((text) => text.startsWith("told") || text.startsWith("answer"));
        const conditions = (game: FakeGame) => ["At_Seek", "At_Found", "At_Thanks", "From_Seek", "From_Found", "From_Thanks", "Done"].filter((name) => on(game, name)).join(" ");
        const leaves = (game: FakeGame) => NAMES.slice(1, 5).filter((step) => on(game, `Leave_${step}`)).join(" ");

        """;

    const string Mine = """
        import { flags, update } from "longshot/game";
        import log from "longshot/log";
        import { quests } from "./quests.generated.ts";
        quests.onStep("Errand", "", (e) => log.info(`told ${e.previous || "nothing"} to ${e.step}, now ${quests.step("Errand")}`));
        const was: Record<string, boolean> = {};
        const turned = (flag: string) => { const on = flags.has(flag) && flags.get(flag) !== 0, now = on && !was[flag]; was[flag] = on; return now; };
        update.on(() => {
          if (turned("Go")) void quests.advance("Errand", "Found").then((how) => log.info(`answer ${how}`));
          if (turned("End")) void quests.complete("Errand").then((how) => log.info(`answer ${how}`));
        });

        """;

    void Fake(string tests, Action<OwnQuest>? change = null)
    {
        string program = LongshotFactAttribute.Program();
        ProjectFlags.Put(_project, new ProjectFlag("Go"));
        ProjectFlags.Put(_project, new ProjectFlag("End"));
        var quest = Errand();
        change?.Invoke(quest);
        OwnQuests.Save(_project, "Errand", quest);
        ModScripts.Create(_project, ModScripts.Templates[0], "mine.ts");
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), Mine);
        string values = string.Join(", ", new[] { "Found", "Thanks" }.Select(Murmur3.Hash32));
        FakeGame.Run(program, _project, Engine.Replace("VALUES_HERE", values) + tests);
    }

    [LongshotFact]
    public void InTheFakeGameAQuestIsMovedKeptAndWalkedBackAtEveryStep() => Fake("""
        export default {
          "a conversation moves it, and each step comes back after a load": { fake: true, run: async (game, assert) => {
            await game.start();
            forest(game);
            await run(game, 200);
            assert.equal(held(game), "Ready");
            assert.equal(game.flag("UI_IsOpenChallengeMenuOnce"), 0);
            const steps = ["Seek", "Found", "Thanks", "Complete"], shown = ["At_Seek From_Seek", "At_Found From_Seek From_Found", "At_Thanks From_Seek From_Found From_Thanks", "From_Seek From_Found From_Thanks Done"];
            for (const [i, step] of steps.entries()) {
              hold(game, step);
              await run(game, 60);
              assert.deepEqual(said(game), [`told ${steps[i - 1] ?? "nothing"} to ${i === 3 ? "done" : step}, now ${i === 3 ? "done" : step}`]);
              assert.equal(conditions(game), shown[i]);
              assert.equal(game.flag("UI_IsOpenChallengeMenuOnce"), 1);
              await again(game);
              assert.equal(held(game), step);
              assert.equal(conditions(game), shown[i]);
              assert.equal(leaves(game), "");
              assert.deepEqual(said(game), []);
            }
          } },
          "an older save takes it back": { fake: true, run: async (game, assert) => {
            await game.start();
            forest(game);
            await run(game, 200);
            hold(game, "Seek");
            await run(game, 60);
            game.saveGame(0);
            hold(game, "Thanks");
            await run(game, 60);
            await again(game, false);
            assert.equal(held(game), "Seek");
            assert.equal(conditions(game), "At_Seek From_Seek");
          } },
          "a script moves it over a step, once, and ends it": { fake: true, run: async (game, assert) => {
            await game.start();
            forest(game);
            await run(game, 200);
            game.setFlag("Go", 1, { kind: "bool" });
            await run(game, 60);
            assert.equal(held(game), "Found");
            assert.deepEqual(said(game), ["told nothing to Found, now Found", "answer moved"]);
            game.setFlag("Go", 0, { kind: "bool" });
            await run(game, 10);
            game.setFlag("Go", 1, { kind: "bool" });
            await run(game, 10);
            assert.equal(said(game).at(-1), "answer already");
            game.setFlag("End", 1, { kind: "bool" });
            await run(game, 60);
            assert.equal(held(game), "Complete");
            assert.equal(leaves(game), "");
            assert.deepEqual(said(game).slice(-2), ["told Found to done, now done", "answer moved"]);
          } },
          "a game that does not move it is said, and it stays where it is": { fake: true, run: async (game, assert) => {
            await game.start();
            forest(game);
            await run(game, 200);
            stuck = true;
            game.setFlag("Go", 1, { kind: "bool" });
            await run(game, 60 * 25);
            assert.deepEqual(said(game), ["answer refused"]);
            assert.equal(leaves(game), "");
            assert.ok(game.logs.some((line) => line.text.includes("does not go to Found")));
          } },
        } satisfies Tests;

        """);

    [LongshotFact]
    public void InTheFakeGameOneThatIsInTheLogFromTheStartBeginsOnce() => Fake("""
        export default {
          "it begins as play does, and not again": { fake: true, run: async (game, assert) => {
            await game.start();
            forest(game);
            await run(game, 200);
            assert.equal(held(game), "Seek");
            assert.deepEqual(said(game), ["told nothing to Seek, now Seek"]);
            hold(game, "Found");
            await run(game, 60);
            await again(game);
            assert.equal(held(game), "Found");
            assert.deepEqual(said(game), []);
          } },
        } satisfies Tests;

        """, quest => quest.FromStart = true);
}
