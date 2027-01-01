# Export a Longshot placement mod

1. Open an age-specific map or one of its actor subscenes in the Godot editor.
2. Move, rotate, or scale an imported actor instance.
   Edit the shared area scene to change a common placement in both ages.
   For an age-only override, edit the instance in that age's scene with **Editable Children**.
   On scenes imported before this exporter was added, preserve the actor name so Forge can recover its original hash.
3. Open **Project > Export...**, or press **Export...** in the **OcarinaForge** dock, and choose the preset **Longshot Mod**.
   Its options are the mod's ID, such as `local/my-field-edits`, and [the others](#the-longshot-mod-preset).
4. Press **Export Project...**, go into Longshot's `mods` folder and press **Save**, with the file name as it is.
   Builds from the `mod-api` branch read only the profile's `mods` folder, beside its `profile.json`.
   Older builds read the game folder's.
   The dialog starts in the folder last exported to, else in the game folder's.
   Forge writes the mod to `mods/<name>/` for a current build, or `mods/<owner>/<name>/` in an older build's game folder.
   A current profile can list a mod added by hand only as `mods/<name>`, so an earlier export two folders deep is moved there.
   In `mod-api` `816d23549` the in-game Mods tab does not save the switch for a mod that `profile.json` does not list yet (see [the format notes](../formats/longshot-patches-and-manifest.md#switching-a-mod-on)); switch a new mod on from the launcher.
   On Windows, **Restart now** there makes the builder build the game again before it starts it, which can take minutes with a builder made from source.

After that, the button beside Godot's play buttons (**Export the mod again**) exports with the same preset to the same place, without a window, and says where the mod went and how many of its files it wrote.
It never starts the game.
When something has to be set first, it opens the export window and says what.

## The Longshot Mod preset

Used by the owner on 2026-12-27, the window and the button, and what they exported was played (Longshot nightly-1947).

| Option | What it is |
| --- | --- |
| **Mod > Id** | `owner/name`. The mod's folder has the name |
| **Mod > Name** | What Longshot shows. When it is empty, the name in the ID |
| **Mod > Version** | Three whole numbers, such as `0.1.0` |
| **Maps > Remove Deleted Actors** | See [Remove actors](#remove-actors) |
| **Maps > Move Baked Collision**, **Copy Baked Collision** | See [Baked collision](#remove-actors) |
| **Maps > Use Game Files Where Patches Cannot** | See [Changes a patch cannot say](#changes-a-patch-cannot-say) |
| **Maps > Share New Maps** | See [Share new maps](new-maps.md#new-maps) |
| **Longshot > Mods Folder** | Where the mod goes, on this computer only |

- With a [`mod/mod.toml` of your own](mod-files-and-data-edits.md#your-own-manifest-and-content-module), its `id`, name and version are the mod's.
  The three options are not used then, and a yellow mark beside each says so.
- The red text at the bottom of the window says what stops an export: an ID, a name or a version Longshot does not take, or a dump that is not where the project has it.
- The export window shows the export's notes when it is done, what is not in the mod first.
  They are in the Output panel too.
- **Export PCK/ZIP...** and the sections Resources, Patching, Features, Encryption and Scripts are for games made with Godot.
  They are hidden for this preset, and whatever they hold changes nothing in the mod.
- A project can have more than one Longshot Mod preset.
  Without a preset named, Forge's own commands use the first one.

**Where the values are.**
The preset is in `export_presets.cfg`, which has the say over them.
A project without such a preset is exported with what `.ocarina/project.json` has, as before.
Every export from the editor writes its options there too, so that an older Forge goes on with the same.

**The mods folder is not in the preset.**
`export_presets.cfg` goes with a project you give to somebody else, and the folder is a path on your computer.
So Godot keeps it in `.godot/export_credentials.cfg`, and the preset's own export path stays `mod.toml`, which means "in the Mods Folder".
A path inside the project, such as `out/my-mod.lsmod`, is the same everywhere and stays in the preset.
The folder is also in `.ocarina/project.json`, where Forge has always kept it, beside the path of your dump.
You can choose the `mods` folder, a mod in it, or the profile folder it is in.
Any other folder is refused, and nothing is written there.

**A project from before** gets the preset the first time it is opened, with the options it was exported with.
That happens once: a preset you delete is not made again (`.ocarina/export-preset` says that it was made).
Add one with **Add... > Longshot Mod**.
Your other presets stay as they are.

**If the preset is gone:** Godot writes only the presets whose platform it knows.
When a preset is changed while Forge's plugin is off, or its scripts are not built, Godot leaves the Longshot Mod preset out of the file.
A new one starts with the options of the last export, but not its ID, name and version.

**After Build** with Godot open, the export goes on working (tested with one build).
Other parts of Forge do not all come back, and after a second build Godot asks for a restart.

**Earlier exports under another ID.**
Without an ID given, a mod with its own `mod/mod.toml` is now exported under the `id` in it, not one made of the project's folder.
Its folder in `mods` can have another name than before.
The export names the earlier folder, for you to delete: Longshot takes only one of two mods with the same ID.
Forge makes the numbers of some things it adds, such as exits and prefab groups, from the ID, so a save from before can take them for new ones (not checked in the game).

## Where the mod goes

The folder you choose decides the manifest.
A game folder's `mods` (one beside `romfs/` or the game's program) gets `mod.json`, which is all that builds from before profiles read.
A profile's `mods`, or any other folder named `mods`, gets `mod.toml`, which is all that current builds read.

**The game must read typed patches.**
A `mod.toml` mod's changes are typed patches, tried in the game only on a `mod-api` build.
Longshot Launcher's `nightly-939-cb0a2763` took neither of two such mods from a profile: the game ran as if without mods (see [the format notes](../formats/longshot-patches-and-manifest.md#a-nightly-build-that-did-not-apply-typed-patches)).
A profile can be played by either, so start it with the build the mod is for.

Export saves open scenes and compares the generated maps with the original dump.
It reads each map with an empty node standing in for every model, and loads a model only when the map adds or changes something inside an instance of it, so meshes and textures are not read.
Longshot addresses each changed placement by its original bank and 64-bit hash.
The mod folder holds the manifest, the patch files, an empty `romfs/`, and `.ocarina-forge.json`, which lists the patches Forge wrote.
A later export writes only the files that are new or changed, removes the ones no longer needed, and leaves every other file alone, its time with it.
It says how many: "3 of 226 files were new or changed", or that nothing changed.
It still goes through the whole project each time, as a change in one place can change a file made for another; it only writes what comes out differently.
The first export after opening the project takes longest, as Forge keeps what it found out about the game and about unchanged texts for the next ones.
A file that something else changed or deleted since is put right.
A `.lsmod` package is one file, so it is always written whole.
It keeps an existing manifest and other files you added.
Where an earlier export left a `mod.json` and the folder now takes `mod.toml`, the export writes the same fields as `mod.toml` and renames the old file to `mod.json.bak`.
Forge refuses a non-empty mod folder that has no `.ocarina-forge.json`; move or delete it first.
When there is no change to put in a mod, Forge writes nothing and leaves an earlier export as it is.
Export reports ambiguous identities, deleted actors, and transforms it cannot represent.
To add a copy of an imported actor, duplicate its instance, keep the original name, and use a distinct name for the copy.
The copy gets a separate placement ID and the original's [parameters](actor-parameters-links-rails.md#actor-parameters).
A new instance of a generated or [asset library](assets-and-props.md#asset-library) model, one with no placement identity, is added the same way.

To bring an actor from another map, copy its instance from that map and paste it into the destination map, either under **Actors** or at the map root.
Keep its placement metadata.
Forge finds the original in the banks of the project's generated maps and adds it to the destination's static or dynamic bank, matching the original's kind.
A copy bound for a static bank goes to the dynamic one when it gets no row in the map's baked collision, that is, when **Copy baked collision** is off or cannot copy it, since the game draws a static piece through its row.
A map author's notes (KeroJester's, §86) also say one static placement without a row hides the whole static layer; the game did not show that (a blank Market drew its static Well room beside 186 such placements, 2026-12-16; see [formats](../formats/new-maps.md#new-maps)).
One linked or grouped with the static bank's placements stays, since both ends of a link are in one file, and the export names it if the game's own always have a row in the baked collision, since without one it may not show or be solid there (step switches are not named: a mod's own were stood on and pressed without a row, 2026-12-31).
The same applies to a copy between the child and adult versions of a map.
The copy keeps the original's parameters (`Dynamic`).
The game's links and rails are not copied, and baked collision only with **Copy baked collision** on; the export warns about what an addition goes without.
Both maps must be part of the same project.
A model scene dragged straight from `models/` has no placement identity, so it is added as a new actor of that name, in the bank where the project's maps or the dump place it.
Whether a given actor works in its new map depends on the actor; one added enemy has been seen to (see [Asset library](assets-and-props.md#asset-library)).

**New actors that lack what the game's have.**
Whatever way a new placement was added, a prefab's parts among them, the export names two things.
Neither stops the export, and neither shows that the actor will fail ([the counts](../formats/buildings-and-logic-groups.md#sub-modules-and-what-runs-a-boss-room)).

| Warning | When |
| --- | --- |
| May never appear | Its `Dynamic` sets `IsIntendedForEventAppear`, as the game's bosses do, and the mod adds no logic group that holds it. Place it from a [prefab](prefabs.md#prefabs) with its room's group, or set the value to false among its [parameters](actor-parameters-links-rails.md#actor-parameters). A new actor from the asset library has no `Dynamic`, so this one is about copies and prefab parts. |
| Added with no link | The game places the actor more than once and never without a link, and the new one has none, neither the game's through a prefab nor your own [link](actor-parameters-links-rails.md#links-and-rails). Some such actors work all the same: a bare Ganondorf did in the game, where a bare Phantom Ganon did nothing. |

**Named anchors come along.**
A new placement with no link is given the anchors with a placement `Name` (`DestinationAnchor` and other `...Anchor` actors) that every placement of its actor in the game links to, linked to it the same way and placed around it as they are around the game's one: the same distances and height, turned with it.
An event flow finds such an anchor by its name: Fado's (`Npc_Kokiri_Fado_Child`) talk turns the camera to ten `Fado_CameraPan_*` anchors.
Anchors without a name, such as the `AnchorAction1` most characters stand at, are not brought: Malon and others talked in a new map without theirs.
The export lists who was given anchors.
Placed with a [link of your own](actor-parameters-links-rails.md#links-and-rails), or from a prefab with its links, a placement is left as it is.
The anchors alone did not make Fado talk (2026-12-21): see the next paragraph.

**A character whose talk waits on its own map's flag.**
Some characters can be talked to, and targeted by Navi, only while a game flag is set, and only their own map's logic sets it.
Fado is one: each of his attention clients is the game's standard one (`NpcStandard_Talk`, `_LockOn`, `_LockOn_NoAction`, kept in `ResidentCommon.pack`) with one more check, the flag `KokiriForest_Npc_Kokiri_Fado_Child_AttentionFlag`, which a Kokiri Forest logic module sets while the player stands in a 2 m area about his place.
Placed in a new map he was drawn and animated but could neither be talked to nor targeted, while Malon and others beside him could (owner, 2026-12-21).
So when the mod places such a character in a new map, or in a game map where the game never places it, the export points those clients at their standard ones (`changeActor` `components: { AttentionSender: { "ClientList/0": ... } }`), and says so.
This changes **every** one of that character, in its own map too, where the area no longer limits where it can be talked to.
A client that checks a flag is *not* set (Malon's) is left as it is.
A mod that cannot hold Forge's content module leaves this out, and the export names these characters.
Seen in the game (owner, 2026-12-22, nightly-1759): Fado with an own skinned mesh, placed in a new map, was targeted by Navi and talked.

**Scale and rotation that a placement did not have.**
Many placements have no `Scale` or `Rotate`.
Current Longshot cannot add one to a placement by its hash, so for a `mod.toml` mod Forge adds it with a second patch, `<bank>.fields.json`, by the actor's position in the map's list.
A mod higher in Longshot's list that removes actors from the same map would shift that position, and the export warns when it uses one.

The export warns about model changes it cannot include:

- a generated model scene with an added, removed, renamed, moved, or hidden mesh, another model's mesh or material, a mesh built in the editor, or another kind of node;
- a node added inside a placed actor, or a mesh changed there through **Editable Children**;
- a mesh on its own in a map, such as one copied out of a model;
- a placed actor that was made local.

Edits inside mesh, material, and texture files, and to skeleton poses or animations, are not detected.
For [a screen of your own](your-own-screens.md) the export names each thing of Godot's in it that the game will not have.

What is not in the mod, or cannot work in it, comes first in the export window's report: a file that could not be read, a start point or an exit that was left out, an exit that leads nowhere.
All of the export's notes are in the Output panel.

Terrain, baked light and baked collision are outside what the export reads from your scenes; of lights it reads [the lamps](light-and-sky.md#lamps).
Editing a model's mesh or material in Godot does not change the game either: see [files of your mod](mod-files-and-data-edits.md#files-of-your-mod) for what a mod can replace.

Use a Longshot build that supports placement patches.
From a terminal, Godot exports a preset by its name:

```powershell
& $godot --headless --path $project --export-release "Longshot Mod" $output
```

`$output` is the `mods` folder.
Without it, the mod goes in the preset's Mods Folder.
The command fails (its exit code is not 0) when there is no mod to use at the end.
Notes on what is not in the mod do not make it fail.

Forge's own command does the same, and takes other values for one export:

```powershell
& $godot --headless --path $project -- --export-longshot $output --mod-id local/my-field-edits
```

What it is not told is as in the preset.
In a project made by an earlier Forge, always give `--mod-id`: its `Main.cs`, which a refresh of the add-on leaves alone, makes the ID of the project's folder.

A path ending in `.lsmod` writes one package file instead, with a `mod.toml`, for current Longshot.
Longshot's documentation says a package can carry placement patches; the older build checked in [formats.md](../formats/longshot-patches-and-manifest.md#a-nightly-build-that-did-not-apply-typed-patches) did not apply them, and no newer build has been tried.

### Which Longshot the mod needs

Not run in the game yet: `mod check` of nightly-2083 takes such manifests, and what an older Longshot does with them is read in its docs.

The `mod.toml` says which Longshot the mod runs on, by what its files use.
An older one then keeps the mod off and says why; it would otherwise start the mod and leave out what it does not know.

| In the mod | In `mod.toml` |
| --- | --- |
| [An item of your own](your-own-items.md) that is kept with the save | `requires = ["content.patch.flagItem"]`: no release up to v4.3.1 has it |
| Forge's scripts (blocks, conversations, quests, cutscenes, screens, areas, kept flags, pickups), an actor or an object of your own | Longshot v4.3.0 or nightly-1759 |
| A new map, a quest, or another list entry that copies one of the game's | v4.3.0 or nightly-1696 |
| A changed copy of a game model (`alias`) | v4.2.0 or nightly-1668 |
| Changed files as `.lspatch` | v4.2.0 or nightly-1444 |
| A patch file you wrote in `mod/patches`, in a form that Longshot's docs want a feature named for | that feature in `requires` |

The newest of these counts.
For the scripts and your own actors it is the oldest Longshot they were checked with, not the first that would do.
A release is `longshot >= 4.3.0` in `dependencies`, a nightly `minNightly = 1759`, and both are written, as each says nothing of the other.
Where a script asks the running Longshot itself and has another way (the square of an own item, a placed chest that stays open), the manifest does not ask.
A `mod.json` says none of it.
For the reasons see [the format notes](../formats/longshot-patches-and-manifest.md#what-a-manifest-can-ask-of-longshot), and for a `mod.toml` of your own [what is added to it](mod-files-and-data-edits.md#your-own-manifest-and-content-module).

## Remove actors

Deleting an actor from a map leaves it in the game unless you turn on **Remove Deleted Actors** in the preset (from a terminal, a project created by this version also takes `--remove-actors`).
The export then writes a `remove` for each placement that the map's scenes no longer hold, and lists them by actor name.
Check that list: anything you deleted only to see better is removed too.
It warns when a remaining placement links to a removed one, or an AI group of the file names it; what they do without it is not checked.

An actor that was made local, replaced by another model, or moved to another map still counts: only one that is gone everywhere in its map is removed.
Actors the project never showed (no model) are never removed.

**Baked collision.**
Much of a map's collision is baked into the map and not made by the actor, and removing such an actor leaves an invisible wall in its place.
No Longshot patch changes baked collision.
For those actors the export writes no `remove`: it gives the actor a condition (`Presence`) on a new flag that nothing sets, so the game never places it and leaves its collision out too.
This was checked in the game with a banner in the Market.
The export says how many actors it hid.
Giving an actor that has no condition one goes by its position in the map's list, with the same caution about other mods as adding a parameter.
An older build that reads `mod.json` gets a `remove`, and, with [game files](#changes-a-patch-cannot-say) on, a copy of the collision files with that actor's collision moved 10,000 units below the map.
With them off the wall stays.
Neither was tried in the game.

**Moving an actor with baked collision.**
With **Move Baked Collision** on in the [preset](#the-longshot-mod-preset), as it is unless you turn it off (from a terminal `--keep-collision` leaves it off for one export), a moved, turned, or resized actor takes its baked collision along.
The mod carries a patch of each of the map's collision files that holds the actor, `romfs/Phive/StaticCompoundBody/<map>/<file>.lspatch`, and Longshot v4.2.0 or later makes the changed file on the player's PC from their own copy of the game ([how](../formats/longshot-patches-and-manifest.md#a-binary-patch-of-a-game-file-lspatch)).
Seen in the game on 2026-12-27 (Longshot nightly-1947): a moved rock and a copied one in Kokiri Forest stop Link, and nothing does where the moved one was.
Checked outside it, the patches make byte for byte the files earlier exports held whole.
Only the actor's transforms in the file and the boxes of its search tree change ([the layout](../formats/collision.md#static-compound-bakes)).

- The mod holds none of the game's files for this, only what changes in them.
  For a build that reads `mod.json`, which has no such patches, it still holds whole changed files: do not share that one.
- A patch fits one version of the game's file: the one in your dump.
  A player whose game has another keeps the game's collision, and Longshot's log says so.
- Longshot serves one mod's version of such a file, the one lower in its list.
  Two mods that move actors in the same map cannot both keep their collision, and the export warns when another mod beside this one has the file or a patch of it.
- A file in your project's `mod/romfs` at the same path wins over Forge's, and Forge leaves alone a file you put in the exported mod yourself.
  Both are warned about.
- A later export replaces the files Forge wrote and removes the ones no longer needed.
- Only a placement the game already has is moved.
  A duplicate or a new actor gets collision from the option below.
  An actor Forge cannot move whole keeps its collision where it was, with the reason in a warning.
- Moving was checked against the dump (two banners in the Market), and the owner reported on 2026-11-30 that it worked in the game.
  The same changes worked in the game for a Kokiri Forest house with Forge's earlier exporter.

A project made before this option needs a rebuild with the builder, or its addon refreshed, to get it.

**Copied and new actors.**
**Copy Baked Collision** is off unless you turn it on (from a terminal, a project created by this version also takes `--copy-collision`).
It is apart from **Move Baked Collision** because it makes a collision file larger than the game's.
The owner reported on 2026-11-30 that a tree duplicated in Hyrule Castle was solid in the game, and that a house from Hyrule Field added there was solid with its doorway open, both also after leaving the map and coming back.
Other actors have not been tried.

With it on, a duplicate or a copy of an actor that has baked collision gets collision of its own at its place, turn, and size, and so does a new actor from the asset library that the game bakes collision for.
Forge makes no shapes.
It uses one the map file already has, from the actor copied or another placement of the same actor ([how](../formats/collision-edits.md#added-bodies-for-new-placements)), and else brings the shape from the file where the game places the actor, in another map or another part of this one ([how](../formats/collision-edits.md#bringing-a-shape-from-another-maps-file)).
The export says how many got collision and how many had shapes brought, and names each one that needed it and did not, with the reason:

- The shape is of a kind Forge does not bring over: one made of other shapes, or one that shares data with others.
  In a trial of 150 actors into each of three maps, about one in twelve was refused, mostly for this.
- The destination file has nowhere for that kind of collision, or does not describe its data.
- The collision belongs to a group of placements; the actor's placements in this map do not all have the same collision; or, for a new library actor, the game's collision does not stand where its placements do.
- The mod is for an older build that reads `mod.json`.
  It is not known to make room for a larger file.

A map that places the actor without collision gives a new one none.
Looking through other maps adds some seconds to an export.

It goes into the same patches, and one mod's version of a file is used here too.
A shape brought from another map is the game's, and the patch holds it: the export says so.
With the option off, the export names each copy that goes without.
Water planes have records of their own in these files, which are not copied.

## Changes a patch cannot say

With **Use Game Files Where Patches Cannot** on, as it is unless you turn it off (from a terminal, a project created by this version also takes `--patches-only`), a change that none of Longshot's typed patches can say is made in the game's file itself, under `romfs/`.
For a current build that file goes into the mod as a patch of the game's (`<file>.lspatch`) wherever Longshot can apply one, and whole where it cannot: the next section lists those.
Everything a typed patch can say stays one, which Longshot applies to the mod's file ([how](../formats/longshot-patches-and-manifest.md#a-mods-own-files-and-its-patches)).

| Change | Builds | In the mod |
| --- | --- | --- |
| Links between actors, and rails | `mod.json` (older builds) | `romfs/Banc/...` with the links and rails in it, and any new actor a link needs |
| A rail of more than 256 points | `mod.json`; others only when it is too long for a patch file of 1 MiB | `romfs/Banc/...` with that rail |
| Collision of a removed actor | `mod.json` | The map's `.bphsc.zs` files, that collision moved below the map |
| A line of text over Longshot's limits | All | `romfs/Mals/<archive>/<message file>.msbt` |
| A line with a tag or brace | `mod.json` | The same |
| Changed raw bytes, or `NaN` and `Infinity`, in a data file | All | `romfs/<the file>.lspatch`, or the whole file inside its pack |

For a current build a rail of more than 256 points is a patch, with this option on or off: `patches/01-long-rails/` adds it with its first 256 points and then sets the whole list ([how](../formats/longshot-patches-and-manifest.md#a-rail-of-more-than-256-points)).
Seen in the game on 2026-12-27: a Zora walked round on a rail of 300 points.

- **Do not share a mod that holds a whole file.**
  The files are the game's, edited.
  The export names each one and what it holds, and says apart which files are in the mod as patches.
- Longshot serves one mod's copy of a file, the one lower in its list.
  A whole file there also replaces the patches of it from mods higher in the list.
  The export warns when another mod beside this one has the file.
- A file in your project's `mod/romfs` at the same path wins over Forge's, and the export says what is then missing.
- A text copy is made from your dump's message file.
  Longshot's own PC wording of a line in the same file, if any, is not in it.

### Whole game files in a mod

For a current build of Longshot these are the only files of the game that an export puts in the mod whole.

| File | Why no patch |
| --- | --- |
| A file inside a pack: an actor's behaviour tree or parameter file, under `romfs/Pack/...pack.zs/` | Longshot has no patch for one file of a pack. A patch of the whole pack would also replace what other mods change in it. |
| A message file, under `romfs/Mals/...sarc/` | It is a file inside an archive too. With a patch of the whole archive, Longshot would no longer put its own PC wording in it. |
| Every file of a new map, with **Share New Maps** off | That option decides it: with it on the mod holds [none of them](new-maps.md#new-maps). |

A mod for a build that reads `mod.json` holds all of them whole, as those builds have no such patches.

Your own files in the project's `mod/romfs` go in as they are.

**A patch can still hold much of the game's file.**
Forge writes some data files in another order than the game does, and the patch then holds the parts that moved.
When more than a quarter of the file is in the patch, the export names it and says not to share the mod.

**An export over an older one** removes the whole files that the older export wrote and that are patches now.
A file you put in the exported mod yourself stays, and Longshot reads it, not a patch beside it; the export then leaves its patch out and says so.

### Changes that are not exported

**Still not exported,** because Forge has no writer for the file, with or without this option:

- Changes to what a model looks like: meshes, materials, and skeletons (`.bfres`).
  Textures go in `mod/textures/`.
- Collision shapes a map's file does not already have, such as an actor copied from another map ([copied and new actors](#remove-actors)).
- Changes to the game's own event flows beyond Longshot's `flow` patch, such as a new actor or switch (`.bfevfl`).
  Forge can write such a file, but only the [Cutscenes tab](cutscenes.md#the-cutscenes-tab) uses it, for events of its own.
- Textures and music for `mod.json` builds, and your hand-written `flow` and `rails` patches for them.
- Terrain.

You can still put such a file you made with another tool in `mod/romfs/`.

None of the copies, whole or as patches, have been tried in the game.

## How a feature puts something in the mod

This is for a contributor who adds a feature, such as a shop, whose files go into the mod.

A feature is a part: a class with the interface `IModPart` (`Forge.Project/ModParts.cs`), in a file of the feature's own.

1. Write the part.
   `Any` says whether the project has any of it, and `Add` puts it in the mod.
2. Name it in its area's list, such as `ModParts.Items.cs`.
   Each area has a file of its own, so that two areas never change the same list.
   An area with no file yet gets one, and a line in `ModParts.All`.
3. A part that reads Godot's own files, such as an animation, goes in the add-on's list, `GodotModParts.cs`.

`Add` gets a `ModBuild`: the dump, the project's folder and the mod's ID to read, and lists to add to.

| It adds | To |
| --- | --- |
| Files, by their path in the mod | `Files`, which also shows what is there already |
| What the author should know | `Warnings` |
| Changes of the game's actors | `Actors`: all changes of one actor become one `changeActor` |
| Declarations for Forge's content module | `Manifest = ModOverlay.AddContent(Files, Manifest, text)` |
| A script | `Manifest = ModOverlay.AddScript(...)`, with the permissions and save flags it needs |
| A feature of Longshot's that the mod is nothing without | `Manifest.Requires`. What the files themselves show is found in one place, `LongshotNeeds` |
| Changed copies of the game's files | `Copies`, which is null when the mod is to hold none; the export makes a patch of each one it can (`GameFileChanges`) |
| A conversation of the mod's own | `Talks`, before the maps, so that a part after them can give it to an actor |

- A part's turn is after the maps unless it says another `Turn`.
  Forge knows only then whether the mod can hold its content module, so a part that needs it, or that changes actors, keeps that turn.
- An earlier turn is for what the author's own files or the conversations come after, and for `Copies`.
- A part that is nothing without the content module says its name in `NeedsContentAs`.
  The export then writes "... are left out" with the reason in its place, and `Add` is not called.
- A declaration starts a line and ends one (`prop({ ... });`).
  With a content module of the author's own in the mod, `AddContent` puts each in an `add(() => ...)`, so that one Longshot refuses does not end the whole module.
- What the author has of the same thing is theirs: `OwnContent` tells what their module names, and the export says what Forge leaves out.
  See [Your own manifest and content module](mod-files-and-data-edits.md#your-own-manifest-and-content-module).
- Within a turn, the order is that of `ModParts.All`.
  It decides the order of the warnings, and which part sees the other's files.

`GoldenExportTests` compares whole exports with kept results: give its made-up project some of the new feature (`GoldenExportFixture.cs`).

These are not parts, as other steps need what they find out: the maps' changes, new maps, own props and pickups in `LongshotExport`, and the author's own files, flags, conversations and cutscene events in `ModOverlay`.
