# Materials and textures

## BFRES materials (version 10)

Version 9 FMAT blocks are `0xA8` bytes and keep the Wexos field order (texture names at `+0x30`, sampler dictionary at `+0x48`, counts at `+0x9C` / `+0x9D`).
Version 10, which is what the Switch 2 dump reports, is `0xB0` bytes:

| Offset | Field |
| --- | --- |
| `+0x08` | name pointer |
| `+0x20` | texture-name pointer array (one u64 string per texture) |
| `+0x38` | sampler-name dictionary (`_a0`, `_n0`, `_rgh0`, `bake0`, … in the same order as the textures) |
| `+0x40` | render-state string pointer array |
| `+0xA0` | u16, 0 or 1 on these files. Not the length of that array |
| `+0xA2` | u8 texture-name count. Longshot `host/bfres_edit.c` `tex_array` reads this byte (`*count = file[material + 0xA2]`). Files written by `sample_v10_bfres` store the sampler count here unless `counts` is `longshot` |
| `+0xA3` | u8 texture count on those samples. `0` when the count lives at `+0xA2`. A `1` here with a longer array at `+0xA2` is only the first texture |

The render-state array is 31 fixed slots of string pointers, not the version-9 `gsys_*` records.
The walk stops at a null pointer or a pointer that is not a BFRES string (u16 length, bytes, NUL).
An empty string is a real slot and does not stop the walk.
Index 10 is cull (`front` or `both`), index 11 is the alpha mode (`opaque`, `mask`, `translucent`, `custom`), and index 15 is the alpha test (`true` on a mask).
Albedo is `_a0`, then `_a1` or `_a2`.
A material whose samplers are only `tc` / `ta` (runtime names `MaterialAlb` / `MaterialCmb`) takes a layer of the ground's array: see **Ground pictures on models** below.
Version 10 has no render-info dictionary at the version-9 offsets, because `+0x18` and `+0x20` are the texture list.
Other qwords in the header are checked for a BFRES string dictionary.
When that dictionary is missing, `Mt_Sand_Kokiri_Cliff` uses layer 16 and the log says the index is a guess.

### Sampler usage and where the texture file lives

This was checked against Longshot before the matcher changed.
The sources are `editor-mod` commit `73641e623ea7ec33826e954ea1be055f703fd30f`:

- `modapi/packages/api/longshot.d.ts` exports `has(feature: Feature): boolean`.
  `Feature` includes `content.model`.
  It does not include `gfx.textures` or any sampler-slot name.
  `has` returns false for an unknown name.
  `content.model` describes a `ContentModel` as `{ id, file, textures?: (string | ContentModelTexture)[] }`.
  Those textures are served as `Tex/<file name>` (a `.bntx.zs`, or a PNG made into one).
  The generated comment says every texture the materials name has to be the mod's or the game's.
  The schema hash in that file's header is `fed56c17d27826ec14733e83957372c778c12c344a51292c0052cc7b6adbeba97`.
- Modding API Spec revision 4 (2026-11-19), sections 6.3 and 6.4.
  Texture packs ask for permission `gfx.textures`.
  A script mod cannot ask for that permission yet, and it is not a `has()` feature in the type list above.
