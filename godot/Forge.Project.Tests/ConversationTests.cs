using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class ConversationTests : IDisposable
{
    const string Name = "Test_Talk", Flow = "Event/EventFlow/Test_Talk.bfevfl";
    const string FlagList = "GameData/GameDataList.Product.100.byml";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Mod = "local/talk";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-talk-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dumpFolder;

    public ConversationTests()
    {
        _project = Path.Combine(_root, "project");
        _dumpFolder = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Directory.CreateDirectory(_project);
        Game(FlagList, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?>
            {
                ["Bool"] = new List<object?> { Row("Story") },
                ["Int"] = new List<object?> { Row("Count") },
            },
        }));
        Game(Flow, SyntheticEventFlow.Write(new EventFile(Name, [Chart()], [])));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            // Two boxes: a page tag (group 0, type 4, no parameters) between them.
            ["Talk/Test.msbt"] = SyntheticMsbt.Write(
                [("Hello", [.. "Game words"u8, 0x0E, 0, 0, 4, 0, 0, 0, .. "more"u8])]),
        }));
        Game("Mals/JPja.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Other.msbt"] = SyntheticMsbt.Write([("Else", "x"u8.ToArray())]),
        }));
        ProjectFlags.Put(_project, new ProjectFlag("A"));
        ProjectFlags.Put(_project, new ProjectFlag("B"));
        ProjectFlags.Put(_project, new ProjectFlag("Number", Number: true));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>A question with two answers, a goodbye they both lead to, and a fork.</summary>
    static Flowchart Chart(bool flags = true, bool set = true)
    {
        var data = new FlowActor("GameDataActor", "", "", set ? [GameFlow.SetFlag] : [],
            flags ? [FlowPatching.FlagQuery] : [], []);
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk", GameFlow.TextBalloon],
            ["EventQueryTalkChoice2"], []);
        FlowEvent[] events =
        [
            Talk("Ask", 1, answers: 2),
            new SwitchEvent("Pick", 1, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4),
            Talk("No", 4),
            Talk("Bye", -1),
            new ForkEvent("Fork", 7, [6]),
            Talk("Branch", 7),
            new JoinEvent("Join", -1),
        ];
        return new Flowchart(Name, [data, talker], events, [new("Talk", 0, []), new("Forked", 5, [])]);

        static ActionEvent Talk(string name, int next, int answers = 0) => new(name, next, 1, "EventTalk",
        [
            new("ASName", "Wave"), new("ChoiceNumber", answers), new("ChoiceLabel1", answers > 0 ? 1 : 0),
            new("IsCloseDialog", false), new("IsWaitEnd", false), new("IsNotOpenIfSkipedMostRecent", true),
            new("MessageId", "Talk/Test:Hello"),
        ]);
    }

    [Fact]
    public void KeepsAProjectsChanges()
    {
        var change = new ConversationChange("Hi {{you}}\n\nagain", new FlagValue("A", false),
            [new("B"), new("A", false)], ConversationThen.End);
        Conversations.Put(_project, Name, "Ask", [change, new ConversationChange("Then")]);
        Conversations.Put(_project, Name, "Bye", [new ConversationChange(Set: [new("A")], Then: ConversationThen.Before)]);

        var (edit, problems) = Conversations.Read(_project, Name);
        Assert.Empty(problems);
        Assert.Equal(["Ask", "Bye"], edit.Steps.Select(step => step.Step));
        var read = edit.At("Ask")[0];
        Assert.Equal((change.Say, change.When, change.Then), (read.Say, read.When, read.Then));
        Assert.Equal(change.Set, read.Set);
        Assert.Equal(ConversationThen.Before, Assert.Single(edit.At("Bye")).Then);
        Assert.Equal([Name], Conversations.Changed(_project));
        // The file holds the user's lines and names, and nothing of the game's.
        Assert.DoesNotContain("Game words", File.ReadAllText(Conversations.File(_project, Name)));

        Conversations.Put(_project, Name, "Ask", []);
        Conversations.Put(_project, Name, "Bye", []);
        Assert.False(File.Exists(Conversations.File(_project, Name)));
        Assert.Empty(Conversations.Changed(_project));
    }

    [Fact]
    public void LeavesAFileItCannotReadWholeAsItIs()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Conversations.File(_project, Name))!);
        string text = """
            {"steps":[{"step":"Ask","changes":[{"say":"ok"},{"say":"no","then":"sometimes"}]},
                      {"step":"Bye","changes":[{"say":"ok"}]}]}
            """;
        File.WriteAllText(Conversations.File(_project, Name), text);
        var (edit, problems) = Conversations.Read(_project, Name);
        // A step with a change that cannot be read is left out whole.
        Assert.Equal("Bye", Assert.Single(edit.Steps).Step);
        Assert.Contains("Ask is left out", Assert.Single(problems));
        Assert.Throws<InvalidOperationException>(() => Conversations.Put(_project, Name, "Yes", [new("x")]));
        Assert.Equal(text, File.ReadAllText(Conversations.File(_project, Name)));
    }

    [Fact]
    public void ReplacesALineAsTheGameTestDid()
    {
        var compiled = Compile([Step("Yes", new ConversationChange("New words"))]);

        // One new talk step, going on where the old one did, behind a check of a flag that is always on.
        Assert.Collection(compiled.Ops,
            op =>
            {
                var action = Assert.IsType<AddAction>(op);
                Assert.Equal(("Npc_EventStarter", "EventTalk", "Bye"), (action.Actor, action.Action, action.Next));
                Assert.Equal($"Talk/Test:{compiled.Lines[0].Label}", Value(action, "MessageId"));
                // In its own step's place, the line shows as that step did.
                Assert.Equal("Wave", Value(action, "ASName"));
                Assert.Equal(false, Value(action, "IsCloseDialog"));
            },
            op =>
            {
                var check = Assert.IsType<AddCheck>(op);
                Assert.Equal(("Yes", ConversationExport.AlwaysFlag(Mod), compiled.Ops[0].Id),
                    (check.Before, check.Flag, check.Then));
            });
        Assert.Equal(["Pick", "say New words", "say Bye"], Trace(compiled, "Pick", answer: 0));
    }

    [Fact]
    public void ChecksTheNamedFlagAloneWhenItCan()
    {
        var compiled = Compile([Step("Yes", new ConversationChange("New words", new FlagValue("A")))]);
        Assert.Equal("A", Assert.Single(compiled.Ops.OfType<AddCheck>()).Flag);
        Assert.False(compiled.UsesAlways(ConversationExport.AlwaysFlag(Mod)));
    }

    [Fact]
    public void PutsALineBeforeAStepWithoutLoopingBack()
    {
        var compiled = Compile([Step("Bye", new ConversationChange("First", Then: ConversationThen.Before))]);

        Assert.Equal(["say Yes", "say First", "say Bye"], Trace(compiled, "Yes"));
        var action = Assert.Single(compiled.Ops.OfType<AddAction>());
        // A plain line: no animation of the copied step, and its box closes.
        Assert.Equal("", Value(action, "ASName"));
        Assert.Equal(true, Value(action, "IsCloseDialog"));
        Assert.Equal(true, Value(action, "IsWaitEnd"));
        Assert.Equal(false, Value(action, "IsNotOpenIfSkipedMostRecent"));
    }

    [Fact]
    public void KeepsAQuestionsAnswersOnlyInItsOwnPlace()
    {
        var replaced = Compile([Step("Ask", new ConversationChange("Well?"))]);
        var own = Assert.Single(replaced.Ops.OfType<AddAction>());
        Assert.Equal((2, 1), ((int)Value(own, "ChoiceNumber"), (int)Value(own, "ChoiceLabel1")));

        foreach (var then in new[] { ConversationThen.Before, ConversationThen.End })
        {
            var other = Assert.Single(Compile([Step("Ask", new ConversationChange("Wait", Then: then))]).Ops
                .OfType<AddAction>());
            Assert.Equal((0, 0), ((int)Value(other, "ChoiceNumber"), (int)Value(other, "ChoiceLabel1")));
        }
    }

    [Fact]
    public void SaysALineAtAStepThatIsNoTalkStep()
    {
        var compiled = Compile([Step("Pick", new ConversationChange("Hmm", Then: ConversationThen.Before))]);
        Assert.Equal("Npc_EventStarter", Assert.Single(compiled.Ops.OfType<AddAction>()).Actor);
        Assert.Equal(["say Ask", "say Hmm", "Pick", "say No", "say Bye"], Trace(compiled, "Ask", answer: 1));
    }

    [Fact]
    public void TriesTheChangesInOrder()
    {
        var compiled = Compile(
        [
            Step("Bye",
                new ConversationChange("First time", new FlagValue("A", false), [new("A")]),
                new ConversationChange("With B", new FlagValue("B"), Then: ConversationThen.Before),
                new ConversationChange("Otherwise", Then: ConversationThen.End)),
        ]);

        Assert.Equal(["say Yes", "say First time", "set A True"], Trace(compiled, "Yes"));
        Assert.Equal(["say Yes", "say With B", "say Bye"], Trace(compiled, "Yes", on: ["A", "B"]));
        Assert.Equal(["say Yes", "say Otherwise"], Trace(compiled, "Yes", on: ["A"]));
    }

    [Fact]
    public void BehavesAsTheChangesSayInAnyMix()
    {
        // The patched flow is walked and compared with what the changes mean, over random mixes of them at steps that
        // lead to one another, under every value of the two flags.
        var random = new Random(20261201);
        var chart = Chart();
        FlagValue?[] whens = [null, new("A"), new("A", false), new("B"), new("B", false)];
        for (int round = 0; round < 3000; round++)
        {
            var steps = new List<ConversationStep>();
            foreach (string name in new[] { "Ask", "Pick", "Yes", "Bye", "Branch" })
            {
                if (random.Next(3) == 0) continue;
                var changes = Enumerable.Range(0, 1 + random.Next(3)).Select(index =>
                {
                    var then = (ConversationThen)random.Next(3);
                    if (name == "Pick" && then == ConversationThen.Instead) then = ConversationThen.Before;
                    FlagValue[] set = random.Next(3) == 0
                        ? [new FlagValue(random.Next(2) == 0 ? "A" : "B", random.Next(2) == 0)] : [];
                    string say = set.Length > 0 && random.Next(4) == 0 ? "" : $"{name} {index}";
                    return new ConversationChange(say, whens[random.Next(whens.Length)], set, then);
                }).ToArray();
                steps.Add(new ConversationStep(name, changes));
            }
            if (steps.Count == 0) continue;
            var compiled = Compile(steps, chart);
            var patched = FlowPatching.Apply(chart, compiled.Ops, "m");
            Assert.Empty(FlowPatching.Loops(patched, chart.Events.Count));
            var straight = FlowPatching.Straighten(patched, ConversationExport.AlwaysFlag(Mod));
            foreach (string[] on in new[] { new string[0], ["A"], ["B"], ["A", "B"] })
                foreach (var (entry, answer) in new[] { ("Talk", 0u), ("Talk", 1u), ("Forked", 0u) })
                {
                    string[] meant = Meant(chart, steps, entry, on, answer);
                    var run = Run(patched, compiled, patched.EntryPoints.Single(e => e.Name == entry).Event, on,
                        answer);
                    Assert.True(meant.SequenceEqual(run),
                        $"round {round}, {entry} {answer}, on [{string.Join(",", on)}]\n"
                        + $"meant {string.Join("; ", meant)}\nran   {string.Join("; ", run)}\n"
                        + JsonSerializer.Serialize(steps));
                    Assert.Equal(run, Run(straight, compiled,
                        straight.EntryPoints.Single(e => e.Name == entry).Event, on, answer));
                }
        }
    }

    [Fact]
    public void LeavesOutAStepItCannotWriteAndKeepsTheOthers()
    {
        var warnings = new List<string>();
        var compiled = ConversationExport.Compile(new GameFlow(Name, Flow, Chart()), new ConversationEdit(Name,
        [
            Step("Gone", new ConversationChange("x")),
            Step("Join", new ConversationChange("x", Then: ConversationThen.Before)),
            Step("Pick", new ConversationChange("x")),
            Step("Ask", new ConversationChange("kept?", new FlagValue("A")),
                new ConversationChange("x", new FlagValue("Nobody"))),
            Step("Yes", new ConversationChange(Set: [new("Number")])),
            Step("No", new ConversationChange("a { brace")),
            Step("Branch", new ConversationChange()),
            Step("Bye", new ConversationChange("only this")),
        ]), Mod, Book(), warnings)!;

        Assert.Equal(["Bye"], compiled.Steps);
        Assert.Equal("only this", Assert.Single(compiled.Lines).Text);
        Assert.Equal(7, warnings.Count);
        Assert.Contains("Gone are not exported: the flow has no such step", warnings[0]);
        Assert.Contains("paths meet", warnings[1]);
        Assert.Contains("cannot skip a step with more than one way on", warnings[2]);
        Assert.Contains("Ask are not exported: change 2: Neither the game nor this mod has the flag Nobody",
            warnings[3]);
        Assert.Contains("Number is not an on/off flag", warnings[4]);
        Assert.Contains("starts no tag", warnings[5]);
        Assert.Contains("says nothing and sets no flag", warnings[6]);
    }

    [Fact]
    public void AFlowThatChecksNoFlagIsGivenTheCheckAndOneWithNoEntryPointCannotBeChanged()
    {
        var warnings = new List<string>();
        var edit = new ConversationEdit(Name, [Step("Bye", new ConversationChange("x", Set: [new("A")]))]);
        foreach (var chart in new[] { Chart(flags: false), Chart(set: false) })
        {
            var compiled = ConversationExport.Compile(new GameFlow(Name, Flow, chart), edit, Mod, Book(), warnings)!;
            Assert.Empty(warnings);
            var patched = FlowPatching.Apply(chart, compiled.Ops, Mod);
            var actor = Assert.Single(patched.Actors, actor => actor.Name == FlowPatching.FlagActor);
            Assert.Contains(FlowPatching.FlagQuery, actor.Queries);
            Assert.Contains(GameFlow.SetFlag, actor.Actions);
        }

        Assert.Null(ConversationExport.Compile(new GameFlow(Name, Flow, Chart() with { EntryPoints = [] }), edit, Mod, Book(), warnings));
        Assert.Contains("has no entry point", Assert.Single(warnings));
    }

    [Fact]
    public void WarnsAboutWhatMayNotWorkAsMeant()
    {
        var warnings = new List<string>();
        var compiled = ConversationExport.Compile(new GameFlow(Name, Flow, Chart()), new ConversationEdit(Name,
        [
            Step("Ask", new ConversationChange(Set: [new("Story")])),
            Step("Bye", new ConversationChange("1\n2\n3\n4\n\n" + new string('a', 74)),
                new ConversationChange("never")),
        ]), Mod, Book(), warnings)!;

        Assert.Equal(["Ask", "Bye"], compiled.Steps);
        Assert.Single(compiled.Lines);
        Assert.Contains(warnings, line => line.Contains("Story, one of the game's own flags"));
        Assert.Contains(warnings, line => line.Contains("skips a question without asking one"));
        Assert.Contains(warnings, line => line.Contains("change 1 always happens"));
        Assert.Contains(warnings, line => line.Contains("more than 3 lines"));
        Assert.Contains(warnings, line => line.Contains("longer than 73 characters"));
        Assert.Equal(5, warnings.Count);
    }

    [Theory]
    [InlineData("One\nline", "One\nline")]
    [InlineData("Box one \r\n\r\nBox two\n", "Box one{tag:0.4}Box two")]
    [InlineData("a\n \n\n\nb", "a{tag:0.4}b")]
    [InlineData("{0:3:0000}Red{/0:3} {{brace}}", "{tag:0.3:0000}Red{/tag:0.3} {{brace}}")]
    public void WritesALineWithItsBoxes(string say, string expected)
    {
        Assert.Equal(expected, ConversationExport.Line(say, out _, out var sizes));
        Assert.Empty(sizes);
    }

    [Fact]
    public void CountsNoTagInALinesLength()
    {
        Assert.NotNull(ConversationExport.Line(new string('a', 73) + "{0:3:0000}\nb\nc{0:4:}d", out _, out var sizes));
        Assert.Empty(sizes);
    }

    [Fact]
    public void ExportsTheChangesAsPatches()
    {
        Conversations.Put(_project, Name, "Bye",
            [new ConversationChange("Hello \"you\"", Set: [new("A")], Then: ConversationThen.Before)]);
        var dump = DumpFolder.Open(_dumpFolder);

        var result = ModOverlay.Collect(dump, _project, LongshotManifest.Toml, Mod);

        Assert.Empty(result.Warnings);
        Assert.Equal(
        [
            "patches/forge-flags.json", "patches/forge-talk-flag.json",
            "patches/forge-talk-text/JPja/Test_Talk/Talk.Test.json",
            "patches/forge-talk-text/USen/Test_Talk/Talk.Test.json", "patches/forge-talk/Test_Talk.json",
        ], result.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        foreach (var (path, data) in result.Files)
        {
            var checkedPatch = PatchCheck.Check(dump, data);
            Assert.Empty(checkedPatch.Refused);
            Assert.True(checkedPatch.Warnings.Count == 0, $"{path}: {string.Join(" ", checkedPatch.Warnings)}");
        }
        string always = ConversationExport.AlwaysFlag(Mod);
        Assert.Equal("bool", result.Flags[Murmur3.Hash32(always)]);
        var flag = Json(result, "patches/forge-talk-flag.json").GetProperty("flags")[0];
        Assert.Equal((always, true), (flag.GetProperty("name").GetString(), flag.GetProperty("default").GetBoolean()));
        var flow = Json(result, "patches/forge-talk/Test_Talk.json");
        Assert.Equal(Flow, flow.GetProperty("target").GetString());
        Assert.Equal(["branch", "action", "action", "action", "branch"],
            flow.GetProperty("flow").EnumerateArray().Select(op => op.GetProperty("op").GetString()));
        // (last first: the game goes by the flag from the next frame on)
        Assert.Equal(["EventWait", GameFlow.SetFlag, "EventTalk"], flow.GetProperty("flow").EnumerateArray().Skip(1).Take(3).Select(op => op.GetProperty("action").GetString()));
        var english = Json(result, "patches/forge-talk-text/USen/Test_Talk/Talk.Test.json");
        Assert.Equal("Talk/Test.msbt", english.GetProperty("file").GetString());
        Assert.False(english.TryGetProperty("create", out _));
        Assert.Equal("Hello \"you\"", english.GetProperty("texts")[0].GetProperty("text").GetString());
        // A language without the message file gets one, so that the line shows there too.
        Assert.True(Json(result, "patches/forge-talk-text/JPja/Test_Talk/Talk.Test.json")
            .GetProperty("create").GetBoolean());

        // The changes themselves are not part of the mod, and removed ones leave nothing behind.
        Assert.DoesNotContain(result.Files, file => file.Path.StartsWith("flows/", StringComparison.Ordinal));
        string mods = Path.Combine(_root, "mods");
        Write(result);
        Assert.True(File.Exists(Path.Combine(mods, "talk", "patches", "forge-talk", "Test_Talk.json")));
        Conversations.Put(_project, Name, "Bye", []);
        Write(ModOverlay.Collect(dump, _project, LongshotManifest.Toml, Mod));
        Assert.False(Directory.Exists(Path.Combine(mods, "talk", "patches", "forge-talk")));
        Assert.False(File.Exists(Path.Combine(mods, "talk", "patches", "forge-talk-flag.json")));

        void Write(ModOverlay.Result overlay) => LongshotPackage.WriteFolder(mods, Mod, "talk",
            new Dictionary<string, List<LongshotPackage.PlacementEdit>>(), patches: overlay.Files);
    }

    [Fact]
    public void KeepsAndExportsAGameTextWrittenOver()
    {
        Conversations.PutText(_project, Name, "Bye", new TextChange("", "Talk/Test", "Hello", "Changed \"words\""));
        var (edit, problems) = Conversations.Read(_project, Name);
        Assert.Empty(problems);
        Assert.Equal(new TextChange("Bye", "Talk/Test", "Hello", "Changed \"words\""), edit.TextAt("Bye"));
        Assert.Empty(edit.Steps);
        // The steps' own changes leave the texts alone, and the other way round.
        Conversations.Put(_project, Name, "Ask", [new ConversationChange("x")]);
        Assert.Single(Conversations.Read(_project, Name).Edit.Texts);
        var dump = DumpFolder.Open(_dumpFolder);

        var result = ModOverlay.Collect(dump, _project, LongshotManifest.Toml, Mod);

        var patch = Json(result, "patches/forge-talk-replace/USen/Test_Talk/Talk.Test.json");
        Assert.Equal("Talk/Test.msbt", patch.GetProperty("file").GetString());
        Assert.False(patch.TryGetProperty("create", out _));
        var set = patch.GetProperty("texts")[0];
        Assert.Equal(("set", "Hello", "Changed \"words\""),
            (set.GetProperty("op").GetString(), set.GetProperty("label").GetString(), set.GetProperty("text").GetString()));
        // A language without that message file gets nothing, and none of the patches is refused.
        Assert.DoesNotContain(result.Files, file => file.Path.Contains("forge-talk-replace/JPja"));
        Assert.Contains(result.Warnings, line => line.Contains("wherever the game uses it"));
        foreach (var (_, data) in result.Files) Assert.Empty(PatchCheck.Check(dump, data).Refused);

        Conversations.PutText(_project, Name, "Bye", null);
        Conversations.Put(_project, Name, "Ask", []);
        Assert.False(File.Exists(Conversations.File(_project, Name)));
    }

    [Fact]
    public void LeavesOutAGameTextThatIsNotThere()
    {
        Conversations.PutText(_project, Name, "Bye", new TextChange("", "Talk/Test", "Missing", "x"));

        var result = ModOverlay.Collect(DumpFolder.Open(_dumpFolder), _project, LongshotManifest.Toml, Mod);

        Assert.DoesNotContain(result.Files, file => file.Path.Contains("forge-talk-replace"));
        Assert.Contains(result.Warnings, line => line.Contains("has no text Talk/Test:Missing"));
    }

    [Fact]
    public void ExportsNoConversationForABuildWithoutFlowPatches()
    {
        Conversations.Put(_project, Name, "Bye", [new ConversationChange("x")]);
        var result = ModOverlay.Collect(DumpFolder.Open(_dumpFolder), _project, LongshotManifest.Json, Mod);
        Assert.DoesNotContain(result.Files, file => file.Path.Contains("forge-talk"));
        Assert.Contains(result.Warnings, line => line.Contains("conversation changes are not exported"));
    }

    [Fact]
    public void WarnsWhenAHandPatchChangesTheSameFlowOrLoops()
    {
        Conversations.Put(_project, Name, "Bye", [new ConversationChange("x")]);
        string patches = Path.Combine(ModOverlay.Path(_project), "patches");
        // The mistake the format notes record: the added step leads to the step the check is put before.
        File.WriteAllText(Path.Combine(patches, "hand.json"), $$"""
            {"target":"{{Flow}}","flow":[
              {"op":"action","id":"Say","actor":"Npc_EventStarter","action":"EventTalk","next":"Yes"},
              {"op":"branch","id":"Ask","before":"Yes","flag":"A","then":"Say"}]}
            """);

        var result = ModOverlay.Collect(DumpFolder.Open(_dumpFolder), _project, LongshotManifest.Toml, Mod);

        Assert.Contains(result.Warnings, line => line.Contains("Say, Ask lead round to themselves"));
        Assert.Contains(result.Warnings, line => line.Contains("changes this flow too"));
    }

    [Fact]
    public void WritesAFractionAsOne()
    {
        byte[] patch = FlowPatching.Json(Flow,
            [new AddAction("a", "x", "y", [new("Whole", 2f), new("Part", 1.5f), new("Count", 2)], null)]);
        string text = Encoding.UTF8.GetString(patch);
        Assert.Contains("\"Whole\": 2.0", text);
        Assert.Contains("\"Part\": 1.5", text);
        Assert.Contains("\"Count\": 2", text);
    }

    [Fact]
    public void ReadsAFlowForTheDock()
    {
        var flow = GameFlow.Load(DumpFolder.Open(_dumpFolder), Name)!;
        Assert.Null(flow.CannotChange);
        Assert.Equal(["Ask", "Pick", "Yes", "Bye", "No"],
            GameFlow.Walk(flow.Chart, "Talk").Select(at => flow.Chart.Events[at].Name));
        Assert.Equal(["Talk"], flow.Entries(flow.Find("Bye")));
        var lines = new GameLines(DumpFolder.Open(_dumpFolder));
        Assert.Equal("Game words\n\nmore", lines.Plain("Talk/Test:Hello"));
        Assert.Null(lines.Plain("Talk/Test:Missing"));
        Assert.Equal("Npc_EventStarter says: \"Game words more\" [asks, 2 answers]; then Pick",
            GameFlow.Describe(flow.Chart, 0, lines.Plain));
        Assert.Equal("Asks EventQueryTalkChoice2: 0: Yes, 1: No", GameFlow.Describe(flow.Chart, 1, lines.Plain));
        Assert.Equal("Npc_EventStarter", flow.Template(flow.Find("Pick"))!.Actor);
        Assert.Null(GameFlow.Load(DumpFolder.Open(_dumpFolder), "Nothing"));
    }

    [Fact]
    public void ReadsAChangeFromAnEntryPointThatShowsWhatLeadsToIt()
    {
        FlowEvent[] events = [Step("One", 1), Step("Two", 2), Step("Three", -1), Step("Else", -1)];
        var chart = new Flowchart(Name, [], events,
            [new("Far", 0, []), new("Near", 1, []), new("AlsoNear", 1, []), new("At", 2, []), new("Other", 3, [])]);
        // The soonest that shows the step before it too: from At, what is said before the change is not seen.
        Assert.Equal(("Near", 2), GameFlow.StartFor(chart, new HashSet<int> { 2 }, ""));
        // The one kept, while it leads to a change.
        Assert.Equal(("Far", 2), GameFlow.StartFor(chart, new HashSet<int> { 2 }, "Far"));
        Assert.Equal(("Near", 2), GameFlow.StartFor(chart, new HashSet<int> { 2 }, "Other"));
        Assert.Equal(("Near", 2), GameFlow.StartFor(chart, new HashSet<int> { 2 }, "Gone"));
        // The first change it comes to, of several.
        Assert.Equal(("Far", 1), GameFlow.StartFor(chart, new HashSet<int> { 1, 2 }, "Far"));
        // Nothing leads to the first step.
        Assert.Equal(("Far", 0), GameFlow.StartFor(chart, new HashSet<int> { 0 }, ""));
        // A step the game no longer has.
        Assert.Null(GameFlow.StartFor(chart, new HashSet<int> { -1 }, ""));

        static ActionEvent Step(string name, int next) => new(name, next, 0, "EventCameraMove", []);
    }

    [Fact]
    public void FindsACharactersConversations()
    {
        const string actor = "Npc_Test", schedule = "Component/AIScheduleParam/Npc_Test.game__component__AIScheduleParam";
        Game($"Pack/Actor/{actor}.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{actor}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?> { ["AIScheduleRef"] = $"?{schedule}.gyml" },
            }),
        }));
        Game($"{schedule}.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["DefaultSchedule"] = State("", ("OnNearPlayer", "Near"), ("OnPlayerTalk", "Talk")),
            ["ConditionalSchedule"] = new List<object?>
            {
                State("Story", ("OnPlayerTalk", "Later"), ("OnPlayerTalk", "Unknown")),
            },
        }));
        Game("RSDB/EventSetting.Product.100.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            Event("Near", "Forked"), Event("Talk", "Talk"), Event("Later", "Talk"),
        }));

        var talks = CharacterTalks.Find(DumpFolder.Open(_dumpFolder), actor);

        Assert.Equal(
        [
            new CharacterTalk(Name, "Talk", "talk; talk, while Story"),
            new CharacterTalk(Name, "Forked", "coming near"),
        ], talks);
        Assert.Empty(CharacterTalks.Find(DumpFolder.Open(_dumpFolder), "Npc_Nobody"));

        static Dictionary<string, object?> State(string flag, params (string Kind, string Row)[] entries) => new()
        {
            ["ConditionFlag"] = flag,
            ["EventEntry"] = entries.Select(entry => (object?)new Dictionary<string, object?>
            {
                ["$type"] = $"game__aischedule__{entry.Kind}",
                ["EventName"] = $"Work/Event/EventSetting/{entry.Row}.engine__event__EventSettingParam.gyml",
            }).ToList(),
        };

        static object? Event(string row, string entry) => new Dictionary<string, object?>
        {
            ["__RowId"] = row, ["FlowchartFileName"] = $"Work/Event/EventFlow/{Name}.evfc", ["EntryPointName"] = entry,
        };
    }

    [GodotFact]
    public async Task HeadlessExportWritesConversationPatches()
    {
        Game(Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1),
                    ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        // A project is built into an empty folder.
        Directory.Delete(_project, true);
        Assert.Equal(0, GodotRun.Forge("new", _dumpFolder, _project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));
        ProjectFlags.Put(_project, new ProjectFlag("A"));
        Conversations.Put(_project, Name, "Bye", [new ConversationChange("From Godot", new FlagValue("A", false),
            [new("A")], ConversationThen.Instead)]);

        string mods = Path.Combine(_root, "mods");
        string log = await GodotRun.Passes(_project, "--", "--export-longshot", mods, "--mod-id", Mod);
        Assert.DoesNotContain("SCRIPT ERROR", log);

        string patches = Path.Combine(mods, "talk", "patches");
        using var flow = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(patches, "forge-talk", $"{Name}.json")));
        Assert.Contains(flow.RootElement.GetProperty("flow").EnumerateArray(),
            op => op.TryGetProperty("flag", out var flag) && flag.GetString() == "A");
        Assert.True(File.Exists(Path.Combine(patches, "forge-talk-flag.json")));
        Assert.True(File.Exists(Path.Combine(patches, "forge-talk-text", "USen", Name, "Talk.Test.json")));
        Assert.True(File.Exists(Path.Combine(patches, "forge-flags.json")));
        Assert.False(Directory.Exists(Path.Combine(mods, "talk", Conversations.Folder)));
        Assert.DoesNotContain("not exported", log);
    }

    [Fact]
    public void KeepsATextBalloonAsABalloon()
    {
        Conversations.Put(_project, Name, "Bye", [new ConversationChange("Hi there", Balloon: true, Then: ConversationThen.Before)]);
        Assert.Contains("\"balloon\": true", File.ReadAllText(Conversations.File(_project, Name)));
        var read = Assert.Single(Conversations.Read(_project, Name).Edit.At("Bye"));
        Assert.True(read.Balloon);
        Assert.Equal("Hi there", read.Say);
        // A spoken line writes no such key.
        Conversations.Put(_project, Name, "Bye", [new ConversationChange("Hi there", Then: ConversationThen.Before)]);
        Assert.DoesNotContain("balloon", File.ReadAllText(Conversations.File(_project, Name)));
        Assert.False(Assert.Single(Conversations.Read(_project, Name).Edit.At("Bye")).Balloon);
        // Undo holds it too.
        Assert.True(DialogEditing.Deserialize(DialogEditing.Serialize([DialogEditing.StartingBalloon([], [])]))[0].Balloon);
    }

    [Fact]
    public void StartsATextBalloonFromTheUsualSettings()
    {
        var compiled = Compile([Step("Bye", new ConversationChange("Hello", Balloon: true, Then: ConversationThen.Before))]);
        var action = compiled.Ops.OfType<AddAction>().Single();
        Assert.Equal(("Npc_EventStarter", GameFlow.TextBalloon), (action.Actor, action.Action));
        string label = Assert.Single(compiled.Lines).Label;
        Assert.StartsWith("Near_ForgeTalk_", label);
        Assert.Equal("EventFlowMsg/Test_Talk", compiled.Lines[0].File);
        Assert.Equal($"EventFlowMsg/Test_Talk:{label}", Value(action, "MessageID"));
        Assert.Equal(180, Value(action, "DisplayFrame"));
        Assert.Equal(false, Value(action, "IsChallenge"));
        // It goes on to the game's step, which is the goodbye (which is a talk step, copied for nothing).
        Assert.Equal("Bye", action.Next);
        Assert.DoesNotContain(compiled.Ops.OfType<AddAction>(), op => op.Action == "EventTalk");
    }

    [Fact]
    public void CopiesTheNearestTextBalloonStepsSettings()
    {
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk", GameFlow.TextBalloon], [], []);
        var data = new FlowActor("GameDataActor", "", "", [], [FlowPatching.FlagQuery], []);
        FlowEvent[] events =
        [
            new ActionEvent("Far", -1, 1, GameFlow.TextBalloon, Balloon(300, "EventFlowMsg/Elsewhere:Near_09")),
            new ActionEvent("Talk", 2, 1, "EventTalk", [new("ChoiceNumber", 0), new("MessageId", "Talk/Test:Hello")]),
            new ActionEvent("Near", -1, 1, GameFlow.TextBalloon, Balloon(90, "EventFlowMsg/Test_Talk:Near_01")),
        ];
        var chart = new Flowchart(Name, [data, talker], events, [new("Near", 1, []), new("Other", 0, [])]);
        var compiled = Compile([Step("Talk", new ConversationChange("Short", Balloon: true, Then: ConversationThen.Before))], chart);
        var action = compiled.Ops.OfType<AddAction>().Single();
        Assert.Equal(90, Value(action, "DisplayFrame"));
        Assert.Equal("EventFlowMsg/Test_Talk", compiled.Lines[0].File);

        static FlowParameter[] Balloon(int frames, string key) =>
            [new("IsChallenge", false), new("DisplayFrame", frames), new("MessageID", key)];
    }

    [Fact]
    public void RefusesATextBalloonWhereNobodyCanHaveOne()
    {
        var chart = Chart();
        var talker = new FlowActor("Npc_Somebody", "", "", ["EventTalk"], [], []);
        chart = chart with { Actors = [chart.Actors[0], talker] };
        var warnings = new List<string>();
        var compiled = ConversationExport.Compile(new GameFlow(Name, Flow, chart),
            new ConversationEdit(Name, [Step("Bye", new ConversationChange("Hello", Balloon: true, Then: ConversationThen.Before))]),
            Mod, Book(), warnings);
        Assert.Null(compiled);
        Assert.Contains(warnings, line => line.Contains("text balloon") && line.Contains("not exported"));
    }

    [Fact]
    public void ExportsATextBalloonAsAStepAndALabel()
    {
        Conversations.Put(_project, Name, "Bye",
            [new ConversationChange("Hello \"you\"", Balloon: true, Then: ConversationThen.Before)]);
        var dump = DumpFolder.Open(_dumpFolder);
        var result = ModOverlay.Collect(dump, _project, LongshotManifest.Toml, Mod);

        Assert.Empty(result.Warnings);
        foreach (var (path, data) in result.Files)
        {
            var checkedPatch = PatchCheck.Check(dump, data);
            Assert.Empty(checkedPatch.Refused);
            Assert.True(checkedPatch.Warnings.Count == 0, $"{path}: {string.Join(" ", checkedPatch.Warnings)}");
        }
        var flow = Json(result, "patches/forge-talk/Test_Talk.json").GetProperty("flow").EnumerateArray()
            .Single(op => op.GetProperty("op").GetString() == "action");
        Assert.Equal(GameFlow.TextBalloon, flow.GetProperty("action").GetString());
        string key = flow.GetProperty("params").GetProperty("MessageID").GetString()!;
        Assert.StartsWith("EventFlowMsg/Test_Talk:Near_ForgeTalk_", key);
        // The message file is new to the dump, so every language gets it created, with the label in it.
        var english = Json(result, "patches/forge-talk-text/USen/Test_Talk/EventFlowMsg.Test_Talk.json");
        Assert.Equal("EventFlowMsg/Test_Talk.msbt", english.GetProperty("file").GetString());
        Assert.True(english.GetProperty("create").GetBoolean());
        var text = english.GetProperty("texts")[0];
        Assert.Equal(key, "EventFlowMsg/Test_Talk:" + text.GetProperty("label").GetString());
        Assert.Equal("Hello \"you\"", text.GetProperty("text").GetString());
    }

    static ConversationStep Step(string name, params ConversationChange[] changes) => new(name, changes);

    static FlagBook Book() => new(
        new Dictionary<uint, string>
        {
            [Murmur3.Hash32("A")] = "bool", [Murmur3.Hash32("B")] = "bool", [Murmur3.Hash32("Number")] = "int",
        },
        new Dictionary<uint, string> { [Murmur3.Hash32("Story")] = "Bool" });

    static CompiledConversation Compile(IReadOnlyList<ConversationStep> steps, Flowchart? chart = null)
    {
        var warnings = new List<string>();
        var compiled = ConversationExport.Compile(new GameFlow(Name, Flow, chart ?? Chart()),
            new ConversationEdit(Name, steps), Mod, Book(), warnings);
        Assert.DoesNotContain(warnings, line => line.Contains("not exported"));
        return compiled!;
    }

    static object Value(AddAction action, string name) =>
        action.Parameters.Single(parameter => parameter.Name == name).Value;

    /// <summary>What a conversation does from a step of the patched flow.</summary>
    static string[] Trace(CompiledConversation compiled, string from, uint answer = 0, string[]? on = null)
    {
        var patched = FlowPatching.Apply(compiled.Flow.Chart, compiled.Ops, "m");
        // Through the checks put before the step, as the game arrives there.
        int start = patched.EntryPoints.Single(entry => entry.Name == "Talk").Event;
        var all = Run(patched, compiled, start, on ?? [], answer);
        int first = Array.FindIndex(all, line => line == (from == "Pick" ? "Pick" : $"say {from}"));
        return from == "Ask" ? all : all.Skip(first).ToArray();
    }

    /// <summary>The lines, flag changes, and questions of a run, with the flags in <paramref name="on"/> set.</summary>
    static string[] Run(Flowchart chart, CompiledConversation compiled, int at, string[] on, uint answer)
    {
        var flags = on.Append(ConversationExport.AlwaysFlag(Mod)).ToHashSet(StringComparer.Ordinal);
        var lines = compiled.Lines.ToDictionary(line => $"{line.File}:{line.Label}", line => line.Text);
        var said = new List<string>();
        var changes = new List<Action>();
        void Pass()
        {
            foreach (var change in changes) change();
            changes.Clear();
        }
        for (int steps = 0; at >= 0; steps++)
        {
            // The flow itself has no way round, so a long run is one the changes made.
            if (steps > 200) return [.. said.Take(20), "loops"];
            switch (chart.Events[at])
            {
                case ActionEvent action when action.Action == GameFlow.SetFlag:
                    string flag = (string)action.Parameters.Single(p => p.Name == "GameDataName").Value;
                    bool value = (bool)action.Parameters.Single(p => p.Name == "Value").Value;
                    // As in the game, a question in the frame of the change still gets the old value.
                    changes.Add(() => { if (value) flags.Add(flag); else flags.Remove(flag); });
                    said.Add($"set {flag} {value}");
                    at = action.Next;
                    break;
                case ActionEvent { Action: "EventWait" } wait:
                    Pass();
                    at = wait.Next;
                    break;
                case ActionEvent action:
                    if (action.Parameters.FirstOrDefault(p => p.Name == "IsWaitEnd")?.Value is true) Pass();
                    said.Add($"say {lines.GetValueOrDefault(GameFlow.MessageKey(action)!, action.Name)}");
                    at = action.Next;
                    break;
                case SwitchEvent query when query.Query == FlowPatching.FlagQuery:
                    uint found = flags.Contains((string)query.Parameters[0].Value) ? 0u : 1u;
                    at = query.Cases.Single(option => option.Value == found).Next;
                    break;
                case SwitchEvent query:
                    said.Add(query.Name);
                    at = query.Cases.Single(option => option.Value == answer).Next;
                    break;
                case ForkEvent fork:
                    at = fork.Branches[0];
                    break;
                case JoinEvent join:
                    at = join.Next;
                    break;
                default:
                    throw new InvalidOperationException(chart.Events[at].GetType().Name);
            }
        }
        return [.. said];
    }

    /// <summary>What the changes mean: at each step of the game's, the first change that fits happens.</summary>
    static string[] Meant(Flowchart chart, IReadOnlyList<ConversationStep> steps, string entry, string[] on,
        uint answer)
    {
        var flags = on.ToHashSet(StringComparer.Ordinal);
        var said = new List<string>();
        int at = chart.EntryPoints.Single(item => item.Name == entry).Event;
        for (int count = 0; at >= 0; count++)
        {
            if (count > 200) return [.. said.Take(20), "loops"];
            var item = chart.Events[at];
            var change = steps.FirstOrDefault(step => step.Step == item.Name)?.Changes
                .FirstOrDefault(found => found.When is null || flags.Contains(found.When.Flag) == found.When.On);
            if (change is not null)
            {
                if (change.Say.Length > 0) said.Add($"say {change.Say}");
                foreach (var value in change.Set)
                {
                    if (value.On) flags.Add(value.Flag);
                    else flags.Remove(value.Flag);
                    said.Add($"set {value.Flag} {value.On}");
                }
                if (change.Then == ConversationThen.End) break;
                if (change.Then == ConversationThen.Instead)
                {
                    at = ((ActionEvent)item).Next;
                    continue;
                }
            }
            switch (item)
            {
                case ActionEvent action:
                    said.Add($"say {action.Name}");
                    at = action.Next;
                    break;
                case SwitchEvent query:
                    said.Add(query.Name);
                    at = query.Cases.Single(option => option.Value == answer).Next;
                    break;
                case ForkEvent fork:
                    at = fork.Branches[0];
                    break;
                case JoinEvent join:
                    at = join.Next;
                    break;
            }
        }
        return [.. said];
    }

    static JsonElement Json(ModOverlay.Result result, string path)
    {
        using var document = JsonDocument.Parse(result.Files.Single(file => file.Path == path).Data);
        return document.RootElement.Clone();
    }

    static Dictionary<string, object?> Row(string name) => new() { ["Hash"] = new BymlU32(Murmur3.Hash32(name)) };

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dumpFolder, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
