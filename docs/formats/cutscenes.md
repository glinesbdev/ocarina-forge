# Cutscenes in events

### Steps a cutscene uses

What the [Cutscenes tab](../features/cutscenes.md#the-cutscenes-tab) puts on a timeline becomes steps of the game's own actions, with the parameters the game gives them (names and types compared with every use in the dump, 2026-12-24).
**Seen in the game in a flow of Forge's** (owner, 2026-12-24): Link put at a place, a character turning to Link, and lines beside them.
The others were not.

| What happens | A character's action | Link's action |
|---|---|---|
| Plays an animation | `EventPlayAS` (`ASName`, `ForceFadeInFrame` -1) | `EventPlayerPlayASForFlowchart` (`ASCommand`, `ForceFadeFrame` -1) |
| Is put at a place | `EventWarpToTargetPosAndRot` (`Position`, `YAngle`) | `EventPlayerWarpToTargetPosAndRot` |
| Walks to a place | `EventAIScheduleMoveToPos` (`Pos`, `Rot`, `ASName` `Walk`) | `EventPlayerMove` (`WorldPos`, `MoveSpeed`) |
| Turns to someone or a place | `EventNPCTurnToTarget` | `EventPlayerTurnAndLook` |
| Looks at someone or a place | `EventTriggerLookAtObject` | `EventTriggerPlayerLookAtObject` |
| Looks ahead again | `EventTriggerRequestLookAtTheFront` | `EventTriggerPlayerRequestLookAtTheFront` |
| Shows a mood | `EventTriggerChangeEmotion` (`EmotionType` 0 to 5) | |
| Goes out of sight | `EventGoOffstageForUser` | the same |

A character's `Target` is 0 for a point (`WorldPos`), 2 for Link, 3 for an actor by `ActorName` and `InstanceName`; Link's is 0 or 3.
An angle is in degrees: 0 faces +z and 90 faces +x.
An actor of an event has `EventMemberCreateMethod` 1 when the event makes it.

| What happens | Actor | Action |
|---|---|---|
| A flag or a number | `GameDataActor` | the flag action of the game's flows, `EventTriggerSetGameDataInt`, `EventTriggerAddOrSubGameDataInt` (`GameDataName`, `Value`, `Index` -1) |
| The picture fades | `UISystemActor` | `EventEventFadeOut`, `EventEventFadeIn` (`Color` 0 black, 1 white; `Length` 0 to 3) |
| The camera shakes | `EventCamera` | `EventTriggerRequestCameraShake` (`Pattern`, `Power`) |
| A sound, music | `SoundSystemActor` | `EventSoundStartSound` (`SLinkKey`), `EventTriggerStartBgmSimple`, `EventTriggerSoundStopBGM` (`BGMName`) |
| The map's music | `SoundSystemActor` | `EventTriggerStopInGameBgm`, `EventTriggerStartInGameBgm` |
| One number into another | `GameDataActor` | `EventTriggerCopyGameDataInt` (`SrcGameDataName`, `DstGameDataName`, both indices -1; 32 uses) |

**Places that are only known as the event plays** (read on the dump, 2026-12-24; Forge writes them, not seen in the game).
`EventWarpToTargetActor` (311 uses) puts a character beside another actor, and `EventPlayerWarpToTargetActor` (119) puts Link there: `TargetActorKind` 1, `ActorName`, `InstanceName`, `PositionOffset`, `YAngle`.
With `OffsetBase` 1 the offset and the angle are in the target's own frame, with 0 in the world's.
Someone who faces +z has their right at -x (Link's `Arm_*_R` bones are there, his toes at +z).
The target is in the flow's actor list in 406 of 409 uses.
The game's flows also make an invisible actor, `Dm_Locator`, to mark a place, and turn others to it.
The walking steps take fixed points or the map's anchors only.

### Link in an event

`Player_Event` is Link.
Who is not in an event stands frozen while it runs (seen with Link in a mod's cutscene that did not name him, 2026-12-24).
The game's events put him in with a call of the flow `Common`, entry point `AirStartUp` (87 calls; 140 rows have `Common` in `SubFlowList`).
It asks for his state (`EventQueryCheckPlayerState`), and then he waits on his feet (`EventPlayerWait`), stops in the air (`EventPlayerStopInAir`) or only takes part (`EventTriggerParticipateEvent`).
Forge's cutscenes make the same call, and Link moves in them (seen by the owner, 2026-12-24).

### How the game's own cutscenes are put together

Read from the 1.1.0 dump on 2026-12-24, for showing them in Godot.
82 of its 261 event files with a timeline cut between the cameras of a [camera file](cameras.md#camera-animations-camerabfres).

- **Time** is in frames, **60 a second**, on the event's timeline (`Event/EventFlow/<name>.bfevfl.zs`).
- **Its zero:** every place in a cutscene is counted from `EventBaseWorldPos` of `Event/EventSetting/EventSettingComponent/GameEventBaseSetting/<name>.game__event__GameEventBaseSetting.bgyml`.
  The map is in `MayaLocationParam` / `BancParamName` of the same file.
  Two of the 82 have no place (`Dm_FinalBattle_BossIn`, `Dm_InsideGanonCastle_BossOut`).
  The 82 play in 27 maps.
- **The camera:** each `EventMoveCameraAnimationInstructions` shows one shot of the camera file, by `SceneName` (a few events write the name with `.camera` behind it).
  Of 967 such steps 4 show a shot again.
  A step is mostly a frame longer than its shot.
- **Who is in it:** an actor of the timeline whose `UseEventModelAnime` names a clip set, by the second-last part of its path: `Model/<set>.anim.bfres.zs`.
  `EventPlayASForTimeline` plays one of its clips: `ASName` without `AS-` in front (164 of 2,668 name one that the set does not have).
  The clip's `Root` bone has where they are.
  An actor with `Position` and `Rotation` stands there instead, in the map's coordinates when `IsWorld` is true.
  The angles are in degrees, about x, then y, then z, as a placement's are: the paintings around the room of `Dm_ForestTemple_BossOut` face its middle only so.
  `Player_Event` and `Dm_Player_Child_Op` are Link and have no model of their own.
- **When they are seen:** Forge shows an actor while a clip of theirs runs, and hides them at `EventGoOffstageForUser`.
  The first is inferred from how the shots look, not read from a file.
- **Lines:** `EventStartVoice` has the text (`MessageId`, `EventFlowMsg/<name>:<label>`) and who says it (`Speaker`, whose name is the text `ActorMsg/Npc:<Speaker>_Name`).
  358 of the 939 have an empty text: a breath or a shout.
- **Fades:** `EventEventFadeInForTimeline` and `EventEventFadeOutForTimeline`, `Color` 0 for black and 1 for white.
