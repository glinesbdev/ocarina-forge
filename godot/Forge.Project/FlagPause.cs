using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The pause between a change of a flag and a question about it. In the frame of the change the game still answers with the old value: its own
/// conversations have a pause or a line in every such place, and a count asked for at once was one behind (<c>docs/formats/event-flows.md</c>).
/// </summary>
static class FlagPause
{
    const string Waits = "EventWait";

    /// <summary>The step that waits a frame.</summary>
    public static (string Actor, string Action, FlowParameter[] Values) Step => (OwnEvents.TalkActor, Waits, [new("Frames", 1), new("IsWaitEnd", true)]);

    public static AddAction Op(string id, string? next) => new(id, Step.Actor, Step.Action, Step.Values, next);

    /// <summary>The flags that a flow can have changed on its way to a step with no pause since.</summary>
    /// <param name="bare">What is changed after a step of the flow's with no pause behind it, by the step.</param>
    public static HashSet<string> Fresh(Flowchart chart, int at, ILookup<int, string> bare)
    {
        var flags = new HashSet<string>(StringComparer.Ordinal);
        if (at < 0) return flags;
        var before = chart.Events.SelectMany((item, i) => FlowPatching.Targets(item).Select(next => (next, i))).ToLookup(way => way.next, way => way.i);
        var seen = new HashSet<int>();
        var open = new Stack<int>(before[at]);
        while (open.TryPop(out int step))
        {
            if (!seen.Add(step)) continue;
            flags.UnionWith(bare[step]);
            if (chart.Events[step] is ActionEvent did)
            {
                object? Value(string name) => did.Parameters.FirstOrDefault(value => value.Name == name)?.Value;
                if ((did.Action.StartsWith(Waits, StringComparison.Ordinal) || did.Action.StartsWith(OwnTalkFlow.SaysLine, StringComparison.Ordinal)) && Value("IsWaitEnd") is not false) continue;
                if (did.Action.StartsWith("EventTriggerSetGameData", StringComparison.Ordinal) || did.Action == OwnTalkFlow.AddNumber)
                    if (Value("GameDataName") is string flag) flags.Add(flag);
            }
            foreach (int led in before[step]) open.Push(led);
        }
        return flags;
    }
}
