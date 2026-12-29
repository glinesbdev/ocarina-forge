namespace OcarinaForge.Project;

/// <summary>What names the one thing a value is of: nothing (Link's hearts), a flag, an item, an actor's file, a world state, a quest, or a screen.</summary>
public enum ValueArg { None, Flag, Item, Actor, WorldState, Quest, Screen }

/// <summary>
/// A value of the game a rule can test or change: Link's hearts, a flag, how many of an item he holds, an actor's health,
/// a world state. One catalog (<see cref="BlockValues"/>) says, for each, what names it, how it is compared and changed,
/// the words and hints the editor shows, and the log hole that reads it; the conditions, the one "change" action and the
/// log's holes all come from it, so a new value is one entry here, not a new kind of block.
/// </summary>
/// <param name="Id">The value's id: a condition's <c>Subject</c>, and the change action's value.</param>
/// <param name="Words">Its words in a list: "Link's hearts".</param>
/// <param name="Arg">What names the one thing it is of.</param>
/// <param name="CompareOps">The comparisons a condition on it takes; empty when it cannot be read.</param>
/// <param name="ChangeOps">The changes the change action takes (<c>set</c>, <c>add</c>, <c>sub</c>, <c>on</c>, <c>off</c>); empty when it cannot be changed.</param>
/// <param name="Hole">The log hole that reads it now (<c>{hearts}</c>), empty for none; only values with nothing to name have one.</param>
/// <param name="ArgHint">The name box's placeholder, and <paramref name="ArgTip"/> its tooltip.</param>
/// <param name="NumberHint">The amount box's placeholder (empty: no amount), and <paramref name="NumberTip"/> its tooltip.</param>
public sealed record BlockValue(string Id, string Words, ValueArg Arg, string[] CompareOps, string[] ChangeOps, string Hole,
    string ArgHint, string ArgTip, string NumberHint, string NumberTip)
{
    public bool Readable => CompareOps.Length > 0;
    public bool Changeable => ChangeOps.Length > 0;
}

/// <summary>The catalog of the values blocks test and change, and the mapping of a change to the actions the file keeps.</summary>
public static class BlockValues
{
    static readonly string[] Numbers = ["eq", "ne", "gt", "ge", "lt", "le"];
    static readonly string[] Changes = ["set", "add", "sub"];
    // Put on what Link has, put it on and give it first when he lacks it, or take off what he wears.
    static readonly string[] Wears = ["wear", "give", "off"];
    const string EquipHint = "what he puts on";
    const string EquipTip = "The game's own name: pick one from the list. \"If he has it\" does nothing (the log says why) when Link lacks it or cannot "
        + "use it at his age, as in the game's own menu. \"Given if he lacks it\" gives it to him to keep first; at the wrong age he keeps it and does not put it on.";
    const string WornTip = "The game's own name: pick one from the list. Nothing happens (the log says why) when Link lacks it or cannot use it at his age.";
    const string ItemTip = "The game's own name for the item, such as Item_Bomb, or an item of yours: pick one from the list.";
    const string ActorTip = "The actor's file, such as Enemy_Octorok: every one of them that is there when the rule runs changes. "
        + "The list offers only the actors that have what is chosen (a town character has no health), with the value they start with.";

    /// <summary>What a condition asks of some actors, with its words after their names.</summary>
    public static readonly (string Op, string Words)[] DefeatedAsks =
        [("all", "are all defeated"), ("any", "any of them is defeated"), ("notAll", "are not all defeated"), ("none", "none of them is defeated")];

