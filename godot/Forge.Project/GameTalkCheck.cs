using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What is wrong, or good to know, with what an author put into one of the game's conversations. The steps themselves are looked at as
/// those of an own conversation (<see cref="OwnTalkCheck"/>); here is what has to do with where they are.
/// </summary>
public static class GameTalkCheck
{
    /// <param name="tools">What the dump has to make them with.</param>
    public static List<TalkProblem> Problems(GameFlow flow, GameTalkEdit talk, GameTalkTools tools)
    {
        var found = new List<TalkProblem>();
        foreach (var spot in talk.Steps.GroupBy(part => part.Part!.At))
        {
            var parts = spot.ToList();
            if ((flow.CannotChange ?? Place(flow, spot.Key)) is { } why) { found.Add(new(parts[0].Id, why)); continue; }
            int always = parts.FindIndex(part => part.Part!.When is null);
            if (always >= 0 && always < parts.Count - 1)
                found.Add(new(parts[always + 1].Id, "Nothing gets here: what is before it at this place always happens. Move it up, or have that one wait for a flag."));
            foreach (var part in parts) found.AddRange(Part(flow, part, tools));
        }
        return found;
    }

    static IEnumerable<TalkProblem> Part(GameFlow flow, TalkStep part, GameTalkTools tools)
    {
        TalkProblem Stop(string text) => new(part.Id, text);
        TalkProblem Note(string text) => new(part.Id, text, Stops: false);
        var (at, when, after) = (part.Part!.At, part.Part.When, part.Part.After);
        var steps = part.Then!;
        int target = Target(flow, at);
        if (when is not null && OwnTalkCheck.FlagProblem(new TalkStep { Do = TalkDo.If, Flag = when.Flag }, tools.World, inside: true) is { } unknown) yield return Stop(unknown);
        if (steps.Count == 0 && after == ConversationThen.Before) yield return Note("Nothing is put in here yet.");
        if (after == ConversationThen.Instead && target < 0) yield return Stop("The game's conversation ends here, so there is no step to take the place of.");
        else if (after == ConversationThen.Instead && flow.Chart.Events[target] is not (ActionEvent or SubFlowEvent))
            yield return Stop("This step of the game's goes more than one way, so nothing can take its place. Let the game go on, or end the conversation.");

        foreach (var problem in OwnTalkCheck.OfSteps(steps, tools.World, inside: true, once: when is not null)) yield return problem;
        bool named = false;
        foreach (var step in OwnTalk.Every(steps))
            switch (step)
            {
                case { Do: TalkDo.Goto, At.Length: > 0 } when flow.Find(step.At) is var to && (to < 0 || flow.Chart.Events[to] is JoinEvent):
                    yield return new(step.Id, to < 0 ? $"The game's conversation has no step {step.At}. Choose another." : "Where ways of the game's meet again is no step to go on at. Choose the one after it.");
                    break;
                case { Do: TalkDo.Balloon } when flow.BalloonTemplate(target) is null:
                    yield return new(step.Id, "Nobody in this conversation can have a text balloon. Say it as a line.");
                    break;
                case { Do: TalkDo.Give } when !tools.Gives:
                    yield return new(step.Id, $"The dump has no flow {OwnTalkFlow.GiveFlow}, which gives an item.");
                    break;
                case { Do: TalkDo.Say or TalkDo.Ask, Speaker.Length: > 0 } when tools.Named.Count == 0 && !named:
                    named = true;
                    yield return new(step.Id, "The dump has no step that gives a line another speaker.");
                    break;
            }

        if (after != ConversationThen.Before && target >= 0 && GameFlow.Choices(FlowPatching.ValuesOf(flow.Chart.Events[target]) ?? []) > 0
            && after == ConversationThen.Instead && !AsksAgain(flow, part))
            yield return Note("This skips a question of the game's, and the step after it reads the answer. To ask in your own words, change the question's own text.");
        if (after == ConversationThen.Before && OwnTalk.Every(steps).Any(step => step.Do == TalkDo.Ask) && ReadsAnswer(flow, target))
            yield return Note("The game asks something before this and reads the answer after it, and by then Link has answered your question. Ask yours before the game's question, or in one of its ways.");
        if (Lost(flow, part) is { Count: > 0 } lost)
            yield return Note($"Who goes this way misses what the game does on the way it leaves: {Listed(lost)}.");
    }

    /// <summary>Whether the game goes by Link's last answer from here on, with no question of its own before that.</summary>
    static bool ReadsAnswer(GameFlow flow, int from)
    {
        var seen = new HashSet<int>();
        var open = new Stack<int>([from]);
        while (open.TryPop(out int at))
        {
            if (at < 0 || !seen.Add(at)) continue;
            if (flow.Chart.Events[at] is SwitchEvent asks && asks.Query.StartsWith("EventQueryTalkChoice", StringComparison.Ordinal)) return true;
            if (GameFlow.Choices(FlowPatching.ValuesOf(flow.Chart.Events[at]) ?? []) == 0) foreach (int next in FlowPatching.Targets(flow.Chart.Events[at])) open.Push(next);
        }
        return false;
    }

