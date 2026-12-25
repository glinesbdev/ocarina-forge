# Formats this version reads and writes

The container rules below were reconciled with outside notes that were verified in game. An earlier Ocarina Forge write-up used the public MIT notes instead, and its resource-size formula was wrong. The checklist is [testing-on-real-dump.md](testing-on-real-dump.md).

`ocarina_forge/formats/LICENSE-oot-remake-modding.txt` is that MIT license. The code here is a fresh implementation of those layouts, not a copy of the third-party tree, so the editor’s library can stand on its own.

Nothing in this repository is extracted from a game dump.

Community format references used for cross-checking include [TSCB terrain research](https://github.com/TotkMods/Research/blob/main/Formats/TerrainSceneBinary/Readme.md), [AINB research](https://github.com/TotkMods/Research/blob/main/Formats/Ainb/Readme.md), and the [EventFlow format index](https://github.com/TotkMods/Research/blob/main/Readme.md). These are reverse-engineering notes, not an engine specification; check format versions and runtime behavior against the target game build.

## Where files live

Dump root (the folder Ocarina Forge stores in config):

```text
romfs/Banc/<Area>/<Scene>.bcett.byml.zs
romfs/Pack/Actor/<Gyaml>.pack.zs
romfs/Pack/ZsDic.pack.zs
romfs/System/Resource/ResourceSizeTable.Product.111.Nin_Ounce_NVN2.rsizetable.zs
mods/<name>/romfs/...
```

`GameBancParam` `.bgyml` files are per-area settings, not placement files, and are not listed as scenes.

A scene name looks like `KokiriForest_Child_Static` or `HyruleField_Adult_Dynamic`. Static and Dynamic are separate bancs. The editor opens one of them as the file it writes, and draws the other (same folder, same age, `_Static` swapped with `_Dynamic`) as a companion overlay. Kokiri houses live in the Dynamic banc; the NPCs in Static stand on them.

## BYML

Version 7, little endian, magic `YB`. One file seen is big endian (`BY`): `GameData/GameDataList.Product.110.byml.zs`. Ocarina Forge reads and writes both orders, hash maps (`0x20` u32 keys, `0x21` u64 keys; sorted entries of hash and value, then the type bytes, padded to 4), and the usual arrays, dicts, strings, binaries, and numeric types. Identical containers are shared. Bool is not stored as an int.

On 2026-11-30 Forge wrote every `Banc` file, every `RSDB` and `GameData` file, and the data members of every twentieth actor pack of the dump in use (6,798 files) again and read each back with equal values. Longshot's `content` crate read a rewritten bank and the rewritten flag list the same as the originals, with the same patch applied to both.

BYML supports hash-keyed maps in addition to string-keyed maps. Preserve these map types when reading fields such as `AuxFlags`.

## Zstd dictionaries

`Pack/ZsDic.pack.zs` is plain zstd (no dictionary) containing a SARC of `*.zsdic`. Dictionary ids used on 1.1.1:

| Id | Used for |
| --- | --- |
| 1 | everything else (`.zs`) |
| 2 | `.bkprb.zs` |
| 3 | `.bcett.byml.zs` (placement) |
| 4 | `.pack.zs` |

Export compresses a changed banc with the dictionary id the dump’s own frame used, falling back to 3 for `.bcett.byml.zs`. Checksums are off, content size is on. Export uses level 19. Tests use a lower level.

If the dictionary pack is missing or has the wrong id, export fails with a message that names the file. It does not write a plain-zstd banc and hope.

## SARC

Little endian only. Names are sorted by the usual hash (`h = h * 0x65 + byte`). Repacking with an original SARC as a template keeps each file’s alignment. The actor catalog does not unpack actor packs; it reads the filenames in `Pack/Actor`.

## Resource size table

`System/Resource/ResourceSizeTable.Product.111.Nin_Ounce_NVN2.rsizetable.zs`, plain zstd, RESTBL version 1. If that name is missing, the first `System/Resource/*.rsizetable.zs` is used. If there are scene diffs and no table, export stops and does not install anything.

The path key is the romfs path **without** `.zs`. CRC is `zlib.crc32`. A file that was not compressed keeps its suffix: logic modules and AI schedules are `.ainb` and `.bgyml` keys. Named entries exist for CRC collisions. The size is a memory budget, a multiple of 8, not the file size.

When a shipped file's bytes differ from the dump, the entry becomes:

```text
align8(old entry + max(0, new unpacked size - old unpacked size) + 1024)
```

The raise is not skipped because the new file still fits under the old entry. An entry is never shrunk. Saria's schedule is the measured case: entry 14448 for a 3316-byte file. A file that grows to 3384 bytes is `align8(14448 + 68 + 1024)` = 15544. Leaving 14448 made her stand with no dialogue, because the game loaded a default schedule. The logic module's dump entry 12984, for a file that goes 12598 → 13189, becomes `align8(12984 + 591 + 1024)` = 14600.

A path with no entry is not added unless a mod asks for one, as for a new model file. Its hashed entry is keyed by the CRC of the path without `.zs`; two added tapestry models were each given 40152, the size every tapestry model of the game has. The hashed list stays sorted. Named entries are copied unchanged. Longshot loads only the mod table that sorts last, so the shipped table has to be the one that wins.

Scene export uses this formula and refuses a banc that has no row.

## Message files

Text is in `Mals/<region><language>.Product.<version>.sarc.zs`, 16 archives in the checked dumps, each holding `.msbt` files. Longshot's [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) names these archives and their `texts` patches. An MSBT file starts `MsgStdBn`, has `FF FE` at `+0x08`, the encoding at `+0x0C` (0 UTF-8, 1 UTF-16), the version at `+0x0D`, and a u16 section count at `+0x0E`. Sections start at `+0x20`: a four-byte magic, a u32 size, eight bytes of padding, then the body, aligned to 16.

- `LBL1`: u32 group count, then per group a u32 label count and a u32 offset from the body. A label is a u8 length, the name, and a u32 text index.
- `TXT2`: u32 text count, then a u32 offset per text from the body. A text ends at a zero code unit.

A control tag is the code unit `0x0E`, then u16 group, u16 type, u16 parameter size, and the parameters. `0x0F` closes a tag and is followed by u16 group and u16 type. Parameters can contain zero bytes, so a reader has to step over tags to find the end of a text. Forge writes `{group:type:hex}` and `{/group:type}`, and doubles literal braces.

Reading the `v3.2.0` and `modding-with-editor` dumps gave 21,138 labelled texts per language, with the same count in all 16, and no file or label error. The most frequent tags in `USen` are `3:0`, `5:1`, `4:0`, `0:3`, and `0:4`. Outside notes describe `3:0` as an emotion, `4:0` as an animation, `5:1` as a pause, `0:4` as a new page, and `0:3` as a colour. Forge has not checked those meanings.

Writing: a changed copy keeps every section and the other texts' bytes, replaces texts in `TXT2` by their label's index, and sets the section's size and the file's length (u32 at `+0x12`). Encoding every text of the `USen` and `JPja` archives again from what the reader returned gave all 540 message files of each byte for byte (21,138 texts).

## The game's UI: layouts and their texts

Read 2026-12-06 from the dump `TheLegendofZeldaOcarinao-cdfd46a54d`. Plans that use this: [research/custom-ui.md](research/custom-ui.md).

- **Layouts:**
  - `UI/Layout2Archive/<name>.Product.100.Nin_Ounce_NVN2.blarc.zs`, for `Common`, `Title`, `Boot` and `ZeldaNotes`.
  - Each is zstd with the dump's dictionaries (`Pack/ZsDic.pack.zs`), then a SARC.
  - `Common` holds 157 layouts, one file each, named `<Layout>.buil`. The SARC's name table lists each name four times,
    with the same data.
  - Each layout's textures are in the matching `.bntx.zs` (`Common`'s is 62 MB).
- **The layout format:**
  - A `.buil` file starts with the magic `BFFH` and names `Nintendo.Ui.ResModels.LayoutResData`. It has a `BFSI` part
    and a `StringPool`.
  - This is not `BFLYT`. Forge has no reader, and no public description was found (one web search, 2026-12-06).
  - **The area card:** `Location_00.buil`, 53 KB.
    - Panes: `N_TypeField_00..03` and `N_TypeDungeon_00..03`, sizes `N_Large_00` and `N_Small_00`, and text panes
      `T_Location_00`, `T_Title_00` and `T_Small_00`.
    - States: `LocationIn` and `ForceOut`.
    - Font: `ZeldaGlyphDeco`.
- **UI pictures:**
  - `UI/Tex/` (257 files) and `UI/CustomTex/` (731).
  - `UI/CtrlGuideSetTable`.
  - `UI/Pouch/PouchTable` and `BottleTable`.
