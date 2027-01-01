using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What the flow of an own conversation is made with, besides its steps.</summary>
/// <param name="Key">What names its flags and texts (<see cref="OwnTalks.Key"/>).</param>
/// <param name="ByItself">It is the one a script starts, with nobody who was talked to. Otherwise a character has it.</param>
/// <param name="Begins">The dump has the game's way to begin such an event.</param>
/// <param name="Gives">The dump has the game's way to give an item.</param>
/// <param name="Talk">The settings of the game's talk step that takes any speaker.</param>
/// <param name="SpeakerOf">The actor for a speaker's name.</param>
public sealed record OwnTalkMake(string Key, bool ByItself, bool Begins, bool Gives, IReadOnlyList<FlowParameter> Talk, Func<string, string> SpeakerOf)
{
    /// <summary>The name in the game of what Link holds up as a step gives him an item (<see cref="GearHeld.Handed"/>).</summary>
    public Func<string, string> ItemOf { get; init; } = item => item;

    /// <summary>The same where it is looked for in Link's bag, and not handed to him.</summary>
    public Func<string, string> BagOf { get; init; } = item => item;

    /// <summary>The mod's quests, by their ids.</summary>
    public IReadOnlyDictionary<string, TalkQuest> Quests { get; init; } = new Dictionary<string, TalkQuest>();

    /// <summary>What changes a flag is followed by a pause, so that the steps after it find the new value (<see cref="FlagPause"/>).</summary>
    public bool Pauses { get; init; } = true;

    /// <summary>For steps put into a conversation of the game's: how whoever speaks there does it.</summary>
    public TalkInside? Inside { get; init; }
}

/// <param name="Line">The talk step a line copies that names nobody.</param>
/// <param name="Balloon">The text balloon step to copy, or null where there can be none.</param>
/// <param name="Partner">The conversation has the character Link talks to, who can hand him something.</param>
public sealed record TalkInside(TalkVoice Line, TalkVoice? Balloon, bool Partner);

/// <summary>A step of a flow that says something, to copy.</summary>
public sealed record TalkVoice(string Actor, string Action, IReadOnlyList<FlowParameter> Parameters);

/// <summary>
/// The event flow of an own conversation: a file of the mod's own, made of the steps the game's own conversations have
/// (<c>docs/formats/event-flows.md</c>, "A conversation written from nothing"). A character's and the one a script starts
/// are two files, because an event waits for every actor it names, and the second has nobody who was talked to.
/// </summary>
public static class OwnTalkFlow
{
    /// <summary>The character Link talks to, whoever that is.</summary>
    public const string Partner = "Npc_EventStarter";

    /// <summary>The game's own way to begin a talk: the two turn to each other. The numbers are what most of its talks give it.</summary>
    public const string BeginTalk = "InitTalk";

    /// <summary>The game's own way to give an item: it goes into the bag, and Link holds it up with its text.</summary>
    public const string GiveFlow = "Dm_SY_GetInEvent", GiveByCharacter = "GetInEvent_NotTurn", GiveByNobody = "GetInEvent_NotTurn_NotNpc";

    /// <summary>What the state flag holds besides 0, which it has until the conversation first runs. From <see cref="Plays"/> on, it is over and a cutscene follows.</summary>
    public const int Running = 1, Over = 2, Plays = 3;

    /// <summary>Who tells a conversation the hour, and the question, with the game's own spelling of its second value. Its answer 0 is "in between".</summary>
    public const string ClockActor = "EventWorldManagerController", ClockQuery = "EventQueryIsCurrentTimeInSpecifiedTimeRange", ClockFrom = "StartTime", ClockUntil = "EndTme";

    /// <summary>What looks into Link's bag and purse, with 0 for "has it", and what shows the purse.</summary>
    public const string PouchActor = "PouchSystemActor", ScreenActor = "UISystemActor";

    /// <summary>The step that says a line, and the name of Navi, who can do it in any conversation.</summary>
    public const string SaysLine = "EventTalk", Navi = "Npc_Navi";

