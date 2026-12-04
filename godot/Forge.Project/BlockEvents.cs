namespace OcarinaForge.Project;

/// <summary>
/// One thing an event brings: its hole in a log line (<c>{amount}</c>), the code that reads it from the event (<c>e.amount</c>),
/// and, when a condition can test it, its words and whether it is a number or a name.
/// </summary>
/// <param name="Hole">The hole's name, a word.</param>
/// <param name="Code">The code that reads it from the event, <c>e</c>.</param>
/// <param name="Words">Its words in a condition ("what hit it"); empty when a condition does not test it.</param>
/// <param name="Number">A number (compared more than / less than) rather than a name (is / is not).</param>
/// <param name="Hint">The value box's placeholder, and <paramref name="Tip"/> its tooltip.</param>
/// <param name="Status">How far reading it was seen to work, apart from its trigger's (what hit was seen; whose hit was seen wrong), and <paramref name="Note"/> why.</param>
public sealed record EventField(string Hole, string Code, string Words = "", bool Number = false, string Hint = "", string Tip = "",
    BlockStatus Status = BlockStatus.Preview, string Note = "Not seen in a game yet.")
{
    public bool Testable => Words.Length > 0;

    /// <summary>Reading it as a block: its words, the API, and its own status.</summary>
    public BlockKind Read => new("event." + Hole, Words, Code + " of the event (longshot/actors)", "actors.read", Status, Note);

    /// <summary>The id of a condition on this field: <c>event.amount</c>.</summary>
    public string Subject => "event." + Hole;
}

/// <summary>
/// What a rule waits for: the trigger's id (kept in the file as <see cref="BlockTrigger.Kind"/>), its words, its block (API,
/// permission, status), what its name box takes, the code that listens, and what the event brings (<see cref="EventField"/>):
/// its log holes and the conditions on it. One catalog (<see cref="BlockEvents"/>) for every trigger, so a new event is one
/// entry, and a field of an event ("what hit it") is tested by the same condition rows as any value.
/// </summary>
/// <param name="Arg">What the name box names: <c>flag</c>, <c>map</c>, <c>item</c> or <c>actor</c> (an actor's file); empty for none.</param>
/// <param name="ArgNeeded">The rule needs a name (a flag, an actor's file); otherwise empty means any.</param>
/// <param name="Listen">The code that starts listening, up to the handler's <c>(e) =&gt; {</c>.</param>
/// <param name="Filter">The listen's filter for the name, with <c>{0}</c> for it (<c>{ file: {0} }</c>); empty when the name is tested in the handler.</param>
/// <param name="Fixed">The listen's filter when there is no name to filter by (<c>{ type: "Player" }</c>), or empty.</param>
/// <param name="Test">The code that tests the name in the handler, with <c>{0}</c> for it (<c>e.map === {0}</c>); empty when the filter does it.</param>
/// <param name="Title">The card's title with the name, with <c>{0}</c> for it, and <paramref name="AnyTitle"/> without.</param>
/// <param name="Log">The log line a new rule of this trigger starts with.</param>
public sealed record BlockEvent(string Kind, string Words, BlockKind Block, string Arg, bool ArgNeeded, string Listen, string Filter,
    string Fixed, string Test, string Title, string AnyTitle, string ArgHint, string ArgTip, string Log, EventField[] Fields)
{
    public string[] Holes => [.. Fields.Select(item => item.Hole)];
}

/// <summary>The catalog of what rules wait for.</summary>
public static class BlockEvents
{
    const string AnyActor = "The actor's file, such as Enemy_Octorok (pick one from the list); empty means every actor.";

