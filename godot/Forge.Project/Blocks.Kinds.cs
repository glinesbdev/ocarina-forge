namespace OcarinaForge.Project;

/// <summary>
/// The blocks' kinds and choices: each trigger, condition and action with its API and status, and what
/// each list of a rule offers.
/// </summary>
public static partial class Blocks
{
    // ---- the palette ----

    public static readonly BlockKind FlagChanges = new("flag-changes", "a game flag changes",
        "flagChanged.on(fn, { flag }) of longshot/game, guarded by flags.has and tried again at mapLoaded", "state.read",
        BlockStatus.Proven, "Heard in a game run for PlayerStatus.* and the Shop_* flags of the Kokiri shop. A change and its change back within one frame are not seen.");
    public static readonly BlockKind MapLoads = new("map-loaded", "a map has loaded",
        "mapLoaded.on(fn) of longshot/game", "state.read", BlockStatus.Proven,
        "Run in a game by the owner: rows for KokiriForest_Child and Market_Child fired as each map loaded. The game says a map is loading, then loaded; a map with no name given means any map.");
    public static readonly BlockKind ItemGranted = new("item-granted", "Link gets an item",
        "items.granted.on(fn) of longshot/items", "items.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. It fires for the game's own gifts and for this mod's grants alike.");
    public static readonly BlockKind NewValue = new("new-value", "the new value is more than / less than / equal to",
        "e.value > N (a plain comparison of the flag's new value)", "none", BlockStatus.Proven, "No permission of its own.");
    public static readonly BlockKind FlagIs = new("flag-is", "a flag is more than / less than / equal to",
        "flags.get(name) of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. A flag the game does not have reads as 0.");
    public static readonly BlockKind GameIs = new("game-is", "the map / Link's age is",
        "state().map and state().age of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "A rule for a map was run in a game by the owner; this condition in Longshot's fake game only. The map by the game's own name, such as KokiriForest_Child (as the map list gives it).");
    public static readonly BlockKind LinkIs = new("link-is", "Link's hearts / most hearts / rupees is",
        "player.state() of longshot/player, read when the rule runs", "state.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. Hearts in hearts (2.5 is two and a half); no Link (the title screen) reads as 0.");
    public static readonly BlockKind MagicIs = new("magic-is", "Link's magic is",
        "flags.get(\"PlayerStatus.MP\") of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "The game's PlayerStatus.MP counter (a full meter read 480), which a rule can also change; Longshot's own player.magic() only reads. Read in a game by the owner (2026-12-23) as {link:magic} given to a function; a condition on it in Longshot's fake game only.");
    public static readonly BlockKind ItemHeld = new("item-held", "how many of an item Link holds",
        "items.held(item) of longshot/items, read when the rule runs", "items.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. An item Link does not have, or no save loaded, reads as 0.");
    public static readonly BlockKind CanCarry = new("can-carry", "how many Link can carry",
        "player.state().maxRupees of longshot/player, and flags.get(\"PouchContentMaxNum.Bomb\" and the like, \"PlayerStatus.MPMax\") of longshot/game, read when the rule runs", "state.read",
        BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. The game keeps what each bag of Link's holds as a number of its own; saves the game wrote have the bags' sizes there.");
    public static readonly BlockKind EquipmentIs = new("equipment-is", "Link's sword / shield / tunic is",
        "flags.text(\"PlayerStatus.EquipWeapon\" / \"EquipShield\" / \"EquipArmor\") of longshot/game, read when the rule runs", "state.read",
        BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. Needs Longshot v4.1.0. By the game's own names, such as Weapon_Shield_Hylian; "
        + "none for an empty slot, and for the tunic when he wears his own, the Kokiri Tunic.");
    public static readonly BlockKind WornNow = new("worn-now", "Link's mask / boots is",
        "items.equipmentWorn(\"accessory\" / \"boots\") of longshot/items and flags.text(\"PlayerStatus.EquipHeadArmor\" / \"EquipBoot\") of longshot/game",
        "items.read", BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. Needs Longshot v4.2.0. By the game's own names, such as "
        + "Armor_Adult_HoverBoot; none while he has none on, also when some are assigned to the button.");
    public static readonly BlockKind EquipmentChanges = new("equipment-changes", "Link's equipment changes",
        "items.equipmentChanged.on(fn) of longshot/items", "items.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. Needs Longshot v4.2.0. Once for each of his sword, shield, tunic, mask or Lens of Truth, and boots "
        + "that changes, a frame or so after it. What he wears as a save loads is not a change.");
    public static readonly BlockKind WriteLog = new("write-log", "write to the log",
        "log.info(text) of longshot/log", "none", BlockStatus.Proven, "The line goes to the game's log (start-log.txt). {flag:value}, {flag:previous} and {flag:name} are filled in.");
    public static readonly BlockKind SetFlag = new("set-flag", "set a flag",
        "flags.set(name, value) of longshot/game", "state.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. Only a switch or a counter can be written, only in play, and not a flag on Longshot's deny list: otherwise the log says so.");
    public static readonly BlockKind GiveItem = new("give-item", "give Link an item",
        "items.grant(item, { count, show: true }) of longshot/items", "items.grant", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-23, Longshot nightly 1759): a bomb was given and shown over Link as one he picks up. Needs Longshot v4.2.0. "
        + "The game shows only what has a number: rupees, bombs, arrows and other ammunition, and an item of yours that Link uses up. For a sword, a mask, a bag, a song or a dungeon's item, tick \"show it\" for a screen of the mod's own. Ammunition his bag has no room for is not given, nor more of an item of yours than he can carry, and the log says so. The item waits until the game can take it (in play, not in a cutscene). The game's own name, such as Item_Bomb.");
    public static readonly BlockKind TakeItem = new("take-item", "take an item from Link",
        "items.remove(item, { count }) of longshot/items", "items.grant", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. Only in play; it takes what Link has, down to none. The game shows nothing of it: tick \"show it\" for a screen of the mod's own that does.");
    public static readonly BlockKind ChangeEquipment = new("change-equipment", "change what Link wears",
        "items.setEquipment(slot, item), items.clearEquipment(slot) and, for a mask and boots, items.setEquipmentWorn(slot, on) of longshot/items; "
        + "items.grant(item) first for \"given if he lacks it\"", "state.write", BlockStatus.Preview,
        "Run in Longshot's fake game; this change of this slot is not run in a game yet. Needs Longshot v4.2.0. Only in play. Longshot puts on only what Link has and can use at "
        + "his age, and never gives it. A change not saved yet is put back when the mod stops; an item given stays his. The game shows nothing of it: tick \"show it\" for a screen of the mod's own that does.");
    public static readonly BlockKind Spawn = new("spawn", "make an actor appear",
        "actors.spawn({ type, position, rotation }) of longshot/actors, at a place: near Link (player.state() and his facing from "
        + "actors.list), a point of a map, or a placed actor's point", "actors.spawn", BlockStatus.Preview,
        "One behind Link was seen in a game run by the owner (2026-12-04); the other places in Longshot's fake game only. Needs play; a mod has at most 64 spawned or waiting at once and asks for at most 32 in "
        + "60 frames, and the game makes it up to a second after the ask. A spawned actor goes when its map is left (it is not a "
        + "lasting change). Link's facing comes from his actor's yaw; his left and right follow Longshot's camera docs (x is his "
        + "right); neither was checked in a game.");
    public static readonly BlockKind ChangeLink = new("change-link", "change Link's hearts or rupees",
        "player.state() then player.set({ life } or { rupees }) of longshot/player", "state.write", BlockStatus.Preview,
        "Set, increased and decreased in games by the owner (2026-12-04 and later). Read and changed when "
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
        + "at each defeat up to the full meter (480), and each held. The game's flag list has PlayerStatus.MP and PlayerStatus.MPMax, which a mod may write like any "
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
    public static readonly BlockKind ActorDefeated = new("actor-defeated", "actors are defeated",
        "actors.died.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Seen in a game run (2026-12-07, Longshot main f11da3bc8, the guard-test mod driven over the control bridge): \"When Enemy_Wolfos is defeated\" ran as a rule's decrease took its health to 0. "
        + "Once when an actor's life goes from above 0 to 0, until it comes back.");

    /// <summary>A text's name of an actor, an item or a map as the game shows it: <c>{actor:name}</c>, <c>{map:name}</c>.</summary>
    public static readonly BlockKind ShownName = new("shown-name", "a name as the game shows it",
        "read.actorName(file), read.item(file) and read.mapName(file) of longshot/content", "content.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. In the player's language. The game answers a moment after it is asked, so the text and what comes after it wait for that. "
        + "What the game has no name for, most objects among it, is called what its file is.");

    /// <summary>Whether some actors are defeated, asked when the rule runs: every one of them, any, or none.</summary>
    public static readonly BlockKind ActorsDefeated = new("actors-defeated", "whether actors are defeated",
        "actors.died.on(fn) and actors.list({ file }) of longshot/actors, read when the rule runs", "actors.read", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. An actor's file is defeated when one of it has fallen since the map loaded and none of it is left standing "
        + "here. A map that loads (a save too) begins again: set a flag of your own to remember it.");

    /// <summary>An actor blocks a hit (Link's shield or Nayru's Love, an enemy's guard): once a block, with what it did to it.</summary>
    public static readonly BlockKind ActorBlocks = new("actor-blocks", "an actor blocks a hit",
        "actors.guarded.on(fn, { file }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Needs Longshot v4.1.0. Seen in game runs (2026-12-07, the "
        + "blocks-test and guard-test mods): \"When Enemy_Wolfos blocks a hit\" ran at each of its blocks of Link's sword, and "
        + "\"When an actor blocks a hit\" at Link's blocks too. A block is not a hit: an actor-hit rule does not run for it.");

    public static readonly BlockKind LinkBlocks = new("link-blocks", "Link blocks a hit",
        "actors.guarded.on(fn, { type: \"Player\" }) of longshot/actors", "actors.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-06, Longshot main 6c06d9810): \"When Link blocks a "
        + "hit, increase Link's hearts by 1\" ran at his blocks. Needs Longshot v4.1.0. What the block did "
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
        .. kind is "actor" or "hit" or "blocks" or "died" or "animation" or "lifted" or "thrown" ? new[] { "event" } : [],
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
        [FlagChanges, MapLoads, ItemGranted, OwnItemBlocks.Uses, EquipmentChanges, ActorAppears, ActorHit, LinkHit, ActorBlocks, LinkBlocks, ActorDefeated, ActorAnimates, CutsceneEnds, CutsceneReaches, TalkBlocks.Begins, TalkBlocks.Ends, QuestBlocks.GetsTo, ScreenBlocks.Pressed, ButtonPrompts.Presses, .. GameBlocks.Triggers, FunctionRuns];
    public static IReadOnlyList<BlockKind> Conditions { get; } = [NewValue, FlagIs, GameIs, LinkIs, MagicIs, CanCarry, EquipmentIs, WornNow, ItemHeld, CutsceneIs, TalkBlocks.IsOpen, QuestBlocks.Is, ScreenBlocks.IsShown, SoundBlocks.MapSoundPlays, ActorsDefeated, .. GameBlocks.Conditions];
    /// <summary>
    /// An actor's health or whether it is shown, on every actor of one actor file that is there when the rule runs
    /// (<c>actors.list({ file })</c>), within what the actor has: see <see cref="BlockProperties"/>.
    /// </summary>
    public static readonly BlockKind ChangeActor = new("change-actor", "change an actor's",
        "actors.list({ file }), then actors.setLife(a, n) or actors.setVisible(a, on) of longshot/actors", "actors.write", BlockStatus.Preview,
        "A decrease of an enemy's health was seen in a game run (2026-12-07); the other changes in Longshot's fake game only. Health only for an actor with a life component that "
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

    public static IReadOnlyList<BlockKind> Actions { get; } = [WriteLog, SetFlag, GiveItem, TakeItem, ChangeEquipment, Spawn, ChangeLink, ChangeMagic, ChangeActor, ChangeWorld, TuneActor, PlayCutscene, TalkBlocks.Start, QuestBlocks.MovesOn, ScreenBlocks.Shows, GameHud.Hides, RunFunction, SoundBlocks.MapSound, SoundBlocks.ActorSound, MapMarkers.Puts, ButtonPrompts.Shows, .. GameBlocks.Actions];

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
        ("talk", "start a conversation", TalkBlocks.Start), ("quest", "move a quest on", QuestBlocks.MovesOn),
        ("screen", "show or hide a screen", ScreenBlocks.Shows), ("hud", GameHud.Hides.Title, GameHud.Hides),
        .. GameBlocks.ActionKinds, .. SoundBlocks.ActionKinds, .. MapMarkers.ActionKinds, .. ButtonPrompts.ActionKinds,
    ];

    /// <summary>
    /// What the editor's action choice offers: write to the log, change a value (any of <see cref="BlockValues.Changeable"/>:
    /// Link's hearts, a flag, an item, an actor's health, a world state...), make an actor appear, or run a function. The file keeps a change
    /// as the action it always was (<see cref="BlockValues.Change"/>).
    /// </summary>
    public static readonly (string Kind, string Words)[] ActionChoices =
        [("log", "write to the log"), ("change", "change"), ("spawn", "make an actor appear"), ("run", "run a function"), ("cutscene", "play a cutscene"), ("talk", "start a conversation"), ("quest", "move a quest on"),
            ("screen", "show or hide a screen"), ("hud", GameHud.Hides.Title),
            .. GameBlocks.ActionKinds.Concat(SoundBlocks.ActionKinds).Concat(MapMarkers.ActionKinds).Concat(ButtonPrompts.ActionKinds).Select(item => (item.Kind, item.Words))];

    /// <summary>Where an action is in <see cref="ActionChoices"/>: every change of a value is "change".</summary>
    public static int ChoiceOf(BlockAction action) => Array.FindIndex(ActionChoices, item => item.Kind == action.Kind) is >= 0 and var at ? at : 1;

    /// <summary>
    /// What of Link an action can change: id, the words the choice shows, and the limits checked in the editor (the game's own
    /// limits, Link's most hearts and his wallet, are read when the change runs). Hearts are in hearts here, quarters in the game.
    /// </summary>
    public static readonly (string Id, string Words, double Least, double Most)[] LinkProperties =
        [("hearts", "hearts", 0, 20), ("rupees", "rupees", 0, 9999), ("magic", "magic", 0, 1000)];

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

    /// <summary>How a property is changed: id, the words the choice shows, and the operator the row's line of code shows.</summary>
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
    /// (<c>hit:amount</c>, <c>hit:source</c>: "the hit's size", "what hit"), then every value any rule can read.
    /// </summary>
    public static (string Id, string Words, string Arg, BlockKind Block)[] SubjectsFor(string kind) =>
        [.. BlockEvents.For(kind).Fields.Where(field => field.Testable && field.Status != BlockStatus.LeftOut)
            .Select(field => (field.Name, field.Words, "", field.Read)), .. Subjects];

    /// <summary>The block a reading of a value is: its API and how far it was seen to work.</summary>
    static BlockKind ReadBlock(string value) => value switch
    {
        "link:hearts" => HeartsIs,
        "link:age" => AgeIs,
        "flag" => FlagIs,
        "map:file" => GameIs,
        "link:magic" => MagicIs,
        "link:sword" or "link:shield" or "link:tunic" => EquipmentIs,
        "link:mask" or "link:boots" => WornNow,
        "item:count" => ItemHeld,
        "item:total" or "link:maxRupees" or "link:maxMagic" => CanCarry,
        "cutscene:playing" => CutsceneIs,
        "talk:open" => TalkBlocks.IsOpen,
        "quest" => QuestBlocks.Is,
        "screen" => ScreenBlocks.IsShown,
        "hud" => GameHud.IsHidden,
        "map-sound" => SoundBlocks.MapSoundPlays,
        "defeated" => ActorsDefeated,
        "area" => GameBlocks.InArea,
        "time:hour" or GameValues.Clock => GameBlocks.TimeIs,
        "game:doing" => GameBlocks.DoingIs,
        "world" => GameBlocks.WorldIs,
        _ => LinkIs,
    };

    /// <summary>The comparisons a subject takes, in the order its choice shows them (the catalog's).</summary>
    public static string[] OpsFor(string subject) => BlockEvents.AnyField(subject) is { } field
        ? field.Number ? ["eq", "ne", "gt", "ge", "lt", "le"] : ["eq", "ne"]
        : BlockValues.Of(subject)?.CompareOps ?? [];

    /// <summary>The words of a comparison for a subject: a map or an age "is" or "is not" one.</summary>
    public static string OpWords(string subject, string op) => (subject, op) switch
    {
        ("quest", _) => QuestBlocks.Asks.FirstOrDefault(ask => ask.Op == op).Words ?? op,
        ("screen", _) => ScreenBlocks.AskWords(op),
        ("hud", _) => GameHud.AskWords(op),
        ("map-sound", _) => SoundBlocks.AskWords(op),
        ("defeated", _) => BlockValues.DefeatedAsks.FirstOrDefault(ask => ask.Op == op).Words ?? op,
        (_, "eq") when BlockValues.Named(subject) => "is",
        (_, "ne") when BlockValues.Named(subject) => "is not",
        (_, "eq") when BlockEvents.AnyField(subject) is { Number: false } => "is",
        (_, "ne") when BlockEvents.AnyField(subject) is { Number: false } => "is not",
        _ => Ops.FirstOrDefault(item => item.Op == op).Words ?? op,
    };
}
