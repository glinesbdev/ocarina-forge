using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A talk step of a flow that a new line can be a copy of.</summary>
/// <param name="Step">The step's place in the flow.</param>
/// <param name="Actor">Who says it, as the flow names them.</param>
/// <param name="MessageFile">The message file its text is in, without its extension.</param>
public sealed record TalkTemplate(int Step, string Actor, string Action, IReadOnlyList<FlowParameter> Parameters,
    string MessageFile);

/// <summary>One of the dump's conversations: the flowchart, what a patch can change in it, and how it reads.</summary>
public sealed class GameFlow
{
    public const string SetFlag = "EventTriggerSetGameDataBool";

    /// <summary>Navi's speech balloon. It names an entry of her balloon table, not a message, so its text is not in the step.</summary>
    public const string NaviBalloon = "EventNaviRequestBallonMessage";

    /// <summary>
    /// A character's own text balloon, the short line over their head (a "Near" line). Its text is a message id in the
    /// step, as a talk step's is.
    /// </summary>
    public const string TextBalloon = "EventTriggerBalloonMessage";

    /// <summary>The message file Navi's balloon lines are in.</summary>
    public const string NaviFile = "EventFlowMsg/NaviChat";
    const string Talk = "EventTalk", OwnCharacter = "Npc_EventStarter";

    Dictionary<string, HashSet<int>>? _reached;

    public GameFlow(string name, string path, Flowchart chart)
    {
        Name = name;
        Path = path;
        Chart = chart;
    }

    public string Name { get; }

    /// <summary>The flow's file in the dump.</summary>
    public string Path { get; }

    public Flowchart Chart { get; }

    /// <summary>The newest file of the flow's name, or null when the dump has no flowchart of that name.</summary>
    public static GameFlow? Load(DumpFolder dump, string name, IReadOnlyList<EventScripts.Source>? sources = null)
    {
        var source = (sources ?? EventScripts.Discover(dump)).FirstOrDefault(item => item.Name == name);
        if (source is null) return null;
        var file = EventFlowReader.Read(dump.Read(source.Path));
        return file.Flowcharts.Count == 1 ? new GameFlow(name, source.Path, file.Flowcharts[0]) : null;
    }

    /// <summary>Whether the dump has a flow with an entry point of that name, for another flow to call.</summary>
    public static bool Has(DumpFolder dump, string name, string entry)
    {
        try { return Load(dump, name)?.Chart.EntryPoints.Any(point => point.Name == entry) == true; }
        catch (ImportException) { return false; }
    }

    /// <summary>Why no patch can add anything to this flow, or null. (Of the game's 640, three have no entry point.)</summary>
    public string? CannotChange => Chart.EntryPoints.Count > 0 ? null
        : $"{Name} has no entry point: the game starts nothing in it, so nothing put into it would ever happen.";

    /// <summary>The conversation has the character Link talks to.</summary>
    public bool HasPartner => FlowPatching.Actor(Chart, OwnCharacter) >= 0;

    public int Find(string step)
    {
        for (int i = 0; i < Chart.Events.Count; i++)
            if (Chart.Events[i].Name == step) return i;
        return -1;
    }

    /// <summary>The text a step shows, as <c>file:label</c>, or null.</summary>
    public static string? MessageKey(FlowEvent item) => item is ActionEvent step
        && step.Parameters.FirstOrDefault(parameter => parameter.Name is "MessageId" or "MessageID")?.Value
            is string { Length: > 0 } key ? key : null;

