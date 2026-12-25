# Placements and rails

## Placement files: parameters, links, and rails

Read on 2026-11-29 from the 160 `Banc/*/*.bcett.byml.zs` files of the dump in use (data tables version 110).

- Actor keys seen: `Gyaml`, `Hash` (uint64), `SRTHash` (uint32), `Phive`, `Translate`, `Rotate`, `Scale`, `Name`, `Dynamic`, `Links`, `Rails`, `MoveRadius`, `Presence`, `Bakeable`, `IsPhysicsStable`, `IsForceActive`, `ExtraCreateRadius`.
- `Dynamic` is the placement's own settings.
  Its values here are only bool, int, float, string, and lists.
- `Links` entries are `Dst` and `Src` (uint64 placement hashes) with `Gyaml` and `Name` both `Reference`.
  An actor's `Rails` entries are `Dst` (a rail hash), `Gyaml`, and `Name`.
- Root keys: `Actors`, `Rails`, `AiGroups` (`Hash`, `Logic`, `References` of `Id`, `Path`, `Reference`), `SimultaneousGroups` and `FarDeleteGroups` (lists of hashes), `PhiveHeader`, `PlgGdTable`, `FilePath`.
- Rails appear only in static files (53 files, 629 rails).
  A rail has `Hash`, `IsClosed`, `Points`, and usually `Gyaml` and `Name`; a few have `Dynamic`.
  Kinds: none 196, `Guide` 182, `NavigationMeshRoad` 176, `MiniGameHitTargetConnectable` 45, `SoundControl` 15, `Route` 14, `GambleRaceConnectable` 1.
