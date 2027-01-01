using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What changes of the game's conversations are made with, from the dump and the project.</summary>
/// <param name="Named">The settings of the game's talk step that takes any speaker, or none when the dump has no such step.</param>
/// <param name="SpeakerOf">The actor for a speaker's name.</param>
/// <param name="Labels">The labels of a message file of the game's.</param>
public sealed record GameTalkTools(TalkWorld World, IReadOnlyList<FlowParameter> Named, Func<string, string> SpeakerOf, Func<string, IReadOnlySet<string>> Labels)
{
    /// <summary>The name in the game of what Link holds up as a step gives him an item (<see cref="GearHeld.Handed"/>).</summary>
    public Func<string, string> ItemOf { get; init; } = item => item;

    /// <summary>The same where it is looked for in Link's bag.</summary>
    public Func<string, string> BagOf { get; init; } = item => item;

    /// <summary>The dump has the game's way to give an item, by the character Link talks to and with nobody there.</summary>
    public bool Gives { get; init; } = true;
}

/// <summary>The changes of one of the game's conversations as what a mod has.</summary>
/// <param name="Lines">The texts, each with the message file it goes into: one of the mod's own, or the game's for a step of the game's that says another.</param>
/// <param name="Flags">The flags it needs besides the one that is always on.</param>
/// <param name="Flows">Flows of the mod's own that it calls: steps that go back to one before them, which no patch can write into a flow of the game's.</param>
public sealed record CompiledGameTalk(List<FlowOp> Ops, List<ConversationLine> Lines, List<(string Name, bool Number)> Flags, List<Flowchart> Flows);

/// <summary>
/// Makes the ops of a Longshot flow patch from everything that is changed in one of the game's conversations
/// (<see cref="GameTalkEdit"/>). Changes in the first form of the file are made as they always were
/// (<see cref="ConversationExport.Compile"/>); the others follow them, with the steps of an own conversation
/// (<see cref="OwnTalkFlow"/>). <c>docs/formats/event-flows.md</c> says why the ops are in the order they are in.
/// </summary>
public static class GameTalkFlow
{
    /// <summary>What an own text in the game's conversation is numbered from, where the game has such labels too.</summary>
    const int FirstAnswer = 5000, Answers = 4900;

    /// <param name="modId">Names the flag that is always on, and the added steps.</param>
    /// <param name="key">Names the flags and texts of the steps that are put in (<see cref="OwnTalks.Key"/>).</param>
    /// <param name="problems">What is wrong, by the step or the place it is about. What stops a place leaves all of it out.</param>
    /// <param name="values">What is wrong with own texts and values, by the game's step.</param>
    public static CompiledGameTalk Compile(GameFlow flow, GameTalkEdit talk, string modId, string key, FlagBook flags, GameTalkTools tools,
        List<string> warnings, out List<TalkProblem> problems, out List<(string Step, string Text)> values)
    {
        var edit = talk.Edit();
        problems = GameTalkCheck.Problems(flow, talk, tools);
        values = [];
        // A line in a conversation where nobody says any: the first form of the file has no way to do that, and the steps have.
        var plain = edit.Steps.Where(step => step.Changes.All(change => change.Balloon || change.Say.Trim().Length == 0) || flow.Template(flow.Find(step.Step)) is not null).ToList();
        var olds = plain.Select(step => step.Step).ToHashSet();
        bool Old(TalkSpot at) => at.Kind == TalkAt.Step && olds.Contains(at.Name);
        var left = new HashSet<TalkSpot>();
        foreach (var problem in problems.Where(problem => problem.Stops))
            if (talk.PlaceOf(problem.Step)?.Part?.At is { } at && !Old(at)) left.Add(at);
        if (flow.CannotChange is not null) return new([], [], [], []);
        string shown = ConversationExport.Shown(flow.Name);
        var bare = talk.Steps.Where(part => GameTalkCheck.AsksAgain(flow, part)).SelectMany(part => part.Then![1..].Select(step => (At: GameTalkCheck.Target(flow, part.Part!.At), Flag: step.Flag ?? "")))
            .ToLookup(item => item.At, item => item.Flag);
        while (true)
        {
            var said = new List<string>();
            var firsts = plain.Where(step => !left.Contains(new(TalkAt.Step, step.Step))).ToList();
            var old = firsts.Count == 0 ? null : ConversationExport.Compile(flow, edit with { Steps = firsts }, modId, flags, said, bare);
            var maker = new Maker(flow, talk, modId, key, tools, old, [.. talk.Steps.Where(item => !Old(item.Part!.At) && !left.Contains(item.Part.At))], bare);
            var made = maker.Make(values);
            // What Longshot would leave out is left out here, with all at its place, and said.
            var refused = new List<(FlowOp Op, string Why)>();
            var patched = FlowPatching.Apply(flow.Chart, made.Ops, modId, refused);
            int before = left.Count;
            foreach (var (op, why) in refused)
            {
                var part = maker.Of(op);
                if (part is null && old?.Of.GetValueOrDefault(op.Id) is { } step)
                {
                    part = talk.At(new(TalkAt.Step, step)).First();
                    if (!left.Contains(part.Part!.At)) warnings.Add($"{shown}: {step}: not exported. {Words(why)}");
                }
                if (part is not null && left.Add(part.Part!.At)) problems.Add(new(part.Id, Words(why)));
            }
            if (left.Count == before && GameTalkCheck.Endless(flow.Chart, patched) is { } round)
                foreach (int at in round)
                    if (maker.Leads(patched.Events[at].Name) is { } part && left.Add(part.Part!.At))
                        problems.Add(new(part.Id, "From here the conversation comes back to here with nothing to read on the way, and the game would hang. Put a line on the way."));
            if (left.Count == before)
            {
                warnings.AddRange(said);
                return made;
            }
            values.Clear();
        }
    }