    /// <summary>The on/off flags this conversation's own steps set or check, by name, for a picker.</summary>
    public List<string> FlagsUsed()
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in Chart.Events)
        {
            var parameters = item switch
            {
                ActionEvent { Action: SetFlag } step => step.Parameters,
                SwitchEvent { Query: FlowPatching.FlagQuery } query => query.Parameters,
                _ => null,
            };
            if (parameters?.FirstOrDefault(parameter => parameter.Name == "GameDataName")?.Value is string { Length: > 0 } name)
                names.Add(name);
        }
        return [.. names];
    }

    /// <summary>How many answers a talk step offers.</summary>
    public static int Choices(IReadOnlyList<FlowParameter> parameters) =>
        parameters.FirstOrDefault(parameter => parameter.Name == "ChoiceNumber")?.Value is int count ? count : 0;

    /// <summary>
    /// The talk step a new line at <paramref name="step"/> copies: the step itself when it is one, else the nearest one
    /// after it, else any in the flow, the flow's own character before others. Null when a patch can copy none.
    /// </summary>
    public TalkTemplate? Template(int step)
    {
        if (step >= 0 && Chart.Events[step] is ActionEvent own && own.Action.StartsWith(Talk, StringComparison.Ordinal)
            && Copyable(step) is { } same) return same;
        var near = Nearby(step);
        foreach (var candidates in new[] { near, Enumerable.Range(0, Chart.Events.Count).ToList() })
        {
            var talks = candidates.Where(at => Chart.Events[at] is ActionEvent { Action: Talk })
                .Select(Copyable).OfType<TalkTemplate>().ToList();
            if (talks.Count > 0) return talks.FirstOrDefault(item => item.Actor == OwnCharacter) ?? talks[0];
        }
        return null;
    }

    /// <summary>The steps that can be reached from a step, nearest first.</summary>
    List<int> Nearby(int step)
    {
        var near = new List<int>();
        var seen = new HashSet<int> { step };
        var open = new Queue<int>(step >= 0 ? FlowPatching.Targets(Chart.Events[step]) : []);
        while (open.TryDequeue(out int at))
        {
            if (!seen.Add(at)) continue;
            near.Add(at);
            foreach (int next in FlowPatching.Targets(Chart.Events[at])) open.Enqueue(next);
        }
        return near;
    }

    /// <summary>The settings a new text balloon starts with when the flow has no balloon step to copy (the dump's usual).</summary>
    static readonly FlowParameter[] BalloonDefaults =
    [
        new("IsChallenge", false), new("DisplayFrame", 180), new("IsIgnoreDisplayKeepDepth", false),
        new("IsDisplayInTerror", false), new("NotOverriddenByInterestBalloon", false), new("MessageID", ""),
    ];

    /// <summary>
    /// The text balloon step a new balloon at <paramref name="step"/> copies: the nearest one after it, else any in the
    /// flow, the flow's own character before others. Without one, the usual settings for the flow's own character, whom a
    /// patch gives the action. Null when a patch cannot add a balloon to this flow.
    /// </summary>
    public TalkTemplate? BalloonTemplate(int step)
    {
        foreach (var candidates in new[] { Nearby(step), Enumerable.Range(0, Chart.Events.Count).ToList() })
        {
            var balloons = candidates.Where(at => Chart.Events[at] is ActionEvent { Action: TextBalloon })
                .Select(Copyable).OfType<TalkTemplate>().ToList();
            if (balloons.Count > 0) return balloons.FirstOrDefault(item => item.Actor == OwnCharacter) ?? balloons[0];
        }
        return HasPartner
            ? new TalkTemplate(-1, OwnCharacter, TextBalloon, BalloonDefaults, "EventFlowMsg/" + Name) : null;
    }

    /// <summary>The step as a patch can write it again, or null.</summary>
    TalkTemplate? Copyable(int at)
    {
        var step = (ActionEvent)Chart.Events[at];
        string actor = Chart.Actors[step.Actor].Name;
        // A patch names an actor, and Longshot takes the first of that name.
        int named = FlowPatching.Actor(Chart, actor);
        if (!Chart.Actors[named].Actions.Contains(step.Action) || step.Parameters.Count > 32
            || step.Parameters.Any(parameter => parameter.Value is not (bool or int or float or string))) return null;
        if (MessageKey(step) is not { } key || key.IndexOf(':') is not (> 0 and var colon)) return null;
        return new TalkTemplate(at, actor, step.Action, step.Parameters, key[..colon]);
    }

    /// <summary>
    /// The steps an entry point can reach, in an order to read them in: each step before those after it, and the steps
    /// of an entry point of this flow that it calls before what follows the call.
    /// </summary>
    public static List<int> Walk(Flowchart chart, string entry)
    {
        var order = new List<int>();
        var seen = new HashSet<int>();
        var open = new Stack<int>();
        if (chart.EntryPoints.FirstOrDefault(item => item.Name == entry) is { } start) open.Push(start.Event);
        while (open.TryPop(out int at))
        {
            if (at < 0 || at >= chart.Events.Count || !seen.Add(at)) continue;
            order.Add(at);
            var item = chart.Events[at];
            var next = FlowPatching.Targets(item).ToList();
            var (called, to) = item switch
            {
                SubFlowEvent call => (call.Flowchart, call.Entry),
                SubFlowSwitchEvent call => (call.Flowchart, call.Entry),
                _ => ("", ""),
            };
            if (to.Length > 0 && (called.Length == 0 || called == chart.Name)
                && chart.EntryPoints.FirstOrDefault(point => point.Name == to) is { } inner)
                next.Insert(0, inner.Event);
            // Last in is read first.
            for (int i = next.Count - 1; i >= 0; i--) open.Push(next[i]);
        }
        return order;
    }

    /// <summary>
    /// Where to read some steps from: the entry point <paramref name="kept"/> when it reaches one, else the one that
    /// comes to one soonest and shows the steps right before it, which an entry point that starts at the step does not.
    /// With the first of them it comes to, or null when no entry point reaches any.
    /// </summary>
    public static (string Entry, int Step)? StartFor(Flowchart chart, IReadOnlySet<int> steps, string kept)
    {
        var starts = new List<(string Entry, int Step, int Unseen, int After)>();
        foreach (var point in chart.EntryPoints)
        {
            var order = Walk(chart, point.Name);
            int after = order.FindIndex(steps.Contains);
            if (after < 0) continue;
            if (point.Name == kept) return (kept, order[after]);
            int unseen = Enumerable.Range(0, chart.Events.Count)
                .Count(at => FlowPatching.Targets(chart.Events[at]).Contains(order[after]) && !order.Contains(at));
            starts.Add((point.Name, order[after], unseen, after));
        }
        if (starts.Count == 0) return null;
        var best = starts.MinBy(start => (start.Unseen, start.After));
        return (best.Entry, best.Step);
    }

    /// <summary>The entry points that reach a step: a change to the step shows in each of them.</summary>
    public List<string> Entries(int step)
    {
        _reached ??= Chart.EntryPoints.ToDictionary(entry => entry.Name,
            entry => Walk(Chart, entry.Name).ToHashSet(), StringComparer.Ordinal);
        return _reached.Where(pair => pair.Value.Contains(step)).Select(pair => pair.Key)
            .Order(StringComparer.Ordinal).ToList();
    }

    List<TalkSpot>[]? _leads;
    HashSet<int>? _rounds;

    /// <summary>
    /// What leads to a step: the steps before it, by their names, the ways of questions and checks, and the entry points that start at it.
    /// </summary>
    public IReadOnlyList<TalkSpot> Leads(int step)
    {
        if (_leads is null)
        {
            _leads = [.. Chart.Events.Select(_ => new List<TalkSpot>())];
            void Add(int to, TalkSpot from) { if (to >= 0 && to < _leads.Length && !_leads[to].Contains(from)) _leads[to].Add(from); }
            foreach (var point in Chart.EntryPoints) Add(point.Event, new(TalkAt.Entry, point.Name));
            foreach (var item in Chart.Events)
                switch (item)
                {
                    case SwitchEvent asks: foreach (var way in asks.Cases) Add(way.Next, new(TalkAt.Way, item.Name, (int)way.Value)); break;
                    case SubFlowSwitchEvent asks: foreach (var way in asks.Cases) Add(way.Next, new(TalkAt.Way, item.Name, (int)way.Value)); break;
                    default: foreach (int to in FlowPatching.Targets(item)) Add(to, new(TalkAt.Step, item.Name)); break;
                }
        }
        return step < 0 ? [] : _leads[step];
    }

    /// <summary>Whether the game's conversation comes back to a step once it was there. No check can be put before one of those.</summary>
    public bool ComesRound(int step) => (_rounds ??= GameTalkCheck.Rounds(Chart, lines: true)).Contains(step);

    /// <summary>One line about a step.</summary>
    /// <param name="text">The game's text of a <c>file:label</c> key, or null.</param>
    /// <param name="name">How to name a step a line refers to.</param>
    public static string Describe(Flowchart chart, int at, Func<string, string?> text,
        Func<int, string>? name = null)
    {
        name ??= next => next < 0 ? "end" : chart.Events[next].Name;
        var item = chart.Events[at];
        switch (item)
        {
            case ActionEvent step:
                string actor = chart.Actors[step.Actor].Name;
                if (MessageKey(step) is { } key)
                {
                    int answers = Choices(step.Parameters);
                    return $"{actor} says: {Short(text(key) ?? key)}"
                        + (answers > 0 ? $" [asks, {answers} answers]" : "") + After(step.Next);
                }
                if (step.Action == SetFlag && Parameter(step.Parameters, "GameDataName") is string flag)
                    return $"Sets {flag} {(Parameter(step.Parameters, "Value") is true ? "on" : "off")}"
                        + After(step.Next);
                return $"{actor}: {step.Action}{After(step.Next)}";
            case SwitchEvent query when query.Query == FlowPatching.FlagQuery
                    && Parameter(query.Parameters, "GameDataName") is string asked:
                return $"Is {asked} on? {string.Join(", ", query.Cases.Select(option =>
                    $"{(option.Value == 0 ? "yes" : "no")}: {name(option.Next)}"))}";
            case SwitchEvent query:
                return $"Asks {query.Query}: {Cases(query.Cases)}";
            case ForkEvent fork:
                return $"At once: {string.Join(", ", fork.Branches.Select(name))}; then {name(fork.Join)}";
            case JoinEvent join:
                return $"Waits for the others{After(join.Next)}";
            case SubFlowEvent call:
                return $"Plays {Called(chart, call.Flowchart, call.Entry)}{After(call.Next)}";
            case SubFlowSwitchEvent call:
                return $"Plays {Called(chart, call.Flowchart, call.Entry)}, then by its answer: {Cases(call.Cases)}";
            case ReturnEvent:
                return "Hands an answer back";
            default:
                return item.Name;
        }

        string After(int next) => next < 0 ? "; ends" : $"; then {name(next)}";
        string Cases(IReadOnlyList<SwitchCase> cases) =>
            string.Join(", ", cases.Select(option => $"{option.Value}: {name(option.Next)}"));
    }

    static string Called(Flowchart chart, string flowchart, string entry) =>
        flowchart.Length == 0 || flowchart == chart.Name ? entry : $"{flowchart} {entry}";

    static object? Parameter(IReadOnlyList<FlowParameter> parameters, string name) =>
        parameters.FirstOrDefault(parameter => parameter.Name == name)?.Value;

    static string Short(string text)
    {
        string line = Regex.Replace(text, @"\s+", " ").Trim();
        return line.Length > 90 ? $"\"{line[..87]}...\"" : $"\"{line}\"";
    }
}