    /// <summary>What moves the game's quests, and its answer to which step one is at: 0 when it is at the one asked for.</summary>
    public const string QuestActor = "ChallengeSystemActor", MoveQuest = "EventExecuteProgressChallengeStep", StepQuery = "EventQueryIsGameDataEnum";

    /// <summary>The game's steps that set a number, and that add to one.</summary>
    public const string SetNumber = "EventTriggerSetGameDataInt", AddNumber = "EventTriggerAddOrSubGameDataInt";

    public const string Entry = "Talk";

    public static string MessageFile(string key) => "EventFlowMsg/" + key;
    public static string StateFlag(string key) => key + "_At";
    public static string GoFlag(string key) => key + "_Go";
    /// <summary>The flag that says that a "first time" was.</summary>
    public static string OnceFlag(string key, TalkStep step) => $"{key}_F{step.Id}";
    public static string FlowName(string key, bool byItself) => byItself ? key + "_S" : key;

    /// <summary>The cutscenes a conversation can end with, in the order of the numbers its state flag has for them.</summary>
    public static List<string> Scenes(OwnTalk talk)
    {
        var graph = new OwnTalkGraph(talk);
        return [.. talk.All().Where(step => step.Do == TalkDo.Cutscene && graph.Reached.Contains(step.Id)).Select(step => (step.Cutscene ?? "").Trim())
            .Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The number of an answer's text in the message file: the game's question names an answer by a number of four digits.</summary>
    static int AnswerLabel(TalkStep step, int answer) => step.Id * 10 + answer + 1;

    /// <summary>The highest step number whose answers have such a number. (No conversation comes near it.)</summary>
    public const int MostSteps = 998;

    /// <summary>Every text of a conversation, by its label. A text that cannot be written is said by <see cref="OwnTalkCheck"/> first.</summary>
    public static List<ConversationLine> Texts(OwnTalk talk, string key) => Texts(talk.Steps, MessageFile(key));

    public static List<ConversationLine> Texts(List<TalkStep> steps, string file)
    {
        var lines = new List<ConversationLine>();
        void Add(string label, string text) => lines.Add(new ConversationLine(label, file, ConversationExport.Line(text, out _, out _) ?? "..."));
        foreach (var step in OwnTalk.Every(steps).Where(step => step.Do is TalkDo.Say or TalkDo.Ask or TalkDo.Balloon))
        {
            Add(LineLabel(step), OwnTalkCheck.Wrapped(step.Text ?? ""));
            for (int i = 0; step.Do == TalkDo.Ask && i < step.Answers!.Count; i++) Add(AnswerLabel(step, i).ToString("0000"), step.Answers[i].Text.Trim());
        }
        return lines;
    }

    internal static string LineLabel(TalkStep step) => $"Talk_{step.Id:000}";

    /// <summary>The flow. The conversation is one <see cref="OwnTalkCheck"/> finds nothing wrong with.</summary>
    public static Flowchart Write(OwnTalk talk, OwnTalkMake make) => Write(talk, make, new OwnTalkGraph(talk));

    /// <summary>
    /// The same for steps put into a conversation of the game's (<see cref="OwnTalkMake.Inside"/>). Where they go on into it,
    /// a step leads to <see cref="Out"/> of the way out's number, and so does the entry point when they are nothing but that.
    /// </summary>
    public static Flowchart Write(List<TalkStep> steps, OwnTalkMake make, OwnTalkGraph graph) => Write(new OwnTalk { Steps = steps }, make, graph);

    /// <summary>What stands in such a flow for the place outside that a way out leads to. A way that just ends is -1.</summary>
    public static int Out(int exit) => exit - 2;

    static Flowchart Write(OwnTalk talk, OwnTalkMake make, OwnTalkGraph graph)
    {
        bool inside = make.Inside is not null;
        var steps = talk.All().Where(step => graph.Reached.Contains(step.Id)).ToList();
        var by = steps.ToDictionary(step => step.Id);
        var scenes = inside ? [] : Scenes(talk);
        var events = new List<FlowEvent>();
        var actors = new List<(string Name, List<string> Actions, List<string> Queries)>();
        // What a step leads to is known by the steps' numbers first, and by the events' places once all are there.
        var starts = new Dictionary<int, int>();
        var links = new List<Action>();

        int Actor(string name, string action = "", string query = "")
        {
            int at = actors.FindIndex(item => item.Name == name);
            if (at < 0) { actors.Add((name, [], [])); at = actors.Count - 1; }
            if (action.Length > 0 && !actors[at].Actions.Contains(action)) actors[at].Actions.Add(action);
            if (query.Length > 0 && !actors[at].Queries.Contains(query)) actors[at].Queries.Add(query);
            return at;
        }
        string Name() => $"Event{events.Count}";
        int Do(string actor, string action, params FlowParameter[] parameters)
        {
            events.Add(new ActionEvent(Name(), -1, Actor(actor, action), action, parameters));
            return events.Count - 1;
        }
        int Call(string flow, string entry, params FlowParameter[] parameters)
        {
            events.Add(new SubFlowEvent(Name(), -1, flow, entry, parameters));
            return events.Count - 1;
        }
        int Set(string flag, bool on) => Do(FlowPatching.FlagActor, GameFlow.SetFlag, new("GameDataName", flag), new("Value", on), new("Index", -1));
        int State(int value) => Do(FlowPatching.FlagActor, SetNumber, new("GameDataName", StateFlag(make.Key)), new("Value", value), new("Index", -1));
        int Is(string flag) => Asks(FlowPatching.FlagActor, FlowPatching.FlagQuery, new("Index", -1), new("GameDataName", flag));
        int Asks(string actor, string query, params FlowParameter[] parameters)
        {
            events.Add(new SwitchEvent(Name(), Actor(actor, query: query), query, parameters, []));
            return events.Count - 1;
        }
        // (a step that ends leads nowhere)
        void Then(int at, int next) => events[at] = events[at] switch
        {
            ActionEvent one => one with { Next = next }, SubFlowEvent one => one with { Next = next }, var other => other,
        };
        void ToStep(int at, int step) => links.Add(() => Then(at, starts[step]));
        // What a step changed can be asked for a frame later.
        int Paused(int at)
        {
            if (!make.Pauses) return at;
            var (actor, action, values) = FlagPause.Step;
            int pause = Do(actor, action, values);
            Then(at, pause);
            return pause;
        }
        // Asks a quest for its step, one after the other, as the game can only ask whether it is at one. Leads to one place when it
        // is at one of the steps, and to another when it is not. The places are asked for once all steps have theirs.
        int AtOneOf(TalkQuest quest, Func<int, bool> wanted, Func<int> yes, Func<int> no)
        {
            string[] names = [OwnQuests.NotReady, OwnQuests.Ready, .. quest.Steps, OwnQuests.Complete];
            var among = names.Where((_, i) => wanted(i)).ToList();
            var others = names.Except(among).ToList();
            bool turned = others.Count < among.Count;
            var asked = turned ? others : among;
            int first = events.Count;
            foreach (string name in asked)
                events.Add(new SwitchEvent(Name(), Actor(FlowPatching.FlagActor, query: StepQuery), StepQuery,
                    [new("GameDataName", OwnQuests.StepFlag(quest.Key)), new("Index", -1), new("Value", name)], []));
            links.Add(() =>
            {
                for (int i = 0; i < asked.Count; i++)
                    events[first + i] = (SwitchEvent)events[first + i] with
                    {
                        Cases = [new SwitchCase(0, turned ? no() : yes()), new SwitchCase(1, i + 1 < asked.Count ? first + i + 1 : turned ? yes() : no())],
                    };
            });
            return first;
        }
        // (the first two are the game's own steps of a quest that has not begun)
        int PlaceOf(TalkQuest quest, string? step) => step is null ? quest.Steps.Count + 2 : quest.Steps.ToList().IndexOf(step) + 2;
        void Split(int at, params int[] ways) => links.Add(() => events[at] = (SwitchEvent)events[at] with
        {
            Cases = [.. ways.Select((step, i) => new SwitchCase((uint)i, starts[step]))],
        });

        int Say(TalkStep step)
        {
            var answers = step.Do == TalkDo.Ask ? step.Answers! : [];
            string who = step.Speaker?.Trim() is { Length: > 0 } named ? named : make.ByItself && !inside ? talk.Speaker?.Trim() ?? "" : "";
            string message = $"{MessageFile(make.Key)}:{LineLabel(step)}";
            object? Own(string name) => name switch
            {
                "MessageId" or "MessageID" => message,
                "ChoiceNumber" => answers.Count,
                "ChoiceLabel1" or "ChoiceLabel2" or "ChoiceLabel3" or "ChoiceLabel4" => name[^1] - '1' is var i && i < answers.Count ? AnswerLabel(step, i) : 0,
                "ChoiceDefaultNo" => 0,
                // (the last answer is the one for the button that goes back)
                "ChoiceCancelNo" => Math.Max(0, answers.Count - 1),
                _ => null,
            };
            if (who.Length == 0 && make.Inside is { Line: var voice })
                return Do(voice.Actor, voice.Action, [.. voice.Parameters.Select(parameter => new FlowParameter(parameter.Name, Own(parameter.Name) ?? Plain(parameter))),
                    .. answers.Count == 0 ? [] : PartnerTalk.Where(asks => asks.Name.StartsWith("Choice", StringComparison.Ordinal) && voice.Parameters.All(had => had.Name != asks.Name))
                        .Select(asks => new FlowParameter(asks.Name, Own(asks.Name) ?? asks.Value))]);
            if (who.Length == 0 && !make.ByItself)
                return Do(Partner, SaysLine, [.. PartnerTalk.Select(parameter => new FlowParameter(parameter.Name, Own(parameter.Name) ?? parameter.Value))]);
            string speaker = make.SpeakerOf(who);
            return Do(OwnEvents.TalkActor, OwnEvents.Talk, [.. make.Talk.Select(parameter =>
                new FlowParameter(parameter.Name, parameter.Name == "SpeakerActor" ? speaker : Own(parameter.Name) ?? parameter.Value))]);
        }

        // First what every conversation begins with.
        int entry = -1, last = -1;
        if (inside) foreach (int exit in graph.Exits.Keys.Append(0)) starts[exit] = Out(exit);
        else if (make.ByItself)
        {
            // More than one actor of a map can ask for it. Only the first finds the flag on.
            entry = Is(GoFlag(make.Key));
            last = Set(GoFlag(make.Key), false);
            int first = last;
            links.Add(() => events[entry] = (SwitchEvent)events[entry] with { Cases = [new SwitchCase(0, first), new SwitchCase(1, -1)] });
            int state = State(Running);
            Then(last, state);
            last = state;
            if (make.Begins)
            {
                Actor(CutsceneCues.LinkActor);
                int call = Call(CutsceneEvents.BeginFlow, CutsceneEvents.BeginEntry);
                Then(last, call);
                last = call;
            }
        }
        else
        {
            entry = last = State(Running);
            Actor(Partner);
            if (make.Begins)
            {
                last = Call(BeginTalk, BeginTalk, new("Arg_Turn", 4), new("Arg_Greeting", 4));
                Then(entry, last);
            }
        }
        if (!inside) ToStep(last, graph.Start);

        foreach (var step in steps)
        {
            int at;
            switch (step.Do)
            {
                case TalkDo.Say:
                    ToStep(at = Say(step), graph.After(step));
                    break;
                case TalkDo.Ask:
                    at = Say(step);
                    int answer = Asks(OwnEvents.TalkActor, $"EventQueryTalkChoice{step.Answers!.Count}");
                    Then(at, answer);
                    Split(answer, [.. step.Answers.Select((_, i) => graph.Lane(step, i))]);
                    break;
                case TalkDo.If when step.Quest is not null:
                    var seen = make.Quests[step.Quest];
                    int place = PlaceOf(seen, step.Step), its = graph.Lane(step, 0), isNot = graph.Lane(step, 1);
                    at = AtOneOf(seen, i => step.When switch
                    {
                        QuestWhen.NotStarted => i < 2, QuestWhen.Done => i == seen.Steps.Count + 2,
                        QuestWhen.Before => i < place, QuestWhen.After => i > place, _ => i == place,
                    }, () => starts[its], () => starts[isNot]);
                    break;
                case TalkDo.Quest:
                    // A quest that is there or further stays: the game would take it back.
                    var quest = make.Quests[step.Quest!];
                    int goal = PlaceOf(quest, step.Step), behind = graph.After(step);
                    int move = Do(QuestActor, MoveQuest, new("ChallengeName", quest.Key), new("StepName", step.Step ?? OwnQuests.Complete), new("IsWaitEnd", true),
                        new("IsIgnoreCompletedChallenge", false), new("IsIgnoreChallengeProgressUI", false));
                    ToStep(Paused(move), behind);
                    at = AtOneOf(quest, i => i < goal, () => move, () => starts[behind]);
                    break;
                case TalkDo.If when step.By == TalkBy.Hour:
                    Split(at = Asks(ClockActor, ClockQuery, new(ClockFrom, step.From!.Value), new(ClockUntil, step.Until!.Value)), graph.Lane(step, 0), graph.Lane(step, 1));
                    break;
                case TalkDo.If when step.By == TalkBy.Rupees:
                    Split(at = Asks(PouchActor, "EventQueryHasRuppe", new FlowParameter("Value", step.Rupees!.Value)), graph.Lane(step, 0), graph.Lane(step, 1));
                    break;
                case TalkDo.If when step.By == TalkBy.Item:
                    Split(at = Asks(PouchActor, "EventQueryIsExistInPouch", new("Actor", make.BagOf(step.Item!)), new("Num", 1)), graph.Lane(step, 0), graph.Lane(step, 1));
                    break;
                case TalkDo.If when step.By == TalkBy.Age:
                    Split(at = Asks(CutsceneCues.LinkActor, "EventQueryPlayerIsChild"), graph.Lane(step, 0), graph.Lane(step, 1));
                    break;
                case TalkDo.If when step.By == TalkBy.Number:
                    // (the game answers 0 for less, 1 for equal and 2 for more)
                    int so = graph.Lane(step, 0), not = graph.Lane(step, 1);
                    Split(at = Asks(FlowPatching.FlagActor, "EventQueryIsGameDataInt", new("GameDataName", step.Flag!), new("Value", step.Number!.Value), new("Index", -1)),
                        step.Than == TalkThan.Less ? so : not, step.Than == TalkThan.Equal ? so : not, step.Than == TalkThan.More ? so : not);
                    break;
                case TalkDo.If:
                    // (the game's answer 0 is "on")
                    at = Is(step.Flag!);
                    if (step.Off) Split(at, graph.Lane(step, 1), graph.Lane(step, 0));
                    else Split(at, graph.Lane(step, 0), graph.Lane(step, 1));
                    break;
                case TalkDo.Once:
                    at = Is(OnceFlag(make.Key, step));
                    int done = Set(OnceFlag(make.Key, step), true), asked = at, again = graph.Lane(step, 1);
                    ToStep(done, graph.Lane(step, 0));
                    links.Add(() => events[asked] = (SwitchEvent)events[asked] with { Cases = [new SwitchCase(0, starts[again]), new SwitchCase(1, done)] });
                    break;
                case TalkDo.Set when step.Number is { } number:
                    at = Do(FlowPatching.FlagActor, step.Add ? AddNumber : SetNumber, new("GameDataName", step.Flag!), new("Value", number), new("Index", -1));
                    ToStep(Paused(at), graph.After(step));
                    break;
                case TalkDo.Rupees:
                    // The purse shows while it fills or empties, as in the game's own talks.
                    at = Do(ScreenActor, "EventOpenRupeeDisplay", new("IsNeedMaxNum", false), new("IsWaitChoiceBtnIn", false), new("IsWaitEnd", true), new("IsWaitOpenAnim", false));
                    int counts = Do(PouchActor, "EventTriggerIncreaseRupee", new FlowParameter("Value", step.Rupees!.Value));
                    int stands = Do(ScreenActor, "EventWaitStableNumDisplay", new FlowParameter("IsWaitEnd", true));
                    int closes = Do(ScreenActor, "EventCloseRupeeDisplay", new FlowParameter("IsWaitEnd", true));
                    Then(at, counts);
                    Then(counts, stands);
                    Then(stands, closes);
                    ToStep(closes, graph.After(step));
                    break;
                case TalkDo.Balloon when make.Inside?.Balloon is { } shows:
                    string said = $"{MessageFile(make.Key)}:{LineLabel(step)}";
                    ToStep(at = Do(shows.Actor, shows.Action, [.. shows.Parameters.Select(parameter => parameter.Name is "MessageId" or "MessageID" ? new FlowParameter(parameter.Name, said) : parameter)]),
                        graph.After(step));
                    break;
                case TalkDo.Set:
                    at = Set(step.Flag!, !step.Off);
                    ToStep(Paused(at), graph.After(step));
                    break;
                case TalkDo.Give when make.Gives:
                    at = make.ByItself || make.Inside is { Partner: false } ? Call(GiveFlow, GiveByNobody, new("ActorName", make.ItemOf(step.Item!)), new("IsNpcEventStarter", false))
                        : Call(GiveFlow, GiveByCharacter, new("ActorName", make.ItemOf(step.Item!)), new("ASName", "Wait"), new(Partner, new FlowActorReference(Partner, "")),
                            new("Target", 3), new("NpcActorName", Partner), new("NpcInstanceName", ""));
                    ToStep(at, graph.After(step));
                    break;
                case TalkDo.Cutscene:
                    at = State(Plays + scenes.FindIndex(name => name.Equals(step.Cutscene!.Trim(), StringComparison.OrdinalIgnoreCase)));
                    break;
                default:
                    // A step that does nothing itself leads on to the one after it.
                    links.Insert(0, () => starts[step.Id] = Through(step));
                    continue;
            }
            starts[step.Id] = at;
        }
        if (!inside) starts[0] = State(Over);
        foreach (var link in links) link();
        if (inside) entry = starts[graph.Start];
        return new Flowchart(FlowName(make.Key, make.ByItself), [.. actors.Select(Listed)], events, [new FlowEntryPoint(Entry, entry, [])]);

        // Where a chain of steps that do nothing leads to. (One that comes back to itself was refused before.)
        int Through(TalkStep step)
        {
            int to = graph.Ways(step)[0];
            while (!starts.ContainsKey(to)) to = graph.Ways(by[to])[0];
            return starts[to];
        }

        // A line beside the one it copies is a plain one: it waits to be read, and moves nobody.
        static object Plain(FlowParameter parameter) => parameter.Name switch
        {
            "ASName" => "", "IsNotOpenIfSkipedMostRecent" => false, "IsWaitEnd" or "IsCloseDialog" => true, _ => parameter.Value,
        };

        static FlowActor Listed((string Name, List<string> Actions, List<string> Queries) item)
        {
            var actor = CutsceneCues.ActorOf(item.Name, "", made: false, item.Actions) with { Queries = item.Queries };
            // (the number the game's own flows have for whoever began the talk)
            return item.Name == Partner ? actor with { Parameters = [.. actor.Parameters, new FlowParameter("ExceptionalBindType", 1)] } : actor;
        }
    }

    /// <summary>The settings of a character's own talk step, as nearly all of the game's have them.</summary>
    internal static readonly FlowParameter[] PartnerTalk =
    [
        new("IsCloseDialog", true), new("EndDialogOption", 0), new("ASName", ""), new("IsAnimeDriven", false), new("IsPlayASAllSlot", false),
        new("ChoiceNumber", 0), new("ChoiceLabel1", 0), new("ChoiceLabel2", 0), new("ChoiceLabel3", 0), new("ChoiceLabel4", 0),
        new("ChoiceDefaultNo", 0), new("ChoiceCancelNo", 0), new("IsNotBecomeSpeaker", false), new("IsAnonymous", false),
        new("NotPlayLipSyncAnim", false), new("IsOverrideStyle", false), new("OverrideStyle", 0), new("IsNotOpenIfSkipedMostRecent", false),
        new("ChangeMstxtForActor", false), new("IsWaitEnd", true), new("MessageId", ""), new("MaintainPerformanceState", 0),
    ];
}
