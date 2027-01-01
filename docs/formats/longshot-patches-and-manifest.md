# Longshot patches, manifest and permissions

## Longshot text patches

Read from Longshot's `mod-api` branch at `5c1cd9f5b` (2026-11-28): [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md), `game/crates/content/src/patch/parse.rs`, and `text/tags.rs`.

A `texts` patch has `target` (the `Mals` archive), `file` (the message file in it), optional `create`, and `texts`, a list of `{ "op": "set", "label", "text" }` or `{ "op": "remove", "label" }`.
A patch file is under 1 MiB with at most 10,000 ops, a label 1 to 255 bytes, and a text at most 16,384 bytes with no control character but the line break.
A tag is `{tag:<group>.<type>}`, `{tag:<group>.<type>:<hex>}` with 1 to 255 parameter bytes, or `{/tag:<group>.<type>}`.
`{{` and `}}` are braces.

That branch's `content` crate was built outside the game and given Forge's patches for every line of the 16 archives with one character appended: 8,368 patch files parsed, every op applied, and all 330,309 texts came out byte for byte as expected, 217,835 of them with a brace form.
Seven lines cannot be written because a `201:10` tag holds more than 255 parameter bytes; those shown were in `pl_PL`.
No game run has loaded one of Forge's text patches.

The same branch loads a player's mods only from the profile's `mods` folder, in the order of `profile.json`; the game folder's `mods` is not read.
A folder with a `mod.json` (or `mod.toml`) there is a mod, at `mods/<owner>/<name>/` of its id or directly in `mods`.
The `editor-mod` build `806715ede` reads the game folder's `mods`, and its `host/mod_text.h` writes no control tags.
Newer `mod-api` builds read only `mod.toml` (next section).

At `816d23549` (read on 2026-11-30, not tried in the game) the loader finds a player's mods in the profile's `mods/` and in the development mods that `LONGSHOT_DEV_MODS` names.
`Longshot.exe mod run [folder]` links that one folder in for the run, switched on and not written into the list.
The game folder's `mods/` is not read (`game/crates/api/src/loader/mod.rs`, `find_player_mods`; `docs/dev/reference/mods.md`).
The same commit's `docs/modding/scripting.md` says `mod run` loads each folder of the game folder's `mods` instead; `game/crates/modtool/src/cmd/run.rs` and `tools.md` say the folder given, which is what is recorded here.
The scan goes four levels deep and skips names that start with `-`, `_`, or `.`.
A folder with a manifest directly in `mods/` may hold any id; deeper, its path must end in `<owner>/<name>` of its id.
`scripting.md` says that of two copies of an id, the one at that path wins.

## A nightly build that did not apply typed patches

Seen on 2026-11-29 on Windows.
One profile held two mods made of typed patches, both switched on, which `mod-api` `816d23549` reports as `loads`.
Played from Longshot Launcher `nightly-244-6bc3e1af`, with game version `nightly-939-cb0a2763` (source `f1864114`), nothing from either mod showed.

- The log, `LongshotLauncher/logs/last-launch.log`, has `mods: no list yet (.../mods.json): every mod is on, in the order of the folders' names`, then `mods: <folder>: 0 RomFS files` for each mod, and no line about a patch.
  That build did not read the profile's `mods` switches, and took nothing from a mod without `romfs/`.
- Its `longshot.exe` holds no `mod.toml`, `GameDataList`, `gfx.textures`, or `content.add` text, so it appears to have no typed patches.
  Its source was not read.
- The launcher added `version` and `last_played` to the profile's `profile.json`.
  The `mod-api` builder only reports `version`, and still listed both mods as `loads` afterwards.

## Switching a mod on

Read on 2026-11-29 from `mod-api` `816d23549`, and seen in runs on Windows that day.

- A `profile.json` entry for a mod added by hand is `{ "id", "path": "mods/<name>", "on" }`, and the path is one folder name (`api/src/loader/source.rs`).
  A mod at `mods/<owner>/<name>` is found and loads its manifest, but no entry can name it.
- A confined game does not write `profile.json`: it asks the builder (`set_mods`), and sends only the mods the file already names (`api/src/loader/state.rs`).
  The builder refuses an ID it does not have (`launcher-profile/src/mods.rs`).
  So a new hand-added mod switched on in the game is dropped: the log says the file changed and the mod applies at the next start, and the next start has it off.
