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

## What cannot be done

The Inspector says so in place of the lines, and an export says it again:

- **The game keeps this one in the map's dynamic file**, or **the game's own logic runs this one already**: duplicate it (Ctrl+D), set the tie on the copy, and delete the first.
  An actor has no logic in the first and cannot have two in the second.
- **Doors of dungeons**, with keys or without, go by the dungeon's record.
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

Code: `ActorLogic.cs` (an actor's logic class), `SwitchUses.cs` (what each class can be), `SwitchTies.cs` (the modules and groups); in the project `ActorInspectorSwitches.cs`, `SwitchEdit.cs`, `SwitchData.cs` and `MapEdits.Switches.cs`.
Tests: `SwitchTiesTests.cs`, `ResetFlagsTests.cs`, `SwitchesEditorTests.cs`, `LogicModuleWriterTests.cs`.
