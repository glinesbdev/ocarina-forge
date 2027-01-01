# Collision

## Phive shapes

Actor-local collision is found in `Phive/Shape/Dcc/<Gyaml>__Physical.Nin_Ounce_NVN2.bphsh`, with or without `.zs`.
This shape layout was checked against a synthetic format fixture.

The wrapper is little endian.
It starts with `Phive\0`.
The u32 at `+12` is the start of the payload, and the u32 at `+28` is its size.
The payload is big-endian Havok chunks (u32 length with the high bits masked, then a 4-byte kind).
The first chunk is `TAG0`.
Inside it, `SDKV` must be `20250200`, and the item index must name one `hknpMeshShape` at `(0, 1)`.

In the `DATA` chunk of that shape:

| Offset | Field |
| --- | --- |
| `+0x50` | three floats, inverse quantization scale, each finite and greater than 0 |
| `+0x88` | relative i32/u32 view of `hknpMeshShape::GeometrySection`, stride `0x40` |

Each section:

| Offset | Field |
| --- | --- |
| `+8` | relative view of `Primitive` records, 4 bytes each |
| `+16` | relative view of `hkUint8` vertex bytes |
| `+32` | three i32 origin values |

A primitive is four vertex indexes.
The fourth index equal to the third is one triangle.
Otherwise the record is a quad and becomes two triangles.
Vertices are three u16s, dequantized as `(value + origin) * inverse_scale`.
If the first origin word is `0x7fffffff`, the vertices are three floats instead.
A non-finite float rejects the whole shape.

The class `.bphsh` is not the collision the game uses for a baked static.
That copy is the per-tile compound below.
`read_mesh_shape` still does not open those files.

## Static compound bakes

Longshot's modding API was checked before this layout was written down.
Spec revision 4 (2026-11-19) and the schema that generates `longshot.d.ts` (commit `563ca4e55b1306dd93ad57377020c463dd524c7f` on `mod-api`) have no `has()` name that writes Phive, a `.bphsc`, or a static-compound transform.
`world.ray` and `world.rayAll` are collision queries against Havok `hknpWorld::castRay`.
On the build already recorded in this file, both `has()` calls were false.
A ray does not edit a bake.
`actors.setPosition` and `actors.setRotation` write the live actor.
They do not write the banc and they do not write `StaticCompoundBody`.
A placement patch can set `Translate`, `Rotate`, `Scale`, and `SRTHash`.
That is a banc edit.

Hyblitze traced the actor-pack path and the physics ray.
Zirem wrote the spawn request.
That ray is the query `world.ray` would call.
It is not this file.
Their notes are from Heros Legacy (`heros-legacy/v3.0.0` at `6ce46cc7`).
Their code is not copied.

The layout was documented by ToxicToucan in oot-texture-tool (GPL-3.0).
The `SRTHash` offset and the no-body marker were confirmed on Kokiri.