- On Windows every **Restart now** goes through the builder (`longshot-game/src/rebuild.rs`), which then builds the game again before starting it (`build-driver/src/play.rs`, reason "the game asked for a build").
  With a builder made from source the update log showed the whole build starting again for a change of patch files only.

Read again on 2026-11-30 at the same commit, source only (the **Restart now** point was not re-checked):

- An entry's `path` still takes one folder name, `mods/<name>` (`loader/source.rs`; `manifest.md` says the same of a mod added by hand).
- The loader matches entries to the mods it found by id, though.
  It applies each entry's `on` to the mod of that id whatever its `path` (`loader/mod.rs`, where the list orders the rows), logs nothing about an entry with neither a `path` nor a `version` and `hash` when a mod of its id was found (`find_sources`), and writes such an entry, with no `path`, for a two-deep mod it adds to the list (`loader/state.rs`).
  So an entry `{ "id": "owner/name", "on": true }` should switch a mod at `mods/<owner>/<name>`, which "no entry can name it" above does not allow for.
  This was not tried, and how the builder and launcher treat such an entry was not checked.
  `mods/<name>` remains the form known to work.
- A confined game still sends the builder only the entries the file already has, with their grants other than the unsafe tier's, and the builder refuses an ID it does not have (`launcher-profile/src/mods.rs`, `set_mods`).

## First in-game results for the newer patches

2026-11-29, `mod-api` `816d23549` on Windows, reported by the owner from a mod Forge exported, with another Forge mod on in the same map: a `placements` `remove` took the banner out of the Market, `set` of `Dynamic/Drop__DropActor` on 20 pots changed what they drop (green to red rupees), and the other mod's added actors still showed.
The removed banner's collision stayed (see "Removed placements keep their baked collision").

An added placement of an actor foreign to the map: the owner reported on 2026-11-30 that an enemy added to Hyrule Castle, where the game never places it (`Enemy_Peahat_Larva`), had its animations and collision, could hurt the player, behaved normally, and could be killed.
It was a plain `add` in the static file, with a position, rotation, and scale and no `Dynamic`.

## A mod's own files and its patches

Read on 2026-11-30 from `mod-api` `816d23549` (`game/crates/content/src/merge.rs`) and `editor-mod` `806715ede` (`host/romfs_merge.c`).

