# Your own screens

**Preview:** all four kinds were seen in the game, and what was [taken from Link](#what-was-taken-from-link) and [given to him](#what-was-given-to-link); of [the looks of the game's own](#the-looks-of-the-games-own) only a window with their theme.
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
2. Write its name, choose what it is and what it **starts as**, and press **Create**.
   It is the scene `ui/<name>.tscn`, it opens in the 2D view, and it has something in it to begin with: a few plain nodes, or [a copy of how the game does it](#the-looks-of-the-games-own).
3. Lay it out as any Godot scene: move and add nodes, put them in containers, and change colours and sizes in the Inspector.
   The simple screens of a project share one look, `ui/look.tres`, and those that look like the game's another, `ui/game.tres`.
   Both are ordinary Godot themes, and a change of one changes all that have it.
4. Select the topmost node: **Screen** in the Inspector says what the scene is.
   Every node in it has **In the game**.
5. Save the scene, and export.

The view is 1280 x 720 here, and the game makes what you lay out as large as the player's screen: you need not work out any sizes.
Anchors work as in Godot, so what is anchored to a side stays there.

A screen is a file directly in `ui/`, whose name is the screen's.
A scene in there that is **A part of other screens** is no screen by itself: drag it into others, and a change of it changes them.

## The looks of the game's own

**Starts as** in the dialog has a screen for each thing the game itself shows, laid out as the game has it, and working as it is.
Change the words, the values and the pictures; what you do not need, delete.

| It is | It can start as |
| --- | --- |
| **On the screen while playing** | What was taken from Link, what was given to him, what Link found, a number with its picture, hearts and magic, an item in play, what the buttons do, what to do next, the name of a place, the name of a large place, a new quest, a small notice, the time of a minigame, how something is done, what Navi tells of an enemy, words without a box |
| **A window with choices** | A conversation with answers, Navi speaks, a signboard, a question of the game, a ware in a shop, what an item is, the end of the game |
| **A page of the + menu** | The page of quests, the page of items, the page of options |
| **A label over someone** | What someone says in passing, an enemy's name and health, a name on a plate |

They are your own screens, and the game's stay as they are: a mod cannot change those, and only adds to them.

### Its theme

What makes them look so is the theme `ui/game.tres`, which Forge puts in the project with the first of them.
Set it as the **Theme** of the topmost node of any screen, and its panels, buttons, bars and texts look like those of the game's menus.

For the look of one certain thing, choose it as the node's **Theme Type Variation** in the Inspector:

| Node | Its looks |
| --- | --- |
| `PanelContainer` | `TalkBox`, `NaviBox`, `Signboard`, `SystemMessage`, `ShopBox`, `ObjectiveBox`, `SideBox`, `NamePlate`, `NumberPlate`, `PricePlate`, `MapPlate`, `HintBar`, `TimerBar`, `QuestNotice`, `Balloon`, `PlaceFrame`, `HudSquare` |
| `Button` | `ChoiceButton` (an answer), `ListRow` (a row of a menu), `ItemSquare` (a square of the page of items) |
| `Label` | `Title` (the heading of a screen, as in the simple look), `PlaceName`, `TitleText`, `NameText`, `SectionTitle`, `TalkText`, `SmallText`, `DimText`, `NumberText`, `CountText` (how many there are of an item, on its square), `TotalText` (of how many), `MoreText`, `LessText`, `KeyCap`, `PlateText`, `BalloonText`, `GameOverText` |
| `HSeparator` | `HeadingLine`, `KnotLine`, `CurlLine` |
| `ProgressBar` | `MagicBar`, `LifeBar` |

- **The theme is yours** once it is there: change a colour in it, and every screen with it follows.
  A newer Forge adds what it lacks, puts right what an earlier one had wrong and you have not changed, and leaves the rest alone.
  It does so as Godot opens the project, and says it.
- **The button that is chosen** has the light of the game's menus round it, a white line with a blue glow, whether the player chose it with the keys or with the mouse.
  The light reaches 11 px beyond the button here, so leave that much room between buttons, and at the side of a list that scrolls.
- **Its letters** are the game's, in `res://textures/fonts/`, so a text is as wide in Godot as in the game.
  Forge reads them from your own game files, and no mod has them: the player's game writes with its own.
  They are three for texts, and [two for numbers](#the-letters-of-its-numbers).
- **Its frames** are pieces of the game's where Longshot can show those ([`frames/`](#the-games-icons)), and drawings of Forge's in place of the others.
  So a box is like the game's, and not the same to the dot.

A box can be made of several looks, one in front of the other: that is a `StyleBoxLayers`, which Godot offers beside its own styles once Forge is there.
Each layer has a style, a scale, and a place on the box, by anchors and offsets as a node has.

### The letters of its numbers

The game writes its numbers with two fonts of their own, `NinDev-Number` and `NinDev-NumberDeco`.
The second is for how many there are of an item, and some of its digits go below the line.
The theme has the first in `NumberText`, `TotalText`, `MoreText` and `LessText`, and the second in `CountText`.

- **They have digits only**, spaces and `+ , - . / :`.
  A label with any other letter in it is written with the plain face, all of it, and the Inspector says so.
  A value of the game in braces is a number, so it can stand in one.
- **Only a `Label` has them**: a button and the per cent of a bar are written with the plain face.
- **The mod asks for one more permission**, `romfs.read`: *Can read the game's own files on this PC (never with the network)*.
  Longshot has no name for these two, so the mod reads them from the player's own game as it starts, and draws the digits.
  It asks only when one of its screens has such a number.
- **A mod that uses the network cannot have them**, as Longshot refuses both together.
  Give those labels one of the other three faces under **Theme Overrides > Fonts**, and the permission is gone.
- Where the player's game cannot be read, the numbers are there with the plain face.

## The keys of a window

While a window is open, the player's keys go to it.
It hears these, which are Longshot's own for every mod's window, and not the keys the player has the game's buttons on:

| To | With a controller | On the keyboard |
| --- | --- | --- |
| Press the button that is chosen | A | Enter or Space |
| Close the window | B | Esc |
| Go to another button | the stick or the directions | the arrows, or W A S D |

The mouse presses any button of it.
So a player who has the game's A on E presses E in the game's own menus, and Enter in a window of yours.

Every window Forge makes says so at its foot, as the game's menus do.
What stands there is the button of a controller when the player has one in hand, and else the key.
To have it in a window of your own, add a `Label` and set **Shows the button for** to **confirm (A)** or **go back (B)**.

## What was taken from Link

The game shows nothing when a rule takes something from Link.
A screen of yours does it: what it was, how many went, and how many are left.

1. In Blocks, tick **show it** beside **take an item from Link** or a decrease of his rupees.
2. When the mod has no screen for it yet, Forge makes `ui/Taken.tscn`: change it as you like.

Any piece of the HUD can be such a screen: set **Shown** on its topmost node to **When a rule takes something**, and **Stays** to the seconds it is there.

- **The picture:** a `TextureRect` with **Shows what was taken** ticked has the icon of what it was, one of your own items too.
- **The numbers:** `{item:taken}`, `{item:left}` and `{item:total}` in a text: how many went, how many are left, and [how many he can carry](#how-many-link-can-carry).
  Nothing limits some things, and `{item:total}` is then 0: **Shown while** `item:total > 0` hides the "of 30" for those.
- **Its name:** `{item:name}`.
- **One after another:** when a rule takes two things, the second is shown after the first.
  The same thing taken again before its turn is added to its number.
- What Link did not have is not shown, since nothing was taken.
- When it is taken in a menu or a conversation, it is shown when Link is in play again.

## What was given to Link

The game shows only what Link gets a number of: rupees, ammunition, magic beans, and an item of yours that is used up.
A sword, a shield, a tunic, a mask, a bag, a bottle, a song or a key item that a rule gives comes with nothing to see.
A screen of yours shows those.
This was seen in the game (2026-12-31, nightly-2083, as a child, outside and in a house): whole names, over Link's head and going with him, as the game's own window does.

1. In Blocks, choose such an item beside **give Link an item** or **put on, given if he lacks it**: **show it** is ticked at once.
2. When the mod has no screen for it yet, Forge makes `ui/Given.tscn`: change it as you like.

Any piece of the HUD can be such a screen: set **Shown** on its topmost node to **When a rule gives something**, and **Stays** to the seconds it is there.

- **The picture:** a `TextureRect` with **Shows what was given** ticked has the icon of what it was, one of your own items too.
  The game has no icon of a song, a medallion or a spiritual stone, so those have only their name.
- **Its name:** `{item:name}`, in the player's language, as long as it is.
- **The numbers:** `{item:given}`, `{item:has}` and `{item:total}` in a text: how many it was, how many he has now, and [how many he can carry](#how-many-link-can-carry).
  The screen Forge makes has the name where the game's window has its number, and is over Link's head and [moves with him](#what-the-inspector-has), as the game's is.
  When he has more than one of it, that number is below the name.
- **Once he has it:** it opens after the gift has arrived, and not when the game could not take it.
  What is to be put on and he had already is no gift, and is not shown.
  A sword that a rule gives to him a second time is shown again, though he still has one: ask for **how many Link holds of** it in the rule to prevent that.
- **One after another**, as [what was taken](#what-was-taken-from-link) is, and never at the same time as that.
- **In a conversation, a menu or a cutscene** the gift itself waits: he gets it, and sees it, when he is in play again.
- What the game shows itself is never shown a second time here.
  When one rule gives a sword and rupees, though, the game's window and yours can be over Link together, since a mod is not told when the game's is there.

## What the Inspector has

On the topmost node, under **Screen**:

| Row | For | What it does |
| --- | --- | --- |
| **What it is** | all | One of the four above, or a part |
| **Shown** | the HUD, a label | From the start, or only from when a rule in Blocks shows it; a piece of the HUD also [when a rule takes something](#what-was-taken-from-link) or [when a rule gives something](#what-was-given-to-link) |
| **Stays** | such a piece | For how many seconds it is there each time |
| **Moves with Link** | the HUD | The middle of the scene is on the top of Link's head and goes where he goes, as the game's own window for what he picks up does. Off, the piece keeps its place on the screen. The three looks for what was taken, given and found have it on |
| **There while** | the HUD, a label | [What the game is doing](#what-the-game-is-doing) while it is there. A new one has **Link is in play** alone |
| **Hides of the game's HUD** | the HUD, a label, a window | [What the game does not show](#in-place-of-the-games-own) while your screen is there |
| **Tab**, **Comes after** | a page | What its tab says, and which of the game's it is beside |
| **Give it a page's size** | a page | There when the size is not the menu's |
| **Over** | a label | The actor, the game's or your own (`:Name`): each one that is near has its label |
| **Height** | a label | How far above its feet the label's lower side is |
| **Put it over the head** | a label | Sets the height by the actor's model: a little above the top of it. It is there when the project has the model |
| **Stands by** | a label | What of it is over the actor: its middle, its left end or its right end. [What someone says](#what-someone-says) in the game begins over them |
| **Seen within**, **Seen through things** | a label | How near Link has to be, and whether walls hide it |

On any node, under **In the game**:

| Row | For | What it does |
| --- | --- | --- |
| **Shown while**, **Hidden while** | all | [What the game is doing](#what-the-game-is-doing), a flag, a value of the game that is not 0, or one compared: `link:rupees >= 100` |
| **Add a value of the game to the text** | texts and buttons | Puts a value in the text, see below |
| **Shows** | a `Label` | A value of the game in place of the text, or a text with values in it. The label's own text is then a sample, which only you see |
| **Shows the button for** | a `Label` | The button that does this in place of the text: the player's own, of a controller or a keyboard |
| **Bar shows** | a `ProgressBar`, a `TextureProgressBar` | What the bar is as full as, see below |
| **The game's icon** | a `TextureRect` | One of [the game's icons](#the-games-icons) as its **Texture** |
| **Shows what was taken** | a `TextureRect` | The picture of [what a rule took](#what-was-taken-from-link), or **Shows what was given** for [what it gave](#what-was-given-to-link) |
| **Closes the window** | a `Button` in a window | The window goes when the player presses it |

**How long a text is:** as long as its words in the game, as a `Label` is in Godot: it goes on past the edge of what it is in, to the side its **Grow Direction** says.
So it has room for a name that is longer than the sample you see, and the width you give it is the least it has.
To have it cut off where the `Label` ends, tick **Clip Text** or choose a **Text Overrun Behavior**; to have it go on below, choose an **Autowrap Mode**.

**How full a bar is:** one whose **Min Value** and **Max Value** are Godot's own, 0 and 100, is full at the most there can be of what it shows: Link's hearts, his magic, his wallet, or [what his bag holds](#how-many-link-can-carry).
For what has no such most it is full at 100.
A bar with a range of its own keeps it: a heart of a row is one from 2 to 3.

### What someone says

The game's balloon has its tail at the left, and begins over who speaks.
A new screen with the look **What someone says in passing** does the same.
Choose who it is **Over**, and press **Put it over the head**.

A balloon you made with an older Forge has its middle over them.
To have it where the game's is, set these:

1. On the topmost node: **Stands by** to **Its left end**, and press **Put it over the head**.
2. On the same node, under **Offset Transform**: on, with 7 and -7 as its position.
3. On the `Label` in it: the **Theme Type Variation** `BalloonText`, which is as large as the game's letters.

### Values of the game

They stand in braces in a text, and the game shows what they are as it plays: `You have {link:rupees} rupees`.
A value is named by what it is of, a colon, and what of it: `{actor:name}`, `{actor:health}`.
[Blocks](blocks.md#the-games-values) and [cutscenes](cutscenes.md#live-values-in-a-cutscene) use the same names.

| Value | What it is |
| --- | --- |
| `{link:hearts}`, `{link:maxHearts}` | Link's hearts, and the most he can have |
| `{link:health}`, `{link:maxHealth}` | The same in the points the game counts, 4 to a heart |
| `{link:magic}`, `{link:maxMagic}` | His magic, and the most he can have |
| `{link:rupees}`, `{link:maxRupees}` | His rupees, and how many his wallet holds |
| `{link:age}` | `child` or `adult` |
| `{link:sword:name}`, `{link:sword}`, and so with `shield`, `tunic`, `mask` and `boots` | What he wears there: its [name](#the-names-of-things), and the game's own name for it. `none` when there is nothing, and for his own Kokiri Tunic |
| `{map:name}`, `{map:file}` | The place Link is in |
| `{time:clock}`, `{time:hour}` | The time of day, as 13:30 and as 13.5 |
| `{game:doing}` | [What the game is doing](#what-the-game-is-doing) |
| `{cutscene:playing}`, `{talk:open}` | Which of your cutscenes plays and which of your conversations is open, or `none` |
| `{flag:Name}` | A flag's value |
| `{item:Item_Bomb:count}`, `{item:MoonDisc:count}` | How many Link has of one of the game's items, or of [one of your own](your-own-items.md) |
| `{item:Item_Bomb:total}` | [How many Link can carry](#how-many-link-can-carry) of it |
| `{item:Item_Bomb:name}` | Its name |
| `{actor:name}`, `{actor:file}` | Of whom a label is over |
| `{actor:health}`, `{actor:maxHealth}` | Its health, and the most it can have, in the points a hit takes |
| `{item:name}`, `{item:file}`, `{item:taken}`, `{item:left}`, `{item:total}` | Of [what a rule took](#what-was-taken-from-link), on the screen that shows it |
| `{item:name}`, `{item:file}`, `{item:given}`, `{item:has}`, `{item:total}` | Of [what a rule gave](#what-was-given-to-link), on the screen that shows it |

A name in braces that is none of these is shown as it is written, and the Inspector says so.
Where no text stands around it, as in **Shown while** and **Bar shows**, a value has no braces: `actor:health`, `flag:Name`.

### The names of things

`{actor:name}`, `{item:name}`, `{map:name}` and the others that end in `name` are what the game shows the player, in the player's language.
What stands beside them is the game's own name for the same thing: `{actor:file}` is `Enemy_Octorok`, and `{map:file}` is `KokiriForest_Child`.

- An actor or an item of your own has the name you gave it.
- What the game has no name for, as most objects, is shown by its file.
- The game gives a name a moment after it is asked for the first time; until then the file's name is there.

### How many Link can carry

`{item:Item_Bomb:count}/{item:Item_Bomb:total}` is his bombs and what his bomb bag holds, such as 18/30.

| Of | What the number is |
| --- | --- |
| Arrows, bombs and Bombchus, Deku Nuts, Deku Seeds, Deku Sticks | What his quiver or bag holds now, a larger one of a mod's too; 0 while he has none |
| Rupees | What his wallet holds |
| Magic beans, business scrubs' seeds, gold Skulltula tokens | Always the same: 10, 30 and 100 |
| [One of your own](your-own-items.md) | That of the item it is made from, or, for one Link [uses up](items-link-uses.md#how-many-he-has), the number you gave it |
| Everything else | 0, as nothing limits it |

Bombs and Bombchus are in one bag, so both have its number.
The Inspector offers a total only for what has one.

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

### In place of the game's own

**Preview:** run in Longshot's test game, not in the game yet.

A screen can hide the game's own HUD while it is there, and so take its place: tick what it hides at **Hides of the game's HUD** on its topmost node.
Your screens stay, as only the game's own is hidden.

| Tick | What that is |
| --- | --- |
| **Everything** | The whole HUD: the hearts, the rupees, the magic, the buttons, the minimap and the rest |
| **Minimap** | The small map in the corner |
| **Lock-on arrows** | The arrows round what Link looks at |
| **Mask**, **Boots**, **Ocarina**, **Navi on the D-pad** | One of the four pictures of the D-pad each |

- **The hearts, the rupees, the magic and the buttons** go only with everything, as Longshot hides none of them alone.
  To have other hearts, hide everything and lay out all that you want to keep: [the looks of the game's own](#the-looks-of-the-games-own) have most of it.
- **Everything comes back by itself** in a conversation and a cutscene, since the game's text boxes are part of its HUD, and is hidden again after.
  One part alone stays hidden there, if your screen is there too.
- It is hidden while your screen is there and in sight: **There while**, and **Shown while** of the topmost node, count too.
- A page has no such row, as the game shows none of its HUD in the + menu.
- **Without a screen**, a rule in Blocks does the same: [**hide or show the game's HUD**](blocks-triggers-and-actions.md).
  A rule does not show again what a screen hides: hide that screen.

### The game's icons

The icons of the game's items, map and menus are in the project, in `res://textures/icons/`.
Forge makes them from your own game files as the project opens, and says so when they are there: 477 icons and 14 pieces of frames, in some seconds.

| Folder | What is in it |
| --- | --- |
| `items/` | One for each item, by its name, such as `Item_Bomb` |
| `map/` | What the map marks |
| `menus/` | The small pictures of the menus: buttons, hearts, arrows |
| `frames/` | The pieces that the menus' boxes, rows and squares are made of |

Drag one onto a node's **Texture** as any other picture, or pick it by name in **The game's icon**.

- **The mod has none of them:** it says the icon's name, and the player's own game shows its picture.
  A copy of one in another folder is known too, and is left out of the mod wherever you use it.
- An icon can have a **Modulate** and every **Stretch Mode**, as a picture of yours has.
- **Only a piece of a frame** can be a box's style (`StyleBoxTexture`), a `NinePatchRect` or a `TextureProgressBar`, or be shown in part.
  An icon of the other three folders is shown whole.
- They cannot be the look of an actor or a texture of your mod.
- Not there: the pictures of the map itself, the names of bosses, and those of the menus that are larger than 256 dots, as Longshot does not show them by a name.
  Of the large ones it knows 14, and they are in `frames/`.

### How it comes and goes

An `AnimationPlayer` in the scene with an animation called `enter` plays it as the screen comes: the modulate, the position, the scale and the offset transform of its nodes move, from a track's first key to its last.
One called `exit` is played as a piece of the HUD or a window goes, and moves the topmost node only.
A page and a label are gone at once.
Each is played once: a loop set in Godot is not in the game, and the Inspector and the export's notes say so.
A node stays where `enter` ends.
Godot shows the first moment of an animation once you select its player, and a scene saved then has the node there: Forge reads it where `enter` ends all the same.
A `position` track has places on the screen and not distances: after you move such a node, move both keys of its track as far, or Godot puts it back as soon as it shows the animation.

### Pictures that turn

A `TextureRect` with a picture of your own can be turned, by its **Rotation** or by the one of its **Offset Transform**, about its pivot as in Godot.
A track of `enter` for either turns it as the screen comes, with all its keys and their easing.
It turns once, and stays as the last key has it.

Longshot turns none of a mod's own pictures, so Forge draws yours at each angle, all in one picture, and the mod shows one after the other.
This is what follows from it:

- What is in the node is not turned with it, and neither is anything that is no picture of yours, such as one of the game's icons or the picture of what was taken or given.
- It does not turn as the screen goes: only the topmost node moves in `exit`.
- A fast turn of a large picture goes in steps you may see, since Longshot takes 4 MB for one picture: one of 120 by 80 px has about 30 of them for a full turn.
  Clear dots round a picture cost nothing, only how far what is seen goes from the middle.
- It counts among [the pictures there is room for](#what-of-godot-is-carried-over), and takes far more of it than one that stands still.
  Longshot leaves out what is too much, so several share the room there is: with many of them each is less sharp and has fewer steps.

## What of Godot is carried over

- **Nodes:** `Control`, `Panel`, `ColorRect`, `Label`, `Button`, `TextureRect`, `NinePatchRect`, `ProgressBar`, `TextureProgressBar`, the two separators, and the containers `HBox`, `VBox`, `Grid`, `HFlow`, `VFlow`, `Margin`, `Panel`, `Center` and `Scroll`.
- **Layout:** anchors, offsets, the least and the most size (`custom_minimum_size`, `custom_maximum_size`), how a node fills its container and in what share, and the space between nodes.
- **Where it is drawn:** the position and the scale of a node's **Offset Transform**, and its **Scale**, each about its pivot, with all that is in the node.
  The place it has among the others stays as it was, as in Godot.
- **How a picture is turned**: [pictures that turn](#pictures-that-turn).
- **Looks:** `StyleBoxFlat` with its colour, border, round corners, padding and shadow, `StyleBoxTexture` with its margins, `StyleBoxLine`, and `StyleBoxLayers` made of those; how a button looks under the cursor, chosen, pressed and disabled; and the colour, size and place of a text.
- **The game's letters**, the three faces for texts and the two for numbers, from `res://textures/fonts/`.
- **Pictures** of your own.
  The export makes a copy that is no larger than the screens need on a 4K screen, as Longshot takes 4 MB for one picture and 16 MB for all of a mod's that are shown at once (counted as dots, not as files), and 64 of them.
  The game's icons count among them.
  When yours together are more than that, the export says so.
- **The game's icons**, by their names.

Nothing else is carried over, and the Inspector says on each node what the game will not have: a script, the rotation of anything but a picture of yours, a scale that is not the same across and down, a material, a font of your own, an outline or a shadow of a text, or a node of another kind with all that is in it.
An export says the same.
**Any other picture taken from your game is left out**, such as a texture of a map, as a mod cannot carry that: use one of your own, or one of [the game's icons](#the-games-icons).

A node whose eye is closed in the Scene dock is not in the game.
To show one at some time only, open its eye and use **Shown while**.

## With Blocks

A rule shows a screen for some seconds or until another hides it, asks whether it is shown, and hears which button of a window or a page was pressed: [Blocks: your own screens](blocks-triggers-and-actions.md).
When a rule for the menu shows a piece that is there in play alone, its card says so.
Where a rule takes something from Link, **show it** opens [the screen for that](#what-was-taken-from-link), and where it gives something the game does not show, [the one for that](#what-was-given-to-link).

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
| `screens.took(what, taken, left)` | Opens the screens that show [what was taken](#what-was-taken-from-link), as **show it** does: the item's name in the game, how many, and how many are left |
| `screens.gave(what, given, has)` | The same for [what was given](#what-was-given-to-link): the item's name in the game, how many, and how many he has now. It is there when the mod has such a screen or a script calls it |
| `screens.pressed.on(then)` | Calls you with the screen and the button each time one is pressed |

## Rename and delete

Both are done in FileSystem.
At a new name, your rules in Blocks follow.
A screen follows too when an item it shows or an actor it is over gets another name.
A script of your own stays as it is.
When a screen is deleted that a rule still names, Forge says so.

## What cannot be done yet

- The game's own hearts, magic, rupees and buttons cannot be hidden one by one: only [the whole HUD](#in-place-of-the-games-own) can, with a screen of yours in its place.
- The game writes with its own letters.
  In a simple screen Godot shows others, and a text can take more or less room in the game: leave some, or give it one of the fonts in `res://textures/fonts/`.
- The signs of the game's buttons are a font Longshot has no name for: **Shows the button for** has them.
- The game's numbers have a slight shadow, and those of a screen of yours have none.
- The game's balloon sways a little, and one of yours stands still over its actor.
- An actor that is larger or smaller on a map than its model is not measured so by **Put it over the head**: set the **Height** yourself.
- A row of a `GridContainer` can be of another height than in Godot when a node in it has a most height.
- A picture whose sides keep their size is drawn in the game in up to nine pieces, which meet without a line between them.
  While an animation makes such a box larger or smaller, a faint line can show between them.
- 196 of the pictures the game's own screens are made of have no name in Longshot, so a mod cannot show them: Forge's drawings stand for those the looks need.
- No rule hears that a window was closed with B.
- A window does not hear the keyboard keys that the player has the game's A and B on, only [its own](#the-keys-of-a-window).
- The player cannot get to a button on the HUD or in a label.
- A mod has at most 8 pieces of the HUD and 64 labels at once.
- No model turns on a page, as one does on the game's: only a picture that stands still.
- Another text in each language: every language gets the words you wrote.
- A conversation and a cutscene of the game's cannot be told apart.

## What it needs of Longshot

It was built against nightly-1947.
**Shows the button for** asks for `ui.buttonPrompt.gameIcon`; where a Longshot lacks it, the button is Longshot's own drawing.
The mod asks the player only for what its screens use: `ui.hud`, `ui.window`, `ui.pausemenu`, `gfx.world` and `actors.read` for labels, `state.read` for what the game is doing and for values, `items.read` for how many Link has, `content.read` for [the names of things](#the-names-of-things) and the icon of what was given, `camera.write` to hide [the game's whole HUD](#in-place-of-the-games-own) (`ui.hud` for a part of it), and `romfs.read` for [the game's numbers](#the-letters-of-its-numbers).

## What was checked

- **In Longshot's test game** (December 2026, the builder of nightly-1947): all four kinds, the values, bars and flags, what is shown for some seconds, a window's buttons with the controller and B, and rules in Blocks that show, hide, ask and hear.
- **The layout** of more than 30 buttons, in nine kinds of container and with anchors of several kinds, was compared between Godot and Longshot's test game: each is within one px of where Godot has it.
- **A whole adventure** with a piece of the HUD, a window, a page and a label was exported by Godot's own Export, accepted by `mod check`, and run in the test game.
- **What the game is doing** (the same builder): pieces of the HUD, labels, single nodes and rules through play, a menu, a conversation, a load, the title screen and a cutscene of the mod's own.
  Longshot's check also takes the five as all that it knows.
- **The game's icons:** all 477 were read from a real dump and looked at, and the test game takes both kinds by name.
  A whole adventure with one of each folder was exported by Godot, had none of the files in it, and was accepted by `mod check`.
- **Seen in the game** (the owner, 2026-12-28 and 2026-12-29, nightly-1947): all four kinds, with values, a picture of its own and one of the game's item icons; a window that a rule shows, that comes with its `enter`, and whose button another rule hears; **There while**; the window for what was taken, with how many he can carry, the game's number letters, nodes moved with an offset transform and a ring that turns in its `enter`; and a window with the theme of the game's look, whose box is made of pictures.
  Also the look **What someone says in passing** over someone, made of a picture of the game's menus: it had lines between its pieces and was beside the game's place, and both were mended after that.
  On 2026-12-30 it was seen as it is now: without lines, by its left end, and at the height that **Put it over the head** gives.
- **The looks of the game's own** (2026-12-29, the same builder): each of the 28 was made in Godot, kept with nothing left out, and drawn by Longshot's test game, whose pictures were laid beside Godot's.
  It draws no label, so those three were made, and accepted by Longshot's check, and no more.
  The light round a chosen button was laid beside a picture of the game's own menu.
  The test game writes with letters of its own and not the game's, but for the numbers, which the mod draws: those are the game's there too.
- **The numbers** (2026-12-29, the same builder): both fonts were read from the real game by the test game, and their digits laid beside Godot's.
- **How many Link can carry** (the same): "18/30" for bombs, with the bag's size set in the test game.
  The names of the numbers the game keeps the bags' sizes in were found by their hashes, and the sizes were at them in 291 saves the game wrote ([flags](../formats/flags.md)).
- **An offset transform, a scale and a most size** (the same): nodes with these, free and in several containers, were laid beside Godot's.
- **Pictures that are turned** (2026-12-29, the same builder): eight that stay, in four of the ways a `TextureRect` shows its picture, with other pivots, a scale and half clear, were laid beside Godot's, and each is within one px of it.
  Four that turn were laid beside Godot's at four moments of a second, and an adventure whose window has such a ring was exported by Godot's own Export and accepted by `mod check`.
- **Where `enter` ends** (2026-12-29, Godot only): in the six of the 28 looks that move a node, it is where Godot lays that node out.
- **Pictures in pieces** (2026-12-30, the same builder): 36 boxes of six sizes and six scales, at places between two px, whose pieces cover each px once by the rule the real game cuts them with, as read in Longshot's source.
- **What someone says** (2026-12-30, the same builder): labels that stand by their middle and by either end, in the test game.
  A balloon drawn by Godot was laid beside a picture of the real game's: the box, its tail and the letters are within two px of it.
  How far it is above a head was measured on that one picture.
- **What was taken** (the same builder): rules that take rupees, items and items of the mod's own, one after another, more of the same, and what Link did not have.
- **What was given** (2026-12-31, the builder of nightly-2083): rules that give a sword, a shield and a tunic that are put on, a key item, a bag, a song, two things at once, an item of the mod's own and what the game shows itself, also through a function's input, and a gift while an event goes on.
  The test game was not asked for the game's own picture of each.
- **The keys of a window** were read in Longshot's source; Enter and the mouse were used in the game, and a controller's A and B in the test game only.
- **The names of things** (2026-12-29, the same builder): a label with an actor's name and health, a piece of the HUD with the map's, an item's and the shield's, and rules that write them.
- **In place of the game's own** (the same): a piece of the HUD, a window and a label that hide the whole or a part, through play, a menu, a conversation, a load and the title screen, with a rule that hides the same.
  The test game tells only whether the whole HUD and the lock-on arrows are hidden; the other parts were accepted by Longshot's check, and no more.
- **What moves with Link** (2026-12-31, the builder of nightly-2083): a piece of the HUD over him as a child and grown up, as he goes and in another map, beside one that keeps its place, one that a rule shows for a second, and a window.
  How tall he is was measured on his models, and how high the game's window is over him on two pictures of the game.
- **A text beside the edge of what it is in** (the same): eight that grow to either side or both, in a container and by themselves, were measured where Longshot lays them out.
- **Seen in the game** (the owner, 2026-12-31, nightly-2083, as a child): what was given, a sword, a tunic, a song and an item of the mod's own, with their whole names, over Link and moving with him, outside and in a house, beside the game's own window for 5 rupees.
- **Not seen in the game, or not told of:** what moves with Link when he is grown up, a screen that hides the game's HUD, the names of things, a picture that is turned and stays so, the 28 looks as they are made, the light round a chosen button as it is now, a window's foot with the keys, an `exit`, the pieces of the game's frames, the game's icons of the map, and a rule in Blocks that asks what the game is doing.

Code: `Forge.Project/OwnScreens.cs` (the list of screens, their names and what is wrong, in words), `ScreenValues.cs`, `GameDoing.cs` (what the game is doing), `GameHud.cs` (what of the game's HUD can be hidden), `GameIcons.cs` and `GameFonts.cs` (the icons and the letters in a project), `GameNumbers.cs` (the letters for numbers in a mod), `CarryLimits.cs` (how many Link can carry; `Forge.Import/Bntx/GameIconReader.cs` and `Fonts/GameFontReader.cs` read them), `TurnedPictures.cs` (pictures at all their angles in one), `ScreenScript.cs` (the script), `Blocks.Screens.cs` (its blocks); in `addons/ocarina_forge`, `ScreenReader.cs` (a scene, read), `ScreenInspector.cs`, `ScreenExamples.cs`, `ScreenTemplates.cs` (the looks of the game's own), `GameLook.cs` (their theme, with Forge's drawings in `ui/`), `StyleBoxLayers.cs` and `NewScreenDialog.cs`.
Tests: `OwnScreensTests.cs`, `TurnedPicturesTests.cs`, `GameDoingTests.cs`, `GameHudTests.cs`, `GameIconsTests.cs`, `GameIconTests.cs`, `GameFontTests.cs`, `ScreenBlocksTests.cs` and `ScreenBlocksPanelTests.cs`, and `OwnScreenEditorTests.cs`, which makes each of the looks, and lays out, exports and renames screens, in a headless editor.
