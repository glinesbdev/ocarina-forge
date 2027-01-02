using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>How long what an actor turns on stays on.</summary>
public enum SwitchKind
{
    /// <summary>It turns its flag on and leaves it on.</summary>
    Once,
    /// <summary>It turns its flag on, and off again when its time is up.</summary>
    Timed,
    /// <summary>Its flag is on while something presses it.</summary>
    While,
}

/// <summary>What an actor's logic node gives that can turn a flag on.</summary>
/// <param name="On">The output that is on once it is done, such as <c>OnState</c>.</param>
/// <param name="Off">The output that turns the flag off again, for one that is not done once.</param>
/// <param name="Remembers">The inputs that show it as done already as its map loads.</param>
/// <param name="When">When the flag goes on, as the end of a sentence: "it is pressed".</param>
/// <param name="Seen">Played, this actor itself, in a mod Forge or its author made.</param>
public sealed record TurnsOn(SwitchKind Kind, string On, string? Off, IReadOnlyList<string> Remembers, string When, bool Seen)
{
    /// <summary>What comes back by itself as the map loads again, whatever its flag says: an enemy, a rock.</summary>
    public bool ComesBack { get; init; }
}

/// <summary>What an actor does when what it waits for is on.</summary>
/// <param name="Inputs">What of its logic node that feeds.</param>
/// <param name="Appears">It is not there until then. Otherwise it opens.</param>
public sealed record Reacts(IReadOnlyList<string> Inputs, bool Appears, bool Seen);

/// <summary>What an actor can be in a tie between a switch and a door.</summary>
public sealed record SwitchUse(LogicShape Shape, TurnsOn? Turns, Reacts? Reacts)
{
    public const string Counter = "ActorLogicEnemyCounter", Fire = "ActorLogicBurnControlActor";

    /// <summary>A counter of the enemies it links to.</summary>
    public bool Counts => Shape.Class == Counter;

    /// <summary>It can burn from the start.</summary>
    public bool Lights => Shape.Class == Fire && Turns is not null;
}

/// <summary>
/// Which actors can turn a flag on and which can wait for one, by the logic class of each (<see cref="ActorLogic"/>). The table and how it
/// was found are in <c>docs/formats/behaviour-and-logic.md</c>, "What a switch gives and a door takes".
/// </summary>
public static class SwitchUses
{
    /// <summary>The actors the owner played with (nightly-2083, 2026-12-31). What else a class has is as it is in the game's own modules.</summary>
    static readonly HashSet<string> Seen = new(StringComparer.Ordinal)
    {
        "Obj_StepSwitch_A_01", "Obj_StepSwitch_A_02", "Obj_SwitchHit_A_02", "Obj_EyeSwitch_A_02", "Obj_CandleStick_A_02", "Obj_SwitchShutter_A_02",
        "Obj_TBox_A_01_NoBake", "Enemy_Dekubaba_Withered", "Obj_EnemyCounter_A_01",
    };

    /// <summary>
    /// Whether an actor was stood on and pressed in the static file with no row in the map's baked collision, where the game's own have one
    /// (the owner's play of nightly-2083, 2026-12-31). A torch was seen and lit there too, but not whether it is solid.
    /// The doors of dungeons and their locks were unlocked, opened and gone through there, and none that was shut let Link through, nor did the bars (the same, 2027-01-01).
    /// </summary>
    public static bool WorksBare(string actor) => actor is "Obj_StepSwitch_A_01" or "Obj_StepSwitch_A_02"
        or "Obj_Well_SwitchShutter_A_01" or "Obj_IceCave_SwitchShutter_A_02" or "Obj_ForestTemple_Door_A_01" or "Obj_ShadowTemple_Door_A_01"
        or "Obj_ForestTemple_SwitchShutter_A_04" or "Obj_DoorChainLock_A_01" or "Obj_DoorChainLock_A_02" or "Obj_SwitchShutter_A_02" or "Obj_SwitchShutter_A_06";

    const string Pressed = "it is pressed", Hit = "it is hit", Broken = "it is broken";

