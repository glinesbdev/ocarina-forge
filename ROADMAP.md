# Roadmap

Ocarina Forge builds Godot projects from a user's dump and exports Longshot placement mods.

## Available

- Desktop project builder with map and age selection.
- Godot scenes with actor models, textures, materials, rigs, and animations.
- Age-specific terrain and navigation for Hyrule Field, plus shared actor scenes where placements match.
- Longshot placement patches for actor transforms, duplicates, and newly placed actors.
- An asset library dock that imports one actor's model into a project without loading a map.
- The game's text as Godot locale files, with changed lines exported as Longshot text patches.
- Event flows and timelines as C# scripts, with a player for conversations. Most actions and queries still have to be implemented.

## Next

- Thumbnails and readable names in the asset library.
- Terrain and navigation parity in more areas.
- Import audio, visual effects, and editable behavior graphs. See [the behavior conversion plan](docs/behaviors.md).
- Extend placement export with actor parameters and collision-aware editing.

See [the asset pipeline](docs/asset-pipeline.md) for current importer coverage and [the Godot project guide](docs/godot-project.md) for the editing workflow.
