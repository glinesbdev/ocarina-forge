# Your own screens

**Preview:** a piece of the HUD laid out in Godot was seen in the game; a window, a page and a label not yet.
What was checked, and how, is [at the end](#what-was-checked).

A screen of your own is a scene of Godot's ordinary UI nodes, laid out in the 2D view.
Forge turns it into the mod's script when you save it, so you write no code.

| It can be | What that is |
| --- | --- |
| **On the screen while playing** | A piece of the HUD, such as a counter or a clock. It takes no input. It can also be there [in menus, scenes and loads](#what-the-game-is-doing) |
| **A window with choices** | It takes the controller and the keys while it is open. A rule in Blocks shows it, and B closes it |
| **A page of the + menu** | It has a tab of its own beside the game's, or in the menu of the - button after the map |
| **A label over someone** | It stands over an actor in the world: a name, or how much health is left |

## Make one

1. In FileSystem, right-click a folder and choose **Create New > Screen...**.
2. Write its name, choose what it is, and press **Create**.
   It is the scene `ui/<name>.tscn`, it opens in the 2D view, and it has something in it to begin with.
3. Lay it out as any Godot scene: move and add nodes, put them in containers, and change colours and sizes in the Inspector.
   The new screens of a project share one look, `ui/look.tres`, an ordinary Godot theme: a change of it changes them all.
4. Select the topmost node: **Screen** in the Inspector says what the scene is.
   Every node in it has **In the game**.
5. Save the scene, and export.

The view is 1280 x 720 here, and the game makes what you lay out as large as the player's screen: you need not work out any sizes.
Anchors work as in Godot, so what is anchored to a side stays there.

A screen is a file directly in `ui/`, whose name is the screen's.
A scene in there that is **A part of other screens** is no screen by itself: drag it into others, and a change of it changes them.

## What the Inspector has

On the topmost node, under **Screen**:

| Row | For | What it does |
| --- | --- | --- |
| **What it is** | all | One of the four above, or a part |
| **Shown** | the HUD, a label | From the start, or only from when a rule in Blocks shows it |
| **There while** | the HUD, a label | [What the game is doing](#what-the-game-is-doing) while it is there. A new one has **Link is in play** alone |
| **Tab**, **Comes after** | a page | What its tab says, and which of the game's it is beside |
| **Give it a page's size** | a page | There when the size is not the menu's |
| **Over** | a label | The actor, the game's or your own (`:Name`): each one that is near has its label |
| **Height**, **Seen within**, **Seen through things** | a label | How far above its feet, how near Link has to be, and whether walls hide it |

On any node, under **In the game**:

| Row | For | What it does |
| --- | --- | --- |
| **Shown while**, **Hidden while** | all | [What the game is doing](#what-the-game-is-doing), a flag, or a value of the game that is not 0 |
| **Add a value of the game to the text** | texts and buttons | Puts a value in the text, see below |
| **Bar shows** | a `ProgressBar` | What the bar is as full as |
| **The game's icon** | a `TextureRect` | One of [the game's icons](#the-games-icons) as its **Texture** |
| **Closes the window** | a `Button` in a window | The window goes when the player presses it |

### Values of the game

They stand in braces in a text, and the game shows what they are as it plays: `You have {rupees} rupees`.

| Value | What it is |
| --- | --- |
| `{hearts}`, `{maxHearts}`, `{magic}`, `{maxMagic}`, `{rupees}` | Link's |
| `{clock}`, `{timeOfDay}` | The time of day, as 13:30 and as 13.5 |
| `{flag:Name}` | A flag's value |
| `{item:Item_Bomb}`, `{item:MoonDisc}` | How many Link has of one of the game's items, or of [one of your own](your-own-items.md) |
| `{actorHearts}`, `{actorMaxHearts}` | Of whom a label is over |

A name in braces that is none of these is shown as it is written, and the Inspector says so.

### What the game is doing

A piece of the HUD and a label are there while Link is in play, and gone in the game's menus, in a conversation, in a load and at the title screen.
**There while** on the topmost node changes that: tick what else it is to be there for.

| Tick | When that is |
| --- | --- |
| **Link is in play** | The player moves Link |
| **A menu is open** | The + menu or the one of the - button is open, or something else holds the game still |
| **A conversation or a cutscene goes on** | Somebody talks, or a scene plays: the game's own, or one of your mod's |
| **The game loads** | From one map to the next, and a save |
| **The title screen is there** | The file select too: before a save is chosen |

A label has the first and the third only, as there is nobody in the world to stand over in the others.

- **One node only:** **Shown while** and **Hidden while** offer the same five first.
  A picture can be there only while a menu is open, in a piece that is there for both.
- **In Blocks:** a rule can run as the game goes from one to another, and test which it is: [Blocks: what the game is doing](blocks-triggers-and-actions.md).
- **A conversation and a cutscene are one**, as Longshot does not tell them apart.
  A rule can tell your own apart, with **the conversation open** and **the cutscene playing**.
- A piece that is out of sight because of this still counts as shown: a rule that asks says so, and `enter` does not play again as it comes back.
- A window and a page are there for as long as they are open, so they have no such row.
- A piece made before this row was there is there in play alone, and in all five when **Stay without the HUD** was on.

### The game's icons

The icons of the game's items, map and menus are in the project, in `res://textures/icons/`.
Forge makes them from your own game files as the project opens, and says so when they are there: 477 in all, in some seconds.

| Folder | What is in it |
| --- | --- |
| `items/` | One for each item, by its name, such as `Item_Bomb` |
| `map/` | What the map marks |
| `menus/` | The small pictures of the menus: buttons, hearts, arrows, frames |

Drag one onto a node's **Texture** as any other picture, or pick it by name in **The game's icon**.

- **The mod has none of them:** it says the icon's name, and the player's own game shows its picture.
  A copy of one in another folder is known too, and is left out of the mod wherever you use it.
- An icon can have a **Modulate** and every **Stretch Mode**, as a picture of yours has.
- They cannot be the look of an actor or a texture of your mod.
- Not there: the pictures of the map itself, the names of bosses, and those of the menus that are larger than 256 dots, as Longshot does not show them by a name.

### How it comes and goes

An `AnimationPlayer` in the scene with an animation called `enter` plays it as the screen comes: the modulate, the position and the scale of its nodes move, from a track's first key to its last.
One called `exit` is played as a piece of the HUD or a window goes, and moves the topmost node only.
A page and a label are gone at once.

## What of Godot is carried over

- **Nodes:** `Control`, `Panel`, `ColorRect`, `Label`, `Button`, `TextureRect`, `ProgressBar`, the two separators, and the containers `HBox`, `VBox`, `Grid`, `HFlow`, `VFlow`, `Margin`, `Panel`, `Center` and `Scroll`.
- **Layout:** anchors, offsets, smallest sizes, how a node fills its container and in what share, and the space between nodes.
- **Looks:** `StyleBoxFlat` with its colour, border, round corners, padding and shadow, how a button looks under the cursor, chosen, pressed and disabled, and the colour, size and place of a text.
- **Pictures** of your own.
  The export makes a copy that is no larger than the screens need on a 4K screen, as Longshot takes 4 MB for one picture and 16 MB for all of a mod's that are shown at once (counted as dots, not as files), and 64 of them.
  The game's icons count among them.
  When yours together are more than that, the export says so.
- **The game's icons**, by their names.

Nothing else is carried over, and the Inspector says on each node what the game will not have: a script, a rotation, a scale, a material, a font of your own, an outline or a shadow of a text, or a node of another kind with all that is in it.
An export says the same.
**Any other picture taken from your game is left out**, such as a texture of a map, as a mod cannot carry that: use one of your own, or one of [the game's icons](#the-games-icons).

A node whose eye is closed in the Scene dock is not in the game.
To show one at some time only, open its eye and use **Shown while**.

## With Blocks

A rule shows a screen for some seconds or until another hides it, asks whether it is shown, and hears which button of a window or a page was pressed: [Blocks: your own screens](blocks-triggers-and-actions.md).
When a rule for the menu shows a piece that is there in play alone, its card says so.

A window that asks for a fight, for example, is two rules:

- **When** Link enters a trigger area, **show the screen** `Ask`.
- **When a button of** `Ask` **is pressed**, if **which button** is `Yes`, make an actor appear.

## In a script

Forge writes `mod/src/screens.generated.tsx` and has the mod's first script load it.

```ts
import { screens } from "./screens.generated.tsx";

screens.show("Ask");
screens.pressed.on((e) => { if (e.screen === "Ask" && e.button === "Yes") { /* The fight begins. */ } });
```

| Call | What it does |
| --- | --- |
| `screens.show(name, seconds)` | Shows one; without seconds, until it is hidden or the player closes it |
| `screens.hide(name)` | Hides one |
| `screens.isShown(name)` | Whether it is there |
| `screens.pressed.on(then)` | Calls you with the screen and the button each time one is pressed |

## Rename and delete

Both are done in FileSystem.
At a new name, your rules in Blocks follow.
A screen follows too when an item it shows or an actor it is over gets another name.
A script of your own stays as it is.
When a screen is deleted that a rule still names, Forge says so.

## What cannot be done yet

- The game's own hearts, magic and rupees cannot be hidden one by one or replaced: a mod can only add to them.
- The game writes with its own letters, which are not as wide as Godot's: a text can take more or less room, so leave some.
- No rule hears that a window was closed with B.
- The player cannot get to a button on the HUD or in a label.
- A mod has at most 8 pieces of the HUD and 64 labels at once.
- No model turns on a page, as one does on the game's: only a picture that stands still.
- Another text in each language: every language gets the words you wrote.
- A conversation and a cutscene of the game's cannot be told apart.

## What it needs of Longshot

It was built against nightly-1947.
The mod asks the player only for what its screens use: `ui.hud`, `ui.window`, `ui.pausemenu`, `gfx.world` and `actors.read` for labels, `state.read` for what the game is doing and for values, and `items.read` for how many Link has.

## What was checked

- **In Longshot's test game** (December 2026, the builder of nightly-1947): all four kinds, the values, bars and flags, what is shown for some seconds, a window's buttons with the controller and B, and rules in Blocks that show, hide, ask and hear.
- **The layout** of more than 30 buttons, in nine kinds of container and with anchors of several kinds, was compared between Godot and Longshot's test game: each is within one px of where Godot has it.
- **A whole adventure** with a piece of the HUD, a window, a page and a label was exported by Godot's own Export, accepted by `mod check`, and run in the test game.
- **What the game is doing** (the same builder): pieces of the HUD, labels, single nodes and rules through play, a menu, a conversation, a load, the title screen and a cutscene of the mod's own.
  Longshot's check also takes the five as all that it knows.
- **The game's icons:** all 477 were read from a real dump and looked at, and the test game takes both kinds by name.
  A whole adventure with one of each folder was exported by Godot, had none of the files in it, and was accepted by `mod check`.
- **Seen in the game** (the owner, 2026-12-28 and 2026-12-29, nightly-1947): all four kinds, with values, a picture of its own and one of the game's item icons; a window that a rule shows, that comes with its `enter`, and whose button another rule hears; and **There while**.
- **Not seen in the game, or not told of:** an `exit`, the game's icons of the map and of the menus, and a rule in Blocks that asks what the game is doing.

Code: `Forge.Project/OwnScreens.cs` (the list of screens, their names and what is wrong, in words), `ScreenValues.cs`, `GameDoing.cs` (what the game is doing), `GameIcons.cs` (the icons in a project; `Forge.Import/Bntx/GameIconReader.cs` reads them), `ScreenScript.cs` (the script), `Blocks.Screens.cs` (its blocks); in `addons/ocarina_forge`, `ScreenReader.cs` (a scene, read), `ScreenInspector.cs`, `ScreenExamples.cs` and `NewScreenDialog.cs`.
Tests: `OwnScreensTests.cs`, `GameDoingTests.cs`, `GameIconsTests.cs`, `GameIconTests.cs`, `ScreenBlocksTests.cs` and `ScreenBlocksPanelTests.cs`, and `OwnScreenEditorTests.cs`, which makes, lays out, exports and renames them in a headless editor.
