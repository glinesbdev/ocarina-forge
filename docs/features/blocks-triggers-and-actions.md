# Blocks: triggers, actions, items and flags

- **Blocks: areas, time, songs, saves, and what Link has** (all **Preview**; [which of them a game showed](blocks.md)).
  More things **When** can name:

  | When | What to put in the box | When it runs |
  | --- | --- | --- |
  | **Link enters an area** / **leaves an area** | One of your maps' trigger areas, from the list | As he steps in or out; a map that loads with him inside counts as entering |
  | **some seconds have been played** | Seconds, 0.1 or more | Once each start of the game |
  | **every so many seconds of play** | Seconds, 0.1 or more | Again and again |
  | **the time of day reaches** | An hour from 0 to 24 (18.5 is half past six in the evening) | Once each day; also when the Sun's Song skips over it |
  | **a song is played** | A song from the list, or nothing for any | As he plays it right |
  | **the game is saved** | Nothing | At each save the game is asked for; one it makes for itself may not be told |
  | **a save has loaded** | Nothing | As play begins; not for a new game |
  | **Link's hearts / magic / rupees change or reach** | An amount, or nothing for any change | As he gets to the amount from above or from below; not for what a save loads with |
  | **Link lifts something** / **throws something** | An actor's file, or nothing for anything | At each one |
  | **the game goes to** | What the game is doing from then on, from the list, or nothing for any change | As it goes from one to another; see below |

  Seconds of play do not go on in a conversation, a cutscene, a menu or a load.
  What each brings can be tested and written: `{area:name}`, `{timer:seconds}`, `{timer:times}`, `{time:hour}`, `{song:name}`, `{song:played}` (`buttons` or `microphone`), `{save:number}`, `{level:now}`, `{level:before}`, `{level:way}` (`up` or `down`), `{actor:name}` and `{actor:file}` of what he lifts, `{game:doing}`, `{game:before}`.
  Four more conditions: **what the game is doing** (below), **the trigger area Link is in** is or is not an area, **the time of day** (from 6 to 18 is day: at least 6, and less than 18), and **a world state** is on or off.
  `{time:hour}` and `{time:clock}` can stand in any text.
  A name no map has as an area gets a note: the rule never runs until you place one.
  Forge writes `mod/src/areas.generated.ts` when a rule names an area.
