using System.Text.Json.Serialization;

namespace OcarinaForge.Project;

/// <summary>
/// How far an option of the blocks has been seen to work: each option has its own (a world state, a property, a change),
/// not one for the whole action.
/// </summary>
public enum BlockStatus
{
    /// <summary>Run in a game by the owner, and seen working.</summary>
    Proven,
    /// <summary>Longshot's API has it, but no game run has shown it working yet: offered, with a warning saying what is not confirmed.</summary>
    Preview,
    /// <summary>Not offered: the Longshot in use lacks it, or a game run showed it does not work. Its note says which.</summary>
    LeftOut,
}

/// <summary>A block of the palette: what it is called, the API it compiles to, the permission it needs.</summary>
public sealed record BlockKind(string Id, string Title, string Api, string Permission, BlockStatus Status, string Note);

/// <summary>
/// What a rule waits for. <c>Kind</c> is <c>flag</c> (a game flag changes; <c>Arg</c> is its name), <c>map</c> (a map has
/// loaded; <c>Arg</c> the map's name, or empty for any), <c>item</c> (an item reached Link; <c>Arg</c> the item, or empty for any),
/// <c>quest</c> (a quest gets to a step; <c>Arg</c> the quest and <c>Step</c> the step, each empty for any, or <c>done</c>),
/// an event of <see cref="BlockEvents"/>, or <c>function</c> (a <c>run</c> action runs it; <c>Arg</c> is the function's name).
/// An <c>Arg</c> of actors, items, maps or areas can be several, with commas (<see cref="Blocks.NamesOf"/>): any one of them. For
/// <c>died</c>, <c>Which</c> <c>all</c> waits until every one of them is defeated (null: any).
/// </summary>
public sealed record BlockTrigger(string Kind, string Arg, string? Step = null, string? Which = null);

/// <summary>"If the new value is more than 0." <c>Op</c> is <c>any</c> (no condition), <c>gt</c>, <c>lt</c> or <c>eq</c>. For a flag trigger only.</summary>
public sealed record ValueCondition(string Op, string Value);

/// <summary>
/// A condition read when the rule runs: a test, or a group of conditions. A test is <c>Subject</c> (a value of
/// <see cref="BlockValues"/> or of the rule's event, <see cref="EventField"/>: <c>link:hearts</c>, <c>map:file</c>, <c>hit:amount</c>; <c>flag</c> with
/// <c>Arg</c> the flag, <c>item:count</c> with <c>Arg</c> the item: how many Link holds, <c>quest</c> with <c>Arg</c> the quest, <c>Op</c> one of <see cref="QuestBlocks.Asks"/>
/// and <c>Value</c> the step, or <c>defeated</c> with <c>Arg</c> the actors, with commas, and <c>Op</c> <c>all</c>, <c>any</c>, <c>notAll</c> or <c>none</c>) compared by <c>Op</c> (<c>eq</c>, <c>ne</c>, <c>gt</c>, <c>ge</c>, <c>lt</c>,
/// <c>le</c>, and for a flag <c>true</c> / <c>false</c>) with <c>Value</c>. A group has <c>Group</c> <c>any</c> (or) or
/// <c>all</c> (and) and its <c>Items</c>. Format 3 had only flag tests (<c>{ flag, op, value }</c>); they are read as these.
/// </summary>
public sealed record BlockCondition(string Subject = "flag", string Arg = "", string Op = "eq", string Value = "",
    string? Group = null, List<BlockCondition>? Items = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool IsGroup => Group is not null;
    [System.Text.Json.Serialization.JsonIgnore] public List<BlockCondition> Children => Items ?? [];

    /// <summary>A test of a flag, as format 3 had them.</summary>
    public static BlockCondition Flag(string flag, string op, string value) => new("flag", flag, op, value);

    /// <summary>A group: <c>any</c> (one of them is true) or <c>all</c> (every one is).</summary>
    public static BlockCondition Of(string group, params BlockCondition[] items) => new("", "", "", "", group, [.. items]);
}

/// <summary>
/// One thing a rule does. <c>Kind</c>: <c>log</c> (<c>Text</c>), <c>set-flag</c> (<c>Name</c> the flag, <c>Number</c> its value),
/// <c>give-item</c> and <c>take-item</c> (<c>Name</c> the item, <c>Number</c> how many), <c>spawn</c> (<c>Name</c> the actor's
/// type, <c>At</c> where) and <c>link</c>: one of Link's properties (<c>Name</c>: <c>hearts</c> or <c>rupees</c>)
/// set to, increased by or decreased by <c>Number</c> (<c>Op</c>: <c>set</c>, <c>add</c> or <c>sub</c>), kept within Link's limits
/// when it runs. Format 2 had <c>set-life</c> and <c>set-rupees</c>; they are read as <c>link</c> with <c>set</c>.
/// </summary>
/// A spawn's <c>Number</c> is how many it makes at most (empty: as many as asked), and its <c>Op</c> how they are counted:
/// <c>alive</c> (at most that many of this action's at a time) or <c>total</c> (at most that many in all while the mod runs).
/// <c>quest</c> moves the quest <c>Name</c> on to the step <c>Text</c>, or ends it (<c>done</c>).
/// <c>run</c> runs the function <c>Name</c>, giving its inputs the values <c>Inputs</c> has by their names (one not there or empty
/// takes the function's own).
/// An actor change's <c>Which</c> says which actors it changes (<see cref="Blocks.ActorTargets"/>): null or <c>every</c> (every
/// actor of the file <c>Name</c> that is there), <c>event</c> (the event's own actor), <c>dealer</c> (who dealt the hit or the
/// blocked hit), <c>nearest</c> (the one of the file nearest Link) or <c>near</c> (each of the file within <c>Within</c> metres of
/// Link). For <c>event</c> and <c>dealer</c> the file is optional: given, only an actor of that file is changed.
/// A <c>marker</c> is put on the game's map by the name <c>Name</c> (<c>Op</c> <c>remove</c> takes it away), with the picture <c>Icon</c> and the words <c>Caption</c>, at <c>Which</c>
/// of <see cref="MapMarkers.Places"/>: the point <c>At</c>, or the area or actor <c>Text</c>.
/// A <c>prompt</c> is shown with the word <c>Name</c> at the button <c>Which</c> (<c>Op</c> <c>hide</c> hides it).
/// <c>Show</c> has what is taken from Link, an item or rupees, shown on the screens that wait for it (<see cref="Blocks.ShowsTaken"/>), and what is
/// given to him where the game does not show it (<see cref="Blocks.ShowsGiven"/>): false for a gift whose author wants none, null for one no one was asked about.
public sealed record BlockAction(string Kind, string Text = "", string Name = "", string Number = "", string Op = "", BlockPlace? At = null,
    string? Which = null, string? Within = null, Dictionary<string, string>? Inputs = null, bool? Show = null, string? Icon = null, string? Caption = null);

