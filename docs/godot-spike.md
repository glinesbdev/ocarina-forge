# Godot viewer

The viewer in `godot/viewer` loads file data directly through `Forge.Import`. The generated project described in [the Godot project guide](godot-project.md) is the editing workflow.

```sh
dotnet build godot/viewer/OcarinaForge.Viewer.csproj
godot --path godot/viewer -- --dump /path/to/dump
godot --headless --path godot/viewer -- --self-test
```

The viewer accepts a dump root or a `romfs` folder. The self-test builds a synthetic field and does not require a dump. For the file layouts and texture conversion, see [the format notes](formats.md).