    /// <summary>Every value, in the order the editor's lists show them.</summary>
    public static readonly BlockValue[] All =
    [
        new("hearts", "Link's hearts", ValueArg.None, Numbers, Changes, "hearts", "", "",
            "hearts", "In hearts, by quarters (0.5 is half a heart), never above his most. Set to 0 defeats him with the game's own deadly hit "
            + "(player.kill: his death plays, then a fairy or the game over) on a Longshot that has it; on one without it he is left at a quarter heart. "
            + "An increase or decrease keeps at least a quarter heart, so a block that takes hearts never kills him by surprise."),
        new("max-hearts", "Link's most hearts", ValueArg.None, Numbers, [], "maxHearts", "", "", "", ""),
        new("rupees", "Link's rupees", ValueArg.None, Numbers, Changes, "rupees", "", "",
            "rupees", "A whole number. Rupees stay from 0 to what Link's wallet holds."),
        new("max-rupees", "how many rupees Link's wallet holds", ValueArg.None, Numbers, [], "maxRupees", "", "", "", ""),
        new("magic", "Link's magic", ValueArg.None, Numbers, Changes, "magic", "", "",
            "magic", "A whole number, in the game's own magic points: a full meter read 480. Magic stays from 0 to his most "
            + "(PlayerStatus.MPMax, 0 before he has magic). It holds with Longshot v4.0.0 or later, which writes Link's own magic "
            + "record (pull request MagicBeanDev/Longshot#3123): an older one puts the game's own magic back on the next frame."),
        new("max-magic", "Link's most magic", ValueArg.None, Numbers, [], "maxMagic", "", "", "", ""),
        new("map", "the map", ValueArg.None, ["eq", "ne"], [], "map", "", "", "", ""),
        new("age", "Link's age", ValueArg.None, ["eq", "ne"], [], "age", "", "", "", ""),
        new("doing", "what the game is doing", ValueArg.None, ["eq", "ne"], [], "doing", "", "", "", ""),
        new("sword", "Link's sword", ValueArg.None, ["eq", "ne"], Wears, "sword", EquipHint, EquipTip, "", ""),
        new("shield", "Link's shield", ValueArg.None, ["eq", "ne"], Wears, "shield", EquipHint, EquipTip, "", ""),
        new("tunic", "Link's tunic", ValueArg.None, ["eq", "ne"], Wears, "tunic", EquipHint, EquipTip + " Take off puts his own Kokiri Tunic back on.", "", ""),
        // (a mask is not given: the Happy Mask Shop lends one at a time, and a gift would stand in for its loan)
        new("mask", "Link's mask", ValueArg.None, ["eq", "ne"], ["wear", "off"], "mask", EquipHint, WornTip + " A mask counts once the mask shop has lent it.", "", ""),
        new("boots", "Link's boots", ValueArg.None, ["eq", "ne"], Wears, "boots", EquipHint, EquipTip, "", ""),
        new("flag", "a flag", ValueArg.Flag, [.. Numbers, "true", "false"], ["true", "false", "set"], "",
            "flag", "The game's name for the flag, or one of your mod's own. Only a switch or a counter can be written.",
            "number", "A counter's new value, a whole number."),
        new("item", "how many Link holds of", ValueArg.Item, Numbers, ["add", "sub"], "", "item", ItemTip,
            "how many", "1 to 999. An increase gives him the items (they wait until the game can take them); a decrease takes "
            + "what he has, down to none."),
        new("item-most", "how many Link can carry of", ValueArg.Item, Numbers, [], "", "item", ItemTip + " Something limits rupees (his wallet), "
            + "what his bags hold (0 while he has no bag for it), magic beans, scrub seeds and gold tokens; of anything else it is always 0.", "", ""),
        new("actor-health", "an actor's health", ValueArg.Actor, [], Changes, "", "actor's file", ActorTip,
            "amount", "A whole number, in the game's own health points (an Octorok has 1, a Stalfos 18), kept up to the actor's most. "
            + "Set to 0, or a decrease that reaches 0, defeats it (a hit from Link through the game's own damage, so its death and drops play: a trap)."),
        new("actor-shown", "whether an actor is shown", ValueArg.Actor, [], ["on", "off"], "", "actor's file", ActorTip, "", ""),
        new("cutscene", "the cutscene playing", ValueArg.None, ["eq", "ne"], [], "playing", "", "", "", ""),
        new("talk", "the conversation open", ValueArg.None, ["eq", "ne"], [], "talking", "", "", "", ""),
        new("quest", "a quest", ValueArg.Quest, [.. QuestBlocks.Asks.Select(ask => ask.Op)], [], "", "quest", "One of this mod's quests, and where it is.", "", ""),
        new("screen", "a screen", ValueArg.Screen, ["true", "false"], [], "", "screen", "One of this mod's screens: pick one from the list. A window that is open, or a HUD piece or a label that is on, also while a menu or a scene hides it.", "", ""),
        new("defeated", "these actors", ValueArg.Actor, [.. DefeatedAsks.Select(ask => ask.Op)], [], "", "actor's file",
            "The actor's file, such as Enemy_Octorok, or an actor of your own: pick one from the list, and add more with the +. It is defeated when one of it has fallen "
            + "since the map loaded and none of it is left standing here. (The game makes actors far from Link only as he comes near: one not made yet does not count.)", "", ""),
        new("world", "a world state", ValueArg.WorldState, ["true", "false"], ["on", "off"], "", "state", "One of the world's states: pick one from the list.", "", ""),
        // (its number is an hour with its part of one, so nothing is ever equal to it)
        new("time", "the time of day", ValueArg.None, ["ge", "gt", "le", "lt"], [], "timeOfDay", "", "", "", ""),
        new("area", "the trigger area Link is in", ValueArg.None, ["eq", "ne"], [], "", "", "", "", ""),
    ];

