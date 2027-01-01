# Terrain

### Hyrule Field baked ground in v3.2.0

Hyrule Field has 256 static-compound files per age.
Each file has two standalone Havok 2025.2 `TAG0` roots of type `hknpMeshShape` in its trailing sections.
Earlier `hknpCompoundShape` roots hold actor colliders with instance transforms.
A scan beginning at the section offset at Phive header `+0x2c` can walk the tagfiles by their chunk lengths.
A preamble can sit between the section offset and its `TAG0`.

The standalone shapes use the same `hknpMeshShape` geometry layout as actor-local meshes, including inverse quantization scale at `+0x50` and the geometry section view at `+0x88`.
Ground vertices have tile-local X and Z in `[0,250]` and world Y in metres.
Tile `X<i>_Z<j>` starts at `((i-8)*250, (j-8)*250)` in world XZ.
At world X −67, Z 520, the first and second ground roots in `X7_Z10` intersect at 131.312956 m and 131.310171 m, respectively, in both ages.
The existing Godot visual terrain mesh intersects at 131.500822 m.
The engine's runtime choice between the two ground roots has not been measured.

Forge samples the first ground root at one-metre intervals.
When several upward-facing triangles cover a sample, including shared tile edges, the highest hit wins.
No hit is stored as NaN.
In this dump the Child and Adult rasters match at the sampled positions.
Each has 212 uncovered samples inside the terrain: its [openings](#terrainarc).
Compound actor geometry, including rocks, trees, and structures, stays outside the raster.

### Hyrule Field stitched navigation in v3.2.0

`Phive/StitchedNavMesh/HyruleField_<variant>/X<i>_Z<j>.Nin_Ounce_NVN2.bphnm.zs` has 256 tiles each for Child, Adult, and Adult with Lake Hylia drained.
The little-endian Phive wrapper points at a Havok 2025.2 `TAG0` through `+0x0c`.
The root is an `hkRootLevelContainer` with an `hkaiNavMesh`.
Within that mesh, the fields at `+0x18`, `+0x28`, and `+0x38` hold ITEM indexes for the face, edge, and vertex arrays.
This distinguishes the mesh vertices from the cluster graph's separate `hkVector4` array.

A 12-byte face stores the first edge at `+0x00` and its u16 edge count at `+0x08`.
The first two words of each 24-byte edge are its start and end vertex indexes.
These directed edges form a closed face loop.
The vertices are 16-byte vectors.
Their XZ coordinates are relative to the tile center at `((i-8)*250+125, (j-8)*250+125)`, with world Y in metres.
Child `X7_Z10` has 6,199 faces and 7,511 vertices.
At world X −67, Z 520 its surface is 131.196 m, near the 131.313 m visible and baked ground.

`hkaiStreamingSet::NavMeshConnection` records are four little-endian i32 values, the face and edge in the first tile followed by the face and edge in the second.
A shared seam array is byte-identical in the two adjacent files.
The referenced face ranges and edges at local ±125 identify the pair.
Across the `X7_Z9` to `X7_Z10` seam, just four of 70 records have identical endpoints.
The full Child bake has 1,810 stitched crossings, Adult has 1,808, and Adult with Lake Hylia drained has 1,831.

### The navigation of a single map

`Phive/NavMesh/<map>.Nin_Ounce_NVN2.bphnm.zs` (78 files) has the layout of one of those tiles, with its corners in the map's own coordinates (read on 2026-12-31).
In the 24-byte edge, `+0x0c` is the same side's number in the piece of ground beside it and `+0x10` that piece's number; both are `0xffffffff` where the ground ends.
So a way from one place to another is found from piece to piece (`MapNavigation` in `Forge.Import`), and the free width of a side is how far it is to the nearest end of the ground.
Characters of the game go by this ground: they take no ladder and no jump.
What an actor is in the way is not in it; the fire pit of Kokiri Forest is not, for one.

## TerrainArc

The ground under a scene is not `Model/<Area>_01`.
That bfres is a stand-in.
The heightmap is named by the scene’s game banc param and stored under `TerrainArc/`.

`Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml` (or the `.zs` file) has `TerrainSceneName` and `TerrainScenePosition` (`X`, `Y`, `Z`).
`<Level>` is the banc filename with `.bcett.byml.zs` and a trailing `_Static` or `_Dynamic` removed, then the area folder name.
`$parent` is followed: a leading `?` and `Work/` are stripped, `.gyml` becomes `.bgyml`, and `.zs` is tried.
The parent fills fields the child does not set.
At most eight parents.

**Terrains that actors bring** (read on the dump, 2026-12-22).
17 more terrains are actors, placed in a banc like a prop: `ZoraDomain_Child_02`, `DodongoCavern_02` and `_03`, `FireTemple_1st` and `_2nd`, `InsideTheDekuTree_01` to `_05`, `GoronCity_02`, `DeathMountainTrail_02`, `Graveyard_02` and `_03`, `GerudoValley_2nd`, `SpiritTemple_2nd`, and `KakarikoVillage_02`.
The tiles are in `TerrainArc/<actor>/`, but there is no `.tscb` beside that folder: it is in `Pack/Actor/<actor>.pack.zs`, as `TerrainArc/<actor>.tscb` and again as `Terrain/<actor>.tscb`.
The actor's `Translate` is the terrain's position; none is turned or scaled.
They are the upper floors of some dungeons and the river bed of Zora's Domain, whose own scene `ZoraDomain_Child_01` is an empty stand-in.
Forge draws them as part of the map's one terrain.

**Heights of exactly 0** (measured 2026-12-22) are the lowest ground a terrain can have, and also the filler where a tile has none.
The river bed of Zora's Domain is at 0 for much of the lower pool, without the opening bit.
In other terrains whole surroundings are 0: drawn, the upper floors of the Fire Temple and Goron City would hang over the lower ones as one sheet.
Nothing found in the files tells the two apart.
Forge draws a 0 only within 8 m (along x and z) of ground that is at most 2 m above it.
That distance and height are Forge's choice, so a wide flat bed can still end too early.
Kokiri Forest is the same with and without the rule.

`TerrainArc/<scene>.tscb` (plain, or `.tscb.zs`) is little-endian:

| Offset | Field |
| --- | --- |
| `+0x00` | `TSCB` |
| `+0x10` | float, metres per terrain unit |
| `+0x14` | float, world height of a 0..1 sample |
| `+0x38` | u32 tile count |
| `+0x78` | relative u32 to a table of relative u32s, one per tile |

A relative u32 is `field + value`.
A tile starts with three floats: centre x, centre z, edge length, in terrain units.
`+0x60` is a relative offset to a NUL-terminated tile name.
The quadtree names every tile; only some have a file.

The [community TSCB notes](https://github.com/TotkMods/Research/blob/main/Formats/TerrainSceneBinary/Readme.md) describe version `0x70C`, including grass and water types.
The 25 indexes checked in the installed OoT build use version `0x10D`.
Its file-type count is at `+0x30` and its file-type offset table at `+0x70`.
Type descriptors carry the type code, name, extension and an optional resource class.
Each area has a resource count at `+0x20` and a table of relative u32 offsets at `+0x68`.
Each referenced record starts with the type code and contains two raw height floats at `+0x20` and `+0x24`.
Entries can vary by tile.
A record declares metadata and does not prove a payload exists on disk or define how the game uses it.

The installed OoT indexes declare `hght` (`0x0000`), `norm` (`0x0100`), `mate` (`0x2000`), `bake_ao.extm` (`0x5100`), `bake_gi.extm` (`0x5200`), and `custom.extm` (`0x5300`).
The survey found no water type in those indexes and no `.water.extm` payload under the installed `TerrainArc`.
The viewport draws water from actor BFRES models.
The meaning of the `custom.extm` payload is still open.

Terrain coverage can be checked against the finest available height tile and overlapping landscape meshes.
A water sheet uses its actual triangles for footprint checks, so holes in the mesh stay dry.

`TerrainArc/<scene>/<name>.hght` starts with `TARB`.
The u16 at file offset 10 is the header size.
The bytes after that header are a zstd frame (dictionary id from the frame, usually the shared zs dictionary).
Unpacked, offsets are relative the same way:

| Offset | Field |
| --- | --- |
| `+0x2C` | relative u32 to the height block |
| `+0x30` | u32 size of that block |

A few samples of `GoronCity_01` and `GoronCity_02` are far below everything, at -0.39 to -9.7 of the height scale; no other terrain goes under -0.125.
Forge gives such a sample the height of the one before it.
The height block is 260×260 float32 samples, row-major, row along z and column along x.
The tile is samples 2 to 258, edge to edge; the two before and the one after are the ground of the tiles around it.
A finite non-zero sample is ground.
The retail range is about 0..0.18, but an exact 0 left after that copy is treated as uncovered (a hole), not a height at the terrain origin.
Those leftover zeros showed up as worldY=0 under hills the game actually walks.
Only a non-finite sample (NaN or infinity, including those uncovered zeros) is a hole.
The header that is parsed has no hole bitmap, and an empty `.mate` texel is a missing material, not a hole.
A tight 257×257 block, which no game file has, is read as the tile alone.
Otherwise the block is the same block-linear layout as a texture: 4 bytes per sample, 16 GOBs per block, so block-height log2 4 (`surface_bytes` is 417792).
The GOB order is the Switch 2's, as for textures: of the 2,655 tiles, 1,923 are smoother in it, 1 in the Tegra X1's and 731 are the same in both (measured 2026-12-22).
Forge read the tiles in the Tegra order before.
A remaining one-sample zero copies the height beside it.
The value is 0..1 and the world position is `unit * scale + origin`.
Y is up.
Surface triangles are wound so the normal points up.
The mesh is front-side, and the skirts stay.

**The border** (measured 2026-12-22).
A tile's columns 256 to 259 equal columns 0 to 3 of the next tile of its size (all of the heights within 2 cm, 98.7% or more of the materials, over six scenes).
Read with 2 as the first sample, a tile agrees with the one it is a quarter of to within a millimetre on average (Hyrule Field, Kakariko, Goron City, Zora's River, Kokiri Forest, Death Mountain Trail); with 0 as the first, by 0.08 to 0.78 m.
In Hyrule Field the heights then lie 0.03 to 0.04 m from the baked collision ground.
Forge read 257×257 from sample 0 until this date, so all ground and its materials lay two samples off: 1 m on a 125 m tile, 4 m on a 500 m one.

**Openings** (2026-12-22).
The top bit (`0x80`) of either material index says that there is no ground from that sample to the next along x and z; the other seven bits are still the index, and `0xFF` is no ground and no material.
Most have it on both.
In Hyrule Field these squares are where the baked collision ground has no triangle: grottoes, the pits under bean leaves, the fairy fountain, the building at Lake Hylia's shore, and the doorway to Zora's Domain under its water.
Of the 212 one-metre samples without collision ground, 179 are in an opening and the other 33 are at its rim.
Of the 25 scenes with a `.tscb`, 19 have some, the most in Death Mountain Crater, Goron City, Zora's Fountain and Dodongo's Cavern.
Forge cuts the ground there (`TerrainMesh.Build`): a drawn square that is partly open is split down to the samples' own size and takes their heights, because the heights inside an opening can be anything (in Goron City they are up to about 100 m below the floor beside it).
A square beside an opening that falls more than ten times its width is left out for the same reason; that is Forge's choice, not something read from the game.
A tile without materials takes the openings of the larger tile around it, and a larger tile is not drawn in a smaller one's opening.
The bit is the game's data; that the game cuts at exactly these squares was not compared with the running game.
`.custom.extm` is not a mask of the openings: its 257×257-looking surface at `0x42074` has the same values inside and outside them.

A second scene is loaded when it exists.
The name comes from a GameBancParam string whose key contains `sub` or whose value ends in `_sub`, from the ASCII `<scene>_sub` convention, or from a `<name>_sub` string inside the main TSCB.
`TerrainArc/<scene>_sub.tscb` is an overlay, not a finer replacement of the walkable floor.
On Kokiri its heights sit about 13–24 m above the actors.
Each scene is meshed on its own: the finest tile in that scene wins, and a sub quad does not drop a main cell.
A different scale is fitted onto the main scene so the overlay lands in the same place.
`.hght` is read from that scene’s own directory.

**How Forge draws the ground** (2026-12-22).
A material repeats every 8 m, from above on flat ground and from the side on steep ground (triplanar), so a cliff has no streaks; the repeat and the change-over are Forge's choice.
A pixel mixes the materials of its triangle's three corners by how near each is; how the game mixes between samples is not known.
Normals come from the ground alone, one for each place, so tiles meet without a line; the skirts under a tile's edges are not counted.
A project's Hyrule Field ground is built twice, coarse and then on the 1 m collision heights, and both use the project's numbers for `MaterialAlb` layers, not the game's.
Until this date the second kept the game's numbers, so 87,341 of its 526,125 vertices, every one whose material was not 0, showed the wrong texture.
A drawn cell is up to 64 samples wide, about 4 m on the small tiles of Zora's Fountain, whose samples are 0.24 m apart.
A cliff aslant such cells comes out as a row of pointed cones, so a cell that leaves the tile's own heights by more than a quarter of its width is halved until it does not, or until its squares would be under 0.9 m.
A finer cell keeps to the edges of a coarser one beside it, so there is no crack.
Over the 28 maps measured, triangles went from 3.4 to 4.4 million; flat ground is as before.

**A tile can have heights and no materials.**
12 of the dump's terrain folders (7 of them with a `.tscb`, so read by Forge) have tiles with a `.hght` and no `.mate` (2026-12-22): 31 of `HyruleField_02`'s 216, 15 of `GerudoFortress`'s 52, 5 of `ZoraDomain_Child_01`'s 6, and most of the Fire Temple's, always counted by the plain `.mate` name.
Forge paints such a tile, and any empty texel, from the smallest larger tile of the same scene around it that has a material there (`TerrainMesh.Painters`).
After it, no drawn sample of Hyrule Field, Gerudo Fortress or Kakariko lacks a material; a few in the Fire Temple, Ice Cavern and Haunted Wasteland do, where every tile is empty.
That the game does the same is not checked; before, those tiles were drawn in one flat colour.

The material grid is `TerrainArc/<scene>/<name>.mate` for a main tile and `TerrainArc/<scene>_sub/<name>.mate` for an overlay tile (same TARB and zstd wrapper).
The other scene’s `.mate` is not a fallback.
Unpacked, `+0x2C` is a relative offset to the image and `+0x30` is its size.
Retail images are 835584 bytes: two block-linear surfaces of 260×260 four-byte texels, bordered like the heights, the same log2-4 layout as a heightmap (417792 bytes each).
The second surface is often zeros.
A texel is material A, material B, blend, extra.
Of an index, the top bit marks an [opening](#terrainarc) and the other seven bits are the layer; 127 is none.
An empty or invalid texel copies the nearest written neighbour before the mesh is built, so a boundary is not magenta and is not material 0.
0x7f in a blend byte is a halfway mix of the two albedos (a guess).
A blend byte other than 0 or 0x7f is that byte divided by 255.
The diagnostic layer is still material A unless that raw weight is 128 or more.
A tight linear grid still uses the older rule for the named layer (blend at or above 128 selects the second index) and stores the byte as a weight.
A byte or u16 grid is accepted when the values can be MaterialAlb layers (0..89).
Up to 48 distinct layers are kept; rarer ones stay the earth colour.
The mesh does not interpolate layer ids across a triangle: each quad has one pair, and only the weight is interpolated.
Those layers are packed into one atlas (16 most-used, plus an earth cell) so the field is one draw.
`.hght` `+0x1C` is used only when no `.mate` decodes.
If neither source yields a layer, the tile is a flat earth colour.
The view samples that atlas with triplanar world-space UVs, blended by the surface normal, repeating every 8 metres.
That repeat is still a guess.

`<name>.<child|adult>.bake_ao.extm` (the variant matching `Child` or `Adult` in the banc path) uses that same header.
The image is a 1-byte or 4-byte block-linear grid; format byte 0x06 prefers 4 bytes, and the surface size decides.
A 4-byte texel uses the first byte when the others are 0 or 0x7f.
`<name>.custom.extm` is not decoded.

A coarse cell is dropped only when its centre lies inside a quad a finer tile of the same scene actually emitted.
A sub quad does not remove the main floor under it.
A finer height that never became a triangle leaves the coarse ground in place.
A tile whose edge is 24 m or less stays on step 8, and one of 80 m or less stays on step 16, so a small tile does not collapse to a 5×5 sheet.
Every remaining tile that meets the placed actors, expanded by 200 m, is meshed.
There is no fixed tile cap.
Samples are about 2 m apart within 70 m of the actor centre (3 m when more than 24 tiles sit in that radius), about 5 m out to 180 m, and about 10 m in the rest of the margin.
The step is 8, 16, 32, or 64, never 4, on that path.
Each tile’s outer edge grows a vertical skirt (at least 4 m, or 2% of the tile) so two LOD steps meet without a crack.
The ground is front-side.
**Sub terrain** starts off and shows a wireframe reference for the overlay, which on Kokiri sits above the actors.
Actor LOD, the small-prop distance cull, and the InnerMesh / bake / fade / water-volume filters do not apply to this mesh.

For a Child or Adult banc, Forge tries `<name>.<child|adult>.mate` in the tile's terrain directory before `<name>.mate`.
The generic grid also covers unreadable age-specific grids.
In the surveyed build, Hyrule Field has 186 adult material tiles.
The material choice keeps the same height samples.

The Lake Hylia fishing pond fit uses the placed `Obj_LakeHrl_WaterPlane_A_07` mesh to bound the underwater area.
Where the coarse ground intersects that water sheet, the fit limits ground height to 0.12 m below the local surface.
The fit runs in the existing terrain preparation worker.
In the viewport, bass and loach spawn positions above the pond mesh have a separate submerged display pose.
The saved placement and Inspector coordinates still identify the spawn point.
