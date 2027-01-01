# Animation states (`.asb`)

The names a flow's `EventPlayAS` takes are states of the actor's animation state machine, a little-endian `ASB ` file of version 0x41B in its pack.
`AnimationStates` (`Forge.Import`) reads which clips a state can play.
It is the reader's need only; the rest of the file is not described.
All 919 files of the dump read (2026-12-24): 13,514 of 14,391 states lead to a clip, and 262 of the 285 names the game's talks ask for are states.
Link's are in `Player_Child.root.asb`.

- u32 at `+0x0C` the number of states.
  Their records start at `+0x80`, 0x30 bytes each: the name's offset in the texts at `+0x00`, the first node's number at `+0x2C`.
- u32 at `+0x14` the number of nodes, at `+0x18` their offset: 0x24 bytes each, a u16 kind and at `+0x08` the body's offset.
- u32 at `+0x3C` the texts' offset.
- A node of kind 3 is a clip, its name's offset at the body's `+0x04`.
  Others lead to more nodes: a list with a count byte, from `+0x08` of the list the u32 offsets of its records (not right after the count), whose last word is the child's number.
  Where the list is in the body, and how many words a record has, by kind: 1 (`0x18`, 5), 2 (`0x18`, 3), 6 (`0x10`, 5), 7 (`0x1C`, 1), 8 (`0x18`, 3), 9 (`0x08`, 1), 14 (`0x24`, 3), 16 (`0x08`, 2), 17 (`0x24`, 5), 20 (`0x20`, 1), 21 (`0x18`, 1), 27 (`0x18`, 1).
- The first clip of a state may be a change now and then (`Act_LookAround_Random_A`); the one that goes on is another of the state's clips.

## Which bodies walk, run and sleep

A state can be there without its clip, and what then plays is another animation.
So what a character can do is asked of its animation files, those its pack names, and not of its states (`WalkingBody` in `Forge.Import`).
Counted over the 382 `Npc_*` of the dump on 2026-12-31; 318 of them have a schedule.

- **Walks (249, of whom 15 never do):** the file has `Def_Move_Walk`.
  In 17 of the 91 `AS/Npc_*.root.asb` the states `Walk` and `Stop` are there but lead to a node of kind 13, which holds nothing; a girl with one of those had no normal steps in the game, also with the 32 clips lent (`Npc_Kokiri_012_Child`, 2026-12-31).
  Of the 318, 34 name such a file, 15 of them with the clip: `Npc_Kokiri_009`, `012`, `013`, Fado, Saria and the grown Ruto among them.
  Its states `Walk` and `Stop` ask for more: setting off to eight sides (`St_L90`), stopping (`Ed_025_R90`), bends and slopes.
- **Lacks some of those (5 of those who do walk):** the girls `Npc_Kokiri_010` and `011`, 32 clips each.
  Such a character slides as it sets off and stops (seen in the game).
  `Npc_Kokiri_MC_Animation` and `Npc_Zora_ZN_Animation` have the 32 for a body of nearly the same limbs; with the first the girls walked normally in the game.
  Clips whose name ends in `_Cba` in the file are asked for without that.
- **Runs (50):** besides `Def_Move_Run` it has `Def_Move_RunToWalk_*`, the slowing down.
  Without that a runner stopped short of its place in the game.
  The files with it: `Npc_Hylia_MF`, `MM`, `MN`, `MN_103`, `MU_001`, `MU_101`, `MU_Dampe`, `WU_002` and `WU_Zelda_Adult`, all of them Hylians'.
- **Sleeps:** `Sleep` (lying down) 61 actors, `Rest_Sleep` (sitting on the ground) 27, `Act_SitChair_Sleep` (on a chair) 35, `Act_StandSleep` 11, and a few of one character each: `Act_Counter_Wait_Sleep`, `Act_Ingo_Sleep`, `Act_Malon_Sleep`, and `Act_Sleep_R`, Talon in his bed.
  No child of the forest that was looked at has `Sleep`.

## Young Link on ice

