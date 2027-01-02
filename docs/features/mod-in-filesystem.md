# Your mod in the FileSystem dock

Godot's FileSystem dock shows the files of your mod in `res://mod/`, each with a picture of what it is.
A double click or Enter opens a file in the Forge editor it belongs to, and the Inspector says in a few words what is in it, what keeps it out of the mod, and has a button to the same editor.

| File | What it is | Opens in |
| --- | --- | --- |
| `mod/flows/<conversation>.edit.json` | Your changes to a conversation | Forge |
| `mod/talks/<name>.json` | [A conversation of your own](your-own-conversations.md) | Forge |
| `mod/characters/<actor>.edit.json` | Your changes to what a character does | Character |
| `looks/<actor>.json` | A character's or prop's look | Character |
| `looks/Link.json` | [Link's look](links-look.md) | Inspector |
| `actors/<id>/actor.json` | [An actor of your own](your-own-actors.md) | 3D, its scene |
| `items/<id>/item.json` | [An item of your own](your-own-items.md) | the Inspector |
| `lights/<name>.json` | [A light of your own](light-and-sky.md#a-light-of-your-own) for your maps | the Inspector |
| `items/page.json` | The name of [your items' page](your-own-items.md#the-mods-own-page) | the Inspector, at any item on it |
| `mod/quests/<name>.json` | [A quest of your own](your-own-quests.md) | the Inspector |
| `ui/<name>.tscn` | [A screen of your own](your-own-screens.md) | 2D, as a scene |
| `mod/shops/<shop>.json` | [Your changes to a shop](shops.md) | the Inspector |
| `mod/src/blocks-main.generated.ts`, `blocks-helpers.generated.ts` | The script made from your blocks | Forge |
| `mod/src/cutscenes.generated.ts`, `cutscenes-player.generated.tsx` | The scripts made from your cutscenes | Cutscenes |
| `mod/src/talks.generated.ts` | The script that starts your conversations | Forge |
| `mod/src/screens.generated.tsx` | The script made from your screens | Forge |
| any other `.ts`, `.tsx`, `.mts` or `.js` in `mod/` | A script | Forge |
| `mod/flags.json` | Your flags | the Flags dock |
| `mod/texts.json` | The game's texts you changed | Forge, as Game texts |
| `prefabs/<name>.json` | A saved building | the Game Library, Buildings |
| `mod/mod.toml` and other text files in `mod/` | Your own manifest, notes and settings | Forge, as plain text |

The names are the files' own: a conversation's file ends in `.edit.json`.
Godot's own rows are not shown in the Inspector for these files, as Godot would write its old copy back over the file.
The Inspector's own save button writes the copy that Godot holds, so Forge keeps that copy the same as the file.
Godot writes whole numbers with a point (`1.0`) when it saves a JSON file itself, and Forge reads those too.

## What is not shown

Five folders of `mod/` are not in the dock: `patches/`, `data/`, `romfs/`, `textures/` and `music/`.
Godot would import the pictures, models and sounds in them, make files of its own beside each and load them with the project, and they are the game's to read, not Godot's.
An empty file `.gdignore` in each tells Godot to pass over it.
**Open mod files folder** in the OcarinaForge dock opens `mod/` in your computer's file manager, with everything in it.

The blocks (`mod/.blocks/`), the cutscenes (`mod/.cutscenes/`) and the lists of trigger areas (`mod/.areas/`) and of screens (`mod/.screens/`) are not shown either, as Godot passes over folders whose name begins with a dot: the script made from them stands for them.
`mod/.scripts.json`, where the Forge tab keeps the permissions you ticked, is a file and is shown.

A folder you make yourself in `mod/` is shown.
What you drop in it is imported by Godot when it is a picture, a sound, a model, a font or a table, and Godot then writes `.import` files beside it.
An export leaves out what is Godot's or git's: names that begin with a dot (`.gdignore`, `.gitignore`), `*.import`, `*.uid` and `*.translation`.

## A project of an earlier Forge

An earlier Forge hid all of `mod/` with a `.gdignore`.
An update by the builder, or opening the project with this Forge's add-on, takes that file away and puts one in each of the five folders.
A folder of `mod/` that Forge does not know gets one too, this once, when it holds something Godot would import, so that nothing is imported that was not before: delete the `.gdignore` in it to see it in the dock.
Nothing is moved and no file of yours is changed, and an export is the same before and after.
An earlier Forge that opens the project puts its `.gdignore` back, and this one takes it away again.
The project's code does not build while an earlier Forge's add-on lies over a newer one, as with every new file an add-on got before; update it with this Forge again.

At the first start after the update Godot looks at the project once more, and each file gets its picture a moment later.

## Rename, move and delete

What a name means differs, and Forge says at once when a new name does not work, with **Put back** to undo it.
Choose **Keep** to leave it so: the Inspector then goes on saying what is wrong, with **Rename back**.

- **A conversation, a character or a look** is for the conversation or actor in its name.
  Another name of the game's makes it that one's changes.
  A name the game does not have is said, and an export leaves the file out.
  A look's pictures are in the folder `looks/<actor>/`, which you rename too.
- **A cutscene's scene** (`cutscenes/<name>.tscn`) can have any name in that folder: the cutscene goes on with it, under the name you gave it in the Cutscenes tab.
- **A conversation of your own** can have any name of letters and digits that begins with a letter, directly in `mod/talks`.
  Your blocks and the characters that say it follow, and a script that still asks for the old name is said.
  Its "first time" comes again under a new name.
- **An actor of your own** is renamed by [its folder](your-own-actors.md#in-filesystem), not by its `actor.json`.
- **A prop of your own** is renamed by [its folder](assets-and-props.md#your-own-props) too.
- **An item of your own** is renamed by [its folder](your-own-items.md#rename-and-delete) in `items/` too, not by its `item.json`.
- **A light of your own** can have any name of letters and digits that begins with a letter, directly in `lights/`.
  The maps that have it follow.
- **A quest of your own** can have any name of letters and digits that begins with a letter, directly in `mod/quests`.
- **A screen of your own** has [the name of its scene](your-own-screens.md#rename-and-delete), directly in `ui/`: letters, digits, spaces and `_`, a letter first.
  Your blocks follow.
- **The changes of a shop** are named for the shop: under another name they are that one's, or nobody's.
- **A script** can have any name.
  The imports of it in your other scripts follow a rename or a move.
  The script the game starts (`src/main.ts`, or the `entry` of your `mod.toml`) and your content module are said, as nothing starts them under another name.
  The permissions follow only the scripts directly in `mod/src`: a script moved to a folder in it still runs.
- **A script made from blocks, cutscenes, conversations or screens** is written again under its own name, and the renamed one is a script of yours from then on.
- **A deleted script** is taken out of the scripts that only import it.
  One that uses something from it is named, as the game stops the whole mod at an import that is not there.
- **`flags.json`, `texts.json` and `mod.toml`** are read only under that name, directly in `mod/`.
- **`looks/Link.json`** is read only under that name too, and his pictures are in `looks/Link/`.
- **A building** can have any name, and is listed only in `prefabs/`.
- **A subfolder** of `mod/flows`, `mod/talks`, `mod/quests`, `mod/shops`, `mod/characters`, `looks`, `lights` or `prefabs` is not read by Forge.

Godot's Delete puts a file in your computer's bin.

## Changes from outside

Git, another program or a second copy of the editor can change a file while a Forge tab has it open.
The file on disk is right: the tab reads it again within a second, and its undo starts anew.

When you have typed something that is not written yet, what you typed wins, and Forge says so.
A copy of the text that lost goes to `.ocarina/backups/<date and time>/`, at its file's path there.
Which part your typing goes over:

- **Game texts:** only the texts you typed. All others stay as the file has them now.
- **A conversation:** only the step you changed.
- **A character or a look:** only the value you set.
- **A script, the blocks, the cutscenes, a conversation of your own, a building's ticks:** the whole file.

A file that cannot be read, such as one git left half merged, is not written over by the Forge tab and the Flags dock: correct it, and what you typed in Game texts is written then.

## New scripts

**Create New > Mod Script...** in the dock's menu, on `res://` or a folder of `mod/`, asks for a name and a starting point.
The script goes to `mod/src`, is imported by `src/main.ts`, and opens in the Forge tab, as with **New script** there.
**Create New > Conversation...** asks for a name, makes [a conversation of your own](your-own-conversations.md) in `mod/talks`, and opens it in the Forge tab.
**Create New > Item...** asks what [an item of your own](your-own-items.md) is made from, makes it in `items/`, and shows it in the Inspector.
**Create New > Screen...** asks for a name, what [a screen of your own](your-own-screens.md) is, and which of the game's own it is to look like, makes its scene in `ui/`, and opens it in the 2D view.
**Create New > Link's Look** asks nothing, as there is one: it makes `looks/Link.json`, or opens the one that is there, and [Link's look](links-look.md) is in the Inspector.
Changes to the game's conversations and characters are not in that menu: begin them in their tabs.

## Your mod in git

The project's `.gitignore` leaves out every folder called `textures`, `models`, `materials` or `maps`, as the ones Forge makes hold the game's files.
That left out `mod/textures` too.
`mod/.gitignore` takes back everything in `mod/` but Godot's `*.uid` and `mod/data/`.
Forge writes it once: one of your own stays as it is.
`mod/data/` holds copies of the game's data files, which must not be shared (see [Edit the game's data files](mod-files-and-data-edits.md#edit-the-games-data-files)).
Your changes in those copies are not in git then: keep a copy of your own, or take `/data/` out of `mod/.gitignore` if nobody else can see the repository.
Files of `mod/data/` that git already had stay in it until you take them out with `git rm --cached`.

## How it works

Seen in Godot 4.7.2:

- Godot has no reader for `.ts` and `.toml`, so `files/forge_file_loader.gd` is one that reads nothing but the path.
  It is GDScript, so the files are listed while the project's code is not built.
  Its `_get_resource_uid` returns -1, or Godot writes a `.uid` beside each file.
  It names only the scripts' endings as its own: with `.cfg` and `.txt` among them, Godot no longer took such a file outside `mod/` for text.
- The pictures are those of global classes (`files/*.gd`, each with an `@icon`) that the loader names in `_get_resource_script_class`.
- Which editor opens a file is asked of the plugins (`_Handles`, `_Edit`).
  Each kind that is shown has one, as Godot opens what no plugin takes in its Script screen.
- The dock learns of a new file when the editor's window comes to the front.
  `ModFileWatch.cs` looks at the folders every half second and tells it of those files alone.
- Godot keeps the JSON files it has opened.
  When one changes on disk, `ModFileWatch.cs` reads the file into the copy that Godot has, text and all.
  A load in place (`CacheMode.Replace`), or Godot's own when its window comes to the front, leaves the text out, and Godot then writes the file anew from its values: tabs, and `1.0` for 1.
  So `ModFileWatch.cs` gives the copy shown in the Inspector its text back when it is gone, and `GodotJson.cs` reads what Godot wrote.

Code: `Forge.Project/ModFiles.cs` (what each file is, what is hidden), `ModFileSummary.cs` (the Inspector's words), `ModFileChanges.cs` and `ScriptImports.cs` (renames and deletes), `OpenCopy.cs` (a file that is open while it changes); in `addons/ocarina_forge`, `OcarinaPlugin.Files.cs`, `ModFileInspector.cs`, `ModFileWatch.cs`, `ModFileMoves.cs`, `ModFileMenu.cs` and `files/`.
Tests: `ModFilesTests.cs`, `ModFileChangesTests.cs`, `ScriptImportsTests.cs`, `OpenCopyTests.cs`, and `ModFilesDockTests.cs`, which uses the dock with the mouse and the keyboard in a headless editor.
