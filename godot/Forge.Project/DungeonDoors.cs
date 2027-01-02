using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a door of a dungeon is locked with.</summary>
public enum DoorLock { None, SmallKey, BossKey }

/// <summary>How the game builds a door of a dungeon, told by the actor's own files.</summary>
public enum DoorBuild { Gate, LargeGate, JabuGate, Hinged, LargeHinged, Boss, Other }

/// <summary>What a kind of door can have.</summary>
/// <param name="Word">What it is, for a line on screen: "gate".</param>
/// <param name="Front">It can have bars on the side Link comes from.</param>
/// <param name="Behind">It can have bars on the side he goes through to.</param>
/// <param name="Why">Why there is less to choose than for a gate, or why there is nothing at all. Empty for a gate.</param>
public sealed record DoorKind(DoorBuild Build, string Word, bool Front, bool Behind, string Why)
{
    /// <summary>What it can be locked with.</summary>
    public IReadOnlyList<DoorLock> Locks { get; init; } = [DoorLock.None];

    /// <summary>What a new one is locked with until its author says.</summary>
    public DoorLock Begins => Build == DoorBuild.Boss ? DoorLock.BossKey : DoorLock.None;

    /// <summary>Forge can build it.</summary>
    public bool Offered => Build != DoorBuild.Other;
}

/// <summary>A piece of a door that is an actor of its own in the game.</summary>
/// <param name="Role">Its name among the door's pieces, which its number is made from.</param>
/// <param name="Id">What the door's logic module calls it, or null for a place the camera goes to, which has no logic.</param>
/// <param name="At">Where it is from the door, in the door's own axes: +z is behind it.</param>
/// <param name="Round">It is turned half round from the door.</param>
public sealed record DoorPart(string Role, string Actor, string? Id, float[] At, bool Round)
{
    public string? Name { get; init; }
    public float[] Scale { get; init; } = [1, 1, 1];
    public IReadOnlyDictionary<string, object?>? Parameters { get; init; }

    /// <summary>It is seen: a lock, or bars.</summary>
    public bool Shown => Role is "lock-front" or "lock-behind" or "bars-front" or "bars-behind";
}

/// <summary>A door as it is to be built: the game's logic module for it, and its pieces.</summary>
/// <param name="Module">The game's module, without its ending.</param>
/// <param name="DoorId">What the module calls the door itself.</param>
public sealed record DoorPlan(string Module, string DoorId)
{
    /// <summary>The placement's <c>Name</c>, which its events find it by, or null.</summary>
    public string? Name { get; init; }

    /// <summary>The events it plays as it is opened, in the placement's parameters.</summary>
    public IReadOnlyDictionary<string, object?> Events { get; init; } = new Dictionary<string, object?>();

    public IReadOnlyList<DoorPart> Parts { get; init; } = [];

    /// <summary>The door itself stands half round from how its author placed it. Only for a gate, which is the same from both sides.</summary>
    public bool Turned { get; init; }

    /// <summary>
    /// What the module's inputs are given when it is written anew: a yes or no, or the flags that all have to be on for it to be no
    /// (bars that are down until then). Null for the game's own module, used by its name.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Inputs { get; init; }

    /// <summary>The pieces of the game's module that this door does not have.</summary>
    public IReadOnlySet<string> Without { get; init; } = new HashSet<string>();
}

/// <summary>
/// The doors of dungeons: which kind an actor is, and the pieces and logic the game builds such a door of. Read from every door of the
/// game's maps and modules; <c>docs/formats/dungeon-doors.md</c> has it in words.
/// </summary>
public static class DungeonDoors
{
    public const string GateClass = "ActorLogicSwitchShutter", HingedClass = "ActorLogicDungeonDoor";

    /// <summary>The metadata of a door: what it is locked with, and the flags that open the bars on either side.</summary>
    public const string LockMeta = "ocarina_locked_with", FrontMeta = "ocarina_barred_front", BehindMeta = "ocarina_barred_behind";

    /// <summary>The base of every boss door.</summary>
    const string BossBase = "Obj_SwitchShutter_A_04";