    /// <summary>The values a condition can test, in the order the condition's choice shows them.</summary>
    public static readonly BlockValue[] Readable =
        [.. new[] { "flag", "map", "age", "doing", "hearts", "max-hearts", "rupees", "max-rupees", "magic", "max-magic", "sword", "shield", "tunic", "mask", "boots", "item", "item-most", "cutscene", "talk", "quest", "screen", "defeated", "area", "time", "world" }.Select(id => All.First(value => value.Id == id))];

    /// <summary>The values the change action can change.</summary>
    public static readonly BlockValue[] Changeable = [.. All.Where(value => value.Changeable)];

    /// <summary>What an empty slot reads as (for the tunic: Link's own, the Kokiri Tunic).</summary>
    public const string NoEquipment = "none";

    /// <summary>
    /// What Link can wear, by the game's own names, each with the slot of Longshot's <c>EquipmentSlot</c> it goes in and its
    /// words. A list to pick from, not a limit: a mod's copy of an item has a name of its own.
    /// </summary>
    public static readonly (string Slot, string Name, string Note)[] Equipment =
    [
        ("weapon", "Weapon_Sword_Kokiri", "the Kokiri Sword"),
        ("weapon", "Weapon_Sword_Master", "the Master Sword"),
        ("weapon", "Weapon_Sword_Giant", "the Giant's Knife"),
        ("weapon", "Weapon_Sword_BrokenGiant", "the Giant's Knife, broken"),
        ("weapon", "Weapon_Sword_Biggoron", "the Biggoron's Sword"),
        ("shield", "Weapon_Shield_Deku", "the Deku Shield"),
        ("shield", "Weapon_Shield_Hylian", "the Hylian Shield"),
        ("shield", "Weapon_Shield_Mirror", "the Mirror Shield"),
        ("tunic", "Armor_Adult_Goron", "the Goron Tunic"),
        ("tunic", "Armor_Adult_Zora", "the Zora Tunic"),
        ("accessory", "Armor_Child_Mask_Keaton", "the Keaton Mask"),
        ("accessory", "Armor_Child_Mask_Skull", "the Skull Mask"),
        ("accessory", "Armor_Child_Mask_Spooky", "the Spooky Mask"),
        ("accessory", "Armor_Child_Mask_Bunny", "the Bunny Hood"),
        ("accessory", "Armor_Child_Mask_Goron", "the Goron Mask"),
        ("accessory", "Armor_Child_Mask_Zora", "the Zora Mask"),
        ("accessory", "Armor_Child_Mask_Gerudo", "the Gerudo Mask"),
        ("accessory", "Armor_Child_Mask_Truth", "the Mask of Truth"),
        ("accessory", "Armor_GlassTruth", "the Lens of Truth"),
        ("boots", "Armor_Adult_HeavyBoot", "the Iron Boots"),
        ("boots", "Armor_Adult_HoverBoot", "the Hover Boots"),
    ];

