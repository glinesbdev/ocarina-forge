# Formats this version reads and writes

The container rules below were reconciled with outside notes that were verified in game.
An earlier Ocarina Forge write-up used the public MIT notes instead, and its resource-size formula was wrong.
The checklist is [testing-on-real-dump.md](../testing-on-real-dump.md).

`ocarina_forge/formats/LICENSE-oot-remake-modding.txt` is that MIT license.
The code here is a fresh implementation of those layouts, not a copy of the third-party tree, so the editor’s library can stand on its own.

Nothing in this repository is extracted from a game dump.

Community format references used for cross-checking include [TSCB terrain research](https://github.com/TotkMods/Research/blob/main/Formats/TerrainSceneBinary/Readme.md), [AINB research](https://github.com/TotkMods/Research/blob/main/Formats/Ainb/Readme.md), and the [EventFlow format index](https://github.com/TotkMods/Research/blob/main/Readme.md).
These are reverse-engineering notes, not an engine specification; check format versions and runtime behavior against the target game build.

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

A scene name looks like `KokiriForest_Child_Static` or `HyruleField_Adult_Dynamic`.
Static and Dynamic are separate bancs.
The editor opens one of them as the file it writes, and draws the other (same folder, same age, `_Static` swapped with `_Dynamic`) as a companion overlay.
Kokiri houses live in the Dynamic banc; the NPCs in Static stand on them.

## BYML

Version 7, little endian, magic `YB`.
One file seen is big endian (`BY`): `GameData/GameDataList.Product.110.byml.zs`.
Ocarina Forge reads and writes both orders, hash maps (`0x20` u32 keys, `0x21` u64 keys; sorted entries of hash and value, then the type bytes, padded to 4), and the usual arrays, dicts, strings, binaries, and numeric types.
Identical containers are shared.
Bool is not stored as an int.

On 2026-11-30 Forge wrote every `Banc` file, every `RSDB` and `GameData` file, and the data members of every twentieth actor pack of the dump in use (6,798 files) again and read each back with equal values.
Longshot's `content` crate read a rewritten bank and the rewritten flag list the same as the originals, with the same patch applied to both.

BYML supports hash-keyed maps in addition to string-keyed maps.
Preserve these map types when reading fields such as `AuxFlags`.

## Zstd dictionaries

`Pack/ZsDic.pack.zs` is plain zstd (no dictionary) containing a SARC of `*.zsdic`.
Dictionary ids used on 1.1.1:

| Id | Used for |
| --- | --- |
| 1 | everything else (`.zs`) |
| 2 | `.bkprb.zs` |
| 3 | `.bcett.byml.zs` (placement) |
| 4 | `.pack.zs` |

Export compresses a changed banc with the dictionary id the dump’s own frame used, falling back to 3 for `.bcett.byml.zs`.
Checksums are off, content size is on.
Export uses level 19.
Tests use a lower level.

If the dictionary pack is missing or has the wrong id, export fails with a message that names the file.
It does not write a plain-zstd banc and hope.

## SARC

Little endian only.
Names are sorted by the usual hash (`h = h * 0x65 + byte`).
Repacking with an original SARC as a template keeps each file’s alignment.
The actor catalog does not unpack actor packs; it reads the filenames in `Pack/Actor`.

## Resource size table

`System/Resource/ResourceSizeTable.Product.111.Nin_Ounce_NVN2.rsizetable.zs`, plain zstd, RESTBL version 1.
If that name is missing, the first `System/Resource/*.rsizetable.zs` is used.
If there are scene diffs and no table, export stops and does not install anything.

The path key is the romfs path **without** `.zs`.
CRC is `zlib.crc32`.
A file that was not compressed keeps its suffix: logic modules and AI schedules are `.ainb` and `.bgyml` keys.
Named entries exist for CRC collisions.
The size is a memory budget, a multiple of 8, not the file size.

When a shipped file's bytes differ from the dump, the entry becomes:

```text
align8(old entry + max(0, new unpacked size - old unpacked size) + 1024)
```

The raise is not skipped because the new file still fits under the old entry.
An entry is never shrunk.
Saria's schedule is the measured case: entry 14448 for a 3316-byte file.
A file that grows to 3384 bytes is `align8(14448 + 68 + 1024)` = 15544.
Leaving 14448 made her stand with no dialogue, because the game loaded a default schedule.
The logic module's dump entry 12984, for a file that goes 12598 → 13189, becomes `align8(12984 + 591 + 1024)` = 14600.

A path with no entry is not added unless a mod asks for one, as for a new model file.
Its hashed entry is keyed by the CRC of the path without `.zs`; two added tapestry models were each given 40152, the size every tapestry model of the game has.
The hashed list stays sorted.
Named entries are copied unchanged.
Longshot loads only the mod table that sorts last, so the shipped table has to be the one that wins.

Scene export uses this formula and refuses a banc that has no row.
