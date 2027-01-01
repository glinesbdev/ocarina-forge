# Blocks: the basics, functions, what is kept and what is proven

- **Blocks:** **Blocks**, on the start page and in the **File** menu of the [Forge tab](editor.md#the-forge-tab), opens a list of rules.
  A double click on `mod/src/blocks-main.generated.ts` in FileSystem opens it too.
  The Character tab's **React with a block** adds a rule for a flag and opens it there.
  A rule is a card with a name (optional), a badge (**Proven**, **Preview** or **Not complete**), up, down, duplicate and delete, and rows of words that are the controls: **When** [a game flag changes / a map has loaded / Link gets an item / Link uses an item of yours / Link's equipment changes / an actor appears / an actor is hit / Link is hit (by an actor) / an actor blocks a hit / Link blocks a hit / actors are defeated ([any or all of several](blocks-triggers-and-actions.md)) / an actor plays an animation / a [cutscene](cutscenes.md#the-cutscenes-tab) ends, and [areas, time, songs, saves, your own conversations and screens, and more](blocks-triggers-and-actions.md)] [flag, map, item or actor's file; may be empty for any where the trigger allows it].
  A box for actors, items, maps or trigger areas takes several names: **+** adds a box for one more, the bin beside a name takes it away, and the rule runs for any of them.
  A box list holds up to 32 names; several names pasted into one box, with commas between them, get a box each.
  In a narrow tab, as in a window 1280 wide with Godot's docks open, what has no room beside a field stands under it.
  **Code** shows the code the blocks make beside them, or hides it; until you press it, it shows where there is room for both.
  Rules with the same trigger run from the top of the list to the bottom, and a rule sees what one above it just did: with "if A is off, turn on A" above "if A is on, turn on B", one event turns on both.
  A rule that asks for a flag which a rule above it sets at the same event has a note that says so, and the export says it too: move the rule that asks above the other one where it means what the flag was before.
  The triggers are one catalog (`BlockEvents`): each says what its name box takes, the code that listens (`mapLoaded`, `items.granted`, `items.equipmentChanged`, `actors.spawned`, `actors.damaged`, `actors.guarded`, `actors.died`, and `cutscenes.ended` and `talks.onStart` / `talks.onEnd` of the mod's own scripts), its log holes, and what its event brings that a condition can test (these stand first in the condition's list, before the values any rule can read): a hit brings the hit's size, the life it left, what hit (a projectile, or the attacker for a blow), who dealt it, whose hit it was and what it was hit with (`hit:amount`, `actor:health`, `hit:source`, `hit:owner`, `hit:kind`, `hit:with`), tested by the same condition rows as any value; changing a rule's trigger drops the old event's tests.
  Each field has its own status (`EventField.Status`): the hit's size, what hit and who dealt it were seen in a run (a blow from Link reads `Player` for both); the life it left is Preview; **whose hit** (`player` or `other`) and **what it was hit with** are Preview and need a Longshot with MagicBeanDev/Longshot#3231 (nightly-1158 or later), which reads whose hit right for Link's blows and shots and adds the hit's `damageType`.
  What it was hit with is picked from one list (`BlockEvents.HitWith`, Longshot's `DamageType` names, each with the things that deal it, as Longshot's runs read them): `smallWeapon` Link's sword, `largeWeapon` a Deku Stick or the Biggoron's Sword, `slingshotBullet`, `arrow` (fire and light arrows too), `bomb` (bombchus too), `hammer`, `boomerang`, `hookshot`, `fire` Din's Fire, `body` an enemy's blow, `durability` a Deku Stick breaking, and the game's other kinds; a field with a fixed list (`EventField.Choices`) offers it in the value box, and a name not on it makes the rule not complete.
  A blocked hit (Link's shield or Nayru's Love, an enemy's guard; Longshot's `actors.guarded`, MagicBeanDev/Longshot#3293, merged 2026-12-06) is its own pair of triggers, **an actor blocks a hit** (one actor file, or any) and **Link blocks a hit**: once a block, never for a hit that landed (and a block is not a hit, so a hit rule does not run for it).
  It brings **what the block did to it** (`held`, `staggered`, `knockedBack`, Longshot's `GuardReaction` names for what its runs saw, or `other` for one Longshot does not name, its null) and **what took it** (`nayrusLove` or `guard`, from Longshot's `nayrusLove`; which shield is not told: for Link's blocks test what he blocked with), each picked from its list (`BlockEvents.BlockReactions`), with the values `{hit:reaction}` and `{hit:took}`.
  They need Longshot v4.1.0.
  **Link blocks a hit** is Proven (the owner's run, 2026-12-06, Longshot `main` `6c06d9810`: "When Link blocks a hit, increase Link's hearts by 1" ran at his blocks); **what the block did to it** is Proven too (a later run the same day: `held` ran for a rock on his held shield and under Nayru's Love); an actor blocks a hit and what took it are Proven too (2026-12-07: `nayrusLove` in the blocks-test run, `guard` and a Wolfos's blocks in the guard-test run).
  That run showed `held` is also what a hit Nayru's Love takes reads: "what the block did to it is held" ran both for a rock on his held shield and under Nayru's Love, so a rule for the shield alone adds "what took it is guard".
  Who dealt a blocked hit (MagicBeanDev/Longshot#3442, merged 2026-12-07 as `f11da3bc8`) is the same three fields a hit has, **what hit**, **who dealt it** and **whose hit** (`hit:source`, `hit:owner`, `hit:kind`; the same code, `e.sourceType`, `e.ownerType`, `e.sourceKind`), so "When Enemy_Wolfos blocks a hit, and who dealt it is Player" is a Wolfos guarding against Link.
  One difference from a hit: Link's blocked blow names his sword (`Weapon_Sword_Master`) as what hit, not him.
  **Link blocks a hit** takes an actor too (optional): **When Link blocks a hit from** [actor] runs only for a blocked hit that actor dealt or that is that actor (`e.ownerType` or `e.sourceType`, as Link is hit by one).
  These are **Proven** (`BlockEvents.NeedsGuardSource`): the guard-test run of 2026-12-07 (Longshot `main` `f11da3bc8`, the mod driven over Longshot's control bridge) saw "When Link blocks a hit from Enemy_Wolfos" run at each of his blocks of a Wolfos and never for "from Enemy_Octorok", and "When Enemy_Wolfos blocks a hit, who dealt it is Player and whose hit is player" and "what hit is Weapon_Sword_Master" run at its block of his sword while "whose hit is other" did not.
  A block field's status is its own event's.
  The panel's value box takes its hint and tip from the rule's own event's field.
  **Link is hit** takes an actor too (optional): **When Link is hit by** [actor] runs only for a hit that actor dealt or that is that actor (`e.ownerType` or `e.sourceType`, so an Octorok's rock counts as `Enemy_Octorok`'s and as `Octorok_Bullet`'s); empty is every hit on Link.
  The defeat trigger is Proven (the guard-test run: a Wolfos's health taken to 0 by a rule's decrease); an item of the game's that is used has no event yet ([longshot-needs.md](../longshot-needs.md)), one of [your own](blocks-triggers-and-actions.md) has.
  The box offers what the trigger takes: the game's flags for a flag; for a map, the game's maps by the name the game gives them (`KokiriForest_Child`: the banc file's stem without `_Static` / `_Dynamic`, read from the dump in the background by `BlocksData` with `MapSelection.Discover`, each shown with its name and age); for an item, the game's items by their actor's name as the mod API takes them (`Item_Bomb`: the stems of the dump's `Pack/Actor/Item_*.pack*`, read with the maps, shown with words such as "Bomb Bag Large").
  The give and take boxes of an action list the items too, and only the set-a-flag box lists flags (before, every action's name box listed flags).
  A map name the dump has no map for gets a note (the game compares the name exactly, case too, so the rule would never run) with the maps like it (`Blocks.MapsLike`).
  An item name the dump has no item for gets the same kind of note, on the trigger and on a give or take action; a dungeon's item named with its dungeon after it (`Item_Dungeon_SmallKey_ForestTemple`, as the API takes it) counts as known when `Item_Dungeon_SmallKey` is a pack (`Blocks.KnownItem`).
  **If** [the new value] [has any value / is more than / is less than / is equal to a number / is on (true) / is off (false)] (flag triggers only; on and off take no number: a switch reads 1 or 0, so on is "not 0").
  **And** conditions, read when the rule runs (**Add a condition**, **Add an either / or**): a test is [a flag / the map / Link's age / what the game is doing / Link's hearts / Link's most hearts / Link's rupees / how many rupees his wallet holds / Link's magic / the most magic he can have / Link's sword / Link's shield / Link's tunic / how many Link holds of an item / how many Link can carry of an item / whether some actors are defeated / the trigger area Link is in / the time of day / whether a sound placed in a map is playing / a world state] [is equal to / is not equal to / is more than / is at least / is less than / is at most, or is / is not for the map, the age, what the game is doing and what Link wears, or is on / is off for a flag] [a number, a map from the map list, or child / adult]; a group is [any of these / all of these] with its own tests and groups indented under it (its own **Add** and **Add a group** buttons; at most 3 deep, 12 tests in a rule).
  The top level is all of them, so `when a map has loaded, if (the map is A or the map is B) and (Link's hearts is at least 4 or Link's magic is more than 100)` is two any-of groups.
  The generated code reads them with `read(flag)` (`flags.get`), `state().map` / `state().age`, `stat("life" | "maxLife" | "rupees" | "maxRupees")` (`player.state()`, hearts in quarters), `magic()` (the game's `PlayerStatus.MP`, badged Preview) and `held(item)` (`items.held`, which needs `items.read`); each reads 0 when there is nothing to read.
  Model: `BlockCondition(Subject, Arg, Op, Value, Group, Items)`; `Blocks.ChangeAt` / `AddAt` change the tree by a path of indexes; a format 3 flag condition (`{ flag, op, value }`) is read as a flag test (format 4).
  **Then** [one thing to do] (up to 8; **Add an action**): **write to the log** (a text with [the game's values](#the-games-values) and what the trigger brings), **change** [a value from the catalog] or **make an actor appear** [as many as asked / at most N at a time / at most N in all] (`Blocks.SpawnLimits`: the generated `spawnAt` counts what that action made, by its slot `row.action`: those still there for "at a time", checked with `actors.list({ key })`, so one defeated or gone with its map makes room; every one asked for "in all" while the mod runs; 1 to 64, Longshot's limit; a limited spawn is Preview).
  The values (`BlockValues`: one catalog for the conditions, the change action and the log's holes; a new value is one entry) are Link's hearts / rupees / magic, a flag (set, or a number more or less), how many Link holds of an item (increase gives, decrease takes), an actor's health, whether an actor is shown, and a world state; each shows its own name box (a flag, an item, an actor's file, or a choice of world states), changes and amount box.
  The file keeps a change as the action it always was (`link`, `set-flag`, `give-item` / `take-item`, `actor`, `world`: `BlockValues.Change`), so projects from an older Forge read unchanged.
  **What a rule gives is shown** over Link by the game's own pickup window, as when he picks one up (`items.grant` with `show: true`, Longshot v4.2.0), when it has a number: rupees, ammunition, a bundle of it, magic beans, and an item of yours that is used up.
  The game does this for 71 of its 395 items, those [its own table says it of](../formats/items-and-shops.md#what-the-game-shows-as-link-gets-it), and for nothing else: no sword, shield, tunic, boots, mask, bag, bottle, song or key item.
  For those, **show it** beside the action opens [a screen of your own](your-own-screens.md#what-was-given-to-link) once he has it (seen in the game 2026-12-31): `Blocks.CanShowGiven`, and `GameGifts` for which these are.
  An increase of his rupees is given as one rupee when one is worth that much (green 1, blue 5, red 20, purple 50, gold 200) and else as that many green ones, one window for all.
  Longshot gives again what was given since the last save when a save is loaded (rupees too).
  **A full bag takes no gift:** ammunition (Deku Sticks, Nuts and Seeds, arrows, bombs, Bombchus) his largest bag for it has no room for, or that he has no bag for, is not given, and the log says so; with room for fewer than asked he gets what fits.
  Longshot by itself would keep such a gift waiting and fill the bag up later, with no window.
  The size of his bag is the game's own number for it (`mostOf`, from `CarryLimits`), so a larger bag of a mod counts too.
  Where that number is 0, the script looks at the bags he holds and takes the sizes the game gives them (`Blocks.Ammunition`).
  Hearts and magic are written, and a decrease or a set amount of rupees too, so none shows for them; changes of rupees in one rule are made in order.
  Nor does one show for an item a rule takes: the game's window is for what Link gets, and Longshot shows it with a gift alone.
  To tell the player of a payment, tick **show it** beside a decrease of rupees or an item that is taken: [a screen of your own](your-own-screens.md#what-was-taken-from-link) then says what it was, how many went and how many are left (**Preview**; seen in the game on 2026-12-29).
  **Show a message** and **show a screen** do it with words of yours.
  A rule for an item Link gets does not run for a mod's gift when it gives such an item itself, or it would give without end.
  In words, those are: set a flag or make its number more or less, give Link an item, take an item from Link, make an actor appear [actor type, from the actor list] **at** [near Link: N metres in front of him / behind / to his left / to his right / above / along the map's x axis; or at a point of a map; or at a placed actor] [facing the default way / the way Link faces / Link] (see below), change Link's [hearts / rupees / magic] [set to / increase by / decrease by] a number (hearts by quarters, rupees and magic whole).
  The change is read and made when play goes on (`changeLink` in the generated code: `player.state()`, then `player.set`), so changes that waited add up; hearts stay from a quarter heart to Link's most (`maxLife`) for an increase or decrease, and **set to 0** asks `player.set` for a life of 0, which Longshot takes, but its write of his life component keeps him at a quarter heart (seen in the owner's run, 2026-12-03: `PlayerStatus.Life 64 -> 0`, then the component and the flag read 1; Longshot's `write_life` clamps to 1, leaving a defeat to the game).
  So set to 0 calls Longshot's `player.kill()` (MagicBeanDev/Longshot#3143), which defeats him through the game's own deadly hit; where the call is missing, or throws because the game build lacks its hook (Longshot's fake game: `has("player.kill")` false), the code logs so and writes the life of 0, leaving him at a quarter heart.
  A fall needs a Longshot change.
  Rupees go from 0 to his wallet (`maxRupees`), the most falling back to 20 hearts and 999 rupees on a build that does not tell it.
  Magic is the game's counter `PlayerStatus.MP`, read with `flags.get` and written with `flags.set`, kept from 0 to `PlayerStatus.MPMax` (0 before Link has magic; see docs/formats/flags.md); its block (`Blocks.ChangeMagic`) is **Proven**.
  Longshot has `player.magic()` since v4.2.0, in the same units, but it only reads.
  The game writes after the frame and `player.state()` keeps the frame's values, so a second change in the same frame starts from what the first wrote.
  A word is kept when you press Enter or leave the box, a choice when you pick it; changing the trigger or an action's kind draws the card again.
  A rule that is not complete says why in red and is left out of the code.
- <a id="the-games-values"></a>**Blocks: the game's values in a text.**
  Every text of a rule (a log line, a message), and the box of a function's input, takes values in braces.
  A value is named by what it is of, a colon, and what of it, and [screens](your-own-screens.md#values-of-the-game) and [cutscenes](cutscenes.md#live-values-in-a-cutscene) use the same names: one list, `GameValues`.
  A word alone in braces, such as `{amount}`, is an input of a function.
  Any rule can write [those of that page](your-own-screens.md#values-of-the-game) that are not a label's or a taken item's.
  A rule can also write what its trigger brings:

  | When | What it brings |
  | --- | --- |
  | a game flag changes | `{flag:value}`, `{flag:previous}`, `{flag:name}` |
  | a map has loaded | `{map:name}`, `{map:file}`, and `{map:from:name}`, `{map:from}` for where Link came from |
  | Link gets an item | `{item:name}`, `{item:file}`, `{item:got}` |
  | something about an actor | `{actor:name}`, `{actor:file}`, `{actor:key}`, and `{actor:health}`, `{actor:maxHealth}` while it is there |
  | an actor or Link is hit, or blocks a hit | `{hit:amount}`, `{hit:source}`, `{hit:owner}`, `{hit:source:name}`, `{hit:owner:name}`, `{hit:kind}`, `{hit:with}`; for a block `{hit:reaction}`, `{hit:took}`, `{hit:blocker}` |
  | an animation | `{actor:animation}` |
  | Link's equipment changes | `{equipment:slot}`, `{equipment:now}`, `{equipment:was}`, `{equipment:now:name}`, `{equipment:was:name}` |
  | a cutscene | `{cutscene:name}`, `{cutscene:how}`, `{cutscene:moment}` |
  | Link uses an item of yours | `{item:name}`, `{item:file}` |
  | the button of a prompt is pressed | `{prompt:word}` |
  | the others | Named with [their triggers](blocks-triggers-and-actions.md) |

  Those that end in `name` are [what the game shows the player](your-own-screens.md#the-names-of-things), so they are for a text; a condition and a function take the game's own name, such as `{actor:file}`.
  (`{flag:name}`, `{cutscene:name}`, `{quest:name}` and other names of things you made are the names you gave them.)
  A rule that writes a name the game has to look up waits the moment that takes, once for each name.
  A name that is none is said on the card, with those there are.
- **Blocks: how many Link can carry.** (**Preview**: run in Longshot's fake game.)
  Three values stand beside what he has: **how many rupees his wallet holds**, **the most magic he can have**, and **how many Link can carry of** an item, which is what his bag for it holds now ([which items](your-own-screens.md#how-many-link-can-carry)).
  They are in the conditions, as the value to compare, and in any text and what a rule gives a function, as `{link:maxRupees}`, `{link:maxMagic}` and `{item:Item_Bomb:total}`.
  With an item nothing limits, the rule's card says that it is always 0.
  "His bomb bag holds at least 30" is so one test, without a flag of yours.
- **Blocks: functions, your library, and duplicates.**
  (Functions, without and with inputs, are **Proven**: run in a game by the owner, 2026-12-23.
  So is giving one what the game has when the rule runs: `{link:hearts}` and `{link:magic}`, seen the same day.
  Giving one a hit's size, `{hit:amount}`, is Proven too (2026-12-24); the rest an event brings, such as `{item:file}`, is **Preview**: run in Longshot's fake game, not in a game yet.)
  **Add a function** makes a card whose **When** is *a rule runs this function* [a name of yours: letters, digits, `_` and spaces]; it takes conditions and actions like any rule, and any rule, damage rule or other function runs it with the action **run a function** [name, from a list of the mod's].
  In the generated script it is a plain function (`heal Link` is `healLink()`), before the rules.
  Its conditions and log lines can use what any rule can read (Link's hearts, a flag, the map), not what the rule's event brought (a hit's size, the item), which the rule can give it through an input.
  **Add an input** gives it a value that each rule says when it runs it: a name (one word, such as `amount`; up to 6) and what it is when a rule leaves it empty (nothing there: the rule has to say).
  Beside the name is what the input is: **one value**, or **a list** of actors or objects, items, flags, quests, screens, maps, trigger areas, sounds, sounds placed in a map or parts of the game's HUD (next entry).
  Write it as `{amount}` whole in a box of the card (a number, metres, or the name of an item, actor, flag, map or piece of equipment, in conditions and actions) or anywhere in a log line; the boxes' lists offer it first.
  The action that runs the function then has a row for each input, whose list offers what the function uses it for, and a function can pass its own input on to another.
  In the code they are the function's parameters: `healLink(2.5, "Item_Bomb")`.
  What a rule gives is a fixed value, checked at every place the function uses it, on the rule's own card (`heal Link with amount 0.3: ... hearts go by quarters`), or **a value read when the rule runs**, written in braces, whole in the box: what its event brought (`{hit:amount}`, `{item:file}`, `{actor:file}`, `{flag:value}`: the same names as in its texts) or what the game has then (`{link:hearts}`, `{link:rupees}`, `{map:file}`...; a function can give these on too).
  Type `{` in the box for those that fit the input: a number where the function needs a number, an item where it needs an item; another is refused, with the reason.
  `{hit:amount}` and `{actor:health}` count life points, 4 to one of Link's hearts: given for hearts they are divided by 4 (`healLink(e.amount / 4)`), for any other number they are as they are, and one input used for both is refused.
  A name the event lacks (a fall has no attacker) is given as `none`.
  Since the size of such a value is not known beforehand, the helpers round it and keep it in bounds as they run: giving or taking less than 1 of an item, or giving less than 1 rupee, does nothing.
  A rule on getting an item that gives a function that `{item:file}` to give does not run for items a mod gave, or it would never end.
  An input is a number or a name, not both; picks such as set / increase by, a world state or a picked point cannot be inputs.
  An input given another name has it in the function's boxes and in every rule that gives it a value.
  A function given another name is run under the new one everywhere.
  A rule is left out, and says why, when its function is missing or not complete; so are two functions of one name and one that runs itself, directly or through others.
  The **star** on a function's card keeps it in **My library**, with the functions it runs: one file of yours for every mod (`%APPDATA%/OcarinaForge/blocks-library.json`; the environment variable `OCARINA_FORGE_BLOCK_LIBRARY` names another).
  The **My library** menu adds a kept function to the open mod or takes it out of the library.
  Both ways it is a copy: changing the mod's does not change the library's until you press the star again (which replaces it), and the export needs only the mod.
  Adding is refused when the mod has a different function of the same name.
  **Duplicate** (the two sheets, beside each bin) copies one condition, a whole either / or group, one action, or a whole card to just below it; a function's copy gets a free name (`heal Link 2`).
  It is greyed out for a line when the rule has all the actions (8) or conditions (12) it can.
- **Blocks: a function that takes a list** (**Preview**: run in Longshot's fake game, not in a game yet).
  An input that is **a list of** something lets one function serve every room: the enemies of an encounter, the flags of its doors and chests.
  A rule that runs the function has a box for each name of the list, with **+** and a bin as in a trigger; empty, the function's own names are taken.
  In the function, `{enemies}` stands in a box as any input does:

  | Where `{enemies}` stands | What it does |
  | --- | --- |
  | an action's box (turn on a flag, give an item, make an actor appear, move a quest on, hide a screen or a part of the game's HUD, play a sound...) | the action is done for each of the list, in its order |
  | the condition **these actors** | asks about the whole list: all, any, not all or none defeated |
  | another condition (a flag, an item held, a quest, a screen, a part of the game's HUD) | true when it is true for every one of the list |
  | the condition the map, or the trigger area, **is** / **is not** | it is one of the list / none of them |
  | an input of another function that is a list too | the whole list is given on |
  | a log line | the names, with commas between |

  A box of a list can also hold what the rule's event brought (`{actor:file}`, `{item:file}`), or an input of the function that gives it.
  A name is checked on the card of the rule that gives it, as a single value is.
  The boxes of an ordinary rule's actions still take one name each: give them to a function to do one thing for several.

  An encounter for any room, made once:

  | Card | When | And | Then |
  | --- | --- | --- | --- |
  | The function | a rule runs **finish encounter**, with `rewards`, a list of flags | | turn on the flag `{rewards}`; write to the log |
  | A rule for each room | actors are defeated, **all of these**: the room's enemies | | run **finish encounter** with that room's flags |

  A list of actors is for a function that does something with them, such as making each appear, or that asks whether **these actors** `{enemies}` are all defeated before it goes on.
  A chest, a door or a wall whose [Condition](actor-parameters-links-rails.md) is one of those flags then appears, or goes.
  Tick **Kept in the save** for the flags, so that the room stays finished after a load.
- **Blocks: what is kept, written and checked.**
  The rows and rules are kept in `mod/.blocks/main.json` (Forge's own, not exported; format 12, which reads those of 5 to 11 unchanged and writes them as 12 when you change something; an older Forge does not open a format 12 file; a format 1 file with one flag, one condition and one log line to a row, and format 2's `set-life` / `set-rupees` actions (read as the `link` action with `set`), are read as the same thing) and compiled one way to `mod/src/blocks-main.generated.ts`, which starts with a do-not-edit line, is imported once by `main.ts` and has only the rules and functions of the blocks.
  What they call (`giveItem`, `changeLink`, `when`...) is in `mod/src/blocks-helpers.generated.ts`, which the generated script imports by name and which has only the helpers its rules use (no file when they use none).
  A flag trigger listens with `flagChanged.on` once per flag, only when the game has the flag, asked again at every map load; a map or item trigger is a plain `mapLoaded.on` or `items.granted.on` with its filter.
  **Changes wait for play:** the game takes no write while a conversation, cutscene, menu or load holds it (and a flag set by a conversation changes right then), so set a flag, take an item, change what Link wears, make an actor appear and set hearts or rupees are held until `state().mode` is `play` again and then made in order; the title screen drops what waits.
  Give an item needs none of this, since the game queues it itself.
  Every call that can still be refused (a flag outside Longshot's write table, a value out of range, an item the game will not take, no room for an actor) is written to say so in the game's log.
  The permissions follow the code (`state.read`, `state.write`, `items.read`, `items.grant`, `actors.spawn`, ...) as those of [any script](scripts.md) do, and the panel lists what the game will ask.
  If you edit the generated script by hand it is not overwritten: the code the blocks make goes to `mod/.blocks/main.new.ts` and `helpers.new.ts`, and the panel says so (the same when the helpers were edited: the two files are written together or not at all).
  **Convert to script** takes the helpers along as `<name>-helpers.ts`.
  A script that another version of Forge made from the same blocks (which may have left out a rule it did not know) is written again when the Blocks panel opens and at every export, unless you edited it.
  **Convert to script** copies the code into a script of your own, takes the generated file and its import away, and keeps the blocks as `main.json.bak`: one way.
  **React with a block** next to a flag in a character's Behaviour section adds a row for that flag.
  A warning appears past 32 flags (Longshot's limit is 256, all mods together).
- **Blocks: what has been seen in a game, option by option.**
  Each option has its own status (`BlockStatus`): **Proven** (a game run by the owner showed it working), **Preview** (Longshot's API has it, no run has shown it yet: offered, and the rule says what is not confirmed) or **Left out** (the Longshot in use lacks it, or a run showed it does not work: not offered, and a rule that still has it is not complete, with the reason).
  The status is the option's, not its action's (`Blocks.StatusesOf`, `StatusOf`): setting Link's hearts is Proven, increasing them is Preview; one world state is Proven, another Left out.
  A rule's badge is **Proven** only when every option it uses is; its **Preview** badge's tooltip lists each unconfirmed option and why (`Blocks.Unconfirmed`), and the export's output names each such rule and what in it, with the notes the panel shows under the code, such as a conversation the mod has not got (`Blocks.ExportWarnings`); a load-time change's line already says it was not seen in a game.
  **Proven** (owner's runs, 2026-12-03 and 2026-12-04): the triggers a game flag changes, a map has loaded and an actor appears; the new value compared; write to the log; set Link's hearts (above 0), increase and decrease them, and test them ("Link's hearts is at least", and `{link:hearts}` in a log line); "Link's age is"; set, increase and decrease Link's rupees; give an item (an increase of rupees and a bomb each showed the pickup window, 2026-12-23); an actor is hit (one actor file) and Link is hit (2026-12-04); make an actor appear near Link (behind him, facing him), and at most N at a time or in all; an actor's health set to 0 (a defeat, with the generated code's repeat hit: the first hit on an actor just made is not taken); the scaled damage Link takes by the type that dealt it; the world state `openForest`.
  **Proven by the guard-test run** (2026-12-07, Longshot `main` `f11da3bc8`, the agent driving the game over Longshot's control bridge): Link blocks a hit from an actor; an actor blocks a hit; what took it; what hit, who dealt it and whose hit on a blocked hit; decrease an actor's health (reaching 0 defeats it); an actor is defeated; an actor change's targets the event's actor, who dealt the hit, the nearest to Link and each within N metres (the target runs).
  **Proven by the v4.0.0 runs** (2026-12-07, Longshot v4.0.0 and later: the agent's bridge runs on `f11da3bc8` and the owner's on `6c06d9810`): set Link's hearts to 0 (a defeat, with `player.kill`); set, increase and decrease Link's magic; whose hit and what it was hit with on a landed hit (Link's sword reads `player` and `smallWeapon`, a Wolfos's claw `other` and `body`).
  **Left out:** the world state `openDoorOfTime` (a run showed the door stays shut: [longshot-needs.md](../longshot-needs.md)).
  **Preview:** everything else: Link gets an item, every condition but the new value, set a flag, take an item, make an actor appear anywhere but near Link, areas, time, songs, saves, what the game is doing, waits, Navi, sounds (everywhere, from a place, placed in a map, and an actor's own), messages and travel, a flag's number made more or less, a marker on the map, a prompt at a button, Link uses an item of yours, the mod's own actors, items, quests and screens, hiding the game's HUD, an actor's health set to other than 0 or increased, show / hide, the other eleven world states, add / at least / at most and hits to one target on a damage rule, the damage others take, and every load-time change.
  **Seen in the owner's run of 2026-12-26, still marked Preview** (nightly-1947; the owner says when an option becomes Proven): Link enters and leaves an area, wait, have Navi call out, show a message, Link lifts something, start a conversation, Link's rupees reach a number, an own actor is defeated, set a flag, a flag as a condition, make an own actor appear in front of Link and at most N in all, the game is saved, and a save is loaded (also after quitting).
  **Seen in the owner's run of 2026-12-27, still marked Preview** (nightly-1947): one of the mod's quests gets to a step and is done, the condition that it is at a step or done, move a quest on and end it, and the mod's own items: Link gets one, how many he holds, and give one.
  **Seen the same evening, in one small adventure made by hand, still marked Preview:** two own enemies of one kind, each with a rule on its defeat; flags kept in the save, set by rules and asked by each other's rules; an own item starts a cutscene; and a moment of that cutscene ends a quest.
  Then, with the lists of actors, a rule that runs once all of some own enemies are defeated.
  The owner says of that run that the new blocks work; a function that takes a list was not named in it, so it is not counted as seen.
  **Seen in the owner's runs of 2026-12-30, still marked Preview** (nightly-2083): Link uses an item of yours, give one, take Link to a map, a flag's number made more, a sound from where an enemy fell, a sound placed in a map started and stopped and asked for, an actor's own sound, a marker at a trigger area and at a point, with the game's picture and one of the project's, and a prompt at a button and its press.
  The generated code of every block passes Longshot's own `mod check` with the permissions it declares and fails without them (a test with the real builder), and the permission each block declares is checked against the permission the builder's types tag the call with.
  What Forge needs from Longshot, with a PR plan for each, is kept in [longshot-needs.md](../longshot-needs.md).
