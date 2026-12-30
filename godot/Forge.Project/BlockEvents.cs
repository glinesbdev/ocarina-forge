namespace OcarinaForge.Project;

/// <summary>
/// One thing an event brings: its name (<c>hit:amount</c>), which stands in braces in a text and is what a condition on it has as
/// its subject, the code that reads it from the event (<c>e.amount</c>), and, when a condition can test it, its words and
/// whether it is a number or a name. What it is named after goes as in <see cref="GameValues"/>.
/// </summary>
/// <param name="Code">The code that reads it from the event, <c>e</c>.</param>
/// <param name="Words">Its words in a condition ("what hit it"); empty when a condition does not test it.</param>
/// <param name="Number">A number (compared more than / less than) rather than a name (is / is not).</param>
/// <param name="Hint">The value box's placeholder, and <paramref name="Tip"/> its tooltip.</param>
/// <param name="Status">How far reading it was seen to work, apart from its trigger's (what hit was seen; whose hit was seen wrong), and <paramref name="Note"/> why.</param>
/// <param name="Choices">The names it can be, each with what it means, when it is one of a fixed list (whose hit, what it was hit
/// with); null when any name goes (an actor's type).</param>
/// <param name="Module">The API's module the event is of, whose <c>.read</c> permission reading it needs; empty for what the mod's own scripts tell.</param>
/// <param name="Shows">It is the name the game shows the player of what <paramref name="Code"/> has the file of (<see cref="GameValue.Shows"/>). Else null.</param>
public sealed record EventField(string Name, string Code, string Words = "", bool Number = false, string Hint = "", string Tip = "",
    BlockStatus Status = BlockStatus.Preview, string Note = "Not seen in a game yet.", (string Name, string Note)[]? Choices = null,
    string Module = "actors", string? Shows = null)
{
    public bool Testable => Words.Length > 0;

    /// <summary>Whether a name is one this field can be: any for a field with no fixed list.</summary>
    public bool Allows(string name) => Choices is null || Choices.Any(choice => choice.Name == name) || (Name == "hit:with" && BlockEvents.HitItemOf(name) is not null);

    /// <summary>Reading it as a block: its words, the API, and its own status.</summary>
    public BlockKind Read => new(Name, Words, Code + " of the event" + (Module.Length > 0 ? $" (longshot/{Module})" : ""),
        Module switch { "" => "none", "game" => "state.read", _ => Module + ".read" }, Status, Note);
}

/// <summary>
/// What a rule waits for: the trigger's id (kept in the file as <see cref="BlockTrigger.Kind"/>), its words, its block (API,
/// permission, status), what its name box takes, the code that listens, and what the event brings (<see cref="EventField"/>):
/// what its texts can show and its conditions test. One catalog (<see cref="BlockEvents"/>) for every trigger, so a new event is one
/// entry, and a field of an event ("what hit it") is tested by the same condition rows as any value.
/// </summary>
/// <param name="Arg">What the name box names: <c>flag</c>, <c>map</c>, <c>item</c>, <c>equipment</c>, <c>area</c>, <c>song</c>, <c>doing</c> (<see cref="GameDoing"/>), a number (<see cref="BlockEvents.NumberArg"/>) or <c>actor</c> (an actor's file); empty for none. Some can be several names (<see cref="TakesList"/>).</param>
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
    public string[] Holes => [.. Fields.Select(item => item.Name)];

    /// <summary>Whether the name box takes several names (<see cref="Blocks.NamesOf"/>), any one of which the rule is for.</summary>
    public bool TakesList => Arg is "actor" or "item" or "map" or "area";
}

/// <summary>
/// An item of Link's a hit can be dealt with. Longshot tells a hit's kind of damage and, for a bomb, what hit, so an item is told
/// by those and by what Link has as the hit lands.
/// </summary>
/// <param name="Kind">Its kind of damage (<see cref="BlockEvents.HitWith"/>); empty for a mod's sword, which may be a small or a large one.</param>
/// <param name="Source">The type of what hit, when that names it (a bomb, a Bombchu); else empty.</param>
/// <param name="Now">The code that tells it from the others of its kind by what Link has then; empty when its kind is its own.</param>
public sealed record HitItem(string Name, string Note, string Kind, string Source = "", string Now = "")
{
    /// <summary>The code that tests that a hit (<c>e</c>) was dealt with it.</summary>
    public string Code => string.Join(" && ", new[]
    {
        Kind.Length > 0 ? $"e.damageType === \"{Kind}\"" : "(e.damageType === \"smallWeapon\" || e.damageType === \"largeWeapon\")",
        "e.sourceKind === \"player\"", Source.Length > 0 ? $"e.sourceType === \"{Source}\"" : "", Now,
    }.Where(part => part.Length > 0));
}

