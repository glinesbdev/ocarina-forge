using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A conversation of the author's own: its file, what is said to be wrong with it, and what an export makes of it.</summary>
[Trait("Area", "Dialogue")]
public sealed class OwnTalkTests : IDisposable
{
    const string Map = SyntheticTalks.Map, Row = OwnTalkExport.Copied, Who = SyntheticTalks.Who;

    readonly TempFolder _root = new("forge-own-talk");
    readonly string _project, _dump;

    public OwnTalkTests()
    {
        _project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(_dump);
    }

    public void Dispose() => _root.Dispose();

    static TalkStep Say(int id, string text, string? speaker = null) => new() { Id = id, Do = TalkDo.Say, Text = text, Speaker = speaker };

    /// <summary>A question with two ways, a flag, a gift and a cutscene, and something else said after the first time.</summary>
    static OwnTalk Lost() => new()
    {
        Speaker = "Somebody", Maps = ["Field_Child"], Characters = [Who],
        Steps =
        [
            new TalkStep
            {
                Id = 1, Do = TalkDo.Once,
                Then =
                [
                    Say(2, "I lost it."),
                    new TalkStep
                    {
                        Id = 3, Do = TalkDo.Ask, Text = "Will you look?",
                        Answers =
                        [
                            new TalkAnswer { Text = "Yes", Steps = [new() { Id = 4, Do = TalkDo.Set, Flag = "Helped" }, new() { Id = 5, Do = TalkDo.Give, Item = "Obj_Rupee" }, new() { Id = 6, Do = TalkDo.Cutscene, Cutscene = "View" }] },
                            new TalkAnswer { Text = "No", Steps = [Say(7, "Oh.", "A voice")] },
                        ],
                    },
                ],
                Else = [new TalkStep { Id = 8, Do = TalkDo.If, Flag = "Helped", Off = true, Then = [new() { Id = 9, Do = TalkDo.Goto, To = 3 }], Else = [] }, Say(10, "Thank you.")],
            },
        ],
    };

    void Prepare()
    {
        ProjectFlags.Put(_project, new ProjectFlag("Helped"));
        Cutscenes.Save(_project, [new Cutscene("View", "", false, true, [new CutShot(1, new CutView(new CutPoint(0, 1, 2), new CutPoint(0, 1, 0)))])]);
        OwnTalks.Save(_project, "Lost", Lost());
    }

    ModBuild Export()
    {
        var mod = new ModBuild(DumpFolder.Open(_dump), _project, "local/test", current: true, [], []);
        new OwnTalkExport().Add(mod);
        return mod;
    }

    static JsonElement Json(ModBuild mod, string name) => JsonDocument.Parse(mod.Files.Single(file => file.Path == $"{OwnTalkExport.PatchFolder}/{name}").Data).RootElement;

    TalkWorld World => TalkWorld.Of(_project, DumpFolder.Open(_dump));

    [Fact]
    public void TheFileReadsBackAndNumbersItsStepsWhereAHandLeftThemOut()
    {
        string text = Lost().Write();
        Assert.Equal(text, OwnTalk.Read(text, "x").Write());
        Assert.DoesNotContain("null", text);
        Assert.Contains("\"do\": \"say\"", text);
        var made = OwnTalk.Read("""{ "steps": [ { "do": "say", "text": "a" }, { "id": 4, "do": "say", "text": "b" }, { "id": 4, "do": "end" } ] }""", "x");
        Assert.Equal([5, 4, 6], made.All().Select(step => step.Id));
        foreach (var (wrong, why) in new[] { ("{ \"steps\": [ { \"do\": \"sing\" } ] }", "could not be read"), ("{ \"format\": 9 }", "newer Forge"), ("[", "could not be read"), ("{ \"steps\": [ null ] }", "empty step") })
            Assert.Contains(why, Assert.Throws<InvalidOperationException>(() => OwnTalk.Read(wrong, "mod/talks/A.json")).Message);
    }

