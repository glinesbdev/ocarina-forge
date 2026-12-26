# Opening and adding maps

## Open a map

**Maps** in the **Game Library** dock lists the project's maps by age (child, adult, shared).
Double-click one, or choose it and **Open map**.
The search box at the top narrows the list, and the lists of maps to add.

1. The map's files are first read on Godot's loading threads, many at once, and the editor can be used meanwhile.
   The dock counts the files as they are read.
   Its bar moves while the files are being listed, then shows how many of them are read; for Hyrule Field listing takes most of the read.
2. Then the editor opens the map.
   It waits for that last part, as it does for any scene.
3. A map that is already open is only switched to.

One map is opened at a time: asking for another meanwhile says so, and switching to a map that is open works.
If you open the map being read from the file list, the read stops there.
**Open the usual way** stops reading ahead and opens the map as the file list does, keeping what was read by then.
A read that fails also ends in the usual opening, with a message in the dock.
While a map is being opened, **Reimport from dump** and **Export Longshot Mod…** wait their turn.
Closing the editor or switching the addon off during a read waits for the files on their way and opens nothing.
The addon does the same when the scripts are rebuilt.

**The FileSystem dock and the editor's start open maps this way too.**
A double-click or Enter on a map scene (`res://maps/<age>/<map>.tscn`), or on a scene that is part of a map (`res://maps/<age>/<map>/Actors.scn`), in the FileSystem dock opens it as **Open map** does; other scenes and files open as before.
Maps left open when the editor closed are reopened the same way at its next start, one after another once the editor is up, and then the scene that was current is shown again; the editor reopens its other scenes itself, first, so maps end up as the last tabs.
**Open Scene**, Quick Open and Open Recent in the Scene menu still read one file after another.
A headless Godot, such as the command-line build and export, always reads that way: threaded reading there printed rendering errors in some runs.

