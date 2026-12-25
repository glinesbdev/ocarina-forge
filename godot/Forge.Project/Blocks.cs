using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Blocks: "when / if / and / then" rows and "always" damage rules made in the Scripts tab, kept in
/// <c>mod/.blocks/main.json</c> (Forge's own, not exported) and compiled one way to <c>mod/src/blocks-main.generated.ts</c>,
/// a script the entry module imports. The permissions follow the code like any script's. Nothing reads hand-written code
/// back into blocks.
/// </summary>
public static partial class Blocks
{
    public const string Folder = ".blocks";
    public const string FileName = "main.json";
    public const string Generated = "blocks-main.generated.ts";
    /// <summary>The functions the generated script calls (give an item, change Link's hearts...), apart from it so that it shows only the blocks.</summary>
    public const string GeneratedHelpers = "blocks-helpers.generated.ts";
    /// <summary>
    /// The file's format: 1 had one flag trigger, one condition and one log line to a row; 2 has lists and damage rules; 3
    /// changes Link's hearts and rupees with one action that sets, increases or decreases (2's <c>set-life</c> and <c>set-rupees</c>);
    /// 4 has conditions of many kinds and groups of them (3's <c>{ flag, op, value }</c> is a test of a flag); 5 makes an actor
    /// appear at a place (4's spawn, a number of metres from Link along x, is that place); 7 has functions (a row whose
    /// trigger is <c>function</c>, with its <c>inputs</c>) and the <c>run</c> action, and reads 6's files unchanged.
    /// </summary>
    public const int Format = 7;
    /// <summary>The line every generated file starts with. A file that lacks it is not Forge's to overwrite.</summary>
    public const string Marker = "// Written by Ocarina Forge from mod/.blocks/main.json. Do not edit: change the blocks.";
    /// <summary>The first line of the helpers' file.</summary>
    public const string HelpersMarker = "// Written by Ocarina Forge: the functions blocks-main.generated.ts uses. Do not edit: change the blocks.";
    /// <summary>Flags one mod listens to before Forge warns (Longshot's limit is 256, all mods together).</summary>
    public const int WarnFlags = 32;
    /// <summary>The most things one rule does, and the most "and" conditions it has.</summary>
    public const int MostActions = 8;
    /// <summary>The most tests a rule's conditions hold (groups not counted), and how deep groups go (a group in a group in a group).</summary>
    public const int MostConditions = 12, DeepestGroup = 3;

    // ---- the palette ----

    public static readonly BlockKind FlagChanges = new("flag-changes", "a game flag changes",
        "flagChanged.on(fn, { flag }) of longshot/game, guarded by flags.has and tried again at mapLoaded", "state.read",
        BlockStatus.Proven, "Heard in a game run for PlayerStatus.* and the Shop_* flags of the Kokiri shop. A change and its change back within one frame are not seen.");
    public static readonly BlockKind MapLoads = new("map-loaded", "a map has loaded",
        "mapLoaded.on(fn) of longshot/game", "state.read", BlockStatus.Proven,
        "Run in a game by the owner: rows for KokiriForest_Child and Market_Child fired as each map loaded. The game says a map is loading, then loaded; a map with no name given means any map.");
    public static readonly BlockKind ItemGranted = new("item-granted", "Link gets an item",
        "items.granted.on(fn) of longshot/items", "items.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. It fires for the game's own gifts and for this mod's grants alike.");
    public static readonly BlockKind NewValue = new("new-value", "the new value is more than / less than / equal to",
        "e.value > N (a plain comparison of the flag's new value)", "none", BlockStatus.Proven, "No permission of its own.");
    public static readonly BlockKind FlagIs = new("flag-is", "a flag is more than / less than / equal to",
        "flags.get(name) of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. A flag the game does not have reads as 0.");
    public static readonly BlockKind GameIs = new("game-is", "the map / Link's age is",
        "state().map and state().age of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. The map by the game's own name, such as KokiriForest_Child (as the map list gives it).");
    public static readonly BlockKind LinkIs = new("link-is", "Link's hearts / most hearts / rupees is",
        "player.state() of longshot/player, read when the rule runs", "state.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. Hearts in hearts (2.5 is two and a half); no Link (the title screen) reads as 0.");
    public static readonly BlockKind MagicIs = new("magic-is", "Link's magic is",
        "flags.get(\"PlayerStatus.MP\") of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "Not in Longshot's docs: the game's PlayerStatus.MP counter (a full meter read 480). Read in a game by the owner (2026-12-23) as {magic} given to a function; a condition on it was not run yet.");
    public static readonly BlockKind ItemHeld = new("item-held", "how many of an item Link holds",
        "items.held(item) of longshot/items, read when the rule runs", "items.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. An item Link does not have, or no save loaded, reads as 0.");
    public static readonly BlockKind EquipmentIs = new("equipment-is", "Link's sword / shield / tunic is",
        "flags.text(\"PlayerStatus.EquipWeapon\" / \"EquipShield\" / \"EquipArmor\") of longshot/game, read when the rule runs", "state.read",
        BlockStatus.Preview, "In Longshot's docs (v4.1.0 and later); not run by us. By the game's own names, such as Weapon_Shield_Hylian; "
        + "none for an empty slot, and for the tunic when he wears his own, the Kokiri Tunic.");
    public static readonly BlockKind WornNow = new("worn-now", "Link's mask / boots is",
        "items.equipmentWorn(\"accessory\" / \"boots\") of longshot/items and flags.text(\"PlayerStatus.EquipHeadArmor\" / \"EquipBoot\") of longshot/game",
        "items.read", BlockStatus.Preview, "In Longshot's docs (v4.2.0 and later); not run by us. By the game's own names, such as "
        + "Armor_Adult_HoverBoot; none while he has none on, also when some are assigned to the button.");
    public static readonly BlockKind EquipmentChanges = new("equipment-changes", "Link's equipment changes",
        "items.equipmentChanged.on(fn) of longshot/items", "items.read", BlockStatus.Preview,
        "In Longshot's docs; not run by us. Needs Longshot v4.2.0. Once for each of his sword, shield, tunic, mask or Lens of Truth, and boots "
        + "that changes, a frame or so after it. What he wears as a save loads is not a change.");
    public static readonly BlockKind WriteLog = new("write-log", "write to the log",
        "log.info(text) of longshot/log", "none", BlockStatus.Proven, "The line goes to the game's log (start-log.txt). {value}, {previous} and {flag} are filled in.");
    public static readonly BlockKind SetFlag = new("set-flag", "set a flag",
        "flags.set(name, value) of longshot/game", "state.write", BlockStatus.Preview,
        "In Longshot's docs; not run by us. Only a switch or a counter can be written, only in play, and not a flag on Longshot's deny list: otherwise the log says so.");
    public static readonly BlockKind GiveItem = new("give-item", "give Link an item",
        "items.grant(item, { count, show: true }) of longshot/items", "items.grant", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-23, Longshot nightly 1759): a bomb was given and shown over Link as one he picks up. Needs Longshot v4.2.0. "
        + "A song or a dungeon's item has no picture to show. Ammunition his bag has no room for is not given, and the log says so. The item waits until the game can take it (in play, not in a cutscene). The game's own name, such as Item_Bomb.");
    public static readonly BlockKind TakeItem = new("take-item", "take an item from Link",
        "items.remove(item, { count }) of longshot/items", "items.grant", BlockStatus.Preview,
        "In Longshot's docs; not run by us. Only in play; it takes what Link has, down to none.");
    public static readonly BlockKind ChangeEquipment = new("change-equipment", "change what Link wears",
        "items.setEquipment(slot, item), items.clearEquipment(slot) and, for a mask and boots, items.setEquipmentWorn(slot, on) of longshot/items; "
        + "items.grant(item) first for \"given if he lacks it\"", "state.write", BlockStatus.Preview,
        "In Longshot's docs; this change of this slot is not run in a game yet. Needs Longshot v4.2.0. Only in play. Longshot puts on only what Link has and can use at "
        + "his age, and never gives it. A change not saved yet is put back when the mod stops; an item given stays his.");
    public static readonly BlockKind Spawn = new("spawn", "make an actor appear",
        "actors.spawn({ type, position, rotation }) of longshot/actors, at a place: near Link (player.state() and his facing from "
        + "actors.list), a point of a map, or a placed actor's point", "actors.spawn", BlockStatus.Preview,
        "In Longshot's docs; not run by us. Needs play; a mod has at most 64 spawned or waiting at once and asks for at most 32 in "
        + "60 frames, and the game makes it up to a second after the ask. A spawned actor goes when its map is left (it is not a "
        + "lasting change). Link's facing comes from his actor's yaw; his left and right follow Longshot's camera docs (x is his "
        + "right); neither was checked in a game.");
    public static readonly BlockKind ChangeLink = new("change-link", "change Link's hearts or rupees",
        "player.state() then player.set({ life } or { rupees }) of longshot/player", "state.write", BlockStatus.Preview,
        "In Longshot's docs; setting hearts was seen working by the owner, increase and decrease were not run. Read and changed when "
        + "play goes on: hearts stay from a quarter heart to Link's most, rupees from 0 to what his wallet holds.");
    /// <summary>
    /// Link's magic: not in Longshot's docs. The game's flag list holds the counters <c>PlayerStatus.MP</c> and
    /// <c>PlayerStatus.MPMax</c> (found by their hashes in the dump, 2026-12-03), and Longshot lets a mod write any counter
    /// not on its deny list.
    /// </summary>
    public static readonly BlockKind ChangeMagic = new("change-magic", "change Link's magic",
        "flags.get(\"PlayerStatus.MP\") and flags.get(\"PlayerStatus.MPMax\"), then flags.set(\"PlayerStatus.MP\", n) of longshot/game",
        "state.write", BlockStatus.Proven,
        "Run in game runs (2026-12-07, Longshot v4.0.0 and later): set to 120, decreased by 10 at each sword hit, increased by 50 "
        + "at each defeat up to the full meter (480), and each held. Not in Longshot's docs. The game's flag list has PlayerStatus.MP and PlayerStatus.MPMax, which a mod may write like any "
        + "counter; a full meter read 480. The flag is only a mirror: the game keeps Link's magic in a record among his "
        + "components and sets the flag back to it on the next frame, so a write of the flag alone does not hold. Longshot's "
        + "pull request MagicBeanDev/Longshot#3123 (in v4.0.0) writes that record too; an older Longshot does not hold the change.");
    public static readonly BlockKind DamageTaken = new("damage-taken", "the damage Link takes",
        "rules.damageTaken.add({ scale, add, min, max, where }) of longshot/rules", "state.write", BlockStatus.Proven,
        "Multiplying (scale) a hit by the type that dealt it was run in a game by the owner (the damage script); multiply, add, at least and "
        + "at most for hits with one kind of damage (body) in an owner's run of blocks (2026-12-05).");
    public static readonly BlockKind DamageDealt = new("damage-dealt", "the damage others take",
        "rules.damageDealt.add({ scale, add, min, max, where }) of longshot/rules", "state.write", BlockStatus.Proven,
        "The hits every actor but Link takes. Multiply, add, at least and at most for hits with Link's sword (smallWeapon) in an owner's run of blocks (2026-12-05).");

    /// <summary>
    /// An actor of one actor file appears: the first frame the game updates it. The game makes the actors away from Link
    /// only as he comes near, so a rule for them waits for this, not for the map to load.
    /// </summary>
    public static readonly BlockKind ActorAppears = new("actor-appears", "an actor appears",
        "actors.spawned.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Run in a game by the owner: Octoroks, Tektites and the Temple of Time's door each fired it. Fires once for each actor of the file, on its first update: "
        + "one the game makes again later (an enemy back after a map change) fires again.");

    /// <summary>Link's hearts now, read when the rule runs: seen working apart from his most hearts and rupees.</summary>
    public static readonly BlockKind HeartsIs = new("hearts-is", "Link's hearts is",
        "player.state().life of longshot/player, read when the rule runs", "state.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-04): \"if Link's hearts is at least 3\" held and the rule ran. Hearts in hearts (2.5 is two and a half); no Link (the title screen) reads as 0.");

    /// <summary>Link's age now, read when the rule runs: seen working apart from the map.</summary>
    public static readonly BlockKind AgeIs = new("age-is", "Link's age is",
        "state().age of longshot/game, read when the rule runs", "state.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-04): \"if Link's age is child\" held for young Link and the rule ran. child or adult.");

    /// <summary>An actor is hit (Link too): once a hit, with its size, the life it left, and what and who hit.</summary>
    public static readonly BlockKind ActorHit = new("actor-hit", "an actor is hit",
        "actors.damaged.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-04): a rule for Enemy_Tektite_Blue ran at its hits. Once a hit that lowered a life, after the mods' "
        + "damage rules. Each thing the hit brings (what hit, who dealt it, its size) has its own status.");

    public static readonly BlockKind LinkHit = new("link-hit", "Link is hit",
        "actors.damaged.on(fn, { type: \"Player\" }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-04): a hit on Link (71 -> 61) made the rule's actor appear behind him. Once a hit on Link, "
        + "in quarter hearts, before the Insert menu's damage setting scales it.");
    public static readonly BlockKind ActorDefeated = new("actor-defeated", "an actor is defeated",
        "actors.died.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Seen in a game run (2026-12-07, Longshot main f11da3bc8, the guard-test mod driven over the control bridge): \"When Enemy_Wolfos is defeated\" ran as a rule's decrease took its health to 0. "
        + "Once when an actor's life goes from above 0 to 0, until it comes back.");

    /// <summary>An actor blocks a hit (Link's shield or Nayru's Love, an enemy's guard): once a block, with what it did to it.</summary>
    public static readonly BlockKind ActorBlocks = new("actor-blocks", "an actor blocks a hit",
        "actors.guarded.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Needs a Longshot with MagicBeanDev/Longshot#3293 (in nightlies from nightly-1226). Seen in game runs (2026-12-07, the "
        + "blocks-test and guard-test mods): \"When Enemy_Wolfos blocks a hit\" ran at each of its blocks of Link's sword, and "
        + "\"When an actor blocks a hit\" at Link's blocks too. A block is not a hit: an actor-hit rule does not run for it.");

    public static readonly BlockKind LinkBlocks = new("link-blocks", "Link blocks a hit",
        "actors.guarded.on(fn, { type: \"Player\" }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-06, Longshot main 6c06d9810 with MagicBeanDev/Longshot#3293): \"When Link blocks a "
        + "hit, increase Link's hearts by 1\" ran at his blocks. Needs a Longshot with #3293 (merged 2026-12-06). What the block did "
        + "and what took it have their own status.");

    /// <summary>
    /// Which actors an actor change changes (<see cref="BlockAction.Which"/>): every actor of a file (as before), the event's own
    /// actor, who dealt the hit, the one of a file nearest Link, or each of a file within some metres of him. Each was seen in a
    /// game run (2026-12-07), so each is Proven: Longshot's <c>actors.list</c> takes a key and a distance (its <c>ActorQuery</c>).
    /// </summary>
    public static readonly (string Id, string Words)[] ActorTargets =
    [
        ("every", "every"), ("event", "the event's actor"), ("dealer", "who dealt the hit"),
        ("nearest", "the nearest to Link of"), ("near", "each near Link of"),
    ];

    /// <summary>The targets a rule with this trigger can use: the event's actor where the event is about an actor other than Link,
    /// who dealt it where it is a hit or a block.</summary>
    public static string[] TargetsFor(string kind) =>
    [
        "every",
        .. kind is "actor" or "hit" or "blocks" or "died" or "animation" ? new[] { "event" } : [],
        .. kind is "hit" or "link-hit" or "blocks" or "link-blocks" ? new[] { "dealer" } : [],
        "nearest", "near",
    ];

    /// <summary>The farthest "each near Link" reaches, in metres (Longshot takes up to 100,000; a map is far smaller).</summary>
    public const double FarthestNear = 1000;

    static string TargetOf(BlockAction action) => action.Which is { Length: > 0 } which ? which : "every";

    /// <summary>The status of an actor change's target, apart from the change's own; null for every actor of a file.</summary>
    public static (BlockStatus Status, string What, string Note)? TargetStatus(BlockAction action) =>
        action.Kind != "actor" || TargetOf(action) == "every" ? null
        : (BlockStatus.Proven, "change " + ActorTargets.First(item => item.Id == TargetOf(action)).Words.Replace(" of", "", StringComparison.Ordinal),
            "actors.list({ key }) or actors.list({ file, near, nearest }) of longshot/actors. Seen in game runs (2026-12-07, Longshot "
            + "main f11da3bc8, the agent driving the game over the control bridge, two Wolfoses at a time): the event's actor, who "
            + "dealt the hit, the nearest still standing and each within 30 metres each changed only their own.");

