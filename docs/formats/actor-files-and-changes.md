# A prop's collision

An actor's `PhysicsRef` names a `PhysicsParam`, its `ControllerSetPath` a `Phive/ControllerSetParam`, and that set's `ShapeNamePathAry` a `Phive/ShapeParam` for each shape, all in the actor's pack.
A shape file holds lists by kind: `Box` (`HalfExtents`, `Center`), `Sphere` (`Center`, `Radius`), `Capsule` and `Cylinder` (`CenterA`, `CenterB`, `Radius`), `Polytope` (`Vertices`), each item with an optional `OffsetTranslation` and `OffsetRotation` (degrees), or `PhshMesh` (`PhshMeshPath`, a mesh baked under `Phive/Shape/Dcc`) and `HeightField`.
`AutoCalc` keeps the shape's box, middle, volume and inertia (for a unit of mass: half sides 1, 1, 1 give 0.6667); a hull's own is in the hull's space in most files and in its place, offset added, in others.
`EnableBreakableShapeCompound` marks the pieces it breaks into.
A set's sensor bodies (`RigidBodySensorNamePathAry`) name the shapes that feel hits and touches, larger than the solid one (`Obj_Pot_A_01`: a hull 0.27 m in radius, and balls of 0.4 and 0.5 m).

`PropCollision` sets these numbers through `changeActor`'s `components` (`Physics: { "ControllerSetPath/ShapeNamePathAry/0/FilePath/Box/0/HalfExtents/X": 1 }`): they are written as `add: [{ ref: "PhysicsRef", from: <the actor itself>, set }]`, for the reason below.
Longshot's own `prop()` refits a box by the same paths, which its game runs showed.
A patch holds 10,000 changes and 1 MiB; Forge sets at most 4,000 for one prop.
Seen in the game (2026-12-22, nightly-1759) on `Obj_Pot_A_01`, whose three shapes are a hull and two balls: the solid body and the reach of the sword's hit both followed the new numbers.
Boxes, capsules and cylinders set by Forge, and props baked into the maps, are not tried yet.

