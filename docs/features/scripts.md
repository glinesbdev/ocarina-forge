# Scripts

The [**Forge** tab](editor.md#the-forge-tab) writes the TypeScript of your mod.
Longshot's game compiles `.ts` files itself when it loads them, with no build step and no type check, so Forge only keeps the files in `mod/src/`.

- **Files:** your scripts are in `mod/src` (`.ts`, also `.tsx`, `.mts`, `.js`).
  A double click on one in [the FileSystem dock](mod-in-filesystem.md) opens it, also one in a folder of `mod/src`, and so do `mod.toml` and other text files of `mod/`.
  **New script...**, on the start page and in the **File** menu, asks for a name and offers starting points: a blank script, do something when a map loads, react when a flag changes, set a flag, change how a game character behaves (a scripted component for one actor type), and change the damage a hit does.
  The first script is always `src/main.ts`, which the game starts; any other is imported by `main.ts` as it is made (`import "./name.ts";`), since the game runs only what the entry imports, and **Delete** takes that import out again.
  Typing is kept 0.8 seconds after you stop, on Ctrl+S, and when the editor saves.
  A script comes back at the line where you left it as long as the editor is open.
- **Editor:** line numbers, TypeScript highlighting in your editor theme's colours, automatic indent and brackets.
  There is no completion and no type check in the editor itself.
- **Permissions:** the boxes under **Asks the player to allow**, on the left while a script is open, are what the exported mod asks the player to allow (kept in `mod/.scripts.json`, which is not exported).
  A template ticks its own.
  Scripts Forge writes itself end in `.generated.ts` or `.generated.tsx` (Blocks, cutscenes, [screens of your own](your-own-screens.md), trigger areas, [flags kept in the save](flags.md)): change what they are made from, not the file.
  **Add what the code needs** ticks those the imports and calls point to: a guess from the text.
  The export writes `entry`, `api`, `runtime` and `permissions` into the manifest it makes, and `multiplayer = "all"` when a permission needs it (`state.write`, `items.grant`, `content.add`, `actors.spawn`, `actors.remove`: Longshot refuses these as a "local" mod).
  A `mod.toml` of your own in `mod/` is used instead, and then the boxes are not written.
  The mod's copy of it gets what the scripts Forge generated need: see [Your own manifest](mod-files-and-data-edits.md#your-own-manifest-and-content-module).
  Only `mod.toml` builds read scripts.
- **Permissions follow the code:** you do not have to tick them.
  When a script is made (**New script**, the Character tab's **React in a script**), typed in (after a short pause), or changed outside Godot (when you come back to Forge or open the tab), the permissions the code clearly needs are ticked.
  It only **adds**: a box you ticked stays ticked, and shows "(no script uses it)" when no script's code points to it; a box you unticked while a script needs it stays off until you press **Add what the code needs**.
  A note under the boxes says what was added and for which script ("Added state.read for src/hook-x.ts") with **Undo**, which unticks that addition and keeps it off.
  Forge writes only the permissions the mod *asks for* (the manifest).
  **The player's grant is separate and is never written by Forge**: the game asks once for the permissions the mod lists and the mod does not start until they are granted there (the profile's `profile.json` holds them in the mod's `"granted"` list; the unsafe tier is in `trust.json`).
  The panel lists which permissions the game will ask for.
  With a `mod.toml` of your own, its permissions line is what is exported, with those of the scripts Forge generated added, and the panel says so.
  **Check** reads the same manifest.
  Longshot's check still passes on the manifest made from the ticked boxes (tested with the real builder).
- **Check:** set the path of Longshot's **builder** (`longshot-builder.exe`) in **Editor > Editor Settings > Ocarina Forge**, or leave it empty: Forge then looks where Longshot's docs install it (see [Game from a .nup](../builder.md#game-from-a-nup)) and takes the first builder that has the `mod check` command (the launcher's older `Longshot.exe` may not).
  It is one setting for all your projects; one that an earlier Forge kept in a project still counts there while the setting is empty.
  An export from the command line has no Editor Settings to read: name the builder in the environment variable `LONGSHOT_BUILDER_EXE` there, unless it is where Forge looks.
  If none is found the status lists the places looked in.
  Forge runs only a program whose name has "builder" in it and that is not in a game folder (beside a `romfs` folder): `longshot.exe`, `Longshot.exe` and `longshot-game.exe` can start the game, so they are refused.
  Forge puts the scripts and the manifest it would export into a temporary folder and runs `mod check --output json` on it: the game's compiler reads each module and links it, and Longshot compares the permissions the code uses with those the manifest asks for.
  Problems show under the editor with their file, line and column; double-click one to go there; error lines are tinted.
  It runs after you stop typing.
  Type checking with `tsgo` (`mod check --types`) is not run.

Code: `Forge.Project/ModScripts.cs` (files, templates, permissions), `ScriptCheck.cs`, `ModOverlay.cs` and `LongshotManifest.cs` (the manifest); addon `ScriptsWorkspace.cs` and `BuilderSetting.cs`, and for Blocks `Forge.Project/Blocks.cs` with its `Blocks.*.cs`, `BlockFunctions.cs` (functions, copies, imports), `BlockInputs.cs` (their inputs), `BlockLists.cs` (several names in one box, inputs that are lists) and `BlockLibrary.cs`, and `BlocksPanel.cs` with its `BlocksPanel.*.cs`, `NameList.cs` (a box for each name), `BlocksData.cs` and `BlocksPalette.cs` beside them.
Tests: `ModScriptsTests.cs` (which also runs Longshot's real check over every template when its program is on this PC) and `ScriptsWorkspaceTests.cs` (a headless editor makes, edits and deletes scripts).
