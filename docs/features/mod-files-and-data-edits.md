# Mod files and data edits

### Files of your mod

**Open mod files folder** makes `res://mod/` (Godot ignores it) and opens it.
An export puts its files into the mod:

| In `mod/` | In the mod | Checked by Forge |
| --- | --- | --- |
| `patches/**.json` | `patches/user/` | Longshot's patch rules, and the ops against your dump: paths, rows, placements, rails, flag names, and a flow's events, actors, and actions |
| `flags.json` | `patches/forge-flags.json` | See [Flags](flags.md#flags) |
| `flows/<flow>.edit.json` | `patches/forge-talk*` | See [Conversations](conversations-and-dialog.md#conversations) |
| `data/**.json` | `patches/data/`, only what changed | See [below](#edit-the-games-data-files) |
| `romfs/**` | `romfs/` | A file identical to the game's is left out |
| `textures/**` | `textures/`, and the permission `gfx.textures` | Image type and size; the texture's name where Forge can find its file |
| `music/<stream>.ogg` or `.wav` | `music/`, and a content module `src/forge-content.ts` that calls `sound()` | The stream exists; at most 16 MB |
| `mod.toml` | the manifest, in place of Forge's | Its ID |
| anything else, such as `src/` | copied as it is | Not checked |

Put only your own work there.
A mod must not hold the game's files or images made from them.

Texture replacement, music, actors, items, models, schedules, and scripts are Longshot features: `textures.md`, `content.md`, and `assets.md` in its `docs/modding` describe them.
Forge writes the content module only for music.
For the rest, put your own `mod.toml` and scripts in `mod/`.
Longshot does not let one mod hold both textures and a content module, so export those as two mods.
A manifest Forge wrote is rewritten when what the mod needs changes; one you edited is kept, and the export says what to add.
Builds that read `mod.json` get no textures, music, flow patches, or rail patches.

### Edit the game's data files

Enter a data file's path in the dock and press **Edit a game file**: a table such as `RSDB/ActorInfo.Product.110.rstbl.byml.zs`, or a file inside a pack such as `Pack/Actor/Enemy_Octorok.pack.zs/Component/EnemyParam/Octorok.game__component__EnemyParam.bgyml`.
Entering an actor's name lists the data files in its pack.
Forge writes the file as JSON to `mod/data/`.
Edit the values under `data` and export: the mod gets a typed patch with only your changes (`rows` for a table, `ops` otherwise).
A file inside a pack is patched in every pack that has it.
Values keep the game's types, and a change that does not fit is named and left out.
Raw bytes (shown as Base64) and a number changed to `"NaN"`, `"Infinity"`, or `"-Infinity"` have no patch, so they go into [a copy of the file](export.md#changes-a-patch-cannot-say).
A copy made from another version of the file is not exported.

The copy in your project holds game data, like the rest of the generated project.
Do not share it.

See Longshot's [placement patch documentation](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) and [package format](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/packages.md).