/// <summary>The game's text in one language, read a message file at a time.</summary>
public sealed class GameLines
{
    readonly Dictionary<string, Dictionary<string, string>> _files = new(StringComparer.Ordinal);
    readonly SarcArchive? _archive;

    /// <summary>The locale's language (<c>en_US</c>), else US English where the dump has it, else its first language.</summary>
    public GameLines(DumpFolder dump, string? locale = null)
    {
        var archives = GameText.Discover(dump);
        var chosen = archives.FirstOrDefault(item => item.Locale == locale)
            ?? archives.FirstOrDefault(item => item.Locale == "en_US") ?? archives.FirstOrDefault();
        if (chosen is null) return;
        _archive = new SarcArchive(dump.Read(chosen.Source));
        Locale = chosen.Locale;
    }

    /// <summary>The locale read, or null when the dump has no text.</summary>
    public string? Locale { get; }

    /// <summary>The message files of the language (without <c>.msbt</c>), sorted; under a folder when one is given.</summary>
    public List<string> Files(string? folder = null) => _archive is null ? []
        : _archive.Names.Where(name => name.EndsWith(".msbt", StringComparison.Ordinal)
                && (folder is null || name.StartsWith(folder + "/", StringComparison.Ordinal)))
            .Select(name => name[..^5]).Distinct().Order(StringComparer.Ordinal).ToList();

