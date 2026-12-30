# Mod files and data edits

### Files of your mod

**Open mod files folder** makes `res://mod/` and opens it in your computer's file manager.
Godot's FileSystem dock shows it too, without the five folders Godot would import from: see [Your mod in the FileSystem dock](mod-in-filesystem.md).
An export puts its files into the mod:

| In `mod/` | In the mod | Checked by Forge |
| --- | --- | --- |
| `patches/**.json` | `patches/user/` | Longshot's patch rules, and the ops against your dump: paths, rows, placements, rails, flag names, and a flow's events, actors, and actions |
| `flags.json` | `patches/forge-flags.json` | See [Flags](flags.md#flags) |
| `flows/<flow>.edit.json` | `patches/forge-talk*` | See [Conversations](conversations-and-dialog.md#conversations) |
| `data/**.json` | `patches/data/`, only what changed | See [below](#edit-the-games-data-files) |
| `romfs/**` | `romfs/` | A file identical to the game's is left out |
| `textures/**` | `textures/`, and the permission `gfx.textures` | Image type and size; the texture's name where Forge can find its file |
| `music/<stream>.ogg`, `.wav` or `.mp3` | `romfs/Sound/Resource/Stream/`, and a patch of what the game knows of it: see [Music and sound](music-and-sound.md) | The game has a long sound of that name that can be replaced |
| `mod.toml` | the manifest, in place of Forge's, with [what Forge's parts need](#your-own-manifest-and-content-module) added | Its ID, and that Forge can read it |
| anything else, such as `src/` | copied as it is, without what is Godot's or git's (names that begin with a dot, `*.import`, `*.uid`, `*.translation`) | Not checked |

Put only your own work there.
A mod must not hold the game's files or images made from them.

Texture replacement, music, actors, items, models, schedules, and scripts are Longshot features: `textures.md`, `content.md`, and `assets.md` in its `docs/modding` describe them.
Forge writes a content module for your looks, clips, own props, pickups, and shared new maps.
For the rest, put your own `mod.toml` and scripts in `mod/`: Forge's parts go beside them.
Longshot does not let one mod hold both textures and a content module, so export those as two mods.
A manifest Forge wrote is rewritten when what the mod needs changes; one you edited is kept, and the export says what to add.
Builds that read `mod.json` get no textures, music, flow patches, or rail patches.

### Your own manifest and content module

A mod has one `mod.toml` and one content module.
When you have your own, the export puts Forge's parts into the mod's copy, and one line says what it added.
Your files in `mod/` are never changed.

**Your `mod.toml`** is copied with your text, comments and order as they are.
Added is only what Forge's parts need and your file does not have:

- `content` names Forge's content module, and a comment above it names yours.
  This is the one value that is replaced.
- Permissions go at the start of your `permissions` list.
  They are those of Forge's content module (`content.add`), of its pickups, and of the scripts Forge generated from your blocks and cutscenes when your `entry` imports them.
- Save flags for the pickups go in your `saveFlags`, in the way you wrote them.
- `api`, `runtime`, `entry` and `multiplayer = "all"` are added only when you have none.
  An `entry` is added for a script of Forge's own (the pickups).
  When `mod/src/main.ts` is there and your file names no entry, the export says that it does not run.
- [Which Longshot the mod needs](export.md#which-longshot-the-mod-needs): what `requires` lacks goes at its start, and `longshot >=` in `dependencies` and `minNightly` are added when you have none.
  One you have stays, and the export says so when it lets in a Longshot that is too old.

What your own scripts seem to need is only said, not added, and so is a permission you took back with **Undo** in the Forge tab.

**Your content module**, the file your `mod.toml` names in `content`, is imported by Forge's, so it runs first.
Where both declare the same thing, yours stays:

- A game actor your module changes with `changeActor` is yours alone, as Longshot takes one `changeActor` of an actor from a mod.
  Forge leaves out all it changes of that actor (look, clips, talk checks), the files too, and names the actor.
  It does the same for an actor whose files the game shares with one of yours, as Forge's patches of those files would undo part of your change.
- A song your module has a `sound()` for is left to it, and the export says that it is likely to crackle ([why](../formats/sounds.md#the-archives)).
- Forge finds these by the names in your module's text and in the files it imports.
  One it does not find, such as a name put together while the module runs, is passed over when the mod loads, and Longshot's log says so.
  What else Forge put in the mod for that actor is then still there, so its change can be half there.

With no `mod.toml` of your own, `mod/src/forge-content.ts` is taken as your content module, and it runs.
Forge's module is then `src/forge-content-lines.ts`.

Forge adds nothing, copies your `mod.toml` as it is, and says which parts are left out when:

- it does not understand the file (the line is named);
- it says `multiplayer = "local"`, which Longshot refuses for a mod that adds content: write `"all"` or `"host"`;
- it has `content.add` in `optionalPermissions`: move it to `permissions`.

The pickups alone are left out when a permission of theirs is in `optionalPermissions`, when `mod/` does not have the `entry` you name, or when there are no save flags left (256, or your `saveFlagsMax`).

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
Do not share it: git leaves it out (see [Your mod in git](mod-in-filesystem.md#your-mod-in-git)).

See Longshot's [placement patch documentation](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) and [package format](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/packages.md).
