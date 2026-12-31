# Project layout and what is converted

## Layout

Stable paths, so a later phase can add files without moving these:

```text
project.godot
OcarinaForge.Generated.csproj   the C# project, named after the assembly so Godot's Build button builds it
addons/ocarina_forge/          plugin, writer, and the Forge DLLs
.ocarina/project.json          dump path and banc
.ocarina/manifest.json         each output, its romfs sources, and a source hash
textures/<name>.res            shared compressed textures
textures/icons/<kind>/<name>.png  the game's icons (items, map, menus) and pieces of its frames, for your own screens
textures/fonts/<name>.otf      the game's letters, for your own screens
materials/water.tres
materials/layered.gdshader
materials/layered_double_sided.gdshader
materials/layered_masked.gdshader
materials/layered_masked_double_sided.gdshader
locale/<locale>.po             the game's text, one file per language
events/<Flow>.cs               converted event flows and timelines, resources.json, and gamedata.json
models/<Model>/<Model>.tscn    Skeleton3D, AnimationPlayer, one mesh node per part
models/<Model>/animations.res   AnimationLibrary when the model has clips; the scene does not name it
models/<Model>/meshes/<part>_lodN.res
models/<Model>/materials/<Material>.tres
props/<Name>/                  your own objects: mesh.lsmesh, pictures, prop.json, and the scene that shows them
maps/child/HyruleField.tscn
maps/adult/HyruleField.tscn
maps/<age>/HyruleField/Actors.scn
maps/<age>/HyruleField/Navigation.scn
maps/<age>/HyruleField/Foliage.scn
maps/<age>/HyruleField/terrain.res
maps/<age>/HyruleField/terrain.tres
maps/<age>/HyruleField/terrain.gdshader
maps/<age>/HyruleField/layer_N.png
maps/<age>/HyruleField/occluder.res
maps/shared/HyruleField/actors/<area>.scn
scenes/benchmark.tscn          the fly camera, instancing main.tscn
```

Earlier versions of Forge wrote `OcarinaForge.csproj`, which the editor's Build button did not find.
The next build or reimport renames it and keeps its contents.
If both files are there, Forge keeps the one that references its libraries and moves the other to `.ocarina/backups/`.

