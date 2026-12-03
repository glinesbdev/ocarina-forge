using System.Text.Json.Serialization;

namespace OcarinaForge.Project;

/// <summary>How far a block has been seen to work.</summary>
public enum BlockStatus
{
    /// <summary>Run in a game by the owner.</summary>
    Proven,
    /// <summary>In Longshot's docs, not run by us.</summary>
    Documented,
    /// <summary>Marked Preview or limited by Longshot's own docs.</summary>
    Preview,
}

/// <summary>A block of the palette: what it is called, the API it compiles to, the permission it needs.</summary>
public sealed record BlockKind(string Id, string Title, string Api, string Permission, BlockStatus Status, string Note);

/// <summary>
/// What a rule waits for. <c>Kind</c> is <c>flag</c> (a game flag changes; <c>Arg</c> is its name), <c>map</c> (a map has
/// loaded; <c>Arg</c> the map's name, or empty for any) or <c>item</c> (an item reached Link; <c>Arg</c> the item, or empty for any).
/// </summary>
public sealed record BlockTrigger(string Kind, string Arg);

/// <summary>"If the new value is more than 0." <c>Op</c> is <c>any</c> (no condition), <c>gt</c>, <c>lt</c> or <c>eq</c>. For a flag trigger only.</summary>
public sealed record ValueCondition(string Op, string Value);

/// <summary>"And the flag X is more than N" (the flag as it is when the rule runs). <c>Op</c> is <c>gt</c>, <c>lt</c> or <c>eq</c>.</summary>
public sealed record FlagCondition(string Flag, string Op, string Value);

/// <summary>
/// One thing a rule does. <c>Kind</c>: <c>log</c> (<c>Text</c>), <c>set-flag</c> (<c>Name</c> the flag, <c>Number</c> its value),
/// <c>give-item</c> and <c>take-item</c> (<c>Name</c> the item, <c>Number</c> how many), <c>spawn</c> (<c>Name</c> the actor's
/// type, <c>Number</c> metres from Link) and <c>link</c>: one of Link's properties (<c>Name</c>: <c>hearts</c> or <c>rupees</c>)
/// set to, increased by or decreased by <c>Number</c> (<c>Op</c>: <c>set</c>, <c>add</c> or <c>sub</c>), kept within Link's limits
/// when it runs. Format 2 had <c>set-life</c> and <c>set-rupees</c>; they are read as <c>link</c> with <c>set</c>.
/// </summary>
public sealed record BlockAction(string Kind, string Text = "", string Name = "", string Number = "", string Op = "");

/// <summary>
/// One sentence of the list: when, if, and, then. <c>Name</c> is the card's title; it is optional (older files have none),
/// and <see cref="Blocks.NameOf"/> gives the one to show.
/// </summary>
public sealed record BlockRow(BlockTrigger When, ValueCondition If, List<FlagCondition> And, List<BlockAction> Then, string? Name = null);

/// <summary>
/// An always rule about the damage of a hit (<c>rules.damageTaken</c> / <c>damageDealt</c>): the hits Link takes (<c>taken</c>)
/// or the hits everyone else takes (<c>dealt</c>), only from <c>From</c> (the type that dealt it, or empty for every hit) and,
/// for <c>dealt</c>, only to <c>Target</c>. Each number is a text, empty when not used; <c>Add</c>, <c>Min</c> and <c>Max</c> are
/// quarter hearts (4 is one heart).
/// </summary>
public sealed record DamageBlock(string Side, string Target, string From, string Scale, string Add, string Min, string Max, string? Name = null);

/// <summary>What a row's badge says: how far its blocks have been seen to work, or that it is not complete.</summary>
public enum RowBadge { Proven, Documented, Preview, Error }

/// <summary>The mod's blocks, as kept in <c>mod/.blocks/main.json</c>. <c>Written</c> is the hash of the code last written for them.</summary>
public sealed record BlockFile(int Format, List<BlockRow> Rows, string? Written, List<DamageBlock>? Rules = null)
{
    [JsonIgnore] public List<DamageBlock> AllRules => Rules ?? [];
}

/// <summary>
/// The code made from the rows and rules, the lines each one's code is on, and what is wrong with each. The lists hold the
/// event rows first and the damage rules after them.
/// </summary>
public sealed record BlocksCode(string Text, IReadOnlyList<(int From, int To)?> Lines,
    IReadOnlyList<IReadOnlyList<string>> Problems, IReadOnlyList<string> Warnings);

/// <summary>What writing the generated script did.</summary>
public sealed record BlocksSync(BlocksCode Code, bool Written, string Message);
