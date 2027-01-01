using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One op of a Longshot flow patch.</summary>
/// <param name="Id">The op's own name for its step. Later ops of the patch can name the step by it.</param>
public abstract record FlowOp(string Id);

/// <summary>A new action step. An actor or an action the flow does not have is added to it, as Longshot does.</summary>
/// <param name="Next">The step after it, or null to end there.</param>
public sealed record AddAction(string Id, string Actor, string Action, IReadOnlyList<FlowParameter> Parameters,
    string? Next) : FlowOp(Id);

/// <summary>
/// A check of an on/off flag before a step. Whatever led to <see cref="Before"/> leads to the check, which goes on to
/// <see cref="Then"/> while the flag is on and to <see cref="Before"/> while it is off.
/// </summary>
public sealed record AddCheck(string Id, string Before, string Flag, string Then) : FlowOp(Id);

/// <summary>A new step where the answer to a question of the game's picks the way on, answer 0 first.</summary>
public sealed record AddSwitch(string Id, string Actor, string Query, IReadOnlyList<FlowParameter> Parameters, IReadOnlyList<string> Cases) : FlowOp(Id);

/// <summary>A new step that plays an entry point of a flow and goes on after it.</summary>
public sealed record AddCall(string Id, string Flowchart, string Entry, IReadOnlyList<FlowParameter> Parameters, string? Next) : FlowOp(Id);

/// <summary>Starts an entry point of the flow at another step. It makes no step.</summary>
public sealed record MoveEntry(string Id, string Entry, string To) : FlowOp(Id);

/// <summary>Sends one answer of a question of the flow's own elsewhere. It makes no step.</summary>
public sealed record MoveCase(string Id, string Switch, int Answer, string To) : FlowOp(Id);

/// <summary>New values for what a step of the flow's own has. It makes no step, and has no name.</summary>
public sealed record SetValues(string Event, IReadOnlyList<FlowParameter> Values) : FlowOp("");

/// <summary>
/// What Longshot's flow patches do to a flow (its <c>docs/modding/files.md</c>, and <c>docs/formats/event-flows.md</c>), for
/// showing a result before an export and for checking one.
/// </summary>
public static class FlowPatching
{
    public const string FlagActor = "GameDataActor", FlagQuery = "EventQueryIsGameDataBool";