    /// <summary>Why Longshot leaves something out, for an author.</summary>
    internal static string Words(string why) => why switch
    {
        FlowPatching.ComesBack => "From here the game's conversation comes back to this same step, and a check before a step of such a round would never end. Put it into one of the ways of a question of the game's, or before a step outside the round.",
        FlowPatching.Turns => "This leads back to its own question with nothing to read on the way, and the game would hang. Put a line on the way.",
        _ => $"Longshot would leave this out: {why}.",
    };

    /// <summary>The flags that say that a "first time" in a flow's changes was, of what has nothing wrong with it. They are kept in the save.</summary>
    public static IEnumerable<string> FirstTimes(GameTalkEdit talk, string key, TalkWorld world) => talk.Steps
        .Where(part => !OwnTalkCheck.OfSteps(part.Then!, world, inside: true).Any(problem => problem.Stops))
        .SelectMany(part =>
        {
            var reached = new OwnTalkGraph(part.Then!, inside: true).Reached;
            return OwnTalk.Every(part.Then!).Where(step => step.Do == TalkDo.Once && reached.Contains(step.Id));
        }).Select(step => OwnTalkFlow.OnceFlag(key, step));

    /// <summary>What names the flags and texts of a flow's changes.</summary>
    public static string Key(string projectDir, string flow) => OwnTalks.Key(projectDir, $"flows/{flow}");

    sealed class Maker(GameFlow flow, GameTalkEdit talk, string modId, string key, GameTalkTools tools, CompiledConversation? old, List<TalkStep> parts, ILookup<int, string> bare)
    {
        readonly List<FlowOp> _ops = [];
        readonly List<ConversationLine> _lines = [.. old?.Lines ?? []];
        readonly List<(string, bool)> _flags = [];
        readonly List<Flowchart> _flows = [];
        readonly Dictionary<FlowOp, TalkStep> _of = new(ReferenceEqualityComparer.Instance);
        // Where to lead to for who is to come to a step with all that is put before it.
        readonly Dictionary<string, string> _gates = new(StringComparer.Ordinal);
        readonly HashSet<(string File, int Number)> _numbers = [];
        int _count = old?.Ops.Count ?? 0, _texts;
        string? _close;
        TalkStep? _part;