    [Fact]
    public void StepsGoInMoveAndComeOut()
    {
        var talk = OwnTalk.New();
        var ask = talk.Make(TalkDo.Ask);
        talk.Insert(ask, after: 1);
        Assert.Equal([1, 2, 3, 4], talk.All().Select(step => step.Id));
        var inner = talk.Make(TalkDo.Set);
        talk.Insert(inner, ask.Id, lane: 1);
        Assert.Same(inner, ask.Answers![1].Steps[0]);
        Assert.False(talk.MoveTo(ask.Id, inner.Id)); // (not into itself)
        Assert.True(talk.MoveTo(inner.Id, 0));
        Assert.Equal([inner.Id, 1, 2, 3, 4], talk.All().Select(step => step.Id));
        Assert.True(talk.Move(inner.Id, 1));
        Assert.False(talk.Move(ask.Id, 1));
        // A copy has numbers of its own, and what goes on inside it goes on in the copy.
        ask.Answers[0].Steps.Add(new TalkStep { Id = 20, Do = TalkDo.Goto, To = ask.Id });
        var copy = OwnTalk.StepOf(OwnTalk.Write(ask))!;
        talk.Insert(copy, ask.Id);
        Assert.Equal(talk.All().Count(), talk.All().Select(step => step.Id).Distinct().Count());
        Assert.Equal(copy.Id, copy.Answers![0].Steps[1].To);
        Assert.Null(OwnTalk.StepOf("hello"));
        // Nothing comes behind an end, so what is put there goes in front of it.
        talk.Insert(new TalkStep { Id = 90, Do = TalkDo.End }, copy.Id);
        talk.Insert(Say(91, "Bye"), 90);
        Assert.Equal([91, 90], talk.Steps.TakeLast(2).Select(step => step.Id));
        talk.Remove(ask.Id);
        Assert.Null(talk.Find(3));
    }

    [Fact]
    public void WhatIsWrongIsSaidInWordsAtItsStep()
    {
        Prepare();
        Assert.DoesNotContain(OwnTalkCheck.Problems(Lost(), World), problem => problem.Stops);
        void Wrong(string why, Action<OwnTalk> change, int step, bool stops = true)
        {
            var talk = Lost();
            change(talk);
            Assert.Contains(OwnTalkCheck.Problems(talk, World), problem => problem.Text.Contains(why) && problem.Step == step && problem.Stops == stops);
        }
        Wrong("Write what is said", talk => talk.Find(2)!.Text = " ", 2);
        Wrong("2 to 4 answers", talk => talk.Find(3)!.Answers!.RemoveAt(0), 3);
        Wrong("Answer 1: 40 characters", talk => talk.Find(3)!.Answers![0].Text = new string('a', 40), 3);
        Wrong("Answer 2 has 30 characters", talk => talk.Find(3)!.Answers![1].Text = new string('a', 30), 3, stops: false);
        Wrong("Choose which of the mod's flags", talk => talk.Find(4)!.Flag = "", 4);
        Wrong("one of the game's own flags", talk => talk.Find(4)!.Flag = "Story", 4);
        Wrong("Neither the game nor this mod", talk => talk.Find(8)!.Flag = "Nothing", 8);
        Wrong("no item Obj_None", talk => talk.Find(5)!.Item = "Obj_None", 5);
        Wrong("in a bottle", talk => talk.Find(5)!.Item = "Item_Soup", 5);
        Wrong("no cutscene called Other", talk => talk.Find(6)!.Cutscene = "Other", 6);
        Wrong("is gone", talk => talk.Find(9)!.To = 77, 9);
        Wrong("never comes here", talk => talk.Steps.InsertRange(0, [new() { Id = 30, Do = TalkDo.End }]), 1, stops: false);
        Wrong("the game would hang", talk => talk.Find(9)!.To = 8, 8);
        Wrong("Nothing is said yet", talk => talk.Steps.Clear(), 0);
        var game = Lost();
        game.Find(8)!.Flag = "Story"; // (to look at one of the game's is fine)
        Assert.DoesNotContain(OwnTalkCheck.Problems(game, World), problem => problem.Stops);
    }

