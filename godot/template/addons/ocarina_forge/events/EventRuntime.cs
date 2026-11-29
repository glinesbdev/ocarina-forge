#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OcarinaForge.Events;

/// <summary>One action or query a converted script asks of the game.</summary>
public sealed record EventCall(string Script, string Actor, string ActorSubName, string Name,
    Godot.Collections.Dictionary Parameters);

/// <summary>
/// Implements what the converted scripts call. The dump names each action and query but does not hold what it does,
/// so that part is written by hand.
/// </summary>
public interface IEventHost
{
    /// <summary>An action. In a flow the next step waits for it. In a timeline, start the work and return.</summary>
    Task Perform(EventCall call);

    /// <summary>
    /// The case value of a query, or null when it cannot be answered, which ends the flow. For the true-or-false
    /// queries measured so far, case 0 is true.
    /// </summary>
    Task<uint?> Query(EventCall call);

    /// <summary>A timeline clip reached its end.</summary>
    Task Finish(EventCall call) => Task.CompletedTask;

    /// <summary>A timeline waits here until its clock reaches <paramref name="time"/>, in the file's time units.</summary>
    Task AdvanceTo(string timeline, float time) => Task.CompletedTask;
}

/// <summary>Logs each action and query it has not been taught, once. Actions do nothing and queries have no answer.</summary>
public class UnimplementedEventHost : IEventHost
{
    readonly HashSet<string> _seen = new();

    public virtual Task Perform(EventCall call)
    {
        Report("action", call);
        return Task.CompletedTask;
    }

    public virtual Task<uint?> Query(EventCall call)
    {
        Report("query", call);
        return Task.FromResult<uint?>(null);
    }

    protected virtual void Report(string kind, EventCall call)
    {
        if (_seen.Add($"{kind} {call.Actor} {call.Name}"))
            GD.PushWarning($"{call.Script}: unimplemented {kind} {call.Actor}.{call.Name}");
    }
}

/// <summary>The base of a script converted from an event flowchart.</summary>
public abstract partial class EventFlow : RefCounted
{
    public abstract string[] EntryPoints { get; }

    /// <summary>Runs an entry point. The result is the value a return step handed back, if one was reached.</summary>
    public async Task<uint?> Run(IEventHost host, string entry, Godot.Collections.Dictionary? arguments = null)
    {
        var variables = arguments?.Duplicate() ?? new Godot.Collections.Dictionary();
        int start = Enter(entry, variables);
        if (start < 0) throw new ArgumentException($"{GetType().Name} has no entry point {entry}");
        var run = new FlowRun(this, host, variables);
        await run.Until(start, -1);
        return run.Result;
    }

    /// <summary>The first step of an entry point, after adding its default variables. -1 for an unknown name.</summary>
    protected abstract int Enter(string entry, Godot.Collections.Dictionary variables);

    /// <summary>Runs one step and gives the next one, or -1 to stop.</summary>
    protected abstract Task<int> Step(int step, FlowRun run);

    internal Task<int> Advance(int step, FlowRun run) => Step(step, run);

    protected static void Default(Godot.Collections.Dictionary variables, string name, Variant value)
    {
        if (!variables.ContainsKey(name)) variables[name] = value;
    }
}

/// <summary>One run of an entry point.</summary>
public sealed class FlowRun
{
    // A loop that never waits would freeze the game.
    const int StepLimit = 100_000;
    // Calls and forks that have not waited yet are nested on one stack, which a flow that keeps calling itself
    // would overflow. A host that waits unwinds the stack, so such a loop can then run for as long as it likes.
    const int NestingLimit = 48;

    [ThreadStatic] static int _nesting;

    readonly EventFlow _flow;
    readonly IEventHost _host;
    readonly Godot.Collections.Dictionary _variables;
    int _steps;
    bool _returned;

    internal FlowRun(EventFlow flow, IEventHost host, Godot.Collections.Dictionary variables)
    {
        _flow = flow;
        _host = host;
        _variables = variables;
    }

    public uint? Result { get; private set; }

    internal async Task Until(int step, int join)
    {
        while (step >= 0 && step != join && !_returned)
        {
            if (++_steps > StepLimit)
                throw new InvalidOperationException($"{_flow.GetType().Name} ran {StepLimit} steps without waiting");
            var next = _flow.Advance(step, this);
            if (!next.IsCompleted) _steps = 0;
            step = await next;
        }
    }

    public Variant Argument(string name) => _variables.TryGetValue(name, out var value) ? value : default;

    public Task Action(string actor, string subName, string name, Godot.Collections.Dictionary parameters) =>
        _host.Perform(new EventCall(_flow.GetType().Name, actor, subName, name, parameters));

    public Task<uint?> Query(string actor, string subName, string name, Godot.Collections.Dictionary parameters) =>
        _host.Query(new EventCall(_flow.GetType().Name, actor, subName, name, parameters));

    /// <summary>Runs every branch up to the join step.</summary>
    public Task Fork(int join, params int[] branches) =>
        Nested(() => Task.WhenAll(branches.Select(branch => Until(branch, join))));

    /// <summary>Runs an entry point of another script, or of this one when <paramref name="flow"/> is null.</summary>
    public Task<uint?> Call(EventFlow? flow, string entry, Godot.Collections.Dictionary arguments) =>
        Nested(() => (flow ?? _flow).Run(_host, entry, arguments));

    public EventFlow Missing(string flow) => throw new InvalidOperationException($"the dump has no event flow {flow}");

    // The count drops when the task is handed back: finished, or waiting with its stack released.
    T Nested<T>(Func<T> start)
    {
        if (_nesting >= NestingLimit)
            throw new InvalidOperationException(
                $"{_flow.GetType().Name} nested {NestingLimit} calls and forks without waiting");
        _nesting++;
        try
        {
            return start();
        }
        finally
        {
            _nesting--;
        }
    }

    public int Return(uint value)
    {
        Result = value;
        _returned = true;
        return -1;
    }
}

public sealed record TimelineClipCall(float Start, float Duration, string Actor, string ActorSubName, string Name,
    Godot.Collections.Dictionary Parameters);

/// <summary>The base of a script converted from an event timeline.</summary>
public abstract partial class EventTimeline : RefCounted
{
    public abstract float Duration { get; }

    /// <summary>Timelines the file names. They are not played from here.</summary>
    public abstract string[] SubTimelines { get; }

    public abstract TimelineClipCall[] Clips();

    protected static Variant Argument(string name) => default;

    /// <summary>Starts and finishes each clip in time order.</summary>
    public async Task Play(IEventHost host)
    {
        string name = GetType().Name;
        // At one moment, clips that end are finished before the next ones start.
        var moments = Clips().SelectMany(clip =>
        {
            var call = new EventCall(name, clip.Actor, clip.ActorSubName, clip.Name, clip.Parameters);
            return new[]
            {
                (Time: clip.Start, Order: 1, Call: call),
                (Time: clip.Start + clip.Duration, Order: clip.Duration > 0 ? 0 : 2, Call: call),
            };
        }).OrderBy(moment => moment.Time).ThenBy(moment => moment.Order).ToList();
        float time = 0;
        foreach (var moment in moments)
        {
            if (moment.Time > time) await host.AdvanceTo(name, time = moment.Time);
            if (moment.Order == 1) await host.Perform(moment.Call);
            else await host.Finish(moment.Call);
        }
        if (Duration > time) await host.AdvanceTo(name, Duration);
    }
}
