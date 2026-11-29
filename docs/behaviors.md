# Behaviors as Godot C# scripts

The goal is to turn the game's behaviors into C# scripts in a generated project, with the resources each script uses: animations, text, event data, sound, and cameras. This is a plan. Only the text export is built.

## What the dump holds

The data says what happens and in which order. What a single step does is mostly compiled game code, which is not in these files.

| Source | Files seen | What it describes |
| --- | --- | --- |
| `Event/EventFlow/*.bfevfl.zs` | 914 flows | Cutscene, dialogue, and quest flowcharts. Each step names an action or a query on an actor |
| `AI/`, `Logic/`, `Sequence/` and actor packs, `*.ainb` | 11,707 files, 5,036 distinct | Behavior trees and logic modules: nodes, links, parameters, blackboard |
| `AS/*.asb.zs` | 919 | Animation state graphs |

Longshot's [behaviour tree reference](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/dev/reference/behaviour-trees.md), read before this plan, counts 6,089 named node classes across the AINB files. Each is a class of the game's code that the file names. Its [behaviour guide](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/behaviour.md) says a tree is made of the game's own nodes. The AINB counts are Longshot's; the other counts are of the `modding-with-editor` dump. Event flows have not been parsed by Forge, so the number of distinct actions and queries is unknown.

So a converter can produce the structure faithfully: a C# class per flow or tree, its parameters, and the keys and resources it names. It cannot produce the body of an action or a node. Those have to be written in C#, from observed behavior. Decompiled or recompiled game code must not be copied into this repository.

## Resource exporters

| Resource | Status |
| --- | --- |
| Models, materials, textures | Exported |
| Skeletal animation (FSKA) | Exported for the clips Forge finds |
| Terrain, navigation, placements | Exported for the covered maps |
| Text (MSBT) | Exported as locale files; control tags are not interpreted |
| Event flows | Missing |
| Behavior trees and logic modules | Missing |
| Animation state graphs and animation events | Missing |
| Actor parameters and game data flags | Missing |
| Sound and voice | Missing |
| Camera animation, effects, other animation kinds, movies | Missing |

## Order

1. Text to locale files. Done: [Game text](godot-project.md#game-text).
2. Event flows. A `.bfevfl` reader in `Forge.Import`, then one C# script per flow that runs its steps in order and calls an interface for each actor action and query. An unimplemented call is logged. Text arguments become locale keys.
3. The resources a converted flow names, one exporter at a time, starting with what the first flows need.
4. Behavior trees. A reader, a small C# tree runtime for the built-in nodes (sequences, selectors, simultaneous), and a stub per game node class, implemented one actor at a time.

Generated scripts come from the user's dump. Like models and text, they stay in the generated project and are never committed.
