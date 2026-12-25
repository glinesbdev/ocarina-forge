# Foliage

Read on the 1.1.1 dump on 2026-12-22 (checked against the files, not in the game).
Longshot's docs and mod API have nothing on it.
No model holds a tree's leaves: a map's placement file puts **branches** at its crowns, a branch grows twigs that hold **leaf clumps**, and a clump grows stalks that hold **leaves**.
Everything is little-endian, and the `.flnt` files are zstd with dictionary 1.

**Placement.**
`Foliage/Placement/Scene/<map>/<banc>.<kind>.flnt.zs`, with `<banc>` such as `HyruleField_Child`.
`LowTree` holds tree branches, hanging branches and bushes (all name a `ResShootBranch`).
`Ornament` holds single plants in the same layout, naming a `ResShootLeaf` instead, with no leaf clumps: in all 37 files the kinds are in range and the axes are unit vectors at right angles.
Forge reads both.
`Moss`, `Stone`, `Turf`, `Forest`, `Undergrowth4` and `Undergrowth8` have another header and a different naming (`<banc>.<terrain>.<kind>`), and were not worked out.

| Offset | `LowTree` |
| --- | --- |
| `+0x00` | u32 number of kinds, u32 number of clumps, u32 2, u32 0 |
| `+0x10` | u32 number of shade bytes, u32 number of leaf clumps over every branch, two u32 0 |
| `+0x20` | the kinds, 0x100 bytes each: u8 length, then a path such as `Work/Foliage/ResShootBranch/<name>.game__foliage__ResShootBranch.gyml` |
| then | the clumps, 0x40 bytes each |
| then | u32 for each clump: its first leaf clump. u32 for each leaf clump: its first shade byte. Then the shade bytes |

A clump is in world space and names no tree or actor; it is only where the tree is, so moving a tree's actor does not move its leaves.

| Offset | Clump |
| --- | --- |
| `+0x00` | f32 x, y, z, and f32 scale (0.6 to 1.2 in Hyrule Field) |
| `+0x10` | f32 X axis, a unit vector, then four bytes not worked out |
| `+0x20` | f32 Y axis, a unit vector at a right angle to X, then a u32 not worked out (it looks like a bit mask) |
| `+0x30` | u16 kind. The six bytes after it look random (inferred: a seed). Then 8 zero bytes |

The third axis is X × Y.
This is inferred from `Land_Tree_GenericBroadleafBranch_A_02`, whose clump leans to its own +Z: of 806 placed near broadleaf trunks, that axis points away from the trunk (mean cosine 0.43), and the X axis has no lean (0.02).

There is one shade byte per leaf (inferred to be baked light or occlusion).
Counting the leaves the files below grow gives exactly the number of shade bytes in all 35 files (Hyrule Field (Child) 814,546; Kokiri Forest 851,894), which confirms the nesting.
Forge does not use the shade.

**Parameters.**
`ResShootBranch/*.bgyml` and `ResShootLeaf/*.bgyml` are BYML; one may have a `$parent`.
`ResNodeTree` names the shoot tree, by stem, in `NodeTreeShootBranch` or `NodeTreeShootLeaf`.
A branch's `ShootLeafList` names its leaf clump (one entry in all 75), `BoneTexName` its bark and `LeafTexName` its leaf.

**Shoot trees.**
`NodeTree*/<name>.foliage.flnt.zs`, always 0x490 bytes.
All 146 in the dump read.

