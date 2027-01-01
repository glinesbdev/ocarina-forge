using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Switches, a gate, a chest, a torch, an enemy, its counter and a door that is not offered, for a made-up game: each actor's logic class in its
/// pack, and a module in which each class stands as the game's own modules have it.
/// </summary>
static class SyntheticSwitches
{
    public const string Step = "Obj_StepSwitch_A_01", Timed = "Obj_StepSwitch_A_02", Gate = "Obj_SwitchShutter_A_02", Chest = "Obj_TBox_A_01_NoBake",
        Torch = "Obj_CandleStick_A_02", Wall = "Obj_Zz_FireWall", Enemy = "Enemy_Zz_Bud", Counter = "Obj_EnemyCounter_A_01", Locked = "Obj_Zz_BossDoor",
        Bare = "Obj_Zz_Bare", Child = "Obj_Zz_SwitchOfItsParent";

    public static readonly IReadOnlyDictionary<string, string?> Classes = new Dictionary<string, string?>
    {
        [Step] = "ActorLogicBootUpActorIsFirstOn", [Timed] = "ActorLogicBootUpAndForceTrunOffControlActor", [Gate] = "ActorLogicShutter",
        [Chest] = "ActorLogicTreasureBox", [Torch] = "ActorLogicBurnControlActor", [Wall] = "ActorLogicBurnControlActor", [Enemy] = "ActorLogicSimpleActor",
        [Counter] = "ActorLogicEnemyCounter", [Locked] = "ActorLogicDungeonDoor", [Bare] = null,
    };

    /// <summary>The flags of the made-up game's list: one on/off, one number.</summary>
    public const string GameBool = "Zz_Told", GameInt = "Zz_Count";

    static LogicInput C(string name, object value) => new(name, value);
    static LogicInput Fed(string name) => new(name, false, 0);

    static readonly LogicNode[] Nodes =
    [
        LogicModuleWriter.FlagIsOn("A"),
        Actor("ActorLogicBootUpActorIsFirstOn", [Fed("BootUp"), C("Logic_Create", true), C("Logic_Delete", false), C("RespawnTrigger", false)], ["Dead", "FirstOn", "Logic_Alive", "OffState", "OnState"]),
        Actor("ActorLogicBootUpAndForceTrunOffControlActor", [C("BootUp", false), C("ForceTrunOff", false), C("Logic_Create", true), C("Logic_Delete", false), C("RespawnTrigger", false)], ["Dead", "Logic_Alive", "OffState", "OnState"]),
        Actor("ActorLogicShutter", [C("IsDisableBlend", false), C("IsRemoveSlider", false), C("Logic_Create", true), C("Logic_Delete", false), Fed("Open"), C("RespawnTrigger", false)], ["Closed", "CloseState", "Dead", "Logic_Alive", "Opened", "OpenState"]),
        // (the first of two says one of its values for itself and the second has the class's: both ways round are in the game)
        Actor("ActorLogicTreasureBox", [C("isRepeatContents", false), Fed("isSpawnAct"), Fed("Logic_Create"), C("Logic_Delete", false), C("RespawnTrigger", false), C("SealAttentionSender", false), new("Unlock", false) { Told = true }], ["CloseState", "Dead", "Logic_Alive", "OpenState"]),
        Actor("ActorLogicTreasureBox", [C("isRepeatContents", false), C("isSpawnAct", false), C("Logic_Create", true), C("Logic_Delete", false), C("RespawnTrigger", false), C("SealAttentionSender", false), C("Unlock", true)], ["CloseState", "Dead", "Logic_Alive", "OpenState"]),
        Actor("ActorLogicBurnControlActor", [Fed("Burn"), Fed("ForceControl"), C("Logic_Create", true), C("Logic_Delete", false), C("RespawnTrigger", false)], ["Burning", "Dead", "Logic_Alive"]),
        Actor("ActorLogicSimpleActor", [Fed("Logic_Create"), C("Logic_Delete", false), C("RespawnTrigger", false)], ["Dead", "Logic_Alive"]),
        Actor("ActorLogicEnemyCounter", [new("MaxNum", 3) { Told = true }, C("Finish", false), C("Logic_Create", true), C("Logic_Delete", false), C("RespawnTrigger", false)], ["int:EnemyRemain", "AllDestroyed", "Dead", "Logic_Alive"]),
        Actor("ActorLogicDungeonDoor", [Fed("Open")], ["Dead"]),
    ];

    static LogicNode Actor(string name, LogicInput[] inputs, string[] outputs) => new(name, [("InstanceName", "One")], inputs, outputs);

    public static void Add(string dump)
    {
        foreach (var (actor, name) in Classes) Pack(actor, new() { ["Components"] = Node(name) });
        // (what its own file does not say, its parent's does)
        Put(dump, $"Pack/Actor/{Child}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{Child}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["$parent"] = "Work/Actor/Zz_Base.engine__actor__ActorParam.gyml", ["Components"] = new Dictionary<string, object?>() }),
            ["Actor/Zz_Base.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["Components"] = Node("ActorLogicBootUpActorIsFirstOn") }),
        })));
        Put(dump, "Logic/Zz_All_0001.logic.module.ainb", LogicModuleWriter.Write("Zz_All_0001.logic.module", Nodes));
        Put(dump, "GameData/GameDataList.Product.100.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?> { ["Bool"] = new List<object?> { Row(GameBool) }, ["Int"] = new List<object?> { Row(GameInt) } },
        }));

        void Pack(string actor, Dictionary<string, object?> param) => Put(dump, $"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(
            new Dictionary<string, byte[]> { [$"Actor/{actor}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(param) })));
        static Dictionary<string, object?> Node(string? name) => name is null ? [] : new() { ["ActorLogicNodeRef"] = $"Work/Logic/NodeDefinition/Node/{name}.aidefn" };
        static Dictionary<string, object?> Row(string name) => new() { ["Hash"] = new BymlU32(Murmur3.Hash32(name)), ["DefaultValue"] = false };
    }

    internal static void Put(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
