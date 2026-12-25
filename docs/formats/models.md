# Models

## BFRES models (version 10)

Version 9 FMDL keeps an 8-byte reserved slot between the material array (`+0x38`) and the material dictionary (`+0x48`).
Version 10 does not.
On these files:

| Offset | Field |
| --- | --- |
| `+0x38` | material array |
| `+0x40` | material dictionary |
| `+0x48` | a different pointer. It is not the dictionary |
| `+0x68` | u16 vertex count, u16 shape count, u16 material count |

Reading `+0x48` as the dictionary returns one material, because that pointer is not the name list.
The u16 at `+0x6C` is a second copy of the material count.
When it is larger than the dictionary and that many `FMAT` blocks are present, the array length wins.

### Writing geometry into a shape (seen in the game, 2026-12-20)

Forge's `BfresGeometryWriter` writes new vertices and triangles into a classic shape (an FVTX, not the packed meshlets of FSHP flag `0x10`) **in place**: the shape's buffers keep their size and place, so no offset, size or relocation entry changes.
The offsets it uses, in a version 10 file:

- **FSHP** (0x60 bytes): `+0x10` the FVTX, `+0x18` the LOD meshes (0x38 bytes each), `+0x52` the material, `+0x58` the skin-bone count, `+0x5A` the skin count, `+0x5B` the mesh (LOD) count.
- **FVTX**: `+0x08` the attributes (16 bytes each: name, a big-endian format, offset, buffer), `+0x30` the buffer sizes and `+0x38` the strides (16 bytes apart), `+0x48` the offset of its first buffer from the GPU buffer block, `+0x4C` the attribute count, `+0x4D` the buffer count, `+0x50` the vertex count, `+0x56` the alignment.
  Its buffers follow one another from that offset, each aligned.
- **A LOD mesh**: `+0x00` the sub-mesh ranges (byte offset and count, 8 bytes each), `+0x18` a pointer to the index buffer's size, `+0x20` the index buffer's offset from the GPU buffer block, `+0x24` the primitive (3: triangles), `+0x28` the index format (0 u8, 1 u16, 2 u32), `+0x2C` the index count, `+0x30` the first vertex, `+0x34` the sub-mesh count.

A new vertex starts as a copy of one of the shape's own (so a colour or a second UV set keeps a value the shader expects), then its `_p0`, `_n0`, `_t0` and `_u0` are written in the shape's formats.
**The game draws it:** every `Obj_Pot_A_01` to `_08` given a 0.67 m cube in its `Body` shape (24 vertices, 36 indices, in all three LODs) was drawn as a cube in the game, lit and shaded, with the pot's own material and texture (nightly-1542, as `.lspatch` files of the pots' models, 397 to 404 bytes each).
The pots' `Body` holds `_p0` as four half floats, `_n0` and `_t0` as packed 10-bit signed (`0x020E`), `_u0` as two unsigned 16-bit normalized (`0x0112`).
So the vertex and index buffers in the file are what the game draws for such a shape: the "per-shape GPU data" Longshot's docs list as an open question did not have to change for geometry of a shape's own size or smaller.