    /// <summary>The Fire Temple's boss door, which has a lock and bars of its own.</summary>
    const string FireBoss = "Obj_FireTemple_SwitchShutter_A_02";

    static readonly Dictionary<(string Dump, string Actor), DoorKind?> Kinds = [];

    /// <summary>Whether an actor is a door of a dungeon, by its logic class.</summary>
    public static bool Is(DumpFolder dump, string actor) => ActorLogic.ClassOf(dump, actor) is GateClass or HingedClass;

    /// <summary>The kind of a door, or null for an actor that is none. Kept for the session.</summary>
    public static DoorKind? Of(DumpFolder dump, string actor)
    {
        lock (Kinds)
            if (Kinds.TryGetValue((dump.Root, actor), out var known)) return known;
        var found = Is(dump, actor) ? Read(dump, actor) : null;
        lock (Kinds) Kinds[(dump.Root, actor)] = found;
        return found;
    }

    static DoorKind Read(DumpFolder dump, string actor)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        var files = new SarcArchive(dump.Read(pack));
        var table = ActorBehaviour.Components(files, actor).GetValueOrDefault("GameParameterTableRef") is { } reference
            ? ActorFacter.Load(files, dump, reference)?.GetValueOrDefault("Components") as Dictionary<string, object?> : null;
        Dictionary<string, object?> door = Values("DoorBaseParam"), own = Values("DungeonDoorParam");
        bool large = door.GetValueOrDefault("IsLargeType") is true;
        if (own.GetValueOrDefault("IsKeepOpen") is true)
            return new(DoorBuild.Other, "door of a cell", false, false, "The game opens this one in a scene of its own and leaves it open, which Forge does not write.");
        if (ActorLogic.ClassOf(dump, actor) == HingedClass)
            return new(large ? DoorBuild.LargeHinged : DoorBuild.Hinged, "door on hinges", false, false, "The game puts bars on gates alone, not on a door on hinges.")
                { Locks = [DoorLock.None, DoorLock.SmallKey] };
        if (Parents(files, actor).Contains(BossBase))
            return new(DoorBuild.Boss, "boss door", false, true, "A boss door has bars behind it alone.") { Locks = [DoorLock.BossKey, DoorLock.None] };
        // (the game gives this gate no way of opening a chained one)
        if (own.GetValueOrDefault("IsUseChainAS") is false)
            return new(DoorBuild.JabuGate, "gate", true, true, "The game has no lock that fits this gate.");
        return new(large ? DoorBuild.LargeGate : DoorBuild.Gate, "gate", true, true, "") { Locks = [DoorLock.None, DoorLock.SmallKey] };