    /// <summary>A cutscene made in the Cutscenes tab (<see cref="Cutscenes"/>): playing one, one ending, and the one that plays.</summary>
    public static readonly BlockKind PlayCutscene = new("play-cutscene", "play a cutscene",
        "cutscenes.play(name) of the mod's cutscenes.generated.ts, over camera.override of longshot/camera", "camera.write", BlockStatus.Proven,
        "Seen in a game run (2026-12-24, nightly-1759): a rule played one of two shots in Kokiri Forest, its three lines in the game's text box. So were a timeline's turning to Link, sounds, fields of view and a camera that goes with someone. What else a timeline does (flags, fades...) is not seen in the game yet. It begins once the game is in play, on the map its views are of; the rule's other actions do not wait for it.");
    public static readonly BlockKind ActorAnimates = new("actor-animates", "an actor plays an animation",
        "actors.animated.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Seen in a game run (2026-12-24, nightly-1759): a hit on Obj_AttentionRock_A_02 ran its rule by the animation Damage. Each time the game asks the actor for an animation, by the game's name for it. "
        + "Something that cannot be hurt is told no hits, but plays its hit animation.");
    public static readonly BlockKind CutsceneEnds = new("cutscene-ends", "a cutscene ends",
        "cutscenes.ended.on(fn) of the mod's cutscenes.generated.ts", "camera.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. For this mod's own cutscenes, not the game's.");
    public static readonly BlockKind CutsceneReaches = new("cutscene-reaches", "a cutscene reaches a moment",
        "cutscenes.reached.on(fn) of the mod's cutscenes.generated.ts", "camera.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. For this mod's own cutscenes, at the moments named on their timelines.");
    public static readonly BlockKind CutsceneIs = new("cutscene-is", "the cutscene playing is",
        "cutscenes.playing() of the mod's cutscenes.generated.ts, read when the rule runs", "camera.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. For this mod's own cutscenes, not the game's; none when none plays.");

    public static IReadOnlyList<BlockKind> Triggers { get; } =
        [FlagChanges, MapLoads, ItemGranted, EquipmentChanges, ActorAppears, ActorHit, LinkHit, ActorBlocks, LinkBlocks, ActorDefeated, ActorAnimates, CutsceneEnds, CutsceneReaches, FunctionRuns];
    public static IReadOnlyList<BlockKind> Conditions { get; } = [NewValue, FlagIs, GameIs, LinkIs, MagicIs, EquipmentIs, WornNow, ItemHeld, CutsceneIs];
    /// <summary>
    /// An actor's health or whether it is shown, on every actor of one actor file that is there when the rule runs
    /// (<c>actors.list({ file })</c>), within what the actor has: see <see cref="BlockProperties"/>.
    /// </summary>
    public static readonly BlockKind ChangeActor = new("change-actor", "change an actor's",
        "actors.list({ file }), then actors.setLife(a, n) or actors.setVisible(a, on) of longshot/actors", "actors.write", BlockStatus.Preview,
        "In Longshot's docs (actors.md, Writing to an actor), not run by us. Health only for an actor with a life component that "
        + "does not start invincible: town characters start invincible, so they have no health to change.");
    /// <summary>One of the world's states (Longshot's names: <c>openForest</c>, <c>trialFire</c>...).</summary>
    public static readonly BlockKind ChangeWorld = new("change-world", "turn a world state on or off",
        "world.setState(name, on) of longshot/world", "state.write", BlockStatus.Preview,
        "Each state has its own status: the Kokiri Forest's exit was seen opening in a game; the Door of Time's state is left out "
        + "(a run showed the door stays shut); the others are in Longshot's docs, not run yet. The game's own logic may write a state back later.");
    /// <summary>A load-time change of an actor's data (most health, attack, sight, hearing, damage from a weapon).</summary>
    public static readonly BlockKind TuneActor = new("tune-actor", "from the game's start, an actor's",
        "a patch of the actor's data file (patches/blocks/...), a changed copy of it for what a patch cannot say", "content.patch",
        BlockStatus.Preview, "Longshot's typed patches (files.md); the values are the game's own files', checked per actor. Not run in a game.");

    public static IReadOnlyList<BlockKind> Actions { get; } = [WriteLog, SetFlag, GiveItem, TakeItem, ChangeEquipment, Spawn, ChangeLink, ChangeMagic, ChangeActor, ChangeWorld, TuneActor, PlayCutscene, RunFunction];

    /// <summary>The kinds a rule's trigger takes, in the order the choice shows them: kind id and the words after "When".</summary>
    /// (Read from the catalog when first asked for, not when this class is made: the catalog's events name this class's kinds.)
    public static (string Kind, string Words, BlockKind Block)[] TriggerKinds =>
        s_triggerKinds ??= [.. BlockEvents.All.Select(item => (item.Kind, item.Words, item.Block))];
    static (string Kind, string Words, BlockKind Block)[]? s_triggerKinds;

    /// <summary>The kinds of thing a rule does: kind id, the words after "Then", and the block it is.</summary>
    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds =
    [
        ("log", "write to the log", WriteLog), ("set-flag", "set a flag", SetFlag), ("give-item", "give Link an item", GiveItem),
        ("take-item", "take an item from Link", TakeItem), ("spawn", "make an actor appear", Spawn),
        ("link", "change Link's", ChangeLink), ("actor", "change an actor's", ChangeActor),
        ("world", "turn a world state", ChangeWorld), ("equip", "change what Link wears", ChangeEquipment),
        ("cutscene", "play a cutscene", PlayCutscene), ("run", "run a function", RunFunction),
    ];

    /// <summary>
    /// What the editor's action choice offers: write to the log, change a value (any of <see cref="BlockValues.Changeable"/>:
    /// Link's hearts, a flag, an item, an actor's health, a world state...), make an actor appear, or run a function. The file keeps a change
    /// as the action it always was (<see cref="BlockValues.Change"/>).
    /// </summary>
    public static readonly (string Kind, string Words)[] ActionChoices =
        [("log", "write to the log"), ("change", "change"), ("spawn", "make an actor appear"), ("run", "run a function"), ("cutscene", "play a cutscene")];

    /// <summary>Where an action is in <see cref="ActionChoices"/>: every change of a value is "change".</summary>
    public static int ChoiceOf(BlockAction action) => action.Kind switch { "log" => 0, "spawn" => 2, "run" => 3, "cutscene" => 4, _ => 1 };

    /// <summary>
    /// What of Link an action can change: id, the words the choice shows, and the limits checked in the editor (the game's own
    /// limits, Link's most hearts and his wallet, are read when the change runs). Hearts are in hearts here, quarters in the game.
    /// </summary>
    public static readonly (string Id, string Words, double Least, double Most)[] LinkProperties =
        [("hearts", "hearts", 0, 20), ("rupees", "rupees", 0, 9999), ("magic", "magic", 0, 1000)];

    /// <summary>How a property is changed: id, the words the choice shows, and the operator the row's line of code shows.</summary>
    /// <summary>How many a spawn makes: as many as asked, or at most a number of them at a time or in all (id, words).</summary>
    public static readonly (string Op, string Words)[] SpawnLimits =
        [("", "as many as asked"), ("alive", "at most this many at a time"), ("total", "at most this many in all")];

    /// <summary>The most a spawn's limit takes: a mod has at most 64 actors it made at once (Longshot's limit).</summary>
    public const int MostSpawned = 64;

    /// <summary>The most damage rules a mod has at once (Longshot's limit, by the types of nightly 1759).</summary>
    public const int MostRules = 512;

    /// <summary>The kinds of place: id and the words the choice shows.</summary>
    public static readonly (string Id, string Words)[] PlaceKinds =
        [("link", "near Link"), ("point", "at a point of a map"), ("placement", "at a placed actor")];

    /// <summary>Which side of Link: id, the words, and the code's direction name.</summary>
    public static readonly (string Id, string Words)[] Sides =
        [("front", "in front of him"), ("behind", "behind him"), ("left", "to his left"), ("right", "to his right"), ("above", "above him"),
         ("x", "along the map's x axis")];

    /// <summary>Which way a made actor faces: id and the words.</summary>
    public static readonly (string Id, string Words)[] Facings =
        [("none", "facing the default way"), ("link", "facing the way Link faces"), ("toward", "facing Link")];

    public static readonly (string Op, string Words)[] ChangeOps =
        [("set", "set to"), ("add", "increase by"), ("sub", "decrease by")];

    public static readonly (string Op, string Words)[] Ops =
        [("any", "has any value"), ("gt", "is more than"), ("lt", "is less than"), ("eq", "is equal to"),
         ("true", "is on (true)"), ("false", "is off (false)"),
         ("ne", "is not equal to"), ("ge", "is at least"), ("le", "is at most")];

    /// <summary>Whether a comparison has a number to compare with (on and off do not).</summary>
    public static bool NeedsNumber(string op) => op is "gt" or "lt" or "eq" or "ne" or "ge" or "le";

    /// <summary>
    /// What a condition can test: id, the words the choice shows, the placeholder of its name box (empty when it has
    /// none), and the block it is. (Link's equipment has none: its name box is for a change, what he puts on.)
    /// </summary>
    public static readonly (string Id, string Words, string Arg, BlockKind Block)[] Subjects =
        [.. BlockValues.Readable.Select(value => (value.Id, value.Words, BlockValues.SlotOf(value.Id) is null ? value.ArgHint : "", ReadBlock(value.Id)))];

    /// <summary>
    /// What a condition of a rule with this trigger can test: first what its event brings that a condition tests
    /// (<c>event.amount</c>, <c>event.source</c>: "the hit's size", "what hit"), then every value any rule can read.
    /// </summary>
    public static (string Id, string Words, string Arg, BlockKind Block)[] SubjectsFor(string kind) =>
        [.. BlockEvents.For(kind).Fields.Where(field => field.Testable && field.Status != BlockStatus.LeftOut)
            .Select(field => (field.Subject, field.Words, "", field.Read)), .. Subjects];

    /// <summary>The block a reading of a value is: its API and how far it was seen to work.</summary>
    static BlockKind ReadBlock(string value) => value switch
    {
        "hearts" => HeartsIs,
        "age" => AgeIs,
        "flag" => FlagIs,
        "map" or "age" => GameIs,
        "magic" => MagicIs,
        "sword" or "shield" or "tunic" => EquipmentIs,
        "mask" or "boots" => WornNow,
        "item" => ItemHeld,
        "cutscene" => CutsceneIs,
        _ => LinkIs,
    };

    /// <summary>The comparisons a subject takes, in the order its choice shows them (the catalog's).</summary>
    public static string[] OpsFor(string subject) => BlockEvents.AnyField(subject) is { } field
        ? field.Number ? ["eq", "ne", "gt", "ge", "lt", "le"] : ["eq", "ne"]
        : BlockValues.Of(subject)?.CompareOps ?? [];

    /// <summary>The words of a comparison for a subject: a map or an age "is" or "is not" one.</summary>
    public static string OpWords(string subject, string op) => (subject, op) switch
    {
        (_, "eq") when BlockValues.Named(subject) => "is",
        (_, "ne") when BlockValues.Named(subject) => "is not",
        (_, "eq") when BlockEvents.AnyField(subject) is { Number: false } => "is",
        (_, "ne") when BlockEvents.AnyField(subject) is { Number: false } => "is not",
        _ => Ops.FirstOrDefault(item => item.Op == op).Words ?? op,
    };

    /// <summary>The tests of conditions (groups not counted), in order.</summary>
    public static IEnumerable<BlockCondition> Tests(IEnumerable<BlockCondition> conditions) =>
        conditions.SelectMany(item => item.IsGroup ? Tests(item.Children) : [item]);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    // ---- names and badges ----

    /// <summary>The longest name a rule's card keeps.</summary>
    public const int MaxName = 80;

    /// <summary>A name as kept: one line, no control characters, trimmed, not longer than <see cref="MaxName"/>.</summary>
    public static string CleanName(string? name)
    {
        string one = new([.. (name ?? "").Where(c => !char.IsControl(c))]);
        one = one.Trim();
        return one.Length > MaxName ? one[..MaxName].TrimEnd() : one;
    }

    /// <summary>The title a rule's card shows: its name, else what it waits for, else "New rule".</summary>
    public static string NameOf(BlockRow row)
    {
        if (CleanName(row.Name) is { Length: > 0 } name) return name;
        string arg = row.When.Arg.Trim();
        var when = BlockEvents.For(row.When.Kind);
        return arg.Length > 0 && when.Title.Length > 0 ? when.Title.Replace("{0}", arg, StringComparison.Ordinal) : when.AnyTitle;
    }

    /// <summary>The title of a damage rule's card: its name, else the side and who dealt the hits.</summary>
    public static string NameOf(DamageBlock rule)
    {
        if (CleanName(rule.Name) is { Length: > 0 } name) return name;
        string from = rule.From.Trim().Length > 0 ? " from " + rule.From.Trim() : "";
        string with = rule.With.Trim().Length > 0 ? " with " + rule.With.Trim() : "";
        return (rule.Side == "dealt" ? "Damage others take" : "Damage Link takes") + from + with;
    }

    /// <summary>
    /// The options a row uses, each with its own status, its words and why: the trigger, the value test, each condition's
    /// subject and each action. An action's status is the option's, not its kind's: setting Link's hearts was run in a
    /// game, increasing them was not; one world state was seen working, another failed.
    /// </summary>
    public static IEnumerable<(BlockStatus Status, string What, string Note)> StatusesOf(BlockRow row)
    {
        var trigger = TriggerKinds.FirstOrDefault(item => item.Kind == row.When.Kind).Block ?? FlagChanges;
        yield return (trigger.Status, trigger.Title, trigger.Note);
        if (row.When.Kind == "link-blocks" && row.When.Arg.Trim().Length > 0)
            yield return (BlockStatus.Proven, "Link blocks a hit from an actor", BlockEvents.NeedsGuardSource);
        if (row.When.Kind == "flag" && row.If.Op != "any") yield return (NewValue.Status, NewValue.Title, NewValue.Note);
        foreach (var test in Tests(row.And))
            if (SubjectsFor(row.When.Kind).FirstOrDefault(item => item.Id == test.Subject).Block is { } block)
                yield return test.Subject == "shield" ? (BlockStatus.Proven, "Link's shield is",
                        "Run in a game by the owner (2026-12-23, Longshot nightly 1759): a rule for the Hylian Shield ran at his blocks with it.")
                    : test.Subject == "event.with" && BlockEvents.HitItemOf(test.Value.Trim()) is { } item
                        ? item.Name == "Weapon_Sword_Master"
                            ? (BlockStatus.Proven, "hit with " + item.Name, "Run in a game by the owner (2026-12-24): a rule for the Master Sword ran at his hits with it.")
                            : (BlockStatus.Preview, "hit with " + item.Name, BlockEvents.HitItemNote)
                    : (block.Status, block.Title, block.Note);
        var fields = BlockEvents.For(row.When.Kind).Fields.Where(field => field.Testable).ToDictionary(field => field.Hole);
        foreach (string hole in row.Then.Where(action => action.Kind == "log")
            .SelectMany(action => Regex.Matches(action.Text, @"\{(\w+)\}").Select(match => match.Groups[1].Value)).Where(fields.ContainsKey).Distinct())
            yield return (fields[hole].Status, $"the log's {{{hole}}}", fields[hole].Note);
        foreach (string hole in ValueHolesOf(row))
        {
            var read = ReadBlock(BlockValues.HoleValue(hole));
            yield return hole == "shield" ? (BlockStatus.Proven, "the log's {shield}",
                    "Seen in a game run (2026-12-23, Longshot nightly 1759): blocks with the Deku, Hylian and Mirror Shield each named it.")
                : (read.Status, $"the log's {{{hole}}}", read.Note);
        }
        foreach (string hole in LiveIn(row))
        {
            // What the game has then and a hit's size were seen in a game; the rest of what an event brings not yet.
            yield return hole == "amount" ? (BlockStatus.Proven, "{amount} given to a function",
                    "Run in a game by the owner (2026-12-24): a rule on Link's hits gave a function the hit's size, for his hearts.")
                : HolesOf(row.When.Kind).Contains(hole)
                ? (BlockStatus.Preview, $"{{{hole}}} given to a function", "What the event brought: run in Longshot's fake game; not run in a game yet.")
                : (BlockStatus.Proven, $"{{{hole}}} given to a function",
                    "Run in a game by the owner (2026-12-23): a rule on Link's block gave a function {hearts} and {magic}, for his hearts and rupees.");
            if (fields.TryGetValue(hole, out var field)) yield return (field.Status, $"the event's {{{hole}}}", field.Note);
            else if (hole != "magic" && !HolesOf(row.When.Kind).Contains(hole) && ReadBlock(BlockValues.HoleValue(hole)) is { } read) yield return (read.Status, $"{{{hole}}}", read.Note);
        }
        foreach (var action in row.Then)
        {
            if (StatusOf(action) is { } status) yield return status;
            if (TargetStatus(action) is { } target) yield return target;
        }
    }

    /// <summary>The value holes a row's log lines use (<c>{hearts}</c>, <c>{map}</c>), not the ones its trigger fills.</summary>
    public static IEnumerable<string> ValueHolesOf(BlockRow row)
    {
        var own = HolesOf(row.When.Kind);
        return row.Then.Where(action => action.Kind == "log")
            .SelectMany(action => Regex.Matches(action.Text, @"\{(\w+)\}").Select(match => match.Groups[1].Value))
            .Where(hole => !own.Contains(hole) && BlockValues.Holes.Contains(hole)).Distinct();
    }

    /// <summary>Every hole a log line of a rule with this trigger can use: the trigger's own, then the values any rule can read.</summary>
    public static string[] AllHolesOf(string kind) => [.. HolesOf(kind), .. BlockValues.Holes.Where(hole => !HolesOf(kind).Contains(hole))];