- **Area names:** in `Mals/<lang>/LocationMsg/Location.msbt`, one label an area: `KokiriForest`, `HyruleField`,
  `LostWood`, `InsideTheDekuTree` and so on (`HountedWasteland` is the game's own spelling). In `USen` they are UTF-8
  texts, and `KokiriForest` is "Kokiri Forest".
- **Seen in a game** (owner, 2026-12-07, Longshot `6c06d9810`, Windows 10): a `texts` patch on `USen`, setting
  `KokiriForest` to "Forge Test Woods", changed the card shown on entering Kokiri Forest.
- **Each layout's fixed texts:** `Mals/<lang>/LayoutMsg/<Layout>.msbt`, 39 files (715 labels in `USen`) such as
  `PlayerStatus_00`, `GameOver_00`, `DoCommand_00` (the action prompts: `Talk`, `Open`, `Check`), `MenuOverlay_00`
  (the pause menu's tabs: `ItemMenu` is "Items") and `Title_00` (`0000` "New Game", `0001` "Continue").
- **Seen in a game** (2026-12-09, Longshot `6c06d9810`, Windows 10): a `texts` patch on `USen` setting
  `MenuOverlay_00:ItemMenu` to "Forge Items" renamed the pause menu's Items tab. The area card's name also shows on the
  save list's slots.
- **A running game keeps its screen texts:** an export into a mod the game had open changed `DoCommand_00:Open` and
  `Check`; Longshot hot-reloaded the mod ("1 paths served anew from their next load"), but the prompts kept the game's
  words until the game was started again (owner, 2026-12-09). The game reads these texts once, at its start.

## Longshot text patches

Read from Longshot's `mod-api` branch at `5c1cd9f5b` (2026-11-28): [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md), `game/crates/content/src/patch/parse.rs`, and `text/tags.rs`.

A `texts` patch has `target` (the `Mals` archive), `file` (the message file in it), optional `create`, and `texts`, a list of `{ "op": "set", "label", "text" }` or `{ "op": "remove", "label" }`. A patch file is under 1 MiB with at most 10,000 ops, a label 1 to 255 bytes, and a text at most 16,384 bytes with no control character but the line break. A tag is `{tag:<group>.<type>}`, `{tag:<group>.<type>:<hex>}` with 1 to 255 parameter bytes, or `{/tag:<group>.<type>}`. `{{` and `}}` are braces.

That branch's `content` crate was built outside the game and given Forge's patches for every line of the 16 archives with one character appended: 8,368 patch files parsed, every op applied, and all 330,309 texts came out byte for byte as expected, 217,835 of them with a brace form. Seven lines cannot be written because a `201:10` tag holds more than 255 parameter bytes; those shown were in `pl_PL`. No game run has loaded one of Forge's text patches.

The same branch loads a player's mods only from the profile's `mods` folder, in the order of `profile.json`; the game folder's `mods` is not read. A folder with a `mod.json` (or `mod.toml`) there is a mod, at `mods/<owner>/<name>/` of its id or directly in `mods`. The `editor-mod` build `806715ede` reads the game folder's `mods`, and its `host/mod_text.h` writes no control tags. Newer `mod-api` builds read only `mod.toml` (next section).

At `816d23549` (read on 2026-11-30, not tried in the game) the loader finds a player's mods in the profile's `mods/` and in the development mods that `LONGSHOT_DEV_MODS` names. `Longshot.exe mod run [folder]` links that one folder in for the run, switched on and not written into the list. The game folder's `mods/` is not read (`game/crates/api/src/loader/mod.rs`, `find_player_mods`; `docs/dev/reference/mods.md`). The same commit's `docs/modding/scripting.md` says `mod run` loads each folder of the game folder's `mods` instead; `game/crates/modtool/src/cmd/run.rs` and `tools.md` say the folder given, which is what is recorded here. The scan goes four levels deep and skips names that start with `-`, `_`, or `.`. A folder with a manifest directly in `mods/` may hold any id; deeper, its path must end in `<owner>/<name>` of its id. `scripting.md` says that of two copies of an id, the one at that path wins.

## Placement files: parameters, links, and rails

Read on 2026-11-29 from the 160 `Banc/*/*.bcett.byml.zs` files of the dump in use (data tables version 110).

- Actor keys seen: `Gyaml`, `Hash` (uint64), `SRTHash` (uint32), `Phive`, `Translate`, `Rotate`, `Scale`, `Name`, `Dynamic`, `Links`, `Rails`, `MoveRadius`, `Presence`, `Bakeable`, `IsPhysicsStable`, `IsForceActive`, `ExtraCreateRadius`.
- `Dynamic` is the placement's own settings. Its values here are only bool, int, float, string, and lists.
- `Links` entries are `Dst` and `Src` (uint64 placement hashes) with `Gyaml` and `Name` both `Reference`. An actor's `Rails` entries are `Dst` (a rail hash), `Gyaml`, and `Name`.
- Root keys: `Actors`, `Rails`, `AiGroups` (`Hash`, `Logic`, `References` of `Id`, `Path`, `Reference`), `SimultaneousGroups` and `FarDeleteGroups` (lists of hashes), `PhiveHeader`, `PlgGdTable`, `FilePath`.
- Rails appear only in static files (53 files, 629 rails). A rail has `Hash`, `IsClosed`, `Points`, and usually `Gyaml` and `Name`; a few have `Dynamic`. Kinds: none 196, `Guide` 182, `NavigationMeshRoad` 176, `MiniGameHitTargetConnectable` 45, `SoundControl` 15, `Route` 14, `GambleRaceConnectable` 1.
- A point has `Hash` and `Translate`, and may have `Control0` and `Control1` (absolute positions of the curve's handles), `NextDistance`, `PrevDistance`, `Gyaml`, `Dynamic` (such as `WaitFrame`), `Rotate`, `RouteWidth`, and `Connections` (`RailHash`, `RailPointIndex`).
- The distances are the length of the cubic curve between the points: 2,670 of 2,718 match within 1 percent (11 match the straight distance, 37 neither). The first point of an open rail has no `PrevDistance` and its last no `NextDistance`; a closed rail's points have both.
- Streamed sounds are `Sound/Resource/Stream/<name>.bwav`. Most textures are one to a file, `Tex/<name>.bntx.zs`.
- `MoveRadius` of a walker is how far its rail reaches from where it is placed: for the three walking guards in `Banc/HyruleCastle` it equals the farthest point of the rail to two decimals (7.03, 7.16, 16.41). Longshot's `set` with `rail` or `link` raises it to reach what is named, and never lowers it (`patch/apply.rs`, `reach`; a curve is sampled 16 times a span). A `rails` patch changes no placement's radius.

## Who walks a rail

Read on 2026-11-29 from the dump and Longshot's `docs/dev/reference/content.md` ("Paths and patrols") at `816d23549`.

- A placement's `Rails` reference alone does not move a character. The actor's schedule has to hold the action that walks it: `ActionType` is the MurmurHash3 of `Wander1`, in `DefaultSchedule/ActionSchedule` or a state under `ConditionalSchedule`. Its `Setting/MovingAS` names another gait (`Run`, `Walk_Slowly`, `LookingFor_Walk`, `Swim_Walk`, `FlyMove`); without it the actor's own walk.
- The schedule is found through the actor's pack: `Actor/<name>.engine__actor__ActorParam.bgyml`, `Components/AIScheduleRef`, else the same in its `$parent`. The reference (`?Component/AIScheduleParam/<name>...bgyml`, or `Work/...gyml`) is a file of the RomFS, and a schedule may build on a `$parent` too.
- Placements naming rails, all banks: 207 references to `Guide` rails, 92 to rails with no kind, 48 `MiniGameHitTargetConnectable`, 27 `SoundControl`, 1 `Route`, 1 `GambleRaceConnectable`. 79 actors follow `Guide` rails; 29 of them have no schedule (moving objects, enemies), and most of the rest have `Wander1`.
- Walk and run animations move the `Root` bone forward over one loop: 1.13 m in 60 frames for a Hylian child's `Def_Move_Walk`. At 30 frames a second, as Forge read clips then, the previews ran at 0.23 to 0.6 m/s walking Hylians, 1.87 m/s a cucco's `Move_Run`, and 2.39 m/s a dog's. The game plays clips at 60 frames a second (a game run, 2026-12-19: a clip of real seconds written at 30 a second played twice as fast), so the speeds are twice those, and Forge now reads clips at 60. A rail point's `WaitFrame` is still read at 30 a second, as Longshot reads it; not measured.
- Reported by the owner on 2026-11-30: a rail Forge added, followed by a castle guard whose schedule was edited to `Wander1` (a patch of the schedule file), worked in the game. Timing and speed were not compared.

## A nightly build that did not apply typed patches

Seen on 2026-11-29 on Windows. One profile held two mods made of typed patches, both switched on, which `mod-api` `816d23549` reports as `loads`. Played from Longshot Launcher `nightly-244-6bc3e1af`, with game version `nightly-939-cb0a2763` (source `f1864114`), nothing from either mod showed.

- The log, `LongshotLauncher/logs/last-launch.log`, has `mods: no list yet (.../mods.json): every mod is on, in the order of the folders' names`, then `mods: <folder>: 0 RomFS files` for each mod, and no line about a patch. That build did not read the profile's `mods` switches, and took nothing from a mod without `romfs/`.
- Its `longshot.exe` holds no `mod.toml`, `GameDataList`, `gfx.textures`, or `content.add` text, so it appears to have no typed patches. Its source was not read.
- The launcher added `version` and `last_played` to the profile's `profile.json`. The `mod-api` builder only reports `version`, and still listed both mods as `loads` afterwards.

## Switching a mod on

Read on 2026-11-29 from `mod-api` `816d23549`, and seen in runs on Windows that day.

- A `profile.json` entry for a mod added by hand is `{ "id", "path": "mods/<name>", "on" }`, and the path is one folder name (`api/src/loader/source.rs`). A mod at `mods/<owner>/<name>` is found and loads its manifest, but no entry can name it.
- A confined game does not write `profile.json`: it asks the builder (`set_mods`), and sends only the mods the file already names (`api/src/loader/state.rs`). The builder refuses an ID it does not have (`launcher-profile/src/mods.rs`). So a new hand-added mod switched on in the game is dropped: the log says the file changed and the mod applies at the next start, and the next start has it off.
- On Windows every **Restart now** goes through the builder (`longshot-game/src/rebuild.rs`), which then builds the game again before starting it (`build-driver/src/play.rs`, reason "the game asked for a build"). With a builder made from source the update log showed the whole build starting again for a change of patch files only.

Read again on 2026-11-30 at the same commit, source only (the **Restart now** point was not re-checked):

- An entry's `path` still takes one folder name, `mods/<name>` (`loader/source.rs`; `manifest.md` says the same of a mod added by hand).
- The loader matches entries to the mods it found by id, though. It applies each entry's `on` to the mod of that id whatever its `path` (`loader/mod.rs`, where the list orders the rows), logs nothing about an entry with neither a `path` nor a `version` and `hash` when a mod of its id was found (`find_sources`), and writes such an entry, with no `path`, for a two-deep mod it adds to the list (`loader/state.rs`). So an entry `{ "id": "owner/name", "on": true }` should switch a mod at `mods/<owner>/<name>`, which "no entry can name it" above does not allow for. This was not tried, and how the builder and launcher treat such an entry was not checked. `mods/<name>` remains the form known to work.
- A confined game still sends the builder only the entries the file already has, with their grants other than the unsafe tier's, and the builder refuses an ID it does not have (`launcher-profile/src/mods.rs`, `set_mods`).

## First in-game results for the newer patches

2026-11-29, `mod-api` `816d23549` on Windows, reported by the owner from a mod Forge exported, with another Forge mod on in the same map: a `placements` `remove` took the banner out of the Market, `set` of `Dynamic/Drop__DropActor` on 20 pots changed what they drop (green to red rupees), and the other mod's added actors still showed. The removed banner's collision stayed (see "Removed placements keep their baked collision").

An added placement of an actor foreign to the map: the owner reported on 2026-11-30 that an enemy added to Hyrule Castle, where the game never places it (`Enemy_Peahat_Larva`), had its animations and collision, could hurt the player, behaved normally, and could be killed. It was a plain `add` in the static file, with a position, rotation, and scale and no `Dynamic`.

## A mod's own files and its patches

Read on 2026-11-30 from `mod-api` `816d23549` (`game/crates/content/src/merge.rs`) and `editor-mod` `806715ede` (`host/romfs_merge.c`).

- A mod's patches of a file apply to the file the mods serve, its own `romfs/` copy included. Only a whole file (or a member, or a pack's copy that changes the member) of a mod **lower** in the list drops the patches. Both versions test `patch layer < file's layer`.
- `romfs/<archive>.zs/<member>` puts one member into that archive, and into every other pack under `Pack/` that carries a member of that path. Archives outside `Pack/`, such as `Mals`, are not searched, so a message file goes only into the language named.
- A `rails` patch holds 2 to 256 points a rail (`patch/parse.rs`, `RAIL_POINTS`). Whether the game itself has a limit is not known.
- Longshot's `mod check` on a mod with a message file under `romfs/` reports no problems and warns that such a file must never be shared.
- The map copy Forge wrote for a `mod.json` mod (a grown rail and the walker's reference to it) held the same 552 list entries as Longshot's patch code made from the `mod.toml` export of the same edit. No game run has loaded one of Forge's copies.

## How Longshot applies patches

Read from `mod-api` `816d23549` (`game/crates/content/src/patch`, `merge.rs`, `evfl.rs`).

- A patch file is under 1 MiB and has at most 10,000 ops of one kind. The patches of one target apply by the mods' order and then by the patch file's path, so one mod's files apply in name order.
- A new JSON number becomes an int, an int64 or uint64 when too large, or a float when written with a fraction or exponent. A `set` of a single value keeps the type the file has unless `type` names another; a `set` of a list or dictionary replaces it with the inferred types. Only a `set` (and a key `add`) can name a type.
- `placements`: `add` takes a whole placement, and its `Translate`, `Rotate`, and `Scale` become floats and `SRTHash` a uint. `set` needs the path to exist. `remove` takes only the hash and leaves references to it. `set` with `link` or `rail` adds or replaces the reference to the same kind of target and grows `MoveRadius`; both ends are in the same file.
- `rails` `add` types each point's `Hash`, vectors, distances, and `WaitFrame` itself; other numbers are inferred.
- `rows` `set` needs the path to exist inside the row. `add` puts the row at its sorted place.
- A `flow` patch adds action events and bool-flag branches to a flow, using actors and actions the flow already has.
- Checked on this PC with Longshot's own `content` crate and the dump's files: Forge's data-file patches for 1,058 to 1,447 files a run (three random runs, about 13,000 edits) applied and matched the edits, apart from two keys that were not hashes, which Forge now leaves out; map patches (removal, parameters, a copy, a link, a rail change) applied to a real bank; and the `files.md` flow example and a new flag applied to `Dm_SY_Ocarina` and the flag list. None of this was run in the game.

## Longshot manifest and added placement fields

Read from source on 2026-11-29: `editor-mod` `806715ede`, and `mod-api` `5c1cd9f5b` and `6c87b497`.

| Build | Manifest read | `placements` op `add` with a `path` (a new field on a placement) |
| --- | --- | --- |
| `806715ede` | `mod.json` only | Adds that key (`host/mod_patch.c`, `read_place_op`) |
| `5c1cd9f5b` | `mod.toml` or `mod.json`; a mod holding both is refused | Refused |
| `6c87b497` | `mod.toml` only; a `mod.json` is not read (`docs/modding/manifest.md`) | Refused |

- `mod.toml` needs `id`, `name` (1 to 128 bytes) and `version` (`major.minor.patch`). A mod that only changes files needs no permissions. An id half is 1 to 64 of `a-z 0-9 . _ -`, starting and ending with a letter or digit, with no two of `. _ -` together; `longshot` and `system` are reserved.
- In `6c87b497`, a folder with `romfs/` and no `mod.toml` is a plain file mod: its `patches/` still apply, and it is named `local/<path under mods>` (`game/crates/api/src/loader/mod.rs`, `find_mods` and `build_layers`).
- In `mod-api` (`game/crates/content/src/patch/parse.rs`), a placement `add` takes the whole placement and no `path`, and a `set` of a field the placement lacks fails (`its path is not in the document`). A patch file with an op that does not parse is refused whole.
- A key patch (`ops`) can add the field: `{"op": "add", "path": "Actors/<index>/Scale", "value": [1.0, 1.0, 1.0]}`, where the index is the placement's position in the file's `Actors` list. A number without a decimal point becomes an integer there. Placement `add`s go to the end of the list, so they do not move earlier positions; a `remove` does.

Checked on 2026-11-29: the patch reader's own source files from `6c87b497`, built outside the game, parsed all three patches of a Forge export of a real map (one placement moved and scaled, one added, one text line). The two placement patches were applied to the dump's bank with no failed op, and the scaled actor had float `Translate` and `Scale`. The text patch was parsed, not applied. The manifest was read with another TOML parser, not Longshot's. Nothing was run in the game.

### Run in the game

On 2026-11-29 the owner reported that a Forge mod showed in the game: a `mod.toml` and one `placements` patch with six whole-actor `add`s to a map's static bank, in a profile at `mods/<name>/`, switched on in `profile.json`, on `mod-api` `816d23549` built on Windows 10 with the three local fixes below. Added `Scale`/`Rotate` fields and text patches were not part of that mod.

- A placement `add` makes whole numbers in `Translate`, `Rotate` and `Scale` floats, and sets `Hash` and `Phive/Placement/ID` itself (`game/crates/content/src/patch/apply.rs`).
- A folder holding a manifest is found up to four levels below `mods`. A mod with a manifest that `profile.json` does not list starts off.
- This commit reads no `mod.json`; one beside the `mod.toml` did no harm.
- Start a profile through `longshot-builder play`: the sandboxed game cannot write `profile.json` or the settings itself.

Unfixed, `816d23549` did not work with a profile on Windows. Its own file tests are written to run under Wine.

| Fault seen | Cause | Local fix |
| --- | --- | --- |
| Start ends: the saves folder "could not be made" | `host/hos_main.c` chose the save folder before the sandbox's file layer was in, and kept the refusal | Skip that early call inside the AppContainer |
| Start ends: "the game cannot write there" | `builder/crates/build-core/src/files_windows.rs` opened a file without `FILE_READ_ATTRIBUTES`, so its own link check failed on write-only opens | `open_in` adds that right to its open |
| Profile mods reported "not in the profile" | The handle given to the game lacked that right, so `std::fs::symlink_metadata` was denied | The handle given carries it too, as `CreateFileW`'s does |

The same commit built without `LONGSHOT_ROOT` set to a plain path failed to compile: the builder found its checkout as a `\\?\` path, and the compiler did not follow includes there.

## Game data flags

`GameData/GameDataList.Product.<version>.byml.zs` is a big-endian BYML (`BY`) in the checked dumps. `Data` holds a list for each kind. `Bool` (11,292 rows) and `Int` (1,259 rows) rows have `Hash`, the MurmurHash3 x86 32 of the flag's name with seed 0, and `DefaultValue`. Longshot's [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) names the hash.

Link's magic is two `Int` rows of that list, found by hashing candidate names against the local dump on 2026-12-03: `PlayerStatus.MP` (current magic) and `PlayerStatus.MPMax` (the most). `PlayerStatus.Life`, `PlayerStatus.MaxLife` and `PlayerStatus.CurrentRupee` are `Int` rows too. `PlayerStatus.CurrentMP`, `PlayerStatus.Magic`, `PlayerStatus.MagicPoint` and `PlayerStatus.MaxMP` are not in the list. Longshot's `player.state()` and `player.set` have no magic field, and its docs give no range for these flags. In the owner's run on 2026-12-03 (Longshot `v3.2.0-255-gd6b5bd512`, Child Kokiri Forest, a full meter), `PlayerStatus.MP` read 480, and `flags.set("PlayerStatus.MP", 479)` was taken (`game.flags.set PlayerStatus.MP 480 -> 479` in `start-log.txt`). The next load of the same map read 480 again and wrote 480 -> 479 again, and the owner saw no change. A larger change (240) did the same, also in mid-play with no map load. Confirmed later the same day with Longshot's write-watch: the flag is a mirror. The game keeps Link's magic in a record among his components, keyed by the `PlayerStatus.MP` and `PlayerStatus.MPMax` hashes, and its flag manager sets the flag back to that value on the next frame. Writing the record changes the meter, and the flag follows. A mod cannot reach that record through the API, so Forge cannot work around it: [MagicBeanDev/Longshot#3123](https://git.magicbean.dev/MagicBeanDev/Longshot/pulls/3123) makes a write of `PlayerStatus.MP` also write the record (found by its key), and with it a Forge rule that decreased magic by 240 dropped the meter to half. The block stays **Preview** until a Longshot release has it.

`EventEventFadeIn` and `EventEventFadeOut` take `Color` (0 or 1), `Length` (0 to 3), `IsWaitEnd` and `IsNoPlayAnime`. What the numbers mean has not been measured.

`EventQueryHavePlayedEvent` names an event in `EventName`; for all 23 names the flows use, `HavePlayedEvent.<EventName>` is a `Bool` row. `EventExecuteProgressChallengeStep` names a `ChallengeName`; for all 43 used, `Step_<ChallengeName>` is an `Enum` row. All 143 names that `EventQueryIsGameDataBoolExp` uses are `BoolExp` rows.

An `Enum` row (130 rows) has `DefaultValue`, `RawValues` (the value names in order) and `Values` (their hashes, in the same order: all 2,295 are the MurmurHash3 of the name at that place). A challenge's step is the enum `Step_<ChallengeName>`, with values such as `NotReady`, `Ready`, `Step01` and `Complete`. Of the 311 steps the flows set or compare, 310 are in their row; `Minigame_DampeRace_TreasureBoxState` is compared with `OpenRupee`, which it lacks.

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

All 143 expressions the flows query use only the worked-out operators. None of these readings has been measured in the game.

Operator 12 is read as strictly after because 7 of its 271 uses compare with an enum's first value, which "at or after" would make always true; one expression is `NOT (== Complete) AND (12, NotReady)`; and the game's logic nodes give IsAfter and IsEqual as separate outputs (outside notes). Against it, `LinkSleepInBed` asks `..._IsAfter_Step09_Exp` and then sets `Step09_01`, which reads more naturally as "at or after".

Longshot's `game.flags.get` looks a name up by its hash in the Bool, Int, Float, Enum, Text and UInt containers. It has no `BoolExp` container.

### The other kinds, and what a row says about saving

Read on 2026-11-30 from `GameDataList.Product.110` of the `v3.2.0` dump. `Data` has 26 lists:

| List | Rows | List | Rows |
| --- | --- | --- | --- |
| `Bool` / `BoolArray` | 11,292 / 13 | `String16` / `32` / `64` / `64Array` | 1 / 2 / 54 / 5 |
| `Bool64bitKey` | 11,657 | `WString16` / `WString16Array` | 2 / 2 |
| `BoolExp` | 884 | `Vector3` | 26 |
| `Int` / `IntArray` | 1,259 / 156 | `Float` / `FloatArray` | 89 / 4 |
| `UInt` / `UIntArray` | 97 / 33 | `Int64` / `Int64Array` | 33 / 4 |
| `UInt64` / `UInt64Array` | 6 / 4 | `Binary` / `BinaryArray` | 11 / 2 |
| `Enum` / `EnumArray` | 130 / 14 | `Struct` | 874 |

- Every row has `Hash`, `ResetTypeValue` and `SaveFileIndex`. Rows other than `Bool64bitKey` and `BoolExp` have `DefaultValue`. Array rows add `OriginalSize`, most also `TotalSize`.
- `Hash` is a u32 except in `Bool64bitKey`, where it is a u64 and there is no default. 3,686 of those keys equal a placement's `Hash` in some `Banc` file. What the others key on is not known. `ExtraByte` appears on 2,424 of the rows.
- A `Struct` row's `DefaultValue` is a list of `Hash` and `Value` pairs, taken to be its members.
- `ResetTypeValue` has several values (`Bool`: 8 on 9,784 rows, then 9, 24, 1, 33, 288). The bits have not been worked out.
- `SaveFileIndex` is -1, 0, 1, 2 or 3. `MetaData/SaveDirectory` lists four files in order (`slot_%02d/progress.sav`, `option.sav`, `slot_%02d/caption.sav`, `account.sav`), so the index is read as the file, with -1 not saved (1,037 `Bool` rows). That reading has not been checked in a save. `MetaData` also holds the save sizes and offsets (`SaveDataSize`, `AllDataSaveSize`).

### Recovering flag names

The list holds hashes and no names. Hashing the strings of the `v3.2.0` dump (values and keys of the BYML files in `AI`, `Banc`, `Chemical`, `Component`, `Event`, `Game`, `GameParameter`, `Logic`, `Reaction`, `RSDB`, `Sequence`, `UI`, `WorldMgr` and of every pack, event flow string parameters, printable runs in AINB files, and the built names `HavePlayedEvent.<event>`, `IsGet.<actor>`, `IsGetAnyway.<actor>`, `Step_<challenge>`) named:

| List | Named | Rows |
| --- | --- | --- |
| `Bool` | 5,952 | 11,292 |
| `BoolExp` | 488 | 884 |
| `Enum` | 60 | 130 |
| `Int` | 167 | 1,259 |
| `Float` / `UInt` | 17 / 5 | 89 / 97 |
| `String64` / `Struct` / `IntArray` | 19 / 36 / 0 | 54 / 874 / 156 |

The rest were not found by this method. They may be named only in the game's code, or built from parts. The `BoolExp` rows are not in hash order.

### Where flags are named

- A placement's `Presence/FlagName`: 1,723 name a `Bool` and 1,070 a `BoolExp`, over all `Banc` files. 394 of them have `Presence/IsCheckLazy` true (`modding-with-editor` dump); in [one test](#a-flow-that-sets-a-new-flag) a lazy and a non-lazy placement both appeared at once when their flag was set, so what it changes is still unknown.
- A schedule state's `ConditionFlag`: 171 name a `Bool` and 165 a `BoolExp`, over the 315 loose schedule files.
- AINB files: 2,115 distinct flag names (`Bool`, `Int`, `Enum` or `BoolExp`) appear as strings in 1,401 of the 5,036 distinct files, 1,189 of those with `logic` in their name. This is a string scan, so it does not say which node reads or writes them.
- `Event/ResidentEventList`: an entry may name `StartGameData` or `FinishGameData` beside its event. What they do is not known.

## Dialogue calls

- `EventTalk` has `MessageId`, `ChoiceNumber`, and `ChoiceLabel1` onward. An answer's text is in the same message file under the label number in four digits. In `Npc_Kokiri_008_Child`, labels `0001` and `0000` are the two answers, and case 0 of the following `EventQueryTalkChoice2` goes to the first.
- `EventQueryIsGameDataBool` takes case 0 for a set flag. `EventQueryIsGameDataInt` takes 0, 1, or 2 for less than, equal to, or greater than its `Value`. `EventQueryPlayerIsChild` takes 0 for a child, and `EventQueryIsOnRecentTalkFlag` takes 0 for a repeat talk. The last three are from outside notes and have not been checked by Forge.
- Message tag `0:4` starts a page. `0:3` sets a colour by a u16 index, with `FFFF` to return. Tags in group 2 carry a value name as a u16 length and ASCII. `201:13` appears before item names, so it is treated as grammar and ignored.

## Event flows

`Event/EventFlow/<name>.bfevfl.zs` is a little-endian `BFEVFL` file, version bytes `00 04 00 00` in every file checked. When Forge's reader was written, Longshot's modding API and `docs/dev` did not describe the layout. At `816d23549` the header comment of `game/crates/content/src/evfl.rs` says how Longshot's flow patches rewrite a file (events moved past the old relocation table, then a new table) and cites the [evfl](https://github.com/leoetlino/evfl) library for the layout. Both are GPL, so Forge takes no code from them. The `modding-with-editor` and `v3.2.0` dumps hold 914 files: 653 with one flowchart and 261 with one timeline. Thirteen names also have a `<name>.110.bfevfl.zs`. Forge takes the highest number. `Event/EventFlow/EventFlowFileEntry.Product.110.byml.zs` holds `Versions`, a map from name to `"110"` for exactly those thirteen names (read 2026-11-30), so the file the table names is the one Forge takes.

Pointers are u64 offsets from the start of the file. A string is a u16 length and UTF-8. A dictionary is `DIC `, a u32 count, then count + 1 entries of 16 bytes whose last eight point to the key; the first entry is the root.

Header: `FF FE` at `+0x0C`, a u32 pointer to the file name's characters at `+0x10`, u16 flowchart and timeline counts at `+0x20` and `+0x22`, and pointers to the two pointer arrays at `+0x28` and `+0x38`.

| Record | Size | Fields |
|---|---|---|
| Flowchart `EVFL` | 0x48 | u16 actors `+0x10`, events `+0x16`, entry points `+0x18`; name `+0x20`; actor, event, entry dictionary, and entry arrays at `+0x28` to `+0x40` |
| Actor | 0x38 | name, second name, argument name, action names, query names, parameters; u16 action and query counts at `+0x30` |
| Event | 0x30 | name; u8 type at `+0x08`; fields below |
| Entry point | 0x20 | variable dictionary `+0x08`, variables `+0x10`, u16 variable count `+0x1A`, u16 first event `+0x1C` |
| Timeline `TLIN` | | f32 duration `+0x10`; u16 actors, actions, clips, one-shots, sub-timelines, cuts from `+0x14`; name `+0x20`; actors `+0x28`, clips `+0x30`, one-shots `+0x38`, sub-timelines `+0x48`, cuts `+0x50` |
| Clip | 0x18 | f32 start, f32 duration, u16 actor, u16 action, parameters `+0x10` |

Event types, with u16 fields from `+0x0A`. `0xFFFF` as a next event ends the flow.

| Type | Meaning | Fields |
|---|---|---|
| 0 | action | next, actor, action; parameters `+0x10` |
| 1 | switch | case count, actor, query; parameters `+0x10`, cases `+0x18` |
| 2 | fork | branch count, join event; u16 branch events at `+0x10` |
| 3 | join | next |
| 4 | sub-flow | next; parameters `+0x10`, flowchart `+0x18` (empty for the same one), entry `+0x20` |
| 5 | sub-flow switch | case count; parameters `+0x10`, cases `+0x18`, flowchart `+0x20`, entry `+0x28` |
| 6 | return | u32 value at `+0x0C` |

A case is eight bytes: u32 value, u16 next event. A type 5 case matches the value a type 6 event of the called flow returns. The meanings of types 5 and 6 were read from how their values pair up in the files; they have not been watched in the game.

A parameter list is a container: u8 type 1, u16 count at `+0x02`, a key dictionary at `+0x08`, then a pointer per item. An item is u8 type, u16 count, and its values from `+0x10`: 0 argument (string), 2 int, 3 bool (nonzero is true), 4 float, 5 string, 9 float array, 12 actor identifier (two strings). Those are the types seen in event parameters. The reader also accepts int, bool, and string arrays as 7, 8, and 10. An entry variable is eight bytes of value or a pointer to an array, a u16 count, and the u8 type; the flows hold ints and bools.

`EventTalk` and the balloon actions name their text in `MessageId` or `MessageID` as `<message file>:<label>`, the same string as the locale key. Of 10,197 distinct keys in the converted scripts, 10 are not in the `USen` text. Those listed in a check were in `Npc_Kokiri_001_Shop_Child`. Timeline time units have not been measured.

### Adding and replacing lines by patch

What Forge's [conversation changes](godot-project.md#conversations) rest on. Read on 2026-12-01 from Longshot `e58f22d68` (`content/src/evfl.rs`, `content/src/patch/parse.rs`, `docs/modding/files.md`) and measured on the `modding-with-editor` dump.

**How the two operations combine** (source; the doc says the same of the first two points):

- A `branch` moves to the new check everything that led to `before`: each step's next, each switch case, each fork branch (never a fork's join), each entry point, and the `next`, `then`, and `before` of the steps **earlier operations added**. The check goes to `then` while the flag is set and to `before` while it is clear. There is no check for a clear flag.
- Two checks put before one step chain: the later one comes first, and its clear side is the earlier one.
- Operations apply in order, and `next`, `before`, and `then` name a step of the flow or the `id` of an earlier operation. Patches of one flow apply in turn, each to what the one before made, so a later patch's check also moves an earlier patch's steps.
- An actor is found by its name alone, the first of that name. 236 of the 640 flowcharts have two actors with one name.
- A number in `params` written without a fraction becomes an int, so a float needs one (`2.0`).

**Shapes that need no loop.** An added step that leads to the step its own check is put before is led back to the check. The order below keeps every route as meant, with `X` the game's step and `A` a flag that is always set:

| Change | Operations, in order |
| --- | --- |
| New steps while `F` is set, going past `X` or ending | the actions; `branch` before `X`, flag `F`, then the first action |
| The same, always | the actions; `branch` before `X`, flag `A`, then the first action |
| New steps that go on to `X` | first of all, `G`: `branch` before `X`, flag `A`, then `X`. The actions end at `X`; the check goes before `G` |
| New steps while `F` is **clear** | with `P` the first check or step at `X` so far: `Q`: `branch` before `P`, `A`, then `P`; `C`: `branch` before the first action, `F`, then `P`; `branch` before `Q`, `A`, then `C` |
| Several changes at one step | all actions first, then each change's checks from the last to the first, each before the one so far |
| Changes at several steps | every `G`, then every action, then every check. A route that goes past one step into another names that step's `G` where it has one |

**Talk steps.** 9,949 `EventTalk` steps; 9,613 have only bool, int, float, and string parameters, so a patch can copy them. 9,937 have the same 22 parameters and 12 have two more. Of the 349 flowcharts a `branch` can change, 289 have a talk step to copy from an actor found by name, and 324 can set a bool flag.

**Text boxes.** Over the 20,748 boxes of the `USen` event messages (split at tag `0:4`, tags removed): 10,493 hold one line, 9,108 two, 1,147 three, and **none more**. The longest line is 73 characters, the 99th percentile 60. What the game does with more is not known.

**Which conversations a character has.** Its schedule's `EventEntry` names `EventSetting` rows, each a flow and an entry point ([below](#the-tables)). Many states of the story name the same entry.

**Checked outside the game** (2026-12-01, Longshot `e58f22d68`'s `content` crate): Forge exported random changes at up to 16 steps in each of the 349 flowcharts (334 could take some), with lines, flag checks of both kinds, flag settings, and all three ways on. Longshot applied all 23,364 operations of the files checked (14,016 of flows, 9,345 lines of text, 3 flags), 0 failed. Forge's reader read each of the 334 written flows with the same 14,016 added steps, nexts, cases, entry points, and parameters as Forge's own model of the patch, and none of the added steps led round to itself. 9,345 added lines were read back from `USen`, `EUen`, and `JPja` (new labels in existing message files).

**Played** (owner, 2026-12-01, the same build, with only this mod switched on): a mod made with the dock, of one change at the switch `Event12` (`EventQueryHaveTalked`) of `Npc_Kokiri_012_Child`. While a new project flag is clear, it says a new line, sets the flag, and ends the conversation. Its patch is two actions and three checks (the shape for a clear flag). The owner reported that it was working, without saying what was seen talk by talk. The game's log shows the merged copies of the flow, the flag list, and `Mals/USen` being used, and no failed mod operation was found in it.

**Not tried in the game:** new steps that go on to the game's step, an always-on change made with the dock, several changes at one step or at steps that lead to one another, lines added at a fork, and a message file created in a language that lacks it. A line in place of the game's behind an always-set flag, and a flag set by a flow, have also worked from hand-written patches ([test 1](#a-flow-patch-applied-and-played), [test 2](#a-flow-that-sets-a-new-flag)).

### Navi's speech balloons

Read on 2026-12-02 from the `v3.2.0` dump. A flow step `Npc_Navi.EventNaviRequestBallonMessage` has an `Index` (185 uses, 165 distinct values up to 499) and no message id. The text is in `Mals` `EventFlowMsg/NaviChat.msbt` (245 labels, `Near_*`), named by an entry of `Pack/NaviBallonMess.pack.zs`: 246 files `Game/NaviBalloonMessageParam/<Name>.game__navi__NaviBalloonMessageParam.bgyml`, each with a `LabelList` (labels and a proportion), a `ConditionList` (a game flag and a condition type), a `Priority`, and a Japanese `Name`. Example: `HyruleCastle002` has the label `Near_1303` ("He's not gonna budge...") under the flag `HavePlayedEvent.HyruleCastle_FoundBySecurity`, named "after talking with the gate guard soldier", and `Npc_Hylia_Soldier_009_Child` `Event79` (`Index` 164) is where the owner heard it. **How `Index` finds an entry is not in the dump** (checked again 2026-12-02: the entries hold no number, `Index` reaches 499 against 246 entries, no `GameDataParamInt` is 164, the game image has no table of the entry names or their CRC32, and no game data array has about 500 places; only a shared flag links them, as `HavePlayedEvent.HyruleCastle_FoundBySecurity` does for this flow and `HyruleCastle002`, which holds for 20 of 188 balloon steps at best): it is not the entry's place in the pack (2), its place among the sorted names (158 for that entry), a Murmur3 or CRC32 order of the names, or the order of the `Name` field. The `Index` values look like numbers of an enumeration (the shop's are 1 to 8). Replacing a line is a texts patch `set` on its label in `EventFlowMsg/NaviChat.msbt` (the same shape as any text patch, and it was checked to pass the patch checker); the label may be used by other entries, so it can change more than one balloon.

### A character's own text balloon

Read on 2026-12-02 from the generated `events/Npc_Kokiri_013_Child.cs`: the short "Near" line a character shows over their head is the flow action `Npc_EventStarter.EventTriggerBalloonMessage` (parameters `IsChallenge` false, `DisplayFrame` 180, `IsIgnoreDisplayKeepDepth` false, `IsDisplayInTerror` false, `NotOverriddenByInterestBalloon` false, `MessageID` `EventFlowMsg/<flow>:Near_01`), not `EventTalk`, which opens the dialog box. Its steps end the flow (`Next` -1). Forge's Dialog tab adds one as a patch `action` step with a new label in a texts patch; whether the game shows a balloon step that Longshot added, and what it does when the step is followed by a talk step, **has not been tried**.

### Sizes and shapes seen

Read on 2026-11-30, newest file of each of the 901 names (640 flowcharts, 261 timelines):

- Flowcharts hold 72,048 events (median 69, 95th percentile 377, largest 783) and 5,350 entry points, of which 5 declare variables. 3,410 parameters take an argument by name.
- 3,666 forks, 8,752 sub-flow calls (3,835 to another file), 886 sub-flow switches, 568 returns.
- 962 action and query names in flowcharts, 94 action names in timelines (50 of them only there). Each parameter of a name has one literal type wherever it is used, so a typed list of calls can be read from the flows.
- 68 of the 198 queries have a case value above 1, up to 99. 11,530 switches (sub-flow switches included) have at most 43 cases each, 8 of them more than 32. A fork has up to 24 branches.
- Graph shape: 48 flowcharts have a cycle. 414 flowcharts have a step other than a join that two or more steps lead to (4,191 such steps). Every event is reached from an entry point, 4,821 from more than one. From one entry point (following next steps, cases, branches and joins, not sub-flow calls) the reachable events number: median 10, 95th percentile 44, 99th 76, largest 277.
- Actor records: 1,359 have a second name, 222 an argument name, and 6,313 have a parameter list, each of those with `EventMemberCreateMethod`, `IsBindNearestActor`, `IsGrounding`, `IsWorld`, `UseEventModelAnime` and `UseEventAS`; others add equipment and binding keys. 581 distinct actor names. Forge's reader returns these, and its C# conversion keeps only the two names.
- 349 of the 640 flowcharts (52,596 of the 72,048 events) have the actor `GameDataActor` with the query `EventQueryIsGameDataBool`, which Longshot's `branch` flow patch needs. Of 43,866 action events, 7,304 have a parameter that is not a bool, int, float or string (arrays, arguments), which a flow patch cannot write.

### Node definitions

`AI/`, `Logic/` and `Sequence/NodeDefinition/Node.Product.111.aidefn.byml.zs` are dictionaries from a node name to `Inputs` and `Tags` (5,531, 523 and 433 names). `Inputs` is a dictionary by type (`Bool`, `Int`, `Float`, `String`, `Vector3`, and C++ type names), each holding parameter names with a `default`. All 962 flowchart call names and all 94 timeline action names are defined there. Their tags separate them (`EventNode`, `EventQuery`, `EventTrigger`, `AIScheduler`, an `EventColor_*`), but only one of the flowchart names has any `Inputs`, so an event call's parameters are not listed there.

### A flow patch applied and played

On 2026-11-30 a mod of one `flags` patch (a new `bool` with `default` true), one `flow` patch of `Npc_Kokiri_012_Child` (two `action` steps of `EventTalk`, each behind a `branch` on that flag), and a `texts` patch for `USen` and `EUen` (two new labels) was applied to the `modding-with-editor` dump's files with the `content` crate of Longshot `e58f22d68`. Forge's `mod/` folder export had written it, with no warning.

- All nine ops applied. The flag was appended with `DefaultValue` true, `ResetTypeValue` 0 and `SaveFileIndex` -1.
- Forge's reader read the patched flow: 61 events became 65. The new events are named `<mod id>.<op id>`. Each `branch` is an `EventQueryIsGameDataBool` switch with case 0 to the new step and case 1 to the step it was put before. Only the two steps that led to those (`Event12`, `Event2`) changed.
- Every `EventTalk` parameter of this flow is a bool, int or string, so a copy of one with another `MessageId` is a complete `action` op.
- The new labels were added, and the message file's other texts and the archive's other files came out unchanged.
- **In the game** (owner, 2026-12-01, the `mod-api` build `e58f22d68` on Windows, the mod added by hand to a profile that holds three other mods): the new first line showed. So a `flow` patch's `branch` and `action` run, a new flag with `default` true reads as set to the flow, and a `texts` patch's new label is shown. The game's log shows the merged copies of `Mals/USen`, `GameDataList`, and the flow being used, and no failed op was found in it.
- The second pair (the repeat talk line) has no report.

The flow's talk entry, for a new game by Forge's reading: `EventQueryHaveTalked` (case 1, not yet) leads to the first greeting `Event7`; else a talk that is not a recent repeat says `Event32` and then one of two tips, and a recent repeat goes to the tips directly.

### A flow that sets a new flag

On 2026-12-01 a second mod was applied on top of that one with the same code: two `flags` adds, a `flow` patch of `Obj_Kokiri_Signboard_GuideAction_A_04` (the two jump signs by the pond in child Kokiri Forest), a `flow` patch of `Npc_Kokiri_012_Child`, two `placements` adds whose `Presence` names a new flag, and one text label. Every op applied, Forge's reader showed the intended routes through both flows, and the bank's own placements came out unchanged.

- 390 of the 640 flowcharts have `GameDataActor` with `EventTriggerSetGameDataBool`, and 324 of those also have the query a `branch` needs (newest version of each file, `modding-with-editor` dump). Its parameters are `GameDataName` (string), `Value` (bool) and `Index` (int, -1 here), so a copy of one with another name is a complete `action` op.
- The sign's `Talk` entry calls `SignboardWood#Talk_ReadableOnlyFront`, then checks `Area_JumpDisplay_02`; while clear it sets that flag and `Area_JumpDisplay_01`.
- A `branch` also moves what **earlier ops of the patch** added: an added action whose `next` is the `before` event is led to the check instead (Longshot `e58f22d68`, `content/src/evfl.rs` `redirect`; read in the source, not run). So "check a flag that is always set, do one thing, go on to the same step" written as an `action` and then a `branch` loops. Lead the added step past that event, or end it.

**In the game** (owner, 2026-12-01, the same build, with only these two mods switched on):

- Reading a sign made both new placements appear **at once**, in the map the player was in: a pot with `IsCheckLazy` false and a liftable rock with it true. No difference between the two was reported.
- Both stayed there between map loads (the game's log shows a trip to the Lost Woods and back).
- The Kokiri's lines changed. The owner did not quote them.
- So a `flow` patch sets a new flag, a placement's `Presence` follows it as it changes, and it lasts across a map change. Saving, loading a save, and quitting were not tried; Longshot says such a flag is never saved.

### A flow under a new name

On 2026-12-01 a copy of `NpcSecurityGuard.bfevfl` (2,968 bytes; entry `Talk` calls `InitTalk#InitTalk`, then one `EventTalk` of `Npc_EventStarter`) was made under the name `NpcForgeEvTest04`, a name of the same length that the game has no flow of.

- In this file one string is the header's file name (u32 at `0x10`), the flowchart's name, and its key in the flowchart name dictionary (pointer at `0x30`). Changing its characters changes all three; no offset moves.
- A one-name dictionary's tree node holds the lowest set bit of the name, counted from the last character. Both names give bit 2, so the lookup (Longshot's `evfl.rs` reading of it) finds the new name unchanged. Another new name may need that number rewritten.
- One message label was changed the same way, to a label a `texts` patch adds, so that the copy's line differs.
- Compressed with dictionary 1, as the game's flow is, and put in `romfs/Event/EventFlow/` of the mod.
- The mod also registers two events (both tables) and points two characters' talk at them: one names the new file, the other, as a control, the game's own flow.
- Longshot `e58f22d68`'s code applied the patches and its flow code read the new file (a probe step added); Forge's reader showed the new name and label. 15 bytes differ from the game's file.
- **In the game** (owner, 2026-12-01, the same build, with only this mod switched on): both characters' talk worked, the one that names the new file and the control. The log shows `NpcForgeEvTest04.bfevfl.zs` read from the mod's `romfs/` as the map loaded, and "1 added files estimated" for the resource size table. So **the game loads an event flow of a name it does not have**, registered by both rows, with nothing more.
- Such a copy is the game's file, edited: it must not be shared.

### A script that hears a flag

On 2026-12-01 a mod of a `flags` patch, a `flow` patch of `Npc_Kokiri_012_Child`, `texts` patches, and a script was written to Forge's `mod/` folder, with its own `mod.toml` (permissions `state.read`, `state.write`). The conversation switches a patched flag on and says two lines; the script watches that flag, writes a second flag at once, and a third at the first frame in play; the next talk's branches say which of the two are set.

- Longshot `e58f22d68`'s game code reads a flag by the hash of the name a script gives (`api/src/services/game.rs`, `game-core/src/watch.rs`; read in the source), Bool flags among them, so a flag of a `flags` patch needs no name list. The reference says otherwise (a name list).
- Its writes page says `flags.set` writes only while the game is in play, and returns false otherwise. `flagChanged` reads a watched flag once a frame, and the first read after a listener names it tells nothing.
- Longshot's `mod check` found no problem in the exported mod, and `mod test` passed three tests of the script over its fake game (with the mode set to `movie`, the first write returned false and the second landed). In the fake game, `setFlag` without `kind` makes an Int flag.
- Longshot's code applied every patch; Forge's reader showed each route through the flow.

**In the game** (owner, 2026-12-01, the same build, with only this mod switched on; the next talk said "only the write after our talk landed", and the log agrees):

- The mod's patches loaded at the start while its script waited, off, for the permissions. The player allowed them in the game's prompt, and the script **started in the same run**.
- The script heard the flag the flow set, with the mode **`movie`**: a talk is not play.
- Its write during the talk returned false (the log's debug line: "write not now (not in play)").
- At the first frame in play, 434 frames after it heard the signal, the write was taken, and a second later read back 1; the first flag read 0.
- **The next talk's `branch` saw the flag the script had written.** So a flow and a script can pass flags both ways, the script's writes only between events.

### A flag over a save and a load

On 2026-12-01 a mod of two new session flags, a `flow` patch of `Npc_Kokiri_012_Child` that sets both, two placements (one shown while the first flag is set, one while it is clear), and a script (permissions `state.read`, `state.write`, `storage`) was played on Longshot `e58f22d68`. The script copies the first flag into a `saveFlags` switch of its own and writes the switch back into the flag after a load. The owner talked, saved to a slot, and loaded it **without quitting**.

- **A load in the same run keeps session flags.** After it the second flag, which the script never writes, was still set.
- **The save flag did not survive.** The script was told `slot none` for the whole run, including at the save and the load. The load passed through the mode `title`, where `storage.save` was emptied, so the script read 0 and wrote 0 over the flag the game had kept. The mod's save data folder (`saves/modstore/` of the profile) stayed empty although the slot's `progress.sav` was written.
- **Cause, read in the source:** nothing in the running game reports a slot as read, written, created, or deleted to the storage service (`api/src/storage.rs`, `Note`). Only that file's tests, another test, and the fake game send those notes, so `storage.save` is never written to disk and `slot()` stays null. No other branch of the local checkout sends them either, nor does upstream `mod-api` at `5740a5dff` (read 2026-12-01). The save request has a listener hook there (`game-core/src/session.rs`, `set_save_listener`) that nothing registers. The earlier C version of the mod API sent the notes from its file layer (`host/nn_fs.c`, read at `9e2e8870c`); the Rust port of the storage service lacks those calls. The `mod test` pass over the fake game could not show this.
- `saveWriting` fired for some saves of the run and not between the talk and the load, where the slot was written.
- **A placement shown while a flag is clear appeared** when the script cleared the flag after the map had loaded (the owner saw the rock appear; the other object was not reported).
- Not seen: whether quitting clears the flags (Longshot says they are never saved).

So a persistent flag cannot be made this way on this build.

### A condition added to one of the game's placements

On 2026-12-01 a mod exported by Forge gave `Npc_Hylia_Soldier_009_Child` of Hyrule Castle (position 175 of the static file, which had no condition) a `Presence`, with an `ops` `add` of `Actors/175/Presence`: a new bool flag that starts set, `IsNegation` true, `IsCheckLazy` false. The mod also added the flag. On Longshot `e58f22d68` the guard was **not in the game**: the owner saw no actor, collision, or interaction. The log shows the merged bank used and the map loaded. The same day, with `IsNegation` false and the flag still starting set, the owner saw him **there as normal**. So a condition added to a placement by position decides whether the game places it.

### Writing an event flow

`EventFlowWriter` (`Forge.Import`) writes a `BFEVFL` file from nothing. The layout was read from the game's files, and checked by building each of them again from what Forge's reader finds: **597 of 653 files with a flowchart come out byte for byte the same** (2026-12-24). 53 differ only in an actor's `+0x34`, and 3 in length (`Dm_SY_Get`, `LinkSleepInBed`, `Dm_SY_Ocarina`).

- Header: version `00 04 00 00` at `+0x08`, `FF FE 03 00` at `+0x0C`, u16 at `+0x16` the first block's offset, u32 at `+0x18` the relocation table's offset, u32 at `+0x1C` the file's size, name dictionaries of the flowcharts and timelines at `+0x30` and `+0x40`.
- Flowchart: u32 at `+0x04` the string pool's offset, counted from the flowchart; u16 at `+0x12` and `+0x14` all actions and all queries.
- Actor: u16 at `+0x34` the entry point it belongs to, or `0xFFFF`; u16 at `+0x36` is 1.
- Entry point: `+0x00` the list of sub-flow calls and u16 at `+0x18` its count. 24 bytes are kept free for each entry.
- A switch's cases are written before its parameters. A parameter's texts follow the parameter, and are not in the pool. The pool is sorted by the names' bits, the lowest first, as the dictionaries are.
- The relocation table lists a null pointer too for an actor's actions and queries, the header's timeline array, and an entry's `+0x00` and `+0x10`; it does not list one for missing parameters, or an item's `+0x08`. Its section is as long as the file up to the pool's end, rounded up to 2.
- A fork's branches end with no next event (all 11,858 in the game do); the join is named by the fork only.

**Seen in the game** (owner, 2026-12-24, nightly-1759): a flow written from nothing, with forks in it, was loaded and played to its end.

### Steps a cutscene uses

What the [Cutscenes tab](godot-project.md#the-cutscenes-tab) puts on a timeline becomes steps of the game's own actions, with the parameters the game gives them (names and types compared with every use in the dump, 2026-12-24). **Seen in the game in a flow of Forge's** (owner, 2026-12-24): Link put at a place, a character turning to Link, and lines beside them. The others were not.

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

A character's `Target` is 0 for a point (`WorldPos`), 2 for Link, 3 for an actor by `ActorName` and `InstanceName`; Link's is 0 or 3. An angle is in degrees: 0 faces +z and 90 faces +x. An actor of an event has `EventMemberCreateMethod` 1 when the event makes it.

| What happens | Actor | Action |
|---|---|---|
| A flag or a number | `GameDataActor` | the flag action of the game's flows, `EventTriggerSetGameDataInt`, `EventTriggerAddOrSubGameDataInt` (`GameDataName`, `Value`, `Index` -1) |
| The picture fades | `UISystemActor` | `EventEventFadeOut`, `EventEventFadeIn` (`Color` 0 black, 1 white; `Length` 0 to 3) |
| The camera shakes | `EventCamera` | `EventTriggerRequestCameraShake` (`Pattern`, `Power`) |
| A sound, music | `SoundSystemActor` | `EventSoundStartSound` (`SLinkKey`), `EventTriggerStartBgmSimple`, `EventTriggerSoundStopBGM` (`BGMName`) |
| The map's music | `SoundSystemActor` | `EventTriggerStopInGameBgm`, `EventTriggerStartInGameBgm` |
| One number into another | `GameDataActor` | `EventTriggerCopyGameDataInt` (`SrcGameDataName`, `DstGameDataName`, both indices -1; 32 uses) |

**Places that are only known as the event plays** (read on the dump, 2026-12-24; Forge writes them, not seen in the game). `EventWarpToTargetActor` (311 uses) puts a character beside another actor, and `EventPlayerWarpToTargetActor` (119) puts Link there: `TargetActorKind` 1, `ActorName`, `InstanceName`, `PositionOffset`, `YAngle`. With `OffsetBase` 1 the offset and the angle are in the target's own frame, with 0 in the world's. Someone who faces +z has their right at -x (Link's `Arm_*_R` bones are there, his toes at +z). The target is in the flow's actor list in 406 of 409 uses. The game's flows also make an invisible actor, `Dm_Locator`, to mark a place, and turn others to it. The walking steps take fixed points or the map's anchors only.

### Which sounds an event knows

Read on the 1.1.0 dump, 2026-12-24. Forge's cutscenes use it, and their sounds are heard in the game (owner, 2026-12-24).

- `SLink2/slink2.Product.111.bslnk.zs` (magic `XLNK`, version 34) has 1,216 users: characters, objects, pieces of music, and events. Each has its own list of names it can play a sound by.
- **Layout, as far as it is read:** u32 number of users at 0x48; u64 start of the names (zero-ended texts) at 0x58; at 0x60 the CRC-32 of each user's name, sorted, then for each a u64 start of its data. In a user's data, an entry of its list of calls has the u32 place of its name in the names, 24 bytes on the CRC-32 of that name, and 32 bytes on the u32 place of its asset. An entry has 48 bytes.
- **An asset:** behind the users is a list that begins with its own u32 size (2,456), and the assets are behind that. Each is a u64 whose bits say which values it has, then a u32 for each: a kind in the high byte, and in the low 24 bits a number or a text's place in the names. One of the texts is the file, `Sound/Resource/Stream/<file>.bwav`. A name that chooses among several has none of its own.
- **The file** (`BWAV`): u16 number of channels at 0x0E, and 0x4C bytes for each channel from 0x10: u16 kind (1 is the 4-bit DSP ADPCM), u32 samples a second at +4, u32 samples at +8, 16 factors (s16) at +0x10, u32 start at +0x30, u32 loop end at +0x3C (all ones for none).
- **`EventSoundSetting` goes with it.** `IgonreStartProc` (`IsEnabledStartProc` false) is in 63 rows, and none of them has `IsCreateSLink`. Of the 240 that do, 133 have `Default` and 32 `IgnoreDuckingOnFlowchart`; 34 have no such field.
- **An event's user is `Event_` and a name.** The name is `SLinkUserName` in the event row's `EventXLinkSetting`, or the row's own name when that is empty. `IsCreateSLink` says whether the event has one: 240 of 2,380 rows do, and 28 of them name another's (`Dm_DeathMtTrail_0006` uses `Dm_DeathMtTrail_0005`'s). 182 such lists have a sound.
- `EventSoundStartSound` gives a `SLinkKey`. Of the 90 the game's events give, 81 are in the list of an event, most (`KokiriSword_Get`) in one only. The other 9, such as `DoorClose`, are in no event's.
- The sound data goes by the same name: `Sound/Resource/Event_<name>.bars.zs`.
- **Music** (`BGMName`) is in one table for all, `Sound/Bgm/bgm.Product.*.byml`, whose `SLinkUserName` and a node's `Key` lead to the file in the same way. All 52 rows without an entry point whose flow starts music list it in `BgmNameList` of `GameAnalyzedEventInfo`.

### The camera's angle in an event

`EventMoveToTargetPosCamera` of `EventCamera` (2,029 uses in the 1.1.0 dump's events) has the vertical angle in `TargetFovy`, 50 in about half of them, with `FovySetType` 0 nearly always and the time of the move in `MoveTime`. Longshot (nightly-1759) gives a mod's camera override its place and direction during an event, but not its angle: its lens step leaves event cameras out.

What its parameters mean is read from how the game's events use them (2026-12-24):

| Parameter | Meaning |
|---|---|
| `FovySetType` | 0: `TargetFovy` is the angle itself. 1: it is added to the one there is |
| `PosVectorSetType`, `AtVectorSetType` | What the camera's place and the point it looks at are counted from. 0: the map. 1: where they are now, so 0,0,0 keeps them. 3 and 4: the first and second actor of the step |
| `MoveTime` | Frames, 30 a second. 0 is at once |
| `StartAccelerateRate`, `EndRecelerateRate` | How softly the move begins and ends. 0 for both is taken to be an even move |

About a dozen of the game's own steps change nothing but the angle (`Dm_WaterTemple_0021` over 41 frames, `FairySpirit_AppearPoint` to 55 degrees). Forge's cutscenes write such steps: type 1 with 0,0,0 for the place and the point, type 0 for the angle, and not waited for. **Seen in the game** (owner, 2026-12-24, nightly-1759): the angle as a cutscene begins and at a cut. Not seen yet: a move over time, and so whether it is even.

### Link in an event

`Player_Event` is Link. Who is not in an event stands frozen while it runs (seen with Link in a mod's cutscene that did not name him, 2026-12-24). The game's events put him in with a call of the flow `Common`, entry point `AirStartUp` (87 calls; 140 rows have `Common` in `SubFlowList`). It asks for his state (`EventQueryCheckPlayerState`), and then he waits on his feet (`EventPlayerWait`), stops in the air (`EventPlayerStopInAir`) or only takes part (`EventTriggerParticipateEvent`). Forge's cutscenes make the same call, and Link moves in them (seen by the owner, 2026-12-24).

### How the game's own cutscenes are put together

Read from the 1.1.0 dump on 2026-12-24, for showing them in Godot. 82 of its 261 event files with a timeline cut between the cameras of a [camera file](#camera-animations-camerabfres).

- **Time** is in frames, **60 a second**, on the event's timeline (`Event/EventFlow/<name>.bfevfl.zs`).
- **Its zero:** every place in a cutscene is counted from `EventBaseWorldPos` of `Event/EventSetting/EventSettingComponent/GameEventBaseSetting/<name>.game__event__GameEventBaseSetting.bgyml`. The map is in `MayaLocationParam` / `BancParamName` of the same file. Two of the 82 have no place (`Dm_FinalBattle_BossIn`, `Dm_InsideGanonCastle_BossOut`). The 82 play in 27 maps.
- **The camera:** each `EventMoveCameraAnimationInstructions` shows one shot of the camera file, by `SceneName` (a few events write the name with `.camera` behind it). Of 967 such steps 4 show a shot again. A step is mostly a frame longer than its shot.
- **Who is in it:** an actor of the timeline whose `UseEventModelAnime` names a clip set, by the second-last part of its path: `Model/<set>.anim.bfres.zs`. `EventPlayASForTimeline` plays one of its clips: `ASName` without `AS-` in front (164 of 2,668 name one that the set does not have). The clip's `Root` bone has where they are. An actor with `Position` and `Rotation` stands there instead, in the map's coordinates when `IsWorld` is true. The angles are in degrees, about x, then y, then z, as a placement's are: the paintings around the room of `Dm_ForestTemple_BossOut` face its middle only so. `Player_Event` and `Dm_Player_Child_Op` are Link and have no model of their own.
- **When they are seen:** Forge shows an actor while a clip of theirs runs, and hides them at `EventGoOffstageForUser`. The first is inferred from how the shots look, not read from a file.
- **Lines:** `EventStartVoice` has the text (`MessageId`, `EventFlowMsg/<name>:<label>`) and who says it (`Speaker`, whose name is the text `ActorMsg/Npc:<Speaker>_Name`). 358 of the 939 have an empty text: a breath or a shout.
- **Fades:** `EventEventFadeInForTimeline` and `EventEventFadeOutForTimeline`, `Color` 0 for black and 1 for white.

### Numbers in a text

**A number in a text** is tag group 2, type 1: u16 length and the flag's ASCII name, `FF FF` (no index), and a last byte that is 0 in spoken lines and 1 in the screens' texts, as in `MiniGame_Score_ForMessage`.

## Registering and starting events

Read on 2026-11-30 from the `v3.2.0` dump. What the game requires for an event to run is partly known ([the test of new rows](#new-rows-for-existing-entry-points)).

### New rows for existing entry points

On 2026-12-01 a mod was applied after the two test mods above, with the same code. It registers two events by new row names and has two child Kokiri Forest characters ask for them:

| | Case A | Case B |
| --- | --- | --- |
| Character | `Npc_Kokiri_009_Child` | `Npc_Kokiri_010_Child` |
| `rows` add to `EventSetting` | `ForgeEvTest3_A`, `from` the character's `_C1_T` row with `EntryPointName` `AfterDekuClear` | `ForgeEvTest3_B`, likewise |
| `rows` add to `GameAnalyzedEventInfo` | none | the same key, `from` the same row |
| Schedule (`ops`) | `DefaultSchedule/EventEntry/0/EventName` set to `Work/Event/EventSetting/<row>.engine__event__EventSettingParam.gyml` | the same |
| `flow` and `texts` | after the entry's talk set-up, a new line and the end, so that none of the entry's late-game steps run | the same |

Every op applied. The tables kept their key order and their own rows, each new row differs from its source only in the key (and, in `EventSetting`, the entry point), and only the talk event changed in each schedule. Both actor packs name the loose schedule file in `Components/AIScheduleRef`.

**In the game** (owner, 2026-12-01, the same build, with the two earlier test mods on):

- **Case B showed its line.** So a row name of a mod's own, named by a schedule, starts a flow's entry point.
- **Case A did nothing:** the talk was skipped, every time.
- The game's log shows the merged copies of both tables and both schedules being used, and `Npc_Kokiri_010_Child`'s flow read as the map loaded. `Npc_Kokiri_009_Child`'s flow was never read.
- The cases differ in **two** ways, so this run alone left the cause open: the `GameAnalyzedEventInfo` row, and the character. Case B's default state also has an `OnNearPlayer` event (the game's `_D_N` row, in the same flow), which may be why that flow was loaded. In case A the renamed event was the only one of its default state.

**The follow-up** (owner, 2026-12-01): the same mod with the analyzed row swapped (A has it, B does not), under new row, flag and text names, with only this mod switched on.

- **Case A showed its line.**
- **Case B's talk was skipped.**
- The log shows both flows read as the map loaded.
- So **a new event row needs a `GameAnalyzedEventInfo` row.** Each character's talk ran when its new event had the row and was skipped when it did not. Having the flow loaded is not enough (case B, follow-up). A copy of the source event's row was enough.
- Without the row, a flow nothing else named was not read at all (case A, first run).
- Not known: which of the row's fields the game reads, such as `SubFlowList` for a flow of a new name.

### The tables

`RSDB/EventSetting.Product.<version>.rstbl.byml.zs` (2,380 rows, keyed by `__RowId`) names what an event plays:

| Field | Rows | Value |
| --- | --- | --- |
| `FlowchartFileName` | 2,319 | `Work/Event/EventFlow/<name>.evfc`, the flowchart `<name>.bfevfl` |
| `EntryPointName` | 2,038 | An entry point of that flow |
| `TimelineFileName` | 90 | `Work/Event/EventFlow/<name>.evtm` |
| `SubTimelineNames`, `TimelineFileNameSyncMovie`, `MovieFileName` | 87, 12, 229 | Further timelines, and a movie in `Event/Movie` |
| `EventSettingComponentList` | 2,380 | How it runs, such as `NPCTalkNoPause` or `NPCNear`: a file in `Event/EventSetting/` naming game function, priority, and non-member settings, with a `$parent` |
| `EventXLinkSetting` | 2,380 | [Which sounds the event knows](#which-sounds-an-event-knows) (`SLinkUserName`), and the same for effects (`ELinkUserName`) |
| `EventSoundSetting` | | A file in `Event/GameEventSoundSetting`: which of the map's sounds are lowered, and whether the sound system begins with the event |
| `EventBaseSetting`, `EventEffectSetting`, `ExtraResources`, `StartWaitFrame`, `EventFileType` | | Not looked into |

All 2,037 rows that name both a flowchart and an entry point resolve to that entry point in the newest file of that name. 282 name a flowchart and no entry point, and 61 name no flowchart.

`RSDB/GameAnalyzedEventInfo` has a row for each `EventSetting` row but one (`PlayOcarina_ReplaceEvent`). It lists what an event uses, such as `SubFlowList`, `ChildEventList`, `VoiceBarsNameList` and `BgmNameList`, and how the player starts it (`IsPlayerEventStartWithDrawn` and others). It looks like a table made from the flows. In [a test](#new-rows-for-existing-entry-points), a new event ran only with a row here, even when its flow was loaded.

Of the 901 flow names, 703 are named by an `EventSetting` row, 186 more only as another flow's sub-flow or sub-timeline, and 12 by neither (movies' timelines and a few others).

Other places refer to an event either by the row's name or by a path `Work/Event/EventSetting/<row>.engine__event__EventSettingParam.gyml`. No such file was found: the path names the row.

### What starts an event

| Where | How | Seen |
| --- | --- | --- |
| Actor schedules | `EventEntry` of a state (below) | 1,030 references in the loose schedule files, all to a row |
| Placements | `Dynamic` keys such as `RequestEventName` (740), `FirstEventName`, `NextEventName` (161 each), `NomralEvent` (87), `GetEventName`, `TalkEventName`, `OpenChainEvent` | 1,704 values under 20 keys name a row |
| Actor packs | `EnemyDictionaryParam/RematchEvent`, `NaviAttentionParam/HintEventName`, `ReplaceEventParam`, `SignboardParam/EventName`, `ShowItemReplaceEventParam`, `DungeonBossCommonParam`, blackboard string tables | paths or row names |
| `Event/ResidentEventList` | 20 global entries, such as item get, ocarina, bottle and game over events | |
| Game data and UI tables in `Bootup` | `TimerScreenEventTable`, `ScreenVisibleEventTable` | row names |
| AINB files | event row names as strings, 121 rows over 140 files | which node uses them was not read |

737 `EventRequestActor` placements (and 3 `EventProxyRequestActor`) have `RequestEventName`. 736 of the 737 are members of a logic group of their file (`AiGroups`), and none has a `Presence`, so the group's logic module is taken to be what asks for the event. The 562 groups that hold one use 265 module names (the trailing four hex digits dropped), mostly named for one map or gimmick; 12 groups use a `Common_` module (`Common_LinkBedSet`).

### Schedules: states, conditions, and event entries

An actor's `AIScheduleParam` (315 loose files in `Component/AIScheduleParam`, 187 more in `Pack/AIScheduleParam.pack.zs`) has `DefaultSchedule` and often `ConditionalSchedule`, a list of states. A state has `ActionSchedule`, `ConditionFlag` (a `Bool` or `BoolExp` name), sometimes `IsReverseCondition` or `IsResetRecentTalkFlagOnChange`, and `EventEntry`.

`EventEntry` is a list with `$type` `game__aischedule__` and one of `OnPlayerTalk` (680 over all 502 files), `OnNearPlayer` (409), `OnActorGathering` (84, with `NearEventName`, `TalkEventName`, `TargetAction`, `TargetActor`), `OnStepStart` (10), `EachFrame` (10), `ChasePlayer` (3). All but `ChasePlayer` have a base file under `AISchedule/`.

Event rows for schedules are usually named `<actor>_<state>_<kind>`: the state `D` or `C<number>`, the kind `T` talk, `N` near, `GT` and `GN` gathering. This is a naming habit and not a rule: of 886 such references in the loose files, the state tag matched the state's list position in 585. 172 rows are instead named `<hash>_<hash>_<hash>_...`: the first hash is the MurmurHash3 of the row's flow name (all 172), the second mostly of a quest step name (168), and the third matched an actor name in 38. They look like per-step overrides in challenge flows.

`ActionType` and `ActionTimeDivision` are MurmurHash3 values of names. Over the 502 files there are 13 action types, of which only `Wander1` (71 uses) and `Sleep1` (18) were recovered by hashing strings from the dump. `ActionTimeDivision` is mostly `Always` or `Free`, with `Night` and one unnamed value.

### Behaviour and logic files

All 5,036 distinct AINB files, loose and packed, are version `0x408`, as Longshot's behaviour tree reference says. Forge reads them (read only: `Forge.Import/Events/AinbReader.cs`, `AinbFile`), by the layout in Longshot's `docs/dev/reference/behaviour-trees.md`. It writes only [small logic modules](#a-logic-module-written-from-nothing).

Read in the `modding-with-editor` dump: the loose files and every AINB in `Pack/Actor/*` read with 0 refused (9,016 files, 548,629 nodes, 411,978 of them classes of the game's code); the rest of the 11,707 are in `Pack/AI.Global.Product.111.pack.zs`. Node kinds seen: 0 (a class, named), 1 selector by number, 2 sequence, 3 simultaneous, 4 selector by decimal, 5 by text, 6 random, 7 by yes or no, 10, 20 (expression), 100 to 105, 200 to 205, 300 and 500 (500 is the most common built-in after 0 to 7 and holds children; it has a `ChildStateSyncPolicy`). The names of kinds other than 0 to 7 are not known; Forge shows them as "Built-in N".

What an actor's logic is made of (read from `Npc_Kokiri_012_Child`; the same shape for other actors): the actor's `ActorParam` chain (`$parent`) names a `BSARef` component whose file lists the actor's trees: `ActionSlotMainAin` (for people `NpcCommon.action.root`: commands Wait, Walk, Sleep, Run, Turn, AIScheduleBehavior and so on), `ActionSlotSPAin` (special actions: Talk, Call, Dislike...), `BrainAinPath`, `UtilityAinPath` and more. Trees are named `Work/AI/Root/<name>.ain` and are `AI/<name>.ainb` in the actor's pack, else in `Pack/AI.Global.Product.111.pack.zs`. The pack also carries the actor's own trees: an **event tree** (`AI/NpcKokiri.event.root.ainb`, 218 commands named after the event flow actions such as `EventOpenShopBuyScreen`; each command's nodes do what a flow's step asks for), modules (`*.module.ainb`) and action sequences (`*.actionseq.root.ainb`). **A changed tree crashed the game when given as a copy** (2026-12-02): Longshot's `changeActor` with `tree()` on `Npc_Kokiri_001_Shop_Child`'s event tree (a copy renamed `Mc43bd72e_...`, an `EventPerformer` component pointing at `Work/AI/Root/Mc43bd72e_....event.root.ain`, with the game's own value being `Work/AI/Root/Event/NpcKokiri.event.root.ain`) crashed the game (`0xc0000005`, a write to `0x100000000000`, in `BaseProcCreateAndDeleteThread`) in three runs, though the tree differed from the game's by one value byte and the renamed header. Unproven causes, both in Longshot's content stage: the `Event/` folder dropped from the reference, and no resource size table entry for the new pack members. Forge now changes a constant **in place** instead: it writes the game's own tree file with only the value's bytes changed, as a pack member by path.

A node's class name reads as what it does (`OneShotSetNonStructGameDataBool`, `ExecuteWaitShopBuyScreenInput`), and the game data a node names (a flag, a number) is a string input or constant: `Shop_IsUpdatableStockNumDisplay`, `Shop_SelectItemIndex` and others were read from that event tree.

## Actor gameplay parameters

Read from every actor pack of the `modding-with-editor` dump on 2026-12-03 (8,373 packs; `ActorFacter` in `Forge.Project/ActorFacts.cs` reads them). An actor's `Actor/<actor>.engine__actor__ActorParam.bgyml` names its components under `Components` (references such as `Work/Component/LifeParam/X.game__component__LifeParam.gyml`, read as the pack's `.bgyml`), with `$parent` chains of ActorParam and component files whose values the child's override. There is no category field: actors are told apart by their name (`Enemy_`, `Npc_`, `Obj_`, `Animal_`...; bosses are `Enemy_DungeonBoss_*` and `Enemy_MiddleBoss_*`) or by `DefaultAffiliation` of `RSDB/GameActorInfo` (Enemy 158, Friendly 351, Neutral 41, DomesticAnimal 19, Player 6).

| What | Where | Field |
|---|---|---|
| Life | `LifeRef` → `Component/LifeParam/...` | `InitInvincibilityType` (a Murmur3 hash: 438106750 and 3123364675 start the actor invincible, names not known; 3069107721 is `None`), `LifeParameters` and `DamageParameters` references |
| Most life | `Life/LifeParameters/<x>.game__life__LifeParameters.bgyml` | `MaxLife` (Octorok 1, Stalfos 18, Gohma 21, Ganondorf 70) |
| Damage taken | `Life/DamageParameters/...` | `ExternalDamageParameters.DamageRates`: a hash-keyed map of float rates, 19 keys; 18 named (SmallWeapon, LargeWeapon, ThrustWeapon, Arrow, Bomb, Boomerang, Hookshot, Hammer, Fire, Beam, Shockwave, Shield, Body, Bottle, and, matched on 2026-12-24 from Longshot's `DamageType` names, SlingshotBullet, Spike, Impulse, Durability); `0xc6ad0ab5` is not known. A Stalfos takes 0 from the boomerang and hookshot; a pot 100 from a bomb |
| Attack | `GameParameterTableRef` → `Components.gamebalance_AttackParam` → `GameBalance/AttackParam/...` | `BaseAttackPower` (Octorok 1, Stalfos 2, Ganon 16), `AttackParams[]` |
| Sight and hearing | `PerceptionReceiverRef` → `Component/PerceptionReceiverParam/...` | `SightParam.DiscoverHorizontalRange` / `AlertHorizontalRange` (Stalfos 50 / 40), `HearingParam.Range` (30) |
| Drops | `DropRef` → `Component/DropParam/...` → `Drop/DropTable/*` → `Drop/DropSubTable/*` | `DropActorName`, `DropProbability`, `DropCreateCount` (not offered by Blocks yet) |

**Who has life.** 311 of the 379 `Npc_` actors have a life component, but 310 start invincible (295 share `NpcCommon`, which is kept in `Pack/ResidentCommon.pack.zs`, not in their packs) and name no `LifeParameters`: they cannot be hurt. The exception is `Npc_Hylia_ImperialSoldier_Bomb` (the bomb's life, `MaxLife` 1). Of the 341 `Enemy_` actors, 139 have one, 133 a `MaxLife`, 8 start invincible (the Deku Scrubs, Bongo Bongo's hands, Morpha's tentacle) and 127 take damage; the rest are helpers (`_Dictionary`, `_Attention`, effects). 165 of 997 `Obj_` actors have one (pots, crates, cracked walls). `RSDB/GameActorInfo` (8,363 rows by actor name) holds `MaxLife` for 697 rows, equal to the `LifeParameters` value for every one, and 100 for the invincible characters.

**Shared files.** The same file is copied into every pack that uses it, byte for byte (`LifeParameters` 110 distinct files in 282 packs, `DamageParameters` 119 in 344, `DropTable` 102 in 1,063): a Longshot patch or pack-member file names it by its path in the pack, so a change reaches all of those actors (`CharacterExport.Carriers` finds them).

## Ground pickups

**What a dropper drops is spawned as it is.** `Drop__DropActor` names an actor, and a pot, rock, plant or enemy spawns
that actor where it breaks or dies. The game's droppers only drop pickups (`Obj_Rupee_*`, `Obj_Heart`,
`Obj_MagicJar_Small`, `Obj_Fairy`, `Obj_DekuSeed`, ...). Only chests (`Obj_TBox_*`) hold `Item_*` and `TBox_*` values,
and they hand them over in their get scene. Dropped by an enemy, `Item_Range_Bow` lies on the ground and cannot be
picked up; so does `TBox_Rupee_Red` dropped by a Skulltula, while `Obj_Rupee_Red` from the same Skulltula is picked up
(owner's runs, 2026-12-17). An `Item_` actor is a pouch actor (`$parent` `Item_EventObject_Base`, dummy physics) with
no pickup behaviour.

**A pickup names what it gives in its pack.** Ground pickups are children of `Obj_Item_Base`. Each names the item it
gives in its `PouchContentParam.PouchActor`, or gives itself when it has none (rupees, hearts, `Obj_Heart_Piece`).
No component reads the item from a placement's `Dynamic`. `Obj_Arrow_Fire` gives `Item_Arrow_Fire` with the game's
"Link holds it up" scene, and differs from `Obj_Item_Base` only in five components: `ActorNameRef`, `ModelInfoRef`,
`GameParameterTableRef` (all three `Item_Arrow_Fire`'s), `PouchContentRef` (`$parent` the item's own param, with
`PouchActor` and `PickedUpEmitXlinkKey` `Item_PickedUp_Arrow_Fire`), and its physics. It has no behaviour of its own
and no placement parameters. `Obj_ScrubBusinessSeed` is a pickup with no `GameParameterTableRef`.

**The game's own pickup of a chest's value** is named as the value without its first part, where the dump has it:
`Obj_Rupee_Blue` / `_Green` / `_Red` / `_Purple` / `_Gold`, `Obj_ArrowBundle_Medium` / `_Large`, `Obj_Shield_Deku` /
`_Hylian`, `Obj_MagicJar_Large` (for `Tbox_MagicJar_Large`), `Obj_Dungeon_SmallKey` and `Obj_ScrubBusinessSeed`. The
other chest values of the game have none: `Item_Arrow_Ice`, `Item_BombBag_Small`, `Item_BombBundle_Small`,
`Item_BombchuBundle_Small`, `Item_Boomerang`, `Item_DekuStickBundle_Small`, `Item_Dungeon_BossKey` / `_Compass` / `_Map`,
`Item_Gauntlet_Gold` / `_Silver`, `Item_GlassTruth`, `Item_Hammer`, `Item_HeavyBoot`, `Item_HoverBoot`, `Item_Hookshot`,
`Item_Longshot`, `Item_Range_Bow`, `Item_Range_SlingShot`, `Item_Shield_Mirror`, `Item_Sword_Kokiri` and
`TBox_DekuNutBundle`. Each has a `ModelInfoRef` and an `ActorNameRef`; `Item_Dungeon_*` and `TBox_DekuNutBundle` have
no `GameParameterTableRef`.

**Forge's export** (`GroundPickups`): a non-chest placement (`DropContents.IsChest` false) whose `Drop__DropActor` is
an `Item_` or `TBox_` value drops the game's own pickup above, or else a copy that Forge's content module declares with
Longshot's `actor()`. The copy is made from `Obj_Arrow_Fire`, with `PouchActor` set to the item, the item's model
(`modelOf`), and its `GameParameterTableRef` when it has one (else removed), copied (`add`) from an actor whose pack
holds the table's file: the item's own, else the actor the file is named for. Longshot copies an `add` only out of the
donor's pack (or finds it in the new pack already), and makes no pack at all for a file in neither ("is not in the pack
it is copied from"). No actor's pack holds an `ActorSystem/ActorName/*` file, not even `Obj_Arrow_Fire`'s (the bow's
`ActorNameRef` names `Weapon_Range_Bow`'s), so the copy keeps the fire arrow's `ActorNameRef`: the first in-game run
added the bow's, and Longshot made no pack for it, so the enemy dropped nothing (2026-12-17). Of the dump's 22 copies,
15 take a table; each table is in its donor's pack. Each copy also takes the item's `AnimationRef` (every copied item has one in its own pack:
`Item_Common_Animation` and its model's own). Longshot holds a copy's model to the bones its animations move: the fire
arrow's move `Effect_0`, a bone of its own model that the bow's and 15 other items' models lack, so the second in-game
run left the bow's copy out ("its model is not Obj_Arrow_Fire's skeleton", 2026-12-17). With each item's own
animations, a check of every copy's model against its animation files' bones, as Longshot counts them, finds none
missing.

**What a pickup gives.** The game's pickups give the actor the pouch keeps, which is not always the item a chest
holds: `Obj_Shield_Deku` gives `Weapon_Shield_Deku`, `Obj_Armor_Goron` gives `Armor_Adult_Goron`. That actor is the
item's `ActorName` in `RSDB/ActorInfo` (`Item_Range_Bow`'s is `Weapon_Range_Bow`, the name the save's inventory uses),
and each pickup's own `ActorInfo` row names it too. A copy's rows are the fire arrow's, so in the third in-game run the
bow's copy played the get scene with the Fire Arrow's text and put nothing in the pouch (2026-12-17). The copy now
gives that actor (`PouchActor`) and sets its `ActorInfo` `ActorName` to it (`rows`). 9 of the 22 copied items differ
from it: the bow, slingshot, Kokiri Sword, Mirror Shield, both boots, both gauntlets and the Lens of Truth. Still
unlike the game's pickups: an `actor()` copy gets no `PouchActorInfo` row (only `item()` copies do, and an `item()`
copy of the fire arrow would keep its row's `ExpansionAvility: MPMaxUP` and `MPMax`, which `pouch` can set but not
remove). That run gave the Fairy Bow's text but nothing: the Insert menu's `inv_bow` stayed 0. So a copy is now an `item()`
(as Longshot's own working pickup, `seven-rupee`'s, is), with a `pouch` row of the given actor's values and each key
only the fire arrow's row has set to what a row without it means: `ExpansionAvility: "None"`, `MPMax: 0`,
`IsNotOpenStockNumDisplay: false` (and `Empty` for `AssignableItem`, `""` for an actor path). `None` for
`ExpansionAvility` is a guess: no row of the game spells it. In the fifth in-game run (2026-12-17) a Skulltula dropped
the bow's copy and it gave the Fairy Bow: its get scene, then the Insert menu's `inv_bow` 1, with `inv_magic_meter` and
`inv_fire_arrow` unchanged; the slingshot's copy worked the same. Left the map and come back, the enemy dropped the bow
again, and that pickup played no get scene (a drop is not remembered as taken).

**Kept taken.** A drop has no placement, so no `bool64` flag of the game's can remember it. The export adds a script,
`src/forge-pickups.ts`: when Link picks up a copy (`granted` of `longshot/items`, reason `pickedUp`, which names the copy itself, `Obj_<word>_ItemRangeSlingShot`, as an `item()` has its own pouch row; or what it gives), it sets
that copy's switch (`pickup.<id>`, a `switch` in mod.toml's `saveFlags`, kept with the save by `save.flags` of
`longshot/storage`), and a copy that appears while its switch is set is taken away (`despawn`, on `spawned` filtered by
its file). It logs `pickups: <item> picked up: ...` and `pickups: <copy> taken away: picked up before`. The script is
the mod's entry when the project has no script of its own; else the mod's copy of `src/main.ts` imports it. It asks for
`actors.read`, `actors.remove` (high), `actors.write`, `items.read` and `storage`. The switch is one per copy, so any dropper of the
same item stops dropping it once one is picked up; an item given another way (a chest, `reason` `event`) sets nothing.
Longshot nightly-1542's fake game ran it: the switch set on a pickup, the next drop's `despawn` answered true, a
pickup given by an event set nothing (the fake game does not take its own actors away, so the drop's going is not seen
there). The first in-game run set nothing: the script matched only what a copy gives, and the game named the copy (2026-12-17). The second set the switch and asked for the next drop on its first frame: the despawn was answered true and the game
kept the drop, which Link picked up again. The script now asks again every 0.2 s (`every` of `longshot/time`, which
needs no permission; `update.on` needs `state.read`) until `removed` tells it gone. The third run: the game deleted the
drop after 6 asks, about a second (it seems to take no delete while the drop is thrown out), and nothing was given
again; the drop showed for that second, so it is now also hidden the first time the script sees it (`setVisible`, which needs `actors.write`). The game's chest also gives the bow's smallest
quiver with it (Longshot's `WEAPON_AMMO`), which a pickup does not.
Its game name is `Obj_<word>_<id>`: the word is `M` and the FNV-1a 32 of the mod's id in 8 lower-case hex digits, and
the id is the value without underscores (`ItemRangeBow`), cut to 16 characters plus 8 hex digits of its hash past
Longshot's 24. Longshot nightly-1542's `mod test` accepted these declarations and named a copy for the mod
`local/pickup-check` `Obj_M294364e0_ItemRangeBow` (2026-12-17). Not run in the game yet. What to watch for:

- The copy keeps the fire arrow's `PouchContentParam` keys other than `PouchActor` (category, get offset, the
  `Item_PickedUp_Arrow_Fire` effect), and its physics, sized for an arrow.
- The pickup is picked up with the A button (`PickUpItem`), as the fire arrow is.
- A drop has no placement of its own, so nothing remembers it was taken: an enemy that comes back drops it again.
  A pickup *placed* in a map would need a `bool64` saved row for its placement hash, as the game's heart pieces have
  (`Bool64bitKey`, `ResetTypeValue` 24); Forge does not place pickups yet.
- `Obj_Dungeon_SmallKey` counts only in a map with a dungeon (`DungeonParam`).

### A model's colour variation

Several characters share one model and differ only by a **colour variation**: a material animation (`.fmab`) drawn at a frame. `Npc_Kokiri_007_Child` and `Npc_Kokiri_008_Child` both use `Npc_Kokiri_MC_003` (the same ModelInfo project and FMDB) and look different because of the frame (read from the v3.2.0 dump, 2026-12-20). The variation is kept in three places, which agree for each actor:

- the **ModelInfo component**: `ModelVariationAnims: [{ Fmab: "Work/Model/CmnTex/.../CmnTex_Chara_Npc_Kokiri_MC_003_Color.fmab", Frame: 1 }]` (007), `Frame: 0` (008);
- the **RSDB/ActorInfo row**: `ModelVariationFmabName: CmnTex_Chara_Npc_Kokiri_MC_003_Color`, and `ModelVariationFmabFrame: 1` on 007 (008's row has no `ModelVariationFmabFrame`: frame 0 is left out);
- the **RSDB/GameActorInfo row**: `ModelVariationAnims: [{ Fmab, Frame, IsPlay: true }]`, as the component.

Which one the game reads has not been seen. Longshot's `modelOf` sets only the model's project and FMDB, so an actor given another character's model keeps its own variation: a game run (2026-12-19) gave 008 007's model and nothing changed. Forge's Look section carries the chosen character's variation into the component and the rows (`ActorLooks.Variation`), only at paths the actor's own files have, since Longshot sets a row's fields only where the row has them. Longshot's own test vectors set `ModelVariationAnims/0/Frame` in ModelInfo and `ModelVariationFmabFrame` in ActorInfo on an item.

## Actor placement

Fields the editor treats as the actor header:

- `Gyaml` — actor name
- `Hash` — u64 instance id
- `SRTHash` — u32
- `Translate` — `[x, y, z]` metres, or `{X, Y, Z}`
- `Rotate` — radians, yaw in Y, optional
- `Scale` — optional
- `Name` — optional instance name

Everything else (`Dynamic`, `Links`, `Presence`, `Bakeable`, `Phive`, …) is a typed parameter. New actors get `Hash` and `Phive.Placement.ID` set to the same new u64. `make_actor` also sets `SRTHash` to the low 32 bits of that hash. A hash this project mints sets bit 62. That bit is not part of `SRTHash`.

In the `modding-with-editor` dump, all 160 `Banc` files hold 97,029 distinct nonzero hashes among drawn actors. 197 of them appear in more than one file. None appears in two different maps (the folder under `Banc/`), and none names two different `Gyaml` values. A hash therefore identifies the source actor of a placement copied between maps. Longshot's placement patch `add` ([files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md)) takes a new hash and a value with `Gyaml` and a transform. Forge writes no `Dynamic` for a copy. On 2026-11-28 the owner reported that `Npc_Zora_003`, copied from Child Zora's Domain into Child Market, worked in the game. Other actors and maps have not been tested.

Of the 7,416 actors with a model that Forge lists in that dump, 778 are placed by no banc. `Dm_Npc_Gerudo_Ganondorf` is one. Its pack inherits `AnimationRef` from `Dm_Npc_Base`, which names `AnimationParam/Dummy` with an empty `AnimationResources`, and its `ASRef` is `AS/Dummy.root.asb`. In Forge's reading, the model's own animation file, `Model/Npc_Gerudo_GEU_Ganondorf_Child.anim.bfres.zs`, holds one skeletal clip, `Npc_Gerudo_GEU_Ganondorf_Child_1stModelPose`; other files named `Dm_<cutscene>_Npc_Gerudo_GEU_Ganondorf_Child.anim.bfres.zs` belong to cutscenes. On 2026-11-29 the owner placed this actor in a map through a Longshot `add` patch: it appeared and stood in a T pose. That cutscenes are what animate it is inferred from these files and has not been tested. Being placed by no banc does not by itself show that an actor cannot work.

Longshot's [packages.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/packages.md) says a `.lsmod` package carries typed patches. The `editor-mod` build `806715ede` did not apply them. In `index_layers` (`host/mods.c`), a mod with an id is skipped unless it has the `romfs` flag, and only folder mods set that flag. The log for the packaged mod said `loads (no script)` with no `typed patches` line. The same files unpacked into `mods/local/<name>/` logged `typed patches: 1 patch files, 1 applied`. The same check means a folder mod needs a `romfs` folder, which may be empty, for its patches to apply.

`Links` is a list of dictionaries. The validator treats `Dst` as the other actor’s hash. An edited link may use `Hash` instead. `Src`, when present, is the hash of the actor that owns the link. A zero hash is an empty slot. The same check accepts a target that lives in another banc in the same area folder (the Static/Dynamic pair, or another layer in that folder).

These root keys are group lists, not actors: `AiGroups`, `FarDeleteGroups`, `SimultaneousGroups`, `PlgGdTable`, and `PhiveHeader.PlacementGroups`. Export copies them through from the source banc. It does not add a new hash to them. A removed actor whose u64 still appears in one of those lists, or in some other actor’s `Links`, is left in place and the export log warns.

Category colors use the pack-name prefix: `Npc_` / `Shop_`, `Enemy_`, `Animal_`, `Eft`, `Land_`, `Area_` / `Area`, `Obj_` / `FldObj_` / `Item_` / `Weapon_` / `Dm_`, and system names (`StartPos`, `Player`, `Sound`, `AirWall`, `Ground`, anything with `Anchor` or ending in `Actor`).

### Load layers

One banc file holds every actor. There is no decoration list, light list, or water list in the placement BYML. Forge splits the editor payload by `Gyaml`, and skips the separate files those layers decode:

| Layer | What it is |
| --- | --- |
| models | Actor BFRES for `Npc_`, `Enemy_`, `Animal_`, `Shop_`, and everything that is not one of the layers below. `Land_*` is an actor mesh, not the heightmap |
| terrain | The static-map TSCB (`TerrainArc`) and the walkable surface pack. Not a Gyaml |
| water | Actor BFRES whose name has a water token (`water`, `lake`, `waterfall`, `ocean`, `pond`, `sea`, `river`, `stream`, `moat`, `aqua`, `mizu`, `brook`), including a camel-case piece such as `WaterPlane` or `LakeHrl`. An `npc` token stays a model. The material reader splits only on underscores, so `WaterPlane` is one token there and is not how this layer is chosen. Surveyed TSCB indexes have no water type |
| collision | `AirWall`, `collision`, `collider`, or `navmesh` in the Gyaml. Drawn as a gizmo. Collision, navmesh, and occluder shapes inside a BFRES are already left out of the drawn glb |
| behavior | The per-class AINB graph, plus link gizmos. Not a slice of the banc |
| effects | Gyaml starts with `Eft` (`Eft_` and `EftLoc_`) |
| decorations | Dressing tokens: grass, flower, bush, weed, ivy, fern, mushroom, moss, vine, shrub, plant, clover, herb, petal. `Obj_Tree` stays a model |
| lights | `light`, `lamp`, `torch`, `candle`, `lantern`, `chandelier`. `bake0` / `bake1` are not this layer |

Generated model scenes reference external Godot texture resources. Albedo is sRGB. Normal, ORM and emissive maps use linear values.

`Load textures` (on unless the preset is Layout or Logic, or the URL says `textures=0`) streams those manifests after the mesh, a few at a time, nearest visible actors first. One runs while model loads are still in flight, and four run once geometry is idle. When the filter is off, a banner says so and points at Load textures in the Actors panel. The stage-bar Textures box only shows or hides the images. That swap writes the resident maps back onto the same material the batches already use. It does not fetch, decode, or dispose. The first check, while Load textures is off, turns the filter on. Turning Load textures off stops the queue and leaves images that already arrived in memory. The status label shows `textures 120/450` while that queue is open. Turning models on while textures are loaded fetches the geometry file once and the manifest once. The geometry cache key is `models-68`.

`Links` is described above. A load filter does not strip `Phive`, and `Phive.Placement.ID` still mirrors `Hash`. Save, Save Longshot mod, and Build mod read the source banc plus the project diff. They do not drop an actor because its layer was not fetched.

Actor meshes are Switch BFRES plus embedded BNTX. The reader, the cache, and what still falls back to a box are in [models.md](models.md). The pack, the model, and the texture are global files. The banc only stores the placement. What has to be copied when a placement moves to another banc is [research/asset-library.md](research/asset-library.md).

## Grouping placements into buildings

Read on 2026-11-30 from the dump's 160 placement files (120,834 placements) and `RSDB` tables version 111, for [the prefab research](research/prefab-library.md).

- No record keys beyond those [above](#placement-files-parameters-links-and-rails) turned up, and none names a parent or a building. `Links` are on 3,741 placements; 11,340 entries are named `Reference`, then `EventProxyRequestLink` 386, `ForSale` 128, `Scaffold` 44, `BreakTarget` 43, `FloorOmen` 38, and rarer names.
- `AiGroups` (in 79 files) tie placements to a logic module, written `Logic/Module/<kind>/<kind>_<id>.logic.module.ain`; the file for `Common_LinkBedSet_dd50` is `Logic/Common_LinkBedSet_dd50.logic.module.ainb`. 529 kinds, many named `..._Prefab` or `...Set`, such as `Common_LinkBedSet` (a bed and its event request). They group behaviour: Lon Lon's house box holds members of four groups and no group holds its furniture.
- `PhiveHeader.PlacementGroups` has 59 entries over all files. `IndoorAreaBox` has 35 placements in 3 map-ages only.
- `RSDB/ActorInfo` rows give `ModelAabbMin` and `ModelAabbMax` (`X`, `Y`, `Z`, model space) for 7,264 of 8,363 actors, with `FmdbName`, `ModelProjectName`, `AnimationResources`, `ELinkUserName`, and `SLinkUserName` where they apply. Lon Lon house `A_01`'s box matches the extent its collision shape parameters state.
- A building's shell can be several placements at one origin (`Land_LonLon_House_A_01`, `_A_02`, `Land_LonLon_Interior_A_26`). A model's box need not contain its origin: `House_A_01` spans x 2.2 to 16.9.
- A placement's `Rotate` needs all three angles (extrinsic XYZ): many turns about Y are written with X and Z near half turns, such as `(-3.142, -0.539, -3.142)` on Kakariko house `A_01`. Checked against the leaf boxes the game baked for 3,375 `Land_` meshes with an X or Z angle in six child maps: the centre of the `ActorInfo` box, placed with all angles, was off by 0.03 m (median), against 0.22 m with the Y angle only, and was closer for 2,269 against 54 (1,052 alike). That house: 0.03 m against 3.72 m.
- Placements inside those shells' boxes: 176 for the child Lon Lon house (138 drawn), of which 101 drawn non-shell pieces sit at the same relative place (to 0.25 m) as an adult. Kakariko house `A_01`: 95 (63 drawn), 55 the same. The boxes also catch neighbouring fences.
- A model box can stop short of what leans on it: ten barrels and sacks against the Lon Lon house's east wall stand up to 2.1 m outside the box of `House_A_01`.
- Some groups are one placement under a rule of its map, such as `RestrictedDoor_Single_Minigame_LonLonRanch_727f` on that house's adult door. The child door's `Dynamic` names an event of the ranch (`CheckEventNameIndoor`: `Minigame_FindOutCucco_CheckDoor`).
- Plants such as `Land_LonLon_Plant_A_01` have an `ActorInfo` row with no model box: their pack builds on `Foliage_Base`, with an empty `ModelInfo` and a `FoliageParam`.
- Bringing collision of such sets to another map with `BakedCollisionCopy` (not played): Lon Lon 104 of 115 into Hyrule Castle and 103 of 115 into Kokiri Forest; Kakariko `A_01` 30 of 38 into the castle and 32 of 38 into Kokiri Forest, its shell refused both times. Of 88 `Land_*House*` shell actors with baked collision, 68 went into the castle and 72 into Kokiri Forest. Refusals: `hknpCompoundShape`; an `hknpConvexShape` sharing data; no compound of the shape's layer in the destination tile; a shape type the destination file does not describe.

### Adding a logic group

Worked out on 2026-11-30 for [prefabs](godot-project.md#prefabs), from the v3.2.0 dump and Longshot's sources and docs at `e58f22d68`.

- Over every map's two placement files, `AiGroups` were in static files only. 13,709 references named a placement of the group's own file, none one of the dynamic file, and 1,125 named no placement: all of those are logic sub-modules (below). 80 of the 159 files read, dynamic ones among those seen, have no `AiGroups` key. A group's keys are `Hash`, `Logic`, and `References`, and sometimes `InstanceName`, `Blackboards`, and `Dynamic`; a reference has `Id`, `Path`, and `Reference`, sometimes also `InstanceName` and `Logic`.
- `Links`: all 12,176 entries had exactly `Dst`, `Gyaml`, `Name`, and `Src`, and none led to another file.
- Placement hashes use all 64 bits: 60,659 of 120,834 have the top bit set.
- Longshot has no patch kind for groups. An `ops` patch of the map's file can `add` to `AiGroups/-`, but a later `set` cannot find the new item, since another mod may append too. So every value must get its type from the JSON: Longshot makes a whole number an int, an int64 past that, and a uint64 only past the int64 range (`patch/apply.rs`, `infer`). Forge therefore gives a prefab's placements and groups hashes with bits 62 and 63 set, and leaves out a group holding a value that would change type.
- A placements `set` with `link` replaces the placement's link to another placement of the same actor, so a new placement's `Links` are written whole in its `add`, with `set` ops naming `uint64` after it.
- **Checked** on 2026-11-30, not in the game: an export of the child Lon Lon house (130 parts) into Hyrule Castle was applied to the dump's two castle files with Longshot's own patch reader and applier. Every op applied. In the written files each new placement's `Dynamic`, `Presence`, links, and `Phive` had the source's types, `Dynamic` and `Presence` its values, every link led to its new target in the same file, and the added bed group had the types of the game's own.
- **In the game** (owner, 2026-11-30): the child Lon Lon house with its indoor areas, placed in Hyrule Castle (135 parts, 5 links, the bed group, one story condition, as the exported mod holds them). The owner reported that everything worked, collision, the doors, and sleeping in the bed among it. So a group appended this way did no harm and the bed's event ran in another map; whether it needs the group, or the links alone would do, was not tried.

### Sub-modules, and what runs a boss room

Read on 2026-11-30 from the `modding-with-editor` dump, after a boss room placed as a prefab did nothing in another map.

- A group's reference can be another **logic module**, not a placement: `Id` is `AiGroup`, with `InstanceName`, `Logic`, `Path`, and a `Reference` that names no placement. All 1,125 references over the 80 maps that named no placement are these, and 641 of 3,803 groups hold some. Their `Reference` numbers are all different, and none appears anywhere else in its map's file; the two Phantom Ganon rooms give the same module different numbers. Some are below 2^63. Forge therefore gives each a new number with bits 62 and 63 set, after which every group's values keep their types when appended by a patch.
- `SimultaneousGroups` and `FarDeleteGroups` (lists of lists of uint64) go with groups: of the groups with two or more placements, all 604 with sub-modules, all 1,612 others not named `Common_`, and 163 of 164 `Common_` ones had every placement in one `SimultaneousGroups` list. What the engine does with a placement left out of them was not tried. A prefab export appends the game's lists with the new hashes: each whose every member was placed, and, of one holding an added group's members, those placed.
- `Logic` ending `.logic.root.ain` is a root logic: 43 such groups in 28 maps, 8 of them with more than one. `HyruleField_Child` has none.
- The Phantom Ganon room (`Land_ForestTemple_Room_A_22`) is in two maps. `Banc/ForestTemple/ForestTemple` runs it with `ForestTemple_Level_Room_22_Prefab_c724` (22 placements, 4 sub-modules, among them the boss's and `Gimmick_Warp_FromDungeon_061c`). Names in its `.ainb` include the challenge `SageOfForest` step `Step07`, the flags `SageOfForest_IsAfter_Step07_Exp` and `Step08_Exp`, `Create_Phantom`, and `Create_WarpPrefab`. `Banc/DreamWorld/PhantomGanonStage`, the boss challenge copy, runs it with the root logic `PhantomGanonStage_b112`, whose names include the flags `DreamWorld_BossAppear` and `DreamWorld_CreateWarp` (both bool, default false, `SaveFileIndex` -1). The node graphs were not decoded; only the names were read.
- The warp pad `Obj_WarpPoint_A_01` is a group member. Beside it the group has an `Area` and an `EventRequestActor` asking for `ForestTemple_SageOfForest_EscapeFromTemple`, linked to the `DestinationAnchor` named `center`. The boss has `Dynamic` `IsIntendedForEventAppear`, and a second request actor asks for `ForestTemple_SageOfForest_PhantomGanonAppearance`. No placement of either room has a `Presence`.
- Read on 2026-11-30 over the 160 placement files of the `modding-with-editor` dump's 80 maps: all 37 placements with `Dynamic` `IsIntendedForEventAppear` true are members of a logic group of their file. They are both placements of 13 `Enemy_DungeonBoss_` actors, Bongo Bongo's hands among them (`Gohma` and `Twinrova` do not have the flag), of `Enemy_MiddleBoss_BigOcto`, `Enemy_Poe_Flat`, and `Enemy_Poe_Sharp`, 4 of 6 of `Enemy_MiddleBoss_Lizalfos`, and 1 of 6 of `Enemy_Wolfos_White`. Of the 7,457 actors the files place, 236 are placed more than once and never without `Links`, among them Phantom Ganon and Ganondorf but also `Obj_Plant_Grass_A_01` and `Obj_GossipStone_A_01`, so a link the game always gives does not show that an actor needs it. 3 of the 3,803 groups name no placement. A Forge export warns about both lacks.
- Anchors there carry a placement `Name` (`center`, `StartPos_SageOfForest`, `AppearAnchor_00` to `05`, `Performer`), and the two performer horses and two of the temple group's areas stand outside the room's box. The performers follow rails.
- **In the game** (owner, 2026-11-30): 41 parts of the challenge room placed in Hyrule Field without any group worked as scenery; the boss did not appear and the warp pad did not take the player out.
- Every placement of `Enemy_DungeonBoss_PhantomGanon` and of `Enemy_DungeonBoss_Ganondorf` (their temple or castle map and their `DreamWorld` copy) has `Dynamic` `IsIntendedForEventAppear` true. A new actor from the asset library has no `Dynamic` and no links. **In the game** (owner, 2026-11-30): placed that way in Hyrule Field, Ganondorf worked and Phantom Ganon did not.
- Fado (`Npc_Kokiri_Fado_Child`) has one placement, in `KokiriForest_Child_Static`, with 11 `Reference` links: an `AnchorAction1` at his own place, and ten `DestinationAnchor`s named `Fado_CameraPan_DekuTree` (`_01`, `_02`, `_Pos`, `_Pos2`, `_Pos3`), `Fado_CameraPan_LostWood` (two of that name) and `Fado_CameraPan_Tunnel` (`_Pos`), which his flow `Npc_Kokiri_Fado_Child.bfevfl` names. Malon's and `Npc_Hylia_006_Child`'s placements link only to unnamed anchors (`AnchorAction1` to `3`, `AnchorSleep`, `AnchorGoBackHome`) and to other placements. His talk event rows (`EventSetting` `Npc_Kokiri_Fado_Child_D_T`) and AI schedule name no map or anchor. **In the game** (owner, 2026-12-21, nightly-1759): placed bare in a new map he was never offered for a talk (no prompt), with or without an own mesh, while Malon, `Npc_Hylia_006_Child` and other bare characters beside him talked; in Kokiri Forest, with his links and an own mesh, he talked. Forge then brought his named anchors (`NewPlacements.NamedAnchors`), and in the game he still could not be talked to, nor targeted by Navi (owner, 2026-12-21). **What he lacks is a flag**: each of his attention clients (`Attention/ClientParam/Npc_Kokiri_Fado_Child_Talk`, `_LockOn`, `_LockOn_NoAction`) is its `$parent`, the shared `NpcStandard_*` (in `ResidentCommon.pack`, five checks), with a sixth check, `CheckType` 4204288117, a `CheckGameData` needing `KokiriForest_Npc_Kokiri_Fado_Child_AttentionFlag` (a Bool of the game's list, `IsTrimGameDataPath` true). Only the logic module `Logic/KokiriForest_Child_Level_All_02_6834.logic.module.ainb` sets it: an `ActorLogicAreaActor` on `Area_0133` (`KokiriForest_Child_Static`, an `Area` of scale 2 at -24.25, 117.08, -9.55, beside Fado at -23.57, 116.16, -9.57; its `AiGroups` entry references only that area) holds a `SensorHitInfo` of the player and sets the flag true on a hit, false on none. Malon's clients check `Npc_Hylia_Malon_Child_NotAttentionEria` with `IsReverseCondition` true, so an unset flag lets her be talked to anywhere. Kokiri 008 (`Npc_Kokiri_008_Child_AttentionFlag`, all three clients) and 011 (`KokiriForest_Npc_Kokiri_011_Child_AttentionFlag`, its LockOn) are gated the same way. Forge now points such clients at their parents when it places the character away from its own map (`AttentionFlags`); seen in the game (owner, 2026-12-22, nightly-1759): Fado in a new map, with an own mesh, was targeted and talked.
- Both Phantom Ganon placements have the same 11 `Reference` links, to placements named `BattleBasePos` and `EndPos_SageOfForest` (anchors), `StartPos_SageOfForest`, `Performer`, `ImitationPerformer`, and `AppearAnchor_00` to `05` (paintings, `Dynamic` `PhantomGanonAppearPointActor_ID` 0 to 5). The temple's `Performer` links to a horse placement (`Enemy_GhostPicturePerformer_PhantomGanonHorse`) and follows a rail; the imitation follows its own. The boss's own horse is no placement: its `ActorHolderParam` holds an `Enemy_PhantomGanonHorse` under the key `Horse`.
- Why a bare Phantom Ganon does nothing is **inferred** from names in its pack's AI files, whose node graphs were not decoded. The action root has an action `Disappear:First` and a node `OneShotPhantomGanonRequestBattleStartDisappear`, and the land battle asks for shuffled appear points (`ExecutePhantomGanonRequestAppearPointShuffle`), so it seems to begin hidden and to come back through the linked paintings. Ganondorf's brain looks up only one linked placement, `BasePosAnchor`, and hides through `EnemyCommon.Brain.EventAIAndHidden.module`, beside `IsIntendedForEventAppear`.
- **In the game** (owner, 2026-11-30): 81 parts of the temple's room in Hyrule Field, the boss with its 11 links and `IsIntendedForEventAppear` false, and **no logic group** (both asked for were left out, a member of each missing from the scene). The fight did not start and the warp pad did not take the player out. `Obj_Heart_Container`, a member of the room's group, was there from the start and worked as usual. The temple room **with** its groups had not been tried at that point.
- The boss door is three placements at one spot in `Obj_ForestTemple_DoorFrame_C_01`: the door `Obj_ForestTemple_SwitchShutter_A_04`, which links to the lock `Obj_DoorChainLock_A_02`, the lattice `Obj_SwitchShutter_A_06`, and a `DestinationAnchor`, and names its open events in `Dynamic`. Group `..._be60` names only these three, as `ShutterLocator_BossDoor`, `ChainLockLocator_BossDoor`, and `ChainLockLocator_BossLattice`, beside the module `DungeonSwitchShutterBossWithChainLockSet_15e6`. The room's group `..._c724` names none of them.
- **In the game** (owner, 2026-11-30): the first export holding both groups, in Hyrule Field, loaded. The lock and lattice had been moved 6 m aside in the editor; the door itself had not. The owner reported that the game "put it back" and, with no boss key, could not get in, so the fight and the warp pad were not reached. Whether the game moves the lock to its door was not established.
- **In the game** (owner, 2026-11-30): with the door itself moved in the editor (all three pieces about 6 m aside), "everything moved away" and the owner got in, so the lock and lattice seem to be placed where their door is. All 86 parts with `..._be60`, `..._c724`, and their five modules were in the export. The warp pad then worked as in the base game, in Hyrule Field. The boss did not appear; the owner put this down to a save already past that point of the story, which the logic's flag names fit but which was not checked. The fight in another map has not been seen.
- **Checked** on 2026-11-30, not in the game: the temple's room with its eight groups, placed in a copy of a Hyrule Castle project and exported, was applied to the dump's castle files with Longshot's own patch reader and applier. Every op applied. The nine appended groups (the castle project's bed group among them) had the source groups' types; each placement reference led to a new placement of the same actor and `Name`; the five sub-modules kept their `Logic` and `InstanceName` under new numbers; seven entries were added to each of the two lists, all naming placements of the file.

## Phive shapes

Actor-local collision is found in `Phive/Shape/Dcc/<Gyaml>__Physical.Nin_Ounce_NVN2.bphsh`, with or without `.zs`. This shape layout was checked against a synthetic format fixture.

The wrapper is little endian. It starts with `Phive\0`. The u32 at `+12` is the start of the payload, and the u32 at `+28` is its size. The payload is big-endian Havok chunks (u32 length with the high bits masked, then a 4-byte kind). The first chunk is `TAG0`. Inside it, `SDKV` must be `20250200`, and the item index must name one `hknpMeshShape` at `(0, 1)`.

In the `DATA` chunk of that shape:

| Offset | Field |
| --- | --- |
| `+0x50` | three floats, inverse quantization scale, each finite and greater than 0 |
| `+0x88` | relative i32/u32 view of `hknpMeshShape::GeometrySection`, stride `0x40` |

Each section:

| Offset | Field |
| --- | --- |
| `+8` | relative view of `Primitive` records, 4 bytes each |
| `+16` | relative view of `hkUint8` vertex bytes |
| `+32` | three i32 origin values |

A primitive is four vertex indexes. The fourth index equal to the third is one triangle. Otherwise the record is a quad and becomes two triangles. Vertices are three u16s, dequantized as `(value + origin) * inverse_scale`. If the first origin word is `0x7fffffff`, the vertices are three floats instead. A non-finite float rejects the whole shape.

The class `.bphsh` is not the collision the game uses for a baked static. That copy is the per-tile compound below. `read_mesh_shape` still does not open those files.

## Static compound bakes

Longshot's modding API was checked before this layout was written down. Spec revision 4 (2026-11-19) and the schema that generates `longshot.d.ts` (commit `563ca4e55b1306dd93ad57377020c463dd524c7f` on `mod-api`) have no `has()` name that writes Phive, a `.bphsc`, or a static-compound transform. `world.ray` and `world.rayAll` are collision queries against Havok `hknpWorld::castRay`. On the build already recorded in this file, both `has()` calls were false. A ray does not edit a bake. `actors.setPosition` and `actors.setRotation` write the live actor. They do not write the banc and they do not write `StaticCompoundBody`. A placement patch can set `Translate`, `Rotate`, `Scale`, and `SRTHash`. That is a banc edit.

Hyblitze traced the actor-pack path and the physics ray. Zirem wrote the spawn request. That ray is the query `world.ray` would call. It is not this file. Their notes are from Heros Legacy (`heros-legacy/v3.0.0` at `6ce46cc7`). Their code is not copied.

The layout was documented by ToxicToucan in oot-texture-tool (GPL-3.0). The `SRTHash` offset and the no-body marker were confirmed on Kokiri.

The file starts with `Phive`. A mesh file uses `Phive\0`. At `+0x10` there are five little-endian u32s: actor-table start, actor-table end, a word that reader does not use, body-table start, body-table end. They are the first of a [list of section starts](#the-whole-file-and-what-adding-a-body-touches), and the unused word is where the lookup values start.

An actor record is `0x20` bytes. That is the per-actor record issue [#10](https://github.com/glinesbdev/ocarina-forge/issues/10) calls section 1.

| Offset | Field |
| --- | --- |
| `+0x00` | u32 first body index |
| `+0x04` | u32 last body index, inclusive |
| `+0x08` | u64 layout `Hash` |
| `+0x10` | u32 `SRTHash`, the start of the 16-byte tail |
| `+0x14` | 12 bytes still unread |

`first == last == 0xFFFFFFFF` means the row has no body. `Land_Kokiri_Zenmai_A_02` (a fern) is that case. A hash in the actor table is not the same thing as baked collision. The patcher still does not write the tail. `bake` leaves the banc `SRTHash` alone, so the row's `SRTHash` has to stay the value the lookup uses.

Breath of the Wild's `ksys::phys::ActorInfo` is a different struct: 16 bytes, `HashId`, `SRTHash`, shape start, shape end, and `getActorIdx` matches hash and `SRTHash`. That SDK is not this file. Those offsets are not used.

A body record is `0x14` bytes. The u16 at `+0x0A` is the compound instance index. The record does not name which tagfile. One compound with that index and a non-zero shape pointer is the instance. Several compounds, and exactly one of those instances within `0.01` of the actor position, is also accepted. Anything else fails closed. A hash that appears twice fails closed.

One or more big-endian Havok `TAG0` tagfiles follow. The patcher uses a tagfile whose `SDKV` is `20250200` and whose second item record is `hknpCompoundShape`. Another SDK is skipped. A gap of more than 7 bytes inside a chunk fails closed.

Inside that compound, `+0x38` is a u32 offset from that field to the instance array, and `+0x40` is the count. Each instance is `0x40` bytes. Positions are world space.

| Offset | Field |
| --- | --- |
| `+0x00` | quaternion, xyzw, four floats |
| `+0x10` | position, three floats |
| `+0x1C` | padding, not written |
| `+0x20` | scale, three floats |
| `+0x2C` | padding, not written |
| `+0x30` | u64 shape offset from this field |

`patch_compound_transform` writes the quaternion, the position, and the scale. If the instance already matches the actor pose (position within `1e-3`, scale within `1e-4`, quaternion dot above `0.9999`), the new pose is written directly. Otherwise the actor's delta is applied, `new * inverse(old) * instance`, so an offset piece follows. Rotate is extrinsic XYZ, the same composition as a placement `Rotate`. A non-positive scale fails closed. `Ry(+90°)` takes local `+X` to world `-Z`. The shape pointer and the shape bytes stay.

The compound broadphase is an `hkcdSimdTreeNamespace::Node` array. On `KokiriForest_Child_X1_Z2` it is 222 nodes of 128 bytes, immediately after the 555-instance array. The ITEM view with that type name is the one that starts at the end of the instance array (a gap of at most 16 bytes still binds). Per-mesh `hknpAabb8TreeNode` arrays are a different type and are not this tree.

One node is four children, structure of arrays, then 32 bytes that a hex dump shows as eight u32s:

| Offset | Field |
| --- | --- |
| `+0x00` | `lx`, four floats, one per child |
| `+0x10` | `hx`, four floats |
| `+0x20` | `ly`, four floats |
| `+0x30` | `hy`, four floats |
| `+0x40` | `lz`, four floats |
| `+0x50` | `hz`, four floats |
| `+0x60` | u32 `data[4]`. On a leaf node this is the instance index. On an internal node it is the child index, or that index plus one when `m_parent` says so |
| `+0x70` | four filter-mask bytes, then a flags byte, depth, axis, and a rebalance count. `NODE_IS_LEAF` is bit 0 of the flags byte. `NODE_IS_FREE` is bit 1 |
| `+0x78` | u32 `m_parent` |
| `+0x7C` | u32 `m_numLeaves` |

The same tagfile holds other `hkcdSimdTreeNamespace::Node` arrays of two to four nodes, one per shape. Their child indices start over at 0. The refit uses only the array that begins at the compound's instance array, and a count that would run into the next array stops at that boundary.

An empty slot is the inverted box `+FLT_MAX` / `-FLT_MAX` (`min > max`). An internal lane whose `data` word is `0` or `0xFFFFFFFF` is also empty, even when the box is finite. Those sentinels are not pointers at node 0. A leaf lane uses `0xFFFFFFFF` for empty and any other word as the instance index, including 0. When every word at `+0x70` is 0 or 1, that word is a per-lane leaf mask instead of the node tail, and a non-zero word marks the lane as a leaf. The patcher does not write these 32 bytes, so the payload, the flags, and the child index stay. Two internal lanes that name the same real child still fail the export.

Moving the instance without this tree leaves the leaf on the old world box. A query only reaches the moved shape where that stale box still overlaps it. On the house facade that overlap was about 0.49 m, so only a strip collided. After the instance write, the patcher refits. The leaf is the slot whose payload is the instance index, or, when no payload matches, the unique tightest leaf whose box contains the old instance position. The new box is the min and max of the old leaf's eight corners through `new_instance * inverse(old_instance)`. On the cooked house leaf that matched to about 0.2 mm. Every parent slot that names that node is then set to the union of its child node's four slots, skipping empty ones, and that walk continues to the root. Several moved instances in one tile are applied to their leaves first, then the parents, so a parent sees every sibling that this call already moved. A second call, from another banc that shares the tile, sees those updated boxes and refits only its own instances.

A tagfile with no `hkcdSimdTreeNamespace::Node` array is an instance-only edit. A tagfile that has the array, and a moved instance with no leaf, fails the export. The same is true when the array is present and does not start at the instance array. The file length stays the same. Every changed byte has to be an instance quaternion, position, or scale, or one of those six SoA floats.

The scene directory is not a fixed grid. Kokiri's 4×4 per age and Hyrule Field's 256 tiles per age are the issue's counts. They were not re-counted. Under `Phive/StaticCompoundBody/`, Forge looks for the banc stem (`KokiriForest_Child_Static`), that stem without `_Static` or `_Dynamic` (`KokiriForest_Child`), and the area folder (`KokiriForest`). Every directory that exists is searched. Only `*.bphsc` and `*.bphsc.zs` are read. Symlinks are skipped. Child and Adult are separate bancs. Only the banc being edited is patched.

### The whole file, and what adding a body touches

Read on 2026-11-30 from all 1,772 `.bphsc.zs` files of the `modding-with-editor` dump with scripts of our own. Longshot's modding docs at `e58f22d68` were checked first: they have nothing that writes a `.bphsc`. Each rule here held in every file it applies to, except where a count is given. Names for fields are ours; what the game does with them was not watched.

**Sections.** The u32 at `+0x0C` is `0x510`, where the first section starts. From `+0x10`, up to 159 u32s list where each later section starts, ending with the file's length. From `+0x28C`, as many u32s list lengths: the first is that of the section at `0x510`, then one for each pair of starts. Starts are multiples of 16, and a section may be empty. In every file the first listed start is `0xCFC0`.

| Section | Holds |
| --- | --- |
| `0x510` | two blocks of `0x6000` bytes of 6-byte compound descriptors (byte `+3` follows the bodies' second flag byte; the rest not read), counts at `0xC510`, and the map's name |
| actors | `0x20` per actor |
| lookup keys | u64, two per actor |
| lookup values | u16, two per actor, padded to 16 |
| bodies | `0x14` per body, padded to 16 |
| two sections | `0x10` per material entry each (a body names a run of them) |
| 80 bytes | zero |
| the rest | tagfiles, each compound in a section of its own, then ground meshes and records of water planes by placement hash |

The counts at `0xC510` are eight u32s: bodies whose first flag byte is 0, bodies where it is 1, compounds of each of those two kinds, actors, bodies, and the entries of the two material sections.

**Finding an actor.** The lookup has `2n` places for `n` actors. A hash is at `hash % 2n` or the next free place after it (wrapping), filled in the order of the actor table, and the u16 at the same place of the value list is its row. Rebuilding the two lists this way gave the game's bytes in every file. An empty place is a zero key.

**Actor row.** `+0x14` to `+0x1F` is zero except in 82 rows without collision and 110 rows with bodies. 110 is also the number of baked placements that have `Phive/Placement/GroupID`; that they are the same placements was not checked. Of 82,510 rows with bodies, the `SRTHash` at `+0x10` equals the placement's in 66,298.

**Body record.** `+0x00` u32 its own index, `+0x04` four flag bytes, `+0x08` u16 actor row, `+0x0A` u16 compound instance, `+0x0C` u32 first material entry, `+0x10` u32 how many. Bodies are in the order of their rows. Bodies often share material entries. There is one body for each instance of the root compounds: 104,343 of each.

**Instance, the rest of it.** `+0x1C` is a flags byte: `0x02` it has a translation, `0x04` a rotation, `0x08` a scale (`0x60` is set besides in all of them). The translation bit matched a nonzero position, and the scale bit a scale other than 1; some 200 instances without the rotation bit have a rotation, all under 0.001. `+0x1D` is a u24: **the number of the tree node whose box holds the instance** (all 104,343). `+0x2C` is a u16 **shape tag, the index of the instance's body** (all 104,343), and `+0x2E` is `0xFFFF`. This says which compound each body is in, which the earlier reader worked out from positions. 82,323 baked placements stand with every instance at the actor's transform; 187 do not.

**Compound fields** (from the start of its tagfile's data):

| Offset | Field |
| --- | --- |
| `+0x1C` | u32, the bit length of the instance count |
| `+0x40`, `+0x4C` | the instance count |
| `+0x48` | `0xFFFFFFFF`, no free instance |
| `+0x50`, `+0x58` | the tree's nodes, relative to the field, and how many |
| `+0x70` | u32 sum over instances of: `1 << byte +0x1C` of a mesh shape, a nested compound's own `+0x70`, else 1 |
| `+0x76` | u16, the top half of a float: a bounding radius, 0.7 to 1.0 times half the box's diagonal |
| `+0x78` | the compound's box: highest x, y, z, then lowest **z, x, y**. It equals the union of the root node's boxes in all 1,060 compounds |

The nodes follow the instances, which follow the compound's `0xC0` bytes.

**Tree.** Node 0 is empty and node 1 the root. The byte at `+0x74` is 1 for a leaf node, whose boxes are all instances, and 0 for a node whose boxes are all nodes. `+0x75` is the node's height (a leaf node is 1), the next two bytes and the four before are zero, `+0x78` is the parent and `+0x7C` the instances below. Used boxes come first. An unused box has `0x7F7FFFEE` as its low values and `0xFF7FFFEE` as its high ones, with data `0` in a node of nodes and `0xFFFFFFFF` in a leaf node. A child's number is above its parent's, and a parent's box is exactly the union of the child's.

**Tagfile pointers.** These tagfiles have no `PTCH` chunk. Every reference in the data is the distance from the referring field to its target: all 397,826 items of the compound tagfiles are the target of one. Up to the end of the node array there are only the compound, its instances, and the nodes, so the references from there to what follows are the compound's field for the nodes and the instances' shape offsets (`+0x30`). Two words after the arrays also read as a distance back into them; both are in box data. So 64 bytes can be put at the end of the instance array and 128 bytes at the end of the node array by fixing those, the item offsets and counts, the `DATA` and `TAG0` lengths, and the section lists.

**Tiles.** A map with `_X<i>_Z<j>` files has a square grid of them, centred on the origin, 250 m a side: with `n` across, a position belongs to `i = floor(x / 250 + n / 2)`, kept between 0 and `n - 1`, and `j` likewise from `z`. The body rows follow that for their placement's position except 173, which are large pieces or placements on an edge. In the one age of each tiled map that was checked, no placement had bodies in two files.

### Added bodies for new placements

With **Copy baked collision** on ([export](godot-project.md#export-a-longshot-placement-mod)), `Forge.Import/Scene/BakedCollisionCopy.cs` gives a new placement bodies, through `CompoundFile.cs` and `CompoundImport.cs`. It makes no shapes. For a copy of a placement that has bodies, it takes the file covering the new position, and there the copied placement's bodies, or else those of a placement of the same actor, provided all of them there have the same shapes, flags, and materials and stand at their actor. A newly placed actor of a map that places it gets collision only when every placement of it there has some. Where the destination file has no placement to copy, the shape is [brought from another file](#bringing-a-shape-from-another-maps-file). It refuses a source whose row has bytes past the `SRTHash` (a group) and any file that breaks a rule above.

For each new placement it appends an actor row (its hash, `SRTHash` the low 32 bits of the hash, which the added placement is given too), rebuilds the lookup, appends a body record per source body (same flags and materials) and an instance (the source's bytes with the new transform, flags, shape tag, and leaf node), and updates the counts. A box goes into the leaf node whose boxes grow least. A full leaf node is split three and two: into its parent when that has a free box, else below itself. Heights, leaf counts, parent boxes, the compound's box, radius (only raised), shape-key sum, and instance bits follow. The leaf box is the box around the source box's corners under the new transform, so a turned copy's box can be larger than a new bake's. The file grows; current Longshot sizes its resource table from the files it serves (`docs/modding/files.md`, "The resource size table"), so the export does this for `mod.toml` mods only.

Checked without the game on 2026-11-30:

- All 1,772 files read and written back with no change were the same, byte for byte.
- 43,006 bodies added to the 244 files that have any, and 10,470 added through the export's entry point to 190 files (a duplicate 1 m off of up to 60 baked placements in each bank, and a few new placements), passed a separate Python reader that checks the rules above and that every earlier row, body, instance, leaf box, shape, and untouched section is as it was. Of 8,209 asked for in the second run, 61 were refused: 35 with nothing to copy in the covering file, 21 from a group, 5 whose actor's collision differs.
- Trees grew by at most 8 levels in the first run, where hundreds of copies crowd a few places.
- A Market project generated from the dump, both banners duplicated 3 m along X in its `Actors.scn`, exported headless with `--copy-collision`: two `add` ops with their `SRTHash`, a `Market_Child` file 528 bytes longer whose two new bodies passed the same Python reader at those places, and `longshot-builder mod check` (`mod-api` build) with no problems, only its warning about a game file in `romfs/`. The packed file's zstd frame states its unpacked length, which Longshot's size estimate reads.

**First in-game result** (owner, 2026-11-30): a tree duplicated in Hyrule Castle (`Land_Kokiri_Tree_A_01`), exported with the option on, was solid, and the player could not walk through it. The mod held a changed `HyruleCastle_X4_Z3` file. So the game took a grown file and a body added to it, and the copy did without `Bakeable` here. It stayed, with full collision, after leaving the map and coming back. Open questions: whether anything outside this file counts bodies; whether any actor needs `Bakeable`; what happens at a tile's edge; and new asset-library actors, whose bodies are not yet tried. The records of water planes, which the file keeps by placement hash, are not copied.

**A library actor baked elsewhere** got nothing at first (owner, 2026-11-30): `Land_LonLon_House_A_01`, added to Hyrule Castle from the asset library with **Copy baked collision** on, had no collision. Its home placements (Hyrule Field, dynamic file, both ages) are `Bakeable` with baked bodies; the castle's files hold no such shape, and the export wrote a plain `add` (no `Bakeable`, `Phive`, or `SRTHash`). Forge says nothing in this case: with no placement of the actor in the destination map, `BakedCollisionCopy` skips it without a warning. The dump does ship the actor's own shapes (`Phive/Shape/Dcc/Land_LonLon_House_A_01__{Physical,Airwall,StairSlope,StairStep}.Nin_Ounce_NVN2.bphsh.zs`); whether the game can be made to build collision from them at run time is not known. A building is several placements: `Land_LonLon_House_A_02` and `Land_LonLon_Interior_A_26` share the house's origin there, with more props, interiors, and two static doors around it.

### Bringing a shape from another map's file

Worked out on 2026-11-30 from the dump, with a prototype kept outside the repository. **It worked in the game** (owner, the same day): the house added to Hyrule Castle was solid to the player and to an added enemy, its walls could not be walked through, and the doorway stayed open. It stayed so after leaving the map and coming back. The export does it since the same day (`CompoundImport.cs`, `BakedActors.cs`). Longshot's modding docs at `e58f22d68` were searched first: nothing there gives an added actor collision, and `content.md` says nobody can make baked collision yet.

- **Which placements are baked.** Over every placement file: 57,878 placements are baked and say `Bakeable` true, 24,632 are baked without the key, 31,349 are neither, and 6,975 say true without a body. Of 5,122 actors baked somewhere, only 10 also have a placement without. So being baked goes with the actor, and `Bakeable` does not decide it. What makes the game skip an actor's own shapes was not found.
- **Compounds match by layer.** A body's flag bytes at `+0x04` and `+0x05` name its compound. `HyruleField_Child_X7_Z8` and `HyruleCastle_X4_Z3` both have compounds for the house's layers (0/6, 0/7, 0/8). Their type tables are byte for byte the same for 6 and 8 and differ for 7, so item type numbers are mapped by type name.
- **A mesh shape is a block.** It runs from its offset to the next shape an instance places, and holds all its items: the mesh, its tag table, tree, sections, primitives, and bytes. The house's four blocks are 62,768, 1,744, 992, and 832 bytes. Nothing refers into one from outside but its instance. Out of one, a single 4-byte word reads as a distance to an item, inside vertex bytes, taken as chance. Nested compounds and some convex shapes do refer outside their blocks.
- **Materials go along.** A body's run of entries in the two material sections is appended to the destination's, and the seventh and eighth counts at `0xC510`, which equal those sections' lengths over 16, grow with them.
- **The prototype** appends the block to the destination compound's data, at the same offset modulo 16, and its item records to the item list, then adds the body as [for a copy](#added-bodies-for-new-placements). It gave the added house its four bodies in the castle's file, which held a duplicated tree already: the file passed the strict reader, the 444 earlier bodies were unchanged, the brought bytes and items matched the source's, and `longshot-builder mod check` found no problems.
- **In the export**, the donor of a copy is the placement copied; of a new library actor, one of up to six of the game's placements of it, looked for in the file covering each, whose bodies stand at their actor. A shape is taken as its block up to the next item that is a shape, and refused when an 8-byte word in it, outside the raw data items (`hkUint8`, mesh primitives, quantised tree nodes), reads as the distance to an item outside the block. Counting the raw items too refused the house itself, by chance bytes among its vertices.
- **Checked** on 2026-11-30: the export of a copy of the owner's project gave the house the same shapes, materials, flags, and transforms (to seven digits) as the file tried in the game. 150 baked actors into each of Hyrule Castle, the Market, and Kokiri Forest: 135, 142, and 136 added; the others refused for a nested compound, a convex shape sharing data, a missing layer, or a type the destination does not describe. Each written file passed the strict reader with its earlier bodies unchanged. Only the one house has been tried in the game.
- **Open:** a layer the destination file has no compound for; shapes other than meshes; a shape that reaches past the destination tile; what the material entries mean.

**A furnished house, copied by hand** (owner, 2026-11-30): 11 placements of the child Lon Lon house pasted from Hyrule Field into Hyrule Castle in Godot (the three meshes at its origin, both doors and their hinges, both beds, two barrels), under one parent turned 165 degrees, and exported with **Copy baked collision**. All were `add`s without `Links` or groups; the nine with baked collision got `SRTHash` and bodies. In the game, everything the owner tried worked, collision and the doors among it. The front door carried its `CheckEventNameIndoor` (`Minigame_FindOutCucco_CheckDoor`) into the castle. Not reported: sleeping in the bed, or how sound, camera, and light are indoors without the indoor areas.

### Gaps in moving, seen while reading this

Not changed. A moved instance keeps its flags byte, so a move that first gives an instance a rotation or a scale leaves the bit for it clear (11,768 instances have no rotation bit and 65,981 no scale bit). A move also leaves the compound's own box as it was, so collision moved outside it may be missed. Neither effect was watched in the game.

### Removed placements keep their baked collision

Seen in the game on 2026-11-29 (`mod-api` `816d23549`, Windows): a mod removed `Obj_GanonCastle_TatteredFlag_A_01` `0xab4748203f1f787b` from `Market_Child_Dynamic`. The banner was gone and the player still hit it. `Phive/StaticCompoundBody/Market/Market_Child.Nin_Ounce_NVN2.bphsc.zs` has a row for that hash with one body (526), and nothing else is placed there. That file has 1199 actor rows, 469 with bodies. A row's `SRTHash` differs from the placement's for many placements in both kinds of file (4,593 of 11,482 dynamic and 1,333 of 3,161 static ones with bodies, over all maps), the banner's among them, so a differing `SRTHash` does not by itself switch a body off.

266 placements with a `Presence` condition have baked bodies, such as gossip stones that disappear, rubble in the Shadow Temple, and conditional air walls (`FldObj_AirWall_Npc`). That suggests the game switches a body off while its placement is not present. **Confirmed in the game the same day:** with the banner given a `Presence` on a new flag that is never set in place of the `remove` (`ops` `add` `Actors/73/Presence` with `FlagName`, `IsCheckLazy` false, `IsNegation` false, and a `flags` `add` of that bool flag to `GameDataList.Product.110`), the banner was not there and the player walked through its place. All 2,793 `Presence` values in the dump's map files are `{ FlagName, IsCheckLazy, IsNegation }`; with `IsNegation` false the placement is present while the flag is set. Not tried in the game: replacing the condition of a placement that already has one, an actor in a static file, and hiding more than one.

### Moved placements keep their baked collision

Reported from the game on 2026-11-29: the two Market banners moved by a mod's `placements` `set` of `Translate` were drawn at their new places, and Forge's export had warned that the bake stays. Checked the same day on a scratch copy of `Market_Child`'s file, without the game:

- It holds 1199 actor rows, 605 bodies, and 7 compounds (423, 28, 28, 78, 1, 35, and 12 instances). Banner `0xab4748203f1f787b` is body 526, instance 402 of the first compound; `0xf528af4adf2d3ba5` is body 527, instance 403. Each instance's position equals the placement's `Translate`.
- The Python patcher in Git history (`a6e425e^:ocarina_forge/formats/phive.py`, `patch_compound_transform`, see [`collisionFollow`](#what-collisionfollow-writes)) moves both instances and refits the tree. The file keeps its length and about 20 bytes change for each banner.
- A mod would carry the whole file under `romfs/`, so two mods changing one map's file conflict, and the mod then holds data made from the game's. At a start with mod files, `mod-api` `816d23549` fits the resource size table itself (its `docs/modding/files.md`, "The resource size table"), so the mod need not ship one.

The Godot export does this since the same day ([Move baked collision](godot-project.md#export-a-longshot-placement-mod)), in `Forge.Import/Scene/BakedCollisionMove.cs`, a C# port of that patcher. For the two banners its file matched the Python patcher's byte for byte, given the same numbers; from a Godot project, where positions are 32-bit, 42 bytes differ from the game's file. It recompresses with the dictionary id of the game's file, changes an actor in every file that holds it or in none, and fits a root node that holds leaves itself. Longshot's `mod check` accepts such a mod and warns that a `.zs` file under `romfs/` must not be shared. On 2026-11-30 the owner reported that moved collision worked in the game.

### Hyrule Field baked ground in v3.2.0

Hyrule Field has 256 static-compound files per age. Each file has two standalone Havok 2025.2 `TAG0` roots of type `hknpMeshShape` in its trailing sections. Earlier `hknpCompoundShape` roots hold actor colliders with instance transforms. A scan beginning at the section offset at Phive header `+0x2c` can walk the tagfiles by their chunk lengths. A preamble can sit between the section offset and its `TAG0`.

The standalone shapes use the same `hknpMeshShape` geometry layout as actor-local meshes, including inverse quantization scale at `+0x50` and the geometry section view at `+0x88`. Ground vertices have tile-local X and Z in `[0,250]` and world Y in metres. Tile `X<i>_Z<j>` starts at `((i-8)*250, (j-8)*250)` in world XZ. At world X −67, Z 520, the first and second ground roots in `X7_Z10` intersect at 131.312956 m and 131.310171 m, respectively, in both ages. The existing Godot visual terrain mesh intersects at 131.500822 m. The engine's runtime choice between the two ground roots has not been measured.

Forge samples the first ground root at one-metre intervals. When several upward-facing triangles cover a sample, including shared tile edges, the highest hit wins. No hit is stored as NaN. In this dump the Child and Adult rasters match at the sampled positions. Each has 212 uncovered samples inside the terrain: its [openings](#terrainarc). Compound actor geometry, including rocks, trees, and structures, stays outside the raster.

### Hyrule Field stitched navigation in v3.2.0

`Phive/StitchedNavMesh/HyruleField_<variant>/X<i>_Z<j>.Nin_Ounce_NVN2.bphnm.zs` has 256 tiles each for Child, Adult, and Adult with Lake Hylia drained. The little-endian Phive wrapper points at a Havok 2025.2 `TAG0` through `+0x0c`. The root is an `hkRootLevelContainer` with an `hkaiNavMesh`. Within that mesh, the fields at `+0x18`, `+0x28`, and `+0x38` hold ITEM indexes for the face, edge, and vertex arrays. This distinguishes the mesh vertices from the cluster graph's separate `hkVector4` array.

A 12-byte face stores the first edge at `+0x00` and its u16 edge count at `+0x08`. The first two words of each 24-byte edge are its start and end vertex indexes. These directed edges form a closed face loop. The vertices are 16-byte vectors. Their XZ coordinates are relative to the tile center at `((i-8)*250+125, (j-8)*250+125)`, with world Y in metres. Child `X7_Z10` has 6,199 faces and 7,511 vertices. At world X −67, Z 520 its surface is 131.196 m, near the 131.313 m visible and baked ground.

`hkaiStreamingSet::NavMeshConnection` records are four little-endian i32 values, the face and edge in the first tile followed by the face and edge in the second. A shared seam array is byte-identical in the two adjacent files. The referenced face ranges and edges at local ±125 identify the pair. Across the `X7_Z9` to `X7_Z10` seam, just four of 70 records have identical endpoints. The full Child bake has 1,810 stitched crossings, Adult has 1,808, and Adult with Lake Hylia drained has 1,831.

### What `collisionFollow` writes

The collision methods below are research notes from the earlier Python exporter. The Godot export has its `bake` method as **Move baked collision** (see [Moved placements keep their baked collision](#moved-placements-keep-their-baked-collision)), without the `SRTHash` variant or a size table, which current Longshot makes itself.

`srt` is variant B. A pose move keeps `Hash` and `Phive.Placement.ID`. Export mints a new `SRTHash`: the CRC-32 of `ocarina-forge-collision-follow-b:` plus the 16-digit actor hash, skipping 0, bumped until no other actor in the banc has it. Save Longshot mod adds a placements `set` of `SRTHash` (an `add` only when the key was missing). Build mod writes that same u32 into the banc. No `.bphsh` and no `.bphsc` is shipped. The shape is unchanged. Re-minting the hash is a new value in the data structure, not a new shape. It does not move the baked row.

`bake` leaves `SRTHash` alone, so a lookup by hash and `SRTHash` can still hit the same row. Each tile that contains the actor is copied, the instance transform is moved, and that compound's SIMD tree is refit. Static and Dynamic bancs that share a tile are applied to that tile together. One starts from the dump, and the next does not overwrite it with a fresh copy. A tile that does not mention the actor is left out. A tile that mentions the actor and cannot be patched fails the export, so a half-updated world is not shipped. The unpacked length stays the same. The bytes differ, so the size-table entry still grows by 1024 (`align8(old + 1024)`), and the whole table is shipped. A missing row is an error. It is not invented. The frame is recompressed with the dictionary id from the source frame. `.bphsc.zs` is not in the suffix table, so the id is not assumed to be 1. A scene with no `StaticCompoundBody` directory warns and does not fail. An actor that is in no tile is logged. The class `.bphsh` is not rewritten in either mode.

### Kokiri sign, in game

`Obj_Kokiri_Signboard_A_01` (`KokiriForest_013`, `0x4a13f8880eb01a43`) has both of these:

- An actor-side ControllerSet. It follows `Translate`. That is why `off` still has collision at the new spot.
- A baked compound row in `KokiriForest_Child_X1_Z2.bphsc`.

`off` moves the mesh and the ControllerSet. The vanilla bake row stays where it was, and that is an invisible box at the old spot. `bake` moves that row. The old spot is clear. Bake mode is required for this sign. The sign still felt solid at the new pose because the ControllerSet follows `Translate`. That did not show that the broadphase had moved.

`Land_Kokiri_House_Outside_B_02` (`0xd471946eaeb8e44f`) is only the front facade, and its collision is bake-only. In `KokiriForest_Child_X1_Z2` the actor is one compound row, `first = last = 322`, instance 290. The compound's node array is 222 nodes at file offset `0x243f0`, immediately after the 555 instances. Instance 290's leaf is node 45, slot 1. Its world box was `[-12.327, 111.089, 10.580]`–`[-7.840, 115.976, 13.766]`, which overlaps the moved facade by about 0.49 m. That was the strip that collided. A refit that treated every `0` in `m_data` as a child index stopped the export with "SIMD tree node has two parents", because empty lanes and the other shapes' trees repeat that sentinel. With those lanes ignored, the same +4 X move writes the leaf `[-8.3268, 111.0895, 10.5798]`–`[-3.8402, 115.9762, 13.7664]`. The shape bytes were not rewritten.

`examples/collision-follow-test` generates `scenes/` from the dump on each run and deletes the previous scene yaml first, so an earlier `--id` is not exported again. That folder is gitignored. Do not commit it. The steps, including the house-facade command, are in that example's README.

## What Snap can stand on

Longshot's modding API, on the `main` tree checked for this note, does not export a collision ray. `docs/dev` covers the host, the control bridge, and mods. It does not name Phive, a shape query, or a ground sample. Forge cannot ask a running game for the surface under an actor. The files below are the collision data this repo can read.

| Source | What it is | Snap |
| --- | --- | --- |
| Heightmap plus `Land_*` floors | Height tiles and placed landscape geometry | Unwritten tile samples do not define a floor |
| Actor-local `.bphsh` | `Phive/Shape/Dcc/<Gyaml>__Physical.Nin_Ounce_NVN2.bphsh`. Triangles in actor space. The placement transform puts them in the world | Not instanced into the viewport. The drawn collision stand-in is the volume gizmo for a Gyaml containing `AirWall`, `collision`, `collider`, or `navmesh` |
| `Phive/StaticCompoundBody` | Per-scene baked compound, world space of that scene | Not parsed. Snap does not read it |
| Visible map and room meshes | The static map glb, plus each `BatchedMesh` or preview `InstancedMesh` instance | Used when the walkable sample and the collision volumes both miss. The actor being dragged, and a mesh marked as its proxy, are left out of the ray. The ray is per instance, not one merged bounds box |

A room such as Boss Rush Internal Room has no TSCB and often no `Land_*` floor. The surface is the room model. Snap raycasts that geometry from the drag's X and Z and writes only Y. The nearest hit at or under the pivot wins. A hit above the pivot counts only when it is within a couple of metres, so a ceiling does not pull the actor up. Every mesh of the actor being moved is left out of the ray: submeshes, batched instances, proxies, and a companion banc copy of the same hash. The translate plane stays at the height the handle assigned. Sampling it at the snapped height would take X and Z from the view ray and pin the actor to one point. If the ray misses, the actor keeps its current height. It does not fall to y = 0.

## BFRES models (version 10)

Version 9 FMDL keeps an 8-byte reserved slot between the material array (`+0x38`) and the material dictionary (`+0x48`). Version 10 does not. On these files:

| Offset | Field |
| --- | --- |
| `+0x38` | material array |
| `+0x40` | material dictionary |
| `+0x48` | a different pointer. It is not the dictionary |
| `+0x68` | u16 vertex count, u16 shape count, u16 material count |

Reading `+0x48` as the dictionary returns one material, because that pointer is not the name list. The u16 at `+0x6C` is a second copy of the material count. When it is larger than the dictionary and that many `FMAT` blocks are present, the array length wins.

### Writing geometry into a shape (seen in the game, 2026-12-20)

Forge's `BfresGeometryWriter` writes new vertices and triangles into a classic shape (an FVTX, not the packed meshlets of FSHP flag `0x10`) **in place**: the shape's buffers keep their size and place, so no offset, size or relocation entry changes. The offsets it uses, in a version 10 file:

- **FSHP** (0x60 bytes): `+0x10` the FVTX, `+0x18` the LOD meshes (0x38 bytes each), `+0x52` the material, `+0x58` the skin-bone count, `+0x5A` the skin count, `+0x5B` the mesh (LOD) count.
- **FVTX**: `+0x08` the attributes (16 bytes each: name, a big-endian format, offset, buffer), `+0x30` the buffer sizes and `+0x38` the strides (16 bytes apart), `+0x48` the offset of its first buffer from the GPU buffer block, `+0x4C` the attribute count, `+0x4D` the buffer count, `+0x50` the vertex count, `+0x56` the alignment. Its buffers follow one another from that offset, each aligned.
- **A LOD mesh**: `+0x00` the sub-mesh ranges (byte offset and count, 8 bytes each), `+0x18` a pointer to the index buffer's size, `+0x20` the index buffer's offset from the GPU buffer block, `+0x24` the primitive (3: triangles), `+0x28` the index format (0 u8, 1 u16, 2 u32), `+0x2C` the index count, `+0x30` the first vertex, `+0x34` the sub-mesh count.

A new vertex starts as a copy of one of the shape's own (so a colour or a second UV set keeps a value the shader expects), then its `_p0`, `_n0`, `_t0` and `_u0` are written in the shape's formats. **The game draws it:** every `Obj_Pot_A_01` to `_08` given a 0.67 m cube in its `Body` shape (24 vertices, 36 indices, in all three LODs) was drawn as a cube in the game, lit and shaded, with the pot's own material and texture (nightly-1542, as `.lspatch` files of the pots' models, 397 to 404 bytes each). The pots' `Body` holds `_p0` as four half floats, `_n0` and `_t0` as packed 10-bit signed (`0x020E`), `_u0` as two unsigned 16-bit normalized (`0x0112`). So the vertex and index buffers in the file are what the game draws for such a shape: the "per-shape GPU data" Longshot's docs list as an open question did not have to change for geometry of a shape's own size or smaller.

**Geometry larger than the shape grows the file** (also seen in the game, 2026-12-20). The GPU buffer block (its offset at `+8` and size at `+4` of the buffer info, `U64(0x58 + 88)` of the header) is followed by a 0x120-byte area (each LOD mesh's `+0x08` and the FVTX's `+0x18` point into it) and then the relocation table. The writer inserts whole 4 KiB pages at the block's end and shifts all that follows: every relocation-table pointer at or past the insertion gains the added length; the table's sections after it move, and the section that ends at the block grows; the header's table offset (`+0x18`) and file size (`+0x1C`) and the block's size are raised. The new vertex buffers and one index buffer shared by every LOD (u16, or u32 past 65,535 vertices) go into the new room. The FVTX's buffer offset, sizes and vertex count, each LOD's index offset, count, format and sub-mesh ranges, and the shape's bounding boxes (`+0x38`, 24 bytes each, one per sub-mesh and LOD) and sphere (`+0x40`) are set from the new geometry. **The game draws it:** every `Obj_Pot_A` pot given a 1.2 m sphere (3,185 vertices, 6,144 triangles, about 2.4 times the `Body`'s 1,338 vertices) was drawn as a sphere, lit and textured with the pot's material (nightly-1542, `.lspatch` files of about 50 KB; the files grew from 62,256 to 164,656 bytes). The pot's collision is its own and stays pot-sized, so the player walks into a sphere: a new look does not bring new collision.

**Shipped as the author's changes only** (seen in the game, 2026-12-20, nightly-1759). A mod can carry a changed model without any of the game's bytes, and give it to chosen actors only: `alias` copies the game's model from the player's own game to a model name of the mod's (`Model/Obj_Pot_A.Obj_Pot_A_01.bfres.zs` to `Model/ForgeTest_Ball.Obj_Pot_A_01.bfres.zs`, a new project and the same FMDB name); the mod's `.lspatch` at `romfs/<to>.lspatch`, made against the game's file, applies onto the copy (Longshot #4099, merged 2026-12-18: nightly-1542 lacks it, nightly-1759 has it); and `changeActor` names the copy: the actor's ModelInfo `ModelProjectName` and its `ActorInfo` row's `ModelProjectName`, with the row's `ModelAabbMax`/`ModelAabbMin` set to the new geometry's bounds. Forge keeps the row's box as the game's and only grows it to hold the mesh, and aliases the model's `Model/<project>.anim.bfres.zs` (Fado's holds his first pose) to the new project too, as the game may find it by name. Both were made for a Fado who could not be talked to (2026-12-21), but that was not the mesh: **in Kokiri Forest Fado talked with his skinned own mesh** (owner, 2026-12-21, after these two changes), and the one that did not was placed bare in a new map ([below](#sub-modules-and-what-runs-a-boss-room): his named camera anchors). Whether the game needs either change was not tested. Every `Obj_Pot_A_01` to `_08` pointed so at its sphere was drawn as one. The log: `content: 16 alias, 8 changeActor`, `24 RomFS files (8 of them asset patches)`, no `not applied` line, and the game reading `Model/ForgeTest_Ball.Obj_Pot_A_01.bfres.zs` (and `_02`, `_08`) from the copies Longshot made (164,672 bytes each: the grown file). The pots' breaking-piece models (`Obj_Pot_A.Obj_Pot_A_fracture` and `_0N_fracture`) were aliased under the new project too, in case the game finds them by it; whether it needs them was not tested.

Not yet known: a shape added to a model, a shape whose FVTX another shape shares (the writer reports it as `Sharing`; both would draw the new vertices), and skinned shapes beyond one rigid bone. **A mesh riding one bone of a skinned shape** (seen in the game, 2026-12-21, nightly-1759): new vertices copied from a vertex of `Npc_Kokiri_Fado_Child`'s `Beads__Mt_Cloth` whose `_w0` first lane is full and the rest of `_w0`/`_w1` zero keep its `_i0`/`_i1` bytes and weights, so the game drew them at that bone (Waist), at Fado's place and size, with no knowledge of how a vertex's index names a bone; the model's other shapes drawn as one triangle of index 0 were not seen. Shipped by the alias route above, under `Forge_Npc_Kokiri_Fado_Child`. **A skinned vertex stores each bone by its smooth-matrix slot** (read on the dump, 2026-12-21): in every shape of two influences or more of `Npc_Kokiri_WC_Fado`, `Npc_Hylia_WC_Malon_Child` and `Enemy_Octorok`, each `_i0`/`_i1` value is the `Smooth` index of the bone Forge's reading names (180, 222 and 45 values, none naming two bones), and each FSHP's skin-bone list holds exactly the bones its vertices use. So a vertex can be given any bone the skeleton has a smooth slot for. Forge writes new vertices' bones that way, the weights in the shape's own format summing to the whole (255 for 8 bits); read back, a stick figure on each of the three skeletons gave every vertex the bones and weights written (`ActorMeshes` skinned meshes). Seen in the game, 2026-12-21 (nightly-1759): that stick figure on Fado, written into `Body__Mt_Skin` with every other shape drawn empty, moved with his animations.

### A mesh's own textures

**Texture files** (read on the dump, 2026-12-22): each texture is its own file, `Tex/<name>.bntx.zs`, named as a material names it. Every one read has header version 4.1.1, platform block `Ounc`, one BRTI at about 0x200 (flags 0x09, dimension 2, tile mode 0, `0x21` at +0x20, `0x100C9` at +0x38, alignment 0x200 at +0x54, view 1 at +0x5C), its levels in a BRTD whose data starts at 0x1000, and the relocation table (`_RLT`, two sections) after the data. A material reads each texture through the BRTI's four channel sources (+0x58: 0 zero, 1 one, 2 red, 3 green, 4 blue, 5 alpha): on `Npc_Kokiri_WC_Fado`'s `Mt_Skin`, the albedo `2,3,4,5` (ASTC 8x8, sRGB), the normal map `2,5,0,1` (red and alpha), roughness, AO and thickness `2,2,2,2` (red alone). **The Switch 2's GOB order holds for 4- and 8-byte texels too**, not only 16-byte blocks: over the whole dump (mean difference of the texels either side of each block border, mip 0) it is the smoother of the two on 617 of 618 BC1 textures (one flat tie), 6,694 of 6,697 BC4 (the other three are near noise) and 724 of 760 BC5 (35 flat ties, one noise). No `Tex` file is RGBA8; the 4-byte case is the terrain's (see [TerrainArc](#terrainarc)). Forge read 8- and 4-byte elements in the Tegra order until 2026-12-22, so BC1 and BC4 maps imported before then are scrambled. Scores per texture are in the [texture layout notes](textures.md).

`BntxWriter` writes such a file of an RGBA8 image (unorm, or sRGB for a picture): the same header, BRTI fields, string table, one-key dictionary and relocation table byte for byte as the game's of that size (compared on `Mt_Skin_Npc_Kokiri_WC_Fado_Alb`, 576 by 576, 10 levels; only the format and the data's size differ), the mip chain down to 1x1 (sRGB colour averaged in linear light), each level block-linear with a block height of one GOB, which the game's own 576 by 576 texture also has. A picture over 2048 a side is halved to it first, as RGBA8 is not compressed.

**A mesh painted with a picture** (`ActorMeshes`, seen in the game): the part the mesh is written into keeps its material, and the material's textures of the part's own set (named as its `_Alb` but for the ending: `_Alb`, `_Nrm`, `_Rgh`, `_AO`, `_Thc`, `_Mtl`, `_Emm`) are renamed in the copy's string table **in place**, each to a name of its length (`Forge_` and a hash of the project, the actor and the name), so no offset in the file moves (`BfresStrings`; Longshot's skins change the same thing, the material's texture-name pointers, by pointing them at new strings). The mod then ships `romfs/Tex/<new name>.bntx.zs` for each: the picture as the albedo, and a 4 by 4 flat map for each other one (normal 128 in red and alpha, roughness 200, AO 255, thickness 128, metal and glow 0), each with the channel sources and colour space of the game's texture of the old name. Textures the part shares with others (a detail normal, a lookup table such as `CmnTex_Chara_Skin_LUT_A_Slt`) are left as they are. Read back on the dump (2026-12-22): Fado's `Body__Mt_Skin` named the five new textures, each file read back at its size, levels, channels and colour space. Seen in the game, 2026-12-22 (Longshot): Fado's own mesh, written into one of his cloth parts, drawn with a 512 by 512 picture, so Longshot serves new files under `romfs/Tex/` and the game draws uncompressed RGBA8 from them.

**Where a rigid mesh's vertices are stored** (read on the dump, 2026-12-22): a shape of skin count 0 (drawn whole with its bone) or 1 (`_i0` and no `_w0`, when the bone has a rigid matrix) keeps its vertices in that bone's own space; one of 2 or more keeps them in the model's. So a mesh made in the model's space is moved by the inverse of the bone's rest place for the first two (`ActorMeshes.Placed`). Written into the 737 placed props that take one and read back, every mesh was within 1.4 cm of its place (the four worst are large models whose positions are stored coarsely).

### A prop's collision

An actor's `PhysicsRef` names a `PhysicsParam`, its `ControllerSetPath` a `Phive/ControllerSetParam`, and that set's `ShapeNamePathAry` a `Phive/ShapeParam` for each shape, all in the actor's pack. A shape file holds lists by kind: `Box` (`HalfExtents`, `Center`), `Sphere` (`Center`, `Radius`), `Capsule` and `Cylinder` (`CenterA`, `CenterB`, `Radius`), `Polytope` (`Vertices`), each item with an optional `OffsetTranslation` and `OffsetRotation` (degrees), or `PhshMesh` (`PhshMeshPath`, a mesh baked under `Phive/Shape/Dcc`) and `HeightField`. `AutoCalc` keeps the shape's box, middle, volume and inertia (for a unit of mass: half sides 1, 1, 1 give 0.6667); a hull's own is in the hull's space in most files and in its place, offset added, in others. `EnableBreakableShapeCompound` marks the pieces it breaks into. A set's sensor bodies (`RigidBodySensorNamePathAry`) name the shapes that feel hits and touches, larger than the solid one (`Obj_Pot_A_01`: a hull 0.27 m in radius, and balls of 0.4 and 0.5 m).

`PropCollision` sets these numbers through `changeActor`'s `components` (`Physics: { "ControllerSetPath/ShapeNamePathAry/0/FilePath/Box/0/HalfExtents/X": 1 }`): they are written as `add: [{ ref: "PhysicsRef", from: <the actor itself>, set }]`, for the reason below. Longshot's own `prop()` refits a box by the same paths, which its game runs showed. A patch holds 10,000 changes and 1 MiB; Forge sets at most 4,000 for one prop. Seen in the game (2026-12-22, nightly-1759) on `Obj_Pot_A_01`, whose three shapes are a hull and two balls: the solid body and the reach of the sword's hit both followed the new numbers. Boxes, capsules and cylinders set by Forge, and props baked into the maps, are not tried yet.

**An actor's files in other actors' packs.** The game loads a file by its path once, from whichever pack it reads first (Longshot's `docs/modding/files.md`). An actor made from another (`$parent`) carries its parent's `Actor/<parent>.engine__actor__ActorParam.bgyml` in its own pack: `Obj_TBox_A_01`'s is in eleven other chests' packs. 116 of 859 placed props and 191 of 679 characters are held so (794 copies, each the same bytes as the actor's own). `changeActor` writes the changed actor's pack only. On 2026-12-22 the chest `Obj_TBox_A_01` stayed the game's in four tries; a file trace of the game showed `Obj_TBox_A_01_NoBake`'s pack opened before `Obj_TBox_A_01`'s, and the game's own chest model opened after both changed ones. So the unchanged ActorParam, still naming the game's ModelInfo and Physics, is what was read. With every copy patched as below, all four chests of Mido's house were drawn with the mesh and still gave their contents (seen in the game the same day, nightly-1759). In that export pots `Obj_Pot_A_01` (the ModelInfo file itself patched) could still be picked up, and Fado, with a flag of his own changed too, could still be talked to.

A typed patch (`patches/`) whose target is a pack member goes into every pack that carries it. How it meets a `changeActor` of the same mod (nightly-1759's own `content::merge`, run on the game's packs):

- The patches are applied first. An `add` from the actor itself then looks for the component the patch already names a copy of, and the whole pack is not made. The component has to come from an actor that still names the game's file.
- The patched members are put over the pack `changeActor` made. A patched ActorParam therefore loses every other reference `changeActor` set in it (clips, another component).

Forge (`ActorFamily.Settle`, once every actor change of the export is known) does one of these for each component of an actor change. Where other packs hold the actor's ActorParam, or the changed component's file under the actor's own name, or the actor is made from such a changed one, everything it is given is first put as components changed in copies, and nothing is left to `changeActor`'s own `model`, `skin`, `animations` and `components`:

| Given | Put as |
|---|---|
| Another game model | `ModelProjectName` and `FmdbName` in ModelInfo, and in the `ActorInfo` row |
| Pictures | A copy of the model as an own mesh's (`alias` and an asset patch that renames the textures in place), named in ModelInfo and the row; each picture under its new name in `Tex/` |
| Clips | `Model/Forge_<actor>_Clips<n>.anim.bfres.zs`, and the whole `AnimationResources` list (the game's, then the mod's) in the Animation component and the row |
| A flag's checks | The changed `ClientList` entries in AttentionSender |

A list only the file it is made from (`$parent`) has is written whole, its floats with a point: Longshot reads a whole number in a new value as an integer. A component whose file is not in the actor's pack (a shared one, `ResidentCommon`) stays with `changeActor`. Then, for each component:

| When | How |
|---|---|
| No other pack has the actor's file | `add` from the actor itself, as before |
| Others have it, and an unchanged actor uses the same component file | Every copy of the ActorParam is patched to name `<actor>_<component>`, the `add` is from that other actor, and each actor that took the component from this one is patched to name the game's file, so it stays as it was |
| No such actor, or something of the actor (or of one that inherits from it) had to be left to `changeActor` | The component's file itself is patched in every pack. Files made from it that lack a changed key are given the game's value. Actors that use the same file unchanged get the change too, and the export names them. A changed actor no other pack holds has a copy of its own, with the game's values where only the other changed them. Two held actors changed differently through one file: the second is left out, with a warning |
| The same, for collision | Changed in place when only that actor's pack has its files, else left the game's, with a warning |

Checked with that merge over every actor other packs hold: 285 single meshes (22 more take no mesh), 221 pairs of an actor and one that holds it, and 185 characters with clips. In each, no two packs hold different bytes under one path, the actor names its own model, and every other actor keeps the game's model unless the export said otherwise. Of the 285, 16 keep the game's collision.

Checked the same way for a game model, clips and a flag given together (2026-12-22): all 408 actors that need it, each alone, and each with up to two actors that hold it changed too. Every pack held the same bytes under one path, each changed actor had its model, clips and checks, and every other actor kept the game's; in the second run 18 changes were left out with the warning. Pictures: of 307 held actors 293 were repainted and read back with only the chosen texture renamed, 12 have no colour texture of a long enough name, and 2 (`Obj_BrokenRock_A_01`, `Enemy_Tektite_Blue_Dictionary`) stay with `changeActor`, with a warning. nightly-1759's `mod check` takes the module. **Seen in the game (2026-12-22, nightly-1759):** another game model on `Npc_Kokiri_001_Shop_Child_ShortStock` and on other Kokiri, clips on `Npc_Zora_Ruto_Child_001`, and a picture on `Npc_Kokiri_002_Child`'s skin colour; not seen: a flag given together with those. For a shared mod, `mod check` warns that the clips' and pictures' `.zs` files are whole files in `romfs/`; they are the mod's own.

**A model's own name.** A BFRES keeps its file's name in itself, `<project>.<fmdb>`: the header's string pointer at `+0x20`, and at `+0x10` the offset of its characters (the pointer + 2). In all 6,253 models that `ActorInfo` rows name it is exactly the file's name, and no other pointer of the file's structures names that string. Longshot gives its skins' copies a new one. Forge's copy of a model first kept the game's: pots and Fado were drawn with it, in maps where nothing loads the game's own model, but chests `Obj_TBox_A_01` stayed the game's in Kokiri Forest, where `Obj_TBox_A_01_NoBake` loads the original. That was not why they did (see "An actor's files in other actors' packs"). Forge makes the project's part of the copy's name its own all the same, of the same length, in place, as Longshot does.

**Props baked into the maps.** Over every map, each prop is either always in the map's `StaticCompoundBody` or never: pots (`Obj_Pot_A_*`, 564 placements) never, and chests, doors, signs and pushed blocks always, though some of those move. Which of the two shapes the game then uses is not known.

## Camera animations (.camera.bfres)

`CameraAnimation/<name>.camera.bfres.zs` has the cameras of a cutscene: 236 files with 1,290 shots in the 1.1.0 dump, read and written again on 2026-12-24 (`Forge.Import/Bfres/CameraFile.cs`). It is an FRES of version 10 with scenes (`FSCN`) and no models. Offsets are from the start of the file.

| Offset | Field |
| --- | --- |
| `+0x18` | u32, where `_RLT` is |
| `+0x1C` | u32, the file's size |
| `+0x98` | the array of `FSCN`, 0x60 bytes each. 0 in 49 files, which hold another file instead (pointer at `+0xB8`) |

An `FSCN` is a shot: its name at `+0x08` and its one camera, an `FCAM`, at `+0x18`. The `FCAM`:

| Offset | Field |
| --- | --- |
| `+0x04` | u16 flags. `0x100`: the camera has angles, else a point it looks at. `0x400` is always there (perspective). `0x004`: loops |
| `+0x08`, `+0x10`, `+0x18` | the name, the curves, the base values |
| `+0x30` | i32, the frames, 60 a second |
| `+0x3A` | u8, how many curves |

**The base values** are 11 floats, which stand for what has no curve: near, far, aspect, the vertical angle in radians, the place (x, y, z), then the angles in radians or the point looked at (x, y, z), and a lean. The angles turn about y, then x, then z, and the camera looks along its own -z: they are a Godot `Camera3D`'s `rotation` as it is. The lean is the camera's own turn about z, and counts only with a point. 754 shots have angles and 536 a point.

**A curve** is 0x30 bytes:

| Offset | Field |
| --- | --- |
| `+0x00`, `+0x08` | its frames, its keys |
| `+0x10` | u16 flags. Bits 0-1 the frames' type (1: u16 in 32nds of a frame, 2: u8), bits 2-3 the keys' (0: float, 1: u16, 2: u8), `0x400`: the frames have the scale at `+0x20` |
| `+0x12` | u16, how many keys |
| `+0x14` | i32, which base value, as a byte offset |
| `+0x18`, `+0x1C` | float, the first and last frame |
| `+0x20`, `+0x24`, `+0x28` | float, the frames' scale, the values' scale, the values' offset |

All 5,279 are cubic, with a value and a slope for each frame in it (Hermite). When the keys are whole numbers, two floats come before them: the slopes' scale and offset. **A corner is two keys on one frame** with the same value and two slopes, 36,972 times. Never do two on one frame have other values.

**`_RLT`** ends the file: the magic, its own offset, the number of sections (6) and 0, then 24 bytes for each section (a pointer, the offset, the size, the first entry, the number of entries) and 8 for each entry (u32 position, u16 structs, u8 pointers in each, u8 other words between). **Every pointer has to be in it.** The first section is the file's data, so what is added goes before the table and makes that section longer. In 78 files the last section has the file it holds, with a pointer of its own.

**Writing one:** Forge changes only the curves that are to be changed. A key that stays keeps its bytes. A curve with as many keys as before is written where it was; one with more or fewer gets new arrays before a moved `_RLT`, and so does a value that had no curve. Checked on every file of the dump with 2,892 changes: the changed values read back, nothing else differs, and a [Longshot asset patch](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/files.md#asset-patches) gives the same file. The patch has a median of 121 bytes. Longshot's own builder (nightly-1759) makes the same file of such a patch as Forge does. **Seen in the game** (owner, 2026-12-24, nightly-1759): the first shot of `Dm_Kokiri_0030` held at one view, in a file that grew by 120 bytes, so its `_RLT` was a moved one. A shot that moves by changed keys was not seen yet.

## Longshot's static mesh (.lsmesh)

Longshot's own format, not the game's: the shape a mod brings for `prop()` and an actor's `mesh`. Read from Longshot's source (nightly-1759 and v4.3.0); `StaticMesh` writes and reads it. Little-endian:

| Offset | What |
| --- | --- |
| 0 | `LSMESH1\0` |
| 8 | u32 vertex count, 1 to 200,000 |
| 12 | u32 index count, a multiple of 3, 3 to 600,000 |
| 16 | each vertex, 12 floats (48 bytes): position (metres, Y up, +Z forward, at most 10,000 from 0), unit normal, tangent, its handedness, texture coordinate (0 to 1 from the picture's top left) |
| then | u32 indices, counter-clockwise from the front |

The file's length has to be exactly that. The handedness `w` is -1 for a picture that is not mirrored: the direction its rows grow in is `w` times normal × tangent. Godot's tangent sign points up the picture, so it is the opposite, and Godot's triangles are clockwise. `prop()` fits its collision box to the mesh's bounds.

## BFRES materials (version 10)

Version 9 FMAT blocks are `0xA8` bytes and keep the Wexos field order (texture names at `+0x30`, sampler dictionary at `+0x48`, counts at `+0x9C` / `+0x9D`). Version 10, which is what the Switch 2 dump reports, is `0xB0` bytes:

| Offset | Field |
| --- | --- |
| `+0x08` | name pointer |
| `+0x20` | texture-name pointer array (one u64 string per texture) |
| `+0x38` | sampler-name dictionary (`_a0`, `_n0`, `_rgh0`, `bake0`, … in the same order as the textures) |
| `+0x40` | render-state string pointer array |
| `+0xA0` | u16, 0 or 1 on these files. Not the length of that array |
| `+0xA2` | u8 texture-name count. Longshot `host/bfres_edit.c` `tex_array` reads this byte (`*count = file[material + 0xA2]`). Files written by `sample_v10_bfres` store the sampler count here unless `counts` is `longshot` |
| `+0xA3` | u8 texture count on those samples. `0` when the count lives at `+0xA2`. A `1` here with a longer array at `+0xA2` is only the first texture |

The render-state array is 31 fixed slots of string pointers, not the version-9 `gsys_*` records. The walk stops at a null pointer or a pointer that is not a BFRES string (u16 length, bytes, NUL). An empty string is a real slot and does not stop the walk. Index 10 is cull (`front` or `both`), index 11 is the alpha mode (`opaque`, `mask`, `translucent`, `custom`), and index 15 is the alpha test (`true` on a mask). Albedo is `_a0`, then `_a1` or `_a2`. A material whose samplers are only `tc` / `ta` (runtime names `MaterialAlb` / `MaterialCmb`) takes a layer of the ground's array: see **Ground pictures on models** below. Version 10 has no render-info dictionary at the version-9 offsets, because `+0x18` and `+0x20` are the texture list. Other qwords in the header are checked for a BFRES string dictionary. When that dictionary is missing, `Mt_Sand_Kokiri_Cliff` uses layer 16 and the log says the index is a guess.

### Sampler usage and where the texture file lives

This was checked against Longshot before the matcher changed. The sources are `editor-mod` commit `73641e623ea7ec33826e954ea1be055f703fd30f`:

- `modapi/packages/api/longshot.d.ts` exports `has(feature: Feature): boolean`. `Feature` includes `content.model`. It does not include `gfx.textures` or any sampler-slot name. `has` returns false for an unknown name. `content.model` describes a `ContentModel` as `{ id, file, textures?: (string | ContentModelTexture)[] }`. Those textures are served as `Tex/<file name>` (a `.bntx.zs`, or a PNG made into one). The generated comment says every texture the materials name has to be the mod's or the game's. The schema hash in that file's header is `fed56c17d27826ec14733e83957372c778c12c344a51292c0052cc7b6adbeba97`.
- Modding API Spec revision 4 (2026-11-19), sections 6.3 and 6.4. Texture packs ask for permission `gfx.textures`. A script mod cannot ask for that permission yet, and it is not a `has()` feature in the type list above.
- `docs/modding/textures.md` and `docs/dev/reference/content.md`. One texture per file. Names match without regard to case. The short form is used when only one file has that name; otherwise the long form is `<file>/<name>`. `_Alb` is colour, `_Nrm` is the normal, `_Rgh` is roughness, `_AO` is ambient occlusion. Item icons are `UI/Tex/Icon/<name>.bntx.zs`.
- Longshot stores named texture replacements under `romfs/Tex/`. Shared component files can live in `Pack/ResidentCommon.pack.zs`.

The API does not name BFRES sampler slots. `_a0` is the FMAT sampler dictionary, in the same order as the texture-name array at `+0x20`. The `+0x10` block's sampler-index list (the bytes after the attribute names, or `samplerIndices` when the count bytes at `+0x44` / `+0x45` match) says whether this variation samples that slot. `0xFF` means the sampler is not used. That number is not a texture remap. The dictionary entry stays paired with the texture at the same index.

Forge looks up the texture name the material stored, in this order:

1. An image embedded in the bfres, under that name.
2. A loose `.bntx` or `.bntx.zs` anywhere under the romfs. The match is case-insensitive, including the suffix (`.BNTX.ZS` is the same stem). When several files share a stem, `Tex/<name>.bntx.zs` wins, because that is the path the game opens. A nested `Tex/<folder>/`, `UI/Tex/`, `Effect/`, or `Banc/` file is used when `Tex/` has no file with that stem.
3. The actor pack `Pack/Actor/<Gyaml>.pack.zs` for the model being opened, if it contains a `.bntx` member with that stem.
4. Shared packs that sit directly in `Pack/`: `ResidentCommon`, then `Bootup`, then the other packs. `ZsDic` is not a texture archive.

A banc is a placement BYML. It does not contain textures. Step 2 still finds a `.bntx.zs` that was stored under `Banc/`.

`_a0`, then `_a1` and `_a2`, are the albedo slots. A normal, mask, roughness, or bake bound there is skipped. When that list is empty, a bound texture whose name is albedo, or whose slot name says albedo, diffuse, or base colour, is still tried. A sampler name that is not in that table and is not a known non-color slot (`_n0`, `s0`, `_b0`, and the rest) is still the colour: `content.model` does not publish slot names, and a character texture is often `Mt_Skin` with no `_Alb` suffix. `bake0`, `bake1`, `_b*`, and a texture named `CmnTex_Bake*` are not that fallback. They are lightmap placeholders. Runtime `tc` / `ta` and the names `MaterialAlb` / `MaterialCmb` are not that fallback either. Which layer of them a material takes is one of its numbers, not in its name (**Ground pictures on models**). Known non-color slots are not a fallback either. A BC4 image (`0x1D**`) is one channel and a BC5 image (`0x1E**`, including `0x1E01`) is two channels. Neither is an albedo or a blend layer, and a normal slot (`_n*`) is not one either. JPEG and PNG fallbacks of an ASTC albedo stay colour.

Sampler matches use the exact name the winning slot bound. Fallbacks use a matching `_Alb` or `_Albedo` stem when the exact binding is unavailable.

A character shape can store vertex colours and still name an albedo. The colours are a tint. They are a rock mask only on the material whose texture name is the rock. `Model/Npc_Goron_GOU_Biggoron.Npc_Goron_GOU_Biggoron.bfres.zs` has six materials: `Mt_Hair` (it also stores vertex colours), `Mt_Skin`, `Mt_Eye_Inner`, `Mt_Face`, `Mt_Rock`, and `Mt_Teeth`. Each one names its own texture. There is no retail bfres in this workspace, so those names are the ones the inspector showed, not a dump of the file's texture strings. The skin file `CmnTex_Chara_Mt_Skin_Npc_Goron_GON_001_Alb` and the rock file `CmnTex_Chara_Mt_Rock_Npc_Goron_GON_001_Alb` are different images. This checkout has no romfs, so neither file was decoded to PNG here. A reference of the character shows a smooth yellow body, with grey rock only on the back and shoulder.

Longshot's `content.model` does not list sampler slots, mask channels, or tint uniforms. `has()` includes `content.model` and does not include `gfx.textures`. What the host does publish, in `host/bfres_edit.h` and `tex_array` in `host/bfres_edit.c` on `editor-mod`, is that a version-10 FMAT names its textures with the string-pointer array at `+0x20` and the count in the byte at `+0xA2`. `docs/modding/assets.md` says those strings are the files under `Tex/` (`Mt_Body_Animal_Cucco_Alb`, and `CmnTex_...` for a shared one). Forge used to read the texture count from `+0xA3` and the sampler count from `+0xA2`. When `+0xA3` was a short count, the only name kept was the first pointer. On the eye that first pointer is the normal, so the albedo never entered the bind list. A sampler outside the `_a0` table, with a texture name that does not end in `_Alb`, was then dropped as well. The string pool still held every Goron albedo, and a token from the model name (`goron`) matched all of them, so the first file in that pool was applied to every material.

When the shape index misses, Forge still uses the materials in the file. One material is that material. Several materials match only a shape whose name shares a token with the material. A missed index used to give every unmatched shape the first material whose image loaded. If the sampler list has no albedo, names are taken from shader-option strings, the shader-assign map, and `_Alb` strings in the file, and a name has to share a token with that material when the file has more than one material. Shader parameters that decode as floats or a texture SRT are not texture names. A float param whose name is a const colour, albedo colour, or base colour is a tint, and version 10 stores that on the material.

**Hair without a picture** (2026-12-24). Hair materials have `ns_expression_evaluate_graph` `2979515529` (135 materials) and two colours, `ns_param_color0` and `ns_param_color1`. Link's as a child names `Player_Child_Hairs_Alb`, which is nowhere in the dump; only its masks are. Forge then draws it in the colour between the two. How the game mixes them is not known.

**Tints** (read on the dump, 2026-12-22). Many pictures are pale because the material colours them: `CmnTex_Map_CityPartsRoofA_Alb`, a light grey slate, is on the red, brown, blue, and black roofs of Hyrule Castle Town. In a version-10 FMAT, `+0x10` points to the shader block. Its first pointer is a layout, with the parameter list at `+0x20` (24-byte entries: a name hash at `+0x08`, the value's offset at `+0x10` and type at `+0x12`, 15 being four floats), the dictionary of option names at `+0x40`, and the parameter count at `+0x4A`. The shader block's `+0x30` points to the option values as strings, `+0x38` to the 16-bit index of the option each value is for, and `+0x48` holds the count of values. The on/off options come first in that count, `+0x46` holds how many, and they are bits at `+0x28`. A material that sets every option of its layout has no index list (`+0x38` is 0): its values are in the order of the names. Of the 17,426 materials in the `Land_` models, more than 2,100 are like that, and Forge read none of their options until 2026-12-22, so the fountain and the dome of Hyrule Castle Town as seen from Hyrule Field were white. FMAT `+0x58` points to the parameter values. Names are 64-bit hashes; `Shader/ExternalBinaryString.bfres` has the hashes and the names in the same order. The hash itself was not identified.

A material's colour is a small formula. `ns_albedo_select` 200 takes the result of operation 0, and `ns_expression_evaluate_graph` says which formula that is. These were first worked out from what their materials hold, then all seven were confirmed in the game's compiled shaders (see **Model shaders** below):

- `4056943199`: `_a0` times the vertex colour `_c0` (`ns_operation0_operand_b` 300). All 407 landscape shapes with it have a `_c0`, and none of the other graphs sets that operand to 300. `_c0` is linear. Some are stored above 1 (up to 5.36), and the pixel shaders hold them to 0 to 1 as they read them.
- `4260383445`: `_a0` and `_a1` blended, with `ns_param_color1` multiplying `_a0` and `ns_param_color0` multiplying `_a1`. On the mossy roofs the first is a dark red (0.39, 0.14, 0.09) and the second a green (0.37, 0.71, 0.37). Here `_c0` is a mask and not a tint.
- `1967602002`, `2819834584`, `2930859018`, and `241563724`: two pictures again, some with a noise picture (`_gn0`) and colours for dirt and edges after the first two. `ns_param_color0` and `ns_param_color1` go with the same pictures as above: on the shared slate `color1` is a roof colour in every material (one repeats 0.39, 0.14, 0.09), on `CmnTex_Map_CityPartsWoodA_White_Alb` a wood colour, while `color0` is greenish where `_a1` is moss and tan where it is a broken edge.
- `3861358452`: `_a0` times `_c0` where `_gn0` is white, as on the painted shutters (`CmnTex_Map_CityParts_PropsA_White_Alb`). Its mask is black on hinges and worn edges.
- `3024184722`: `_a1` over `_a0` by the alpha of `_a1`, with no tint. Only the big owl (`Npc_U_Kaepora`) has it, for feathers and fur: `_a0` is the pale, cut-out tuft and `_a1` the pattern of the whole body. `_a1` is looked up with the second UVs, `_u1` (`ns_texcoord1_mapping` 1). His cut-out comes from the alpha of `_a0` alone.
- `1399555324`: `_a1` over `_a0` by the alpha of `_c0`, with no tint and `_a1` on `_u1` again. In 85 landscape and object models of 5,908: sand on the ledges of Zora's River, the houses and cliffs of Kokiri Forest, the ranch. Drawn without `_a1`, those ledges were streaked, because `_a0` is stretched where `_a1` hides it.

The shaders multiply the sampled picture by the colours as they are, so both are linear. Forge's Godot project draws all of these the ground's `1953008850`, and the blends with ground pictures below with a shader of its own that does the same math (`MaterialMix`, `LayeredShaderText`). The viewer only tints the base picture. Other graphs keep their pictures as they are.

**Ground pictures on models** (read on the dump and in the compiled shaders, 2026-12-22). 427 materials in `Model/` have the ground's array `Tex/MaterialAlb` as a picture, 8 of them the ground itself (`TeraTerrain`): the steps, floors, and gates of Dodongo's Cavern, the tops of walls, sandbags. `ns_texture0_sampler` is what the first picture is, `_a0` when it is 0 and the array when it is 100. `ns_texture4_sampler` says the same of the picture that is blended over it. The layers are whole-number parameters (type 4), `ns_param_texture0_array_index` and `ns_param_texture4_array_index`, counted from 0. The number in a name such as `Mt_TerraMaterial_037` is mostly one more than the layer (36), but not always: `_014` has layer 14 and `_029` layer 6. Each layer holds a height in alpha.

- No graph (87 materials): the layer as it is.
- `4056943199` (3): the layer times `_c0`.
- `176268057` (104): two layers, blended with the formula of `4260383445`. The heights are the alphas of the two layers.
- `1308668942` (224): a picture of the material's own, `_a1`, over a layer. Its height is the blue of `_rah1` and the layer's the alpha.

25 of the last kind put one of the two pictures on coordinates with mapping 100, as `TeraTerrain` does for both, which is not worked out. Forge draws only their own picture. Five see-through materials keep a flat colour, because the alpha there is a height and where they are see-through is not worked out. The layer goes by the name `MaterialAlb#36` in Forge (`GroundPictures`).

**Metal** (read on the dump, 2026-12-22). `ns_metalness_select` and `ns_roughness_select` say where a material's metalness and roughness come from. One digit is a picture of the material: of 560 with `ns_enable_metalness` in the models of Hyrule Castle Town and some others, 428 take the metalness from `_mt0` that way (`..._Mtl`, BC4), and 482 the roughness from `_rgh0` (`..._Rgh`). Numbers from 100 are formulas and constants, not worked out. The base picture of bare metal is nearly white: `CmnTex_Map_CityPartsMetal_A_Alb`, on the chimney tops of Hyrule Castle Town, is about 0.83 grey. Many materials of wood or cloth carry a metalness picture that is black. Forge reads the two pictures (`MaterialMetal`) and leaves them out where there is no metal.

**Model shaders** (read on the dump, 2026-12-22). `Shader/Model.Product.110.product.Nin_Ounce_NVN2.bfsha.zs` is an `FSHA` file, version 9.1.1, with two shading models. Nothing in Forge reads it. For the first, `model`, with absolute offsets:

- `0x2B8`: 243 static options of 40 bytes, names in the dictionary at `0xDE99D0`. An option has the dictionary of its choices at `+0x08`, the default choice at `+0x1A` (16 bits), a mask at `+0x20`, and the key word and shift at `+0x24` and `+0x25`. Five dynamic options follow at `0x28B0` in the same form.
- `0x1714C8`: 23,346 keys of 22 32-bit words, one for each program. `(word & mask) >> shift` is the choice. A material's options, with defaults for those it leaves out, pick its program. Each of the materials looked at had one best match, differing only in the alpha test, the display face, and the skinning weight that the material does not give.
- `0x4848`: programs of 64 bytes. `+0x00` points to the sampler slots (vertex and pixel, 32 bits each), `+0x10` to the uniform block slots, and `+0x20` to the variation in the `BNSH` at `0xF7D000`, whose offsets are from its own start.
- `0x3DB8`: the members of `gsys_material`, 16 bytes each, names at `0xDEBDB8`. The value at `+0x0C`, less one, is the offset in the block: `ns_param_color0` to `color5` are at `0x80` to `0xD0`.
- Code is NVIDIA machine code of 16 bytes an instruction, after a header of 0x80 bytes. In pixel code, a picture's handle is `8 + 2 * slot`, the slots being in the order of the material's own samplers, and `gsys_material` is constant buffer 5.

What the pixel shaders do, before wetness and light, where `overlay(base, x)` is `2 * base * x` for a base under 0.5 and `1 - 2 * (1 - base) * (1 - x)` above:

- The blend of two pictures is `mix(_a1 * color0, _a0 * color1, t)`. With `h0` and `h1` the blue of `_rah0` and `_rah1` (or `_rmh0` and `_rmh1`), or the alpha of a ground picture, `h = scalar0 + (h1 - 0.5) * scalar2 + (_c0.r - 0.5) * scalar3` and `w = clamp(scalar1, 0.01, 1)`, `t` is `clamp((h0 - h) / w, 0, 1)`. In `241563724` `h0` is 0.5.
- `1967602002`, `2819834584`, and `2930859018` then overlay a dirt colour. It starts as `mix(color2, color3, n)` and is drawn towards 0.5, which changes nothing, by `ns_param_vector0` red and by `_c0` green. `n` is the red of `_gn0`, stretched from `x..y` to `z..w` and held there: by `color4` in `1967602002`, by `ns_param_vector1` in `2930859018`, and not at all in `2819834584`. In `2930859018`, with `s = _c0.b * 2 - 1`, the dirt then goes to `mix(0.5, color4, n)` by `s` above 0, and to `mix(color5, 0.5, n)` by `-s` below.
- `3861358452` is `mix(_a0, _a0 * _c0, _gn0)`.
- `2486371964` is `overlay(_a0, dirt)` with no tint, the noise stretched by `color4`. A material with no graph, operand 300, and `ns_overwrite_surface_graph` `1408049530` (`CmnTex_Map_CityPartsPlasterB`) is `overlay(_a0 * _c0, dirt)`, with the green of the second vertex colour `_c1` for the dirt's strength. Forge draws it without the dirt.
- `1953008850`, on the ground, blends `_a0 * color1` and `_a1 * color0`, then darkens patches. With `H = max(h0, h)`, `w = clamp(vector0.y, 0.01, 1)`, and `a = vector0.x + (_c1.r - 0.5) * vector0.z`, it multiplies by `mix(color2, 1, clamp((H - a - max(0, vector1.x)) / w, 0, 1))` and by `mix(color3, 1, clamp((H - a) / w, 0, 1))`.
- `184473173` has no tint: its picture is used as it is.
- A shape's constant (`0xF0` of buffer 4) also scales some of these. It was taken as 1, which leaves them as written here.

`_a0`, `_n0`, and `_rah0` are looked up at `ns_tex_mtx0` times the first UVs, `_a1` and `_rah1` at `ns_tex_mtx1`, and `_gn0` at `ns_tex_mtx2` (in `3861358452` at `ns_tex_mtx0`). `ns_texcoord0_mapping` to `2` choose the UVs, 0 being the first set. A few materials choose others, and Forge leaves out the layer that needs them. An `ns_tex_mtx` is parameter type 30: a mode (0 in all that were read), then five floats for scale u and v, rotation, and shift u and v. Most are the identity. Forge puts the others together the way Maya does, which is not confirmed.

The slots of the vertex colour were matched by what the formulas do with them, not read from the vertex shader. No result was compared with the running game.

Rock materials can combine albedo with a constant color or vertex color. A varying `_c0` alpha may be the mask. A low-variation vertex color can instead be ambient occlusion. A second albedo can represent moss.

`CmnTex_Chara_Mt_Skin_Npc_Goron_GON_001_Alb` is already a yellow-tan albedo (mean RGB about 164, 119, 52). `CmnTex_Chara_Mt_Rock_Npc_Goron_GON_001_Alb` is grey-brown (about 84, 74, 59). Every slot colour on that model is white, so no tint is applied. The flat geometry file (`?flat=1`) used to keep two materials: hair stayed separate because it is double-sided, and Body, Face, Eyes, Rock, and Teeth collapsed onto one material because they share a white colour and have no image. The writer deduped by image, colour, and sidedness. The page then wrote each texture onto that shared material, and the last write (the rock) painted the whole body. A flat mesh now keeps one glTF material per shape key (`Body_low:5`, `RockSmall_Body:4`). A mesh that already carries an image still shares a material with the same pixels. The page also clones a material object when one object is shared by two shape keys, so an older cached glb cannot paint them all with the last image. The geometry cache prefix is `models-67`.

Longshot `docs/modding/assets.md` says the names the materials give (`Mt_Body_Animal_Cucco_Alb`, and `CmnTex_...` for a shared texture) are the files under `Tex/`, with `_Alb` for colour. It does not describe a `.Tex.bfres` companion. Retail actors still share a texture archive. Forge also opens `Model/<prefix>.Tex.bfres` (and `_Tex`) and `Pack/Actor/<prefix>.pack.zs` for a prefix of the model project. `Npc_Goron_GOU_Biggoron` therefore searches `Model/Npc_Goron_GOU.Tex.bfres.zs` and `Pack/Actor/Npc_Goron_GOU.pack.zs`. The actor gyaml `Npc_Goron_Biggoron_Adult` does not contain that project, so the texture request has to be given the model path. Images in the companion bfres are used under the name the material stored. A loose `Tex/<name>.bntx.zs` still wins when it exists. `CmnTex_...` is that same name, not a different root.

Companion `.Tex.bfres` files are searched as texture archives. A failed texture search and an unbound material are distinct cases.

These stay a flat colour on purpose: a terrain proxy (no textures and no UVs), a shape that has vertex colours and no texture name anywhere, a runtime `tc` / `ta` material, a material whose samplers are only normals or masks, a magenta placeholder, a block format that is not a colour, a name that is in none of the places above, and a rejected water albedo, which stays the faint translucent sheet rather than a generated ripple.

Use `_a0`, then `_a1` or `_a2` for color. Untextured visible water sheets use the shared Godot water material.

**Cubemap models** (read on the dump, 2026-12-22): Hyrule Field, Kakariko, Kokiri Forest, Lost Woods and the child Market each place one `Land_<map>_CubemapModel_A_01` near the origin. It is one mesh (`Cubemap_Model.*.bfres`; Hyrule Field's is 18,258 triangles, painted from `Land_Cubemap_Alb`) that repeats the whole map crudely, with blobs for tree crowns, and has no collision. By its name it is what the game's reflection pictures are taken of; that it is not drawn in play is inferred, not checked. Forge does not draw it, nor `Mt_CubemapOnly` shapes. The broadleaf trees under its blobs (`Land_Tree_GenericBroadleaf_A_*`) have only trunk and branches in their models: their leaves come from the [foliage files](#foliage).

**Wheat cards** (read on the dump, 2026-12-22): the child and adult Hyrule Field static bancs place 40 `Land_HrlField_FarWheat` between them, each one curved, one-sided, see-through card of 18 vertices, about 19 m long and 2.7 m tall. The wheat itself is foliage (see "Foliage"), and all 20 cards of the child map have some within 10 m. That the card is only a backing for it, for the far view, is inferred. From near it is a dark streak on the grass, seen from one side only, so Forge leaves it out of a map. An export does not remove it from the game. Most other `Far` actors are real scenery (mountains, the castle, cliffs) and are drawn.

Black boards, dark planes, shadow boards, and black fades are helper meshes, not the tree's albedo. The names in the Lake Hyrule retest are `BlackBoard` / `Mt_BlackBorad_Room` (the file spells it Borad), `pPlane1` / `Mt_DarkPlane`, `ShadowBoard` / `Mt_ShadowBoard`, and `VFX_BlackFade` / `Mt_Etc_LakeHrl_VFXBlackFade`. Longshot's `has()` list still has `content.model` and does not name these materials, a blend equation, or a multiply slot. The render-state strings this file already reads are index 10 (cull), index 11 (opaque / mask / translucent / custom), and index 15 (alpha test). No other slot has been identified as the blend equation, so these planes are not given a guessed multiply. They stay in the glTF (`extras.helper` is `fade`, `board`, `dark`, or `shadow`) and the view hides them until **Helpers** is on. The old omit looked for `fadeblack`. That is not a substring of `BlackFade`, so the planes were drawn. They have no `TEXCOORD`, the batch drops the map, and the flat material is an opaque sheet. That sheet is the black blotch over the tree and the ground next to it. `Land_LakeHrl_Tree_A_01` is not in this checkout, so its albedo was not opened. The slot rule is unchanged.

A two-layer material (`_a1` over `_a0`, masked by `_c0`) is not drawn by the albedo colour node. The editor loads `?flat=1`, which has no texels. That file used to write `extras.blend` and `COLOR_0` only when the overlay image was packed into the same glb. On the flat path the image is absent, so the mask and the blend extras were dropped. The texture manifest still named the overlay, and the page stored it on `blendMap`, but `attachBlend` requires `userData.blend` and the vertex mask. Neither was on the mesh. `attachAlbedo` then sampled `material.map` alone. The flat file now keeps `extras.blend` and `COLOR_0` without the overlay image. The manifest still brings both images. The albedo colour node does not replace a material that has a blend plan.

On `Land_LakeHrl_Island_E_05`, a white surface with black blotches was traced to `CmnTex_BakeDefault` bound as `bake0`. It is BC5 UNORM (`0x1E01`) and is a bake lightmap. The cliff uses `_a0` with `UmeCliff_B_Near_Alb`. Treat bake samplers separately from color.

BC7 colour space follows the NVN channel nibble, the same rule already used for BC1 (`0x1A01` UNORM, `0x1A06` sRGB) and ASTC (`xx01` / `xx06`). `0x2001` is BC7 UNORM and is written as vkFormat 145. `0x2006` is BC7 sRGB and is written as vkFormat 146. The block bits are the same either way. three picks `bc7-rgba-unorm` or `bc7-rgba-unorm-srgb` from the texture colour space, not from the vkFormat alone. Albedo used to force sRGB for every BC7 file, so a UNORM block was sRGB-decoded: a stored 0.5 becomes about 0.21 linear, midtones crush toward black, and a texel that is already 1 stays white. A 146 file is sampled as sRGB. A 145 file is sampled as linear. JPEG and PNG fallbacks stay sRGB. Normal and ORM maps stay linear.

## FSHP flag 0x10

Public Switch 1 notes give FSHP `+0x04` two bits that matter here: `0x02` means the shape has a vertex buffer. Kokiri and Deku files also set `0x10`, so the flags word is `0x12` (`Obj_Kokiri_Door_A_*`, `Fence_A_03`, `RoofFence_A_01`, `StoneGate_A_01`, `Stone_A_06`, `Land_Deku_CaveProp_A_*`, `ProceduralIvy_*`, `House_Outside_C_00`, and the rest of that set: 69 of 526 models in those two areas). On those shapes the FVTX pointer lands in zeroed memory and the mesh-count byte is 0. Bytes after the GPU buffer base (`0x7000` on the files that were inspected) include the u32s `0x40` and `0x7c`, which is the sort of header a meshlet or mesh-codec block would have.

The [ResMeshlet header](https://epd.zeldamods.org/wiki/Bfres#ResMeshlet) points to the GPU buffer. Forge uses the layout documented by [NUP Explorer](https://github.com/lunixxx37/NupExplorer) to read the packed vertices and triangle indices, together with normals, UV sets, and the first vertex colour. Rigid single-buffer BFRES 10.4 shapes supply authored geometry for the near and far LODs. Unsupported shapes still use their bounding record, and `model-debug` reports the reason. `.bfres.mc` is a separate stream (`MCPK` / `FMSH`). The TerrainArc heightmap below handles the field.

## A logic module written from nothing

Worked out on 2026-12-24 from the dump's `Logic/*.logic.module.ainb` files. `LogicModuleWriter` rebuilt the game's `GoronCity_Child_Prefab_7ebf` (a flag that asks for an event) with the same 1,600 bytes, but for the three nodes' random IDs and the file's hash at +0x48C, whose source is not known; the writer fills in the MurmurHash3 of the module's name. Longshot 1759's own strict AINB reader takes a module Forge wrote and writes it back unchanged. **In the game** (owner, 2026-12-24, nightly-1759): in a group added to `KokiriForest_Child_Static`, it started its event each time the flag went on. It writes nodes with plain inputs only: no blackboard, commands or attachments.

- A map's `AiGroups` entry names a module as `Logic/Module/<name without its last _xxxx>/<name>.logic.module.ain`; the file is `Logic/<name>.logic.module.ainb`, not compressed. `References` ties a node's `InstanceName` to a placement by `Id`.
- **A flag that asks for an event** is two nodes: `HoldGameDataGetBoolSimple` (inputs `GameDataArrayIndex` -1 and `GameDataNameBool`; output `Bool`) feeds `EventRequestTrigger` of `ActorLogicEventRequestActor`, whose `InstanceName` is the placed `EventRequestActor`. That placement's `Dynamic/RequestEventName` is the event's row.
- Layout: a 0x74-byte header, node records of 0x3C bytes, a 0x38-byte blackboard header (empty), a body for each node (0xA4 bytes and its links), then the constants, inputs and outputs by type (int, bool, float, text, vector, pointer), the nodes to ask first, the small tables, and the texts.

### The talk step that takes any speaker

`EventTalkWithSpeakerName` of `GameSystemActor` opens the game's text box without a character being there. `SpeakerActor` is an actor's name, and the game's names of people are the labels `<actor>_Name` of `ActorMsg/Npc` (inferred to be what is shown; in the owner's run a made-up actor with such a label added got no name in the box) and `MessageId` is `<message file>:<label>`. The game uses it once, in the flow `Npc_Hylia_MN_0XX_Default_GoBackHome`. `GameSystemActor` also has `EventWait` (`Frames`, `IsWaitEnd`), and `GameDataActor` has `EventTriggerSetGameDataBool` and `EventTriggerSetGameDataInt` (`GameDataName`, `Value`, `Index` -1). **In the game** (owner, 2026-12-24, nightly-1759): the box opened with a mod's own text, the event waited for the button, and the count flag reached the script; the check before the flow's first step skipped its `InitTalk` without harm seen.

## Cutscene cameras (`CameraAnimation/*.camera.bfres.zs`)

Counted in one dump of the game (2026-12-24; its files say `Product.110`). Forge does not read these files; this is what was seen on the way.

- 236 files with about 1,290 camera shots; 261 event files hold timelines. A timeline plays a shot with `EventMoveCameraAnimationInstructions` (967 uses).
- The file is a BFRES whose scene animation (`FSCN`) holds camera animations (`FCAM`, version word 0x500), one for each shot.
- In an `FCAM`, the last frame's number is at +0x30. The base values are floats, behind the pointer at +0x18: near, far, the picture's shape, angle of view (radians), position (x, y, z), direction (x, y, z), twist. Curves change them over the frames.
- Shots are 290 frames long at the median, 2,719 at most. In `Dm_Awake_Fire` each of the 14 shots has as many frames as its clip on the timeline.
- **Not worked out:** frames per second, and whether the direction is angles or a point to look at.

## Foliage

Read on the 1.1.1 dump on 2026-12-22 (checked against the files, not in the game). Longshot's docs and mod API have nothing on it. No model holds a tree's leaves: a map's placement file puts **branches** at its crowns, a branch grows twigs that hold **leaf clumps**, and a clump grows stalks that hold **leaves**. Everything is little-endian, and the `.flnt` files are zstd with dictionary 1.

**Placement.** `Foliage/Placement/Scene/<map>/<banc>.<kind>.flnt.zs`, with `<banc>` such as `HyruleField_Child`. `LowTree` holds tree branches, hanging branches and bushes (all name a `ResShootBranch`). `Ornament` holds single plants in the same layout, naming a `ResShootLeaf` instead, with no leaf clumps: in all 37 files the kinds are in range and the axes are unit vectors at right angles. Forge reads both. `Moss`, `Stone`, `Turf`, `Forest`, `Undergrowth4` and `Undergrowth8` have another header and a different naming (`<banc>.<terrain>.<kind>`), and were not worked out.

| Offset | `LowTree` |
| --- | --- |
| `+0x00` | u32 number of kinds, u32 number of clumps, u32 2, u32 0 |
| `+0x10` | u32 number of shade bytes, u32 number of leaf clumps over every branch, two u32 0 |
| `+0x20` | the kinds, 0x100 bytes each: u8 length, then a path such as `Work/Foliage/ResShootBranch/<name>.game__foliage__ResShootBranch.gyml` |
| then | the clumps, 0x40 bytes each |
| then | u32 for each clump: its first leaf clump. u32 for each leaf clump: its first shade byte. Then the shade bytes |

A clump is in world space and names no tree or actor; it is only where the tree is, so moving a tree's actor does not move its leaves.

| Offset | Clump |
| --- | --- |
| `+0x00` | f32 x, y, z, and f32 scale (0.6 to 1.2 in Hyrule Field) |
| `+0x10` | f32 X axis, a unit vector, then four bytes not worked out |
| `+0x20` | f32 Y axis, a unit vector at a right angle to X, then a u32 not worked out (it looks like a bit mask) |
| `+0x30` | u16 kind. The six bytes after it look random (inferred: a seed). Then 8 zero bytes |

The third axis is X × Y. This is inferred from `Land_Tree_GenericBroadleafBranch_A_02`, whose clump leans to its own +Z: of 806 placed near broadleaf trunks, that axis points away from the trunk (mean cosine 0.43), and the X axis has no lean (0.02).

There is one shade byte per leaf (inferred to be baked light or occlusion). Counting the leaves the files below grow gives exactly the number of shade bytes in all 35 files (Hyrule Field (Child) 814,546; Kokiri Forest 851,894), which confirms the nesting. Forge does not use the shade.

**Parameters.** `ResShootBranch/*.bgyml` and `ResShootLeaf/*.bgyml` are BYML; one may have a `$parent`. `ResNodeTree` names the shoot tree, by stem, in `NodeTreeShootBranch` or `NodeTreeShootLeaf`. A branch's `ShootLeafList` names its leaf clump (one entry in all 75), `BoneTexName` its bark and `LeafTexName` its leaf.

**Shoot trees.** `NodeTree*/<name>.foliage.flnt.zs`, always 0x490 bytes. All 146 in the dump read.

| Offset | Value |
| --- | --- |
| `+0x00` | u8 twigs, u8 leaves (or leaf clumps, in a branch's), u8 flowers, u8 1. At most 32 of each |
| `+0x04` | f32 length of the longest twig, f32 size of the largest leaf, f32 size of the largest flower |
| `+0x10` | 32 twigs of 12 bytes |
| `+0x190` | 32 leaves of 12 bytes |
| `+0x310` | 32 flowers of 12 bytes, laid out as leaves |

A twig is a u32, then u8 x, y, z of its direction (127 is 0, 254 is 1), a u8 length (255 is the longest), a u8 not worked out (it grows toward the tip), a u8 that is 1 for a twig nothing grows from, and a u16 0. The u32 has a bit for each twig below it, so the highest bit set is its parent, and the twig starts at its parent's end. A root instead has 0x80 in the top byte, and where it starts in the lower three (x lowest, 127 is 0; in the same units as a length of 1).

A leaf is a u8 twig (255 for an unused slot, which grows nothing: ten in the branch `Land_HrlCastle_Plant_D_01`), a u8 that is 255 for the twig's end (0 throughout that same file, inferred to be its start), a u16 0, u8 x, y, z of its direction, a u8 size (255 is the largest), u8 x, y, z of its normal, and a u8 0.

**Scale.** A stalk's length is times `BoneLengthScale` × `RootSizeScale`, and a leaf's times `LeafSizeScale` × `RootSizeScale`. In a branch, twigs are times `BoneLengthScale` × `RootSizeScale`, and a leaf clump, with its Y along the direction and its Z along the normal, is times its size × `SizeScale` × `RootSizeScale`. This is inferred from the game's own figures: over the leaf clumps in `ImpostorInfo/LowTreeShootLeaf.flnt.zs`, leaving out the long drooping grasses, the box measures 1.02 and 1.01 of the built one across and up (median, with about 10% spread). For branches the medians are 1.00 and 0.98, with more spread (about 33% and 20%), and the radius in `ResShapeParamExtra_ShootBranch` is 1.05 of the built one. A missing scale is taken as 1.

What is left over is mostly `BoneBendScale`: a negative one lifts a branch's outer twigs and a positive one lets them droop. A plain tilt by it closed little of the gap, so the rule is not known and Forge does not bend twigs. The centre of a clump is out by about 0.3 of its radius (median).

**Textures.** `ResTexArray/ShootLeaf` has a `TexList` of 88 names, in the order of the 88 layers of `Tex/Foliage_ShootLeaf_Alb` (BC3 sRGB, 128 × 128; checked by looking at five). A leaf stands upright in its layer with its stem at the bottom. `LeafAspect` is 0.5 for most tree leaves, whose picture is square, so half the card's width is taken as `LeafAspect` × its length (inferred). `ResTexName` has a trimming polygon, and `LeafModColor` and `LeafWitherColor` tints; neither is used.

**Checked on the dump:** all 35 `LowTree` files read, with 383 kinds and 47,676 clumps and none left out. In Hyrule Field, each of the 39 (Child) and 38 (Adult) `Land_Tree_GenericBroadleaf_A_*` trees has 16 to 47 clumps within 5 m of its trunk and 3 to 10 m above its foot. In a generated Hyrule Field, leaves sit around the branches the right way up; this was compared with the trunk models, not with the game.

**Plants and flowers.** An `Ornament` plant is one leaf clump that stands on its own, so Forge also draws its stalks (`BoneTexName`, `BoneWidthScale`). A twig thins to `BoneThinningRate` of its width: Forge starts at `BoneThinningLen` along the shoot, in the shoot tree's own lengths, and ends `BoneThinningRange` further on, a missing value being 1. Where it starts and its unit are inferred. The violets (`Land_Kokiri_Plant_D_01`) show that it matters: a width of 0.2, 18 cm at their scale, with a rate of 0.05, a length of 0.1 and a range of 0.1. Its `Flower` names a `ResFlower`: a picture among the 42 layers of `Tex/Foliage_Flower_Alb` (BC3 sRGB, 256 × 256, in the order of `ResTexArray/Flower`), `FlowerWidth`, `FlowerHeight`, `RootOfsX` and `RootOfsY`, all times the flower's size × `FlowerScale` × `RootSizeScale`. A missing width or height is taken as 1. There are two shapes:

- `ShapeType` 0x6D6DEE79 is the MurmurHash3 of `Long`, on 8 of the 41 files: wheat, foxtail and other spikes, whose picture is seen from the side. Forge stands it along the flower's direction on two crossed cards.
- No `ShapeType`: an open flower whose picture is seen from the front. Forge makes it a shallow cup that looks along the direction. That it looks that way and not along its normal is inferred from the small heights and from the shoot trees: single flowers such as `Land_HrlCity_Plant_A_01` have a direction straight up and a normal that points sideways, and the normals of `Land_Kokiri_Plant_E_01` point down on average (Y -0.23, direction 0.79).

Checked against `ImpostorInfo/OrnamentShootLeaf` (2026-12-22): the wheat with its ears is 1.35 m tall both as built and in the file, and over the kinds with a figure the height ratio is mostly 0.9 to 1.1. Low creeping plants differ more (up to 1.8), and widths do not agree as well: Forge's wheat is twice as wide as the file says. Bending is not applied. All 37 files read with nothing left out. The look was not compared with the game.

**Wheat.** Hyrule Field's wheat is the `Ornament` kind `Land_Hyrule_Plant_A_03`: 1,955 plants at scale 1 in each age, from x -88 to 29 and z 86 to 201. Its stalk is `Foliage_Plant_Hyrule_WheatStem_A` and its ear `Foliage_Flower_Hyrule_Wheat_A_01`. Its leaves use a green picture, and the file has tints for them (`LeafModColor`) that Forge does not use, so they may be greener than in the game. `IsWheatField` is set in both its files, and its effect is not known.

## TerrainArc

The ground under a scene is not `Model/<Area>_01`. That bfres is a stand-in. The heightmap is named by the scene’s game banc param and stored under `TerrainArc/`.

`Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml` (or the `.zs` file) has `TerrainSceneName` and `TerrainScenePosition` (`X`, `Y`, `Z`). `<Level>` is the banc filename with `.bcett.byml.zs` and a trailing `_Static` or `_Dynamic` removed, then the area folder name. `$parent` is followed: a leading `?` and `Work/` are stripped, `.gyml` becomes `.bgyml`, and `.zs` is tried. The parent fills fields the child does not set. At most eight parents.

**Terrains that actors bring** (read on the dump, 2026-12-22). 17 more terrains are actors, placed in a banc like a prop: `ZoraDomain_Child_02`, `DodongoCavern_02` and `_03`, `FireTemple_1st` and `_2nd`, `InsideTheDekuTree_01` to `_05`, `GoronCity_02`, `DeathMountainTrail_02`, `Graveyard_02` and `_03`, `GerudoValley_2nd`, `SpiritTemple_2nd`, and `KakarikoVillage_02`. The tiles are in `TerrainArc/<actor>/`, but there is no `.tscb` beside that folder: it is in `Pack/Actor/<actor>.pack.zs`, as `TerrainArc/<actor>.tscb` and again as `Terrain/<actor>.tscb`. The actor's `Translate` is the terrain's position; none is turned or scaled. They are the upper floors of some dungeons and the river bed of Zora's Domain, whose own scene `ZoraDomain_Child_01` is an empty stand-in. Forge draws them as part of the map's one terrain.

**Heights of exactly 0** (measured 2026-12-22) are the lowest ground a terrain can have, and also the filler where a tile has none. The river bed of Zora's Domain is at 0 for much of the lower pool, without the opening bit. In other terrains whole surroundings are 0: drawn, the upper floors of the Fire Temple and Goron City would hang over the lower ones as one sheet. Nothing found in the files tells the two apart. Forge draws a 0 only within 8 m (along x and z) of ground that is at most 2 m above it. That distance and height are Forge's choice, so a wide flat bed can still end too early. Kokiri Forest is the same with and without the rule.

`TerrainArc/<scene>.tscb` (plain, or `.tscb.zs`) is little-endian:

| Offset | Field |
| --- | --- |
| `+0x00` | `TSCB` |
| `+0x10` | float, metres per terrain unit |
| `+0x14` | float, world height of a 0..1 sample |
| `+0x38` | u32 tile count |
| `+0x78` | relative u32 to a table of relative u32s, one per tile |

A relative u32 is `field + value`. A tile starts with three floats: centre x, centre z, edge length, in terrain units. `+0x60` is a relative offset to a NUL-terminated tile name. The quadtree names every tile; only some have a file.

The [community TSCB notes](https://github.com/TotkMods/Research/blob/main/Formats/TerrainSceneBinary/Readme.md) describe version `0x70C`, including grass and water types. The 25 indexes checked in the installed OoT build use version `0x10D`. Its file-type count is at `+0x30` and its file-type offset table at `+0x70`. Type descriptors carry the type code, name, extension and an optional resource class. Each area has a resource count at `+0x20` and a table of relative u32 offsets at `+0x68`. Each referenced record starts with the type code and contains two raw height floats at `+0x20` and `+0x24`. Entries can vary by tile. A record declares metadata and does not prove a payload exists on disk or define how the game uses it.

The installed OoT indexes declare `hght` (`0x0000`), `norm` (`0x0100`), `mate` (`0x2000`), `bake_ao.extm` (`0x5100`), `bake_gi.extm` (`0x5200`), and `custom.extm` (`0x5300`). The survey found no water type in those indexes and no `.water.extm` payload under the installed `TerrainArc`. The viewport draws water from actor BFRES models. The meaning of the `custom.extm` payload is still open.

Terrain coverage can be checked against the finest available height tile and overlapping landscape meshes. A water sheet uses its actual triangles for footprint checks, so holes in the mesh stay dry.

`TerrainArc/<scene>/<name>.hght` starts with `TARB`. The u16 at file offset 10 is the header size. The bytes after that header are a zstd frame (dictionary id from the frame, usually the shared zs dictionary). Unpacked, offsets are relative the same way:

| Offset | Field |
| --- | --- |
| `+0x2C` | relative u32 to the height block |
| `+0x30` | u32 size of that block |

A few samples of `GoronCity_01` and `GoronCity_02` are far below everything, at -0.39 to -9.7 of the height scale; no other terrain goes under -0.125. Forge gives such a sample the height of the one before it. The height block is 260×260 float32 samples, row-major, row along z and column along x. The tile is samples 2 to 258, edge to edge; the two before and the one after are the ground of the tiles around it. A finite non-zero sample is ground. The retail range is about 0..0.18, but an exact 0 left after that copy is treated as uncovered (a hole), not a height at the terrain origin. Those leftover zeros showed up as worldY=0 under hills the game actually walks. Only a non-finite sample (NaN or infinity, including those uncovered zeros) is a hole. The header that is parsed has no hole bitmap, and an empty `.mate` texel is a missing material, not a hole. A tight 257×257 block, which no game file has, is read as the tile alone. Otherwise the block is the same block-linear layout as a texture: 4 bytes per sample, 16 GOBs per block, so block-height log2 4 (`surface_bytes` is 417792). The GOB order is the Switch 2's, as for textures: of the 2,655 tiles, 1,923 are smoother in it, 1 in the Tegra X1's and 731 are the same in both (measured 2026-12-22). Forge read the tiles in the Tegra order before. A remaining one-sample zero copies the height beside it. The value is 0..1 and the world position is `unit * scale + origin`. Y is up. Surface triangles are wound so the normal points up. The mesh is front-side, and the skirts stay.

**The border** (measured 2026-12-22). A tile's columns 256 to 259 equal columns 0 to 3 of the next tile of its size (all of the heights within 2 cm, 98.7% or more of the materials, over six scenes). Read with 2 as the first sample, a tile agrees with the one it is a quarter of to within a millimetre on average (Hyrule Field, Kakariko, Goron City, Zora's River, Kokiri Forest, Death Mountain Trail); with 0 as the first, by 0.08 to 0.78 m. In Hyrule Field the heights then lie 0.03 to 0.04 m from the baked collision ground. Forge read 257×257 from sample 0 until this date, so all ground and its materials lay two samples off: 1 m on a 125 m tile, 4 m on a 500 m one.

**Openings** (2026-12-22). The top bit (`0x80`) of either material index says that there is no ground from that sample to the next along x and z; the other seven bits are still the index, and `0xFF` is no ground and no material. Most have it on both. In Hyrule Field these squares are where the baked collision ground has no triangle: grottoes, the pits under bean leaves, the fairy fountain, the building at Lake Hylia's shore, and the doorway to Zora's Domain under its water. Of the 212 one-metre samples without collision ground, 179 are in an opening and the other 33 are at its rim. Of the 25 scenes with a `.tscb`, 19 have some, the most in Death Mountain Crater, Goron City, Zora's Fountain and Dodongo's Cavern. Forge cuts the ground there (`TerrainMesh.Build`): a drawn square that is partly open is split down to the samples' own size and takes their heights, because the heights inside an opening can be anything (in Goron City they are up to about 100 m below the floor beside it). A square beside an opening that falls more than ten times its width is left out for the same reason; that is Forge's choice, not something read from the game. A tile without materials takes the openings of the larger tile around it, and a larger tile is not drawn in a smaller one's opening. The bit is the game's data; that the game cuts at exactly these squares was not compared with the running game. `.custom.extm` is not a mask of the openings: its 257×257-looking surface at `0x42074` has the same values inside and outside them.

A second scene is loaded when it exists. The name comes from a GameBancParam string whose key contains `sub` or whose value ends in `_sub`, from the ASCII `<scene>_sub` convention, or from a `<name>_sub` string inside the main TSCB. `TerrainArc/<scene>_sub.tscb` is an overlay, not a finer replacement of the walkable floor. On Kokiri its heights sit about 13–24 m above the actors. Each scene is meshed on its own: the finest tile in that scene wins, and a sub quad does not drop a main cell. A different scale is fitted onto the main scene so the overlay lands in the same place. `.hght` is read from that scene’s own directory.

**How Forge draws the ground** (2026-12-22). A material repeats every 8 m, from above on flat ground and from the side on steep ground (triplanar), so a cliff has no streaks; the repeat and the change-over are Forge's choice. A pixel mixes the materials of its triangle's three corners by how near each is; how the game mixes between samples is not known. Normals come from the ground alone, one for each place, so tiles meet without a line; the skirts under a tile's edges are not counted. A project's Hyrule Field ground is built twice, coarse and then on the 1 m collision heights, and both use the project's numbers for `MaterialAlb` layers, not the game's. Until this date the second kept the game's numbers, so 87,341 of its 526,125 vertices, every one whose material was not 0, showed the wrong texture. A drawn cell is up to 64 samples wide, about 4 m on the small tiles of Zora's Fountain, whose samples are 0.24 m apart. A cliff aslant such cells comes out as a row of pointed cones, so a cell that leaves the tile's own heights by more than a quarter of its width is halved until it does not, or until its squares would be under 0.9 m. A finer cell keeps to the edges of a coarser one beside it, so there is no crack. Over the 28 maps measured, triangles went from 3.4 to 4.4 million; flat ground is as before.

**A tile can have heights and no materials.** 12 of the dump's terrain folders (7 of them with a `.tscb`, so read by Forge) have tiles with a `.hght` and no `.mate` (2026-12-22): 31 of `HyruleField_02`'s 216, 15 of `GerudoFortress`'s 52, 5 of `ZoraDomain_Child_01`'s 6, and most of the Fire Temple's, always counted by the plain `.mate` name. Forge paints such a tile, and any empty texel, from the smallest larger tile of the same scene around it that has a material there (`TerrainMesh.Painters`). After it, no drawn sample of Hyrule Field, Gerudo Fortress or Kakariko lacks a material; a few in the Fire Temple, Ice Cavern and Haunted Wasteland do, where every tile is empty. That the game does the same is not checked; before, those tiles were drawn in one flat colour.

The material grid is `TerrainArc/<scene>/<name>.mate` for a main tile and `TerrainArc/<scene>_sub/<name>.mate` for an overlay tile (same TARB and zstd wrapper). The other scene’s `.mate` is not a fallback. Unpacked, `+0x2C` is a relative offset to the image and `+0x30` is its size. Retail images are 835584 bytes: two block-linear surfaces of 260×260 four-byte texels, bordered like the heights, the same log2-4 layout as a heightmap (417792 bytes each). The second surface is often zeros. A texel is material A, material B, blend, extra. Of an index, the top bit marks an [opening](#terrainarc) and the other seven bits are the layer; 127 is none. An empty or invalid texel copies the nearest written neighbour before the mesh is built, so a boundary is not magenta and is not material 0. 0x7f in a blend byte is a halfway mix of the two albedos (a guess). A blend byte other than 0 or 0x7f is that byte divided by 255. The diagnostic layer is still material A unless that raw weight is 128 or more. A tight linear grid still uses the older rule for the named layer (blend at or above 128 selects the second index) and stores the byte as a weight. A byte or u16 grid is accepted when the values can be MaterialAlb layers (0..89). Up to 48 distinct layers are kept; rarer ones stay the earth colour. The mesh does not interpolate layer ids across a triangle: each quad has one pair, and only the weight is interpolated. Those layers are packed into one atlas (16 most-used, plus an earth cell) so the field is one draw. `.hght` `+0x1C` is used only when no `.mate` decodes. If neither source yields a layer, the tile is a flat earth colour. The view samples that atlas with triplanar world-space UVs, blended by the surface normal, repeating every 8 metres. That repeat is still a guess.

`<name>.<child|adult>.bake_ao.extm` (the variant matching `Child` or `Adult` in the banc path) uses that same header. The image is a 1-byte or 4-byte block-linear grid; format byte 0x06 prefers 4 bytes, and the surface size decides. A 4-byte texel uses the first byte when the others are 0 or 0x7f. `<name>.custom.extm` is not decoded.

A coarse cell is dropped only when its centre lies inside a quad a finer tile of the same scene actually emitted. A sub quad does not remove the main floor under it. A finer height that never became a triangle leaves the coarse ground in place. A tile whose edge is 24 m or less stays on step 8, and one of 80 m or less stays on step 16, so a small tile does not collapse to a 5×5 sheet. Every remaining tile that meets the placed actors, expanded by 200 m, is meshed. There is no fixed tile cap. Samples are about 2 m apart within 70 m of the actor centre (3 m when more than 24 tiles sit in that radius), about 5 m out to 180 m, and about 10 m in the rest of the margin. The step is 8, 16, 32, or 64, never 4, on that path. Each tile’s outer edge grows a vertical skirt (at least 4 m, or 2% of the tile) so two LOD steps meet without a crack. The ground is front-side. **Sub terrain** starts off and shows a wireframe reference for the overlay, which on Kokiri sits above the actors. Actor LOD, the small-prop distance cull, and the InnerMesh / bake / fade / water-volume filters do not apply to this mesh.

For a Child or Adult banc, Forge tries `<name>.<child|adult>.mate` in the tile's terrain directory before `<name>.mate`. The generic grid also covers unreadable age-specific grids. In the surveyed build, Hyrule Field has 186 adult material tiles. The material choice keeps the same height samples.

The Lake Hylia fishing pond fit uses the placed `Obj_LakeHrl_WaterPlane_A_07` mesh to bound the underwater area. Where the coarse ground intersects that water sheet, the fit limits ground height to 0.12 m below the local surface. The fit runs in the existing terrain preparation worker. In the viewport, bass and loach spawn positions above the pond mesh have a separate submerged display pose. The saved placement and Inspector coordinates still identify the spawn point.

## Scene lighting, fog, and effects

Forge does not yet decode a scene environment file into sun, fog, or exposure. What follows is what this checkout can actually point at. Anything not measured on a dump here is marked unverified. No offsets were added for a layout this code does not read.

### What the placement files already contain

Effect actors are the `Eft` prefix (`Eft_Firefly` is in the synthetic fixture). `EftLoc_` and any gyaml with `Locator` are markers: a missing mesh is not an error. A gyaml with `Fog` in the name, including `VolumeFogArea`, is a volume outline. The viewport draws a small cross on those three groups. The cross is a gizmo. It is not a particle simulation.

Actor `Dynamic` keys identify parameters. Their values do not establish color or range. A retail `VolumeFogArea` parameter list was not available for this investigation.

### GameBancParam

`Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml` is the per-area parameter file the terrain loader already opens. The keys Forge interprets are `TerrainSceneName`, `TerrainScenePosition`, and `$parent`. Other keys are reported by name and left alone. A test fixture once used a document shaped `{"Climate": {}}` as a stand-in for a file with no actors. That is not evidence the game has a `Climate` key.

### Baked light already in the terrain and materials

The TSCB index declares `bake_ao.extm` (`0x5100`) and `bake_gi.extm` (`0x5200`). `bake_ao.extm` is the ground occlusion grid described above. `bake_gi.extm` is only a declared extension. Its payload is not decoded. `custom.extm` is not decoded either.

BFRES `bake0` and `bake1` bind `CmnTex_BakeDefault` or `CmnTex_BakeLightDefault`, or a `Dummy*` texture. Those are shared placeholders, not a per-scene lightmap, and the viewer does not sample them. On `Land_LakeHrl_Island_E_05` the grass, soil, and seal materials have no `_a*` slot, and the old fallback treated `bake0` as an unknown colour sampler because the texture stem is one token (`bakedefault`) and `bake0` was not in the non-colour sampler list. The bound file is BC5 (`0x1E01`). That is what drew the white and black ground. A material with no `_a*` now uses a named albedo from its shader options or texture list, or the shader's const colour, or the neutral tan. It does not fall back to the bake. Grass and soil here are not a terrain material-index blend. The `bake` vertex attribute is a second UV. It is not written into the glTF. The glTF writer stores occlusion as `occlusionTexture` on the ORM image and does not set `texCoord`, so the loader samples `TEXCOORD_0` (attribute `uv`). A channel of 1 samples `TEXCOORD_1` (`uv1`). A mesh that lacks that attribute is drawn without the sample.

### What Longshot has said, not re-checked on a dump here

These notes are from public Longshot write-ups. They are not file layouts, and this checkout did not open the game's files to confirm them.

- Volumetric Ground and Sky fog is edited in memory from "environment-palette" resources (Longshot PR #2423, unmerged). The PR names the menu fields (near/far density, noise, scattering, absorption, emission attenuation). It does not publish a romfs path or a struct. Placed mist and local fog volumes are separate from those two layers.
- Fog and exposure come from the game's own values. `RX_VK_OOT_FOG` and `RX_VK_OOT_EXPOSURE` do nothing (Longshot PR #159).
- The renderer description in Longshot PR #727 talks about screen-space AO, cascaded sun shadows, per-object baked light, and reflections from a fixed environment picture. That is a description of the frame, not a file format.

From the Longshot modding API (spec revision 4, 2026-11-19, and the world-layer commit described on PR #1958). These are the published names, not measurements from a dump:

- `has(name)` answers whether this game build has a feature. It returns false for an unknown name and does not throw. Importing a `longshot/...` module this API version does not have is refused at link time (section 9). Section 7.2 says a mod's modules are its static imports, and `import()` does not resolve. The same section says every API module's default export is its frozen namespace, and a function whose feature this build lacks is still exported and throws `NotAvailableError` when called. A static import fails when the module is absent from the API version. It does not fail merely because `has()` is false. The default capture entry does not static-import `longshot/gfx`. `lighting-mod --install --gfx-probe` does, and reads that default export's names without calling them.
- `game.state()` returns `frame`, `mode`, `map`, `age`, and `timeOfDay`. The published return does not include sun direction, sun colour, ambient, fog, sky, exposure, or a tonemap curve.
- `player.state()` returns `position`, `velocity`, `life`, `maxLife`, `rupees`, and `maxRupees`.
- `longshot/gfx` is the world-drawing module. Its permission and `has()` name are `gfx.world` (drawing) and `gfx.shader` (screen effects). Spec section 10.1 lists `world.line`, `world.circle`, `world.box`, `world.quad`, `world.model`, and a separate `model` import. Section 10.3 exports `effect`. PR #1958's world-layer commit describes lines, boxes, circles, and billboards, and `WorldShape` handles (`moveTo`, `setPoints`, `setStyle`, `setText`, follow an actor, `setVisible`, `release`). The spec says those shapes are lit by a simple model that uses the scene's sun direction. That sentence describes the renderer. It is not a function that returns the sun. Section 10.3: `effect({ fragment, stage, uniforms })` returns a screen-effect handle (`set`, `setEnabled`). The shader's output goes to the screen. Section 10.4 says nothing reads that output back into a script, and the API does not replace the game's shaders. No published getter returns sun, fog, ambient, exposure, or an environment palette.
- The same spec revision marks `longshot/gfx` and `longshot/world` as not built yet. `docs/modding/gfx.md` and `docs/modding/world.md` on the public `mod-api` branch were not readable from here (404). `longshot/world` (`world.ray`) is the collision query height-check uses once `has("world.ray")` is true. Lighting capture does not static-import it.

From a Longshot run on 2026-11-25 (the `modding-with-editor` build), not from the spec: `has("gfx.world")` was true, `has("gfx.shader")` was false, `has("game.pause")` was true, and `has("world.ray")` and `has("world.rayAll")` were false. The log file was `<game>\logs\mod-run.txt`. The store file was `<game>\dev\user\modstore\global\local~lighting-capture.json` (the slash in `local/lighting-capture` is a `~`). That file is the storage key map (`lighting` and `lighting:<map>`). It has no `mod` field. `game.state().map` for Child Kokiri was `KokiriForest_Child`, which is the same key `map_name_for_banc` makes from `KokiriForest_Child_Static` and `KokiriForest_Child_Dynamic`. A run of the dynamic import logged `TypeError` with the message `import("longshot/gfx") in /main.js: a mod's modules are its static imports; import() is not available`. That text is the runtime saying what section 7.2 says. The same run granted the permissions the manifest asked for, including `gfx.world`. The permission grant and the missing dynamic import are separate.

Observed on Bradyn's `modding-with-editor` build, 2026-11-25, from a static import that read names and types and did not call them. The log line was `FORGE_LIGHTING gfx` followed by:

```json
{"present":true,"staticImport":true,"moduleKeys":["world","effect"],"types":{"world":"object","effect":"function"},"worldType":"object","worldKeys":["line","box","circle","billboard"],"world":{"line":"function","box":"function","circle":"function","billboard":"function"}}
```

Compared with spec revision 4, this build's module exports `world` and `effect` only. There is no `model` export. `world` has `line`, `box`, `circle`, and `billboard`. It does not have `quad` or `model`, which section 10.1 names. The four values are functions. The `WorldShape` methods in the PR #1958 note are on a handle those functions return. This run did not call them, so those names are not in the log. `effect` is a function. Section 10.3 says that function builds a screen-effect handle from a fragment shader. It does not return sun, fog, ambient, exposure, or an environment palette. An earlier run the same day had `has("gfx.shader")` false. Section 7.2 says a function whose feature the build lacks is still exported and throws `NotAvailableError` when called. This run did not call `effect`.

What that means: `longshot/gfx` on this build is overlay drawing (`world.line`, `world.box`, `world.circle`, `world.billboard`) plus `effect`. It has no lighting getters. Capture leaves sun, fog, ambient, exposure, sky, and env null. Those names are stored under `gfx` and are not copied into the lights.

Spec section 7.5 warns when one mod's script exceeds 2 ms in a frame (8 ms is a fault). On this build `actors.list` was about 0.9 ms a call, and the capture tripped that warning. The mod now calls `actors.list` on a frame that does not also write storage, and at most once every 600 frames. A sample keeps the effect list from the last refresh.

From the spec, section 12.4: grants are kept in `mods.json`, in the mod entry's `"granted"` field, and a required permission goes with the mod's switch. Section 5.4 says `mods.json` is the one list of which mods are on, in the user folder, and the sample entry has `id`, `enabled`, and `version`. From Bradyn's Longshot log on the `modding-with-editor` build, not from the spec's sample path: that file is `<game>\dev\mods.json`, and a permission can be pre-granted by listing it in the mod entry's `"granted"` array. That is the game's grant record. It is relevant to setting permissions when Forge creates a mod (issue #30). It is not a field of `mod.json`.

## BNTX

16-byte elements (ASTC, BC2, BC3, BC5, BC6, BC7) are read in the Switch 2 GOB order: bit 5 is y1 and bit 6 is x0. So are BC1 and BC4 (8 bytes) and the terrain's 4-byte samples (2026-12-22; Forge read them in the Tegra X1 order before). See [texture layout notes](textures.md) for the measurement and BRTI flag bytes.

BRTI `textureLayout` is the u32 at `+0x34`. Its low 3 bits are the block-height log2, and that field is the height the decoder uses. The next u32 (`+0x38`, `sizeRange` in some notes) begins with `0xC9` on these files and is not a log2. A mip-0 size that matches a different log2 does not replace the field. Pitch is the block row rounded up to 64 bytes. ASTC 8×5 is 8 pixels wide and 5 tall, 6×6 is square, and 10×5 is 10 wide; the block row is padded up to the GOB height (`block_height * 8` block-rows), not to the ASTC block's pixel height. The surface is that pitch times those padded rows.

ASTC format ids `0x37`, `0x38`, `0x39`, and `0x3A` (UNORM `xx01` and sRGB `xx06`) are 10×8, 10×10, 12×10, and 12×12. BC1 blocks with color0 ≤ color1 use index 3 as alpha 0 when the whole block is index 3. A block that also uses another index stores the endpoint average there, opaque, which is the castle stone rather than a black dot. An ASTC block that is all zeros on a trailing GOB row (the height in blocks is not a multiple of 8) is filled from the block above it. A compressed block that is all zeros in the last partial GOB (the width or height in blocks is not a multiple of a GOB) is filled from the last full GOB block. A 455-wide BC1 image is 114 blocks, pitched to 120, so blocks 112 and 113 are that edge. `texture_layer` reads one array slice: the count is BRTI+0x30, the image byte size is BRTI+0x50, and layer N is mip 0 at `image_offset + N * (image_size / count)`. The retail `MaterialAlb` array is ASTC 8×8, 1365×1365, 90 layers, 657920 bytes each, mip 0 of 484352 bytes. That whole stack is not decoded as one image.

Godot 4.7.2 draws BC1 without that alpha: a leaf's whole card shows, black around the leaf. Forge writes a BC1 picture that has such pixels as BC3 instead (`SeeThrough`, 2026-12-22), block by block; only a pixel half way between a block's two colours changes, to a third of the way. Of the 138 BC1 colour pictures that Hyrule Field, Kokiri Forest and the Market (all child) use, 102 have some, and materials with a cut-out use 92 of those.

A compressed mip chain keeps going to 1×1. A level whose width and height both fit in one block is still one block, and the next level is another block. Godot 4.7 `Image.CreateFromData` sizes that chain as `floor(log2(max(width, height)))` extra levels and rejects a short buffer. Measured from its error text: a 341×341 BC7 chain with 8 extra levels is 158416 bytes (stopping on the 2×2 level is 158400); a 512×512 DXT1 chain with 9 extra levels is 174776 bytes (stopping on the 4×4 level is 174760, the 2×2 and 1×1 blocks); a 171×171 DXT1 chain is 20040 bytes. The same shortfall showed up on power-of-two sizes, so it is not a non-power-of-two rounding rule. Whether a retail BNTX table stores those tail levels was not counted here (no dump in this environment). The viewer pads a short chain with a copy of the last block so the upload length matches. `_i0` is a palette slot: U8, U8_2, U8_4, and S8_4 read the first byte, not a colour divided by 255.

## New maps

Found on 2026-12-09 with a local test mod on Longshot's `mod-api` build `6c06d9810` (Windows 10), the owner playing.
A copy of `LostWood_Adult` named `ZzForgeWoods_Adult`, entered from Kokiri Forest (adult), loaded and was changed.
The research and every step are in `docs/research/custom-maps-and-models.md`; Forge's feature is in
[godot-project.md](godot-project.md#new-maps).

**What makes a map.** A row of `RSDB/GameBancInfo.Product.111.rstbl.byml.zs` (80 rows: `__RowId`, the map's name;
`BancMain`, `Work/Banc/Scene/<folder>/<map>.bcett.json`; `SoundSceneryName`), and files named for the map:

- `Banc/<folder>/<map>_Static.bcett.byml.zs` and `_Dynamic` (each with `FilePath`, the `BancMain` path);
- `Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml` (`$parent`, `Banc.Main`, `BakeUSD`, and the rest; what is not
  set comes from the parent, the terrain among it);
- `Phive/StaticCompoundBody/<folder>/<map>_X<i>_Z<j>.Nin_Ounce_NVN2.bphsc.zs` (collision tiles), `Phive/NavMesh/<map>`,
  `Phive/VolumeStats`, `PreComputedCulling/<map>/`, `Bake/Light`, `Bake/Scene/<map>_G_*`, `Bake/Probe/Scene/<map>/`,
  foliage, `Game/BakeSceneLayerConfig`, `Game/VolumeStatsAABB`: 136 files for `LostWood_Adult`;
- an entry under the map's name in the dictionary files of `Banc/BancBasedResource/`: `StartPos` (every start point by
  name: without it Link fell through empty fog), `MapParam`, `LocationArea`, `GmdReset` (`NoEscapeRangeArea`,
  `AlternativeAnchor` and `StaticGameDataArea` have none for the Lost Woods).

Files the placements name by path (logic modules under `Logic/`, terrain through `TerrainSceneName`, world manager,
minimap and render textures) stay the game's and are shared.

**Saves record a map by its row's place.** A typed patch's `rows` `add` puts a row at its sorted place. A row named
`ForgeTestStage` (between `Dodongo...` and `KokiriForest...`) made a Kokiri Forest save's Load screen offer only Delete,
marked corrupted; renamed to sort after every row (`Zz...`), the same save loaded. A new map's row must always come last.

**Entered by an exit.** An exit's `Dynamic/NextBancParamNameChild` / `Adult` set to the new name (a typed `placements`
`set`) leads to it, with the start point named as before. Dream World stages (`DarkLinkStage`, `EnemyMuseum`) are
black through a door, the game's own as much as a copy: they are entered by sleeping in a bed (`LinkSleepInBed`).

**Left by an exit: what fires it.** An exit (`FieldAndDungeonEntranceEventRequestActor`) has no shape of its own: its
pack holds an AI (`BancChangeEventRequest`) and blackboard settings, no Phive shape, and the map's compound has no body
for it. The player sets it off by walking into an `Area` (a box: its `Scale`), which an `AiGroups` entry ties to it
(`Logic/Module/Common_FieldDungeonEntranceSet/Common_FieldDungeonEntranceSet_bad1.logic.module.ain`, `References`: the
area and the exit, nothing else). Market's exit to Hyrule Castle (`0xf49d9a2b2f5510eb`) stands at y 112, its area
(`0x905d7331a7f1f607`, scale 5.5 × 5 × 11) at y 99.7 on the road below. The exit also links to two `DestinationAnchor`s
(`FieldDungeonEntranceGo`, where the player walks on leaving; `HorsePos`), and a `ChangeBancBeforehandAnchor` links to
it (`LoadRadius` 50: the next map loads beforehand). A blank map that kept the exit but none of these: walking where the
exit was moved to did nothing (owner, 2026-12-15). So a blank map keeps, for each exit, its anchors, that anchor and the
group with its area, and Forge shows the area under the exit so it moves with it. With them kept, and the exit and its
area moved into a Well room in a blank Market, walking into the area led to Hyrule Castle (owner, 2026-12-15, Longshot
`main` 4c0213675 test build).

**Changed like any map.** In the copy: added `Obj_Pot_A_01` placements drew and broke; unbaked mushrooms removed were
gone; a removed baked piece (`Land_LostWood_WoodTunnel_A_01`) **stopped being drawn**, the cliff behind it showing (so
the lighting bake does not draw pieces of itself), its collision staying in the tile; an added copy of a baked piece
(`Land_Kokiri_Rock_B_01`) drew only without `Bakeable` (with it, nothing showed), had no collision, and was solid once
`BakedCollisionCopy` gave it the original's body in the copied tile.

**A map's dungeon** (read on the dump, 2026-12-17). Small keys, and the map, compass and boss key, are counted per
dungeon. The game finds a map's dungeon through its parameter file (`Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml`),
whose `DungeonParam` names a file of `Scene/Component/DungeonParam/` (24 files) as
`Work/Scene/Component/DungeonParam/<name>.game__scene__DungeonParam.gyml`. A parameter file may leave it to its parent
(`$parent`, as `DeathMountainCrater_Adult` does to `_Child`). A dungeon file holds `TargetGameData`, the murmur3 hash of
the dungeon's name (`BottomOfTheWell` 996379930, `GerudoFortress` 3425387737), `RoomParam`, one entry per room
(`Label`, `RoomStep` with Navi's hints, `IsHintEmpty`, `IsBossRoom`, `EnvParamFile` naming a
`DungeonRoomEnvParam` for the room's lighting, `EnvConditionParam`, `LoopEvent`), and `IsFieldData: true` for a field
map's (`GerudoFortress_Adult`, whose keys count; `KokiriForest_Child`, `ZoraDomain_Adult` and others, with no
`TargetGameData`, for the room lighting alone; `DreamWorld`, the boss-rematch stages'). Placements name their room by
`Dynamic/DefaultDungeonRoomIndex` (532 kinds of placement carry it) and by `DungeonRoomArea`; the pause map's rooms are
`DungeonRoomCenterAnchor`, `DungeonRoomIdAnchor` and `DungeonAreaCenterAnchor` placements. The maps with a
`DungeonParam`: the nine dungeons, `BottomOfTheWell`, `IceCavern`, `GerudoTrainingGround`, `InsideGanonCastle`,
`FinalBattleField`, `GerudoFortress_Adult`, the field maps above, and every Dream World stage (`DreamWorld`).
`Market_Child` has none. Beside it, the game's dungeons set in the parameter file `AreaIndex` (a number per area, 2 for
the Well), `BaseLocation` (a row of `RSDB/Location`, whose `Category` and `DisplayType` are the hash of `Dungeon` for a
dungeon; it is the location the map shows), `WorldMapLocationType`, `AgonyStoneReactType` and `EnvSetName` (`Dungeon`
for every indoor dungeon). `LocationArea` placements hold only `Dynamic/Location` (the dungeon's name in the Well); no
placement names a dungeon for its keys. The same entries are rows of `RSDB/DungeonParam.Product.111.rstbl.byml.zs`
(`__RowId` the file's name; 14 have a `TargetGameData`). `Game/AdjacentRoomsInfo/<dungeon>.game__AdjacentRoomsInfo.bgyml`
lists, for 14 dungeons, which rooms touch (`From`, `To`). Gerudo Fortress, a field map whose keys count, has no
placement with a room number and no room areas. Seen in the game (owner, 2026-12-17): in a copy of `Market_Child`, a
chest holding `Item_Dungeon_SmallKey` played its get scene and the log said it granted the key, but no key count rose.
With the map's `DungeonParam` set to the Well's own entry, the pieces of the Well room prefabs placed in it (room
numbers 1 and 3 to 12; the Forest Temple room's 29) did not appear, chest and enemies with them, and the light changed:
the game makes a placement with a room number only in its room's reach, which a map without the dungeon's room areas
never is. A `DungeonRoomArea` placement has no `Dynamic` settings, so where its room number comes from is not known.
Forge's new maps get a field entry of their own instead (`docs/godot-project.md`, "Its dungeon"): with it, in the
owner's run of 2026-12-17, the pieces came back, the chest's small key counted toward the Well (the count showed it)
and opened a locked door in the map. Which of the entry's file and its table row the game reads is not known; Forge
writes both.

**A new map's place** (read on the dump and seen in the game, 2026-12-17; research notes
`docs/research/new-map-identity.md`, untracked). Where the game says Link is comes from three things, none of them
`AreaIndex`:

- **Places** are the 36 rows of `RSDB/Location.Product.111.rstbl.byml.zs`, keyed
  `Work/Location/<place>.game__location__Location.gyml`; no pack holds such a file, the row is all there is. A row has
  at most `Category` and `DisplayType` (the hash of `Dungeon` on 13), `IsShowLocationUIFirstTimeInDemo` (33 rows; not
  Mirage Desert, Inside Ganondorf's Castle, the Hall of Fallen Foes) and `HasDisplayTypeForAdult` (the Market). A
  place's name is the label `<place>` of `LocationMsg/Location.msbt` ("Market" is "Hyrule Castle Town").
- **Area zones** are `LocationArea` placements in a map, each with `Dynamic/Location` (the place's name, `Market`), a
  box (`Scale`; no body in the collision file: the sensor comes from the actor's own pack) and sometimes a `Presence`
  (the Market's appears only once `HavePlayedEvent.Dm_HrlCastle_0005` is set). The map's entry of
  `Banc/BancBasedResource/LocationArea.byml.zs` lists them again (`LocationName` the row path, `PointDataList` their
  ids). A map's parameter file names its default place, `BaseLocation`, on base maps only (an `_Adult` map has its
  parent's; boss rooms have none).
- **What the player sees.** The save list's caption is `CaptionData.LocationName` (a `String64` in the save, not an
  enum): the zone the player stands in, else the map's `BaseLocation`. Seen: a blank Market copy with a zone named
  `ZzForgeTown`, a new row and a new label "Forge Town" saved as "Forge Town"; with the zone set to `LonLonRanch` and
  then `DesertColossus` (with `BaseLocation` still `ZzForgeTown`) it saved as those. The zone's logic
  (`AI/LocationArea.root.ainb` in `Pack/Actor/LocationArea.pack.zs`, read with `AinbFile`) calls
  `OneShotRequestOpenLocationUI` with `IsSmallSize` and `IsRequestedByArea` while the player's body touches its sensor
  (layer 2), with `IsNeedOpenUI` = not (`QueryIsShowLocationUIFirstTimeInDemo(Location)` combined, by a
  `QueryGenericMultiBool` of mode 1, with not `IsVisitLocation.<Location>`), and `OneShotRequestUnregisterLocation` on
  leaving; it sets no flag. The big card of a first visit is in each place's first-arrival scene (`Dm_<place>_0000`
  flows call the location UI), which sets `IsVisitLocation.<place>`, a struct of exactly the 36 places, so a new
  place has no visit flag. In those runs no card showed, in a zone around the start point or crossed on foot, and
  `IsVisitLocation.DesertColossus` was never set. Hence a new place's row is given no settings, so the zone does not
  wait for a first-visit scene. **Seen (owner, 2026-12-17, run 6, bridge watching):** with a row of no settings
  (`{ "__RowId": ... }`, a `rows` `add` with `value`), the zone `ZzForgeTown` (centre (-34.9, 100, 40), `Scale`
  200 x 200 x 20) showed the card "Forge Town" when the player walked from the start point at z 61 to z 57: so a
  zone's `Scale` looks like half its size, as Phive boxes are. And with Forge's export (run 9): the zone, without its
  `Presence`, at the start point (scale 1176 x 8 x 402) showed the card on arriving, the player standing still: a
  card shows on arriving inside a zone too. The runs without a card were a row with `IsShowLocationUIFirstTimeInDemo`
  (runs 1 to 5) and the Market zone's `Presence` on a save that had not played `Dm_HrlCastle_0005` (run 8).
- **`AreaIndex`** (0 to 30 in the parameter file; shared by both ages of a place except the Market, 23 child and 22
  adult; 1 for all of Hyrule Castle and Ganon's Castle; 0 for boss rooms, Dream World stages and `SageRoom`) is what the
  game stores as `System_CurrentBancIndex` on arriving (watched: 23 in a Market copy; an unnamed int `0x37c3f735` took
  the previous map's, 20). No data file reads it and no save array has 31 entries; what uses it is in the code. A new
  map keeps its source's.
- `IsRaffleRichardAppearPos` (on `Market_Child` and one more) makes the game draw where Richard, the Market's dog,
  appears: a Market copy set `SubEvent_FindRichard_RandomAppear_03` on arrival. No new map keeps it.
- Also per place, not changed by Forge yet: `WorldMapLocationType` (the hash of a world-map spot's name, `Market`,
  `Field`, `Village`; one drawn into the map screen's layout), the pause map's entry in
  `Game/MapMenuInfo/MapMenuInfo.game__ui__MapMenuInfo.bgyml` (maps by `BancName`, their pictures, the warp-song
  markers; a new map is in none), `MapParam`'s collectible markers, `SoundSceneryName`, `SariaSongPlaceMessageChild` /
  `Adult` (Saria's line about where Link is). A copy also keeps its source's placement ids, so its chests and Gold
  Skulltulas (`IsTreasureBoxOpen.<id>`, `IsGoldSkullDead_<id>`) are its source's.

Forge's new map with a place of its own (`NewMapSource.Place`): `BaseLocation` and the zones (and table entries) that
named its source's place name `<map without its age>`, without the source's `Presence`; the export adds that row with no settings
(`patches/forge-new-maps-places.json`) and its name in every language archive that has `LocationMsg/Location`
(`patches/forge-texts/<archive>/LocationMsg.Location.places.json`). Every map shows its zones as markers
(`Actors/<area>/Places/Zone_<place>_<hash>`), moved and scaled like any placement.

**Maps with no terrain** (their parameter file and parents name no `TerrainSceneName`): `Market_Child`,
`Market_Adult`, `ForestTemple`, `WaterTemple`, `ShadowTemple`, `InsideTheDekuTree`, `InsideJabuJabuBelly`,
`GanonCastle`, `InsideGanonCastle`, `SageRoom`, `CrumblingGanonCastle`, and Dream World stages. Such a map is all placed
pieces. `InsideTheDekuTree` still has ground, which actors bring (**Terrains that actors bring**).

**Sinking a whole tile.** Moving every instance of a compound down by one distance and every box of its search tree by
the same keeps the file valid: no box changes size, so no node needs another. Forge's `CompoundFile.Sink` does this for
a blank map (10 km down), but for the bodies of the placements the map keeps: an area such as an exit takes its trigger
from its body (KeroJester's map notes: music zones' areas did not play on new maps for this reason). With some bodies
kept, the sunk instances' leaf boxes move and every inner node is made again from its children. Played on 2026-12-14
(below): a blank Market with its bodies 10 km down, outside the ±1000 m world box, plays. A piece of the source map
placed in its blank map again (a prefab of Market in a blank Market) takes its own sunk bodies, moved to where it now
stands: bringing them from the game's file instead failed for `Land_HrlCity_Shop_Inside_C`, whose `hknpConvexShape`
shares its data with others, and the shop had no floor (owner, 2026-12-15).

**The source's volume stats return the player** (owner's tests over the bridge, 2026-12-14). `Phive/VolumeStats/<area>/<map>_X<i>_Z<j>.bpvsts.zs`
(about 200 KB each, a `Phive` header, origin (-500, -500, -500); 16 tiles for the Market) with a
`VolumeStatsSourceParam` beside each look like a grid of the map's solid volume. A blank Market copy kept them. Link,
arriving from an exit (`Dm_SY_BancChangeArrive`) on a piece placed where a Market building had stood, stood on it for
the arrival (2.85 s), then lay face down, the screen faded, one half-heart went, and the arrival replayed at the same
start point without end (`state` play/loading every 3.3 s, no new map load, `event` always true). The same copied
piece (`Land_HrlCity_Gate_A_01` with `BakedCollisionCopy`) at the Market's own entrance played; moved with the start
point onto the building's place, it looped; with the volume stats gone it played, and the game asks for none.
Ruled out on the way: the sinking, the static layer, `OptimizeChangeBancUnits`, `IsForceSwitchChildOrAdult` and the
Market's `Field_ChildToAdult` flow, the exit's missing DestinationAnchors, `EntrancePos` and `GameOverRespawn`, the
piece (a Bottom of the Well room), `HeightMapParam`, the map's registration. A blank map therefore serves none of
them, nor its source's `Foliage/Placement` (the Market's plants floated in the air), and drops `HeightMapParam`
(KeroJester's notes: the donor's haze). SageRoom, KeroJester's template, has no volume stats either.

**Volume stats and water** (same day; only part of the story, see "Water boxes" below; the owner's Well room prefab placed at the Well's own spot, room
within 0.34 m). Water planes (`Obj_WaterPlane_A_01`, `Obj_Well_WaterPlane_*`, `Obj_WaterPlaneDynamic_A_01`, all on
`FldObj_WaterPlane_A_01`) only draw the surface: their ControllerSet is empty, they have no baked body and belong to no
logic group; their `WaterVolume` blackboard holds `IsMainVolume`, `IsFollowMainVolumeHeight`, `CausticsRatio` and
`WaterFogType`. Without volume stats, Link walks under a drawn surface (and with the tiles missing but the source's
`VolumeStatsAABB`, a whole level of the map counted as water once, the start point being under the floor). With the
Well's `BottomOfTheWell.bpvsts.zs` set (one file, no tiles; variants `_presence_Blow_Ocarina_False/True` chosen by
`Phive/VolumeStatsPresenceSettingParam/BottomOfTheWell` (`GameData: BottomOfTheWell_Room_01_Blow_Ocarina`)) copied in
under the new map's name with the Well's `VolumeStatsAABB`, Link swam where the Well has water (offset by the
prefab's 0.34 m) and nowhere else; the game loaded the `_True` variant although the flag read false, so both names
needed the `_False` data. Maps choose tiles or one file: `VolumeStatsMode` (1277310799 on 17 child field maps and
GanonCastle; 2165085917 on ZoraDomain_Child) goes with the 5x5 tiles. Tile format: `Phive` header, origin int32 x3 at
0x14, then 2x4x2 cells of `u32 0x20` + 512 bits. **So water placed in a blank map draws but is not swimmable**
unless the map has water boxes for it (below); Forge copies those from a prefab's source map. **The water boxes alone
are enough, and a blank map must have no volume stats** (owner's runs, 2026-12-17, bridge watching): once a map has
volume stats, a place without a block of them is outside the world. Link stepping from a block onto the Forest Temple's
boss room (`Land_ForestTemple_Room_A_22`, whose own map's stats Forge did not bring) fell as into the void at once
(`event` true, back at the last safe spot, a heart lost: `damage: Link's life 8 -> 4 at player.lifeHit`, no map
load); with the Well's blocks without water kept around a Well room, he walked 7 m into the room on them and was sent
back on its stairs, where they also held the Well's rock. With the map's volume stats files gone, he walked the whole
room and swam in the Well's pools. **The box alone is a boundary too:** with no volume stats but the source's
`Game/VolumeStatsAABB/Market_Child` served under the new name (a content alias), Link was sent back about a second
after passing its z 85 edge, on the room's stairs at z 90.7 and, with the room moved, at its start point (z 99.5); with
the alias gone he climbed to the top. So a blank map takes no `Game/VolumeStatsAABB` (`NewMapLayer.BlankLeavesOut`).

**Volume stats layout** (`VolumeStatsFile`; read 2026-12-14, all 1,065 files of the dump read and written back
byte-identical). Decompressed, little-endian: a 0x40 header (`Phive `, u16 1, u32 0, u32 0x14, u32 0, grid origin
int32 x3 at 0x14, always a multiple of 250 m, cell counts u32 x3 at 0x20, bytes 3 3 3 at 0x2C, record widths in bits
for depths 1 to 8 at 0x2F (depths 1 to 5 always 0), then 0, u32 0, and four bytes at 0x3C such as 4 1 3 44); the
cells, index `z + nz * (y + ny * x)`; the footer `Phive `. A cell is a 250 m cube holding a sparse octree: `u32
treeBytes` (= 32 + 4 x nodes), eight levels `u32 n` + n x `u32 (rank << 8) | childMask` for depths 0 to 7 (octant bit
1 is +x, 2 +y, 4 +z; rank is the count of set bits in the level's earlier masks), then eight sections `u32 bytes` +
records packed LSB-first, one record per node of depth k+1 (sections 0 to 4 always empty). An empty cell is 68 bytes.
So the records are for the 3.906 m nodes ("blocks"), the 1.953 m ones and the 0.977 m leaves, and a block holds all
of its space: blocks copy between files whole, and move exactly by whole blocks. Nodes exist only where something
changes, near walls, floors and water surfaces; open water away from geometry has no node at all (the Well, Morpha's
room), so what a node means for the space around it is not known. Each record has 6 flag bits, the OR of its
children's, with 4 = water: the lowest 6 bits of 7-bit leaves and 48-bit blocks, the top 6 of the others seen (155-bit
blocks, 18-bit parts, 227-bit leaves). Eleven layouts are in use (155/18/227 in the Well, 164/18/249 in the field
tiles, 48/6/7 in Hyrule Field's water tiles); the other bits are not known and are copied as they are. One-file maps
(the boss rooms) have `<map>.bpvsts.zs`, a `phive__VolumeStatsSourceParam` with `IsUseMutableLayer: true` and
`PresenceSetting: []`, and a `VolumeStatsAABB`, and no `VolumeStatsMode`. A map with story variants
(`_presence_<Abbrev>_<True|False>`) is taken by Forge in its all-False form, the one before the story changes it (the
Well's plain file lacks the upper pool that `_False` has). Research notes: `docs/research/volume-stats.md` (untracked).

**Water boxes: where the player swims** (read 2026-12-14; `CompoundWater`). In the owner's blank map with the Well
room lined up to 4 mm and the Well's whole volume stats, Link still walked the floor of the big upper pool (bridge:
(-6.81, 97.35, -34.92), 2.5 m under its surface): open water away from walls has no volume stats node at all. The
water is a list of boxes in the map's **static compound file**, the section after the compounds (`_sections[10 +
compounds]`, true in all 69 files with water; length = 0x48 x count, padded to 16). A box, 0x48 bytes: u16 group
(0x22e1.. for a water body whose level can change, 0 for none), u16, u32 (0, or a float such as 10 in some of Death
Mountain's), f32 1, f32 size x3 (scale x 10 for an `Obj_WaterPlane_A_01`; y = depth down from the surface), f32 Euler
rotation x3 (radians; -0.785 seen), f32 position x3 (the middle of the top: the surface), u32 kind (0x1c water, 0x2b
in the Well's dirty water, 0x1f seen), u32 0, u64 the water plane's placement hash or 0, u64 the water body's hash or
0. In the head: u32 at 0xCFB0 = all boxes, u16 at 0xC54A = boxes in no group, and from 0xC558 a list of water bodies
(0x28 each: position, rotation, u16 group at +0x18, u16 box count at +0x1A, u32 0, u64 hash at +0x20; ends with group
0xFFFF). A water body is a placement group (`PhiveHeader/PlacementGroups`) that moves water: its group is the
group's `GroupID`, its hash the `GroupGUID`, its position and rotation the group's `Trans` and `Rot` (the Well's four,
0x22e1 to 0x22e4, are its `ResidentMoveTo` groups 8929 to 8932, read 2026-12-16). Every free place of the list has
group 0xFFFF and zeros. The Well has 21 boxes: two dirty-water boxes, a water body of 8 boxes 2.8 m deep for the big upper pool
(`ee15f477c0cb5f39`), one each for `Obj_Well_WaterPlane_A_04` and `Obj_WaterPlaneDynamic_A_01`, three for the waterfall
basin, six `Obj_WaterPlane_A_01`. Market_Child has 3 (a 330 x 100 x 50 m box at the moat and two strips). Every one of
the 116 files with a known water section reads and writes back byte-identical. Forge: a blank map's collision loses its
source's boxes (`NewMapLayer`), and the export copies the boxes of a prefab's source around it (`PrefabWaters.AddBoxes`),
moved exactly by the prefab's offset, out of their water body (group 0), with the copied plane's hash. **Whose a box
is** (the Well's 21, read 2026-12-16): 7 name their water plane; the other 14 (the 8 of the upper pool's body, the 3
of Room A_01's waterfall pool, the one of `_A_04`'s body, the 2 dirty-water ones) name none, and each lies under one plane
(`Obj_Well_WaterPlane_A_02`, `_A_03`, `_A_04`, `Obj_WaterPlaneDirty_A_04`). So Forge gives a prefab the boxes that name
one of its planes and those under one of its planes, not every box in its space. Only maps with
one collision file (not tiles). **Seen in the game** (owner, 2026-12-14): the Well room prefab in a blank map, after an
export with these boxes and the volume stats, swam in every pool.

**A new map made on the player's PC** (Longshot nightly-1542 `8517336a`, 2026-12-15; owner's run, Forge's
**Share new maps**). Longshot's `alias({ from, to })` in a content module serves one of the player's own game files at
another path: at the start the content stage copies it into `modcache` (log: `content: 87 alias (its module run, made
now)`), and it is then one of the mod's RomFS files. **Typed patches apply to such a copy** as to a file the mod ships:
the blank map's placement file was served "made of the mods' copies", with no op left out. Facts that matter:
- A start where the mod still waits for a permission (`content.add`) runs no content module, so it makes no copy: every
  patch of those paths is dropped ("is in no file, and no pack carries it"), and the map, missing its placements, never
  finishes loading. The grant is saved in `profile.json` (`"granted": ["content.add"]`), and the next start makes them.
- A mod's patch files apply in the byte order of their paths, folder by folder (`add_patches`,
  `game/crates/api/src/loader/mod.rs`: each folder's entries sorted by name, depth first), so `patches/00-...` comes
  before `patches/Banc/...`. A `set` of a whole list applied after another patch's `add` to that list (`.../-`)
  replaces what it added.
- An asset patch (`.lspatch`) applies only to the game's own file at the same path, so the changed collision file of a
  new map still ships whole.

**Static layers** (KeroJester's map notes, §80j, §86): a static placement is drawn only through its row in the
compound file (not checked here), and one static placement without `SRTHash` hides the whole static layer. **The game
did not show the second (2026-12-16):** a blank Market's static file held 186 new placements without `SRTHash` (areas,
anchors, shutters, water planes, enemies) beside the Well room's, which had a row; the room drew, was solid and its
water lowered. The dynamic layer takes anything. Forge's export puts a new placement bound for a static file in the
dynamic one when it gets no row in the baked collision, unless it is linked or grouped with the static file's.


## Animation states (`.asb`)

The names a flow's `EventPlayAS` takes are states of the actor's animation state machine, a little-endian `ASB ` file of version 0x41B in its pack. `AnimationStates` (`Forge.Import`) reads which clips a state can play. It is the reader's need only; the rest of the file is not described. All 919 files of the dump read (2026-12-24): 13,514 of 14,391 states lead to a clip, and 262 of the 285 names the game's talks ask for are states. Link's are in `Player_Child.root.asb`.

- u32 at `+0x0C` the number of states. Their records start at `+0x80`, 0x30 bytes each: the name's offset in the texts at `+0x00`, the first node's number at `+0x2C`.
- u32 at `+0x14` the number of nodes, at `+0x18` their offset: 0x24 bytes each, a u16 kind and at `+0x08` the body's offset.
- u32 at `+0x3C` the texts' offset.
- A node of kind 3 is a clip, its name's offset at the body's `+0x04`. Others lead to more nodes: a list with a count byte, four more bytes, then u32 offsets of records, whose last word is the child's number. Where the list is in the body, and how many words a record has, by kind: 1 (`0x18`, 5), 2 (`0x18`, 3), 6 (`0x10`, 5), 7 (`0x1C`, 1), 8 (`0x18`, 3), 9 (`0x08`, 1), 14 (`0x24`, 3), 16 (`0x08`, 2), 17 (`0x24`, 5), 20 (`0x20`, 1), 21 (`0x18`, 1), 27 (`0x18`, 1).

## Longshot mod permissions

Read on 2026-11-30 from `mod-api` `816d23549`: `game/modapi/schema/api.toml`, `game/crates/api/src/manifest`, `game/crates/api/src/loader/trust.rs`, and `permissions.md`, `manifest.md`, `scripting.md`, and `tools.md` in `docs/modding`. The local checkout is `e58f22d68`, which differs from that commit only in `builder/crates/build-core/src/files_windows.rs` and `host/hos_main.c`. Nothing here was tried in the game, and newer upstream commits were not read.

### In the manifest

- `mod.toml` has `permissions`, which must be granted before the mod starts, and `optionalPermissions`, which the mod may ask for while it runs with `longshot/permissions` `request()`. A name in both lists, a name twice, or an unknown name refuses the manifest. `native` is refused as removed.
- A `net` entry is `"https://host[:port]"` or `"wss://host[:port]"`, with a lower-case host and no path, or `"*"`. Each is also the permission `net:<origin>` or `net:*`, required unless `optionalPermissions` lists it. The two lists hold at most 64 origins together.
- `settings.read` needs `reads`, and `ipc` needs the `ipc` list of endpoints.
- A `content` module needs `content.add` in `permissions`, or `content.patch` for a module of typed patches alone.
- `multiplayer` cannot be `"local"`, its default, when either list has `state.write`, `items.grant`, `content.add`, `actors.spawn`, or `actors.remove`.
- Raw data (`romfs.read`, `memory.read`, `stats.system`) cannot be held with a way off the PC (a `net` origin, `net:*`, `net.lan`, `ipc`, `discord.status`). `manifest.md` also lists `session` there, which is not a permission in this schema.
- A mod that only changes files, its `patches/` included, needs no permission. A `textures/` folder needs `gfx.textures`.

### The permissions

The schema has 49. `permissions.md` says what the player is told for each and which calls need it.

| Risk | Permissions |
| --- | --- |
| low | `state.read`, `settings.read`, `storage`, `actors.read`, `items.read`, `input.read`, `content.read`, `content.patch`, `camera.write`, `audio`, `audio.game`, `audio.pad`, `ui.hud`, `ui.window`, `ui.settings`, `gfx.world`, `gfx.textures`, `gfx.seen`, `gfx.pipeline`, `gfx.curve`, `gfx.constants`, `hooks.observe`, `stats.read` |
| medium | `state.write`, `items.grant`, `input.write`, `content.add`, `gfx.shader`, `gfx.afterdraw`, `net:<origin>`, `discord.status`, `hooks.change`, `stats.system`, `mods.inspect` |
| high | `actors.write`, `actors.spawn`, `actors.remove`, `save.flags`, `net:*`, `net.lan`, `romfs.read`, `mods.control`, `mods.host`, `settings.host` |
| unsafe | `memory.read`, `memory.write`, `hooks.unsafe`, `exefs`, `ipc` |

- Only Longshot's own system mods may hold `mods.inspect`, `mods.control`, `mods.host`, `settings.host`, and `ipc`.
- `hooks.unsafe` includes what `hooks.change` allows, and that includes `hooks.observe`.
- Some calls need no permission, among them `has()`, logging, the mod's own settings, `longshot/permissions`, `longshot/dev`, `longshot/time`, `longshot/files`, the `frame` event, and `stopping`.

### Grants

- The game asks the player in its own window: when a mod is turned on, when a mod that is on lacks a grant (a new version that asks for more among them), and when a mod requests an optional one.
- Grants are kept in the profile's `profile.json`, in the mod entry's `"granted"` array. The unsafe tier's (`memory.read`, `memory.write`, `hooks.unsafe`, `exefs`) are kept in `trust.json` beside it, which a confined game cannot write; its yes to one of those lasts the run.
- A test setup may write `"granted"` by hand: `{ "id": "local/heart-log", "path": "mods/heart-log", "on": true, "granted": ["state.read"] }`.
- A mod whose `permissions` are not all granted does not start. A call without its permission throws `PermissionError`, which names it. A name in `"granted"` that the manifest lacks is not given.
- `Longshot.exe mod allow [id] [--grant PERMISSION]` opens the builder's window to accept a mod's code and unsafe permissions. Only the player's Accept writes anything.
- A changed `mod.toml` takes effect at the next start.
- Neither the game nor the builder reads `mods.json` or `longshot_mods.txt`.

### Older builds

This section held a table from upstream commit `563ca4e5`. In that period the manifest was `mod.json`, and grants were in the mod list `mods.json`. On the `modding-with-editor` build, `longshot mod allow` wrote `<game>/dev/mods.json`, and `longshot mod restart` did not re-read `mod.json`. Of what that table named, `romfs.provide` is not in the current schema, and `stopping` now belongs to `longshot`, not `longshot/lifecycle`.

The **Mod permissions** panel, **Pre-grant in mods.json**, and the lighting-capture mod's manifest check described here before were parts of Forge's web editor, removed in `a6e425e`. Forge now writes no grants. It puts `content.add` (with `multiplayer = "all"`) in a manifest it writes for a music content module, and `gfx.textures` for textures (`ModOverlay.cs`, `LongshotManifest.cs`); both match the rules above. `LongshotManifest.For` still looks for `mods.json`, only as one sign of a game folder for a build from before profiles.

## Godot spike

The native viewer in `godot/` does not add a format. It ports the readers already described above (BYML, SARC, zstd dictionaries, BFRES 10 / FMAT `0xB0`, meshlets, BNTX block-linear, TSCB / `.hght`). Longshot was checked again before the texture search changed: `content.model` is in `has()`, `gfx.textures` is not, and both are in-game APIs. `docs/modding/assets.md` still says the material's texture name is a file under `Tex/`. The viewer also opens `Model/<prefix>.Tex.bfres`, which that page does not describe. The spike never launches the game. See [godot-spike.md](godot-spike.md).

The project generator in [godot-project.md](godot-project.md) uses those same readers. It writes the FSKL bind pose (bone name, parent, local translation, quaternion or the Euler flag `0x1000`, scale) into a Godot `Skeleton3D`, and it reads FSKA into that skeleton's `AnimationPlayer`. Longshot was checked first: `content.model` is a static model plus `Tex/` textures, `has()` has no animation getter, and `gfx.world` / `gfx.shader` are in-game. Nothing published there returns curve keys. The FSKA layout below is the public Switch header used by BfresLibrary for major 9 and 10 (file index at `0x58` / `0x60`, an 80-byte `FSKA` header, a 56-byte bone track, a 48-byte curve). Version 10 keeps those outer headers. Retail v10.4 also uses compact curve keys, described below. The original checks used a hand-built linear translation. Material (`FMAA` / `FSHU`), bone-visibility, and shape curves are not read. Playback is stored at 30 frames per second, which was not measured on a retail file. Cubic keys are sampled as Hermite (value, out-slope, in-slope) and Godot then plays those samples linearly.

A texture name that misses an exact `Tex/<name>` file is also opened when a shorter file stem (at least 6 characters) sits inside the name, or the name's stem sits inside the file. That covers a loose `.bntx`, a pack member, and a `Model/*.Tex.bfres` companion. The first image whose name matches, or whose name contains both the stem and `Alb`, is the one used. At most eight files are opened. `CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb` can live in `Tex/CmnTex_Rock.bntx`. That rule matches the preview's bundle search. It was not counted in a retail `Tex/` listing.

BC4 (`0x1D01`, 8 bytes a block) and BC5 (`0x1E01`, 16 bytes a block) upload as RGTC. They are still not albedo. A `.mate` blend byte other than 0 or 0x7f is that byte over 255, and 0x7f alone is halfway; the chosen index stays on material A unless the weight is 128 or more. A gyaml ending in `_DropFixed_<digits>`, `_<digits>`, or a single trailing letter (the remainder at least 8 characters) is also looked up without that suffix, and `Pack/Actor/<stem>.pack` is opened for each of those stems. `Land_Graveyard_Plants_A_08` therefore tries `Land_Graveyard_Plants_A` and `Land_Graveyard_Plants`. That suffix rule was not counted in a retail `Model/` directory. `HrlField_Note_15`, a name containing `AppearPoint`, and `MiniGame_Supporter` are markers and are not drawn. A `Land_` plant is not a marker.

A model whose every part has no UVs and no texture name, and whose largest part spans 8 m or more, is a terrain proxy (`KokiriForest_01`). A single part with no UVs, a span of 8 m or more, and a thickness of at most `max(1 m, 4% of the span)` is a flat untextured slab (the field sheets the 24-vertex bounds box missed). The omit line names the gyaml, the shape, and the material. A part that has UVs stays, so a cliff that is only missing `CmnTex_*` is still drawn.

One behaviour is worth stating next to the version-10 material notes. `sample_v10_bfres` stores the sampler count at FMAT `+0xA2` and the texture count at `+0xA3`. Longshot `host/bfres_edit.c` reads the texture-name count from `+0xA2`. The C# reader takes the longest real name list among `+0xA2`, `+0xA3`, and the sampler dictionary. That is the rule the synthetic v10 fixture passes. It is not a new retail measurement.

### What the readers rely on

No new retail layout was measured for the Godot spike or the Godot project generator. The FSKA section below is the public Switch v9+ header, checked with a hand-built clip, not with a retail file. The native reader uses the layouts already written up, and these:

BFRES here is little-endian Switch, version word major 10 (`0x000Axxxx`). Version 10's FMDL has the material array and then the material dictionary, with no reserved qword between them. `+0x48` is a different pointer. FMAT is `0xB0` bytes. Name is `+0x08`, texture-name pointer array `+0x20`, sampler dictionary `+0x38`, render-state string array `+0x40`. The byte at `+0xA2` is the texture-name count in Longshot's editor (`host/bfres_edit.c`). Files written as samples store the sampler count at `+0xA2` and the texture count at `+0xA3`. Render-state slot 10 is cull (`front` / `both`), slot 11 is the alpha mode.

Vertex attributes carry a big-endian ushort format id at `+8` (`_F32_3` is `0x0518`, `_F32_2` is `0x0517`, `_SN10` is `0x020E`, `_UN10` is `0x000B`). Snorm8 divides by 127. `0x0209` is two such numbers; one shape in the dump uses it (a cracked-glass piece of `Land_HrlCity_SceneConnectProp_A_01`). SN10's sign bit is `0x200` and the scale is 511. UN10 divides by 1023. `_i0` holds palette slots, as stored integers and not 0–1 colours. A model with more than 256 slots stores them in 16 bits. See [bone indices](#bone-indices-and-the-shapes-bone-table).

Godot 4.7 sizes a compressed mip chain through 1×1, and each level is at least one block, including 2×2 and 1×1. It counts `floor(log2(max(width, height)))` extra levels: 341×341 BC7 is 158416 bytes, 512×512 DXT1 is 174776, 171×171 DXT1 is 20040. A chain that stops on the first level that fits in one block is 8 or 16 bytes short of that. Those lengths come from Godot's error text, not from counting offsets in a retail BNTX.

Packed meshlets are BFRES `0x000A0400` with FSHP flag `0x10`. The bit layout is the one NupExplorer published. Skin count other than 0 is not decoded.

FSKA, for BFRES major 9 and 10, is the public Switch layout. The file's skeletal-animation values are the u64 at `0x58` and the dictionary is the u64 at `0x60` (absolute). Each clip is 80 bytes and starts with `FSKA`. Flags are the u32 at `+0x04`. Then seven u64s: name, path, bind skeleton, bind-index array, bone-anim array, user-data values, user-data dictionary. `+0x40` is the frame count (i32), `+0x44` the curve count, `+0x48` the baked size, `+0x4C` the bone-anim count (u16). Loop is flags bit 2. `(flags >> 12) & 7 == 1` means Euler XYZ; otherwise the rotation is a quaternion. A bone track is 56 bytes: name u64, curve array u64, base data u64, 16 reserved bytes, flags u32, then the begin-rotate / begin-translate / curve-count / begin-base-translate bytes and the curve start i32. A curve is 48 bytes: frame offset, key offset, flags u16, key count u16, anim-data offset u32, start / end / scale / offset / delta floats. Frame type is flags bits 0–1 (float, signed Q10.5, byte). Key type is bits 2–3 (float, int16, sbyte). Curve type is bits 4–6: 0 is cubic (four elements: value, out-slope, in-slope, delta), 1 is linear (two), anything else is a step (one). The value is `offset + key[0] * scale`, and a scale of 0 is treated as 1. Cubic slopes are multiplied by the frame span and evaluated as Hermite. Anim-data offsets: scale `0x04` / `0x08` / `0x0C`, translate `0x10` / `0x14` / `0x18`, rotate `0x20` / `0x24` / `0x28` / `0x2C`. Base data (flags bit 3 scale, bit 4 rotate, bit 5 translate) fills channels that have no curve. Bind indices are one u16 per bone track. This was not measured on a retail FSKA. `FMAA`, visibility, and shape curves are not read.

Skin weights are stored beside the positions. Skin 0 puts weight 1 on the shape bone (`0xFFFF` means none). Skin 1 and above read `_i0` and normalize `_w0` (a U8_4 weight is the byte over 255). Skin counts 5-8 also read `_i1` and `_w1`. `_i0` is a slot, not always a skeleton bone. The FSKL matrix list is smooth entries first (u16 at `+0x3A`) and rigid entries after them (u16 at `+0x3C`), which is the order BfresLibrary publishes. FSHP keeps a separate skin-bone table (the u64 after the mesh array, major 9 and up). The shape table lists bones, and reading each index through the palette lands inside it ([bone indices](#bone-indices-and-the-shapes-bone-table)). Only a file without that proof has the other readings (raw index as a bone, shape table, rigid half) scored by posed bounds. A skin-count of 0 or 1 stores the vertex in that bone's space and is baked into model space when the bone has a rigid-matrix index. A smooth vertex (skin count 2 or more, or a bone with rigid index -1) stays in model space so the rest pose does not move it a second time. Bone flag `0x800000` is segment-scale compensation (`T * inverse(parentScale) * R * S`); that is folded into the Godot rest locals and into the clip keys. Godot's formula is `poseWorld * inverse(restWorld) * vertex`, so a wrong index looks correct at the bind pose and explodes once a clip moves the bone the index actually names. `ocarina-forge-godot skin-check <dump>` walks every catalog model and prints the ones whose posed extent grows past three times the rest extent, whose rest vertices sit more than 1.25 m from the bone they name, or whose indices fall outside the skeleton. A small accessory on a large skeleton can trip the distance check, as can any large static map piece. The viewer still draws the baked mesh and does not play the curves.

BNTX BC7 is `0x2001` (UNORM) or `0x2006` (sRGB). The blocks are the same; the sampler's colour space is not. 16-byte blocks on Switch 2 use a different GOB order from Tegra X1: bit 5 is y1 and bit 6 is x0. BC1, BC4, and 4-byte height samples stay on Tegra X1. A desktop upload should keep BC7 compressed. BC4 is `0x1D01` (8 bytes a block, one channel) and BC5 is `0x1E01` (16 bytes, two channels). Neither is an albedo.

TSCB: world scale is the float at `+0x10`, height scale at `+0x14`, tile count at `+0x38`, and `+0x78` is a relative u32 to the tile table. A tile stores centre x, centre z, and edge, and the name at `+0x60` (relative). `.hght` starts with `TARB` when wrapped; the u16 at file `+10` is the header size and the rest is zstd. Unpacked, `+0x2C` is a relative offset to the height block and `+0x30` is its size. The grid is 260×260 float32, row along z, with two samples of border before the tile's 257 and one after. A block whose size is exactly `257*257*4` is linear and has no border. Otherwise it is block-linear, log2 4. An exact 0 is a hole, not ground at the origin.

A banc actor is one `Actors` entry: `Gyaml`, `Hash` (u64), `Translate` and `Rotate` and `Scale` as `[x,y,z]` or `{X,Y,Z}`. Rotate is radians, extrinsic XYZ (`Rz·Ry·Rx`). `Ry` of +90° takes local +X to world −Z. Placement for the field is `Banc/HyruleField/HyruleField_Child_Static.bcett.byml` plus the `_Dynamic` sibling. The terrain scene name and origin are `TerrainSceneName` and `TerrainScenePosition` on `Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml`, following `$parent` (strip a leading `?` and `Work/`, `.gyml` to `.bgyml`, try `.zs`, at most 8 deep).

### A mod's animation file (Longshot `mod anim`) and Godot's glTF

Longshot's `mod anim` (`game/crates/modtool/src/anim.rs`, read at `main` `34c23bfc6`) writes a BFRES 10.4 with no model and FSKA clips of flags `0x2200` (`| 4` looping, one flag for the whole file). Bones are bound by name (bind index `0xffff`). Scale and translation are one curve each of x, y, z (bits 6-8 and 13-15; Hermite keys: a value and its slope), only where they move. **A rotation is one curve of whole quaternions** (bit 12, offset `0x20`). Frames are 1/32 frames in 16 bits. Forge's `FskaReader` reads the clip and bone names of such a file, and since 2026-12-24 that rotation curve too. A clip turning a bone 1 radian about y read back as rest and as an x wobble at half frames (2026-12-18), while the glTF it came from held the right quaternions. So Forge's read back of an export checks names only, and the clips are seen in Godot, not from the written file.

**A bone says whether its rotation is a quaternion** (found 2026-12-19). In the game's own files, bit `0x00100000` of a bone animation's flags (the u32 at `+0x28`) is set on exactly the bones whose rotation is a quaternion: a quaternion base value, at most one rotation curve of four floats a key (curve flags `| 0x80`, target `0x20`), and the byte at `+0x2D` 4. A bone without it has Euler XYZ angles: a base of three angles and `1.0`, up to three curves (targets `0x20`, `0x24`, `0x28`), the byte 6. The clip's mode (`(flags >> 12) & 7`: 1 in the game's 16,658 ordinary clips, 2 in its 6,217 cutscene clips `Dm_*`) does not settle it: a mode-2 clip mixes both kinds of bone. `mod anim` writes every rotation the quaternion way but, before MagicBeanDev/Longshot#4344, without the bit, and the game turned those bones as Euler angles (a character tipped over; two runs, 2026-12-19). Forge's export sets the bit (`ActorAnimations.MarkQuaternions`). Forge's `FskaReader` reads both forms since 2026-12-24; before, it took a mode-2 clip's angles for quaternion parts and showed such clips wrong. They are not only `Dm_*`: Link's `Wait` is one. All 11,260 quaternion curves of the 1,509 animation files hold unit quaternions.

Godot 4.7's glTF exporter (`GLTFDocument.AppendFromScene`) writes a `Skeleton3D`'s bones as glTF nodes, with no skin when no mesh uses them, and a bone track as a channel on that node. It renames a node whose name is taken: a bone `Root` under a scene root `Root` became `Root2`. So Forge's export root has a name no bone has. Godot's importer makes a `Skeleton3D` only of joints a skin binds. Joints of a file without a skin come in as plain `Node3D`s, and their tracks name the node path (`Root/Skl_Root/Spine`, no subname).

### Standalone actor animation and Field cliff albedo

The local dump confirms that `Actor/<actor>.engine__actor__ActorParam.bgyml` inside the actor pack can point from `Components.AnimationRef` to `Component/AnimationParam/*.bgyml`. Each `AnimationResources` row names a `ModelProjectName`, which resolves to `Model/<project>.anim.bfres.zs`. The child Epona component points to `Animal_Horse_Epona_Adult_Animation` with `IsRetarget: true`. Its model-specific `Animal_Horse_Epona_Child.anim.bfres.zs` contains one model-pose clip. Cow points to `Animal_Cow_Animation`. Forge binds FSKA tracks to the model by name. The ASB plays clips by name, as described in [Longshot's animation asset docs](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/assets.md). Forge does not evaluate the ASB or apply the game's retarget scale.

`Tex/CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb.bntx.zs` is a loose 1024×1024 image in BNTX format `0x3106` (sRGB ASTC 6×6). The earlier C# lookup found the file but discarded it when decoding rejected that format. The Godot generator and viewer now decode these blocks on the CPU before the BC7 transcode.

### Actor mesh winding, weights, and compact FSKA curves

Godot treats clockwise triangles as front-facing. The Cow's vertex normals agreed with the original BFRES counterclockwise triangle orientation on all four surfaces. The native project writer swaps two indices per actor triangle to preserve exterior faces in Godot without negating the normals.

FVTX `_i0` formats `0x0302`, `0x0309`, and `0x030B` store one, two, and four unsigned byte palette indices. Cow uses the one- and four-byte forms. Child Epona also uses the two-byte form and has surfaces with a second four-influence bank in `_i1` and `_w1`. The importer normalizes both banks together and uses Godot's eight-weight surface format when any vertex uses the second bank.

In the local v10.4 Cow and Epona animation files, curve flags include `0x4000` for the compact key layout. A `0x0400` curve uses the frame multiplier at `+0x20`. Quantized value keys are unsigned and expand as `value = raw * float(+0x24) + float(+0x28)`. Quantized cubic data starts with two floats for slope scale and offset, followed by one interleaved value and slope per key. The same slope applies on both sides of a key for Hermite interpolation. This agrees with the public Switch 2 Toolbox curve reader. Godot stores the sampled result as linear keys.

### Child and adult Epona animation sources

The child actor pack's AnimationParam marks `Animal_Horse_Epona_Adult_Animation` as a retarget resource. Its `RetargetScaleRef` points to `Component/RetargetScale/Animal_Epona_Child.engine__component__RetargetScale.bgyml`, which lists a separate three-axis scale per clip. For example, `Wait` has `[0.62, 0.62, 0.58]`. This is an observed source parameter. The exact game retarget algorithm has not been reproduced.

Forge's child Epona scene uses the child model's pose clip from `Animal_Horse_Epona_Child.anim.bfres.zs` and three child-specific clips from `Dm_MelodyGet_Epona_Animal_Horse_Epona_Child.anim.bfres.zs`. Adult Epona uses its own animation resources. The two Godot libraries are generated from distinct files.

In the child cutscene clips, `Root` stays at the local origin while `Skl_Root` carries translation. In Godot, the longest measured `Root`–`Skl_Root` link was 13.06 m in `C04-Animal_Horse_Epona_Child-A-0-St` compared with a rest length of 0.95 m. The link reflects authored movement of the body hierarchy.

### Malon atlas UV orientation

In the v3.2.0 Child and Adult Malon BFRES files, `Mt_Leather` uses the corresponding age's `Mt_Cloth_*_Alb` atlas through `_a0`. `Mt_Face` and `Mt_Face_Eyelid` use that age's `Mt_Face_*_Alb`. These are the authored bindings. With the generated Godot images, Child Malon's original `_u0` coordinates sample the boot leather, face, and hairline in the expected parts of the atlases. Applying `1 - V` instead sampled cloth on the boots and placed the hairline across the face. The native model writer and viewer now preserve source UVs. Terrain's shader UVs are generated from world coordinates and retain their existing orientation.

### Kaepora skin palette and shared animation clips

`Npc_Kaepora` and `Npc_Kaepora_LakeHylia` use the same `Npc_U_Kaepora` BFRES rig and the same two external FSKA sources. The model has 211 bones with 199 smooth and 2 rigid matrix slots. Several weighted surfaces use vertex index values above the end of their FSHP bone table. For example, the feather mesh has 113 table entries and weighted indexes as high as 196. The matrix palette can resolve those indexes. Mixing shape-local lookup for the low indexes with palette lookup for the remaining indexes caused stretched triangles.

The indices are palette slots; the table lists the bones those slots name, which is why an index can lie past the table's end ([bone indices](#bone-indices-and-the-shapes-bone-table)). Forge gives every rig separate mutable animation tracks before scale compensation, for external clip files and for the models that share one file. The cached decode stays in source form, so animation binding and compensation are independent of which actor uses a clip first.

### Bone indices and the shape's bone table

Measured on 2026-11-29 over every model the catalog finds in the dump (6,409 models, 5,546 skinned shapes), and read again through Godot 4.7.2 for a few.

- `_i0` and `_i1` formats are `0x0302` / `0x0309` / `0x030B` (one, two, four unsigned bytes) and `0x030A` / `0x0312` / `0x0315` (one, two, four unsigned 16-bit numbers). The 16-bit forms are used when the matrix palette has more than 256 entries (13 models). One shape can use `0x0315` for `_i0` and `0x0312` for `_i1`.
- For every weighted influence, one-influence and smooth shapes alike, `palette[index]` is a bone in that shape's FSHP skin-bone table (the u16 list at FSHP `+0x20`), and each shape uses all of its table. There were no exceptions and no index past the palette. This fixes the meaning of the index. The index is not a position in the shape table, and not a bone number.
- One-influence shapes only name bones that have a rigid-matrix index, and smooth shapes only bones that have a smooth-matrix index.
- Five files, all `.bfres.mc`, are not read: `Enemy_DeadHand`, `Item_Hookshot_Body`, `Item_Hookshot_Chain`, `Npc_Gerudo_GEN_001`, `Npc_Hylia_WU_Impa`.
- Segment-scale compensation: a compensated bone's local transform cancels its parent's scale, so a clip that rescales a parent needs a track for each compensated child, whether the file has one or not. `Player_Adult_1st` (13 bones, sleeves among them) and nine clips of `Npc_Kokiri_WC_Saria` (eyelids among them) rescale a parent without a child track.
- The 510 `Model/Npc_*.anim.bfres` files hold only compact cubic curves. The second number of a key fits a slope per frame: over 41 million keys its ratio to the neighbouring keys' finite difference has a median of 0.99.
- A clip that has no track for a bone leaves the bone at its rest pose. `Npc_Gerudo_GEU_Ganondorf_Child_1stModelPose` is, despite its name, 2,400 frames of movement. A mesh that spans both hands changes size by 4 times in it, which `skin-check` reports as posed bounds growing.

### Hyrule Field age variants and placed actors

The v3.2.0 dump has a Static and Dynamic BCETT bank for each age. Child has 6,171 actor records across its two banks and Adult has 6,236. Only 34 actor hashes appear in both age variants. Matching model keys and transforms can still describe different placements when fields such as `Links`, `Rails`, `Presence`, `Name`, or `Dynamic` differ. The importer compares the original BYML records and permits differences in the actor's `Hash`, `SRTHash`, and `Phive.Placement.ID` for unambiguous pairs. Common nodes retain both sets of identifiers. For Hyrule Field, named landscape and object placements provide area anchors. Forge uses a 70 m cutoff, with vertical differences weighted twice as heavily as horizontal differences.

### Water planes without a color map

`Obj_LakeHrl_WaterPlane_A_08` and `Obj_WaterPlane_Field_A_01` resolve to `Land_WaterPlane_A.Land_WaterPlane_A_02.bfres.zs`. Its `Mt_Water_Front` and `Mt_Water_Back` sheets each have 676 vertices and lack UVs and an albedo binding. `Land_ShallowWaterPlane_A_01` likewise has an untextured `Mt_Water_Front` sheet. Forge keeps the visible sheet and assigns the shared Godot water material. In the Zora waterfall model, `Mt_Rock_HrlField_ZoraWaterfall_A` uses a rock color map and is distinct from the actual `Mt_Water` sheet.

### Great Fairy Fountain HDR texture

In the v3.2.0 dump, `Tex/Cube_GreatFairyFountain_SkyDomeHdr_A_Hdr.bntx.zs` contains a single 3072 × 1536 BC6H image in format `0x1F0A` with twelve mip levels. The BRTI array count is one. Godot saves the unsigned variant as `Image.Format.BptcRgbfu` and uses `Image.Format.BptcRgbf` for signed `0x1F05`. A texture the Godot image writer cannot represent uses the material fallback, and the generator records the texture and format in the build log.
