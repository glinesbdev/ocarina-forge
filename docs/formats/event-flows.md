# Event flow files and dialogue calls

## Dialogue calls

- `EventTalk` has `MessageId`, `ChoiceNumber`, and `ChoiceLabel1` onward.
  An answer's text is in the same message file under the label number in four digits.
  In `Npc_Kokiri_008_Child`, labels `0001` and `0000` are the two answers, and case 0 of the following `EventQueryTalkChoice2` goes to the first.
- `EventQueryIsGameDataBool` takes case 0 for a set flag.
  `EventQueryIsGameDataInt` takes 0, 1, or 2 for less than, equal to, or greater than its `Value`.
  `EventQueryPlayerIsChild` takes 0 for a child, and `EventQueryIsOnRecentTalkFlag` takes 0 for a repeat talk.
  The last three are from outside notes. Less and equal or greater were seen in the game for the number (2027-01-01); the other two have not been checked by Forge.
- **A changed flag is asked for a frame later.**
  In the frame in which a flow sets a flag, or sets or adds to a number, a question about it still gets the old value.
  Seen on 2027-01-01 (nightly-2083): a talk that added one to a number and asked for it at once was one behind, and took the way for "fewer than three" at the third talk.
  The game's own flows have a line or an `EventWait` of 1 or 2 `Frames` in each of the 64 places where they ask for what they have just changed.
  Between a question and the step that reads its answer they change flags with no pause (7 places).
  Forge writes a pause of one frame after an author's step that changes a flag, a number or a quest, and before an author's check where the game's steps have just changed its flag.
  It writes none between a question and its answer.
- Message tag `0:4` starts a page.
  `0:3` sets a colour by a u16 index, with `FFFF` to return.
  Tags in group 2 carry a value name as a u16 length and ASCII.
  `201:13` appears before item names, so it is treated as grammar and ignored.

## Event flows

`Event/EventFlow/<name>.bfevfl.zs` is a little-endian `BFEVFL` file, version bytes `00 04 00 00` in every file checked.
When Forge's reader was written, Longshot's modding API and `docs/dev` did not describe the layout.
At `816d23549` the header comment of `game/crates/content/src/evfl.rs` says how Longshot's flow patches rewrite a file (events moved past the old relocation table, then a new table) and cites the [evfl](https://github.com/leoetlino/evfl) library for the layout.
Both are GPL, so Forge takes no code from them.
The `modding-with-editor` and `v3.2.0` dumps hold 914 files: 653 with one flowchart and 261 with one timeline.
Thirteen names also have a `<name>.110.bfevfl.zs`.
Forge takes the highest number.
`Event/EventFlow/EventFlowFileEntry.Product.110.byml.zs` holds `Versions`, a map from name to `"110"` for exactly those thirteen names (read 2026-11-30), so the file the table names is the one Forge takes.

Pointers are u64 offsets from the start of the file.
A string is a u16 length and UTF-8.
A dictionary is `DIC `, a u32 count, then count + 1 entries of 16 bytes whose last eight point to the key; the first entry is the root.

Header: `FF FE` at `+0x0C`, a u32 pointer to the file name's characters at `+0x10`, u16 flowchart and timeline counts at `+0x20` and `+0x22`, and pointers to the two pointer arrays at `+0x28` and `+0x38`.

| Record | Size | Fields |
|---|---|---|
| Flowchart `EVFL` | 0x48 | u16 actors `+0x10`, events `+0x16`, entry points `+0x18`; name `+0x20`; actor, event, entry dictionary, and entry arrays at `+0x28` to `+0x40` |
| Actor | 0x38 | name, second name, argument name, action names, query names, parameters; u16 action and query counts at `+0x30` |
| Event | 0x30 | name; u8 type at `+0x08`; fields below |
| Entry point | 0x20 | variable dictionary `+0x08`, variables `+0x10`, u16 variable count `+0x1A`, u16 first event `+0x1C` |
| Timeline `TLIN` | | f32 duration `+0x10`; u16 actors, actions, clips, one-shots, sub-timelines, cuts from `+0x14`; name `+0x20`; actors `+0x28`, clips `+0x30`, one-shots `+0x38`, sub-timelines `+0x48`, cuts `+0x50` |
| Clip | 0x18 | f32 start, f32 duration, u16 actor, u16 action, parameters `+0x10` |

