# When Link uses your item

[An item of your own](your-own-items.md) can do something when Link uses it: a bomb of yours that he lifts over his head and throws, a horn that brings out a cucco, or whatever a script of yours does.
What Longshot needs for it is [below](#what-it-needs).

**What was seen in the game** (2026-12-30, Longshot nightly-2083), set in the Inspector as described here:

- a bomb lifted with both hands, the item putting itself away, and the bomb thrown and going off, or put back with B; a cucco lifted and thrown;
- a bomb thrown ahead at once, a moment after ZR;
- an item that does nothing by itself, with a script that takes Link to another map;
- the number of its own in the bag, also after a save, a new start and a load, and none lost by a save with the bomb over his head;
- two on the ground that gave three each: after a load the one he took stayed away, and the other lay there;
- nothing taken out with a person or a door right before him, and the bomb out again once he turned away.

With a mod written by hand also the Goron Bracelet needed for a bomb.
**Preview:** taking out anything but a bomb and a cucco, a chest or a sign before Link, and an item of this kind that a pot or an enemy drops.

## Choosing what happens

Select `items/<id>/item.json`: **When Link uses it** in the Inspector has the rows.

| What happens | What Link does |
| --- | --- |
| **What (the game's item) does** | The game does it. That works for what he uses and keeps, such as the boomerang. A copy of what he uses up does nothing this way, and the Inspector says so. |
| **He takes it out and throws it** | He lifts a thing over his head, as he does a bomb or a pot. |
| **He throws it ahead at once** | A bomb flies from before him, lit. |
| **Something of yours happens** | Nothing by itself. [A rule in Blocks](#a-rule-in-blocks) or [a script of yours](#a-script-of-yours) does the rest. |

A new item made from a bomb begins with **He takes it out and throws it**, and one made from anything else that Link uses up with **Something of yours happens**.
An item made with an older Forge stays as it is until you choose.

The item needs a square of its own: put it on [your mod's own page](your-own-items.md#the-mods-own-page), or give it **A square of its own**.
In a square it shares with one of the game's, the button is the game's.

### He takes it out and throws it

- **Takes out** is the thing: **Itself**, another item or an actor of yours, or one of the game's: a pot, a cucco, a rock, a bomb.
  The list has only what the game lets Link lift.
- **Who can lift it**: anyone, or only with the Goron Bracelet, the Silver Gauntlets or the Golden Gauntlets.
  You choose it for a thing of your own; for one of the game's it only says what the game wants.
- **B puts it back**: while he holds it, B sets it down and it goes back in his bag.
  A pot, a rock or grass can only be thrown, so there is no such row for them.
- **Uses one up**, **How many he can carry** (1 to 99) and **How many he gets at once** are [the number of its own](#how-many-he-has).

**In the game** Link chooses the item in Quick Select Items and presses ZR.
The thing comes before his feet, he lifts it, and he throws it with ZR or sets it down with A, as the game's.

**He has to choose the item again for each throw.**
While an item of a mod's is chosen, Longshot keeps ZL and ZR from the game, and Link could not throw what he holds.
So the item puts itself away once the thing is over his head, and what he had chosen before is chosen again.
For that he needs one other item he can hold: without any, nothing is taken out and the game says so.

- A bomb is lit as soon as he lifts it. There is no bomb he can carry that is not lit.
- Nothing is taken out while he is in the air, holds something, or talks, or in a menu or a cutscene.
- With a person, a chest, a door or a sign right before him nothing is taken out either, as the button that lifts would talk or open.
  The game says "Not here: something else is too close.", and Longshot's log names what it was and how far off.
  Navi, a fairy and whoever stands behind Link do not count.
- If he could not lift it after three tries, or the map is left with it in his hands, it is gone and one is back in his bag.
  A load gives it back too.

### He throws it ahead at once

Only bombs are in the list of what he throws.
A Deku Nut bursts only when the game itself has Link throw it: thrown by a script it lies there and does nothing.
Link does not move his arms for it, and the item stays chosen.

### A rule in Blocks

**Preview.** Choose **When Link uses an item of yours** in [Blocks](blocks-triggers-and-actions.md) and pick the item, or drag its file onto the box.
It runs for all the ways above, just before the thing is made, and cannot keep Link from using the item: that takes a script.
Another rule can ask how many he has, give some or take some.

### A script of yours

Forge writes `mod/src/items.generated.ts`, which has your items by their ids:

```ts
import { items } from "./items.generated.ts";

items.StarBomb.used.on((e) => {
  log.info(`used at ${e.position.x}, ${e.position.z}`);
});
```

- **Copy these lines for a script** in the Inspector copies them.
- `e` has `id`, `item` (its name in Longshot's calls, `":StarBomb"`), `position` (where Link stands) and `yaw` (which way he looks, in degrees).
- A listener that gives back `false` does not let Link use it: nothing happens, and none is used up.
- It is called for the other two ways too, just before the thing is made.
- `on` returns what stops it: `const stop = items.StarBomb.used.on(...); stop.off();`

With nothing that listens, an item of this kind does nothing and none is used up.
The file is Forge's: it is written again as items come, go or change their names.

## How many he has

An item with **Uses one up** has a number of its own, whatever Link has of the game's item it is made from: a bomb of yours needs no Bomb Bag.
The number is beside it in Quick Select Items and on the mod's own page, and is kept with the save.

- **How many he can carry** is 30 until you change it.
- **How many he gets at once** is what one on the ground gives, or one that a pot or an enemy drops.
  A chest, a shop and a conversation give one.
- Without **Uses one up** he has it, and uses it as often as he likes.

## Refills

[Whatever gives an item of yours](your-own-items.md#giving-it-to-link) gives a counted one too, each time: a chest, a pot, an enemy, a shop, a conversation, a rule in Blocks.

### On the ground in a map

Any item of yours can lie in a map, also one that is not counted.

- Drag `items/<id>/<id>.tscn` from FileSystem into the map, or use **Put one on the ground** in the item's Inspector with the map open.
- It is a node like any: move it, copy it, delete it, undo it.
- Link takes it once.
  **Comes back after a load** in its Inspector has it there again.
- **Open** in its Inspector goes to the item's own settings.
- Renaming the item's folder takes those in the maps along.
  After a delete Forge asks to take them out of the maps.

## What it needs

- A Longshot with `items.registerUsable`, `items.setUsableCount` and `content.item.independentSlot`, and for what he throws `actors.lifted`, `items.selectNativeItem` and `input.press`.
  The mod's manifest asks for them, so [an older one](export.md#which-longshot-the-mod-needs) keeps the mod off and says why.
- The script (`src/forge-items-use.ts`) asks the player to allow: `actors.read`, `actors.remove`, `actors.spawn`, `actors.write`, `input.read`, `input.write`, `items.grant`, `items.read`, `state.read`, `state.write`, `storage` and `ui.hud`.
  With a manifest of your own that keeps scripts out, the export says that nothing happens.

## Files and code

`item.json` has these keys, each only while it is not the usual:

| Key | Value |
| --- | --- |
| `whenUsed` | `throws`, `throwsAhead` or `yours` |
| `takesOut` | An actor of the game's, or `:<id>` of an item or actor of yours |
| `lift` | `low` (Goron Bracelet), `middle` (Silver), `high` (Golden) |
| `usesUp` | `false` |
| `mostCarried` | 1 to 99 (30) |
| `atOnce` | 1 to `mostCarried` (1) |
| `putsBack` | `false` |

Code: `Forge.Project/OwnItemUse.cs` (the keys), `LiftableThings.cs` (what Link can lift), `OwnItemUseScript.cs` (the script in the mod), `OwnItemEvents.cs` (what your scripts hear), `OwnItemGround.cs`; add-on `ItemInspector.Use.cs`, `OwnItemGroundMaker.cs`.
Tests: `OwnItemUseTests.cs` (with Longshot's test game) and, with Godot, `OwnItemUseEditorTests.cs`.
The game's side: [Items and shops](../formats/items-and-shops.md#a-number-of-its-own), [What Link lifts](../formats/items-and-shops.md#what-link-lifts).
