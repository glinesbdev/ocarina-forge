# Your own screens

**Preview:** no screen laid out in Godot was seen in the game yet.
What was checked, and how, is [at the end](#what-was-checked).

A screen of your own is a scene of Godot's ordinary UI nodes, laid out in the 2D view.
Forge turns it into the mod's script when you save it, so you write no code.

| It can be | What that is |
| --- | --- |
| **On the screen while playing** | A piece of the HUD, such as a counter or a clock. It takes no input |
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
| **Shown** | the HUD, a label | Always, or only from when a rule in Blocks shows it |
| **Stay without the HUD** | the HUD | It is there too while the game hides its own HUD, as in a cutscene |
| **Tab**, **Comes after** | a page | What its tab says, and which of the game's it is beside |
| **Give it a page's size** | a page | There when the size is not the menu's |
| **Over** | a label | The actor, the game's or your own (`:Name`): each one that is near has its label |
| **Height**, **Seen within**, **Seen through things** | a label | How far above its feet, how near Link has to be, and whether walls hide it |

On any node, under **In the game**:

| Row | For | What it does |
| --- | --- | --- |
| **Shown while**, **Hidden while** | all | A flag, or a value of the game that is not 0 |
| **Add a value of the game to the text** | texts and buttons | Puts a value in the text, see below |
| **Bar shows** | a `ProgressBar` | What the bar is as full as |
| **The game's icon** | a `TextureRect` | The icon the game has of an item, in place of a picture. Godot does not show it |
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

### How it comes and goes

An `AnimationPlayer` in the scene with an animation called `enter` plays it as the screen comes: the modulate, the position and the scale of its nodes move, from a track's first key to its last.
One called `exit` is played as a piece of the HUD or a window goes, and moves the topmost node only.
A page and a label are gone at once.

## What of Godot is carried over

- **Nodes:** `Control`, `Panel`, `ColorRect`, `Label`, `Button`, `TextureRect`, `ProgressBar`, the two separators, and the containers `HBox`, `VBox`, `Grid`, `HFlow`, `VFlow`, `Margin`, `Panel`, `Center` and `Scroll`.
- **Layout:** anchors, offsets, smallest sizes, how a node fills its container and in what share, and the space between nodes.
- **Looks:** `StyleBoxFlat` with its colour, border, round corners, padding and shadow, how a button looks under the cursor, chosen, pressed and disabled, and the colour, size and place of a text.
- **Pictures** of your own.
  The export makes a copy that is no larger than the screens need on a 4K screen, as Longshot takes 4 MB for one picture and 16 MB for all of a mod's that are shown at once (counted as dots, not as files).
  When yours together are more than that, the export says so.

Nothing else is carried over, and the Inspector says on each node what the game will not have: a script, a rotation, a scale, a material, a font of your own, an outline or a shadow of a text, or a node of another kind with all that is in it.
An export says the same.
**A picture taken from your game is left out**, as a mod cannot carry that: use one of your own, or **The game's icon**.

A node whose eye is closed in the Scene dock is not in the game.
To show one at some time only, open its eye and use **Shown while**.

## With Blocks

A rule shows a screen for some seconds or until another hides it, asks whether it is shown, and hears which button of a window or a page was pressed: [Blocks: your own screens](blocks-triggers-and-actions.md).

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

## What it needs of Longshot

It was built against nightly-1947.
The mod asks the player only for what its screens use: `ui.hud`, `ui.window`, `ui.pausemenu`, `gfx.world` and `actors.read` for labels, and `state.read` and `items.read` for values.

## What was checked

- **In Longshot's test game** (December 2026, the builder of nightly-1947): all four kinds, the values, bars and flags, what is shown for some seconds, a window's buttons with the controller and B, and rules in Blocks that show, hide, ask and hear.
- **The layout** of more than 30 buttons, in nine kinds of container and with anchors of several kinds, was compared between Godot and Longshot's test game: each is within one px of where Godot has it.
- **A whole adventure** with a piece of the HUD, a window, a page and a label was exported by Godot's own Export, accepted by `mod check`, and run in the test game.
- **Not seen in the game:** all of it.

Code: `Forge.Project/OwnScreens.cs` (the list of screens, their names and what is wrong, in words), `ScreenValues.cs`, `ScreenScript.cs` (the script), `Blocks.Screens.cs` (its blocks); in `addons/ocarina_forge`, `ScreenReader.cs` (a scene, read), `ScreenInspector.cs`, `ScreenExamples.cs` and `NewScreenDialog.cs`.
Tests: `OwnScreensTests.cs`, `ScreenBlocksTests.cs` and `ScreenBlocksPanelTests.cs`, and `OwnScreenEditorTests.cs`, which makes, lays out, exports and renames them in a headless editor.