    static readonly EventField[] HitFields =
    [
        new("amount", "e.amount", "the hit's size", true, "number",
            "In the game's own life points, after the mods' damage rules (Link's are quarter hearts: 4 is a heart).",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot and sword read 1 on a Tektite, a charged sword 2."),
        new("life", "e.life", "the life it left", true, "number", "In the game's own life points: 0 when the hit was deadly."),
        new("source", "e.sourceType", "what hit", false, "type",
            "The game's name for what hit, as Longshot reads it: the attacker (Link is Player). A hit from Link names him whatever he "
            + "used: his slingshot, sword and charged sword all read Player, so it cannot tell his weapons apart (Longshot does not "
            + "give the weapon yet: docs/longshot-needs.md). Write {source} to the log to see the names your hits have.",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot, sword and charged sword all read Player (him, not his weapon)."),
        new("owner", "e.ownerType", "who dealt it", false, "type",
            "The game's name for who threw, shot or struck it (Link is Player). To test that Link dealt a hit, test who dealt it is Player.",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot, sword and charged sword all read Player."),
        new("kind", "e.sourceKind", "whose hit", false, "player or other",
            "player: Link dealt it; other: anyone else, as Longshot reads it.",
            BlockStatus.LeftOut, "a game run (2026-12-04) read other for Link's slingshot, sword and charged sword, so it does not say who hit: "
            + "test who dealt it is Player instead. See docs/longshot-needs.md."),
    ];

    public static readonly BlockEvent[] All =
    [
        new("flag", "a game flag changes", Blocks.FlagChanges, "flag", true, "when({0}, (e) => {", "", "", "",
            "{0}", "New rule", "flag name", "The game's name for the flag, such as Shop_SelectItemIndex or PlayerStatus.Life.",
            "{flag}: {previous} -> {value}",
            [new("value", "e.value"), new("previous", "e.previous"), new("flag", "")]),
        new("map", "a map has loaded", Blocks.MapLoads, "map", false, "mapLoaded.on((e) => {", "", "", "e.map === {0}",
            "When {0} loads", "When a map loads", "any map",
            "The game's name for a map, with its age, such as KokiriForest_Child: pick one from the list. Empty means every map.",
            "{map} loaded (from {from})",
            [new("map", "e.map"), new("from", "e.from")]),
        new("item", "Link gets an item", Blocks.ItemGranted, "item", false, "items.granted.on((e) => {", "", "", "e.item === {0}",
            "When Link gets {0}", "When Link gets an item", "any item", "The game's own name for an item, such as Item_Bomb. Empty means every item.",
            "got {count} of {item}",
            [new("item", "e.item"), new("count", "e.count")]),
        new("actor", "an actor appears", Blocks.ActorAppears, "actor", true, "actors.spawned.on((e) => {", "{ file: {0} }", "", "",
            "When {0} appears", "When an actor appears", "actor's file",
            "The actor's file, such as Enemy_Octorok: the rule runs as each one appears (the game makes actors away from "
            + "Link only as he comes near, so a map-loaded rule misses them). Pick one from the list.",
            "{file} appeared",
            [new("file", "e.file"), new("key", "e.key")]),
        new("hit", "an actor is hit", Blocks.ActorHit, "actor", false, "actors.damaged.on((e) => {", "{ file: {0} }", "", "",
            "When {0} is hit", "When an actor is hit", "any actor", AnyActor,
            "{file} was hit by {source} for {amount}, {life} left",
            [new("file", "e.file"), new("key", "e.key"), .. HitFields]),
        new("link-hit", "Link is hit", Blocks.LinkHit, "", false, "actors.damaged.on((e) => {", "", "{ type: \"Player\" }", "",
            "", "When Link is hit", "", "",
            "Link was hit by {source} for {amount}, {life} left",
            HitFields),
        new("died", "an actor is defeated", Blocks.ActorDefeated, "actor", false, "actors.died.on((e) => {", "{ file: {0} }", "", "",
            "When {0} is defeated", "When an actor is defeated", "any actor", AnyActor,
            "{file} was defeated",
            [new("file", "e.file"), new("key", "e.key")]),
    ];

    public static BlockEvent? Of(string kind) => All.FirstOrDefault(item => item.Kind == kind);

    /// <summary>The event of a trigger kind; a kind no Forge knows reads as a flag's, as it always has.</summary>
    public static BlockEvent For(string kind) => Of(kind) ?? All[0];

    /// <summary>The field a condition's subject names (<c>event.amount</c>) on this trigger; null when it is not one of its fields.</summary>
    public static EventField? Field(string kind, string subject) =>
        subject.StartsWith("event.", StringComparison.Ordinal)
            ? For(kind).Fields.FirstOrDefault(field => field.Testable && field.Subject == subject) : null;

    /// <summary>Whether a subject names a field of an event (any event's).</summary>
    public static bool IsField(string subject) => subject.StartsWith("event.", StringComparison.Ordinal);

    /// <summary>The field a subject names, on whichever event has it (its words and code are the same on each); null for none.</summary>
    public static EventField? AnyField(string subject) =>
        All.SelectMany(item => item.Fields).FirstOrDefault(field => field.Testable && field.Subject == subject);

    /// <summary>The event that has a field with this subject first (for its block's status); null for none.</summary>
    public static BlockEvent? EventOf(string subject) =>
        All.FirstOrDefault(item => item.Fields.Any(field => field.Testable && field.Subject == subject));
}
