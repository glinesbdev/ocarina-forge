# Behaviors as Godot C# scripts

The goal is to turn the game's behaviors into C# scripts in a generated project, with the resources each script uses: animations, text, event data, sound, and cameras. The text export and the event flow conversion are built. The rest is a plan.

## What the dump holds

The data says what happens and in which order. What a single step does is mostly compiled game code, which is not in these files.

| Source | Files seen | What it describes |
| --- | --- | --- |
| `Event/EventFlow/*.bfevfl.zs` | 914 files, 901 names | 640 flowcharts after the newer version of 13 is taken, and 261 timelines. Each step names an action or a query on an actor |
| `AI/`, `Logic/`, `Sequence/` and actor packs, `*.ainb` | 11,707 files, 5,036 distinct | Behavior trees and logic modules: nodes, links, parameters, blackboard |
| `AS/*.asb.zs` | 919 | Animation state graphs |

Longshot's [behaviour tree reference](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/dev/reference/behaviour-trees.md), read before this plan, counts 6,089 named node classes across the AINB files. Each is a class of the game's code that the file names. Its [behaviour guide](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/behaviour.md) says a tree is made of the game's own nodes. The AINB counts are Longshot's; the other counts are of the `modding-with-editor` dump.

So a converter can produce the structure faithfully: a C# class per flow or tree, its parameters, and the keys and resources it names. It cannot produce the body of an action or a node. Those have to be written in C#, from observed behavior. Decompiled or recompiled game code must not be copied into this repository.

## Resource exporters

| Resource | Status |
| --- | --- |
| Models, materials, textures | Exported |
| Skeletal animation (FSKA) | Exported for the clips Forge finds |
| Terrain, navigation, placements | Exported for the covered maps |
| Text (MSBT) | Exported as locale files; control tags are not interpreted |
| Event flows and timelines | Converted to C# scripts; the actions and queries are not implemented |
| Behavior trees and logic modules | Missing |
| Animation state graphs and animation events | Missing |
| Actor parameters and game data flags | Missing |
| Sound and voice | Missing |
| Camera animation, effects, other animation kinds, movies | Missing |

## What the converted flows need

Counted over the flowcharts: 45,644 action steps use 764 action names, and 10,863 switch steps use 198 query names. Six action names make up half of the action steps, 41 make up 80%, and 179 make up 95%. The most frequent are `EventTalk` (10,158), `EventWait` (5,058), `EventTriggerSetGameDataBool` (3,058), `EventMoveToTargetPosCamera` (2,086), `EventPlayAS` (1,673), and `EventPlayerPlayASForFlowchart` (1,493). The most frequent query is `EventQueryIsGameDataBool` (3,017). The timelines add 11,800 clips with 94 distinct action names.

The scripts and timelines name 2,137 animation states, 240 camera scenes, and 171 sounds, under the parameter names listed in `resources.json`. Those lists come from parameter names, so a resource named another way is not in them.

## Order

1. Text to locale files. Done: [Game text](godot-project.md#game-text).
2. Event flows to C#. Done: [Event scripts](godot-project.md#event-scripts).
3. The resources a converted flow names, one exporter at a time, starting with what the first flows need.
4. Behavior trees. A reader, a small C# tree runtime for the built-in nodes (sequences, selectors, simultaneous), and a stub per game node class, implemented one actor at a time.

Generated scripts come from the user's dump. Like models and text, they stay in the generated project and are never committed.