| Offset | Value |
| --- | --- |
| `+0x00` | u8 twigs, u8 leaves (or leaf clumps, in a branch's), u8 flowers, u8 1. At most 32 of each |
| `+0x04` | f32 length of the longest twig, f32 size of the largest leaf, f32 size of the largest flower |
| `+0x10` | 32 twigs of 12 bytes |
| `+0x190` | 32 leaves of 12 bytes |
| `+0x310` | 32 flowers of 12 bytes, laid out as leaves |

A twig is a u32, then u8 x, y, z of its direction (127 is 0, 254 is 1), a u8 length (255 is the longest), a u8 not worked out (it grows toward the tip), a u8 that is 1 for a twig nothing grows from, and a u16 0.
The u32 has a bit for each twig below it, so the highest bit set is its parent, and the twig starts at its parent's end.
A root instead has 0x80 in the top byte, and where it starts in the lower three (x lowest, 127 is 0; in the same units as a length of 1).

A leaf is a u8 twig (255 for an unused slot, which grows nothing: ten in the branch `Land_HrlCastle_Plant_D_01`), a u8 that is 255 for the twig's end (0 throughout that same file, inferred to be its start), a u16 0, u8 x, y, z of its direction, a u8 size (255 is the largest), u8 x, y, z of its normal, and a u8 0.

**Scale.**
A stalk's length is times `BoneLengthScale` × `RootSizeScale`, and a leaf's times `LeafSizeScale` × `RootSizeScale`.
In a branch, twigs are times `BoneLengthScale` × `RootSizeScale`, and a leaf clump, with its Y along the direction and its Z along the normal, is times its size × `SizeScale` × `RootSizeScale`.
This is inferred from the game's own figures: over the leaf clumps in `ImpostorInfo/LowTreeShootLeaf.flnt.zs`, leaving out the long drooping grasses, the box measures 1.02 and 1.01 of the built one across and up (median, with about 10% spread).
For branches the medians are 1.00 and 0.98, with more spread (about 33% and 20%), and the radius in `ResShapeParamExtra_ShootBranch` is 1.05 of the built one.
A missing scale is taken as 1.

What is left over is mostly `BoneBendScale`: a negative one lifts a branch's outer twigs and a positive one lets them droop.
A plain tilt by it closed little of the gap, so the rule is not known and Forge does not bend twigs.
The centre of a clump is out by about 0.3 of its radius (median).

**Textures.**
`ResTexArray/ShootLeaf` has a `TexList` of 88 names, in the order of the 88 layers of `Tex/Foliage_ShootLeaf_Alb` (BC3 sRGB, 128 × 128; checked by looking at five).
A leaf stands upright in its layer with its stem at the bottom.
`LeafAspect` is 0.5 for most tree leaves, whose picture is square, so half the card's width is taken as `LeafAspect` × its length (inferred).
`ResTexName` has a trimming polygon, and `LeafModColor` and `LeafWitherColor` tints; neither is used.

**Checked on the dump:** all 35 `LowTree` files read, with 383 kinds and 47,676 clumps and none left out.
In Hyrule Field, each of the 39 (Child) and 38 (Adult) `Land_Tree_GenericBroadleaf_A_*` trees has 16 to 47 clumps within 5 m of its trunk and 3 to 10 m above its foot.
In a generated Hyrule Field, leaves sit around the branches the right way up; this was compared with the trunk models, not with the game.

**Plants and flowers.**
An `Ornament` plant is one leaf clump that stands on its own, so Forge also draws its stalks (`BoneTexName`, `BoneWidthScale`).
A twig thins to `BoneThinningRate` of its width: Forge starts at `BoneThinningLen` along the shoot, in the shoot tree's own lengths, and ends `BoneThinningRange` further on, a missing value being 1.
Where it starts and its unit are inferred.
The violets (`Land_Kokiri_Plant_D_01`) show that it matters: a width of 0.2, 18 cm at their scale, with a rate of 0.05, a length of 0.1 and a range of 0.1.
Its `Flower` names a `ResFlower`: a picture among the 42 layers of `Tex/Foliage_Flower_Alb` (BC3 sRGB, 256 × 256, in the order of `ResTexArray/Flower`), `FlowerWidth`, `FlowerHeight`, `RootOfsX` and `RootOfsY`, all times the flower's size × `FlowerScale` × `RootSizeScale`.
A missing width or height is taken as 1.
There are two shapes:

- `ShapeType` 0x6D6DEE79 is the MurmurHash3 of `Long`, on 8 of the 41 files: wheat, foxtail and other spikes, whose picture is seen from the side.
  Forge stands it along the flower's direction on two crossed cards.
- No `ShapeType`: an open flower whose picture is seen from the front.
  Forge makes it a shallow cup that looks along the direction.
  That it looks that way and not along its normal is inferred from the small heights and from the shoot trees: single flowers such as `Land_HrlCity_Plant_A_01` have a direction straight up and a normal that points sideways, and the normals of `Land_Kokiri_Plant_E_01` point down on average (Y -0.23, direction 0.79).

Checked against `ImpostorInfo/OrnamentShootLeaf` (2026-12-22): the wheat with its ears is 1.35 m tall both as built and in the file, and over the kinds with a figure the height ratio is mostly 0.9 to 1.1.
Low creeping plants differ more (up to 1.8), and widths do not agree as well: Forge's wheat is twice as wide as the file says.
Bending is not applied.
All 37 files read with nothing left out.
The look was not compared with the game.

**Wheat.**
Hyrule Field's wheat is the `Ornament` kind `Land_Hyrule_Plant_A_03`: 1,955 plants at scale 1 in each age, from x -88 to 29 and z 86 to 201.
Its stalk is `Foliage_Plant_Hyrule_WheatStem_A` and its ear `Foliage_Flower_Hyrule_Wheat_A_01`.
Its leaves use a green picture, and the file has tints for them (`LeafModColor`) that Forge does not use, so they may be greener than in the game.
`IsWheatField` is set in both its files, and its effect is not known.
