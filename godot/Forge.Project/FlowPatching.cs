using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One op of a Longshot flow patch.</summary>
/// <param name="Id">The op's own name for its step. Later ops of the patch can name the step by it.</param>
public abstract record FlowOp(string Id);

/// <summary>A new action step, of an actor and an action the flow already has.</summary>
/// <param name="Next">The step after it, or null to end there.</param>
public sealed record AddAction(string Id, string Actor, string Action, IReadOnlyList<FlowParameter> Parameters,
    string? Next) : FlowOp(Id);

/// <summary>
/// A check of an on/off flag before a step. Whatever led to <see cref="Before"/> leads to the check, which goes on to
/// <see cref="Then"/> while the flag is on and to <see cref="Before"/> while it is off.
/// </summary>
public sealed record AddCheck(string Id, string Before, string Flag, string Then) : FlowOp(Id);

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
        foreach (var op in ops)
        {
            if (op is AddAction action)
            {
                var item = new JsonObject
                {
                    ["op"] = "action", ["id"] = action.Id, ["actor"] = action.Actor, ["action"] = action.Action,
                };
                if (action.Parameters.Count > 0)
                    item["params"] = new JsonObject(action.Parameters.Select(parameter =>
                        KeyValuePair.Create(parameter.Name, (JsonNode?)Value(parameter.Value))));
                if (action.Next is not null) item["next"] = action.Next;
                list.Add(item);
            }
            else if (op is AddCheck check)
                list.Add(new JsonObject
                {
                    ["op"] = "branch", ["id"] = check.Id, ["before"] = check.Before, ["flag"] = check.Flag,
                    ["then"] = check.Then,
                });
        }
        return JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["target"] = target, ["flow"] = list },
            new JsonSerializerOptions { WriteIndented = true });
    }

    static JsonNode? Value(object value) => value switch
    {
        bool flag => JsonValue.Create(flag),
        int number => JsonValue.Create(number),
        // Longshot takes a number written without a fraction for a whole one.
        float number => JsonNode.Parse(Fraction(number)),
        string text => JsonValue.Create(text),
        _ => throw new InvalidOperationException($"A flow patch cannot hold a {value.GetType().Name}."),
    };

    static string Fraction(float number)
    {
        string text = number.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }

    /// <summary>
    /// The flow as the ops leave it. The new steps come after the flow's own, named <paramref name="prefix"/>, a dot,
    /// and the op's id. An op that names a step, an actor, or an action the flow lacks is left out, as Longshot does.
    /// </summary>
    public static Flowchart Apply(Flowchart chart, IEnumerable<FlowOp> ops, string prefix)
    {
        var events = chart.Events.ToList();
        var entries = chart.EntryPoints.ToList();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < events.Count; i++) names.TryAdd(events[i].Name, i);
        foreach (var op in ops)
        {
            if (ids.ContainsKey(op.Id) || names.ContainsKey($"{prefix}.{op.Id}")) continue;
            int me = events.Count;
            if (op is AddAction action)
            {
                int actor = Actor(chart, action.Actor);
                int next = -1;
                if (actor < 0 || !chart.Actors[actor].Actions.Contains(action.Action)
                    || (action.Next is not null && (next = Find(action.Next)) < 0)) continue;
                events.Add(new ActionEvent($"{prefix}.{op.Id}", next, actor, action.Action, action.Parameters));
            }
            else if (op is AddCheck check)
            {
                int actor = Actor(chart, FlagActor), before = Find(check.Before), then = Find(check.Then);
                if (actor < 0 || !chart.Actors[actor].Queries.Contains(FlagQuery) || before < 0 || then < 0) continue;
                // The steps added before it are led to the check too. A fork keeps waiting at its own join.
                for (int i = 0; i < events.Count; i++) events[i] = Redirect(events[i], before, me);
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i].Event == before) entries[i] = entries[i] with { Event = me };
                events.Add(new SwitchEvent($"{prefix}.{op.Id}", actor, FlagQuery,
                    [new("GameDataName", check.Flag), new("Index", -1)], [new(0, then), new(1, before)]));
            }
            ids[op.Id] = me;
        }
        return chart with { Events = events, EntryPoints = entries };

        int Find(string name) => ids.TryGetValue(name, out int added) ? added
            : names.TryGetValue(name, out int own) ? own : -1;
    }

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
