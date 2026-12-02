# Dialogue editors as a front end for conversation editing

Researched 2026-12-01. The question: could an existing Godot add-on, or a visual dialogue tool, replace the [Talk dock](../godot-project.md#conversations) as the way to edit a game character's conversation? The Talk dock works but is hard to use, and a hand-written text format was judged clunky too.

Facts are from the projects' pages and documentation, read by research helpers, with release dates, licenses, and sizes re-read from the GitHub API, except where [tried](#tried-dialogic-and-sprouty-dialogs-2026-12-01). Lines marked *inferred* are reasoning. How comfortable a tool is to use cannot be judged this way.

## What a tool has to fit

- Forge can export, by [Longshot patch](../formats.md#adding-and-replacing-lines-by-patch): a line, a check of an on/off flag, setting one, ending the talk, and going on with the game's step. Each change hangs on a step of the game's flow. Choices, jumps, number checks, and new conversations need a flow file writer Forge lacks. Whatever a tool offers beyond that, the export has to refuse, naming where.
- The user's saved changes should hold their own text and the game's step names only, so they can be shared. A tool file that copies the game's lines in as context could not be.
- *Inferred:* a tool does not need C# support to be used this way. Forge reads what the user saved; the add-on's own runtime is only needed to play it in Godot. Resource files can be read from inside Godot, which both the dock's export and the headless export run in.

## Candidates

| Tool | How you edit | License | State | Saved as |
| --- | --- | --- | --- | --- |
| [Dialogic 2](https://github.com/dialogic-godot/dialogic) | Movable blocks with fields and drop-downs, or text; both in Godot | MIT | `2.0-alpha-20` (2026-07-21), 6.2k stars, 172 open issues; "alpha, there may be workflow breakage"; Godot 4.5+, with fixes for 4.7 | Text, `.dtl` |
| [Sprouty Dialogs](https://github.com/SproutyLabs/SproutyDialogs) | Node graph in Godot, with preview | MIT | `v1.3.1` (2026-11-24), active, 187 stars, 1 open issue; Godot 4.5+; C# untested | Godot Resource; node layout not read |
| [DialogueNodes](https://github.com/nagidev/DialogueNodes) | Node graph in Godot, preview, undo; copy and paste of nodes is a requested feature | MIT | 544 stars, 10 open issues; updated for Godot 4.6, 4.7 not stated; C# untested | `.tres`, structure read from an example |
| [Parley](https://github.com/bisterix-studio/parley) | Node graph in Godot; conditions are named "facts" | MIT | 2.1.0, 84 stars; Godot 4.4+ | Not found |
| [Arrow](https://github.com/mhgolkar/Arrow) | Node graph in a separate desktop app (Windows, Linux, browser) | MIT | `v3.1.0` (2025-07-30), 1.4k stars; no push since 2025-09 | JSON, described in its wiki |
| [Dialogue Manager](https://github.com/nathanhoad/godot_dialogue_manager) | Text only | MIT | 4.2.0, Godot 4.6+, C# wrapper; the store marks that version unstable | Text, `.dialogue` |

Set aside: Dialogue Manager has no visual editor. [Dialogue & Quest System](https://store.godotengine.org/asset/codingquests/dialogue-quest-system/) is new, marked unstable, and edits conditions in the Inspector. [GodoLog](https://github.com/TheMR2/GodoLog) has no release or documentation. StoryFlow Editor is a paid separate app. Orchestrator is a scripting graph that [cannot hold the game's flows](scripting-and-events.md#orchestrator-the-linked-tool-web).

## What was found about fitting them to Forge

**Dialogic 2**
- A line, `if` / `elif` / `else` with tab-indented blocks, `set {name} = value`, `[end_timeline]`, comments, labels, and jumps are documented. Comparing and setting `true` and `false` is not shown in an example (*inferred* from the expression rules).
- Custom blocks are supported, written in GDScript, with their own visual fields: a "go on with the game's step" block, and a block that marks which game step a change hangs on, look possible (*inferred*).
- Not found: a setting that hides blocks Forge cannot export (choices, jumps, characters, backgrounds, audio); defining its variables from a file, which project flags would need; whether a program-written timeline opens cleanly.
- It is a whole visual-novel system added to the user's project, far more than is needed here.

**Sprouty Dialogs and DialogueNodes**
- Graphs show branches at a glance. Both have conditions and variables; Sprouty also custom event nodes. DialogueNodes' example file holds text, links, a condition with true and false links, a variable set, and an end.
- Sprouty's file layout and how to add nodes were not read. DialogueNodes shows no way to add a node type.

**Arrow**
- Its nodes map closely: Monolog (text), Condition (true and false outputs on a bool), Variable-Update, and a branch ends where an output is unconnected. A program could write its JSON; scene entry, node positions, and unique ids are required.
- Not found: custom node types, hiding node types, whether a hand-written file is accepted, or previewing from a chosen node. It sits outside Godot.

## Showing the game's conversation

None of these knows the game's flows. *Inferred* design for any of them: Forge writes a file for one conversation, kept out of the mod, with a block or node per game step; the user hangs their own lines on it; Forge turns that back into [its edit file](../godot-project.md#conversations), which keeps step names and the user's text. A custom block could show the game's line by reading it from the dump, so that the tool's file need not hold it. Where a tool has no custom blocks, the file would hold game text and stays on the user's machine.

The largest conversations are large: one entry point reaches 277 steps. None of the pages read says how a tool copes.

## Tried: Dialogic and Sprouty Dialogs (2026-12-01)

`2.0-alpha-20` (GitHub's source archive, 6.2 MB) and `sprouty-dialogs-v1.3.1.zip` (0.7 MB), each in a throwaway project of its own, in headless Godot 4.7.2 .NET. Neither archive holds programs or native libraries. **Not seen on screen, and no conversation was played.**

| | Dialogic | Sprouty Dialogs |
| --- | --- | --- |
| Switched on | Yes | Yes |
| A file written by a program | A `.dtl` text timeline opens as 10 blocks matching its lines | A `.tres` resource built in GDScript opens with its 6 nodes, 4 connections, and texts |
| Saved again by the add-on | The text came out as written | The same nodes |
| Flags | Project setting `dialogic/variables`, name to default | Project setting `sprouty_dialogs/internal/variables`, each with `index`, `type`, `value`, `metadata` |
| Check of a flag | `if {Name} == false:` and `else:`, tab-indented blocks | A condition node, two outputs; a variable is type `40` with its name as the value |
| Marking the game's step | A comment block, or a custom block (not tried) | A comment node, which takes no connection; a custom node (not tried) |

- Both ask GitHub for newer releases each time their editor opens, and download one only on a click. Sprouty's update moves the old add-on folder to the recycle bin first.
- Dialogic's first headless `--import` ended in a segmentation fault. Switching it on afterwards worked, and later imports succeeded.

## Recommendation

Compare **Dialogic 2** (blocks) and **Sprouty Dialogs** (graph) by hand, the most promising of each style that run inside Godot. Judge how adding a line and a flag check feels. Forge can write a file either one opens, with its flags declared. Then test on the preferred one: can unused blocks be hidden, and can a game-step block be added. Risks: Dialogic is alpha and its maintainer reported little time; Sprouty is young.

If neither feels better than the Talk dock, the remaining route is Forge's own transcript or graph view over the edit file.

## Decision (owner, 2026-12-01): Forge's own workspace, no third-party add-on

Dialogic and Sprouty Dialogs looked good, but both offer features Longshot cannot run (choices, jumps, characters, audio), and users would ask for support on a third-party, alpha tool. So Forge builds its own.

**Why a custom view fits better** (from the flow format, [formats.md](../formats.md#event-flows)):
- An add-on file is a whole conversation the author owns. Forge's edit is a patch hung on a step of the game's graph (`branch` + `action`), which the add-ons have no idea of. Using one means a two-way converter that breaks when its format changes.
- What the add-ons are best at, choices and jumps, cannot be exported until a BFEVFL writer exists.
- The game's flows are graphs (72,048 events, 4,821 steps shared by several entry points, 48 flows with cycles). Only Forge can show the game's own lines around a change.
- Add-on flags and Forge's `mod/flags.json` would live in two places.

**Shape:** a **main-screen workspace** (an `EditorPlugin` with `_HasMainScreen`, a tab beside 2D, 3D, Script, Game, and Asset Store), not another dock. It reads and writes the same `mod/flows/<flow>.edit.json` and uses the same export. First view: a transcript of one entry point (median 10 steps, 99th percentile 76) with the game's lines read from the dump and never saved, the user's own lines in another colour, an add-line control between steps, and what the export cannot do greyed out with the reason. A `GraphEdit` view is only for the 277-step entry. Later tabs of the same kind: behavior or schedule editing and other event tools that cannot be C# or GDScript.

**Feature profiles:** Godot's Editor Feature Profiles (Editor > Manage Feature Profiles) list built-in main features (3D Editor, Script Editor, Asset Store, docks) and node classes. *Not checked:* whether a plugin's main-screen tab can be hidden or shown by a profile, and whether a profile can be shipped by the builder. The owner's own profile is named "Shamus".

**Later, once a BFEVFL writer exists:** wholly new conversations are programs, which is what the add-ons model; a converter from one could be reconsidered then.

## Design draft: the Dialog tab (2026-12-01, for review; nothing built)

Aimed at people who design, not code: cards and clicks, no text format. Takes its look from Dialogic (blocks on a vertical timeline) and Sprouty (cards joined by lines); the owner liked both visually and asked to iterate from them. Mockup shown in the session, castle-talk's one change.

**Layout** (editor theme, scales with the editor):
- **Left:** conversations. Search; the selected actor's conversations first; "My changes" with a count.
- **Centre:** one conversation as a vertical flow of cards. Game steps are grey and locked, with the game's line read from the dump (`USen`) and never saved in the mod. A game question (a switch, such as "talked before?") splits into lanes side by side, named for its answers.
- **Right:** inspector for the selected card: text with a live count against the box limit (73 characters a line, 3 lines at most), flag pickers that can declare a new flag in place, and a preview of the text box.
- **Top bar:** undo and redo, and a status that says "Ready to export" or lists problems. **No "Play from here"** (owner, 2026-12-01): Longshot has no hot reloading, so a change cannot be tried without an export and a game restart, and a button that suggests otherwise would draw complaints. The inspector's text-box preview is only the text laid out in boxes of the game's size.

**Cards the user can add** (the only ones offered; the export supports no others): **Say**, **Set flag**, **When a flag…** (on or off), **End**. Nothing for choices, jumps, or number checks is shown disabled or hidden-then-teased, so there is nothing to ask support about. Where a conversation or step cannot take a change (291 of 640 flows; 60 take no new line, 25 cannot set a flag), the "+" is absent and a note says why in plain words.

**How cards map to the saved model** (`ConversationEdit`, unchanged):
- A "+" sits on each line between game cards. Cards placed there are a `ConversationStep` for the game step after it.
- A **slot** (dashed frame) holds that spot's changes in the order tried, top to bottom, each headed "When <flag> is on/off" or "Always"; the fixed last row, "Otherwise", is the game's step. This shows "the first change that fits wins" without explaining it. Reorder by drag.
- A chain's last card says where it goes: **End**; **go on to the game's step** (the chain falls into "Otherwise"); or **skip the game's step** (the game card is shown struck through).
- The file stays `mod/flows/<flow>.edit.json`; the export is unchanged, so what was played still holds.

**Long conversations:** the largest entry has 277 steps (median 10, 99th percentile 76). Show the path with runs of untouched game steps folded ("12 game steps"), expanded on click, and draw only what is on screen. Plain `Control` containers with drawn connectors, not `GraphEdit`, whose slowdown at that size is the reported risk.

**Details to settle:** the user's text goes into all 16 languages unchanged (say so in the inspector); a loop warning like `PatchCheck.Flow`'s shows on the card; card words kept plain ("Say", not "action").

**Build order:** (1) read-only: the conversation as cards with locked game lines, folding, and lanes, tried on the 277-step entry; (2) editing: add, move and delete Say, Set flag, When, End, with undo through the editor's undo manager, saving the edit file; (3) the text-box preview and a problems list; (4) polish: drag, copy and paste, search within a conversation. Then the Talk dock can go. A wholly new conversation waits for a BFEVFL writer (ask first).

## Not verified

Everything about use and stability; playing a conversation; whether either tool works inside a project Forge generated; the file formats beyond what is said above; Parley's format; the Sprouty and Dialogic documentation pages not reached.
