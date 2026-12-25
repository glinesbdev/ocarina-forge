# Exits and start points

Exits and start points have no model, so a map shows them as markers (`Marker3D`), with `ocarina_marker` metadata saying which they are.

**Exits** are under `Actors/<area>/Exits`, named for the exit (`Exit_KokiriForest_FrontOfLostWood`).
An exit is a placement whose settings name the map it leads to, such as `FieldAndDungeonEntranceEventRequestActor`.
Under it are the anchors it links to (`Anchor_FieldDungeonEntranceGo`, where the player walks on leaving; `Anchor_HorsePos`).
Its `ocarina_params` metadata holds all its settings, as the game has them:

| Setting | What it is |
| --- | --- |
| `NextBancParamNameChild`, `NextBancParamNameAdult` | The map it leads to, for each age |
| `NextStartPosName` | The start point there, by name |
| `NextEventName` | What plays on arrival. A map's own arrival event may not suit another map; `Dm_SY_BancChangeArrive` is the plain one |

Change a value in the Inspector (Metadata, `ocarina_params`) and export: the mod gets a patch of those settings.
Move the marker to move the exit; its anchors move with it, or move one of them on its own.
An exit cannot be copied yet (the export warns); move one the map has.
A deleted marker leaves the exit as the game has it.

**An exit fires where its trigger is, not where the exit stands.**
The exit is a request for the map change; the player sets it off by walking into a box, an `Area` placement, which a logic group (`Common_FieldDungeonEntranceSet`) ties to the exit (Market's exit to Hyrule Castle stands 12 m above its box).
Forge shows that box as `Trigger_<hash>` under the exit, beside its anchors: it moves with the exit, and it can be moved or scaled on its own (scaling the marker scales the box) to fit where you put the exit.
A map made by a Forge from before 2026-12-15 has no trigger markers until it is built again; its exits still fire from their triggers where the game has them.

**Start points** are under `Actors/<area>/StartPoints`, named `Start_` and their name (`Start_Market_Entrance`), or their hash when they have none.
An exit names one in its `NextStartPosName`.
Where the player arrives is in the game's start point table (`Banc/BancBasedResource/StartPos.byml.zs`, each map's start points by name, `''` the map's default), so:

- **Move** the marker: the placement moves, and every entry of the table that stood where it stood (often both its name and `''`) moves with it.
- **Add** one: duplicate a start point's marker (Ctrl+D) and name the copy `Start_<name>`, with a name of letters, digits and underscores the map does not have yet.
  The export adds a placement of that name and a table entry.
  Point an exit at it with `NextStartPosName`.

The table is one whole file, so a moved or added start point puts a copy of the game's file in the mod's `romfs/` (**Use game files where patches cannot** on, a folder for a current build): do not share the mod.
Another mod with the same file replaces it or is replaced.
The export says so once.

**Place zones** are under `Actors/<area>/Places`, named `Zone_`, the place they name and their hash (`Zone_Market_38e29f7bb4867cbf`).
A zone is a `LocationArea` placement: a box that, when the player walks into it, shows its place's name on a small card, and that names the place a save made inside it is listed as.
The marker's cross spans the box (its scale is half the box's size, seen in the game on 2026-12-17).
Move or scale the marker and the export moves or sizes the zone; its place is `Location` in the marker's `ocarina_params` (Inspector, Metadata), a row of the game's place table such as `KokiriForest` or a new map's own place (see [New maps](new-maps.md#new-maps), "Its place").
The card shows on arriving inside a zone as well as on walking into one.
Copying a zone is not exported yet.
A map made by a Forge from before this has no zone markers until it is built again.