- A mod's patches of a file apply to the file the mods serve, its own `romfs/` copy included.
  Only a whole file (or a member, or a pack's copy that changes the member) of a mod **lower** in the list drops the patches.
  Both versions test `patch layer < file's layer`.
- `romfs/<archive>.zs/<member>` puts one member into that archive, and into every other pack under `Pack/` that carries a member of that path.
  Archives outside `Pack/`, such as `Mals`, are not searched, so a message file goes only into the language named.
- A `rails` patch adds 2 to 256 points a rail (`patch/parse.rs`, `RAIL_POINTS`); for more, see [below](#a-rail-of-more-than-256-points).
  Whether the game itself has a limit is not known.
- Longshot's `mod check` on a mod with a message file under `romfs/` reports no problems and warns that such a file must never be shared.
- The map copy Forge wrote for a `mod.json` mod (a grown rail and the walker's reference to it) held the same 552 list entries as Longshot's patch code made from the `mod.toml` export of the same edit.
  No game run has loaded one of Forge's copies.

## A binary patch of a game file (`.lspatch`)

Read on 2026-12-26 and 2026-12-27 from v4.2.0, v4.3.1 and nightly-1947 `79fb28a8`: `docs/modding/lspatch.md`, `game/crates/content/src/binpatch.rs`, `asset_patch.rs` (nightly), `merge.rs`, and `game/crates/api/src/loader/mod.rs`.
**Seen in the game:** camera files patched this way (nightly-1759), a model as an alias with a patch over it (2026-12-20), and a game map's collision (`.bphsc`) by such a patch (2026-12-27, nightly-1947).
**Not seen in the game:** everything else here.

**What it patches.**

- `romfs/<game path>.lspatch` makes the file at that path; a `.zs` in the path stays in the name.
- For a `.zs` file the difference is of the **decompressed** bytes, for any other of the bytes as they are.
  Longshot writes the result as a zstd frame of raw blocks into `modcache/files/`.
- The file must lie directly in the RomFS.
  One file of a pack (`romfs/<pack>.zs/<member>`) cannot be patched, only the whole pack.
- It is applied first, onto **the game's own file**, never onto what another mod serves.
  The length and SHA-256 of the original and of the result are checked at each start.
  With another original the patch is not applied, the log says so, and the path is served as without it.
- The result may be up to 256 MiB, and the resource size table is fitted after it.

**What it does beside other mods.**

- The result is the mod's version of the file, as if the mod held it whole.
  Of a plain file, the mod last in the list wins; archives that several mods have are merged member by member.
- Typed patches (`patches/*.json`), the mod's own and other mods', go onto the result.
  A mod lower in the list whose version is whole or an `.lspatch` drops the typed patches of the mods above it.
- With both the whole file and its `.lspatch` in one mod, the whole file is served, and the log says so.

**Over an alias.**
`alias({ from, to })` with `romfs/<to>.lspatch` applies the patch to the alias's copy, so the patch is made against the game's file `from`.
The game need not have a file at `to`: this is how a new map's changed collision needs no whole file.
Typed patches of `to` apply after it.

**Versions.**

| What | First in |
| --- | --- |
| `alias` | nightly-1427 |
| `.lspatch`, and over an alias | v4.2.0 (nightly-1446, over an alias nightly-1669) |
| Version 2, with 1 to 16 named sources (feature `content.patch.assetSources`) | nightly-1921; in no stable release |

Forge writes version 1.
For the collision of a blank map with one room of the Well, version 2 with the Well's file as a second source would save little: 67,139 bytes in place of 83,968.

**A pack or a message archive** is not patched by Forge though it could be, as a whole file:

- From v4.3 a mod's change of a whole pack also goes to the other packs that hold the same members, all of it or nothing.
- Longshot serves its own PC wording of a text archive (`texts.rs`) only where no mod has a file of its own at that path, and an `.lspatch` of it is one.

**A data file** (`.byml`) is better patched with `ops`.
Of 32 of the game's files that Forge read and wrote again unchanged, 18 came out byte for byte; the map files (`.bcett.byml`) did not, and an `.lspatch` of one held 38 to 54% of the file.

**Checking one without the game** (nightly-1947's builder, each run on Forge's own patches on 2026-12-27):

- `mod check <folder>` checks the head of each patch.
- `mod --profile <profile> asset status --mod <folder>` says whether each fits the owner's file.
  Over an alias it says "no game file", as it does not look at aliases.
- `mod --profile <profile> asset extract <path> --patch <patch.json> --mod <folder>` writes what a typed patch makes of the owner's file.
  The `profile.json` must name the game's folder (`"game"`).

## An entry with no name in an `ops` patch

Read from the same sources; the refusal was also seen from nightly-1947's `mod check`.

A path with an empty part is refused, and one refused op refuses the whole patch file.
So an entry whose key is the empty string cannot be named, such as a map's default start point in `StartPos` (`/<map>//Trans/0`).
Forge writes such a map's list anew (`PatchDiff.cs`):

1. `add` `/<map>.forge` `from` `/<map>`, a copy of the list put aside.
2. `set` `/<map>` to the changed entries, the one with no name among them.
3. `add` `/<map>/<name>` `from` `/<map>.forge/<name>` for each other entry.
4. `remove` `/<map>.forge`.

`from` is first in v4.3.0; an older Longshot refuses the file.
Longshot's own code (nightly-1947, `mod asset extract`) made the same values and types of it as the whole table Forge wrote before, with the default start point moved in 45 maps.
An entry that another mod's patch added to the list before is not copied back, so it is lost.

## A rail of more than 256 points

Read from v4.2.0, v4.3.1 and nightly-1947 (`patch/parse.rs`, `patch/apply.rs`), and tried with nightly-1947's builder outside the game on a rail of 300 points.
Seen in the game with one of that length (2026-12-27).

A `rails` `add` is refused with more than 256 points, but a `set` of the rail's `Points` has no such limit, and the types of the points are put right after either.
So a longer rail is an `add` with its first 256 points and then `{ "op": "set", "hash", "path": "Points", "value": [every point] }`.
The patch file must stay under 1 MiB.
The result had the same values and types as the whole file that Forge wrote before.

## How Longshot applies patches

Read from `mod-api` `816d23549` (`game/crates/content/src/patch`, `merge.rs`, `evfl.rs`).

- A patch file is under 1 MiB and has at most 10,000 ops of one kind.
  The patches of one target apply by the mods' order and then by the patch file's path, so one mod's files apply in name order.
- A new JSON number becomes an int, an int64 or uint64 when too large, or a float when written with a fraction or exponent.
  A `set` of a single value keeps the type the file has unless `type` names another; a `set` of a list or dictionary replaces it with the inferred types.
  Only a `set` (and a key `add`) can name a type.
- `placements`: `add` takes a whole placement, and its `Translate`, `Rotate`, and `Scale` become floats and `SRTHash` a uint.
  `set` needs the path to exist.
  `remove` takes only the hash and leaves references to it.
  `set` with `link` or `rail` adds or replaces the reference to the same kind of target and grows `MoveRadius`; both ends are in the same file.
- `rails` `add` types each point's `Hash`, vectors, distances, and `WaitFrame` itself; other numbers are inferred.
- `rows` `set` needs the path to exist inside the row.
  `add` puts the row at its sorted place.
- A `flow` patch adds action events and bool-flag branches to a flow, using actors and actions the flow already has.
- Checked on this PC with Longshot's own `content` crate and the dump's files: Forge's data-file patches for 1,058 to 1,447 files a run (three random runs, about 13,000 edits) applied and matched the edits, apart from two keys that were not hashes, which Forge now leaves out; map patches (removal, parameters, a copy, a link, a rail change) applied to a real bank; and the `files.md` flow example and a new flag applied to `Dm_SY_Ocarina` and the flag list.
  None of this was run in the game.

## What a manifest can ask of Longshot

Read on 2026-12-30 in `docs/modding/manifest.md` and `files.md`, `services/features.rs` and `game/modapi/schema` of nightly-2083 `e86da851`, and by the history between the releases; nothing was run.

- `requires` lists features by the names `has()` takes.
  A game without one keeps the mod off and names it; v4.2.0 has the field too.
- `dependencies = ["longshot >= 4.3.0"]` is about releases.
  A nightly counts as newer than every release, so it always passes `>=`; `<`, `<=` and `=` never let one in.
  The entry takes no prefix, and a second one of the same id is refused.
- `minNightly = 1759` is about nightlies alone, first read by nightly-1759 and v4.3.0 (MagicBeanDev/Longshot#4382); an older Longshot passes over it.
  `mod check` warns of one without a `longshot >=` beside it.
- Longshot's docs prefer `requires`, and keep the other two for what no feature names.
- A nightly's number is the count of commits on `main` from the start, less a fixed number: 936 for all of these (`git rev-list --count --first-parent`), which dates a change to its nightly.

| What | First release | First nightly | Feature |
| --- | --- | --- | --- |
| Asset patches, `.lspatch` (#3774) | v4.2.0 | 1444 | |
| `alias` (#3762) and an asset patch over its copy (#4099) | v4.2.0 | 1426, 1668 | |
| An `ops` `add` with `from` and `set` (#4098) | v4.3.0 | 1696 | |
| `prop()` (#3819) | v4.3.0 | 1755 | |
| `create` and `instance` in a flow patch | v4.3.0 | 1759 | `content.patch.flowActor` |
| `switch`, `subflow`, `entry` and `actor` in a flow patch, a content flag in an event's params: in a [conversation of the game's](../features/conversations-and-dialog.md), all but lines, flags, and a text or a value changed in place | | 1914 | `content.patch.flowCalls` |
| A new file made `from` another | | 1914 | `content.patch.from` |
| An asset patch made from several files (#4613) | | 1921 | `content.patch.assetSources` |
| The `item` op of the flag list (#4574) | | 1923 | `content.patch.flagItem` |
| A vector in an event's params, and the op `case`: something of the author's at one answer of the game's | | 1981 | `content.patch.vector`, `content.patch.flowCase` |

What Forge wrote for two whole mods of 2026-12-30 (own map, characters, items, quests, shops, a cutscene, screens) was checked against nightly-1759 outside the game: its `mod check` found no problem, and the scripts passed the type check but for the `item` op, which they ask `has()` for, and the type of a colour.

## Longshot manifest and added placement fields

Read from source on 2026-11-29: `editor-mod` `806715ede`, and `mod-api` `5c1cd9f5b` and `6c87b497`.

| Build | Manifest read | `placements` op `add` with a `path` (a new field on a placement) |
| --- | --- | --- |
| `806715ede` | `mod.json` only | Adds that key (`host/mod_patch.c`, `read_place_op`) |
| `5c1cd9f5b` | `mod.toml` or `mod.json`; a mod holding both is refused | Refused |
| `6c87b497` | `mod.toml` only; a `mod.json` is not read (`docs/modding/manifest.md`) | Refused |

- `mod.toml` needs `id`, `name` (1 to 128 bytes) and `version` (`major.minor.patch`).
  A mod that only changes files needs no permissions.
  An id half is 1 to 64 of `a-z 0-9 . _ -`, starting and ending with a letter or digit, with no two of `. _ -` together; `longshot` and `system` are reserved.
- In `6c87b497`, a folder with `romfs/` and no `mod.toml` is a plain file mod: its `patches/` still apply, and it is named `local/<path under mods>` (`game/crates/api/src/loader/mod.rs`, `find_mods` and `build_layers`).
- In `mod-api` (`game/crates/content/src/patch/parse.rs`), a placement `add` takes the whole placement and no `path`, and a `set` of a field the placement lacks fails (`its path is not in the document`).
  A patch file with an op that does not parse is refused whole.
- A key patch (`ops`) can add the field: `{"op": "add", "path": "Actors/<index>/Scale", "value": [1.0, 1.0, 1.0]}`, where the index is the placement's position in the file's `Actors` list.
  A number without a decimal point becomes an integer there.
  Placement `add`s go to the end of the list, so they do not move earlier positions; a `remove` does.

Checked on 2026-11-29: the patch reader's own source files from `6c87b497`, built outside the game, parsed all three patches of a Forge export of a real map (one placement moved and scaled, one added, one text line).
The two placement patches were applied to the dump's bank with no failed op, and the scaled actor had float `Translate` and `Scale`.
The text patch was parsed, not applied.
The manifest was read with another TOML parser, not Longshot's.
Nothing was run in the game.

### Run in the game

On 2026-11-29 the owner reported that a Forge mod showed in the game: a `mod.toml` and one `placements` patch with six whole-actor `add`s to a map's static bank, in a profile at `mods/<name>/`, switched on in `profile.json`, on `mod-api` `816d23549` built on Windows 10 with the three local fixes below.
Added `Scale`/`Rotate` fields and text patches were not part of that mod.

- A placement `add` makes whole numbers in `Translate`, `Rotate` and `Scale` floats, and sets `Hash` and `Phive/Placement/ID` itself (`game/crates/content/src/patch/apply.rs`).
- A folder holding a manifest is found up to four levels below `mods`.
  A mod with a manifest that `profile.json` does not list starts off.
- This commit reads no `mod.json`; one beside the `mod.toml` did no harm.
- Start a profile through `longshot-builder play`: the sandboxed game cannot write `profile.json` or the settings itself.

Unfixed, `816d23549` did not work with a profile on Windows.
Its own file tests are written to run under Wine.

| Fault seen | Cause | Local fix |
| --- | --- | --- |
| Start ends: the saves folder "could not be made" | `host/hos_main.c` chose the save folder before the sandbox's file layer was in, and kept the refusal | Skip that early call inside the AppContainer |
| Start ends: "the game cannot write there" | `builder/crates/build-core/src/files_windows.rs` opened a file without `FILE_READ_ATTRIBUTES`, so its own link check failed on write-only opens | `open_in` adds that right to its open |
| Profile mods reported "not in the profile" | The handle given to the game lacked that right, so `std::fs::symlink_metadata` was denied | The handle given carries it too, as `CreateFileW`'s does |

The same commit built without `LONGSHOT_ROOT` set to a plain path failed to compile: the builder found its checkout as a `\\?\` path, and the compiler did not follow includes there.

## Longshot mod permissions

Read on 2026-11-30 from `mod-api` `816d23549`: `game/modapi/schema/api.toml`, `game/crates/api/src/manifest`, `game/crates/api/src/loader/trust.rs`, and `permissions.md`, `manifest.md`, `scripting.md`, and `tools.md` in `docs/modding`.
The local checkout is `e58f22d68`, which differs from that commit only in `builder/crates/build-core/src/files_windows.rs` and `host/hos_main.c`.
Nothing here was tried in the game, and newer upstream commits were not read.

### In the manifest

- `mod.toml` has `permissions`, which must be granted before the mod starts, and `optionalPermissions`, which the mod may ask for while it runs with `longshot/permissions` `request()`.
  A name in both lists, a name twice, or an unknown name refuses the manifest.
  `native` is refused as removed.
- A `net` entry is `"https://host[:port]"` or `"wss://host[:port]"`, with a lower-case host and no path, or `"*"`.
  Each is also the permission `net:<origin>` or `net:*`, required unless `optionalPermissions` lists it.
  The two lists hold at most 64 origins together.
- `settings.read` needs `reads`, and `ipc` needs the `ipc` list of endpoints.
- A `content` module needs `content.add` in `permissions`, or `content.patch` for a module of typed patches alone.
- `multiplayer` cannot be `"local"`, its default, when either list has `state.write`, `items.grant`, `content.add`, `actors.spawn`, or `actors.remove`.
- Raw data (`romfs.read`, `memory.read`, `stats.system`) cannot be held with a way off the PC (a `net` origin, `net:*`, `net.lan`, `ipc`, `discord.status`).
  `manifest.md` also lists `session` there, which is not a permission in this schema.
- A mod that only changes files, its `patches/` included, needs no permission.
  A `textures/` folder needs `gfx.textures`.

### The permissions

The schema has 49.
`permissions.md` says what the player is told for each and which calls need it.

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
- Grants are kept in the profile's `profile.json`, in the mod entry's `"granted"` array.
  The unsafe tier's (`memory.read`, `memory.write`, `hooks.unsafe`, `exefs`) are kept in `trust.json` beside it, which a confined game cannot write; its yes to one of those lasts the run.
- A test setup may write `"granted"` by hand: `{ "id": "local/heart-log", "path": "mods/heart-log", "on": true, "granted": ["state.read"] }`.
- A mod whose `permissions` are not all granted does not start.
  A call without its permission throws `PermissionError`, which names it.
  A name in `"granted"` that the manifest lacks is not given.
- `Longshot.exe mod allow [id] [--grant PERMISSION]` opens the builder's window to accept a mod's code and unsafe permissions.
  Only the player's Accept writes anything.
- A changed `mod.toml` takes effect at the next start.
- Neither the game nor the builder reads `mods.json` or `longshot_mods.txt`.

### Older builds

This section held a table from upstream commit `563ca4e5`.
In that period the manifest was `mod.json`, and grants were in the mod list `mods.json`.
On the `modding-with-editor` build, `longshot mod allow` wrote `<game>/dev/mods.json`, and `longshot mod restart` did not re-read `mod.json`.
Of what that table named, `romfs.provide` is not in the current schema, and `stopping` now belongs to `longshot`, not `longshot/lifecycle`.

The **Mod permissions** panel, **Pre-grant in mods.json**, and the lighting-capture mod's manifest check described here before were parts of Forge's web editor, removed in `a6e425e`.
Forge now writes no grants.
It puts `content.add` (with `multiplayer = "all"`) in a manifest it writes for a music content module, and `gfx.textures` for textures (`ModOverlay.cs`, `LongshotManifest.cs`); both match the rules above.
In a `mod.toml` of the author's own it adds them to the mod's copy (`OwnManifest.cs`).
A mod has one content module, so the author's own is imported by Forge's: a module's imports run before its own lines.
A declaration Longshot refuses, such as a second `changeActor` of one actor, throws and adds nothing; not caught, it ends the whole content module (nightly-1947, `mod test`).
`LongshotManifest.For` still looks for `mods.json`, only as one sign of a game folder for a build from before profiles.
