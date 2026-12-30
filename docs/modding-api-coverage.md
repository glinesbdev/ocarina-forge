# Longshot modding API coverage of the missing event calls

What Longshot's modding API offers for each event call that Forge had not implemented, checked before building any of them. The **In Godot** column says what has happened since.

## What was checked

- **Calls:** the 39 distinct actions and queries reported as unimplemented in the Godot log of an event player session that ran `DoorOfTime` (2026-11-28). They are not every unimplemented call; flows use 764 action and 198 query names.
- **API:** the `mod-api` branch at `5c1cd9f5b` (2026-11-28): [reference.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/reference.md), the [modding guides](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding), and parts of the source for flag lookup and flow patches.
- **Counts:** action and switch steps in the converted flowcharts of the `modding-with-editor` dump. Timeline clips are extra.

Everything about the API here is what its documentation and source say. Nothing was run in the game.

## Limits on the whole API

- The API has no function that runs an event call by its name. The closest thing is a [`flow` patch](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md), which adds an action the flow already has, or a bool flag check, to a game flow. It changes what the game does, and gives Forge nothing to call.
- Writes (flags, player, actors) are taken only in play. During an event or cutscene they write nothing and return `false` ([writes.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/writes.md#when-a-write-lands)). So a mod cannot use them in the middle of the flows these calls come from.
- Script mods are a preview, and a build can lack a feature. A mod asks with `has("name")`.
- The owner's installed `editor-mod` build `806715ede` is older. An earlier run recorded `has("world.ray")` false there ([formats.md](formats/lighting.md#what-longshot-has-said-not-re-checked-on-a-dump-here)). The functions below have not been checked against it.
- Forge runs the flows in Godot, outside the game. An API function does not become available to Forge. What it gives Forge is a description of the behavior or the data behind it.

## Status

| Status | Meaning | Calls |
| --- | --- | --- |
| Yes | A documented function does what the call does | 2 |
| Partly | A function reads the data, or does something near it, with a named gap | 13 |
| No | Nothing in the API does it | 24 |

## Game state

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventQueryHavePlayedEvent` | 28 | **Yes.** `game.flags.get("HavePlayedEvent.<EventName>")` | Which case a played event takes is not verified | **Implemented** from the exported flag. Case 0 is taken as played |
| `EventQueryIsGameDataBoolExp` | 692 | **Partly.** The flags an expression reads can be read one by one; `longshot/romfs` can read the list file | No function evaluates an expression, and the operators are not described | **Implemented.** The operators the flows use are [worked out](formats/flags.md#game-data-flags), not measured |
| `EventExecuteProgressChallengeStep` | 280 | **Partly.** `flags.get` reads an enum flag | No mod writes an enum | **Implemented** as setting the enum to the step's hash. No progress notice, and no rules for finished quests |
| `EventQueryIsBool` | 76 | **No** | A value of the running flow, not game data | **Implemented.** Case 0 is taken as true |
| `EventTriggerSetEventBool` | 206 | **No** | Not a game data flag | Forge's own logic. What reads the value is not known |

## Screen and dialogue

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventEventFadeIn` | 242 | **No** | No fade function. A mod could draw its own overlay with `longshot/ui` | **Implemented** as a colour rectangle. The units of `Length` and the meaning of `Color` are guesses |
| `EventEventFadeOut` | 338 | **No** | As above | **Implemented**, as above |
| `EventTransition` | 411 | **No** | Nothing starts a named event. `rules.skips` only skips one | Needs to know what `EventName` and the other values do |
| `EventCloseMessageDialog` | 100 | **No** | `hideGameHud()` hides all 2D, including text boxes, but does not close one | **Implemented:** closes the preview's dialogue box |
| `EventTriggerSetDisplayHeartGauge` | 55 | **Partly.** `hideGameHud()` (Blocks: **hide or show the game's HUD**) | Hides everything 2D, not the hearts alone | Needs a heart display |
| `EventWaitHeartGaugeStable` | 12 | **No** | | Needs a heart display |

## Camera

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventMoveToTargetPosCamera` | 2,029 | **Partly.** `camera.override()` sets a view, also over a cutscene | The mod computes the view. The game's rules for `PosVector`, `AtVector`, their types, and reference actors are not given | Needs a scene with the actors |
| `EventQueryCameraCheckRayCastForMoveToTarget` | 186 | **Partly.** `world.ray` casts against collision | What the query accepts is not described | Needs collision |
| `EventQueryCameraCheckRayCastForBasedOnLookAt` | 23 | **Partly.** As above | Its angle and distance tolerances are not described | Needs collision |
| `EventTriggerSendKeepStateMessageToPlayerCamera` | 217 | **No** | | Needs a player camera |
| `EventSendEventTalkMessageToPlayerCamera` | 78 | **No** | | Needs a player camera |
| `EventChangeTemporarilyToPlayerCamera` | 77 | **No** | Releasing an override only undoes the mod's own | Needs a player camera |
| `EventResetToInGameParametersDoF` | 27 | **No** | No depth-of-field control | Needs a depth-of-field effect |

## Player

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventTriggerHealLifeMax` | 8 | **Yes.** `player.set({ life: maxLife })` | In play only | Needs player health |
| `EventPlayerWarpToTargetPosAndRot` | 220 | **Partly.** `player.setPosition` | Same map only, no facing, in play only. Animation and cloth options absent | Needs a player in a scene |
| `EventTriggerPlayerHealMPMax` | 11 | **Partly, not run** | `player.set` has life and rupees only. The game's list has `PlayerStatus.MP` and `PlayerStatus.MPMax` (Int; no `PlayerStatus.CurrentMP`), so `flags.set("PlayerStatus.MP", flags.get("PlayerStatus.MPMax"))` may do it; not run in a game | Needs player magic |
| `EventQueryCheckPlayerState` | 226 | **No** | `player.state` and `game.state` read some state, but the numbers of `State` are not given | The numbers have to be identified |
| `EventTriggerParticipateEvent` | 753 | **No** | | Needs a player. What it does is not known |
| `EventPlayerTurnAndLook` | 458 | **No** | No player animation or look control | Needs a rigged player and animation states |
| `EventTriggerPlayerLookAtObject` | 413 | **No** | As above | As above |
| `EventTriggerPlayerEventStartWithDrawn` | 305 | **No** | | Needs equipment |
| `EventPlayerUnequip` | 103 | **No** | | Needs equipment |
| `EventPlayerWait` | 62 | **No** | | Needs animation states |
| `EventPlayerSlowWalkStop` | 31 | **No** | | Needs movement and animation states |

## Actors and Navi

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventQueryIsDistanceBetweenActorsClose` | 216 | **Partly.** `actors.list` and `player.state` give positions; `content.read.placements` gives placed ones | No such query. How names and instance names pick an actor is unchecked | Computable from a scene. Case meaning to verify |
| `EventNaviWarpToPlayerHomePosition` | 108 | **Partly.** `actors.setPosition` | Untested on Navi, whose own behavior may move her again. The home position is not given | Needs Navi and a player |
| `EventNaviMoveAtPos` | 53 | **Partly.** `actors.setPosition` | Sets a position; it is not a movement with speeds and a look target | Needs Navi and animation states |
| `EventTriggerBecomeSpeaker` | 130 | **No** | | Choose the speaker shown by the dialogue |

## World and system

| Call | Steps | API | Gap | In Godot |
| --- | --- | --- | --- | --- |
| `EventTriggerStopInGameBgm` | 138 | **Partly, preview.** `audio.setGroupVolume("music", 0)` | Documented as unavailable in the checked build, and it is a volume, not a stop | Needs music |
| `EventReserveBancChange` | 79 | **Partly.** `world.travel(map)` | No arrival position, facing, or event to start. Waits until no event plays | Needs map loading between scenes |
| `EventTrigger_SetTime` | 31 | **Partly.** `game.state().timeOfDay` reads it | No function sets it | Needs a day cycle |
| `EventTriggerBancRequestBeforehandLoad` | 44 | **No** | | A loading hint. Likely nothing to do |
| `Event_SetWeatherForFlowchart` | 3 | **No** | | Needs weather |
| `Event_ResetWeatherForFlowchart` | 2 | **No** | | Needs weather |

## What this changes

- **Past events are plain flags,** and Forge now answers from them.
- **Quest steps are enum flags,** which Forge now exports with the bool and int flags.
- **Combined conditions are not covered by the API.** Forge worked the operators out from the dump's own expression names; see [formats.md](formats/flags.md#game-data-flags).
- **Most scene calls get no help from the API.** Their behavior has to be observed in the game and written for Godot.
