# Which sounds an event knows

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
