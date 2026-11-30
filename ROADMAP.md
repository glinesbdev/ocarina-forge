# Roadmap

Ocarina Forge builds Godot projects from a user's dump and exports Longshot mods.

## Available

- Desktop project builder with map and age selection.
- Godot scenes with actor models, textures, materials, rigs, and animations.
- Age-specific terrain and navigation for Hyrule Field, plus shared actor scenes where placements match.
- Longshot placement patches for actor transforms, duplicates, newly placed actors, removed actors, actor parameters, links, and rails.
- Collision built into a map: gone with a removed actor, moved with a moved one, and, as an option, added for a copied or new one, from another map where needed.
- Edited data files and tables exported as typed patches, and a project folder for hand-written patches, replaced files, textures, music, and scripts.
- Changed copies of map, message, data, and collision files for changes Longshot has no patch for.
- An asset library dock that imports one actor's model into a project without loading a map.
- A preview in the editor of the characters that walk a map's rails.
- The game's text as Godot locale files, with changed lines exported as Longshot text patches.
- Event flows and timelines as C# scripts, with a player for conversations. Most actions and queries still have to be implemented.

## Next

- Thumbnails and readable names in the asset library.
- Prefabs: place a whole building with its contents, or parts of it. A command finds a building's parts and saves them as a recipe, the asset dock places one, and export writes it with its links and logic groups. Next: a list of prefabs with parts to tick and thumbnails, then the collision that cannot be brought yet. See [the research](docs/research/prefab-library.md).
- Terrain and navigation parity in more areas.
- Import audio, visual effects, and editable behavior graphs. See [the behavior conversion plan](docs/behaviors.md).
- Collision-aware editing, and editors for event flow and flag changes, which are written as patch files today.
- Writers for the files an export still cannot change: models, new collision shapes, event flows, and terrain.
- Try the newer export features in the game.

See [the asset pipeline](docs/asset-pipeline.md) for current importer coverage and [the Godot project guide](docs/godot-project.md) for the editing workflow.
