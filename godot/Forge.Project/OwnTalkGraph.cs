namespace OcarinaForge.Project;

/// <summary>Where an own conversation goes from each step. Step 0 is its end.</summary>
public sealed class OwnTalkGraph
{
    readonly Dictionary<int, int> _after = [];

    public OwnTalkGraph(OwnTalk talk)
    {
        Start = Chain(talk.Steps, 0);
        var open = new Stack<int>([Start]);
        var steps = talk.All().ToDictionary(step => step.Id);
        while (open.TryPop(out int id))
            if (steps.TryGetValue(id, out var step) && Reached.Add(id))
                foreach (int next in Ways(step)) open.Push(next);
    }

    public int Start { get; }

    /// <summary>The steps the conversation can come to.</summary>
    public HashSet<int> Reached { get; } = [];

    /// <summary>The step behind one: the next of its list, or what comes behind the step whose way the list is.</summary>
    public int After(TalkStep step) => _after[step.Id];

    /// <summary>The first step of a way, or what is behind the question when the way has none.</summary>
    public int Lane(TalkStep step, int lane) => step.Lanes[lane].Steps is [var first, ..] ? first.Id : After(step);

    public List<int> Ways(TalkStep step) => step.Do switch
    {
        TalkDo.End or TalkDo.Cutscene => [0],
        TalkDo.Goto => [step.To ?? 0],
        TalkDo.Ask or TalkDo.If or TalkDo.Once => [.. Enumerable.Range(0, step.Lanes.Count).Select(lane => Lane(step, lane))],
        _ => [After(step)],
    };

    int Chain(List<TalkStep> steps, int after)
    {
        for (int i = steps.Count - 1; i >= 0; i--)
        {
            _after[steps[i].Id] = after;
            foreach (var (_, lane) in steps[i].Lanes) Chain(lane, after);
            after = steps[i].Id;
        }
        return after;
    }

    /// <summary>A step that leads back to itself with nothing between that waits for the player, which would stop the game; or null.</summary>
    public TalkStep? Endless(OwnTalk talk)
    {
        var steps = talk.All().ToDictionary(step => step.Id);
        var done = new HashSet<int>();
        foreach (int start in Reached)
        {
            var way = new HashSet<int>();
            if (Turns(start, way) is { } found) return found;
        }
        return null;

        TalkStep? Turns(int id, HashSet<int> way)
        {
            if (!steps.TryGetValue(id, out var step) || step.Do is TalkDo.Say or TalkDo.Ask or TalkDo.Give) return null;
            if (!way.Add(id)) return step;
            if (done.Contains(id)) { way.Remove(id); return null; }
            foreach (int next in Ways(step)) if (Turns(next, way) is { } found) return found;
            way.Remove(id);
            done.Add(id);
            return null;
        }
    }
}