Event types, with u16 fields from `+0x0A`.
`0xFFFF` as a next event ends the flow.

| Type | Meaning | Fields |
|---|---|---|
| 0 | action | next, actor, action; parameters `+0x10` |
| 1 | switch | case count, actor, query; parameters `+0x10`, cases `+0x18` |
| 2 | fork | branch count, join event; u16 branch events at `+0x10` |
| 3 | join | next |
| 4 | sub-flow | next; parameters `+0x10`, flowchart `+0x18` (empty for the same one), entry `+0x20` |
| 5 | sub-flow switch | case count; parameters `+0x10`, cases `+0x18`, flowchart `+0x20`, entry `+0x28` |
| 6 | return | u32 value at `+0x0C` |

A case is eight bytes: u32 value, u16 next event.
A type 5 case matches the value a type 6 event of the called flow returns.
The meanings of types 5 and 6 were read from how their values pair up in the files; they have not been watched in the game.

A parameter list is a container: u8 type 1, u16 count at `+0x02`, a key dictionary at `+0x08`, then a pointer per item.
An item is u8 type, u16 count, and its values from `+0x10`: 0 argument (string), 2 int, 3 bool (nonzero is true), 4 float, 5 string, 9 float array, 12 actor identifier (two strings).
Those are the types seen in event parameters.
The reader also accepts int, bool, and string arrays as 7, 8, and 10.
An entry variable is eight bytes of value or a pointer to an array, a u16 count, and the u8 type; the flows hold ints and bools.

`EventTalk` and the balloon actions name their text in `MessageId` or `MessageID` as `<message file>:<label>`, the same string as the locale key.
Of 10,197 distinct keys in the converted scripts, 10 are not in the `USen` text.
Those listed in a check were in `Npc_Kokiri_001_Shop_Child`.
Timeline time units have not been measured.

### Adding and replacing lines by patch

What Forge's [conversation changes](../features/conversations-and-dialog.md) rest on.
Read on 2026-12-01 from Longshot `e58f22d68` (`content/src/evfl.rs`, `content/src/patch/parse.rs`, `docs/modding/files.md`) and measured on the `modding-with-editor` dump.

**How the two operations combine** (source; the doc says the same of the first two points):

- A `branch` moves to the new check everything that led to `before`: each step's next, each switch case, each fork branch (never a fork's join), each entry point, and the `next`, `then`, and `before` of the steps **earlier operations added**.
  The check goes to `then` while the flag is set and to `before` while it is clear.
  There is no check for a clear flag.
- Two checks put before one step chain: the later one comes first, and its clear side is the earlier one.
- Operations apply in order, and `next`, `before`, and `then` name a step of the flow or the `id` of an earlier operation.
  Patches of one flow apply in turn, each to what the one before made, so a later patch's check also moves an earlier patch's steps.
- An actor is found by its name alone, the first of that name.
  236 of the 640 flowcharts have two actors with one name.
- A number in `params` written without a fraction becomes an int, so a float needs one (`2.0`).

**Shapes that need no loop.**
An added step that leads to the step its own check is put before is led back to the check.
The order below keeps every route as meant, with `X` the game's step and `A` a flag that is always set:

