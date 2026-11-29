namespace OcarinaForge.Import;

/// <summary>The contents of one <c>.bfevfl</c>: flowcharts, timelines, or both.</summary>
public sealed record EventFile(string Name, IReadOnlyList<Flowchart> Flowcharts, IReadOnlyList<Timeline> Timelines);

/// <summary>A parameter that takes its value from a variable of the running entry point.</summary>
public sealed record FlowArgument(string Name);

public sealed record FlowActorReference(string Name, string SubName);

/// <summary>
/// Parameters by name, in file order. A value is an int, bool, float, string, an array of one of those,
/// a <see cref="FlowArgument"/>, or a <see cref="FlowActorReference"/>.
/// </summary>
public sealed record FlowParameter(string Name, object Value);

public sealed record FlowActor(string Name, string SubName, string Argument,
    IReadOnlyList<string> Actions, IReadOnlyList<string> Queries, IReadOnlyList<FlowParameter> Parameters);

/// <summary>One step. A next index of -1 ends the flow.</summary>
public abstract record FlowEvent(string Name);

public sealed record ActionEvent(string Name, int Next, int Actor, string Action,
    IReadOnlyList<FlowParameter> Parameters) : FlowEvent(Name);

public sealed record SwitchCase(uint Value, int Next);

public sealed record SwitchEvent(string Name, int Actor, string Query, IReadOnlyList<FlowParameter> Parameters,
    IReadOnlyList<SwitchCase> Cases) : FlowEvent(Name);

/// <summary>Runs every branch until it reaches <see cref="Join"/>.</summary>
public sealed record ForkEvent(string Name, int Join, IReadOnlyList<int> Branches) : FlowEvent(Name);

public sealed record JoinEvent(string Name, int Next) : FlowEvent(Name);

/// <summary>Calls an entry point. An empty <see cref="Flowchart"/> is the flowchart that holds the call.</summary>
public sealed record SubFlowEvent(string Name, int Next, string Flowchart, string Entry,
    IReadOnlyList<FlowParameter> Parameters) : FlowEvent(Name);

/// <summary>Calls an entry point and branches on the value its <see cref="ReturnEvent"/> hands back.</summary>
public sealed record SubFlowSwitchEvent(string Name, string Flowchart, string Entry,
    IReadOnlyList<FlowParameter> Parameters, IReadOnlyList<SwitchCase> Cases) : FlowEvent(Name);

public sealed record ReturnEvent(string Name, uint Value) : FlowEvent(Name);

public sealed record FlowEntryPoint(string Name, int Event, IReadOnlyList<FlowParameter> Variables);

public sealed record Flowchart(string Name, IReadOnlyList<FlowActor> Actors, IReadOnlyList<FlowEvent> Events,
    IReadOnlyList<FlowEntryPoint> EntryPoints);

/// <summary>An action that lasts from <see cref="Start"/> for <see cref="Duration"/>, in the file's time units.</summary>
public sealed record TimelineClip(float Start, float Duration, int Actor, string Action,
    IReadOnlyList<FlowParameter> Parameters);

public sealed record TimelineOneShot(float Time, int Actor, string Action, IReadOnlyList<FlowParameter> Parameters);

public sealed record TimelineCut(float Start, string Name, IReadOnlyList<FlowParameter> Parameters);

public sealed record Timeline(string Name, float Duration, IReadOnlyList<FlowActor> Actors,
    IReadOnlyList<TimelineClip> Clips, IReadOnlyList<TimelineOneShot> OneShots, IReadOnlyList<TimelineCut> Cuts,
    IReadOnlyList<string> SubTimelines);