**An actor's files in other actors' packs.**
The game loads a file by its path once, from whichever pack it reads first (Longshot's `docs/modding/files.md`).
An actor made from another (`$parent`) carries its parent's `Actor/<parent>.engine__actor__ActorParam.bgyml` in its own pack: `Obj_TBox_A_01`'s is in eleven other chests' packs.
116 of 859 placed props and 191 of 679 characters are held so (794 copies, each the same bytes as the actor's own).
`changeActor` writes the changed actor's pack only.
On 2026-12-22 the chest `Obj_TBox_A_01` stayed the game's in four tries; a file trace of the game showed `Obj_TBox_A_01_NoBake`'s pack opened before `Obj_TBox_A_01`'s, and the game's own chest model opened after both changed ones.
So the unchanged ActorParam, still naming the game's ModelInfo and Physics, is what was read.
With every copy patched as below, all four chests of Mido's house were drawn with the mesh and still gave their contents (seen in the game the same day, nightly-1759).
In that export pots `Obj_Pot_A_01` (the ModelInfo file itself patched) could still be picked up, and Fado, with a flag of his own changed too, could still be talked to.

A typed patch (`patches/`) whose target is a pack member goes into every pack that carries it.
How it meets a `changeActor` of the same mod (nightly-1759's own `content::merge`, run on the game's packs):

- The patches are applied first.
  An `add` from the actor itself then looks for the component the patch already names a copy of, and the whole pack is not made.
  The component has to come from an actor that still names the game's file.
- The patched members are put over the pack `changeActor` made.
  A patched ActorParam therefore loses every other reference `changeActor` set in it (clips, another component).

Link's figures are left to `changeActor` when only his look changes, since every one of them is changed then, and that was seen in the game.

Forge (`ActorFamily.Settle`, once every actor change of the export is known) does one of these for each component of an actor change.
Where other packs hold the actor's ActorParam, or the changed component's file under the actor's own name, or the actor is made from such a changed one, everything it is given is first put as components changed in copies, and nothing is left to `changeActor`'s own `model`, `skin`, `animations` and `components`:

| Given | Put as |
|---|---|
| Another game model | `ModelProjectName` and `FmdbName` in ModelInfo, and in the `ActorInfo` row |
| Pictures | A copy of the model as an own mesh's (`alias` and an asset patch that renames the textures in place), named in ModelInfo and the row; each picture under its new name in `Tex/` |
| Clips | `Model/Forge_<actor>_Clips<n>.anim.bfres.zs`, and the whole `AnimationResources` list (the game's, then the mod's) in the Animation component and the row |
| A flag's checks | The changed `ClientList` entries in AttentionSender |

A list only the file it is made from (`$parent`) has is written whole, its floats with a point: Longshot reads a whole number in a new value as an integer.
A component whose file is not in the actor's pack (a shared one, `ResidentCommon`) stays with `changeActor`.
Then, for each component:

| When | How |
|---|---|
| No other pack has the actor's file | `add` from the actor itself, as before |
| Others have it, and an unchanged actor uses the same component file | Every copy of the ActorParam is patched to name `<actor>_<component>`, the `add` is from that other actor, and each actor that took the component from this one is patched to name the game's file, so it stays as it was |
| No such actor, or something of the actor (or of one that inherits from it) had to be left to `changeActor` | The component's file itself is patched in every pack. Files made from it that lack a changed key are given the game's value. Actors that use the same file unchanged get the change too, and the export names them. A changed actor no other pack holds has a copy of its own, with the game's values where only the other changed them. Two held actors changed differently through one file: the second is left out, with a warning |
| The same, for collision | Changed in place when only that actor's pack has its files, else left the game's, with a warning |

Checked with that merge over every actor other packs hold: 285 single meshes (22 more take no mesh), 221 pairs of an actor and one that holds it, and 185 characters with clips.
In each, no two packs hold different bytes under one path, the actor names its own model, and every other actor keeps the game's model unless the export said otherwise.
Of the 285, 16 keep the game's collision.

Checked the same way for a game model, clips and a flag given together (2026-12-22): all 408 actors that need it, each alone, and each with up to two actors that hold it changed too.
Every pack held the same bytes under one path, each changed actor had its model, clips and checks, and every other actor kept the game's; in the second run 18 changes were left out with the warning.
Pictures: of 307 held actors 293 were repainted and read back with only the chosen texture renamed, 12 have no colour texture of a long enough name, and 2 (`Obj_BrokenRock_A_01`, `Enemy_Tektite_Blue_Dictionary`) stay with `changeActor`, with a warning. nightly-1759's `mod check` takes the module.
**Seen in the game (2026-12-22, nightly-1759):** another game model on `Npc_Kokiri_001_Shop_Child_ShortStock` and on other Kokiri, clips on `Npc_Zora_Ruto_Child_001`, and a picture on `Npc_Kokiri_002_Child`'s skin colour; not seen: a flag given together with those.
For a shared mod, `mod check` warns that the clips' and pictures' `.zs` files are whole files in `romfs/`; they are the mod's own.

**A model's own name.**
A BFRES keeps its file's name in itself, `<project>.<fmdb>`: the header's string pointer at `+0x20`, and at `+0x10` the offset of its characters (the pointer + 2).
In all 6,253 models that `ActorInfo` rows name it is exactly the file's name, and no other pointer of the file's structures names that string.
Longshot gives its skins' copies a new one.
Forge's copy of a model first kept the game's: pots and Fado were drawn with it, in maps where nothing loads the game's own model, but chests `Obj_TBox_A_01` stayed the game's in Kokiri Forest, where `Obj_TBox_A_01_NoBake` loads the original.
That was not why they did (see "An actor's files in other actors' packs").
Forge makes the project's part of the copy's name its own all the same, of the same length, in place, as Longshot does.

**Props baked into the maps.**
Over every map, each prop is either always in the map's `StaticCompoundBody` or never: pots (`Obj_Pot_A_*`, 564 placements) never, and chests, doors, signs and pushed blocks always, though some of those move.
Which of the two shapes the game then uses is not known.