| Change | Operations, in order |
| --- | --- |
| New steps while `F` is set, going past `X` or ending | the actions; `branch` before `X`, flag `F`, then the first action |
| The same, always | the actions; `branch` before `X`, flag `A`, then the first action |
| New steps that go on to `X` | first of all, `G`: `branch` before `X`, flag `A`, then `X`. The actions end at `X`; the check goes before `G` |
| New steps while `F` is **clear** | with `P` the first check or step at `X` so far: `Q`: `branch` before `P`, `A`, then `P`; `C`: `branch` before the first action, `F`, then `P`; `branch` before `Q`, `A`, then `C` |
| New steps that set a flag | after the last flag, an `EventWait` of one frame ([why](#dialogue-calls)) |
| A check of a flag that the game's steps before `X` have just changed | with `P` the first check at `X` so far: `Q`: `branch` before `P`, `A`, then `P`; an `EventWait` that ends at `P`; `branch` before `Q`, `A`, then the wait |
| Several changes at one step | all actions first, then each change's checks from the last to the first, each before the one so far |
| Changes at several steps | every `G`, then every action, then every check. A route that goes past one step into another names that step's `G` where it has one |

**Talk steps.**
9,949 `EventTalk` steps; 9,613 have only bool, int, float, and string parameters, so a patch can copy them.
9,937 have the same 22 parameters and 12 have two more.
Of the 349 flowcharts that check a flag themselves, 289 have a talk step to copy from an actor found by name, and 324 can set a bool flag.
A newer Longshot (read at nightly-2083) gives a flow that checks none the game's checking actor by itself, so a `branch` goes into every flow with an entry point.

**Text boxes.**
Over the 20,748 boxes of the `USen` event messages (split at tag `0:4`, tags removed): 10,493 hold one line, 9,108 two, 1,147 three, and **none more**.
The longest line is 73 characters, the 99th percentile 60.
What the game does with more is not known.

**Which conversations a character has.**
Its schedule's `EventEntry` names `EventSetting` rows, each a flow and an entry point ([below](registering-events.md#the-tables)).
Many states of the story name the same entry.

**Checked outside the game** (2026-12-01, Longshot `e58f22d68`'s `content` crate): Forge exported random changes at up to 16 steps in each of the 349 flowcharts (334 could take some), with lines, flag checks of both kinds, flag settings, and all three ways on.
Longshot applied all 23,364 operations of the files checked (14,016 of flows, 9,345 lines of text, 3 flags), 0 failed.
Forge's reader read each of the 334 written flows with the same 14,016 added steps, nexts, cases, entry points, and parameters as Forge's own model of the patch, and none of the added steps led round to itself.
9,345 added lines were read back from `USen`, `EUen`, and `JPja` (new labels in existing message files).

**Played** (owner, 2026-12-01, the same build, with only this mod switched on): a mod made with the dock, of one change at the switch `Event12` (`EventQueryHaveTalked`) of `Npc_Kokiri_012_Child`.
While a new project flag is clear, it says a new line, sets the flag, and ends the conversation.
Its patch is two actions and three checks (the shape for a clear flag).
The owner reported that it was working, without saying what was seen talk by talk.
The game's log shows the merged copies of the flow, the flag list, and `Mals/USen` being used, and no failed mod operation was found in it.

**Not tried in the game:** new steps that go on to the game's step, an always-on change made with the dock, several changes at one step or at steps that lead to one another, lines added at a fork, and a message file created in a language that lacks it.
A line in place of the game's behind an always-set flag, and a flag set by a flow, have also worked from hand-written patches ([test 1](#a-flow-patch-applied-and-played), [test 2](flags.md#a-flow-that-sets-a-new-flag)).

### The other operations

Read on 2027-01-01 from Longshot's text on flow patches at nightly-2083, and tried with its patch code on the 1.1.0 dump.

| Operation | What Forge uses it for | Needs |
| --- | --- | --- |
| `params` (`event`, `set`) | Another value in a step of the game's: a text, a pause, an animation, a flag | nothing |
| `switch` (`actor`, `query`, `params`, 2 to 8 `cases`) | A question's answers, and every check but that of an on/off flag | `content.patch.flowCalls` |
| `subflow` (`flowchart`, `entry`, `next`) | A gift, and steps that go back to one before them, which are a flow of the mod's own | `content.patch.flowCalls` |
| `entry` (`entry`, `to`) | Something at an entry point alone. `"@<entry>"` as a next step is where it led before | `content.patch.flowCalls` |
| `actor` | Who a new step is of, where the flow does not have them | `content.patch.flowCalls` |
| `case` (`switch`, `answer`, `to`) | Something at one answer of the game's alone | `content.patch.flowCase` |

- What comes after a step of the game's cannot be changed by itself: only through an entry point, an answer, or a check put before the next step.
- A value that is a list, an argument of the caller's or an actor cannot be set.
- A patch's steps cannot lead back to one before them, since an operation names only those that are there.
- **637 of the 640 flowcharts can be changed.**
  `Meet_GreatFairy`, `SubEvent_GetGlassTruth` and `DungeonHint_CommonModule` have no entry point.
- 612 events, in 49 flows, are in a round of the game's own.
- 392 flows have a talk step.
  In the others a line is said with [the step that takes any speaker](#the-talk-step-that-takes-any-speaker), by Navi where nobody is named.

**What the game asks and does** (actor, call, and its uses in all flows):

| What | Call | Case 0 |
| --- | --- | --- |
| Rupees he has | `PouchSystemActor` `EventQueryHasRuppe {Value}` (the game's spelling) | has at least so many (seen in the game) |
| Something in his bag | `PouchSystemActor` `EventQueryIsExistInPouch {Actor, Num}`, 155 uses, always `Num` 1 | has it |
| A number | `GameDataActor` `EventQueryIsGameDataInt {GameDataName, Value, Index: -1}`, 277 uses | less; 1 is equal, 2 is more |
| His age | `Player_Event` `EventQueryPlayerIsChild`, 269 uses | a child |
| Give or take rupees | `PouchSystemActor` `EventTriggerIncreaseRupee {Value}`, 22 uses, below 0 takes | |
| Set a number | `GameDataActor` `EventTriggerSetGameDataInt`, 196 uses; `EventTriggerAddOrSubGameDataInt` adds | |

Round the rupees the game shows their count: `UISystemActor` `EventOpenRupeeDisplay` before, `EventWaitStableNumDisplay` and `EventCloseRupeeDisplay` after.

### The other operations, played

In the game (owner, 2026-12-31, nightly-2083), with a mod made by hand:

- A question with two and with three answers before a talk's own words, asked by `Npc_EventStarter`, with its texts in a message file of the mod's own.
- A gift inside a talk (`Dm_SY_GetInEvent`, entry `GetInEvent_NotTurn`), once, by a flag.
- `params`: another message, a pause three times as long, another animation of Link's.
- `case`: one answer of the game's question sent to a line of the mod's.
- Lines after a sign's text, in a flow with no check and no character: said by Navi, or from a second flow made from the game's.
  Said by the sign's own actor they held up the key presses.
- A check of the purse with two lines.

### What Forge writes for them

Checked outside the game on 2027-01-01, with the 1.1.0 dump: Forge put random changes of every kind at steps, answers and entry points of all 637 flows, several at a place and inside one another, and Longshot's own patch code applied them.
In the last run that was 49,917 places with 539,989 operations and 3,219 flows of the mod's own; 5,897 more Forge left out before, with the reason, most because they would have gone round or were never reached.
Longshot refused none, each written flow read back by Forge's reader was the one Forge shows, and none goes round without a text that waits for the button.

### Navi's speech balloons

Read on 2026-12-02 from the `v3.2.0` dump.
A flow step `Npc_Navi.EventNaviRequestBallonMessage` has an `Index` (185 uses, 165 distinct values up to 499) and no message id.
The text is in `Mals` `EventFlowMsg/NaviChat.msbt` (245 labels, `Near_*`), named by an entry of `Pack/NaviBallonMess.pack.zs`: 246 files `Game/NaviBalloonMessageParam/<Name>.game__navi__NaviBalloonMessageParam.bgyml`, each with a `LabelList` (labels and a proportion), a `ConditionList` (a game flag and a condition type), a `Priority`, and a Japanese `Name`.
Example: `HyruleCastle002` has the label `Near_1303` ("He's not gonna budge...") under the flag `HavePlayedEvent.HyruleCastle_FoundBySecurity`, named "after talking with the gate guard soldier", and `Npc_Hylia_Soldier_009_Child` `Event79` (`Index` 164) is where the owner heard it.
**How `Index` finds an entry is not in the dump** (checked again 2026-12-02: the entries hold no number, `Index` reaches 499 against 246 entries, no `GameDataParamInt` is 164, the game image has no table of the entry names or their CRC32, and no game data array has about 500 places; only a shared flag links them, as `HavePlayedEvent.HyruleCastle_FoundBySecurity` does for this flow and `HyruleCastle002`, which holds for 20 of 188 balloon steps at best): it is not the entry's place in the pack (2), its place among the sorted names (158 for that entry), a Murmur3 or CRC32 order of the names, or the order of the `Name` field.
The `Index` values look like numbers of an enumeration (the shop's are 1 to 8).
Replacing a line is a texts patch `set` on its label in `EventFlowMsg/NaviChat.msbt` (the same shape as any text patch, and it was checked to pass the patch checker); the label may be used by other entries, so it can change more than one balloon.

### A character's own text balloon

Read on 2026-12-02 from the generated `events/Npc_Kokiri_013_Child.cs`: the short "Near" line a character shows over their head is the flow action `Npc_EventStarter.EventTriggerBalloonMessage` (parameters `IsChallenge` false, `DisplayFrame` 180, `IsIgnoreDisplayKeepDepth` false, `IsDisplayInTerror` false, `NotOverriddenByInterestBalloon` false, `MessageID` `EventFlowMsg/<flow>:Near_01`), not `EventTalk`, which opens the dialog box.
Its steps end the flow (`Next` -1).
Forge adds one as a patch `action` step with a new label in a texts patch; whether the game shows a balloon step that Longshot added, and what it does when the step is followed by a talk step, **has not been tried**.

### Sizes and shapes seen

Read on 2026-11-30, newest file of each of the 901 names (640 flowcharts, 261 timelines):

- Flowcharts hold 72,048 events (median 69, 95th percentile 377, largest 783) and 5,350 entry points, of which 5 declare variables.
  3,410 parameters take an argument by name.
- 3,666 forks, 8,752 sub-flow calls (3,835 to another file), 886 sub-flow switches, 568 returns.
- 962 action and query names in flowcharts, 94 action names in timelines (50 of them only there).
  Each parameter of a name has one literal type wherever it is used, so a typed list of calls can be read from the flows.
- 68 of the 198 queries have a case value above 1, up to 99.
  11,530 switches (sub-flow switches included) have at most 43 cases each, 8 of them more than 32.
  A fork has up to 24 branches.
- Graph shape: 48 flowcharts have a cycle.
  414 flowcharts have a step other than a join that two or more steps lead to (4,191 such steps).
  Every event is reached from an entry point, 4,821 from more than one.
  From one entry point (following next steps, cases, branches and joins, not sub-flow calls) the reachable events number: median 10, 95th percentile 44, 99th 76, largest 277.
- Actor records: 1,359 have a second name, 222 an argument name, and 6,313 have a parameter list, each of those with `EventMemberCreateMethod`, `IsBindNearestActor`, `IsGrounding`, `IsWorld`, `UseEventModelAnime` and `UseEventAS`; others add equipment and binding keys.
  581 distinct actor names.
  Forge's reader returns these, and its C# conversion keeps only the two names.
- 349 of the 640 flowcharts (52,596 of the 72,048 events) have the actor `GameDataActor` with the query `EventQueryIsGameDataBool`, which a `branch` of an older Longshot needed ([a newer one does not](#the-other-operations)).
  Of 43,866 action events, 7,304 have a parameter that is not a bool, int, float or string (arrays, arguments), which a flow patch cannot write.

### Node definitions

`AI/`, `Logic/` and `Sequence/NodeDefinition/Node.Product.111.aidefn.byml.zs` are dictionaries from a node name to `Inputs` and `Tags` (5,531, 523 and 433 names).
`Inputs` is a dictionary by type (`Bool`, `Int`, `Float`, `String`, `Vector3`, and C++ type names), each holding parameter names with a `default`.
All 962 flowchart call names and all 94 timeline action names are defined there.
Their tags separate them (`EventNode`, `EventQuery`, `EventTrigger`, `AIScheduler`, an `EventColor_*`), but only one of the flowchart names has any `Inputs`, so an event call's parameters are not listed there.

### A flow patch applied and played

On 2026-11-30 a mod of one `flags` patch (a new `bool` with `default` true), one `flow` patch of `Npc_Kokiri_012_Child` (two `action` steps of `EventTalk`, each behind a `branch` on that flag), and a `texts` patch for `USen` and `EUen` (two new labels) was applied to the `modding-with-editor` dump's files with the `content` crate of Longshot `e58f22d68`.
Forge's `mod/` folder export had written it, with no warning.

- All nine ops applied.
  The flag was appended with `DefaultValue` true, `ResetTypeValue` 0 and `SaveFileIndex` -1.
- Forge's reader read the patched flow: 61 events became 65.
  The new events are named `<mod id>.<op id>`.
  Each `branch` is an `EventQueryIsGameDataBool` switch with case 0 to the new step and case 1 to the step it was put before.
  Only the two steps that led to those (`Event12`, `Event2`) changed.
- Every `EventTalk` parameter of this flow is a bool, int or string, so a copy of one with another `MessageId` is a complete `action` op.
- The new labels were added, and the message file's other texts and the archive's other files came out unchanged.
- **In the game** (owner, 2026-12-01, the `mod-api` build `e58f22d68` on Windows, the mod added by hand to a profile that holds three other mods): the new first line showed.
  So a `flow` patch's `branch` and `action` run, a new flag with `default` true reads as set to the flow, and a `texts` patch's new label is shown.
  The game's log shows the merged copies of `Mals/USen`, `GameDataList`, and the flow being used, and no failed op was found in it.
- The second pair (the repeat talk line) has no report.

The flow's talk entry, for a new game by Forge's reading: `EventQueryHaveTalked` (case 1, not yet) leads to the first greeting `Event7`; else a talk that is not a recent repeat says `Event32` and then one of two tips, and a recent repeat goes to the tips directly.

### A flow under a new name

On 2026-12-01 a copy of `NpcSecurityGuard.bfevfl` (2,968 bytes; entry `Talk` calls `InitTalk#InitTalk`, then one `EventTalk` of `Npc_EventStarter`) was made under the name `NpcForgeEvTest04`, a name of the same length that the game has no flow of.

- In this file one string is the header's file name (u32 at `0x10`), the flowchart's name, and its key in the flowchart name dictionary (pointer at `0x30`).
  Changing its characters changes all three; no offset moves.
- A one-name dictionary's tree node holds the lowest set bit of the name, counted from the last character.
  Both names give bit 2, so the lookup (Longshot's `evfl.rs` reading of it) finds the new name unchanged.
  Another new name may need that number rewritten.
- One message label was changed the same way, to a label a `texts` patch adds, so that the copy's line differs.
- Compressed with dictionary 1, as the game's flow is, and put in `romfs/Event/EventFlow/` of the mod.
- The mod also registers two events (both tables) and points two characters' talk at them: one names the new file, the other, as a control, the game's own flow.
- Longshot `e58f22d68`'s code applied the patches and its flow code read the new file (a probe step added); Forge's reader showed the new name and label.
  15 bytes differ from the game's file.
- **In the game** (owner, 2026-12-01, the same build, with only this mod switched on): both characters' talk worked, the one that names the new file and the control.
  The log shows `NpcForgeEvTest04.bfevfl.zs` read from the mod's `romfs/` as the map loaded, and "1 added files estimated" for the resource size table.
  So **the game loads an event flow of a name it does not have**, registered by both rows, with nothing more.
- Such a copy is the game's file, edited: it must not be shared.

### Writing an event flow

`EventFlowWriter` (`Forge.Import`) writes a `BFEVFL` file from nothing.
The layout was read from the game's files, and checked by building each of them again from what Forge's reader finds: **597 of 653 files with a flowchart come out byte for byte the same** (2026-12-24).
53 differ only in an actor's `+0x34`, and 3 in length (`Dm_SY_Get`, `LinkSleepInBed`, `Dm_SY_Ocarina`).

- Header: version `00 04 00 00` at `+0x08`, `FF FE 03 00` at `+0x0C`, u16 at `+0x16` the first block's offset, u32 at `+0x18` the relocation table's offset, u32 at `+0x1C` the file's size, name dictionaries of the flowcharts and timelines at `+0x30` and `+0x40`.
- Flowchart: u32 at `+0x04` the string pool's offset, counted from the flowchart; u16 at `+0x12` and `+0x14` all actions and all queries.
- Actor: u16 at `+0x34` the entry point it belongs to, or `0xFFFF`; u16 at `+0x36` is 1.
- Entry point: `+0x00` the list of sub-flow calls and u16 at `+0x18` its count.
  24 bytes are kept free for each entry.
- A switch's cases are written before its parameters.
  A parameter's texts follow the parameter, and are not in the pool.
  The pool is sorted by the names' bits, the lowest first, as the dictionaries are.
- The relocation table lists a null pointer too for an actor's actions and queries, the header's timeline array, and an entry's `+0x00` and `+0x10`; it does not list one for missing parameters, or an item's `+0x08`.
  Its section is as long as the file up to the pool's end, rounded up to 2.
- A fork's branches end with no next event (all 11,858 in the game do); the join is named by the fork only.

**Seen in the game** (owner, 2026-12-24, nightly-1759): a flow written from nothing, with forks in it, was loaded and played to its end.

### The talk step that takes any speaker

`EventTalkWithSpeakerName` of `GameSystemActor` opens the game's text box without a character being there.
`SpeakerActor` is an actor's name, and the game's names of people are the labels `<actor>_Name` of `ActorMsg/Npc` (for [an actor with a name to show](texts-and-ui.md#the-name-over-the-text-box); in the owner's run a made-up actor with only such a label added got no name in the box) and `MessageId` is `<message file>:<label>`.
The game uses it once, in the flow `Npc_Hylia_MN_0XX_Default_GoBackHome`.
`GameSystemActor` also has `EventWait` (`Frames`, `IsWaitEnd`), and `GameDataActor` has `EventTriggerSetGameDataBool` and `EventTriggerSetGameDataInt` (`GameDataName`, `Value`, `Index` -1).
**In the game** (owner, 2026-12-24, nightly-1759): the box opened with a mod's own text, the event waited for the button, and the count flag reached the script; the check before the flow's first step skipped its `InitTalk` without harm seen.

### A conversation written from nothing

What a conversation of the mod's own is made of ([the feature](../features/your-own-conversations.md)), read from the game's flows on 2026-12-26.
**Not seen in the game as a whole**; the parts marked "played" were in a hand-made test mod the owner played.

- A talk is a row of `EventSetting` (`FlowchartFileName`, `EntryPointName`) and the row of the same name in `GameAnalyzedEventInfo`; a character's schedule names the row ([registering events](registering-events.md)).
  Copied from `Npc_Kokiri_010_Child_C1_T`, a plain talk (played).
- **`SubFlowList`** of `GameAnalyzedEventInfo` names every flow the event can lead to through its calls, and the flows those call in turn, without its own; sorted by name.
  Checked against the game: of 2,380 rows of `EventSetting`, 2,037 have a list and a readable flow, and following the calls from the row's entry point gives the same list for all 2,037 (4,633 names).
- `Npc_EventStarter` is whoever Link talks to.
  An event waits for every actor its flow names, so a flow that a script starts must not name it: such a conversation is a second file.
- **Beginning:** a call of `InitTalk` / `InitTalk` with `Arg_Turn` 4 and `Arg_Greeting` 4, as most of the game's talks have, turns the two to each other.
  The test mod called `InitTalk_KokiriOnly` there, so the general one is unseen in a mod.
  Without a character it is `Common` / `AirStartUp`, as in a [cutscene](../features/cutscenes.md#the-event-behind-a-cutscene).
- **A question:** `EventTalk` with `ChoiceNumber` and `ChoiceLabel1` to `ChoiceLabel4` (numbers of texts in the same message file, under the label in four digits), then a switch of `EventSystemActor` named `EventQueryTalkChoice2`, `3` or `4`; case 0 is the first answer (played with two).
  There is no query for more than four.
- **The hour:** a switch of the actor `EventWorldManagerController` named `EventQueryIsCurrentTimeInSpecifiedTimeRange`, with `StartTime` and `EndTme` (the game's spelling), both whole hours as Int32, 0 to 24.
  Case 0 is inside, case 1 outside.
  An end before the beginning is the next morning (21 to 4).
  The game asks it 83 times (all flows read on 2026-12-31), and it worked in the game from a mod's own flow (nightly-2083, the same day).
  `ChoiceCancelNo` is the answer for the button that goes back, counted from 0 (inferred: the game's two-answer questions have 1, the "no").
  The longest answers of the game in `USen` have 24, 25 and 26 characters beside one, two and three others.
- **Giving an item:** a call of `Dm_SY_GetInEvent`, entry `GetInEvent_NotTurn` with a character and `GetInEvent_NotTurn_NotNpc` without, with the item's actor name.
  The item is a row of `PouchActorInfo`.
  A row with `BottleItem` is what is in a bottle, and nothing in the call says which; one with `IsAutoSaveAfterGet` saves the game.
  The name is the one of [the thing Link holds up](items-and-shops.md#what-link-wears), which for a sword, a shield, a tunic, boots or a mask is not the thing itself: with `Weapon_Shield_Deku` the game closed as Link reached for it (seen 2027-01-01, nightly-2083).
  `EventCreateShowItemFromActorFileName` makes that thing and `OneShotShowItemInvalidateShadow` takes it without asking whether there is one.
  All 79 names the game's own calls give are of things with the animations `Item_Common_Animation` (`AnimationResources` in `RSDB/ActorInfo`), and none begins with `Weapon_` or `Armor_`; its Deku Shield is `Obj_Shield_Deku`.
  The game keeps the first 31 characters of the name (read from its code), so a longer one is not found.
  A query about the bag (`EventQueryIsExistInPouch`) names the thing itself, `Weapon_Shield_Deku`.
- **Flags** are set by `GameDataActor`'s `EventTriggerSetGameDataBool` (played) and `EventTriggerSetGameDataInt`.
- **Starting by itself** is as with a cutscene: an `EventRequestActor` in the map and a [logic module](behaviour-and-logic.md#a-logic-module-written-from-nothing) that asks for the event while a flag is on.
  A big map is loaded in pieces of 160 m, so each piece with actors in it gets one; the first to ask turns the flag off.
