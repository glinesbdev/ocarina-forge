# Grouping placements into buildings

Read on 2026-11-30 from the dump's 160 placement files (120,834 placements) and `RSDB` tables version 111, for [the prefab research](../research/prefab-library.md).

- No record keys beyond those [above](placements-and-rails.md#placement-files-parameters-links-and-rails) turned up, and none names a parent or a building.
  `Links` are on 3,741 placements; 11,340 entries are named `Reference`, then `EventProxyRequestLink` 386, `ForSale` 128, `Scaffold` 44, `BreakTarget` 43, `FloorOmen` 38, and rarer names.
- `AiGroups` (in 79 files) tie placements to a logic module, written `Logic/Module/<kind>/<kind>_<id>.logic.module.ain`; the file for `Common_LinkBedSet_dd50` is `Logic/Common_LinkBedSet_dd50.logic.module.ainb`.
  529 kinds, many named `..._Prefab` or `...Set`, such as `Common_LinkBedSet` (a bed and its event request).
  They group behaviour: Lon Lon's house box holds members of four groups and no group holds its furniture.
- `PhiveHeader.PlacementGroups` has 59 entries over all files.
  `IndoorAreaBox` has 35 placements in 3 map-ages only.
- `RSDB/ActorInfo` rows give `ModelAabbMin` and `ModelAabbMax` (`X`, `Y`, `Z`, model space) for 7,264 of 8,363 actors, with `FmdbName`, `ModelProjectName`, `AnimationResources`, `ELinkUserName`, and `SLinkUserName` where they apply.
  Lon Lon house `A_01`'s box matches the extent its collision shape parameters state.
- A building's shell can be several placements at one origin (`Land_LonLon_House_A_01`, `_A_02`, `Land_LonLon_Interior_A_26`).
  A model's box need not contain its origin: `House_A_01` spans x 2.2 to 16.9.
- A placement's `Rotate` needs all three angles (extrinsic XYZ): many turns about Y are written with X and Z near half turns, such as `(-3.142, -0.539, -3.142)` on Kakariko house `A_01`.
  Checked against the leaf boxes the game baked for 3,375 `Land_` meshes with an X or Z angle in six child maps: the centre of the `ActorInfo` box, placed with all angles, was off by 0.03 m (median), against 0.22 m with the Y angle only, and was closer for 2,269 against 54 (1,052 alike).
  That house: 0.03 m against 3.72 m.
- Placements inside those shells' boxes: 176 for the child Lon Lon house (138 drawn), of which 101 drawn non-shell pieces sit at the same relative place (to 0.25 m) as an adult.
  Kakariko house `A_01`: 95 (63 drawn), 55 the same.
  The boxes also catch neighbouring fences.
- A model box can stop short of what leans on it: ten barrels and sacks against the Lon Lon house's east wall stand up to 2.1 m outside the box of `House_A_01`.
- Some groups are one placement under a rule of its map, such as `RestrictedDoor_Single_Minigame_LonLonRanch_727f` on that house's adult door.
  The child door's `Dynamic` names an event of the ranch (`CheckEventNameIndoor`: `Minigame_FindOutCucco_CheckDoor`).
- Plants such as `Land_LonLon_Plant_A_01` have an `ActorInfo` row with no model box: their pack builds on `Foliage_Base`, with an empty `ModelInfo` and a `FoliageParam`.
- Bringing collision of such sets to another map with `BakedCollisionCopy` (not played): Lon Lon 104 of 115 into Hyrule Castle and 103 of 115 into Kokiri Forest; Kakariko `A_01` 30 of 38 into the castle and 32 of 38 into Kokiri Forest, its shell refused both times.
  Of 88 `Land_*House*` shell actors with baked collision, 68 went into the castle and 72 into Kokiri Forest.
  Refusals: `hknpCompoundShape`; an `hknpConvexShape` sharing data; no compound of the shape's layer in the destination tile; a shape type the destination file does not describe.

## Adding a logic group

Worked out on 2026-11-30 for [prefabs](../features/prefabs.md#prefabs), from the v3.2.0 dump and Longshot's sources and docs at `e58f22d68`.

- Over every map's two placement files, `AiGroups` were in static files only.
  13,709 references named a placement of the group's own file, none one of the dynamic file, and 1,125 named no placement: all of those are logic sub-modules (below).
  80 of the 159 files read, dynamic ones among those seen, have no `AiGroups` key.
  A group's keys are `Hash`, `Logic`, and `References`, and sometimes `InstanceName`, `Blackboards`, and `Dynamic`; a reference has `Id`, `Path`, and `Reference`, sometimes also `InstanceName` and `Logic`.
- `Links`: all 12,176 entries had exactly `Dst`, `Gyaml`, `Name`, and `Src`, and none led to another file.
- Placement hashes use all 64 bits: 60,659 of 120,834 have the top bit set.
- Longshot has no patch kind for groups.
  An `ops` patch of the map's file can `add` to `AiGroups/-`, but a later `set` cannot find the new item, since another mod may append too.
  So every value must get its type from the JSON: Longshot makes a whole number an int, an int64 past that, and a uint64 only past the int64 range (`patch/apply.rs`, `infer`).
  Forge therefore gives a prefab's placements and groups hashes with bits 62 and 63 set, and leaves out a group holding a value that would change type.
- A placements `set` with `link` replaces the placement's link to another placement of the same actor, so a new placement's `Links` are written whole in its `add`, with `set` ops naming `uint64` after it.
- **Checked** on 2026-11-30, not in the game: an export of the child Lon Lon house (130 parts) into Hyrule Castle was applied to the dump's two castle files with Longshot's own patch reader and applier.
  Every op applied.
  In the written files each new placement's `Dynamic`, `Presence`, links, and `Phive` had the source's types, `Dynamic` and `Presence` its values, every link led to its new target in the same file, and the added bed group had the types of the game's own.
- **In the game** (owner, 2026-11-30): the child Lon Lon house with its indoor areas, placed in Hyrule Castle (135 parts, 5 links, the bed group, one story condition, as the exported mod holds them).
  The owner reported that everything worked, collision, the doors, and sleeping in the bed among it.
  So a group appended this way did no harm and the bed's event ran in another map; whether it needs the group, or the links alone would do, was not tried.

## Sub-modules, and what runs a boss room

Read on 2026-11-30 from the `modding-with-editor` dump, after a boss room placed as a prefab did nothing in another map.

- A group's reference can be another **logic module**, not a placement: `Id` is `AiGroup`, with `InstanceName`, `Logic`, `Path`, and a `Reference` that names no placement.
  All 1,125 references over the 80 maps that named no placement are these, and 641 of 3,803 groups hold some.
  Their `Reference` numbers are all different, and none appears anywhere else in its map's file; the two Phantom Ganon rooms give the same module different numbers.
  Some are below 2^63.
  Forge therefore gives each a new number with bits 62 and 63 set, after which every group's values keep their types when appended by a patch.
- `SimultaneousGroups` and `FarDeleteGroups` (lists of lists of uint64) go with groups: of the groups with two or more placements, all 604 with sub-modules, all 1,612 others not named `Common_`, and 163 of 164 `Common_` ones had every placement in one `SimultaneousGroups` list.
  What the engine does with a placement left out of them was not tried.
  A prefab export appends the game's lists with the new hashes: each whose every member was placed, and, of one holding an added group's members, those placed.
- **No placement is in two groups** (counted on 2026-12-31 over all 167 `Banc` files, 3,803 groups).
  So Forge ties no switch or gate that a group of the game's holds.
- **Enemy counters** (`Obj_EnemyCounter_*`, 71 placed): each has links named `Reference` to one to nine enemies, but for one with none.
  70 of them are in one group, one `SimultaneousGroups` list and one `FarDeleteGroups` list together with all their enemies.
  A counter of [switches and doors](../features/switches-and-doors.md) gets the two lists with its enemies, but its group holds the counter alone: the enemies are in no group, or each in its own if it turns on a flag itself.
  The second was seen in the game (2026-12-31); the first is Preview.
- `Logic` ending `.logic.root.ain` is a root logic: 43 such groups in 28 maps, 8 of them with more than one.
  `HyruleField_Child` has none.
- The Phantom Ganon room (`Land_ForestTemple_Room_A_22`) is in two maps.
  `Banc/ForestTemple/ForestTemple` runs it with `ForestTemple_Level_Room_22_Prefab_c724` (22 placements, 4 sub-modules, among them the boss's and `Gimmick_Warp_FromDungeon_061c`).
  Names in its `.ainb` include the challenge `SageOfForest` step `Step07`, the flags `SageOfForest_IsAfter_Step07_Exp` and `Step08_Exp`, `Create_Phantom`, and `Create_WarpPrefab`.
  `Banc/DreamWorld/PhantomGanonStage`, the boss challenge copy, runs it with the root logic `PhantomGanonStage_b112`, whose names include the flags `DreamWorld_BossAppear` and `DreamWorld_CreateWarp` (both bool, default false, `SaveFileIndex` -1).
  The node graphs were not decoded; only the names were read.
- The warp pad `Obj_WarpPoint_A_01` is a group member.
  Beside it the group has an `Area` and an `EventRequestActor` asking for `ForestTemple_SageOfForest_EscapeFromTemple`, linked to the `DestinationAnchor` named `center`.
  The boss has `Dynamic` `IsIntendedForEventAppear`, and a second request actor asks for `ForestTemple_SageOfForest_PhantomGanonAppearance`.
  No placement of either room has a `Presence`.
- Read on 2026-11-30 over the 160 placement files of the `modding-with-editor` dump's 80 maps: all 37 placements with `Dynamic` `IsIntendedForEventAppear` true are members of a logic group of their file.
  They are both placements of 13 `Enemy_DungeonBoss_` actors, Bongo Bongo's hands among them (`Gohma` and `Twinrova` do not have the flag), of `Enemy_MiddleBoss_BigOcto`, `Enemy_Poe_Flat`, and `Enemy_Poe_Sharp`, 4 of 6 of `Enemy_MiddleBoss_Lizalfos`, and 1 of 6 of `Enemy_Wolfos_White`.
  Of the 7,457 actors the files place, 236 are placed more than once and never without `Links`, among them Phantom Ganon and Ganondorf but also `Obj_Plant_Grass_A_01` and `Obj_GossipStone_A_01`, so a link the game always gives does not show that an actor needs it.
  3 of the 3,803 groups name no placement.
  A Forge export warns about both lacks.
- Anchors there carry a placement `Name` (`center`, `StartPos_SageOfForest`, `AppearAnchor_00` to `05`, `Performer`), and the two performer horses and two of the temple group's areas stand outside the room's box.
  The performers follow rails.
- **In the game** (owner, 2026-11-30): 41 parts of the challenge room placed in Hyrule Field without any group worked as scenery; the boss did not appear and the warp pad did not take the player out.
- Every placement of `Enemy_DungeonBoss_PhantomGanon` and of `Enemy_DungeonBoss_Ganondorf` (their temple or castle map and their `DreamWorld` copy) has `Dynamic` `IsIntendedForEventAppear` true.
  A new actor from the asset library has no `Dynamic` and no links.
  **In the game** (owner, 2026-11-30): placed that way in Hyrule Field, Ganondorf worked and Phantom Ganon did not.
- Fado (`Npc_Kokiri_Fado_Child`) has one placement, in `KokiriForest_Child_Static`, with 11 `Reference` links: an `AnchorAction1` at his own place, and ten `DestinationAnchor`s named `Fado_CameraPan_DekuTree` (`_01`, `_02`, `_Pos`, `_Pos2`, `_Pos3`), `Fado_CameraPan_LostWood` (two of that name) and `Fado_CameraPan_Tunnel` (`_Pos`), which his flow `Npc_Kokiri_Fado_Child.bfevfl` names.
  Malon's and `Npc_Hylia_006_Child`'s placements link only to unnamed anchors (`AnchorAction1` to `3`, `AnchorSleep`, `AnchorGoBackHome`) and to other placements.
  His talk event rows (`EventSetting` `Npc_Kokiri_Fado_Child_D_T`) and AI schedule name no map or anchor.
  **In the game** (owner, 2026-12-21, nightly-1759): placed bare in a new map he was never offered for a talk (no prompt), with or without an own mesh, while Malon, `Npc_Hylia_006_Child` and other bare characters beside him talked; in Kokiri Forest, with his links and an own mesh, he talked.
  Forge then brought his named anchors (`NewPlacements.NamedAnchors`), and in the game he still could not be talked to, nor targeted by Navi (owner, 2026-12-21).
  **What he lacks is a flag**: each of his attention clients (`Attention/ClientParam/Npc_Kokiri_Fado_Child_Talk`, `_LockOn`, `_LockOn_NoAction`) is its `$parent`, the shared `NpcStandard_*` (in `ResidentCommon.pack`, five checks), with a sixth check, `CheckType` 4204288117, a `CheckGameData` needing `KokiriForest_Npc_Kokiri_Fado_Child_AttentionFlag` (a Bool of the game's list, `IsTrimGameDataPath` true).
  Only the logic module `Logic/KokiriForest_Child_Level_All_02_6834.logic.module.ainb` sets it: an `ActorLogicAreaActor` on `Area_0133` (`KokiriForest_Child_Static`, an `Area` of scale 2 at -24.25, 117.08, -9.55, beside Fado at -23.57, 116.16, -9.57; its `AiGroups` entry references only that area) holds a `SensorHitInfo` of the player and sets the flag true on a hit, false on none.
  Malon's clients check `Npc_Hylia_Malon_Child_NotAttentionEria` with `IsReverseCondition` true, so an unset flag lets her be talked to anywhere.
  Kokiri 008 (`Npc_Kokiri_008_Child_AttentionFlag`, all three clients) and 011 (`KokiriForest_Npc_Kokiri_011_Child_AttentionFlag`, its LockOn) are gated the same way.
  Forge now points such clients at their parents when it places the character away from its own map (`AttentionFlags`); seen in the game (owner, 2026-12-22, nightly-1759): Fado in a new map, with an own mesh, was targeted and talked.
- Both Phantom Ganon placements have the same 11 `Reference` links, to placements named `BattleBasePos` and `EndPos_SageOfForest` (anchors), `StartPos_SageOfForest`, `Performer`, `ImitationPerformer`, and `AppearAnchor_00` to `05` (paintings, `Dynamic` `PhantomGanonAppearPointActor_ID` 0 to 5).
  The temple's `Performer` links to a horse placement (`Enemy_GhostPicturePerformer_PhantomGanonHorse`) and follows a rail; the imitation follows its own.
  The boss's own horse is no placement: its `ActorHolderParam` holds an `Enemy_PhantomGanonHorse` under the key `Horse`.
- Why a bare Phantom Ganon does nothing is **inferred** from names in its pack's AI files, whose node graphs were not decoded.
  The action root has an action `Disappear:First` and a node `OneShotPhantomGanonRequestBattleStartDisappear`, and the land battle asks for shuffled appear points (`ExecutePhantomGanonRequestAppearPointShuffle`), so it seems to begin hidden and to come back through the linked paintings.
  Ganondorf's brain looks up only one linked placement, `BasePosAnchor`, and hides through `EnemyCommon.Brain.EventAIAndHidden.module`, beside `IsIntendedForEventAppear`.
- **In the game** (owner, 2026-11-30): 81 parts of the temple's room in Hyrule Field, the boss with its 11 links and `IsIntendedForEventAppear` false, and **no logic group** (both asked for were left out, a member of each missing from the scene).
  The fight did not start and the warp pad did not take the player out.
  `Obj_Heart_Container`, a member of the room's group, was there from the start and worked as usual.
  The temple room **with** its groups had not been tried at that point.
- The boss door is three placements at one spot in `Obj_ForestTemple_DoorFrame_C_01`: the door `Obj_ForestTemple_SwitchShutter_A_04`, which links to the lock `Obj_DoorChainLock_A_02`, the lattice `Obj_SwitchShutter_A_06`, and a `DestinationAnchor`, and names its open events in `Dynamic`.
  Group `..._be60` names only these three, as `ShutterLocator_BossDoor`, `ChainLockLocator_BossDoor`, and `ChainLockLocator_BossLattice`, beside the module `DungeonSwitchShutterBossWithChainLockSet_15e6`.
  The room's group `..._c724` names none of them.
- **In the game** (owner, 2026-11-30): the first export holding both groups, in Hyrule Field, loaded.
  The lock and lattice had been moved 6 m aside in the editor; the door itself had not.
  The owner reported that the game "put it back" and, with no boss key, could not get in, so the fight and the warp pad were not reached.
  Whether the game moves the lock to its door was not established.
- **In the game** (owner, 2026-11-30): with the door itself moved in the editor (all three pieces about 6 m aside), "everything moved away" and the owner got in, so the lock and lattice seem to be placed where their door is.
  All 86 parts with `..._be60`, `..._c724`, and their five modules were in the export.
  The warp pad then worked as in the base game, in Hyrule Field.
  The boss did not appear; the owner put this down to a save already past that point of the story, which the logic's flag names fit but which was not checked.
  The fight in another map has not been seen.
- **Checked** on 2026-11-30, not in the game: the temple's room with its eight groups, placed in a copy of a Hyrule Castle project and exported, was applied to the dump's castle files with Longshot's own patch reader and applier.
  Every op applied.
  The nine appended groups (the castle project's bed group among them) had the source groups' types; each placement reference led to a new placement of the same actor and `Name`; the five sub-modules kept their `Logic` and `InstanceName` under new numbers; seven entries were added to each of the two lists, all naming placements of the file.