- **Blocks: what the game is doing** (**Preview**).
  It is one of five: `play` (Link is in play), `menu` (a menu is open, or the game is paused), `scene` (a conversation or a cutscene goes on), `loading`, and `title` (the title screen is there).
  - **When the game goes to** [one of the five; empty is any change]: once each time.
    What it did as the mod started is no change.
    **What the game did before** can be tested, and `{game:doing}` and `{game:before}` write both.
  - The condition **what the game is doing** is or is not [one of the five], in any rule and function; `{game:doing}` writes it in any text.
  - A function's input can hold one, such as `{when}` in the condition's box.

  In a rule for anything but `play`:
  - Messages, sounds, log lines and screens are there at once.
  - What changes a flag, Link, an actor or the world waits until Link is in play, and the title screen drops it.
    A conversation or a cutscene of the mod waits too, but no longer than 10 seconds.
  - What comes after **wait** counts seconds of play, so it comes once the menu is closed.

  A conversation and a cutscene are one, as Longshot tells no more: of your own, **the conversation open** and **the cutscene playing** say which.
  The same five say when [a screen of your own](your-own-screens.md#what-the-game-is-doing) is there, and a rule that shows one while it cannot be seen has a note.
  A damage rule and a load-time change have no such condition: a hit lands in play only, and the other is made before the game starts.
- **Blocks: some actors are defeated, any or all.**
  **When actors are defeated** has a box for each actor, and says which way it counts:
  - **any of these**: the rule runs each time one of them is defeated.
    With one actor, or none for every actor, this is what "an actor is defeated" was, and rules made with that are the same as before.
  - **all of these** (**Preview**, seen in the game on 2026-12-27 with own enemies): the rule runs once, as the last of them falls.
    After that all of them have to fall again before it runs again.

  The condition **these actors** [are all defeated / any of them is defeated / are not all defeated / none of them is defeated] asks the same in any rule or function (**Preview**).

  How it counts:
  - A name is a kind of actor, not one you placed: with two of the same kind in the room, it is defeated when both are, that is when none is left standing.
    To tell two of a kind apart, make [an actor of your own](your-own-actors.md) for each.
    Longshot has no way yet to say which placed one fell.
  - It begins again with each map that loads, and a save that is loaded: what was beaten before does not count.
    To remember it, turn on a flag that is [kept in the save](flags.md).
  - The game makes an actor only as Link comes near.
    A name none of which has fallen yet is not defeated, so "all" waits for it; a second one of the same kind that is still far away does not hold it back.
- **Blocks: wait, Navi, sounds, messages and travel** (all **Preview**).
  - **wait** [seconds]: what comes after it in the rule is done that much later in play.
    A rule can have more than one; the title screen ends them.
  - **have Navi call out** [a call]: one of her own recorded calls, from the list, each with what it sounds like.
    Only her voice is heard: no text shows.
    For words on the screen, use **show a message** or start a conversation.
  - **play a sound** [a file] [once / again and again / stop it] [volume in percent] [where from]: a file of your own, see [the next entry](#sounds-in-blocks).
  - **show a message** [text] [seconds]: a short line at the top of the screen, up to 200 letters, for 1 to 10 seconds.
    It takes the same holes as a log line.
  - **take Link to a map** [a map]: to where he starts in it (seen in the game on 2026-12-30: Kakariko Village, the Lost Woods and Kokiri Forest).
    The rest of the rule goes on at once.
    The pause menu then has the map of that place, also when Link was never there before (seen in the game on 2026-12-30: Kakariko Village).

  Longshot's fake game does not show what a message or a journey does: that they are asked for as Longshot wants is checked, and no more.
  Navi and the message need Longshot v4.2.0.
- <a id="sounds-in-blocks"></a>**Blocks: sounds** (**Preview**; heard in the game on 2026-12-30).
  Three actions play one, and each takes its name from a list.
  - **play a sound** plays a `.wav`, `.ogg` or `.mp3` file, wherever it is in your project.
    Pick it from the list, or drag it from FileSystem onto the box.

    | From | How it is heard |
    | --- | --- |
    | **everywhere** | As loud wherever Link is |
    | **the event's actor**, **who dealt the hit**, **the nearest to Link of** an actor | From that actor, and along with it as it moves |
    | **where Link is** | From the place he stood at, also when he walks on |

    One with a place is heard for 50 metres, or as far as you write beside it (1 to 1,000).
    One that goes **again and again** from an actor ends when the actor is gone, and one with a place ends when Link leaves the map.
    **stop it** stops that file wherever it plays from.
    An `.mp3` becomes a `.wav` at the export, and an `.ogg` of 20 seconds or more is read as it plays.
  - **play a sound in a map** [play it / stop it] is for [a sound you placed in a map](music-and-sound.md#a-sound-with-a-place-in-a-map), by the name of its node, with the volume and distance chosen there.
    Nothing happens while Link is in another map.
    The condition **a sound in a map** is playing or is not playing.
  - **have an actor make a sound** plays one of the game's own sounds that this actor has: its cry, its steps, a door's creak.
    Choose whose it is (the event's actor, who dealt the hit, or the nearest to Link of a file), then the sound; the list has only what that actor can make.
    **Listen** beside it plays it here, where the game has it as a file of its own.
    How loud it is and how far it is heard is the game's.
    Some sounds an actor makes only in some of what it does, and then nothing is heard.
    A mod can ask for 8 of them a second.

  **Music has no block**, since Longshot has no call that changes the game's music from a rule.
  What there is: [a map's own music](music-and-sound.md#a-maps-music), [an area with its own](music-and-sound.md#a-zone-with-its-own-music), and a sound of yours that goes again and again, with the game's music under it.
  Code: `Forge.Project/SoundBlocks.cs` and `Blocks.Sounds.cs`.
- **Blocks: a marker on the map** (**Preview**; seen in the game on 2026-12-30, on the pause menu's map and on the minimap).
  **put a marker on the map** [put it / take it away] [a name] [where] with [a picture] [words under it].
  The name is yours: a second rule that puts one of the same name moves it, and one that takes it away names it too.

  | Where | What it means |
  | --- | --- |
  | **at a point of a map** | Select a node in a map's Actors scene and press **Use the selected** |
  | **at a trigger area** | The middle of [that area](trigger-areas.md), on each map that has one of the name |
  | **at the event's actor**, **who dealt the hit**, **the nearest to Link of** | Where that actor is as the rule runs |
  | **where Link is** | Where he stands as the rule runs |

  It is put once and stays there: it does not go along with an actor or with Link.
  The picture is one of the game's own from the list, or a `.png` of your project, dragged onto the box; empty, it is the map's chest.
  A mod can have 16 pictures of its own.
  The words, at most 40 letters, are shown on the map of the pause menu and not on the minimap.
  The pause menu has a map only of [a place Link has been to](../formats/new-maps.md#visited).
  A marker is not in the save: put it again in a rule for **a save has loaded**, with a [kept flag](flags.md) as its condition.
  Code: `Forge.Project/MapMarkers.cs` and `Blocks.Markers.cs`.
- **Blocks: a prompt at a button** (**Preview**; seen in the game on 2026-12-30).
  This is the word beside a button, where the game shows Talk and Check.
  - **show a prompt at a button** [show it / hide it] [a word] [at A, B, X or Y]: the word is yours, at most 20 letters, such as `Read`.
  - **When the button of a prompt is pressed** [the word, or empty for any]: once for each press; `{prompt:word}` writes the word.

  | A sign that can be read | When | Then |
  | --- | --- | --- |
  | 1 | Link enters the area **Sign** | show the prompt `Read` at Y |
  | 2 | Link leaves the area **Sign** | hide the prompt `Read` |
  | 3 | the button of the prompt `Read` is pressed | start a conversation, or show a message |

  While it shows, the button is the prompt's and the game does not get it: at A Link does not talk, open or roll, at B he does not draw his sword, and at X and Y he does not use the item there.
  It shows in play only, stays until a rule hides it, and goes when Link comes to another map.
  Of several, the newest shows, and the one before it again after.
  The word is the same in every language of the game.
  Code: `Forge.Project/ButtonPrompts.cs`.
- **Blocks: your own conversations** (**Preview**; [what a game showed](blocks.md)).
  They are those you make in the [Forge tab](your-own-conversations.md); the game's own are not told of here.
  - **When a conversation begins** / **ends** [one from the list, or **any conversation**]: whoever says it, and also one that starts by itself.
    **Which conversation** can be tested, `{talk:name}` writes its name, and at the end `{cutscene:name}` is the cutscene that follows, or `none`.
    One that a new map cuts short does not say that it ended.
  - The condition **the conversation open** is or is not [one from the list, or `none`]; `{talk:open}` writes it in any text.
  - **start a conversation** [one from the list]: it opens where Link is, with nobody to talk to.
    What comes after it in the rule is done when it is over; a new map in the middle counts as its end, and the title screen ends the rule.
    When it cannot start (another one is open, the map is not one of its own, the game is busy), nothing after it in the rule is done, and the log says why.
    In a function it is only the rest of the function that waits, as after **wait**.
    The list has those first that can start by themselves, with their maps.

  A note on the card says when the mod has no conversation of that name, when it is not finished (and which step is why), when it has no map under **Can start by itself in**, and when the rule never runs in any of its maps.
  The rule is made all the same, and the rest of it works.
  Forge writes `mod/src/talks.generated.ts` when a rule names one.
  A conversation that gets [another name](your-own-conversations.md#rename-and-delete) in FileSystem has it in your rules too.
- **Blocks: your own quests** (**Preview**; [what a game showed](blocks.md)).
  They are [the quests you make](your-own-quests.md); the game's own are not told of here.
  Quest and step are chosen from lists, with the words a conversation uses, and never typed.
  - **When a quest gets to a step** [one of yours, or **any quest**] [a step, **Done**, or any step]: whether a conversation, a script or another rule moved it.
    A save that is loaded does not count.
    `{quest:name}` and `{quest:step}` write what it was and where it is now, and `{quest:previous}` where it was.
  - The condition **a quest** [one of yours] is not begun yet, is before, at or after a step, or is done.
  - **move a quest on** [one of yours] [to a step, or **Done**]: it begins one that has not begun, and passes the steps between.
    A quest never goes back: one that is there or further stays where it is.

  A quest that is gone, one that is not finished, or a step it no longer has is said on the card, and an export leaves that rule out with a warning.
  A function's input can be a quest: such a function can ask whether it is not begun or done, and end it.
  It cannot name a step, since each quest has its own.
  A quest that gets [another name](your-own-quests.md#rename-and-delete) in FileSystem has it in your rules too.
- **Blocks: your own screens** (**Preview**).
  They are [the screens you lay out](your-own-screens.md) with Godot's UI nodes; the game's own menus are not told of here; its HUD is the next entry.
  - **When a button of a screen is pressed** [a window or a page from the list; empty is any]: **which button** can be tested, with that screen's buttons in the list, and **which screen**.
    `{button:name}` and `{screen:name}` write them in its texts.
    A window that is closed with B tells no rule.
  - The condition **a screen** [one from the list] is shown or is not shown.
  - **show or hide a screen** [one from the list] [show it, for some seconds or, when that is empty, until it is hidden; or hide it].
    A piece of the HUD or a label that is there from the start can be hidden and shown again.
    One that is out of sight for [what the game is doing](your-own-screens.md#what-the-game-is-doing) counts as shown all the same.
    A page is in the + menu and cannot be shown by a rule.
  - **show it**, a tick beside what a rule takes from Link: **take an item from Link**, and his rupees decreased or set to fewer.
    The mod's [screen for that](your-own-screens.md#what-was-taken-from-link) opens over him and says what it was, how many went and how many are left.
    Forge makes that screen, `ui/Taken.tscn`, when the mod has none.
    It is off at first, and a rule made before it was there stays as it was.
  - **show it**, the same tick beside what a rule gives to him and the game does not show: **give Link an item**, and his equipment **put on, given if he lacks it**, of a sword, a mask, a bag or a key item.
    The mod's [screen for that](your-own-screens.md#what-was-given-to-link) opens over him once he has it, with its picture and its name.
    It is on from the start when you choose such an item, and Forge makes the screen, `ui/Given.tscn`, when the mod has none.
    There is no tick beside an item the game shows itself, such as arrows, and pointing at its name says so.
    Beside a function's input there always is one: the script then shows only what the game does not.
    A rule made before it was there stays as it was, and its card says that the game shows nothing of the gift.
    This was seen in the game on 2026-12-31.

  A note on the card says when the mod has no screen of that name, when it is a page that is to be shown, when no screen has a button of that name, and when the screen for what was taken or given is shown by a rule, with nothing to say.
  The rule is made all the same, and the rest of it works.
  A function's input can be a screen, or a list of them, which one action then shows or hides together.
  A screen whose scene gets another name has it in your rules too.
- **Blocks: the game's own HUD** (**Preview**: run in Longshot's fake game, not in a game yet).
  - **hide or show the game's HUD** [everything, or a part from the list] [hide it, for some seconds of play or, when that is empty, until a rule shows it again; or show it again].
    The parts are `minimap`, `lockOn` (the arrows round what Link looks at), and the four pictures of the D-pad: `mask`, `boots`, `ocarina` and `navi`.
  - The condition **the game's HUD** [everything, or a part] is hidden or is not hidden.
    It tells of what the rules of this mod have hidden and not shown again, and not of what a screen or another mod hides.

  | What you want | The rule |
  | --- | --- |
  | It is never there | When **the game goes from one thing to another**, `play`: hide `everything` |
  | It is gone in one map | When **a map has loaded**, that map: hide it; and when **a map has loaded**, any, with the condition that the map is not that one: show it again |
  | A button of the player's turns it off and on | A window with two buttons, and a rule for each |

  The hearts, the rupees, the magic and the buttons go only with everything: Longshot hides none of them alone.
  Everything comes back by itself in a conversation and a cutscene, since the game's text boxes are part of its HUD, and is hidden again after; a part alone stays hidden there.
  At the title screen all is shown again, so a save that is loaded next begins with the HUD.
  Your own screens stay where they are, and [one of them can hide the same](your-own-screens.md#in-place-of-the-games-own) for as long as it is there.
  A function's input can be a part, or a list of them.
  A note on the card says when the rule runs at a time at which there is nothing to hide.
  Hiding everything needs `camera.write`, which Longshot tells the player of as "Can move the camera, pause the game and hide its HUD"; a part needs `ui.hud`.
  Code: `Forge.Project/GameHud.cs` and `Blocks.Hud.cs`.
- **Blocks: the mod's own items** (**Preview**; seen in the game on 2026-12-27 and, the rule for when Link uses one, on 2026-12-30).
  Every box that takes an item lists [those you made](your-own-items.md) first, marked *this mod's*, by a colon and their name (`:MoonDisc`): Link gets an item, how many Link holds of, give, take, and a function's input.
  One the project does not have, or one that cannot be made, is said on the card, and an export leaves that rule out.
  An item whose folder gets another name has it in your rules too.
  - **When Link uses an item of yours** [one or more, or empty for any] runs as he uses one from Quick Select, before one of it is used up.
    `{item:StarBomb:count}` in this rule can be the number from before the use: with a short **wait** before the text it is the number after.
    The list has the items for which [**When Link uses it**](items-link-uses.md) is chosen in their Inspector, and an item's file can be dragged onto the box.
    `{item:name}` and `{item:file}` write which it was.
    The game's own items have no such trigger.
    After a load the item is not selected any more, so Link has to choose it again in Quick Select Items; while it is selected, ZL and ZR are the mod's.
  - An item that he uses up has [a number of its own](items-link-uses.md#how-many-he-has): **how many Link holds of** and **how many he can carry of** read it, **give** and **take** change it, in the bag and beside Quick Select, and `{item:StarBomb:count}` writes it, also on a screen (in braces the name has no colon before it).
    **Give** gives no more than he has room for, and the log says how many were left out.
    What is given is his a moment later: a rule that gives and then takes the same item finds only what he had before, so put a short **wait** between the two, and also before a message with the new number.
  - **[Swords, shields and tunics of your own](swords-and-shields.md)** (**Preview** here: no rule of them was seen in the game yet) are in the boxes for what Link wears as sword, shield or tunic, for a change of it, for the shield that blocked, and in **what it was hit with**.
    Longshot tells only the kind of damage, which is that of the sword yours is made from, so a hit is by yours when it is of that kind and Link wears yours at that moment.
    **Put on** takes only the game's: choose **give**, and Link puts it on himself in the + menu.
    The card says so, and an export leaves out a rule that puts one on.
    **Take off** his tunic takes off one of yours only while Link has the Goron or the Zora Tunic too, which is put on for a moment: Longshot takes off the game's own only.
    The card says that too, where the project has a tunic of its own.
  - Mask and boots list none, since no item of your own can be made from those.
  - An actor's box takes actors only.
- **Blocks: the mod's own actors and objects** (**Preview**).
  Every box that takes an actor lists those you made first, marked *this mod's*, by a colon and their name (`:PaleWolf`).
  The file keeps that name, and the rule finds the actor by the name the game gives it (`own("PaleWolf")` in the helpers), whatever the mod's ID is.
  An actor whose folder gets [another name](your-own-actors.md#in-filesystem) has it in your rules too; an object does not, so choose it again there.
  One the project no longer has gets a note.
- **Blocks: a flag that a save keeps.**
  Tick [Kept in the save](flags.md) for the flag in the Flags dock.
  Rules use it like any other flag.
  A rule for its change does not run for what a load brings back.
- **Blocks: count with a flag** (**Preview**; seen in the game on 2026-12-30, increased by 1 for each of two wolves, also after a load).
  **change** a flag [to true / to false / to the number / increase by / decrease by].
  An increase counts right also when two actors fall in the same moment: each is counted.
  So "when Enemy_Keese is defeated, increase `Keese_Beaten` by 1" and "when `Keese_Beaten` changes, if it is at least 10" is a hunt, and the flag can be [kept in the save](flags.md).
  It is for flags that hold a number; one that is on or off is set.
  Code: `Forge.Project/Blocks.FlagSums.cs`.
- **Blocks: what is left out, and why.**
  No trigger for a message being shown (Longshot's `textShown` is not there in the build).
  Nothing sets the time of day, the weather or the camera by one plain action (Longshot has no setter for the first two; a [cutscene](cutscenes.md) moves the camera).
  Nothing changes the light: Longshot has no call for it yet, so a map's light is chosen before the game starts, at the map's first node under [**Light in the game**](light-and-sky.md#give-a-map-the-light-of-another-place).
  Nothing changes the game's music ([what there is](#sounds-in-blocks)).
  Of the game's own sounds a rule has those that belong to an actor; the others, by the game's names for its events, play [in a cutscene](cutscenes.md#the-games-sounds-and-music).
  Some of what Longshot's docs still call unconfirmed (falls, heals, bottles, items dropped) waits for a run.
- **Blocks: which item a hit was dealt with.**
  "What it was hit with" (an actor is hit, Link is hit) and a damage rule's "with" offer Link's items by the names the other blocks use (`BlockEvents.HitItems`): the Kokiri Sword, Master Sword, Giant's Knife (and broken), Biggoron's Sword, Deku Stick, Slingshot, Bow, Fire, Ice and Light Arrows, bomb, Bombchu, Megaton Hammer, Boomerang, Hookshot, Longshot and Din's Fire.
  After them come the game's kinds of damage as before (`smallWeapon` is any one-handed sword, `body` an enemy's blow).
  Longshot tells a hit's kind of damage, not its item, so items of one kind are told apart by what else is known as the hit lands: a sword by the one Link wears, a Deku Stick by his not wearing a large sword, a bomb or a Bombchu by what hit, an arrow by the one he has ready (`items.nativeItemSelected`; changing arrows while one is in the air names the new one), and the Longshot by his having it.
  A sword of a mod's own (`Weapon_Sword_...`) can be typed in a condition.
  A damage rule for a sword, an arrow, a Deku Stick, the Hookshot or the Longshot is added while Link has that item and taken off when he has not (`onlyWhile` in the helpers).
  The Deku Nut is not listed: its hit is of 0.
  `{hit:with}` in a text is still the kind of damage.
  **Preview**: all but the Fire, Ice and Light Arrows were told apart in Longshot's fake game (which has no way to make one ready).
  **Proven**: a condition on the Master Sword (owner's run, 2026-12-24); no other item, and no damage rule with an item, was run in a game yet.
  What hit, who dealt it, and a damage rule's from and to boxes list Link, his bombs and the enemies.
- **Blocks: Link's sword, shield and tunic** (Proven in the owner's game runs of 2026-12-23: the condition Link's shield is, what he blocked with is, or is not (a shield or Nayru's Love), and the log's `{hit:blocker}` and `{link:shield}`; putting on a sword, shield or boots, also given first; putting on and taking off a tunic.
  Preview, run only in Longshot's fake game: the sword and tunic conditions, the trigger, `{link:sword}` and `{link:tunic}`, masks, giving a tunic, and taking off anything but the tunic).
  The conditions **Link's sword / shield / tunic is** (or is not) [name] read the game's text flags `PlayerStatus.EquipWeapon`, `EquipShield` and `EquipArmor` when the rule runs (`flags.text`, Longshot v4.1.0), and a text can hold `{link:sword}`, `{link:shield}` and `{link:tunic}`, and with `:name` after them [the names the game shows](your-own-screens.md#the-names-of-things).
  **Link's mask / boots is** (`{link:mask}`, `{link:boots}`; Preview) is what he has on: `none` while they are only assigned to the button (`items.equipmentWorn`).
  The item boxes (Link gets an item, how many Link holds of, give and take) list his swords, shields, tunics, boots, Bow and Slingshot too, which the game holds by names that do not start with `Item_`.
  The value box lists what the slot takes by the game's own names (`BlockValues.Equipment`: `Weapon_Shield_Deku`, `Weapon_Shield_Hylian`, `Weapon_Shield_Mirror`...) and `none`: an empty slot, or for the tunic his own Kokiri Tunic.
  Another name can be typed, since a mod's own copy of an item has its own; a name of another slot makes the rule not complete, and one the dump lacks gets a note.
  **Which shield blocked a hit** is the trigger Link blocks a hit with the condition **what he blocked with** (`{hit:blocker}`; `{link:shield}` is always the shield he wears, also when Nayru's Love took the hit): a shield's name, or `nayrusLove` when Nayru's Love took the hit, picked from one list.
  The game's block does not name the shield, so it is the one he wears then; a hit a two-handed sword guards may read as that shield too.
  The trigger **Link's equipment changes** [to a name, or empty for any change] is `items.equipmentChanged` (Longshot v4.2.0: an older one cannot run the script): once for each of the sword, shield, tunic, mask or Lens of Truth, and boots that changes, a frame or so later, not for what he wears as a save loads.
  It brings **what changed** (`{equipment:slot}`: `weapon`, `shield`, `tunic`, `accessory`, `boots`), **what he wears there now** and **what he wore there before** (`{equipment:now}`, `{equipment:was}`: a name or `none`).
  **Changing what he wears** is the change action on **Link's sword / shield / tunic / mask / boots** (action kind `equip`, Longshot v4.2.0): **put on, if he has it** is `items.setEquipment`, which checks as the game's own menu does that Link has the item and can use it at his age, and never gives it (when it refuses, nothing changes and the log says so); **put on, given if he lacks it** looks with `items.held`, gives one with `items.grant` when he has none (his to keep, at the wrong age too, when he does not put it on), and then puts it on; **take off** is `items.clearEquipment` (for the tunic: back to the Kokiri Tunic).
  A mask or the Lens of Truth, and boots, go to their button and are switched on (`items.setEquipmentWorn`); taken off, they stay on the button.
  A mask cannot be given here, since the Happy Mask Shop lends one at a time.
  Longshot puts an equipment change that is not saved yet back when the mod stops; a given item stays.
- **Blocks: a hit on something that cannot be hurt.**
  Longshot tells a hit (`actors.damaged`) as it lowers a life, and a block (`actors.guarded`) only when a guard takes the hit.
  A practice rock (`Obj_AttentionRock_A_01` to `_03`), a cow or a townsperson starts out invincible, so **an actor is hit** may never run for it, and the rule says so.
  The trigger **an actor plays an animation** [actor file] (`actors.animated.on(fn, { file })`) hears it another way: the rock's own behaviour plays `Damage` as it is hit.
  Test **which animation**; its list holds the names the actor's behaviour trees ask for (`PlayedAnimations`, the `ASCommand` of its play nodes), and `{actor:animation}` in the log shows what it plays.
  Without that condition the rule runs at every animation, its waiting too.
  It does not tell who hit it or with what.
  **Seen in the game** (owner, 2026-12-24, nightly-1759) with `Damage`, for a hit on that rock.
- **Blocks: when an actor appears.**
  The trigger **an actor appears** [actor file] is `actors.spawned.on(fn, { file })`: it runs on each actor of that file's first update, and again for one the game makes again.
  Use it for anything about actors away from Link: the game makes them only as he comes near, so a map-loaded rule finds none of them (the owner's Hyrule Field rule for the Octoroks of Lake Hylia did nothing, 2026-12-03).
  It brings `{actor:name}`, `{actor:file}`, `{actor:key}`, `{actor:health}` and `{actor:maxHealth}`.
- **Blocks: making an actor appear.**
  The actor box lists the dump's actor packs (`Pack/Actor/<type>.pack`, the name `actors.spawn` takes) that make sense to spawn, by name start (`Blocks.SpawnKinds`: Enemy_, Npc_, Animal_, EnvironmentalAnimal_, Obj_, FldObj_, TBox_, Item_, Weapon_, Armor_, Shop_; about 2,100 of 8,373, the rest being map pieces `Land_*`, effects, sounds and music), shown with their kind; any pack name is accepted without a note, and a name with no pack gets one.
  The **at** row under the action is a `BlockPlace`: **near Link** (metres and side), **at a point of a map**, or **at a placed actor**.
  For the last two, select a node in a map's Actors scene and press **Use the selected**: for a placed actor its point is the dump's placement (`ActorMaps.Placement`), for a point the node's position in the Actors scene (whose units are the game's metres, as export writes them); the map is the scene's banc (`ActorMaps.Banc`, named with `Blocks.GameMapName`).
  The generated code finds the place when the change is made (`near(side, metres, facing)` from `player.state()` and Link's yaw from `actors.list({ type: "Player" })`, taking the first with a rotation; `at(map, x, y, z, facing)`, which makes nothing and logs it while another map is loaded) and calls `actors.spawn({ type, position, rotation? })`.
  Yaw 0 faces +z and 90 faces +x (Longshot's `Rotation`); Link's right is +x at yaw 0 (Longshot's camera docs: a rig on Link has x to his right); toward Link is `atan2(dx, dz)`.
  The game makes a spawn up to a second after the ask, and a spawned actor goes with its map.
  Format 5; format 4's spawn (N metres along x) is read as near Link along the map's x axis.
- **Blocks: damage rules.**
  **Add a damage rule** makes an **Always** card for the damage of a hit (`rules.damageTaken` or `rules.damageDealt`): whose hits (the damage Link takes, or the damage others take), only from a type (the one that threw or shot it, such as `Enemy_Octorok`; empty for every hit) for the others' side only to a type, and only hits **with** an item or a kind of damage (the same list as a hit's "what it was hit with", Longshot's `where.damageType`; needs a Longshot with MagicBeanDev/Longshot#3231), then what to do to the hit: **multiply by** (0 to 1000), **add** (quarter hearts, 4 is one heart, a minus takes off), **at least**, **at most**.
  At least one is needed.
  Longshot combines the rules that match a hit as its rules guide says (every multiply, then every add, then the largest at-least and smallest at-most), up to 512 rules a mod.
  **Add an action** gives the card more to do once such a hit lands, with the same actions as a rule (write to the log, change Link's hearts, make an actor appear, ...), checked and described as a hit rule's (Link is hit for the damage Link takes, an actor is hit for the others'): the rule changes the hit while the game works it out, so its other actions are a hit listener made with the rule's own filters (`DamageBlock.Then`, `Blocks.ActionsOf`; `e.type !== "Player"` or the type it is to, `e.ownerType`, `e.damageType`).
  The listener's `damageType` is the hit's first kind of damage, where the rule's `with` holds for any of its kinds.
  The panel draws a rule's actions with a row's own builder (`BuildActions`, wired by an `ActionHost`).
  **Seen in an owner's run (2026-12-05), so Proven:** both sides, with a kind of damage (`body` on Link, `smallWeapon` on others), multiply, add, at least and at most; only hits to a type, and the other actions, are Preview.
- **Blocks: any property the game has, on actors and the world.**
  What a block may change comes from one catalog (`BlockProperties`) and is checked against each actor's own data in the dump (`ActorFacter.Read`: its pack's `ActorParam` components, their `$parent` chains, and the shared packs such as `Pack/ResidentCommon.pack.zs` where every character's life component is kept), so a block is offered only what the actor has.
  **Live** (a rule's Then): **change an actor's** [health / shown] of [which] [actor file] [set to / increase by / decrease by] N, or [to shown / to hidden].
  **Which** (`BlockAction.Which`, `Blocks.ActorTargets`; 2026-12-07): **every** actor of that file that is there when the rule runs (the default, and what a rule saved before it reads as), **the event's actor** (an actor appears, is hit, blocks a hit or is defeated: `actors.list({ key: e.key })`), **who dealt the hit** (a hit or a block, Link's or an actor's: `e.ownerKey`, else `e.sourceKey`; never Link), **the nearest to Link** of a file still standing (`actors.list({ file, near, nearest: true, limit: 16 })` from `player.state().position`, the first with health left: one just defeated stays nearest for a moment, seen in a run) or **each near Link** of a file within N metres (0.5 to 1,000; `Within`).
  For the event's actor and who dealt it the file is optional, and given, only an actor of that file changes.
  A target a trigger does not have makes the rule not complete; all four are **Proven**: seen working in the agent's runs of 2026-12-07 over the control bridge (Longshot `main` `f11da3bc8`, two Wolfoses at a time: each change touched only its one).
  The generated helpers take the list as a function, run when the change is made (`changeActors(words, () => list, op, n)`, `showActors`, `actorsByKey`, `actorsNear`), and the log says which ("Changed the health of 1: the event's actor.").
  As before: (`actors.list`, then `actors.setLife` kept up to its most, with an increase stopping at its most; **set to 0, or a decrease that reaches 0, defeats it** (before 2026-12-07 a decrease stopped at 1, so a rule that took health away never finished an enemy off): a hit from Link at or above its life through `actors.damage`, the game's own damage path, so its death and drops play and the mods' damage rules apply; a game build without that path (`has("actors.damage")` false, as in Longshot's fake game) logs that it cannot; or `actors.setVisible`); and **turn a world state** [the Kokiri Forest's exit is open, the Door of Time, the Kakariko guard, the Gerudo card, Ganon's castle's gate, each trial's barrier, the tower's barrier, Ganon's boss key] [on / off] (`world.setState`, Longshot's names).
  Health is offered only for an actor with a life component that does not start invincible and has a most health (`ActorFacts.TakesDamage`, as Longshot's `setLife` needs): town characters have a life component but start invincible, so they have none (on the real dump 310 of the 311 `Npc_` actors with one; the exception is `Npc_Hylia_ImperialSoldier_Bomb`), while 127 of the 139 enemies with one take damage (Deku Scrubs, Bongo Bongo's hands and a few others start invincible).
  Shown needs a model.
  The actor box lists only the actors that have the chosen property, each with the value it starts with, and an actor without it gets a note that the action changes nothing.
  **Load-time** (**Add a load-time change**, a card after the damage rules): **From the game's start**, [actor]'s [most health / attack power / sight range / hearing range / damage taken from (weapon)] [set to / increase by / decrease by / multiply by] N, with the value the game gives it now.
  Each is a value of the actor's data files: `MaxLife` of `Life/LifeParameters/...`
  (and the actor's row of `RSDB/GameActorInfo`, which holds the same value; which one the game reads has not been seen, so both change), `BaseAttackPower` of `GameBalance/AttackParam/...`, `SightParam`'s discover and alert ranges and `HearingParam.Range` of the perception file, and a weapon's rate in `ExternalDamageParameters.DamageRates` of `Life/DamageParameters/...`
  (keyed by the Murmur3 hash of the weapon's name; the 18 names known are offered, 1 being the game's usual and 0 no damage).
  They are exported as Longshot patches (`patches/blocks/<the file's path in the pack>.json`, `ops` or `rows`) through the same diff as the data files (`DataEdits.Patches`); what a patch cannot say goes into a changed copy of the file under `romfs/Pack/Actor/<actor>.pack.zs/<file>` when **Use game files where patches cannot** is on.
  A patch names the file by its path in the pack, so it reaches every actor whose pack holds that file: the export's output says which (the Stalfos' attack file is in four packs, the weak and child ones too), with every change from its old value to its new one, and a change an actor cannot take (a town character's most health) is left out with the reason.
  Load-time changes are badged **Preview**: none has been run in a game.
  Kept in the block file's `tunings` (format 6).
- **Blocks: every game flag, and the palette from Longshot's API.**
  The flag box of a row is a searchable list: type and it shows the flags whose name holds the text, each as `name [kind · group]` (kinds `bool`, `int`, `enum`, and others of the game's list in grey as not tried; groups `game`, a struct such as `PlayerStatus`, and `this mod`), the mod's own flags first.
  Any other name can still be typed: the row says in amber that it is not among the flags Forge found names for (a warning, the code is still made, and a flag the game does not have is refused when the mod starts listening, which the log says).
  **Every game flag can be listened to from any map**: the game's flags are one global table, not one per map (a name the game does not have is refused once the game's flags exist, after the first map); a conversation's list is only the flags the open map's conversations use.
  **What "every" is:** the dump's `GameData/GameDataList` holds only the *hash* of each name, 14,997 flags with a 32-bit hash (11,292 bool, 1,259 int, 884 bool expressions, 874 structs, 156 int arrays, 130 enums, 97 uint, 89 float, 54 text, and smaller parts), plus 11,657 bools with a 64-bit key that have no name in any file.
  Forge offers the names it can *find* in the dump (event flows, behaviour trees of every actor and the shared AI pack, map placements, schedules) whose hash is in the list: **3,126 of the 14,997** on the real dump (2,446 bool, 158 int, 14 enum...), read in about 4 seconds in the background, plus the documented struct paths read from Longshot's types (`PlayerStatus.Life`, `PlayerStatus.MaxLife`, `PlayerStatus.CurrentRupee`) and the mod's own flags.
  The rest have no name to offer: Longshot ships its own name list game-side.
  The palette is read from the builder's `longshot.d.ts` (a list under the rows, **What Longshot's API offers**, folded until you open it, each with the permission its tag names, `[Preview]` where the API says so, `[Proven]` for what ran, and "not buildable yet" for what the editor cannot compile yet; the toggle **Show Preview blocks** is on by default).
  With no builder the palette is the three built-in blocks and says why.