An actor is an instance of its model scene, with the banc translate / rotate / scale.
In `Actors.scn`, actors are grouped under their area (`Actors/KokiriForest`), then by kind: a node for each first part of their names, such as `Land`, `Obj`, `Enemy` or `Npc` (`Actors/KokiriForest/Land/Land_Kokiri_Rock_B_01_...`).
A shared area scene groups its actors the same way.
Exits and start points, which have no model, are markers under `Exits` and `StartPoints` (see [Exits and start points](exits-and-start-points.md#exits-and-start-points)).
Effects are markers too, under `Effects` in the map's own scene, put there when it is first opened ([effects](light-and-sky.md#effects)).
The groups are only for finding things: the export reads every actor wherever it is in the map, and an actor moved to another group stays the same placement.
Open `Actors.scn` to edit individual placements or enable **Editable Children** on the Actors instance to make overrides in the map.
Helpers, bounds boxes, and the other omitted shapes are not written.
LOD 0 ends at 72 m and LOD 1 begins there, the same ranges as the viewer.
The viewer batches repeats with MultiMesh.

`.ocarina/manifest.json` is version 1.
`files` maps a `res://` path to `kind`, `sources` (romfs paths; a pack member is `archive#member`), and `hash`.
The hash is SHA-256 of the importer id `godot-project-7` plus the raw bytes of those files.
It is not a hash of the Godot file, so a hand edit of an unchanged output is left in place.
`map` and `model` entries also hold `version`, the writer version that went into their hash.
A source change, or a project whose manifest has an earlier importer version, rewrites that output.
A map scene, actor scene, foliage or navigation scene, model scene, or material that is about to be written again is first copied to `.ocarina/backups/<date-time>/`.
A later exporter can generate a second, untouched project and diff the two.
Orphan files from a removed actor are not deleted.
The viewer's import cache is a separate id, `godot-spike-20`.

## Your changes to a map

Actors you move, add or set up are saved in the map's scenes under `maps/`, which Forge wrote.
When Forge writes a map again, it replaces those scenes.
That happens when the map's other age is added, when a newer importer or writer made the output old, and when its game files changed, in a build or a reimport.
Only placed prefabs are carried over, from the map scene and its `Actors.scn`.
Moved, added and changed actors are not.
Copies of the replaced scenes go to `.ocarina/backups/<date-time>/`.
`maps/` is in the project's `.gitignore`, so your map edits are not in a git repository of the project.
Keep your own copy of `maps/` if you want their history.

Forge records what each map scene it writes is, as a hash in `.ocarina/map-scenes.json`.
A scene that differs from its record is one you changed.
Saving a scene without a real change may still change its bytes, and then the map counts as changed.
The actor scenes two ages share count for both.
A project made by an earlier Forge has no record, so its maps **may have** your changes until Forge writes them.
Nothing is written again to make the record.

Before a build writes such a map again, it names the maps with your changes:

- **Add maps** in the editor, under the list.
- The builder, above the other text about the project.
- `new` and `reimport`, in a line of their output before anything is written.
  They do not stop to ask.
  Which maps changed game files will write again is only known during the build, so for those the line says "If this build writes a map again".
- **Reimport from dump** in the editor, which asks first when a map has your changes, or may have, and then saves the open scenes.

The same writer runs from the CLI and from **Ocarina Forge → Reimport from dump** in the Godot editor.
In the editor you can go on working while it runs, and its button cancels it (see [Add maps in the editor](maps-open-and-add.md#add-maps-in-the-editor)).
Run CLI reimport once after updating Forge to install the updated addon and DLLs in an existing project.
After an editor reimport, an open map that was written again is loaded anew, unless it has changes of yours that are not saved.
Both import every selected map again and write only the outputs whose inputs changed.

**Memory.**
An import holds one map at a time, with all its models, and lets go of it before the next.
Three things keep that small, and matter if the importer is changed:

- An animation key never changes.
  The tracks of every model that uses a clip file share the keys as read (`RawKeys`), and keys compensated for one skeleton (`ImportedBoneTrack.Keys`) are worked out when the model is written, not kept.
  Read `Keys` once and hold the list, since every read works it out again.
- `ImportedModel.Settle` lets go of the meshes from before binding and of the shapes of detail levels 2 and up, which nothing draws.
  A settled model cannot be bound to more clips.
- `ProjectEmitter` collects after each map.

Measured 2026-12-22 on Windows with the CLI `reimport`, writing Dodongo's Cavern, Market (child) and Zora's Fountain (child) from nothing, one run each: peak private memory 19.5 GB before and 7.4 GB after, and Godot ran for 321 seconds before and 265 after (the computer has 32 GB, and the larger run did not all stay in memory).
The same files came out, apart from the random `unique_id` Godot gives each node of a scene.

A build from the desktop builder, or `new --map` on an existing project, is quicker.
It hashes the files recorded in the manifest and does not import a map or model whose files are unchanged and whose outputs are all present.
In one run on a Windows project with eight maps, adding one boss arena took 88 seconds and a build with nothing to add took 11; before this, adding one map took about 13 minutes.
A file added to the dump that the earlier import did not read is only noticed by a reimport.

When Forge changes how skeletons, skin, or clips are written, a build also imports again the models the project holds from before the change: those with clips, those with a mesh left off the skeleton, and those with unevenly scaled bones.
The maps that place them are not rewritten, and the model scenes it replaces are copied to `.ocarina/backups/` first.
The first build after such an update takes longer for this.

## Converted

- BFRES meshes, LODs 0 and 1, normals, source UVs, and the bind-pose bake the viewer already does.
  Forge regenerates cached models that have UVs for this correction and reuses texture resources whose inputs are current.
- `Skeleton3D` from FSKL: name, parent, local translation, quaternion (Euler flag `0x1000` is converted first), scale.
  The synthetic tree has no FSKL, so its scene has an empty skeleton.
  A model that has one gets a bone per dictionary entry.
- FSKA clips for that skeleton's `AnimationPlayer`, in `animations.res` beside the scene.
  The scene does not name that file, so a map opens without reading the clips of every model in it.
  Forge attaches them, as the library `""`, when a model's own scene is the open tab (`GameClips`), for the walk preview, for **Save the model for Blender** and for `check`.
  Saving the scene does not write them into it (`clips_keeper.gd` takes them off while the editor writes).
  An actor inside a map has no clips in the Animation panel, and a script of your own loads the library itself.
  The first build with this Forge takes the reference out of the scenes a project already has, and imports nothing again (`ModelClips.Detach`).
  Each clip is an animation named from the file: `Skeleton:<bone>` tracks for position, rotation, and scale, at 60 frames a second (`ActorAnimations.Fps`; measured in a game run, 2026-12-19).
  Loop follows flags bit 2.
  Euler clips are converted to a quaternion before the key is written.
  A model with skin weights gets a `Skin` from the rest pose, and the weighted meshes are children of the skeleton.
  Smooth vertices stay in model space.
  Skin 0 and skin 1 are bone-local and are baked into model space when the bone has a rigid-matrix index.
  Vertex bone indices are read through the matrix palette, which each shape's bone table confirms.
  A clip that has no track for a bone shows it at rest.
  Bone flag `0x800000` is folded into the rest locals and the clip keys.
  The synthetic tree has no FSKA, so its library stays empty and the check still says `check curves not imported`.
  A file that has clips prints `check clips N`, and the scene metadata says the 30 fps rate was not measured.
- `StandardMaterial3D` for opaque, alpha, and scissor materials.
  Water is one shared unshaded material.
  Missing albedo uses the same flat colours as the viewer.
  Godot reads every albedo picture as sRGB by itself, so nothing else is set: `albedo_texture_force_srgb`, which Forge set until 2026-12-22, converts it a second time (measured in Godot 4.7.2: 0.50 showed as 0.21 and 0.30 as 0.07, with RGBA8, BC1, and BC7), and dark colours came out black.
  The first build after that takes the setting out of a project's older generated materials (`MaterialColours`, `coloursCorrected` in the manifest) and leaves the rest of them as they are.
- Textures as `ImageTexture` resources whose image is the compressed blocks (BC7, BC1, BC3, BC4, BC5, RGBA8).
  A BC1 picture with see-through pixels is stored as BC3.
  ASTC is transcoded to BC7 the same way as the viewer (long edge 1024) because desktop AMD does not sample ASTC.
  `Image.Compress` needs the Godot editor binary, including `--headless`.
- Terrain as a mesh plus the viewer's blend shader (chosen layer, other layer, blend weight).
  Each MaterialAlb layer is decompressed to RGBA8, resized to one shared size (long edge at most 1024), and written as `maps/<age>/HyruleField/layer_N.png`.
  The terrain node is a tool script that builds the `Texture2DArray` from those PNGs when the scene enters the tree, in the editor and at play.
  `ResourceSaver` does not keep the array's images: a saved array reloads with `img.is_null()`, and the editor draws the magenta checker.
  No `.mate` means the flat earth colour, which is what the synthetic field does.
- Hyrule Field's Child or Adult baked ground is generated as `maps/<age>/HyruleField/ground_height.res`, a 4001 × 4001 Godot `Image` in `FORMAT_RF`.
  Each red value is a world Y height in metres.
  Pixel (0, 0) is world (−2000, −2000) in XZ.
  Columns follow +X and rows follow +Z.
  NaN marks uncovered samples.
  The map root's `ocarina_ground_height` metadata holds the resource path.
  For example, `ground.get_pixel(1933, 2520).r` reads world (−67, 520).
  The generator also uses these samples to rebuild the visible `terrain.res` and its occluder, retaining terrain painting and existing visual tile coverage.
  Uncovered points on the existing visual tiles keep their TerrainArc elevations.
- Hyrule Field's native navigation lives under **Navigation** in the scene.
  Each `NavigationRegion3D` references a `NavigationMesh` in `maps/<age>/HyruleField/navigation/`.
  The **SeamLinks** children connect the game-authored crossings.
  `Terrain` remains the visual mesh and shares the same world axes and units.
  In the 3D editor toolbar, use **View → Gizmos** and set **NavigationRegion3D** and **NavigationLink3D** to the closed-eye state to hide the viewport overlays.
  A new map starts with **Navigation** and **TerrainOccluder** hidden, since the editor draws lines for them over the whole map; the eye beside each shows it.
  A build that writes a map again keeps what is hidden and shown among the parts under the map's root (`HiddenNodes`).
  A hidden occluder does not cull, so the terrain's script shows it at play.
  **Debug → Visible Navigation** controls the overlay in the running game.
  The generated project uses a finer navigation edge merge grid to retain the imported polygons' small edges.
- The editor preview light rig: directional colour `(1, 0.949, 0.839)` energy 2.6 from `(18, 36, 14)`, ambient `(0.557, 0.627, 0.565)` energy 0.55, ACES exposure 1.05, shadows off.
  An open map is shown in the game's light instead, unless you switch that off ([light and sky](light-and-sky.md)).
  Behind the map is a plain sky (`MapSky`), Forge's own and not the game's, which metal reflects.
  The ambient light does not come from it, so other surfaces keep their colours but for a faint sheen.
  Every map has it, those indoors too.
  A build adds it once to maps from before 2026-12-22 whose environment is still as Forge wrote it; to be without it, set the background of the map's **WorldEnvironment** to a colour.
  The viewer has no sky.
- Texture search, helper hiding, and plant name suffixes from the viewer, plus the shorter-stem bundle search, the letter suffix, and the flat-slab hide described in [formats.md](../formats/godot-readers.md#godot-spike).
  The load summary adds `load omitted` and the benchmark JSON adds `shapesOmitted` (and, on the viewer, `omitted` with the shape names).

## Not converted

- **Material, visibility, and shape animation.**
  FSKA bone curves are read.
  `FMAA` / `FSHU`, bone visibility, and shape curves are not.
  The 30 fps playback rate is a guess.
  Cubic curves are sampled, then Godot interpolates those samples linearly.
  The viewer still bakes poses and does not play the clips.
- Models stored as `.bfres.mc` ([five in the dump](../formats/models.md#bone-indices-and-the-shapes-bone-table)).
- Actor behaviour, exported properties, AI, and events.
- Audio.
- Gameplay collision bodies and Phive collision for placed objects.
  The height map is saved as data for terrain tools and queries.
- Normals, emission, and wetness, and the roughness of what is not metal.
  Metal on blended materials.
  Tints, blended pictures, and dirt are drawn for the shader formulas that are understood ([Tints](../formats/materials-and-textures.md#bfres-materials-version-10)), and not for the others.
- FSHP flag `0x10`, external GPU buffers, `.bfres.mc`.
- Mod export of edited meshes, materials, or terrain.
  A mod's `romfs/` gets the files put in `mod/romfs/` and Forge's [copies of data, message, map, and collision files](export.md#changes-a-patch-cannot-say); Forge writes no model, texture, event flow, or terrain files.
