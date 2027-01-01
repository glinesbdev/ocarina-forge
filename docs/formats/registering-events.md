# Registering and starting events

Read on 2026-11-30 from the `v3.2.0` dump.
What the game requires for an event to run is partly known ([the test of new rows](#new-rows-for-existing-entry-points)).

## New rows for existing entry points

On 2026-12-01 a mod was applied after the two test mods above, with the same code.
It registers two events by new row names and has two child Kokiri Forest characters ask for them:

| | Case A | Case B |
| --- | --- | --- |
| Character | `Npc_Kokiri_009_Child` | `Npc_Kokiri_010_Child` |
| `rows` add to `EventSetting` | `ForgeEvTest3_A`, `from` the character's `_C1_T` row with `EntryPointName` `AfterDekuClear` | `ForgeEvTest3_B`, likewise |
| `rows` add to `GameAnalyzedEventInfo` | none | the same key, `from` the same row |
| Schedule (`ops`) | `DefaultSchedule/EventEntry/0/EventName` set to `Work/Event/EventSetting/<row>.engine__event__EventSettingParam.gyml` | the same |
| `flow` and `texts` | after the entry's talk set-up, a new line and the end, so that none of the entry's late-game steps run | the same |

Every op applied.
The tables kept their key order and their own rows, each new row differs from its source only in the key (and, in `EventSetting`, the entry point), and only the talk event changed in each schedule.
Both actor packs name the loose schedule file in `Components/AIScheduleRef`.

**In the game** (owner, 2026-12-01, the same build, with the two earlier test mods on):

- **Case B showed its line.**
  So a row name of a mod's own, named by a schedule, starts a flow's entry point.
- **Case A did nothing:** the talk was skipped, every time.
- The game's log shows the merged copies of both tables and both schedules being used, and `Npc_Kokiri_010_Child`'s flow read as the map loaded.
  `Npc_Kokiri_009_Child`'s flow was never read.
- The cases differ in **two** ways, so this run alone left the cause open: the `GameAnalyzedEventInfo` row, and the character.
  Case B's default state also has an `OnNearPlayer` event (the game's `_D_N` row, in the same flow), which may be why that flow was loaded.
  In case A the renamed event was the only one of its default state.

**The follow-up** (owner, 2026-12-01): the same mod with the analyzed row swapped (A has it, B does not), under new row, flag and text names, with only this mod switched on.

- **Case A showed its line.**
- **Case B's talk was skipped.**
- The log shows both flows read as the map loaded.
- So **a new event row needs a `GameAnalyzedEventInfo` row.**
  Each character's talk ran when its new event had the row and was skipped when it did not.
  Having the flow loaded is not enough (case B, follow-up).
  A copy of the source event's row was enough.
- Without the row, a flow nothing else named was not read at all (case A, first run).
- Not known: which of the row's fields the game reads, such as `SubFlowList` for a flow of a new name.

## The tables

`RSDB/EventSetting.Product.<version>.rstbl.byml.zs` (2,380 rows, keyed by `__RowId`) names what an event plays:

| Field | Rows | Value |
| --- | --- | --- |
| `FlowchartFileName` | 2,319 | `Work/Event/EventFlow/<name>.evfc`, the flowchart `<name>.bfevfl` |
| `EntryPointName` | 2,038 | An entry point of that flow |
| `TimelineFileName` | 90 | `Work/Event/EventFlow/<name>.evtm` |
| `SubTimelineNames`, `TimelineFileNameSyncMovie`, `MovieFileName` | 87, 12, 229 | Further timelines, and a movie in `Event/Movie` |
| `EventSettingComponentList` | 2,380 | How it runs, such as `NPCTalkNoPause` or `NPCNear`: a file in `Event/EventSetting/` naming game function, priority, and non-member settings, with a `$parent` |
| `EventXLinkSetting` | 2,380 | [Which sounds the event knows](sounds.md#which-sounds-an-event-knows) (`SLinkUserName`), and the same for effects (`ELinkUserName`) |
| `EventSoundSetting` | | A file in `Event/GameEventSoundSetting`: which of the map's sounds are lowered, and whether the sound system begins with the event |
| `EventBaseSetting`, `EventEffectSetting`, `ExtraResources`, `StartWaitFrame`, `EventFileType` | | Not looked into |

All 2,037 rows that name both a flowchart and an entry point resolve to that entry point in the newest file of that name.
282 name a flowchart and no entry point, and 61 name no flowchart.

`RSDB/GameAnalyzedEventInfo` has a row for each `EventSetting` row but one (`PlayOcarina_ReplaceEvent`).
It lists what an event uses, such as `SubFlowList`, `ChildEventList`, `VoiceBarsNameList` and `BgmNameList`, and how the player starts it (`IsPlayerEventStartWithDrawn` and others).
It looks like a table made from the flows.
In [a test](#new-rows-for-existing-entry-points), a new event ran only with a row here, even when its flow was loaded.

Of the 901 flow names, 703 are named by an `EventSetting` row, 186 more only as another flow's sub-flow or sub-timeline, and 12 by neither (movies' timelines and a few others).

Other places refer to an event either by the row's name or by a path `Work/Event/EventSetting/<row>.engine__event__EventSettingParam.gyml`.
No such file was found: the path names the row.

## What starts an event

| Where | How | Seen |
| --- | --- | --- |
| Actor schedules | `EventEntry` of a state (below) | 1,030 references in the loose schedule files, all to a row |
| Placements | `Dynamic` keys such as `RequestEventName` (740), `FirstEventName`, `NextEventName` (161 each), `NomralEvent` (87), `GetEventName`, `TalkEventName`, `OpenChainEvent` | 1,704 values under 20 keys name a row |
| Actor packs | `EnemyDictionaryParam/RematchEvent`, `NaviAttentionParam/HintEventName`, `ReplaceEventParam`, `SignboardParam/EventName`, `ShowItemReplaceEventParam`, `DungeonBossCommonParam`, blackboard string tables | paths or row names |
| `Event/ResidentEventList` | 20 global entries, such as item get, ocarina, bottle and game over events | |
| Game data and UI tables in `Bootup` | `TimerScreenEventTable`, `ScreenVisibleEventTable` | row names |
| AINB files | event row names as strings, 121 rows over 140 files | which node uses them was not read |

737 `EventRequestActor` placements (and 3 `EventProxyRequestActor`) have `RequestEventName`.
736 of the 737 are members of a logic group of their file (`AiGroups`), and none has a `Presence`, so the group's logic module is taken to be what asks for the event.
The 562 groups that hold one use 265 module names (the trailing four hex digits dropped), mostly named for one map or gimmick; 12 groups use a `Common_` module (`Common_LinkBedSet`).

## Schedules: states, conditions, and event entries

An actor's `AIScheduleParam` (315 loose files in `Component/AIScheduleParam`, 187 more in `Pack/AIScheduleParam.pack.zs`) has `DefaultSchedule` and often `ConditionalSchedule`, a list of states.
A state has `ActionSchedule`, `ConditionFlag` (a `Bool` or `BoolExp` name), sometimes `IsReverseCondition` or `IsResetRecentTalkFlagOnChange`, and `EventEntry`.

`EventEntry` is a list with `$type` `game__aischedule__` and one of `OnPlayerTalk` (680 over all 502 files), `OnNearPlayer` (409), `OnActorGathering` (84, with `NearEventName`, `TalkEventName`, `TargetAction`, `TargetActor`), `OnStepStart` (10), `EachFrame` (10), `ChasePlayer` (3).
All but `ChasePlayer` have a base file under `AISchedule/`.

Event rows for schedules are usually named `<actor>_<state>_<kind>`: the state `D` or `C<number>`, the kind `T` talk, `N` near, `GT` and `GN` gathering.
This is a naming habit and not a rule: of 886 such references in the loose files, the state tag matched the state's list position in 585.
172 rows are instead named `<hash>_<hash>_<hash>_...`: the first hash is the MurmurHash3 of the row's flow name (all 172), the second mostly of a quest step name (168), and the third matched an actor name in 38.
They look like per-step overrides in challenge flows.

`ActionType` and `ActionTimeDivision` are MurmurHash3 values of names.
Over the 502 files there are 13 action types, all of them named since 2026-12-31: `Wander1` (71 uses), `Sleep1` (18), `GoBackHome`, and `Action1` to `Action10`.
`ActionTimeDivision` is mostly `Always` or `Free`, with `Night` and `Noon`.

### A character's day

Read from the dump on 2026-12-31, and seen in the game the same day with days that Longshot's `schedule()` made (nightly-2083, Kokiri Forest).

- `DefaultSchedule/ActionSchedule` is the usual day, a list of actions; 73 of the 315 loose files have one with hours.
  An action of the division `Free` begins at `StartTime` (the hour) and `StartTime_Minutes`, and holds until the next one's.
  Before the first hour the last one of the evening still holds.
  `Always` holds at every hour, and `Noon` and `Night` are taken to be the day and the night; their hours were not looked for.
- Where it takes the character is a link of its placement, by the kind of the target:

| `ActionType` | What the character does | The placement's link |
| --- | --- | --- |
| none | Stays where it is placed | |
| `Wander1` | Walks its rail | its `Rails` |
| `Action1` to `Action10` | Goes to a place and does something there | `AnchorAction1` to `AnchorAction10` |
| `GoBackHome` | Goes home | `AnchorGoBackHome` (49 placements) |
| `Sleep1` | Goes to bed | `AnchorSleep` (18) |

- The anchors and the rail are the placement's, so all days of a character share one set of them.
- In `Setting`, `MovingAS` is the gait (`Run` for running) and `IsSleepInBed` lies in a bed of the game's (only Talon in Kakariko Village has it, and no `Npc_*` has a state named for it).
  `IsWarpToActionPos` beside it, in the action and not in its `Setting`, has the character there without walking.
  The game holds such a change back while Link is within the character's `NearPlayerDistance` (of its `NpcSpecialParam`), and while the place is in the camera's view with nothing in front of it.
  Both were seen in the game on 2026-12-31: with `IsSleepInBed` a character stands at the bed for about a second and then lies on top of the blanket, without getting into it.
- `ConditionalSchedule` has the days of the story, each with its flag.
  The last one that holds is the day, also when the flag changes while the character is there.
- In the game the characters left 2 to 3 seconds after the hour turned.
  One far from Link is not there at all; coming back, it is in its place.

**Longshot's `schedule()` with `actions` writes them into every state of the story too**, not only into the usual day, so they hold on the story's days as well (read back from an export on 2026-12-31).
With `states` alone the game's own days stay, and the mod's come after them.

### Steps of a quest that give a character a day

`RSDB/Challenge.Product.<version>.rstbl.byml` has, in the `Steps` of 23 of its rows, `Participants`: `ActorName`, `InstanceName`, `IsNotClipping` and `Schedule`.
While the step is, the character has that schedule in place of its own.
45 actors are named so, and their schedules are the 187 of `Pack/AIScheduleParam.pack.zs`.
What a mod changes in the character's own schedule does not reach them.
