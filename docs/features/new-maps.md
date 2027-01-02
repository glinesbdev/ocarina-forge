# New maps

Under **Add maps from the dump**, **New map** makes a map of your own from one of the game's and imports it like any map.
To share a mod with a new map, turn on **Share New Maps** in the [export preset](export.md#the-longshot-mod-preset): the mod then holds none of the game's files ([Sharing a new map](#new-maps), below).
With it off, as it is unless you turn it on, the map exports as copies of the game's files: **never share that mod.**

1. Give it a name, such as Forge Woods.
2. Choose **Copy of a map** (every piece of a game map, to change as you like) or **Blank map (no terrain)** (only the start points, sky, light, fog and sound of a map built of pieces, for you to build from the game's pieces).
   A blank map is made from one of the maps that have no terrain: the Market as a child or as an adult, or one of the temples.
   Dream World stages cannot be copied: they are black when entered through a door.
3. **Make new map**.
   The map is imported as **Add maps** imports one, with the same bar, **Cancel** and undo, and opened.
   The map list shows it by its name in the game, such as `Zz01 Forge Woods`.
4. Edit it like any map: move, remove, copy, place prefabs and the asset library's actors.
   Pieces the game bakes collision for need **Copy Baked Collision** in the export preset to be solid.
5. Lead an exit to it ([Exits and start points](exits-and-start-points.md#exits-and-start-points)): in another map, select an exit or press **Add exit**, and choose the new map in the Inspector under **Leads to (child)** or **Leads to (adult)**.
   For a copy, leave its start point as it is.
   For a blank map, first press **Add start point** in the new map, stand it on what you built and name it, such as `Start_FromForest`.
   Save the map, then choose that name under **Start point there** in the other map's exit, with the plain **Arrival** (`Dm_SY_BancChangeArrive`).
   The start points the map was made with (`Market_Entrance`, `EntrancePos`) stand where the game's map has them, with nothing built there, so choose none of them as they are.
   A blank map keeps its shell's exits, so there is a way out: move one into what you built and point it where you like.
   Its trigger (the box the player walks into, `Trigger_...` under the exit) moves with it; check that the box reaches the floor there.
6. [Export the mod](export.md) to a profile's `mods` folder, with **Use Game Files Where Patches Cannot** on.
   The Output panel says once for each new map whether the mod holds copies of the game's files.

**Names.**
The game's map table is sorted, and a save records its map by the row's place in it, so a map put among the game's makes saves load as another map ([why](../formats/new-maps.md#new-maps)).
Forge names each new map `Zz`, a number one past the project's last new map, your name in letters and digits, and the source's age: `Zz01_ForgeWoods_Adult`.
Every one sorts after the game's maps and after the new maps made before it.
A name is never used again.

**Deleting a new map.**
Under **Your new maps**, **Delete <label> (<name>)** deletes the project's newest new map, after a confirmation that says what goes.
Only the newest can be deleted: its row is the map table's last, and deleting an earlier map would move the rows after it, so saves made in those maps would load as another map.
It removes the map's scenes and event scripts (the manifest's files whose sources are the map's own) with Godot's `.uid` files beside them, and their folder once empty, after copying them, `.ocarina/project.json` and the manifest to `.ocarina/backups/delete-<name>-<time>/`.
It takes the map out of `newMaps` and `selectedBancs` and records its name in `deletedNewMaps`, so its number is not given out again (`NewMaps.Delete`).
An open scene of the map is closed first, unsaved changes in it lost.
The confirmation and the dock name the project's other files that still hold the map's name, such as a map whose exit leads there: point that exit elsewhere.
The next export leaves the map out and removes from the mod folder the files an earlier export wrote for it.
A save made inside a deleted map loads into the next new map made (its row), which has not been tried in the game.

**Its dungeon.**
Small keys count per dungeon, and so do the map, compass and boss key.
A map's dungeon is the `DungeonParam` its parameter file names ([how](../formats/new-maps.md#new-maps), "A map's dungeon").
A new map has its source's: a copy of `Market_Child` has none, so a chest there with `Item_Dungeon_SmallKey` plays the get scene and gives no key.
Under **Your new maps** in the Game Library's **Maps**, choose the new map, then its dungeon: **As <source>: <its own or none>**, **Its own**, or one of the other rows of the game's dungeon table whose keys count toward a dungeon (`BottomOfTheWell`, `ForestTemple`, `GerudoFortress_Adult`, and so on; `NewMaps.Dungeons`).
**Its own** is a dungeon that counts keys, a map, a compass and a boss key for your map and for none of the game's.
There is one: give it to one map, or to the maps of one dungeon, which then share its keys, and use one mod with it at a time.
It is the game's row `FinalBattleField`, which the game counts for and has no map of (`NewMaps.OwnDungeon`); a project that chose it by that name shows **Its own**.
A [locked door](switches-and-doors.md#doors-of-dungeons) or a [chest](actor-parameters-links-rails.md#what-an-actor-holds) in a new map that counts no keys has a button that chooses it.
Seen in the game (owner, 2027-01-01, a new map of Forge's): small keys and the boss key found in such a map opened its doors, and there was one small key fewer with each.
Not there: a page of the pause map, which says "Unavailable right now." for it, and with that the number of small keys, which the game shows nowhere else.
The choice is saved at once as `dungeon` on the map's entry in `newMaps` (`NewMaps.SetDungeon`; left out when it is the source's).
The next export gives the map a dungeon entry of its own, as Gerudo Fortress has (a field map whose keys count): a copy of the dungeon's with its `TargetGameData`, `IsFieldData: true` and one plain room (no lighting, hints or boss room of its own), as the file `Scene/Component/DungeonParam/<map>.game__scene__DungeonParam.bgyml` (`NewMapLayer`; shared, an alias of the dungeon's with a patch) and as a row of `RSDB/DungeonParam` (`patches/forge-new-maps-dungeons.json`).
The map's `DungeonParam` names that entry.
Its placements, its source's and those added to it (a prefab of a dungeon room brings them), lose their room number `DefaultDungeonRoomIndex`, and the export says how many (`NewMapExport.DropRooms`).

**Its place.**
A new map starts as its source's place: a copy of `Market_Child` saves as "Hyrule Castle Town", and its area zones are the Market's.
To make it a place of its own, open [**Game texts**](game-texts.md#game-texts) in the Forge tab, choose **Area names**, and pick the new map's line at the end of the list (`Zz01_ForgeTownTest: (new map) as Hyrule Castle Town`).
Its name is the map's name without its age, so both ages of one place share it.
The name you type there, in every language or one, is the place's name, and naming it makes the map a place of its own (`place: true` on its entry in `newMaps`; `NewMaps.SetPlace`); **Use the game's text again** makes it its source's place again.
The next export points the map's `BaseLocation` and the area zones that named its source's place (not others, such as the Temple of Time's door in the Market) at the new place, adds its row to the game's place table (`patches/forge-new-maps-places.json`, a row with no settings) and its name to `LocationMsg/Location` in every language (`patches/forge-texts/<archive>/LocationMsg.Location.places.json`; a language with no name of its own gets the source's).
Seen in the game with hand-made patches of the same shape (owner, 2026-12-17): the save list shows the new name, and walking into one of its zones shows its card ([formats](../formats/new-maps.md#new-maps), "A new map's place").
A blank map keeps its source's zones where they stood, which may not be where its rooms are: move and scale them ([Place zones](exits-and-start-points.md#exits-and-start-points)).
The zones taken over lose the source's story condition (the Market's shows only once `Dm_HrlCastle_0005` has played, so on an early save it was not there at all).
**Seen with this build** (owner, 2026-12-17): Zz01's Market zone, now `Zz01_ForgeTownTest`, scaled over the start point in Godot: the card "Dope Forge Zone" showed on arriving, and the save list showed the name.
Before the zones lost the source's condition (owner, 2026-12-17): the save list showed the name, and no card showed, as this early save had not played `Dm_HrlCastle_0005`.
Every new map also leaves out its source's `IsRaffleRichardAppearPos`, the draw of where the Market's dog shows up.

Why not the dungeon's own entry: in a dungeon the game makes a placement with a room number only while the player is in that room or one next to it, which the dungeon's room areas (`DungeonRoomArea`) and `Game/AdjacentRoomsInfo` file tell.
A new map has neither, so with the Well's own entry the Well room prefab's chest and enemies never came (owner's run, 2026-12-17), and the light changed.
Nothing else of the map changes: not its `AreaIndex`, `BaseLocation`, `WorldMapLocationType`, `AgonyStoneReactType` or `EnvSetName`.
Seen in the game (owner, 2026-12-17, Zz01 set to `BottomOfTheWell`): the Well room prefabs' pieces all came back, the chest's small key counted and the key count showed it, and the key opened a locked door.
The pause map and compass are not expected to show the new map.

**Ice.**
In the game only grown-up Link walks on ice, and young Link has no clips for it: he stands stiff and hops.
When a new map he can enter has ice to walk on, or a prefab brings some into a map, the export gives him his plain steps there, by itself, and says so ([how](../formats/animations.md#young-link-on-ice)).

A map has one dungeon: every key, map, compass and boss key found in it counts toward that one, and every locked door in it takes that dungeon's keys, whichever dungeon a prefab came from (seen: a locked door of another dungeon's prefab opened with the map's keys, owner, 2026-12-17).
Prefabs of other dungeons lose their room numbers too, so they show as well.
To have keys of two dungeons, make two new maps, each with its own, joined by exits.

**In the project.**
`newMaps` in `.ocarina/project.json` lists each map: `name`, `label`, `from`, `kind` (`copy` or `blank`) and, when set, `dungeon`; `deletedNewMaps` lists the names of those deleted.
Forge serves the map's files from its source's in the dump under the new name (`DumpFolder.WithNewMaps`, `NewMapLayer`): the placement and parameter files with their own paths renamed, and for a blank map with only the start points, exits and whole-map actors (sound, music, location, light) left and every other collision body moved 10 km below the map.
The kept placements keep their bodies.
Each exit keeps what makes it work: the anchors it links to, the anchor that loads the next map beforehand, and its trigger, an `Area` with the logic group that ties the two (see [Exits and start points](exits-and-start-points.md#exits-and-start-points)).
A blank map also leaves out its source's volume stats (`Phive/VolumeStats`) and plant placements (`Foliage/Placement`), and its parameter file loses `HeightMapParam`: these describe the source's pieces where they stood, and with the volume stats the game took Link standing where one of the Market's buildings had been for stuck in it and returned him to the arrival point over and over ([why](../formats/new-maps.md#new-maps)).
**Water comes with prefabs.**
Water planes only draw.
Where the player swims is a list of water boxes in the map's collision file ([how](../formats/new-maps.md#new-maps)).
A blank map loses its source's boxes (the Market's moat), and a prefab placed in it brings them from the map it comes from (`PrefabWaters`): the water boxes of its own water planes, moved exactly as far as the prefab, at the level they have before any story change.
A turned prefab, one in a copy of a map, or one in a blank map whose collision is in tiles keeps no water.
Water planes placed alone draw but cannot be swum in.
**A prefab brings only its own water:** a room's box can reach over its neighbours' pools (the Well's big room, `Well_Room_A_13`, takes in most of the Well, Room A_01's pool among them), so a water box comes with the prefab that has the water plane it names, or, naming none, the plane it lies under.
A prefab whose water planes are all left out brings no water.
**A blank map has no volume stats.**
Forge writes it none, it does not take its source's `Game/VolumeStatsAABB` box, and its parameter file loses `VolumeStatsMode`.
Once a map has volume stats, the game takes every place without a block of them for outside the world: the player who walks there falls as if into the void and comes back at the last safe spot, a heart short.
The box alone does the same to a player outside it: the Market's, ending at z 85, sent Link back from the Forest Temple's boss room beyond it, until it was gone.
Copied from a prefab's source, they also put the source's rock where other pieces now stand, and the player there is held for stuck.
Seen in the game (2026-12-17): with the Well's stats copied around a Well room, the Forest Temple's boss room (`Land_ForestTemple_Room_A_22`) beside it sent Link back on its stairs, and with only the water blocks kept, the moment he stepped into it.
With no volume stats, Link walked the whole room and swam in the Well's pools, the water boxes alone holding the water.
Forge copied volume stats with a prefab's water from 2026-12-14 to 2026-12-17; an export now takes the files it wrote away.
**Water that moves with the story** comes with its prefab too, when every member is in it.
The Well's lowered water is a placement group (`PhiveHeader/PlacementGroups`, type `ResidentMoveTo`): each water plane with a `GroundControlActor_ResidentMoveTo` that moves it between two poses, driven by a flag through the file's `PlgGdTable` (`BottomOfTheWell_Room_01_Blow_Ocarina`, set by Zelda's Lullaby).
A group whose every member was placed in one file, moved as far as the rest of its prefab (or by another prefab of the same map moved as far, as two rooms placed as they lie in the source: the Well's corridor water is in one room, what moves it in the other), is added to the new map under a new GUID and a number the file has free, its poses carried as far, with its rows of `PlgGdTable`; its members' `Phive/Placement` name it, and they stay in the static layer together.
A group some of whose members were left out of the prefab, one inside another, or one whose prefab was turned is left out with a warning.
The flag is the game's own, so the same song lowers the water in the game's map too.
Where the player swims follows it: a copied water box of a water body that such a group moves (the body's number and hash are the group's `GroupID` and `GroupGUID`) stays in its body, which is added to the new map's collision under the group's new number and hash; and a source whose volume stats have story switches (`phive__VolumeStatsPresenceSettingParam`, such as the Well's `Blow_Ocarina`) gives the new map a file for each way they can be set, `<map>_presence_<Abbreviation>_<True|False>`, with its own copy of each switch and source settings that name them.
Seen in the game (2026-12-16, the Well's rooms A_01 and A_13 in a blank map): the lullaby lowered all four waters, and the player swam only where the water was.
A start point must be above the floor it stands on: one inside or under the pieces leaves Link stuck.
The import, the editor and the export then treat it like any of the game's maps.

**In the mod.**
`NewMapExport` writes:

- every file of the map, under `romfs/` (the export's own changed collision tile, when it gave a piece collision, in place of the plain copy), unless the map is shared;
- `patches/forge-new-maps.json`, a `rows` patch of the map table adding each map's row, made from its source's;
- the tables of `Banc/BancBasedResource/` that have an entry for the source (`StartPos`, `MapParam`, `LocationArea`, `GmdReset`), each with that entry under the new map's name.
  They are `ops` patches in `patches/00-new-maps/`, shared or not: they merge with other mods' patches of the same tables.
  A mod that holds one of the tables whole takes the place of the patches of mods above it in Longshot's list, and the export says so;
- your changes to the map as ordinary placement patches of its own files, which Longshot applies to the mod's copies.

The files are not named one by one in the Output panel.
Without game files, for a package, or for a build that reads `mod.json`, the new maps, their changes and their start points are left out, with one warning.

**Sharing a new map.**
With **Share New Maps** on in the [export preset](export.md#the-longshot-mod-preset) (off unless turned on), the mod holds none of the game's files: Longshot makes each one on the player's PC from their own game.
It needs Longshot v4.2.0 or later.
The export then writes:

- each file of the map that the new map does not change as an **alias**: a line of Forge's content module (`src/forge-content.ts`, `import { alias } from "longshot/content"`), which Longshot copies from the player's own game at its start.
  The manifest names the module and asks for `content.add`;
- each changed data file (the placement files, a copy of a map's parameter file) as an alias with an `ops` patch in `patches/00-new-maps/` that turns the game's file into the new map's (`PatchDiff`: placements taken out by their place in the list, the last first, then what changed in the rest).
  Longshot applies a mod's patch files in the order of their paths, so this folder's name sorts before every other: your edits of the map are patches made against the file it gives;
- each changed collision file (a blank map's, or one with collision or a prefab's water added) as an alias with a binary patch, `romfs/<the new map's file>.lspatch`, made against the file the alias copies ([how](../formats/longshot-patches-and-manifest.md#a-binary-patch-of-a-game-file-lspatch)).
  Seen in the game on 2026-12-27 (Longshot nightly-1947) with a blank map with prefabs in it: the place loads and its floor holds Link.
  Checked outside it, the patches make byte for byte the files that were in the mod whole before;
- the tables of `Banc/BancBasedResource/` and the map table's row as before.

Two things in such a mod are still the game's data, though not its files:

- The tables' patches hold the source map's entries.
- Collision shapes and water boxes that a prefab brings from another map are in the collision patch.
  A blank map with one room of the Well has a patch of 84 KB.

A file of your own in `mod/romfs` at one of the map's paths goes in as it is, and the export names it.
With textures in the mod (Longshot takes a content module or textures, not both), or a `mod.toml` of your own that [Forge cannot add to](mod-files-and-data-edits.md#your-own-manifest-and-content-module), the maps are written as copies, with a warning.

The first start after the export asks the player for `content.add`.
That start makes none of the copies: a new map entered then has no placements and its loading never ends.
Start the game again once it is granted (the export says so).
Seen in the game (owner, 2026-12-15, Longshot nightly-1542): the blank map with the Well room, from 87 aliases, 2 placement patches and 5 table patches, played as it did from copies.

**What is not known yet:** saving inside a new map, entering one by a warp or a song, and two ages of one new map.
A blank map has been entered from an exit and played on a copied piece (2026-12-14; see [formats.md](../formats/new-maps.md#new-maps)).
The navigation mesh is the source's: in a blank map, enemies may not find their way.
A shared map's collision and water, made by patches, have not been seen in the game.
