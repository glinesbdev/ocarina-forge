# Game scripts, events, and flags: modifying the game's and writing new ones

Research and plan, 2026-11-30. Nothing here is implemented, and nothing was run in the game for it. On 2026-12-01 the first five of its [in-game tests](#in-game-tests-that-need-the-owner) were played, the fourth in part.

The questions: what in the dump (event flows, flags, schedules, AI and logic files, messages) can be read, shown, edited, and written back; what new scripts, events, and flags a Longshot mod can have; and how all of it can be offered both to visual tools, such as [Godot Orchestrator](https://godotengine.org/asset-library/asset/3209), and to code.

## The short answer

- **Reading and showing** is within reach for nearly everything. Flows and timelines are read already. Flag names are the main gap: the game's list stores hashes, and about half of the `Bool` names were recovered from the dump.
- **Changing the game** is narrower than reading it. Data files (event registrations, schedules, placements), text, and new flags have typed patches. An existing flow takes only two operations: add an action it already knows, and check a bool flag before a step.
- **New events have no API,** but the game finds them through data a mod can patch. New event names (rows in two tables, test 3) and a flow file of a new name (test 4) have run in the game. Forge has no flow writer.
- **Code in the game is Longshot TypeScript.** It can watch flags, actors, items, and maps, but cannot start an event or open the game's dialogue box, and cannot write anything while an event plays. C# in Godot never runs in the game.
- **No third-party tool can hold the game's flows as they are,** and logic drawn in one runs in Godot only.
- **Recommended:** one flow and flag model owned by Forge, stored as text, used by the exporter, the preview, a graph editor, and a C# builder; a small Godot API over the same data for Orchestrator, GDScript, and other tools.

## How to read the evidence

| Tag | Meaning |
| --- | --- |
| **game** | The owner reported it from the game (recorded in [formats.md](../formats.md)) |
| **dump** | Measured on the `v3.2.0` dump for this research |
| **source** | Read in Longshot's source at `e58f22d68` (upstream `mod-api` `816d23549` plus the local Windows fixes) |
| **doc** | Longshot's modding documentation at that commit |
| **forge** | Forge's own code or documentation |
| **web** | Read on a public page |
| **inferred** | A conclusion from the above that nothing states or shows |

Longshot calls its whole API a 0.x preview (doc). Upstream `mod-api` had moved to `af3e4d4073` by 2026-11-30. Its pages on event flows and content declarations showed no new function for events, flows, or flags (web, read through a summarising fetch).

## 1. What the dump holds, and what can be done with it

Details of the formats are in [formats.md](../formats.md#registering-and-starting-events).

| Content | Amount (dump) | Read today (forge) | Show | Change in a mod | Write path |
| --- | --- | --- | --- | --- | --- |
| Event flowcharts | 640; 72,048 steps; 5,350 entry points | Yes, converted to C# one way | Graph per entry point | Partly: [two patch operations](#changing-a-flow-that-exists) | Longshot `flow` patch; else a whole file |
| Timelines (cutscenes) | 261 | Yes, converted to C# | Tracks and clips | No patch (source) | A whole file |
| Event registrations (`RSDB/EventSetting`) | 2,380 rows | No | List with triggers | Yes | `rows` patch |
| Event triggers (schedules, placements, actor packs) | see [formats.md](../formats.md#what-starts-an-event) | Schedules and placements are read; event keys are not indexed | "What starts this" | Yes for schedules, placements, packs | `ops`, `placements` |
| Flags (`GameDataList`) | 26 lists; 11,292 bool, 1,259 int, 130 enum, 884 expressions | Bool, int, enum, expressions, by hash | Registry with names and users | Add only | `flags` patch |
| Schedules | 502 files | Rail walking only | States, conditions, actions, talk events | Yes | `ops` (Forge: **Edit a game file**) |
| Messages | 21,138 texts a language | Yes | Yes (`.po`) | Yes | `texts` patch (Forge exports it) |
| Behaviour trees, actor AI (`.ainb`) | 5,036 distinct files, all version `0x408` | No reader | Needs a reader | Only copies for a mod's new actors (doc, source) | Longshot `content.tree` |
| Logic and sequence modules (`.ainb`) | in the count above | No reader | Needs a reader | The graph: no patch (source). Adding a game group to a map: yes (game: bed and boss room) | `ops` on the map file; else a whole file |
| Node definitions (`aidefn`) | 5,531 AI, 523 logic, 433 sequence | No | Node names, categories, typed inputs | Not needed | |
| Animation state graphs (`.asb`) | 919 | No | Not examined | Not examined | |

Four findings shape the plan.

**1. An event is data all the way to its flow.** An NPC's schedule state names an event for talking and one for coming near; that name is an `EventSetting` row; the row names a flow file and an entry point. Placements name rows the same way (`RequestEventName`, `NextEventName`, and 18 other keys). All 2,037 rows that name an entry point resolve to one (dump). Every link in the chain is a file kind Longshot patches. In the game a new row also needed a `GameAnalyzedEventInfo` row ([test 3](../formats.md#new-rows-for-existing-entry-points)).

**2. A typed call catalog can be built from the dump alone.** Flowcharts use 962 action and query names, timelines 50 more. All are named in the node definition files, with category tags, but the definitions give no parameters for event calls. The flows do: each parameter of a name has one literal type everywhere it appears. So the names, parameters, types, seen values, and case numbers of every call can be generated (dump). What a call does stays unknown until observed.

**3. Flag names must be recovered.** Hashing the dump's strings named 53% of `Bool`, 13% of `Int`, 46% of `Enum`, and 55% of `BoolExp` rows ([table](../formats.md#recovering-flag-names)). Every flag a flow, placement, or schedule uses is named where it is used; the unnamed ones are shown by hash. Longshot's reference speaks of a name list it ships, but its source looks any name up by its hash (source), so no list limits which flags a script can reach.

**4. The current C# conversion cannot be the editing form.** It turns a flow into a step switch, drops step names into comments and actor parameters altogether, and nothing reads it back (forge). It is good for reading and for the preview.

### Writing files back

| File | Forge writes it today | Needed |
| --- | --- | --- |
| BYML (rows, schedules, placements, flags) | Yes, as typed patches or game copies | Nothing new |
| MSBT | Yes | Nothing new |
| BFEVFL | No | A writer. Acceptance without the game: read and rewrite all 914 files and compare |
| AINB | No | A reader first; a writer only if logic graphs are ever authored |

Libraries for the last two exist: [evfl](https://github.com/leoetlino/evfl) (GPL-2.0-or-later, says it reads and writes this game's version 4 flows) and [dt-12345/AINB](https://github.com/dt-12345/AINB) (GPL-2.0, supports `0x408`) (web). Longshot is GPL-3.0. Forge is MIT, so none of their code can be copied in. A Forge writer would be written from the format notes; a user may run those tools on their own.

## 2. What new content a Longshot mod can have

### Flags

| Want | Status | How, and limits | Evidence |
| --- | --- | --- | --- |
| New bool, int, uint, float, enum, string flag | Yes, **for the session only** | `flags` patch or `content.flag`. Not saved: it lasts from start to quit, the same in every slot. Only added, never changed or removed | doc, source (parser); game (a `bool` read by a flow, one set by a flow within a session, and kept over a load in the same run) |
| A placement shown by a new flag | Yes | A banner given `Presence` on a new, never set flag was gone. A pot and a rock appeared at once when a flow set their flag | game |
| A flow checking a new flag | Yes, bool, by a `branch` patch; any kind in a new flow | | game (`branch`, a flag that defaults to set, and one set during play); inferred for new flows |
| A flow setting a new flag | With the flow's own game data actions | | game (test 2) |
| A schedule state on a new flag | No helper. An `ops` patch adding a `ConditionalSchedule` state looks possible | | doc ("not yet"), inferred |
| A new compound condition (`BoolExp`) | The `flags` patch has no such kind. An `ops` patch adding a row to the list is untried; the rows are not kept in hash order | | source, dump, inferred |
| A saved flag | Only `bool64` flags keyed to the mod's own placements. Preview, permission `save.flags`, and the mod then plays in a separate save folder marked not vanilla-compatible. Other saved kinds are refused because they would move save offsets | | doc, source |
| A persistent value of a mod's own | Documented (`saveFlags` in `mod.toml`: up to 256 switches and counters, saved with the slot, read only by the mod's script), but **not working** in the tested build: nothing is saved ([test 6](../formats.md#a-flag-over-a-save-and-a-load)) | | doc; game and source (`e58f22d68`) |
| A persistent flag the game also reads | Not offered. The bridge (a session flag, a save flag, and a script that copies one to the other when it changes and back after a load) **failed** in the game because the save flag is not kept | | game (test 6) |

The last row matters most for custom quests. Until Longshot reports save slots to a mod's storage, new quests cannot be saved this way. Even then, its limits: a script writes only during play, so the value arrives at least a frame after a load, which may be after a map has decided what to place; changes are noticed by polling once a frame; at most 256 flags are watched, across all mods; a script writes bool and int only (doc, source).

The same limit applies to a **custom quest** made as new rows of `RSDB/Challenge` with a new step enum: the step would reset when the game quits, and no script can write an enum. Untried.

Writing a saved flag the game does not use is not a recommended way around this. Nothing shows which are free.

### Changing a flow that exists

Longshot's `flow` patch has two operations (doc, source: `patch/parse.rs` `read_flow_op`, `evfl.rs`).

- `action` adds an action step. The actor and the action must already be in that flow's tables. Parameters: at most 32, each bool, int, float, or string.
- `branch` puts a bool flag check before a step. Whatever led to that step leads to the check; set goes to any named step, clear goes on as before. The flow needs `GameDataActor` with that query.

Patches of several mods apply in turn and never conflict. A patch names only events, actors, and flags, so the mod holds nothing of the game's file. A `branch` also redirects the actions added before it in the same patch, so one that leads to the checked step makes a loop ([note](../formats.md#a-flow-that-sets-a-new-flag)).

| Want | With a flow patch |
| --- | --- |
| Add a step behind a flag | Yes |
| Add a step unconditionally | Yes, with a flag that defaults to set (game) |
| Skip a step | Yes: branch on an always-set flag to a later step (inferred) |
| Replace a step (other text, other values) | Yes: add the new action leading to the old one's next, then branch to it on an always-set flag (game: another line of dialogue) |
| Add a new actor, action name, or query | No |
| Switch on an int or enum, or any other query | No |
| Add a fork, a sub-flow call, or an entry point | No |
| Change a timeline | No |

Reach (dump): 349 of 640 flowcharts, holding 73% of all steps, have what `branch` needs. A new action is reached only through a `branch` or another new action, so the other 291 flowcharts cannot be changed this way at all. 8,753 of 9,949 `EventTalk` steps could be replaced by the method above. Two mods replacing one step would silently chain, the first winning.

Anything beyond this needs a whole changed flow file. Forge's existing "game files" option fits that: it works for the person who made it and **must not be shared**, because it is the game's file, edited.

### New events and how to start them

| Piece | Status | Evidence |
| --- | --- | --- |
| A new flow file in `romfs/Event/EventFlow/` | Longshot serves new files and gives them a size table entry. The game loaded and ran a new name ([test 4](../formats.md#a-flow-under-a-new-name)) | doc; game |
| Registering it: a `rows` `add` in `EventSetting` | Works, with a `rows` `add` of the same key in `GameAnalyzedEventInfo` (a copy of the source row). Without it the event did nothing, even with its flow loaded | game (test 3) |
| Calling the game's flows from a new one | The game's flows call across files 3,835 times. A new flow naming a game entry point copies nothing | dump; inferred |
| Start on talk or coming near | `ops` patch of the schedule's `EventName`. It applies to every placement of that actor, unless the mod makes its own actor (`content.actor`, preview) | dump, doc, inferred |
| Start from a placement | `Dynamic` keys such as `NextEventName` on exits | dump, inferred |
| Start from an area | `EventRequestActor` is worked by a logic group (736 of 737), so a copy of a suitable game group is needed. Forge adds groups already; which module suits a custom area is unread | dump; game (other groups); inferred |
| Start at map load or item use | Not examined | |
| Start from a script | No function (reference). The one internal request serves `world.travel` with fixed events | doc, source (not re-read) |

A useful consequence: **a new flow can wrap a game flow.** Point the schedule or row at the new flow, do something new, and call the original entry point as a sub-flow. This gets forks, new switches, and new actors without shipping any game file. A new flow name loads (test 4, an edited copy); a flow written from nothing, and one calling a game entry point from another file, are untried.

**Today, without new Forge code,** a project's `mod/` folder can already carry hand-written `flow`, `flags`, and `rows` patches (an `EventSetting` row added `from` a game row copies nothing), a changed schedule (**Edit a game file**), and scripts (forge). Only the new flow file has no tool. That makes most in-game tests cheap. Mods of these kinds were played after this research: [test 1](../formats.md#a-flow-patch-applied-and-played), [test 2](../formats.md#a-flow-that-sets-a-new-flag), [test 3](../formats.md#new-rows-for-existing-entry-points), [test 4](../formats.md#a-flow-under-a-new-name) and [test 5](../formats.md#a-script-that-hears-a-flag).

### Scripts (Longshot TypeScript)

Mostly not yet run in the game (doc). Test 5 showed flag watching, the write gate during a talk, and a flow reading a script's write ([result](../formats.md#a-script-that-hears-a-flag)).

| A script can | A script cannot |
| --- | --- |
| Read bool, int, uint, and enum flags; watch changes | Write enum flags (so no quest steps), floats, strings |
| Write bool and int flags, in play | Write anything during an event, movie, menu, or load |
| React to actors, items, maps, saves, songs, every frame | Hear which event starts or ends (only that the mode is `movie`) |
| Skip named events (`rules.skips`, preview) | Start an event, open the game's dialogue or choices |
| Draw its own UI, move the camera, hold input, spawn actors | Add an action or query name that a flow could call |
| Add actors, items, and behaviour components (preview) | Patch logic modules |

A flow can signal a script by setting a mod flag, which the script hears a frame or more later. The script cannot answer while the event is playing (game: test 5), so a flow cannot ask a script a question in the same event; the next one reads the answer. The one exception is Longshot's `ocarina.sung` flag, set by the game's side. A flag read during an event is a read, which no mode check blocks (inferred).

The write gate, the flow operations, the flag parser, and the save flag rules were re-read for this document. The rest of the table comes from a delegated reading of the documentation and was not checked again.

### AI and logic

- **Behaviour trees:** `content.tree` copies a tree of a mod's new actor and changes constants, links, and start nodes, or adds a limited set of the game's node classes. A tree reaches a script through flags. Never loaded in a game run (doc).
- **Logic modules:** no patch. Reusing game modules by adding their groups to maps works for some (game). Authoring new ones would need an AINB writer and a game test; not planned.

## 3. Visual tools and code

### What each kind of authoring can reach

| Written as | Runs in the game | Runs in Godot |
| --- | --- | --- |
| Flow data (Forge's model) | Yes, after export, within section 2's limits | Yes, in the preview |
| Longshot TypeScript | Yes | No |
| Godot C# or GDScript | **No** | Yes |
| A third-party graph or dialogue file | **No**, unless something converts it to the above | Yes |

### Orchestrator, the linked tool (web)

[Godot Orchestrator](https://github.com/CraterCrash/godot-orchestrator) by CraterCrash is a node-graph scripting language, a C++ GDExtension under Apache-2.0 (its logo is reserved). The Asset Library page 3209 offers `2.4.3.stable` for Godot **4.6**; for 4.7 the 2.5 line (`2.5.stable`, 2026-07-04) is the one to use, from GitHub or the new Asset Store.

| Matter | Finding |
| --- | --- |
| Files | Text `.torch` graphs (binary `.os` to be removed). No specification found; the format version differs between the 2.5 and main branches |
| Running | Compiled to its own bytecode in Godot. No export to another language |
| Extending | No custom node types. Public methods of C# global classes are expected to be callable (not tested); `async Task` methods are expected to be invisible, so waiting needs signals |
| Control flow | No fork or join node found. Switches are capped at 32 cases in its editor. Cycles outside its loops are rejected, and some merging branches are duplicated |
| Large graphs | Built on Godot's `GraphEdit`, which has an open slowdown report (about 280 ms a frame at 600 nodes on 4.7.1, [godot#123550](https://github.com/godotengine/godot/issues/123550)) |

Against the dump: 48 flowcharts have cycles, 414 have merging steps, there are 3,666 forks, and 8 switches have more than 32 cases. A conversion of the game's flows into Orchestrator graphs would be lossy or impossible for many, would follow a moving undocumented format, and could not be exported back.

### Other tools (web; not downloaded or run)

| Tool | License | Fit |
| --- | --- | --- |
| [Dialogue Manager](https://github.com/nathanhoad/godot_dialogue_manager) 4.2 | MIT | Text files for new conversations, with a C# wrapper. The best candidate for a converter into flows |
| [Yarn Spinner for Godot](https://github.com/YarnSpinnerTool/YarnSpinner-Godot), [godot-ink](https://github.com/paulloz/godot-ink) | MIT | Text dialogue in C#; the first calls itself work in progress, the second's 4.7 support is unconfirmed |
| [Dialogic 2](https://github.com/dialogic-godot/dialogic) | MIT | Alpha; custom events are GDScript |
| [godot-state-charts](https://github.com/derkork/godot-statecharts) | MIT | State charts as scene nodes, C# wrappers |
| [LimboAI](https://github.com/limbonaut/limboai) | MIT (art CC BY 4.0) | Behaviour trees; its C# use needs a custom engine build, so Forge should not require it |
| [Beehave](https://github.com/bitbrain/beehave), [Hengo](https://github.com/Henrique-Henrique/Hengo), FlowKit, Block Coding | MIT | GDScript behaviour trees, graphs, or blocks; Hengo and Block Coding call themselves unstable or experimental |
| [Questify](https://github.com/TheWalruzz/godot-questify) | MIT | Quest graphs; narrow |

No GPL or non-commercial license turned up among those read. Bundled dependencies were not audited.

### Options

| | Option | For | Against |
| --- | --- | --- | --- |
| A | A third-party tool is the editor | No editor to build | None holds the game's flows or exports to a mod; formats and extension points are not Forge's |
| B | Generated C# stays the source, parsed back after edits | Familiar to coders | Parsing free C# into a flow is open-ended; C# cannot run in the game |
| C | Longshot scripts only | One language, runs in the game | Cannot start events, show dialogue, or write during events; the game's flows stay closed |
| **D** | **Forge's own model; an editor and a code builder over it; a Godot API for other tools** | One representation, honest export checks, works with any tool that can call Godot | Forge builds and maintains an editor |

**Recommended: D,** with C's scripts as the second half of what runs in the game.

### The shared representation

The model is plain .NET in `Forge.Project`, with no Godot types, extending the records `Forge.Import` already reads flows into. Files are deterministic text (JSON), with editor layout kept apart so that moving a node does not change the logic.

```text
dump (generated, never committed)           the user's own work (shareable; names only)
  events/catalog/calls.json                   mod/flows/<Name>.flow.json    a new flow
  events/catalog/flags.json                   mod/flows/<Flow>.edit.json    changes to a game flow
  events/catalog/events.json                  mod/flags.json                new flags
  the game's flows, read on demand            mod/events.json               registrations and triggers
                                              mod/src/*.ts                  Longshot scripts
                                              mod/src/forge.generated.ts    typed names (not shipped if from the dump)
```

A change to a game flow is stored as operations that name its events, never as a copy of it. The effective graph is the game's flow with the operations applied.

| Export compiles | Into | Shareable |
| --- | --- | --- |
| Added, skipped, and replaced actions behind bool checks | `flow` patch, plus a `flags` patch for the always-set flag | Yes |
| A new flow | `romfs/Event/EventFlow/<name>.bfevfl.zs` written from the model | Yes, if authored and not copied from a game flow |
| Registrations and triggers | `rows`, `ops`, `placements` patches | Yes |
| New flags | `flags` patch or content declarations | Yes |
| Persistent flags | `saveFlags` and a generated bridge script (does not work on the tested build: [test 6](../formats.md#a-flag-over-a-save-and-a-load)) | Yes |
| Any other change to a game flow | A whole changed file | **No**, and the editor says so before the export |

The editor marks each change with the row it falls in, so the limits show while editing and not only at export.

**Code, at design time.** A C# builder writes the same model, for loops, generation, and review in a text editor. Shape only:

```csharp
var flow = Flow.New("My_Greeting");
flow.Entry("Talk")
    .If(Flags.Bool("Mod.MetSage"),
        yes: f => f.Call("Npc_Kokiri_008_Child", "SwordOnly_Choice"),
        no:  f => f.Talk("MyMessages:Hello").SetBool("Mod.MetSage", true));
```

**Code, in the game.** Longshot TypeScript in `mod/src`, with generated names for the project's flags and events, so a mistyped name fails in the editor. Longshot's own `mod types` writes the API's type definitions (doc).

**Preview.** The runtime interprets the model through today's `IEventHost`, so edited and new flows play like the game's. The generated C# stays as a readable view.

### Making everything available to other tools

Three levels. The first is the one that meets "anything in the dump or custom is available in Orchestrator and in code".

| Level | What a tool gets | Effort |
| --- | --- | --- |
| 1. See and call | An autoload with plain methods and signals over the model: list and play any flow, read and set any flag, look up text, find what starts an event, hear calls as signals and answer them. Typed constants for names. Flows exposed as Godot resources | Moderate. Works for Orchestrator, GDScript, C#, state charts |
| 2. Take part | A third-party graph handles calls the preview does not (an action's behaviour in Godot) | Small, on top of 1 |
| 3. Export from it | A converter from a tool's files into Forge's model | Per tool. Dialogue Manager text is the plausible one. Orchestrator graphs are not recommended |

Because a third-party graph runs only in Godot, level 1 and 2 are for previewing and for Godot gameplay. What must reach the game goes through the model or through TypeScript. Dump-derived data reached this way stays in the user's project.

### The graph editor

A `GraphEdit` plugin in the addon showing **one entry point at a time**: median 10 steps, 99th percentile 76, largest 277, where whole files reach 783 (dump). It must handle forks, joins, cycles, shared steps (4,821 steps belong to more than one entry), and sub-flow calls as links. The reported slowdown makes a test with the largest entry point the first task. Keep the plugin thin: C# editor plugins have an open assembly reload fault ([godot#78513](https://github.com/godotengine/godot/issues/78513)).

## 4. Phased plan

Phase 2 was started on 2026-12-01 with new session flags and actor conditions ([the Flags dock](../godot-project.md#flags)), then flow edits as `flow` patches that add and replace lines and set and check flags ([the Talk dock](../godot-project.md#conversations)), made as a list of changes at steps and not as a graph. Event rows, triggers, and a graph preview are not agreed or started, nor is anything else below. Persistent flags wait on Longshot.

| Phase | Content | Done when | Needs |
| --- | --- | --- | --- |
| **0. In-game spikes** | Hand-made mods for tests 1 to 8 below, with today's Forge `mod/` folder | Each has an answer in `formats.md` | Owner plays |
| **1. Catalog and reading** | Call catalog, flag registry with recovered names, event and trigger index, complete flow model and its JSON form, read-only graph view and cross references, level 1 API | Every flow and timeline loads into the model; each flag and event lists its users; Orchestrator calls the API in Godot 4.7.2 .NET | Nothing |
| **2. Changes without a new file format** | New flags (session, and persistent by bridge), flow edits as `flow` patches, event rows and talk or placement triggers, preview of the effective graph | An export passes Longshot's patch reader outside the game; the owner sees one of each | Tests 1 to 3, 5, 6 |
| **3. New flows** | BFEVFL writer, new flow authoring in the editor and the C# builder, wrap-a-game-flow | All 914 files survive read and rewrite; a new flow plays in the game | Test 4 |
| **4. Scripts** | Typed TypeScript names, templates for flag signals and own UI, custom actors with behaviour components | A generated mod passes `mod check` and `mod test`; the owner runs one | Test 5 |
| **5. Optional** | Dialogue Manager converter, AINB reader and read-only trees and logic, area triggers by logic group, timelines | Decided later | Demand |

Phase 1 is useful whatever the game tests show. Phases 2 and 3 should not start before their tests.

### In-game tests that need the owner

Cheapest first. Each should use a save that can be lost, on a build that applies typed patches.

1. **A flow patch:** a `branch` on an always-set new flag that replaces one `EventTalk` with another line. Answers: flow patches, new text in a flow, the replace method. **Played** 2026-12-01: all three work for the first talk's line ([result](../formats.md#a-flow-patch-applied-and-played)).
2. **A flag set by a flow and read again,** and a hidden placement that appears when its new flag is set (talk, leave, return). **Played** 2026-12-01: the flag was set and read, and the placements appeared at once, before any map load ([result](../formats.md#a-flow-that-sets-a-new-flag)).
3. **A new `EventSetting` row** pointing at an existing entry point, named by one NPC's talk entry. Answers: whether registration is only data. Repeat with and without a `GameAnalyzedEventInfo` row. **Answered** 2026-12-01: registration is data only, and takes both rows ([result](../formats.md#new-rows-for-existing-entry-points)).
4. **A new flow name:** a local copy of a small game flow under a new name of the same length (never shared), registered as in test 3. Then, with the writer, one that calls a game entry point. First part **played** 2026-12-01: it works ([result](../formats.md#a-flow-under-a-new-name)). The second waits for the writer.
5. **A script:** hears a flag a flow set; try a write during the event and just after. **Played** 2026-12-01: heard during the talk, the write refused there and taken after it, and the next talk read it ([result](../formats.md#a-script-that-hears-a-flag)).
6. **The persistence bridge:** save, quit, load; check the flag, an NPC condition, and a placement in the map being loaded. **Played** 2026-12-01 with a load in the same run: it **failed**, because the build keeps no save data of a mod ([result](../formats.md#a-flag-over-a-save-and-a-load)). Needs a Longshot change before a replay.
7. **A schedule state** added with a new flag as its condition.
8. **An area trigger:** a copied game logic group whose request actor names a new row.

### Open questions for the owner

1. For Orchestrator and similar tools, is it enough that they can **see and run** everything inside Godot (levels 1 and 2), or must graphs drawn in them end up **in the game** (level 3, tool by tool)?
2. Are edits to the game's flows that go beyond a patch acceptable as **mods that cannot be shared**?
3. Is a Forge graph editor acceptable as the main way to author flows that export?
4. Which Longshot build should this target, and may it be updated to the current `mod-api` first?
5. May persistent flags require a script with `storage` and write permissions the player must grant?
6. Is a Godot-side game that reuses these events a goal of its own, or is Godot only the editor and preview?

## What was verified, and what was not

**Measured on the dump** with a temporary .NET probe using Forge's readers: the counts of flows, steps, graph shapes, calls, parameter types, event rows and their entry points, trigger references, flag lists, name recovery, flag references, schedule contents, request actors, node definitions, and AINB versions. Schedule and placement counts are of the `v3.2.0` dump; the owner's projects use `modding-with-editor`, which lists the same game data and table versions and was not measured here.

**Re-read in Longshot** by the author of this document: the flow patch parser and writer, the patch applier's file kinds, the write gate, the flag patch parser, the flag lookup by hash, and the pages on flow patches, new files, the size table, content flags, save flags, and flag watching. **Read by a research helper and not re-checked:** events and hooks scripts can hear, skips, custom actors, behaviour components and trees, runtime limits, `world.travel`, and the upstream state.

**Web:** tool and library facts were read by research helpers from repository and store pages; the Asset Library entry 3209 and Orchestrator's license were read again directly. No tool was installed.

**Not verified** by this research: anything in the game (tests 1 to 6 were played later; the persistence bridge failed); that a flow Forge writes works; any third-party tool in this project; `GraphEdit` performance here; how any event action behaves. The "inferred" rows are reasoning, not results.