    static readonly Dictionary<string, TurnsOn> Switches = new(StringComparer.Ordinal)
    {
        ["ActorLogicBootUpActorIsFirstOn"] = new(SwitchKind.Once, "OnState", null, ["BootUp"], Pressed, false),
        ["ActorLogicBootUpActorIsFirstOnEventTrigger"] = new(SwitchKind.Once, "OnState", null, ["BootUp"], Hit, false),
        ["ActorLogicBootUpForceControlActor"] = new(SwitchKind.Once, "OnState", null, ["BootUp", "ForceControl"], Hit, false),
        ["ActorLogicBootUpForceControlIsFirstOn"] = new(SwitchKind.Once, "OnState", null, ["BootUp", "ForceControl"], "it is struck with the hammer", false),
        ["ActorLogicSolarSwitch"] = new(SwitchKind.Once, "isLightMax", null, ["isCleared"], "light has filled it", false),
        ["ActorLogicEyeSwitchSilver"] = new(SwitchKind.Once, "isHit", null, ["BootUp"], Hit, false),
        ["ActorLogicBootUpAndForceTrunOffControlActor"] = new(SwitchKind.Timed, "OnState", "OffState", [], Pressed, false),
        ["ActorLogicStepSwitchSteppingOn"] = new(SwitchKind.While, "OnState", "OffState", [], "something stands on it", false),
        [SwitchUse.Fire] = new(SwitchKind.Once, "Burning", null, ["Burn", "ForceControl"], "it burns", false),
        ["ActorLogicTreasureBox"] = new(SwitchKind.Once, "OpenState", null, [], "it is opened", false),
        [SwitchUse.Counter] = new(SwitchKind.Once, "AllDestroyed", null, ["Finish"], "all enemies it counts are beaten", false),
        ["ActorLogicDeathProcComplete"] = new(SwitchKind.Once, "Dead", null, [], Broken, false) { ComesBack = true },
        ["ActorLogicRedIce"] = new(SwitchKind.Once, "Dead", null, [], "it has melted", false) { ComesBack = true },
        ["ActorLogicSpiderweb"] = new(SwitchKind.Once, "Dead", null, [], "it is gone", false) { ComesBack = true },
    };

    static readonly TurnsOn Beaten = new(SwitchKind.Once, "Dead", null, [], "it is beaten", false) { ComesBack = true };

    static readonly Dictionary<string, string> Opens = new(StringComparer.Ordinal)
    {
        ["ActorLogicShutter"] = "Open", ["ActorLogicGanonCastleShutter"] = "Open", ["ActorLogicGateDoor"] = "isOpen", ["ActorLogicJabuJabuHole"] = "Open",
    };

    /// <summary>
    /// What breaks among the actors of the plain class (<c>ActorLogicSimpleActor</c>, 7,268 actors, from houses to rupees): those whose end
    /// one of the game's own modules asks for.
    /// </summary>
    static readonly HashSet<string> Breaks = new(StringComparer.Ordinal)
    {
        "Obj_BrokenBox_A_03", "Obj_BrokenBox_A_06", "Obj_BrokenIcePillar_A_01", "Obj_BrokenIcePillar_A_02", "Obj_Pot_A_02", "Obj_Pot_A_03",
        "Obj_Pot_A_02_Respawn", "Obj_Pot_A_07_Respawn", "Obj_Pot_A_08_Respawn", "Obj_LiftRock_B_01", "Obj_IronKnuckle_Pillar_A_01",
        "Obj_IronKnuckle_Chair_A_02", "Obj_InsideGanonCastle_IronKnuckle_Chair_A_01", "Obj_ShadowTemple_SkullPot_A_01",
        "Obj_Gerudo_HorsebackArcheryPot_A_01", "Obj_RedIce_A_03",
    };

    /// <summary>What burns of the class is a fire to light, and not a wall of fire that goes out.</summary>
    static readonly Regex Torch = new("CandleStick|CandleStand|Candle|Torch|Lamp|Bonfire", RegexOptions.CultureInvariant);