    /// <summary>The slot a value of Link's equipment is of; null for any other value.</summary>
    public static string? SlotOf(string value) => value switch
    {
        "sword" => "weapon", "shield" => "shield", "tunic" => "tunic",
        "mask" => "accessory", "boots" => "boots", _ => null,
    };

    /// <summary>The end of the game's flag for a slot: <c>PlayerStatus.EquipShield</c>.</summary>
    public static string EquipFlag(string value) => value switch { "sword" => "Weapon", "shield" => "Shield", _ => "Armor" };

    /// <summary>What Link blocked with when it was no shield.</summary>
    public const string NayrusLove = "nayrusLove";

    /// <summary>
    /// The names to offer where equipment is named: a slot's for Link's sword, shield or tunic, every one for the equipment
    /// event's, the shields and Nayru's Love for what Link blocked with; null where it is not equipment that is named.
    /// </summary>
    public static (string Name, string Note)[]? EquipmentFor(string subject)
    {
        if (subject == "event.blocker") return [.. EquipmentFor("shield")!.Where(item => item.Name != NoEquipment), (NayrusLove, "Nayru's Love took the hit")];
        string? slot = SlotOf(subject);
        if (slot is null && subject is not ("equipment" or "event.now" or "event.was")) return null;
        return [.. Equipment.Where(item => slot is null || item.Slot == slot).Select(item => (item.Name, item.Note)),
            (NoEquipment, slot switch { "tunic" => "his own, the Kokiri Tunic", null => "nothing (for the tunic: the Kokiri Tunic)", _ => "nothing" })];
    }

    /// <summary>What a change of a slot can put on: the names of <see cref="EquipmentFor"/> without "none" (that is "take off").</summary>
    public static (string Name, string Note)[] WearableFor(string value) => [.. EquipmentFor(value)!.Where(item => item.Name != NoEquipment)];

    /// <summary>Whether a value is a name (compared is / is not) rather than a number.</summary>
    public static bool Named(string value) => value is "map" or "age" or "doing" or "cutscene" or "talk" or "area" || SlotOf(value) is not null;

    public static BlockValue? Of(string id) => All.FirstOrDefault(value => value.Id == id);

    /// <summary>The log holes any rule can use, whatever its trigger: <c>{hearts}</c>, <c>{map}</c>...</summary>
    public static readonly string[] Holes = [.. All.Where(value => value.Hole.Length > 0).Select(value => value.Hole)];

    /// <summary>
    /// The code that reads a hole's value now, in the generated script's helpers (<c>stat</c>, <c>magic</c>, <c>state</c>);
    /// hearts are shown in hearts.
    /// </summary>
    public static string HoleCode(string hole) => hole switch
    {
        "hearts" => "stat(\"life\") / 4",
        "maxHearts" => "stat(\"maxLife\") / 4",
        "rupees" => "stat(\"rupees\")",
        "maxRupees" => "stat(\"maxRupees\")",
        "magic" => "magic()",
        "maxMagic" => "magic(true)",
        "map" => "state().map",
        "age" => "state().age",
        "doing" => "doing()",
        "playing" => "(cutscenes.playing() ?? \"none\")",
        "talking" => "(talks.running() || \"none\")",
        "timeOfDay" => "clock()",
        "sword" or "shield" or "tunic" => $"worn(\"{EquipFlag(hole)}\")",
        "mask" or "boots" => $"putOnNow(\"{SlotOf(hole)}\")",
        _ => throw new ArgumentException("No such hole: " + hole),
    };

    /// <summary>The value a hole reads (the condition subject it shares the helpers and status of).</summary>
    public static string HoleValue(string hole) => hole switch { "maxHearts" => "max-hearts", "maxRupees" => "max-rupees", "maxMagic" => "max-magic", "playing" => "cutscene", "talking" => "talk", "timeOfDay" => "time", _ => hole };

    // ---- the change action, kept in the file as the actions it always was ----