- A point has `Hash` and `Translate`, and may have `Control0` and `Control1` (absolute positions of the curve's handles), `NextDistance`, `PrevDistance`, `Gyaml`, `Dynamic` (such as `WaitFrame`), `Rotate`, `RouteWidth`, and `Connections` (`RailHash`, `RailPointIndex`).
- The distances are the length of the cubic curve between the points: 2,670 of 2,718 match within 1 percent (11 match the straight distance, 37 neither).
  The first point of an open rail has no `PrevDistance` and its last no `NextDistance`; a closed rail's points have both.
- Streamed sounds are `Sound/Resource/Stream/<name>.bwav`.
  Most textures are one to a file, `Tex/<name>.bntx.zs`.
- `MoveRadius` of a walker is how far its rail reaches from where it is placed: for the three walking guards in `Banc/HyruleCastle` it equals the farthest point of the rail to two decimals (7.03, 7.16, 16.41).
  Longshot's `set` with `rail` or `link` raises it to reach what is named, and never lowers it (`patch/apply.rs`, `reach`; a curve is sampled 16 times a span).
  A `rails` patch changes no placement's radius.

## What a Dynamic can hold

Read on 2026-12-04 from the `modding-with-editor` dump (`ActorParameters.Read`).
An actor type's parameter list, with types and starting values, is in its blackboard tables:

- The actor's `ActorParam` (`Actor/<actor>.engine__actor__ActorParam.bgyml` in its pack, with its `$parent` chain) has `Components.BlackboardRef`, a `Component/Blackboard/BlackboardInfo/<x>.engine__component__BlackboardInfo.bgyml`.
  An info has `BlackboardParamTables` (a list of table files), sometimes `$parent`, `IsSharedBlackboard`, `IsDebugRecord` and `IsProductRecord`.
  A child info lists its parent's tables again with its own.
- A component brings a table named after it: `DropRef` the `Drop` table (`Drop__DropTable`, `Drop__DropActor`), `VolumeStatsUserRef` the `VolumeStatsUser` one, `BattlePresentationRef` and `AttentionSenderRef` theirs.
  They are not listed in the info.
- A table (`Component/Blackboard/BlackboardParamTable/<x>.engine__component__BlackboardParamTable.bgyml`; in the actor's pack, loose in the RomFS, or in a shared pack such as `Pack/ResidentCommon.pack.zs`) holds arrays named `BlackboardParam<Type>Array`, and may have `$parent`.
  Types seen over the 610 tables: `Bool`, `S32`, `F32`, `String`, `Vec3f`, `U32`, `U64`, `U8`, `S8`, `S16`, `U16`, `S64`, `F64`, `Vec3i`, `Quatf`, `Clr4f`, `Mtx33f`, `Mtx34f`, `Ptr` and `CustomType`.
- An entry has `BBKey` (its name, which is its key in a placement's `Dynamic`), `InitVal` (`InitValConverted` for text; a `Vec3f`'s is `X`, `Y`, `Z`), `IsInstanceParam`, `IsRecord` and `IsSafeParamForExternalTools`.
  Text entries add `StringParamType` (`String16` to `String256`, or `Reference`).
  `U8`, `U32` and `U64` entries may add `EnumClassName`, the name of an enum whose members are not in the dump.
  `Ptr` and `CustomType` entries add `AIEditorBindType` and `ClassName`, and have no starting value.
- **`IsInstanceParam` marks what a placement sets.**
  Placements' `Dynamic` holds 1,825 distinct (actor, key) pairs over all 160 placement files (949 actors, 12,177 placements with a `Dynamic`).
  The actor's tables (info and components) declare 1,354 of them, 1,353 as instance parameters, and every one with the type its value has in the placements (`S32` an int, `F32` a float, `U32` a uint32, `Vec3f` a list of three floats).
  The rest are `DefaultDungeonRoomIndex` on 465 actors, and 6 keys on a few actors.
  `DefaultDungeonRoomIndex` is an int that the `VolumeStatsUser` table declares, but these actors do not have that component, so the game reads it some other way.
- Over the 8,373 actor packs, 1,895 actors declare 12,037 instance parameters (`Bool` 4,399, `String` 2,790, `S32` 2,645, `F32` 2,170, `Vec3f` 33).
  Reading every pack's list took 8 s on the owner's PC, 3 ms an actor.

## Who walks a rail

Read on 2026-11-29 from the dump and Longshot's `docs/dev/reference/content.md` ("Paths and patrols") at `816d23549`.

- A placement's `Rails` reference alone does not move a character.
  The actor's schedule has to hold the action that walks it: `ActionType` is the MurmurHash3 of `Wander1`, in `DefaultSchedule/ActionSchedule` or a state under `ConditionalSchedule`.
  Its `Setting/MovingAS` names another gait (`Run`, `Walk_Slowly`, `LookingFor_Walk`, `Swim_Walk`, `FlyMove`); without it the actor's own walk.
- The schedule is found through the actor's pack: `Actor/<name>.engine__actor__ActorParam.bgyml`, `Components/AIScheduleRef`, else the same in its `$parent`.
  The reference (`?Component/AIScheduleParam/<name>...bgyml`, or `Work/...gyml`) is a file of the RomFS, and a schedule may build on a `$parent` too.
- Placements naming rails, all banks: 207 references to `Guide` rails, 92 to rails with no kind, 48 `MiniGameHitTargetConnectable`, 27 `SoundControl`, 1 `Route`, 1 `GambleRaceConnectable`.
  79 actors follow `Guide` rails; 29 of them have no schedule (moving objects, enemies), and most of the rest have `Wander1`.
- Walk and run animations move the `Root` bone forward over one loop: 1.13 m in 60 frames for a Hylian child's `Def_Move_Walk`.
  At 30 frames a second, as Forge read clips then, the previews ran at 0.23 to 0.6 m/s walking Hylians, 1.87 m/s a cucco's `Move_Run`, and 2.39 m/s a dog's.
  The game plays clips at 60 frames a second (a game run, 2026-12-19: a clip of real seconds written at 30 a second played twice as fast), so the speeds are twice those, and Forge now reads clips at 60.
  A rail point's `WaitFrame` is still read at 30 a second, as Longshot reads it; not measured.
- Reported by the owner on 2026-11-30: a rail Forge added, followed by a castle guard whose schedule was edited to `Wander1` (a patch of the schedule file), worked in the game.
  Timing and speed were not compared.

## Actor placement

Fields the editor treats as the actor header:

- `Gyaml` — actor name
- `Hash` — u64 instance id
- `SRTHash` — u32
- `Translate` — `[x, y, z]` metres, or `{X, Y, Z}`
- `Rotate` — radians, yaw in Y, optional
- `Scale` — optional
- `Name` — optional instance name

Everything else (`Dynamic`, `Links`, `Presence`, `Bakeable`, `Phive`, …) is a typed parameter.
New actors get `Hash` and `Phive.Placement.ID` set to the same new u64.
`make_actor` also sets `SRTHash` to the low 32 bits of that hash.
A hash this project mints sets bit 62.
That bit is not part of `SRTHash`.

In the `modding-with-editor` dump, all 160 `Banc` files hold 97,029 distinct nonzero hashes among drawn actors.
197 of them appear in more than one file.
None appears in two different maps (the folder under `Banc/`), and none names two different `Gyaml` values.
A hash therefore identifies the source actor of a placement copied between maps.
Longshot's placement patch `add` ([files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md)) takes a new hash and a value with `Gyaml` and a transform.
Forge writes no `Dynamic` for a copy.
On 2026-11-28 the owner reported that `Npc_Zora_003`, copied from Child Zora's Domain into Child Market, worked in the game.
Other actors and maps have not been tested.

Of the 7,416 actors with a model that Forge lists in that dump, 778 are placed by no banc.
`Dm_Npc_Gerudo_Ganondorf` is one.
Its pack inherits `AnimationRef` from `Dm_Npc_Base`, which names `AnimationParam/Dummy` with an empty `AnimationResources`, and its `ASRef` is `AS/Dummy.root.asb`.
In Forge's reading, the model's own animation file, `Model/Npc_Gerudo_GEU_Ganondorf_Child.anim.bfres.zs`, holds one skeletal clip, `Npc_Gerudo_GEU_Ganondorf_Child_1stModelPose`; other files named `Dm_<cutscene>_Npc_Gerudo_GEU_Ganondorf_Child.anim.bfres.zs` belong to cutscenes.
On 2026-11-29 the owner placed this actor in a map through a Longshot `add` patch: it appeared and stood in a T pose.
That cutscenes are what animate it is inferred from these files and has not been tested.
Being placed by no banc does not by itself show that an actor cannot work.

Longshot's [packages.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/packages.md) says a `.lsmod` package carries typed patches.
The `editor-mod` build `806715ede` did not apply them.
In `index_layers` (`host/mods.c`), a mod with an id is skipped unless it has the `romfs` flag, and only folder mods set that flag.
The log for the packaged mod said `loads (no script)` with no `typed patches` line.
The same files unpacked into `mods/local/<name>/` logged `typed patches: 1 patch files, 1 applied`.
The same check means a folder mod needs a `romfs` folder, which may be empty, for its patches to apply.

`Links` is a list of dictionaries.
The validator treats `Dst` as the other actor’s hash.
An edited link may use `Hash` instead.
`Src`, when present, is the hash of the actor that owns the link.
A zero hash is an empty slot.
The same check accepts a target that lives in another banc in the same area folder (the Static/Dynamic pair, or another layer in that folder).

These root keys are group lists, not actors: `AiGroups`, `FarDeleteGroups`, `SimultaneousGroups`, `PlgGdTable`, and `PhiveHeader.PlacementGroups`.
Export copies them through from the source banc.
It does not add a new hash to them.
A removed actor whose u64 still appears in one of those lists, or in some other actor’s `Links`, is left in place and the export log warns.

Category colors use the pack-name prefix: `Npc_` / `Shop_`, `Enemy_`, `Animal_`, `Eft`, `Land_`, `Area_` / `Area`, `Obj_` / `FldObj_` / `Item_` / `Weapon_` / `Dm_`, and system names (`StartPos`, `Player`, `Sound`, `AirWall`, `Ground`, anything with `Anchor` or ending in `Actor`).

### Load layers

One banc file holds every actor.
There is no decoration list, light list, or water list in the placement BYML.
Forge splits the editor payload by `Gyaml`, and skips the separate files those layers decode:

| Layer | What it is |
| --- | --- |
| models | Actor BFRES for `Npc_`, `Enemy_`, `Animal_`, `Shop_`, and everything that is not one of the layers below. `Land_*` is an actor mesh, not the heightmap |
| terrain | The static-map TSCB (`TerrainArc`) and the walkable surface pack. Not a Gyaml |
| water | Actor BFRES whose name has a water token (`water`, `lake`, `waterfall`, `ocean`, `pond`, `sea`, `river`, `stream`, `moat`, `aqua`, `mizu`, `brook`), including a camel-case piece such as `WaterPlane` or `LakeHrl`. An `npc` token stays a model. The material reader splits only on underscores, so `WaterPlane` is one token there and is not how this layer is chosen. Surveyed TSCB indexes have no water type |
| collision | `AirWall`, `collision`, `collider`, or `navmesh` in the Gyaml. Drawn as a gizmo. Collision, navmesh, and occluder shapes inside a BFRES are already left out of the drawn glb |
| behavior | The per-class AINB graph, plus link gizmos. Not a slice of the banc |
| effects | Gyaml starts with `Eft` (`Eft_` and `EftLoc_`) |
| decorations | Dressing tokens: grass, flower, bush, weed, ivy, fern, mushroom, moss, vine, shrub, plant, clover, herb, petal. `Obj_Tree` stays a model |
| lights | `light`, `lamp`, `torch`, `candle`, `lantern`, `chandelier`. `bake0` / `bake1` are not this layer |

Generated model scenes reference external Godot texture resources.
Albedo is sRGB.
Normal, ORM and emissive maps use linear values.

`Load textures` (on unless the preset is Layout or Logic, or the URL says `textures=0`) streams those manifests after the mesh, a few at a time, nearest visible actors first.
One runs while model loads are still in flight, and four run once geometry is idle.
When the filter is off, a banner says so and points at Load textures in the Actors panel.
The stage-bar Textures box only shows or hides the images.
That swap writes the resident maps back onto the same material the batches already use.
It does not fetch, decode, or dispose.
The first check, while Load textures is off, turns the filter on.
Turning Load textures off stops the queue and leaves images that already arrived in memory.
The status label shows `textures 120/450` while that queue is open.
Turning models on while textures are loaded fetches the geometry file once and the manifest once.
The geometry cache key is `models-68`.

`Links` is described above.
A load filter does not strip `Phive`, and `Phive.Placement.ID` still mirrors `Hash`.
Save, Save Longshot mod, and Build mod read the source banc plus the project diff.
They do not drop an actor because its layer was not fetched.

Actor meshes are Switch BFRES plus embedded BNTX.
The reader, the cache, and what still falls back to a box are in [models.md](../models.md).
The pack, the model, and the texture are global files.
The banc only stores the placement.
What has to be copied when a placement moves to another banc is [research/asset-library.md](../research/asset-library.md).

### Hyrule Field age variants and placed actors

The v3.2.0 dump has a Static and Dynamic BCETT bank for each age.
Child has 6,171 actor records across its two banks and Adult has 6,236.
Only 34 actor hashes appear in both age variants.
Matching model keys and transforms can still describe different placements when fields such as `Links`, `Rails`, `Presence`, `Name`, or `Dynamic` differ.
The importer compares the original BYML records and permits differences in the actor's `Hash`, `SRTHash`, and `Phive.Placement.ID` for unambiguous pairs.
Common nodes retain both sets of identifiers.
For Hyrule Field, named landscape and object placements provide area anchors.
Forge uses a 70 m cutoff, with vertical differences weighted twice as heavily as horizontal differences.