    /// <summary>As the game's own characters ask for the hour: whole hours, and an end that can be the next morning.</summary>
    [Fact]
    public void AConversationCanGoByTheHour()
    {
        Prepare();
        TalkStep hours = new() { Id = 1, Do = TalkDo.If, From = 20, Until = 0, Then = [Say(2, "Good night.")], Else = [Say(3, "Good day.")] };
        var talk = new OwnTalk { Steps = [hours] };
        Assert.Empty(OwnTalkCheck.Problems(talk, World));
        Assert.Contains("\"until\": 0", talk.Write());
        Assert.Equal("1: is it between 20:00 and 0:00?", OwnTalkCards.Name(talk, 1));
        OwnTalks.Save(_project, "Lost", talk);
        var mod = Export();
        var chart = Assert.Single(EventFlowReader.Read(mod.Files.Single(file => file.Path.EndsWith(OwnTalks.Key(_project, "Lost") + ".bfevfl", StringComparison.Ordinal)).Data).Flowcharts);
        var asked = Assert.Single(chart.Events.OfType<SwitchEvent>());
        Assert.Equal(("EventWorldManagerController", "EventQueryIsCurrentTimeInSpecifiedTimeRange"), (chart.Actors[asked.Actor].Name, asked.Query));
        Assert.Equal([("StartTime", 20), ("EndTme", 0)], asked.Parameters.Select(item => (item.Name, (int)item.Value)));
        Assert.Contains("Talk_002", Run(chart, _ => 0)[^2]);
        Assert.Contains("Talk_003", Run(chart, _ => 1)[^2]);

        hours.Until = 20;
        Assert.Contains("the same", Assert.Single(OwnTalkCheck.Problems(talk, World)).Text);
        hours.Until = null;
        Assert.Contains("Choose both hours", Assert.Single(OwnTalkCheck.Problems(talk, World)).Text);
    }

    /// <summary>What happens in a flow from its start, with the answer given to each question by its name.</summary>
    static List<string> Run(Flowchart chart, Func<string, int> answer)
    {
        var done = new List<string>();
        for (int next = chart.EntryPoints.Single().Event, steps = 0; next >= 0; steps++)
        {
            Assert.True(steps < 100, "It does not end.");
            switch (chart.Events[next])
            {
                case ActionEvent { Action: "EventWait" } pause: done.Add("pause"); next = pause.Next; break;
                case ActionEvent step:
                    object? Value(string name) => step.Parameters.FirstOrDefault(item => item.Name == name)?.Value;
                    done.Add(step.Action.Contains("Talk") ? $"{chart.Actors[step.Actor].Name}:{Value("SpeakerActor")} {((string)Value("MessageId")!).Split(':')[1]}" : $"{((string)Value("GameDataName")!).Split('_')[^1]}={Value("Value")}");
                    next = step.Next;
                    break;
                case SubFlowEvent call: done.Add($"{call.Flowchart}<{call.Entry}>"); next = call.Next; break;
                case SwitchEvent ask:
                    string flag = ask.Parameters.FirstOrDefault(item => item.Name == "GameDataName")?.Value as string ?? ask.Query;
                    next = ask.Cases.Single(item => item.Value == answer(flag.Split('_')[^1])).Next;
                    break;
            }
        }
        return done;
    }

