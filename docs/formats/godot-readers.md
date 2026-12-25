# Godot spike

The native viewer in `godot/` does not add a format.
It ports the readers already described above (BYML, SARC, zstd dictionaries, BFRES 10 / FMAT `0xB0`, meshlets, BNTX block-linear, TSCB / `.hght`).
Longshot was checked again before the texture search changed: `content.model` is in `has()`, `gfx.textures` is not, and both are in-game APIs.
`docs/modding/assets.md` still says the material's texture name is a file under `Tex/`.
The viewer also opens `Model/<prefix>.Tex.bfres`, which that page does not describe.
The spike never launches the game.
See [godot-spike.md](../godot-spike.md).

The project generator in [godot-project.md](../godot-project.md) uses those same readers.
It writes the FSKL bind pose (bone name, parent, local translation, quaternion or the Euler flag `0x1000`, scale) into a Godot `Skeleton3D`, and it reads FSKA into that skeleton's `AnimationPlayer`.
Longshot was checked first: `content.model` is a static model plus `Tex/` textures, `has()` has no animation getter, and `gfx.world` / `gfx.shader` are in-game.
Nothing published there returns curve keys.
The FSKA layout below is the public Switch header used by BfresLibrary for major 9 and 10 (file index at `0x58` / `0x60`, an 80-byte `FSKA` header, a 56-byte bone track, a 48-byte curve).
Version 10 keeps those outer headers.
Retail v10.4 also uses compact curve keys, described below.
The original checks used a hand-built linear translation.
Material (`FMAA` / `FSHU`), bone-visibility, and shape curves are not read.
Playback is stored at 30 frames per second, which was not measured on a retail file.
Cubic keys are sampled as Hermite (value, out-slope, in-slope) and Godot then plays those samples linearly.

A texture name that misses an exact `Tex/<name>` file is also opened when a shorter file stem (at least 6 characters) sits inside the name, or the name's stem sits inside the file.
That covers a loose `.bntx`, a pack member, and a `Model/*.Tex.bfres` companion.
The first image whose name matches, or whose name contains both the stem and `Alb`, is the one used.
At most eight files are opened.
`CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb` can live in `Tex/CmnTex_Rock.bntx`.
That rule matches the preview's bundle search.
It was not counted in a retail `Tex/` listing.

BC4 (`0x1D01`, 8 bytes a block) and BC5 (`0x1E01`, 16 bytes a block) upload as RGTC.
They are still not albedo.
A `.mate` blend byte other than 0 or 0x7f is that byte over 255, and 0x7f alone is halfway; the chosen index stays on material A unless the weight is 128 or more.
A gyaml ending in `_DropFixed_<digits>`, `_<digits>`, or a single trailing letter (the remainder at least 8 characters) is also looked up without that suffix, and `Pack/Actor/<stem>.pack` is opened for each of those stems.
`Land_Graveyard_Plants_A_08` therefore tries `Land_Graveyard_Plants_A` and `Land_Graveyard_Plants`.
That suffix rule was not counted in a retail `Model/` directory.
`HrlField_Note_15`, a name containing `AppearPoint`, and `MiniGame_Supporter` are markers and are not drawn.
A `Land_` plant is not a marker.

A model whose every part has no UVs and no texture name, and whose largest part spans 8 m or more, is a terrain proxy (`KokiriForest_01`).
A single part with no UVs, a span of 8 m or more, and a thickness of at most `max(1 m, 4% of the span)` is a flat untextured slab (the field sheets the 24-vertex bounds box missed).
The omit line names the gyaml, the shape, and the material.
A part that has UVs stays, so a cliff that is only missing `CmnTex_*` is still drawn.

One behaviour is worth stating next to the version-10 material notes.
`sample_v10_bfres` stores the sampler count at FMAT `+0xA2` and the texture count at `+0xA3`.
Longshot `host/bfres_edit.c` reads the texture-name count from `+0xA2`.
The C# reader takes the longest real name list among `+0xA2`, `+0xA3`, and the sampler dictionary.
That is the rule the synthetic v10 fixture passes.
It is not a new retail measurement.