    /// <summary>Why a class that looks like one of these is not offered.</summary>
    static readonly Dictionary<string, string> Not = new(StringComparer.Ordinal)
    {
        [DungeonDoors.GateClass] = Door, [DungeonDoors.HingedClass] = Door,
        ["ActorLogicRestrictedDoorInOutSeparateCondition"] = "It is the door of a house or a shop, which goes by the game's own record of it.",
        ["ActorLogicDoorChainLock"] = "It is the lock of a door, which goes with its door: choose \"Locked with\" on a door of a dungeon.",
        ["ActorLogicAreaActor"] = "An area is for a trigger area: place one, and a block or a script turns the flag on.",
        ["ActorLogicMovableBox"] = "Pushing it onto something is not offered yet.",
        ["ActorLogicRupeeCounter"] = "Silver rupees and their counter are not offered yet.",
        ["ActorLogicSwitchStepForRuto"] = Unsure, ["ActorLogicLightSwitch"] = Unsure, ["ActorLogicTrapTreasureBox"] = Unsure,
        ["ActorLogicOnOffActor"] = Unsure, ["ActorLogicOnOffActorGetState"] = Unsure, ["ActorLogicBootUpActor"] = Unsure,
    };

    const string Door = "It is a door of a dungeon, which Link opens himself. What it is locked with, and when its bars open, is set on the door.",
        Unsure = "What the game gives its logic is not known well enough to offer it.";

    /// <summary>What an actor can be, or null with the reason why it can be nothing.</summary>
    /// <param name="why">One sentence for the author, when null is returned.</param>
    public static SwitchUse? Of(DumpFolder dump, string actor, out string why)
    {
        why = "";
        if (ActorLogic.ClassOf(dump, actor) is not { } name)
        {
            why = "The game gives this actor no logic of its own, so nothing can open it or make it appear.";
            return null;
        }
        if (Not.TryGetValue(name, out string? not)) { why = not; return null; }
        if (!ActorLogic.Shapes(dump).TryGetValue(name, out var shape)) { why = Unsure; return null; }
        if (!shape.Plain) { why = "Its logic takes values only the game itself makes, which Forge cannot write."; return null; }
        bool seen = Seen.Contains(actor), told = shape.Inputs.All(input => input.Default is not null || Known(name, input.Name));

        var turns = Switches.GetValueOrDefault(name);
        if (name == SwitchUse.Fire && !Torch.IsMatch(actor)) turns = null;
        else if (actor.StartsWith("Enemy_", StringComparison.Ordinal) || Breaks.Contains(actor))
            turns = !told ? null : actor.StartsWith("Enemy_", StringComparison.Ordinal) ? Beaten : Beaten with { When = Broken };
        if (turns is not null && (Bool(shape, turns.On) < 0 || (turns.Off is not null && Bool(shape, turns.Off) < 0)
            || turns.Remembers.Any(input => shape.Input(input) is not { Type: "bool" }))) turns = null; // (a dump whose class is another)

        Reacts? reacts = null;
        if (Opens.TryGetValue(name, out string? open))
        {
            if (shape.Input(open) is { Type: "bool" }) reacts = new Reacts([open], false, seen);
        }
        // (a switch that is not there cannot be told apart from one that forgot: only what the game itself makes appear)
        else if (shape.Appears && told && shape.Input("Logic_Create") is { Type: "bool" })
            reacts = new Reacts(name == "ActorLogicTreasureBox" && shape.Input("isSpawnAct") is not null ? ["Logic_Create", "isSpawnAct"] : ["Logic_Create"], true, seen);

        if (turns is null && reacts is null)
        {
            why = name == SwitchUse.Fire ? "A wall of fire is not offered: how the game tells one to go out is not known well enough."
                : "Nothing the game's logic does with this kind of actor is a switch or a door.";
            return null;
        }
        return new SwitchUse(shape, turns is null ? null : turns with { Seen = seen }, reacts);
    }

    static int Bool(LogicShape shape, string output) => shape.Outputs.Any(item => item == ("bool", output)) ? shape.Output(output) : -1;

    /// <summary>What Forge says for itself, or what every module of the game feeds because the class is of no use without it.</summary>
    static bool Known(string name, string input) => input is "Logic_Create" or "Logic_Delete" or "RespawnTrigger"
        || (name == SwitchUse.Counter && input == "MaxNum")
        || Switches.TryGetValue(name, out var turns) && turns.Remembers.Contains(input);
}