    [Fact]
    public void AnExportHoldsTheConversationItsTextsAndItsRow()
    {
        Prepare();
        var dump = DumpFolder.Open(_dump);
        var mod = Export();
        string key = OwnTalks.Key(_project, "Lost");
        Assert.Equal(new Dictionary<string, string> { ["Lost"] = key }, mod.Talks);
        foreach (var (path, data) in mod.Files.Where(file => file.Path.EndsWith(".json")))
        {
            var found = PatchCheck.Check(dump, data);
            Assert.True(found.Refused.Count + found.Warnings.Count == 0, $"{path}: {string.Join(" ", found.Refused.Concat(found.Warnings))}");
        }

        // The character's flow, by all its ways. (The game's answer 0 to a flag is that it is on.)
        var chart = Assert.Single(EventFlowReader.Read(mod.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        string me = OwnTalkFlow.Partner + ":", voice = "ForgeSpeaker_" + Murmur3.Hash32("A voice").ToString("x8"), somebody = "ForgeSpeaker_" + Murmur3.Hash32("Somebody").ToString("x8");
        string[] start = ["At=1", "InitTalk<InitTalk>"], first = [.. start, "F1=True", $"{me} Talk_002", $"{me} Talk_003"], helped = ["Helped=True", "pause", "Dm_SY_GetInEvent<GetInEvent_NotTurn>", "At=3"];
        Assert.Equal([.. first, .. helped], Run(chart, name => name == "F1" ? 1 : 0));
        Assert.Equal([.. first, $"GameSystemActor:{voice} Talk_007", "At=2"], Run(chart, name => name == "F1" ? 1 : 1));
        Assert.Equal([.. start, $"{me} Talk_010", "At=2"], Run(chart, name => 0));
        Assert.Equal([.. start, $"{me} Talk_003", .. helped], Run(chart, name => name == "Helped" ? 1 : 0));
        // The one that starts by itself has nobody who was talked to, and only the first that asks for it gets it.
        var alone = Assert.Single(EventFlowReader.Read(mod.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}_S.bfevfl").Data).Flowcharts);
        Assert.DoesNotContain(alone.Actors, actor => actor.Name == OwnTalkFlow.Partner);
        Assert.Empty(Run(alone, _ => 1));
        Assert.Equal(["Go=False", "At=1", $"GameSystemActor:{somebody} Talk_010", "At=2"], Run(alone, _ => 0));

        var texts = Json(mod, "texts/USen/Lost.json");
        Assert.Equal((OwnTalkFlow.MessageFile(key) + ".msbt", true), (texts.GetProperty("file").GetString(), texts.GetProperty("create").GetBoolean()));
        Assert.Equal(["Talk_002", "Talk_003", "0031", "0032", "Talk_007", "Talk_010"], texts.GetProperty("texts").EnumerateArray().Select(op => op.GetProperty("label").GetString()));
        var row = Json(mod, "events0.json").GetProperty("rows")[0];
        Assert.Equal((key, Row, $"Work/Event/EventFlow/{key}.evfc"), (row.GetProperty("key").GetString(), row.GetProperty("from").GetString(), row.GetProperty("set").GetProperty("FlowchartFileName").GetString()));
        // Every flow it calls is in its row, and those they call in turn.
        Assert.Equal(["Dm_SY_GetInEvent", "Helper", "InitTalk"], Json(mod, "events1.json").GetProperty("rows")[0].GetProperty("set").GetProperty("SubFlowList").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal([key + "_At", key + "_F1", key + "_Go"], Json(mod, "flags.json").GetProperty("flags").EnumerateArray().Select(flag => flag.GetProperty("name").GetString()));
        // A name over the box is a row of its own, in both tables that the game looks in.
        Assert.Contains(Json(mod, "speakers1.json").GetProperty("rows").EnumerateArray(), item => item.GetProperty("key").GetString() == voice && item.GetProperty("set").GetProperty("HasSpeakerName").GetBoolean());

        var placed = Json(mod, Map + ".json").GetProperty("placements")[0];
        Assert.Equal(key + "_S", placed.GetProperty("value").GetProperty("Dynamic").GetProperty("RequestEventName").GetString());
        var module = AinbFile.Read(mod.Files.Single(file => file.Path == $"romfs/Logic/ForgeConversation_{key[^8..]}.logic.module.ainb").Data);
        Assert.Contains(module.Nodes[1].Inputs, input => Equals(input.Value, key + "_Go"));
    }

    [Fact]
    public void ACharacterOfTheGamesSaysItWhereTheStoryDoesNotNeedWhatTheySay()
    {
        Prepare();
        var dump = DumpFolder.Open(_dump);
        Assert.Equal([Who], OwnTalkCharacters.Names(dump));
        var talks = OwnTalkCharacters.Of(dump, Who);
        Assert.Equal([("Test_Free", "usually", null), ("Test_Story", "while Story is on", "it sets the flag Story, which the game may go by elsewhere")], talks.Select(talk => (talk.Row, talk.When, talk.Kept)));
        Assert.Contains("In place of what they say usually", OwnTalkCharacters.Words(talks)[0]);
        var mod = Export();
        string key = OwnTalks.Key(_project, "Lost");
        Assert.All(Json(mod, "characters0.json").GetProperty("rows").EnumerateArray(), item => Assert.Equal("Test_Free", item.GetProperty("key").GetString()));
        Assert.Contains(Json(mod, "characters0.json").GetProperty("rows").EnumerateArray(), item => item.GetProperty("value").GetString() == $"Work/Event/EventFlow/{key}.evfc");
        Assert.Contains(mod.Warnings, text => text.Contains("while Story is on stays the game's"));
        // One that the dump does not have say anything is said.
        var talk = Lost();
        talk.Characters = ["Npc_Nobody"];
        OwnTalks.Save(_project, "Lost", talk);
        Assert.Contains(Export().Warnings, text => text.Contains("Npc_Nobody does not say it"));
    }

    [Fact]
    public void ANameThatACutsceneSaysTooIsAddedOnce()
    {
        Prepare();
        // What the cutscenes' part, whose turn is first, has put in for a line "A voice" says there.
        string voice = "ForgeSpeaker_" + Murmur3.Hash32("A voice").ToString("x8"), somebody = "ForgeSpeaker_" + Murmur3.Hash32("Somebody").ToString("x8");
        var first = new OwnEvents.Speakers(DumpFolder.Open(_dump));
        Assert.Equal(voice, first.Of("A voice", "", []));
        var mod = new ModBuild(DumpFolder.Open(_dump), _project, "local/test", current: true, [.. first.Rows(CutsceneEvents.PatchFolder)], []);
        Assert.Equal(2, mod.Files.Count);
        mod.Files.Add(($"{CutsceneEvents.PatchFolder}/texts/USen/names.json", Encoding.UTF8.GetBytes($$"""{ "texts": [{ "op": "set", "label": "{{voice}}_Name", "text": "A voice" }] }""")));
        new OwnTalkExport().Add(mod);
        foreach (string table in new[] { "speakers0.json", "speakers1.json" })
            Assert.Equal([somebody], Json(mod, table).GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("key").GetString()));
        Assert.Equal([somebody + "_Name"], Json(mod, "texts/USen/names.json").GetProperty("texts").EnumerateArray().Select(op => op.GetProperty("label").GetString()));
        // With no name of its own left, it adds no patch for names.
        mod = new ModBuild(DumpFolder.Open(_dump), _project, "local/test", current: true, [.. mod.Files.Where(file => file.Path.Contains("speakers") || file.Path.Contains("names"))
            .Select(file => (file.Path.Replace(OwnTalkExport.PatchFolder, CutsceneEvents.PatchFolder + "/more"), file.Data))], []);
        new OwnTalkExport().Add(mod);
        Assert.DoesNotContain(mod.Files, file => file.Path.StartsWith(OwnTalkExport.PatchFolder) && (file.Path.Contains("speakers") || file.Path.Contains("names")));
    }

    [Fact]
    public void OneThatIsNotFinishedIsLeftOutAndSaid()
    {
        Prepare();
        var talk = Lost();
        talk.Find(2)!.Text = "";
        OwnTalks.Save(_project, "Lost", talk);
        OwnTalks.Save(_project, "Fine", OwnTalk.New());
        File.WriteAllText(OwnTalks.File(_project, "Broken"), "{");
        var mod = Export();
        Assert.Equal(["Fine"], mod.Talks.Keys);
        Assert.Contains(mod.Warnings, text => text == "mod/talks/Lost.json is not exported: step 2: Write what is said.");
        Assert.Contains(mod.Warnings, text => text.StartsWith("mod/talks/Broken.json could not be read"));
        Assert.Contains("Lost is not finished", File.ReadAllText(OwnTalkScript.Path(_project)));
    }

    [Fact]
    public void TheScriptIsWrittenImportedAndLeftAloneOnceAHandWasOnIt()
    {
        Assert.False(OwnTalkScript.Refresh(_project));
        Prepare();
        string script = OwnTalkScript.Path(_project), text = File.ReadAllText(script);
        Assert.Contains($"\"Lost\": {{ at: \"{OwnTalks.Key(_project, "Lost")}_At\"", text);
        // What is kept in the save is the flags' own script's matter.
        Assert.DoesNotContain("_F1", text);
        Assert.DoesNotContain("longshot/storage", text);
        Assert.Contains($"import \"./{OwnTalks.Generated}\";", File.ReadAllText(Path.Combine(ModScripts.Path(_project), ModScripts.Entry.Split('/')[^1])));
        Assert.False(OwnTalkScript.Refresh(_project));
        // Another end of line is not a change by hand; another word is.
        File.WriteAllText(script, text + "// mine\n");
        Assert.True(OwnTalkScript.ChangedByHand(_project));
        OwnTalks.Save(_project, "Other", OwnTalk.New());
        Assert.EndsWith("// mine\n", File.ReadAllText(script));
        Assert.Contains(Export().Warnings, warning => warning.Contains("was changed by hand"));
        File.Delete(script);
        Assert.True(OwnTalkScript.Refresh(_project));
        Assert.Contains("\"Other\":", File.ReadAllText(script));
        // No cutscene: it is not asked for.
        File.Delete(OwnTalks.File(_project, "Lost"));
        OwnTalkScript.Refresh(_project);
        Assert.DoesNotContain("cutscenes.play", File.ReadAllText(script));
    }

    [Fact]
    public void AFirstTimeIsKeptByTheScriptOfTheKeptFlagsAndListedNowhere()
    {
        string script = Path.Combine(ModScripts.Path(_project), KeptFlags.Generated), first = $"\"{OwnTalks.Key(_project, "Lost")}_F1\": flag(false, 0),";
        string Kept() => File.ReadAllText(script);
        OwnTalks.Save(_project, "Fine", OwnTalk.New());
        Assert.False(File.Exists(script));

        Prepare();
        Assert.Contains(first, Kept());
        Assert.DoesNotContain("Helped", Kept());
        Assert.Contains($"import \"./{KeptFlags.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(_project), ModScripts.Entry)));
        Assert.Contains("storage", ModScripts.Permissions(_project));
        // Blocks offers the author's own only.
        Assert.Empty(KeptFlags.Of(_project));
        ProjectFlags.Put(_project, new ProjectFlag("Helped", Kept: true));
        Assert.Equal(["Helped"], KeptFlags.Of(_project).Select(flag => flag.Name));
        Assert.Contains("\"Helped\": flag(false, 0),", Kept());
        Assert.Contains(first, Kept());

        // The game has no flag of one that is not finished, nor of a step that nothing leads to.
        var talk = Lost();
        talk.Find(2)!.Text = "";
        OwnTalks.Save(_project, "Lost", talk);
        Assert.DoesNotContain("_F1", Kept());
        talk = Lost();
        talk.Steps.InsertRange(0, [new() { Id = 20, Do = TalkDo.Goto, To = 22 }, new() { Id = 21, Do = TalkDo.Once, Then = [], Else = [] }, Say(22, "Hey.")]);
        OwnTalks.Save(_project, "Lost", talk);
        Assert.Contains(first, Kept());
        Assert.DoesNotContain("_F21", Kept());

        // It is written again for the first times alone, and one changed by hand is said.
        ProjectFlags.Put(_project, new ProjectFlag("Helped"));
        File.Delete(script);
        Assert.Contains(ModFileChanges.Deleted(_project, [$"mod/src/{KeptFlags.Generated}"]).Done, text => text.Contains("wrote it again") && text.Contains("\"first time\""));
        Assert.Contains(first, Kept());
        Assert.DoesNotContain(Export().Warnings, warning => warning.Contains(KeptFlags.Generated));
        File.AppendAllText(script, "// mine\n");
        Assert.Contains(Export().Warnings, warning => warning.Contains($"{KeptFlags.Generated} was changed by hand"));
        File.Delete(script);
        File.Delete(OwnTalks.File(_project, "Lost"));
        Assert.DoesNotContain(ModFileChanges.Deleted(_project, [$"mod/src/{KeptFlags.Generated}"]).Done, text => text.Contains("wrote it again"));
        Assert.False(File.Exists(script));
    }

    [LongshotFact]
    public void AScriptStartsOneAndHearsItsEndInLongshotsFakeGame()
    {
        Prepare();
        var talk = Lost();
        talk.Maps = ["test-field"];
        OwnTalks.Save(_project, "Lost", talk);
        talk.Maps = ["test-field", "other-field"];
        OwnTalks.Save(_project, "Other", talk);
        OwnTalks.Save(_project, "Plain", OwnTalk.New());
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), $$"""
            import { talks } from "./{{OwnTalks.Generated}}";
            import { flagChanged, flags, mapLoaded } from "longshot/game";
            import log from "longshot/log";
            flagChanged.on(async (e) => {
              if (e.value) log.info(`answer ${await talks.start(e.value === 1 ? "Lost" : e.value === 2 ? "Plain" : "None")}`);
            }, { flag: "Ask" });
            talks.onStart("Lost", (e) => log.info(`began ${e.talk} ${talks.isOpen("Lost")} ${talks.running()}`));
            talks.onEnd("", (e) => log.info(`over ${e.talk} ${e.cutscene} ${talks.isOpen()}`));
            // Next: the one to start as Lost ends, 1 for Lost itself.
            talks.onEnd("Lost", async () => {
              const next = flags.get("Next");
              if (next) log.info(`next ${await talks.start(next === 1 ? "Lost" : "Other")}`);
            });
            mapLoaded.on(async () => { if (flags.get("Next") === 3) log.info(`next ${await talks.start("Other")}`); });

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), ModScripts.Entry.Split('/')[^1]), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        string program = LongshotFactAttribute.Program();
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, $$"""
            const AT = "{{OwnTalks.Key(_project, "Lost")}}_At", GO = "{{OwnTalks.Key(_project, "Lost")}}_Go", PLAIN = "{{OwnTalks.Key(_project, "Plain")}}_At";
            const OTHER = "{{OwnTalks.Key(_project, "Other")}}";
            const begin = async (game, map = "test-field") => {
              game.enterMap(map).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              for (const flag of ["Ask", "Next"]) game.setFlag(flag, 0, { kind: "int" });
              for (const go of [GO, `${OTHER}_Go`]) game.setFlag(go, false);
              for (const at of [AT, PLAIN, `${OTHER}_At`]) game.setFlag(at, 0, { kind: "int" });
              await game.frames(5);
            };
            const ask = async (game, which = 1) => { game.setFlag("Ask", which); await game.frames(3); };
            const said = (game) => game.logs.map((l) => l.text).filter((t) => /^(answer|next|began|over|The )/.test(t)).join("; ");
            export default {
              "a script starts it, and it ends": { fake: true, run: async (game, assert) => {
                await begin(game); await ask(game);
                assert.equal(!!game.flag(GO), true, said(game));
                // What the game does with it: its first step takes the flag back.
                game.setState({ mode: "movie" }); game.setFlag(GO, false); game.setFlag(AT, 1); await game.frames(900);
                assert.equal(said(game), "began Lost true Lost");
                game.setFlag(AT, 2); await game.frames(3);
                assert.equal(said(game), "began Lost true Lost; over Lost  false; answer ended");
              } },
              "the end of one starts another": { fake: true, run: async (game, assert) => {
                await begin(game); game.setFlag("Next", 2); await ask(game);
                game.setFlag(GO, false); game.setFlag(AT, 1); await game.frames(5);
                game.setFlag(AT, 2); await game.frames(5);
                assert.equal(!!game.flag(`${OTHER}_Go`), true, said(game));
                assert.equal(said(game), "began Lost true Lost; over Lost  false; answer ended");
                // It is still asked for, so there is no room for a third.
                game.setFlag("Ask", 0); await game.frames(3); await ask(game);
                assert.ok(said(game).endsWith('The conversation "Lost" does not start: "Other" is not over.; answer refused'), said(game));
                game.setFlag(`${OTHER}_Go`, false); game.setFlag(`${OTHER}_At`, 1); await game.frames(5);
                game.setFlag(`${OTHER}_At`, 2); await game.frames(5);
                assert.ok(said(game).endsWith("answer refused; over Other  false; next ended"), said(game));
              } },
              "the end of one starts it again": { fake: true, run: async (game, assert) => {
                await begin(game); game.setFlag("Next", 1); await ask(game);
                const once = async () => {
                  assert.equal(!!game.flag(GO), true, said(game));
                  game.setFlag(GO, false); game.setFlag(AT, 1); await game.frames(5);
                  game.setFlag(AT, 2); await game.frames(5);
                };
                await once();
                assert.equal(said(game), "began Lost true Lost; over Lost  false; answer ended");
                game.setFlag("Next", 0); await once();
                assert.equal(said(game), "began Lost true Lost; over Lost  false; answer ended; began Lost true Lost; over Lost  false; next ended");
              } },
              "a new map that cuts one short can start another": { fake: true, run: async (game, assert) => {
                await begin(game); await ask(game);
                game.setFlag(GO, false); game.setFlag(AT, 1); await game.frames(5);
                game.setFlag("Next", 3); game.enterMap("other-field"); await game.frames(10);
                assert.equal(!!game.flag(`${OTHER}_Go`), true, said(game));
                assert.equal(said(game), "began Lost true Lost; answer ended");
              } },
              "one that a new map cut short can begin again": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.setFlag(AT, 1); await game.frames(3);
                game.enterMap("other-field"); await game.frames(5);
                assert.equal(game.flag(AT), 0);
                game.setFlag(AT, 1); await game.frames(3);
                assert.equal(said(game), "began Lost true Lost; began Lost true Lost");
              } },
              "a cutscene follows": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.setState({ mode: "movie" }); game.setFlag(AT, 1); await game.frames(3);
                game.setFlag(AT, 3); await game.frames(3);
                assert.equal(said(game), "began Lost true Lost; over Lost View false");
                assert.equal(game.camera.view.overridden, false);
                game.setState({ mode: "play" }); await game.frames(10);
                assert.equal(game.camera.view.overridden, true, JSON.stringify(game.logs));
                await game.frames(200);
                assert.equal(game.camera.view.overridden, false);
              } },
              "it says why it does not start": { fake: true, run: async (game, assert) => {
                await begin(game, "other-field"); await ask(game);
                assert.equal(said(game), 'The conversation "Lost" does not start: it can start in test-field, and this is other-field.; answer refused');
                await ask(game, 2);
                assert.ok(said(game).includes('"Plain" does not start: no map is chosen for it'), said(game));
                await ask(game, 3);
                assert.ok(said(game).includes('The mod has no conversation "None"'), said(game));
              } },
              "one that the game does not begin is given up": { fake: true, run: async (game, assert) => {
                await begin(game); await ask(game);
                await game.frames(900);
                assert.equal(said(game), 'The conversation "Lost" does not start: the game did not begin it.; answer refused');
                assert.equal(!!game.flag(GO), false);
              } },
            };
            """);
    }

    /// <summary>What a conversation sets is set by its flow, as the game shows a movie: here the test does what the flow would.</summary>
    [LongshotFact]
    public void WhatAConversationSetsLastsWithTheSaveInLongshotsFakeGame()
    {
        Prepare();
        ProjectFlags.Put(_project, new ProjectFlag("Helped", Kept: true));
        string program = LongshotFactAttribute.Program();
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, $$"""
            const FIRST = "{{OwnTalks.Key(_project, "Lost")}}_F1", AT = "{{OwnTalks.Key(_project, "Lost")}}_At";
            // The game starts, or starts again: a mod's flags are as new.
            const starts = async (game) => {
              game.toTitle(); await game.frames(2);
              for (const flag of [FIRST, "Helped"]) game.setFlag(flag, false);
              game.setFlag(AT, 0, { kind: "int" });
              await game.frames(2);
            };
            const plays = async (game) => { game.setState({ mode: "loading" }); await game.frames(1); game.enterMap("test-field"); await game.frames(6); };
            const both = (game) => `${game.flag(FIRST)} ${game.flag("Helped")}`;
            const talk = async (game) => {
              game.setState({ mode: "movie" }); await game.frames(2);
              game.setFlag(AT, 1); game.setFlag(FIRST, true); game.setFlag("Helped", true); await game.frames(2);
              game.setFlag(AT, 2);
            };
            export default {
              "saved, loaded, and a new game": { fake: true, run: async (game, assert) => {
                await game.start(); await starts(game); await plays(game);
                assert.equal(both(game), "0 0");
                await talk(game); await game.frames(2); game.setState({ mode: "play" }); await game.frames(3);
                game.saveGame(2); await game.frames(3);
                await starts(game); game.loadSlot(2); await plays(game);
                assert.equal(both(game), "1 1", JSON.stringify(game.storedData("save", 2)));
                // A new game, with the game never quit: it still has the flags on, and gets them off.
                game.toTitle(); await game.frames(2);
                assert.equal(both(game), "1 1");
                await plays(game);
                assert.equal(both(game), "0 0");
              } },
              "saved before play goes on": { fake: true, run: async (game, assert) => {
                await game.start(); await starts(game); await plays(game);
                await talk(game); await game.frames(1);
                game.saveGame(2); await game.frames(3);
                await starts(game); game.loadSlot(2); await plays(game);
                assert.equal(both(game), "1 1", JSON.stringify(game.storedData("save", 2)));
              } },
              "a load without a save forgets it": { fake: true, run: async (game, assert) => {
                await game.start(); await starts(game); await plays(game);
                game.saveGame(2); await game.frames(3);
                await talk(game); await game.frames(2);
                game.reload(); await plays(game);
                assert.equal(both(game), "0 0");
              } },
              "flags the game does not have yet are not said": { fake: true, run: async (game, assert) => {
                await game.start(); await plays(game); await game.frames(300);
                assert.equal(game.logs.filter((l) => l.text.includes("_F1") || l.text.includes("Helped")).length, 0, JSON.stringify(game.logs));
              } },
            };
            """);
    }
}