    static string Listed(List<string> lost) => lost.Count <= 4 ? string.Join("; ", lost) : $"{string.Join("; ", lost.Take(4))}; and {lost.Count - 4} more";

    /// <summary>Why nothing can be put at a place, or null.</summary>
    public static string? Place(GameFlow flow, TalkSpot spot)
    {
        if (spot.Kind == TalkAt.Entry) return flow.Chart.EntryPoints.Any(point => point.Name == spot.Name) ? null : $"The game's conversation has no entry point {spot.Name}.";
        int at = flow.Find(spot.Name);
        if (at < 0) return $"The game's conversation has no step {spot.Name}.";
        if (spot.Kind == TalkAt.Step) return flow.Chart.Events[at] is JoinEvent ? "Nothing can be put where ways of the game's meet again. Put it before the step after it." : null;
        return flow.Chart.Events[at] is SwitchEvent asks && asks.Cases.Any(way => way.Value == spot.Answer) ? null : $"{spot.Name} has no answer {spot.Answer + 1}.";
    }

    /// <summary>The step that comes after a place, or -1.</summary>
    public static int Target(GameFlow flow, TalkSpot spot) => spot.Kind switch
    {
        TalkAt.Step => flow.Find(spot.Name),
        TalkAt.Entry => flow.Chart.EntryPoints.FirstOrDefault(point => point.Name == spot.Name)?.Event ?? -1,
        _ => flow.Find(spot.Name) is >= 0 and var at && flow.Chart.Events[at] is SwitchEvent asks ? asks.Cases.FirstOrDefault(way => way.Value == spot.Answer)?.Next ?? -1 : -1,
    };

    /// <summary>The step after one that goes one way only, or -1.</summary>
    public static int Following(GameFlow flow, int at) => at < 0 ? -1 : flow.Chart.Events[at] switch { ActionEvent step => step.Next, SubFlowEvent step => step.Next, _ => -1 };

    /// <summary>A line alone, with flags after it at most, in place of a question of the game's: it asks the question in other words.</summary>
    public static bool AsksAgain(GameFlow flow, TalkStep part) => part is { Part.After: ConversationThen.Instead, Then: [{ Do: TalkDo.Say }, .. var rest] } && rest.All(step => step.Do == TalkDo.Set)
        && Target(flow, part.Part.At) is >= 0 and var at && flow.Chart.Events[at] is ActionEvent asks && GameFlow.Choices(asks.Parameters) > 0 && GameFlow.MessageKey(asks)?.Contains(':') == true;

    /// <summary>Why a step cannot have texts of its own, or null.</summary>
    public static string? OfWords(GameFlow flow, OwnWords words)
    {
        int at = flow.Find(words.Step);
        if (at < 0 || flow.Chart.Events[at] is not ActionEvent step || GameFlow.MessageKey(step)?.Contains(':') != true) return "the game has no such step that says something";
        int asks = GameFlow.Choices(step.Parameters);
        for (int i = 0; i < words.Answers.Count; i++)
            if (words.Answers[i] is { } answer)
            {
                if (i >= asks || step.Parameters.All(value => value.Name != $"ChoiceLabel{i + 1}" || value.Value is not int)) return $"it has no answer {i + 1}";
                if (OwnTalkCheck.AnswerProblem(answer) is { } bad) return bad;
            }
        return words.Text is { } text ? OwnTalkCheck.TextProblem(text) : null;
    }

    /// <summary>
    /// What the game would have done and now does not, in words: the flags, items, quests and events of the steps that are on the way
    /// left, and on none of those the steps go on to.
    /// </summary>
    public static List<string> Lost(GameFlow flow, TalkStep part)
    {
        int target = Target(flow, part.Part!.At);
        var graph = new OwnTalkGraph(part.Then!, inside: true);
        var ends = new List<int>();
        foreach (int id in graph.Reached) if (part.Then!.Count > 0 && OwnTalk.Every(part.Then).First(step => step.Id == id) is var step) ends.AddRange(graph.Ways(step).Where(way => way <= 0));
        if (graph.Start <= 0) ends.Add(0);
        ends = [.. ends.Distinct()];
        if (target < 0 || part.Part.After == ConversationThen.Before && ends is [0]) return [];
        // (each way out by itself: what one of them leads past is missed there, though another comes by it)
        var all = Reached(target);
        var lost = new SortedSet<int>();
        foreach (int end in ends)
        {
            int to = end < 0 ? graph.Exits[end] is { Length: > 0 } step ? flow.Find(step) : -1
                : part.Part.After switch { ConversationThen.Before => target, ConversationThen.Instead => Following(flow, target), _ => -1 };
            var kept = Reached(to);
            lost.UnionWith(all.Where(at => !kept.Contains(at)));
        }
        return [.. lost.Select(at => Does(flow.Chart, flow.Chart.Events[at])).OfType<string>().Distinct()];

        HashSet<int> Reached(int from)
        {
            var seen = new HashSet<int>();
            var open = new Stack<int>([from]);
            while (open.TryPop(out int at))
                if (at >= 0 && seen.Add(at)) foreach (int next in FlowPatching.Targets(flow.Chart.Events[at])) open.Push(next);
            return seen;
        }
    }

