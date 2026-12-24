# Godot project generator

`ocarina-forge-godot` reads a dump and writes a Godot 4.7 project. Models, materials, textures, and Hyrule Field are native scenes and resources. The user edits those in Godot. The OcarinaForge dock can package saved placement transform edits as a Longshot mod. Forge does not launch the game.

This builds on the viewer in [godot-spike.md](godot-spike.md) (PR #78). The viewer stays. The generated project is the one you edit. `scenes/benchmark.tscn` instances the same fly camera, and `--benchmark` writes `field-loop-160m.json` in the same shape as the viewer.

## What was run, and what was not

The original generator checks ran on Linux with the synthetic dump:

- `dotnet test godot/Forge.Import.Tests/Forge.Import.Tests.csproj` — the importer tests, including a hand-built linear FSKA clip, a `CmnTex` albedo stored under a shorter `.bntx` stem, a graveyard plant resolved from the project file, and a flat untextured slab.
- `dotnet test godot/Forge.Project.Tests/Forge.Project.Tests.csproj` — the planner, the manifest, and a headless generate when `GODOT` is set.
- Godot 4.7.2 .NET `--headless` wrote `models/Obj_Tree/Obj_Tree.tscn`, `maps/child/HyruleField.tscn`, a BC7 `textures/Bark_Alb.res`, and `.ocarina/manifest.json`. A second run printed `skipped` and did not rewrite the mesh. `--check` loaded the map and the model. The synthetic tree has no FSKA, so the check still prints `check curves not imported`.
- A second headless process saved an 8×8 RGBA8 `Texture2DArray` and the same pixels as a PNG, then loaded both. The array came back with a null image (`probe array` / `image null`). The PNG reloaded (`probe png image ok`) and `CreateFromImages` rebuilt an array from it (`probe bind ok`, 8×8, one layer). That is the editor error `img.is_null()` and `_create_from_images != OK`. Reading the layer back with `GetLayerData` is empty under the headless dummy renderer, so the probe checks the array's width and layer count.

Not verified, so this does not claim them:

- GPU rendering and animation playback in the Windows editor.
- Thumbnails in the editor. The files are `PackedScene`, `ArrayMesh`, `StandardMaterial3D`, and `ImageTexture` saved by `ResourceSaver`. Godot's FileSystem dock builds previews when the editor scans them. That scan was not watched here. The terrain array is rebuilt by the tool script when the scene enters the tree. The headless probe showed a saved `Texture2DArray` reloads empty and a PNG does not. The editor viewport on his machine was not opened.
- That the generated Hyrule Field matches the game, or the owner's last fly-through. He has to open the project.

## Hyrule Field follow-up on Windows

On Windows with Godot 4.7.2 .NET, a fresh headless import wrote 639 texture resources and reported 3 missing texture slots, down from 1,710 in the previous generated project. The loose cliff albedo, `Tex/CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb.bntx.zs`, decoded as sRGB ASTC 6×6 and was linked from the generated cliff material.

The generated map passed `--check` with 4,516 actors. Godot reopened 294 skeletal clips for child Epona, including its model-pose clip, and 16 for Cow. The track paths resolved against the names in each skeleton. The generator exited successfully and logged Godot .NET handle errors while saving the retail map and at shutdown. A separate process reopened the map successfully. Visual playback and a GPU benchmark remain open.

The generator loads standalone FSKA by following `Components.AnimationRef` in the actor pack to `AnimationResources`. It also checks exact model and actor filenames for companion clips. It binds tracks by exact bone name and records the source files in the manifest. The curves are saved in a compressed Godot `AnimationLibrary` resource referenced by the model scene. The generator does not evaluate ASB state machines or apply the game's retarget scale.

Godot decodes ASTC 4×4 and 8×8. Other ASTC footprints use the managed AssetRipper decoder and feed into the same BC7 transcode path.

## Cow and Epona playback

All four Cow mesh resources and all 46 bone definitions matched between the previous project and the first textured import. Both exports lacked mesh-skin bindings for the Cow. The generator now reads the unsigned palette indices and attaches the weighted meshes to their skeletons. Actor triangle winding is converted for Godot while preserving the BFRES normals. Child Epona's body uses the eight-weight surface format.

On Windows, a focused Godot 4.7.2 headless run reopened the regenerated Cow and child Epona scenes, checked their winding and rest-pose vertices, and verified vertex motion after seeking `Def_Normal_Talk_A` and `Appear`. Those clips use the compact FSKA curve layout. The full Field and editor viewport were outside this playback check.

## Separate Epona libraries

Child Epona exports its own model-pose clip and the three child-rig clips from the Melody Get sequence. The adult file named with `IsRetarget: true` in the child's animation component is excluded from this scene. Adult Epona retains its own library. Reimport with importer version 5 replaces the earlier child library.

## Open a map

The top of the **Ocarina Forge** dock lists the project's maps by age (child, adult, shared). Choose one and **Open map**.

1. The map's files are first read on Godot's loading threads, many at once, and the editor can be used meanwhile. The dock counts the files as they are read. Its bar moves while the files are being listed, then shows how many of them are read; for Hyrule Field listing takes most of the read.
2. Then the editor opens the map. It waits for that last part, as it does for any scene.
3. A map that is already open is only switched to.

One map is opened at a time: asking for another meanwhile says so, and switching to a map that is open works. If you open the map being read from the file list, the read stops there. **Open the usual way** stops reading ahead and opens the map as the file list does, keeping what was read by then. A read that fails also ends in the usual opening, with a message in the dock. While a map is being opened, **Reimport from dump** and **Export Longshot Mod…** wait their turn. Closing the editor or switching the addon off during a read waits for the files on their way and opens nothing. The addon does the same when the scripts are rebuilt.

**The FileSystem dock and the editor's start open maps this way too.** A double-click or Enter on a map scene (`res://maps/<age>/<map>.tscn`), or on a scene that is part of a map (`res://maps/<age>/<map>/Actors.scn`), in the FileSystem dock opens it as **Open map** does; other scenes and files open as before. Maps left open when the editor closed are reopened the same way at its next start, one after another once the editor is up, and then the scene that was current is shown again; the editor reopens its other scenes itself, first, so maps end up as the last tabs. **Open Scene**, Quick Open and Open Recent in the Scene menu still read one file after another. A headless Godot, such as the command-line build and export, always reads that way: threaded reading there printed rendering errors in some runs.

How, since Godot 4.7.2 offers a plugin no hook before it loads a scene (the FileSystem dock calls the editor's loader directly on a double-click or Enter, and the Scene menu does the same):

- **The FileSystem dock:** a plugin's `_input` sees an event before the dock does. `OcarinaPlugin._Input` takes a left double-click over a map row of the dock's tree or file list, or `ui_accept` while the tree or list has the keyboard and one map is chosen, marks it handled so the dock never gets it, and hands the scene to the map list (`MapOpenDock.OpenScene`). Checked headless: without the plugin's `_input`, the editor itself opened the map (`MapAddDockTests`). A modal dialog in front takes all input, the editor's own included.
- **The editor's start:** the editor saves its layout to `.godot/editor/editor_layout.cfg`, with the open scenes under `EditorNode`, `open_scenes` and `current_scene`, and calls each plugin's `_get_window_layout` after writing them, with the same file (checked by a probe plugin, 2026-12-16). `OcarinaPlugin._GetWindowLayout` moves the maps from `open_scenes` to its own section, `[OcarinaForge]` `open_maps`, and keeps `current_scene` there (the editor's becomes its first other scene). At the next start the editor reopens the rest, then calls `_set_window_layout`, from which `MapOpenDock.OpenInTurn` opens the maps one by one, reading ahead, and then shows the one that was current. Maps still waiting when the editor closes again, the one being read included, stay on the list. With no map open, the section is removed. A headless editor leaves the layout alone. Not checked in a windowed editor by a test.

### How it reads, and why

`ReadAhead` (in `Forge.Project`) lists what the map needs on a thread of its own with `ResourceLoader.get_dependencies`. Each file gets its own `load_threaded_request`, without sub-threads, **only once everything it needs has been read**, with at most 512 requests at a time. The dock takes each file as it is read, holds them until the editor shows the map, and then lets them go.

Both halves of that rule come from Godot 4.7.2 on Windows. Keep them if this is changed:

- **No sub-threads.** One request for the map's scene with `use_sub_threads` is less code and was a little quicker, but what it reads is never freed. After Hyrule Field was opened that way and closed again, the editor still held 3,010 MB (7,600 resources) against 1,169 MB (34) after the usual opening, and warned at exit that thousands of objects had leaked. A script that read a map the same way and let it go left the same behind.
- **No loading thread waiting for another file.** With every file requested at once, the editor hung for good when its file list opened the map that was being read (once in the editor, once in a script). Reading on threads of our own, which also wait for one another, hung the same way in a script. Requesting a file only after its dependencies are read did not hang in the editor or in eight script runs that loaded a map on the main thread meanwhile. Why Godot hangs was not traced into the engine.

**Triangles to click on.** The editor's 3D view asks every mesh it shows for its triangles, to test clicks against (`mesh_instance_3d_gizmo_plugin.cpp`), all in the map's first frame: 4.0 s for Market's 2,202 meshes (3.8 million triangles). A mesh keeps them once made (`Mesh::generate_triangle_mesh`), so `mesh_triangles.gd` makes them on worker threads as the meshes are read, and the map opens when they are done. Two things to keep if this is changed. A mesh reads its data from the rendering server, which answers another thread only when the editor's thread lets it, so that thread must call `RenderingServer.force_sync` while it waits: a plain wait never ended. And it is not C#, where each mesh would get an object that keeps it in memory. A mesh another open scene already uses is left alone.

### Measured

On 2026-12-01, Godot 4.7.2 .NET on Windows (Ryzen 9 5900X, 31.9 GB, Radeon RX 7800 XT, NVMe, warm file cache), on a copy of a project with child Hyrule Field, Hyrule Castle, and Forest Temple. Two runs of each, each in a new editor with no scene reopened, V-Sync and the editor's idle sleep off. **File list** is the editor's own opening, **dock** this list's.

| Map | Until the editor's opening returns: file list, dock | Until the map's first frame: file list, dock | Peak private memory (MB): file list, dock |
| --- | --- | --- | --- |
| Hyrule Field | 11.2 and 11.8 s, 5.6 and 5.7 s | 16.0 and 16.9 s, 10.7 and 10.8 s | 6,950 and 7,216, 7,296 and 7,463 |
| Hyrule Castle | 8.7 and 8.7 s, 5.1 and 5.1 s | 10.7 and 10.8 s, 7.1 and 7.1 s | 5,261 and 5,380, 5,499 and 5,520 |
| Forest Temple | 3.9 and 3.9 s, 1.9 and 1.9 s | 6.2 and 6.3 s, 4.2 and 4.2 s | 3,777 and 3,802, 4,010 and 4,055 |

- The dock's times include its read: 4.3 s of Field's, 4.7 s of the Castle's, 1.5 s of the Temple's. The longest frame while reading was 25 to 42 ms.
- The drawing after the opening returns, about 5 s for Field, is the same either way. (Since 2026-12-22 the dock makes the triangles to click on beforehand, below.)
- On 2026-12-22, on a copy of a project with child Hyrule Field, Kokiri Forest, and Market, editor start with one map to reopen, two runs each: with the triangles made beforehand, the freeze after Market was shown was 0.9 s or less against 4.2 s, and Market settled 2 s sooner in the pair where both settled at once. A start that reopened `HyruleField/Actors.scn` showed it after 16.3 s, against 36.0 s when the editor reopened it itself. Most of what is left of Market's read is its actors' animation clips.
- The same nodes, meshes, surfaces, and vertices came out. Godot's own memory count was the same afterwards, within 15 MB.
- Field, one run each with the editor's default frame pacing: returns at 12.4 s and 5.8 s, first frame at 18.0 s and 11.3 s. In one run with 100 ms set between frames, as an editor without focus has them by default, the dock's opening returned at 5.9 s.
- After one open and close of Field, Godot's memory count was back to the usual (1,180 MB against 1,169 MB), but the process held more private memory: 4,740 MB against 3,649 MB in one pair of runs, 4,965 MB against 4,250 MB in another.
- Opening and closing Field four times in one editor ended at 5,654 MB of private memory from the file list and 5,634 MB from the dock, so that difference did not add up. Both grew from one round to the next.
- Neither a Linux machine nor another GPU was tried.

## Add maps in the editor

Under the map list, the **Ocarina Forge** dock has **Add maps from the dump**: add maps to the project you have open, without the Forge Builder.

1. **Find maps to add** reads the dump the project was made from (`dump` in `.ocarina/project.json`; for a game taken from a `.nup`, the folder it was extracted into) and lists the maps the project does not hold, by name and age. A filter box narrows the list. Select one or more.
2. Under the list, a note says what adding them would do. Adding the other age of a map the project holds writes that map again, because the two ages share actor scenes. The note names those maps and **Replace existing scenes** must be ticked before **Add maps** works, as in the builder. The editor saves its open scenes first, copies of every scene that is replaced go to `.ocarina/backups/<date-time>/`, and a replaced scene that is open is reloaded. Placed prefabs are carried over (see [Prefabs](#prefabs)); your other edits in it are not merged: copy them across from the backup.
3. **Add maps** imports them. A bar and the text under it show which map is being written. **Cancel** stops after the map being written and puts the project back as it was.
4. When it ends, the new files are scanned, the maps leave the list, the map list above shows them, and the first one is opened the way **Open map** opens one.

While it runs, **Reimport from dump**, **Export Longshot Mod…** and opening a map wait their turn.

### What it does underneath

It is the builder's import, not a copy of it. `MapAdding` (`Forge.Project`, no Godot types) reads the project and its dump, lists the maps not held, and uses `ProjectUpdate.Plan`, the builder's own plan, to say what is added and what is written again. **Add maps** puts the held banks and the new ones in `selectedBancs` of `.ocarina/project.json`, which is exactly what the builder's **Add maps** does, and then runs `ProjectEmitter.GenerateSteps`, the same writer as `--generate` and **Reimport from dump**, as steps. A map or model the files of which are unchanged is skipped as before, so held maps are only compared, not imported again (`Reuse`); the new map reuses the models and textures the project already holds.

Undo is the builder's `RunJournal`, started with `inEditor: true`. Everything the import writes goes through it, so a **Cancel**, or an error in the middle, removes the files the import added and puts back those it replaced, including `.ocarina/project.json` and the manifest. Unlike a builder build, a journal started in the editor leaves Godot's own cache under `.godot/` alone on rollback: the open editor writes there itself, and removing what it added would break it. An error in the middle puts the project back too, where a failed builder build keeps what it finished; pressing **Add maps** again starts over. Closing the editor during an import does the same.

### What cannot be done from inside the editor

- **The editor is busy while a map is written.** The writer makes Godot resources, meshes, textures and scenes, which it does on the editor's main thread (a background thread is not safe for what it calls). The dock gets a frame between maps, so the bar and **Cancel** work between them, but one large map, such as Hyrule Field, freezes the editor for as long as it takes. **Cancel** acts after that map. The builder runs the same code in a separate headless Godot and does not have this limit.
- **It cannot update the addon.** The importer that runs is the one compiled into the open project (`addons/ocarina_forge/lib/*.dll`, built by `dotnet build`). A project made by a Forge from before this feature has no **Add maps** control and has to be refreshed once by a builder (**Rebuild project**, or the CLI `reimport`). Newer importer code, a new importer version, or a changed template cannot be loaded into a running editor either: Godot holds the assembly, and compiling it is the builder's `dotnet build`. If an older importer made the project (importer version differs), every map is written again, which the dock treats like the other age: it asks for **Replace existing scenes**.
- **A refresh is built again, and a build in the editor can unload Forge.** A refresh copies only the add-on files and libraries whose contents changed, and dates them now (`ProjectScaffold.CopyIfChanged`): a copy that kept its source's older date was taken by MSBuild for one it had built, so Godot kept running the old add-on. Godot's **Build** unloads the project's code (Forge's libraries with it) before it loads the new build; System.Text.Json's cache of the types it serialized held them, the unload failed and the editor was half working until restarted. Each plugin registers `AssemblyUnload` as it starts, which clears that cache when the unload begins (`AssemblyUnloadTests` checks a collectible load context is collected with it and kept without it). Not yet checked in a running editor.
- **It cannot make the project or take a `.nup` apart.** Creating a project (scaffolding, the first build), and Longshot's `extract-romfs` of a `.nup` to a `romfs` folder, stay in the builder. The dump the project was made from has to be there; a missing dump is said in the dock.
- **It cannot add maps from another dump**, or take a game map out. As in the builder, the game's maps cannot be
  removed; a new map can ([Deleting a new map](#new-maps)).
- **Godot's cache is not rebuilt for you.** New files are scanned (so the FileSystem dock and the map list show them). Under `.godot/` Forge only adds lines to the editor's list of files ([Scanning files](#scanning-files)). A file something else holds open is not undone, and the dock says how many.
- **No game run.** Nothing here starts the game. This was checked in a headless Godot editor with a synthetic dump (see `MapAddDockTests`); it was not played, and a large real map was not added from the dock.

## Scanning files

The editor keeps a line for each file in `.godot/editor/filesystem_cache10`: type, uid, time, and the files it needs. On opening (**Scanning Files** in the FileSystem dock) it trusts a line whose time is the file's, and otherwise opens the file four times over, on one low-priority thread. It then reads every new scene once more for its groups. After a build every generated file is new to it.

`EditorScanCache` (`Forge.Project`) writes those lines when the builder, `new`, `reimport`, **Add maps**, or **Reimport from dump** finishes. It reads each file on disk, in parallel, and describes only what is as Forge writes it: `.tscn`, `.tres`, and `.res` files in the manifest. Anything else, such as a file the editor has saved, a scene with groups, or a binary scene, gets no line and the editor reads it as before. Lines for other files are kept. The format is that of Godot 4.7.2's `EditorFileSystem`; a version whose cache has another name ignores it. A project without a list also gets an empty `.godot/scene_groups_cache.cfg`, without which the editor reads every scene.

Measured on 2026-12-22 with Godot 4.7.2 .NET on Windows, on a copy of a project of about 20,300 files, as a whole headless editor run (`--headless --import`):

| Editor's list | Seconds |
| --- | --- |
| None, as a build used to leave it | 240, 122 |
| Written by Forge (2 s more in the build) | 25, 23 |
| Written by the editor's last run | 21, 17, 18 |

The runs differ in how warm the file cache was. The list the editor saved after reading Forge's was byte for byte the one it saves after reading every file. The dock in an open editor window was not timed. A file changed after the build, by hand or by another program, is read by the editor as always.

## New maps

Under **Add maps from the dump**, **New map** makes a map of your own from one of the game's and imports it like any
map. It exports only as copies of the game's files, so **a mod with a new map works on your PC alone: never share it.**

1. Give it a name, such as Forge Woods.
2. Choose **Copy of a map** (every piece of a game map, to change as you like) or **Blank map (no terrain)** (only the
   start points, sky, light, fog and sound of a map built of pieces, for you to build from the game's pieces). A blank
   map is made from one of the maps that have no terrain: the Market as a child or as an adult, or one of the temples.
   Dream World stages cannot be copied: they are black when entered through a door.
3. **Make new map**. The map is imported as **Add maps** imports one, with the same bar, **Cancel** and undo, and
   opened. The map list shows it by its name in the game, such as `Zz01 Forge Woods`.
4. Edit it like any map: move, remove, copy, place prefabs and the asset library's actors. Pieces the game bakes
   collision for need **Copy baked collision** to be solid.
5. Lead an exit to it ([Exits and start points](#exits-and-start-points)): in another map's `Actors/<area>/Exits`, set an exit's
   `NextBancParamNameChild` or `NextBancParamNameAdult` to the new map's name in the game (`.ocarina/project.json`,
   `newMaps`). For a copy, leave its start point as it is. For a blank map, set `NextStartPosName` to one of the
   shell's start points, such as `Market_Entrance` or `EntrancePos`, and `NextEventName` to `Dm_SY_BancChangeArrive`.
   Move that start point (`Actors/<area>/StartPoints`) onto what you built, or add one. A blank map keeps its shell's
   exits, so there is a way out: move one into what you built and point it where you like. Its trigger (the box the
   player walks into, `Trigger_...` under the exit) moves with it; check that the box reaches the floor there.
6. **Export Longshot Mod…** to a profile's `mods` folder, with **Use game files where patches cannot** on. The Output
   panel says once for each new map that it was written as copies of the game's files.

**Names.** The game's map table is sorted, and a save records its map by the row's place in it, so a map put among the
game's makes saves load as another map ([why](formats.md#new-maps)). Forge names each new map `Zz`, a number one past
the project's last new map, your name in letters and digits, and the source's age: `Zz01_ForgeWoods_Adult`. Every one
sorts after the game's maps and after the new maps made before it. A name is never used again.

**Deleting a new map.** Under **New map**, **Delete <label> (<name>)** deletes the project's newest new map, after a
confirmation that says what goes. Only the newest can be deleted: its row is the map table's last, and deleting an
earlier map would move the rows after it, so saves made in those maps would load as another map. It removes the map's
scenes and event scripts (the manifest's files whose sources are the map's own) with Godot's `.uid` files beside them,
and their folder once empty, after copying them, `.ocarina/project.json` and the manifest to
`.ocarina/backups/delete-<name>-<time>/`. It takes the map out of `newMaps` and `selectedBancs` and records its name in
`deletedNewMaps`, so its number is not given out again (`NewMaps.Delete`). An open scene of the map is closed first,
unsaved changes in it lost. The confirmation and the dock name the project's other files that still hold the map's
name, such as a map whose exit leads there: point that exit elsewhere. The next export leaves the map out and removes
from the mod folder the files an earlier export wrote for it. A save made inside a deleted map loads into the next new
map made (its row), which has not been tried in the game.

**Its dungeon.** Small keys count per dungeon, and so do the map, compass and boss key. A map's dungeon is the
`DungeonParam` its parameter file names ([how](formats.md#new-maps), "A map's dungeon"). A new map has its source's: a
copy of `Market_Child` has none, so a chest there with `Item_Dungeon_SmallKey` plays the get scene and gives no key.
Under **Dungeon of a new map** in the Add maps dock, choose the new map, then its dungeon: **As <source>: <its own or
none>**, or one of the 14 rows of the game's dungeon table whose keys count toward a dungeon (`BottomOfTheWell`,
`ForestTemple`, `GerudoFortress_Adult`, and so on; `NewMaps.Dungeons`). The choice is saved at once as `dungeon` on the
map's entry in `newMaps` (`NewMaps.SetDungeon`; left out when it is the source's). The next export gives the map a
dungeon entry of its own, as Gerudo Fortress has (a field map whose keys count): a copy of the dungeon's with its
`TargetGameData`, `IsFieldData: true` and one plain room (no lighting, hints or boss room of its own), as the file
`Scene/Component/DungeonParam/<map>.game__scene__DungeonParam.bgyml` (`NewMapLayer`; shared, an alias of the
dungeon's with a patch) and as a row of `RSDB/DungeonParam` (`patches/forge-new-maps-dungeons.json`). The map's
`DungeonParam` names that entry. Its placements, its source's and those added to it (a prefab of a dungeon room
brings them), lose their room number `DefaultDungeonRoomIndex`, and the export says how many (`NewMapExport.DropRooms`).

**Its place.** A new map starts as its source's place: a copy of `Market_Child` saves as "Hyrule Castle Town", and its
area zones are the Market's. To make it a place of its own, open the Dialog tab's **Game texts** page, choose **Area
names**, and pick the new map's line at the end of the list (`Zz01_ForgeTownTest: (new map) as Hyrule Castle Town`).
Its name is the map's name without its age, so both ages of one place share it. The name you type there, in every
language or one, is the place's name, and naming it makes the map a place of its own (`place: true` on its entry in
`newMaps`; `NewMaps.SetPlace`); **Use the game's text again** makes it its source's place again. The next export
points the map's `BaseLocation` and the area zones that named its source's place (not others, such as the Temple of
Time's door in the Market) at the new place, adds its row to the game's place table
(`patches/forge-new-maps-places.json`, a row with no settings) and its name to `LocationMsg/Location` in every
language (`patches/forge-texts/<archive>/LocationMsg.Location.places.json`; a language with no name of its own gets
the source's). Seen in the game with hand-made patches of the same shape (owner, 2026-12-17): the save list shows the new
name, and walking into one of its zones shows its card ([formats](formats.md#new-maps), "A new map's place"). A blank
map keeps its source's zones where they stood, which may not be where its rooms are: move and scale them ([Place
zones](#exits-and-start-points)). The zones taken over lose the source's story condition (the Market's shows only once
`Dm_HrlCastle_0005` has played, so on an early save it was not there at all). **Seen with this build** (owner,
2026-12-17): Zz01's Market zone, now `Zz01_ForgeTownTest`, scaled over the start point in Godot: the card "Dope Forge
Zone" showed on arriving, and the save list showed the name. Before the zones lost the source's condition (owner, 2026-12-17): the save list showed the name, and no card showed, as this early save had not played `Dm_HrlCastle_0005`. Every new map also leaves out its
source's `IsRaffleRichardAppearPos`, the draw of where the Market's dog shows up.

Why not the dungeon's own entry: in a dungeon the game makes a placement with a room number only while the player is in
that room or one next to it, which the dungeon's room areas (`DungeonRoomArea`) and `Game/AdjacentRoomsInfo` file tell.
A new map has neither, so with the Well's own entry the Well room prefab's chest and enemies never came (owner's run,
2026-12-17), and the light changed. Nothing else of the map changes: not its `AreaIndex`, `BaseLocation`,
`WorldMapLocationType`, `AgonyStoneReactType` or `EnvSetName`. Seen in the game (owner, 2026-12-17, Zz01 set to
`BottomOfTheWell`): the Well room prefabs' pieces all came back, the chest's small key counted and the key count showed
it, and the key opened a locked door. The pause map and compass are not expected to show the new map.

A map has one dungeon: every key, map, compass and boss key found in it counts toward that one, and every locked door
in it takes that dungeon's keys, whichever dungeon a prefab came from (seen: a locked door of another dungeon's prefab
opened with the map's keys, owner, 2026-12-17). Prefabs of other dungeons lose their room numbers
too, so they show as well. To have keys of two dungeons, make two new maps, each with its own, joined by exits.

**In the project.** `newMaps` in `.ocarina/project.json` lists each map: `name`, `label`, `from`, `kind` (`copy` or
`blank`) and, when set, `dungeon`; `deletedNewMaps` lists the names of those deleted. Forge serves the map's files from its source's in the dump under the new name (`DumpFolder.WithNewMaps`,
`NewMapLayer`): the placement and parameter files with their own paths renamed, and for a blank map with only the start
points, exits and whole-map actors (sound, music, location, light) left and every other collision body moved 10 km below the map. The kept placements keep their bodies. Each exit keeps what makes it work: the anchors it links to, the anchor that loads the next map beforehand, and its trigger, an `Area` with the logic group that ties the two (see [Exits and start points](#exits-and-start-points)).
A blank map also leaves out its source's volume stats (`Phive/VolumeStats`) and plant placements
(`Foliage/Placement`), and its parameter file loses `HeightMapParam`: these describe the source's pieces where they
stood, and with the volume stats the game took Link standing where one of the Market's buildings had been for stuck
in it and returned him to the arrival point over and over ([why](formats.md#new-maps)). **Water comes with
prefabs.** Water planes only draw. Where the player swims is a list of water boxes in the map's collision file
([how](formats.md#new-maps)). A blank map loses its source's boxes (the Market's moat), and a prefab placed in it
brings them from the map it comes from (`PrefabWaters`): the water boxes of its own water planes, moved exactly as far
as the prefab, at the level they have before any story change. A turned prefab, one in a copy of a map, or one in a
blank map whose collision is in tiles keeps no water. Water planes placed alone draw but cannot be swum in. **A
prefab brings only its own water:** a room's box can reach over its neighbours' pools (the Well's big room,
`Well_Room_A_13`, takes in most of the Well, Room A_01's pool among them), so a water box comes with the prefab that
has the water plane it names, or, naming none, the plane it lies under. A prefab whose water planes are all left out
brings no water. **A blank map has no volume stats.** Forge writes it none, it does not take its source's
`Game/VolumeStatsAABB` box, and its parameter file loses `VolumeStatsMode`. Once a map has volume stats, the game
takes every place without a block of them for outside the world: the player who walks there falls as if into the void
and comes back at the last safe spot, a heart short. The box alone does the same to a player outside it: the
Market's, ending at z 85, sent Link back from the Forest Temple's boss room beyond it, until it was gone.
Copied from a prefab's source, they also put the source's rock where other pieces now stand, and the player there is
held for stuck. Seen in the game (2026-12-17): with the Well's stats copied around a Well room, the Forest Temple's
boss room (`Land_ForestTemple_Room_A_22`) beside it sent Link back on its stairs, and with only the water blocks kept,
the moment he stepped into it. With no volume stats, Link walked the whole room and swam in the Well's pools,
the water boxes alone holding the water. Forge copied volume stats with a prefab's water from 2026-12-14 to 2026-12-17;
an export now takes the files it wrote away.
**Water that moves with the story** comes with its prefab too, when every member is in it. The Well's lowered water
is a placement group (`PhiveHeader/PlacementGroups`, type `ResidentMoveTo`): each water plane with a
`GroundControlActor_ResidentMoveTo` that moves it between two poses, driven by a flag through the file's `PlgGdTable`
(`BottomOfTheWell_Room_01_Blow_Ocarina`, set by Zelda's Lullaby). A group whose every member was placed in one file,
moved as far as the rest of its prefab (or by another prefab of the same map moved as far, as two rooms placed as they
lie in the source: the Well's corridor water is in one room, what moves it in the other), is added to the new map under a new GUID and a number the file has free, its
poses carried as far, with its rows of `PlgGdTable`; its members' `Phive/Placement` name it, and they stay in the
static layer together. A group some of whose members were left out of the prefab, one inside another, or one whose
prefab was turned is left out with a warning. The flag is the game's own, so the same song lowers the water in the
game's map too. Where the player swims follows it: a copied water box of a water body that such a group moves (the
body's number and hash are the group's `GroupID` and `GroupGUID`) stays in its body, which is added to the new map's
collision under the group's new number and hash; and a source whose volume stats have story switches
(`phive__VolumeStatsPresenceSettingParam`, such as the Well's `Blow_Ocarina`) gives the new map a file for each way they
can be set, `<map>_presence_<Abbreviation>_<True|False>`, with its own copy of each switch and source settings that name
them. Seen in the game (2026-12-16, the Well's rooms A_01 and A_13 in a blank map): the lullaby lowered all four
waters, and the player swam only where the water was. A start point must be above the floor it stands on: one inside or under the pieces leaves Link stuck.
The import, the editor and the export then treat it like any of the game's maps.

**In the mod.** `NewMapExport` writes:

- every file of the map, under `romfs/` (the export's own changed collision tile, when it gave a piece collision, in
  place of the plain copy);
- `patches/forge-new-maps.json`, a `rows` patch of the map table adding each map's row, made from its source's;
- the tables of `Banc/BancBasedResource/` that have an entry for the source (`StartPos`, `MapParam`, `LocationArea`,
  `GmdReset`), each with that entry under the new map's name. They are whole files: another mod with one of them
  replaces this one's or is replaced, and the export says so;
- your changes to the map as ordinary placement patches of its own files, which Longshot applies to the mod's copies.

The files are not named one by one in the Output panel. Without game files, for a package, or for a build that reads
`mod.json`, the new maps and their changes are left out, with one warning.

**Sharing a new map.** With **Share new maps** on in the OcarinaForge dock (`shareNewMaps` in `.ocarina/project.json`,
off unless turned on), the mod holds none of the game's files that Longshot can make itself. It needs Longshot
nightly-1427 (2026-12-10) or later, which has `alias`; no stable release has it yet. The export then writes:

- each file of the map that the new map does not change as an **alias**: a line of Forge's content module
  (`src/forge-content.ts`, `import { alias } from "longshot/content"`), which Longshot copies from the player's own
  game at its start. The manifest names the module and asks for `content.add`;
- each changed data file (the placement files, a copy of a map's parameter file) as an alias with an `ops` patch in
  `patches/00-new-maps/` that turns the game's file into the new map's (`PatchDiff`: placements taken out by their
  place in the list, the last first, then what changed in the rest). Longshot applies a mod's patch files in the order
  of their paths, so this folder's name sorts before every other: your edits of the map are patches made against the
  file it gives;
- the tables of `Banc/BancBasedResource/` as `ops` patches adding each map's entry, copied from its source's, and the
  start points moved or added: they merge with other mods' patches of the same tables;
- the map table's row as before.

What a patch cannot say stays a copy in `romfs/`, named in the one warning a map: the collision file of a blank map
(or one the export grew for new pieces), a prefab's water files, and a parameter file the water changed. Longshot
patches binary files only where the game has them, which a new map's paths never are. The tables' patches still hold
the source map's entries, which is game data. With your own `mod.toml` or content module, or textures in the mod
(Longshot takes a content module or textures, not both), the maps are written as copies, with a warning.

The first start after the export asks the player for `content.add`. That start makes none of the copies: a new map
entered then has no placements and its loading never ends. Start the game again once it is granted (the export says
so). Seen in the game (owner, 2026-12-15, Longshot nightly-1542): the blank map with the Well room, from 87 aliases,
2 placement patches and 5 table patches, played as it did from copies.

**What is not known yet:** saving inside a new map, entering one by a warp or a song, and two ages of one new map. A
blank map has been entered from an exit and played on a copied piece (2026-12-14; see
[formats.md](formats.md#new-maps)). The navigation mesh is the
source's: in a blank map, enemies may not find their way. A shared map still holds the copies listed above; Longshot
would need to patch a binary file at a new path, and to copy a table's entry on the player's PC
(`docs/research/new-maps-in-longshot.md`, G1 and G2).


## Exits and start points

Exits and start points have no model, so a map shows them as markers (`Marker3D`), with `ocarina_marker` metadata
saying which they are.

**Exits** are under `Actors/<area>/Exits`, named for the exit (`Exit_KokiriForest_FrontOfLostWood`). An exit is a
placement whose settings name the map it leads to, such as `FieldAndDungeonEntranceEventRequestActor`. Under it are the
anchors it links to (`Anchor_FieldDungeonEntranceGo`, where the player walks on leaving; `Anchor_HorsePos`). Its
`ocarina_params` metadata holds all its settings, as the game has them:

| Setting | What it is |
| --- | --- |
| `NextBancParamNameChild`, `NextBancParamNameAdult` | The map it leads to, for each age |
| `NextStartPosName` | The start point there, by name |
| `NextEventName` | What plays on arrival. A map's own arrival event may not suit another map; `Dm_SY_BancChangeArrive` is the plain one |

Change a value in the Inspector (Metadata, `ocarina_params`) and export: the mod gets a patch of those settings. Move
the marker to move the exit; its anchors move with it, or move one of them on its own. An exit cannot be copied yet (the
export warns); move one the map has. A deleted marker leaves the exit as the game has it.

**An exit fires where its trigger is, not where the exit stands.** The exit is a request for the map change; the player
sets it off by walking into a box, an `Area` placement, which a logic group (`Common_FieldDungeonEntranceSet`) ties to
the exit (Market's exit to Hyrule Castle stands 12 m above its box). Forge shows that box as `Trigger_<hash>` under the
exit, beside its anchors: it moves with the exit, and it can be moved or scaled on its own (scaling the marker
scales the box) to fit where you put the exit. A map made by a Forge from before 2026-12-15 has no trigger markers until it is built
again; its exits still fire from their triggers where the game has them.

**Start points** are under `Actors/<area>/StartPoints`, named `Start_` and their name (`Start_Market_Entrance`), or their
hash when they have none. An exit names one in its `NextStartPosName`. Where the player arrives is in the game's start
point table (`Banc/BancBasedResource/StartPos.byml.zs`, each map's start points by name, `''` the map's default), so:

- **Move** the marker: the placement moves, and every entry of the table that stood where it stood (often both its
  name and `''`) moves with it.
- **Add** one: duplicate a start point's marker (Ctrl+D) and name the copy `Start_<name>`, with a name of letters, digits
  and underscores the map does not have yet. The export adds a placement of that name and a table entry. Point an exit
  at it with `NextStartPosName`.

The table is one whole file, so a moved or added start point puts a copy of the game's file in the mod's `romfs/`
(**Use game files where patches cannot** on, a folder for a current build): do not share the mod. Another mod with the
same file replaces it or is replaced. The export says so once.

**Place zones** are under `Actors/<area>/Places`, named `Zone_`, the place they name and their hash
(`Zone_Market_38e29f7bb4867cbf`). A zone is a `LocationArea` placement: a box that, when the player walks into it,
shows its place's name on a small card, and that names the place a save made inside it is listed as. The marker's
cross spans the box (its scale is half the box's size, seen in the game on 2026-12-17). Move or scale the marker and the export
moves or sizes the zone; its place is `Location` in the marker's `ocarina_params` (Inspector, Metadata), a row of the
game's place table such as `KokiriForest` or a new map's own place (see [New maps](#new-maps), "Its place"). The card
shows on arriving inside a zone as well as on walking into one. Copying a zone is not exported yet. A map made by a Forge from before this has no zone markers until it is
built again.

## Model catalog

The `models` command writes an editable Godot library from a dump, independently of map placements. It discovers loose BFRES containers under `romfs/Model` and BFRES members of actor packs, then reads the mesh entries inside each container. Standalone animation, skeleton and texture companion files are excluded from the model list. When actor ModelInfo names the model, the importer can follow that actor's animation component. The catalog uses the same mesh, material, skin and animation writers as the map generator.

```powershell
dotnet run --project godot/Forge.Cli -- models D:\dump D:\ocarina-models --godot $env:GODOT
```

Omit `--prefix` to scan the whole dump. Add `--prefix Animal_` for a smaller catalog. Open `project.godot` and choose a scene under `models/` in Godot's FileSystem dock. `reimport` retains the catalog's source and filter. It checks the same source manifest and skips current resources. A catalog does not need a banc or a generated map.

The generator writes `.ocarina/model-catalog.json` with the status and source of each model. It records unsupported containers, models without a drawable mesh, missing texture references, and write failures. See the format limitations below for external GPU buffers and unsupported shapes.

Godot 4.7.2 .NET can report `Handle is not initialized` while retrieving cached resources during large imports. Forge now loads each model's texture dependencies outside the resource cache and keeps those references alive while saving the model. If an older catalog process stops, run `reimport` after it exits to pick up the updated addon and reuse the saved checkpoints. [Godot issue #112067](https://github.com/godotengine/godot/issues/112067)

The field writer saves actor placements as external scene references in a compressed Godot subscene. The writer stages private path references so the saver can record the real paths without loading the models and textures. It also keeps the terrain resources it creates alive until the map is saved. Godot resolves the actor references when you open the map.

The long line visible in child Epona's cutscene preview connects `Root` to `Skl_Root`. Godot draws it as a skeleton link. The child cutscene moves `Skl_Root` away from the local origin by up to about 13 m while the limbs keep their proportions. The catalog preserves that authored movement.

## Editor docks

The **OcarinaForge** dock and the **Forge Assets**, **Forge Prefabs**, **Flags**, and **Talk** docks open as tabs on the right. Where a window is too short for a dock, that dock scrolls. A message at the bottom of a scrolling dock can end below what is shown, so scroll down for the rest. **Talk** keeps its last message in view below its scrolling part. A project made earlier gets this with a build with this Forge, or its addon refreshed by the builder. Close the editor first.

Before this, the docks could push Godot's bottom panel, with **Output**, off the screen until the tall dock's tab had been shown once. The editor makes its side column as tall as the tallest dock in it, counting the tabs that are not shown, and a wrapping label that has not been laid out yet and has no least width wraps almost every letter. In a 2560×1377 window the Flags dock asked for a height of 1,925 and Forge Assets for 1,252.

When you add a dock or a control to one (Godot 4.7):

- Add the dock through `DockScroll.Around`, or give it a `ScrollContainer` of its own, as Talk has. The container then asks for no height of its content.
- Give a wrapping label outside a scroll container a least width (`CustomMinimumSize`).
- A scroll container asks for room for its scrollbar until its dock has been shown, so the column can start a few pixels wider than it ends.

`DockHeightTests` opens the headless editor and fails when a dock asks for more than 500 pixels of height before any tab is shown, the bottom panel leaves a 1920×1030 or 1280×720 window, a long message in a dock other than Talk makes that dock taller than 500, or a control cannot be scrolled into its dock in the 1280×720 window. Add a new dock's tab name to its list. A separate probe found the bottom panel inside a 1920×1030 window at editor display scales 125% and 150% too. These runs were headless, on Windows; the docks have not been checked on screen.

## Asset library

The **Forge Assets** dock imports one actor's model into a map project, whichever maps place that actor. No map is read.

1. Open the dock beside the Ocarina Forge dock and click the search box. It lists the dump's actors that a map would draw and whose actor pack holds or names a model. The list is read once for each editor session. An actor that no map in the dump places is marked **(no map places it)**, and selecting it shows a warning: it may not work in the game, or may stand in its default pose, as one such actor did.
2. Search by name. Several words must all match, such as `npc shop`.
3. Select an actor and use **Import**, or double-click it. The model, its materials, textures, and animations are written under `models/` and `textures/`, the same files a map that places the actor would write. The editor waits until the import finishes.
4. To place it, open a map scene and use **Add to open map**. The actor appears under `Actors`, in front of the editor camera, named like a map's own actors: the actor name and a new placement hash. The hash is also kept in the instance's `ocarina_new_hash` metadata and becomes the placement's hash in the exported mod. You can also drag the model scene from the FileSystem dock into the map. Save the map.

The project records the actors in `libraryActors` in `.ocarina/project.json`, and every later build or reimport keeps their models. Names are the game's actor names; the dock has no translated names. The selected actor gets a [picture](#pictures), as does every row of a search that finds 24 or fewer. An actor that is listed but whose model cannot be read says so when imported.

Export adds each new instance as a new placement (see [Export a Longshot mod](#export-a-longshot-placement-mod) below). The actor goes in the Static or Dynamic bank according to how the maps place it. It has default settings: no parameters or links, and baked collision only as [Copy baked collision](#export-a-longshot-placement-mod) gives it. The owner reported on 2026-11-30 that an enemy added to Hyrule Castle, where the game never places it (`Enemy_Peahat_Larva`), had its animations and collision, could hurt the player, behaved normally, and could be killed. That is one actor: another may need parameters, or something its usual map provides. A model scene you made yourself, or one from a model catalog, is not an actor and is not exported.

Instances placed by hand live in the map scene. A build that writes that map again keeps a copy under `.ocarina/backups/` but does not carry the instances over. [Placed prefabs](#prefabs) are the exception: a build keeps them.

### Your own props

**Preview.** An object the game does not have, from your own mesh: a table, a statue, a crate. The mod needs Longshot v4.3.0 (or nightly-1759), whose `prop()` makes the actor on the player's PC. In a game run on 2026-12-23 (nightly-1759) the owner saw one made from an OBJ with a colour picture in Kokiri Forest: its shape and picture were right, and its box was where the editor shows it. A glTF's picture and the bumps, roughness and metal pictures have not been seen in the game yet.

1. In the **Forge Assets** dock, open **Your own props** and use **New prop from your mesh…**. It takes an OBJ or a glTF (`.glb`, `.gltf`), in metres, Y up, facing +Z. The prop is stood on the mesh's lowest point and centred on it. At most 200,000 vertices and 200,000 triangles.
2. A glTF brings its colour picture. With a Longshot builder that has `mod mesh`, several materials are laid out on one picture; without one, Forge uses the first material's and says so. For an OBJ, or to change it, choose a PNG under **Pictures**: colour, bumps (a normal map), roughness and metal, each at most 4096 pixels a side. A new mesh that comes with a picture drops the prop's old ones.
3. **Solid** gives it one box the size of the mesh to stand on and walk around, so the space under a table is solid too; the list beside it says what it sounds like. Without it, Link walks through.
4. Open a map and use **Add to open map**, or drag `props/<Name>/<Name>.tscn` into it. Scale it the same on every axis: the export warns otherwise, since the box may not fit. Save the map and export.

A prop has one opaque material and no animation, and does nothing by itself: no prompt, talk or drop. Each is a folder `props/<Name>/` with `mesh.lsmesh` ([formats.md](formats.md#longshots-static-mesh-lsmesh)), its pictures, `prop.json` (`collision`: `box` or `none`; `material`) and the scene that shows it (`<Name>.tscn`, `<Name>.mesh.res`). A build leaves the folder alone; delete it to remove the prop. After changing a picture in the folder by hand, choose it again in the dock to see it in maps; the export reads the file itself.

The export puts each prop that a map holds in the mod (`props/<Name>/`), declares it in Forge's content module (`src/forge-content.ts`, permission `content.add`), and adds its placements to the map's Dynamic file under the name Longshot gives it, `Obj_<word of the mod's id>_<Name>`. So changing the mod's id changes the names. A prop whose files cannot be used, or a mod that cannot hold Forge's content module (your own `mod.toml` or content module, textures, or a Longshot that reads `mod.json`), leaves the prop and its placements out with a warning. From the command line: `Godot --headless --path <project> -- --new-prop <mesh file>`.

### Prefabs

A prefab is a building with what belongs to it, placed in a map as ordinary actors. A **recipe** names the game's placements that make it up. This is part of [the prefab library](research/prefab-library.md). The **Forge Prefabs** dock makes recipes, shows their parts to tick, and places them. One building has been tried whole in the game: the Lon Lon house in Hyrule Castle, where the owner reported on 2026-11-30 that its collision, doors, and sleeping in the bed worked.

A project made before this dock needs a build with this Forge, or its addon refreshed by the builder, to get it. Close the editor first.

#### Make a recipe

In the **Forge Prefabs** dock, under **Find buildings**:

1. Choose a map (the open one is chosen to begin with) and **List buildings**. It lists the meshes large enough to be a building, those with a building's word in their name first, with their size. The first 40 listed get a [picture](#pictures); **Filter** narrows the list by name.
2. Select one, change its name if you like, and choose **Save as prefab**, or double-click it. Forge writes `prefabs/<name>.json`, with a variant for each age that has the building where this one stands, and shows it under **Saved**. An existing recipe is not replaced.

The same from a terminal, which also says what is in each layer:

```powershell
dotnet run --project godot\Forge.Cli -- prefab D:\dump KakarikoVillage_Child
dotnet run --project godot\Forge.Cli -- prefab D:\dump HyruleField_Child Land_LonLon_House_A_01
dotnet run --project godot\Forge.Cli -- prefab D:\dump HyruleField_Child Land_LonLon_House_A_01 --save D:\project --name lonlon-house
```

1. With a map only, it lists the meshes large enough to be a building, up to 40, those with a building's word in their name first. A map is named by its files' shared name, such as `Market_Child`, or by a path `list-maps` shows.
2. With an actor, it prints what it takes to be that building: the placements inside the model boxes of the actor and the other meshes at its origin, and what stands just outside them, in layers. `[x]` marks what is chosen to begin with. When the map places the actor more than once, add `--placement <hash>`.
3. `--save` writes `prefabs/<name>.json` into the project, with a variant for each age that has the building where this one stands. An existing recipe is not replaced.

**It is a guess**, because no game file says what belongs to a building. Expect neighbouring pieces in, look through **Nearby** for pieces that belong, and check the list.

| Layer | What it holds | Chosen |
| --- | --- | --- |
| Structure | the actor and the other meshes at its origin | yes |
| Furnishing | other drawn pieces, plants among them | yes |
| Fixtures | objects such as doors and beds | yes |
| Occupants | characters, animals, enemies, and a golden skulltula's web | no |
| Pickups | pots, chests, items, goods | no |
| Gameplay | anchors, areas, event requests | when a chosen part links to them, or a `Common_` logic group needs them |
| Nearby | drawn pieces up to 2.5 m outside the boxes, such as barrels against a wall, or a neighbour's | no |
| Surroundings | cliffs, rocks, fences, wheel tracks, meshes wider than the building | no |

A logic group comes along when every member is chosen and its module's name starts with `Common_`, as the bed's does. Others are named for a map or an event, such as a door shut during a game, and start off.

A recipe holds each part's placement file, hash, actor, layer and whether it is chosen, and which logic groups come along. It holds no positions, settings or models. A group is checked again at export: one with a member that is not in the map is left out. The hidden placements that any listed part links to are listed too, unchosen, so that ticking a character later brings its anchors; a recipe saved before 2026-11-30 may lack some.

#### Choose its parts

Select a recipe under **Saved**. Its parts appear below, by layer and then by actor, each with a [picture](#pictures); the selected one is shown larger. A part's tooltip gives its actor and where it stands beside the actor the recipe was made around, in metres.

- Tick or untick a part, all of one actor, or a whole layer. Ticking a part also ticks the hidden placements it needs, such as a bed's event request, and unticking it unticks them. What you ticked by hand stays. The dock says what changed along with your click.
- **Logic groups**, at the end, are what run things such as a bed's sleeping, or a boss room and its warp. Each line starts with how many of its members are ticked and expands to show what it holds, logic modules among them. Ticking a group ticks its members. A `Common_` group is added whenever all its members are ticked; any other only when you tick it. Every member of a building's group is listed, wherever it stands. A line saying **not listed** is from a recipe saved earlier: save the building again to be able to add that group.
- **Untick all**, then tick what you want, to take a single piece, such as one wall. A wall is a part only where the game made it an actor of its own: a building's mesh cannot be cut.
- **Save ticks** writes them into the recipe. **Revert** goes back to the file. **Save as new** writes them as another recipe and leaves this one as it was. Ticks not saved are kept until the editor closes, and are what **Add to open map** places.

#### Place a recipe

1. A recipe from another project goes in this project's `prefabs/` folder.
2. Open a map scene under `maps/`. In the **Forge Prefabs** dock, select the recipe under **Saved**.
3. **Variant** is the map's own age to begin with. A map both ages share, such as Hyrule Castle, has no age, and shows the recipe's first variant (child, for a recipe saved from a child map). What is shown is what is placed.
4. **Keep story conditions** (on) gives each part the condition the game gives its placement (`Presence`), so a part may show only before or after a story event. Turned off, parts the game shows in turns are all there at once, such as two beds in one place. The box is greyed out when no ticked part has such a condition. What a logic group checks, such as how far a quest has come, is inside its logic and is not changed by this box.
5. **Include indoor areas** (off) also places the invisible volumes that mark the rooms as indoors. The game test above had them on; whether an interior needs them is not known.
6. Choose **Add to open map**. Forge reads the ticked parts from the dump and imports the models they need, a few at a time with a progress bar. **Cancel** stops between two steps: nothing is added to the map, and the models imported by then stay in the project. Then it adds one node, `Prefab_<name>`, in front of the camera. Under it is a branch for each layer, with a model for each part, or a marker for a part that has none: anchors, areas, event requests, and plants. Undo removes it.
7. Move or turn the `Prefab_<name>` node to place the building. It stands at the middle of the building, at the height of the actor the recipe was made around. Delete, move, or duplicate parts as you like; a duplicate of the whole node is a second prefab. Save the map.

From a terminal, for a project created by this version, with the map closed in the editor. `--map` is the map's scene or its `maps/<age>/<map>/Actors.scn`. The scene as it was is copied to `.ocarina/backups/`. `--at` is the position beside the `Actors` node; `--age child|adult`, `--indoor-areas`, and `--drop-conditions` are the options above.

```powershell
& $godot --headless --path $project -- --place-prefab lonlon-house --map res://maps/shared/HyruleCastle.tscn --at 40,105,-12
```

**A build that writes the map again keeps placed prefabs.** When a build, a reimport, an update of Forge, or **Add maps** writes a map's scene and `Actors.scn` again (an older Forge made them, or the other age is added), it first takes out every `Prefab_<name>` node, that is every node with `ocarina_prefab` metadata, from both files, with its position, its turn, and everything under it, parts you moved, deleted, or added included. After the map is written it puts each one back in the file it came from, under the same parent (the `Actors` node in the map scene, or the root of `Actors.scn`); a name the new scene already uses gets a number. The build log says so for each map: `generate map res://maps/<age>/<map>.tscn kept 3 placed prefabs: Prefab_A, Prefab_B, Prefab_C (copies of the old scenes are in .ocarina/backups/<date-time>)`. If a prefab cannot be put back, the build reports an error naming the map, the prefabs, and that backup folder; copy them across from there. Nothing else added by hand is carried over: instances from the actor library, moved game actors, and other edits come back as the dump has them, and stay only in the backup. A map whose files are current is not written, so its scenes are left as they are.

To list the prefabs in a scene from a terminal: `& $godot --headless --path $project -- --prefabs-in res://maps/child/<map>/Actors.scn` prints the name, recipe, position, and number of parts of each.

#### Pictures

The docks draw a picture of an actor, or of a building's meshes, when one is first needed, and keep it under `.ocarina/thumbnails/<importer version>-<look>/`, which is never committed. A model the project does not have is read from the dump on another thread and drawn without being written into the project. One picture is made at a time, and none during an import. A part with no model, such as an anchor or a plant, has none, and a very thin one may not show. A recipe's picture is redrawn after its file changes. Delete the folder to have them all drawn again. A headless Godot draws none.

#### What export writes for a prefab

Each part is exported as a new placement, read from the dump at export. Its metadata says what it is: `ocarina_prefab_source` (the placement's file and hash), `ocarina_prefab_actor`, and `ocarina_new_hash`. A part keeps these wherever you move it in the map.

| From the game's placement | In the new one |
| --- | --- |
| Position, turn, size | Your node's |
| `Dynamic` | As it is, or your [`ocarina_params`](#actor-parameters) |
| `Links` | In the game's order, pointed at the parts of the same prefab that stand for what they led to. A link to something not placed is left out and named in a warning. A part you moved out of its prefab node still links and is linked while there is no second copy it could be confused with. |
| `Presence` | The part's `ocarina_presence` metadata, which you can edit or remove. Change it with the [Flags](#flags) dock. A flag of your own must be declared there or added by a patch in your [mod files](#files-of-your-mod). |
| `MoveRadius` | As it is, or farther when a linked part was moved farther off |
| `IsPhysicsStable`, `IsForceActive`, `ExtraCreateRadius` | As they are |
| Baked collision | With [Copy baked collision](#export-a-longshot-placement-mod), the same shapes. Some are refused: one warning for each reason, naming the actors, how many of each and the prefab nodes they are under (a reason only one actor has names its node). |
| `Name` | As it is. Logic and events may look a placement up by it, such as an anchor. A map may already have a placement of the same name; what then happens has not been tried. |
| Logic groups the recipe brings | Added when every member is placed under the prefab node, else left out with a warning that names the actors of the missing members. Nothing is said of a node that has none of its parts left. Their logic modules go with them, each under a new number. |
| Logic groups left off | A group of the source map that is off though every member is placed under the prefab node is named in a warning: the game runs none of its logic, so a door it opens stays shut (the Well's Room 02 door, 2026-12-16). The map's main logic is not named, nor a group another prefab node of the same map adds. |
| `SimultaneousGroups`, `FarDeleteGroups` | The lists naming what was placed, or what an added group holds ([how](formats.md#sub-modules-and-what-runs-a-boss-room)) |
| `Rails` | Each rail a part follows in its own map is copied into the file the part is added to, moved and turned as the part was, under a new hash, and the part follows the copy. The parts of one prefab node that follow the same rail share one copy; two nodes each get their own. A part you set to follow a rail in the editor keeps yours. A part bound for a dynamic file, whose map holds rails only in its static one, goes without, as does a rail of more than 256 points; both are named in a warning. |
| `Bakeable` | Not copied |

Parts go in the map's static or dynamic file, as their placements do, but a part bound for the static file that gets no row in the map's baked collision goes in the dynamic one, as a copy does. Logic groups are added only to a mod for a current Longshot build; Longshot has no patch for them, so Forge appends them to the file's `AiGroups` list ([how](formats.md#adding-a-logic-group)). In the game, a bed's group and a boss room's two groups have worked in another map: the bed could be slept in, and the room's warp pad took the player out. No other kind of group has been tried.

**A boss room is the hardest case.** Its logic may wait on a quest step or a flag, or start an event that expects its own map, and it can change your save: try it with a save you can lose. A room can be in more than one map, run differently in each. The Phantom Ganon room under `ForestTemple` follows the Sage of Forest quest; the copy under `DreamWorld/PhantomGanonStage` is the boss challenge's, and waits on flags of that challenge. The temple's room, placed in Hyrule Field with both its groups, was tried on a save past the boss: the warp pad worked as in the base game and no boss appeared. Its boss door came too, and stayed locked without the key until the door was moved aside in the editor, which took its lock and lattice with it. A boss may also need what its room links it to: a new Phantom Ganon from the asset library, with no links, did nothing in the game, where a Ganondorf placed the same way worked ([why](formats.md#sub-modules-and-what-runs-a-boss-room)). On 2026-12-17 the temple's room, placed in a blank map with its `ForestTemple_Level_Room_22_Prefab` group and every member, on a save before the boss, started the fight as Link walked in: the appearance scene and the boss music played. Its painting riders ride rails, and before rails came with prefabs none rode out; with the rails copied, the phantoms rode out of the paintings, the boss could be beaten, and the room ran on as in the base game, through the Forest Medallion and the story flags that follow it. A group with a member missing is left out, and the room then shows its after-the-boss state, the warp and the Heart Container, behind an invisible wall the boss logic would remove: keep the arena's gate, which the logic opens and shuts.

## Game text

Generating a map project writes the dump's text as gettext files, one per language, in `res://locale/`, and adds one of them, English when the dump has it, to `internationalization/locale/translations` in `project.godot`. Godot reads every file listed there at each start, and a build starts Godot too: all sixteen took 2.7 s (2026-12-22). To use `Tr` in another language in a scene of your own, add its file in **Project Settings > Localization**, and Forge keeps it there. A project from an earlier Forge, which listed them all, is changed to one once, by its next build; one that listed only some is left as it is. For an existing project, choose **Import game text** in the dock, or run:

```powershell
& $godot --headless --path $project -- --import-text
```

A script reads a text with `Tr("EventFlowMsg/Npc_Kokiri_Saria_Child:<label>")`: the message file inside the language archive without `.msbt`, a colon, and the label. The locales are `de_DE`, `en_GB`, `en_US`, `es_ES`, `es_MX` (from `USes`), `fr_CA` (from `USfr`), `fr_FR`, `it_IT`, `ja_JP`, `ko_KR`, `nl_NL`, `pl_PL`, `pt_BR`, `ru_RU`, `zh_CN`, and `zh_TW`.

Control tags stay in the text as markers (see [formats.md](formats.md#message-files)). Nothing in the project interprets them yet, so a `Label` shows them as written. Keep them where they belong when you edit a line. The files hold the game's text: `locale/` has its own `.gitignore`, and they must not be committed or shared. A text file is rewritten only when its source archive or the converter changes, so a hand edit stays until then. Back up edited files before updating Forge. A model catalog gets no text.

### Text in an exported mod

Edit a `msgstr` in a `.po` file, in a text editor or a `.po` editor, and choose **Export Longshot Mod…**. Forge compares each imported locale file with the dump and writes a Longshot `texts` patch for the changed lines only, under `patches/text/<archive>/`. A new key `<message file>:<label>` adds that label, and a message file the archive lacks is created. Control tags are kept: `{3:0:010000}` becomes `{tag:3.0:010000}`. You can also type Longshot's own forms, such as `{page}` or `{color:highlight}`, which its documentation marks as preview. `{{` and `}}` are braces.

As with the Game texts page, a changed line shows after the game is started again. A line is left out, with a warning, when it is empty, fuzzy, not a valid tag or brace, or holds a tab or another control character. A line over Longshot's limits (16384 bytes, 255 parameter bytes in a tag), and for an older build a line with a tag or brace, goes into [a copy of its message file](#changes-a-patch-cannot-say); with that turned off, the long one is left out with a warning. A line deleted from a file is not removed from the game. A locale file written from another version of its archive or of the converter is not exported at all.

**Text tags need a Longshot build that reads them.** The `mod-api` branch at `5c1cd9f5b` does. The `editor-mod` build `806715ede` does not: from its source, it would show `{tag:...}` as written, so for a `mod.json` mod Forge puts such lines in a copy of the message file instead. See [formats.md](formats.md#longshot-text-patches).

## Event scripts

Generating a map project converts every event flow and timeline in the dump to a C# script in `res://events/`. For an existing project, choose **Import event flows** in the dock, or run the command below. Then build the project to compile the scripts.

```powershell
& $godot --headless --path $project -- --import-events
```

A flow becomes a class on `EventFlow`, and a timeline a class on `EventTimeline`, in the namespace `OcarinaForge.Events`. The runtime is `addons/ocarina_forge/events/EventRuntime.cs`. The scripts hold the order of steps, branches, forks, calls between flows, and every parameter. They do not hold what an action or a query does. A game supplies that as an `IEventHost`:

```csharp
public partial class MyHost : UnimplementedEventHost
{
    public override Task Perform(EventCall call)
    {
        if (call.Name != "EventTalk") return base.Perform(call);
        GD.Print(TranslationServer.Translate(call.Parameters["MessageId"].AsString()));
        return Task.CompletedTask;
    }
}

await new Npc_Kokiri_Saria_Child().Run(new MyHost(), entryPoint);
```

`UnimplementedEventHost` logs each action and query it has not been taught, once. An unanswered query returns null and ends the flow, as does a value with no case. For the true-or-false queries measured so far, in outside notes, case 0 is true. A flow that loops or calls itself needs a host that waits: the runtime stops a run after 100,000 steps, or 48 nested calls and forks, without a wait.

Fork branches run together and meet at the join. In a timeline, `Perform` should start the work and return; `Finish` reports the end of a clip and `AdvanceTo` waits for a time in the file's own units. Sub-timelines and cuts are not played.

`res://events/resources.json` lists the actors, actions, queries, text keys, animation names, camera scenes, and sound names each script refers to. Only the text has an exporter that matches those names.

**The scripts are an assembly of their own**, `OcarinaForge.Events`, with `EventRuntime.cs`: `addons/ocarina_forge/compile/OcarinaForge.Events.csproj`, which the project's `.csproj` builds through one `Import` line. They are far more code than the rest (901 files, 37 MB, for the retail dump), so a change to the addon or to a script of yours no longer compiles them again. Your own scripts can use them as before. A class of your own on `EventFlow` belongs in `res://events/` if the event player should find it. A refresh adds the line to the `.csproj` of an earlier project and changes nothing else in it.

The scripts come from the dump: `events/` has its own `.gitignore`, and they must not be committed or shared. A script is rewritten only when its flow or the converter changes, so an edit stays until then.

## Play a conversation

After **Import event flows** and a build, open `res://addons/ocarina_forge/events/event_player.tscn` and run it with **F6**. It starts on a short talk, `Npc_Kokiri_008_Child` at `SwordOnly_Choice`. Pick a flow by name, an entry point, and a language, then choose **Play**. A language is read the first time it is played. Click or press Enter to read on, and pick an answer when asked.

`DialogueEventHost` carries out these calls:

- `EventTalk` with its answers, `EventCloseMessageDialog`, and `EventWait` (frames at 30 a second, which has not been measured).
- Fade out and in. The preview covers the space above the dialogue box. `Length` is taken as half seconds, `Color` 1 as white and 0 as black; neither has been measured.
- Setting a bool or int game flag, adding to an int, and `EventExecuteProgressChallengeStep`, which sets the quest's step as named. The game's rules for finished quests and steps backwards are not modelled, and no quest banner appears.
- Queries for bool, int and enum flags, for flag expressions (`BoolExp`, see [formats.md](formats.md#game-data-flags)), for past events (the flag `HavePlayedEvent.<event>`), and for a value the flow holds (`EventQueryIsBool`).
- Answers, random choices, and the recent-talk flag.
- Questions about the player that the preview answers from settings on the host: a child (`PlayerIsChild`, yes), in the dream world (`InDreamWorld`, no), and wearing armor or any mask (`WornArmor`, none).

For the yes-or-no queries, case 0 is taken to be yes. That has been measured, outside Forge, for a bool flag; the others follow the same pattern and were not measured.

Flags start at the dump's values in `res://events/gamedata.json` and are not saved. Playing a flow does not mark it as played. Array flags are not supported. An older project gets the enum and expression data from its next build or **Import event flows**.

Every other action is logged and skipped. Every other query ends the flow, so some conversations stop early. Colours, page breaks, and inserted int values are shown; emotion, animation, pause, size, and grammar tags are ignored.

Without a screen, `--play-event <Flow>:<Entry>` prints the talk. `--answers 0,1` picks answers in order, and `--locale` sets the language:

```powershell
& $godot --headless --path $project -- --play-event Npc_Kokiri_008_Child:SwordOnly_Choice --answers 1
```

A game uses the same host with its own `IDialogueView`.

## Export a Longshot placement mod

1. Open an age-specific map or one of its actor subscenes in the Godot editor.
2. Move, rotate, or scale an imported actor instance. Edit the shared area scene to change a common placement in both ages. For an age-only override, edit the instance in that age's scene with **Editable Children**. On scenes imported before this exporter was added, preserve the actor name so Forge can recover its original hash.
3. In the **OcarinaForge** dock, enter a mod ID such as `local/my-field-edits`, then choose **Export Longshot Mod…** and select Longshot's `mods` folder. Builds from the `mod-api` branch read only the profile's `mods` folder, beside its `profile.json`. Older builds read the game folder's. The dialog starts in the folder last exported to, else in the game folder's. Forge writes the mod to `mods/<name>/` for a current build, or `mods/<owner>/<name>/` in an older build's game folder. A current profile can list a mod added by hand only as `mods/<name>`, so an earlier export two folders deep is moved there. In `mod-api` `816d23549` the in-game Mods tab does not save the switch for a mod that `profile.json` does not list yet (see [the format notes](formats.md#switching-a-mod-on)); switch a new mod on from the launcher. On Windows, **Restart now** there makes the builder build the game again before it starts it, which can take minutes with a builder made from source.

The folder you choose decides the manifest. A game folder's `mods` (one beside `romfs/` or the game's program) gets `mod.json`, which is all that builds from before profiles read. A profile's `mods`, or any other folder named `mods`, gets `mod.toml`, which is all that current builds read.

**The game must read typed patches.** A `mod.toml` mod's changes are typed patches, tried in the game only on a `mod-api` build. Longshot Launcher's `nightly-939-cb0a2763` took neither of two such mods from a profile: the game ran as if without mods (see [the format notes](formats.md#a-nightly-build-that-did-not-apply-typed-patches)). A profile can be played by either, so start it with the build the mod is for.

Export saves open scenes and compares the generated maps with the original dump. It reads each map with an empty node standing in for every model, and loads a model only when the map adds or changes something inside an instance of it, so meshes and textures are not read. Longshot addresses each changed placement by its original bank and 64-bit hash. The mod folder holds the manifest, the patch files, an empty `romfs/`, and `.ocarina-forge.json`, which lists the patches Forge wrote. A later export replaces those patches and removes the ones no longer needed. It keeps an existing manifest and other files you added. Where an earlier export left a `mod.json` and the folder now takes `mod.toml`, the export writes the same fields as `mod.toml` and renames the old file to `mod.json.bak`. Forge refuses a non-empty mod folder that has no `.ocarina-forge.json`; move or delete it first. When there is no change to put in a mod, Forge writes nothing and leaves an earlier export as it is. Export reports ambiguous identities, deleted actors, and transforms it cannot represent. To add a copy of an imported actor, duplicate its instance, keep the original name, and use a distinct name for the copy. The copy gets a separate placement ID and the original's [parameters](#actor-parameters). A new instance of a generated or [asset library](#asset-library) model, one with no placement identity, is added the same way.

To bring an actor from another map, copy its instance from that map and paste it into the destination map, either under **Actors** or at the map root. Keep its placement metadata. Forge finds the original in the banks of the project's generated maps and adds it to the destination's static or dynamic bank, matching the original's kind. A copy bound for a static bank goes to the dynamic one when it gets no row in the map's baked collision, that is, when **Copy baked collision** is off or cannot copy it, since the game draws a static piece through its row. A map author's notes (KeroJester's, §86) also say one static placement without a row hides the whole static layer; the game did not show that (a blank Market drew its static Well room beside 186 such placements, 2026-12-16; see [formats](formats.md#new-maps)). One linked or grouped with the static bank's placements stays, since both ends of a link are in one file, and the export warns that a piece with a model may not show or be solid there. The same applies to a copy between the child and adult versions of a map. The copy keeps the original's parameters (`Dynamic`). The game's links and rails are not copied, and baked collision only with **Copy baked collision** on; the export warns about what an addition goes without. Both maps must be part of the same project. A model scene dragged straight from `models/` has no placement identity, so it is added as a new actor of that name, in the bank where the project's maps or the dump place it. Whether a given actor works in its new map depends on the actor; one added enemy has been seen to (see [Asset library](#asset-library)).

**New actors that lack what the game's have.** Whatever way a new placement was added, a prefab's parts among them, the export names two things. Neither stops the export, and neither shows that the actor will fail ([the counts](formats.md#sub-modules-and-what-runs-a-boss-room)).

| Warning | When |
| --- | --- |
| May never appear | Its `Dynamic` sets `IsIntendedForEventAppear`, as the game's bosses do, and the mod adds no logic group that holds it. Place it from a [prefab](#prefabs) with its room's group, or set the value to false in its [`ocarina_params`](#actor-parameters). A new actor from the asset library has no `Dynamic`, so this one is about copies and prefab parts. |
| Added with no link | The game places the actor more than once and never without a link, and the new one has none, neither the game's through a prefab nor your own [`ocarina_link`](#links-and-rails). Some such actors work all the same: a bare Ganondorf did in the game, where a bare Phantom Ganon did nothing. |

**Named anchors come along.** A new placement with no link is given the anchors with a placement `Name` (`DestinationAnchor` and other `...Anchor` actors) that every placement of its actor in the game links to, linked to it the same way and placed around it as they are around the game's one: the same distances and height, turned with it. An event flow finds such an anchor by its name: Fado's (`Npc_Kokiri_Fado_Child`) talk turns the camera to ten `Fado_CameraPan_*` anchors. Anchors without a name, such as the `AnchorAction1` most characters stand at, are not brought: Malon and others talked in a new map without theirs. The export lists who was given anchors. Placed with your own [`ocarina_link`](#links-and-rails), or from a prefab with its links, a placement is left as it is. The anchors alone did not make Fado talk (2026-12-21): see the next paragraph.

**A character whose talk waits on its own map's flag.** Some characters can be talked to, and targeted by Navi, only while a game flag is set, and only their own map's logic sets it. Fado is one: each of his attention clients is the game's standard one (`NpcStandard_Talk`, `_LockOn`, `_LockOn_NoAction`, kept in `ResidentCommon.pack`) with one more check, the flag `KokiriForest_Npc_Kokiri_Fado_Child_AttentionFlag`, which a Kokiri Forest logic module sets while the player stands in a 2 m area about his place. Placed in a new map he was drawn and animated but could neither be talked to nor targeted, while Malon and others beside him could (owner, 2026-12-21). So when the mod places such a character in a new map, or in a game map where the game never places it, the export points those clients at their standard ones (`changeActor` `components: { AttentionSender: { "ClientList/0": ... } }`), and says so. This changes **every** one of that character, in its own map too, where the area no longer limits where it can be talked to. A client that checks a flag is *not* set (Malon's) is left as it is. Seen in the game (owner, 2026-12-22, nightly-1759): Fado with an own skinned mesh, placed in a new map, was targeted by Navi and talked.

**Scale and rotation that a placement did not have.** Many placements have no `Scale` or `Rotate`. Current Longshot cannot add one to a placement by its hash, so for a `mod.toml` mod Forge adds it with a second patch, `<bank>.fields.json`, by the actor's position in the map's list. A mod higher in Longshot's list that removes actors from the same map would shift that position, and the export warns when it uses one.

The export warns about model changes it cannot include:

- a generated model scene with an added, removed, renamed, moved, or hidden mesh, another model's mesh or material, a mesh built in the editor, or another kind of node;
- a node added inside a placed actor, or a mesh changed there through **Editable Children**;
- a mesh on its own in a map, such as one copied out of a model;
- a placed actor that was made local.

Edits inside mesh, material, and texture files, and to skeleton poses or animations, are not detected. The warnings are in the Output panel.

Terrain, lighting, and baked collision are outside what the export reads from your scenes. Editing a model's mesh or material in Godot does not change the game either: see [files of your mod](#files-of-your-mod) for what a mod can replace.

Use a Longshot build that supports placement patches. If verifying from a terminal, Godot can run the same exporter. `$output` is the `mods` folder:

```powershell
& $godot --headless --path $project -- --export-longshot $output --mod-id local/my-field-edits
```

A path ending in `.lsmod` writes one package file instead, with a `mod.toml`, for current Longshot. Longshot's documentation says a package can carry placement patches; the older build checked in [formats.md](formats.md) did not apply them, and no newer build has been tried.

### Remove actors

Deleting an actor from a map leaves it in the game unless you turn on **Remove deleted actors** in the dock (saved as `removeActors` in `.ocarina/project.json`; from a terminal, a project created by this version also takes `--remove-actors`). The export then writes a `remove` for each placement that the map's scenes no longer hold, and lists them by actor name. Check that list: anything you deleted only to see better is removed too. It warns when a remaining placement links to a removed one, or an AI group of the file names it; what they do without it is not checked.

An actor that was made local, replaced by another model, or moved to another map still counts: only one that is gone everywhere in its map is removed. Actors the project never showed (no model) are never removed.

**Baked collision.** Much of a map's collision is baked into the map and not made by the actor, and removing such an actor leaves an invisible wall in its place. No Longshot patch changes baked collision. For those actors the export writes no `remove`: it gives the actor a condition (`Presence`) on a new flag that nothing sets, so the game never places it and leaves its collision out too. This was checked in the game with a banner in the Market. The export says how many actors it hid. Giving an actor that has no condition one goes by its position in the map's list, with the same caution about other mods as adding a parameter. An older build that reads `mod.json` gets a `remove`, and, with [game files](#changes-a-patch-cannot-say) on, a copy of the collision files with that actor's collision moved 10,000 units below the map. With them off the wall stays. Neither was tried in the game.

**Moving an actor with baked collision.** With **Move baked collision** on, as it is unless you turn it off (saved as `moveCollision` in `.ocarina/project.json`; from a terminal `--keep-collision` leaves it off for one export), a moved, turned, or resized actor takes its baked collision along. Longshot has no patch for that collision, so the mod carries a changed copy of each of the map's collision files that holds the actor, under `romfs/Phive/StaticCompoundBody/`. Only the actor's transforms in the file and the boxes of its search tree change ([the layout](formats.md#static-compound-bakes)).

- **Do not share such a mod.** The file is the game's, edited. Longshot's `mod check` warns about it.
- Longshot serves one mod's copy of a file, the one lower in its list. Two mods that move actors in the same map cannot both keep their collision, and the export warns when another mod beside this one has the file.
- A file in your project's `mod/romfs` at the same path wins over Forge's, and Forge leaves alone a file you put in the exported mod yourself. Both are warned about.
- A later export replaces the files Forge wrote and removes the ones no longer needed.
- Only a placement the game already has is moved. A duplicate or a new actor gets collision from the option below. An actor Forge cannot move whole keeps its collision where it was, with the reason in a warning.
- Moving was checked against the dump (two banners in the Market), and the owner reported on 2026-11-30 that it worked in the game. The same changes worked in the game for a Kokiri Forest house with Forge's earlier exporter.

A project made before this option needs a rebuild with the builder, or its addon refreshed, to get it.

**Copied and new actors.** **Copy baked collision** is off unless you turn it on (saved as `copyCollision` in `.ocarina/project.json`; from a terminal, a project created by this version also takes `--copy-collision`). It is apart from **Move baked collision** because it makes a collision file larger than the game's. The owner reported on 2026-11-30 that a tree duplicated in Hyrule Castle was solid in the game, and that a house from Hyrule Field added there was solid with its doorway open, both also after leaving the map and coming back. Other actors have not been tried.

With it on, a duplicate or a copy of an actor that has baked collision gets collision of its own at its place, turn, and size, and so does a new actor from the asset library that the game bakes collision for. Forge makes no shapes. It uses one the map file already has, from the actor copied or another placement of the same actor ([how](formats.md#added-bodies-for-new-placements)), and else brings the shape from the file where the game places the actor, in another map or another part of this one ([how](formats.md#bringing-a-shape-from-another-maps-file)). The export says how many got collision and how many had shapes brought, and names each one that needed it and did not, with the reason:

- The shape is of a kind Forge does not bring over: one made of other shapes, or one that shares data with others. In a trial of 150 actors into each of three maps, about one in twelve was refused, mostly for this.
- The destination file has nowhere for that kind of collision, or does not describe its data.
- The collision belongs to a group of placements; the actor's placements in this map do not all have the same collision; or, for a new library actor, the game's collision does not stand where its placements do.
- The mod is for an older build that reads `mod.json`. It is not known to make room for a larger file.

A map that places the actor without collision gives a new one none. Looking through other maps adds some seconds to an export.

The same warnings about sharing and one mod's copy of a file apply. With the option off, the export names each copy that goes without. Water planes have records of their own in these files, which are not copied.

### Changes a patch cannot say

With **Use game files where patches cannot** on, as it is unless you turn it off (saved as `romfsFiles` in `.ocarina/project.json`; from a terminal, a project created by this version also takes `--patches-only`), a change that Longshot has no patch for goes into the mod as a changed copy of the game's file, under `romfs/`. Everything a patch can say stays a patch, which Longshot applies to the mod's copy ([how](formats.md#a-mods-own-files-and-its-patches)).

| Change | Builds | In the mod |
| --- | --- | --- |
| Links between actors, and rails | `mod.json` (older builds) | `romfs/Banc/...` with the links and rails in it, and any new actor a link needs |
| A rail of more than 256 points | All | `romfs/Banc/...` with that rail |
| Collision of a removed actor | `mod.json` | The map's `.bphsc.zs` files, that collision moved below the map |
| A line of text over Longshot's limits | All | `romfs/Mals/<archive>/<message file>.msbt` |
| A line with a tag or brace | `mod.json` | The same |
| Changed raw bytes, or `NaN` and `Infinity`, in a data file | All | `romfs/<the file>`, or the file inside its pack |

- **Do not share such a mod.** The files are the game's, edited. The export names each one and what it holds.
- Longshot serves one mod's copy of a file, the one lower in its list. A whole file there also replaces the patches of it from mods higher in the list. The export warns when another mod beside this one has the file.
- A file in your project's `mod/romfs` at the same path wins over Forge's, and the export says what is then missing.
- A text copy is made from your dump's message file. Longshot's own PC wording of a line in the same file, if any, is not in it.

**Still not exported,** because Forge has no writer for the file, with or without this option:

- Changes to what a model looks like: meshes, materials, and skeletons (`.bfres`). Textures go in `mod/textures/`.
- Collision shapes a map's file does not already have, such as an actor copied from another map ([copied and new actors](#remove-actors)).
- Event flow changes beyond Longshot's `flow` patch, such as a new actor or switch (`.bfevfl`).
- Textures and music for `mod.json` builds, and your hand-written `flow` and `rails` patches for them.
- Terrain.

You can still put such a file you made with another tool in `mod/romfs/`.

None of the copies have been tried in the game.

### Actor parameters

Select one or more actors in a map's `Actors` scene and press **Edit actor parameters**. Forge copies the placement's `Dynamic` values onto the node as the metadata `ocarina_params`, to edit in the Inspector under **Metadata**. An actor shared by both ages gets `ocarina_child_params` and `ocarina_adult_params`. The export writes only what differs from the game: changed values, added keys, and removed keys. A value keeps the type the game has (an integer stays an integer), and one that does not fit is left as it was, with a warning. For a new actor from the asset library, the button adds an empty dictionary and lists the keys other placements of that actor use.

**What an actor holds.** Select one chest, pot, plant, rock, enemy or any actor whose kind holds or drops something in the game, and the dock shows **Contents of the selected actor**:

- **Holds** sets `Drop__DropActor`, the one thing a chest holds or a pot drops. The list starts with what that kind of actor holds in the game, the most used first, then what other actors hold. Droppers are offered the game's items (`Item_…`) and chest goods (`TBox_…`) too, and, last, the game's pickups no placement drops (each `Obj_` actor with a row of its own in `PouchActorInfo`: `Obj_Token_Gold`, which a Gold Skulltula gives through its behaviour), which in the game only chests hold. Dropped as they are, they lie on the ground and cannot be picked up (a bow dropped by an enemy, tried 2026-12-17), so the export drops a pickup in their place: the game's own where it has one (`Obj_Rupee_Red` for `TBox_Rupee_Red`, `Obj_Dungeon_SmallKey` for `Item_Dungeon_SmallKey`), else a copy of the fire arrow's pickup that gives the item, with its model and animations (the fire arrow's name stays: the game keeps item names outside any actor's pack), declared in Forge's content module (`src/forge-content.ts`, so the mod asks for `content.add`). A mod that cannot hold Forge's content module (your own `mod.toml` or content module, textures, or a Longshot that reads `mod.json`) keeps the item and the export warns. The dock notes it when a dropper holds one. The copies are not run in the game yet; see docs/formats.md, "Ground pickups".
- **Drops from** sets `Drop__DropTable`, the table a pot, plant or enemy picks a random drop from.
- **Opening scene**, for a chest, sets `GetEventName`, the scene it plays as it opens. The game has one for some items, such as a temple's compass or bow, and it may set that item's story flags. Changing what a chest holds takes out a scene made for the old item; choose one of the new item's, or leave it at None.

The lists are read from every map of the dump. A choice writes the actor's `ocarina_params` as **Edit actor parameters** does, copying the game's other values first, and can be undone.

Adding or removing a key goes by the actor's position in the map's list, because Longshot has no patch for it by the actor's ID; the export says so. Changing a value goes by ID.

### Links and rails

- **Link first actor to second:** select the actor, then the actor or anchor it should lead to. Forge records `ocarina_link` on the first. In the game, the link replaces the actor's link to a placement of the same kind of actor.
- **Show this map's rails:** open a map scene or its `Actors` scene. The game's rails appear as `Path3D` nodes under `Rails`. Move their points and handles and the mod replaces that rail; an untouched one exports nothing.
- **New rail:** add a `Path3D` under a node named `Rails`. It is written as a `Guide` rail; set the metadata `ocarina_rail_kind` for another kind.
- **Follow the selected rail:** select one rail and the actors. Forge records `ocarina_rail`. This only changes which rail the actor's placement names. A character walks it only if its schedule has the action that walks a rail; the dock and the export say when it does not, and which file to edit. [Making a character walk](#make-a-character-walk-a-rail) says how.
- **Preview walking:** see [below](#preview-who-walks-where).

Both ends of a link, and an actor and its rail, must be in the same placement file. Only the static file holds rails, so only static actors can follow one; the dock says when a choice cannot be exported. A new actor that follows a rail is put in the static file. Removing a link or a rail reference is done by deleting the metadata, which undoes only what you added: the game's own links stay. Deleting a rail node does not delete the game's rail. Builds that read `mod.json` have no patch for either, so they go into [a copy of the map's file](#changes-a-patch-cannot-say).

A walker moves no farther from where it is placed than its `MoveRadius`. When a rail you changed reaches past the radius of an actor that follows it, the export sets that actor to follow the rail again, which makes Longshot widen the radius.

### Make a character walk a rail

1. Press **Edit a game file** with the schedule file the dock or the export named, usually `Component/AIScheduleParam/<actor>.game__component__AIScheduleParam.bgyml`.
2. In the copy under `mod/data/`, keep one entry in `data/DefaultSchedule/ActionSchedule`. Set `ActionTimeDivision` to `3710534274` (always), `ActionType` to `1644798398` (`Wander1`), and `Setting` to `{ "IsTurnToTargetFromVeryClose": false, "WaitMovePostTalkTime": 0 }`. Do the same in every entry of `ConditionalSchedule`, if there is one. Leave `EventEntry`.
3. Export. The mod gets a patch of the schedule beside the rail.

The schedule belongs to the actor, so every placement of that actor follows it and loses its other actions. An actor that names no schedule cannot be given one this way. Longshot's `patrol` in a script of your own is the other route, which Forge does not write. The owner reported on 2026-11-30 that a new rail with this edit worked in the game.

### Preview who walks where

Open a map scene or its `Actors` scene and press **Preview walking**. Forge draws each rail an actor follows in its own colour and walks a labelled stand-in along it, with the actor's walk or run animation. Every actor you linked to a rail (`ocarina_rail`) gets a stand-in, whether the rail is new or the game's, and whether or not the actor is one the game places there. Where the game would not move it, the dock says so. Without a link of yours, a stand-in walks only when the actor's schedule has it walk the rail its placement names. The dock lists who walks which rail, and names a link that no longer leads to a rail. Select actors to see only theirs, or select rails (after **Show this map's rails**) to see who follows them. Press **Stop preview** to end it. The stand-ins and lines are never saved or exported, and the actors themselves stay where they are placed.

A rail you edited, or a new one you assigned, is previewed as it is in the scene. Schedules are read with your edited copies in `mod/data/`; hand-written patches, files in `mod/romfs/`, and scripts are not read. The rest comes from the game's files:

| Shown | From |
| --- | --- |
| Who walks | Your links, and actors whose schedule has the action that walks its rail. It says when only some hours or story states do |
| Path | The rail's curve; round if the rail is closed, otherwise to the end and back |
| Stops | The points' waits, and the animation a point names |
| Speed | How far the walk or run animation moves the actor, at an assumed 30 frames a second, times **Preview walk speed** |

**Preview walk speed** in the dock plays the preview faster or slower, from 0.25x to 20x, also while it runs. The stand-ins and their animations move together, and stops shorten or lengthen with them. The editor remembers the number for the project on your computer. It changes nothing in the scene or the game.

It is not the game. Characters there walk to their path first, stand on the ground, go around each other, stop to talk, and follow the clock and the story; the stand-in follows the rail's own height, which can sit slightly above or below the ground. Moving platforms, traps, and enemies also follow rails, but by their own behaviour, so only their lines are drawn.

### Flags

The **Flags** dock declares flags of your own and says which flag shows an actor.

**Declare a flag.** Give it a name, choose **On or off** or **Number**, say what it starts as, and press **Save flag**. Forge keeps the list in `mod/flags.json`, which you can also edit; the note beside a flag stays in the project. An export writes one `flags` patch, `patches/forge-flags.json`, that adds them to the game's newest flag list. Choose a name no other mod is likely to use, such as one that starts with your mod's name: names are the game's own, shared by every mod. A name is at most 255 bytes, without colons. The export leaves out, with a warning, a name the game has already and one your own patch in `mod/patches` adds.

**A flag lasts from the game's start until it quits.** No save keeps it. It is not cleared by loading a save without quitting ([seen in the game](formats.md#a-flag-over-a-save-and-a-load)). Longshot's saved values for scripts do not work on the build tried, so Forge offers no flag that lasts.

**Show or hide actors.** Select actors in a map's `Actors` scene, choose a flag in the list or type the name of any on/off flag of the game, and press:

| Button | The selected actors |
| --- | --- |
| **Show while on** / **Show while off** | Are there only while the flag is on, or off |
| **Always show** | Have no condition, even where the game gives them one |
| **Remove my condition** | Go back to the game's condition. A copy, a new actor, or a prefab's part then has none |
| **What shows them?** | Are listed with what you set |

Each is one step to undo. The dock records the metadata `ocarina_presence` on the node, which you can also edit: a dictionary with `FlagName`, `IsNegation`, and `IsCheckLazy`, or an empty one for no condition. An actor in a scene both ages share gets the condition in both. A copy has no condition unless you give it one, even when the actor copied has one in the game. The editor does not hide anything.

The export gives a new placement its condition with it. For one of the game's placements it writes only what differs: a changed value by the actor's ID; a condition added to an actor that had none, or taken away, by the actor's position in the map's list on a current build, with the same caution about other mods as [a parameter](#actor-parameters). It warns about a condition on a flag that neither the game nor your `mod/` folder adds, and on a flag that is not on or off. A flag that a script's content module declares (`M<8 digits>.<name>`) is not checked.

Conditions on new flags have worked in the game from hand-written patches ([a pot and a rock](formats.md#a-flow-that-sets-a-new-flag)). A mod made with the dock was played on 2026-12-01, on a guard of Hyrule Castle and a flag that starts on. Set to show while it is off, he was not in the game, nor was his collision or any interaction; set to show while it is on, he was there as normal ([the notes](formats.md#a-condition-added-to-one-of-the-games-placements)). Something has to set the flag: a [conversation change](#conversations), a hand-written [`flow` patch](#files-of-your-mod), or a script. A project made before this dock needs a rebuild with the builder, or its addon refreshed, to get it.

### Conversations

The **Talk** dock adds and replaces a character's lines, and has a conversation check and set your [flags](#flags). The export writes Longshot patches, so the mod holds your lines and the names of the game's steps, and nothing of the game's files. A project made before this dock needs a rebuild with the builder, or its addon refreshed, to get it.

**Find the conversation.** Select a character in a map's `Actors` scene and press **Talks of the selected character**: it lists the entry points the character's schedule starts for talking and for coming near, and the states of the story they belong to (the tooltip names them). Or enter part of a flow's name and press **Find**; a character's flow usually has the character's name. **My changes** lists the flows you changed. Events a map's logic or a placement's settings start are not listed under a character.

**Choose a step.** Pick an entry point. The list shows each step it can reach, with the English text of talk steps, read from your dump. Select the step you want to change; the line below shows its whole text, who would say a new line there, and whether other entry points share the step. A step shared by several entries changes in all of them. A character often says different lines in different states of the story, from different entries or behind the game's own flag checks, so change the step your save will reach.

**Make a change** and press **Add change**:

| Field | Choices |
| --- | --- |
| When | **Always**, or while one of your on/off flags (or an on/off flag of the game, by name) is on, or off |
| Line | What the character says. Break lines yourself. A blank line starts a new box. The game's tags work as in the [text files](#text-in-an-exported-mod), so a brace is written twice |
| Flags to set | On/off flags switched on or off after the line. Search each (the box lists your flags first, then every on/off flag of the game whose name Forge found in the dump, as in Blocks), or type a name, and press **Set this flag** |
| Then | **In place of the game's step**, **Then the game's step runs** (your line comes first), or **Then the conversation ends** |

A change needs a line, a flag to set, or both. A step can have several changes: **the first whose flag fits is the one that happens**, and with none fitting the game's step runs as before. **Move up** changes their order; a new change goes before an **Always** one, which nothing can follow. For "first time, then afterwards": add *while Met is off*: say the first line, set `Met` on, in place; then *Always*: say the other line, in place.

The changes are saved in `mod/flows/<flow>.edit.json` as you make them, and a change the export would leave out is refused with the reason. **Show with my changes** lists the conversation as the exported mod leaves it, with added steps marked `+`. The preview player still plays the game's own flow.

**What the export writes:**

| File in the mod | Holds |
| --- | --- |
| `patches/forge-talk/<flow>.json` | A `flow` patch: your new steps and the flag checks that lead to them |
| `patches/forge-talk-text/<language>/<flow>/<message file>.json` | A `texts` patch adding your lines, **the same text in every language** |
| `patches/forge-talk-flag.json` | One flag of the mod that is always on, when a change needs it (Longshot adds a step only behind a flag check) |

**What cannot be done this way.** A `flow` patch only adds an action step, of a character and an action the flow already has, and a check of an on/off flag ([the layout](formats.md#adding-and-replacing-lines-by-patch)). So:

| Not possible | Why |
| --- | --- |
| Any change to 291 of the game's 640 conversations | They have no check for the patch to use. The dock says so |
| Lines in 60 of the other 349 | No talk step in them can be copied. Changes there can only set flags |
| Setting flags in 25 of the 349 | They have no action that sets one |
| New answers to choose from, or a new question | A patch adds no question. A line put in place of a question keeps the game's answers |
| Checking a number flag or the game's expressions, or giving an item | A patch adds only the on/off check, and no new action or character |
| Skipping a step with several ways on | Put the change before it, or end the conversation there |
| A conversation of your own | New events and their triggers are not built yet |

Only a changed or new flow file could do these. Forge writes game files where [patches cannot](#changes-a-patch-cannot-say), but it has **no writer for flow files**, so this option adds nothing for conversations.

**Flags set this way last until the game quits**, like every flag a mod adds. A conversation that sets one of the game's own flags changes the story or the save; the dock and the export warn. A flag a conversation sets can show or hide actors at once ([Flags](#flags)). Mods for older builds (`mod.json`) get no conversation changes.

**Two mods, or a patch of your own, on one flow.** Longshot applies every patch of a flow in turn. A check a later patch puts before a step also moves what earlier ones added that leads there, so two changes to the same step chain, and a hand-written patch in `mod/patches` for the same flow should be tried together with the dock's changes. The export warns when your own patches change a flow the dock also changes, and when the steps of a hand-written patch lead round to themselves.

Patches of these shapes were applied by Longshot's own code outside the game to every conversation a patch can change, and one exported from this dock passed Longshot's `mod check` ([the checks](formats.md#adding-and-replacing-lines-by-patch)). A mod made with this dock was played on 2026-12-01 and reported as working: while a project flag is off, a character says a new line, switches the flag on, and ends the talk ([the notes](formats.md#adding-and-replacing-lines-by-patch)). **Then the game's step runs**, several changes at once, and the other forms have not been tried in the game with this dock.

### The Dialog tab

A **Dialog** tab sits in the editor's top row beside 2D, 3D, Script, and Game (projects made with game data only). It shows one entry point of a game conversation as cards instead of a list: each step below the one before it, a question split into a lane for each answer ("Yes, it is on" and "No, it is off" for a flag check), a step several routes reach shown once with a "Goes on at ..." link from the others (**double-click the link** to select that step and scroll it into view, opening the fold it is in), and runs of steps that are not lines (camera, animation, waiting) folded into one "N game steps" card. Game cards are locked and show the game's own line, read from the dump when the tab opens and never saved. A card shows how many changes the project has there; clicking one shows its step name and the entry points that reach it on the right.

**Characters in the open map** is at the top of the left side. As the tab is shown, Forge looks at the actors of the scene open in the editor (a map, or its Actors scene), works out which of the game's actors each is, and lists those that have a conversation (several of one kind show as "x3", and the tooltip names them). Choosing one lists its conversations and opens the first. The schedules are read in the background, so the editor stays usable; the list is made again when another scene is open, or with **Look in the open map again** (after adding or removing actors). A character the game starts no conversation for, or whose conversation is not in its schedule, is not listed; search for its flow by name.

Choose a conversation on the left (a character of the map, the selected character's, a search by flow name, or **My changes**) and the entry it starts at from the top. **Changing a line or setting a flag.** A **+** above a game step asks for **A line of text**, **A flag to set**, or **A text balloon** (one of the three; a change made in the Talk dock may be both, and then shows both fields). A line is added before the step; a flag change is a green card (**Yours: sets a flag**, `flag → on`) that sets the flag on and goes on to the game's step, and its flag is picked from the project's flags and the flags the open conversation's own steps set or check, or typed. It shows as a blue card in a frame above the step (**Yours**; with several, **Yours, the first that fits**), starting as "New line" (a text balloon starts as "New text balloon" and its card says **Yours: a text balloon**; a character's own balloon step of the game shows as **Text balloon** instead of **Says**) with the text selected, and goes on to the game's step. Click a blue card to change it on the right: **When** (always, or while a project flag is on or off), the **line** (a count says how many boxes it is and its longest line against the game's 73 characters, and warns when a box would hold more than 3 lines), **Sets these flags** (the way the game's own set-flag steps do: pick one of the project's flags or type the name of any on/off flag of the game's, choose on or off, and press **Set this flag**; **Remove selected** takes one out; a change may set flags and say no line; a game flag is allowed with a note, since its story may depend on it; a name the game and the project do not have is refused with the reason), and **After it** (the game's step runs, the conversation ends, or in place of the game's step), with **Move up**, **Move down**, and **Remove**. A change is kept when the cursor leaves the line or another field is changed, and is written at once to the same `mod/flows/<flow>.edit.json` the Talk dock uses (Export the mod to try it). It is checked first as the export would make it, and not saved with the reason when it cannot be a patch. **A text balloon** is the short line over a character's head (a "Near" line), not the dialog box: it exports as an `EventTriggerBalloonMessage` step (the nearest one in the same flow is copied for its settings, else the usual `IsChallenge` false, `DisplayFrame` 180, `IsIgnoreDisplayKeepDepth`, `IsDisplayInTerror` and `NotOverriddenByInterestBalloon` false, when the flow's `Npc_EventStarter` has that action; a flow without either refuses it with the reason), with a new label `Near_ForgeTalk_<hash>_<n>` in the balloon's message file (`EventFlowMsg/<flow>`, created in every language when the dump lacks it), through the same texts patch a new line uses. It is saved as `"balloon": true` on the change in `mod/flows/<flow>.edit.json`. **Not tried in the game yet.** Navi's balloons stay replace-only (her lines are in a table a patch cannot add to). A change that always happens has to be last; one that waits for a flag needs a flag declared in the Flags tab. **Undo** and **Redo** are buttons at the top (not Ctrl+Z); the history lasts until the editor closes. A conversation no patch can change (see [Changes a patch cannot say](#changes-a-patch-cannot-say)) shows no **+**.

**Flags in a change.** The picker of "While a flag is on / off" lists your flags and those the open conversation uses; the box under it, **Or search every on/off flag of the game**, finds any other (typing narrows the list, choosing one makes it the condition). The names are read from the dump once in the background (about 3,100 of the game's flags have a name Forge can find; the rest are known by hash only), and only on/off flags are listed, since a conversation can only check or set those. A game flag the story or the save depends on changes them when set: the export notes it as before. Your own flags are read each time, so one made a moment ago is offered.

**Changing the game's own text.** Click a game card that says a line (**Says**, a character's line, including the short "Near" lines a character says nearby) or Navi's balloon, and **Change this text** appears on the right with the text in a box. Write the new text; it is kept when the cursor leaves the box, shown on the card, and exported as a texts patch that sets the game's existing label (`patches/forge-talk-replace/<language>/<flow>/<message file>.json`, the same words in every language that has the file). **Use the game's text again** takes it back, and so does typing the game's own words. It changes that text everywhere the game uses it, and drops the game's own tags in it (colours, expressions); the export says so. A question's text is left alone, since its answers are part of it. It does not need the conversation to be one a patch can add steps to. Navi's balloon names an entry of her table, not a message, so the card asks **Which of Navi's lines is this?** and lists her 245 lines (`EventFlowMsg/NaviChat`) for you to pick from; Forge does not know how the step's `Index` finds its entry (see [formats.md](formats.md#navis-speech-balloons)). The change is not in Undo and Redo. A new line for Navi's balloon cannot be added, since her lines come from a table a patch cannot add to; change one of hers instead. With no line chosen, the list starts on a **best guess** (an amber note says so): the entry of her table whose condition names a flag the conversation checks or sets, when the conversation has one balloon step; the list stays, so choose another if it is wrong. Only about 20 of the 188 balloon steps have such a link.

**Change this flag.** Choosing one of the game's own set-flag cards ("Sets a flag") offers **Change what it sets**. It adds a change of yours in place of the game's step that sets the same flag the other way and goes on to what followed; choose that card to change the flag (add another, remove the first) or the value. A step that already has a change that always happens takes no second one: set that change's **After it** to "In place of the game's step". A game step cannot be skipped without setting something, since a change must say a line or set a flag.

Not in the tab yet: number flags, new questions, and changing a game line in place (a change is added before it; use **After it: in place of the game's step** to replace). Changes can also still be made in the Talk dock. There is no "play from here": Longshot cannot reload a mod in a running game. The design is in [dialogue-editors.md](research/dialogue-editors.md#design-draft-the-dialog-tab-2026-12-01-for-review-nothing-built).

Code: `Forge.Project/DialogCards.cs` (the cards) and `DialogEditing.cs` (adding, replacing, moving, and checking changes), no Godot types; addon `DialogWorkspace.cs` and `DialogWorkspace.Editing.cs`, `OcarinaPlugin.cs` (`_HasMainScreen`). Tests: `DialogCardsTests.cs`, `DialogEditingTests.cs`, and `DialogWorkspaceTests.cs`, which opens the tab in a headless editor, adds and changes a line, and undoes and redoes it.

### Features of Godot that are hidden

Longshot's game runs none of Godot, so Forge hides what cannot work with it, using an **editor feature profile** named *Ocarina Forge*: **Script** (GDScript and C# never run in the game; write TypeScript in the Scripts tab), **Game** (it runs the project in Godot, not Longshot's game; Forge has no bridge to Longshot's game (its docs mention a control bridge in dev mode, which Forge does not use), so the game is not played from the editor) and **Asset Store** (nothing there is made for the game). The Play buttons stay, and the 2D and 3D views are untouched. A checkbox in the Ocarina Forge dock, **Hide Script, Game and Asset Store**, turns it off for the project.

- **The profile is the editor's, not the project's:** Godot keeps the current profile for every project. Forge puts its profile on when a Forge project opens and puts back the one you had when it closes (kept in the project's editor metadata). If you chose a profile of your own, Forge leaves it and says so in the dock; its own profile file is still written, so that you can pick it in Editor > Manage Feature Profiles (listed after a restart). After a crash the profile may stay on; choose another in Editor > Manage Feature Profiles.
- **The first time needs a restart:** the editor lists its profiles as it starts, so a profile made while it runs cannot be switched to (checked: the call logs an error and does nothing). The first Forge project to open writes `feature_profiles/Ocarina Forge.profile` in the editor's settings folder and asks to restart; from then on it applies at once.
- **No plugin can hide just one main tab otherwise,** and a profile has only these features: 3D, Script, Asset Store, Game, the Scene, Node, FileSystem, Import, History, Signals and Groups docks. The Scene, Node, FileSystem, Import, History, Signals and Groups docks are left as they are: they were not looked at, and Forge's own tools use the scene tree.

Code: `template/addons/ocarina_forge/EditorFeatures.cs`, hooked in `OcarinaPlugin.cs`. Test: `EditorFeatureTests.cs` (two headless editor starts).

### The Scripts tab

A **Scripts** tab beside 2D, 3D, Script and Dialog writes the TypeScript of your mod. Longshot's game compiles `.ts` files itself when it loads them, with no build step and no type check, so Forge only keeps the files in `mod/src/`. It is a plugin of its own, `addons/ocarina_forge_scripts` (a plugin has one main screen); Ocarina Forge's plugin switches it on in a project that lacks it, and a refresh of the addon copies it.

- **Files:** the list on the left shows `mod/src/*.ts` (also `.tsx`, `.mts`, `.js`). **New script** offers starting points: a blank script, do something when a map loads, react when a flag changes, set a flag, change how a game character behaves (a scripted component for one actor type), and change the damage a hit does. The first script is always `src/main.ts`, which the game starts; any other is imported by `main.ts` as it is made (`import "./name.ts";`), since the game runs only what the entry imports, and **Delete** takes that import out again. Typing is kept 0.8 seconds after you stop, on Ctrl+S, and when the editor saves.
- **Editor:** line numbers, TypeScript highlighting in your editor theme's colours, automatic indent and brackets. There is no completion and no type check in the editor itself.
- **Permissions:** the boxes on the left are what the exported mod asks the player to allow (kept in `mod/.scripts.json`, which is not exported). A template ticks its own. **Add what the code needs** ticks those the imports and calls point to: a guess from the text. The export writes `entry`, `api`, `runtime` and `permissions` into the manifest it makes, and `multiplayer = "all"` when a permission needs it (`state.write`, `items.grant`, `content.add`, `actors.spawn`, `actors.remove`: Longshot refuses these as a "local" mod). A `mod.toml` of your own in `mod/` is used instead, as before, and then the boxes are not written. Only `mod.toml` builds read scripts.
- **Permissions follow the code:** you do not have to tick them. When a script is made (the New script menu, the Character tab's **React in a script**), typed in (after a short pause), or changed outside Godot (when you come back to Forge or open the tab), the permissions the code clearly needs are ticked. It only **adds**: a box you ticked stays ticked, and shows "(no script uses it)" when no script's code points to it; a box you unticked while a script needs it stays off until you press **Add what the code needs**. A note under the boxes says what was added and for which script ("Added state.read for src/hook-x.ts") with **Undo**, which unticks that addition and keeps it off. Forge writes only the permissions the mod *asks for* (the manifest). **The player's grant is separate and is never written by Forge**: the game asks once for the permissions the mod lists and the mod does not start until they are granted there (the profile's `profile.json` holds them in the mod's `"granted"` list; the unsafe tier is in `trust.json`). The tab lists which permissions the game will ask for. With a `mod.toml` of your own, its permissions line is what is exported and the tab says so. Longshot's check still passes on the manifest made from the ticked boxes (tested with the real builder).
- **Check:** enter the path of Longshot's **builder** (`longshot-builder.exe`) on the left, or leave it empty: Forge then looks where Longshot's docs install it (see [Game from a .nup](builder.md#game-from-a-nup)) and takes the first builder that has the `mod check` command (the launcher's older `Longshot.exe` may not). If none is found the status lists the places looked in. Forge runs only a program whose name has "builder" in it and that is not in a game folder (beside a `romfs` folder): `longshot.exe`, `Longshot.exe` and `longshot-game.exe` can start the game, so they are refused. Forge puts the scripts and the manifest it would export into a temporary folder and runs `mod check --output json` on it: the game's compiler reads each module and links it, and Longshot compares the permissions the code uses with those the manifest asks for. Problems show under the editor with their file, line and column; double-click one to go there; error lines are tinted. It runs after you stop typing. Type checking with `tsgo` (`mod check --types`) is not run.
- **Blocks:** the **Blocks** button at the top of the Scripts tab's left column shows a list of rules in place of the script editor (choosing or making a script, or pressing it again, goes back). The Character tab's **React with a block** adds a rule for a flag and opens it there. A rule is a card with a name (optional), a badge (**Proven**, **Preview** or **Not complete**), up, down, duplicate and delete, and rows of words that are the controls: **When** [a game flag changes / a map has loaded / Link gets an item / Link's equipment changes / an actor appears / an actor is hit / Link is hit (by an actor) / an actor blocks a hit / Link blocks a hit / an actor is defeated] [flag, map, item or actor's file; may be empty for any where the trigger allows it]. The triggers are one catalog (`BlockEvents`): each says what its name box takes, the code that listens (`mapLoaded`, `items.granted`, `items.equipmentChanged`, `actors.spawned`, `actors.damaged`, `actors.guarded`, `actors.died`), its log holes, and what its event brings that a condition can test (these stand first in the condition's list, before the values any rule can read): a hit brings the hit's size, the life it left, what hit (a projectile, or the attacker for a blow), who dealt it, whose hit it was and what it was hit with (`event.amount`, `event.life`, `event.source`, `event.owner`, `event.kind`, `event.with`), tested by the same condition rows as any value; changing a rule's trigger drops the old event's tests. Each field has its own status (`EventField.Status`): the hit's size, what hit and who dealt it were seen in a run (a blow from Link reads `Player` for both); the life it left is Preview; **whose hit** (`player` or `other`) and **what it was hit with** are Preview and need a Longshot with MagicBeanDev/Longshot#3231 (nightly-1158 or later), which reads whose hit right for Link's blows and shots and adds the hit's `damageType`. What it was hit with is picked from one list (`BlockEvents.HitWith`, Longshot's `DamageType` names, each with the things that deal it, as Longshot's runs read them): `smallWeapon` Link's sword, `largeWeapon` a Deku Stick or the Biggoron's Sword, `slingshotBullet`, `arrow` (fire and light arrows too), `bomb` (bombchus too), `hammer`, `boomerang`, `hookshot`, `fire` Din's Fire, `body` an enemy's blow, `durability` a Deku Stick breaking, and the game's other kinds; a field with a fixed list (`EventField.Choices`) offers it in the value box, and a name not on it makes the rule not complete. A blocked hit (Link's shield or Nayru's Love, an enemy's guard; Longshot's `actors.guarded`, MagicBeanDev/Longshot#3293, merged 2026-12-06) is its own pair of triggers, **an actor blocks a hit** (one actor file, or any) and **Link blocks a hit**: once a block, never for a hit that landed (and a block is not a hit, so a hit rule does not run for it). It brings **what the block did to it** (`event.reaction`: `held`, `staggered`, `knockedBack`, Longshot's `GuardReaction` names for what its runs saw, or `other` for one Longshot does not name, its null) and **what took it** (`event.took`: `nayrusLove` or `guard`, from Longshot's `nayrusLove`; which shield is not told: for Link's blocks test what he blocked with), each picked from its list (`BlockEvents.BlockReactions`), with log holes `{reaction}` and `{took}`. They need a Longshot with #3293. **Link blocks a hit** is Proven (the owner's run, 2026-12-06, Longshot `main` `6c06d9810`: "When Link blocks a hit, increase Link's hearts by 1" ran at his blocks); **what the block did to it** is Proven too (a later run the same day: `held` ran for a rock on his held shield and under Nayru's Love); an actor blocks a hit and what took it are Proven too (2026-12-07: `nayrusLove` in the blocks-test run, `guard` and a Wolfos's blocks in the guard-test run). That run showed `held` is also what a hit Nayru's Love takes reads: "what the block did to it is held" ran both for a rock on his held shield and under Nayru's Love, so a rule for the shield alone adds "what took it is guard". Who dealt a blocked hit (MagicBeanDev/Longshot#3442, merged 2026-12-07 as `f11da3bc8`, in no nightly yet) is the same three fields a hit has, **what hit**, **who dealt it** and **whose hit** (`event.source`, `event.owner`, `event.kind`; the same holes and code, `e.sourceType`, `e.ownerType`, `e.sourceKind`), so "When Enemy_Wolfos blocks a hit, and who dealt it is Player" is a Wolfos guarding against Link. One difference from a hit: Link's blocked blow names his sword (`Weapon_Sword_Master`) as what hit, not him. **Link blocks a hit** takes an actor too (optional): **When Link blocks a hit from** [actor] runs only for a blocked hit that actor dealt or that is that actor (`e.ownerType` or `e.sourceType`, as Link is hit by one). These are **Proven** (`BlockEvents.NeedsGuardSource`): the guard-test run of 2026-12-07 (Longshot `main` `f11da3bc8`, the mod driven over Longshot's control bridge) saw "When Link blocks a hit from Enemy_Wolfos" run at each of his blocks of a Wolfos and never for "from Enemy_Octorok", and "When Enemy_Wolfos blocks a hit, who dealt it is Player and whose hit is player" and "what hit is Weapon_Sword_Master" run at its block of his sword while "whose hit is other" did not. A block field's status is its own event's. The panel's value box takes its hint and tip from the rule's own event's field. **Link is hit** takes an actor too (optional): **When Link is hit by** [actor] runs only for a hit that actor dealt or that is that actor (`e.ownerType` or `e.sourceType`, so an Octorok's rock counts as `Enemy_Octorok`'s and as `Octorok_Bullet`'s); empty is every hit on Link. The defeat trigger is Proven (the guard-test run: a Wolfos's health taken to 0 by a rule's decrease); an item used has no event yet ([longshot-needs.md](longshot-needs.md)). The box offers what the trigger takes: the game's flags for a flag; for a map, the game's maps by the name the game gives them (`KokiriForest_Child`: the banc file's stem without `_Static` / `_Dynamic`, read from the dump in the background by `BlocksData` with `MapSelection.Discover`, each shown with its name and age); for an item, the game's items by their actor's name as the mod API takes them (`Item_Bomb`: the stems of the dump's `Pack/Actor/Item_*.pack*`, read with the maps, shown with words such as "Bomb Bag Large"). The give and take boxes of an action list the items too, and only the set-a-flag box lists flags (before, every action's name box listed flags). A map name the dump has no map for gets a note (the game compares the name exactly, case too, so the rule would never run) with the maps like it (`Blocks.MapsLike`). An item name the dump has no item for gets the same kind of note, on the trigger and on a give or take action; a dungeon's item named with its dungeon after it (`Item_Dungeon_SmallKey_ForestTemple`, as the API takes it) counts as known when `Item_Dungeon_SmallKey` is a pack (`Blocks.KnownItem`). **If** [the new value] [has any value / is more than / is less than / is equal to a number / is on (true) / is off (false)] (flag triggers only; on and off take no number: a switch reads 1 or 0, so on is "not 0"). **And** conditions, read when the rule runs (**Add a condition**, **Add an either / or**): a test is [a flag / the map / Link's age / Link's hearts / Link's most hearts / Link's rupees / Link's magic / Link's sword / Link's shield / Link's tunic / how many Link holds of an item] [is equal to / is not equal to / is more than / is at least / is less than / is at most, or is / is not for the map, the age and what Link wears, or is on / is off for a flag] [a number, a map from the map list, or child / adult]; a group is [any of these / all of these] with its own tests and groups indented under it (its own **Add** and **Add a group** buttons; at most 3 deep, 12 tests in a rule). The top level is all of them, so `when a map has loaded, if (the map is A or the map is B) and (Link's hearts is at least 4 or Link's magic is more than 100)` is two any-of groups. The generated code reads them with `read(flag)` (`flags.get`), `state().map` / `state().age`, `stat("life" | "maxLife" | "rupees")` (`player.state()`, hearts in quarters), `magic()` (the game's `PlayerStatus.MP`, badged Preview) and `held(item)` (`items.held`, which needs `items.read`); each reads 0 when there is nothing to read. Model: `BlockCondition(Subject, Arg, Op, Value, Group, Items)`; `Blocks.ChangeAt` / `AddAt` change the tree by a path of indexes; a format 3 flag condition (`{ flag, op, value }`) is read as a flag test (format 4). **Then** [one thing to do] (up to 8; **Add an action**): **write to the log** (text with the trigger's holes: {value} {previous} {flag}, or {map} {from}, or {item} {count}, or {file} {key}; and on any rule the values read when the line is written: {hearts} {maxHearts} {rupees} {magic} {map} {age}), **change** [a value from the catalog] or **make an actor appear** [as many as asked / at most N at a time / at most N in all] (`Blocks.SpawnLimits`: the generated `spawnAt` counts what that action made, by its slot `row.action`: those still there for "at a time", checked with `actors.list({ key })`, so one defeated or gone with its map makes room; every one asked for "in all" while the mod runs; 1 to 64, Longshot's limit; a limited spawn is Preview). The values (`BlockValues`: one catalog for the conditions, the change action and the log's holes; a new value is one entry) are Link's hearts / rupees / magic, a flag (set), how many Link holds of an item (increase gives, decrease takes), an actor's health, whether an actor is shown, and a world state; each shows its own name box (a flag, an item, an actor's file, or a choice of world states), changes and amount box. The file keeps a change as the action it always was (`link`, `set-flag`, `give-item` / `take-item`, `actor`, `world`: `BlockValues.Change`), so projects from an older Forge read unchanged. **What a rule gives is shown** over Link by the game's own pickup window, as when he picks one up (`items.grant` with `show: true`, Longshot v4.2.0): an item, what he puts on and lacked, and an increase of his rupees, which is given as one rupee when one is worth that much (green 1, blue 5, red 20, purple 50, gold 200) and else as that many green ones, one window for all. Longshot shows none for a song or a dungeon's item, and gives again what was given since the last save when a save is loaded (rupees too). **A full bag takes no gift:** ammunition (Deku Sticks, Nuts and Seeds, arrows, bombs, Bombchus) his largest bag for it has no room for, or that he has no bag for, is not given, and the log says so; with room for fewer than asked he gets what fits. Longshot by itself would keep such a gift waiting and fill the bag up later, with no window. No API tells a bag's size, so the script has the game's own (`Blocks.Ammunition`) and looks at the bags he holds. Hearts and magic are written, and a decrease or a set amount of rupees too, so none shows for them; changes of rupees in one rule are made in order. A rule for an item Link gets does not run for a mod's gift when it gives such an item itself, or it would give without end. In words, those are: set a flag, give Link an item, take an item from Link, make an actor appear [actor type, from the actor list] **at** [near Link: N metres in front of him / behind / to his left / to his right / above / along the map's x axis; or at a point of a map; or at a placed actor] [facing the default way / the way Link faces / Link] (see below), change Link's [hearts / rupees / magic] [set to / increase by / decrease by] a number (hearts by quarters, rupees and magic whole). The change is read and made when play goes on (`changeLink` in the generated code: `player.state()`, then `player.set`), so changes that waited add up; hearts stay from a quarter heart to Link's most (`maxLife`) for an increase or decrease, and **set to 0** asks `player.set` for a life of 0, which Longshot takes, but its write of his life component keeps him at a quarter heart (seen in the owner's run, 2026-12-03: `PlayerStatus.Life 64 -> 0`, then the component and the flag read 1; Longshot's `write_life` clamps to 1, leaving a defeat to the game). So set to 0 calls Longshot's `player.kill()` (MagicBeanDev/Longshot#3143), which defeats him through the game's own deadly hit; where the call is missing, or throws because the game build lacks its hook (Longshot's fake game: `has("player.kill")` false), the code logs so and writes the life of 0, leaving him at a quarter heart. A fall needs a Longshot change. Rupees go from 0 to his wallet (`maxRupees`), the most falling back to 20 hearts and 999 rupees on a build that does not tell it. Magic is not in Longshot's API: it is the game's counter `PlayerStatus.MP`, read with `flags.get` and written with `flags.set`, kept from 0 to `PlayerStatus.MPMax` (0 before Link has magic; see docs/formats.md); its block (`Blocks.ChangeMagic`) is badged **Preview** because neither Longshot's docs nor a game run show it working. The game writes after the frame and `player.state()` keeps the frame's values, so a second change in the same frame starts from what the first wrote. A word is kept when you press Enter or leave the box, a choice when you pick it; changing the trigger or an action's kind draws the card again. A rule that is not complete says why in red and is left out of the code.
- **Blocks: Link's sword, shield and tunic** (Proven in the owner's game runs of 2026-12-23: the condition Link's shield is, what he blocked with is, or is not (a shield or Nayru's Love), and the log's `{blocker}` and `{shield}`; putting on a sword, shield or boots, also given first; putting on and taking off a tunic. Preview, run only in Longshot's fake game: the sword and tunic conditions, the trigger, `{sword}` and `{tunic}`, masks, giving a tunic, and taking off anything but the tunic). The conditions **Link's sword / shield / tunic is** (or is not) [name] read the game's text flags `PlayerStatus.EquipWeapon`, `EquipShield` and `EquipArmor` when the rule runs (`flags.text`, Longshot v4.1.0), and a log line can hold `{sword}`, `{shield}` and `{tunic}`. The value box lists what the slot takes by the game's own names (`BlockValues.Equipment`: `Weapon_Shield_Deku`, `Weapon_Shield_Hylian`, `Weapon_Shield_Mirror`...) and `none`: an empty slot, or for the tunic his own Kokiri Tunic. Another name can be typed, since a mod's own copy of an item has its own; a name of another slot makes the rule not complete, and one the dump lacks gets a note. **Which shield blocked a hit** is the trigger Link blocks a hit with the condition **what he blocked with** (`event.blocker`, log hole `{blocker}`; `{shield}` is always the shield he wears, also when Nayru's Love took the hit): a shield's name, or `nayrusLove` when Nayru's Love took the hit, picked from one list. The game's block does not name the shield, so it is the one he wears then; a hit a two-handed sword guards may read as that shield too. The trigger **Link's equipment changes** [to a name, or empty for any change] is `items.equipmentChanged` (Longshot v4.2.0: an older one cannot run the script): once for each of the sword, shield, tunic, mask or Lens of Truth, and boots that changes, a frame or so later, not for what he wears as a save loads. It brings **what changed** (`event.slot`: `weapon`, `shield`, `tunic`, `accessory`, `boots`), **what he wears there now** and **what he wore there before** (`event.now`, `event.was`: a name or `none`), with the log holes `{slot}`, `{now}` and `{was}`. **Changing what he wears** is the change action on **Link's sword / shield / tunic / mask / boots** (action kind `equip`, Longshot v4.2.0): **put on, if he has it** is `items.setEquipment`, which checks as the game's own menu does that Link has the item and can use it at his age, and never gives it (when it refuses, nothing changes and the log says so); **put on, given if he lacks it** looks with `items.held`, gives one with `items.grant` when he has none (his to keep, at the wrong age too, when he does not put it on), and then puts it on; **take off** is `items.clearEquipment` (for the tunic: back to the Kokiri Tunic). A mask or the Lens of Truth, and boots, go to their button and are switched on (`items.setEquipmentWorn`); taken off, they stay on the button. A mask cannot be given here, since the Happy Mask Shop lends one at a time. Longshot puts an equipment change that is not saved yet back when the mod stops; a given item stays.
- **Blocks: when an actor appears.** The trigger **an actor appears** [actor file] is `actors.spawned.on(fn, { file })`: it runs on each actor of that file's first update, and again for one the game makes again. Use it for anything about actors away from Link: the game makes them only as he comes near, so a map-loaded rule finds none of them (the owner's Hyrule Field rule for the Octoroks of Lake Hylia did nothing, 2026-12-03). Its log holes are {file} and {key}.
- **Blocks: making an actor appear.** The actor box lists the dump's actor packs (`Pack/Actor/<type>.pack`, the name `actors.spawn` takes) that make sense to spawn, by name start (`Blocks.SpawnKinds`: Enemy_, Npc_, Animal_, EnvironmentalAnimal_, Obj_, FldObj_, TBox_, Item_, Weapon_, Armor_, Shop_; about 2,100 of 8,373, the rest being map pieces `Land_*`, effects, sounds and music), shown with their kind; any pack name is accepted without a note, and a name with no pack gets one. The **at** row under the action is a `BlockPlace`: **near Link** (metres and side), **at a point of a map**, or **at a placed actor**. For the last two, select a node in a map's Actors scene and press **Use the selected**: for a placed actor its point is the dump's placement (`ActorMaps.Placement`), for a point the node's position in the Actors scene (whose units are the game's metres, as export writes them); the map is the scene's banc (`ActorMaps.Banc`, named with `Blocks.GameMapName`). The generated code finds the place when the change is made (`near(side, metres, facing)` from `player.state()` and Link's yaw from `actors.list({ type: "Player" })`, taking the first with a rotation; `at(map, x, y, z, facing)`, which makes nothing and logs it while another map is loaded) and calls `actors.spawn({ type, position, rotation? })`. Yaw 0 faces +z and 90 faces +x (Longshot's `Rotation`); Link's right is +x at yaw 0 (Longshot's camera docs: a rig on Link has x to his right); toward Link is `atan2(dx, dz)`. The game makes a spawn up to a second after the ask, and a spawned actor goes with its map. Format 5; format 4's spawn (N metres along x) is read as near Link along the map's x axis.
- **Blocks: damage rules.** **Add a damage rule** makes an **Always** card for the damage of a hit (`rules.damageTaken` or `rules.damageDealt`): whose hits (the damage Link takes, or the damage others take), only from a type (the one that threw or shot it, such as `Enemy_Octorok`; empty for every hit) for the others' side only to a type, and only hits **with** a kind of damage (the same list as a hit's "what it was hit with", Longshot's `where.damageType`; needs a Longshot with MagicBeanDev/Longshot#3231), then what to do to the hit: **multiply by** (0 to 1000), **add** (quarter hearts, 4 is one heart, a minus takes off), **at least**, **at most**. At least one is needed. Longshot combines the rules that match a hit as its rules guide says (every multiply, then every add, then the largest at-least and smallest at-most), up to 64 rules a mod. **Add an action** gives the card more to do once such a hit lands, with the same actions as a rule (write to the log, change Link's hearts, make an actor appear, ...), checked and described as a hit rule's (Link is hit for the damage Link takes, an actor is hit for the others'): the rule changes the hit while the game works it out, so its other actions are a hit listener made with the rule's own filters (`DamageBlock.Then`, `Blocks.ActionsOf`; `e.type !== "Player"` or the type it is to, `e.ownerType`, `e.damageType`). The listener's `damageType` is the hit's first kind of damage, where the rule's `with` holds for any of its kinds. The panel draws a rule's actions with a row's own builder (`BuildActions`, wired by an `ActionHost`). **Seen in an owner's run (2026-12-05), so Proven:** both sides, with a kind of damage (`body` on Link, `smallWeapon` on others), multiply, add, at least and at most; only hits to a type, and the other actions, are Preview.
- **Blocks: functions, your library, and duplicates.** (Functions, without and with inputs, are **Proven**: run in a game by the owner, 2026-12-23. So is giving one what the game has when the rule runs: `{hearts}` and `{magic}`, seen the same day. Giving one what the event brought, such as `{amount}`, is **Preview**: run in Longshot's fake game, not in a game yet.) **Add a function** makes a card whose **When** is *a rule runs this function* [a name of yours: letters, digits, `_` and spaces]; it takes conditions and actions like any rule, and any rule, damage rule or other function runs it with the action **run a function** [name, from a list of the mod's]. In the generated script it is a plain function (`heal Link` is `healLink()`), before the rules. Its conditions and log lines can use what any rule can read (Link's hearts, a flag, the map), not what the rule's event brought (a hit's size, the item), which the rule can give it through an input. **Add an input** gives it a value that each rule says when it runs it: a name (such as `amount`; up to 6, none of them a log hole's such as `hearts`) and what it is when a rule leaves it empty (nothing there: the rule has to say). Write it as `{amount}` whole in a box of the card (a number, metres, or the name of an item, actor, flag, map or piece of equipment, in conditions and actions) or anywhere in a log line; the boxes' lists offer it first. The action that runs the function then has a row for each input, whose list offers what the function uses it for, and a function can pass its own input on to another. In the code they are the function's parameters: `healLink(2.5, "Item_Bomb")`. What a rule gives is a fixed value, checked at every place the function uses it, on the rule's own card (`heal Link with amount 0.3: ... hearts go by quarters`), or **a value read when the rule runs**, written `{amount}` whole in the box: what its event brought (the hit's size, the item and how many, the actor's file, the flag's new value: the same names as in its log lines) or what the game has then (`{hearts}`, `{rupees}`, `{map}`...; a function can give these on too). Type `{` in the box for those that fit the input: a number where the function needs a number, an item where it needs an item; another is refused, with the reason. A hit's `{amount}` and `{life}` count life points, 4 to one of Link's hearts: given for hearts they are divided by 4 (`healLink(e.amount / 4)`), for any other number they are as they are, and one input used for both is refused. A name the event lacks (a fall has no attacker) is given as `none`. Since the size of such a value is not known beforehand, the helpers round it and keep it in bounds as they run: giving or taking less than 1 of an item, or giving less than 1 rupee, does nothing. A rule on getting an item that gives a function that `{item}` to give does not run for items a mod gave, or it would never end. An input is a number or a name, not both; picks such as set / increase by, a world state or a picked point cannot be inputs. An input given another name has it in the function's boxes and in every rule that gives it a value. A function given another name is run under the new one everywhere. A rule is left out, and says why, when its function is missing or not complete; so are two functions of one name and one that runs itself, directly or through others. The **star** on a function's card keeps it in **My library**, with the functions it runs: one file of yours for every mod (`%APPDATA%/OcarinaForge/blocks-library.json`; the environment variable `OCARINA_FORGE_BLOCK_LIBRARY` names another). The **My library** menu adds a kept function to the open mod or takes it out of the library. Both ways it is a copy: changing the mod's does not change the library's until you press the star again (which replaces it), and the export needs only the mod. Adding is refused when the mod has a different function of the same name. **Duplicate** (the two sheets, beside each bin) copies one condition, a whole either / or group, one action, or a whole card to just below it; a function's copy gets a free name (`heal Link 2`). It is greyed out for a line when the rule has all the actions (8) or conditions (12) it can.
- **Blocks: any property the game has, on actors and the world.** What a block may change comes from one catalog (`BlockProperties`) and is checked against each actor's own data in the dump (`ActorFacter.Read`: its pack's `ActorParam` components, their `$parent` chains, and the shared packs such as `Pack/ResidentCommon.pack.zs` where every character's life component is kept), so a block is offered only what the actor has. **Live** (a rule's Then): **change an actor's** [health / shown] of [which] [actor file] [set to / increase by / decrease by] N, or [to shown / to hidden]. **Which** (`BlockAction.Which`, `Blocks.ActorTargets`; 2026-12-07): **every** actor of that file that is there when the rule runs (the default, and what a rule saved before it reads as), **the event's actor** (an actor appears, is hit, blocks a hit or is defeated: `actors.list({ key: e.key })`), **who dealt the hit** (a hit or a block, Link's or an actor's: `e.ownerKey`, else `e.sourceKey`; never Link), **the nearest to Link** of a file still standing (`actors.list({ file, near, nearest: true, limit: 16 })` from `player.state().position`, the first with health left: one just defeated stays nearest for a moment, seen in a run) or **each near Link** of a file within N metres (0.5 to 1,000; `Within`). For the event's actor and who dealt it the file is optional, and given, only an actor of that file changes. A target a trigger does not have makes the rule not complete; all four are **Proven**: seen working in the agent's runs of 2026-12-07 over the control bridge (Longshot `main` `f11da3bc8`, two Wolfoses at a time: each change touched only its one). The generated helpers take the list as a function, run when the change is made (`changeActors(words, () => list, op, n)`, `showActors`, `actorsByKey`, `actorsNear`), and the log says which ("Changed the health of 1: the event's actor."). As before: (`actors.list`, then `actors.setLife` kept up to its most, with an increase stopping at its most; **set to 0, or a decrease that reaches 0, defeats it** (before 2026-12-07 a decrease stopped at 1, so a rule that took health away never finished an enemy off): a hit from Link at or above its life through `actors.damage`, the game's own damage path, so its death and drops play and the mods' damage rules apply; a game build without that path (`has("actors.damage")` false, as in Longshot's fake game) logs that it cannot; or `actors.setVisible`); and **turn a world state** [the Kokiri Forest's exit is open, the Door of Time, the Kakariko guard, the Gerudo card, Ganon's castle's gate, each trial's barrier, the tower's barrier, Ganon's boss key] [on / off] (`world.setState`, Longshot's names). Health is offered only for an actor with a life component that does not start invincible and has a most health (`ActorFacts.TakesDamage`, as Longshot's `setLife` needs): town characters have a life component but start invincible, so they have none (on the real dump 310 of the 311 `Npc_` actors with one; the exception is `Npc_Hylia_ImperialSoldier_Bomb`), while 127 of the 139 enemies with one take damage (Deku Scrubs, Bongo Bongo's hands and a few others start invincible). Shown needs a model. The actor box lists only the actors that have the chosen property, each with the value it starts with, and an actor without it gets a note that the action changes nothing. **Load-time** (**Add a load-time change**, a card after the damage rules): **From the game's start**, [actor]'s [most health / attack power / sight range / hearing range / damage taken from (weapon)] [set to / increase by / decrease by / multiply by] N, with the value the game gives it now. Each is a value of the actor's data files: `MaxLife` of `Life/LifeParameters/...` (and the actor's row of `RSDB/GameActorInfo`, which holds the same value; which one the game reads has not been seen, so both change), `BaseAttackPower` of `GameBalance/AttackParam/...`, `SightParam`'s discover and alert ranges and `HearingParam.Range` of the perception file, and a weapon's rate in `ExternalDamageParameters.DamageRates` of `Life/DamageParameters/...` (keyed by the Murmur3 hash of the weapon's name; the 14 names known are offered, 1 being the game's usual and 0 no damage). They are exported as Longshot patches (`patches/blocks/<the file's path in the pack>.json`, `ops` or `rows`) through the same diff as the data files (`DataEdits.Patches`); what a patch cannot say goes into a changed copy of the file under `romfs/Pack/Actor/<actor>.pack.zs/<file>` when **Use game files where patches cannot** is on. A patch names the file by its path in the pack, so it reaches every actor whose pack holds that file: the export's output says which (the Stalfos' attack file is in four packs, the weak and child ones too), with every change from its old value to its new one, and a change an actor cannot take (a town character's most health) is left out with the reason. Load-time changes are badged **Preview**: none has been run in a game. Kept in the block file's `tunings` (format 6).
- **Blocks: what is kept, written and checked.** The rows and rules are kept in `mod/.blocks/main.json` (Forge's own, not exported; format 7, which reads those of 5 and 6 unchanged; a format 1 file with one flag, one condition and one log line to a row, and format 2's `set-life` / `set-rupees` actions (read as the `link` action with `set`), are read as the same thing) and compiled one way to `mod/src/blocks-main.generated.ts`, which starts with a do-not-edit line, is imported once by `main.ts` and has only the rules and functions of the blocks. What they call (`giveItem`, `changeLink`, `when`...) is in `mod/src/blocks-helpers.generated.ts`, which the generated script imports by name and which has only the helpers its rules use (no file when they use none). A flag trigger listens with `flagChanged.on` once per flag, only when the game has the flag, asked again at every map load; a map or item trigger is a plain `mapLoaded.on` or `items.granted.on` with its filter. **Changes wait for play:** the game takes no write while a conversation, cutscene, menu or load holds it (and a flag set by a conversation changes right then), so set a flag, take an item, change what Link wears, make an actor appear and set hearts or rupees are held until `state().mode` is `play` again and then made in order; the title screen drops what waits. Give an item needs none of this, since the game queues it itself. Every call that can still be refused (a flag outside Longshot's write table, a value out of range, an item the game will not take, no room for an actor) is written to say so in the game's log. The permissions follow the code (`state.read`, `state.write`, `items.read`, `items.grant`, `actors.spawn`, ...) through the Scripts tab's mechanism, and the panel lists what the game will ask. If you edit the generated script by hand it is not overwritten: the code the blocks make goes to `mod/.blocks/main.new.ts` and `helpers.new.ts`, and the panel says so (the same when the helpers were edited: the two files are written together or not at all). **Convert to script** takes the helpers along as `<name>-helpers.ts`. A script that another version of Forge made from the same blocks (which may have left out a rule it did not know) is written again when the Blocks panel opens and at every export, unless you edited it. **Convert to script** copies the code into a script of your own, takes the generated file and its import away, and keeps the blocks as `main.json.bak`: one way. **React with a block** next to a flag in a character's Behaviour section adds a row for that flag. A warning appears past 32 flags (Longshot's limit is 256, all mods together).
- **Blocks: what has been seen in a game, option by option.** Each option has its own status (`BlockStatus`): **Proven** (a game run by the owner showed it working), **Preview** (Longshot's API has it, no run has shown it yet: offered, and the rule says what is not confirmed) or **Left out** (the Longshot in use lacks it, or a run showed it does not work: not offered, and a rule that still has it is not complete, with the reason). The status is the option's, not its action's (`Blocks.StatusesOf`, `StatusOf`): setting Link's hearts is Proven, increasing them is Preview; one world state is Proven, another Left out. A rule's badge is **Proven** only when every option it uses is; its **Preview** badge's tooltip lists each unconfirmed option and why (`Blocks.Unconfirmed`), and the export's output names each such rule and what in it (`Blocks.ExportWarnings`); a load-time change's line already says it was not seen in a game. **Proven** (owner's runs, 2026-12-03 and 2026-12-04): the triggers a game flag changes, a map has loaded and an actor appears; the new value compared; write to the log; set Link's hearts (above 0), increase and decrease them, and test them ("Link's hearts is at least", and `{hearts}` in a log line); "Link's age is"; set, increase and decrease Link's rupees; give an item (an increase of rupees and a bomb each showed the pickup window, 2026-12-23); an actor is hit (one actor file) and Link is hit (2026-12-04); make an actor appear near Link (behind him, facing him), and at most N at a time or in all; an actor's health set to 0 (a defeat, with the generated code's repeat hit: the first hit on an actor just made is not taken); the scaled damage Link takes by the type that dealt it; the world state `openForest`. **Proven by the guard-test run** (2026-12-07, Longshot `main` `f11da3bc8`, the agent driving the game over Longshot's control bridge): Link blocks a hit from an actor; an actor blocks a hit; what took it; what hit, who dealt it and whose hit on a blocked hit; decrease an actor's health (reaching 0 defeats it); an actor is defeated; an actor change's targets the event's actor, who dealt the hit, the nearest to Link and each within N metres (the target runs). **Proven by the v4.0.0 runs** (2026-12-07, Longshot v4.0.0 and later: the agent's bridge runs on `f11da3bc8` and the owner's on `6c06d9810`): set Link's hearts to 0 (a defeat, with `player.kill`); set, increase and decrease Link's magic; whose hit and what it was hit with on a landed hit (Link's sword reads `player` and `smallWeapon`, a Wolfos's claw `other` and `body`). **Left out:** the world state `openDoorOfTime` (a run showed the door stays shut: [longshot-needs.md](longshot-needs.md)). **Preview:** everything else: Link gets an item, every condition but the new value, set a flag, take an item, make an actor appear, an actor's health set to other than 0 or increased, show / hide, the other eleven world states, add / at least / at most and hits to one target on a damage rule, the damage others take, and every load-time change. The generated code of every block passes Longshot's own `mod check` with the permissions it declares and fails without them (a test with the real builder), and the permission each block declares is checked against the permission the builder's types tag the call with. What Forge needs from Longshot, with a PR plan for each, is kept in [longshot-needs.md](longshot-needs.md).
- **Blocks: every game flag, and the palette from Longshot's API.** The flag box of a row is a searchable list: type and it shows the flags whose name holds the text, each as `name [kind · group]` (kinds `bool`, `int`, `enum`, and others of the game's list in grey as not tried; groups `game`, a struct such as `PlayerStatus`, and `this mod`), the mod's own flags first. Any other name can still be typed: the row says in amber that it is not among the flags Forge found names for (a warning, the code is still made, and a flag the game does not have is refused when the mod starts listening, which the log says). **Every game flag can be listened to from any map**: the game's flags are one global table, not one per map (a name the game does not have is refused once the game's flags exist, after the first map); the Dialog tab's list is only the flags the open map's conversations use. **What "every" is:** the dump's `GameData/GameDataList` holds only the *hash* of each name, 14,997 flags with a 32-bit hash (11,292 bool, 1,259 int, 884 bool expressions, 874 structs, 156 int arrays, 130 enums, 97 uint, 89 float, 54 text, and smaller parts), plus 11,657 bools with a 64-bit key that have no name in any file. Forge offers the names it can *find* in the dump (event flows, behaviour trees of every actor and the shared AI pack, map placements, schedules) whose hash is in the list: **3,126 of the 14,997** on the real dump (2,446 bool, 158 int, 14 enum...), read in about 4 seconds in the background, plus the documented struct paths read from Longshot's types (`PlayerStatus.Life`, `PlayerStatus.MaxLife`, `PlayerStatus.CurrentRupee`) and the mod's own flags. The rest have no name to offer: Longshot ships its own name list game-side. The palette is read from the builder's `longshot.d.ts` (a list under the rows, "Blocks from Longshot's API", each with the permission its tag names, `[Preview]` where the API says so, `[Proven]` for what ran, and "not buildable yet" for what the editor cannot compile yet; the toggle **Show Preview blocks** is on by default). With no builder the palette is the three built-in blocks and says why.

Code: `Forge.Project/ModScripts.cs` (files, templates, permissions), `ScriptCheck.cs`, `ModOverlay.cs` and `LongshotManifest.cs` (the manifest); addon `ocarina_forge_scripts/ScriptsPlugin.cs` and `ScriptsWorkspace.cs`, and for Blocks `Forge.Project/Blocks.cs`, `BlockFunctions.cs` (functions, copies, imports), `BlockInputs.cs` (their inputs) and `BlockLibrary.cs`, and `BlocksPanel.cs`, `BlocksData.cs` and `BlocksPalette.cs` beside them. Tests: `ModScriptsTests.cs` (which also runs Longshot's real check over every template when its program is on this PC) and `ScriptsWorkspaceTests.cs` (a headless editor makes, edits and deletes scripts).

### Game texts (a page of the Dialog tab)

**Game texts**, at the top of the Dialog tab's left column, opens a page that writes over the game's own texts: the areas' names (the card shown on entering an area, `LocationMsg/Location`), the screens' fixed texts (`LayoutMsg/<screen>`, such as `GameOver_00`), or any other text of the game. **Conversations** goes back. It is a page of the Dialog tab rather than a tab of its own because a fifth Forge tab button made the editor too wide for a 1280-pixel window (the right docks were cut off). It reads the game's text from the dump, so it does not need **Import game text**.

- **The list:** choose **Area names** (the game's, then the project's new maps' places: naming one makes the map a place of its own, see [New maps](#new-maps), "Its place"), **Screen texts** (then a screen), **All texts** (every message file of the language; at most 1,000 are listed, so search to narrow them) or **Changed** (yours). The search matches the label, the game's text and yours. **Shown in** picks the language the game's texts are shown in. A changed text shows yours after an arrow.
- **A text:** the game's text, then **Your text, in every language**: what every language shows instead. **A language's own text** gives one language a text of its own, which wins over the one for every language; the line under it lists the languages that have one. A note says when a text has something Longshot would not take (a `}` that ends no tag, an unknown tag) or is longer than any of the game's texts in that file, so it may not fit. **Use the game's text again** takes the label's text out in every language. Typing is kept 0.6 seconds after you stop, when you leave the page or the tab, and when the editor saves.
- **Kept in** `mod/texts.json`: the message file, the label, your text and the languages' own texts, nothing of the game's text, so it can be shared and committed. Importing the game text again does not touch it.
- **Export:** each language archive of the game that has the message file gets a `texts` patch, `patches/forge-texts/<archive code>/<file>.json`, that sets the label to the language's own text or else the text for every language. A label a language's file lacks is left out of that language. A text Longshot would refuse is left out with a warning, and so is a label no language has. For a `mod.json` build, which shows tags as written, a text with a tag or brace is left out with a warning. A text with a line break keeps it; Forge does not split boxes here.
- **Colours:** the game's text is drawn with its colours (the key-word colour the game gives places and items, such as "Ganondorf's Castle" in a Threads of Time step, in orange-red; its other colours in blue, as the Dialog tab's cards do). **Start from the game's text** puts the game's text, with its tags, in the box you last typed in, so you change its words and keep its colours. The key-word colour reads `{color:highlight}`...`{/color}` there; the game's other colours and tags stay as Forge's markers (`{0:3:0100}`, `{0:4:}` a new box), which you keep where they are. **Key word colour** puts the selected words in that colour. Under the box, a line draws your text with its colours. The export writes the key-word colour as the game's own numbered tag (`{tag:0.3:0000}` ... `{tag:0.3:ffff}`), which every Longshot build with text tags takes, and not Longshot's name for it, which its docs mark Preview. The game's text has 3,065 uses of the key-word colour and a few hundred of four others (`0100`, `0300`, `0400`, `0500`), whose look no run has checked. Seen in a game (owner, 2026-12-09): a Threads of Time step and its story text rewritten with the key-word colour around new words showed those words in the game's orange-red. A coloured text needs a `mod.toml` build; for a `mod.json` build it is left out with a warning.
- **Start the game again to see a change.** A running game keeps the texts it has already read: when the export rewrites a mod the game has open, Longshot's hot reload serves the changed message file only from its next load, and the game reads its screens' texts once, at its start. Seen 2026-12-09: prompts changed while the game ran ("Open", "Check") stayed as they were until the game was started again, then showed. The page says so under its footer, and the export says so whenever it writes texts patches (from this page or from the `.po` files).
- **With the `.po` files:** a line edited both here and in a `.po` file (**Text in an exported mod**) gets two patches setting one label, and which wins is Longshot's load order. Change a text in one place.
- **Seen in a game** (2026-12-09, Longshot `6c06d9810`, Windows 10; the 48 patches this export wrote for three texts, in the profile's `rename-test` mod; the game's log: "48 typed patches", no error): `KokiriForest` set to "Forge Texts Woods" for every language showed on the area card on arriving in Kokiri Forest and on the save list's slots there; `MenuOverlay_00:ItemMenu` set to "Forge Items" showed as the pause menu's Items tab. A text for one language only (en_GB in that run) was not looked at, since the game ran in US English. `DoCommand_00:Talk` was in the run but not reached.

Code: `Forge.Project/TextEdits.cs` (the file, its export), `GameLines` in `GameFlow.cs` (a language's text, its message files), `ModOverlay.cs` (export); `addons/ocarina_forge/TextsWorkspace.cs` (the page) and `OcarinaPlugin.cs` (it and the Dialog page share the Dialog tab). Tests: `TextEditsTests.cs` and `TextsWorkspaceTests.cs` (a headless editor opens the page from the Dialog tab, renames an area in every language and in one, lists the changed texts and a screen's, puts the game's text back, and goes back to the conversations).

### The editors' design language

Every editor of the Forge plugins (Blocks, Dialog and its Game texts page, Scripts, Character, the dock) follows one design language, set from the owner's mockup of the Blocks tab: [docs/research/editor-design-language.md](research/editor-design-language.md) (tokens, building blocks, how each editor maps onto them, how it follows Godot's theme). The pieces are built once in `addons/ocarina_forge/ForgeUi.cs`, which the other addons use (all addons compile into one assembly, and `ocarina_forge` is always copied): `ForgeUi` (colour, spacing and icon tokens read from the editor theme and `EditorScale`, with plain fallbacks outside the editor), `ForgeButton` (primary, secondary, icon, danger), `ForgeBadge` (icon, word and tooltip: Proven, Documented, Preview, error, saved), `ForgeCard` (a name, editable or fixed, a badge and icon-button actions, a body of rows), `ForgeRow` (a coloured icon and word, then a first and a second column, with the thin line joining rows), `ForgeFooter` (the save state on the left, the controls on the right), `ForgePanel` (a title with tools, a body, a footer) and `ForgeError` (an inline error). Icons are Godot's own (`GetEditorTheme().GetIcon(name, "EditorIcons")`), colours its theme colours, sizes times `GetEditorScale()`. **Using it:** an editor builds its controls through these pieces and does not set colours or pixel sizes itself. Moved over so far: Blocks (all of it), Scripts (cards for the permissions and the builder, button kinds, a footer that says Autosaved or Unsaved changes), Character (each section of a character is a card), Dialog (the flow's cards are shared cards with a kind icon and a Game / yours badge, the + points are icon buttons, the side column, the lists and the top bar are cards and bars, a footer; drawing in `DialogWorkspace.Look.cs`) the Flag and Conversation docks (button kinds), and Game texts (built on them: cards for the game's text and yours, a footer). The node names a test can rely on: `Row<n>` (a block's card), `CardName`, `Badge`, `Up`, `Down`, `Delete`, `When`/`If`/`Then`, `Undo`, `Redo`, `AddRow`, `Footer`, `Convert`.

### The Character tab

A **Character** tab beside 2D, 3D, Script, Dialog and Scripts outlines what one character of the game can do, in one place. It is read only: each section links to the tab that edits it. It is a plugin of its own, `addons/ocarina_forge_characters` (a plugin has one main screen); Ocarina Forge's plugin switches it on in a project that lacks it, and a refresh of the addon copies it. A project with no maps (a models-only project) has no tab.

- **List:** every person (`Npc_`, `Shop_`), enemy and animal that some map of the dump places, found by reading the placements of every map once (about 2 seconds for the full game, off the editor's thread). Filter by name or by kind.
- **Maps:** each map that places the character, its age (child, adult, shared) and how many times.
- **Dialog:** the conversations the game starts for it (the same lookup as the Dialog tab's "Talks of the selected character": its schedule's events, and the flow of its own name), when each starts, how many lines it says, and the first lines in English in the order they are said. **Open in Dialog** shows the conversation in the Dialog tab. A conversation your project changes (`mod/flows`) says so.
- **Behaviour:** what the dump says the actor does besides talking: the behaviour trees (AINB files) its components name (main action, special action, brain, utility) and the ones its pack carries (event actions, modules, action sequences). Each tree folds open to show where it can start (its commands: for a person Wait, Walk, Sleep, Turn, Talk and so on), a count of what its nodes do in plain words ("one shot: set non struct game data bool") and the flags and numbers it names. Read only: Forge has an AINB reader and no writer. Shared trees (`NpcCommon...`) belong to many actors. See [Behaviour and logic files](formats.md#behaviour-and-logic-files).
- **Changing a tree's constants:** the trees of the actor's own pack (its event tree, say, or a module) fold open to a list of their constants: each node's parameters, and inputs that no other node, blackboard entry or expression feeds (int, bool, float, text, three numbers). Choose one, type a value, **Change**; **Put back** returns the game's value. Changes are kept in `mod/characters/<actor>.edit.json` (names and your values only). **The panel says which actors an edit reaches**: it is made in the tree's *file*, and every actor whose pack has that file gets the change (`AI/NpcKokiri.event.root.ainb` is in 36 actors' packs, among them the Kokiri NPCs, the shopkeepers and `Npc_EventStarter`). An export writes that file into the mod by Longshot's own rule for pack members (`romfs/Pack/Actor/<actor>.pack.zs/AI/<tree>.ainb`, which Longshot puts into every pack that has a member of that path; see Longshot's files.md, "Pack members by their path"). The file is the game's tree with **only the changed constants' bytes different**: same name, same place, same length, so no reference, component, size table entry or content module is involved. It is a changed copy of a game file, so it needs **Use game files where patches cannot** (on by default), and the export warns not to share the mod. A text can only become a text the file already holds (a new one would make the file longer). A tree that is not byte-identical in every actor that has it is left out, with the actors named. Put back, or removing every change of a tree, makes the next export leave the file out and remove it from the mod folder. Not editable: node links, new nodes, bound inputs, blackboard defaults, and the shared trees of the shared AI pack (the tab lists only trees of the actor's own pack). **Not yet seen working in the game** (the earlier way, a content module with `changeActor` and `tree()`, crashed the game and was removed: see [formats.md](formats.md#behaviour-and-logic-files)); an export also removes the `src/forge-content.ts` and the `content`/`content.add` lines an earlier export wrote.
- **React in a script:** the flags and numbers a tree names (the lines "sets flag Shop_SelectItemIndex" under a tree's name) each have a **React in a script** button. It makes a script of its own in the mod, `mod/src/hook-<flag>.ts`, which listens with `flagChanged.on(fn, { flag })` (guarded by `flags.has`, and asked again at each map load, since the game's flags exist only after the first map) and calls a `react(previous, value)` function that logs the change: replace its body with what should happen. `main.ts` gets one `import` line for it (and is made when the mod has none); `state.read` is ticked. A hook that exists is shown, never overwritten, so a script you changed is safe. The Scripts tab opens on it. The game's own flags were heard in the game for the Kokiri shop (`Shop_IsUpdatableStockNumDisplay`, `Shop_SelectItemIndex`, `Shop_SelectItemPrice`) and `PlayerStatus.*`; another name may not be one the game's flag table has, in which case the hook only waits (and `flags.has` says so). It reads the flag; it does not change the tree.
- **React with a block:** the button beside it adds a rule for the flag to the mod's [Blocks](#the-scripts-tab) and shows it in the Scripts tab.
- **Scripts:** the lines of `mod/src` that name the character or one of its flows as a whole word (at most 60), each a link that opens the file at that line in the Scripts tab. It is a text search, so a script that reaches the character another way (by a prefix, say) is not listed.
- **Animations:** the clips of its model, as the importer reads them (the model's own and the animation files the actor names), with length in frames and seconds at the game's 60 frames a second, and whether the clip loops; a filter box narrows the list. **Play in Godot's animation editor** (and double-clicking a clip) opens the actor's model scene (`res://models/<actor>/<actor>.tscn`, which exists when a map of the project places the actor) and selects its AnimationPlayer, so the editor's own Animation panel plays the clip; Forge draws no player of its own. An actor with no model in the dump says so.
- **Your clips:** under the game's clips, the clips your project makes for the actor, made and played in Godot's own Animation panel and exported in place of the game's clips of the same name. See [Your own clips](#your-own-clips).
- **Also shown:** whether its schedule has it walk a rail, and the gait.
- **Not in it yet** (the sections but Animations are read only): opening the character's map in the editor, changing what a character does. Events a map's logic starts are not listed (see [Conversations](#conversations)).

Command line: `ocarina-forge-godot character <dump>` lists the characters and their map counts; `character <dump> <actor> [--project <dir>]` prints the same sections for one. `behaviour <dump>` reads every AINB file of the dump and counts the ones that could not be read; `behaviour <dump> <actor>` outlines the actor's trees; `behaviour <dump> <actor> <pack member>` prints one file of its pack (`... <tree> constants` lists a tree's constants and the component that names it; `... export <projectDir>` lists the tree files the project's changes make).

Code: `Forge.Project/CharacterProfile.cs` (`CharacterIndex`, `CharacterProfiles`), reusing `CharacterTalks.cs`, `GameFlow.cs`, `ModScripts.cs` and the importer's `ModelLocator` and `AnimationLocator`; addon `ocarina_forge_characters/CharacterPlugin.cs` and `CharacterWorkspace.cs`; `DialogWorkspace.OpenFlow`, `ScriptsWorkspace.OpenScript` and `ScriptsWorkspace.AddBlock` are what its links call. Tests: `CharacterProfileTests.cs`, `ActorBehaviourTests.cs`, `CharacterEditsTests.cs`, `AinbTests.cs` (in the importer's tests, on a synthetic tree, `SyntheticAinb`) and `CharacterWorkspaceTests.cs` (one headless editor start that opens the tab, chooses a character and follows both links).

### A character's look

The Character tab's **Look** section changes how every one of a game actor looks, through Longshot's `changeActor` (the game's own actor, wherever the game places it; after the game's next start):

- **Another character's model:** type a character's name (the box suggests the characters the maps place) or a model's (`Octorok`, or `<project>.<fmdb>`), then **Use this model**. Longshot refuses a model whose skeleton lacks a bone the actor uses, and with it **the actor's whole `changeActor`, its clips too** (a game run, 2026-12-19: Talon's model on Malon, refused for 80 hair, bandana and necklace bones her animations move and `Ph_Skirt` her physics names; her dance was lost with it). So Forge checks as Longshot does (`ActorLooks.UsedBones`, `Fit`): the bones the actor's clips move, and the values under any key with `Bone` in it in its component files, following the files they refer to (`Phive/HelperBoneParam/...`), each counted only when the actor's own model has it. A model that does not fit is refused in the tab, and left out of an export (the clips stay). **Find models that fit** reads every character's model the maps place (about 80 s the first time; the skeletons are kept for the session) and lists those that fit, marking a model the actor already wears ("the same model: colours only": Kokiri 007's and 008's are one, and a game run, 2026-12-20, showed the swap but no visible change); Use this model says so too. On the full game (2026-12-19): unique characters such as Malon have none, as their clips move bones of their own; the generic townspeople take many of each other's models (`Npc_Hylia_002_Child` 59), and animals their own kind's (cows, cuccos, dogs, frogs, horses). **The chosen character's colour variation comes with its model**: characters that share a model differ by a variation frame (Kokiri 007 and 008: [formats.md](formats.md#a-models-colour-variation)), which `modelOf` leaves as the actor's own, so Forge also writes `components: { ModelInfo: { "ModelVariationAnims/0/Frame": ... } }` and the same in `rows` (a game run, 2026-12-19: 007's model on 008 without it changed nothing). Exported as `model: modelOf("<name>")` (imported as `gameModel`, since the ground pickups' lines import `modelOf` too). Nothing of the game ships.
- **Your pictures on its own model:** the list is the texture names its model's materials give, the colours first, each marked with what its name's ending says it holds (`_Alb` colour, `_Nrm` bumps, `_Rgh` roughness, `_AO` shading, `_Emm` glow, `_Thc` skin thickness, `_Mtl` metal; no mark for an ending Forge has no word for). A picture shows as itself on a colour; on bumps or thickness it only changes how the light falls, and the tab says so when you choose one. Choose one, then **Use a PNG for the chosen texture…** (any size; the game's own is the one its UVs were painted for), or **Start from the game's picture**, which saves the project's copy of that texture as a PNG to paint over. **Give the chosen texture back the game's picture** drops it. Exported as `skin: { "<texture>": "skins/<actor>/<texture>.png" }`; Longshot makes the game's textures of the PNGs on the player's PC, BC7 in the texture's own colour space.
- **One or the other:** Longshot refuses a `changeActor` with both `model` and `skin`, and an own mesh renames the model a skin would rename too, so choosing one of the three drops the others (the files stay). **Back to the game's look** drops them all.
- **Your own mesh** (Preview; seen in the game on 2026-12-21 with Longshot nightly-1759: Fado given a ball with a nose, on Waist, was drawn as the ball with his cloth texture, standing where he stands): **Use your own mesh (OBJ, glTF)…** puts your mesh in place of the actor's model, in metres, Y up, its feet at 0 and facing +Z. A glTF is made an OBJ when it is chosen (each mesh placed by its nodes, in its rest pose) and kept as `res://looks/<actor>/mesh.obj`. A mesh without bone weights is **rigid**: it moves and turns with one bone, and the actor's animations do not bend it. The list beside the button is every bone some part of the model has vertices riding wholly on (one weight full, the others none), the body's middle first, then nearest the root (Waist or Spine on the characters tried). Each new vertex is a copy of such a vertex with its own place, normal, tangent and UV, so it keeps that vertex's bone index and weights as the game stores them: no knowledge of how the game maps an index to a bone is needed. The mesh is written into that part (with its material, so its textures through your UVs) and the model's other parts are drawn empty (one triangle of one point; their vertices stay, for the game's cloth). Parts drawn whole with one bone (no influences) are used only in a model with none skinned (props), and parts of one influence are not used, as where they keep their places is not known.
- **A skinned mesh** (Preview; seen in the game on 2026-12-21 with nightly-1759: a stick figure on Fado's bones, its weights in the OBJ, moved with his animations; the glTF route seen on 2026-12-22: primitives rigged in Blender 5.1 to the skeleton from "Save the model for Blender…" (Ctrl+P, With Automatic Weights), exported as a glb with the armature, bent with his animations; he talks with it, in Kokiri Forest and, 2026-12-22, in a new map: see "A character whose talk waits on its own map's flag"): a glTF whose mesh is rigged to the actor's skeleton bends with its animations. Save the skeleton with **Save the model for Blender…** (under Animations), bind your mesh to its bones in your program, keeping their names and rest pose, and choose the glTF. Its vertices are placed as Godot draws them at the skeleton's rest, and each keeps its bones by name and weights (a `vw` line a position in the kept `mesh.obj`). The export finds each name in the actor's skeleton, as the game or Godot names it; a bone the part does not move with gives its weight to its nearest parent that it does, and the heaviest bones up to the part's influence count (4 or 8 on the characters read) are kept. Unless you choose a part, the mesh goes in the one that moves with the most bones (the body's skin on Fado and Malon); a chosen part that cannot bend (each vertex on one bone, as one picked for a rigid mesh) is passed over, and the export says so. Export from Blender with the mesh selected as well as the armature: a glTF with no mesh is refused and the mesh you had is kept. Bones not in the skeleton are left out, and their vertices move with the bone chosen in that part, else the part's first bone (nearest the root: `Spine_1` on Fado's body); the export's warnings say how many.
- **Your mesh's picture** (Preview, seen in the game 2026-12-22): a glTF's picture paints the mesh when the glTF is chosen (its first material's albedo texture, or, with no texture, a swatch of its colour), kept as `res://looks/<actor>/mesh.png`; **Paint your mesh with a PNG…** chooses another, and **Your mesh in its part's own textures** drops it. The picture is laid on by the mesh's texture coordinates. The part's other maps of its own set (normals, roughness, shading, thickness) are made flat, so the game's bumps and shading for its own UVs do not show; shared ones such as skin detail stay. The material, and so its shader, is the part's: on Fado's body, the skin shader. A mesh of several materials is painted with the first's picture only, so lay its pieces out on one picture (an atlas). Use a flat, opaque texture, not a material's preview ball: see-through pixels are likely to be drawn in the colour stored under them, often black. The textures ship in the mod uncompressed (RGBA8), larger than the game's; a picture over 2048 a side is halved. See [formats.md](formats.md#a-meshs-own-textures).
- **Your own mesh on a prop** (Preview; seen in the game on 2026-12-22 with Longshot nightly-1759: Kokiri Forest's `Obj_Pot_A_01` pots given a 0.9 m ball with a nose and a picture were drawn so, were solid to Link, were lifted without looking strange, and broke when the sword met the ball's edge, outside the old pot's; the four `Obj_TBox_A_01` chests of Mido's house were drawn as the ball too, and still gave their contents when opened, though nothing was seen to open: a rigid mesh rides one bone, here the chest's body, so it has no lid of its own; Link touched the ball's shape, not the box's): the list's **Props** kind shows the things of the world some map places whose `ActorInfo` row names a model (pots, chests, signs, furniture, items), and a prop takes a mesh and a picture as a character does. Every one of that prop the game places changes. Other actors made from it keep the game's look and collision; where the game gives them one model file that cannot be parted, they wear the mesh as well and the export names them. **Fit its collision to your mesh** (on by default; `"collision": "game"` in `looks/<actor>.json` when off) stretches the prop's boxes, balls, capsules, cylinders and hulls from the box its game model fills to the box your mesh fills; each keeps its kind, so a pot made a crate is still touched as a round hull. The export says what stays the game's: collision baked as a mesh, shapes that follow a moving bone (a chest's lid), a set shared through a parent file, and shapes of too many points. Chests, doors, signs and pushed blocks also have collision baked into the game's maps, so Link may still touch their old shape; pots do not. What a prop breaks into, and where Link's hands hold it, stay the game's. **After an export, the first start of the game may still show the old look:** Longshot starts with the plan it kept, sees the change, and reloads it while the game runs, but when a file needs more room than the game set aside it leaves the whole reload to the next start (log: `this reload ... waits for the next start`; seen 2026-12-22). Close the game and start it once more. **Refused:** models whose geometry is only in packed meshlets (the wooden crates `Obj_BrokenBox_A_01`, candlesticks, most pushed blocks: 98 of the 860 placed objects with a model Forge finds) and 25 others, mostly with no part whose vertices ride on one bone; the other 737 take a mesh. Land and buildings are not listed. See [formats.md](formats.md#a-props-collision).
  The export ships it as the pots of 2026-12-20 were: `alias` copies the actor's model from the player's game to `Model/Forge_<actor>.<fmdb>.bfres.zs`, the mod's asset patch `romfs/<that path>.lspatch` (made against the game's file: the mesh's bytes and the moved ones only) makes the copy the mesh, and `changeActor` sets the ModelInfo's `ModelProjectName` and the `ActorInfo` row's, with the row's `ModelAabbMin`/`Max` grown to hold the mesh (never made smaller than the game's box). The model's own animation file, `Model/<project>.anim.bfres.zs` (Fado's holds his first pose), is aliased to `Model/Forge_<actor>.anim.bfres.zs` too, as the game may find it by the model's name. With both, Fado wearing a skinned stick figure talked in Kokiri Forest (2026-12-21); placed in a new map he did not, which was a flag only Kokiri Forest's logic sets, not the mesh ("A character whose talk waits on its own map's flag" under [Export a Longshot placement mod](#export-a-longshot-placement-mod)). Nothing of the game ships, and every other actor of that model looks as it did. It needs a Longshot from 2026-12-18 on (nightly-1759, or v4.2.0). Code: `Forge.Project/ActorMeshes.cs`, `Forge.Import/Scene/ObjMesh.cs`, `BfresGeometryWriter` (`OneBoneVertices`, `Empty`, a template vertex); `docs/formats.md`, "Writing geometry into a shape".
- Kept in `res://looks/<actor>.json` (names and your choices) and the PNGs in `res://looks/<actor>/`, outside `mod/`, so the export writes them rather than copying the folder.
- **A picture that began as the game's** is marked with the PNG's hash when it is saved. Exported unchanged, it is left out (it would be the game's picture, shipped); painted over, it is exported with a warning not to share the mod.
- **Longshot's limits, checked before an export:** PNG only (a JPEG named `.png` is refused), not interlaced, at most 4096 pixels a side, at most 32 pictures an actor. A texture name the actor's model does not have is left out with a warning.
- **An actor whose files other actors' packs hold** (116 props and 191 characters, and some more that share a file) gets its model, pictures, clips and flag in every one of those packs, so the change shows whichever the game reads first; actors made from it keep the game's. Checked with Longshot's own merge on the game's packs; models, clips and a picture seen in the game (2026-12-22, nightly-1759). A character may be two actors that take turns on a story flag, each with its own look: Kokiri Forest's shopkeeper is `Npc_Kokiri_001_Shop_Child_ShortStock` before `Meet_DekuTree_IsAfter_Step02_Exp` and `Npc_Kokiri_001_Shop_Child` after it. Pictures on such an actor need a Longshot from 2026-12-18 on (nightly-1759, or v4.2.0). Where two of yours share one file that cannot be parted, the second is left out and the export says so. See [formats.md](formats.md#bfres-materials-version-10), "An actor's files in other actors' packs", just above it. Code: `Forge.Project/ActorFamily.cs`.
- **One `changeActor` an actor a mod** (Longshot's rule): the look and your clips of one actor go out in one call (`ActorChanges.Module`). With another model, your clips must still move bones that model has.
- **Seen in the game (2026-12-20, nightly-1542):** Fado (`Npc_Kokiri_Fado_Child`, Kokiri Forest) given `Npc_Kokiri_009_Child`'s model is drawn with it: the first `changeActor` model on a character a map places (Longshot's own runs drew Link's and songs'). Earlier runs taught the rest of this section: Talon's model on Malon was refused with her clips (the fit check), Kokiri 007's on 008 changed only a colour frame (the same model), and the Kokiri boys' models `MC_001` to `MC_004` look so alike that a swap among them is hard to see, as their colours come from a variation the receiving actor may not name. **Pictures on a game actor, seen in the game (2026-12-20):** Malon with a solid blue `Mt_Hair_..._Alb` and a magenta `Mt_Cloth_..._Alb` (which also colours her boots: one atlas) was drawn so, her clip file loaded in the same `changeActor` (log: `Npc_Hylia_Malon_Child's skin made: 2 textures and the model Med88d5f2_C0417d9f5.Npc_Hylia_WC_Malon_Child, 162 ms`). A skin makes a renamed copy of the model, so Longshot's bone check of her clips says "the model's bones not known" and lets them through. Godot does not show the look: the model scene keeps the game's.

Code: `Forge.Project/ActorLooks.cs` (the store, the checks, the export), `Forge.Project/ActorChanges.cs` (the content module's `changeActor` lines), `CharacterProfile.Textures`; addon `CharacterWorkspace.DrawLook`, `LongshotExport` (looks and clips into one module). Tests: `ActorLooksTests`.

### Your own clips

A character's **Animations** section on the Character tab holds **your clips** under the game's. Each one plays in place of the game's clip of its name (`Wait`, `Walk`...) on every one of that actor in the game, once the mod is exported and the game started again. They are made with Godot's own animation tools; Forge adds only what Godot lacks.

**Making them:**

- **Edit your clips in Godot's animation editor** opens the actor's model scene, puts your library on its AnimationPlayer as `mod` (beside the game's library `""`) and selects the player. In the Animation panel: Animation > New, in the library `mod`, named as a game clip; select a bone on the skeleton and key it (the 3D view's skeleton gizmo, the Inspector's bone pose). Save the scene (Ctrl+S) to keep them. A reimport writes the model scene again without `mod`; the button puts it back. Your clips stay in `res://animations/<actor>.tres`, a Godot `AnimationLibrary` the generator never writes.
- **Copy the chosen game clip to yours** copies the game's clip chosen in the list above into your library under its name, to change. It holds the game's curves: a mod with it is for you, not to share (the export says so).
- **Save the model for Blender…** writes the model scene as a glTF with Godot's glTF exporter: the mesh on its skeleton, in the bone names your clips use. It is your game's model: keep it on this PC.
- **Add clips from a file…** takes a file Godot imported (a glTF, FBX or `.blend` scene, or an animation library) and copies its clips into yours, each track kept by its bone's name. A clip of a name you have replaces yours.
- **A humanoid's clips** (a Mixamo FBX, or any rig whose bones Godot's importer names with its humanoid profile: the file's import settings, Skeleton > Retarget > Bone Map with `SkeletonProfileHumanoid`) are **moved onto the character's skeleton** instead, by the same button. Choose the game clip it replaces in the list above first: a file of one clip takes that name and loops as that clip does (Mixamo names every clip `mixamo_com`; with nothing chosen it takes the file's name, to rename). Each of the character's main bones (hips, spine, neck, head, shoulders, arms, hands, legs, feet, toes, five fingers of three joints) turns in the world as its humanoid bone turns from its rest, keyed at 60 frames a second; the hips' movement moves the character's `Skl_Root`, scaled by the two hip heights. **Keep a humanoid clip's travel** keeps the hips' movement across the ground; unticked (the default) only up and down, so the character stays where the game puts it. The game's people share these bones' names (Malon, Kokiri, Gorons, Hylians, Impa, soldiers, Gerudo, Zoras: all 51); a character without a humanoid's body (`Skl_Root`, spine, neck, head, arms, legs) is refused with what it lacks, and a bone a character or rig lacks (a Moblin's little fingers) is left out. Both rigs must stand alike: Mixamo's and the game's people stand in a T-pose, up and facing as Godot imports them; a rig in another rest pose can be made to with the import option Fix Silhouette.

The list shows each clip's length, whether it loops, and two marks: **not a clip the game plays** (it is left out of the mod) and **from the game's** (not to share).

**In an export** (Export Longshot Mod…, a current build's mods folder), for each actor with clips: Forge rebuilds the actor's skeleton in the game's bone names and rest pose (read from the dump, mapped from the Godot names by their place), keeps each clip's bone tracks, and writes them with Godot's glTF exporter. Longshot's builder (`mod anim`, the one the Scripts tab uses, or one Forge finds that has the command) writes the game's animation files from that glTF: `anims/<actor>.loop.anim.bfres` for the looping clips and `anims/<actor>.anim.bfres` for the rest. The file holds only your curves and bone names. Forge reads each file back and warns of a clip or a bone it lacks. Forge marks each bone of the file whose rotation is a quaternion (bit `0x00100000`; `ActorAnimations.MarkQuaternions`), which Longshot's `mod anim` leaves out until MagicBeanDev/Longshot#4344: without it the game reads the rotations as Euler angles and the character tips over. Forge's content module (`src/forge-content.ts`) gives the files to the actor: `changeActor({ actor, animations: [{ file, order: "last" }] })`, after the game's, so the game takes your clip where both have the name. Longshot: [assets.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/assets.md#animations) ("Preview, not yet run in the game").

Left out, each with a warning: a clip whose name the actor's model has no clip of (the state machine plays only its own names), a clip longer than 1023 frames (17 s), a clip that moves no bone of the skeleton. Tracks other than a bone's position, rotation and scale are dropped from a clip, with a warning. A project with its own content module, or a mods folder for an older build, gets no clips (Forge does not write into your module). No builder with `mod anim`: the clips are left out and the export says so.

**Godot's own tools, and where Forge cannot use them:**

| Step | Godot's own | Forge's, and why |
|---|---|---|
| Make, key and play a clip | the Animation panel, the skeleton gizmo, AnimationPlayer | - |
| Keep the clips | an `AnimationLibrary` resource | - |
| Bring clips from Blender, Maya... | Godot's importer (glTF, FBX, `.blend`) | Forge moves the clips onto the actor's skeleton by bone name: the game's skeletons (cuccos, Octoroks, people) are each their own. |
| Bring a humanoid's clip (Mixamo) | Godot's importer, and its BoneMap to `SkeletonProfileHumanoid` to name another rig's bones | Godot retargets at import, between skeletons both imported with one profile. A game character's skeleton is built by Forge, not imported, so Forge does the retarget step itself (`HumanoidRetarget`), reading Mixamo's names or the profile's. |
| Give another program the skeleton | Godot's glTF exporter | - |
| Write the game's file | - | Longshot's `mod anim` turns the glTF into the game's `.anim.bfres`. Godot has no BFRES writer, and Forge cannot carry Longshot's (GPL-3), so it runs it as a program. |
| Give the clip to the actor | - | Longshot's `changeActor({ animations })` in Forge's content module; for an actor whose files other packs hold, the file in `romfs/Model/` and its name in the actor's Animation component. |
| Loops | a clip's loop mode | Longshot marks every clip of a file looping or not, so Forge writes two files. A back-and-forth (ping-pong) loop plays from the start again in the game. |
| Tracks | any property, method, audio, blend shape, Bezier | Only bone position, rotation and scale reach the game. |
| Clip names | any | Only names the actor's animation state machine plays. New names need a state machine writer (ASB), which Longshot lacks. |
| Frames | seconds | The game's files are frames, played at 60 a second (`mod anim --fps 60`; `mod anim`'s own default, 30, made a clip play twice as fast: a game run, 2026-12-19). Forge reads the game's clips into Godot at the same rate, so a clip shows in the editor at the game's speed. A project built before has its game clips at 30 (half speed): build it again before copying a game clip; an older copy is warned of at export. |
| Preview | AnimationPlayer in the editor | The game blends clips through its state machine, which the editor does not have: a clip is seen alone. |
| Bone scale | per bone | Godot has no segment scale compensation. Forge bakes it into the game's clips it shows, so a copied clip that scales a parent bone may differ in the game. Untried. |

**Checked in the game (2026-12-19, `Npc_Hylia_Malon_Child`'s `Def_Wait` on a new map):** a clip plays, after the game's next start, when its file comes **last** in the actor's `AnimationResources`; put first (Longshot's default, as its example does), the game's own clip of that name played. Forge writes `{ file, order: "last" }`. **A humanoid's clip, checked in the game (2026-12-19):** Mixamo's "Silly Dancing" moved onto Malon (51 bones, her bones' directions within 5 degrees of the dancer's on average) played as her `Def_Wait`; it played tipped over until the file's quaternion bones were marked, and upright after. **Not checked yet:** copies of the game's actors (`actor({ from, animations })`): Forge changes the game's own; Link's skeleton against the humanoid bones. The editor buttons were not clicked in an editor yet; the export, the glTF round trip and the read back ran headless on the real dump (`Animal_Cucco`).

Code: `Forge.Project/ActorAnimations.cs` (names, the module, running `mod anim`, marking quaternions, the read back), `Forge.Project/HumanoidClips.cs` (the humanoid bones and the game's they drive), addon `ocarina_forge/AnimationExport.cs` (the editor's steps and the export), `ocarina_forge/HumanoidRetarget.cs` (a humanoid's clip moved onto a skeleton), `CharacterWorkspace.DrawOwnClips`; the export calls it in `LongshotExport.cs`. Tests: `Forge.Project.Tests/ActorAnimationsTests.cs`, `HumanoidClipsTests.cs`.

### Files of your mod

**Open mod files folder** makes `res://mod/` (Godot ignores it) and opens it. An export puts its files into the mod:

| In `mod/` | In the mod | Checked by Forge |
| --- | --- | --- |
| `patches/**.json` | `patches/user/` | Longshot's patch rules, and the ops against your dump: paths, rows, placements, rails, flag names, and a flow's events, actors, and actions |
| `flags.json` | `patches/forge-flags.json` | See [Flags](#flags) |
| `flows/<flow>.edit.json` | `patches/forge-talk*` | See [Conversations](#conversations) |
| `data/**.json` | `patches/data/`, only what changed | See [below](#edit-the-games-data-files) |
| `romfs/**` | `romfs/` | A file identical to the game's is left out |
| `textures/**` | `textures/`, and the permission `gfx.textures` | Image type and size; the texture's name where Forge can find its file |
| `music/<stream>.ogg` or `.wav` | `music/`, and a content module `src/forge-content.ts` that calls `sound()` | The stream exists; at most 16 MB |
| `mod.toml` | the manifest, in place of Forge's | Its ID |
| anything else, such as `src/` | copied as it is | Not checked |

Put only your own work there. A mod must not hold the game's files or images made from them.

Texture replacement, music, actors, items, models, schedules, and scripts are Longshot features: `textures.md`, `content.md`, and `assets.md` in its `docs/modding` describe them. Forge writes the content module only for music. For the rest, put your own `mod.toml` and scripts in `mod/`. Longshot does not let one mod hold both textures and a content module, so export those as two mods. A manifest Forge wrote is rewritten when what the mod needs changes; one you edited is kept, and the export says what to add. Builds that read `mod.json` get no textures, music, flow patches, or rail patches.

### Edit the game's data files

Enter a data file's path in the dock and press **Edit a game file**: a table such as `RSDB/ActorInfo.Product.110.rstbl.byml.zs`, or a file inside a pack such as `Pack/Actor/Enemy_Octorok.pack.zs/Component/EnemyParam/Octorok.game__component__EnemyParam.bgyml`. Entering an actor's name lists the data files in its pack. Forge writes the file as JSON to `mod/data/`. Edit the values under `data` and export: the mod gets a typed patch with only your changes (`rows` for a table, `ops` otherwise). A file inside a pack is patched in every pack that has it. Values keep the game's types, and a change that does not fit is named and left out. Raw bytes (shown as Base64) and a number changed to `"NaN"`, `"Infinity"`, or `"-Infinity"` have no patch, so they go into [a copy of the file](#changes-a-patch-cannot-say). A copy made from another version of the file is not exported.

The copy in your project holds game data, like the rest of the generated project. Do not share it.

See Longshot's [placement patch documentation](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) and [package format](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/packages.md).

## Layout

Stable paths, so a later phase can add files without moving these:

```text
project.godot
OcarinaForge.Generated.csproj   the C# project, named after the assembly so Godot's Build button builds it
addons/ocarina_forge/          plugin, writer, and the Forge DLLs
.ocarina/project.json          dump path and banc
.ocarina/manifest.json         each output, its romfs sources, and a source hash
textures/<name>.res            shared compressed textures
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

Earlier versions of Forge wrote `OcarinaForge.csproj`, which the editor's Build button did not find. The next build or reimport renames it and keeps its contents. If both files are there, Forge keeps the one that references its libraries and moves the other to `.ocarina/backups/`.

An actor is an instance of its model scene, with the banc translate / rotate / scale. In `Actors.scn`, actors are grouped under their area (`Actors/KokiriForest`), then by kind: a node for each first part of their names, such as `Land`, `Obj`, `Enemy` or `Npc` (`Actors/KokiriForest/Land/Land_Kokiri_Rock_B_01_...`). A shared area scene groups its actors the same way. Exits and start points, which have no model, are markers under `Exits` and `StartPoints` (see [Exits and start points](#exits-and-start-points)). The groups are only for finding things: the export reads every actor wherever it is in the map, and an actor moved to another group stays the same placement. Open `Actors.scn` to edit individual placements or enable **Editable Children** on the Actors instance to make overrides in the map. Helpers, bounds boxes, and the other omitted shapes are not written. LOD 0 ends at 72 m and LOD 1 begins there, the same ranges as the viewer. The viewer batches repeats with MultiMesh.

`.ocarina/manifest.json` is version 1. `files` maps a `res://` path to `kind`, `sources` (romfs paths; a pack member is `archive#member`), and `hash`. The hash is SHA-256 of the importer id `godot-project-7` plus the raw bytes of those files. It is not a hash of the Godot file, so a hand edit of an unchanged output is left in place. `map` and `model` entries also hold `version`, the writer version that went into their hash. A source change, or a project whose manifest has an earlier importer version, rewrites that output. A map scene, actor scene, model scene, or material that is about to be written again is first copied to `.ocarina/backups/<date-time>/`. A later exporter can generate a second, untouched project and diff the two. Orphan files from a removed actor are not deleted. The viewer's import cache is a separate id, `godot-spike-20`.

The same writer runs from the CLI and from **Ocarina Forge → Reimport from dump** in the Godot editor. Run CLI reimport once after updating Forge to install the updated addon and DLLs in an existing project. After an editor reimport, reload the open map scene to see the rebuilt terrain. Both import every selected map again and write only the outputs whose inputs changed.

**Memory.** An import holds one map at a time, with all its models, and lets go of it before the next. Three things keep that small, and matter if the importer is changed:

- An animation key never changes. The tracks of every model that uses a clip file share the keys as read (`RawKeys`), and keys compensated for one skeleton (`ImportedBoneTrack.Keys`) are worked out when the model is written, not kept. Read `Keys` once and hold the list, since every read works it out again.
- `ImportedModel.Settle` lets go of the meshes from before binding and of the shapes of detail levels 2 and up, which nothing draws. A settled model cannot be bound to more clips.
- `ProjectEmitter` collects after each map.

Measured 2026-12-22 on Windows with the CLI `reimport`, writing Dodongo's Cavern, Market (child) and Zora's Fountain (child) from nothing, one run each: peak private memory 19.5 GB before and 7.4 GB after, and Godot ran for 321 seconds before and 265 after (the computer has 32 GB, and the larger run did not all stay in memory). The same files came out, apart from the random `unique_id` Godot gives each node of a scene.

A build from the desktop builder, or `new --map` on an existing project, is quicker. It hashes the files recorded in the manifest and does not import a map or model whose files are unchanged and whose outputs are all present. In one run on a Windows project with eight maps, adding one boss arena took 88 seconds and a build with nothing to add took 11; before this, adding one map took about 13 minutes. A file added to the dump that the earlier import did not read is only noticed by a reimport.

When Forge changes how skeletons, skin, or clips are written, a build also imports again the models the project holds from before the change: those with clips, those with a mesh left off the skeleton, and those with unevenly scaled bones. The maps that place them are not rewritten, and the model scenes it replaces are copied to `.ocarina/backups/` first. The first build after such an update takes longer for this.

## Converted

- BFRES meshes, LODs 0 and 1, normals, source UVs, and the bind-pose bake the viewer already does. Forge regenerates cached models that have UVs for this correction and reuses texture resources whose inputs are current.
- `Skeleton3D` from FSKL: name, parent, local translation, quaternion (Euler flag `0x1000` is converted first), scale. The synthetic tree has no FSKL, so its scene has an empty skeleton. A model that has one gets a bone per dictionary entry.
- FSKA clips for that skeleton's `AnimationPlayer`, in `animations.res` beside the scene. The scene does not name that file, so a map opens without reading the clips of every model in it. Forge attaches them, as the library `""`, when a model's own scene is the open tab (`GameClips`), for the walk preview, for **Save the model for Blender** and for `check`. Saving the scene does not write them into it (`clips_keeper.gd` takes them off while the editor writes). An actor inside a map has no clips in the Animation panel, and a script of your own loads the library itself. The first build with this Forge takes the reference out of the scenes a project already has, and imports nothing again (`ModelClips.Detach`). Each clip is an animation named from the file: `Skeleton:<bone>` tracks for position, rotation, and scale, at 60 frames a second (`ActorAnimations.Fps`; measured in a game run, 2026-12-19). Loop follows flags bit 2. Euler clips are converted to a quaternion before the key is written. A model with skin weights gets a `Skin` from the rest pose, and the weighted meshes are children of the skeleton. Smooth vertices stay in model space. Skin 0 and skin 1 are bone-local and are baked into model space when the bone has a rigid-matrix index. Vertex bone indices are read through the matrix palette, which each shape's bone table confirms. A clip that has no track for a bone shows it at rest. Bone flag `0x800000` is folded into the rest locals and the clip keys. The synthetic tree has no FSKA, so its library stays empty and the check still says `check curves not imported`. A file that has clips prints `check clips N`, and the scene metadata says the 30 fps rate was not measured.
- `StandardMaterial3D` for opaque, alpha, and scissor materials. Water is one shared unshaded material. Missing albedo uses the same flat colours as the viewer. Godot reads every albedo picture as sRGB by itself, so nothing else is set: `albedo_texture_force_srgb`, which Forge set until 2026-12-22, converts it a second time (measured in Godot 4.7.2: 0.50 showed as 0.21 and 0.30 as 0.07, with RGBA8, BC1, and BC7), and dark colours came out black. The first build after that takes the setting out of a project's older generated materials (`MaterialColours`, `coloursCorrected` in the manifest) and leaves the rest of them as they are.
- Textures as `ImageTexture` resources whose image is the compressed blocks (BC7, BC1, BC3, BC4, BC5, RGBA8). A BC1 picture with see-through pixels is stored as BC3. ASTC is transcoded to BC7 the same way as the viewer (long edge 1024) because desktop AMD does not sample ASTC. `Image.Compress` needs the Godot editor binary, including `--headless`.
- Terrain as a mesh plus the viewer's blend shader (chosen layer, other layer, blend weight). Each MaterialAlb layer is decompressed to RGBA8, resized to one shared size (long edge at most 1024), and written as `maps/<age>/HyruleField/layer_N.png`. The terrain node is a tool script that builds the `Texture2DArray` from those PNGs when the scene enters the tree, in the editor and at play. `ResourceSaver` does not keep the array's images: a saved array reloads with `img.is_null()`, and the editor draws the magenta checker. No `.mate` means the flat earth colour, which is what the synthetic field does.
- Hyrule Field's Child or Adult baked ground is generated as `maps/<age>/HyruleField/ground_height.res`, a 4001 × 4001 Godot `Image` in `FORMAT_RF`. Each red value is a world Y height in metres. Pixel (0, 0) is world (−2000, −2000) in XZ. Columns follow +X and rows follow +Z. NaN marks uncovered samples. The map root's `ocarina_ground_height` metadata holds the resource path. For example, `ground.get_pixel(1933, 2520).r` reads world (−67, 520). The generator also uses these samples to rebuild the visible `terrain.res` and its occluder, retaining terrain painting and existing visual tile coverage. Uncovered points on the existing visual tiles keep their TerrainArc elevations.
- Hyrule Field's native navigation lives under **Navigation** in the scene. Each `NavigationRegion3D` references a `NavigationMesh` in `maps/<age>/HyruleField/navigation/`. The **SeamLinks** children connect the game-authored crossings. `Terrain` remains the visual mesh and shares the same world axes and units. In the 3D editor toolbar, use **View → Gizmos** and set **NavigationRegion3D** and **NavigationLink3D** to the closed-eye state to hide the viewport overlays. A new map starts with **Navigation** and **TerrainOccluder** hidden, since the editor draws lines for them over the whole map; the eye beside each shows it. A build that writes a map again keeps what is hidden and shown among the parts under the map's root (`HiddenNodes`). A hidden occluder does not cull, so the terrain's script shows it at play. **Debug → Visible Navigation** controls the overlay in the running game. The generated project uses a finer navigation edge merge grid to retain the imported polygons' small edges.
- The editor preview light rig: directional colour `(1, 0.949, 0.839)` energy 2.6 from `(18, 36, 14)`, ambient `(0.557, 0.627, 0.565)` energy 0.55, ACES exposure 1.05, shadows off. Behind the map is a plain sky (`MapSky`), Forge's own and not the game's, which metal reflects. The ambient light does not come from it, so other surfaces keep their colours but for a faint sheen. Every map has it, those indoors too. A build adds it once to maps from before 2026-12-22 whose environment is still as Forge wrote it; to be without it, set the background of the map's **WorldEnvironment** to a colour. The viewer has no sky.
- Texture search, helper hiding, and plant name suffixes from the viewer, plus the shorter-stem bundle search, the letter suffix, and the flat-slab hide described in [formats.md](formats.md). The load summary adds `load omitted` and the benchmark JSON adds `shapesOmitted` (and, on the viewer, `omitted` with the shape names).

## Not converted

- **Material, visibility, and shape animation.** FSKA bone curves are read. `FMAA` / `FSHU`, bone visibility, and shape curves are not. The 30 fps playback rate is a guess. Cubic curves are sampled, then Godot interpolates those samples linearly. The viewer still bakes poses and does not play the clips.
- Models stored as `.bfres.mc` ([five in the dump](formats.md#bone-indices-and-the-shapes-bone-table)).
- Actor behaviour, exported properties, AI, and events.
- Audio.
- Gameplay collision bodies and Phive collision for placed objects. The height map is saved as data for terrain tools and queries.
- Normals, emission, and wetness, and the roughness of what is not metal. Metal on blended materials. Tints, blended pictures, and dirt are drawn for the shader formulas that are understood ([Tints](formats.md#bfres-materials-version-10)), and not for the others.
- FSHP flag `0x10`, external GPU buffers, `.bfres.mc`.
- Mod export of edited meshes, materials, or terrain. A mod's `romfs/` gets the files put in `mod/romfs/` and Forge's [copies of data, message, map, and collision files](#changes-a-patch-cannot-say); Forge writes no model, texture, event flow, or terrain files.

## Commands

`./build.sh` and `build.ps1` restore, build, and test. `./build.sh --dump <dump> --out <project>` and `build.ps1 -Dump <dump> -Out <project>` generate. The dump is the folder that contains `romfs/`, or the `romfs` folder itself. `GODOT_BIN` or `--godot` / `-Godot` selects the editor. Details and the download links the script prints are in [README.md](../README.md).

Godot is **4.7.2 stable .NET**. The Windows editor is typically `Godot_v4.7.2-stable_mono_win64.exe`. Set `GODOT` or pass `--godot`. The first generate transcodes ASTC albedos and MaterialAlb and walks texture archives. The second generate skips outputs whose sources have not changed.

Linux, from the repo:

```bash
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
export GODOT=/path/to/Godot_v4.7.2-stable_mono_linux.x86_64
dotnet test godot/Forge.Import.Tests/Forge.Import.Tests.csproj
dotnet test godot/Forge.Project.Tests/Forge.Project.Tests.csproj
dotnet run --project godot/Forge.Cli -- new /path/to/dump /path/to/hyrule-field-godot --godot "$GODOT"
"$GODOT" --path /path/to/hyrule-field-godot -- --benchmark --benchmark-out field-loop-160m.json
```

Windows PowerShell, from the repo. `reimport` writes into the project folder that already exists. The importer id `godot-project-7` makes the first reimport rewrite every generated output. Replaced scenes and materials are copied to `.ocarina/backups/`, but edits other than placed prefabs are not merged into the new files. Use `new` with a fresh directory to leave an edited project as it is. The viewer ignores caches from earlier importer versions. `skin-check` reads the dump and does not write the project. It exits 0 even when a model is flagged, so the report is the output.

```powershell
$env:GODOT = "C:\Godot\Godot_v4.7.2-stable_mono_win64.exe"
dotnet test godot\Forge.Import.Tests\Forge.Import.Tests.csproj
dotnet test godot\Forge.Project.Tests\Forge.Project.Tests.csproj
dotnet run --project godot\Forge.Cli -- skin-check D:\dump
dotnet run --project godot\Forge.Cli -- skin-check D:\dump --prefix Player
dotnet run --project godot\Forge.Cli -- reimport D:\hyrule-field-godot --godot $env:GODOT
& $env:GODOT --path D:\hyrule-field-godot -- --benchmark --benchmark-out field-loop-160m.json
dotnet build godot\viewer\OcarinaForge.Viewer.csproj
& $env:GODOT --path godot\viewer -- --dump "D:\dump" --benchmark --benchmark-out field-loop-160m.json
```

Open `D:\hyrule-field-godot` in the Godot editor to fly the field, or open `scenes/benchmark.tscn`. The terrain node rebuilds the texture array when the scene opens. An animal scene's Animation panel lists the FSKA clips on its `AnimationPlayer`. The dock button **Reimport from dump** runs the same generate. `ocarina-forge-godot reimport <projectDir>` does that from the shell. `ocarina-forge-godot check <projectDir>` loads the map and the first model and prints bone count. A model with clips prints `check clips N`. The viewer's load block adds `shapesOmitted` and `omitted` (the gyaml, shape, and material of each hidden slab or proxy). `texturesMissing` is the count still unresolved after the shorter-stem search.

Another banc:

```powershell
dotnet run --project godot\Forge.Cli -- new D:\dump D:\kokiri-godot --banc Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs
```

When the dump contains both Child and Adult bancs for the selected map, Forge generates both scenes. The viewer opens the age selected by `--banc`. Bancs without an age generate under `maps/shared/`. Each age keeps its own terrain, navigation, and actor placements. In Hyrule Field, expand **Actors** to see named areas with a **Shared** scene instance wherever both ages have placements in common. Open the corresponding `.scn` under `maps/shared/HyruleField/actors/` to edit those common placements.

Reimport creates the age-specific paths alongside any legacy `maps/HyruleField.tscn`. Update custom scenes that reference the old map path to use the intended age. The generator refreshes generated actor subscenes from the dump when their inputs change.

Water surfaces without a resolved albedo texture use the project's existing `materials/water.tres`. So does one whose only picture is a mask or a height map (`_Gn3`, `_Hgt`), such as the high waterfall of Zora's River, whose foam masks were drawn as red. A part without any colour picture that has one of the shared water pictures (`CmnTex_Map_WaterFall…`, `Water_…`) is water too: the foam sheets over and under a small fall, which were cream-coloured planes. Water with an authored albedo uses its own material.

Do not commit the generated project. Its `.gitignore` ignores `models/`, `textures/`, `materials/`, `maps/`, and `.ocarina/`. Those files are decoded from the dump.
