# Commands

`./build.sh` and `build.ps1` restore, build, and test.
`./build.sh --dump <dump> --out <project>` and `build.ps1 -Dump <dump> -Out <project>` generate.
The dump is the folder that contains `romfs/`, or the `romfs` folder itself.
`GODOT_BIN` or `--godot` / `-Godot` selects the editor.
Details and the download links the script prints are in [README.md](../../README.md).

Godot is **4.7.2 stable .NET**.
The Windows editor is typically `Godot_v4.7.2-stable_mono_win64.exe`.
Set `GODOT` or pass `--godot`.
The first generate transcodes ASTC albedos and MaterialAlb and walks texture archives.
The second generate skips outputs whose sources have not changed.
A feature whose outputs are written differently raises only its own part of the version, a constant in its own file, and never another feature's.
`ProjectPlan` joins the parts, and `VersionPartsTests` holds which parts a file has and their order.

Linux, from the repo:

```bash
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
export GODOT=/path/to/Godot_v4.7.2-stable_mono_linux.x86_64
dotnet test godot/Forge.Import.Tests/Forge.Import.Tests.csproj
dotnet test godot/Forge.Project.Tests/Forge.Project.Tests.csproj
dotnet run --project godot/Forge.Cli -- new /path/to/dump /path/to/hyrule-field-godot --godot "$GODOT"
"$GODOT" --path /path/to/hyrule-field-godot -- --benchmark --benchmark-out field-loop-160m.json
```

Windows PowerShell, from the repo.
`reimport` writes into the project folder that already exists.
The importer id `godot-project-7` makes the first reimport rewrite every generated output.
Replaced scenes and materials are copied to `.ocarina/backups/`, but edits other than placed prefabs are not merged into the new files.
Use `new` with a fresh directory to leave an edited project as it is.
`new` over an existing project and `reimport` first print which of its maps you have changed since Forge wrote them, or may have (see [Your changes to a map](layout-and-conversion.md#your-changes-to-a-map)).
They do not ask, so a script runs on.
`maps/` is in the project's `.gitignore`, so your map edits are not in a git repository of the project.
The viewer ignores caches from earlier importer versions.
`skin-check` reads the dump and does not write the project.
It exits 0 even when a model is flagged, so the report is the output.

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

Open `D:\hyrule-field-godot` in the Godot editor to fly the field, or open `scenes/benchmark.tscn`.
The terrain node rebuilds the texture array when the scene opens.
An animal scene's Animation panel lists the FSKA clips on its `AnimationPlayer`.
The dock button **Reimport from dump** runs the same generate in a Godot of its own, so the editor stays in use.
`ocarina-forge-godot reimport <projectDir>` does that from the shell.
`ocarina-forge-godot check <projectDir>` loads the map and the first model and prints bone count.
A model with clips prints `check clips N`.
The viewer's load block adds `shapesOmitted` and `omitted` (the gyaml, shape, and material of each hidden slab or proxy).
`texturesMissing` is the count still unresolved after the shorter-stem search.

Another banc:

```powershell
dotnet run --project godot\Forge.Cli -- new D:\dump D:\kokiri-godot --banc Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs
```

When the dump contains both Child and Adult bancs for the selected map, Forge generates both scenes.
The viewer opens the age selected by `--banc`.
Bancs without an age generate under `maps/shared/`.
Each age keeps its own terrain, navigation, and actor placements.
In Hyrule Field, expand **Actors** to see named areas with a **Shared** scene instance wherever both ages have placements in common.
Open the corresponding `.scn` under `maps/shared/HyruleField/actors/` to edit those common placements.

Reimport creates the age-specific paths alongside any legacy `maps/HyruleField.tscn`.
Update custom scenes that reference the old map path to use the intended age.
The generator refreshes generated actor subscenes from the dump when their inputs change.

Water surfaces without a resolved albedo texture use the project's existing `materials/water.tres`.
So does one whose only picture is a mask or a height map (`_Gn3`, `_Hgt`), such as the high waterfall of Zora's River, whose foam masks were drawn as red.
A part without any colour picture that has one of the shared water pictures (`CmnTex_Map_WaterFall…`, `Water_…`) is water too: the foam sheets over and under a small fall, which were cream-coloured planes.
Water with an authored albedo uses its own material.

Do not commit the generated project.
Its `.gitignore` ignores `models/`, `textures/`, `materials/`, `maps/`, and `.ocarina/`.
Those files are decoded from the dump.
