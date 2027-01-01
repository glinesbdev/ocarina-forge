using System.Buffers.Binary;
using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The doors of dungeons of a made-up game: one of each kind, told by its own files as the game's are, the modules they go by with pieces of
/// the same names, and a few placements. The modules with bars and the boss doors' take inputs, as the game's do.
/// </summary>
static class SyntheticDoors
{
    public const string Gate = "Obj_Zz_SwitchShutter", Large = "Obj_Zz_SwitchShutter_Large", Jabu = "Obj_Zz_SwitchShutter_Mouth", Hinged = "Obj_Zz_Door", LargeHinged = "Obj_Zz_Door_Large", Boss = "Obj_Zz_Door_Boss", Cell = "Obj_Zz_Door_Cell";

    public const string Lock = "Obj_DoorChainLock_A_01", BossLock = "Obj_DoorChainLock_A_02", Bars = "Obj_SwitchShutter_A_02";

    public static readonly IReadOnlyList<string> Actors = [Gate, Large, Jabu, Hinged, LargeHinged, Boss, Cell];

    /// <param name="dump">A folder <see cref="SyntheticDump.Write"/> made.</param>
    public static void Add(string dump)
    {
        Actor(Gate, DungeonDoors.GateClass, new(), new());
        Actor(Large, DungeonDoors.GateClass, new() { ["IsLargeType"] = true }, new());
        Actor(Jabu, DungeonDoors.GateClass, new() { ["IsLargeType"] = true }, new() { ["IsUseChainAS"] = false });
        Actor(Hinged, DungeonDoors.HingedClass, new(), new());
        Actor(LargeHinged, DungeonDoors.HingedClass, new() { ["IsLargeType"] = true, ["SideOffset"] = -1f }, new());
        Actor(Boss, DungeonDoors.GateClass, new() { ["IsLargeType"] = true }, new(), "Obj_SwitchShutter_A_04");
        Actor(Cell, DungeonDoors.GateClass, new(), new() { ["IsKeepOpen"] = true });

        // (those used by their names: all that is asked of them is whose pieces they have)
        Plain("DungeonSwitchShutterSet_3e0e", "ShutterLocator_Door_d34c", "PushAirWall_DoorFront_4270");
        Plain("DungeonSwitchShutterWithChainLockSet_ba9f", "ShutterLocator_Door_632b", "PushAirWall_DoorFront_7b80", "ChainLockLocator_Door_688b", "ChainLockLocator_Door_1cee");
        Plain("DungeonSwitchShutterLargeSet_4afd", "ShutterLocator_Door_02_8f79", "PushAirWall_DoorFront_6f53");
        Plain("DungeonSwitchShutterLargeWithChainLockSet_82bf", "ShutterLocator_Door_02_a157", "PushAirWall_DoorFront_c290", "ChainLockLocator_Door_1575", "ChainLockLocator_Door_ab62");
        Plain("DungeonDoorSingleSet_3701", "DoorLocator_Dungeon_a0de", "PushAirWall_DoorFront_edf1");
        Plain("DungeonDoorSingleSetLarge_bda0", "DoorLocator_Dungeon_02_c6fe", "PushAirWall_DoorFront_d449");
        Plain("DungeonDoorSingleWithChainLockSet_de9c", "DoorLocator_Dungeon_2733", "ChainLockLocator_Door_48e3", "ChainLockLocator_Door_d579", "PushAirWall_DoorFront_f87c");
        Plain("DungeonDoorSingleWithChainLockSetLarge_f25d", "DoorLocator_Dungeon_02_9210", "ChainLockLocator_Door_2acc", "ChainLockLocator_Door_a31b", "PushAirWall_DoorFront_fc70");

        Barred("DungeonSwitchShutterWithLockSet_3b94", "ShutterLocator_Door_fb86", "PushAirWall_DoorFront_6427", "ShutterLocator_Lattice_ff7d", "ShutterLocator_Lattice_4b8b");
        Barred("DungeonSwitchShutterLargeWithLockSet_5539", "ShutterLocator_Door_02_ba6d", "PushAirWall_DoorFront_7fb9", "ShutterLocator_Lattice_9be3", "ShutterLocator_Lattice_abc3");
        Both("DungeonSwitchShutterWithChainAndLockSet_edc1", "ShutterLocator_Door_32ba", "PushAirWall_DoorFront_b749", "ChainLockLocator_Door_30ef", "ShutterLocator_Lattice_2f1b");
        Both("DungeonSwitchShutterLargeWithChainLockSet_WithLockSet_3b76", "ShutterLocator_Door_02_e49e", "PushAirWall_DoorFront_c30f", "ChainLockLocator_Door_72c1", "ShutterLocator_Lattice_97e4");
        Write("DungeonSwitchShutterBossWithChainLockSet_15e6", $"""
            chain DoorChainLock @ChainLockLocator_BossDoor_fabe Logic_Delete=in.DeleteChain OpenKey=door.OpenKey
            door SwitchShutter @ShutterLocator_BossDoor_362a DoSendAttention=ready.True LockMinusZ=false LockPlusZ=in.LockPlusZ OpenKey=asked.True
            asked OperateANDPulse BoolMulti=chain.ReceiveDoAttention UpdateOnce=false
            ready OperateAND BoolMulti=noattention.Bool,nochain.True UpdateOnce=false
            noattention OperateInvertBool Bool=in.DisableAttention
            nochain OperateOR BoolMulti=in.IsNotChain,chain.Dead UpdateOnce=false
            {Side("ChainLockLocator_BossLattice_6223", "+", "PlusZ", "in.InvalidLattice")}
            """);
        Write("DungeonSwitchShutterBossSet_1ee4", $"""
            door SwitchShutter @ShutterLocator_BossDoor_881e DoSendAttention=attention.Bool LockMinusZ=false LockPlusZ=in.LockPlusZ OpenKey=false
            attention OperateInvertBool Bool=in.IsLockShutter
            {Side("ChainLockLocator_BossLattice_f3c1", "+", "PlusZ", "false")}
            """);

        void Plain(string name, string door, params string[] pieces) => Write(name, string.Join('\n', [$"door SwitchShutter @{door} LockMinusZ=false LockPlusZ=false", .. pieces.Select((piece, i) => $"p{i} PushAirWall_DoorFront @{piece} BootUpPlusZ=door.IsPushPlusZ")]));

        void Barred(string name, string door, string wall, string behind, string front) => Write(name, $"""
            door SwitchShutter @{door} DoSendAttention=attention.Bool LockMinusZ=in.LockMinusZ LockPlusZ=in.LockPlusZ OpenKey=false
            {Side(behind, "+", "PlusZ", "in.InvalidLatticePlusZ")}
            {Side(front, "-", "MinusZ", "in.InvalidLatticeMinusZ")}
            later HoldGeneralDelayBool DelayBoolValue=2 Bool=open+.True Frame=6
            wall PushAirWall_DoorFront @{wall} BootUpMinusZ=door.IsPushMinusZ BootUpPlusZ=door.IsPushPlusZ
            attention OperateInvertBool Bool=in.DisableAttention
            """);

        void Both(string name, string door, string wall, string chain, string bars) => Write(name, $"""
            door SwitchShutter @{door} DoSendAttention=chain.Dead LockMinusZ=in.LockMinusZ LockPlusZ=false OpenKey=asked.True
            {Side(bars, "-", "MinusZ", "in.InvalidLatticeMinusZ")}
            chain DoorChainLock @{chain} Logic_Delete=false OpenKey=door.OpenKey
            asked OperateANDPulse BoolMulti=chain.ReceiveDoAttention UpdateOnce=false
            wall PushAirWall_DoorFront @{wall} BootUpMinusZ=door.IsPushMinusZ BootUpPlusZ=door.IsPushPlusZ
            """);

        // (the bars of one side, as the game has them: each asks what the door was told and what the door itself says)
        static string Side(string bars, string mark, string side, string gone) => $"""
            bars{mark} Shutter @{bars} IsDisableBlend=still{mark}.True Logic_Delete={gone} Open=open{mark}.True
            told{mark} OperateInvertBool Bool=in.Lock{side}
            says{mark} OperateInvertBool Bool=door.Lock{side}
            open{mark} OperateOR BoolMulti=told{mark}.Bool,says{mark}.Bool UpdateOnce=false
            still{mark} OperateAND BoolMulti=in.Lock{side},says{mark}.Bool UpdateOnce=false
            """;

        void Actor(string actor, string logic, Dictionary<string, object?> door, Dictionary<string, object?> own, string? parent = null)
        {
            const string table = "GameParameter/GameParameterTable/Zz.engine__actor__GameParameterTable.bgyml";
            var files = new Dictionary<string, byte[]>
            {
                [$"Actor/{actor}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
                {
                    ["$parent"] = $"Work/Actor/{parent ?? "Zz_Base"}.engine__actor__ActorParam.gyml",
                    ["Components"] = new Dictionary<string, object?> { ["ActorLogicNodeRef"] = $"Work/Logic/NodeDefinition/Node/{logic}.aidefn", ["GameParameterTableRef"] = "?" + table },
                }),
                [$"Actor/{parent ?? "Zz_Base"}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["Components"] = new Dictionary<string, object?>() }),
                [table] = BymlWriter.Dump(new Dictionary<string, object?> { ["Components"] = new Dictionary<string, object?> { ["DoorBaseParam"] = "?GameParameter/Zz_Door.bgyml", ["DungeonDoorParam"] = "?GameParameter/Zz_Own.bgyml" } }),
                ["GameParameter/Zz_Door.bgyml"] = BymlWriter.Dump(door), ["GameParameter/Zz_Own.bgyml"] = BymlWriter.Dump(own),
            };
            SyntheticSwitches.Put(dump, $"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(files)));
        }

        // A line a node: its name here, its class, its piece after @, its inputs. What it takes "in." is an input of the module, which is a
        // node of its own in the game's files too (kind 104, which the writer does not make).
        void Write(string name, string text)
        {
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line => line.Split(' ')).ToList();
            var given = lines.SelectMany(line => line.Skip(2)).SelectMany(word => word[(word.IndexOf('=') + 1)..].Split(',')).Where(value => value.StartsWith("in.", StringComparison.Ordinal)).Select(value => value[3..]).Distinct().ToList();
            var nodes = lines.Select(line => new LogicNode(Class(line[1]), [.. line.Skip(2).Where(word => word[0] == '@').Select(word => ("InstanceName", word[1..]))],
                [.. line.Skip(2).Where(word => word[0] != '@').Select(word => Input(word.Split('=')))], Outputs(line[1]))).Concat(given.Select(input => new LogicNode("In", [("Name", input)], [], ["Bool"]))).ToList();
            byte[] data = LogicModuleWriter.Write(name + ".logic.module", nodes);
            for (int i = lines.Count; i < nodes.Count; i++) BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x74 + 0x3C * i), 104);
            SyntheticSwitches.Put(dump, $"Logic/{name}.logic.module.ainb", data);

            LogicInput Input(string[] word)
            {
                if (word[1] is "true" or "false") return new(word[0], word[1] == "true");
                if (int.TryParse(word[1], out int number)) return new(word[0], number) { Told = true };
                var from = word[1].Split(',').Select(source => source.Split('.')).Select(source => source[0] == "in" ? (lines.Count + given.IndexOf(source[1]), 0)
                    : (lines.FindIndex(line => line[0] == source[0]), Array.IndexOf(Outputs(lines.Find(line => line[0] == source[0])![1]), source[1]))).ToArray();
                return from.Length > 1 ? new(word[0], false) { Sources = from } : new(word[0], false, from[0].Item1, from[0].Item2);
            }
        }
    }

    static string Class(string word) => word.StartsWith("Operate", StringComparison.Ordinal) || word.StartsWith("Hold", StringComparison.Ordinal) ? word : "ActorLogic" + word;

    static string[] Outputs(string word) => word switch
    {
        "SwitchShutter" => ["Dead", "IsPushMinusZ", "IsPushPlusZ", "LockMinusZ", "LockPlusZ", "Logic_Alive", "OpenKey"], "DoorChainLock" => ["Dead", "Logic_Alive", "OpenKey", "ReceiveDoAttention"],
        "OperateOR" or "OperateAND" or "OperateANDPulse" => ["False", "True"], "OperateInvertBool" or "HoldGeneralDelayBool" => ["Bool"], _ => ["Dead", "Logic_Alive"],
    };
}
