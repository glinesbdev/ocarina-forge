# Ocarina Forge Builder

The desktop builder creates a Godot mod project from selected maps in a dump you own. A selection includes each map's placed models, textures, animations, and any terrain or navigation supported by the importer.

## Create a project

1. Start **Ocarina Forge Builder**. From a checkout, run `dotnet run --project godot/Forge.Builder` on Windows or Linux.
2. Browse to a folder containing `romfs/`, or to the `romfs` folder itself. Use **Load maps** after typing a path manually.
3. Choose a new or empty project output folder and the **Godot 4.7.2 .NET** executable. The builder looks for Godot on the path and in `GODOT` and `GODOT_BIN`.
4. Select the map versions you need. Child and Adult are independent choices. Versions without an age appear as Shared. A version includes its Static and Dynamic placement banks where both exist.
5. Select **Build project**. Follow the current import in **Build output**. Use **Open build log** to read the full log, saved as `.ocarina/build.log` in the output project. Each build replaces that file. When it finishes, use **Open in Godot** to open the project.

The project records its selection for reimport. Use the same output folder and matching selection to retry an interrupted build. The launcher refreshes the Forge addon before resuming. For a new selection, choose another output folder. Shared actor scenes are generated for a map when both ages were selected.

The builder uses the .NET 8 SDK to compile the generated project. The Godot editor must be a .NET edition. Individual asset selection is planned.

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

Use `-Godot`, `--godot`, or `GODOT_BIN` if Godot is outside your path. You can also run `new <dump> <out> --map <bank> ...` directly through `godot/Forge.Cli`. It uses the same selection and generator as the desktop app.