    /// <summary>A <c>file:label</c> key's text with Forge's tag markers, or null.</summary>
    public string? Text(string key)
    {
        int colon = key.IndexOf(':');
        if (colon < 0 || _archive is null) return null;
        string member = key[..colon] + ".msbt";
        if (!_files.TryGetValue(member, out var texts))
        {
            texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (_archive.TryRead(member, out var data))
                foreach (var message in MsbtReader.Read(data)) texts.TryAdd(message.Label, message.Text);
            _files[member] = texts;
        }
        return texts.GetValueOrDefault(key[(colon + 1)..]);
    }

    /// <summary>The labels of a message file (<c>EventFlowMsg/NaviChat</c>) with their plain text, by label.</summary>
    public List<(string Label, string Text)> Labels(string file)
    {
        Text(file + ":");
        string member = file + ".msbt";
        if (!_files.TryGetValue(member, out var texts)) return [];
        return texts.Keys.Order(StringComparer.Ordinal).Select(label => (label, Plain($"{file}:{label}") ?? "")).ToList();
    }

    /// <summary>The text without its tags, with a blank line between boxes.</summary>
    public string? Plain(string key) => Text(key) is not { } text ? null
        : string.Join("\n\n", MessageMarkup.Pages(text)
            .Select(page => Regex.Replace(page, @"\[/?color[^\]]*\]", "").Replace("[lb]", "[")));
}
