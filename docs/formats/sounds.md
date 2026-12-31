# Sounds and music

## Which sounds an event knows

Read on the 1.1.0 dump, 2026-12-24.
Forge's cutscenes use it, and their sounds are heard in the game (owner, 2026-12-24).

- `SLink2/slink2.Product.111.bslnk.zs` (magic `XLNK`, version 34) has 1,216 users: characters, objects, pieces of music, and events.
  Each has its own list of names it can play a sound by.
- **Layout, as far as it is read:** u32 number of users at 0x48; u64 start of the names (zero-ended texts) at 0x58; at 0x60 the CRC-32 of each user's name, sorted, then for each a u64 start of its data.
  In a user's data, an entry of its list of calls has the u32 place of its name in the names, 24 bytes on the CRC-32 of that name, and 32 bytes on the u32 place of its asset.
  An entry has 48 bytes.
- **An asset:** behind the users is a list that begins with its own u32 size (2,456), and the assets are behind that.
  Each is a u64 whose bits say which values it has, then a u32 for each: a kind in the high byte, and in the low 24 bits a number or a text's place in the names.
  One of the texts is the file, `Sound/Resource/Stream/<file>.bwav`.
  A name that chooses among several has none of its own.
- **The file** (`BWAV`): u16 number of channels at 0x0E, and 0x4C bytes for each channel from 0x10: u16 kind (1 is the 4-bit DSP ADPCM), u32 samples a second at +4, u32 samples at +8, 16 factors (s16) at +0x10, u32 start at +0x30, u32 loop end at +0x3C (all ones for none).
- **`EventSoundSetting` goes with it.**
  `IgonreStartProc` (`IsEnabledStartProc` false) is in 63 rows, and none of them has `IsCreateSLink`.
  Of the 240 that do, 133 have `Default` and 32 `IgnoreDuckingOnFlowchart`; 34 have no such field.
- **An event's user is `Event_` and a name.**
  The name is `SLinkUserName` in the event row's `EventXLinkSetting`, or the row's own name when that is empty.
  `IsCreateSLink` says whether the event has one: 240 of 2,380 rows do, and 28 of them name another's (`Dm_DeathMtTrail_0006` uses `Dm_DeathMtTrail_0005`'s).
  182 such lists have a sound.
- `EventSoundStartSound` gives a `SLinkKey`.
  Of the 90 the game's events give, 81 are in the list of an event, most (`KokiriSword_Get`) in one only.
  The other 9, such as `DoorClose`, are in no event's.
- The sound data goes by the same name: `Sound/Resource/Event_<name>.bars.zs`.
- **Music** (`BGMName`) is in one table for all, `Sound/Bgm/bgm.Product.*.byml`, whose `SLinkUserName` and a node's `Key` lead to the file in the same way.
  All 52 rows without an entry point whose flow starts music list it in `BgmNameList` of `GameAnalyzedEventInfo`.

## A long sound's file

Read on the 1.1.0 dump, 2026-12-30: 18,652 files `Sound/Resource/Stream/<name>.bwav`, 349 of them `BGM_*`.
Forge writes them (`StreamFile.cs`, `DspAdpcm.cs`).

- **The head** is `BWAV`, the bytes `ff fe`, u16 1 at 6, u32 checksum at 8, u16 0 at 0x0C (1 for a start held in an archive), u16 number of channels at 0x0E, then 0x4C bytes a channel from 0x10.
- **The checksum** is the CRC-32 of each channel's own bytes one behind the other, without the zeros between channels.
- **A channel:**

  | At | What |
  | --- | --- |
  | 0x00 | u16 kind: 1 is the 4-bit DSP ADPCM, 2 is Opus |
  | 0x02 | u16 side: 0 left, 1 right, 2 the middle |
  | 0x04 | u32 samples a second, 48,000 |
  | 0x08 | u32 samples of the whole sound |
  | 0x0C | u32 samples that this file has |
  | 0x10 | 16 factors, s16 |
  | 0x30 | u32 place of its samples in the sound's own file |
  | 0x34 | u32 place of its samples in this file |
  | 0x38 | u32 1 |
  | 0x3C | u32 loop end, all ones for a sound that is played once |
  | 0x40 | u32 loop start |
  | 0x44 | u16 head byte of the frame at the loop start, or of the first frame |
  | 0x46 | s16, s16 the two samples before the loop start, as the player had them |

- **Samples** are in frames of 8 bytes for 14 samples: a head byte (which pair of factors, and the scale) and 14 numbers of 4 bits.
  The first channel starts at 0x80 for one channel and 0xC0 for two, each next one at a multiple of 0x40, and the file ends with the last sample.
- **Music that goes round** has its loop end at its last sample.
- Music has one or two channels.
  Files of the cutscenes (`Dm_*`) and long noises (`SE_*`) can have 4 or 6, and some are Opus.

## The archives

