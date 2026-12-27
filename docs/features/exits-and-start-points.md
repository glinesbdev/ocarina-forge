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

Select an exit, and the top of the Inspector has lists to choose from:

| List | What it has |
| --- | --- |
| **Leads to (child)**, **Leads to (adult)** | The game's maps for that age, and your own [new maps](new-maps.md) |
| **Start point there** | The start points of the chosen maps by name, those that both maps have first, your new ones too |
| **Arrival** | What the game plays as he arrives: the plain one first, then every one the game's exits use |

A map with `Child` or `Adult` in its name is only ever left at that age, so an exit in it has the list of that age alone.
Choosing a map for one age fills in the same place for the other age when that one is empty.
For a blank map, **Start point there** has your own start points first, then those that stand where the game's map has them, with nothing built there.
A yellow line says what is missing: no map, a start point that the map does not have, or one of a blank map that nobody placed.
The export says the same, beside its button and in the Output panel.
Each choice is one step to undo, and the mod gets a patch of those settings.
Move the marker to move the exit; its anchors move with it, or move one of them on its own.
A deleted marker leaves the exit as the game has it.

**An exit fires where its trigger is, not where the exit stands.**
The exit is a request for the map change; the player sets it off by walking into a box, an `Area` placement, which a logic group (`Common_FieldDungeonEntranceSet`) ties to the exit (Market's exit to Hyrule Castle stands 12 m above its box).
Forge shows that box as `Trigger_<hash>` under the exit, beside its anchors: it moves with the exit, and it can be moved or scaled on its own (scaling the marker scales the box) to fit where you put the exit.
A map made by a Forge from before 2026-12-15 has no trigger markers until it is built again; its exits still fire from their triggers where the game has them.

**Add an exit** (seen in the game on 2026-12-26 (Longshot nightly-1947), from Kokiri Forest as a child into a blank new map and back, each time to an added start point; exits as an adult are Preview):

1. Open the map's scene (under `maps/`) and look at the place it goes.
2. Press **Add exit** under **Add to the open map** in the OcarinaForge dock.
   The exit appears under `Exits` where the middle of the view meets the ground, with its box and its two anchors, 13 metres above the ground as most of the game's stand.
   Or select an exit the map has and press Ctrl+D, which copies all its parts.
3. Turn and move the exit: its blue arrow (Z) points into the map, and Link walks out the other way, through the box, to `Anchor_FieldDungeonEntranceGo`.
   Scale `Trigger_Box` to fill the way out, down to the ground.
4. Choose in the Inspector where it leads.
5. Rename its node `Exit_<name>`, with a name the map does not have yet.
   An exit with the name of another is not exported, and the export says so.

A map can have as many as you like, and a [new map](new-maps.md) of your own takes them the same way.
The mod gets the same placements, links and logic group as one of the game's exits ([what they are](../formats/new-maps.md#new-maps)).
One thing is left out: most of the game's exits have an anchor that loads the next map as Link comes near, so a new exit may take longer to load.

**Which exits there are.**
All of the game's changes of map are this one kind: a box that Link walks into, on a road, in a cave mouth or in a dungeon's doorway.
A house, a shop, a grotto or a hole in the ground is no change of map: its room is in the same map file, somewhere else in it, and a door or hole of another kind takes Link there.
So a door that leads into another map is made by standing an exit's box in the doorway; a new door into a room of the same map is not something Forge makes yet.
The last battle's field and the Dream World stages leave without a box, by their own events: copy no exit from there, use **Add exit**.

**Start points** are under `Actors/<area>/StartPoints`, named `Start_` and their name (`Start_Market_Entrance`), or their hash when they have none.
An exit names one in its `NextStartPosName`.
Where the player arrives is in the game's start point table (`Banc/BancBasedResource/StartPos.byml.zs`, each map's start points by name, `''` the map's default), so:

- **Move** the marker: the placement moves, and every entry of the table that stood where it stood (often both its name and `''`) moves with it.
- **Add** one: press **Add start point** under **Add to the open map** in the OcarinaForge dock, or duplicate a start point's marker (Ctrl+D), and name the new one `Start_<name>`, with a name of letters, digits and underscores the map does not have yet.
  In a blank map it can have the name of one that the map was made with, such as `Start_EntrancePos`: yours is then where Link arrives, and the map's own of that name goes there too (seen in the game on 2026-12-26, Longshot nightly-1947).
  Not the name of one that an exit of the map has as well (`Market_Entrance`): move that start point and its exit, or choose another name.
  A start point that cannot be used is not exported, and the export says why.
  The export adds a placement of that name and a table entry.
  An exit's **Start point there** then lists it once the map is saved.
  Turn it so that its blue arrow (Z) points the way Link walks as he arrives.

**A new game starts here** makes a start point the place [a new game](your-own-quests.md#where-a-new-game-starts) of your mod goes to (seen in the game in Kokiri Forest; in another map it is Preview).

**Keep a start point out of an exit's box.**
Link would leave again as soon as he arrives: the game's own stand about 10 metres before the box.
The export says when one stands in the box of an exit you added.

**What Link arrives at.**
The game shows a map only once it finds an exit there with the start point's name ([why](../formats/new-maps.md#new-maps)); without one the screen stays black.
You need not add it: the export puts an exit of that name, which leads nowhere and has no box, above each start point you add, and above one of the game's that has none when an exit of yours leads there.
When you move one of the game's start points far away, move the exit of the same name with it: the export says when the two are more than 25 metres apart, the furthest the game has them.

A moved or added start point goes into the mod as a patch of the game's table (`patches/00-new-maps/Banc/BancBasedResource/StartPos.byml.zs.json`), in a folder or a package, with **Use game files where patches cannot** on or off.
Two mods that add start points both work, in the same map too, as long as their names differ.
Seen in the game on 2026-12-27 (Longshot nightly-1947): Link arrives at added start points of a new map and of Kokiri Forest from this patch.

- A mod with the whole table in its `romfs/`, as Forge wrote before, takes the place of the patches of mods above it in Longshot's list: the export names such a mod.
- **The start point the player arrives at by default** is the one with no name.
  Longshot's patches cannot name it, so moving it writes that map's list of start points anew.
  One that a mod higher in the list adds to the same map is then lost: put your mod above it.
  In a map with other start points the patch needs Longshot v4.3.0 or later, and the export says so.
- A build that reads `mod.json` has no patch for the table: the markers move, and where the player arrives does not.

**Place zones** are under `Actors/<area>/Places`, named `Zone_`, the place they name and their hash (`Zone_Market_38e29f7bb4867cbf`).
A zone is a `LocationArea` placement: a box that, when the player walks into it, shows its place's name on a small card, and that names the place a save made inside it is listed as.
The marker's cross spans the box (its scale is half the box's size, seen in the game on 2026-12-17).
Move or scale the marker and the export moves or sizes the zone; its place is `Location` in the marker's `ocarina_params` (Inspector, Metadata), a row of the game's place table such as `KokiriForest` or a new map's own place (see [New maps](new-maps.md#new-maps), "Its place").
The card shows on arriving inside a zone as well as on walking into one.
**Copy** a zone with Ctrl+D: the copy is a zone of its own, with its own size and `Location` (Preview: not seen in the game yet).
A map made by a Forge from before this has no zone markers until it is built again.