**Geometry larger than the shape grows the file** (also seen in the game, 2026-12-20).
The GPU buffer block (its offset at `+8` and size at `+4` of the buffer info, `U64(0x58 + 88)` of the header) is followed by a 0x120-byte area (each LOD mesh's `+0x08` and the FVTX's `+0x18` point into it) and then the relocation table.
The writer inserts whole 4 KiB pages at the block's end and shifts all that follows: every relocation-table pointer at or past the insertion gains the added length; the table's sections after it move, and the section that ends at the block grows; the header's table offset (`+0x18`) and file size (`+0x1C`) and the block's size are raised.
The new vertex buffers and one index buffer shared by every LOD (u16, or u32 past 65,535 vertices) go into the new room.
The FVTX's buffer offset, sizes and vertex count, each LOD's index offset, count, format and sub-mesh ranges, and the shape's bounding boxes (`+0x38`, 24 bytes each, one per sub-mesh and LOD) and sphere (`+0x40`) are set from the new geometry.
**The game draws it:** every `Obj_Pot_A` pot given a 1.2 m sphere (3,185 vertices, 6,144 triangles, about 2.4 times the `Body`'s 1,338 vertices) was drawn as a sphere, lit and textured with the pot's material (nightly-1542, `.lspatch` files of about 50 KB; the files grew from 62,256 to 164,656 bytes).
The pot's collision is its own and stays pot-sized, so the player walks into a sphere: a new look does not bring new collision.

**Shipped as the author's changes only** (seen in the game, 2026-12-20, nightly-1759).
A mod can carry a changed model without any of the game's bytes, and give it to chosen actors only: `alias` copies the game's model from the player's own game to a model name of the mod's (`Model/Obj_Pot_A.Obj_Pot_A_01.bfres.zs` to `Model/ForgeTest_Ball.Obj_Pot_A_01.bfres.zs`, a new project and the same FMDB name); the mod's `.lspatch` at `romfs/<to>.lspatch`, made against the game's file, applies onto the copy (Longshot #4099, merged 2026-12-18: nightly-1542 lacks it, nightly-1759 has it); and `changeActor` names the copy: the actor's ModelInfo `ModelProjectName` and its `ActorInfo` row's `ModelProjectName`, with the row's `ModelAabbMax`/`ModelAabbMin` set to the new geometry's bounds.
Forge keeps the row's box as the game's and only grows it to hold the mesh, and aliases the model's `Model/<project>.anim.bfres.zs` (Fado's holds his first pose) to the new project too, as the game may find it by name.
Both were made for a Fado who could not be talked to (2026-12-21), but that was not the mesh: **in Kokiri Forest Fado talked with his skinned own mesh** (owner, 2026-12-21, after these two changes), and the one that did not was placed bare in a new map ([below](buildings-and-logic-groups.md#sub-modules-and-what-runs-a-boss-room): his named camera anchors).
Whether the game needs either change was not tested.
Every `Obj_Pot_A_01` to `_08` pointed so at its sphere was drawn as one.
The log: `content: 16 alias, 8 changeActor`, `24 RomFS files (8 of them asset patches)`, no `not applied` line, and the game reading `Model/ForgeTest_Ball.Obj_Pot_A_01.bfres.zs` (and `_02`, `_08`) from the copies Longshot made (164,672 bytes each: the grown file).
The pots' breaking-piece models (`Obj_Pot_A.Obj_Pot_A_fracture` and `_0N_fracture`) were aliased under the new project too, in case the game finds them by it; whether it needs them was not tested.

Not yet known: a shape added to a model, a shape whose FVTX another shape shares (the writer reports it as `Sharing`; both would draw the new vertices), and skinned shapes beyond one rigid bone.
**A mesh riding one bone of a skinned shape** (seen in the game, 2026-12-21, nightly-1759): new vertices copied from a vertex of `Npc_Kokiri_Fado_Child`'s `Beads__Mt_Cloth` whose `_w0` first lane is full and the rest of `_w0`/`_w1` zero keep its `_i0`/`_i1` bytes and weights, so the game drew them at that bone (Waist), at Fado's place and size, with no knowledge of how a vertex's index names a bone; the model's other shapes drawn as one triangle of index 0 were not seen.
Shipped by the alias route above, under `Forge_Npc_Kokiri_Fado_Child`.
**A skinned vertex stores each bone by its smooth-matrix slot** (read on the dump, 2026-12-21): in every shape of two influences or more of `Npc_Kokiri_WC_Fado`, `Npc_Hylia_WC_Malon_Child` and `Enemy_Octorok`, each `_i0`/`_i1` value is the `Smooth` index of the bone Forge's reading names (180, 222 and 45 values, none naming two bones), and each FSHP's skin-bone list holds exactly the bones its vertices use.
So a vertex can be given any bone the skeleton has a smooth slot for.
Forge writes new vertices' bones that way, the weights in the shape's own format summing to the whole (255 for 8 bits); read back, a stick figure on each of the three skeletons gave every vertex the bones and weights written (`ActorMeshes` skinned meshes).
Seen in the game, 2026-12-21 (nightly-1759): that stick figure on Fado, written into `Body__Mt_Skin` with every other shape drawn empty, moved with his animations.

### A mesh's own textures

**Texture files** (read on the dump, 2026-12-22): each texture is its own file, `Tex/<name>.bntx.zs`, named as a material names it.
Every one read has header version 4.1.1, platform block `Ounc`, one BRTI at about 0x200 (flags 0x09, dimension 2, tile mode 0, `0x21` at +0x20, `0x100C9` at +0x38, alignment 0x200 at +0x54, view 1 at +0x5C), its levels in a BRTD whose data starts at 0x1000, and the relocation table (`_RLT`, two sections) after the data.
A material reads each texture through the BRTI's four channel sources (+0x58: 0 zero, 1 one, 2 red, 3 green, 4 blue, 5 alpha): on `Npc_Kokiri_WC_Fado`'s `Mt_Skin`, the albedo `2,3,4,5` (ASTC 8x8, sRGB), the normal map `2,5,0,1` (red and alpha), roughness, AO and thickness `2,2,2,2` (red alone).
**The Switch 2's GOB order holds for 4- and 8-byte texels too**, not only 16-byte blocks: over the whole dump (mean difference of the texels either side of each block border, mip 0) it is the smoother of the two on 617 of 618 BC1 textures (one flat tie), 6,694 of 6,697 BC4 (the other three are near noise) and 724 of 760 BC5 (35 flat ties, one noise).
No `Tex` file is RGBA8; the 4-byte case is the terrain's (see [TerrainArc](terrain.md#terrainarc)).
Forge read 8- and 4-byte elements in the Tegra order until 2026-12-22, so BC1 and BC4 maps imported before then are scrambled.
Scores per texture are in the [texture layout notes](../textures.md).

`BntxWriter` writes such a file of an RGBA8 image (unorm, or sRGB for a picture): the same header, BRTI fields, string table, one-key dictionary and relocation table byte for byte as the game's of that size (compared on `Mt_Skin_Npc_Kokiri_WC_Fado_Alb`, 576 by 576, 10 levels; only the format and the data's size differ), the mip chain down to 1x1 (sRGB colour averaged in linear light), each level block-linear with a block height of one GOB, which the game's own 576 by 576 texture also has.
A picture over 2048 a side is halved to it first, as RGBA8 is not compressed.

**A mesh painted with a picture** (`ActorMeshes`, seen in the game): the part the mesh is written into keeps its material, and the material's textures of the part's own set (named as its `_Alb` but for the ending: `_Alb`, `_Nrm`, `_Rgh`, `_AO`, `_Thc`, `_Mtl`, `_Emm`) are renamed in the copy's string table **in place**, each to a name of its length (`Forge_` and a hash of the project, the actor and the name), so no offset in the file moves (`BfresStrings`; Longshot's skins change the same thing, the material's texture-name pointers, by pointing them at new strings).
The mod then ships `romfs/Tex/<new name>.bntx.zs` for each: the picture as the albedo, and a 4 by 4 flat map for each other one (normal 128 in red and alpha, roughness 200, AO 255, thickness 128, metal and glow 0), each with the channel sources and colour space of the game's texture of the old name.
Textures the part shares with others (a detail normal, a lookup table such as `CmnTex_Chara_Skin_LUT_A_Slt`) are left as they are.
Read back on the dump (2026-12-22): Fado's `Body__Mt_Skin` named the five new textures, each file read back at its size, levels, channels and colour space.
Seen in the game, 2026-12-22 (Longshot): Fado's own mesh, written into one of his cloth parts, drawn with a 512 by 512 picture, so Longshot serves new files under `romfs/Tex/` and the game draws uncompressed RGBA8 from them.

**Where a rigid mesh's vertices are stored** (read on the dump, 2026-12-22): a shape of skin count 0 (drawn whole with its bone) or 1 (`_i0` and no `_w0`, when the bone has a rigid matrix) keeps its vertices in that bone's own space; one of 2 or more keeps them in the model's.
So a mesh made in the model's space is moved by the inverse of the bone's rest place for the first two (`ActorMeshes.Placed`).
Written into the 737 placed props that take one and read back, every mesh was within 1.4 cm of its place (the four worst are large models whose positions are stored coarsely).

## Longshot's static mesh (.lsmesh)

Longshot's own format, not the game's: the shape a mod brings for `prop()` and an actor's `mesh`.
Read from Longshot's source (nightly-1759 and v4.3.0); `StaticMesh` writes and reads it.
Little-endian:

| Offset | What |
| --- | --- |
| 0 | `LSMESH1\0` |
| 8 | u32 vertex count, 1 to 200,000 |
| 12 | u32 index count, a multiple of 3, 3 to 600,000 |
| 16 | each vertex, 12 floats (48 bytes): position (metres, Y up, +Z forward, at most 10,000 from 0), unit normal, tangent, its handedness, texture coordinate (0 to 1 from the picture's top left) |
| then | u32 indices, counter-clockwise from the front |

The file's length has to be exactly that.
The handedness `w` is -1 for a picture that is not mirrored: the direction its rows grow in is `w` times normal × tangent.
Godot's tangent sign points up the picture, so it is the opposite, and Godot's triangles are clockwise.
`prop()` fits its collision box to the mesh's bounds.

## FSHP flag 0x10

Public Switch 1 notes give FSHP `+0x04` two bits that matter here: `0x02` means the shape has a vertex buffer.
Kokiri and Deku files also set `0x10`, so the flags word is `0x12` (`Obj_Kokiri_Door_A_*`, `Fence_A_03`, `RoofFence_A_01`, `StoneGate_A_01`, `Stone_A_06`, `Land_Deku_CaveProp_A_*`, `ProceduralIvy_*`, `House_Outside_C_00`, and the rest of that set: 69 of 526 models in those two areas).
On those shapes the FVTX pointer lands in zeroed memory and the mesh-count byte is 0.
Bytes after the GPU buffer base (`0x7000` on the files that were inspected) include the u32s `0x40` and `0x7c`, which is the sort of header a meshlet or mesh-codec block would have.

The [ResMeshlet header](https://epd.zeldamods.org/wiki/Bfres#ResMeshlet) points to the GPU buffer.
Forge uses the layout documented by [NUP Explorer](https://github.com/lunixxx37/NupExplorer) to read the packed vertices and triangle indices, together with normals, UV sets, and the first vertex colour.
Rigid single-buffer BFRES 10.4 shapes supply authored geometry for the near and far LODs.
Unsupported shapes still use their bounding record, and `model-debug` reports the reason.
`.bfres.mc` is a separate stream (`MCPK` / `FMSH`).
The TerrainArc heightmap below handles the field.

### Bone indices and the shape's bone table

Measured on 2026-11-29 over every model the catalog finds in the dump (6,409 models, 5,546 skinned shapes), and read again through Godot 4.7.2 for a few.

- `_i0` and `_i1` formats are `0x0302` / `0x0309` / `0x030B` (one, two, four unsigned bytes) and `0x030A` / `0x0312` / `0x0315` (one, two, four unsigned 16-bit numbers).
  The 16-bit forms are used when the matrix palette has more than 256 entries (13 models).
  One shape can use `0x0315` for `_i0` and `0x0312` for `_i1`.
- For every weighted influence, one-influence and smooth shapes alike, `palette[index]` is a bone in that shape's FSHP skin-bone table (the u16 list at FSHP `+0x20`), and each shape uses all of its table.
  There were no exceptions and no index past the palette.
  This fixes the meaning of the index.
  The index is not a position in the shape table, and not a bone number.
- One-influence shapes only name bones that have a rigid-matrix index, and smooth shapes only bones that have a smooth-matrix index.
- Five files, all `.bfres.mc`, are not read: `Enemy_DeadHand`, `Item_Hookshot_Body`, `Item_Hookshot_Chain`, `Npc_Gerudo_GEN_001`, `Npc_Hylia_WU_Impa`.
- Segment-scale compensation: a compensated bone's local transform cancels its parent's scale, so a clip that rescales a parent needs a track for each compensated child, whether the file has one or not.
  `Player_Adult_1st` (13 bones, sleeves among them) and nine clips of `Npc_Kokiri_WC_Saria` (eyelids among them) rescale a parent without a child track.
- The 510 `Model/Npc_*.anim.bfres` files hold only compact cubic curves.
  The second number of a key fits a slope per frame: over 41 million keys its ratio to the neighbouring keys' finite difference has a median of 0.99.
- A clip that has no track for a bone leaves the bone at its rest pose.
  `Npc_Gerudo_GEU_Ganondorf_Child_1stModelPose` is, despite its name, 2,400 frames of movement.
  A mesh that spans both hands changes size by 4 times in it, which `skin-check` reports as posed bounds growing.