/// <summary>
/// An input of a function: its name, used in the function's boxes as <c>{name}</c>, and what it is when a rule gives it no value (empty: a rule has to).
/// <c>List</c> is what it is a list of (<see cref="Blocks.ListKinds"/>), null for one value; a list's names are one text with commas.
/// </summary>
public sealed record BlockInput(string Name, string Value = "", string? List = null);

/// <summary>
/// Where something happens. <c>Kind</c> <c>link</c>: <c>Distance</c> metres to Link's <c>Side</c> (<c>front</c>, <c>behind</c>,
/// <c>left</c>, <c>right</c>, <c>above</c>, or <c>x</c>: along the map's x axis, as format 4's spawn was); <c>point</c>: the
/// point <c>X</c>, <c>Y</c>, <c>Z</c> (game metres) of the map <c>Map</c>; <c>placement</c>: the same, taken from a placed actor
/// of that map (<c>Label</c> names it). <c>Facing</c>: <c>none</c> (the default way, +z), <c>link</c> (the way Link faces) or
/// <c>toward</c> (toward Link).
/// </summary>
public sealed record BlockPlace(string Kind = "link", string Side = "front", string Distance = "2", string Facing = "none",
    string Map = "", string X = "0", string Y = "0", string Z = "0", string Label = "");

/// <summary>
/// One sentence of the list: when, if, and, then. <c>Name</c> is the card's title; it is optional (older files have none),
/// and <see cref="Blocks.NameOf"/> gives the one to show. <c>Inputs</c> are a function's (null for none).
/// </summary>
public sealed record BlockRow(BlockTrigger When, ValueCondition If, List<BlockCondition> And, List<BlockAction> Then, string? Name = null,
    List<BlockInput>? Inputs = null)
{
    [JsonIgnore] public List<BlockInput> AllInputs => When.Kind == "function" ? Inputs ?? [] : [];
}

/// <summary>
/// An always rule about the damage of a hit (<c>rules.damageTaken</c> / <c>damageDealt</c>): the hits Link takes (<c>taken</c>)
/// or the hits everyone else takes (<c>dealt</c>), only from <c>From</c> (the type that dealt it, or empty for every hit) and,
/// for <c>dealt</c>, only to <c>Target</c>, and only hits dealt <c>With</c> a kind of damage (<see cref="BlockEvents.HitWith"/>,
/// such as <c>arrow</c>; empty for any). Each number is a text, empty when not used; <c>Add</c>, <c>Min</c> and <c>Max</c> are
/// quarter hearts (4 is one heart). <c>Then</c> is what else to do after each such hit lands, as a row's actions (null for
/// nothing): the rule changes the hit while the game works it out, so anything more waits for the hit, as a hit row does.
/// </summary>
public sealed record DamageBlock(string Side, string Target, string From, string Scale, string Add, string Min, string Max, string? Name = null,
    string With = "", List<BlockAction>? Then = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public List<BlockAction> AllThen => Then ?? [];
}

/// <summary>What a row's badge says: every option it uses was seen working, one is not confirmed yet, or it is not complete.</summary>
public enum RowBadge { Proven, Preview, Error }

/// <summary>The mod's blocks, as kept in <c>mod/.blocks/main.json</c>. <c>Written</c> is the hash of the code last written for
/// them, and <c>WrittenHelpers</c> of the helpers' file.</summary>
public sealed record BlockFile(int Format, List<BlockRow> Rows, string? Written, List<DamageBlock>? Rules = null,
    List<ActorTuning>? Tunings = null, string? WrittenHelpers = null)
{
    [JsonIgnore] public List<DamageBlock> AllRules => Rules ?? [];
    [JsonIgnore] public List<ActorTuning> AllTunings => Tunings ?? [];
}

/// <summary>
/// The code made from the rows and rules, the lines each one's code is on, and what is wrong with each. The lists hold the
/// event rows first and the damage rules after them. <c>Helpers</c> is the file of the functions the code calls (empty when
/// it needs none).
/// </summary>
public sealed record BlocksCode(string Text, IReadOnlyList<(int From, int To)?> Lines,
    IReadOnlyList<IReadOnlyList<string>> Problems, IReadOnlyList<string> Warnings, string Helpers = "");

/// <summary>What writing the generated script did.</summary>
public sealed record BlocksSync(BlocksCode Code, bool Written, string Message);
