# Longshot mapping

Forge exports a Longshot mod folder, `mods/<name>/` (`mods/<owner>/<name>/` in an older build's game folder), containing a manifest (`mod.toml`, or `mod.json` in a game folder's `mods`), typed patches, text patches for changed `.po` lines, a `romfs/` (empty unless `mod/romfs/` has files or [a change has no patch](features/export.md#changes-a-patch-cannot-say)), and whatever else [the project's mod folder](features/mod-files-and-data-edits.md#files-of-your-mod) holds. For a `mod.toml` mod, a `Scale` or `Rotate` that the original placement lacks is added by a key patch at the actor's position in the bank; see [the format notes](formats/longshot-patches-and-manifest.md#longshot-manifest-and-added-placement-fields). A patch names the original Static or Dynamic banc and identifies a placement by its 64-bit hash. Position, rotation in radians, and scale use `Translate`, `Rotate`, and `Scale`.

Shared instances resolve to the original placement hash for each age. A duplicate of a generated instance is an `add` placement with a separate ID, the original actor class, and the new transform. Longshot creates the placement using that actor's defaults. A new instance of a generated or asset library model is added the same way. A copy keeps the original's `Dynamic` values; links and rails are not copied, and baked collision only with the option below.

## What each edit becomes

| In the project | Longshot patch | Notes |
| --- | --- | --- |
| Moved, rotated, or scaled actor | `placements` `set` | A missing `Scale` or `Rotate` is an `ops` `add` by position |
| Copied or new actor | `placements` `add` | With its `Dynamic` values |
| Deleted actor, with **Remove deleted actors** on | `placements` `remove` | In `<bank>.remove.json`, applied last |
| Deleted actor with [baked collision](formats/collision-edits.md#removed-placements-keep-their-baked-collision) | `Presence` on a never-set flag: `ops` `add` by position, or `set` where it has one; `flags` `add` | `patches/forge-hidden.json` holds the flag. `mod.json` builds get `remove`, and the collision moved below the map in a copy of its files |
| Moved actor with [baked collision](formats/collision-edits.md#moved-placements-keep-their-baked-collision) | `romfs/<path>.lspatch` for each changed `.bphsc.zs` file of the map; the whole files for `mod.json` | **Move baked collision**, on unless turned off. Needs v4.2.0 or later; one mod's version of a file wins |
| Copied or new actor with [baked collision](formats/collision-edits.md#added-bodies-for-new-placements) | `add` with `SRTHash`; `romfs/<path>.lspatch`, the map's `.bphsc.zs` file with a body added | **Copy baked collision**, off unless turned on. `mod.toml` builds only. Shapes come from another map where needed. A duplicated tree and a house brought from another map were solid in the game |
| An actor's [parameters or contents](features/actor-parameters-links-rails.md) | `placements` `set` `Dynamic/<key>`; `ops` `add` or `remove` by position for keys | |
| An actor's link or rail | `placements` `set` with `link` or `rail` | In `<bank>.later.json`. A rail is walked only by an actor whose [schedule walks one](formats/placements-and-rails.md#who-walks-a-rail). `mod.json` builds: written into a copy of the map's file |
| A changed or new `Path3D` rail | `rails` `remove` and `add` | In `<bank>.0rails.json`, applied first. A follower it outgrows is set to follow it again. Over 256 points: in `patches/01-long-rails/`. For `mod.json`: in a copy of the map's file |
| `mod/data/` | `rows` for a table, `ops` otherwise | Raw bytes and non-finite numbers: an `.lspatch` of the file, or a copy of it when it is in a pack or for `mod.json` |
| A text line over Longshot's limits, or with tags for `mod.json` | No patch: a copy of the message file under `romfs/` | |
| `mod/patches/` | as written: `flow`, `flags`, and the rest | |
| `mod/romfs/`, `mod/textures/`, `mod/music/` | files, texture pack, content module `sound()` | |

Longshot applies one mod's patches of a file in the order of the patch files' names, which is why the bank files are named as they are ([format notes](formats/longshot-patches-and-manifest.md#how-longshot-applies-patches)).

Not made by Forge: removing a link, deleting a rail, new switches or actions in an event flow beyond what a `flow` patch can express, and the content module calls other than `sound()` (write those in `mod/src/`).

See [the export workflow](features/export.md#export-a-longshot-placement-mod), [format notes](formats.md), and [Longshot's placement patch documentation](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md).