    /// <summary>The status of one action's option, with its words and why; null for an action of no known kind.</summary>
    public static (BlockStatus Status, string What, string Note)? StatusOf(BlockAction action)
    {
        bool zero = ValidNumber(action.Number, out double number) && number == 0;
        switch (action.Kind)
        {
            case "link" when action.Name == "magic":
                return (ChangeMagic.Status, ChangeMagic.Title, ChangeMagic.Note);
            case "link" when action is { Name: "hearts", Op: "set" } && zero:
                return (BlockStatus.Proven, "set Link's hearts to 0",
                    "Defeats Link with Longshot's player.kill() (MagicBeanDev/Longshot#3143, in v4.0.0; an older Longshot leaves him at a "
                    + "quarter heart). Run in game runs (2026-12-07): Link fell at once, twice. The defeat reads as Link's own hit (whose hit player).");
            case "link" when action is { Name: "hearts", Op: "set" }:
                return (BlockStatus.Proven, "set Link's hearts", "Run in a game by the owner.");
            case "link" when action is { Name: "hearts", Op: "add" }:
                return (BlockStatus.Proven, "increase Link's hearts", "Run in a game by the owner (2026-12-04): Link's hearts went up at each hit on an Octorok.");
            case "link" when action is { Name: "rupees", Op: "set" }:
                return (BlockStatus.Proven, "set Link's rupees", "Run in a game by the owner (2026-12-04): his rupees were set to 10.");
            case "link" when action is { Name: "rupees", Op: "add" }:
                return (BlockStatus.Proven, "increase Link's rupees",
                    "Run in a game by the owner (2026-12-23, Longshot nightly 1759): given as a rupee he picks up, with the game's window over him. "
                    + "Needs Longshot v4.2.0.");
            case "link" when action is { Name: "rupees", Op: "sub" }:
                return (BlockStatus.Proven, "decrease Link's rupees", "Run in games by the owner (said 2026-12-07): his rupees went down.");
            case "link" when action is { Name: "hearts", Op: "sub" }:
                return (BlockStatus.Proven, "decrease Link's hearts", "Run in a game by the owner (2026-12-04): Link's hearts went down at each hit on a Tektite.");
            case "spawn" when action.Op == "alive":
                return (BlockStatus.Proven, "make at most a number of actors appear at a time",
                    "Run in a game by the owner (2026-12-04): at most 1 at a time, made again once the last was gone.");
            case "spawn" when action.Op == "total":
                return (BlockStatus.Proven, "make at most a number of actors appear in all",
                    "Run in a game by the owner (2026-12-04): at most 1 in all made one cow, and a second Octorok's hit made none.");
            case "spawn" when (action.At?.Kind ?? "link") == "link":
                return (BlockStatus.Proven, "make an actor appear near Link",
                    "Run in a game by the owner (2026-12-04): Npc_Hylia_Malon_Child was made 2 metres behind Link, facing him, as each Octorok appeared.");
            case "spawn":
                return (Spawn.Status, "make an actor appear at a point or a placed actor", Spawn.Note);
            // Seen in the owner's game runs (2026-12-23, Longshot nightly 1759). A given item is then put on by the same call as one he has.
            case "equip" when action is { Text: "shield" or "sword" or "boots", Op: "wear" or "give" } or { Text: "tunic", Op: "wear" or "off" }:
                return (BlockStatus.Proven, $"{BlockValues.ChangeWords(BlockValues.ValueOf(action)!, action.Op)}: Link's {action.Text}",
                    "Run in a game by the owner (2026-12-23): the Goron Tunic and Iron Boots he had were put on, the Mirror Shield, Broken Giant's Knife and "
                    + "Hover Boots he lacked were given and put on, the tunic was taken off, and child Link's sword and shield were refused for adult Link.");
            case "link":
                string property = LinkProperties.FirstOrDefault(item => item.Id == action.Name).Words ?? action.Name;
                string op = ChangeOps.FirstOrDefault(item => item.Op == action.Op).Words ?? action.Op;
                return (BlockStatus.Preview, $"{op} Link's {property}", "In Longshot's docs (writes.md); not run in a game yet.");
            case "actor" when action is { Text: "health", Op: "set" } && zero:
                return (BlockStatus.Proven, "defeat an actor (health 0)",
                    "Run in a game by the owner: Octoroks and Tektites fell at once, the game's death and drops played.");
            case "actor" when action is { Text: "health", Op: "sub" }:
                return (BlockStatus.Proven, "decrease an actor's health",
                    "Seen in a game run (2026-12-07, Longshot main f11da3bc8, the guard-test mod driven over the control bridge): each block took 3 of a Wolfos's 9, and the third, reaching 0, "
                    + "defeated it through the game's damage (its death played).");
            case "actor" when BlockProperties.Property(action.Text) is { } changed:
                return (changed.Status, $"change an actor's {changed.Words}", changed.Note);
            case "world" when BlockProperties.World(action.Name) is { } state:
                return (state.Status, "the world: " + state.Words, state.Note);
        }
        return ActionKinds.FirstOrDefault(item => item.Kind == action.Kind).Block is { } block ? (block.Status, block.Title, block.Note) : null;
    }

    /// <summary>What a row uses that no game run has confirmed yet, in words with why: the warning its badge carries.</summary>
    public static List<string> Unconfirmed(BlockRow row) =>
        StatusesOf(row).Where(item => item.Status != BlockStatus.Proven).Select(item => $"{item.What}: {item.Note}").Distinct().ToList();

    /// <summary>What a damage rule uses that no game run has confirmed yet, in words.</summary>
    public static List<string> Unconfirmed(DamageBlock rule)
    {
        // Seen in an owner's run (2026-12-05): both sides, with a kind of damage, multiply, add, at least and at most.
        var parts = new List<string>();
        if (rule.Target.Trim().Length > 0) parts.Add("only hits to " + rule.Target.Trim());
        if (BlockEvents.HitItemOf(rule.With.Trim()) is { } item) parts.Add($"hit with {item.Name}: {BlockEvents.HitItemNote}");
        if (ActionsOf(rule) is { } then)
            parts.AddRange(StatusesOf(then).Where(item => item.Status != BlockStatus.Proven).Select(item => $"{item.What}: {item.Note}"));
        return parts.Distinct().ToList();
    }

    /// <summary>
    /// A damage rule's other actions as the hit row that does them: Link is hit (the damage Link takes) or an actor is hit (the
    /// damage others take), so they are checked, described and made as a row's are. Null when the rule has none. The rule's
    /// own filters (who dealt it, to whom, with what) are the listener's, made by <see cref="Compile"/>.
    /// </summary>
    public static BlockRow? ActionsOf(DamageBlock rule) => rule.AllThen.Count == 0 ? null
        : new BlockRow(new BlockTrigger(rule.Side == "dealt" ? "hit" : "link-hit", ""), new ValueCondition("any", "0"), [], rule.AllThen);

    /// <summary>The badge of a row: an error when it is not complete, else Proven only when every option it uses is.</summary>
    public static RowBadge BadgeOf(BlockRow row)
    {
        if (ProblemsOf(row).Count > 0) return RowBadge.Error;
        return StatusesOf(row).All(item => item.Status == BlockStatus.Proven) ? RowBadge.Proven : RowBadge.Preview;
    }

    /// <summary>The badge of a damage rule: Proven unless it limits the hits to one type of actor or does something else not run yet.</summary>
    public static RowBadge BadgeOf(DamageBlock rule)
    {
        if (ProblemsOf(rule).Count > 0) return RowBadge.Error;
        return Unconfirmed(rule).Count == 0 ? RowBadge.Proven : RowBadge.Preview;
    }