The game goes by a copy of each long sound's head, not by the head in the sound's own file.
With a new file alone, a piece is heard with static and too low; with the copy changed too, it plays and goes round without a gap (owner, 2026-12-30, nightly-2083).

- `Sound/Resource/*.bars.zs` (`BARS`): u32 number of sounds at 0x0C, the CRC-32 of each name from 0x10, then for each a u32 place of what is said of it (`AMTA`) and a u32 place of its `BWAV`.
  The name is at 0x24 of the `AMTA` and as many bytes on as the u32 there says.
- **Three kinds of `BWAV` in an archive:** 572 are only the head (0 samples held), 18,385 hold the first 14,336 samples so that the sound starts at once, and 143 are another, short sound under the name of a long one.
  The first two have the long sound's checksum, and the third has not: those Forge does not replace.
- `BGM_Static.bars` has 347 pieces.
  Twelve, all short (`BGM_HeartGet`, `BGM_ItemGet_*`), are held with their start.
- 329 long sounds are in more than one archive, and every copy has to be changed.
- What stays of the archive's when a sound is replaced: how many samples it holds (0x0C of a channel), where (0x34), and what the `AMTA` says, such as how loud the sound is.

Code: `Forge.Import/Events/SoundArchive.cs`, `Forge.Project/GameStreams.cs`.

## What is heard in a map

- A map's `SoundSceneryName` stands twice: in its row of `RSDB/GameBancInfo`, and in its parameter file `Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml`.
  With both changed, a map had the other's music in the game; with the row alone it kept its own (both 2026-12-30, nightly-2083), so the parameter file is what counts.
  All 80 maps have it in the row.
  A dozen files do not say it, most of them an adult's (`KokiriForest_Adult`, `HyruleField_Adult`, `LostWood_Adult`): they have it from their `$parent`, the child's.
  It is the `Label` (a Japanese name) of a `Sound/Scenery/<name>.game__sound__SceneryParam.bgyml` in `Pack/Bootup.*.pack.zs`, 80 in all.
  One row of the 1.1.0 dump, `Demo_ShootingLocation_Tapestry_ED`, has a name no file has.
- A scenery's `BgmName` is its piece; 35 have one, some through `$parent`.
  It also has the background noises, echo and the like, so another scenery changes those too.
- An event starts the pieces of its row's `BgmNameList` in `GameAnalyzedEventInfo` (325 rows have some).
- `Sound/Bgm/bgm.Product.*.byml`, `BGM/<piece>`, has a tree of nodes.
  A node with `IsDurationAuto` false and a `Duration` in seconds is left after that time, whatever its sound's length.
  Those with a `Key` are found by the piece's `SLinkUserName` as an event's sounds are, and lead to the files.
  A field's piece has several: by day, morning, evening and night.
  Which is played when is in `ConditionBin`, whose names are hashes: Forge goes by the words in the names of keys and files.
- Many maps have no piece of their own (Market, Graveyard): their music comes from zones.

## Zones with their own music

- 35 actors `BGM_*` are pieces of music with a place, and `BGM_Silence` is one of them.
  Their `AreaBgmParam` (named in `GameParameterTable`, with `$parent`) has a `BgmName` or an `AreaBgmName`: a piece of the table above, or a key in the list of the actor's own `SLink` user.
  `BGM_Market` and `BGM_Silence` have the second.
- The actor has a link `Reference` to an `Area` (or `LocationArea`), or to several.
  The piece is heard in it, and the map's own again outside (owner, 2026-12-30, nightly-2083, with a hand-made zone in Kokiri Forest).
- **`Area`**: its scale is its size, and `Dynamic.RigidBodyShapeType` its form.
  Going by the sizes and places in the game's maps, no value is a box, 3 a standing cylinder and 0 a ball.
  Of the game's zones 64 are boxes, 30 cylinders and 11 balls.
- **What plays in an area alone.**
  18 of the 35 are placed by the game with links to nothing but `Area`s.
  The rest have a door among their links (the shops of the Market and Kakariko: the piece comes out of the open door, by `IsConsiderDayTime` or `IsConsiderNightTime` of the param) or a rail that the loudness follows (`IsEnabledRailVolumeControl`).
- The actor itself stands anywhere near, inside its area or up to 30 m from the middle, so its own place seems not to matter for these.
- `Priority` of the param is 0.4 to 0.8 where it is given; what the game does with two zones in one place was not looked at.
- `BGM_MiniGameShop_TargetGame` names a piece, `BGM_MiniGameShop_Target`, that the table of pieces does not have.

## The sounds of an actor

- An actor's `SLinkRef` leads to a file whose `UserName` is the user of the sound links that it plays its sounds as.
  The name can come from the file's `$parent`.
- 1,552 of the 8,373 packs of the 1.1.0 dump have one.
  1,513 name a user the links have: 751 the one of their own name, and 762 another's, as variants name the first of their kind.

Code: `Forge.Project/ActorSounds.cs`.
