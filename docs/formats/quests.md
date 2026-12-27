# Quests

The game calls a quest a challenge, and its log Threads of Time.

| Where | What |
| --- | --- |
| `RSDB/Challenge.Product.<version>.rstbl.byml.zs` | A row for each quest, `Work/Challenge/<name>.game__challenge__Challenge.gyml`: `Category`, and `Steps` in their order |
| `Game/UI/ChallengeMenu/ChallengeMenuTable/ChallengeMenuTable.game__ui__ChallengeMenuTable.bgyml`, in the `Pack/Bootup.<...>.pack.zs` that has it | `ChallengeMenuParamArray`: an entry for each quest the log shows, with its name in `ChallengeShort` and its place on the cloth in `ActorPos` |
| `ChallengeMsg/Info_<name>.msbt`, in each `Mals/<language>` archive | `Name`; for a step, `<step>` and `<step>_NextAction`; `Complete` |
| `GameData/GameDataList` | The enum `Step_<name>`: `NotReady`, `Ready`, the steps, `Complete` |

`Category` is 460120899 for a quest of the story and 1200733368 for another.
A quest begins at the first step after `Ready`; `NotReady` and `Ready` are not in the log.

**On the tapestry** `ActorPos` is counted from the emblem of the sages in the middle, X to the right and Y up.
An entry that is added has a place there and no picture: the cloth looks as it does without it (seen 2026-12-27).

**What moves one.**
A flow does it with `ChallengeSystemActor`'s `EventExecuteProgressChallengeStep` (`ChallengeName`, `StepName`).
A step's `ForceProgressGameData` names a Bool flag: while the quest is at that step and the flag is on, the game goes to the next step by itself (5 of the 45 quests use it; `Meet_DekuTree` leaves `Ready` by `HavePlayedEvent.Dm_Kokiri_0030`).
The game's code looks at it in every frame, for each quest that is neither `NotReady` nor `Complete`.
Seen in the game over a load (2026-12-25) and while playing (2026-12-27).
`flags.set` of nightly-1947 refuses an enum, so this flag is the one way for a script, and there is none back.

**What a save keeps.**
A quest a mod adds is back at its beginning after a load (seen 2026-12-25), so [Forge's script](../features/your-own-quests.md) keeps the step in Longshot's data for the save.
After a load it turns on the flags of the steps before the kept one, and off again once the game is there.
The step's flag is read by its value, the MurmurHash3 of the step's name: a mod's own names are not in the player's files, where `flags.enumValue` looks for them.

**When the log opens.**
Two Bool flags open it to the player: `UI_IsFinishChallengeMenuOpenEvent`, which the flow `Goto_HyruleCastle` sets at its entry `KokiriForest_ArriveLostWood`, and `UI_IsOpenChallengeMenuOnce`, which no flow sets.
With both on, a new game could open it (seen 2026-12-25).
Without a mod the player gets it later than that entry: after the talk with the owl in Hyrule Field (owner, 2026-12-27).
What turns the second flag on is not known.

## What Forge writes

For each quest, with `<key>` the `key` in its file:

| File in the mod | Holds |
| --- | --- |
| `patches/forge-quests/quests.json` | A copy of the row of `SubEvent_GetMelodySun`, a small quest of the game's, with the quest's own steps |
| `patches/forge-quests/menu.json` | Its entry in the log, a copy of that quest's, or of `Get_StoneOfForest`'s for one of the story |
| `patches/forge-quests/texts/<language>/<name>.json` | Its message file, the same words in every language |
| `patches/forge-quests/flags.json` | `Step_<key>`, and Bools: `<key>_Leave_<step>` (what the step is left by), `<key>_At_<step>`, `<key>_From_<step>` (at or after) and `<key>_Done` |

The last three kinds are for the condition of a placed actor, which goes by a Bool.
`mod/src/quests.generated.ts` keeps them in line with the step.

## Where a new game begins

Every new game begins in `KokiriForest_Child`: the start-up sequence (`Sequence/.../FormalSequence/NormalTitle/Opening`) names the map, and its files could only be changed as whole copies of the game's.
So [a start of one's own](../features/your-own-quests.md#where-a-new-game-starts) is a trip from there: an event flow of the mod's with `GameSystemActor`'s `EventReserveBancChange`, which names the map (`NextBanc`) and the start point (`NextStartPos`), and nothing that plays there (`BootEventName`; [what the game does then](new-maps.md#new-maps)).

**The opening is two events, and the trip must wait for the end of the second.**
`Opening_LoadingKokiriForest` ends when the forest is loaded, and for some frames Link can play. Then `Opening_Introduction` starts: it turns the screen black, moves `Step_Meet_DekuTree` to `Step01`, plays the forest's scene, fades in, and asks for an autosave as its last step.
A trip in the moment between the two cut the second one off: the screen stayed black, the menu could be heard, and the opening's autosave never came (owner, 2026-12-27, `nightly-1947`, twice).
So the script asks when the quest is past `Ready` and Link has been able to play for a second in a row. With that the autosave came first, then the trip, and the start showed (owner, 2026-12-27, `nightly-1947`).
`mod/src/new-game.generated.ts` asks for it, once, in a save that has nothing kept yet and less than 600 in `PlayReport_PlaySecond`.
