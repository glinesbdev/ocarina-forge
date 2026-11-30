# Ocarina Forge

Ocarina Forge builds Godot 4.7 mod projects from a dump you own. Select the map versions you want to edit, then use the generated project's OcarinaForge dock to export a Longshot mod.

## Desktop builder

```sh
dotnet run --project godot/Forge.Builder
```

Choose the dump, output folder, and Godot executable. Pick any available Child, Adult, or Shared map versions and select **Build project**. See [the desktop builder guide](docs/builder.md) for Windows and Linux publishing.

## Build from source

The solution builds the desktop launcher, Godot viewer, importer, and project generator. Publish a launcher with your platform target:

```powershell
.\build.ps1 -PublishBuilder win-x64
```

```bash
./build.sh --publish-builder linux-x64
```

The launcher and bundled Godot template are written to `build/launcher/<platform>/`.

### Build a Godot project

Godot is **4.7.2 stable .NET**, and the SDK is **.NET 8**. `./build.sh` on Linux, or `build.ps1` on Windows, restores, builds, and tests. Pass a dump to generate a project. The dump is the folder that contains `romfs/`, or the `romfs` folder itself.

```bash
./build.sh
./build.sh --godot /path/to/Godot_v4.7.2-stable_mono_linux.x86_64 --dump /path/to/dump --out /path/to/project
```

```powershell
.\build.ps1
.\build.ps1 -Godot C:\Godot\Godot_v4.7.2-stable_mono_win64.exe -Dump E:\path\romfs -Out C:\path\project
```

`GODOT_BIN` or `GODOT` names the editor when the flag is omitted. If the SDK or the .NET editor is missing, the script prints that and a download link and stops. Without a dump, a missing Godot still runs the restore, the build, and the tests that do not launch Godot, and it says the headless steps were skipped.

The GitHub workflow builds the desktop launcher and viewer and runs tests on `ubuntu-latest`, including headless Godot generation.

Pass `-Map` on Windows or repeat `--map` on Linux to build only those map versions. Use `dotnet run --project godot/Forge.Cli -- list-maps <dump>` to find the bank paths. See [the desktop builder guide](docs/builder.md#build-selected-maps-from-source) for examples.

Generate, reimport, and the field scene are in [docs/godot-project.md](docs/godot-project.md). The path from the dump to those files, and what is still unread, is [docs/asset-pipeline.md](docs/asset-pipeline.md). Format notes are [docs/formats.md](docs/formats.md).

After a generate, `skin-check` walks every skinned model and prints the ones whose posed bounds blow up or whose bone indices fall outside the skeleton:

```powershell
dotnet run --project godot\Forge.Cli -- skin-check D:\dump
dotnet run --project godot\Forge.Cli -- skin-check D:\dump --prefix Player
```

Do not commit the generated project, `.godot/`, `bin/`, `obj/`, or a log. Those stay on the machine that owns the dump.

Thanks to Hyblitze, Zirem, NupExplorer (lunixxx37), KaboWabo/Kabosune, ToxicToucan (oot-texture-tool), and BfresLibrary (KillzXGaming/Syroot). Notices are in [godot/NOTICE.md](godot/NOTICE.md).