        Dictionary<string, object?> Values(string name) =>
            table?.GetValueOrDefault(name) is string { Length: > 0 } file && ActorFacter.Load(files, dump, file) is { } values ? values : [];
    }

    /// <summary>The actor itself and those its files build on.</summary>
    static HashSet<string> Parents(SarcArchive files, string actor)
    {
        var found = new HashSet<string>(StringComparer.Ordinal) { actor };
        string member = $"Actor/{actor}.engine__actor__ActorParam.bgyml";
        while (files.TryRead(member, out var bytes) && Byml.Load(bytes) is Dictionary<string, object?> values && values.GetValueOrDefault("$parent") is string parent
            && found.Add(Path.GetFileName(parent).Split('.')[0])) member = ActorBehaviour.Member(parent);
        return found;
    }

    public static string Word(DoorLock held) => held switch { DoorLock.SmallKey => "small_key", DoorLock.BossKey => "boss_key", _ => "none" };

    public static DoorLock? LockNamed(string word) => word switch
    {
        "none" => DoorLock.None, "small_key" => DoorLock.SmallKey, "boss_key" => DoorLock.BossKey, _ => null,
    };

    // ---- how the game builds each ----

    const string Wall = "PushAirWall_DoorFront", Anchor = "DestinationAnchor", Locked = "SwitchShutterWithChainLock";

    static readonly Dictionary<string, object?> Push = new() { ["MoveTime"] = 20f, ["StartPosRate"] = new List<object?> { 0f, 0f, -1f } };

    /// <summary>What the game's modules call the pieces of a gate, and where its pieces stand.</summary>
    /// <param name="Bar">How far the bars are from the middle with no lock, <paramref name="LockedBar"/> with one.</param>
    sealed record Gate(string Lock, string Bars, float Bar, float LockedBar, float[] WallScale, float Down, float BarsDown,
        (string Module, string Door, string Wall) Plain, (string Module, string Door, string Wall, string Behind, string Front) Barred,
        (string Module, string Door, string Wall, string Behind, string Front) Keyed, (string Module, string Door, string Wall, string Lock, string Bars) Both);

    static readonly Gate Small = new("Obj_DoorChainLock_A_01", "Obj_SwitchShutter_A_02", 0.44f, 0.35f, [1, 1, 1], 0, 0,
        ("DungeonSwitchShutterSet_3e0e", "ShutterLocator_Door_d34c", "PushAirWall_DoorFront_4270"),
        ("DungeonSwitchShutterWithLockSet_3b94", "ShutterLocator_Door_fb86", "PushAirWall_DoorFront_6427", "ShutterLocator_Lattice_ff7d", "ShutterLocator_Lattice_4b8b"),
        ("DungeonSwitchShutterWithChainLockSet_ba9f", "ShutterLocator_Door_632b", "PushAirWall_DoorFront_7b80", "ChainLockLocator_Door_688b", "ChainLockLocator_Door_1cee"),
        ("DungeonSwitchShutterWithChainAndLockSet_edc1", "ShutterLocator_Door_32ba", "PushAirWall_DoorFront_b749", "ChainLockLocator_Door_30ef", "ShutterLocator_Lattice_2f1b"));

    static readonly Gate Large = new("Obj_SpiritTemple_DoorChainLock_A_01", "Obj_SwitchShutter_A_06", 0.35f, 0.35f, [2, 1.3f, 1], 0, 0,
        ("DungeonSwitchShutterLargeSet_4afd", "ShutterLocator_Door_02_8f79", "PushAirWall_DoorFront_6f53"),
        ("DungeonSwitchShutterLargeWithLockSet_5539", "ShutterLocator_Door_02_ba6d", "PushAirWall_DoorFront_7fb9", "ShutterLocator_Lattice_9be3", "ShutterLocator_Lattice_abc3"),
        ("DungeonSwitchShutterLargeWithChainLockSet_82bf", "ShutterLocator_Door_02_a157", "PushAirWall_DoorFront_c290", "ChainLockLocator_Door_1575", "ChainLockLocator_Door_ab62"),
        ("DungeonSwitchShutterLargeWithChainLockSet_WithLockSet_3b76", "ShutterLocator_Door_02_e49e", "PushAirWall_DoorFront_c30f", "ChainLockLocator_Door_72c1", "ShutterLocator_Lattice_97e4"));

    /// <summary>The small one's modules, with a wall and bars that reach down to the floor below the door's own point.</summary>
    static readonly Gate Jabu = Small with { Bars = "Obj_InsideJabu_Jabu_SwitchShutter_A_02", Bar = 0.35f, WallScale = [2.5f, 1, 1], Down = -1.85f, BarsDown = -2 };

    /// <summary>
    /// How the door is built. What its kind cannot have is left out: <paramref name="said"/> is asked for with the same rules on screen.
    /// </summary>
    /// <param name="front">The flags that open the bars in front, none for no bars there.</param>
    public static DoorPlan Plan(DoorKind kind, string actor, DoorLock said, IReadOnlyList<string> front, IReadOnlyList<string> behind)
    {
        var held = kind.Locks.Contains(said) ? said : DoorLock.None;
        bool inFront = kind.Front && front.Count > 0, inBack = kind.Behind && behind.Count > 0;
        return kind.Build switch
        {
            DoorBuild.Gate => OfGate(Small, held, inFront ? front : [], inBack ? behind : []),
            DoorBuild.LargeGate => OfGate(Large, held, inFront ? front : [], inBack ? behind : []),
            DoorBuild.JabuGate => OfGate(Jabu, held, inFront ? front : [], inBack ? behind : []) with { Events = Both("Common_Dungeon_OpenShutterMoveToPlusZ_JabuJabu",
                "Common_Dungeon_OpenShutterWithLockMoveToPlusZ_JabuJabu") },
            DoorBuild.Hinged or DoorBuild.LargeHinged => OfHinged(kind.Build == DoorBuild.LargeHinged, held),
            DoorBuild.Boss => OfBoss(actor, held, inBack ? behind : []),
            _ => throw new ArgumentException($"{actor} is no door Forge builds"),
        };

        static Dictionary<string, object?> Both(string normal, string barred) => new() { ["NomralEvent"] = normal, ["ShutterEvent"] = barred };
    }

    /// <summary>
    /// Whether the owner opened such a door in the game (nightly-2083, 2027-01-01), set in the Inspector: gates and doors on hinges with
    /// and without a small key, gates with bars on one side, and boss doors with their key.
    /// </summary>
    /// <param name="front">How many things its bars in front wait for.</param>
    public static bool Seen(string actor, DoorKind kind, DoorLock held, int front, int behind) => kind.Build switch
    {
        DoorBuild.Hinged => true,
        DoorBuild.Gate => front == 0 || behind == 0,
        DoorBuild.Boss => held == DoorLock.BossKey && actor != FireBoss,
        _ => false,
    };

    /// <summary>
    /// With a lock, bars stand on one side alone, as in the game: those behind when an author asks for both. The side the lock is not on is
    /// the one with bars.
    /// </summary>
    public static bool OneSide(DoorKind kind, DoorLock held) => kind.Build is DoorBuild.Gate or DoorBuild.LargeGate && held != DoorLock.None;

    static DoorPlan OfGate(Gate gate, DoorLock held, IReadOnlyList<string> front, IReadOnlyList<string> behind)
    {
        DoorPart Air(string id) => new("wall", Wall, id, [0, gate.Down, 0], false) { Scale = gate.WallScale, Parameters = Push };
        DoorPart Camera(string role, string name, bool back) => new(role, Anchor, null, [0, gate.Down, back ? 2 : -2], !back) { Name = name };
        bool barred = front.Count > 0 || behind.Count > 0;
        if (held == DoorLock.None && !barred) return new(gate.Plain.Module, gate.Plain.Door) { Parts = [Air(gate.Plain.Wall)] };
        if (held == DoorLock.None)
        {
            var parts = new List<DoorPart>();
            if (behind.Count > 0) parts.Add(new("bars-behind", gate.Bars, gate.Barred.Behind, [0, gate.BarsDown, gate.Bar], false) { Name = "SwitchShutterPlusZ" });
            if (front.Count > 0) parts.Add(new("bars-front", gate.Bars, gate.Barred.Front, [0, gate.BarsDown, -gate.Bar], true) { Name = "SwitchShutterMinusZ" });
            var without = new HashSet<string>(StringComparer.Ordinal);
            if (behind.Count == 0) without.Add(gate.Barred.Behind);
            if (front.Count == 0) without.Add(gate.Barred.Front);
            return new(gate.Barred.Module, gate.Barred.Door)
            {
                Parts = [.. parts, Air(gate.Barred.Wall), Camera("camera-behind", "CameraPlusZ", true), Camera("camera-front", "CameraMinusZ", false)], Without = without,
                Inputs = new Dictionary<string, object>
                {
                    ["DisableAttention"] = false, ["IsRemoveSlider"] = false, ["InvalidLatticePlusZ"] = behind.Count == 0, ["InvalidLatticeMinusZ"] = front.Count == 0,
                    ["LockPlusZ"] = Until(behind), ["LockMinusZ"] = Until(front),
                },
            };
        }
        if (!barred)
            return new(gate.Keyed.Module, gate.Keyed.Door)
            {
                Name = Locked,
                Parts = [new("lock-front", gate.Lock, gate.Keyed.Front, [0, 0, 0], true), new("lock-behind", gate.Lock, gate.Keyed.Behind, [0, 0, 0], false), Air(gate.Keyed.Wall)],
            };
        // The game has this one with its lock behind (+z) and bars in front. Bars behind are the same door, turned half round.
        bool turned = behind.Count > 0;
        return new(gate.Both.Module, gate.Both.Door)
        {
            Name = Locked, Turned = turned, Events = new Dictionary<string, object?> { ["OpenChainShutterEvent"] = "Common_Dungeon_OpenDoorChainLockMoveToPlusZ_ThenLocked" },
            Parts =
            [
                new(turned ? "lock-front" : "lock-behind", gate.Lock, gate.Both.Lock, [0, 0, 0], false),
                new(turned ? "bars-behind" : "bars-front", gate.Bars, gate.Both.Bars, [0, 0, -gate.LockedBar], true),
                Air(gate.Both.Wall), Camera("camera-front", "CameraMinusZ", false), Camera("camera-place", "CameraPosMinusZ", false),
            ],
            Inputs = new Dictionary<string, object> { ["InvalidLatticeMinusZ"] = false, ["LockMinusZ"] = turned ? behind : front },
        };
    }

    static object Until(IReadOnlyList<string> flags) => flags.Count == 0 ? false : flags;

    /// <summary>It turns about its hinge, so its pieces are to the side of its own point.</summary>
    static DoorPlan OfHinged(bool large, DoorLock held)
    {
        float side = large ? -1 : -0.725f;
        var events = new Dictionary<string, object?>
        {
            ["NomralEvent"] = "Common_Dungeon_OpenDungeonDoorSingleMoveToPlusZ", ["OpenChainEvent"] = "Common_Dungeon_OpenDungeonDoorSingleChainLockMoveToPlusZ",
        };
        DoorPart Air(string id) => new("wall", Wall, id, [side, 0, 0], false) { Scale = large ? [1.3f, 1, 1] : [1, 1, 1], Parameters = Push };
        const string name = "DungeonDoor";
        return (large, held != DoorLock.None) switch
        {
            (false, false) => new("DungeonDoorSingleSet_3701", "DoorLocator_Dungeon_a0de") { Name = name, Events = events, Parts = [Air("PushAirWall_DoorFront_edf1")] },
            (true, false) => new("DungeonDoorSingleSetLarge_bda0", "DoorLocator_Dungeon_02_c6fe") { Name = name, Events = events, Parts = [Air("PushAirWall_DoorFront_d449")] },
            (false, true) => new("DungeonDoorSingleWithChainLockSet_de9c", "DoorLocator_Dungeon_2733")
            {
                Name = name, Events = events,
                Parts = [new("lock-behind", "Obj_DoorChainLock_A_01", "ChainLockLocator_Door_48e3", [side, 0, 0.1f], false),
                    new("lock-front", "Obj_DoorChainLock_A_01", "ChainLockLocator_Door_d579", [side, 0, -0.1f], true), Air("PushAirWall_DoorFront_f87c")],
            },
            // (the large door's lock is made the other way round)
            (true, true) => new("DungeonDoorSingleWithChainLockSetLarge_f25d", "DoorLocator_Dungeon_02_9210")
            {
                Name = name, Events = events,
                Parts = [new("lock-front", "Obj_DoorChainLock_A_04", "ChainLockLocator_Door_2acc", [side, 0, -0.15f], false),
                    new("lock-behind", "Obj_DoorChainLock_A_04", "ChainLockLocator_Door_a31b", [side, 0, 0.15f], true), Air("PushAirWall_DoorFront_fc70")],
            },
        };
    }

    static DoorPlan OfBoss(string actor, DoorLock held, IReadOnlyList<string> behind)
    {
        bool fire = actor == FireBoss;
        string locks = fire ? "Dm_Obj_DoorChainLock_A_01" : "Obj_DoorChainLock_A_02", bars = fire ? "Obj_FireTemple_SwitchShutter_A_03" : "Obj_SwitchShutter_A_06";
        var events = new Dictionary<string, object?>
        {
            ["NomralEvent"] = "Common_Dungeon_OpenShutterMoveToPlusZ_Boss", ["ShutterEvent"] = "Common_Dungeon_OpenShutterMoveToPlusZ_Boss",
            ["OpenChainEvent"] = "Common_Dungeon_OpenDoorChainLockMoveToPlusZ_Boss", ["OpenChainShutterEvent"] = "Common_Dungeon_OpenDoorChainLockMoveToPlusZ_Boss",
        };
        bool keyed = held == DoorLock.BossKey, barred = behind.Count > 0;
        string lattice = keyed ? "ChainLockLocator_BossLattice_6223" : "ChainLockLocator_BossLattice_f3c1";
        var parts = new List<DoorPart>();
        if (keyed) parts.Add(new("lock-front", locks, "ChainLockLocator_BossDoor_fabe", [0, 0, 0], true));
        if (barred) parts.Add(new("bars-behind", bars, lattice, [0, 0, 0.35f], false));
        parts.Add(new("camera-behind", Anchor, null, [0, 0, 2], false) { Name = "CameraPlusZ" });
        return new(keyed ? "DungeonSwitchShutterBossWithChainLockSet_15e6" : "DungeonSwitchShutterBossSet_1ee4", keyed ? "ShutterLocator_BossDoor_362a" : "ShutterLocator_BossDoor_881e")
        {
            Events = events, Parts = parts, Without = barred ? new HashSet<string>() : new HashSet<string> { lattice },
            Inputs = keyed
                ? new Dictionary<string, object>
                {
                    ["DeleteChain"] = false, ["DisableAttention"] = false, ["InvalidLattice"] = !barred, ["IsDisableShutterBlend"] = false, ["IsNotChain"] = false, ["LockPlusZ"] = Until(behind),
                }
                : new Dictionary<string, object> { ["IsLockShutter"] = false, ["LockPlusZ"] = Until(behind) },
        };
    }

    // ---- the game's own doors ----

    static readonly Dictionary<(string Dump, string Bank), IReadOnlyDictionary<ulong, bool>> Known = [];

    /// <summary>
    /// What one of the game's own doors is locked with, by the locks it links to. Null when none of the files has it. What opens its bars is
    /// in its map's logic and not in its links, so that is not told.
    /// </summary>
    /// <param name="banks">The files to look in, the likeliest first.</param>
    public static DoorLock? LockOf(DumpFolder dump, IEnumerable<string> banks, string actor, ulong hash)
    {
        if (Of(dump, actor) is not { } kind) return null;
        foreach (string bank in banks)
            if (Linked(dump, bank).TryGetValue(hash, out bool locked))
                return !locked ? DoorLock.None : kind.Build == DoorBuild.Boss ? DoorLock.BossKey : DoorLock.SmallKey;
        return null;
    }

    /// <summary>Whether each placement of a map's file links to a lock.</summary>
    public static IReadOnlyDictionary<ulong, bool> Linked(DumpFolder dump, string bank)
    {
        // (a new map has the placements of the one it is made from; its own name may stand for another map later)
        bank = dump.NewMapSourceOf(bank)?.Source ?? bank;
        lock (Known)
            if (Known.TryGetValue((dump.Root, bank), out var known)) return known;
        var found = new Dictionary<ulong, bool>();
        if (dump.Exists(bank) && (dump.ReadByml(bank) as Dictionary<string, object?>)?.GetValueOrDefault("Actors") is List<object?> list)
        {
            var actors = list.OfType<Dictionary<string, object?>>().ToList();
            var locks = actors.Where(item => item.GetValueOrDefault("Gyaml") is string name && IsLock(name)).Select(item => PlacementMap.Hash(item.GetValueOrDefault("Hash"))).ToHashSet();
            foreach (var item in actors)
                found[PlacementMap.Hash(item.GetValueOrDefault("Hash"))] = Targets(item.GetValueOrDefault("Links")).Any(locks.Contains);
        }
        lock (Known) return Known[(dump.Root, bank)] = found;
    }

    public static bool IsLock(string actor) => actor.Contains("DoorChainLock", StringComparison.Ordinal);

    /// <summary>What a placement's <c>Links</c> lead to.</summary>
    public static IEnumerable<ulong> Targets(object? links) =>
        (links as List<object?> ?? []).OfType<Dictionary<string, object?>>().Select(link => PlacementMap.Hash(link.GetValueOrDefault("Dst")));
}