    /// <summary>The patch file for the ops.</summary>
    public static byte[] Json(string target, IEnumerable<FlowOp> ops)
    {
        var list = new JsonArray();
        foreach (var op in ops) list.Add(Json(op));
        return JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["target"] = target, ["flow"] = list },
            new JsonSerializerOptions { WriteIndented = true });
    }

    static JsonObject Json(FlowOp op)
    {
        var item = new JsonObject();
        void Put(string key, string? value) { if (value is not null) item[key] = value; }
        void Values(string key, IReadOnlyList<FlowParameter> values)
        {
            if (values.Count > 0) item[key] = new JsonObject(values.Select(one => KeyValuePair.Create(one.Name, (JsonNode?)Value(one.Value))));
        }
        switch (op)
        {
            case AddAction action:
                Begin("action"); Put("actor", action.Actor); Put("action", action.Action); Values("params", action.Parameters); Put("next", action.Next);
                break;
            case AddCheck check:
                Begin("branch"); Put("before", check.Before); Put("flag", check.Flag); Put("then", check.Then);
                break;
            case AddSwitch query:
                Begin("switch"); Put("actor", query.Actor); Put("query", query.Query); Values("params", query.Parameters);
                item["cases"] = new JsonArray([.. query.Cases.Select(to => (JsonNode?)to)]);
                break;
            case AddCall call:
                Begin("subflow"); Put("flowchart", call.Flowchart); Put("entry", call.Entry); Values("params", call.Parameters); Put("next", call.Next);
                break;
            case MoveEntry entry:
                Begin("entry"); Put("entry", entry.Entry); Put("to", entry.To);
                break;
            case MoveCase answer:
                Begin("case"); Put("switch", answer.Switch); item["answer"] = answer.Answer; Put("to", answer.To);
                break;
            case SetValues values:
                item["op"] = "params"; Put("event", values.Event); Values("set", values.Values);
                break;
        }
        return item;

        void Begin(string kind) => (item["op"], item["id"]) = (kind, op.Id);
    }

    internal static JsonNode? Value(object value) => value switch
    {
        bool flag => JsonValue.Create(flag),
        int number => JsonValue.Create(number),
        // Longshot takes a number written without a fraction for a whole one.
        float number => JsonNode.Parse(Fraction(number)),
        string text => JsonValue.Create(text),
        FlowActorReference { SubName: "" } actor => new JsonObject { ["actor"] = actor.Name },
        FlowActorReference actor => new JsonObject { ["actor"] = actor.Name, ["sub"] = actor.SubName },
        _ => throw new InvalidOperationException($"A flow patch cannot hold a {value.GetType().Name}."),
    };

    static string Fraction(float number)
    {
        string text = number.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }

    /// <summary>
    /// The flow as the ops leave it. The new steps come after the flow's own, named <paramref name="prefix"/>, a dot,
    /// and the op's id. An op Longshot would leave out is left out, and <paramref name="refused"/> gets why.
    /// </summary>
    /// <param name="rounds">Keeps a check that leads back to the step it is before, which Longshot leaves out, to show the round.</param>
    public static Flowchart Apply(Flowchart chart, IEnumerable<FlowOp> ops, string prefix, List<(FlowOp Op, string Why)>? refused = null,
        bool rounds = false)
    {
        int own = chart.Events.Count;
        var events = chart.Events.ToList();
        var entries = chart.EntryPoints.ToList();
        var actors = chart.Actors.ToList();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < events.Count; i++) names.TryAdd(events[i].Name, i);
        var made = new HashSet<string>(StringComparer.Ordinal);
        var checks = new HashSet<int>();
        foreach (var op in ops)
        {
            if (op.Id.Length > 0 && (made.Contains(op.Id) || names.ContainsKey($"{prefix}.{op.Id}"))) { Refuse("its name is taken"); continue; }
            int me = events.Count;
            string name = $"{prefix}.{op.Id}";
            switch (op)
            {
                case AddAction action:
                    if (!Next(action.Next, out int after)) continue;
                    events.Add(new ActionEvent(name, after, Called(action.Actor, action.Action, ""), action.Action, action.Parameters));
                    break;
                case AddCall call:
                    if (!Next(call.Next, out int behind)) continue;
                    events.Add(new SubFlowEvent(name, behind, call.Flowchart, call.Entry, call.Parameters));
                    break;
                case AddSwitch query:
                    var ways = query.Cases.Select(Find).ToList();
                    if (ways.FindIndex(way => way < 0) is >= 0 and var lost) { Refuse($"the flow has no step {query.Cases[lost]}"); continue; }
                    events.Add(new SwitchEvent(name, Called(query.Actor, "", query.Query), query.Query, query.Parameters, [.. ways.Select((way, i) => new SwitchCase((uint)i, way))]));
                    break;
                case AddCheck check:
                    int before = Find(check.Before), then = Find(check.Then);
                    if (before < 0 || then < 0) { Refuse($"the flow has no step {(before < 0 ? check.Before : check.Then)}"); continue; }
                    if (!rounds && then != before && ComesTo(then, before, check.Flag)) { Refuse(ComesBack); continue; }
                    // The steps added before it are led to the check too. A fork keeps waiting at its own join.
                    for (int i = 0; i < events.Count; i++) events[i] = Redirect(events[i], before, me);
                    for (int i = 0; i < entries.Count; i++)
                        if (entries[i].Event == before) entries[i] = entries[i] with { Event = me };
                    checks.Add(me);
                    events.Add(new SwitchEvent(name, Called(FlagActor, "", FlagQuery), FlagQuery,
                        [new("GameDataName", check.Flag), new("Index", -1)], [new(0, then), new(1, before)]));
                    break;
                case MoveEntry entry:
                    int start = entries.FindIndex(item => item.Name == entry.Entry);
                    if (start < 0) { Refuse($"the flow has no entry point {entry.Entry}"); continue; }
                    if (!Next(entry.To, out int first)) continue;
                    entries[start] = entries[start] with { Event = first };
                    made.Add(op.Id);
                    continue;
                case MoveCase answer:
                    int at = Find(answer.Switch);
                    if (at < 0 || at >= own || events[at] is not SwitchEvent asked) { Refuse($"{answer.Switch} is no question of the flow's own"); continue; }
                    if (!Next(answer.To, out int to)) continue;
                    if (TurnsTo(to, at)) { Refuse(Turns); continue; }
                    var cases = asked.Cases.ToList();
                    int held = cases.FindIndex(item => item.Value == answer.Answer);
                    if (held >= 0) cases[held] = cases[held] with { Next = to };
                    else cases.Add(new SwitchCase((uint)answer.Answer, to));
                    events[at] = asked with { Cases = cases };
                    made.Add(op.Id);
                    continue;
                case SetValues values:
                    int changed = names.GetValueOrDefault(values.Event, -1);
                    if (changed < 0) { Refuse($"the flow has no step {values.Event}"); continue; }
                    if (ValuesOf(events[changed]) is not { } there) { Refuse($"{values.Event} has no values"); continue; }
                    if (values.Values.FirstOrDefault(value => !there.Any(item => item.Name == value.Name && item.Value.GetType() == value.Value.GetType())) is { } odd)
                    { Refuse($"{values.Event} has no value {odd.Name} of that kind"); continue; }
                    events[changed] = With(events[changed], [.. there.Select(item => values.Values.LastOrDefault(value => value.Name == item.Name) ?? item)]);
                    continue;
            }
            ids[op.Id] = me;
            made.Add(op.Id);

            void Refuse(string why) => refused?.Add((op, why));
            bool Next(string? to, out int found)
            {
                found = to is null ? -1 : Find(to);
                if (to is null || found >= 0) return true;
                Refuse($"the flow has no step {to}");
                return false;
            }
        }
        return chart with { Events = events, EntryPoints = entries, Actors = actors };

        int Find(string name) => ids.TryGetValue(name, out int added) ? added
            : names.TryGetValue(name, out int game) ? game
            : name.StartsWith('@') ? entries.FirstOrDefault(entry => entry.Name == name[1..])?.Event ?? -1 : -1;

        // The first actor of the name, with what is called of it in its lists.
        int Called(string name, string action, string query)
        {
            int at = actors.FindIndex(actor => actor.Name == name);
            if (at < 0) { at = actors.Count; actors.Add(new FlowActor(name, "", "", [], [], [])); }
            if (action.Length > 0 && !actors[at].Actions.Contains(action)) actors[at] = actors[at] with { Actions = [.. actors[at].Actions, action] };
            if (query.Length > 0 && !actors[at].Queries.Contains(query)) actors[at] = actors[at] with { Queries = [.. actors[at].Queries, query] };
            return at;
        }

        // Whether a way leads to a step. A check (not a switch) of the patch's whose flag was read just before takes the way of that value only.
        bool ComesTo(int from, int to, string flag)
        {
            var seen = new HashSet<(int, string)>();
            var open = new Stack<(int At, IReadOnlyDictionary<string, bool> Known)>([(from, new Dictionary<string, bool> { [flag] = true })]);
            while (open.TryPop(out var next))
            {
                var (at, known) = next;
                if (at == to) return true;
                if (!seen.Add((at, string.Join(' ', known.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => $"{item.Key}={item.Value}"))))) continue;
                if (checks.Contains(at) && events[at] is SwitchEvent check && check.Parameters.FirstOrDefault(value => value.Name == "GameDataName")?.Value is string read)
                {
                    foreach (var way in check.Cases)
                        if (!known.TryGetValue(read, out bool is_) || is_ == (way.Value == 0))
                            open.Push((way.Next, new Dictionary<string, bool>(known) { [read] = way.Value == 0 }));
                    continue;
                }
                var kept = events[at] is ActionEvent or SubFlowEvent or SubFlowSwitchEvent ? new Dictionary<string, bool>() : known;
                foreach (int way in Targets(events[at])) open.Push((way, kept));
            }
            return false;
        }

        // Whether a way leads to a question with no action on it, which would ask for ever.
        bool TurnsTo(int from, int to)
        {
            var seen = new HashSet<int>();
            var open = new Stack<int>([from]);
            while (open.TryPop(out int at))
            {
                if (at == to) return true;
                if (!seen.Add(at) || events[at] is ActionEvent) continue;
                foreach (int way in Targets(events[at])) open.Push(way);
            }
            return false;
        }
    }

    /// <summary>Why Longshot leaves out a check, and an answer sent elsewhere, that lead to where they begin.</summary>
    public const string ComesBack = "it comes back to the step it is put before", Turns = "it comes back to its own question with nothing said on the way";

    /// <summary>What a step is given, or null for one that is given nothing.</summary>
    public static IReadOnlyList<FlowParameter>? ValuesOf(FlowEvent item) => item switch
    {
        ActionEvent one => one.Parameters, SwitchEvent one => one.Parameters, SubFlowEvent one => one.Parameters, SubFlowSwitchEvent one => one.Parameters, _ => null,
    };

    static FlowEvent With(FlowEvent item, IReadOnlyList<FlowParameter> values) => item switch
    {
        ActionEvent one => one with { Parameters = values }, SwitchEvent one => one with { Parameters = values },
        SubFlowEvent one => one with { Parameters = values }, SubFlowSwitchEvent one => one with { Parameters = values }, _ => item,
    };

    /// <summary>The actor a patch's name stands for: the first of that name, or -1.</summary>
    public static int Actor(Flowchart chart, string name)
    {
        for (int i = 0; i < chart.Actors.Count; i++)
            if (chart.Actors[i].Name == name) return i;
        return -1;
    }

    static FlowEvent Redirect(FlowEvent item, int from, int to)
    {
        int Moved(int next) => next == from ? to : next;
        IReadOnlyList<SwitchCase> Cases(IReadOnlyList<SwitchCase> cases) =>
            cases.Select(option => option with { Next = Moved(option.Next) }).ToList();
        return item switch
        {
            ActionEvent step => step with { Next = Moved(step.Next) },
            JoinEvent step => step with { Next = Moved(step.Next) },
            SubFlowEvent step => step with { Next = Moved(step.Next) },
            SwitchEvent step => step with { Cases = Cases(step.Cases) },
            SubFlowSwitchEvent step => step with { Cases = Cases(step.Cases) },
            ForkEvent step => step with { Branches = step.Branches.Select(Moved).ToList() },
            _ => item,
        };
    }

    /// <summary>The steps that can come straight after one. A fork's are its branches and its join.</summary>
    public static IEnumerable<int> Targets(FlowEvent item) => (item switch
    {
        ActionEvent step => [step.Next],
        JoinEvent step => [step.Next],
        SubFlowEvent step => [step.Next],
        SwitchEvent step => step.Cases.Select(option => option.Next),
        SubFlowSwitchEvent step => step.Cases.Select(option => option.Next),
        ForkEvent step => step.Branches.Append(step.Join),
        _ => Enumerable.Empty<int>(),
    }).Where(next => next >= 0);

    /// <summary>
    /// The flow with whatever led to a check of an always-on flag leading to where that check goes, for reading. The
    /// checks stay in the list, and nothing reaches them.
    /// </summary>
    public static Flowchart Straighten(Flowchart chart, string always)
    {
        int Through(int at)
        {
            // A check that led back to itself would go round for ever.
            for (int hops = 0; at >= 0 && hops <= chart.Events.Count; hops++)
            {
                if (chart.Events[at] is not SwitchEvent { Query: FlagQuery } check
                    || check.Parameters.FirstOrDefault(parameter => parameter.Name == "GameDataName")?.Value
                        as string != always) break;
                at = check.Cases.FirstOrDefault(option => option.Value == 0)?.Next ?? -1;
            }
            return at;
        }

        IReadOnlyList<SwitchCase> Cases(IReadOnlyList<SwitchCase> cases) =>
            cases.Select(option => option with { Next = Through(option.Next) }).ToList();
        return chart with
        {
            Events = chart.Events.Select(item => item switch
            {
                ActionEvent step => step with { Next = Through(step.Next) },
                JoinEvent step => step with { Next = Through(step.Next) },
                SubFlowEvent step => step with { Next = Through(step.Next) },
                SwitchEvent step => step with { Cases = Cases(step.Cases) },
                SubFlowSwitchEvent step => step with { Cases = Cases(step.Cases) },
                ForkEvent step => step with { Branches = step.Branches.Select(Through).ToList() },
                _ => item,
            }).ToList(),
            EntryPoints = chart.EntryPoints.Select(entry => entry with { Event = Through(entry.Event) }).ToList(),
        };
    }

    /// <summary>
    /// The names of added steps that lead back to themselves through added steps alone, so that a conversation can go
    /// round while its flags stay as they are.
    /// </summary>
    /// <param name="own">How many steps the flow had before the patch.</param>
    public static List<string> Loops(Flowchart patched, int own)
    {
        var found = new List<string>();
        for (int start = own; start < patched.Events.Count; start++)
        {
            var seen = new HashSet<int>();
            var open = new Stack<int>(Targets(patched.Events[start]).Where(next => next >= own));
            while (open.TryPop(out int at))
            {
                if (at == start)
                {
                    found.Add(patched.Events[start].Name);
                    break;
                }
                if (!seen.Add(at)) continue;
                foreach (int next in Targets(patched.Events[at]).Where(next => next >= own)) open.Push(next);
            }
        }
        return found;
    }
}