/// <summary>The catalog of what rules wait for.</summary>
public static partial class BlockEvents
{
    /// <summary>
    /// What a hit can be dealt with: Longshot's <c>DamageType</c> names (the game's own kinds of damage), each with the things
    /// of the game that deal it, as Longshot's runs read them (its docs/dev/reference/actors.md, 2026-12-04 and 05). One list
    /// for a hit's field and a damage rule's "with", so a thing is picked by the same name everywhere. A hit with no blow or
    /// shot (a fall, fire on the ground, a mod's scripted hit) has none.
    /// </summary>
    public static readonly (string Name, string Note)[] HitWith =
    [
        ("smallWeapon", "Link's sword: the Kokiri Sword, the Master Sword, a charged blow too"),
        ("largeWeapon", "a Deku Stick or the Biggoron's Sword"),
        ("slingshotBullet", "the Slingshot's seeds"),
        ("arrow", "the Bow's arrows: fire and light arrows too"),
        ("bomb", "a bomb's or a bombchu's blast"),
        ("hammer", "the Megaton Hammer"),
        ("boomerang", "the Boomerang, where it deals damage (most enemies it only stuns)"),
        ("hookshot", "the Hookshot or the Longshot, where it deals damage (most enemies it only stuns)"),
        ("fire", "Din's Fire (not a fire arrow, which is arrow)"),
        ("body", "an enemy's blow or shot: a charge, a bite, a rock"),
        ("durability", "a Deku Stick breaking"),
        ("thrustWeapon", "a thrust (the game's own kind; not seen in a run)"),
        ("shield", "a shield (the game's own kind; not seen in a run)"),
        ("impulse", "an impulse (the game's own kind; not seen in a run)"),
        ("shockwave", "a shockwave (the game's own kind; not seen in a run)"),
        ("beam", "a beam (the game's own kind; not seen in a run)"),
        ("spike", "spikes (the game's own kind; not seen in a run)"),
        ("bottle", "a bottle (the game's own kind; not seen in a run)"),
    ];

    /// <summary>What a hit's <c>with</c> name means, or null for a name not in <see cref="HitWith"/>.</summary>
    public static string? HitWithNote(string name) => HitWith.FirstOrDefault(item => item.Name == name).Note;

    /// <summary>
    /// The things of Link's that deal damage, by the names the item and equipment blocks use, each told apart from the others
    /// by its kind of damage and what else sets it apart (<see cref="HitItem"/>). The Deku Nut is not one: its hit is of 0.
    /// </summary>
    public static readonly HitItem[] HitItems =
    [
        new("Weapon_Sword_Kokiri", "the Kokiri Sword", "smallWeapon", Now: Sword("Weapon_Sword_Kokiri")),
        new("Weapon_Sword_Master", "the Master Sword", "smallWeapon", Now: Sword("Weapon_Sword_Master")),
        new("Weapon_Sword_Giant", "the Giant's Knife", "largeWeapon", Now: Sword("Weapon_Sword_Giant")),
        new("Weapon_Sword_BrokenGiant", "the Giant's Knife, broken", "largeWeapon", Now: Sword("Weapon_Sword_BrokenGiant")),
        new("Weapon_Sword_Biggoron", "the Biggoron's Sword", "largeWeapon", Now: Sword("Weapon_Sword_Biggoron")),
        new("Item_DekuStick", "a Deku Stick", "largeWeapon",
            Now: "![\"Weapon_Sword_Giant\", \"Weapon_Sword_BrokenGiant\", \"Weapon_Sword_Biggoron\"].includes(worn(\"Weapon\"))"),
        new("Weapon_Range_SlingShot", "the Slingshot", "slingshotBullet"),
        new("Weapon_Range_Bow", "the Bow, with normal arrows", "arrow", Now: "!ready(\"Item_Arrow_Fire\", \"Item_Arrow_Ice\", \"Item_Arrow_Light\")"),
        new("Item_Arrow_Fire", "Fire Arrows", "arrow", Now: "ready(\"Item_Arrow_Fire\")"),
        new("Item_Arrow_Ice", "Ice Arrows", "arrow", Now: "ready(\"Item_Arrow_Ice\")"),
        new("Item_Arrow_Light", "Light Arrows", "arrow", Now: "ready(\"Item_Arrow_Light\")"),
        new("Item_Bomb", "a bomb", "bomb", Source: "Item_Bomb"),
        new("Item_Bombchu", "a Bombchu", "bomb", Source: "Item_Bombchu"),
        new("Item_Hammer", "the Megaton Hammer", "hammer"),
        new("Item_Boomerang", "the Boomerang, where it deals damage (most enemies it only stuns)", "boomerang"),
        new("Item_Hookshot", "the Hookshot, where it deals damage (most enemies it only stuns)", "hookshot", Now: "held(\"Item_Longshot\") === 0"),
        new("Item_Longshot", "the Longshot, where it deals damage (most enemies it only stuns)", "hookshot", Now: "held(\"Item_Longshot\") > 0"),
        new("Item_DinFire", "Din's Fire", "fire"),
    ];