## What the readers rely on

No new retail layout was measured for the Godot spike or the Godot project generator.
The FSKA section below is the public Switch v9+ header, checked with a hand-built clip, not with a retail file.
The native reader uses the layouts already written up, and these:

BFRES here is little-endian Switch, version word major 10 (`0x000Axxxx`).
Version 10's FMDL has the material array and then the material dictionary, with no reserved qword between them.
`+0x48` is a different pointer.
FMAT is `0xB0` bytes.
Name is `+0x08`, texture-name pointer array `+0x20`, sampler dictionary `+0x38`, render-state string array `+0x40`.
The byte at `+0xA2` is the texture-name count in Longshot's editor (`host/bfres_edit.c`).
Files written as samples store the sampler count at `+0xA2` and the texture count at `+0xA3`.
Render-state slot 10 is cull (`front` / `both`), slot 11 is the alpha mode.

Vertex attributes carry a big-endian ushort format id at `+8` (`_F32_3` is `0x0518`, `_F32_2` is `0x0517`, `_SN10` is `0x020E`, `_UN10` is `0x000B`).
Snorm8 divides by 127.
`0x0209` is two such numbers; one shape in the dump uses it (a cracked-glass piece of `Land_HrlCity_SceneConnectProp_A_01`).
SN10's sign bit is `0x200` and the scale is 511.
UN10 divides by 1023.
`_i0` holds palette slots, as stored integers and not 0–1 colours.
A model with more than 256 slots stores them in 16 bits.
See [bone indices](models.md#bone-indices-and-the-shapes-bone-table).

Godot 4.7 sizes a compressed mip chain through 1×1, and each level is at least one block, including 2×2 and 1×1.
It counts `floor(log2(max(width, height)))` extra levels: 341×341 BC7 is 158416 bytes, 512×512 DXT1 is 174776, 171×171 DXT1 is 20040.
A chain that stops on the first level that fits in one block is 8 or 16 bytes short of that.
Those lengths come from Godot's error text, not from counting offsets in a retail BNTX.

Packed meshlets are BFRES `0x000A0400` with FSHP flag `0x10`.
The bit layout is the one NupExplorer published.
Skin count other than 0 is not decoded.

FSKA, for BFRES major 9 and 10, is the public Switch layout.
The file's skeletal-animation values are the u64 at `0x58` and the dictionary is the u64 at `0x60` (absolute).
Each clip is 80 bytes and starts with `FSKA`.
Flags are the u32 at `+0x04`.
Then seven u64s: name, path, bind skeleton, bind-index array, bone-anim array, user-data values, user-data dictionary.
`+0x40` is the frame count (i32), `+0x44` the curve count, `+0x48` the baked size, `+0x4C` the bone-anim count (u16).
Loop is flags bit 2.
`(flags >> 12) & 7 == 1` means Euler XYZ; otherwise the rotation is a quaternion.
A bone track is 56 bytes: name u64, curve array u64, base data u64, 16 reserved bytes, flags u32, then the begin-rotate / begin-translate / curve-count / begin-base-translate bytes and the curve start i32.
A curve is 48 bytes: frame offset, key offset, flags u16, key count u16, anim-data offset u32, start / end / scale / offset / delta floats.
Frame type is flags bits 0–1 (float, signed Q10.5, byte).
Key type is bits 2–3 (float, int16, sbyte).
Curve type is bits 4–6: 0 is cubic (four elements: value, out-slope, in-slope, delta), 1 is linear (two), anything else is a step (one).
The value is `offset + key[0] * scale`, and a scale of 0 is treated as 1.
Cubic slopes are multiplied by the frame span and evaluated as Hermite.
Anim-data offsets: scale `0x04` / `0x08` / `0x0C`, translate `0x10` / `0x14` / `0x18`, rotate `0x20` / `0x24` / `0x28` / `0x2C`.
Base data (flags bit 3 scale, bit 4 rotate, bit 5 translate) fills channels that have no curve.
Bind indices are one u16 per bone track.
This was not measured on a retail FSKA.
`FMAA`, visibility, and shape curves are not read.

Skin weights are stored beside the positions.
Skin 0 puts weight 1 on the shape bone (`0xFFFF` means none).
Skin 1 and above read `_i0` and normalize `_w0` (a U8_4 weight is the byte over 255).
Skin counts 5-8 also read `_i1` and `_w1`.
`_i0` is a slot, not always a skeleton bone.
The FSKL matrix list is smooth entries first (u16 at `+0x3A`) and rigid entries after them (u16 at `+0x3C`), which is the order BfresLibrary publishes.
FSHP keeps a separate skin-bone table (the u64 after the mesh array, major 9 and up).
The shape table lists bones, and reading each index through the palette lands inside it ([bone indices](models.md#bone-indices-and-the-shapes-bone-table)).
Only a file without that proof has the other readings (raw index as a bone, shape table, rigid half) scored by posed bounds.
A skin-count of 0 or 1 stores the vertex in that bone's space and is baked into model space when the bone has a rigid-matrix index.
A smooth vertex (skin count 2 or more, or a bone with rigid index -1) stays in model space so the rest pose does not move it a second time.
Bone flag `0x800000` is segment-scale compensation (`T * inverse(parentScale) * R * S`); that is folded into the Godot rest locals and into the clip keys.
Godot's formula is `poseWorld * inverse(restWorld) * vertex`, so a wrong index looks correct at the bind pose and explodes once a clip moves the bone the index actually names.
`ocarina-forge-godot skin-check <dump>` walks every catalog model and prints the ones whose posed extent grows past three times the rest extent, whose rest vertices sit more than 1.25 m from the bone they name, or whose indices fall outside the skeleton.
A small accessory on a large skeleton can trip the distance check, as can any large static map piece.
The viewer still draws the baked mesh and does not play the curves.

BNTX BC7 is `0x2001` (UNORM) or `0x2006` (sRGB).
The blocks are the same; the sampler's colour space is not.
16-byte blocks on Switch 2 use a different GOB order from Tegra X1: bit 5 is y1 and bit 6 is x0.
BC1, BC4, and 4-byte height samples stay on Tegra X1.
A desktop upload should keep BC7 compressed.
BC4 is `0x1D01` (8 bytes a block, one channel) and BC5 is `0x1E01` (16 bytes, two channels).
Neither is an albedo.

TSCB: world scale is the float at `+0x10`, height scale at `+0x14`, tile count at `+0x38`, and `+0x78` is a relative u32 to the tile table.
A tile stores centre x, centre z, and edge, and the name at `+0x60` (relative).
`.hght` starts with `TARB` when wrapped; the u16 at file `+10` is the header size and the rest is zstd.
Unpacked, `+0x2C` is a relative offset to the height block and `+0x30` is its size.
The grid is 260×260 float32, row along z, with two samples of border before the tile's 257 and one after.
A block whose size is exactly `257*257*4` is linear and has no border.
Otherwise it is block-linear, log2 4.
An exact 0 is a hole, not ground at the origin.

A banc actor is one `Actors` entry: `Gyaml`, `Hash` (u64), `Translate` and `Rotate` and `Scale` as `[x,y,z]` or `{X,Y,Z}`.
Rotate is radians, extrinsic XYZ (`Rz·Ry·Rx`).
`Ry` of +90° takes local +X to world −Z.
Placement for the field is `Banc/HyruleField/HyruleField_Child_Static.bcett.byml` plus the `_Dynamic` sibling.
The terrain scene name and origin are `TerrainSceneName` and `TerrainScenePosition` on `Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml`, following `$parent` (strip a leading `?` and `Work/`, `.gyml` to `.bgyml`, try `.zs`, at most 8 deep).
