# Actor parameters, links and rails

### Actor parameters

Select one or more actors in a map's `Actors` scene and press **Edit actor parameters**.
Forge copies the placement's `Dynamic` values onto the node as the metadata `ocarina_params`, to edit in the Inspector under **Metadata**.
An actor shared by both ages gets `ocarina_child_params` and `ocarina_adult_params`.
The export writes only what differs from the game: changed values, added keys, and removed keys.
A value keeps the type the game has (an integer stays an integer), and one that does not fit is left as it was, with a warning.
For a new actor from the asset library, the button adds an empty dictionary and lists the keys other placements of that actor use.

**What an actor holds.**
Select one chest, pot, plant, rock, enemy or any actor whose kind holds or drops something in the game, and the dock shows **Contents of the selected actor**:

- **Holds** sets `Drop__DropActor`, the one thing a chest holds or a pot drops.
  The list starts with what that kind of actor holds in the game, the most used first, then what other actors hold.
  Droppers are offered the game's items (`Item_…`) and chest goods (`TBox_…`) too, and, last, the game's pickups no placement drops (each `Obj_` actor with a row of its own in `PouchActorInfo`: `Obj_Token_Gold`, which a Gold Skulltula gives through its behaviour), which in the game only chests hold.
  Dropped as they are, they lie on the ground and cannot be picked up (a bow dropped by an enemy, tried 2026-12-17), so the export drops a pickup in their place: the game's own where it has one (`Obj_Rupee_Red` for `TBox_Rupee_Red`, `Obj_Dungeon_SmallKey` for `Item_Dungeon_SmallKey`), else a copy of the fire arrow's pickup that gives the item, with its model and animations (the fire arrow's name stays: the game keeps item names outside any actor's pack), declared in Forge's content module (`src/forge-content.ts`, so the mod asks for `content.add`).
  A mod that cannot hold Forge's content module (your own `mod.toml` or content module, textures, or a Longshot that reads `mod.json`) keeps the item and the export warns.
  The dock notes it when a dropper holds one.
  The copies are not run in the game yet; see docs/formats/ground-pickups.md, "Ground pickups".
- **Drops from** sets `Drop__DropTable`, the table a pot, plant or enemy picks a random drop from.
- **Opening scene**, for a chest, sets `GetEventName`, the scene it plays as it opens.
  The game has one for some items, such as a temple's compass or bow, and it may set that item's story flags.
  Changing what a chest holds takes out a scene made for the old item; choose one of the new item's, or leave it at None.

The lists are read from every map of the dump.
A choice writes the actor's `ocarina_params` as **Edit actor parameters** does, copying the game's other values first, and can be undone.

Adding or removing a key goes by the actor's position in the map's list, because Longshot has no patch for it by the actor's ID; the export says so.
Changing a value goes by ID.

### Links and rails

- **Link first actor to second:** select the actor, then the actor or anchor it should lead to.
  Forge records `ocarina_link` on the first.
  In the game, the link replaces the actor's link to a placement of the same kind of actor.
- **Show this map's rails:** open a map scene or its `Actors` scene.
  The game's rails appear as `Path3D` nodes under `Rails`.
  Move their points and handles and the mod replaces that rail; an untouched one exports nothing.
- **New rail:** add a `Path3D` under a node named `Rails`.
  It is written as a `Guide` rail; set the metadata `ocarina_rail_kind` for another kind.
- **Follow the selected rail:** select one rail and the actors.
  Forge records `ocarina_rail`.
  This only changes which rail the actor's placement names.
  A character walks it only if its schedule has the action that walks a rail; the dock and the export say when it does not, and which file to edit.
  [Making a character walk](#make-a-character-walk-a-rail) says how.
- **Preview walking:** see [below](#preview-who-walks-where).

Both ends of a link, and an actor and its rail, must be in the same placement file.
Only the static file holds rails, so only static actors can follow one; the dock says when a choice cannot be exported.
A new actor that follows a rail is put in the static file.
Removing a link or a rail reference is done by deleting the metadata, which undoes only what you added: the game's own links stay.
Deleting a rail node does not delete the game's rail.
Builds that read `mod.json` have no patch for either, so they go into [a copy of the map's file](export.md#changes-a-patch-cannot-say).

A walker moves no farther from where it is placed than its `MoveRadius`.
When a rail you changed reaches past the radius of an actor that follows it, the export sets that actor to follow the rail again, which makes Longshot widen the radius.

### Make a character walk a rail

1. Press **Edit a game file** with the schedule file the dock or the export named, usually `Component/AIScheduleParam/<actor>.game__component__AIScheduleParam.bgyml`.
2. In the copy under `mod/data/`, keep one entry in `data/DefaultSchedule/ActionSchedule`.
   Set `ActionTimeDivision` to `3710534274` (always), `ActionType` to `1644798398` (`Wander1`), and `Setting` to `{ "IsTurnToTargetFromVeryClose": false, "WaitMovePostTalkTime": 0 }`.
   Do the same in every entry of `ConditionalSchedule`, if there is one.
   Leave `EventEntry`.
3. Export.
   The mod gets a patch of the schedule beside the rail.

The schedule belongs to the actor, so every placement of that actor follows it and loses its other actions.
An actor that names no schedule cannot be given one this way.
Longshot's `patrol` in a script of your own is the other route, which Forge does not write.
The owner reported on 2026-11-30 that a new rail with this edit worked in the game.

### Preview who walks where

Open a map scene or its `Actors` scene and press **Preview walking**.
Forge draws each rail an actor follows in its own colour and walks a labelled stand-in along it, with the actor's walk or run animation.
Every actor you linked to a rail (`ocarina_rail`) gets a stand-in, whether the rail is new or the game's, and whether or not the actor is one the game places there.
Where the game would not move it, the dock says so.
Without a link of yours, a stand-in walks only when the actor's schedule has it walk the rail its placement names.
The dock lists who walks which rail, and names a link that no longer leads to a rail.
Select actors to see only theirs, or select rails (after **Show this map's rails**) to see who follows them.
Press **Stop preview** to end it.
The stand-ins and lines are never saved or exported, and the actors themselves stay where they are placed.

A rail you edited, or a new one you assigned, is previewed as it is in the scene.
Schedules are read with your edited copies in `mod/data/`; hand-written patches, files in `mod/romfs/`, and scripts are not read.
The rest comes from the game's files:

| Shown | From |
| --- | --- |
| Who walks | Your links, and actors whose schedule has the action that walks its rail. It says when only some hours or story states do |
| Path | The rail's curve; round if the rail is closed, otherwise to the end and back |
| Stops | The points' waits, and the animation a point names |
| Speed | How far the walk or run animation moves the actor, at an assumed 30 frames a second, times **Preview walk speed** |

**Preview walk speed** in the dock plays the preview faster or slower, from 0.25x to 20x, also while it runs.
The stand-ins and their animations move together, and stops shorten or lengthen with them.
The editor remembers the number for the project on your computer.
It changes nothing in the scene or the game.

It is not the game.
Characters there walk to their path first, stand on the ground, go around each other, stop to talk, and follow the clock and the story; the stand-in follows the rail's own height, which can sit slightly above or below the ground.
Moving platforms, traps, and enemies also follow rails, but by their own behaviour, so only their lines are drawn.