    static string Sword(string name) => $"worn(\"Weapon\") === \"{name}\"";

    /// <summary>The item a hit's <c>with</c> names; a sword of a mod's own (<c>Weapon_Sword_...</c>) is one too. Null for a kind of damage or no item.</summary>
    public static HitItem? HitItemOf(string name) => HitItems.FirstOrDefault(item => item.Name == name)
        ?? (System.Text.RegularExpressions.Regex.IsMatch(name, @"^Weapon_Sword_\w+$") ? new HitItem(name, "a sword of a mod's own", "", Now: Sword(name)) : null);

    /// <summary>What a hit's <c>with</c> offers: Link's items, then the game's kinds of damage (any sword, an enemy's blow...).</summary>
    public static readonly (string Name, string Note)[] HitThings = [.. HitItems.Select(item => (item.Name, item.Note)), .. HitWith];

    /// <summary>Why a hit with an item is not confirmed, and how the item is told.</summary>
    public const string HitItemNote = "Longshot tells a hit's kind of damage, not the item: which sword is the one Link wears as it lands, which "
        + "arrow the one he has ready, and the Longshot stands for the Hookshot once he has it. Not run in a game yet.";

    const string SeenWithBlocks = "Seen in game runs (2026-12-07, Longshot v4.0.0 and later): Link's sword on a Wolfos read player and smallWeapon, a Wolfos's claw on Link other and body, and rules tested on each ran only for theirs. Needs a Longshot with MagicBeanDev/Longshot#3231 (v4.0.0).";

    const string AnyActor = "The actor's file, such as Enemy_Octorok (pick one from the list); empty means every actor.";

    /// <summary>What an event of an actor brings of it: which it is, and its health at that moment.</summary>
    /// <param name="left">The code of its health, where the event says it; null for an actor that has none left.</param>
    static EventField[] Actor(string? left = "(actors.info(e.actor)?.life ?? 0)") =>
    [
        new("actor:name", "e.file", Shows: "actor"), new("actor:file", "e.file"), new("actor:key", "e.key"),
        .. left is null ? [] : new EventField[]
        {
            new("actor:health", left, "its health", true, "number", "In the game's own life points, after the hit when it is hit: 0 when that was deadly. An actor that cannot be hurt has 0."),
            new("actor:maxHealth", "(actors.info(e.actor)?.maxLife ?? 0)", "its most health", true, "number", "In the game's own life points. An actor that cannot be hurt has 0."),
        },
    ];

