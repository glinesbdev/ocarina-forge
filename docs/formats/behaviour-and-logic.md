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

- A map's `AiGroups` entry names a module as `Logic/Module/<name without its last _xxxx>/<name>.logic.module.ain`; the file is `Logic/<name>.logic.module.ainb`, not compressed.
  `References` ties a node's `InstanceName` to a placement by `Id`.
- **A flag that asks for an event** is two nodes: `HoldGameDataGetBoolSimple` (inputs `GameDataArrayIndex` -1 and `GameDataNameBool`; output `Bool`) feeds `EventRequestTrigger` of `ActorLogicEventRequestActor`, whose `InstanceName` is the placed `EventRequestActor`.
  That placement's `Dynamic/RequestEventName` is the event's row.
- Layout: a 0x74-byte header, node records of 0x3C bytes, a 0x38-byte blackboard header (empty), a body for each node (0xA4 bytes and its links), then the constants, inputs and outputs by type (int, bool, float, text, vector, pointer), the nodes to ask first, the small tables, and the texts.
