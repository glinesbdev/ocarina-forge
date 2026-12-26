# Ocarina Forge Builder

The desktop builder creates a Godot mod project from selected maps in a dump you own. A selection includes each map's placed models, textures, animations, and any terrain or navigation supported by the importer.

## Create a project

1. Start **Ocarina Forge Builder**. From a checkout, run `dotnet run --project godot/Forge.Builder` on Windows or Linux.
2. Choose your game: **.nup…** for the `.nup` file (the way Longshot starts from it), or **Folder…** for a folder containing `romfs/` (or the `romfs` folder itself). Use **Load maps** after typing a path manually. See [Game from a .nup](#game-from-a-nup).
3. Choose a new or empty project output folder (or an [existing project](#add-maps-to-a-project)) and the **Godot 4.7.2 .NET** executable. The builder looks for Godot on the path and in `GODOT` and `GODOT_BIN`.
4. Select the map versions you need. Child and Adult are independent choices. Versions without an age appear as Shared. A version includes its Static and Dynamic placement banks where both exist.
5. Select **Build project**. Follow the current import in **Build output**. Use **Open build log** to read the full log, saved as `.ocarina/build.log` in the output project. Each build replaces that file. When it finishes, use **Open in Godot** to open the project.

The project records its selection for reimport. Shared actor scenes are generated for a map when both ages were selected.

The builder uses the .NET 8 SDK to compile the generated project. The Godot editor must be a .NET edition. Individual asset selection is planned.

The builder keeps the dump folder, project folder, and Godot executable you last used, and fills them in the next time it starts. It then loads the dump's maps, so an existing project is ready to add to. The paths are in `OcarinaForge/builder.json` in your application data folder (`%APPDATA%` on Windows, `~/.config` on Linux). Delete that file to start with empty fields.

## Game from a .nup

Longshot builds the game from your `.nup`, and its build keeps no `romfs` folder. For a `.nup`, **Load maps** has Longshot's builder take the files out once with its `extract-romfs` command, then reads them:

- **Finding the builder:** nothing to set. Forge looks where Longshot's documentation says it is installed: the `LONGSHOT_BUILDER_EXE` setting; the Longshot Launcher's version folders, `versions\<version>\Longshot.exe` (the launcher's data folder, and the one its `launcher-settings.json` moved it to as `dataFolder`; newest first); and a downloaded `longshot-builder-<version>-windows-x64.exe` in your Downloads folder. It runs only a builder (never `longshot.exe` or `longshot-game.exe`, which can start the game), only one that has the `extract-romfs` command, and always with a command first. When none is found the status lists the places looked in.
- **First time:** Forge says how much room it takes (about the size of the `.nup`, 25 GB for Ocarina of Time) and where, and waits for a second **Load maps** to start. A progress line and **Cancel** show while it runs; a cancelled or failed extraction removes what it wrote.
- **Where:** `<your user folder>\Games\<name>-<hash>\romfs` by default, once for each `.nup` (its path, size and time). The **Keep a .nup's extracted files in** box under the game box changes the folder (kept in `builder.json` as `games`; the default follows your user), and the space check is made on that folder's drive. An extraction made by the first version of this feature, in `%LOCALAPPDATA%\OcarinaForge\dumps`, still counts. Another `.nup` file at the same path, or a changed one, is taken out again. Delete the folder to free the room; a project made from it keeps reading it, so keep it while you work.
- **A folder** with `romfs` works as before, and so does a dump from an older build.

## Cancel a build

**Cancel build** stops the running build and undoes it. The builder ends the processes it started (the compiler and the headless Godot), removes every file the build wrote, and puts back every file it replaced or removed, including the compiled addon. A new project's folder is removed, or emptied if you had made it. An existing project is left as it was before the build, so maps finished during that run are removed too. Its build log stays and says the build was cancelled.

Godot's own cache under `.godot/` is not put back, apart from the compiled addon; files the build added there are removed. A file that something else holds open, such as a project open in the Godot editor, may not be undone. The builder says how many, lists them in **Build output**, and keeps copies of the replaced files under `.ocarina/backups/cancelled-<date-time>/`.

Closing the window does not stop a build. Cancel it first. A build that fails, rather than being cancelled, keeps what it finished so the next build can resume. If the builder or the computer stops in the middle of a build, nothing is undone. The command line has no cancel; stopping it leaves what it wrote.

## Add maps to a project

Choose the folder of a project Forge built as the output folder. If the dump field is empty, the builder fills it from the project and loads its maps. The maps the project holds are checked and greyed out. Select more and use **Add maps**. Close the project in Godot first. With the project open in Godot you can instead use **Add maps** in the Game Library dock and go on working while it runs (see [Add maps in the editor](features/maps-open-and-add.md#add-maps-in-the-editor)); the builder is still needed to create a project, to take a `.nup` apart and to update the addon.

- The project must come from the same dump folder. A model catalog takes no maps.
- Maps cannot be removed. To leave one out, build into a new folder.
- A map already in the project is not imported again while the files it was made from are unchanged, everything written for it is still there, and Forge's importer version is the same. A new map also uses the models the project already holds. A build that stops partway does not import the finished maps again.
- This compares the files an import read. A file newly added to the dump is not noticed. To compare everything again, use **Reimport from dump** in the Godot editor or the CLI `reimport`, which import every map and take much longer.
- Adding the other age of a map writes that map again, because the two ages share actor scenes. Maps an older Forge wrote are written again too. The builder names these maps, those you have changed first, and waits for **Replace existing scenes** to be checked.
- Before a generated map scene, actor scene, model scene, or material is written again, it is copied to `.ocarina/backups/<date-time>/` at the same path as in the project. Your edits are not merged into the new file; copy them across from the backup. Delete old backups when you no longer need them.

With the same maps selected, **Rebuild project** retries an interrupted build or brings an unchanged selection up to date. Either way the Forge addon is refreshed first. Other project files, such as `Main.cs` and `project.godot`, are not replaced.

## Publish a desktop build

The repository build scripts restore dependencies, build and test the solution, and publish a launcher when given a platform target. Keep the published files and the included `template/` folder together.

```powershell
.\build.ps1 -PublishBuilder win-x64
```

```bash
./build.sh --publish-builder linux-x64
```

The scripts write the published files to `build/launcher/<platform>/`. To publish directly with the SDK:

```sh
dotnet publish godot/Forge.Builder -c Release -r win-x64 --self-contained false
dotnet publish godot/Forge.Builder -c Release -r linux-x64 --self-contained false
```

Launch `OcarinaForge.Builder.exe` on Windows and `OcarinaForge.Builder` on Linux. The binaries use the .NET 8 runtime. Building projects also requires the SDK and the Godot .NET editor. See [the Godot project guide](godot-project.md) to edit the map and export a Longshot mod.

## Build selected maps from source

Run `dotnet run --project godot/Forge.Cli -- list-maps <dump>` to find the available bank paths. Use one entry per version.

```powershell
.\build.ps1 -Dump 'E:\dump' -Out 'C:\work\field-mod' -Map @(
    'Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs',
    'Banc/KokiriForest/KokiriForest_Adult_Static.bcett.byml.zs'
)
```

```bash
./build.sh --dump /path/to/dump --out /path/to/field-mod \
  --map Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs \
  --map Banc/KokiriForest/KokiriForest_Adult_Static.bcett.byml.zs
```

Use `-Godot`, `--godot`, or `GODOT_BIN` if Godot is outside your path. You can also run `new <dump> <out> --map <bank> ...` directly through `godot/Forge.Cli`. It uses the same selection and generator as the desktop app. To add maps to a project from the command line, list every map it already holds as well as the new ones. The command does not ask before writing a map again; it logs which ones and keeps the same backups.
