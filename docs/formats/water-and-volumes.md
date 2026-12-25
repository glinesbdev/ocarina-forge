# Water and volumes

**The source's volume stats return the player** (owner's tests over the bridge, 2026-12-14).
`Phive/VolumeStats/<area>/<map>_X<i>_Z<j>.bpvsts.zs` (about 200 KB each, a `Phive` header, origin (-500, -500, -500); 16 tiles for the Market) with a `VolumeStatsSourceParam` beside each look like a grid of the map's solid volume.
A blank Market copy kept them.
Link, arriving from an exit (`Dm_SY_BancChangeArrive`) on a piece placed where a Market building had stood, stood on it for the arrival (2.85 s), then lay face down, the screen faded, one half-heart went, and the arrival replayed at the same start point without end (`state` play/loading every 3.3 s, no new map load, `event` always true).
The same copied piece (`Land_HrlCity_Gate_A_01` with `BakedCollisionCopy`) at the Market's own entrance played; moved with the start point onto the building's place, it looped; with the volume stats gone it played, and the game asks for none.
Ruled out on the way: the sinking, the static layer, `OptimizeChangeBancUnits`, `IsForceSwitchChildOrAdult` and the Market's `Field_ChildToAdult` flow, the exit's missing DestinationAnchors, `EntrancePos` and `GameOverRespawn`, the piece (a Bottom of the Well room), `HeightMapParam`, the map's registration.
A blank map therefore serves none of them, nor its source's `Foliage/Placement` (the Market's plants floated in the air), and drops `HeightMapParam` (KeroJester's notes: the donor's haze).
SageRoom, KeroJester's template, has no volume stats either.

**Volume stats and water** (same day; only part of the story, see "Water boxes" below; the owner's Well room prefab placed at the Well's own spot, room within 0.34 m).
Water planes (`Obj_WaterPlane_A_01`, `Obj_Well_WaterPlane_*`, `Obj_WaterPlaneDynamic_A_01`, all on `FldObj_WaterPlane_A_01`) only draw the surface: their ControllerSet is empty, they have no baked body and belong to no logic group; their `WaterVolume` blackboard holds `IsMainVolume`, `IsFollowMainVolumeHeight`, `CausticsRatio` and `WaterFogType`.
Without volume stats, Link walks under a drawn surface (and with the tiles missing but the source's `VolumeStatsAABB`, a whole level of the map counted as water once, the start point being under the floor).
With the Well's `BottomOfTheWell.bpvsts.zs` set (one file, no tiles; variants `_presence_Blow_Ocarina_False/True` chosen by `Phive/VolumeStatsPresenceSettingParam/BottomOfTheWell` (`GameData: BottomOfTheWell_Room_01_Blow_Ocarina`)) copied in under the new map's name with the Well's `VolumeStatsAABB`, Link swam where the Well has water (offset by the prefab's 0.34 m) and nowhere else; the game loaded the `_True` variant although the flag read false, so both names needed the `_False` data.
Maps choose tiles or one file: `VolumeStatsMode` (1277310799 on 17 child field maps and GanonCastle; 2165085917 on ZoraDomain_Child) goes with the 5x5 tiles.
Tile format: `Phive` header, origin int32 x3 at 0x14, then 2x4x2 cells of `u32 0x20` + 512 bits.
**So water placed in a blank map draws but is not swimmable** unless the map has water boxes for it (below); Forge copies those from a prefab's source map.
**The water boxes alone are enough, and a blank map must have no volume stats** (owner's runs, 2026-12-17, bridge watching): once a map has volume stats, a place without a block of them is outside the world.
Link stepping from a block onto the Forest Temple's boss room (`Land_ForestTemple_Room_A_22`, whose own map's stats Forge did not bring) fell as into the void at once (`event` true, back at the last safe spot, a heart lost: `damage: Link's life 8 -> 4 at player.lifeHit`, no map load); with the Well's blocks without water kept around a Well room, he walked 7 m into the room on them and was sent back on its stairs, where they also held the Well's rock.
With the map's volume stats files gone, he walked the whole room and swam in the Well's pools.
**The box alone is a boundary too:** with no volume stats but the source's `Game/VolumeStatsAABB/Market_Child` served under the new name (a content alias), Link was sent back about a second after passing its z 85 edge, on the room's stairs at z 90.7 and, with the room moved, at its start point (z 99.5); with the alias gone he climbed to the top.
So a blank map takes no `Game/VolumeStatsAABB` (`NewMapLayer.BlankLeavesOut`).