    /// <summary>
    /// The value a kept action changes: <c>link</c> is Link's hearts, rupees or magic, <c>set-flag</c> a flag, <c>give-item</c>
    /// and <c>take-item</c> how many of an item he holds, <c>equip</c> what he wears in one slot, <c>actor</c> an actor's health or whether it is shown, <c>world</c> a
    /// world state. Null for an action that changes no value (the log, making an actor appear).
    /// </summary>
    public static BlockValue? ValueOf(BlockAction action) => action.Kind switch
    {
        "link" => Of(action.Name),
        "set-flag" => Of("flag"),
        "give-item" or "take-item" => Of("item"),
        "actor" => Of(action.Text == "shown" ? "actor-shown" : "actor-health"),
        "world" => Of("world"),
        "equip" => Of(action.Text),
        _ => null,
    };

    /// <summary>What names the thing a kept change is of: the flag, the item, the actor's file or the world state; empty for Link's.</summary>
    public static string ArgOf(BlockAction action) => action.Kind is "link" ? "" : action.Name;

    /// <summary>
    /// The changes a flag of the game's <paramref name="kind"/> takes: a switch (<c>bool</c>) is set true or false, a counter
    /// (<c>int</c>, <c>enum</c>) to a number; a flag the list does not know (a mod's own, or a name not found) is offered both.
    /// </summary>
    public static string[] FlagOps(string? kind) => kind switch
    {
        "bool" => ["true", "false"],
        "int" or "enum" => ["set"],
        _ => ["true", "false", "set"],
    };

    /// <summary>How a kept change changes its value: a flag set to 1 is set true, to 0 false, to another number set; a gift adds, a take subtracts.</summary>
    public static string OpOf(BlockAction action) => action.Kind switch
    {
        "set-flag" => action.Number.Trim() switch { "1" => "true", "0" => "false", _ => "set" },
        "give-item" => "add",
        "take-item" => "sub",
        _ => action.Op,
    };

    /// <summary>
    /// The action the file keeps for a change of <paramref name="value"/>: the same actions as before the catalog, so a
    /// project written by an older Forge reads as it was, and one written now reads in it.
    /// </summary>
    public static BlockAction Change(string value, string arg, string op, string number) => value switch
    {
        "hearts" or "rupees" or "magic" => new BlockAction("link", Name: value, Number: number, Op: op),
        // (a switch is 1 when true and 0 when false, as the game keeps it)
        "flag" => new BlockAction("set-flag", Name: arg, Number: op switch { "true" => "1", "false" => "0", _ => number }),
        "item" => new BlockAction(op == "sub" ? "take-item" : "give-item", Name: arg, Number: number),
        "actor-health" => new BlockAction("actor", "health", arg, number, op),
        "actor-shown" => new BlockAction("actor", "shown", arg, "", op),
        "world" => new BlockAction("world", Name: arg, Op: op),
        _ when SlotOf(value) is not null => new BlockAction("equip", value, arg, "", op),
        _ => throw new ArgumentException("No such value to change: " + value),
    };

    /// <summary>A new change of <paramref name="value"/>, with the editor's first choices for it.</summary>
    public static BlockAction NewChange(string value) => value switch
    {
        "hearts" => Change(value, "", "add", "1"),
        "rupees" or "magic" => Change(value, "", "add", "10"),
        "flag" => Change(value, "", "true", ""),
        "item" => Change(value, "Item_Bomb", "add", "1"),
        "actor-health" => Change(value, "", "sub", "1"),
        "actor-shown" => Change(value, "", "off", ""),
        "world" => Change(value, "openForest", "on", ""),
        _ when SlotOf(value) is not null => Change(value, EquipmentFor(value)![0].Name, "wear", ""),
        _ => throw new ArgumentException("No such value to change: " + value),
    };

    /// <summary>The words of a change for a value: an actor is shown or hidden, a state turned on or off.</summary>
    public static string ChangeWords(BlockValue value, string op) => (value.Id, op) switch
    {
        ("actor-shown", "on") => "to shown",
        ("actor-shown", "off") => "to hidden",
        ("flag", "true") => "to true",
        ("flag", "false") => "to false",
        ("flag", "set") => "to the number",
        (_, "wear") => "put on, if he has it",
        (_, "give") => "put on, given if he lacks it",
        (_, "off") when SlotOf(value.Id) is not null => "take off",
        (_, "on") => "on",
        (_, "off") => "off",
        _ => BlockProperties.OpWords(op),
    };
}
