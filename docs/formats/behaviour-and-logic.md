# Behaviour and logic

### Behaviour and logic files

All 5,036 distinct AINB files, loose and packed, are version `0x408`, as Longshot's behaviour tree reference says.
Forge reads them (read only: `Forge.Import/Events/AinbReader.cs`, `AinbFile`), by the layout in Longshot's `docs/dev/reference/behaviour-trees.md`.
It writes only [small logic modules](#a-logic-module-written-from-nothing).

Read in the `modding-with-editor` dump: the loose files and every AINB in `Pack/Actor/*` read with 0 refused (9,016 files, 548,629 nodes, 411,978 of them classes of the game's code); the rest of the 11,707 are in `Pack/AI.Global.Product.111.pack.zs`.
Node kinds seen: 0 (a class, named), 1 selector by number, 2 sequence, 3 simultaneous, 4 selector by decimal, 5 by text, 6 random, 7 by yes or no, 10, 20 (expression), 100 to 105, 200 to 205, 300 and 500 (500 is the most common built-in after 0 to 7 and holds children; it has a `ChildStateSyncPolicy`).
The names of kinds other than 0 to 7 are not known; Forge shows them as "Built-in N".

What an actor's logic is made of (read from `Npc_Kokiri_012_Child`; the same shape for other actors): the actor's `ActorParam` chain (`$parent`) names a `BSARef` component whose file lists the actor's trees: `ActionSlotMainAin` (for people `NpcCommon.action.root`: commands Wait, Walk, Sleep, Run, Turn, AIScheduleBehavior and so on), `ActionSlotSPAin` (special actions: Talk, Call, Dislike...), `BrainAinPath`, `UtilityAinPath` and more.
Trees are named `Work/AI/Root/<name>.ain` and are `AI/<name>.ainb` in the actor's pack, else in `Pack/AI.Global.Product.111.pack.zs`.
The pack also carries the actor's own trees: an **event tree** (`AI/NpcKokiri.event.root.ainb`, 218 commands named after the event flow actions such as `EventOpenShopBuyScreen`; each command's nodes do what a flow's step asks for), modules (`*.module.ainb`) and action sequences (`*.actionseq.root.ainb`).
**A changed tree crashed the game when given as a copy** (2026-12-02): Longshot's `changeActor` with `tree()` on `Npc_Kokiri_001_Shop_Child`'s event tree (a copy renamed `Mc43bd72e_...`, an `EventPerformer` component pointing at `Work/AI/Root/Mc43bd72e_....event.root.ain`, with the game's own value being `Work/AI/Root/Event/NpcKokiri.event.root.ain`) crashed the game (`0xc0000005`, a write to `0x100000000000`, in `BaseProcCreateAndDeleteThread`) in three runs, though the tree differed from the game's by one value byte and the renamed header.
Unproven causes, both in Longshot's content stage: the `Event/` folder dropped from the reference, and no resource size table entry for the new pack members.
Forge now changes a constant **in place** instead: it writes the game's own tree file with only the value's bytes changed, as a pack member by path.

A node's class name reads as what it does (`OneShotSetNonStructGameDataBool`, `ExecuteWaitShopBuyScreenInput`), and the game data a node names (a flag, a number) is a string input or constant: `Shop_IsUpdatableStockNumDisplay`, `Shop_SelectItemIndex` and others were read from that event tree.

## A logic module written from nothing

Worked out on 2026-12-24 from the dump's `Logic/*.logic.module.ainb` files.
`LogicModuleWriter` rebuilt the game's `GoronCity_Child_Prefab_7ebf` (a flag that asks for an event) with the same 1,600 bytes, but for the three nodes' random IDs and the file's hash at +0x48C, whose source is not known; the writer fills in the MurmurHash3 of the module's name.
Longshot 1759's own strict AINB reader takes a module Forge wrote and writes it back unchanged.
**In the game** (owner, 2026-12-24, nightly-1759): in a group added to `KokiriForest_Child_Static`, it started its event each time the flag went on.
It writes nodes with plain inputs only: no blackboard, commands or attachments.

**Three rules a module needs once a node has several sources** (found on 2026-12-31: a gate that waited for two actors stopped the module until they held):

- **+0x1C of a node's record** is the number of sources of its inputs that take several (`BoolMulti` of `OperateAND`), over all of them.
  With 0 the game makes no room for them and stops at that node.
  The input itself has -100 less the place of its first source in the file's list of sources (+0x38 of the header) where a fed one has its source node, and their number where that has the output.
- **An output that another node takes** has the mark 0x80000000 on its name's offset.
  It is not a property of the class, as was thought here at first.
- **The nodes to ask first** (+0x24 and +0x26 of the record) are one for each value taken: a node that feeds two inputs is there twice.
  `OperateAND` has an entry for each of its sources; its link in the body names the first alone (so in 2,157 of about 2,850 in the game).

A constant has the flag 0x01800000 when it is what the class has by itself, and 0x00800000 when this node says it.
Checked by writing the game's modules again from what was read of them: of the 515 with only what the writer knows, 197 came out byte for byte, but for the hash at +0x48C and the nodes' random IDs; why the others differ was not looked into further.

- A map's `AiGroups` entry names a module as `Logic/Module/<name without its last _xxxx>/<name>.logic.module.ain`; the file is `Logic/<name>.logic.module.ainb`, not compressed.
  `References` ties a node's `InstanceName` to a placement by `Id`.
- **A flag that asks for an event** is two nodes: `HoldGameDataGetBoolSimple` (inputs `GameDataArrayIndex` -1 and `GameDataNameBool`; output `Bool`) feeds `EventRequestTrigger` of `ActorLogicEventRequestActor`, whose `InstanceName` is the placed `EventRequestActor`.
  That placement's `Dynamic/RequestEventName` is the event's row.
- Layout: a 0x74-byte header, node records of 0x3C bytes, a 0x38-byte blackboard header (empty), a body for each node (0xA4 bytes and its links), then the constants, inputs and outputs by type (int, bool, float, text, vector, pointer), the nodes to ask first, the small tables, and the texts.

## Which class an actor has

Counted on 2026-12-31 over the whole dump (1,815 modules, 8,373 actor packs, 3,803 groups).

A module's node for an actor has a class such as `ActorLogicShutter`, and the actor's own files name it: `ActorLogicNodeRef` in the `Components` of its `ActorParam`, or of a `$parent` of that, is `Work/Logic/NodeDefinition/Node/<class>.aidefn`.
8,286 packs name one of 214 classes; 87 name none.
Of 10,459 members of the game's groups 10,457 stand in their module as that class (not `ForbidMovableBoxAccessAreaBox` and `Obj_GanonCastle_Bridge_A_01`).
7,268 actors are of the plain `ActorLogicSimpleActor`: `Logic_Create`, `Logic_Delete` and `RespawnTrigger` go in, `Dead` and `Logic_Alive` come out.

Every class has the same inputs and outputs, in the same order, wherever it stands, so the modules of a dump say what a class takes and gives, and what each input is by itself.
The definitions (`.aidefn`) are not in the dump.
Forge reads the modules once, in the background, the first time the Inspector needs them (`ActorLogic`; about a quarter of a second).
208 classes are in some module; 9 have a pointer or a vector, which Forge does not write.

## What a switch gives and a door takes

What the game's modules take from a class and feed to it, and the use Forge makes of it (`SwitchUses`).
"Seen" is played in a mod (2026-12-31); all else is Preview.

| Class, after `ActorLogic` | Actors | On | Fed by its own flag as the map loads | |
| --- | --- | --- | --- | --- |
| `BootUpActorIsFirstOn` | 4 | `OnState` | `BootUp` | Floor switches. Seen |
| `BootUpActorIsFirstOnEventTrigger` | 4 | `OnState` | `BootUp` | |
| `BootUpForceControlActor` | 11 | `OnState` | `BootUp`, `ForceControl` | Crystals, eyes. Seen |
| `BootUpForceControlIsFirstOn` | 1 | `OnState` | `BootUp`, `ForceControl` | For the hammer |
| `EyeSwitchSilver` | 2 | `isHit` | `BootUp` | |
| `SolarSwitch` | 3 | `isLightMax` | `isCleared` | |
| `BootUpAndForceTrunOffControlActor` | 1 | `OnState`, off with `OffState` | | Timed, by the placement's `CountTime`. Seen |
| `StepSwitchSteppingOn` | 5 | `OnState`, off with `OffState` | | To stand on |
| `BurnControlActor` | 29 of 55 | `Burning` | `Burn`, `ForceControl` | Torches; both true from the start for one that is lit. Seen |
| `TreasureBox` | 10 | `OpenState` | | Seen as what appears |
| `EnemyCounter` | 5 | `AllDestroyed` | `Finish` | `MaxNum` is the number of links. Seen |
| `DeathProcComplete`, `RedIce`, `Spiderweb` | 24, 7, 3 | `Dead` | | Come back with the map |
| Classes of 319 `Enemy_*` | 319 | `Dead` | | Come back with the map. One kind seen |
| `SimpleActor` | 16 that break | `Dead` | | Those whose `Dead` a module of the game takes |

| Class | Actors | Fed when all it waits for is on |
| --- | --- | --- |
| `Shutter`, `GanonCastleShutter`, `JabuJabuHole` | 17, 1, 1 | `Open`. `Obj_SwitchShutter_A_02` seen |
| `GateDoor` | 13 | `isOpen` |
| `TreasureBox` | 10 | `Logic_Create` and `isSpawnAct`. Seen |
| The 72 classes whose `Logic_Create` a module of the game feeds, but the switches and doors above | about 7,000 | `Logic_Create` |

The doors of dungeons (`SwitchShutter`, `DungeonDoor`) have [rows of their own](../features/switches-and-doors.md#doors-of-dungeons) and [modules of several actors](dungeon-doors.md).
Not offered: doors of houses and shops (`RestrictedDoorInOutSeparateCondition`), a door's lock by itself (`DoorChainLock`), `AreaActor`, `MovableBox`, `RupeeCounter`, walls of fire, and those whose inputs are not clear from the modules (`SwitchStepForRuto`, `LightSwitch`, `TrapTreasureBox`, `OnOffActor`, `OnOffActorGetState`, `BootUpActor`).
Nor is an enemy whose class has an input that every module of the game feeds, as its value without that is not known: some bosses, Guays, Moblins and Poes.

**A tied actor's module** has the actor and flags, never a second actor (but a door of a dungeon's, which has its own pieces):

- `HoldGameDataGetBoolSimple` for each flag asked (inputs `GameDataArrayIndex` -1 and `GameDataNameBool`; output `Bool`).
- `OperateAND` where there are several (`BoolMulti`, `UpdateOnce`; outputs `False` and `True`, so what waits takes the second).
- The actor's node, whose `InstanceName` is the `Id` of its placement in the group.
- `TriggerGameDataSetBoolTrue`, or `TriggerGameDataSetBoolFalse` for what turns it off, with `IsDrive` fed by the actor's output.

A switch whose flag resets on load is not fed by it: as its map loads, the flag may still have the value from before the load, and the switch would come up pressed and turn it on again.
It therefore stands up again when Link comes back to its map, though its flag is still on.