How, since Godot 4.7.2 offers a plugin no hook before it loads a scene (the FileSystem dock calls the editor's loader directly on a double-click or Enter, and the Scene menu does the same):

- **The FileSystem dock:** a plugin's `_input` sees an event before the dock does.
  `OcarinaPlugin._Input` takes a left double-click over a map row of the dock's tree or file list, or `ui_accept` while the tree or list has the keyboard and one map is chosen, marks it handled so the dock never gets it, and hands the scene to the map list (`MapOpenDock.OpenScene`).
  Checked headless: without the plugin's `_input`, the editor itself opened the map (`MapAddDockTests`).
  A modal dialog in front takes all input, the editor's own included.
- **The editor's start:** the editor saves its layout to `.godot/editor/editor_layout.cfg`, with the open scenes under `EditorNode`, `open_scenes` and `current_scene`, and calls each plugin's `_get_window_layout` after writing them, with the same file (checked by a probe plugin, 2026-12-16).
  `OcarinaPlugin._GetWindowLayout` moves the maps from `open_scenes` to its own section, `[OcarinaForge]` `open_maps`, and keeps `current_scene` there (the editor's becomes its first other scene).
  At the next start the editor reopens the rest, then calls `_set_window_layout`, from which `MapOpenDock.OpenInTurn` opens the maps one by one, reading ahead, and then shows the one that was current.
  Maps still waiting when the editor closes again, the one being read included, stay on the list.
  With no map open, the section is removed.
  A headless editor leaves the layout alone.
  Not checked in a windowed editor by a test.

### How it reads, and why

`ReadAhead` (in `Forge.Project`) lists what the map needs on a thread of its own with `ResourceLoader.get_dependencies`.
Each file gets its own `load_threaded_request`, without sub-threads, **only once everything it needs has been read**, with at most 512 requests at a time.
The dock takes each file as it is read, holds them until the editor shows the map, and then lets them go.

Both halves of that rule come from Godot 4.7.2 on Windows.
Keep them if this is changed:

- **No sub-threads.**
  One request for the map's scene with `use_sub_threads` is less code and was a little quicker, but what it reads is never freed.
  After Hyrule Field was opened that way and closed again, the editor still held 3,010 MB (7,600 resources) against 1,169 MB (34) after the usual opening, and warned at exit that thousands of objects had leaked.
  A script that read a map the same way and let it go left the same behind.
- **No loading thread waiting for another file.**
  With every file requested at once, the editor hung for good when its file list opened the map that was being read (once in the editor, once in a script).
  Reading on threads of our own, which also wait for one another, hung the same way in a script.
  Requesting a file only after its dependencies are read did not hang in the editor or in eight script runs that loaded a map on the main thread meanwhile.
  Why Godot hangs was not traced into the engine.

**Triangles to click on.**
The editor's 3D view asks every mesh it shows for its triangles, to test clicks against (`mesh_instance_3d_gizmo_plugin.cpp`), all in the map's first frame: 4.0 s for Market's 2,202 meshes (3.8 million triangles).
A mesh keeps them once made (`Mesh::generate_triangle_mesh`), so `mesh_triangles.gd` makes them on worker threads as the meshes are read, and the map opens when they are done.
Two things to keep if this is changed.
A mesh reads its data from the rendering server, which answers another thread only when the editor's thread lets it, so that thread must call `RenderingServer.force_sync` while it waits: a plain wait never ended.
And it is not C#, where each mesh would get an object that keeps it in memory.
A mesh another open scene already uses is left alone.

### Measured

On 2026-12-01, Godot 4.7.2 .NET on Windows (Ryzen 9 5900X, 31.9 GB, Radeon RX 7800 XT, NVMe, warm file cache), on a copy of a project with child Hyrule Field, Hyrule Castle, and Forest Temple.
Two runs of each, each in a new editor with no scene reopened, V-Sync and the editor's idle sleep off.
**File list** is the editor's own opening, **dock** this list's.

| Map | Until the editor's opening returns: file list, dock | Until the map's first frame: file list, dock | Peak private memory (MB): file list, dock |
| --- | --- | --- | --- |
| Hyrule Field | 11.2 and 11.8 s, 5.6 and 5.7 s | 16.0 and 16.9 s, 10.7 and 10.8 s | 6,950 and 7,216, 7,296 and 7,463 |
| Hyrule Castle | 8.7 and 8.7 s, 5.1 and 5.1 s | 10.7 and 10.8 s, 7.1 and 7.1 s | 5,261 and 5,380, 5,499 and 5,520 |
| Forest Temple | 3.9 and 3.9 s, 1.9 and 1.9 s | 6.2 and 6.3 s, 4.2 and 4.2 s | 3,777 and 3,802, 4,010 and 4,055 |

- The dock's times include its read: 4.3 s of Field's, 4.7 s of the Castle's, 1.5 s of the Temple's.
  The longest frame while reading was 25 to 42 ms.
- The drawing after the opening returns, about 5 s for Field, is the same either way.
  (Since 2026-12-22 the dock makes the triangles to click on beforehand, below.)
- On 2026-12-22, on a copy of a project with child Hyrule Field, Kokiri Forest, and Market, editor start with one map to reopen, two runs each: with the triangles made beforehand, the freeze after Market was shown was 0.9 s or less against 4.2 s, and Market settled 2 s sooner in the pair where both settled at once.
  A start that reopened `HyruleField/Actors.scn` showed it after 16.3 s, against 36.0 s when the editor reopened it itself.
  Most of what is left of Market's read is its actors' animation clips.
- The same nodes, meshes, surfaces, and vertices came out.
  Godot's own memory count was the same afterwards, within 15 MB.
- Field, one run each with the editor's default frame pacing: returns at 12.4 s and 5.8 s, first frame at 18.0 s and 11.3 s.
  In one run with 100 ms set between frames, as an editor without focus has them by default, the dock's opening returned at 5.9 s.
- After one open and close of Field, Godot's memory count was back to the usual (1,180 MB against 1,169 MB), but the process held more private memory: 4,740 MB against 3,649 MB in one pair of runs, 4,965 MB against 4,250 MB in another.
- Opening and closing Field four times in one editor ended at 5,654 MB of private memory from the file list and 5,634 MB from the dock, so that difference did not add up.
  Both grew from one round to the next.
- Neither a Linux machine nor another GPU was tried.

## Add maps in the editor

Under the map list, open **Add maps**: it adds maps to the project you have open, without the Forge Builder.

1. Opening it reads the dump the project was made from (`dump` in `.ocarina/project.json`; for a game taken from a `.nup`, the folder it was extracted into) and lists the maps the project does not hold, by name and age.
   The search box at the top of the dock narrows the list.
   Select one or more.
2. Under the list, a note says what adding them would do.
   Adding the other age of a map the project holds writes that map again, because the two ages share actor scenes.
   The note names those maps and **Replace existing scenes** must be ticked before **Add maps** works, as in the builder.
   Before them it names the maps you have changed since Forge wrote them, unsaved changes in open scenes included (see [Your changes to a map](layout-and-conversion.md#your-changes-to-a-map)).
   The editor saves its open scenes first, copies of every scene that is replaced go to `.ocarina/backups/<date-time>/`, and a replaced scene that is open is reloaded.
   Placed prefabs are carried over (see [Prefabs](prefabs.md#prefabs)).
   Actors you moved, added or changed are not carried over, nor are your other edits: copy them across from the backup.
   `maps/` is in the project's `.gitignore`, so your map edits are not in a git repository of the project.
3. **Add maps** imports them, one to four minutes for each map, and you can go on working meanwhile.
   A bar, the text under it and a clock show what it is doing, such as "Kakariko Village (child): converting texture 40 of 310.".
   **Cancel** stops at once, also in the middle of a map, and puts the project back as it was.
   What you save yourself meanwhile, such as a script, a flag or an export option, stays.
   Leave an open map alone that is written again; the text names it.
4. When it ends, the new files are scanned, the maps leave the list, and the map list above shows them.
   The first one is opened the way **Open map** opens one, unless you have another scene open by then or have changed something you have not saved.
   The editor still stops for 2 to 6 seconds while it takes over the files and opens a large map, and the text says so before.
   A map that was written again and is open is loaded anew before that.
   With unsaved changes of yours it is left as it is, and the text says so.

While it runs, **Reimport from dump**, **Export Longshot Mod…**, importing the game text or the event flows, and placing a model the project does not hold yet wait for it.
Building the project's scripts stops it and puts the project back, as Godot then loads Forge anew.

### What it does underneath

It is the builder's import, not a copy of it.
`MapAdding` (`Forge.Project`, no Godot types) reads the project and its dump, lists the maps not held, and uses `ProjectUpdate.Plan`, the builder's own plan, to say what is added and what is written again.
**Add maps** puts the held banks and the new ones in `selectedBancs` of `.ocarina/project.json`, which is exactly what the builder's **Add maps** does.
`ImportRun` then starts a second Godot without a window on the same project with `--generate --steps=<process ID>`, as the builder does, and follows it from the editor's frames without ever waiting for it.
**New map** and **Reimport from dump** run the same way (`ProjectImport`, one at a time).
The second Godot says where it is on lines of its output (`ImportStep`), runs at a lower priority than the editor, and ends when the editor does, also when that crashes.
A map or model the files of which are unchanged is skipped as before, so held maps are only compared, not imported again (`Reuse`); the new map reuses the models and textures the project already holds.

Undo is the builder's `RunJournal`, started with `inEditor: true`.
Everything the import writes goes through it, so a **Cancel**, or an error in the middle, removes the files the import added and puts back those it replaced, including `.ocarina/project.json` and the manifest.
Unlike a builder build, a journal started in the editor leaves Godot's own cache under `.godot/` alone on rollback: the open editor writes there itself, and removing what it added would break it.
You go on working in the editor meanwhile, so only what is written inside a `RunJournal.Step` is undone: the whole of the second Godot, and in the editor only the code that puts the maps in the request.
An error in the middle puts the project back too, where a failed builder build keeps what it finished; pressing **Add maps** again starts over.
Closing the editor during an import does the same, and waits for it.
After a crash of the editor the next start does it, and says so (`RunJournal.Unfinished`).

### What cannot be done from inside the editor

- **It cannot update the addon.**
  The importer that runs is the one compiled into the open project (`addons/ocarina_forge/lib/*.dll`, built by `dotnet build`).
  A project made by a Forge from before this feature has no **Add maps** control and has to be refreshed once by a builder (**Rebuild project**, or the CLI `reimport`).
  Newer importer code, a new importer version, or a changed template cannot be loaded into a running editor either: Godot holds the assembly, and compiling it is the builder's `dotnet build`.
  If an older Forge wrote maps of the project (another importer version, or an older version of the map writer), they are written again, which the dock treats like the other age: it asks for **Replace existing scenes**.
- **A refresh is built again, and a build in the editor can unload Forge.**
  A refresh copies only the add-on files and libraries whose contents changed, and dates them now (`ProjectScaffold.CopyIfChanged`): a copy that kept its source's older date was taken by MSBuild for one it had built, so Godot kept running the old add-on.
  Godot's **Build** unloads the project's code (Forge's libraries with it) before it loads the new build; System.Text.Json's cache of the types it serialized held them, the unload failed and the editor was half working until restarted.
  Each plugin registers `AssemblyUnload` as it starts, which clears that cache when the unload begins (`AssemblyUnloadTests` checks a collectible load context is collected with it and kept without it).
  Not yet checked in a running editor.
- **It cannot make the project or take a `.nup` apart.**
  Creating a project (scaffolding, the first build), and Longshot's `extract-romfs` of a `.nup` to a `romfs` folder, stay in the builder.
  The dump the project was made from has to be there; a missing dump is said in the dock.
- **It cannot add maps from another dump**, or take a game map out.
  As in the builder, the game's maps cannot be removed; a new map can ([Deleting a new map](new-maps.md#new-maps)).
- **Godot's cache is not rebuilt for you.**
  New files are scanned (so the FileSystem dock and the map list show them).
  Under `.godot/` Forge only adds lines to the editor's list of files ([Scanning files](#scanning-files)).
  A file something else holds open is not undone, and the dock says how many.
- **No game run.**
  Nothing here starts the game.
  This was checked in a headless Godot editor with a synthetic dump (see `MapAddDockTests`) and with real maps; a map added this way was not played.

### Measured

In a headless editor on a project with three maps, 2026-12-25, with the frames of the editor counted while a map was added:

| | Time | Longest stop of the editor |
| --- | --- | --- |
| Graveyard (child), on the editor's own thread as before | 1:42 | 92 s |
| Graveyard (child) | 1:25 | 2.7 s, as the map opened |
| Kakariko Village (child) | 2:12 | 4.1 s, as the map opened |
| Market (child) | 4:06 | 2.2 s, as the new files were taken over |
| Kakariko Village (adult), the child's map open and written again | 2:09 | 6.2 s, as both were loaded |
| **Cancel** in the middle of a map | 0.4 to 1.1 s | under 0.2 s |

Before, **Cancel** waited for the map to end: 165 s for Kakariko Village.
The files written are the same either way, but for the IDs Godot makes up.

## Scanning files

The editor keeps a line for each file in `.godot/editor/filesystem_cache10`: type, uid, time, and the files it needs.
On opening (**Scanning Files** in the FileSystem dock) it trusts a line whose time is the file's, and otherwise opens the file four times over, on one low-priority thread.
It then reads every new scene once more for its groups.
After a build every generated file is new to it.

`EditorScanCache` (`Forge.Project`) writes those lines when the builder, `new`, `reimport`, **Add maps**, or **Reimport from dump** finishes.
It reads each file on disk, in parallel, and describes only what is as Forge writes it: `.tscn`, `.tres`, and `.res` files in the manifest.
Anything else, such as a file the editor has saved, a scene with groups, or a binary scene, gets no line and the editor reads it as before.
Lines for other files are kept.
The format is that of Godot 4.7.2's `EditorFileSystem`; a version whose cache has another name ignores it.
A project without a list also gets an empty `.godot/scene_groups_cache.cfg`, without which the editor reads every scene.

Measured on 2026-12-22 with Godot 4.7.2 .NET on Windows, on a copy of a project of about 20,300 files, as a whole headless editor run (`--headless --import`):

| Editor's list | Seconds |
| --- | --- |
| None, as a build used to leave it | 240, 122 |
| Written by Forge (2 s more in the build) | 25, 23 |
| Written by the editor's last run | 21, 17, 18 |

The runs differ in how warm the file cache was.
The list the editor saved after reading Forge's was byte for byte the one it saves after reading every file.
The dock in an open editor window was not timed.
A file changed after the build, by hand or by another program, is read by the editor as always.