    static readonly EventField[] HitFields =
    [
        new("hit:amount", "e.amount", "the hit's size", true, "number",
            "In the game's own life points, after the mods' damage rules (Link's are quarter hearts: 4 is a heart).",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot and sword read 1 on a Tektite, a charged sword 2."),
        new("hit:source", "e.sourceType", "what hit", false, "type",
            "The game's name for what hit, as Longshot reads it: the attacker (Link is Player), or the projectile (Item_Bomb). A blow "
            + "or a seed from Link names him whatever he used: to tell his weapons apart, test what it was hit with. Write {hit:source} to "
            + "the log to see the names your hits have.",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot, sword and charged sword all read Player (him, not his weapon)."),
        new("hit:source:name", "e.sourceType", Shows: "actor"),
        new("hit:owner", "e.ownerType", "who dealt it", false, "type",
            "The game's name for who threw, shot or struck it (Link is Player). To test that Link dealt a hit, test who dealt it is Player.",
            BlockStatus.Proven, "Seen in a game run (2026-12-04): Link's slingshot, sword and charged sword all read Player."),
        new("hit:owner:name", "e.ownerType", Shows: "actor"),
        new("hit:kind", "e.sourceKind", "whose hit", false, "player or other",
            "player: Link dealt it (a blow, a shot, a bomb); other: anyone else, or nothing (a fall, a Deku Stick breaking).",
            BlockStatus.Proven, SeenWithBlocks, [("player", "Link dealt it"), ("other", "anyone else, or no one")]),
        new("hit:with", "e.damageType", "what it was hit with", false, "item, or kind of damage",
            "An item of Link's, such as Weapon_Sword_Master or Item_Bomb, or one of the game's kinds of damage, such as smallWeapon for "
            + "any one-handed sword or body for an enemy's blow (pick one from the list). A hit with no blow or shot (a fall, a mod's "
            + "scripted hit) has none. {hit:with} in the log is the kind of damage.",
            BlockStatus.Proven, SeenWithBlocks, HitThings),
    ];

    /// <summary>
    /// What a block did to the actor that blocked: Longshot's <c>GuardReaction</c> names, as its runs saw them (its
    /// docs/dev/reference/actors.md, "A blocked hit", 2026-12-05), and <c>other</c> for a reaction Longshot does not name yet
    /// (its null).
    /// </summary>
    public static readonly (string Name, string Note)[] BlockReactions =
    [
        ("held", "the guard held: a rock on Link's shield, a hit his Nayru's Love took, a Wolfos blocking his sword"),
        ("staggered", "it was staggered: a Skulltula turning Link's sword away"),
        ("knockedBack", "it was knocked back: a heavy blow on Link's shield or his Nayru's Love"),
        ("other", "a reaction Longshot does not name yet"),
    ];

    /// <summary>What a run showed of who dealt a blocked hit, and the Longshot it needs.</summary>
    public const string NeedsGuardSource = "Needs a Longshot with MagicBeanDev/Longshot#3442 (merged 2026-12-07 as f11da3bc8). "
        + "Seen in a game run (2026-12-07, Longshot main f11da3bc8, the guard-test mod driven over the control bridge): a Wolfos's blow on Link's shield read Enemy_Wolfos, Enemy_Wolfos, other; a Wolfos blocking his sword "
        + "Weapon_Sword_Master, Player, player; a rule on each ran only for its own.";

    /// <summary>
    /// Who dealt a blocked hit, as a hit has it (the same names, words and code, so one condition reads both): Longshot's
    /// <c>ActorGuard</c> <c>sourceType</c>, <c>ownerType</c> and <c>sourceKind</c> (#3442). One difference from a hit: Link's
    /// blocked blow names his sword (<c>Weapon_Sword_Master</c>), not him.
    /// </summary>
    static readonly EventField[] GuardSourceFields =
    [
        new("hit:source", "e.sourceType", "what hit", false, "type",
            "The game's name for what was blocked, as Longshot reads it: the attacker's body (Enemy_Wolfos), its shot (an Octorok's "
            + "rock is ScrubDeku_DekuNut), or Link's sword (Weapon_Sword_Master: at a block his blow names the sword, not him). Write "
            + "{hit:source} to the log to see the names your blocks have.",
            BlockStatus.Proven, NeedsGuardSource),
        new("hit:source:name", "e.sourceType", Shows: "actor"),
        new("hit:owner", "e.ownerType", "who dealt it", false, "type",
            "The game's name for who threw, shot or struck what was blocked (Link is Player; an Octorok for its rock). To test that "
            + "an enemy blocked Link, test who dealt it is Player.",
            BlockStatus.Proven, NeedsGuardSource),
        new("hit:owner:name", "e.ownerType", Shows: "actor"),
        new("hit:kind", "e.sourceKind", "whose hit", false, "player or other",
            "player: Link dealt the blocked hit; other: anyone else. A blocked hit whose attacker Longshot could not read is neither.",
            BlockStatus.Proven, NeedsGuardSource, [("player", "Link dealt it"), ("other", "anyone else")]),
    ];

    static readonly EventField[] BlockFields =
    [
        new("hit:reaction", "(e.reaction ?? \"other\")", "what the block did to it", false, "reaction",
            "What the block did to the actor that blocked: held (the guard held), staggered, knockedBack, or other for one "
            + "Longshot does not name yet (pick one from the list). Write {hit:reaction} to the log to see your blocks'. A hit "
            + "Nayru's Love takes reads held too; add what took it is guard for a shield alone.",
            BlockStatus.Proven, "Seen in a game run (2026-12-06, Longshot main 6c06d9810): held ran for a hit on Link's held "
            + "shield and for one his Nayru's Love took.", BlockReactions),
        new("hit:took", "(e.nayrusLove ? \"nayrusLove\" : \"guard\")", "what took it", false, "nayrusLove or guard",
            "nayrusLove: Link's Nayru's Love took the hit; guard: a shield or an enemy's guard did (for which shield Link blocked with, test what he blocked with).",
            BlockStatus.Proven, "Seen in game runs (2026-12-07): nayrusLove for two of Link's blocks under Nayru's Love (the blocks-test "
            + "mod), guard for his shield on a Wolfos and a Wolfos guarding (the guard-test mod, Longshot main f11da3bc8).",
            [("nayrusLove", "Link's Nayru's Love took the hit"), ("guard", "a shield or an enemy's guard took it")]),
        .. GuardSourceFields,
    ];

    /// <summary>
    /// What Link blocked with, in one: Nayru's Love when it took the hit, else the shield he wears then (the game's block does
    /// not name it). Only for Link's own blocks; an enemy's guard has no shield to name.
    /// </summary>
    static readonly EventField Blocker = new("hit:blocker", "(e.nayrusLove ? \"nayrusLove\" : worn(\"Shield\"))", "what he blocked with", false,
        "shield or nayrusLove",
        "The game's name for the shield he wears, such as Weapon_Shield_Hylian, or nayrusLove when Nayru's Love took the hit: pick one "
        + "from the list. A hit guarded with a two-handed sword may read as the shield he wears.",
        BlockStatus.Proven, "Seen in game runs (2026-12-23, Longshot nightly 1759): is a shield, is Nayru's Love, is not Nayru's Love, and the "
        + "log's line for it.");

    /// <summary>What a change of Link's equipment brings: Longshot's <c>EquipmentChangedEvent</c>, its null as "none".</summary>
    static readonly EventField[] EquipmentFields =
    [
        new("equipment:slot", "e.slot", "what changed", false, "weapon, shield ...",
            "Which of the things Link wears changed (pick one from the list).", Choices:
            [
                ("weapon", "his sword"), ("shield", "his shield"), ("tunic", "his tunic"),
                ("accessory", "the mask or the Lens of Truth (put on or taken off)"), ("boots", "the Iron or Hover Boots (put on or taken off)"),
            ], Module: "items"),
        new("equipment:now", "(e.item ?? \"none\")", "what he wears there now", false, "name",
            "The game's name for it, such as Weapon_Shield_Hylian (pick one from the list), or none.", Module: "items"),
        new("equipment:now:name", "e.item", Module: "items", Shows: "item"),
        new("equipment:was", "(e.was ?? \"none\")", "what he wore there before", false, "name",
            "The game's name for it, such as Weapon_Shield_Deku (pick one from the list), or none.", Module: "items"),
        new("equipment:was:name", "e.was", Module: "items", Shows: "item"),
    ];

    public static readonly BlockEvent[] All =
    [
        new("flag", "a game flag changes", Blocks.FlagChanges, "flag", true, "when({0}, (e) => {", "", "", "",
            "{0}", "New rule", "flag name", "The game's name for the flag, such as Shop_SelectItemIndex or PlayerStatus.Life.",
            "{flag:name}: {flag:previous} -> {flag:value}",
            [new("flag:name", ""), new("flag:value", "e.value", Number: true), new("flag:previous", "e.previous", Number: true)]),
        new("map", "a map has loaded", Blocks.MapLoads, "map", false, "mapLoaded.on((e) => {", "", "", "e.map === {0}",
            "When {0} loads", "When a map loads", "any map",
            "The game's name for a map, with its age, such as KokiriForest_Child: pick one from the list. Empty means every map.",
            "{map:file} loaded (from {map:from})",
            [new("map:name", "e.map", Shows: "map"), new("map:file", "e.map"), new("map:from:name", "e.from", Shows: "map"), new("map:from", "e.from")]),
        new("item", "Link gets an item", Blocks.ItemGranted, "item", false, "items.granted.on((e) => {", "", "", "e.item === {0}",
            "When Link gets {0}", "When Link gets an item", "any item", "The game's own name for an item, such as Item_Bomb. Empty means every item.",
            "got {item:got} of {item:file}",
            [new("item:name", "e.item", Shows: "item"), new("item:file", "e.item"), new("item:got", "e.count", Number: true)]),
        OwnItemUsed(),
        new("equipment", "Link's equipment changes", Blocks.EquipmentChanges, "equipment", false, "items.equipmentChanged.on((e) => {", "", "",
            "(e.item ?? \"none\") === {0}",
            "When Link's equipment changes to {0}", "When Link's equipment changes", "to anything",
            "What he puts on, by the game's name, such as Weapon_Shield_Hylian: pick one from the list. Empty means every change. "
            + "What he wears as a save loads is not a change.",
            "{equipment:slot}: {equipment:was} -> {equipment:now}",
            EquipmentFields),
        new("actor", "an actor appears", Blocks.ActorAppears, "actor", true, "actors.spawned.on((e) => {", "{ file: {0} }", "", "",
            "When {0} appears", "When an actor appears", "actor's file",
            "The actor's file, such as Enemy_Octorok: the rule runs as each one appears (the game makes actors away from "
            + "Link only as he comes near, so a map-loaded rule misses them). Pick one from the list.",
            "{actor:file} appeared", Actor()),
        new("hit", "an actor is hit", Blocks.ActorHit, "actor", false, "actors.damaged.on((e) => {", "{ file: {0} }", "", "",
            "When {0} is hit", "When an actor is hit", "any actor", AnyActor,
            "{actor:file} was hit by {hit:source} for {hit:amount}, {actor:health} left",
            [.. HitFields, .. Actor("e.life")]),
        // (by an actor: who dealt the hit or what hit him, so an Octorok's rock counts as the Octorok's and as the rock's)
        new("link-hit", "Link is hit", Blocks.LinkHit, "actor", false, "actors.damaged.on((e) => {", "", "{ type: \"Player\" }",
            "(e.ownerType === {0} || e.sourceType === {0})",
            "When Link is hit by {0}", "When Link is hit", "by any actor",
            "Who dealt the hit or what hit him, by the game's name, such as Enemy_Octorok (its rock counts too) or Player for "
            + "his own bomb (pick one from the list); empty means every hit.",
            "Link was hit by {hit:source} for {hit:amount}, {link:health} left",
            [.. HitFields, new("link:health", "e.life", "the health it left him", true, "number", "In the game's own life points, 4 to a heart: 0 when the hit was deadly.")]),
        new("blocks", "an actor blocks a hit", Blocks.ActorBlocks, "actor", false, "actors.guarded.on((e) => {", "{ file: {0} }", "", "",
            "When {0} blocks a hit", "When an actor blocks a hit", "any actor", AnyActor,
            "{actor:file} blocked a hit: {hit:reaction}, taken by {hit:took}",
            [.. BlockFields, .. Actor()]),
        // (from an actor: who dealt the blocked hit or what was blocked, as Link is hit by one: an Octorok's rock counts as both)
        new("link-blocks", "Link blocks a hit", Blocks.LinkBlocks, "actor", false, "actors.guarded.on((e) => {", "", "{ type: \"Player\" }",
            "(e.ownerType === {0} || e.sourceType === {0})",
            "When Link blocks a hit from {0}", "When Link blocks a hit", "from any actor",
            "Who dealt the blocked hit or what it was, by the game's name, such as Enemy_Octorok (its rock counts too) (pick one "
            + "from the list); empty means every block. Needs a Longshot with MagicBeanDev/Longshot#3442.",
            "Link blocked a hit: {hit:reaction}, taken by {hit:took}",
            [Blocker, .. BlockFields]),
        new("died", "actors are defeated", Blocks.ActorDefeated, "actor", false, "actors.died.on((e) => {", "{ file: {0} }", "", "",
            "When {0} is defeated", "When an actor is defeated", "any actor",
            "The actor's file, such as Enemy_Octorok (pick one from the list); empty means every actor. Add more with the +. Any of these: the rule "
            + "runs each time one of them is defeated. All of these: it runs once, as the last of them falls and none is left standing here. "
            + "Two placed actors with the same file are the same here: an actor of your own for each tells them apart.",
            "{actor:file} was defeated", Actor(null)),
        // (what is heard of a hit on something that cannot be hurt: its hit animation, see PlayedAnimations)
        new("animation", "an actor plays an animation", Blocks.ActorAnimates, "actor", true, "actors.animated.on((e) => {", "{ file: {0} }", "", "",
            "When {0} plays an animation", "When an actor plays an animation", "actor's file",
            "The actor's file, such as Obj_AttentionRock_A_02. Test \"which animation\", or the rule runs at every one it plays, its waiting too.",
            "{actor:file} plays {actor:animation}",
            [new("actor:animation", "e.name", "which animation", false, "name",
                "The game's name for it, such as Damage: pick one from the list (the ones the actor's own behaviour asks for by name), or write "
                + "{actor:animation} to the log to see what it plays.",
                BlockStatus.Proven, "Seen in a game run (2026-12-24, nightly-1759): Damage, for a hit on Obj_AttentionRock_A_02."), .. Actor()]),
        // (not an event of the game: the mod's own cutscenes say it, see Cutscenes)
        new("cutscene", "a cutscene ends", Blocks.CutsceneEnds, "cutscene", false, "cutscenes.ended.on((e) => {", "", "", "e.cutscene === {0}",
            "When the cutscene {0} ends", "When a cutscene ends", "any cutscene",
            "One of this mod's cutscenes: pick one from the list, or make one in the Cutscenes tab. Empty means whichever ends.",
            "{cutscene:name} {cutscene:how}",
            [new("cutscene:name", "e.cutscene"), new("cutscene:how", "e.how", "how it ended", false, "finished, skipped ...",
                "finished: it played to its end; skipped: the player skipped it; stopped: a map load or one of the game's own events ended it.",
                BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet.",
                [("finished", "it played to its end"), ("skipped", "the player skipped it"), ("stopped", "a map load, one of the game's own events or a script ended it")], "")]),
        // (nor this: a key of the cutscene's timeline)
        new("moment", "a cutscene reaches a moment", Blocks.CutsceneReaches, "cutscene", false, "cutscenes.reached.on((e) => {", "", "", "e.cutscene === {0}",
            "When the cutscene {0} reaches a moment", "When a cutscene reaches a moment", "any cutscene",
            "One of this mod's cutscenes. Test \"which moment\", or the rule runs at each. A moment is a key on the cutscene's timeline: Add, then Tell scripts and blocks, in the Cutscenes tab. "
            + "The game takes no changes while its event plays: a change to a flag, Link or an actor waits for the cutscene to end. What is to change at the moment itself goes on the timeline.",
            "{cutscene:name} reaches {cutscene:moment}",
            [new("cutscene:moment", "e.moment", "which moment", false, "half way ...",
                "The moment's name, as it is on the cutscene's timeline: pick one from the list.",
                BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet.", Module: ""),
             new("cutscene:name", "e.cutscene")]),
        .. Talks(), Quest(), Screen(), PromptPressed(),
        .. More(),
        // (not an event of the game: a function of the mod's, made by Blocks.Compile and run by the "run" action)
        new("function", "a rule runs this function", Blocks.FunctionRuns, "function", true, "", "", "", "",
            "Function {0}", "New function", "function's name",
            "A name of your own, such as heal Link. A rule runs it with the action \"run a function\". It cannot test or log what "
            + "the rule's event brought (the hit's size, the item): only what any rule can read, and its own inputs, which the rule can give what its event brought ({hit:amount}, {item:file}).",
            "the function ran", []),
    ];

    public static BlockEvent? Of(string kind) => All.FirstOrDefault(item => item.Kind == kind);

    /// <summary>The event of a trigger kind; a kind no Forge knows reads as a flag's, as it always has.</summary>
    public static BlockEvent For(string kind) => Of(kind) ?? All[0];

    /// <summary>The field a condition's subject names (<c>hit:amount</c>) on this trigger; null when it is not one of its fields.</summary>
    public static EventField? Field(string kind, string subject) => For(kind).Fields.FirstOrDefault(field => field.Testable && field.Name == subject);

    /// <summary>The field a subject names, on whichever event has it (its words are the same on each); null for none.</summary>
    public static EventField? AnyField(string subject) => All.SelectMany(item => item.Fields).FirstOrDefault(field => field.Testable && field.Name == subject);
}
