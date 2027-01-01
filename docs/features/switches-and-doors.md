# Switches and doors

A switch that opens a gate, a crystal that makes a chest appear, a room whose way out opens once its enemies are beaten: set in the Inspector, with no script.
A mod made with it was played on 2026-12-31 (Longshot nightly-2083); [what was seen](#what-was-seen-in-the-game) and what is Preview is below.

1. Put a switch and a gate in a map's `Actors` scene, from the **Game Library**: `Obj_StepSwitch_A_01` and `Obj_SwitchShutter_A_02`, say.
2. Select the gate.
   The Inspector has **Switches and doors**, with **Opens when**.
3. Press **Assign** there and choose the switch, as for any node of Godot's.
   Forge makes the flag between them, named after the switch, in the same step to undo.
4. Save and [export](export.md).

A line in the 3D view joins the two while either is selected.

**Waits for several.**
Under the first line there is always an empty one, **and when**.
All of them have to be done at once.

**A flag is the wire.**
**Turns on** at the switch says which, and **or flag** at the gate takes one by its name.
So a switch in one map can open a gate in another, and a [conversation](conversations-and-dialog.md), a [rule of Blocks](blocks.md) or a [script](scripts.md) can open a gate or hear a switch.
A gate can wait for an on/off flag of the game too; a switch cannot turn one on, as that would change the game's story.
A script that sets a flag reads its new value from the next frame on.

**After a load** what is done stays done: the save keeps the flag, by [the script Forge writes](flags.md).
Tick **Resets on load** beside **Turns on** and each load starts with the flag off.
The **Flags** dock shows the same tick; it is the flag's, so all that turn it on share it.
A flag comes back a moment after the map does, so a gate may be seen to open then, or to shut for one that resets (the owner saw no such moment with the second).

## What can be a switch

| Actor | Turns its flag on when | |
| --- | --- | --- |
| Floor switches, crystals, eyes, the hammer's switch, sun switches | It is pressed, hit, struck or lit | |
| Timed floor switches (`Obj_StepSwitch_A_02`) | It is pressed, and off again after **Stays on for** | No **Resets on load**: it is always off after a load |
| Floor switches to stand on | Something stands on it, and off again when nothing does | The same |
| Torches | It burns | **Lit from the start** makes one a fire to take a light from; it turns nothing on |
| Chests | It is opened | |
| Enemies, and what breaks or melts | It is beaten, broken, gone | It comes back when the map loads again, while its flag stays on |
| Enemy counters | All enemies it links to are beaten | See below |

**A room to clear.**
Select its enemies and choose **Add Enemy Counter** in the menu of the Scene dock, or **Add enemy counter** in the Inspector.
It stands between them, linked to each, and is selected; choose it at the gate.
A gate that waits for several enemies by themselves offers **Count them together**, which does all of that.
A counter starts anew with its enemies each time the map loads, where the flags of single enemies stay on.
The gate stays open all the same if the counter's flag is kept; tick **Resets on load** to have the room shut again.

## What can wait

**Opens when**: shutters and gates that no dungeon record runs (`Obj_SwitchShutter_*`, `Obj_GateDoor_*` and their like).
**Appears when**: chests, enemies, characters and most objects.
It is not there until then, and comes while the player is in the map; [Condition](flags.md#show-or-hide-actors) is asked as the map loads.
A switch cannot appear.

## Doors of dungeons

Put any door of a dungeon from the **Game Library** in a map, such as `Obj_ForestTemple_Door_A_01` or `Obj_Well_SwitchShutter_A_01`.
It is one node, and Link opens it with A.
Select it: **Switches and doors** has what it is locked with and when its bars open.
Forge writes the locks, the bars, the wall that pushes Link through, the camera's places and the logic.
The locks and bars are drawn in the 3D view; they are not nodes of the scene, and go where the door goes.

While a door is selected, an arrow on the floor runs through it to the side called **behind**, where Link goes through to.
He comes from **in front**.

- **Locked with**: nothing, a small key, or the boss key for a boss door, which begins with it.
  A lock opens from either side, and once: the door stays unlocked.
- **Barred in front until**, **Barred behind until**: the lines of **Opens when**, with a switch, a counter or a flag for each.
  Bars stand on that side until all of them are done; with none there are no bars.
  To have a room cleared first, choose an [enemy counter](#what-can-be-a-switch).
- **Keys go to**: the dungeon whose keys open the door.
  A map that belongs to no dungeon counts no keys, so nothing opens a lock there.
  For a new map the button **Give this map its own dungeon** sets that right ([its dungeon](new-maps.md)).
  A map of the game's own keeps the dungeon it has or has not.
- Below it: how many doors here a small key opens, and how many small keys there are to find.
  Fewer keys than doors is said there and at the export: a shop, a conversation or a script may give the rest.
- **Comes back locked after a load** (off): off, the save keeps that the door was unlocked.

| Door | Locked with | Bars | Actors |
| --- | --- | --- | --- |
| Gate | nothing, small key | both sides; with a lock on one side alone | the Well's, the Ice Cavern's, the Shadow, Water and Forest Temple's, two of Ganon's Castle's |
| Large gate | the same | the same | Dodongo's Cavern's, the Spirit Temple's, two of Ganon's Castle's |
| Jabu-Jabu's gate | nothing | both sides | `Obj_InsideJabu_Jabu_SwitchShutter_A_01` |
| Door on hinges | nothing, small key | none | the Forest, Shadow and Fire Temple's |
| Boss door | boss key, nothing | behind alone | `Obj_SwitchShutter_A_04` and the temples' |

The kind is told from the actor's own files ([how the game builds them](../formats/dungeon-doors.md)), so an [actor of your own](your-own-actors.md) made from a door has it too.

**A duplicate is a door of its own**, with its own record in the save; it waits for the same flags as the first.
A duplicate of one of the game's doors has the lock of that door and none of its bars: what opens those is in the logic of its map.
The game's own doors, in a converted map or a copy of one, keep their logic and cannot be changed: duplicate one, and delete the first.
A door that is part of a [building](prefabs.md) comes with the building's logic.

**Seen in the game** (owner, 2027-01-01, nightly-2083), all set in the Inspector, in a copy of the Ice Cavern made with Forge:

- gates and a door on hinges, with and without a small key;
- a gate with bars in front, which a floor switch opened, and one with bars behind, which an enemy counter opened;
- a gate with a lock in front and bars behind;
- a boss door with its key, with bars behind and without.

Nothing that was shut let Link through.
After a load what was unlocked stayed so, and a door with **Comes back locked after a load** had its lock again.
Other doors are **Preview**, and the Inspector says so: large gates and large doors on hinges, Jabu-Jabu's, the Fire Temple's boss door, a gate with bars on both sides, and a boss door without a lock.

## What cannot be done

The Inspector says so in place of the lines, and an export says it again:

- **The game keeps this one in the map's dynamic file**, or **the game's own logic runs this one already**: duplicate it (Ctrl+D), set the tie on the copy, and delete the first.
  An actor has no logic in the first and cannot have two in the second.
- **Doors of houses and shops** go by the game's own record of them, and the doors of the Gerudo's cells by scenes of their own.
- **Boxes to push, silver rupees, walls of fire and areas** are not offered; for an area use [a trigger area](trigger-areas.md).
- Actors with no logic of their own, and those [Forge cannot be sure of](../formats/behaviour-and-logic.md#what-a-switch-gives-and-a-door-takes).

A switch that is deleted leaves its flag, and the gate then says that nothing in the scene turns it on.
Renaming a node breaks nothing.
A duplicated switch turns the same flag on as the first, so that one of them is enough, until **Give this one its own flag**.

`Obj_SwitchHit_A_02` is about 1 m wide: leave room around it.

## What was seen in the game

The owner, 2026-12-31, nightly-2083, with a mod whose ties were all set in the Inspector:

- A floor switch, a timed one (10.0 s for 10) and a torch each opened a gate, which Link walked through.
- A gate that waits for two switches stayed shut with one, and opened with both.
- A crystal and an eye each made a chest appear, and it opened.
  Link bumped into nothing where the chests were to come, though their collision is baked into the map: so it is for the game's own chests that appear.
- Of two withered Deku Babas, a gate that waits for each of them opened, and so did one that waits for their counter.
- After a save, a restart and a load the gates of kept flags were up, the chests there and open, and the enemies back.
- A switch with **Resets on load** stood up again and its gate was shut, after that restart and after a load in the same run; stepping on it opened the gate once more.

With a mod made by hand, the same day: a script heard a switch's flag and opened a gate by another.

**Preview**, not seen: every other actor than the nine of that mod (`Obj_StepSwitch_A_01` and `_A_02`, `Obj_SwitchHit_A_02`, `Obj_EyeSwitch_A_02`, `Obj_CandleStick_A_02`, `Obj_SwitchShutter_A_02`, `Obj_TBox_A_01_NoBake`, `Enemy_Dekubaba_Withered`, `Obj_EnemyCounter_A_01`), which take the logic the game's own rooms give their kind; a counter whose enemies no logic group holds; a tie between two maps.
The Inspector says which of these an actor is.
Not known: whether a pressed switch stands up again when a script or a rule turns its flag off.
A save made before a switch was pressed, loaded in the same run while its flag is on, may show the switch pressed for as long as that map stays loaded.

**What is in the mod.**
For each actor with a tie one file, `romfs/Logic/ForgeTie_*.logic.module.ainb`, and one logic group in the map's static file ([the format](../formats/behaviour-and-logic.md#a-logic-module-written-from-nothing)).
A new actor with a tie, and what it is linked to, goes in the static file.
In the scene a tie is the metadata `ocarina_turns_on` (a name), `ocarina_waits_for` (names) and `ocarina_lit`.
A door of a dungeon has `ocarina_locked_with` (`none`, `small_key`, `boss_key`), `ocarina_barred_front` and `ocarina_barred_behind` (names) and `ocarina_comes_back`; its module, when it has bars, is `romfs/Logic/ForgeDoor_*.logic.module.ainb`.

Code: `ActorLogic.cs` (an actor's logic class), `SwitchUses.cs` (what each class can be), `SwitchTies.cs` (the modules and groups); for doors of dungeons [their own](../formats/dungeon-doors.md); in the project `ActorInspectorSwitches.cs`, `SwitchEdit.cs`, `SwitchData.cs` and `MapEdits.Switches.cs`.
Tests: `SwitchTiesTests.cs`, `ResetFlagsTests.cs`, `SwitchesEditorTests.cs`, `LogicModuleWriterTests.cs`.