    /// <summary>
    /// The export's lines for the blocks that use what no game run has confirmed: one line naming each such rule and what
    /// in it, so the build output says it as the panel's badges do. Rules that are not complete are left out of the code
    /// and are not named here.
    /// </summary>
    public static void ExportWarnings(string projectDir, ICollection<string> warnings)
    {
        BlockFile file;
        try { file = Read(projectDir); }
        catch (InvalidOperationException) { return; }
        var said = new List<string>();
        var problems = AllProblems(file.Rows, file.AllRules);
        foreach (var (row, i) in file.Rows.Select((row, i) => (row, i)))
        {
            if (problems[i].Count > 0) continue;
            var parts = StatusesOf(row).Where(item => item.Status != BlockStatus.Proven).Select(item => item.What).Distinct().ToList();
            if (parts.Count > 0) said.Add($"\"{NameOf(row)}\" ({string.Join(", ", parts)})");
        }
        foreach (var (rule, j) in file.AllRules.Select((rule, j) => (rule, j)))
        {
            if (problems[file.Rows.Count + j].Count > 0) continue;
            var parts = Unconfirmed(rule);
            if (parts.Count > 0) said.Add($"\"{NameOf(rule)}\" ({string.Join(", ", parts)})");
        }
        if (said.Count > 0)
            warnings.Add("Blocks: these rules use what no game run has confirmed yet, so they may not work as their words say: "
                + string.Join("; ", said) + ".");
    }

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);

    public static string GeneratedPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static string HelpersPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), GeneratedHelpers);

    public static BlockAction Log(string text) => new("log", Text: text);

    public static BlockRow NewRow(string flag = "", string? name = null) =>
        new(new BlockTrigger("flag", flag), new ValueCondition("any", "0"), [], [Log("{flag}: {previous} -> {value}")], name);

    /// <summary>A new rule for the kind of trigger, with a log line that suits it.</summary>
    public static BlockRow NewRow(string kind, string arg, string? name) =>
        new(new BlockTrigger(kind, arg), new ValueCondition("any", "0"), [],
            [Log(BlockEvents.For(kind).Log)], name);

    public static BlockAction NewAction(string kind) => kind switch
    {
        "log" => Log("{flag}: {previous} -> {value}"),
        "set-flag" => new BlockAction(kind, Name: "", Number: "1"),
        "give-item" or "take-item" => new BlockAction(kind, Name: "Item_Bomb", Number: "1"),
        "spawn" => new BlockAction(kind, Name: "", At: new BlockPlace()),
        "link" => new BlockAction(kind, Name: "hearts", Number: "1", Op: "add"),
        "actor" => new BlockAction(kind, Name: "", Text: "health", Number: "1", Op: "sub"),
        "world" => new BlockAction(kind, Name: "openForest", Op: "on"),
        "run" or "cutscene" => new BlockAction(kind),
        "equip" => BlockValues.NewChange("shield"),
        "change" => BlockValues.NewChange("hearts"),
        _ => throw new ArgumentException("No such action: " + kind),
    };

    public static DamageBlock NewRule(string side = "taken") => new(side, "", "", "2", "", "", "");

    /// <summary>A new load-time change: an Octorok's most health set to 4.</summary>
    public static ActorTuning NewTuning() => new("Enemy_Octorok", "max-health", "set", "4");

    /// <summary>
    /// The row waiting for another kind of trigger: its name cleared, its value condition dropped, and a log line that used
    /// words the new trigger does not have (such as {previous} for a map) given one that suits it.
    /// </summary>
    public static BlockRow WithTrigger(BlockRow row, string kind)
    {
        var made = NewRow(kind, "", row.Name);
        var then = row.Then.Select(action => action.Kind == "log"
            && Regex.Matches(action.Text, @"\{(\w+)\}").Any(hole => !AllHolesOf(kind).Contains(hole.Groups[1].Value))
                ? made.Then[0] : action).ToList();
        return row with { When = made.When, If = made.If, And = KeepFor(row.And, kind), Then = then, Inputs = kind == "function" ? row.Inputs : null };

        // (a test of what the old event brought means nothing for the new one: it goes, and an emptied group with it)
        static List<BlockCondition> KeepFor(List<BlockCondition> items, string kind) =>
        [
            .. items.Select(item => item.IsGroup ? item with { Items = KeepFor(item.Children, kind) } : item)
                .Where(item => item.IsGroup ? item.Children.Count > 0 : !BlockEvents.IsField(item.Subject) || BlockEvents.Field(kind, item.Subject) is not null),
        ];
    }

    // ---- the file ----

    /// <summary>The mod's blocks; none when the file is not there or is not one Forge can read. A file of format 1 is read as format 2.</summary>
    public static BlockFile Read(string projectDir) => ReadFile(Path(projectDir), $"{Folder}/{FileName}");

    /// <summary>A file of blocks: the mod's, or the user's library (<see cref="BlockLibrary"/>). <paramref name="name"/> is what a refusal calls it.</summary>
    internal static BlockFile ReadFile(string file, string name)
    {
        if (!File.Exists(file)) return new BlockFile(Format, [], null, []);
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject
                ?? throw new InvalidOperationException($"{name} is not a file of blocks, so it is left as it is.");
            if ((int?)node["format"] > Format)
                throw new InvalidOperationException($"{name} is of a newer Forge than this one, so it is left as it is.");
            return Normalise(Migrate(node).Deserialize<BlockFile>(Json));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            if (ex is InvalidOperationException && ex.Message.StartsWith(name, StringComparison.Ordinal)) throw;
            throw new InvalidOperationException($"{name} is not a file of blocks, so it is left as it is.");
        }
    }

    static BlockFile Normalise(BlockFile? read)
    {
        if (read is null || read.Rows is null) throw new InvalidOperationException($"{Folder}/{FileName} is not a file of blocks, so it is left as it is.");
        return read with
        {
            Format = Format,
            Rows = [.. read.Rows.Where(row => row?.When is not null && row.If is not null).Select(Fill)],
            Rules = [.. (read.Rules ?? []).Where(rule => rule is not null)],
            Tunings = [.. (read.Tunings ?? []).Where(tuning => tuning is not null)],
        };
    }

    static BlockRow Fill(BlockRow row) => row with
    {
        And = row.And ?? [], Then = row.Then ?? [],
        Inputs = row.Inputs?.Where(input => input is not null).Select(input => new BlockInput(input.Name ?? "", input.Value ?? "")).ToList(),
    };

    /// <summary>
    /// Format 1 had <c>when: { flag }</c> and <c>then: { text }</c>; format 2 has a kind of trigger and a list of things to do,
    /// and its <c>set-life</c> / <c>set-rupees</c> are format 3's <c>link</c> action with <c>set</c>.
    /// </summary>
    static JsonObject Migrate(JsonObject file)
    {
        int format = (int?)file["format"] ?? 1;
        if (format >= Format || file["rows"] is not JsonArray rows) return file;
        foreach (var row in rows.OfType<JsonObject>())
        {
            if (format == 1)
            {
                if (row["when"] is JsonObject when && when["kind"] is null)
                {
                    string flag = (string?)when["flag"] ?? "";
                    row["when"] = new JsonObject { ["kind"] = "flag", ["arg"] = flag };
                }
                if (row["then"] is JsonObject then)
                    row["then"] = new JsonArray(new JsonObject { ["kind"] = "log", ["text"] = (string?)then["text"] ?? "" });
            }
            // Format 3's conditions were all flags; a test names its subject now. (Undo's text has no format, and its
            // tests already have a subject, so they are left as they are.)
            if (row["and"] is JsonArray ands)
                foreach (var test in ands.OfType<JsonObject>())
                    if (test["subject"] is null && test["flag"] is not null)
                    {
                        test["subject"] = "flag";
                        test["arg"] = (string?)test["flag"] ?? "";
                        test.Remove("flag");
                    }
            if (row["then"] is JsonArray actions)
                foreach (var action in actions.OfType<JsonObject>())
                    if ((string?)action["kind"] == "spawn" && action["at"] is null)
                        action["at"] = new JsonObject { ["kind"] = "link", ["side"] = "x", ["distance"] = (string?)action["number"] ?? "0", ["facing"] = "none" };
                    else if ((string?)action["kind"] is "set-life" or "set-rupees")
                    {
                        action["name"] = (string?)action["kind"] == "set-life" ? "hearts" : "rupees";
                        action["kind"] = "link";
                        action["op"] = "set";
                    }
        }
        file["format"] = Format;
        return file;
    }

    /// <summary>The rows and rules as text, for undo and for comparing.</summary>
    public static string Serialize(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null,
        IReadOnlyList<ActorTuning>? tunings = null) =>
        JsonSerializer.Serialize(new { rows, rules = rules ?? [], tunings = tunings ?? [] }, Json);

    /// <summary>The load-time changes of a <see cref="Serialize"/> text.</summary>
    public static List<ActorTuning> DeserializeTunings(string text) =>
        Normalise(Migrate(JsonNode.Parse(text) as JsonObject ?? new JsonObject()).Deserialize<BlockFile>(Json)).AllTunings;

    /// <summary>The rows of a <see cref="Serialize"/> text.</summary>
    public static List<BlockRow> Deserialize(string text) => DeserializeAll(text).Rows;

    /// <summary>The rows and rules of a <see cref="Serialize"/> text.</summary>
    public static (List<BlockRow> Rows, List<DamageBlock> Rules) DeserializeAll(string text)
    {
        var read = Normalise(Migrate(JsonNode.Parse(text) as JsonObject ?? new JsonObject()).Deserialize<BlockFile>(Json));
        return (read.Rows, read.AllRules);
    }

    // ---- checking ----

    public static bool ValidNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    static bool ValidWhole(string text, long least, long most, out long value)
    {
        value = 0;
        if (!ValidNumber(text, out double number) || number != Math.Floor(number) || number < least || number > most) return false;
        value = (long)number;
        return true;
    }

    static readonly Regex TypeName = new(@"^[A-Za-z0-9_]{1,63}$", RegexOptions.Compiled);
    static readonly Regex MapName = new(@"^[A-Za-z0-9_.\-]{1,63}$", RegexOptions.Compiled);

    /// <summary>The words that can be put in a log line for a kind of trigger.</summary>
    public static string[] HolesOf(string kind) => BlockEvents.For(kind).Holes;

    /// <summary>
    /// The game's name for a map, as <c>mapLoaded</c>'s <c>e.map</c> and <c>state().map</c> give it: the banc file's stem
    /// without <c>_Static</c> or <c>_Dynamic</c>, such as <c>KokiriForest_Child</c> (seen in a run; docs/formats/lighting.md).
    /// </summary>
    public static string GameMapName(string banc)
    {
        string stem = System.IO.Path.GetFileName(banc.Replace('\\', '/')).Split('.')[0];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (stem.EndsWith(suffix, StringComparison.Ordinal)) return stem[..^suffix.Length];
        return stem;
    }

    /// <summary>The maps whose game name is like a typed one that is not a map: the same but for case, or holding it.</summary>
    public static List<string> MapsLike(string typed, IEnumerable<string> maps) => NamesLike(typed, maps);

    /// <summary>The names like a typed one that is not among them: the same but for case, or holding it (at most four).</summary>
    public static List<string> NamesLike(string typed, IEnumerable<string> names)
    {
        typed = typed.Trim();
        if (typed.Length == 0) return [];
        return [.. names.Where(name => name.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(name => name, StringComparer.Ordinal).Take(4)];
    }

    /// <summary>
    /// The game's items by the name the mod API takes and gives them (<c>items.grant</c>, <c>items.granted</c>): the
    /// name of the item's actor, such as <c>Item_Bomb</c>, read from the dump's actor packs (<c>Pack/Actor/Item_*.pack.zs</c>).
    /// His swords, shields, tunics, boots, Bow and Slingshot are held by names of their own (<c>Weapon_Shield_Hylian</c>).
    /// </summary>
    public static List<string> GameItemNames(IEnumerable<string> packFiles) =>
        [.. packFiles.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/')).Split('.')[0])
            .Where(name => (name.StartsWith("Item_", StringComparison.Ordinal) && name.Length > "Item_".Length) || HeldGear.ContainsKey(name))
            .Distinct().Order(StringComparer.Ordinal)];

    /// <summary>
    /// The kinds of actor the spawn list offers, by the start of the actor's name, with the word shown beside each. The
    /// rest (map pieces <c>Land_*</c>, effects, sounds, music, cutscene pieces) can still be typed.
    /// </summary>
    public static readonly (string Prefix, string Kind)[] SpawnKinds =
    [
        ("Enemy_", "enemy"), ("Npc_", "character"), ("Animal_", "animal"), ("EnvironmentalAnimal_", "animal"), ("Obj_", "object"),
        ("FldObj_", "object"), ("TBox_", "chest"), ("Item_", "item"), ("Weapon_", "weapon"), ("Armor_", "armour"), ("Shop_", "shop"),
    ];

    /// <summary>Every actor of the game by the name <c>actors.spawn</c> takes: the dump's actor packs (<c>Pack/Actor/&lt;type&gt;.pack</c>).</summary>
    public static List<string> GameActorNames(IEnumerable<string> packFiles) =>
        [.. packFiles.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/')).Split('.')[0])
            .Where(name => TypeName.IsMatch(name)).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The kind an actor is listed under for spawning ("enemy", "character" …), or null when the list leaves it out.</summary>
    public static string? SpawnKind(string actor) =>
        SpawnKinds.FirstOrDefault(entry => actor.StartsWith(entry.Prefix, StringComparison.Ordinal)).Kind;

    /// <summary>What Link holds under another name than <c>Item_...</c>, with its words. (Masks are lent, so they are not here.)</summary>
    static readonly Dictionary<string, string> HeldGear = BlockValues.Equipment.Where(item => item.Slot != "accessory")
        .Select(item => (item.Name, item.Note)).Concat([("Weapon_Range_SlingShot", "the Slingshot"), ("Weapon_Range_Bow", "the Bow")])
        .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);

    /// <summary>The words shown beside an item's name: <c>Item_BombBag_Large</c> is "Bomb Bag Large".</summary>
    public static string ItemWords(string item) => HeldGear.TryGetValue(item, out string? gear) ? gear : MapSelection.DisplayName(item.StartsWith("Item_", StringComparison.Ordinal) ? item[5..] : item);

    /// <summary>
    /// Whether a name is one of the items: the item itself, or a dungeon's item named with its dungeon after it, as the
    /// API takes them (<c>Item_Dungeon_SmallKey_ForestTemple</c> for the pack <c>Item_Dungeon_SmallKey</c>).
    /// </summary>
    public static bool KnownItem(string name, IReadOnlyCollection<string> items) =>
        items.Contains(name) || (name.StartsWith("Item_Dungeon_", StringComparison.Ordinal)
            && name.Split('_') is { Length: > 3 } parts && items.Contains(string.Join('_', parts[..3])));

    static void CheckNumber(List<string> problems, string label, string text, double least, double most, bool whole = false, bool quarters = false)
    {
        if (!ValidNumber(text, out double number)) problems.Add($"{label}: the number is not a number.");
        else if (number < least || number > most) problems.Add($"{label}: the number is from {least.ToString(CultureInfo.InvariantCulture)} to {most.ToString(CultureInfo.InvariantCulture)}.");
        else if (whole && number != Math.Floor(number)) problems.Add($"{label}: the number is a whole number.");
        else if (quarters && number * 4 != Math.Floor(number * 4)) problems.Add($"{label}: hearts go by quarters (0.25).");
    }

    /// <summary>What is wrong with one row, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockRow row) => [.. InputProblems(row), .. CheckRow(WithSamples(row))];

    /// <summary>What is wrong with a row whose boxes hold values and no inputs (a log line may have the row's own).</summary>
    static List<string> CheckRow(BlockRow row)
    {
        var problems = new List<string>();
        string arg = row.When.Arg.Trim();
        switch (row.When.Kind)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("Name the flag.");
                else if (!FlagHooks.ValidFlag(arg))
                    problems.Add("A flag's name has letters, digits, _ and . only (a struct path such as PlayerStatus.Life is fine).");
                if (row.If.Op != "any")
                {
                    if (!Ops.Any(item => item.Op == row.If.Op)) problems.Add("Choose how the new value is compared.");
                    else if (NeedsNumber(row.If.Op) && !ValidNumber(row.If.Value, out _)) problems.Add("The number to compare with is not a number.");
                }
                break;
            case "map":
                if (arg.Length > 0 && !MapName.IsMatch(arg)) problems.Add("A map's name has letters, digits, _, . and - only (or leave it empty for any map).");
                break;
            case "item":
                if (arg.Length > 0 && !TypeName.IsMatch(arg)) problems.Add("An item's name has letters, digits and _ only, such as Item_Bomb (or leave it empty for any item).");
                break;
            case "equipment":
                if (arg.Length > 0 && !TypeName.IsMatch(arg)) problems.Add("What he puts on has letters, digits and _ only, such as Weapon_Shield_Hylian (or leave it empty for any change).");
                break;
            case "actor" or "animation":
                // Every actor of the game would be hundreds a map: the rule names one actor file.
                if (!TypeName.IsMatch(arg)) problems.Add("Name the actor's file, such as Enemy_Octorok (letters, digits and _).");
                break;
            case "hit" or "link-hit" or "blocks" or "link-blocks" or "died":
                if (arg.Length > 0 && !TypeName.IsMatch(arg)) problems.Add("An actor's file has letters, digits and _ only, such as Enemy_Octorok (or leave it empty for every actor).");
                break;
            case "cutscene" or "moment":
                if (arg.Length > 0 && !Cutscenes.IsName(arg)) problems.Add("A cutscene's name has letters, digits, _ and spaces only (or leave it empty for any cutscene).");
                break;
            case "function":
                if (arg.Length == 0) problems.Add("Name the function.");
                else if (!FunctionName.IsMatch(arg)) problems.Add("A function's name starts with a letter and has letters, digits, _ and spaces only, such as heal Link.");
                break;
            default:
                problems.Add("Choose what the rule waits for.");
                break;
        }
        int tests = Tests(row.And).Count();
        if (tests > MostConditions) problems.Add($"At most {MostConditions} conditions.");
        int number = 0;
        void CheckAll(List<BlockCondition> items, int depth)
        {
            foreach (var item in items)
            {
                if (item.IsGroup)
                {
                    if (item.Group is not ("any" or "all")) problems.Add("Choose whether a group needs any or all of its conditions.");
                    if (item.Children.Count == 0) problems.Add("A group has no conditions: add one, or take the group away.");
                    if (depth >= DeepestGroup) problems.Add($"Groups go at most {DeepestGroup} deep.");
                    CheckAll(item.Children, depth + 1);
                    continue;
                }
                number++;
                string label = $"Condition {number}";
                problems.AddRange(ProblemsOf(item, row.When.Kind).Select(text => $"{label}: {text}"));
            }
        }
        CheckAll(row.And, 1);
        if (row.Then.Count == 0) problems.Add("Add something to do.");
        if (row.Then.Count > MostActions) problems.Add($"At most {MostActions} things to do.");
        for (int i = 0; i < row.Then.Count; i++)
        {
            var action = row.Then[i];
            string label = row.Then.Count > 1 ? $"Action {i + 1}" : "";
            void Say(string text) => problems.Add(label.Length == 0 ? char.ToUpperInvariant(text[0]) + text[1..] : $"{label}: {text}");
            switch (action.Kind)
            {
                case "log":
                    if (action.Text.Trim().Length == 0) Say($"write what the log line says.");
                    foreach (Match hole in Regex.Matches(action.Text, @"\{(\w+)\}"))
                        if (!AllHolesOf(row.When.Kind).Contains(hole.Groups[1].Value) && FindInput(row, hole.Groups[1].Value) is null)
                            problems.Add((label.Length == 0 ? "" : label + ": ") + $"{{{hole.Groups[1].Value}}} is not known here: use {string.Join(", ", row.AllInputs.Select(input => input.Name.Trim()).Concat(AllHolesOf(row.When.Kind)).Select(item => "{" + item + "}"))}.");
                    break;
                case "set-flag":
                    if (action.Name.Trim().Length == 0) Say($"name the flag to set.");
                    else if (!FlagHooks.ValidFlag(action.Name.Trim())) Say($"a flag's name has letters, digits, _ and . only.");
                    if (!ValidWhole(action.Number, int.MinValue, int.MaxValue, out _)) Say($"the value is a whole number (1 turns a switch on, 0 off).");
                    break;
                case "give-item" or "take-item":
                    if (!TypeName.IsMatch(action.Name.Trim())) Say($"name the item, such as Item_Bomb (letters, digits and _).");
                    if (!ValidWhole(action.Number, 1, 999, out _)) Say($"how many is a whole number from 1 to 999.");
                    break;
                case "equip":
                    if (BlockValues.ValueOf(action) is not { } slot || BlockValues.SlotOf(slot.Id) is null) { Say("choose what Link changes: his sword, shield, tunic, mask or boots."); break; }
                    if (!slot.ChangeOps.Contains(action.Op)) { Say($"choose to put on or take off {slot.Words}."); break; }
                    if (action.Op == "off") break;
                    string wear = action.Name.Trim();
                    if (wear is BlockValues.NoEquipment or "Armor_Adult_Normal") Say("to wear nothing there (for the tunic: the Kokiri Tunic), choose take off.");
                    else if (!TypeName.IsMatch(wear)) Say($"name what he puts on, such as {BlockValues.EquipmentFor(slot.Id)![0].Name} (letters, digits and _).");
                    else if (BlockValues.Equipment.FirstOrDefault(item => item.Name == wear) is { Name: not null } other && other.Slot != BlockValues.SlotOf(slot.Id))
                        Say($"{wear} is {other.Note}, which does not go there ({slot.Words}).");
                    break;
                case "spawn":
                    if (!TypeName.IsMatch(action.Name.Trim())) Say($"name the actor's type, such as Enemy_Octorok (letters, digits and _).");
                    var at = action.At ?? new BlockPlace();
                    if (!Facings.Any(item => item.Id == at.Facing)) Say("choose which way it faces.");
                    if (at.Kind == "link")
                    {
                        if (!Sides.Any(item => item.Id == at.Side)) Say("choose which side of Link.");
                        CheckNumber(problems, label.Length == 0 ? "Metres" : label + " (metres)", at.Distance, at.Side == "x" ? -1000 : 0, 1000);
                    }
                    else if (at.Kind is "point" or "placement")
                    {
                        if (!MapName.IsMatch(at.Map.Trim()))
                            Say(at.Kind == "point" ? "pick the point: select a node in a map's Actors scene, then Use the selected."
                                : "pick the actor: select one in a map's Actors scene, then Use the selected.");
                        else if (!ValidNumber(at.X, out _) || !ValidNumber(at.Y, out _) || !ValidNumber(at.Z, out _)) Say("the point is not three numbers.");
                    }
                    else Say("choose where it appears.");
                    if (action.Op is "alive" or "total")
                    {
                        if (!ValidWhole(action.Number, 1, MostSpawned, out _)) Say($"how many at most is a whole number from 1 to {MostSpawned}.");
                    }
                    else if (action.Op.Length > 0) Say("choose how many it makes.");
                    break;
                case "actor":
                    string target = TargetOf(action);
                    if (!ActorTargets.Any(item => item.Id == target)) Say("choose which actors it changes.");
                    else if (!TargetsFor(row.When.Kind).Contains(target))
                        Say($"\"{ActorTargets.First(item => item.Id == target).Words.Replace(" of", "", StringComparison.Ordinal)}\" comes with another trigger: choose which actors it changes.");
                    if (target is "event" or "dealer")
                    {
                        if (action.Name.Trim().Length > 0 && !TypeName.IsMatch(action.Name.Trim())) Say("an actor's file has letters, digits and _ only (or leave it empty for any).");
                    }
                    else if (!TypeName.IsMatch(action.Name.Trim())) Say("name the actor's file, such as Enemy_Octorok (letters, digits and _).");
                    if (target == "near") CheckNumber(problems, label.Length == 0 ? "Metres" : $"{label} (metres)", action.Within ?? "", 0.5, FarthestNear, whole: false);
                    var changed = BlockProperties.LiveProperties.FirstOrDefault(item => item.Id == action.Text);
                    if (changed is null) { Say("choose what of the actor to change."); break; }
                    if (!changed.Ops.Contains(action.Op)) { Say($"choose how its {changed.Words} changes."); break; }
                    // Set to 0 defeats the actor; a change is at least 1.
                    if (changed.Id == "health")
                        CheckNumber(problems, label.Length == 0 ? "Health" : $"{label} (health)", action.Number, action.Op == "set" ? 0 : 1, changed.Most, whole: true);
                    break;
                case "run":
                    if (action.Name.Trim().Length == 0) Say("name the function to run.");
                    break;
                case "cutscene":
                    if (action.Name.Trim().Length == 0) Say("name the cutscene to play.");
                    else if (!Cutscenes.IsName(action.Name.Trim())) Say("a cutscene's name has letters, digits, _ and spaces only.");
                    break;
                case "world":
                    if (BlockProperties.World(action.Name) is not { } state) Say("choose the world's state.");
                    else if (state.Status == BlockStatus.LeftOut) Say($"\"{state.Words}\" is left out: {state.Note}");
                    if (action.Op is not ("on" or "off")) Say("choose on or off.");
                    break;
                case "link":
                    var property = LinkProperties.FirstOrDefault(item => item.Id == action.Name);
                    if (property.Id is null) { Say("choose what of Link to change."); break; }
                    if (!ChangeOps.Any(item => item.Op == action.Op)) { Say("choose to set, increase or decrease."); break; }
                    string what = char.ToUpperInvariant(property.Words[0]) + property.Words[1..];
                    // A set can be any value Link can have; a change is at least the smallest step.
                    double least = action.Op == "set" ? property.Least : property.Id == "hearts" ? 0.25 : 1;
                    CheckNumber(problems, label.Length == 0 ? what : $"{label} ({property.Words})", action.Number, least, property.Most,
                        whole: property.Id != "hearts", quarters: property.Id == "hearts");
                    break;
                default:
                    Say($"choose what to do.");
                    break;
            }
        }
        return problems;
    }

    /// <summary>What is wrong with one damage rule; empty when it is complete.</summary>
    public static List<string> ProblemsOf(DamageBlock rule)
    {
        var problems = new List<string>();
        if (rule.Side is not ("taken" or "dealt")) problems.Add("Choose whose hits the rule changes.");
        if (rule.From.Trim().Length > 0 && !TypeName.IsMatch(rule.From.Trim())) problems.Add("Who dealt it: a type name has letters, digits and _ only (or leave it empty for every hit).");
        if (rule.Target.Trim().Length > 0 && !TypeName.IsMatch(rule.Target.Trim())) problems.Add("Who is hit: a type name has letters, digits and _ only (or leave it empty).");
        // (a rule is of one kind of damage, which a mod's own sword does not say)
        if (rule.With.Trim().Length > 0 && !BlockEvents.HitThings.Any(item => item.Name == rule.With.Trim()))
            problems.Add($"Hit with: an item or a kind of damage from the list, such as Weapon_Sword_Master or smallWeapon, not {rule.With.Trim()} (or leave it empty for every hit).");
        else if (BlockEvents.HitItemOf(rule.With.Trim()) is { } item && rule.From.Trim() is { Length: > 0 } and not "Player")
            problems.Add($"Hit with {item.Name}: that is Link's, so no hit from {rule.From.Trim()} is dealt with it. Choose a kind of damage, such as body.");
        var used = new[] { rule.Scale, rule.Add, rule.Min, rule.Max }.Count(text => text.Trim().Length > 0);
        if (used == 0) problems.Add("Say what the rule does to a hit: multiply it, add to it, or keep it above or below a number.");
        if (rule.Scale.Trim().Length > 0) CheckNumber(problems, "Multiply by", rule.Scale, 0, 1000);
        if (rule.Add.Trim().Length > 0) CheckNumber(problems, "Add (quarter hearts)", rule.Add, -1000, 1000, whole: true);
        if (rule.Min.Trim().Length > 0) CheckNumber(problems, "At least (quarter hearts)", rule.Min, 0, 1000, whole: true);
        if (rule.Max.Trim().Length > 0) CheckNumber(problems, "At most (quarter hearts)", rule.Max, 0, 1000, whole: true);
        if (ValidNumber(rule.Min, out double least) && ValidNumber(rule.Max, out double most) && least > most) problems.Add("The least a hit does cannot be more than the most.");
        if (ActionsOf(rule) is { } then) problems.AddRange(ProblemsOf(then));
        return problems;
    }

    /// <summary>A new test of a subject, with a comparison and a value that suit it.</summary>
    public static BlockCondition NewTest(string subject = "flag") => subject switch
    {
        _ when BlockEvents.AnyField(subject) is { } field => field.Number ? new(subject, "", "ge", "1") : new(subject, "", "eq", ""),
        "map" => new("map", "", "eq", "KokiriForest_Child"),
        "cutscene" => new("cutscene", "", "eq", BlockValues.NoEquipment),
        "age" => new("age", "", "eq", "child"),
        "hearts" or "max-hearts" => new(subject, "", "ge", "3"),
        "item" => new("item", "Item_Bomb", "ge", "1"),
        _ when BlockValues.SlotOf(subject) is { } slot => new(subject, "", "eq", BlockValues.Equipment.First(item => item.Slot == slot).Name),
        "flag" => new("flag", "", "eq", "1"),
        _ => new(subject, "", "ge", "1"),
    };

    /// <summary>
    /// The conditions with the one at <paramref name="path"/> (indexes from the top, then into groups) changed, or
    /// taken away when <paramref name="change"/> gives null.
    /// </summary>
    public static List<BlockCondition> ChangeAt(IReadOnlyList<BlockCondition> items, IReadOnlyList<int> path, Func<BlockCondition, BlockCondition?> change)
    {
        var list = items.ToList();
        if (path.Count == 0 || path[0] < 0 || path[0] >= list.Count) return list;
        if (path.Count == 1)
        {
            if (change(list[path[0]]) is { } changed) list[path[0]] = changed;
            else list.RemoveAt(path[0]);
            return list;
        }
        var group = list[path[0]];
        list[path[0]] = group with { Items = ChangeAt(group.Children, [.. path.Skip(1)], change) };
        return list;
    }

    /// <summary>The conditions with one more at the end of the group at <paramref name="path"/> (the top when the path is empty).</summary>
    public static List<BlockCondition> AddAt(IReadOnlyList<BlockCondition> items, IReadOnlyList<int> path, BlockCondition item) =>
        path.Count == 0 ? [.. items, item] : ChangeAt(items, path, group => group with { Items = [.. group.Children, item] });

    /// <summary>What is wrong with one test of a condition, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockCondition test, string kind = "flag")
    {
        var problems = new List<string>();
        string arg = test.Arg.Trim(), value = test.Value.Trim();
        if (BlockEvents.IsField(test.Subject))
        {
            if (BlockEvents.Field(kind, test.Subject) is not { } field)
                problems.Add($"{BlockEvents.AnyField(test.Subject)?.Words ?? test.Subject} comes with another trigger: choose what to test.");
            else if (field.Status == BlockStatus.LeftOut) problems.Add($"{field.Words} is left out: {field.Note}");
            else if (!OpsFor(test.Subject).Contains(test.Op)) problems.Add("choose how it is compared.");
            else if (field.Number && !ValidNumber(value, out _)) problems.Add("the number to compare with is not a number.");
            else if (!field.Number && value.Length == 0) problems.Add($"name what {field.Words} is.");
            else if (!field.Allows(value) && field.Hole == "with")
                problems.Add($"{field.Words} is an item or a kind of damage from the list, such as Weapon_Sword_Master or smallWeapon, not {value}.");
            else if (!field.Number && !field.Allows(value))
                problems.Add($"{field.Words} is one of {string.Join(", ", field.Choices!.Select(choice => choice.Name))}, not {value}.");
            else if (test.Subject == "event.blocker" && BlockValues.Equipment.FirstOrDefault(item => item.Name == value) is { Name: not null, Slot: not "shield" } other)
                problems.Add($"{value} is {other.Note}, which is no shield.");
            return problems;
        }
        if (!Subjects.Any(item => item.Id == test.Subject)) { problems.Add("choose what to test."); return problems; }
        if (!OpsFor(test.Subject).Contains(test.Op)) { problems.Add("choose how it is compared."); return problems; }
        switch (test.Subject)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("name the flag.");
                else if (!FlagHooks.ValidFlag(arg)) problems.Add("a flag's name has letters, digits, _ and . only.");
                break;
            case "item":
                if (!TypeName.IsMatch(arg)) problems.Add("name the item, such as Item_Bomb (letters, digits and _).");
                break;
            case "map":
                if (!MapName.IsMatch(value)) problems.Add("name the map, such as KokiriForest_Child.");
                return problems;
            case "cutscene":
                if (value != BlockValues.NoEquipment && !Cutscenes.IsName(value)) problems.Add("name the cutscene, or none.");
                return problems;
            case "age":
                if (value is not ("child" or "adult")) problems.Add("Link's age is child or adult.");
                return problems;
            case "sword" or "shield" or "tunic" or "mask" or "boots":
                string example = BlockValues.EquipmentFor(test.Subject)![0].Name;
                if (!TypeName.IsMatch(value)) problems.Add($"name the {test.Subject}, such as {example}, or none.");
                else if (BlockValues.Equipment.FirstOrDefault(item => item.Name == value) is { Name: not null } known && known.Slot != BlockValues.SlotOf(test.Subject))
                    problems.Add($"{value} is {known.Note}, which is never Link's {test.Subject}.");
                return problems;
        }
        if (NeedsNumber(test.Op))
        {
            if (!ValidNumber(value, out double number)) problems.Add("the number to compare with is not a number.");
            else if (test.Subject is "hearts" or "max-hearts" && number * 4 != Math.Floor(number * 4)) problems.Add("hearts go by quarters (0.25).");
            else if (test.Subject is "rupees" or "magic" or "item" && number != Math.Floor(number)) problems.Add("the number is a whole number.");
        }
        return problems;
    }

    /// <summary>One test or group in words: "Link's hearts is at least 4", "(the map is A or the map is B)".</summary>
    public static string Words(BlockCondition item, bool top = false)
    {
        if (item.IsGroup)
        {
            string inner = string.Join(item.Group == "any" ? " or " : " and ", item.Children.Select(child => Words(child)));
            return top || item.Children.Count < 2 ? inner : "(" + inner + ")";
        }
        var field = BlockEvents.AnyField(item.Subject);
        string subject = item.Subject switch
        {
            "flag" => item.Arg.Trim(), "item" => "how many Link holds of " + item.Arg.Trim(),
            _ => field?.Words ?? Subjects.FirstOrDefault(entry => entry.Id == item.Subject).Words ?? item.Subject,
        };
        bool named = BlockValues.Named(item.Subject) || field is { Number: false };
        return $"{subject} {OpWords(item.Subject, item.Op)}{(NeedsNumber(item.Op) || named ? " " + item.Value.Trim() : "")}";
    }

    // ---- words ----

    static string Phrase(BlockAction action) => action.Kind switch
    {
        "log" => "write to the log",
        "set-flag" => $"set {action.Name.Trim()} to {action.Number.Trim()}",
        "give-item" => $"give Link {action.Number.Trim()} of {action.Name.Trim()}",
        "take-item" => $"take {action.Number.Trim()} of {action.Name.Trim()} from Link",
        "equip" => action.Op switch
        {
            "off" => $"take off Link's {action.Text}",
            "give" => $"put {action.Name.Trim()} on Link, given if he lacks it",
            _ => $"put {action.Name.Trim()} on Link if he has it",
        },
        "spawn" => $"make {action.Name.Trim()} appear {PlaceWords(action.At ?? new BlockPlace())}" + action.Op switch
        {
            "alive" => $", at most {action.Number.Trim()} at a time",
            "total" => $", at most {action.Number.Trim()} in all",
            _ => "",
        },
        "link" => action.Op switch
        {
            "add" => $"increase Link's {action.Name} by {action.Number.Trim()}",
            "sub" => $"decrease Link's {action.Name} by {action.Number.Trim()}",
            _ => $"set Link's {action.Name} to {action.Number.Trim()}",
        },
        "actor" => action.Text == "shown"
            ? $"{(action.Op == "off" ? "hide" : "show")} {TargetWords(action)}"
            : $"{BlockProperties.OpWords(action.Op).Split(' ')[0]} the health of {TargetWords(action)}"
                + (action.Op == "set" ? $" to {action.Number.Trim()}" : $" by {action.Number.Trim()}"),
        "world" => $"turn {action.Name} {(action.Op == "off" ? "off" : "on")}",
        "cutscene" => $"play the cutscene {action.Name.Trim()}",
        "run" => $"run {action.Name.Trim()}" + (action.Inputs?.Where(entry => entry.Value.Trim().Length > 0).ToList() is { Count: > 0 } given
            ? " with " + string.Join(", ", given.Select(entry => $"{entry.Key} {entry.Value.Trim()}")) : ""),
        _ => action.Kind,
    };

    /// <summary>Which actors an actor change changes, in words: "every Enemy_Wolfos here", "the event's actor", "the Enemy_Wolfos
    /// nearest Link", "each Enemy_Wolfos within 10 metres of Link".</summary>
    public static string TargetWords(BlockAction action)
    {
        string file = action.Name.Trim();
        string only = file.Length > 0 ? $" (only {file})" : "";
        return TargetOf(action) switch
        {
            "event" => "the event's actor" + only,
            "dealer" => "who dealt the hit" + only,
            "nearest" => $"the {file} nearest Link",
            "near" => $"each {file} within {(action.Within ?? "").Trim()} metres of Link",
            _ => $"every {file} here",
        };
    }

    /// <summary>The code that lists the actors an actor change changes, when it runs (a function: the change waits for play).</summary>
    static string TargetCode(BlockAction action)
    {
        string file = NameCode(action.Name);
        return TargetOf(action) switch
        {
            "event" => $"() => actorsByKey(e.key, {file})",
            "dealer" => $"() => actorsByKey(e.ownerKey ?? e.sourceKey, {file})",
            "nearest" => $"() => actorsNear({file}, {FarthestNear.ToString(CultureInfo.InvariantCulture)}, true)",
            "near" => $"() => actorsNear({file}, {Number(action.Within ?? "")}, false)",
            _ => $"() => actors.list({{ file: {file}, limit: 1024 }})",
        };
    }

    /// <summary>A place in words: "2 metres in front of Link, facing Link", "at Obj_GossipStone_A_01 in KokiriForest_Child".</summary>
    public static string PlaceWords(BlockPlace at)
    {
        string where = at.Kind switch
        {
            "point" => $"at ({at.X.Trim()}, {at.Y.Trim()}, {at.Z.Trim()}) in {at.Map.Trim()}",
            "placement" => $"at {(at.Label.Trim().Length > 0 ? at.Label.Trim() : "a placed actor")} in {at.Map.Trim()}",
            _ => at.Side == "x" ? $"{at.Distance.Trim()} metres from Link along the map's x axis"
                : $"{at.Distance.Trim()} metres {(Sides.FirstOrDefault(item => item.Id == at.Side).Words ?? at.Side).Replace("him", "Link").Replace("his", "Link's")}",
        };
        return at.Facing is "link" or "toward" ? where + ", " + Facings.First(item => item.Id == at.Facing).Words : where;
    }

    public static string Describe(BlockRow row)
    {
        string arg = row.When.Arg.Trim();
        string text = row.When.Kind switch
        {
            "map" => arg.Length > 0 ? $"When {arg} has loaded" : "When a map has loaded",
            "actor" => $"When {arg} appears",
            "item" => arg.Length > 0 ? $"When Link gets {arg}" : "When Link gets an item",
            "flag" => $"When {arg} changes",
            "function" => $"When a rule runs {arg}" + (row.AllInputs.Count > 0 ? $" ({string.Join(", ", row.AllInputs.Select(input => input.Name.Trim()))})" : ""),
            _ => NameOf(row with { Name = null }),
        };
        if (row.When.Kind == "flag" && row.If.Op != "any") text += $", if the new value {Ops.First(item => item.Op == row.If.Op).Words}{(NeedsNumber(row.If.Op) ? " " + row.If.Value.Trim() : "")}";
        if (row.And.Count > 0)
            text += (row.When.Kind == "flag" && row.If.Op != "any" ? ", and " : ", if ") + string.Join(" and ", row.And.Select(item => Words(item, row.And.Count == 1)));
        return text + ", " + (row.Then.Count == 0 ? "do nothing" : string.Join(", then ", row.Then.Select(Phrase)));
    }

    public static string Describe(DamageBlock rule)
    {
        var parts = new List<string>();
        if (rule.Scale.Trim().Length > 0) parts.Add("multiply it by " + rule.Scale.Trim());
        if (rule.Add.Trim().Length > 0) parts.Add("add " + rule.Add.Trim() + " quarter hearts");
        if (rule.Min.Trim().Length > 0) parts.Add("at least " + rule.Min.Trim());
        if (rule.Max.Trim().Length > 0) parts.Add("at most " + rule.Max.Trim());
        string who = rule.Side == "dealt" ? "a hit others take" : "a hit Link takes";
        if (rule.From.Trim().Length > 0) who += " from " + rule.From.Trim();
        if (rule.Target.Trim().Length > 0) who += " on " + rule.Target.Trim();
        if (rule.With.Trim().Length > 0) who += " with " + rule.With.Trim();
        string also = rule.AllThen.Count == 0 ? "" : ", then " + string.Join(", then ", rule.AllThen.Select(Phrase));
        return $"Always, for {who}: {string.Join(", ", parts)}{also}";
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>The log text as a template literal, with the holes filled from the event.</summary>
    static string Template(string text, string kind, string flag, BlockRow row)
    {
        var holes = HolesOf(kind);
        var sb = new StringBuilder("`");
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{')
            {
                var hole = Regex.Match(text[i..], @"^\{(\w+)\}");
                if (hole.Success && holes.Contains(hole.Groups[1].Value))
                {
                    string code = BlockEvents.For(kind).Fields.First(field => field.Hole == hole.Groups[1].Value).Code;
                    sb.Append(kind == "flag" && hole.Groups[1].Value == "flag" ? Escape(flag) : "${" + code + "}");
                    i += hole.Length - 1;
                    continue;
                }
                if (hole.Success && FindInput(row, hole.Groups[1].Value) is { } input)
                {
                    sb.Append("${" + InputId(input.Name) + "}");
                    i += hole.Length - 1;
                    continue;
                }
                if (hole.Success && BlockValues.Holes.Contains(hole.Groups[1].Value))
                {
                    // (a value any rule can read, as it is when the line is written)
                    sb.Append("${" + BlockValues.HoleCode(hole.Groups[1].Value) + "}");
                    i += hole.Length - 1;
                    continue;
                }
            }
            sb.Append(Escape(c.ToString()));
        }
        return sb.Append('`').ToString();

        static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
    }

    // ---- compiling ----

    /// <summary>The test of a value: a switch reads 0 or 1, so on is "not 0" and off is "0".</summary>
    static string Check(string value, string op, string number) => CheckCode(value, op, NeedsNumber(op) ? Number(number) : "");

    /// <summary>The same test against a number that is code already.</summary>
    static string CheckCode(string value, string op, string number) => op switch
    {
        "true" => $"{value} !== 0", "false" => $"{value} === 0",
        "gt" => $"{value} > {number}", "lt" => $"{value} < {number}", "ne" => $"{value} !== {number}",
        "ge" => $"{value} >= {number}", "le" => $"{value} <= {number}", _ => $"{value} === {number}",
    };

    /// <summary>
    /// The ammunition Longshot keeps waiting while Link's bag is full (its <c>AMMO_BAGS</c>), and the bags that hold it with
    /// how many (<c>AfterExpansionMaxNum</c> of the game's <c>PouchActorInfo</c>). No API tells how much he can hold.
    /// </summary>
    public static readonly (string Item, (string Bag, int Most)[] Bags)[] Ammunition =
    [
        ("Item_DekuStick", [("Item_StickBag_Small", 10), ("Item_StickBag_Medium", 20), ("Item_StickBag_Large", 30)]),
        ("Item_DekuNut", [("Item_NutBag_Small", 20), ("Item_NutBag_Medium", 30), ("Item_NutBag_Large", 40)]),
        ("Item_DekuSeed", [("Item_BulletBag_Small", 30), ("Item_BulletBag_Medium", 40), ("Item_BulletBag_Large", 50)]),
        ("Item_Arrow_Normal", [("Item_Quiver_Small", 30), ("Item_Quiver_Medium", 40), ("Item_Quiver_Large", 50)]),
        ("Item_Bomb", [("Item_BombBag_Small", 20), ("Item_BombBag_Medium", 30), ("Item_BombBag_Large", 40)]),
        ("Item_Bombchu", [("Item_BombBag_Small", 20), ("Item_BombBag_Medium", 30), ("Item_BombBag_Large", 40)]),
    ];

    /// <summary>An increase of Link's rupees is given as a rupee he picks up, so the game shows it; the other changes are written.</summary>
    static bool GivesRupees(BlockAction action) => action is { Kind: "link", Name: "rupees", Op: "add" };

    /// <summary>
    /// Whether a rule for an item Link gets gives him one it would run for again: it then runs only for what no mod gave
    /// (<c>e.mod</c>), or it would give without end.
    /// </summary>
    static bool GivesItself(BlockRow row, IReadOnlyList<BlockRow> rows)
    {
        string arg = row.When.Arg.Trim();
        return row.When.Kind == "item" && Unfold(row.Then, rows).Any(action => GivesRupees(action) ? arg.Length == 0 || arg.StartsWith("Obj_Rupee_", StringComparison.Ordinal)
            : (action.Kind == "give-item" || action is { Kind: "equip", Op: "give" }) && (arg.Length == 0 || arg == action.Name.Trim() || InputOf(action.Name) is not null));
    }

    /// <summary>The code of one thing a rule does.</summary>
    static string ActionCode(BlockAction action, BlockRow row, IReadOnlyList<BlockRow> rows, string flag, string slot) => action.Kind switch
    {
        "log" => $"log.info({Template(action.Text, row.When.Kind, flag, row)});",
        "set-flag" => $"setFlag({NameCode(action.Name)}, {Number(action.Number)});",
        "give-item" => $"giveItem({NameCode(action.Name)}, {Number(action.Number)});",
        "take-item" => $"takeItem({NameCode(action.Name)}, {Number(action.Number)});",
        "equip" => action.Op == "off" ? $"takeOff({Quote(BlockValues.SlotOf(action.Text)!)});"
            : $"{(action.Op == "give" ? "giveAndPutOn" : "putOn")}({Quote(BlockValues.SlotOf(action.Text)!)}, {NameCode(action.Name)});",
        "spawn" => action.Op is "alive" or "total"
            ? $"spawnAt({NameCode(action.Name)}, () => {PlaceCode(action.At ?? new BlockPlace())}, {Quote(slot)}, {Number(action.Number)}, {(action.Op == "alive" ? "true" : "false")});"
            : $"spawnAt({NameCode(action.Name)}, () => {PlaceCode(action.At ?? new BlockPlace())});",
        "link" when GivesRupees(action) => $"giveRupees({Number(action.Number)});",
        "link" => $"changeLink({Quote(action.Name switch { "hearts" => "life", "magic" => "magic", _ => "rupees" })}, {Quote(action.Op)}, "
            + $"{(action.Name == "hearts" ? Quarters(action.Number) : Number(action.Number))});",
        "actor" => action.Text == "shown"
            ? $"showActors({WordsCode(TargetWords(action))}, {TargetCode(action)}, {(action.Op == "off" ? "false" : "true")});"
            : $"changeActors({WordsCode(TargetWords(action))}, {TargetCode(action)}, {Quote(action.Op)}, {Number(action.Number)});",
        "cutscene" => $"cutscenes.play({NameCode(action.Name)});",
        "run" => RunCode(action, row, rows, flag),
        "world" => $"setWorld({Quote(action.Name)}, {(action.Op == "off" ? "false" : "true")});",
        _ => "",
    };

    /// <summary>The code of a condition: a test, or a group in brackets when it stands beside others.</summary>
    static string Expression(BlockCondition item, bool inner)
    {
        if (item.IsGroup)
        {
            string text = string.Join(item.Group == "any" ? " || " : " && ", item.Children.Select(child => Expression(child, item.Children.Count > 1)));
            return inner && item.Children.Count > 1 ? "(" + text + ")" : text;
        }
        string value = item.Value.Trim();
        if (item.Subject == "event.with" && BlockEvents.HitItemOf(value) is { } dealt) return (item.Op == "ne" ? "!" : "") + "(" + dealt.Code + ")";
        if (BlockEvents.AnyField(item.Subject) is { } field)
            return field.Number ? Check(field.Code, item.Op, value) : $"{field.Code} {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}";
        return item.Subject switch
        {
            "flag" => Check($"read({NameCode(item.Arg)})", item.Op, value),
            "map" => $"state().map {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}",
            "cutscene" => $"{BlockValues.HoleCode("playing")} {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}",
            "age" => $"state().age {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}",
            "hearts" => CheckCode("stat(\"life\")", item.Op, Quarters(value)),
            "max-hearts" => CheckCode("stat(\"maxLife\")", item.Op, Quarters(value)),
            "rupees" => Check("stat(\"rupees\")", item.Op, value),
            "magic" => Check("magic()", item.Op, value),
            "sword" or "shield" or "tunic" or "mask" or "boots" => $"{BlockValues.HoleCode(item.Subject)} {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}",
            _ => Check($"held({NameCode(item.Arg)})", item.Op, value),
        };
    }

    /// <summary>A place as the generated code's call that finds it when the change is made.</summary>
    static string PlaceCode(BlockPlace at) => at.Kind is "point" or "placement"
        ? $"at({Quote(at.Map.Trim())}, {Number(at.X)}, {Number(at.Y)}, {Number(at.Z)}, {Quote(at.Facing)})"
        : $"near({Quote(at.Side)}, {Number(at.Distance)}, {Quote(at.Facing)})";

    /// <summary>The generated script for the rows and rules. One that is not complete is left out of the code and says why.</summary>
    public static BlocksCode Compile(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null)
    {
        rules ??= [];
        var problems = AllProblems(rows, rules);
        var lines = new List<(int From, int To)?>(Enumerable.Repeat<(int, int)?>(null, rows.Count + rules.Count));
        var warnings = new List<string>();
        var complete = Enumerable.Range(0, rows.Count).Where(i => problems[i].Count == 0).ToList();
        var completeRules = Enumerable.Range(0, rules.Count).Where(j => problems[rows.Count + j].Count == 0).ToList();
        var code = new List<string> { Marker };
        // What the blocks call is a file of its own, so that this one shows the blocks and nothing else.
        var help = new List<string>();
        if (complete.Count == 0 && completeRules.Count == 0)
        {
            code.Add("// No complete rows yet: this file does nothing until there is one.");
            return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
        }
        var done = complete.Select(i => rows[i])
            .Concat(completeRules.Select(j => ActionsOf(rules[j])).OfType<BlockRow>()).ToList();
        var actions = done.SelectMany(row => row.Then.Select(action => action.Kind)).ToHashSet();
        // Every action with the values it is run with (a function's inputs have them only from what runs it).
        var ran = done.Where(row => row.When.Kind != "function").SelectMany(row => Unfold(row.Then, rows)).ToList();
        // (a box that still holds a hole there is given what the event brought or the game has: its size is known only when it runs)
        bool live = ran.Any(action => action.Kind == "run" && (action.Inputs?.Values.Any(value => InputOf(value) is not null) ?? false));
        bool flagRows = done.Any(row => row.When.Kind == "flag");
        var tested = done.SelectMany(row => Tests(row.And)).Select(test => test.Subject)
            .Concat(done.SelectMany(ValueHolesOf).Select(BlockValues.HoleValue))
            .Concat(done.SelectMany(row => LiveIn(row).Where(hole => !HolesOf(row.When.Kind).Contains(hole))).Select(BlockValues.HoleValue)).ToHashSet();
        // What tells the items hits are dealt with apart: the sword he wears, the arrow he has ready, whether he has the Longshot.
        var dealtWith = done.SelectMany(row => Tests(row.And)).Where(test => test.Subject == "event.with").Select(test => test.Value)
            .Concat(completeRules.Select(j => rules[j].With)).Select(name => BlockEvents.HitItemOf(name.Trim())?.Now ?? "").ToList();
        bool readsReady = dealtWith.Any(now => now.Contains("ready(")), readsOn = tested.Overlaps(["mask", "boots"]),
            holdsRules = completeRules.Any(j => BlockEvents.HitItemOf(rules[j].With.Trim()) is { Now.Length: > 0 });
        bool reads = tested.Contains("flag"), readsLink = tested.Overlaps(["hearts", "max-hearts", "rupees"]), readsMagic = tested.Contains("magic"),
            readsItems = tested.Contains("item") || dealtWith.Any(now => now.Contains("held(")),
            readsWorn = tested.Overlaps(["sword", "shield", "tunic", "event.blocker"]) || dealtWith.Any(now => now.Contains("worn("))
                || done.Any(row => row.When.Kind == "link-blocks" && row.Then.Any(action => action.Kind == "log" && action.Text.Contains("{blocker}")) || LiveIn(row).Contains("blocker"));
        bool setsFlags = actions.Contains("set-flag"), spawns = actions.Contains("spawn"),
            setsLink = done.Any(row => row.Then.Any(action => action.Kind == "link" && !GivesRupees(action))),
            givesRupees = done.Any(row => row.Then.Any(GivesRupees)),
            writesRupees = done.Any(row => row.Then.Any(action => action is { Kind: "link", Name: "rupees" } && !GivesRupees(action))),
            changesMagic = done.Any(row => row.Then.Any(action => action is { Kind: "link", Name: "magic" })),
            killsLink = ran.Any(action => action is { Kind: "link", Name: "hearts", Op: "set" }
                && (InputOf(action.Number) is not null || (ValidNumber(action.Number, out double hearts) && hearts == 0))),
            gives = actions.Contains("give-item"), takes = actions.Contains("take-item");
        var equips = done.SelectMany(row => row.Then).Where(action => action.Kind == "equip").ToList();
        bool givesWorn = equips.Any(action => action.Op == "give"), putsOn = equips.Any(action => action.Op != "off"),
            takesOff = equips.Any(action => action.Op == "off");
        var actorActions = done.SelectMany(row => row.Then).Where(action => action.Kind == "actor").ToList();
        bool changesHealth = actorActions.Any(action => action.Text != "shown"), shows = actorActions.Any(action => action.Text == "shown"),
            setsWorld = actions.Contains("world"),
            byKey = actorActions.Any(action => TargetOf(action) is "event" or "dealer"),
            byNear = actorActions.Any(action => TargetOf(action) is "nearest" or "near");
        // The game queues a given item itself; the other changes it refuses outside play.
        bool waits = setsFlags || takes || spawns || setsLink || givesRupees || changesHealth || shows || setsWorld || equips.Count > 0;

        if (flagRows)
            help.AddRange(
            [
                "// A flag is listened to once the game has it (the game's flags exist after the first map), so this asks again at each map.",
                "// A flag has one listener, however many rows name it.",
                "type Change = { previous: number; value: number };",
                "const handlers: Record<string, Array<(e: Change) => void>> = {};",
                "const listening: Record<string, boolean> = {};",
                "",
                "function when(flag: string, run: (e: Change) => void) {",
                "  if (!handlers[flag]) handlers[flag] = [];",
                "  handlers[flag].push(run);",
                "}",
                "",
                "function listen() {",
                "  for (const flag of Object.keys(handlers)) {",
                "    if (listening[flag]) continue;",
                "    try {",
                "      if (!flags.has(flag)) continue;",
                "      flagChanged.on((e) => { for (const run of handlers[flag]) run(e); }, { flag });",
                "      listening[flag] = true;",
                "    } catch (err) {",
                "      log.warn(`Cannot listen to ${flag}: ${err}`);",
                "    }",
                "  }",
                "}",
                "mapLoaded.on(() => listen());",
                "",
            ]);
        if (reads)
            help.AddRange(
            [
                "// A flag the game does not have reads as 0.",
                "function read(flag: string): number {",
                "  try { return flags.has(flag) ? flags.get(flag) : 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsLink)
            help.AddRange(
            [
                "// Link's hearts (life, in quarters), most hearts or rupees now; no Link (the title screen) reads as 0.",
                "function stat(what: \"life\" | \"maxLife\" | \"rupees\"): number {",
                "  try { return player.state()?.[what] ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsMagic)
            help.AddRange(
            [
                "// Link's magic is the game's PlayerStatus.MP counter (a full meter read 480); a game without it reads as 0.",
                "function magic(): number {",
                "  try { return flags.has(\"PlayerStatus.MP\") ? flags.get(\"PlayerStatus.MP\") : 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsWorn)
            help.AddRange(
            [
                "// What Link wears, by the game's own name: \"none\" for an empty slot and for his own Kokiri Tunic, \"unknown\" while the",
                "// game cannot tell (before the title screen).",
                "function worn(slot: \"Weapon\" | \"Shield\" | \"Armor\"): string {",
                "  try {",
                "    const name = flags.text(`PlayerStatus.Equip${slot}`);",
                "    if (name === null) return \"unknown\";",
                "    return name === \"\" || name === \"Armor_Adult_Normal\" ? \"none\" : name;",
                "  } catch { return \"unknown\"; }",
                "}",
                "",
            ]);
        if (readsItems)
            help.AddRange(
            [
                "// How many of an item Link holds; none, or no save loaded, reads as 0.",
                "function held(item: string): number {",
                "  try { return items.held(item) ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsOn)
            help.AddRange(
            [
                "// The mask or boots Link has on now, by the game's own name: \"none\" while he has none on, \"unknown\" while the game",
                "// cannot tell.",
                "function putOnNow(slot: \"accessory\" | \"boots\"): string {",
                "  try {",
                "    const on = items.equipmentWorn(slot);",
                "    if (on === null) return \"unknown\";",
                "    return (on && flags.text(slot === \"boots\" ? \"PlayerStatus.EquipBoot\" : \"PlayerStatus.EquipHeadArmor\")) || \"none\";",
                "  } catch { return \"unknown\"; }",
                "}",
                "",
            ]);
        if (readsReady)
            help.AddRange(
            [
                "// Whether one of these is the item Link has ready now (on his item button).",
                "function ready(...names: string[]): boolean {",
                "  try { return names.some((name) => items.nativeItemSelected(name) === true); } catch { return false; }",
                "}",
                "",
            ]);
        if (holdsRules)
            help.AddRange(
            [
                "// A damage rule names a kind of damage, not an item: one for an item is there only while Link has that item.",
                "function onlyWhile(has: () => boolean, add: () => { remove(): boolean }) {",
                "  let rule: { remove(): boolean } | null = null;",
                "  update.on(() => {",
                "    if (has() === (rule !== null)) return;",
                "    if (rule) { rule.remove(); rule = null; } else rule = add();",
                "  });",
                "}",
                "",
            ]);
        if (waits)
            help.AddRange(
            [
                "// The game takes a change only in play: not in a conversation, a cutscene, a menu or a load. A change asked",
                "// for then waits here, and is made in order when play goes on. The title screen drops what waits.",
                "const waiting: Array<() => void> = [];",
                "function inPlay(change: () => void) {",
                "  if (waiting.length === 0 && state().mode === \"play\") change();",
                "  else waiting.push(change);",
                "}",
                "update.on(() => {",
                "  if (waiting.length === 0) return;",
                "  const mode = state().mode;",
                "  if (mode === \"title\") waiting.length = 0;",
                "  else if (mode === \"play\") for (const change of waiting.splice(0)) change();",
                "});",
                "",
            ]);
        if (setsFlags)
            help.AddRange(
            [
                "// A flag the game keeps read only is refused: the log says so.",
                "function setFlag(flag: string, value: number) {",
                .. (live ? new[] { "  value = Math.round(value);" } : []),
                "  inPlay(() => {",
                "    try {",
                "      if (!flags.set(flag, value)) log.warn(`${flag} was not set.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot set ${flag}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        var given = ran.Where(action => action.Kind == "give-item").Select(action => action.Name.Trim()).ToHashSet();
        var ammunition = Ammunition.Where(entry => given.Contains(entry.Item) || given.Any(name => InputOf(name) is not null)).ToList();
        if (ammunition.Count > 0)
            help.AddRange(
            [
                "// The bags that hold each ammunition, and how many. What his largest one has no room for is not given: Longshot would",
                "// keep it waiting, and fill the bag up later as he uses some.",
                "const bags: Record<string, Array<[string, number]>> = {",
                .. ammunition.Select(entry => $"  {entry.Item}: [{string.Join(", ", entry.Bags.Select(bag => $"[{Quote(bag.Bag)}, {bag.Most}]"))}],"),
                "};",
                "const onTheWay: Record<string, number> = {};",
                "function hasRoom(item: string): boolean {",
                "  const sizes = bags[item], has = items.held(item);",
                "  if (!sizes || has === null) return true;",
                "  let most = 0;",
                "  for (const [bag, size] of sizes) if ((items.held(bag) ?? 0) > 0) most = Math.max(most, size);",
                "  if (has + (onTheWay[item] ?? 0) < most) return true;",
                "  log.info(most > 0 ? `${item} was not given: Link's bag is full (${most}).` : `${item} was not given: Link has no bag for it.`);",
                "  return false;",
                "}",
                "",
            ]);
        if (gives)
            help.AddRange(
            [
                "// The item waits in the mod's queue until the game can take it, and is shown over Link as one he picks up.",
                "function giveItem(item: string, count: number) {",
                .. (live ? new[] { "  count = Math.min(Math.round(count), 999);", "  if (!(count >= 1)) return;" } : []),
                "  try {",
                .. (ammunition.Count > 0 ? new[]
                {
                    "    if (!hasRoom(item)) return;",
                    "    const given = items.grant(item, { count, show: true });",
                    "    onTheWay[item] = (onTheWay[item] ?? 0) + count;",
                    "    given.catch((err) => log.warn(`Cannot give ${item}: ${err}`)).then(() => { onTheWay[item] -= count; });",
                } : ["    items.grant(item, { count, show: true }).catch((err) => log.warn(`Cannot give ${item}: ${err}`));"]),
                "  } catch (err) {",
                "    log.warn(`Cannot give ${item}: ${err}`);",
                "  }",
                "}",
                "",
            ]);
        if (takes)
            help.AddRange(
            [
                "function takeItem(item: string, count: number) {",
                .. (live ? new[] { "  count = Math.min(Math.round(count), 999);", "  if (!(count >= 1)) return;" } : []),
                "  inPlay(() => {",
                "    try {",
                "      if (!items.remove(item, { count })) log.warn(`${item} was not taken.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot take ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (equips.Count > 0)
            help.AddRange(["type Slot = \"weapon\" | \"shield\" | \"tunic\" | \"accessory\" | \"boots\";", ""]);
        if (putsOn)
            help.AddRange(
            [
                "// Longshot puts on only what Link has and can use at his age, and never gives it: otherwise the log says so.",
                "// Boots and a mask go to their button first, and are then switched on.",
                "function putOn(slot: Slot, item: string) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!items.setEquipment(slot, item)) log.warn(`${item} was not put on: Link does not have it, or cannot use it now (his age).`);",
                "      else if ((slot === \"accessory\" || slot === \"boots\") && !items.setEquipmentWorn(slot, true)) log.warn(`${item} was not switched on.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot put on ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (givesWorn)
            help.AddRange(
            [
                "// Gives what Link lacks, to keep (shown over him as one he picks up), and puts it on once he has it. One on its way is not given twice.",
                "const coming: Record<string, boolean> = {};",
                "function giveAndPutOn(slot: Slot, item: string) {",
                "  inPlay(() => {",
                "    if (coming[item]) return;",
                "    try {",
                "      const has = items.held(item);",
                "      if (has === null) { log.warn(`${item} was not given: the game cannot say if Link has it.`); return; }",
                "      if (has > 0) { putOn(slot, item); return; }",
                "      coming[item] = true;",
                "      items.grant(item, { show: true })",
                "        .then((result) => { coming[item] = false; if (result === \"dropped\") log.warn(`The game cannot give ${item}.`); else putOn(slot, item); })",
                "        .catch((err) => { coming[item] = false; log.warn(`Cannot give ${item}: ${err}`); });",
                "    } catch (err) {",
                "      coming[item] = false;",
                "      log.warn(`Cannot give ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (takesOff)
            help.AddRange(
            [
                "// Boots and a mask are switched off and stay on their button; the rest is taken out of its slot.",
                "function takeOff(slot: Slot) {",
                "  inPlay(() => {",
                "    try {",
                "      const off = slot === \"accessory\" || slot === \"boots\"",
                "        ? items.equipmentWorn(slot) === false || items.setEquipmentWorn(slot, false) : items.clearEquipment(slot);",
                "      if (!off) log.warn(`Link's ${slot} was not taken off.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot take off Link's ${slot}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (spawns)
        {
            var places = done.SelectMany(row => row.Then).Where(action => action.Kind == "spawn").Select(action => action.At ?? new BlockPlace()).ToList();
            bool nearLink = places.Any(place => place.Kind == "link"), atPoint = places.Any(place => place.Kind != "link");
            help.AddRange(
            [
                "// A place: where an actor appears and the way it faces (yaw in degrees, 0 facing +z; null for the default way).",
                "type Spot = { position: { x: number; y: number; z: number }; yaw: number | null };",
                "",
                "// Link's position and the way he faces (from his actor's rotation; 0 when it cannot be read).",
                "function link(): { position: { x: number; y: number; z: number }; yaw: number } | null {",
                "  const position = player.state()?.position;",
                "  if (!position) return null;",
                "  let yaw = 0;",
                "  try { yaw = actors.list({ type: \"Player\" }).find((me) => me.rotation)?.rotation?.yaw ?? 0; } catch { yaw = 0; }",
                "  return { position, yaw };",
                "}",
                "",
                "function faced(position: { x: number; z: number }, facing: string, me: { position: { x: number; z: number }; yaw: number } | null): number | null {",
                "  if (facing === \"none\" || !me) return null;",
                "  if (facing === \"link\") return me.yaw;",
                "  return Math.atan2(me.position.x - position.x, me.position.z - position.z) * 180 / Math.PI;",
                "}",
                "",
            ]);
            if (nearLink)
                help.AddRange(
                [
                    "// Metres from Link: in front of him (the way he faces), behind, to his left or right, above, or along the map's x axis.",
                    "// Yaw 0 faces +z and 90 faces +x, and his right is +x at yaw 0 (as Longshot's camera rig on Link has x to his right).",
                    "function near(side: string, metres: number, facing: string): Spot | null {",
                    .. (live ? new[] { "  metres = Math.min(Math.max(metres, -1000), 1000);" } : []),
                    "  const me = link();",
                    "  if (!me) return null;",
                    "  const r = me.yaw * Math.PI / 180, ahead = { x: Math.sin(r), z: Math.cos(r) };",
                    "  const way = side === \"front\" ? { x: ahead.x, y: 0, z: ahead.z } : side === \"behind\" ? { x: -ahead.x, y: 0, z: -ahead.z }",
                    "    : side === \"right\" ? { x: ahead.z, y: 0, z: -ahead.x } : side === \"left\" ? { x: -ahead.z, y: 0, z: ahead.x }",
                    "    : side === \"above\" ? { x: 0, y: 1, z: 0 } : { x: 1, y: 0, z: 0 };",
                    "  const position = { x: me.position.x + way.x * metres, y: me.position.y + way.y * metres, z: me.position.z + way.z * metres };",
                    "  return { position, yaw: faced(position, facing, me) };",
                    "}",
                    "",
                ]);
            if (atPoint)
                help.AddRange(
                [
                    "// A point of one map, in the game's metres: nothing appears while another map is loaded.",
                    "function at(map: string, x: number, y: number, z: number, facing: string): Spot | null {",
                    "  if (state().map !== map) { log.warn(`Nothing made: the place is in ${map}, and the map is ${state().map}.`); return null; }",
                    "  const position = { x, y, z };",
                    "  return { position, yaw: faced(position, facing, facing === \"none\" ? null : link()) };",
                    "}",
                    "",
                ]);
            help.AddRange(
            [
                "// A spawn with a limit counts what its own action made (its slot: row and action): those still there for \"at a",
                "// time\" (an actor defeated, or gone with its map, makes room), or every one asked for \"in all\" while the mod runs.",
                "type Made = { asked: number; all: number; keys: string[] };",
                "const made: Record<string, Made> = {};",
                "function spawnAt(type: string, where: () => Spot | null, slot = \"\", most = 0, alive = true) {",
                // (at most none is none, and not as many as asked)
                .. (live ? new[] { "  if (slot !== \"\") {", "    most = Math.min(Math.floor(most), ' + MostSpawned + ');", "    if (!(most >= 1)) return;", "  }" } : []),
                "  inPlay(() => {",
                "    const m = made[slot] ?? (made[slot] = { asked: 0, all: 0, keys: [] });",
                "    if (most > 0) {",
                "      if (alive) m.keys = m.keys.filter((key) => actors.list({ key }).length > 0);",
                "      if ((alive ? m.keys.length + m.asked : m.all) >= most) return;",
                "    }",
                "    const spot = where();",
                "    if (!spot) { log.warn(`Cannot make ${type} appear: there is no place for it (no Link, or another map).`); return; }",
                "    try {",
                "      m.asked++;",
                "      m.all++;",
                "      actors.spawn(spot.yaw === null ? { type, position: spot.position } : { type, position: spot.position, rotation: { yaw: spot.yaw } })",
                "        .then((key) => { m.asked--; if (key === null) log.warn(`${type} was not made.`); else m.keys.push(key); })",
                "        .catch((err) => { m.asked--; log.warn(`Cannot make ${type} appear: ${err}`); });",
                "    } catch (err) {",
                "      log.warn(`Cannot make ${type} appear: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }
        if (changesHealth || shows)
            help.AddRange(
            [
                "// The actors an actor change changes, listed when it runs: every one of a file, one by its key (the event's own",
                "// actor, or who dealt a hit: never Link), or those of a file near Link (the nearest, or each within some metres).",
                "type Actors = ReturnType<typeof actors.list>;",
                .. byKey ? new[]
                {
                    "function actorsByKey(key: string | null | undefined, file: string): Actors {",
                    "  if (!key) return [];",
                    "  return actors.list({ key, limit: 1 }).filter((a) => a.type !== \"Player\" && (file === \"\" || a.file === file));",
                    "}",
                } : [],
                .. byNear ? new[]
                {
                    "function actorsNear(file: string, within: number, nearest: boolean): Actors {",
                    (live ? "  within = Math.min(Math.max(within, 0), " + FarthestNear.ToString(CultureInfo.InvariantCulture) + ");\n" : "") + "  const at = player.state()?.position;",
                    "  if (!at) return [];",
                    "  // (the nearest still standing: one just defeated is near for a moment with no health left)",
                    "  if (nearest) return actors.list({ file, near: { position: at, within }, nearest: true, limit: 16 }).filter((a) => a.life == null || a.life > 0).slice(0, 1);",
                    "  return actors.list({ file, near: { position: at, within }, limit: 1024 });",
                    "}",
                } : [],
                "",
            ]);
        if (changesHealth)
            help.AddRange(
            [
                "// The health of every actor of one actor file that is here: set to, increased by or decreased by an amount, read",
                "// when the change is made and kept up to the actor's most. Set to 0, or a decrease that reaches 0, defeats it: a hit from",
                "// Link at or above its life through the game's own damage path, so its death and drops play (the mods' damage rules",
                "// apply to it too). An actor without health (no life component, or one that starts invincible, as town",
                "// characters do) is left as it is.",
                "// A hit the actor does not take (one just made is not ready for it: the game drops a hit not taken in three frames) is",
                "// given again every few frames until it falls, for about two seconds.",
                "type Falling = { file: string; tries: number; wait: number };",
                "const falling: Record<string, Falling> = {};",
                "let fallingWatch = false;",
                "function defeat(a: ReturnType<typeof actors.list>[number], file: string): boolean {",
                "  if (falling[a.key]) return true;",
                "  const source = actors.list({ type: \"Player\", limit: 1 })[0]?.actor ?? a.actor;",
                "  if (!actors.damage(a.actor, 65535, source)) return false;",
                "  falling[a.key] = { file, tries: 1, wait: 10 };",
                "  if (!fallingWatch) {",
                "    fallingWatch = true;",
                "    update.on(() => {",
                "      for (const key of Object.keys(falling)) {",
                "        const f = falling[key];",
                "        if (--f.wait > 0) continue;",
                "        try {",
                "          const [now] = actors.list({ key, limit: 1 });",
                "          if (!now || now.life == null || now.life < 1) { delete falling[key]; continue; }",
                "          if (f.tries >= 12) { log.warn(`A ${f.file} did not fall after ${f.tries} hits.`); delete falling[key]; continue; }",
                "          const source = actors.list({ type: \"Player\", limit: 1 })[0]?.actor ?? now.actor;",
                "          if (state().mode === \"play\" && actors.damage(now.actor, 65535, source)) f.tries++;",
                "          f.wait = 10;",
                "        } catch (err) {",
                "          log.warn(`Cannot defeat ${f.file}: ${err}`);",
                "          delete falling[key];",
                "        }",
                "      }",
                "    });",
                "  }",
                "  return true;",
                "}",
                "",
                "function changeActors(file: string, list: () => Actors, op: string, amount: number) {",
                .. (live ? new[] { "  amount = Math.max(0, Math.round(amount));" } : []),
                "  inPlay(() => {",
                "    let changed = 0, defeated = 0, refused = 0, seen = 0;",
                "    try {",
                "      for (const a of list()) {",
                "        seen++;",
                "        if (a.life == null || a.maxLife == null || a.life < 1 || a.maxLife < 1) continue;",
                "        const wanted = op === \"set\" ? amount : op === \"add\" ? a.life + amount : a.life - amount;",
                "        const value = Math.min(a.maxLife, Math.max(0, Math.round(wanted)));",
                "        if (value === 0) {",
                "          if (defeat(a, file)) defeated++; else refused++;",
                "          continue;",
                "        }",
                "        if (value === a.life) continue;",
                "        if (actors.setLife(a.actor, value)) changed++; else refused++;",
                "      }",
                "    } catch (err) {",
                "      log.warn(`Cannot change ${file}: ${err}`);",
                "      return;",
                "    }",
                "    // (Said every time, so the log tells whether the rule ran and what the game took.)",
                "    if (defeated > 0) log.info(`Hit ${defeated} to defeat it: ${file} (the game plays its death).`);",
                "    if (changed > 0) log.info(`Changed the health of ${changed}: ${file}.`);",
                "    if (refused > 0) log.warn(`The game did not take the change of ${refused}: ${file} (not in play, or it cannot be hurt now).`);",
                "    if (defeated + changed + refused === 0)",
                "      log.info(seen === 0 ? `Found none for ${file}.` : `None of ${seen} found for ${file} had health to change.`);",
                "  });",
                "}",
                "",
            ]);
        if (shows)
            help.AddRange(
            [
                "// Shows or hides every actor of one actor file that is here (a hidden one still collides and acts).",
                "function showActors(file: string, list: () => Actors, shown: boolean) {",
                "  inPlay(() => {",
                "    try {",
                "      for (const a of list()) actors.setVisible(a.actor, shown);",
                "    } catch (err) {",
                "      log.warn(`Cannot ${shown ? \"show\" : \"hide\"} ${file}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (setsWorld)
            help.AddRange(
            [
                "// A state of the world (Longshot's names): the game's own logic may write it back later.",
                "function setWorld(name: string, on: boolean) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!world.setState(name, on)) log.warn(`${name} was not set.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot set ${name}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (givesRupees)
        {
            help.AddRange(
            [
                "// Rupees are given as one Link picks up, so the game shows it over him with his new count: the rupee worth that much,",
                "// else as many green ones. The wallet's size holds it.",
                "const worth: Record<number, string> = { 5: \"Blue\", 20: \"Red\", 50: \"Purple\", 200: \"Gold\" };",
                .. (writesRupees ? new[]
                {
                    "// They reach him some frames later, so a change of his rupees asked for meanwhile waits for them: all are made in order.",
                    "let onTheirWay = 0;",
                    "const afterRupees: Array<() => void> = [];",
                    "function rupeesCame() {",
                    "  onTheirWay--;",
                    "  if (onTheirWay === 0) for (const change of afterRupees.splice(0)) change();",
                    "}",
                } : []),
                "function giveRupees(amount: number) {",
                .. (live ? new[] { "  amount = Math.round(amount);", "  if (!(amount >= 1)) return;" } : []),
                "  inPlay(() => {",
                .. (writesRupees ? new[] { "    if (afterRupees.length > 0) { afterRupees.push(() => giveRupees(amount)); return; }" } : []),
                "    const item = `Obj_Rupee_${worth[amount] ?? \"Green\"}`;",
                "    const count = worth[amount] ? 1 : Math.min(amount, 999);",
                "    try {",
                .. (writesRupees ? new[]
                {
                    "      const given = items.grant(item, { count, show: true });",
                    "      onTheirWay++;",
                    "      given.catch((err) => log.warn(`Cannot give Link rupees: ${err}`)).then(rupeesCame);",
                } : ["      items.grant(item, { count, show: true }).catch((err) => log.warn(`Cannot give Link rupees: ${err}`));"]),
                "    } catch (err) {",
                "      log.warn(`Cannot give Link rupees: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }
        if (setsLink)
        {
            // Magic is a pair of the game's counters, read and written as flags; hearts and rupees are Link's own fields.
            string kinds = changesMagic ? "\"life\" | \"rupees\" | \"magic\"" : "\"life\" | \"rupees\"";
            help.AddRange(
            [
                "// Link's hearts (life, in quarters)" + (changesMagic ? ", rupees or magic" : " or rupees") + ": set to, increased by or decreased by an amount.",
                "// (Hearts set to 0 is a life of 0: a trap's instant fall; a decrease stops at a quarter heart.)",
                "// Read when the change is made, so changes that waited add up. Hearts stay from a quarter heart to Link's most; rupees",
                "// from 0 to his wallet" + (changesMagic ? "; magic from 0 to PlayerStatus.MPMax (0 before he has magic)." : "."),
                "// The game makes a write after the frame, so a second change in the same frame starts from what the first wrote.",
                $"const written: {{ [what: string]: [number, number] }} = {{}};",
                $"function changeLink(what: {kinds}, op: \"set\" | \"add\" | \"sub\", amount: number) {{",
                .. (live ? new[] { "  amount = Math.max(0, Math.round(amount));" } : []),
                "  inPlay(() => {",
                .. (givesRupees && writesRupees ? new[] { "    if (what === \"rupees\" && onTheirWay > 0) { afterRupees.push(() => changeLink(what, op, amount)); return; }" } : []),
                "    try {",
                "      const now = player.state();",
                "      if (!now) { log.warn(\"Cannot change Link: there is no Link.\"); return; }",
                .. (killsLink ?
                new[]
                {
                    "      // Hearts set to 0 defeats him with the game's own deadly hit (player.kill), where this Longshot has it: his",
                    "      // death plays, then a fairy or the game over. A life of 0 written would leave him at a quarter heart.",
                    "      if (what === \"life\" && op === \"set\" && amount === 0) {",
                    "        const kill = (player as unknown as { kill?: () => boolean }).kill;",
                    "        // (an API with kill can still run on a game build without its hook: the call then throws, and the life is written)",
                    "        let killed: boolean | null = null;",
                    "        if (typeof kill === \"function\") {",
                    "          try { killed = kill.call(player); } catch { killed = null; }",
                    "        }",
                    "        if (killed !== null) {",
                    "          if (!killed) log.warn(\"Link was not defeated: not in play, or his life is 0 already.\");",
                    "          return;",
                    "        }",
                    "        log.warn(\"Cannot change Link: this game build has no player.kill, so he is left at a quarter heart.\");",
                    "      }",
                } : []),
                "      // A field this build of the game lacks reads null: the most falls back to 20 hearts and 999 rupees.",
                "      let range: [number | null, number, number];",
            ]);
            if (changesMagic)
                help.AddRange(
                [
                    "      if (what === \"magic\") {",
                    "        if (!flags.has(\"PlayerStatus.MP\") || !flags.has(\"PlayerStatus.MPMax\")) { log.warn(\"Cannot change Link's magic: this game has no PlayerStatus.MP.\"); return; }",
                    "        range = [flags.get(\"PlayerStatus.MP\"), 0, flags.get(\"PlayerStatus.MPMax\")];",
                    "      } else if (what === \"life\") range = [now.life, op === \"set\" ? 0 : 1, now.maxLife ?? 80];",
                ]);
            else help.Add("      if (what === \"life\") range = [now.life, op === \"set\" ? 0 : 1, now.maxLife ?? 80];");
            help.AddRange(
            [
                "      else range = [now.rupees, 0, now.maxRupees ?? 999];",
                "      const before = written[what];",
                "      const current = before && before[0] === now.frame ? before[1] : range[0];",
                "      if (current === null) { log.warn(`Cannot change Link: this game does not tell his ${what}.`); return; }",
                "      const wanted = op === \"set\" ? amount : op === \"add\" ? current + amount : current - amount;",
                "      const value = Math.min(Math.max(wanted, range[1]), range[2]);",
                "      if (value === current) return;",
                changesMagic
                    ? "      const done = what === \"magic\" ? flags.set(\"PlayerStatus.MP\", value) : player.set(what === \"life\" ? { life: value } : { rupees: value });"
                    : "      const done = player.set(what === \"life\" ? { life: value } : { rupees: value });",
                "      if (done) written[what] = [now.frame, value];",
                "      else log.warn(\"Link was not changed.\");",
                "    } catch (err) {",
                "      log.warn(`Cannot change Link: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }

        // (the functions first, then the rules that run them, each in the order of its cards)
        foreach (int i in complete.OrderBy(i => rows[i].When.Kind == "function" ? 0 : 1))
        {
            var row = rows[i];
            string kind = row.When.Kind, arg = row.When.Arg.Trim();
            int from = code.Count + 1;
            code.Add(CleanName(row.Name) is { Length: > 0 } name
                ? $"// Row {i + 1}, {name}: {Describe(row)}." : $"// Row {i + 1}: {Describe(row)}.");
            bool function = kind == "function";
            var checks = new List<string>();
            if (kind == "flag" && row.If.Op != "any") checks.Add(Check("e.value", row.If.Op, row.If.Value));
            var when = BlockEvents.For(kind);
            if (when.Test.Length > 0 && arg.Length > 0) checks.Add(when.Test.Replace("{0}", Quote(arg), StringComparison.Ordinal));
            // (what this rule gives is an item Link gets too: it does not run for that)
            if (GivesItself(row, done)) checks.Add("!e.mod");
            bool beside = row.And.Count > 1 || checks.Count > 0;
            checks.AddRange([.. row.And.Select(item => Expression(item, beside))]);
            code.Add(function ? FunctionCode(row, rows) : when.Listen.Replace("{0}", Quote(arg), StringComparison.Ordinal));
            string indent = checks.Count > 0 ? "    " : "  ";
            if (checks.Count > 0) code.Add($"  if ({string.Join(" && ", checks)}) {{");
            for (int k = 0; k < row.Then.Count; k++) code.Add(indent + ActionCode(row.Then[k], row, rows, arg, $"{i + 1}.{k + 1}"));
            if (checks.Count > 0) code.Add("  }");
            string filter = when.Filter.Length > 0 && arg.Length > 0 ? when.Filter.Replace("{0}", Quote(arg), StringComparison.Ordinal) : when.Fixed;
            code.Add(function ? "}" : filter.Length > 0 ? $"}}, {filter});" : "});");
            lines[i] = (from, code.Count);
            code.Add("");
        }
        foreach (int j in completeRules)
        {
            var rule = rules[j];
            int from = code.Count + 1;
            code.Add(CleanName(rule.Name) is { Length: > 0 } name
                ? $"// Damage rule {j + 1}, {name}: {Describe(rule)}." : $"// Damage rule {j + 1}: {Describe(rule)}.");
            var item = BlockEvents.HitItemOf(rule.With.Trim());
            bool held = item is { Now.Length: > 0 };
            code.Add((held ? $"onlyWhile(() => {item!.Now}, () => " : "") + (rule.Side == "dealt" ? "damageDealt" : "damageTaken") + ".add({");
            if (rule.Scale.Trim().Length > 0) code.Add($"  scale: {Number(rule.Scale)},");
            if (rule.Add.Trim().Length > 0) code.Add($"  add: {Number(rule.Add)},");
            if (rule.Min.Trim().Length > 0) code.Add($"  min: {Number(rule.Min)},");
            if (rule.Max.Trim().Length > 0) code.Add($"  max: {Number(rule.Max)},");
            var where = new List<string>();
            if (rule.Target.Trim().Length > 0) where.Add($"target: {Quote(rule.Target.Trim())}");
            var source = new List<string>();
            if (item is { Source.Length: > 0 }) source.Add($"type: {Quote(item.Source)}");
            if (rule.From.Trim().Length > 0) source.Add($"owner: {Quote(rule.From.Trim())}");
            if (item is not null) where.Add("sourceKind: \"player\"");
            if (source.Count > 0) where.Add($"source: {{ {string.Join(", ", source)} }}");
            if (rule.With.Trim().Length > 0) where.Add($"damageType: {Quote(item?.Kind ?? rule.With.Trim())}");
            if (where.Count > 0) code.Add($"  where: {{ {string.Join(", ", where)} }},");
            code.Add(held ? "}));" : "});");
            if (ActionsOf(rule) is { } then)
            {
                // What else it does waits for the hit to land, with the rule's filters (a hit's first kind of damage is
                // the one the event names, where the rule's with holds for any of the hit's kinds).
                var checks = new List<string>();
                string filter = rule.Side == "dealt"
                    ? rule.Target.Trim().Length > 0 ? $"{{ type: {Quote(rule.Target.Trim())} }}" : ""
                    : "{ type: \"Player\" }";
                if (rule.Side == "dealt" && rule.Target.Trim().Length == 0) checks.Add("e.type !== \"Player\"");
                if (rule.From.Trim().Length > 0) checks.Add($"e.ownerType === {Quote(rule.From.Trim())}");
                if (rule.With.Trim().Length > 0) checks.Add(item?.Code ?? $"e.damageType === {Quote(rule.With.Trim())}");
                code.Add("actors.damaged.on((e) => {");
                string indent = checks.Count > 0 ? "    " : "  ";
                if (checks.Count > 0) code.Add($"  if ({string.Join(" && ", checks)}) {{");
                for (int k = 0; k < then.Then.Count; k++) code.Add(indent + ActionCode(then.Then[k], then, rows, "", $"rule {j + 1}.{k + 1}"));
                if (checks.Count > 0) code.Add("  }");
                code.Add(filter.Length > 0 ? $"}}, {filter});" : "});");
            }
            lines[rows.Count + j] = (from, code.Count);
            code.Add("");
        }
        if (flagRows)
        {
            code.Add("listen();");
        }
        else if (code[^1].Length == 0) code.RemoveAt(code.Count - 1);
        int flagCount = complete.Where(i => rows[i].When.Kind == "flag").Select(i => rows[i].When.Arg.Trim()).Distinct().Count();
        if (flagCount > WarnFlags)
            warnings.Add($"The blocks listen to {flagCount} flags. Longshot watches 256 at most, all mods together.");
        if (completeRules.Count > MostRules) warnings.Add($"A mod has at most {MostRules} damage rules at once.");
        string helpers = "";
        if (help.Count > 0)
        {
            for (int n = 0; n < help.Count; n++)
                if (Regex.Match(help[n], @"^function (\w+)\(") is { Success: true } made && HelperNames.Contains(made.Groups[1].Value))
                    help[n] = "export " + help[n];
            if (help[^1].Length == 0) help.RemoveAt(help.Count - 1);
            helpers = string.Join('\n', [HelpersMarker, .. ImportsOf(help), "", .. help]) + "\n";
        }
        // The imports go in under the marker once it is known what the code uses, and every block's lines move down with them.
        List<string> imports = [.. ImportsOf(code), .. HelperImport(code, help), ""];
        code.InsertRange(1, imports);
        for (int n = 0; n < lines.Count; n++)
            if (lines[n] is { } span) lines[n] = (span.From + imports.Count, span.To + imports.Count);
        return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings, helpers);
    }

    internal static string Hash(string text) => System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // ---- writing ----

    /// <summary>
    /// Keeps the rows and rules and writes the script made from them, which the entry module imports. A script that was
    /// changed by hand (no marker, or not as Forge wrote it) is not overwritten: the new code goes to <c>mod/.blocks/main.new.ts</c>.
    /// </summary>
    /// <param name="tunings">The load-time changes; null keeps the ones the file has.</param>
    public static BlocksSync Save(string projectDir, IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null,
        IReadOnlyList<ActorTuning>? tunings = null)
    {
        rules ??= [];
        var code = Compile(rows, rules);
        string file = GeneratedPath(projectDir), helpers = HelpersPath(projectDir);
        var previous = Read(projectDir);
        string message;
        string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "main.new.ts"),
            helpersAside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "helpers.new.ts");
        // The two are written together or not at all: a script kept by hand calls the helpers that were made for it.
        bool mine = ChangedByHand(file, Marker, previous.Written), helpersMine = ChangedByHand(helpers, HelpersMarker, previous.WrittenHelpers);
        bool written = !mine && !helpersMine;
        if (!written)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(aside)!);
            RunJournal.Writing(aside);
            File.WriteAllText(aside, code.Text);
            RunJournal.Writing(helpersAside);
            File.WriteAllText(helpersAside, code.Helpers);
            string changed = $"{ModScripts.Folder}/{(mine ? Generated : GeneratedHelpers)}";
            message = $"{changed} was changed by hand, so it was not overwritten. The code the blocks make is in "
                + $"mod/{Folder}/main.new.ts and helpers.new.ts. Delete {changed} to have Forge write it again, or use Convert to script to keep your version.";
        }
        else
        {
            if (code.Helpers.Length > 0)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(helpers)!);
                RunJournal.Writing(helpers);
                File.WriteAllText(helpers, code.Helpers);
            }
            else if (File.Exists(helpers))
            {
                RunJournal.Writing(helpers);
                File.Delete(helpers);
            }
            if (File.Exists(file))
            {
                RunJournal.Writing(file);
                File.WriteAllText(file, code.Text);
                ModScripts.AddNeeded(projectDir);
            }
            else
            {
                var template = new ScriptTemplate("blocks", "Blocks", "", Generated, ModScripts.Detect(code.Text), code.Text);
                if (!ModScripts.HasEntry(projectDir))
                    ModScripts.Create(projectDir, ModScripts.Templates.First(item => item.Id == "blank"), System.IO.Path.GetFileName(ModScripts.Entry));
                ModScripts.Create(projectDir, template, Generated);
            }
            // (a script it imports that is not there would stop the whole mod)
            if (code.Text.Contains($"\"./{Cutscenes.Generated}\"", StringComparison.Ordinal)) Cutscenes.Refresh(projectDir, needed: true);
            message = $"Saved. The code is {ModScripts.Folder}/{Generated}, which {System.IO.Path.GetFileName(ModScripts.Entry)} imports.";
        }
        string json = System.IO.Path.GetDirectoryName(Path(projectDir))!;
        Directory.CreateDirectory(json);
        RunJournal.Writing(Path(projectDir));
        string? hash = written ? Hash(code.Text) : previous.Written,
            helpersHash = !written ? previous.WrittenHelpers : code.Helpers.Length > 0 ? Hash(code.Helpers) : null;
        File.WriteAllText(Path(projectDir), JsonSerializer.Serialize(new BlockFile(Format, [.. rows], hash, [.. rules],
            [.. tunings ?? previous.AllTunings], helpersHash), Json));
        return new BlocksSync(code, written, message);
    }

    /// <summary>Whether a generated file is there and is not as Forge last wrote it (no marker, or another hash).</summary>
    internal static bool ChangedByHand(string file, string marker, string? written)
    {
        if (!File.Exists(file)) return false;
        string text = File.ReadAllText(file);
        return !text.StartsWith(marker, StringComparison.Ordinal) || (written is not null && Hash(text) != written);
    }

    /// <summary>
    /// Writes the script again when it is as Forge last wrote it but is not what the blocks make now: another version of
    /// Forge wrote it, so a rule this one knows (or makes differently) would be missing from the game. A script changed or
    /// deleted by hand is left as it is. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir)
    {
        string file = GeneratedPath(projectDir);
        if (!File.Exists(Path(projectDir)) || !File.Exists(file)) return false;
        var kept = Read(projectDir);
        string text = File.ReadAllText(file);
        if (!text.StartsWith(Marker, StringComparison.Ordinal) || kept.Written != Hash(text)
            || ChangedByHand(HelpersPath(projectDir), HelpersMarker, kept.WrittenHelpers)) return false;
        var now = Compile(kept.Rows, kept.AllRules);
        string helpers = File.Exists(HelpersPath(projectDir)) ? File.ReadAllText(HelpersPath(projectDir)) : "";
        if (now.Text == text && now.Helpers == helpers) return false;
        return Save(projectDir, kept.Rows, kept.AllRules, kept.AllTunings).Written;
    }

    /// <summary>
    /// Makes a script of your own from the generated code and takes the blocks away (the block file is kept as
    /// <c>main.json.bak</c>): from then on it is your code. The helpers it calls go with it, in a script of their own
    /// (<c>name-helpers.ts</c>), since the next blocks make theirs anew. One way.
    /// </summary>
    public static string Convert(string projectDir, string name)
    {
        if (!ModScripts.ValidName(name) || name.Contains(".generated.", StringComparison.Ordinal))
            throw new InvalidOperationException($"\"{name}\" is not a file name for a script: letters, digits, _ and -, then .ts.");
        if (File.Exists(System.IO.Path.Combine(ModScripts.Path(projectDir), name)))
            throw new InvalidOperationException($"{name} is already there.");
        string helpersName = System.IO.Path.GetFileNameWithoutExtension(name) + "-helpers" + System.IO.Path.GetExtension(name);
        if (File.Exists(System.IO.Path.Combine(ModScripts.Path(projectDir), helpersName)))
            throw new InvalidOperationException($"{helpersName}, where the functions of {name} would go, is already there.");
        string generated = GeneratedPath(projectDir), generatedHelpers = HelpersPath(projectDir);
        string text, helpers;
        if (File.Exists(generated))
        {
            text = File.ReadAllText(generated);
            helpers = File.Exists(generatedHelpers) ? File.ReadAllText(generatedHelpers) : "";
        }
        else
        {
            var read = Read(projectDir);
            var made = Compile(read.Rows, read.AllRules);
            (text, helpers) = (made.Text, made.Helpers);
        }
        text = text.Replace($"\"./{GeneratedHelpers}\"", $"\"./{helpersName}\"", StringComparison.Ordinal);
        text = text.StartsWith(Marker, StringComparison.Ordinal)
            ? "// Made from blocks by Ocarina Forge, then converted to a script. It is yours now: edit it freely.\n" + text[(Marker.Length + 1)..]
            : text;
        if (helpers.Length > 0)
        {
            string own = System.IO.Path.Combine(ModScripts.Path(projectDir), helpersName);
            Directory.CreateDirectory(ModScripts.Path(projectDir));
            RunJournal.Writing(own);
            File.WriteAllText(own, helpers.StartsWith(HelpersMarker, StringComparison.Ordinal)
                ? $"// The functions {name} uses. Made from blocks by Ocarina Forge, and yours now: edit them freely.\n" + helpers[(HelpersMarker.Length + 1)..] : helpers);
            if (File.Exists(generatedHelpers))
            {
                RunJournal.Writing(generatedHelpers);
                File.Delete(generatedHelpers);
            }
        }
        ModScripts.Create(projectDir, new ScriptTemplate("converted", "From blocks", "", name, ModScripts.Detect(text), text), name);
        if (File.Exists(generated)) ModScripts.Delete(projectDir, Generated);
        string blocks = Path(projectDir);
        if (File.Exists(blocks))
        {
            RunJournal.Writing(blocks + ".bak");
            File.Move(blocks, blocks + ".bak", overwrite: true);
        }
        foreach (string left in new[] { "main.new.ts", "helpers.new.ts" })
        {
            string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, left);
            if (File.Exists(aside)) File.Delete(aside);
        }
        return name;
    }
}
