using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The steps of an own conversation put into one of the game's: the file, where they can go, and what the patched flow does.</summary>
[Trait("Area", "Dialogue")]
public sealed class GameTalkTests
{
    const string Name = "Test_Talk", Mod = "local/talk", Key = "ForgeTalk_12345678";

    /// <summary>A run that goes round is looked at for so many lines.</summary>
    const int Long = 60;

    /// <summary>
    /// A greeting, a question with two answers, something for each, and a goodbye they both lead to. A second entry point comes in at the
    /// second answer.
    /// </summary>
    internal static Flowchart Chart(bool talks = true)
    {
        FlowActor[] actors =
        [
            new("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []),
            new("Npc_EventStarter", "", "", ["EventTalk", "EventWait", "EventPlayAS"], ["EventQueryTalkChoice2"], []),
        ];
        FlowEvent[] events =
        [
            Talk("Hello", 1), Talk("Ask", 2, 2), new SwitchEvent("Pick", 1, "EventQueryTalkChoice2", [], [new(0, 3), new(1, 4)]),
            new ActionEvent("Count", 5, 0, GameFlow.SetFlag, [new("GameDataName", "Story"), new("Value", true), new("Index", -1)]), Talk("No", 5),
            new ActionEvent("Wait", 6, 1, "EventWait", [new("Frames", 30), new("IsWaitEnd", true)]), Talk("Bye", -1),
        ];
        if (!talks) events = [new ActionEvent("Wait", 1, 0, "EventWait", [new("Frames", 30), new("IsWaitEnd", true)]), new ActionEvent("Nod", -1, 0, "EventPlayAS", [new("ASName", "Nod"), new("Speed", 1f)])];
        return new Flowchart(Name, talks ? actors : [actors[1] with { Actions = ["EventWait", "EventPlayAS"] }], events, talks ? [new("Talk", 0, []), new("Later", 4, [])] : [new("Talk", 0, [])]);

        static ActionEvent Talk(string name, int next, int answers = 0) => new(name, next, 1, "EventTalk",
        [
            new("ASName", "Wave"), new("ChoiceNumber", answers), new("ChoiceLabel1", answers > 0 ? 1 : 0), new("ChoiceLabel2", answers > 0 ? 2 : 0), new("ChoiceLabel3", 0), new("ChoiceLabel4", 0),
            new("IsCloseDialog", false), new("IsWaitEnd", false), new("MessageId", $"Talk/Test:{name}"),
        ]);
    }

    static GameFlow Flow(bool talks = true) => new(Name, $"Event/EventFlow/{Name}.bfevfl", Chart(talks));

    static readonly TalkWorld s_world = new(new Dictionary<string, bool> { ["A"] = false, ["B"] = false, ["Count"] = true }, new Dictionary<uint, string> { [Murmur3.Hash32("Story")] = "Bool", [Murmur3.Hash32("Days")] = "Int" },
        new Dictionary<string, TalkItem> { ["Item_Nut"] = new("Item_Nut"), ["Item_Soup"] = new("Item_Soup", Saves: true) }, new Dictionary<string, (string, bool)>());

    static readonly FlagBook s_book = new(new Dictionary<uint, string> { [Murmur3.Hash32("A")] = "bool", [Murmur3.Hash32("B")] = "bool", [Murmur3.Hash32("Count")] = "int" }, s_world.GameFlags!);

    static readonly GameTalkTools s_tools = new(s_world, [new("IsWaitEnd", true), new("ChoiceNumber", 0), new("ChoiceLabel1", 0), new("ChoiceLabel2", 0), new("SpeakerActor", "x"), new("MessageId", "x")],
        who => $"Speaker_{who}", _ => new HashSet<string> { "0001", "0002" });

    static GameTalkEdit Empty(bool talks = true) => new(new ConversationEdit(Name, []), step => GameTalkExport.Plain(Flow(talks), step));

    static TalkStep Say(string text, string? speaker = null) => new() { Do = TalkDo.Say, Text = text, Speaker = speaker };

    static TalkStep Put(GameTalkEdit talk, TalkSpot at, ConversationThen after, params TalkStep[] steps)
    {
        var part = talk.Put(at);
        part.Part!.After = after;
        part.Then!.AddRange(steps);
        Number(talk);
        return part;
    }

    /// <summary>Gives the steps without a number one.</summary>
    static void Number(OwnTalk talk)
    {
        int next = Math.Max(0, talk.All().Max(step => step.Id));
        foreach (var step in talk.All()) if (step.Id == 0) step.Id = ++next;
    }

    static CompiledGameTalk Compile(GameTalkEdit talk, GameFlow flow, out List<TalkProblem> problems, out List<(string Step, string Text)> values) =>
        GameTalkFlow.Compile(flow, talk, Mod, Key, s_book, s_tools, [], out problems, out values);

    static CompiledGameTalk Made(GameTalkEdit talk, GameFlow? flow = null)
    {
        var made = Compile(talk, flow ?? Flow(), out var problems, out var values);
        Assert.Empty(problems.Where(problem => problem.Stops).Select(problem => problem.Text).Concat(values.Select(one => one.Text)));
        return made;
    }

    /// <summary>What Link has and answers while a patched flow runs, and what it did.</summary>
    sealed class Play(Flowchart game, CompiledGameTalk made, params int[] answers)
    {
        readonly Flowchart _chart = Patched(game, made);
        readonly Dictionary<string, string> _lines = made.Lines.ToDictionary(line => $"{line.File}:{line.Label}", line => line.Text);
        // As in the game, a question in the frame of a change still gets the old value.
        readonly List<Action> _changes = [];
        int _asked, _answer;

        public HashSet<string> On { get; } = [ConversationExport.AlwaysFlag(Mod)];
        public Dictionary<string, int> Numbers { get; } = [];
        public HashSet<string> Bag { get; } = [];
        public int Rupees { get; set; }
        public List<string> Did { get; } = [];

        static Flowchart Patched(Flowchart game, CompiledGameTalk made)
        {
            var refused = new List<(FlowOp Op, string Why)>();
            var patched = FlowPatching.Apply(game, made.Ops, Mod, refused);
            Assert.Empty(refused);
            return patched;
        }

        /// <summary>What a run from an entry point does. Flags and the rest stay for the next one.</summary>
        public string Run(string entry = "Talk")
        {
            Did.Clear();
            (_asked, _answer) = (0, 0);
            Run(_chart, _chart.EntryPoints.Single(point => point.Name == entry).Event);
            Pass();
            return string.Join("; ", Did.Take(Long));
        }

        void Pass()
        {
            foreach (var change in _changes) change();
            _changes.Clear();
        }

        void Run(Flowchart chart, int at)
        {
            while (at >= 0)
            {
                // (a round of an own flow in a round of the game's is asked no further too)
                if (Did.Count > Long) return;
                T Of<T>(string name) => (T)FlowPatching.ValuesOf(chart.Events[at])!.Single(value => value.Name == name).Value;
                if (chart.Events[at] is SubFlowEvent { Flowchart: OwnTalkFlow.GiveFlow } or ActionEvent { Action: "EventWait" }
                    || chart.Events[at] is ActionEvent said && GameFlow.MessageKey(said) is not null && Of<bool>("IsWaitEnd")) Pass();
                switch (chart.Events[at])
                {
                    case ActionEvent { Action: GameFlow.SetFlag } one:
                        var (turned, on) = (Of<string>("GameDataName"), Of<bool>("Value"));
                        _changes.Add(() => { if (on) On.Add(turned); else On.Remove(turned); });
                        if (!Of<string>("GameDataName").StartsWith(Key)) Did.Add($"{Of<string>("GameDataName")} {(Of<bool>("Value") ? "on" : "off")}");
                        at = one.Next;
                        break;
                    case ActionEvent { Action: OwnTalkFlow.SetNumber or OwnTalkFlow.AddNumber } one:
                        var (number, value, adds) = (Of<string>("GameDataName"), Of<int>("Value"), one.Action == OwnTalkFlow.AddNumber);
                        _changes.Add(() => Numbers[number] = (adds ? Numbers.GetValueOrDefault(number) : 0) + value);
                        at = one.Next;
                        break;
                    case ActionEvent { Action: "EventTriggerIncreaseRupee" } one: Rupees += Of<int>("Value"); Did.Add($"rupees {Of<int>("Value")}"); at = one.Next; break;
                    case ActionEvent { Action: "EventCloseMessageDialog" or "EventOpenRupeeDisplay" or "EventCloseRupeeDisplay" } one: at = one.Next; break;
                    case ActionEvent one when GameFlow.MessageKey(one) is { } key:
                        string who = one.Parameters.FirstOrDefault(value => value.Name == "SpeakerActor")?.Value is string by ? $"{by}: " : chart.Actors[one.Actor].Name == OwnTalkFlow.Navi ? "Navi: " : "";
                        Did.Add(who + _lines.GetValueOrDefault(key, one.Name));
                        if (GameFlow.Choices(one.Parameters) > 0) _answer = answers.Length == 0 ? 0 : answers[_asked++ % answers.Length];
                        at = one.Next;
                        break;
                    case ActionEvent one: if (chart == _chart && !one.Name.StartsWith(Mod)) Did.Add(one.Name); at = one.Next; break;
                    case SubFlowEvent one:
                        if (made.Flows.FirstOrDefault(flow => flow.Name == one.Flowchart) is { } own) Run(own, own.EntryPoints[0].Event);
                        else { Assert.Equal(OwnTalkFlow.GiveFlow, one.Flowchart); Did.Add($"gives {Of<string>("ActorName")}"); Bag.Add(Of<string>("ActorName")); }
                        at = one.Next;
                        break;
                    case SwitchEvent asks:
                        int way = asks.Query switch
                        {
                            FlowPatching.FlagQuery => On.Contains(Of<string>("GameDataName")) ? 0 : 1,
                            "EventQueryIsGameDataInt" => Numbers.GetValueOrDefault(Of<string>("GameDataName")).CompareTo(Of<int>("Value")) + 1,
                            "EventQueryHasRuppe" => Rupees >= Of<int>("Value") ? 0 : 1,
                            "EventQueryIsExistInPouch" => Bag.Contains(Of<string>("Actor")) ? 0 : 1,
                            "EventQueryPlayerIsChild" => 0,
                            _ when asks.Query.StartsWith("EventQueryTalkChoice") => _answer,
                            _ => throw new InvalidOperationException(asks.Query),
                        };
                        at = asks.Cases.Single(one => one.Value == way).Next;
                        break;
                    default: throw new InvalidOperationException(chart.Events[at].GetType().Name);
                }
            }
        }
    }

    static readonly TalkSpot s_bye = new(TalkAt.Step, "Bye"), s_yes = new(TalkAt.Way, "Pick", 0), s_no = new(TalkAt.Way, "Pick", 1), s_start = new(TalkAt.Entry, "Talk");

    [Fact]
    public void AFileWithEveryKindOfChangeReadsBackTheSame()
    {
        var talk = Empty();
        Put(talk, new(TalkAt.Step, "No"), ConversationThen.Instead, Say("Simple"));
        Put(talk, s_bye, ConversationThen.Before, new TalkStep { Do = TalkDo.Ask, Text = "Well?", Answers = [new() { Text = "1", Steps = [new() { Do = TalkDo.Goto, At = "Ask" }] }, new() { Text = "2" }] });
        var some = Put(talk, s_no, ConversationThen.End, new TalkStep { Do = TalkDo.Rupees, Rupees = -5 }, new TalkStep { Do = TalkDo.Set, Flag = "Count", Number = 2, Add = true });
        some.Part!.When = new("A", false);
        Put(talk, s_start, ConversationThen.Before, new TalkStep { Do = TalkDo.If, Item = "Item_Nut", Then = [Say("has")], Else = [Say("not", "Somebody")] });
        talk.Say("Ask", "Mine?", [null, "Nope"]);
        talk.Change("Wait", "Frames", 60);
        talk.Change("Wait", "IsWaitEnd", false);
        talk.Over("Hello", new("Hello", "Talk/Test", "Hello", "Everywhere"));

        string text = talk.Write();
        var (read, problems) = Conversations.Read(Name, Encoding.UTF8.GetBytes(text));
        Assert.Empty(problems);
        Assert.Equal(text, new GameTalkEdit(read, step => GameTalkExport.Plain(Flow(), step)).Write());
        Assert.Equal("No", Assert.Single(read.Steps).Step); // (what fits the first form of the file stays in it)
        Assert.Equal([s_bye, s_no, s_start], read.Talks.Select(item => item.At));
        Assert.Equal(["Ask", "Bye", "Hello", "No", "Pick", "Wait"], read.Changed.Order());
        Assert.False(read.IsEmpty || read.IsPlain);
        Assert.Equal((new FlagValue("A", false), ConversationThen.End), (read.Talks[1].When, read.Talks[1].After));
        Assert.Equal([new FlowParameter("Frames", 60), new("IsWaitEnd", false)], read.Values[0].Values);

        // All given back is no file.
        foreach (var part in talk.Steps.ToList()) talk.Remove(part.Id);
        talk.Say("Ask", null, []);
        talk.Change("Wait", "Frames", null);
        talk.Change("Wait", "IsWaitEnd", null);
        talk.Over("Hello", null);
        Assert.True(talk.Edit().IsEmpty);
    }

    [Theory]
    [InlineData("""{"steps":[],"talks":{}}""", "\"talks\" is a list")]
    [InlineData("""{"steps":[],"talks":[{"step":"Bye","after":"later","steps":[]}]}""", "one of the \"talks\" is left out")]
    [InlineData("""{"steps":[],"talks":[{"step":"Bye","after":"before","steps":[{"do":"sing"}]}]}""", "one of the \"talks\" is left out")]
    [InlineData("""{"steps":[],"talks":[{"step":"Bye","entry":"Talk","after":"before","steps":[]}]}""", "one of the \"talks\" is left out")]
    [InlineData("""{"steps":[],"talks":[{"step":"Pick","answer":-1,"after":"before","steps":[]}]}""", "one of the \"talks\" is left out")]
    [InlineData("""{"steps":[],"here":[{"step":"Ask","answers":[1]}]}""", "one of \"here\" is left out")]
    [InlineData("""{"steps":[],"here":[{"step":"Ask","text":"a"},{"step":"Ask","text":"b"}]}""", "twice in \"here\"")]
    [InlineData("""{"steps":[],"values":[{"step":"Wait","set":{"Frames":[1]}}]}""", "one of the \"values\" is left out")]
    [InlineData("""{"steps":[],"values":[{"step":"Wait","set":{}}]}""", "one of the \"values\" is left out")]
    [InlineData("""{"steps":[],"more":[]}""", "it is not an object")]
    public void AFaultInTheFileIsSaidAndLeftOut(string text, string why)
    {
        var (read, problems) = Conversations.Read(Name, Encoding.UTF8.GetBytes(text));
        Assert.Contains(problems, problem => problem.Contains(why));
        Assert.Equal(why.StartsWith("twice") ? 1 : 0, read.Talks.Count + read.Here.Count + read.Values.Count);
    }

    [Fact]
    public void AnotherPartAtAPlaceThatCannotBeReadTakesTheWholePlaceAlong()
    {
        var (read, problems) = Conversations.Read(Name, """
            {"steps":[],"talks":[{"step":"Bye","when":{"flag":"A"},"after":"before","steps":[{"do":"sing"}]},{"step":"Bye","after":"before","steps":[{"do":"say","text":"a"}]},{"entry":"Talk","after":"before","steps":[{"do":"say","text":"b"}]}]}
            """u8.ToArray());
        Assert.Single(problems);
        Assert.Equal(s_start, Assert.Single(read.Talks).At);
    }

    [Fact]
    public void EachKindOfStepWorksAtEachKindOfPlace()
    {
        (TalkStep[] Steps, string Did)[] kinds =
        [
            ([Say("Line")], "Line"),
            ([Say("Line", "Tom")], "Speaker_Tom: Line"),
            ([new() { Do = TalkDo.Ask, Text = "Or?", Answers = [new() { Text = "x", Steps = [Say("X")] }, new() { Text = "y", Steps = [Say("Y")] }] }], "Or?; X"),
            ([new() { Do = TalkDo.Once, Then = [Say("New")], Else = [Say("Old")] }], "New"),
            ([new() { Do = TalkDo.If, Flag = "A", Then = [Say("On")], Else = [Say("Off")] }], "Off"),
            ([new() { Do = TalkDo.If, Flag = "Count", Number = 3, Than = TalkThan.Less, Then = [Say("Few")], Else = [Say("Many")] }], "Few"),
            ([new() { Do = TalkDo.If, Rupees = 10, Then = [Say("Rich")], Else = [Say("Poor")] }], "Poor"),
            ([new() { Do = TalkDo.If, Item = "Item_Nut", Then = [Say("Has")], Else = [Say("Has not")] }], "Has not"),
            ([new() { Do = TalkDo.If, Young = true, Then = [Say("Child")], Else = [Say("Grown")] }], "Child"),
            ([new() { Do = TalkDo.Set, Flag = "B" }, new() { Do = TalkDo.Set, Flag = "B", Off = true }], "B on; B off"),
            ([new() { Do = TalkDo.Set, Flag = "Count", Number = 2 }, new() { Do = TalkDo.Set, Flag = "Count", Number = 3, Add = true }, new() { Do = TalkDo.If, Flag = "Count", Number = 5, Then = [Say("Five")], Else = [] }], "Five"),
            ([new() { Do = TalkDo.Rupees, Rupees = 20 }], "rupees 20"),
            ([new() { Do = TalkDo.Give, Item = "Item_Nut" }], "gives Item_Nut"),
        ];
        foreach (var (steps, _) in kinds) Number(new OwnTalk { Steps = [.. steps] });
        foreach (var (at, until, rest) in new[] { (s_bye, "Hello; Ask; Story on; Wait; ", "Bye"), (s_yes, "Hello; Ask; ", "Story on; Wait; Bye"), (s_start, "", "Hello; Ask; Story on; Wait; Bye") })
            foreach (var (steps, did) in kinds)
                foreach (var after in Enum.GetValues<ConversationThen>())
                {
                    var talk = Empty();
                    Put(talk, at, after, [.. steps.Select(step => OwnTalk.StepOf(OwnTalk.Write(step))!)]);
                    var play = new Play(Chart(), Made(talk));
                    string meant = until + did + after switch { ConversationThen.Before => "; " + rest, ConversationThen.End => "", _ => rest.IndexOf("; ") is > 0 and var first ? rest[first..] : "" };
                    Assert.Equal(meant, play.Run());
                }
    }

    [Fact]
    public void SeveralPartsAtOnePlaceAreTriedInOrderAndAWayOfAChangedStepKeepsItsOwn()
    {
        var talk = Empty();
        Put(talk, s_bye, ConversationThen.Before, Say("With A")).Part!.When = new("A");
        Put(talk, s_bye, ConversationThen.End, Say("With B")).Part!.When = new("B");
        Put(talk, s_bye, ConversationThen.Instead, Say("Else"), new TalkStep { Do = TalkDo.Once, Then = [Say("first")], Else = [] });
        Put(talk, new(TalkAt.Step, "Pick"), ConversationThen.Before, new TalkStep { Do = TalkDo.Set, Flag = "Count", Number = 1, Add = true });
        Put(talk, s_no, ConversationThen.Before, Say("No way"));
        var play = new Play(Chart(), Made(talk), 1);
        Assert.Equal("Hello; Ask; No way; No; Wait; Else; first", play.Run());
        Assert.Equal("No; Wait; Else", play.Run("Later"));
        Assert.Equal(1, play.Numbers["Count"]);
        play.On.Add("B");
        Assert.Equal("Hello; Ask; No way; No; Wait; With B", play.Run());
        play.On.Add("A");
        Assert.Equal("Hello; Ask; No way; No; Wait; With A; Bye", play.Run());
    }

    [Fact]
    public void AnAnswerGoesElsewhereAndAnOwnQuestionIsAskedAgain()
    {
        var talk = Empty();
        Put(talk, s_yes, ConversationThen.Before, new TalkStep { Do = TalkDo.Goto, At = "No" });
        Assert.Equal("Hello; Ask; No; Wait; Bye", new Play(Chart(), Made(talk)).Run());

        // What goes back to a step before it is in a flow of the mod's own, with every way out of it.
        talk = Empty();
        Put(talk, s_start, ConversationThen.Before, new TalkStep { Id = 1, Do = TalkDo.Ask, Text = "Again?",
            Answers = [new() { Text = "Yes", Steps = [new() { Do = TalkDo.Goto, To = 1 }] }, new() { Text = "Bye", Steps = [new() { Do = TalkDo.Goto, At = "Bye" }] }, new() { Text = "End", Steps = [new() { Do = TalkDo.End }] }, new() { Text = "On" }] });
        var made = Made(talk);
        Assert.Single(made.Flows);
        foreach (var (last, did) in new[] { (1, "Bye"), (2, ""), (3, "Hello; Ask; Story on; Wait; Bye") })
            Assert.Equal(("Again?; Again?; " + did).TrimEnd(' ', ';'), new Play(Chart(), made, 0, last, 0).Run());
    }

    [Fact]
    public void AGamesQuestionAsksInOwnWordsOnlyThere()
    {
        var talk = Empty();
        talk.Say("Ask", "Mine?", [null, "Nope"]);
        talk.Change("Wait", "Frames", 90);
        var made = Made(talk);
        var (words, wait) = (Assert.IsType<SetValues>(made.Ops[0]), Assert.IsType<SetValues>(made.Ops[1]));
        Assert.Equal(["MessageId", "ChoiceLabel2"], words.Values.Select(value => value.Name));
        Assert.Equal(["Mine?", "Nope"], made.Lines.Select(line => line.Text));
        Assert.All(made.Lines, line => Assert.Equal("Talk/Test", line.File));
        Assert.Equal(made.Lines[1].Label, ((int)words.Values[1].Value).ToString("0000"));
        Assert.Equal(("Wait", 90), (wait.Event, wait.Values.Single().Value));
        Assert.Equal("Hello; Mine?; No; Wait; Bye", new Play(Chart(), made, 1).Run());
        // (and nobody else's is asked for: these two need no newer Longshot)
        Assert.DoesNotContain(made.Ops, op => op is not SetValues);

        Compile(Changed("Ask", talk => talk.Say("Ask", null, [null, null, "third"])), Flow(), out _, out var wrong);
        Assert.Contains("no answer 3", Assert.Single(wrong).Text);
        Compile(Changed("Wait", talk => talk.Change("Wait", "Frames", "long")), Flow(), out _, out wrong);
        Assert.Contains("of another kind", Assert.Single(wrong).Text);
        Compile(Changed("Count", talk => talk.Change("Count", "GameDataName", "Nobody")), Flow(), out _, out wrong);
        Assert.Contains("Nobody", Assert.Single(wrong).Text);
        // (a flag of the other kind is not one that fits)
        Compile(Changed("Count", talk => talk.Change("Count", "GameDataName", "Count")), Flow(), out _, out wrong);
        Assert.Single(wrong);

        static GameTalkEdit Changed(string _, Action<GameTalkEdit> change) { var talk = Empty(); change(talk); return talk; }
    }

    [Fact]
    public void WhereNobodySpeaksNaviOrANameDoes()
    {
        var talk = Empty(talks: false);
        Put(talk, new(TalkAt.Step, "Nod"), ConversationThen.Before, Say("Look!"), Say("Who is there?", "Tom"));
        Assert.Equal("Wait; Navi: Look!; Speaker_Tom: Who is there?; Nod", new Play(Chart(talks: false), Made(talk, Flow(talks: false))).Run());
    }

    [Fact]
    public void WhatTheGameDoesAndNowDoesNotIsSaid()
    {
        string[] Notes(TalkSpot at, ConversationThen after, params TalkStep[] steps)
        {
            var talk = Empty();
            Put(talk, at, after, steps);
            Compile(talk, Flow(), out var problems, out _);
            return [.. problems.Select(problem => problem.Text)];
        }
        Assert.Contains("misses what the game does on the way it leaves: Story turned on", Assert.Single(Notes(s_yes, ConversationThen.End, Say("x"))));
        Assert.Contains("Story turned on", Assert.Single(Notes(s_yes, ConversationThen.Instead, Say("x"))));
        Assert.Contains("Story turned on", Assert.Single(Notes(s_yes, ConversationThen.Before, new TalkStep { Do = TalkDo.Goto, At = "No" })));
        Assert.Empty(Notes(s_yes, ConversationThen.Before, Say("x")));
        Assert.Empty(Notes(s_no, ConversationThen.End, Say("x")));
        // A gift without a first time is given each time.
        Assert.Contains(Notes(s_bye, ConversationThen.Before, new TalkStep { Do = TalkDo.Give, Item = "Item_Nut" }), text => text.Contains("each time") || text.Contains("every time"));
        // The game reads the answer to its own question after this place.
        var asks = new TalkStep { Do = TalkDo.Ask, Text = "Or?", Answers = [new() { Text = "x" }, new() { Text = "y" }] };
        Assert.Contains(Notes(new(TalkAt.Step, "Pick"), ConversationThen.Before, asks), text => text.Contains("by then Link has answered your question"));
        Assert.Empty(Notes(new(TalkAt.Step, "Ask"), ConversationThen.Before, asks));
    }

    [Fact]
    public void WhatCannotBeIsSaidAtItsPlaceAndTheOthersAreMade()
    {
        var talk = Empty();
        Put(talk, new(TalkAt.Step, "Gone"), ConversationThen.Before, Say("x", "Tom"));
        Put(talk, new(TalkAt.Way, "Pick", 5), ConversationThen.Before, Say("x"));
        Put(talk, new(TalkAt.Entry, "Never"), ConversationThen.Before, Say("x"));
        Put(talk, new(TalkAt.Step, "Pick"), ConversationThen.Instead, Say("x", "Tom"));
        Put(talk, s_no, ConversationThen.Before, new TalkStep { Do = TalkDo.Goto, At = "Gone" });
        Put(talk, s_yes, ConversationThen.Before, new TalkStep { Do = TalkDo.Goto, At = "Pick" });
        Put(talk, s_bye, ConversationThen.Before, Say("made", "Tom"));
        var made = Compile(talk, Flow(), out var problems, out _);
        foreach (string why in new[] { "no step Gone", "Pick has no answer 6", "no entry point Never", "goes more than one way", "has no step Gone", "would hang" })
            Assert.Contains(problems, problem => problem.Stops && problem.Text.Contains(why));
        Assert.Equal("Hello; Ask; Story on; Wait; Speaker_Tom: made; Bye", new Play(Chart(), made).Run());
        var none = new GameFlow(Name, "x", Chart() with { EntryPoints = [] });
        Assert.Contains("entry point", none.CannotChange);
    }

    [Fact]
    public void APlaceForEachWayIsThereOnlyWhereMoreThanOneLeadsOn()
    {
        var flow = Flow();
        string? Tip(string step) => GameTalkPlaces.Before(flow, flow.Find(step))?.Tip;
        Assert.Equal("Add something of yours before this step", Tip("Ask"));
        Assert.Contains("however Link gets here: from Count, from No", Tip("Wait"));
        Assert.Contains("at the start of Later", Tip("No"));
        Assert.Null(GameTalkPlaces.Head(flow, s_yes, shown: true));
        Assert.Contains("only after this answer", GameTalkPlaces.Head(flow, s_no, shown: true)!.Tip);
        Assert.Contains("only after this answer", GameTalkPlaces.Head(flow, s_yes, shown: false)!.Tip);
        Assert.Null(GameTalkPlaces.Head(flow, s_start, shown: true));
    }

    [Fact]
    public void ACopyGoesBetweenBothKindsWithNumbersOfItsOwn()
    {
        var own = new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Once, Then = [Say("a")], Else = [Say("b")] }] };
        Number(own);
        var game = Empty();
        var place = Put(game, s_bye, ConversationThen.Before, Say("there"));
        var copy = OwnTalk.StepOf(OwnTalk.Write(own.Steps[0]))!;
        game.Insert(copy, place.Id, 0);
        Assert.Equal(["a", "b", "there"], game.All().Where(step => step.Do == TalkDo.Say).Select(step => step.Text).Order());
        Assert.Equal(game.All().Count(), game.All().Select(step => step.Id).Distinct().Count());
        var back = OwnTalk.StepOf(OwnTalk.Write(game.Find(copy.Id)!))!;
        own.Insert(back, 1);
        Assert.Equal(2, own.Steps.Count);
        Assert.Equal(own.All().Count(), own.All().Select(step => step.Id).Distinct().Count());
        // A copy of the whole for Undo has the same numbers, and what is done to it leaves the other alone.
        var held = (GameTalkEdit)game.Copy();
        Assert.Equal(game.All().Select(step => step.Id), held.All().Select(step => step.Id));
        held.Remove(copy.Id);
        Assert.NotNull(game.Find(copy.Id));
    }

    [Fact]
    public void TheValuesOfAStepHaveFieldsThatFitAndTakeWhatIsTyped()
    {
        FlowParameter[] held =
        [
            new("Frames", 45), new("IsWaitEnd", true), new("Speed", 1f), new("ASName", "Nod"), new("MessageId", "Talk/Test:Hello"), new("ChoiceNumber", 2), new("Who", new FlowActorReference("Npc_A", "")),
            new("Given", new FlowArgument("x")), new("Word", "abc"), new("Level", 3),
        ];
        var chart = Chart() with { Events = [new ActionEvent("One", -1, 1, "EventTest", held)], EntryPoints = [new("Talk", 0, [])] };
        var values = GameStepValues.Of(chart, 0).ToDictionary(value => value.Name);
        Assert.Equal([StepValueKind.Seconds, StepValueKind.YesNo, StepValueKind.Fraction, StepValueKind.Animation, StepValueKind.Fixed, StepValueKind.Fixed, StepValueKind.Fixed, StepValueKind.Fixed, StepValueKind.Text, StepValueKind.Whole],
            held.Select(value => values[value.Name].Kind));
        Assert.True(values["Frames"].Main && values["ASName"].Main && !values["IsWaitEnd"].Main);
        Assert.All(values.Values.Where(value => value.Kind == StepValueKind.Fixed), value => Assert.False(string.IsNullOrEmpty(value.Why)));
        Assert.Equal("1.5", GameStepValues.Seconds(45));
        Assert.Equal(60, GameStepValues.Typed(values["Frames"], "2", out _));
        Assert.Equal(45, GameStepValues.Typed(values["Frames"], "1,5", out _));
        Assert.Equal(0.25f, GameStepValues.Typed(values["Speed"], "0.25", out _));
        Assert.Equal(-4, GameStepValues.Typed(values["Level"], "-4", out _));
        Assert.Equal("Bow", GameStepValues.Typed(values["ASName"], " Bow ", out _));
        foreach (var (name, text) in new[] { ("Frames", "soon"), ("Speed", "NaN"), ("Level", "1.5") })
        {
            Assert.Null(GameStepValues.Typed(values[name], text, out string why));
            Assert.Contains("type a", why);
        }
        Assert.Equal(StepValueKind.Flag, GameStepValues.Of(Chart(), 3).First().Kind);
    }

    [Fact]
    public void AnExportHasThePatchItsTextsFlagsAndFlowAndSaysWhichLongshotItNeeds()
    {
        using var root = new TempFolder("forge-game-talk");
        string project = Path.Combine(root.Path, "project"), dump = SyntheticDump.Write(Path.Combine(root.Path, "dump"));
        Directory.CreateDirectory(project);
        SyntheticTalks.Add(dump);
        void Game(string path, byte[] data)
        {
            string file = Path.Combine(DumpFolder.Open(dump).Romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        Game($"Event/EventFlow/{Name}.bfevfl", SyntheticEventFlow.Write(new EventFile(Name, [Chart()], [])));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Ask", "Game words"u8.ToArray()), ("0001", "Game yes"u8.ToArray()), ("0002", "Game no"u8.ToArray())]),
            [OwnEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([("Npc_Test_Name", "x"u8.ToArray())]),
        }));
        ProjectFlags.Put(project, new ProjectFlag("A"));
        ProjectFlags.Put(project, new ProjectFlag("Count", Number: true));
        ModOverlay.Result Export(GameTalkEdit talk)
        {
            File.WriteAllText(Made(Conversations.File(project, Name)), talk.Write());
            var mod = ModOverlay.Collect(DumpFolder.Open(dump), project, LongshotManifest.Toml, Mod);
            foreach (var (path, data) in mod.Files.Where(file => file.Path.StartsWith("patches/")))
            {
                var seen = PatchCheck.Check(DumpFolder.Open(dump), data);
                Assert.True(seen.Refused.Count == 0 && seen.Warnings.Count == 0, $"{path}: {string.Join(" ", seen.Refused.Concat(seen.Warnings))}");
            }
            return mod;
        }
        static string Made(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); return file; }
        static string Of(ModOverlay.Result mod, string path) => Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == path).Data);

        // Other words and values alone work in every Longshot that patches flows.
        var talk = Empty();
        talk.Say("Ask", "Mine?", ["Yes, mine", null]);
        talk.Change("Wait", "Frames", 90);
        var simple = Export(talk);
        Assert.Empty(simple.Warnings);
        Assert.Empty(LongshotNeeds.Of(simple.Files).Features);
        Assert.Contains("Mine?", Of(simple, $"patches/forge-talk-text/USen/{Name}/Talk.Test.json"));
        Assert.DoesNotContain("Game words", string.Concat(simple.Files.Where(file => file.Path.StartsWith("patches/")).Select(file => Encoding.UTF8.GetString(file.Data))));

        Put(talk, s_bye, ConversationThen.Before, new TalkStep { Do = TalkDo.Once, Then = [Say("New", "Tom"), new() { Do = TalkDo.Set, Flag = "Count", Number = 1, Add = true }], Else = [] });
        var called = Export(talk);
        Assert.Equal(["content.patch.flowCalls"], LongshotNeeds.Of(called.Files).Features);
        Assert.Contains(called.Files, file => file.Path.StartsWith("patches/forge-talk-own/speakers"));
        // (the first time is remembered with the save, by the script that does so for every conversation)
        Assert.Contains(called.Files, file => file.Path.StartsWith("src/") && Encoding.UTF8.GetString(file.Data).Contains("_F"));

        Put(talk, s_yes, ConversationThen.Before, new TalkStep { Id = 40, Do = TalkDo.Ask, Text = "Again?", Answers = [new() { Text = "Yes", Steps = [new() { Id = 41, Do = TalkDo.Goto, To = 40 }] }, new() { Text = "No" }] });
        var all = Export(talk);
        Assert.Contains("content.patch.flowCase", LongshotNeeds.Of(all.Files).Features);
        Assert.Single(all.Files, file => file.Path.StartsWith("romfs/Event/EventFlow/ForgeTalk_"));
        var (edit, _) = Conversations.Read(project, Name);
        var shown = DialogEditing.Exported(DumpFolder.Open(dump), project, Flow(), edit)!.Value;
        static IEnumerable<string> Titles(IEnumerable<DialogCard> cards) => cards.SelectMany(card => Titles(card.Hidden.Concat(card.Lanes.SelectMany(lane => lane.Cards))).Prepend(card.Title));
        Assert.Contains("Your steps that can come again", Titles(DialogCards.Build(shown.Flow, "Talk", key => key, new ConversationEdit(Name, []))));

        // What is wrong is said with the file and the place, and the rest is exported.
        Put(talk, s_no, ConversationThen.Before, new TalkStep { Do = TalkDo.Goto, At = "Gone" });
        File.WriteAllText(Conversations.File(project, Name), talk.Write());
        var warned = ModOverlay.Collect(DumpFolder.Open(dump), project, LongshotManifest.Toml, Mod);
        Assert.Contains(warned.Warnings, line => line.Contains($"{Name}.edit.json") && line.Contains("at answer 2 of Pick") && line.Contains("Gone"));
        Assert.Contains(warned.Files, file => file.Path == $"patches/forge-talk/{Name}.json");
    }

    [Fact]
    public void AQuestsNewNameIsFollowedAndTheFileSaysWhatIsInIt()
    {
        using var root = new TempFolder("forge-game-talk");
        string project = root.Path;
        Directory.CreateDirectory(Path.GetDirectoryName(Conversations.File(project, Name))!);
        var talk = Empty();
        Put(talk, s_yes, ConversationThen.Before, new TalkStep { Do = TalkDo.If, Quest = "Errand", When = QuestWhen.Done, Then = [new() { Do = TalkDo.Quest, Quest = "Errand", Step = OwnQuests.Done }], Else = [] });
        talk.Say("Ask", "Mine?", []);
        talk.Change("Wait", "Frames", 90);
        File.WriteAllText(Conversations.File(project, Name), talk.Write());
        Assert.Equal([Conversations.Shown(Name)], OwnQuestUsers.Of(project, "Errand"));
        string said = string.Join(" ", ModFileSummary.Of(project, ModFiles.Of(Conversations.Shown(Name))!, null).Lines);
        Assert.Contains("steps of yours at 1 place, 1 text of your own, 1 step of the game's with other values", said);

        // (the file has its new name already when this is told)
        OwnQuests.Save(project, "Favour", new OwnQuest());
        Assert.Contains(Conversations.Shown(Name), string.Join(" ", ModFileChanges.Moved(project, [("mod/quests/Errand.json", "mod/quests/Favour.json")], null).Done));
        Assert.Empty(OwnQuestUsers.Of(project, "Errand"));
        Assert.Equal([Conversations.Shown(Name)], OwnQuestUsers.Of(project, "Favour"));
    }

    [Theory]
    [InlineData("""{"op":"switch","id":"A","actor":"GameSystemActor","query":"Q"}""", "needs \"cases\"")]
    [InlineData("""{"op":"case","id":"A","switch":"Pick","answer":0,"to":"Bye","like":1}""", "one of them")]
    [InlineData("""{"op":"case","id":"A","switch":"Pick","answer":0,"then":"Bye"}""", "then")]
    [InlineData("""{"op":"jump","id":"A"}""", "is action, branch, params, switch")]
    [InlineData("""{"op":"case","id":"A","switch":"Gone","answer":0,"to":"Bye"}""", "no event Gone")]
    [InlineData("""{"op":"entry","id":"A","entry":"Talk","to":"@Nowhere"}""", "no event @Nowhere")]
    [InlineData("""{"op":"subflow","id":"A","flowchart":"X","entry":"Y","next":"@Talk"}""", null)]
    [InlineData("""{"op":"params","event":"Wait","set":{"Frames":9}}""", null)]
    public void AFlowPatchOfTheAuthorsIsLookedOver(string op, string? said)
    {
        using var root = new TempFolder("forge-game-talk");
        string dump = SyntheticDump.Write(Path.Combine(root.Path, "dump"));
        SyntheticTalks.Add(dump);
        File.WriteAllBytes(Path.Combine(DumpFolder.Open(dump).Romfs, $"Event/EventFlow/{Name}.bfevfl"), SyntheticEventFlow.Write(new EventFile(Name, [Chart()], [])));
        var seen = PatchCheck.Check(DumpFolder.Open(dump), Encoding.UTF8.GetBytes($$"""{"target":"Event/EventFlow/{{Name}}.bfevfl","flow":[{{op}}]}"""));
        var all = seen.Refused.Concat(seen.Warnings).ToList();
        if (said is null) Assert.Empty(all);
        else Assert.Contains(said, Assert.Single(all));
    }

    [Fact]
    public void AnyMixOfStepsDoesWhatItsCardsSay()
    {
        // The patched flow is walked and held against what the cards mean, over random steps at random places.
        var random = new Random(20270101);
        TalkSpot[] spots = [s_bye, s_yes, s_no, s_start, new(TalkAt.Entry, "Later"), new(TalkAt.Step, "Hello"), new(TalkAt.Step, "Ask"), new(TalkAt.Step, "Pick"), new(TalkAt.Step, "No"), new(TalkAt.Step, "Count"), new(TalkAt.Step, "Wait")];
        string[] game = ["Hello", "Ask", "Count", "No", "Wait", "Bye"];
        int made = 0;
        for (int round = 0; round < 1500; round++)
        {
            var talk = Empty();
            int said = 0;
            foreach (var at in spots.Where(_ => random.Next(4) == 0))
                for (int i = random.Next(2); i >= 0; i--)
                {
                    var after = (ConversationThen)random.Next(3);
                    if (at.Name == "Pick" && at.Kind == TalkAt.Step && after == ConversationThen.Instead) after = ConversationThen.Before;
                    var part = Put(talk, at, after, [.. Some(2)]);
                    if (i > 0 || random.Next(2) == 0) part.Part!.When = new(Flag(), random.Next(2) == 0);
                }
            // (the game itself turns Story on, just before one of the places)
            string Flag() => random.Next(3) switch { 0 => "A", 1 => "B", _ => "Story" };
            List<TalkStep> Some(int deep)
            {
                var steps = new List<TalkStep>();
                for (int i = random.Next(3); i >= 0; i--)
                    steps.Add(random.Next(deep > 0 ? 7 : 4) switch
                    {
                        0 or 1 => Say($"line {said++}"),
                        2 => new() { Do = TalkDo.Set, Flag = random.Next(2) == 0 ? "A" : "B", Off = random.Next(2) == 0 },
                        3 => new() { Do = TalkDo.Set, Flag = "Count", Number = random.Next(1, 3), Add = random.Next(2) == 0 },
                        4 => new() { Do = TalkDo.If, Flag = Flag(), Then = Some(deep - 1), Else = Some(deep - 1) },
                        5 => new() { Do = TalkDo.If, Flag = "Count", Number = random.Next(3), Than = (TalkThan)random.Next(3), Then = Some(deep - 1), Else = Some(deep - 1) },
                        _ => new() { Do = TalkDo.Ask, Text = $"ask {said++}", Answers = [new() { Text = "1", Steps = Some(deep - 1) }, new() { Text = "2", Steps = Some(deep - 1) }] },
                    });
                if (random.Next(5) == 0) steps.Add(random.Next(3) == 0 ? new() { Do = TalkDo.End } : new() { Do = TalkDo.Goto, At = game[random.Next(game.Length)] });
                return steps;
            }
            var compiled = Compile(talk, Flow(), out var problems, out _);
            if (problems.Any(problem => problem.Stops)) continue;
            made++;
            int[] answers = [random.Next(2), random.Next(2), random.Next(2)];
            foreach (string entry in new[] { "Talk", "Later" })
                foreach (string[] on in new[] { new string[0], ["A"], ["B"], ["A", "B"] })
                {
                    var play = new Play(Chart(), compiled, answers);
                    play.On.UnionWith(on);
                    string meant = new Meaning(talk, answers, on).Run(entry), ran = play.Run(entry);
                    Assert.True(meant == ran, $"round {round}, {entry}, [{string.Join(",", on)}]\nmeant {meant}\nran   {ran}\n{talk.Write()}");
                }
        }
        Assert.True(made > 300, $"only {made} could be made");
    }

    /// <summary>In the frame of a change the game still answers with the old value: a count asked for at once was one behind in the game.</summary>
    [Fact]
    public void WhatWasJustChangedIsAskedForAFrameLater()
    {
        static int Pauses(CompiledGameTalk made) => made.Ops.OfType<AddAction>().Count(op => (op.Actor, op.Action) == ("GameSystemActor", "EventWait") && op.Parameters.SequenceEqual([new("Frames", 1), new("IsWaitEnd", true)]));
        TalkStep[] Counts() => [new() { Do = TalkDo.Set, Flag = "Count", Number = 1, Add = true }, new() { Do = TalkDo.If, Flag = "Count", Number = 3, Than = TalkThan.Less, Then = [Say("Few")], Else = [Say("Many")] }];
        var talk = Empty();
        Put(talk, s_start, ConversationThen.End, Counts());
        var play = new Play(Chart(), Made(talk));
        Assert.Equal(["Few", "Few", "Many"], new[] { play.Run(), play.Run(), play.Run() });

        // What the game changes just before the place, asked for by the place itself and by a step, and in the first form of the file.
        var wait = new TalkSpot(TalkAt.Step, "Wait");
        foreach (bool place in new[] { true, false })
        {
            talk = Empty();
            var part = Put(talk, wait, ConversationThen.Before, place ? Say("On", "Tom") : new TalkStep { Do = TalkDo.If, Flag = "Story", Then = [Say("On")], Else = [Say("Off")] });
            if (place) part.Part!.When = new("Story");
            Assert.Equal("Hello; Ask; Story on; On; Wait; Bye", new Play(Chart(), Made(talk), 0).Run().Replace("Speaker_Tom: ", ""));
            Assert.Equal(1, Pauses(Made(talk)));
        }
        talk = Empty();
        Put(talk, wait, ConversationThen.Before, Say("On")).Part!.When = new("Story");
        Assert.Single(talk.Edit().Steps);
        Assert.Equal("Hello; Ask; Story on; On; Wait; Bye", new Play(Chart(), Made(talk), 0).Run());

        // A question of the game's in own words is read before anything waits, as where the game itself changes a flag there.
        talk = Empty();
        Put(talk, new(TalkAt.Step, "Ask"), ConversationThen.Instead, Say("Well?"), new TalkStep { Do = TalkDo.Set, Flag = "Count", Number = 2 });
        Assert.Equal(0, Pauses(Made(talk)));
        Put(talk, s_yes, ConversationThen.Before, new TalkStep { Do = TalkDo.If, Flag = "Count", Number = 2, Then = [Say("Two")], Else = [Say("Not")] });
        Assert.Equal("Hello; Well?; Two; Story on; Wait; Bye", new Play(Chart(), Made(talk), 0).Run());
    }

    /// <summary>What the cards mean: at each place the first part whose flag fits happens, and then what it says comes after.</summary>
    sealed class Meaning(GameTalkEdit talk, int[] answers, string[] on)
    {
        readonly Flowchart _chart = Chart();
        readonly HashSet<string> _on = [.. on];
        readonly List<string> _did = [];
        int _asked, _answer, _count;

        public string Run(string entry)
        {
            string? at = Place(new(TalkAt.Entry, entry), _chart.EntryPoints.Single(point => point.Name == entry).Event);
            while (at is not null && _did.Count <= Long)
            {
                // ("=" for the step itself, past what is before it)
                bool itself = at[0] == '=';
                int step = Array.FindIndex(_chart.Events.ToArray(), item => item.Name == at.TrimStart('='));
                if (!itself && Place(new(TalkAt.Step, at), step) is var to && to != "=" + at) { at = to; continue; }
                at = Step(step);
            }
            return string.Join("; ", _did.Take(Long));
        }

        string? NameOf(int at) => at < 0 ? null : _chart.Events[at].Name;

        /// <summary>What happens at a place, and where it goes on.</summary>
        string? Place(TalkSpot spot, int target)
        {
            string? here = spot.Kind == TalkAt.Step ? "=" + spot.Name : NameOf(target);
            if (talk.At(spot).FirstOrDefault(part => part.Part!.When is not { } when || _on.Contains(when.Flag) == when.On) is not { } part) return here;
            // (a line alone in place of a question asks it in its words)
            if (GameTalkCheck.AsksAgain(Flow(), part)) _answer = answers[_asked++ % answers.Length];
            if (Steps(part.Then!) is { } out_) return out_.Length == 0 ? null : spot.Kind == TalkAt.Step && out_ == spot.Name ? "=" + out_ : out_;
            return part.Part!.After switch { ConversationThen.Before => here, ConversationThen.Instead => NameOf(GameTalkCheck.Following(Flow(), target)), _ => null };
        }

        /// <summary>Null: it goes on behind them. Empty: it ends. Else a step of the game's.</summary>
        string? Steps(List<TalkStep> steps)
        {
            foreach (var step in steps)
            {
                List<TalkStep>? way = null;
                switch (step.Do)
                {
                    case TalkDo.Say: _did.Add(step.Text!); break;
                    case TalkDo.Set when step.Number is { } number: _count = step.Add ? _count + number : number; break;
                    case TalkDo.Set: if (step.Off) _on.Remove(step.Flag!); else _on.Add(step.Flag!); _did.Add($"{step.Flag} {(step.Off ? "off" : "on")}"); break;
                    case TalkDo.If when step.Number is { } number: way = step.Than switch { TalkThan.Less => _count < number, TalkThan.More => _count > number, _ => _count == number } ? step.Then : step.Else; break;
                    case TalkDo.If: way = _on.Contains(step.Flag!) ? step.Then : step.Else; break;
                    case TalkDo.Ask: _did.Add(step.Text!); _answer = answers[_asked++ % answers.Length]; way = step.Answers![_answer].Steps; break;
                    case TalkDo.End: return "";
                    case TalkDo.Goto: return step.At;
                }
                if (way is not null && Steps(way) is { } to) return to;
            }
            return null;
        }

        string? Step(int at)
        {
            switch (_chart.Events[at])
            {
                case ActionEvent { Action: GameFlow.SetFlag } one: _on.Add("Story"); _did.Add("Story on"); return NameOf(one.Next);
                case ActionEvent one:
                    _did.Add(one.Name);
                    if (GameFlow.Choices(one.Parameters) > 0) _answer = answers[_asked++ % answers.Length];
                    return NameOf(one.Next);
                case SwitchEvent asks: return Place(new(TalkAt.Way, asks.Name, _answer), asks.Cases.Single(way => way.Value == _answer).Next);
                default: throw new InvalidOperationException();
            }
        }
    }
}
