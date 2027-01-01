# Game data flags

`GameData/GameDataList.Product.<version>.byml.zs` is a big-endian BYML (`BY`) in the checked dumps.
`Data` holds a list for each kind.
`Bool` (11,292 rows) and `Int` (1,259 rows) rows have `Hash`, the MurmurHash3 x86 32 of the flag's name with seed 0, and `DefaultValue`.
Longshot's [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) names the hash.

Link's magic is two `Int` rows of that list, found by hashing candidate names against the local dump on 2026-12-03: `PlayerStatus.MP` (current magic) and `PlayerStatus.MPMax` (the most).
`PlayerStatus.Life`, `PlayerStatus.MaxLife` and `PlayerStatus.CurrentRupee` are `Int` rows too.
`PlayerStatus.CurrentMP`, `PlayerStatus.Magic`, `PlayerStatus.MagicPoint` and `PlayerStatus.MaxMP` are not in the list.
Longshot's `player.state()` and `player.set` have no magic field, and its docs give no range for these flags.
In the owner's run on 2026-12-03 (Longshot `v3.2.0-255-gd6b5bd512`, Child Kokiri Forest, a full meter), `PlayerStatus.MP` read 480, and `flags.set("PlayerStatus.MP", 479)` was taken (`game.flags.set PlayerStatus.MP 480 -> 479` in `start-log.txt`).
The next load of the same map read 480 again and wrote 480 -> 479 again, and the owner saw no change.
A larger change (240) did the same, also in mid-play with no map load.
Confirmed later the same day with Longshot's write-watch: the flag is a mirror.
The game keeps Link's magic in a record among his components, keyed by the `PlayerStatus.MP` and `PlayerStatus.MPMax` hashes, and its flag manager sets the flag back to that value on the next frame.
Writing the record changes the meter, and the flag follows.
A mod cannot reach that record through the API, so Forge cannot work around it: [MagicBeanDev/Longshot#3123](https://git.magicbean.dev/MagicBeanDev/Longshot/pulls/3123) makes a write of `PlayerStatus.MP` also write the record (found by its key), and with it a Forge rule that decreased magic by 240 dropped the meter to half.
The block stays **Preview** until a Longshot release has it.

**How many Link can carry** is six `Int` rows: `PouchContentMaxNum.Rupee`, `.Arrow`, `.Bomb`, `.DekuStick`, `.DekuNut` and `.DekuSeed`.
The list and the items' files (`MaxNumGameData`) have only their hashes; the names were found by hashing candidates on 2026-12-29.
They are at the sizes of the bags Link holds in 291 saves the game wrote, and at 0 for a bag he has not got.
`Bomb` is the number of bombs and of Bombchus.
Longshot reads the first by its hash, for `maxRupees` of `player.state()`; the others a mod reads with `flags.get` by these names.
Three items have a number in their own file instead (`FixedMaxNum`): `Item_MagicBean` 10, `Item_ScrubBusinessSeed` 30 and `Item_Token_Gold` 100.

`EventEventFadeIn` and `EventEventFadeOut` take `Color` (0 or 1), `Length` (0 to 3), `IsWaitEnd` and `IsNoPlayAnime`.
What the numbers mean has not been measured.

`EventQueryHavePlayedEvent` names an event in `EventName`; for all 23 names the flows use, `HavePlayedEvent.<EventName>` is a `Bool` row.
`EventExecuteProgressChallengeStep` names a `ChallengeName`; for all 43 used, `Step_<ChallengeName>` is an `Enum` row.
All 143 names that `EventQueryIsGameDataBoolExp` uses are `BoolExp` rows.

An `Enum` row (130 rows) has `DefaultValue`, `RawValues` (the value names in order) and `Values` (their hashes, in the same order: all 2,295 are the MurmurHash3 of the name at that place).
A challenge's step is the enum `Step_<ChallengeName>`, with values such as `NotReady`, `Ready`, `Step01` and `Complete`.
Of the 311 steps the flows set or compare, 310 are in their row; `Minigame_DampeRace_TreasureBoxState` is compared with `OpenRupee`, which it lacks.

A `BoolExp` row's `Values` is a list of tokens in postfix order, each a list that starts with a u64 operator number.

| Token | Meaning | Rests on |
| --- | --- | --- |
| `[0, bool]` | Push a bool flag, by hash | Outside notes; expression names |
| `[10, expression]` | Push another `BoolExp` | Outside notes; expression names |
| `[3]`, `[5]` | AND, NOT | Outside notes; expression names |
| `[4]` | OR | Expression names, such as `HasAnySellableBottle_*` |
| `[1, enum] [2, value]` | The enum equals the value | Names ending `IsCompleted` compare with `Complete`; `IsPlaying` with a playing step |
| `[12, enum] [2, value]` | The enum is after the value in the row's order, not at it | Inferred, see below |
| `[15, int] [16, number]` | The int equals the number | A name `IsFullRemainBullet` |
| `[18, int] [16, number]` | The int is less than the number | `NOT (count < 1)` is named `IsClearLeastOnce` |
| `[19, int] [16, number]` | The int is greater than the number | `NOT (count > 0)` is named `IsZeroEqual` |
| `[8, ...]`, `[11, ...]` | Not worked out | No expression a flow uses has them |

All 143 expressions the flows query use only the worked-out operators.
None of these readings has been measured in the game.

Operator 12 is read as strictly after because 7 of its 271 uses compare with an enum's first value, which "at or after" would make always true; one expression is `NOT (== Complete) AND (12, NotReady)`; and the game's logic nodes give IsAfter and IsEqual as separate outputs (outside notes).
Against it, `LinkSleepInBed` asks `..._IsAfter_Step09_Exp` and then sets `Step09_01`, which reads more naturally as "at or after".

Longshot's `game.flags.get` looks a name up by its hash in the Bool, Int, Float, Enum, Text and UInt containers.
It has no `BoolExp` container.

## The other kinds, and what a row says about saving

Read on 2026-11-30 from `GameDataList.Product.110` of the `v3.2.0` dump.
`Data` has 26 lists:

| List | Rows | List | Rows |
| --- | --- | --- | --- |
| `Bool` / `BoolArray` | 11,292 / 13 | `String16` / `32` / `64` / `64Array` | 1 / 2 / 54 / 5 |
| `Bool64bitKey` | 11,657 | `WString16` / `WString16Array` | 2 / 2 |
| `BoolExp` | 884 | `Vector3` | 26 |
| `Int` / `IntArray` | 1,259 / 156 | `Float` / `FloatArray` | 89 / 4 |
| `UInt` / `UIntArray` | 97 / 33 | `Int64` / `Int64Array` | 33 / 4 |
| `UInt64` / `UInt64Array` | 6 / 4 | `Binary` / `BinaryArray` | 11 / 2 |
| `Enum` / `EnumArray` | 130 / 14 | `Struct` | 874 |

- Every row has `Hash`, `ResetTypeValue` and `SaveFileIndex`.
  Rows other than `Bool64bitKey` and `BoolExp` have `DefaultValue`.
  Array rows add `OriginalSize`, most also `TotalSize`.
- `Hash` is a u32 except in `Bool64bitKey`, where it is a u64 and there is no default.
  3,686 of those keys equal a placement's `Hash` in some `Banc` file.
  What the others key on is not known.
  `ExtraByte` appears on 2,424 of the rows.
- A `Struct` row's `DefaultValue` is a list of `Hash` and `Value` pairs, taken to be its members.
- `ResetTypeValue` has several values (`Bool`: 8 on 9,784 rows, then 9, 24, 1, 33, 288).
  The bits have not been worked out.
- `SaveFileIndex` is -1, 0, 1, 2 or 3.
  `MetaData/SaveDirectory` lists four files in order (`slot_%02d/progress.sav`, `option.sav`, `slot_%02d/caption.sav`, `account.sav`), so the index is read as the file, with -1 not saved (1,037 `Bool` rows).
  That reading has not been checked in a save.
  `MetaData` also holds the save sizes and offsets (`SaveDataSize`, `AllDataSaveSize`).

## What a placement remembers

Read on the dump (2026-12-25) and, for chests, seen in the game.
The game remembers what Link opened, took or beat by the placement's `Hash`:

| What | Remembered in | A new one needs |
| --- | --- | --- |
| Chests (`Obj_TBox_*`) | The struct `IsTreasureBoxOpen`: a bool per chest, a member named by the placement's hash in decimal | A member of its own: Longshot's `{ op: "item", name, from }`, a copy of a game chest's |
| `Obj_TBox_A_04`, which an event brings in | A `Bool64bitKey` row with the placement's hash | A row of its own |
| Heart pieces and containers, hearts, rupees, magic jars, arrows, small keys and such lying about | A `Bool64bitKey` row with the placement's hash, `ResetTypeValue` 24, saved | A row of its own |
| Gold Skulltulas | Such a row, and the struct `IsGoldSkullDead` (`ResetTypeValue` 25, `SaveFileIndex` -1: not saved) | Both |
| Locked doors of dungeons | The struct `IsChainLockDoorOpen`: a bool per door, a member named by the door's hash (`<hash>.5dce1b79`) | A member of its own, as a chest's |
| Fairies | A row with `ResetTypeValue` 25 | Nothing: the game's come back too |

- **`IsGet` is not about placements.**
  Its members are items by name, the ones Link has had, so a new heart piece has no place in it.
- **Chests, seen in the game on 2026-12-25:** a new chest with a `bool64` flag alone was closed again after a load; with a member of `IsTreasureBoxOpen` it stayed open.
- **Doors, seen in the game on 2027-01-01:** new locked doors with a member of `IsChainLockDoorOpen` stood unlocked after a save and a load.
  The game writes it a few seconds after the door opened, once Link is through.
- The other rows of the table are read from the game's files and have not been seen to hold for a new placement: Preview.
- `Bool64bitKey` has more keys than the maps have placements; what the rest are is not known.
- A mod that saves such flags needs `save.flags`, and Longshot then keeps its saves in a folder of their own.
- A new map copied from one of the game's keeps the hashes of its placements, so a chest opened in one is open in the other.

Forge does this for every placement a map adds (`KeptPlacements`), unless **Comes back after a load** is on for it (**Comes back locked after a load** for a door).
A door counts when it links to a lock, so a locked door that a [prefab](../features/prefabs.md) brings is kept too.
The builder of `nightly-1947` puts all four kinds of switch in the real list (2026-12-26).

**Icons on the map.**
A `HeartPieceAnchor` puts a heart piece's icon on the map, and a `MapIconOffsetAnchor` moves the icon of a chest or a gold Skulltula to where Link would look for it.
A new heart piece works without its anchor and only lacks the icon; a new chest's icon stands where the chest is.
Read from the placements, not seen in the game.

## Recovering flag names

The list holds hashes and no names.
Hashing the strings of the `v3.2.0` dump (values and keys of the BYML files in `AI`, `Banc`, `Chemical`, `Component`, `Event`, `Game`, `GameParameter`, `Logic`, `Reaction`, `RSDB`, `Sequence`, `UI`, `WorldMgr` and of every pack, event flow string parameters, printable runs in AINB files, and the built names `HavePlayedEvent.<event>`, `IsGet.<actor>`, `IsGetAnyway.<actor>`, `Step_<challenge>`) named:

| List | Named | Rows |
| --- | --- | --- |
| `Bool` | 5,952 | 11,292 |
| `BoolExp` | 488 | 884 |
| `Enum` | 60 | 130 |
| `Int` | 167 | 1,259 |
| `Float` / `UInt` | 17 / 5 | 89 / 97 |
| `String64` / `Struct` / `IntArray` | 19 / 36 / 0 | 54 / 874 / 156 |

The rest were not found by this method.
They may be named only in the game's code, or built from parts.
The `BoolExp` rows are not in hash order.

## Where flags are named

- A placement's `Presence/FlagName`: 1,723 name a `Bool` and 1,070 a `BoolExp`, over all `Banc` files.
  394 of them have `Presence/IsCheckLazy` true (`modding-with-editor` dump); in [one test](#a-flow-that-sets-a-new-flag) a lazy and a non-lazy placement both appeared at once when their flag was set, so what it changes is still unknown.
- A schedule state's `ConditionFlag`: 171 name a `Bool` and 165 a `BoolExp`, over the 315 loose schedule files.
- AINB files: 2,115 distinct flag names (`Bool`, `Int`, `Enum` or `BoolExp`) appear as strings in 1,401 of the 5,036 distinct files, 1,189 of those with `logic` in their name.
  This is a string scan, so it does not say which node reads or writes them.
- `Event/ResidentEventList`: an entry may name `StartGameData` or `FinishGameData` beside its event.
  What they do is not known.

## A flow that sets a new flag

On 2026-12-01 a second mod was applied on top of that one with the same code: two `flags` adds, a `flow` patch of `Obj_Kokiri_Signboard_GuideAction_A_04` (the two jump signs by the pond in child Kokiri Forest), a `flow` patch of `Npc_Kokiri_012_Child`, two `placements` adds whose `Presence` names a new flag, and one text label.
Every op applied, Forge's reader showed the intended routes through both flows, and the bank's own placements came out unchanged.

- 390 of the 640 flowcharts have `GameDataActor` with `EventTriggerSetGameDataBool`, and 324 of those also have the query a `branch` needs (newest version of each file, `modding-with-editor` dump).
  Its parameters are `GameDataName` (string), `Value` (bool) and `Index` (int, -1 here), so a copy of one with another name is a complete `action` op.
- The sign's `Talk` entry calls `SignboardWood#Talk_ReadableOnlyFront`, then checks `Area_JumpDisplay_02`; while clear it sets that flag and `Area_JumpDisplay_01`.
- A `branch` also moves what **earlier ops of the patch** added: an added action whose `next` is the `before` event is led to the check instead (Longshot `e58f22d68`, `content/src/evfl.rs` `redirect`; read in the source, not run).
  So "check a flag that is always set, do one thing, go on to the same step" written as an `action` and then a `branch` loops.
  Lead the added step past that event, or end it.

**In the game** (owner, 2026-12-01, the same build, with only these two mods switched on):

- Reading a sign made both new placements appear **at once**, in the map the player was in: a pot with `IsCheckLazy` false and a liftable rock with it true.
  No difference between the two was reported.
- Both stayed there between map loads (the game's log shows a trip to the Lost Woods and back).
- The Kokiri's lines changed.
  The owner did not quote them.
- So a `flow` patch sets a new flag, a placement's `Presence` follows it as it changes, and it lasts across a map change.
  Saving, loading a save, and quitting were not tried; Longshot says such a flag is never saved.

## A script that hears a flag

On 2026-12-01 a mod of a `flags` patch, a `flow` patch of `Npc_Kokiri_012_Child`, `texts` patches, and a script was written to Forge's `mod/` folder, with its own `mod.toml` (permissions `state.read`, `state.write`).
The conversation switches a patched flag on and says two lines; the script watches that flag, writes a second flag at once, and a third at the first frame in play; the next talk's branches say which of the two are set.

- Longshot `e58f22d68`'s game code reads a flag by the hash of the name a script gives (`api/src/services/game.rs`, `game-core/src/watch.rs`; read in the source), Bool flags among them, so a flag of a `flags` patch needs no name list.
  The reference says otherwise (a name list).
- Its writes page says `flags.set` writes only while the game is in play, and returns false otherwise.
  `flagChanged` reads a watched flag once a frame, and the first read after a listener names it tells nothing.
- Longshot's `mod check` found no problem in the exported mod, and `mod test` passed three tests of the script over its fake game (with the mode set to `movie`, the first write returned false and the second landed).
  In the fake game, `setFlag` without `kind` makes an Int flag.
- Longshot's code applied every patch; Forge's reader showed each route through the flow.

**In the game** (owner, 2026-12-01, the same build, with only this mod switched on; the next talk said "only the write after our talk landed", and the log agrees):

- The mod's patches loaded at the start while its script waited, off, for the permissions.
  The player allowed them in the game's prompt, and the script **started in the same run**.
- The script heard the flag the flow set, with the mode **`movie`**: a talk is not play.
- Its write during the talk returned false (the log's debug line: "write not now (not in play)").
- At the first frame in play, 434 frames after it heard the signal, the write was taken, and a second later read back 1; the first flag read 0.
- **The next talk's `branch` saw the flag the script had written.**
  So a flow and a script can pass flags both ways, the script's writes only between events.

## A flag over a save and a load

On 2026-12-01 a mod of two new session flags, a `flow` patch of `Npc_Kokiri_012_Child` that sets both, two placements (one shown while the first flag is set, one while it is clear), and a script (permissions `state.read`, `state.write`, `storage`) was played on Longshot `e58f22d68`.
The script copies the first flag into a `saveFlags` switch of its own and writes the switch back into the flag after a load.
The owner talked, saved to a slot, and loaded it **without quitting**.

- **A load in the same run keeps session flags.**
  After it the second flag, which the script never writes, was still set.
- **The save flag did not survive.**
  The script was told `slot none` for the whole run, including at the save and the load.
  The load passed through the mode `title`, where `storage.save` was emptied, so the script read 0 and wrote 0 over the flag the game had kept.
  The mod's save data folder (`saves/modstore/` of the profile) stayed empty although the slot's `progress.sav` was written.
- **Cause, read in the source:** nothing in the running game reports a slot as read, written, created, or deleted to the storage service (`api/src/storage.rs`, `Note`).
  Only that file's tests, another test, and the fake game send those notes, so `storage.save` is never written to disk and `slot()` stays null.
  No other branch of the local checkout sends them either, nor does upstream `mod-api` at `5740a5dff` (read 2026-12-01).
  The save request has a listener hook there (`game-core/src/session.rs`, `set_save_listener`) that nothing registers.
  The earlier C version of the mod API sent the notes from its file layer (`host/nn_fs.c`, read at `9e2e8870c`); the Rust port of the storage service lacks those calls.
  The `mod test` pass over the fake game could not show this.
- `saveWriting` fired for some saves of the run and not between the talk and the load, where the slot was written.
- **A placement shown while a flag is clear appeared** when the script cleared the flag after the map had loaded (the owner saw the rock appear; the other object was not reported).
- Not seen: whether quitting clears the flags (Longshot says they are never saved).

So a persistent flag cannot be made this way on this build.
Later builds report the slots: read in the source on 2026-12-26, `game_save_note` (`longshot-game/src/save_notes.rs`) sends the notes from v4.1.0 on, and MagicBeanDev/Longshot#3810 and #3923, both in v4.2.0 (by its history, 2026-12-30), mend the pause menu's Save.
A flag that is to be off after each load therefore needs a script too: Forge's sets it back as play begins (**Resets on load**, [flags](../features/flags.md)).
Seen in a game too (the owner, 2026-12-25, nightly-1947): a value of `storage.save` was still there after a save, a quit, a start and a load, twice.

## A condition added to one of the game's placements

On 2026-12-01 a mod exported by Forge gave `Npc_Hylia_Soldier_009_Child` of Hyrule Castle (position 175 of the static file, which had no condition) a `Presence`, with an `ops` `add` of `Actors/175/Presence`: a new bool flag that starts set, `IsNegation` true, `IsCheckLazy` false.
The mod also added the flag.
On Longshot `e58f22d68` the guard was **not in the game**: the owner saw no actor, collision, or interaction.
The log shows the merged bank used and the map loaded.
The same day, with `IsNegation` false and the flag still starting set, the owner saw him **there as normal**.
So a condition added to a placement by position decides whether the game places it.
