# Model catalog, asset library and your own props

## Model catalog

The `models` command writes an editable Godot library from a dump, independently of map placements.
It discovers loose BFRES containers under `romfs/Model` and BFRES members of actor packs, then reads the mesh entries inside each container.
Standalone animation, skeleton and texture companion files are excluded from the model list.
When actor ModelInfo names the model, the importer can follow that actor's animation component.
The catalog uses the same mesh, material, skin and animation writers as the map generator.

```powershell
dotnet run --project godot/Forge.Cli -- models D:\dump D:\ocarina-models --godot $env:GODOT
```

Omit `--prefix` to scan the whole dump.
Add `--prefix Animal_` for a smaller catalog.
Open `project.godot` and choose a scene under `models/` in Godot's FileSystem dock.
`reimport` retains the catalog's source and filter.
It checks the same source manifest and skips current resources.
A catalog does not need a banc or a generated map.

The generator writes `.ocarina/model-catalog.json` with the status and source of each model.
It records unsupported containers, models without a drawable mesh, missing texture references, and write failures.
See the format limitations below for external GPU buffers and unsupported shapes.

Godot 4.7.2 .NET can report `Handle is not initialized` while retrieving cached resources during large imports.
Forge now loads each model's texture dependencies outside the resource cache and keeps those references alive while saving the model.
If an older catalog process stops, run `reimport` after it exits to pick up the updated addon and reuse the saved checkpoints.
[Godot issue #112067](https://github.com/godotengine/godot/issues/112067)

The field writer saves actor placements as external scene references in a compressed Godot subscene.
The writer stages private path references so the saver can record the real paths without loading the models and textures.
It also keeps the terrain resources it creates alive until the map is saved.
Godot resolves the actor references when you open the map.

The long line visible in child Epona's cutscene preview connects `Root` to `Skl_Root`.
Godot draws it as a skeleton link.
The child cutscene moves `Skl_Root` away from the local origin by up to about 13 m while the limbs keep their proportions.
The catalog preserves that authored movement.

## Asset library

**Actors** in the **Game Library** dock imports one actor's model into a map project, whichever maps place that actor.
No map is read.

1. Open the Game Library, beside FileSystem, and its **Actors**.
   It lists the dump's actors that a map would draw and whose actor pack holds or names a model.
   The list is read once for each editor session.
   An actor that no map in the dump places is marked **(no map places it)**, and selecting it shows a warning: it may not work in the game, or may stand in its default pose, as one such actor did.
2. Search by name in the box at the top.
   Several words must all match, such as `npc shop`.
3. Select an actor and use **Import**, or double-click it.
   The model, its materials, textures, and animations are written under `models/` and `textures/`, the same files a map that places the actor would write.
   The editor waits until the import finishes.
4. To place it, open a map scene and drag the actor from the list into the 3D view, or use **Add to open map**, which puts it in front of the editor camera.
   An actor that is not imported yet is imported on the way ([where it lands](editor.md#dragging-into-the-3d-view)).
   It appears under `Actors`, named like a map's own actors: the actor name and a new placement hash.
   The hash is also kept in the instance's `ocarina_new_hash` metadata and becomes the placement's hash in the exported mod.
   You can also drag the model scene from the FileSystem dock into the map.
   Save the map.

**Make my own from this…**, below the list and in an actor's right-click menu, makes a character, an enemy or an object of your own that begins as a copy of it: see [Your own actors](your-own-actors.md).

The project records the actors in `libraryActors` in `.ocarina/project.json`, and every later build or reimport keeps their models.
Names are the game's actor names; the dock has no translated names.
The selected actor gets a [picture](prefabs.md#pictures), as does every row of a search that finds 24 or fewer.
An actor that is listed but whose model cannot be read says so when imported.

Export adds each new instance as a new placement (see [Export a Longshot mod](export.md#export-a-longshot-placement-mod) below).
The actor goes in the Static or Dynamic bank according to how the maps place it.
It has default settings: no parameters or links, and baked collision only as [Copy baked collision](export.md#export-a-longshot-placement-mod) gives it.
The owner reported on 2026-11-30 that an enemy added to Hyrule Castle, where the game never places it (`Enemy_Peahat_Larva`), had its animations and collision, could hurt the player, behaved normally, and could be killed.
That is one actor: another may need parameters, or something its usual map provides.

**Chests, hearts and gold Skulltulas stay opened, taken or beaten.**
A new one, or a copy of one, is remembered with the save, as the game's own are, with nothing for you to set.
The mod then changes what the game saves, so Longshot keeps the saves made with it in a folder of their own: the player starts without the saves made before, and has them again without the mod.
The export says so once.
Turn on **Comes back after a load** at the top of the Inspector for one that is to be there each time; a mod where all of them have it on needs no saves of its own.
Chests, a piece of heart and a gold Skulltula were seen in the game to stay as they were left (2026-12-25 and 2026-12-26); the others are Preview ([how it works](../formats/flags.md#what-a-placement-remembers)).
A model scene you made yourself, or one from a model catalog, is not an actor and is not exported.

Instances placed by hand live in the map scene.
A build that writes that map again keeps a copy under `.ocarina/backups/` but does not carry the instances over.
[Placed prefabs](prefabs.md#prefabs) are the exception: a build keeps them.

### Your own props

**Preview.**
An object the game does not have, from your own mesh: a table, a statue, a crate.
The mod needs Longshot v4.3.0 (or nightly-1759), whose `prop()` makes the actor on the player's PC.
In a game run on 2026-12-23 (nightly-1759) the owner saw one made from an OBJ with a colour picture in Kokiri Forest: its shape and picture were right, and its box was where the editor shows it.
A glTF's picture and the bumps, roughness and metal pictures have not been seen in the game yet.

1. In the Game Library's **Actors**, open **Your own props** and use **New prop from your mesh…**.
   It takes an OBJ or a glTF (`.glb`, `.gltf`), in metres, Y up, facing +Z.
   The prop is stood on the mesh's lowest point and centred on it.
   At most 200,000 vertices and 200,000 triangles.
2. A glTF brings its colour picture.
   With a Longshot builder that has `mod mesh`, several materials are laid out on one picture; without one, Forge uses the first material's and says so.
   For an OBJ, or to change it, choose a PNG under **Pictures**: colour, bumps (a normal map), roughness and metal, each at most 4096 pixels a side.
   A new mesh that comes with a picture drops the prop's old ones.
3. **Solid** gives it one box the size of the mesh to stand on and walk around, so the space under a table is solid too; the list beside it says what it sounds like.
   Without it, Link walks through.
4. Open a map and use **Add to open map**, or drag `props/<Name>/<Name>.tscn` into it.
   Scale it the same on every axis: the export warns otherwise, since the box may not fit.
   Save the map and export.

A prop has one opaque material and no animation, and does nothing by itself: no prompt, talk or drop.
Each is a folder `props/<Name>/` with `mesh.lsmesh` ([formats.md](../formats/models.md#longshots-static-mesh-lsmesh)), its pictures, `prop.json` (`collision`: `box` or `none`; `material`) and the scene that shows it (`<Name>.tscn`, `<Name>.mesh.res`).
A build leaves the folder alone.
Rename, duplicate or delete the folder in FileSystem to rename, copy or remove the prop, as with [an actor of your own](your-own-actors.md#in-filesystem): its placements and your blocks follow a new name, and Forge asks before it takes the placements of a deleted one out of your maps.
After changing a picture in the folder by hand, choose it again in the dock to see it in maps; the export reads the file itself.

The export puts each prop that a map holds in the mod (`props/<Name>/`), declares it in Forge's content module (`src/forge-content.ts`, permission `content.add`), and adds its placements to the map's Dynamic file under the name Longshot gives it, `Obj_<word of the mod's id>_<Name>`.
So changing the mod's id changes the names.
The id is the one in your own `mod.toml` when you have one, and else the one you export under.
A prop whose files cannot be used, or a mod that cannot hold Forge's content module (textures, a `mod.toml` of your own that [Forge cannot add to](mod-files-and-data-edits.md#your-own-manifest-and-content-module), or a Longshot that reads `mod.json`), leaves the prop and its placements out with a warning.
From the command line: `Godot --headless --path <project> -- --new-prop <mesh file>`.
