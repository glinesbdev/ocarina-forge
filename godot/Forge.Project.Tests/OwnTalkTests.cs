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

    /// <summary>What happens in a flow from its start, with the answer given to each question by its name.</summary>
    static List<string> Run(Flowchart chart, Func<string, int> answer)
    {
        var done = new List<string>();
        for (int next = chart.EntryPoints.Single().Event, steps = 0; next >= 0; steps++)
        {
            Assert.True(steps < 100, "It does not end.");
            switch (chart.Events[next])
            {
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
        string[] start = ["At=1", "InitTalk<InitTalk>"], first = [.. start, "F1=True", $"{me} Talk_002", $"{me} Talk_003"];
        Assert.Equal([.. first, "Helped=True", "Dm_SY_GetInEvent<GetInEvent_NotTurn>", "At=3"], Run(chart, name => name == "F1" ? 1 : 0));
        Assert.Equal([.. first, $"GameSystemActor:{voice} Talk_007", "At=2"], Run(chart, name => name == "F1" ? 1 : 1));
        Assert.Equal([.. start, $"{me} Talk_010", "At=2"], Run(chart, name => 0));
        Assert.Equal([.. start, $"{me} Talk_003", "Helped=True", "Dm_SY_GetInEvent<GetInEvent_NotTurn>", "At=3"], Run(chart, name => name == "Helped" ? 1 : 0));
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
        // Its first time is remembered. Whether the author's flag is kept is the flag's own matter.
        Assert.Contains($"  \"{OwnTalks.Key(_project, "Lost")}_F1\",\n", text);
        Assert.DoesNotContain("Helped", text);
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
        // Nothing to remember and no cutscene: neither is asked for.
        File.Delete(OwnTalks.File(_project, "Lost"));
        OwnTalkScript.Refresh(_project);
        text = File.ReadAllText(script);
        Assert.DoesNotContain("longshot/storage", text);
        Assert.DoesNotContain("cutscenes.play", text);
    }

    [LongshotFact]
    public void AScriptStartsOneAndHearsItsEndInLongshotsFakeGame()
    {
        Prepare();
        var talk = Lost();
        talk.Maps = ["test-field"];
        OwnTalks.Save(_project, "Lost", talk);
        OwnTalks.Save(_project, "Plain", OwnTalk.New());
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), $$"""
            import { talks } from "./{{OwnTalks.Generated}}";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            flagChanged.on(async (e) => {
              if (e.value) log.info(`answer ${await talks.start(e.value === 1 ? "Lost" : e.value === 2 ? "Plain" : "None")}`);
            }, { flag: "Ask" });
            talks.onStart("Lost", (e) => log.info(`began ${e.talk} ${talks.isOpen("Lost")} ${talks.running()}`));
            talks.onEnd("", (e) => log.info(`over ${e.talk} ${e.cutscene} ${talks.isOpen()}`));

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), ModScripts.Entry.Split('/')[^1]), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        string program = LongshotFactAttribute.Program();
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, $$"""
            const AT = "{{OwnTalks.Key(_project, "Lost")}}_At", GO = "{{OwnTalks.Key(_project, "Lost")}}_Go", FIRST = "{{OwnTalks.Key(_project, "Lost")}}_F1", PLAIN = "{{OwnTalks.Key(_project, "Plain")}}_At";
            const begin = async (game, map = "test-field") => {
              game.enterMap(map).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              game.setFlag("Ask", 0); game.setFlag(GO, false); game.setFlag(FIRST, false); game.setFlag("Helped", false);
              for (const at of [AT, PLAIN]) game.setFlag(at, 0, { kind: "int" });
              await game.frames(5);
            };
            const ask = async (game, which = 1) => { game.setFlag("Ask", which); await game.frames(3); };
            const said = (game) => game.logs.map((l) => l.text).filter((t) => /^(answer|began|over|The )/.test(t)).join("; ");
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
              "its first time is kept with the save": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.setFlag(FIRST, true); await game.frames(3);
                game.saveGame(0); await game.frames(5);
                // The game starts again: its flags are as new.
                game.setFlag(FIRST, false);
                game.loadSlot(0); await game.frames(10);
                assert.equal(!!game.flag(FIRST), true, JSON.stringify(game.storedData("save", 0)));
              } },
            };
            """);
    }
}
