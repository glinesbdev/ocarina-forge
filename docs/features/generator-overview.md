# Godot project generator

`ocarina-forge-godot` reads a dump and writes a Godot 4.7 project.
Models, materials, textures, and Hyrule Field are native scenes and resources.
The user edits those in Godot.
The OcarinaForge dock can package saved placement transform edits as a Longshot mod.
Forge does not launch the game.

This builds on the viewer in [godot-spike.md](../godot-spike.md) (PR #78).
The viewer stays.
The generated project is the one you edit.
`scenes/benchmark.tscn` instances the same fly camera, and `--benchmark` writes `field-loop-160m.json` in the same shape as the viewer.

## What was run, and what was not

The original generator checks ran on Linux with the synthetic dump:

- `dotnet test godot/Forge.Import.Tests/Forge.Import.Tests.csproj` — the importer tests, including a hand-built linear FSKA clip, a `CmnTex` albedo stored under a shorter `.bntx` stem, a graveyard plant resolved from the project file, and a flat untextured slab.
- `dotnet test godot/Forge.Project.Tests/Forge.Project.Tests.csproj` — the planner, the manifest, and a headless generate when `GODOT` is set.
- Godot 4.7.2 .NET `--headless` wrote `models/Obj_Tree/Obj_Tree.tscn`, `maps/child/HyruleField.tscn`, a BC7 `textures/Bark_Alb.res`, and `.ocarina/manifest.json`.
  A second run printed `skipped` and did not rewrite the mesh.
  `--check` loaded the map and the model.
  The synthetic tree has no FSKA, so the check still prints `check curves not imported`.
- A second headless process saved an 8×8 RGBA8 `Texture2DArray` and the same pixels as a PNG, then loaded both.
  The array came back with a null image (`probe array` / `image null`).
  The PNG reloaded (`probe png image ok`) and `CreateFromImages` rebuilt an array from it (`probe bind ok`, 8×8, one layer).
  That is the editor error `img.is_null()` and `_create_from_images != OK`.
  Reading the layer back with `GetLayerData` is empty under the headless dummy renderer, so the probe checks the array's width and layer count.

Not verified, so this does not claim them:

- GPU rendering and animation playback in the Windows editor.
- Thumbnails in the editor.
  The files are `PackedScene`, `ArrayMesh`, `StandardMaterial3D`, and `ImageTexture` saved by `ResourceSaver`.
  Godot's FileSystem dock builds previews when the editor scans them.
  That scan was not watched here.
  The terrain array is rebuilt by the tool script when the scene enters the tree.
  The headless probe showed a saved `Texture2DArray` reloads empty and a PNG does not.
  The editor viewport on his machine was not opened.
- That the generated Hyrule Field matches the game, or the owner's last fly-through.
  He has to open the project.

## Hyrule Field follow-up on Windows

On Windows with Godot 4.7.2 .NET, a fresh headless import wrote 639 texture resources and reported 3 missing texture slots, down from 1,710 in the previous generated project.
The loose cliff albedo, `Tex/CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb.bntx.zs`, decoded as sRGB ASTC 6×6 and was linked from the generated cliff material.

The generated map passed `--check` with 4,516 actors.
Godot reopened 294 skeletal clips for child Epona, including its model-pose clip, and 16 for Cow.
The track paths resolved against the names in each skeleton.
The generator exited successfully and logged Godot .NET handle errors while saving the retail map and at shutdown.
A separate process reopened the map successfully.
Visual playback and a GPU benchmark remain open.

The generator loads standalone FSKA by following `Components.AnimationRef` in the actor pack to `AnimationResources`.
It also checks exact model and actor filenames for companion clips.
It binds tracks by exact bone name and records the source files in the manifest.
The curves are saved in a compressed Godot `AnimationLibrary` resource referenced by the model scene.
The generator does not evaluate ASB state machines or apply the game's retarget scale.

Godot decodes ASTC 4×4 and 8×8.
Other ASTC footprints use the managed AssetRipper decoder and feed into the same BC7 transcode path.

## Cow and Epona playback

All four Cow mesh resources and all 46 bone definitions matched between the previous project and the first textured import.
Both exports lacked mesh-skin bindings for the Cow.
The generator now reads the unsigned palette indices and attaches the weighted meshes to their skeletons.
Actor triangle winding is converted for Godot while preserving the BFRES normals.
Child Epona's body uses the eight-weight surface format.

On Windows, a focused Godot 4.7.2 headless run reopened the regenerated Cow and child Epona scenes, checked their winding and rest-pose vertices, and verified vertex motion after seeking `Def_Normal_Talk_A` and `Appear`.
Those clips use the compact FSKA curve layout.
The full Field and editor viewport were outside this playback check.

## Separate Epona libraries

Child Epona exports its own model-pose clip and the three child-rig clips from the Melody Get sequence.
The adult file named with `IsRetarget: true` in the child's animation component is excluded from this scene.
Adult Epona retains its own library.
Reimport with importer version 5 replaces the earlier child library.