Read on the dump and seen in the game (owner, 2027-01-01, a copy of the Ice Cavern, nightly-2083).
Only grown-up Link walks on ice in the game.
The child's command file, `AS/Player_Child.root.asb.zs`, asks for ice clips as the grown-up's does, but his animation file has none of them: 43 clip nodes name one of 23 such clips.
On ice he stands stiff and hops.

`IceSteps` gives each of those nodes the name of his own plain clip for the same step: the node's name offset points at that name, which the file has already, so nothing in it grows.
The rule: a node whose clip is a `Move_…_Ice…` he lacks takes the same name without the ice, or with its foot said in full (`_L`, `_FootL`), or the bare walk or run, whichever he has first.
The change is a patch of the game's file (`romfs/AS/Player_Child.root.asb.zs.lspatch`), made from the dump.
A mod gets it when a new map the child can enter has a body of ice in its baked collision ([materials](collision.md#static-compound-bakes)), or when the mod adds such a body to a map.

## A mod's animation file (Longshot `mod anim`) and Godot's glTF

Longshot's `mod anim` (`game/crates/modtool/src/anim.rs`, read at `main` `34c23bfc6`) writes a BFRES 10.4 with no model and FSKA clips of flags `0x2200` (`| 4` looping, one flag for the whole file).
Bones are bound by name (bind index `0xffff`).
Scale and translation are one curve each of x, y, z (bits 6-8 and 13-15; Hermite keys: a value and its slope), only where they move.
**A rotation is one curve of whole quaternions** (bit 12, offset `0x20`).
Frames are 1/32 frames in 16 bits.
Forge's `FskaReader` reads the clip and bone names of such a file, and since 2026-12-24 that rotation curve too.
A clip turning a bone 1 radian about y read back as rest and as an x wobble at half frames (2026-12-18), while the glTF it came from held the right quaternions.
So Forge's read back of an export checks names only, and the clips are seen in Godot, not from the written file.

**A bone says whether its rotation is a quaternion** (found 2026-12-19).
In the game's own files, bit `0x00100000` of a bone animation's flags (the u32 at `+0x28`) is set on exactly the bones whose rotation is a quaternion: a quaternion base value, at most one rotation curve of four floats a key (curve flags `| 0x80`, target `0x20`), and the byte at `+0x2D` 4.
A bone without it has Euler XYZ angles: a base of three angles and `1.0`, up to three curves (targets `0x20`, `0x24`, `0x28`), the byte 6.
The clip's mode (`(flags >> 12) & 7`: 1 in the game's 16,658 ordinary clips, 2 in its 6,217 cutscene clips `Dm_*`) does not settle it: a mode-2 clip mixes both kinds of bone.
`mod anim` writes every rotation the quaternion way but, before MagicBeanDev/Longshot#4344, without the bit, and the game turned those bones as Euler angles (a character tipped over; two runs, 2026-12-19).
Forge's export sets the bit (`ActorAnimations.MarkQuaternions`).
Forge's `FskaReader` reads both forms since 2026-12-24; before, it took a mode-2 clip's angles for quaternion parts and showed such clips wrong.
They are not only `Dm_*`: Link's `Wait` is one.
All 11,260 quaternion curves of the 1,509 animation files hold unit quaternions.

Godot 4.7's glTF exporter (`GLTFDocument.AppendFromScene`) writes a `Skeleton3D`'s bones as glTF nodes, with no skin when no mesh uses them, and a bone track as a channel on that node.
It renames a node whose name is taken: a bone `Root` under a scene root `Root` became `Root2`.
So Forge's export root has a name no bone has.
Godot's importer makes a `Skeleton3D` only of joints a skin binds.
Joints of a file without a skin come in as plain `Node3D`s, and their tracks name the node path (`Root/Skl_Root/Spine`, no subname).

## Standalone actor animation and Field cliff albedo

The local dump confirms that `Actor/<actor>.engine__actor__ActorParam.bgyml` inside the actor pack can point from `Components.AnimationRef` to `Component/AnimationParam/*.bgyml`.
Each `AnimationResources` row names a `ModelProjectName`, which resolves to `Model/<project>.anim.bfres.zs`.
The child Epona component points to `Animal_Horse_Epona_Adult_Animation` with `IsRetarget: true`.
Its model-specific `Animal_Horse_Epona_Child.anim.bfres.zs` contains one model-pose clip.
Cow points to `Animal_Cow_Animation`.
Forge binds FSKA tracks to the model by name.
The ASB plays clips by name, as described in [Longshot's animation asset docs](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/assets.md).
Forge does not evaluate the ASB or apply the game's retarget scale.

`Tex/CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb.bntx.zs` is a loose 1024×1024 image in BNTX format `0x3106` (sRGB ASTC 6×6).
The earlier C# lookup found the file but discarded it when decoding rejected that format.
The Godot generator and viewer now decode these blocks on the CPU before the BC7 transcode.

## Actor mesh winding, weights, and compact FSKA curves

Godot treats clockwise triangles as front-facing.
The Cow's vertex normals agreed with the original BFRES counterclockwise triangle orientation on all four surfaces.
The native project writer swaps two indices per actor triangle to preserve exterior faces in Godot without negating the normals.

FVTX `_i0` formats `0x0302`, `0x0309`, and `0x030B` store one, two, and four unsigned byte palette indices.
Cow uses the one- and four-byte forms.
Child Epona also uses the two-byte form and has surfaces with a second four-influence bank in `_i1` and `_w1`.
The importer normalizes both banks together and uses Godot's eight-weight surface format when any vertex uses the second bank.

In the local v10.4 Cow and Epona animation files, curve flags include `0x4000` for the compact key layout.
A `0x0400` curve uses the frame multiplier at `+0x20`.
Quantized value keys are unsigned and expand as `value = raw * float(+0x24) + float(+0x28)`.
Quantized cubic data starts with two floats for slope scale and offset, followed by one interleaved value and slope per key.
The same slope applies on both sides of a key for Hermite interpolation.
This agrees with the public Switch 2 Toolbox curve reader.
Godot stores the sampled result as linear keys.

## Child and adult Epona animation sources

The child actor pack's AnimationParam marks `Animal_Horse_Epona_Adult_Animation` as a retarget resource.
Its `RetargetScaleRef` points to `Component/RetargetScale/Animal_Epona_Child.engine__component__RetargetScale.bgyml`, which lists a separate three-axis scale per clip.
For example, `Wait` has `[0.62, 0.62, 0.58]`.
This is an observed source parameter.
The exact game retarget algorithm has not been reproduced.

Forge's child Epona scene uses the child model's pose clip from `Animal_Horse_Epona_Child.anim.bfres.zs` and three child-specific clips from `Dm_MelodyGet_Epona_Animal_Horse_Epona_Child.anim.bfres.zs`.
Adult Epona uses its own animation resources.
The two Godot libraries are generated from distinct files.

In the child cutscene clips, `Root` stays at the local origin while `Skl_Root` carries translation.
In Godot, the longest measured `Root`–`Skl_Root` link was 13.06 m in `C04-Animal_Horse_Epona_Child-A-0-St` compared with a rest length of 0.95 m.
The link reflects authored movement of the body hierarchy.

## Kaepora skin palette and shared animation clips

`Npc_Kaepora` and `Npc_Kaepora_LakeHylia` use the same `Npc_U_Kaepora` BFRES rig and the same two external FSKA sources.
The model has 211 bones with 199 smooth and 2 rigid matrix slots.
Several weighted surfaces use vertex index values above the end of their FSHP bone table.
For example, the feather mesh has 113 table entries and weighted indexes as high as 196.
The matrix palette can resolve those indexes.
Mixing shape-local lookup for the low indexes with palette lookup for the remaining indexes caused stretched triangles.

The indices are palette slots; the table lists the bones those slots name, which is why an index can lie past the table's end ([bone indices](models.md#bone-indices-and-the-shapes-bone-table)).
Forge gives every rig separate mutable animation tracks before scale compensation, for external clip files and for the models that share one file.
The cached decode stays in source form, so animation binding and compensation are independent of which actor uses a clip first.
