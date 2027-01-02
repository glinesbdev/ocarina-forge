# Doors of dungeons

How the game builds a door of a dungeon, read from every such door of its maps and from the logic modules they name (`v3.2.0`, 2026-12-31).
What Forge makes of it for an author: [switches and doors](../features/switches-and-doors.md#doors-of-dungeons).

A door of a dungeon is one actor of the logic class `ActorLogicSwitchShutter` (a gate that slides up) or `ActorLogicDungeonDoor` (a door on hinges).
Everything about it that locks or bars it is another placement beside it.
The door links to each of them (`Links`, `Gyaml` and `Name` `Reference`).
One logic group (`AiGroups`) names the door and those of them that have logic, by the names the group's module has for them, and the two lists `FarDeleteGroups` and `SimultaneousGroups` hold them too.

## Which kind a door is

Told from the actor's own files (`DungeonDoors.Of`):

| Kind | How it is told | Actors |
| --- | --- | --- |
| Gate | The class of a gate, and none of what is below | the Well's, the Ice Cavern's, those of the Shadow, Water and Forest Temple, `Obj_InsideGanonCastle_SwitchShutter_A_01` and `_A_02` |
| Large gate | `DoorBaseParam` has `IsLargeType` | Dodongo's Cavern, `Obj_SpiritTemple_SwitchShutter_A_01` and `_A_05`, `Obj_InsideGanonCastle_SwitchShutter_A_04` and `_A_05` |
| Jabu-Jabu's gate | `DungeonDoorParam` has `IsUseChainAS` false: it has no way of opening a chained one | `Obj_InsideJabu_Jabu_SwitchShutter_A_01` |
| Boss door | Its actor builds on `Obj_SwitchShutter_A_04` | one or two a temple |
| Door on hinges | The class `ActorLogicDungeonDoor` | the Forest and Shadow Temple's |
| Large door on hinges | The same with `IsLargeType` | the Fire Temple's |
| Door of a cell | `DungeonDoorParam` has `IsKeepOpen` | `Obj_Gerudo_SwitchShutter_A_03`, `_A_05`, `_A_06`: opened in scenes of their own |

## The pieces

Places are in the door's own axes: **+z is behind the door**, where Link goes through to, and he comes from -z.
"Round" is half a turn from the door.

| Door | Module | Pieces beside it |
| --- | --- | --- |
| Gate | `DungeonSwitchShutterSet_3e0e` | the air wall |
| Gate with bars | `DungeonSwitchShutterWithLockSet_3b94` | the air wall; bars `Obj_SwitchShutter_A_02` at z 0.44 and, round, at -0.44; `CameraPlusZ` at 2 and `CameraMinusZ` at -2 |
| Gate, small key | `DungeonSwitchShutterWithChainLockSet_ba9f` | the air wall; two locks `Obj_DoorChainLock_A_01` at the door, one of them round |
| Gate, small key and bars | `DungeonSwitchShutterWithChainAndLockSet_edc1` | the air wall; one lock, unturned (on the side behind); bars, round, at -0.35; `CameraMinusZ`, `CameraPosMinusZ` at -2 |
| Large gate | `DungeonSwitchShutterLargeSet_4afd`, `...LargeWithLockSet_5539`, `...LargeWithChainLockSet_82bf`, `...LargeWithChainLockSet_WithLockSet_3b76` | the same with bars `Obj_SwitchShutter_A_06` at 0.35 and locks `Obj_SpiritTemple_DoorChainLock_A_01` |
| Jabu-Jabu's gate | the gate's | the same with bars `Obj_InsideJabu_Jabu_SwitchShutter_A_02` at 0.35, all of it about 2 lower; no lock |
| Door on hinges | `DungeonDoorSingleSet_3701`, `DungeonDoorSingleWithChainLockSet_de9c` | all at x -0.725, as the door's own point is its hinge; locks `Obj_DoorChainLock_A_01` at z 0.1 and, round, at -0.1 |
| Large door on hinges | `DungeonDoorSingleSetLarge_bda0`, `DungeonDoorSingleWithChainLockSetLarge_f25d` | all at x -1; locks `Obj_DoorChainLock_A_04` at -0.15 and, round, at 0.15 |
| Boss door | `DungeonSwitchShutterBossWithChainLockSet_15e6`, without a lock `DungeonSwitchShutterBossSet_1ee4` | lock `Obj_DoorChainLock_A_02`, round; bars `Obj_SwitchShutter_A_06` at 0.35; `CameraPlusZ` at 2 |

- The air wall is `PushAirWall_DoorFront`, which pushes Link through once the door is up.
- The camera's places are `DestinationAnchor`s with a `Name`; they are linked and have no logic.
- The Fire Temple's boss door has a lock and bars of its own (`Dm_Obj_DoorChainLock_A_01`, `Obj_FireTemple_SwitchShutter_A_03`).
- A door on hinges has the `Name` `DungeonDoor`, a locked gate `SwitchShutterWithChainLock`.
  Doors on hinges, boss doors and Jabu-Jabu's name the events that open them in `Dynamic` (`NomralEvent`, so written, `ShutterEvent`, `OpenChainEvent`, `OpenChainShutterEvent`).
- At some doors of the game `Obj_Door_Hinge_A_01` stands at the hinge: it is only looked at, and Forge adds none.

## Bars

The modules with bars take their say from the group's map: a module of the map feeds them.

| Input | What it does |
| --- | --- |
| `LockPlusZ`, `LockMinusZ` | The bars behind, or in front, are down, and Link cannot go through from that side. The game feeds them NOT of a flag, such as that of a beaten boss or an enemy counter |
| `InvalidLatticePlusZ`, `InvalidLatticeMinusZ`, `InvalidLattice` | The bars of that side are not there |
| `IsDisableShutterBlend`, `IsRemoveSlider` | The bars are where they are to be at once |
| `DisableAttention`, `IsLockShutter` | The door does not ask for A |
| `DeleteChain`, `IsNotChain` | The boss door's lock is gone |

A group of a mod has no map's module above it to feed these.
So for a door with bars, and for a boss door without them, Forge writes the module anew (`DungeonDoorLogic`): the nodes of the game's module, read from the dump, with each input given its value.
`Lock...` is given NOT of the flag, or the `False` output of an `OperateAND` of several.
Bars that are not asked for are left out with their nodes.
All other doors name the game's module.

## Keys and what is remembered

- A lock takes a key of the [map's dungeon](new-maps.md): one without a dungeon counts none, so its locks never open.
- A lock opens from both sides.
- What was unlocked is kept in the save in the struct `IsChainLockDoorOpen`, a bool by the number of the door (not of the lock).
  The game writes it a few seconds after the door, once Link is through.
  A door a mod adds has none: [what a placement remembers](flags.md#what-a-placement-remembers).
- `FinalBattleField` is a dungeon that counts keys and has no map of its own; Forge calls it **Its own** ([new maps](../features/new-maps.md)).

## Seen in the game

The owner, 2026-12-31 and 2027-01-01, nightly-2083, with a mod made by hand, in a copy of the Ice Cavern with `FinalBattleField` for its dungeon:

- The Well's gate, the cave's own gate and the Forest Temple's door on hinges, each locked with a small key, and the Forest Temple's boss door with the boss key: each took its key and opened, for young and for grown-up Link, from both sides.
- They, their locks and the boss door's bars stood in the static file with no row in the map's [baked collision](collision-edits.md), and were there all the same.
  The warning of the export leaves out these actors (`SwitchUses.WorksBare`) and names the others.
- After a save and a load they stood unlocked.
- Once Link was through the boss door its bars came down behind him and stayed: the game's module, named as it is, has nothing that feeds `LockPlusZ`.

The owner, 2027-01-01, nightly-2083, with ten doors made by Forge in a copy of the Ice Cavern of its own making:

- The written modules of a gate with bars in front, a gate with bars behind, a gate with a lock and bars, a boss door without bars and one with them: the bars were down until their flag was on, and then went up.
- `LockPlusZ` from NOT of a flag works with a flag that an enemy counter turns on and with one of a floor switch.
- The boss door without bars stayed open behind Link, where the game's module had shut it.
- Each lock left one key fewer, and the door's record was written as Link came through.
- A door without a record of its own was locked again after a load.
- The Forest Temple's door brought as a piece of a building, with the building's module, took its key and kept its record.
- None of the doors and bars had a row in the map's baked collision, and none that was shut let Link through.

Not seen: what is not named here, such as the large gates, Jabu-Jabu's and the Fire Temple's boss door.
Those Forge makes are Preview.

Code: `DungeonDoors.cs` (kinds and pieces), `DungeonDoorLogic.cs` (the modules with bars), `DungeonDoorExport.cs`, `DungeonKeys.cs`; in the project `MapEdits.Doors.cs`, `PlacedDoor.cs`, `ActorInspectorDoors.cs`, `DoorView.cs`.
Tests: `DungeonDoorsTests.cs`, `DungeonKeysTests.cs`, `DoorsEditorTests.cs`.