        string Always { get; } = ConversationExport.AlwaysFlag(modId);
        string Id() => $"ForgeTalk{++_count}";

        public TalkStep? Of(FlowOp op) => _of.GetValueOrDefault(op);

        /// <summary>The place whose steps have one of the given name in the patched flow.</summary>
        public TalkStep? Leads(string name) => _of.FirstOrDefault(pair => name == $"{modId}.{pair.Key.Id}" || pair.Key is MoveCase answer && name == answer.Switch).Value;

        string Add(FlowOp op)
        {
            _ops.Add(op);
            if (_part is not null) _of[op] = _part;
            return op.Id;
        }

        public CompiledGameTalk Make(List<(string, string)> wrong)
        {
            foreach (var words in talk.Here) Say(words, wrong);
            foreach (var change in talk.Values) Set(change, wrong);
            _ops.AddRange(old?.Ops ?? []);

            // A step that something is put before gets a check that leads to it either way. Whoever came to the step comes to the check
            // now, and the steps put there go in front of that. So they can lead on to the game's step without coming to themselves.
            var spots = parts.GroupBy(part => part.Part!.At).ToList();
            foreach (var spot in spots.Where(spot => spot.Key.Kind == TalkAt.Step))
            {
                _part = spot.First();
                _gates[spot.Key.Name] = Add(new AddCheck(Id(), spot.Key.Name, Always, spot.Key.Name));
            }
            // Then all the new steps, while what they lead to is still where they name it. Each part that waits for a flag leads to the next when it does not fit.
            var heads = new Dictionary<TalkSpot, string?>();
            foreach (var spot in spots)
            {
                string? next = Here(spot.Key);
                foreach (var part in spot.Reverse())
                {
                    _part = part;
                    string? head = Put(part);
                    next = part.Part!.When is not { } when ? head
                        : Add(new AddSwitch(Id(), FlowPatching.FlagActor, FlowPatching.FlagQuery, [new("GameDataName", when.Flag), new("Index", -1)],
                            when.On ? [Place(head), Place(next)] : [Place(next), Place(head)]));
                }
                // (what the game has just changed there can be asked for a frame later)
                if (next is not null && AsksAtOnce(spot)) next = Add(FlagPause.Op(Id(), next));
                heads[spot.Key] = next;
            }
            // Then whoever comes to the places is led to them: at steps first, since a check is refused when a way already leads round to it.
            foreach (var spot in spots.OrderBy(spot => spot.Key.Kind))
            {
                _part = spot.First();
                string? head = heads[spot.Key];
                if (head == Here(spot.Key)) continue;
                var at = spot.Key;
                Add(at.Kind switch
                {
                    TalkAt.Step => new AddCheck(Id(), _gates[at.Name], Always, Place(head)),
                    TalkAt.Way => new MoveCase(Id(), at.Name, at.Answer, Place(head)),
                    _ => new MoveEntry(Id(), at.Name, Place(head)),
                });
            }
            _part = null;
            foreach (string flag in FirstTimes(talk, key, tools.World)) _flags.Add((flag, false));
            return new(_ops, _lines, _flags, _flows);
        }

        /// <summary>Whether what is put at a place asks for a flag that the game's steps before it have changed with no pause since.</summary>
        bool AsksAtOnce(IGrouping<TalkSpot, TalkStep> spot)
        {
            var asked = spot.SelectMany(part => OwnTalk.Every(part.Then!).Where(step => step.Do == TalkDo.If).Select(step => step.Flag).Append(part.Part!.When?.Flag)).OfType<string>().ToList();
            return asked.Count > 0 && spot.Key.Kind != TalkAt.Entry && FlagPause.Fresh(flow.Chart, flow.Find(spot.Key.Name), bare).Overlaps(asked);
        }

        /// <summary>A step by what leads to it: past what is put before it.</summary>
        string To(string step) => _gates.GetValueOrDefault(step) ?? old?.Fronts.GetValueOrDefault(step) ?? step;

        string? NameOf(int at) => at < 0 ? null : To(flow.Chart.Events[at].Name);