**Volume stats layout** (`VolumeStatsFile`; read 2026-12-14, all 1,065 files of the dump read and written back byte-identical).
Decompressed, little-endian: a 0x40 header (`Phive\0`, u16 1, u32 0, u32 0x14, u32 0, grid origin int32 x3 at 0x14, always a multiple of 250 m, cell counts u32 x3 at 0x20, bytes 3 3 3 at 0x2C, record widths in bits for depths 1 to 8 at 0x2F (depths 1 to 5 always 0), then 0, u32 0, and four bytes at 0x3C such as 4 1 3 44); the cells, index `z + nz * (y + ny * x)`; the footer `Phive\0`.
A cell is a 250 m cube holding a sparse octree: `u32 treeBytes` (= 32 + 4 x nodes), eight levels `u32 n` + n x `u32 (rank << 8) | childMask` for depths 0 to 7 (octant bit 1 is +x, 2 +y, 4 +z; rank is the count of set bits in the level's earlier masks), then eight sections `u32 bytes` + records packed LSB-first, one record per node of depth k+1 (sections 0 to 4 always empty).
An empty cell is 68 bytes.
So the records are for the 3.906 m nodes ("blocks"), the 1.953 m ones and the 0.977 m leaves, and a block holds all of its space: blocks copy between files whole, and move exactly by whole blocks.
Nodes exist only where something changes, near walls, floors and water surfaces; open water away from geometry has no node at all (the Well, Morpha's room), so what a node means for the space around it is not known.
Each record has 6 flag bits, the OR of its children's, with 4 = water: the lowest 6 bits of 7-bit leaves and 48-bit blocks, the top 6 of the others seen (155-bit blocks, 18-bit parts, 227-bit leaves).
Eleven layouts are in use (155/18/227 in the Well, 164/18/249 in the field tiles, 48/6/7 in Hyrule Field's water tiles); the other bits are not known and are copied as they are.
One-file maps (the boss rooms) have `<map>.bpvsts.zs`, a `phive__VolumeStatsSourceParam` with `IsUseMutableLayer: true` and `PresenceSetting: []`, and a `VolumeStatsAABB`, and no `VolumeStatsMode`.
A map with story variants (`_presence_<Abbrev>_<True|False>`) is taken by Forge in its all-False form, the one before the story changes it (the Well's plain file lacks the upper pool that `_False` has).
Research notes: `docs/research/volume-stats.md` (untracked).

**Water boxes: where the player swims** (read 2026-12-14; `CompoundWater`).
In the owner's blank map with the Well room lined up to 4 mm and the Well's whole volume stats, Link still walked the floor of the big upper pool (bridge: (-6.81, 97.35, -34.92), 2.5 m under its surface): open water away from walls has no volume stats node at all.
The water is a list of boxes in the map's **static compound file**, the section after the compounds (`_sections[10 + compounds]`, true in all 69 files with water; length = 0x48 x count, padded to 16).
A box, 0x48 bytes: u16 group (0x22e1.. for a water body whose level can change, 0 for none), u16, u32 (0, or a float such as 10 in some of Death Mountain's), f32 1, f32 size x3 (scale x 10 for an `Obj_WaterPlane_A_01`; y = depth down from the surface), f32 Euler rotation x3 (radians; -0.785 seen), f32 position x3 (the middle of the top: the surface), u32 kind (0x1c water, 0x2b in the Well's dirty water, 0x1f seen), u32 0, u64 the water plane's placement hash or 0, u64 the water body's hash or 0.
In the head: u32 at 0xCFB0 = all boxes, u16 at 0xC54A = boxes in no group, and from 0xC558 a list of water bodies (0x28 each: position, rotation, u16 group at +0x18, u16 box count at +0x1A, u32 0, u64 hash at +0x20; ends with group 0xFFFF).
A water body is a placement group (`PhiveHeader/PlacementGroups`) that moves water: its group is the group's `GroupID`, its hash the `GroupGUID`, its position and rotation the group's `Trans` and `Rot` (the Well's four, 0x22e1 to 0x22e4, are its `ResidentMoveTo` groups 8929 to 8932, read 2026-12-16).
Every free place of the list has group 0xFFFF and zeros.
The Well has 21 boxes: two dirty-water boxes, a water body of 8 boxes 2.8 m deep for the big upper pool (`ee15f477c0cb5f39`), one each for `Obj_Well_WaterPlane_A_04` and `Obj_WaterPlaneDynamic_A_01`, three for the waterfall basin, six `Obj_WaterPlane_A_01`.
Market_Child has 3 (a 330 x 100 x 50 m box at the moat and two strips).
Every one of the 116 files with a known water section reads and writes back byte-identical.
Forge: a blank map's collision loses its source's boxes (`NewMapLayer`), and the export copies the boxes of a prefab's source around it (`PrefabWaters.AddBoxes`), moved exactly by the prefab's offset, out of their water body (group 0), with the copied plane's hash.
**Whose a box is** (the Well's 21, read 2026-12-16): 7 name their water plane; the other 14 (the 8 of the upper pool's body, the 3 of Room A_01's waterfall pool, the one of `_A_04`'s body, the 2 dirty-water ones) name none, and each lies under one plane (`Obj_Well_WaterPlane_A_02`, `_A_03`, `_A_04`, `Obj_WaterPlaneDirty_A_04`).
So Forge gives a prefab the boxes that name one of its planes and those under one of its planes, not every box in its space.
Only maps with one collision file (not tiles).
**Seen in the game** (owner, 2026-12-14): the Well room prefab in a blank map, after an export with these boxes and the volume stats, swam in every pool.