The file starts with `Phive`.
A mesh file uses `Phive\0`.
At `+0x10` there are five little-endian u32s: actor-table start, actor-table end, a word that reader does not use, body-table start, body-table end.
They are the first of a [list of section starts](#the-whole-file-and-what-adding-a-body-touches), and the unused word is where the lookup values start.

An actor record is `0x20` bytes.
That is the per-actor record issue [#10](https://github.com/glinesbdev/ocarina-forge/issues/10) calls section 1.

| Offset | Field |
| --- | --- |
| `+0x00` | u32 first body index |
| `+0x04` | u32 last body index, inclusive |
| `+0x08` | u64 layout `Hash` |
| `+0x10` | u32 `SRTHash`, the start of the 16-byte tail |
| `+0x14` | 12 bytes still unread |

`first == last == 0xFFFFFFFF` means the row has no body.
`Land_Kokiri_Zenmai_A_02` (a fern) is that case.
A hash in the actor table is not the same thing as baked collision.
The patcher still does not write the tail.
`bake` leaves the banc `SRTHash` alone, so the row's `SRTHash` has to stay the value the lookup uses.

Breath of the Wild's `ksys::phys::ActorInfo` is a different struct: 16 bytes, `HashId`, `SRTHash`, shape start, shape end, and `getActorIdx` matches hash and `SRTHash`.
That SDK is not this file.
Those offsets are not used.

A body record is `0x14` bytes.
The u16 at `+0x0A` is the compound instance index.
The record does not name which tagfile.
One compound with that index and a non-zero shape pointer is the instance.
Several compounds, and exactly one of those instances within `0.01` of the actor position, is also accepted.
Anything else fails closed.
A hash that appears twice fails closed.

One or more big-endian Havok `TAG0` tagfiles follow.
The patcher uses a tagfile whose `SDKV` is `20250200` and whose second item record is `hknpCompoundShape`.
Another SDK is skipped.
A gap of more than 7 bytes inside a chunk fails closed.

Inside that compound, `+0x38` is a u32 offset from that field to the instance array, and `+0x40` is the count.
Each instance is `0x40` bytes.
Positions are world space.

| Offset | Field |
| --- | --- |
| `+0x00` | quaternion, xyzw, four floats |
| `+0x10` | position, three floats |
| `+0x1C` | padding, not written |
| `+0x20` | scale, three floats |
| `+0x2C` | padding, not written |
| `+0x30` | u64 shape offset from this field |

`patch_compound_transform` writes the quaternion, the position, and the scale.
If the instance already matches the actor pose (position within `1e-3`, scale within `1e-4`, quaternion dot above `0.9999`), the new pose is written directly.
Otherwise the actor's delta is applied, `new * inverse(old) * instance`, so an offset piece follows.
Rotate is extrinsic XYZ, the same composition as a placement `Rotate`.
A non-positive scale fails closed.
`Ry(+90°)` takes local `+X` to world `-Z`.
The shape pointer and the shape bytes stay.

The compound broadphase is an `hkcdSimdTreeNamespace::Node` array.
On `KokiriForest_Child_X1_Z2` it is 222 nodes of 128 bytes, immediately after the 555-instance array.
The ITEM view with that type name is the one that starts at the end of the instance array (a gap of at most 16 bytes still binds).
Per-mesh `hknpAabb8TreeNode` arrays are a different type and are not this tree.

One node is four children, structure of arrays, then 32 bytes that a hex dump shows as eight u32s:

| Offset | Field |
| --- | --- |
| `+0x00` | `lx`, four floats, one per child |
| `+0x10` | `hx`, four floats |
| `+0x20` | `ly`, four floats |
| `+0x30` | `hy`, four floats |
| `+0x40` | `lz`, four floats |
| `+0x50` | `hz`, four floats |
| `+0x60` | u32 `data[4]`. On a leaf node this is the instance index. On an internal node it is the child index, or that index plus one when `m_parent` says so |
| `+0x70` | four filter-mask bytes, then a flags byte, depth, axis, and a rebalance count. `NODE_IS_LEAF` is bit 0 of the flags byte. `NODE_IS_FREE` is bit 1 |
| `+0x78` | u32 `m_parent` |
| `+0x7C` | u32 `m_numLeaves` |

The same tagfile holds other `hkcdSimdTreeNamespace::Node` arrays of two to four nodes, one per shape.
Their child indices start over at 0.
The refit uses only the array that begins at the compound's instance array, and a count that would run into the next array stops at that boundary.

An empty slot is the inverted box `+FLT_MAX` / `-FLT_MAX` (`min > max`).
An internal lane whose `data` word is `0` or `0xFFFFFFFF` is also empty, even when the box is finite.
Those sentinels are not pointers at node 0.
A leaf lane uses `0xFFFFFFFF` for empty and any other word as the instance index, including 0.
When every word at `+0x70` is 0 or 1, that word is a per-lane leaf mask instead of the node tail, and a non-zero word marks the lane as a leaf.
The patcher does not write these 32 bytes, so the payload, the flags, and the child index stay.
Two internal lanes that name the same real child still fail the export.

Moving the instance without this tree leaves the leaf on the old world box.
A query only reaches the moved shape where that stale box still overlaps it.
On the house facade that overlap was about 0.49 m, so only a strip collided.
After the instance write, the patcher refits.
The leaf is the slot whose payload is the instance index, or, when no payload matches, the unique tightest leaf whose box contains the old instance position.
The new box is the min and max of the old leaf's eight corners through `new_instance * inverse(old_instance)`.
On the cooked house leaf that matched to about 0.2 mm.
Every parent slot that names that node is then set to the union of its child node's four slots, skipping empty ones, and that walk continues to the root.
Several moved instances in one tile are applied to their leaves first, then the parents, so a parent sees every sibling that this call already moved.
A second call, from another banc that shares the tile, sees those updated boxes and refits only its own instances.

A tagfile with no `hkcdSimdTreeNamespace::Node` array is an instance-only edit.
A tagfile that has the array, and a moved instance with no leaf, fails the export.
The same is true when the array is present and does not start at the instance array.
The file length stays the same.
Every changed byte has to be an instance quaternion, position, or scale, or one of those six SoA floats.

The scene directory is not a fixed grid.
Kokiri's 4×4 per age and Hyrule Field's 256 tiles per age are the issue's counts.
They were not re-counted.
Under `Phive/StaticCompoundBody/`, Forge looks for the banc stem (`KokiriForest_Child_Static`), that stem without `_Static` or `_Dynamic` (`KokiriForest_Child`), and the area folder (`KokiriForest`).
Every directory that exists is searched.
Only `*.bphsc` and `*.bphsc.zs` are read.
Symlinks are skipped.
Child and Adult are separate bancs.
Only the banc being edited is patched.

### The whole file, and what adding a body touches

Read on 2026-11-30 from all 1,772 `.bphsc.zs` files of the `modding-with-editor` dump with scripts of our own.
Longshot's modding docs at `e58f22d68` were checked first: they have nothing that writes a `.bphsc`.
Each rule here held in every file it applies to, except where a count is given.
Names for fields are ours; what the game does with them was not watched.

**Sections.**
The u32 at `+0x0C` is `0x510`, where the first section starts.
From `+0x10`, up to 159 u32s list where each later section starts, ending with the file's length.
From `+0x28C`, as many u32s list lengths: the first is that of the section at `0x510`, then one for each pair of starts.
Starts are multiples of 16, and a section may be empty.
In every file the first listed start is `0xCFC0`.

| Section | Holds |
| --- | --- |
| `0x510` | two blocks of `0x6000` bytes of 6-byte compound descriptors (byte `+3` follows the bodies' second flag byte; the rest not read), counts at `0xC510`, and the map's name |
| actors | `0x20` per actor |
| lookup keys | u64, two per actor |
| lookup values | u16, two per actor, padded to 16 |
| bodies | `0x14` per body, padded to 16 |
| two sections | `0x10` per material entry each (a body names a run of them) |
| 80 bytes | zero |
| the rest | tagfiles, each compound in a section of its own, then ground meshes and records of water planes by placement hash |

The counts at `0xC510` are eight u32s: bodies whose first flag byte is 0, bodies where it is 1, compounds of each of those two kinds, actors, bodies, and the entries of the two material sections.

**Finding an actor.**
The lookup has `2n` places for `n` actors.
A hash is at `hash % 2n` or the next free place after it (wrapping), filled in the order of the actor table, and the u16 at the same place of the value list is its row.
Rebuilding the two lists this way gave the game's bytes in every file.
An empty place is a zero key.

**Actor row.**
`+0x14` to `+0x1F` is zero except in 82 rows without collision and 110 rows with bodies.
110 is also the number of baked placements that have `Phive/Placement/GroupID`; that they are the same placements was not checked.
Of 82,510 rows with bodies, the `SRTHash` at `+0x10` equals the placement's in 66,298.

**Body record.**
`+0x00` u32 its own index, `+0x04` four flag bytes, `+0x08` u16 actor row, `+0x0A` u16 compound instance, `+0x0C` u32 first material entry, `+0x10` u32 how many.
Bodies are in the order of their rows.
Bodies often share material entries.
An entry of the first of the two sections begins with the material's number (u32).
Told by what the bodies are: `0x05` snow, `0x07` stone, `0x0F` ice (every ice block, icicle and frozen pool, and the Ice Cavern's floors), `0x10` cloth, `0x11` glass, `0x12` bone, `0x2D` the ice of bricks and rubble in the Ice Cavern and of Lake Hylia frozen over.
Maps with `0x0F`: the Ice Cavern, the Forest Temple, the Sacred Forest Meadow, Zora's Domain, Fountain and River, inside Ganon's Castle and the Dream World (2027-01-01).
The export looks for both ices ([young Link on ice](animations.md#young-link-on-ice)).
There is one body for each instance of the root compounds: 104,343 of each.

**Instance, the rest of it.**
`+0x1C` is a flags byte: `0x02` it has a translation, `0x04` a rotation, `0x08` a scale (`0x60` is set besides in all of them).
The translation bit matched a nonzero position, and the scale bit a scale other than 1; some 200 instances without the rotation bit have a rotation, all under 0.001.
`+0x1D` is a u24: **the number of the tree node whose box holds the instance** (all 104,343).
`+0x2C` is a u16 **shape tag, the index of the instance's body** (all 104,343), and `+0x2E` is `0xFFFF`.
This says which compound each body is in, which the earlier reader worked out from positions.
82,323 baked placements stand with every instance at the actor's transform; 187 do not.

**Compound fields** (from the start of its tagfile's data):

| Offset | Field |
| --- | --- |
| `+0x1C` | u32, the bit length of the instance count |
| `+0x40`, `+0x4C` | the instance count |
| `+0x48` | `0xFFFFFFFF`, no free instance |
| `+0x50`, `+0x58` | the tree's nodes, relative to the field, and how many |
| `+0x70` | u32 sum over instances of: `1 << byte +0x1C` of a mesh shape, a nested compound's own `+0x70`, else 1 |
| `+0x76` | u16, the top half of a float: a bounding radius, 0.7 to 1.0 times half the box's diagonal |
| `+0x78` | the compound's box: highest x, y, z, then lowest **z, x, y**. It equals the union of the root node's boxes in all 1,060 compounds |

The nodes follow the instances, which follow the compound's `0xC0` bytes.

**Tree.**
Node 0 is empty and node 1 the root.
The byte at `+0x74` is 1 for a leaf node, whose boxes are all instances, and 0 for a node whose boxes are all nodes.
`+0x75` is the node's height (a leaf node is 1), the next two bytes and the four before are zero, `+0x78` is the parent and `+0x7C` the instances below.
Used boxes come first.
An unused box has `0x7F7FFFEE` as its low values and `0xFF7FFFEE` as its high ones, with data `0` in a node of nodes and `0xFFFFFFFF` in a leaf node.
A child's number is above its parent's, and a parent's box is exactly the union of the child's.

**Tagfile pointers.**
These tagfiles have no `PTCH` chunk.
Every reference in the data is the distance from the referring field to its target: all 397,826 items of the compound tagfiles are the target of one.
Up to the end of the node array there are only the compound, its instances, and the nodes, so the references from there to what follows are the compound's field for the nodes and the instances' shape offsets (`+0x30`).
Two words after the arrays also read as a distance back into them; both are in box data.
So 64 bytes can be put at the end of the instance array and 128 bytes at the end of the node array by fixing those, the item offsets and counts, the `DATA` and `TAG0` lengths, and the section lists.

**Tiles.**
A map with `_X<i>_Z<j>` files has a square grid of them, centred on the origin, 250 m a side: with `n` across, a position belongs to `i = floor(x / 250 + n / 2)`, kept between 0 and `n - 1`, and `j` likewise from `z`.
The body rows follow that for their placement's position except 173, which are large pieces or placements on an edge.
In the one age of each tiled map that was checked, no placement had bodies in two files.

## What Snap can stand on

Longshot's modding API, on the `main` tree checked for this note, does not export a collision ray.
`docs/dev` covers the host, the control bridge, and mods.
It does not name Phive, a shape query, or a ground sample.
Forge cannot ask a running game for the surface under an actor.
The files below are the collision data this repo can read.

| Source | What it is | Snap |
| --- | --- | --- |
| Heightmap plus `Land_*` floors | Height tiles and placed landscape geometry | Unwritten tile samples do not define a floor |
| Actor-local `.bphsh` | `Phive/Shape/Dcc/<Gyaml>__Physical.Nin_Ounce_NVN2.bphsh`. Triangles in actor space. The placement transform puts them in the world | Not instanced into the viewport. The drawn collision stand-in is the volume gizmo for a Gyaml containing `AirWall`, `collision`, `collider`, or `navmesh` |
| `Phive/StaticCompoundBody` | Per-scene baked compound, world space of that scene | Not parsed. Snap does not read it |
| Visible map and room meshes | The static map glb, plus each `BatchedMesh` or preview `InstancedMesh` instance | Used when the walkable sample and the collision volumes both miss. The actor being dragged, and a mesh marked as its proxy, are left out of the ray. The ray is per instance, not one merged bounds box |

A room such as Boss Rush Internal Room has no TSCB and often no `Land_*` floor.
The surface is the room model.
Snap raycasts that geometry from the drag's X and Z and writes only Y.
The nearest hit at or under the pivot wins.
A hit above the pivot counts only when it is within a couple of metres, so a ceiling does not pull the actor up.
Every mesh of the actor being moved is left out of the ray: submeshes, batched instances, proxies, and a companion banc copy of the same hash.
The translate plane stays at the height the handle assigned.
Sampling it at the snapped height would take X and Z from the view ray and pin the actor to one point.
If the ray misses, the actor keeps its current height.
It does not fall to y = 0.