        /// <summary>Where a place goes on when nothing is put there.</summary>
        string? Here(TalkSpot spot) => spot.Kind switch
        {
            TalkAt.Step => spot.Name,
            // (as the flow has it then, with what other mods put there)
            TalkAt.Entry => "@" + spot.Name,
            _ => NameOf(GameTalkCheck.Target(flow, spot)),
        };

        /// <summary>A step for what has to lead to one where the conversation just ends.</summary>
        string Place(string? name)
        {
            if (name is not null) return name;
            if (_close is not null) return _close;
            var part = _part;
            _part = null;
            _close = Add(new AddAction(Id(), OwnEvents.TalkActor, "EventCloseMessageDialog", [new("IsWaitEnd", true)], null));
            _part = part;
            return _close;
        }

        /// <summary>Makes the steps of a part, and answers where it begins. Null: it ends there.</summary>
        string? Put(TalkStep part)
        {
            var spot = part.Part!.At;
            int target = GameTalkCheck.Target(flow, spot);
            string? after = part.Part.After switch
            {
                ConversationThen.Before => Here(spot),
                ConversationThen.Instead => NameOf(GameTalkCheck.Following(flow, target)),
                _ => null,
            };
            var steps = part.Then!;
            _lines.AddRange(OwnTalkFlow.Texts(steps, OwnTalkFlow.MessageFile(key)));
            // A line alone in place of a question of the game's asks it in its own words: the answers stay, and what reads them follows.
            if (GameTalkCheck.AsksAgain(flow, part))
            {
                var asks = (ActionEvent)flow.Chart.Events[target];
                string? behind = Chart(steps[1..], after, target, part, pauses: false);
                var (file, own) = Own(asks, steps[0].Text!, []);
                _lines.RemoveAll(line => line.File == OwnTalkFlow.MessageFile(key) && line.Label == OwnTalkFlow.LineLabel(steps[0]));
                if (steps[0].Speaker is not { Length: > 0 } who)
                    return Add(new AddAction(Id(), flow.Chart.Actors[asks.Actor].Name, asks.Action, With(asks.Parameters, own), behind));
                var its = asks.Parameters.Where(value => value.Name.StartsWith("Choice", StringComparison.Ordinal)).Concat(own).Append(new("SpeakerActor", tools.SpeakerOf(who)));
                return Add(new AddAction(Id(), OwnEvents.TalkActor, OwnEvents.Talk, With(tools.Named, [.. its]), behind));
            }
            return Chart(steps, after, target, part);
        }

        static IReadOnlyList<FlowParameter> With(IReadOnlyList<FlowParameter> all, List<FlowParameter> set) => [.. all.Select(value => set.FirstOrDefault(one => one.Name == value.Name) ?? value)];

        /// <param name="pauses">Flags are changed with no pause after them: between a question and what reads the answer, as in the game's own flows.</param>
        string? Chart(List<TalkStep> steps, string? after, int near, TalkStep part, bool pauses = true)
        {
            if (steps.Count == 0) return after;
            var graph = new OwnTalkGraph(steps, inside: true);
            var line = flow.Template(near);
            var balloon = flow.BalloonTemplate(near);
            var make = new OwnTalkMake(key, ByItself: false, Begins: false, Gives: tools.Gives, tools.Named, tools.SpeakerOf)
            {
                ItemOf = tools.ItemOf, BagOf = tools.BagOf, Quests = tools.World.Quests, Pauses = pauses,
                Inside = new(line is null ? new(OwnTalkFlow.Navi, OwnTalkFlow.SaysLine, OwnTalkFlow.PartnerTalk) : new(line.Actor, line.Action, line.Parameters),
                    balloon is null ? null : new(balloon.Actor, balloon.Action, balloon.Parameters), flow.HasPartner),
            };
            var chart = OwnTalkFlow.Write(steps, make, graph);
            string? Exit(int next) => next + 2 == 0 ? after : graph.Exits[next + 2] is { Length: > 0 } step ? step == part.Part!.At.Name && part.Part.At.Kind == TalkAt.Step ? step : To(step) : null;
            if (graph.Turns(steps)) return Called(chart, Exit, steps[0].Id);

            // Last first: an op names only what is there.
            var names = new Dictionary<int, string>();
            string? Name(int next) => next == -1 ? null : next < -1 ? Exit(next) : names[next];
            foreach (int at in LastFirst(chart))
            {
                string Who(int actor) => chart.Actors[actor].Name;
                names[at] = chart.Events[at] switch
                {
                    ActionEvent one when Name(one.Next) is var next => Add(new AddAction(Id(), Who(one.Actor), one.Action, one.Parameters, next)),
                    SubFlowEvent one when Name(one.Next) is var next => Add(new AddCall(Id(), one.Flowchart, one.Entry, one.Parameters, next)),
                    SwitchEvent one when one.Cases.Select(way => Place(Name(way.Next))).ToList() is var ways => Add(new AddSwitch(Id(), Who(one.Actor), one.Query, one.Parameters, ways)),
                    var other => throw new InvalidOperationException($"{other.Name} is no step of a conversation."),
                };
            }
            return Name(chart.EntryPoints[0].Event);
        }