- `docs/modding/textures.md` and `docs/dev/reference/content.md`.
  One texture per file.
  Names match without regard to case.
  The short form is used when only one file has that name; otherwise the long form is `<file>/<name>`.
  `_Alb` is colour, `_Nrm` is the normal, `_Rgh` is roughness, `_AO` is ambient occlusion.
  Item icons are `UI/Tex/Icon/<name>.bntx.zs`.
  The menus' and the map's are together in one file, `UI/Layout2Archive/Common.Product.<version>.<platform>.bntx.zs`: many textures in one BNTX.
  A picture there with one channel (BC4) is a mask, which the menus give a colour: Forge writes it in white, with the channel as its alpha.
  `GameIconReader.cs` reads both, for the [icons in a project](../features/your-own-screens.md#the-games-icons).
  A mod names those of up to 256 dots a side (`mapIcon`), and 14 larger ones (`uiTexture:<name>`, `UI_TEXTURES` in Longshot): `GameIconReader.FrameNames` has the 14.
- Longshot stores named texture replacements under `romfs/Tex/`.
  Shared component files can live in `Pack/ResidentCommon.pack.zs`.

The API does not name BFRES sampler slots.
`_a0` is the FMAT sampler dictionary, in the same order as the texture-name array at `+0x20`.
The `+0x10` block's sampler-index list (the bytes after the attribute names, or `samplerIndices` when the count bytes at `+0x44` / `+0x45` match) says whether this variation samples that slot.
`0xFF` means the sampler is not used.
That number is not a texture remap.
The dictionary entry stays paired with the texture at the same index.

Forge looks up the texture name the material stored, in this order:

1. An image embedded in the bfres, under that name.
2. A loose `.bntx` or `.bntx.zs` anywhere under the romfs.
   The match is case-insensitive, including the suffix (`.BNTX.ZS` is the same stem).
   When several files share a stem, `Tex/<name>.bntx.zs` wins, because that is the path the game opens.
   A nested `Tex/<folder>/`, `UI/Tex/`, `Effect/`, or `Banc/` file is used when `Tex/` has no file with that stem.
3. The actor pack `Pack/Actor/<Gyaml>.pack.zs` for the model being opened, if it contains a `.bntx` member with that stem.
4. Shared packs that sit directly in `Pack/`: `ResidentCommon`, then `Bootup`, then the other packs.
   `ZsDic` is not a texture archive.

A banc is a placement BYML.
It does not contain textures.
Step 2 still finds a `.bntx.zs` that was stored under `Banc/`.

`_a0`, then `_a1` and `_a2`, are the albedo slots.
A normal, mask, roughness, or bake bound there is skipped.
When that list is empty, a bound texture whose name is albedo, or whose slot name says albedo, diffuse, or base colour, is still tried.
A sampler name that is not in that table and is not a known non-color slot (`_n0`, `s0`, `_b0`, and the rest) is still the colour: `content.model` does not publish slot names, and a character texture is often `Mt_Skin` with no `_Alb` suffix.
`bake0`, `bake1`, `_b*`, and a texture named `CmnTex_Bake*` are not that fallback.
They are lightmap placeholders.
Runtime `tc` / `ta` and the names `MaterialAlb` / `MaterialCmb` are not that fallback either.
Which layer of them a material takes is one of its numbers, not in its name (**Ground pictures on models**).
Known non-color slots are not a fallback either.
A BC4 image (`0x1D**`) is one channel and a BC5 image (`0x1E**`, including `0x1E01`) is two channels.
Neither is an albedo or a blend layer, and a normal slot (`_n*`) is not one either.
JPEG and PNG fallbacks of an ASTC albedo stay colour.

Sampler matches use the exact name the winning slot bound.
Fallbacks use a matching `_Alb` or `_Albedo` stem when the exact binding is unavailable.

A character shape can store vertex colours and still name an albedo.
The colours are a tint.
They are a rock mask only on the material whose texture name is the rock.
`Model/Npc_Goron_GOU_Biggoron.Npc_Goron_GOU_Biggoron.bfres.zs` has six materials: `Mt_Hair` (it also stores vertex colours), `Mt_Skin`, `Mt_Eye_Inner`, `Mt_Face`, `Mt_Rock`, and `Mt_Teeth`.
Each one names its own texture.
There is no retail bfres in this workspace, so those names are the ones the inspector showed, not a dump of the file's texture strings.
The skin file `CmnTex_Chara_Mt_Skin_Npc_Goron_GON_001_Alb` and the rock file `CmnTex_Chara_Mt_Rock_Npc_Goron_GON_001_Alb` are different images.
This checkout has no romfs, so neither file was decoded to PNG here.
A reference of the character shows a smooth yellow body, with grey rock only on the back and shoulder.

Longshot's `content.model` does not list sampler slots, mask channels, or tint uniforms.
`has()` includes `content.model` and does not include `gfx.textures`.
What the host does publish, in `host/bfres_edit.h` and `tex_array` in `host/bfres_edit.c` on `editor-mod`, is that a version-10 FMAT names its textures with the string-pointer array at `+0x20` and the count in the byte at `+0xA2`.
`docs/modding/assets.md` says those strings are the files under `Tex/` (`Mt_Body_Animal_Cucco_Alb`, and `CmnTex_...` for a shared one).
Forge used to read the texture count from `+0xA3` and the sampler count from `+0xA2`.
When `+0xA3` was a short count, the only name kept was the first pointer.
On the eye that first pointer is the normal, so the albedo never entered the bind list.
A sampler outside the `_a0` table, with a texture name that does not end in `_Alb`, was then dropped as well.
The string pool still held every Goron albedo, and a token from the model name (`goron`) matched all of them, so the first file in that pool was applied to every material.

When the shape index misses, Forge still uses the materials in the file.
One material is that material.
Several materials match only a shape whose name shares a token with the material.
A missed index used to give every unmatched shape the first material whose image loaded.
If the sampler list has no albedo, names are taken from shader-option strings, the shader-assign map, and `_Alb` strings in the file, and a name has to share a token with that material when the file has more than one material.
Shader parameters that decode as floats or a texture SRT are not texture names.
A float param whose name is a const colour, albedo colour, or base colour is a tint, and version 10 stores that on the material.

**Hair without a picture** (2026-12-24).
Hair materials have `ns_expression_evaluate_graph` `2979515529` (135 materials) and two colours, `ns_param_color0` and `ns_param_color1`.
Link's as a child names `Player_Child_Hairs_Alb`, which is nowhere in the dump; only its masks are.
Forge then draws it in the colour between the two.
How the game mixes them is not known.

**Tints** (read on the dump, 2026-12-22).
Many pictures are pale because the material colours them: `CmnTex_Map_CityPartsRoofA_Alb`, a light grey slate, is on the red, brown, blue, and black roofs of Hyrule Castle Town.
In a version-10 FMAT, `+0x10` points to the shader block.
Its first pointer is a layout, with the parameter list at `+0x20` (24-byte entries: a name hash at `+0x08`, the value's offset at `+0x10` and type at `+0x12`, 15 being four floats), the dictionary of option names at `+0x40`, and the parameter count at `+0x4A`.
The shader block's `+0x30` points to the option values as strings, `+0x38` to the 16-bit index of the option each value is for, and `+0x48` holds the count of values.
The on/off options come first in that count, `+0x46` holds how many, and they are bits at `+0x28`.
A material that sets every option of its layout has no index list (`+0x38` is 0): its values are in the order of the names.
Of the 17,426 materials in the `Land_` models, more than 2,100 are like that, and Forge read none of their options until 2026-12-22, so the fountain and the dome of Hyrule Castle Town as seen from Hyrule Field were white.
FMAT `+0x58` points to the parameter values.
Names are 64-bit hashes; `Shader/ExternalBinaryString.bfres` has the hashes and the names in the same order.
The hash itself was not identified.

A material's colour is a small formula.
`ns_albedo_select` 200 takes the result of operation 0, and `ns_expression_evaluate_graph` says which formula that is.
These were first worked out from what their materials hold, then all seven were confirmed in the game's compiled shaders (see **Model shaders** below):

- `4056943199`: `_a0` times the vertex colour `_c0` (`ns_operation0_operand_b` 300).
  All 407 landscape shapes with it have a `_c0`, and none of the other graphs sets that operand to 300.
  `_c0` is linear.
  Some are stored above 1 (up to 5.36), and the pixel shaders hold them to 0 to 1 as they read them.
- `4260383445`: `_a0` and `_a1` blended, with `ns_param_color1` multiplying `_a0` and `ns_param_color0` multiplying `_a1`.
  On the mossy roofs the first is a dark red (0.39, 0.14, 0.09) and the second a green (0.37, 0.71, 0.37).
  Here `_c0` is a mask and not a tint.
- `1967602002`, `2819834584`, `2930859018`, and `241563724`: two pictures again, some with a noise picture (`_gn0`) and colours for dirt and edges after the first two.
  `ns_param_color0` and `ns_param_color1` go with the same pictures as above: on the shared slate `color1` is a roof colour in every material (one repeats 0.39, 0.14, 0.09), on `CmnTex_Map_CityPartsWoodA_White_Alb` a wood colour, while `color0` is greenish where `_a1` is moss and tan where it is a broken edge.
- `3861358452`: `_a0` times `_c0` where `_gn0` is white, as on the painted shutters (`CmnTex_Map_CityParts_PropsA_White_Alb`).
  Its mask is black on hinges and worn edges.
- `3024184722`: `_a1` over `_a0` by the alpha of `_a1`, with no tint.
  Only the big owl (`Npc_U_Kaepora`) has it, for feathers and fur: `_a0` is the pale, cut-out tuft and `_a1` the pattern of the whole body.
  `_a1` is looked up with the second UVs, `_u1` (`ns_texcoord1_mapping` 1).
  His cut-out comes from the alpha of `_a0` alone.
- `1399555324`: `_a1` over `_a0` by the alpha of `_c0`, with no tint and `_a1` on `_u1` again.
  In 85 landscape and object models of 5,908: sand on the ledges of Zora's River, the houses and cliffs of Kokiri Forest, the ranch.
  Drawn without `_a1`, those ledges were streaked, because `_a0` is stretched where `_a1` hides it.

The shaders multiply the sampled picture by the colours as they are, so both are linear.
Forge's Godot project draws all of these the ground's `1953008850`, and the blends with ground pictures below with a shader of its own that does the same math (`MaterialMix`, `LayeredShaderText`).
The viewer only tints the base picture.
Other graphs keep their pictures as they are.

**Ground pictures on models** (read on the dump and in the compiled shaders, 2026-12-22).
427 materials in `Model/` have the ground's array `Tex/MaterialAlb` as a picture, 8 of them the ground itself (`TeraTerrain`): the steps, floors, and gates of Dodongo's Cavern, the tops of walls, sandbags.
`ns_texture0_sampler` is what the first picture is, `_a0` when it is 0 and the array when it is 100.
`ns_texture4_sampler` says the same of the picture that is blended over it.
The layers are whole-number parameters (type 4), `ns_param_texture0_array_index` and `ns_param_texture4_array_index`, counted from 0.
The number in a name such as `Mt_TerraMaterial_037` is mostly one more than the layer (36), but not always: `_014` has layer 14 and `_029` layer 6.
Each layer holds a height in alpha.

- No graph (87 materials): the layer as it is.
- `4056943199` (3): the layer times `_c0`.
- `176268057` (104): two layers, blended with the formula of `4260383445`.
  The heights are the alphas of the two layers.
- `1308668942` (224): a picture of the material's own, `_a1`, over a layer.
  Its height is the blue of `_rah1` and the layer's the alpha.

25 of the last kind put one of the two pictures on coordinates with mapping 100, as `TeraTerrain` does for both, which is not worked out.
Forge draws only their own picture.
Five see-through materials keep a flat colour, because the alpha there is a height and where they are see-through is not worked out.
The layer goes by the name `MaterialAlb#36` in Forge (`GroundPictures`).

**Metal** (read on the dump, 2026-12-22).
`ns_metalness_select` and `ns_roughness_select` say where a material's metalness and roughness come from.
One digit is a picture of the material: of 560 with `ns_enable_metalness` in the models of Hyrule Castle Town and some others, 428 take the metalness from `_mt0` that way (`..._Mtl`, BC4), and 482 the roughness from `_rgh0` (`..._Rgh`).
Numbers from 100 are formulas and constants, not worked out.
The base picture of bare metal is nearly white: `CmnTex_Map_CityPartsMetal_A_Alb`, on the chimney tops of Hyrule Castle Town, is about 0.83 grey.
Many materials of wood or cloth carry a metalness picture that is black.
Forge reads the two pictures (`MaterialMetal`) and leaves them out where there is no metal.

**Model shaders** (read on the dump, 2026-12-22).
`Shader/Model.Product.110.product.Nin_Ounce_NVN2.bfsha.zs` is an `FSHA` file, version 9.1.1, with two shading models.
Nothing in Forge reads it.
For the first, `model`, with absolute offsets:

- `0x2B8`: 243 static options of 40 bytes, names in the dictionary at `0xDE99D0`.
  An option has the dictionary of its choices at `+0x08`, the default choice at `+0x1A` (16 bits), a mask at `+0x20`, and the key word and shift at `+0x24` and `+0x25`.
  Five dynamic options follow at `0x28B0` in the same form.
- `0x1714C8`: 23,346 keys of 22 32-bit words, one for each program.
  `(word & mask) >> shift` is the choice.
  A material's options, with defaults for those it leaves out, pick its program.
  Each of the materials looked at had one best match, differing only in the alpha test, the display face, and the skinning weight that the material does not give.
- `0x4848`: programs of 64 bytes.
  `+0x00` points to the sampler slots (vertex and pixel, 32 bits each), `+0x10` to the uniform block slots, and `+0x20` to the variation in the `BNSH` at `0xF7D000`, whose offsets are from its own start.
- `0x3DB8`: the members of `gsys_material`, 16 bytes each, names at `0xDEBDB8`.
  The value at `+0x0C`, less one, is the offset in the block: `ns_param_color0` to `color5` are at `0x80` to `0xD0`.
- Code is NVIDIA machine code of 16 bytes an instruction, after a header of 0x80 bytes.
  In pixel code, a picture's handle is `8 + 2 * slot`, the slots being in the order of the material's own samplers, and `gsys_material` is constant buffer 5.

What the pixel shaders do, before wetness and light, where `overlay(base, x)` is `2 * base * x` for a base under 0.5 and `1 - 2 * (1 - base) * (1 - x)` above:

- The blend of two pictures is `mix(_a1 * color0, _a0 * color1, t)`.
  With `h0` and `h1` the blue of `_rah0` and `_rah1` (or `_rmh0` and `_rmh1`), or the alpha of a ground picture, `h = scalar0 + (h1 - 0.5) * scalar2 + (_c0.r - 0.5) * scalar3` and `w = clamp(scalar1, 0.01, 1)`, `t` is `clamp((h0 - h) / w, 0, 1)`.
  In `241563724` `h0` is 0.5.
- `1967602002`, `2819834584`, and `2930859018` then overlay a dirt colour.
  It starts as `mix(color2, color3, n)` and is drawn towards 0.5, which changes nothing, by `ns_param_vector0` red and by `_c0` green.
  `n` is the red of `_gn0`, stretched from `x..y` to `z..w` and held there: by `color4` in `1967602002`, by `ns_param_vector1` in `2930859018`, and not at all in `2819834584`.
  In `2930859018`, with `s = _c0.b * 2 - 1`, the dirt then goes to `mix(0.5, color4, n)` by `s` above 0, and to `mix(color5, 0.5, n)` by `-s` below.
- `3861358452` is `mix(_a0, _a0 * _c0, _gn0)`.
- `2486371964` is `overlay(_a0, dirt)` with no tint, the noise stretched by `color4`.
  A material with no graph, operand 300, and `ns_overwrite_surface_graph` `1408049530` (`CmnTex_Map_CityPartsPlasterB`) is `overlay(_a0 * _c0, dirt)`, with the green of the second vertex colour `_c1` for the dirt's strength.
  Forge draws it without the dirt.
- `1953008850`, on the ground, blends `_a0 * color1` and `_a1 * color0`, then darkens patches.
  With `H = max(h0, h)`, `w = clamp(vector0.y, 0.01, 1)`, and `a = vector0.x + (_c1.r - 0.5) * vector0.z`, it multiplies by `mix(color2, 1, clamp((H - a - max(0, vector1.x)) / w, 0, 1))` and by `mix(color3, 1, clamp((H - a) / w, 0, 1))`.
- `184473173` has no tint: its picture is used as it is.
- A shape's constant (`0xF0` of buffer 4) also scales some of these.
  It was taken as 1, which leaves them as written here.

`_a0`, `_n0`, and `_rah0` are looked up at `ns_tex_mtx0` times the first UVs, `_a1` and `_rah1` at `ns_tex_mtx1`, and `_gn0` at `ns_tex_mtx2` (in `3861358452` at `ns_tex_mtx0`).
`ns_texcoord0_mapping` to `2` choose the UVs, 0 being the first set.
A few materials choose others, and Forge leaves out the layer that needs them.
An `ns_tex_mtx` is parameter type 30: a mode (0 in all that were read), then five floats for scale u and v, rotation, and shift u and v.
Most are the identity.
Forge puts the others together the way Maya does, which is not confirmed.

The slots of the vertex colour were matched by what the formulas do with them, not read from the vertex shader.
No result was compared with the running game.

Rock materials can combine albedo with a constant color or vertex color.
A varying `_c0` alpha may be the mask.
A low-variation vertex color can instead be ambient occlusion.
A second albedo can represent moss.

`CmnTex_Chara_Mt_Skin_Npc_Goron_GON_001_Alb` is already a yellow-tan albedo (mean RGB about 164, 119, 52).
`CmnTex_Chara_Mt_Rock_Npc_Goron_GON_001_Alb` is grey-brown (about 84, 74, 59).
Every slot colour on that model is white, so no tint is applied.
The flat geometry file (`?flat=1`) used to keep two materials: hair stayed separate because it is double-sided, and Body, Face, Eyes, Rock, and Teeth collapsed onto one material because they share a white colour and have no image.
The writer deduped by image, colour, and sidedness.
The page then wrote each texture onto that shared material, and the last write (the rock) painted the whole body.
A flat mesh now keeps one glTF material per shape key (`Body_low:5`, `RockSmall_Body:4`).
A mesh that already carries an image still shares a material with the same pixels.
The page also clones a material object when one object is shared by two shape keys, so an older cached glb cannot paint them all with the last image.
The geometry cache prefix is `models-67`.

Longshot `docs/modding/assets.md` says the names the materials give (`Mt_Body_Animal_Cucco_Alb`, and `CmnTex_...` for a shared texture) are the files under `Tex/`, with `_Alb` for colour.
It does not describe a `.Tex.bfres` companion.
Retail actors still share a texture archive.
Forge also opens `Model/<prefix>.Tex.bfres` (and `_Tex`) and `Pack/Actor/<prefix>.pack.zs` for a prefix of the model project.
`Npc_Goron_GOU_Biggoron` therefore searches `Model/Npc_Goron_GOU.Tex.bfres.zs` and `Pack/Actor/Npc_Goron_GOU.pack.zs`.
The actor gyaml `Npc_Goron_Biggoron_Adult` does not contain that project, so the texture request has to be given the model path.
Images in the companion bfres are used under the name the material stored.
A loose `Tex/<name>.bntx.zs` still wins when it exists.
`CmnTex_...` is that same name, not a different root.

Companion `.Tex.bfres` files are searched as texture archives.
A failed texture search and an unbound material are distinct cases.

These stay a flat colour on purpose: a terrain proxy (no textures and no UVs), a shape that has vertex colours and no texture name anywhere, a runtime `tc` / `ta` material, a material whose samplers are only normals or masks, a magenta placeholder, a block format that is not a colour, a name that is in none of the places above, and a rejected water albedo, which stays the faint translucent sheet rather than a generated ripple.

Use `_a0`, then `_a1` or `_a2` for color.
Untextured visible water sheets use the shared Godot water material.

**Cubemap models** (read on the dump, 2026-12-22): Hyrule Field, Kakariko, Kokiri Forest, Lost Woods and the child Market each place one `Land_<map>_CubemapModel_A_01` near the origin.
It is one mesh (`Cubemap_Model.*.bfres`; Hyrule Field's is 18,258 triangles, painted from `Land_Cubemap_Alb`) that repeats the whole map crudely, with blobs for tree crowns, and has no collision.
By its name it is what the game's reflection pictures are taken of; that it is not drawn in play is inferred, not checked.
Forge does not draw it, nor `Mt_CubemapOnly` shapes.
The broadleaf trees under its blobs (`Land_Tree_GenericBroadleaf_A_*`) have only trunk and branches in their models: their leaves come from the [foliage files](foliage.md#foliage).

**Wheat cards** (read on the dump, 2026-12-22): the child and adult Hyrule Field static bancs place 40 `Land_HrlField_FarWheat` between them, each one curved, one-sided, see-through card of 18 vertices, about 19 m long and 2.7 m tall.
The wheat itself is foliage (see "Foliage"), and all 20 cards of the child map have some within 10 m.
That the card is only a backing for it, for the far view, is inferred.
From near it is a dark streak on the grass, seen from one side only, so Forge leaves it out of a map.
An export does not remove it from the game.
Most other `Far` actors are real scenery (mountains, the castle, cliffs) and are drawn.

Black boards, dark planes, shadow boards, and black fades are helper meshes, not the tree's albedo.
The names in the Lake Hyrule retest are `BlackBoard` / `Mt_BlackBorad_Room` (the file spells it Borad), `pPlane1` / `Mt_DarkPlane`, `ShadowBoard` / `Mt_ShadowBoard`, and `VFX_BlackFade` / `Mt_Etc_LakeHrl_VFXBlackFade`.
Longshot's `has()` list still has `content.model` and does not name these materials, a blend equation, or a multiply slot.
The render-state strings this file already reads are index 10 (cull), index 11 (opaque / mask / translucent / custom), and index 15 (alpha test).
No other slot has been identified as the blend equation, so these planes are not given a guessed multiply.
They stay in the glTF (`extras.helper` is `fade`, `board`, `dark`, or `shadow`) and the view hides them until **Helpers** is on.
The old omit looked for `fadeblack`.
That is not a substring of `BlackFade`, so the planes were drawn.
They have no `TEXCOORD`, the batch drops the map, and the flat material is an opaque sheet.
That sheet is the black blotch over the tree and the ground next to it.
`Land_LakeHrl_Tree_A_01` is not in this checkout, so its albedo was not opened.
The slot rule is unchanged.

A two-layer material (`_a1` over `_a0`, masked by `_c0`) is not drawn by the albedo colour node.
The editor loads `?flat=1`, which has no texels.
That file used to write `extras.blend` and `COLOR_0` only when the overlay image was packed into the same glb.
On the flat path the image is absent, so the mask and the blend extras were dropped.
The texture manifest still named the overlay, and the page stored it on `blendMap`, but `attachBlend` requires `userData.blend` and the vertex mask.
Neither was on the mesh.
`attachAlbedo` then sampled `material.map` alone.
The flat file now keeps `extras.blend` and `COLOR_0` without the overlay image.
The manifest still brings both images.
The albedo colour node does not replace a material that has a blend plan.

On `Land_LakeHrl_Island_E_05`, a white surface with black blotches was traced to `CmnTex_BakeDefault` bound as `bake0`.
It is BC5 UNORM (`0x1E01`) and is a bake lightmap.
The cliff uses `_a0` with `UmeCliff_B_Near_Alb`.
Treat bake samplers separately from color.

BC7 colour space follows the NVN channel nibble, the same rule already used for BC1 (`0x1A01` UNORM, `0x1A06` sRGB) and ASTC (`xx01` / `xx06`).
`0x2001` is BC7 UNORM and is written as vkFormat 145.
`0x2006` is BC7 sRGB and is written as vkFormat 146.
The block bits are the same either way. three picks `bc7-rgba-unorm` or `bc7-rgba-unorm-srgb` from the texture colour space, not from the vkFormat alone.
Albedo used to force sRGB for every BC7 file, so a UNORM block was sRGB-decoded: a stored 0.5 becomes about 0.21 linear, midtones crush toward black, and a texel that is already 1 stays white.
A 146 file is sampled as sRGB.
A 145 file is sampled as linear.
JPEG and PNG fallbacks stay sRGB.
Normal and ORM maps stay linear.

## BNTX

16-byte elements (ASTC, BC2, BC3, BC5, BC6, BC7) are read in the Switch 2 GOB order: bit 5 is y1 and bit 6 is x0.
So are BC1 and BC4 (8 bytes) and the terrain's 4-byte samples (2026-12-22; Forge read them in the Tegra X1 order before).
See [texture layout notes](../textures.md) for the measurement and BRTI flag bytes.

BRTI `textureLayout` is the u32 at `+0x34`.
Its low 3 bits are the block-height log2, and that field is the height the decoder uses.
The next u32 (`+0x38`, `sizeRange` in some notes) begins with `0xC9` on these files and is not a log2.
A mip-0 size that matches a different log2 does not replace the field.
Pitch is the block row rounded up to 64 bytes.
ASTC 8×5 is 8 pixels wide and 5 tall, 6×6 is square, and 10×5 is 10 wide; the block row is padded up to the GOB height (`block_height * 8` block-rows), not to the ASTC block's pixel height.
The surface is that pitch times those padded rows.

ASTC format ids `0x37`, `0x38`, `0x39`, and `0x3A` (UNORM `xx01` and sRGB `xx06`) are 10×8, 10×10, 12×10, and 12×12.
BC1 blocks with color0 ≤ color1 use index 3 as alpha 0 when the whole block is index 3.
A block that also uses another index stores the endpoint average there, opaque, which is the castle stone rather than a black dot.
An ASTC block that is all zeros on a trailing GOB row (the height in blocks is not a multiple of 8) is filled from the block above it.
A compressed block that is all zeros in the last partial GOB (the width or height in blocks is not a multiple of a GOB) is filled from the last full GOB block.
A 455-wide BC1 image is 114 blocks, pitched to 120, so blocks 112 and 113 are that edge.
`texture_layer` reads one array slice: the count is BRTI+0x30, the image byte size is BRTI+0x50, and layer N is mip 0 at `image_offset + N * (image_size / count)`.
The retail `MaterialAlb` array is ASTC 8×8, 1365×1365, 90 layers, 657920 bytes each, mip 0 of 484352 bytes.
That whole stack is not decoded as one image.

Godot 4.7.2 draws BC1 without that alpha: a leaf's whole card shows, black around the leaf.
Forge writes a BC1 picture that has such pixels as BC3 instead (`SeeThrough`, 2026-12-22), block by block; only a pixel half way between a block's two colours changes, to a third of the way.
Of the 138 BC1 colour pictures that Hyrule Field, Kokiri Forest and the Market (all child) use, 102 have some, and materials with a cut-out use 92 of those.

A compressed mip chain keeps going to 1×1.
A level whose width and height both fit in one block is still one block, and the next level is another block.
Godot 4.7 `Image.CreateFromData` sizes that chain as `floor(log2(max(width, height)))` extra levels and rejects a short buffer.
Measured from its error text: a 341×341 BC7 chain with 8 extra levels is 158416 bytes (stopping on the 2×2 level is 158400); a 512×512 DXT1 chain with 9 extra levels is 174776 bytes (stopping on the 4×4 level is 174760, the 2×2 and 1×1 blocks); a 171×171 DXT1 chain is 20040 bytes.
The same shortfall showed up on power-of-two sizes, so it is not a non-power-of-two rounding rule.
Whether a retail BNTX table stores those tail levels was not counted here (no dump in this environment).
The viewer pads a short chain with a copy of the last block so the upload length matches.
`_i0` is a palette slot: U8, U8_2, U8_4, and S8_4 read the first byte, not a colour divided by 255.

### Malon atlas UV orientation

In the v3.2.0 Child and Adult Malon BFRES files, `Mt_Leather` uses the corresponding age's `Mt_Cloth_*_Alb` atlas through `_a0`.
`Mt_Face` and `Mt_Face_Eyelid` use that age's `Mt_Face_*_Alb`.
These are the authored bindings.
With the generated Godot images, Child Malon's original `_u0` coordinates sample the boot leather, face, and hairline in the expected parts of the atlases.
Applying `1 - V` instead sampled cloth on the boots and placed the hairline across the face.
The native model writer and viewer now preserve source UVs.
Terrain's shader UVs are generated from world coordinates and retain their existing orientation.

### Water planes without a color map

`Obj_LakeHrl_WaterPlane_A_08` and `Obj_WaterPlane_Field_A_01` resolve to `Land_WaterPlane_A.Land_WaterPlane_A_02.bfres.zs`.
Its `Mt_Water_Front` and `Mt_Water_Back` sheets each have 676 vertices and lack UVs and an albedo binding.
`Land_ShallowWaterPlane_A_01` likewise has an untextured `Mt_Water_Front` sheet.
Forge keeps the visible sheet and assigns the shared Godot water material.
In the Zora waterfall model, `Mt_Rock_HrlField_ZoraWaterfall_A` uses a rock color map and is distinct from the actual `Mt_Water` sheet.

### Great Fairy Fountain HDR texture

In the v3.2.0 dump, `Tex/Cube_GreatFairyFountain_SkyDomeHdr_A_Hdr.bntx.zs` contains a single 3072 × 1536 BC6H image in format `0x1F0A` with twelve mip levels.
The BRTI array count is one.
Godot saves the unsigned variant as `Image.Format.BptcRgbfu` and uses `Image.Format.BptcRgbf` for signed `0x1F05`.
A texture the Godot image writer cannot represent uses the material fallback, and the generator records the texture and format in the build log.