    /// <summary>What a step of the game's does that its story may count on, or null.</summary>
    static string? Does(Flowchart chart, FlowEvent item)
    {
        string Value(string name) => FlowPatching.ValuesOf(item)!.FirstOrDefault(value => value.Name == name)?.Value switch { string text => text, int number => number.ToString(), bool on => on ? "on" : "off", _ => "something" };
        return item switch
        {
            ActionEvent { Action: GameFlow.SetFlag } => $"{Value("GameDataName")} turned {Value("Value")}",
            ActionEvent { Action: "EventTriggerSetGameDataInt" or "EventTriggerSetGameDataEnum" or "EventTriggerSetGameDataString64" } => $"{Value("GameDataName")} set to {Value("Value")}",
            ActionEvent { Action: "EventTriggerAddOrSubGameDataInt" } => $"{Value("GameDataName")} counted on",
            ActionEvent { Action: OwnTalkFlow.MoveQuest } => $"the quest {Value("ChallengeName")} moved on to {Value("StepName")}",
            ActionEvent { Action: "EventTriggerAddOrRemovePouchContent" } => $"{Blocks.ItemWords(Value("Actor"))} {(Value("Num").StartsWith('-') ? "taken from" : "put into")} his bag",
            ActionEvent { Action: "EventTriggerIncreaseRupee" } => Value("Value") is var count && count.StartsWith('-') ? $"{count[1..]} rupees taken" : $"{count} rupees given",
            ActionEvent { Action: "EventTransition" } => $"the event {Value("EventName")} begun",
            ActionEvent { Action: "EventReserveBancChange" } => $"the way to the map {Value("NextBanc")}",
            SubFlowEvent { Flowchart: OwnTalkFlow.GiveFlow or "GetPouchContent" } => $"{Blocks.ItemWords(Value("ActorName"))} given",
            SubFlowSwitchEvent { Flowchart: OwnTalkFlow.GiveFlow or "GetPouchContent" } => $"{Blocks.ItemWords(Value("ActorName"))} given",
            _ => null,
        };
    }

    /// <summary>The steps of a round with no line on it that the patched flow has and the game's own had not, or null.</summary>
    public static List<int>? Endless(Flowchart game, Flowchart patched)
    {
        var had = Rounds(game);
        var has = Rounds(patched);
        has.RemoveWhere(had.Contains);
        return has.Count == 0 ? null : [.. has];
    }

    /// <summary>The steps that can come to themselves again with nothing said between.</summary>
    /// <param name="lines">Those with something said between too.</param>
    internal static HashSet<int> Rounds(Flowchart chart, bool lines = false)
    {
        // Tarjan's: the steps are numbered as they are met, and those that reach back to one still open belong to one round.
        var found = new HashSet<int>();
        var number = new int[chart.Events.Count];
        var low = new int[chart.Events.Count];
        var held = new Stack<int>();
        var holds = new bool[chart.Events.Count];
        int count = 0;
        var ways = chart.Events.Select(item => !lines && item is ActionEvent { Action: var action } && action.StartsWith(OwnTalkFlow.SaysLine, StringComparison.Ordinal) ? [] : FlowPatching.Targets(item).ToList()).ToList();
        var open = new Stack<(int At, int Way)>();
        for (int start = 0; start < number.Length; start++)
        {
            if (number[start] != 0) continue;
            open.Push((start, 0));
            while (open.TryPop(out var next))
            {
                var (at, way) = next;
                if (way == 0) { number[at] = low[at] = ++count; held.Push(at); holds[at] = true; }
                else if (ways[at][way - 1] is var back && holds[back]) low[at] = Math.Min(low[at], low[back]);
                if (way < ways[at].Count)
                {
                    open.Push((at, way + 1));
                    if (number[ways[at][way]] == 0) open.Push((ways[at][way], 0));
                    continue;
                }
                if (low[at] != number[at]) continue;
                var round = new List<int>();
                int one;
                do { one = held.Pop(); holds[one] = false; round.Add(one); } while (one != at);
                if (round.Count > 1 || ways[at].Contains(at)) found.UnionWith(round);
            }
        }
        return found;
    }
}