        /// <summary>The events from the entry point on, each after all it leads to.</summary>
        static List<int> LastFirst(Flowchart chart)
        {
            var order = new List<int>();
            var seen = new HashSet<int>();
            var open = new Stack<(int At, bool Done)>([(chart.EntryPoints[0].Event, false)]);
            while (open.TryPop(out var next))
            {
                if (next.Done) { order.Add(next.At); continue; }
                if (next.At < 0 || !seen.Add(next.At)) continue;
                open.Push((next.At, true));
                foreach (int to in FlowPatching.Targets(chart.Events[next.At])) open.Push((to, false));
            }
            return order;
        }

        /// <summary>
        /// Steps that lead back to one before them become a flow of the mod's own, which the game's calls: a patch names only steps that
        /// are there, so it cannot write a round. Where it goes on when there is more than one way out is in a flag.
        /// </summary>
        string? Called(Flowchart chart, Func<int, string?> exit, int first)
        {
            string name = $"{key}_R{first}", flag = name + "_To";
            var events = chart.Events.ToList();
            var outs = events.SelectMany(Ways).Where(way => way < -1).Distinct().OrderDescending().ToList();
            var actors = chart.Actors.ToList();
            int Does(string name, string action)
            {
                int at = actors.FindIndex(actor => actor.Name == name);
                if (at < 0) { actors.Add(CutsceneCues.ActorOf(name, "", made: false, [action])); return actors.Count - 1; }
                if (!actors[at].Actions.Contains(action)) actors[at] = actors[at] with { Actions = [.. actors[at].Actions, action] };
                return at;
            }
            var ends = new Dictionary<int, int>();
            if (outs.Count > 1)
            {
                int pause = events.Count;
                var (waits, action, values) = FlagPause.Step;
                events.Add(new ActionEvent($"Event{pause}", -1, Does(waits, action), action, values));
                for (int i = 0; i < outs.Count; i++)
                {
                    ends[outs[i]] = events.Count;
                    events.Add(new ActionEvent($"Event{events.Count}", pause, Does(FlowPatching.FlagActor, OwnTalkFlow.SetNumber), OwnTalkFlow.SetNumber,
                        [new("GameDataName", flag), new("Value", i + 1), new("Index", -1)]));
                }
            }
            int To(int next) => next >= -1 ? next : ends.GetValueOrDefault(next, -1);
            for (int i = 0; i < chart.Events.Count; i++)
                events[i] = events[i] switch
                {
                    ActionEvent one => one with { Next = To(one.Next) }, SubFlowEvent one => one with { Next = To(one.Next) },
                    SwitchEvent one => one with { Cases = [.. one.Cases.Select(way => way with { Next = To(way.Next) })] }, var other => other,
                };
            // (who the game's flow has, as it has them, with what is asked of them here)
            _flows.Add(chart with
            {
                Name = name, Events = events,
                Actors = [.. actors.Select(actor => flow.Chart.Actors.FirstOrDefault(one => one.Name == actor.Name) is { } there ? there with { Actions = actor.Actions, Queries = actor.Queries } : actor)],
            });
            string? next = outs.Count == 0 ? null : exit(outs[^1]);
            if (outs.Count > 1)
            {
                _flags.Add((flag, true));
                for (int i = outs.Count - 2; i >= 0; i--)
                {
                    string other = Place(next);
                    next = Add(new AddSwitch(Id(), FlowPatching.FlagActor, "EventQueryIsGameDataInt", [new("GameDataName", flag), new("Value", i + 1), new("Index", -1)], [other, Place(exit(outs[i])), other]));
                }
            }
            return Add(new AddCall(Id(), name, OwnTalkFlow.Entry, [], next));
        }

        static IEnumerable<int> Ways(FlowEvent item) => item switch
        {
            ActionEvent one => [one.Next], SubFlowEvent one => [one.Next], SwitchEvent one => one.Cases.Select(way => way.Next), _ => [],
        };

        void Say(OwnWords words, List<(string, string)> wrong)
        {
            if (GameTalkCheck.OfWords(flow, words) is { } why) { wrong.Add((words.Step, why)); return; }
            var step = (ActionEvent)flow.Chart.Events[flow.Find(words.Step)];
            if (Own(step, words.Text, words.Answers) is { Set.Count: > 0 } made) Add(new SetValues(words.Step, made.Set));
        }

        /// <summary>
        /// The values that have a step of the game's say a text of the mod's own, which goes into the step's own message file: the numbers of a
        /// question's answers mean labels of that file, and the answers that stay are in it.
        /// </summary>
        (string File, List<FlowParameter> Set) Own(ActionEvent step, string? text, IReadOnlyList<string?> answers)
        {
            string id = GameFlow.MessageKey(step)!, file = id[..id.IndexOf(':')];
            var set = new List<FlowParameter>();
            if (text is not null)
            {
                string label = $"{key}_{++_texts}";
                _lines.Add(new ConversationLine(label, file, ConversationExport.Line(OwnTalkCheck.Wrapped(text), out _, out _) ?? "..."));
                set.Add(new(step.Parameters.First(value => value.Name is "MessageId" or "MessageID").Name, $"{file}:{label}"));
            }
            for (int i = 0; i < answers.Count; i++)
            {
                if (answers[i] is not { } answer) continue;
                var there = tools.Labels(file);
                int number = (int)(Murmur3.Hash32($"{key}/{step.Name}/{i}") % Answers);
                while (there.Contains((FirstAnswer + number).ToString("0000")) || !_numbers.Add((file, number))) number = (number + 1) % Answers;
                _lines.Add(new ConversationLine((FirstAnswer + number).ToString("0000"), file, ConversationExport.Line(answer.Trim(), out _, out _) ?? "..."));
                set.Add(new($"ChoiceLabel{i + 1}", FirstAnswer + number));
            }
            return (file, set);
        }

        void Set(ChangedValues change, List<(string, string)> wrong)
        {
            var set = new List<FlowParameter>();
            int at = flow.Find(change.Step);
            var there = at < 0 ? null : FlowPatching.ValuesOf(flow.Chart.Events[at]);
            if (there is null) { wrong.Add((change.Step, "the game has no such step with values")); return; }
            var kinds = GameStepValues.Of(flow.Chart, at);
            foreach (var value in change.Values)
            {
                object? now = there.FirstOrDefault(one => one.Name == value.Name)?.Value;
                object made = now is float && value.Value is int whole ? (float)whole : value.Value;
                if (now is null || now.GetType() != made.GetType()) wrong.Add((change.Step, $"its value {value.Name} is not there, or is of another kind now"));
                else if (kinds.First(one => one.Name == value.Name) is var kind && GameStepValues.Problem(kind, made, tools.World) is { } why) wrong.Add((change.Step, why));
                else set.Add(new(value.Name, kind.Handed && made is string item && !made.Equals(kind.Game) ? tools.ItemOf(item) : made));
            }
            for (int i = 0; i < set.Count; i += 32) Add(new SetValues(change.Step, set[i..Math.Min(set.Count, i + 32)]));
        }
    }
}
