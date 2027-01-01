# Your own items

An item of your own, made from one of the game's: a boomerang with another name, icon and look, given in a chest, by a character, by an enemy or [in a shop](shops.md).
The game's own item stays as it is.
[Swords, shields and tunics](swords-and-shields.md) have a page of their own.
What Longshot needs for each part is [below](#what-it-needs).

**What was seen in the game** (2026-12-25 to 2026-12-27, Longshot nightly-1947): items made from the boomerang, from the bomb and from the Gerudo's token, with their names, texts, icons and prices; given by a chest, a pot, an enemy of your own, a conversation and a rule in Blocks, and sold in a shop; one sharing the boomerang's square and some with a square of their own; all kept with the save.
The one from the bomb was only to have: [what Link does with it](items-link-uses.md) is chosen since.
One made from the light arrow was sold in a shop; [the arrow's square never showed it](#where-the-bag-shows-it), and that of Din's Fire did.
[The page of the mod's own](#the-mods-own-page) showed two items, one of them in Link's hand.
**Preview:** everything else here is not seen in the game yet: items made from any other, another look or pictures, and how many Link can carry.
The Inspector says so on an item made from another.

## Making one

- In FileSystem, right-click `res://`, `items/` or a folder of `mod/`, and choose **Create New > Item...**.
  Give it a name, and choose the game's item it is made from: the list can be searched by the game's name for it or the name the player reads.
- Or choose an item in the **Game Library** (its name begins with `Item_`) and use **Make my own from this…**.

It is made as `items/<id>/item.json`, with an id made of the name, and the Inspector shows it.

A new item is used as the one it is made from is, except what Link uses up (below).
The list has only the items one can be made from, and the dialog says why another cannot:

- What Link holds or wears, but [three swords, three shields and the Goron and the Zora Tunic](swords-and-shields.md): the game puts boots, masks, gauntlets and the rest on him in ways of its own, and no copy of one was seen working.
  The clothes he begins in are no item: their colour is in [Link's look](links-look.md).
- Bottles and what is in them: the game keeps those in Link's four bottles, not by their names.
- What the game counts for its story.
- What has no place among Link's items.

What Link uses up **cannot be used as it is**: bombs, Bombchus, Deku Sticks, Deku Nuts, arrows, Magic Beans and the Business Scrub's seeds.
Its button takes out the game's own, and with none of those Link puts it away again at once (seen with a bomb, 2026-12-27).
So you choose what happens: [**When Link uses it**](items-link-uses.md) in the Inspector.
A new item made from a bomb begins with Link taking it out and throwing it, and one made from any other of these with something of yours happening.
Where nothing is chosen, as in a project from an older Forge, he can still find, buy, collect and be asked for it, and the Inspector and the export say that he cannot use it.
What he uses and keeps, such as the boomerang, works as the game's.
The first time such a thing comes to the button, the game explains at the lower left how it is used, on a card with the name and the words of its own: "Boomerang" for a disc made from it (seen 2026-12-31).
A mod cannot change those words, so [your item comes without that card](#without-the-games-card) (seen in the game 2026-12-31): say in its **Description** which button does what.
How many he can carry is a number of its own once you chose what happens; else the game's bag says it, and it is the same as for the game's.
A new bag has a number of its own to change.

## Changing it

Select or double-click `item.json`: the Inspector has its rows.
Each shows the game's value until you change it, can be undone, and has an arrow that puts the game's back.

| Section | Rows |
| --- | --- |
| **Item** | **Made from** (cannot be changed), **Name**, **Description**, **When Link gets it**, **Icon** |
| **When Link uses it** | **What happens**, and what belongs to it: [its own page](items-link-uses.md) |
| **Link's bag** | **Square**, **Page's name** while it is on [the mod's own page](#the-mods-own-page), **Price in a shop**, **Worth** (what the game's table has as the price Link gets for it), **How many he can carry** for a bag |
| **Look** | **Looks like**: another of the game's items, with its colours |
| **Pictures** | A PNG of yours for each colour picture of its model, and **Paint over the game's picture** |

- **Texts** are the same in every language.
  The game's own are only shown: they cannot go into a mod, so without a text of yours it says the item's name.
- **Icon** is a PNG as wide as it is high; the game's are 341 x 341, and those of swords 683 x 683.
  It is copied into the item's folder.
- **Square** is [where Link's bag shows it](#where-the-bag-shows-it).
- **Looks like** begins with **As in the game** and the item yours is made from, which is how it looks until you choose another; that item is not in the lists below it.
  It refuses a model whose skeleton lacks a bone the item moves, and names the bones.
  A look and pictures do not go together: Longshot takes another model or new pictures.
- **Pictures** are on the item itself.
  On a shop's shelf, and lying on the ground, it has its model but not your pictures.
- A model of your own can be that of [a sword or a shield](swords-and-shields.md#a-shape-of-your-own), and not of another item yet.

## Where the bag shows it

**Square** in the Inspector says where.
The rows below it say when it is shown there, and warn when it may never be; the export warns of that too.

- **The mod's own page** is one of the + menu for the items you put on it, [below](#the-mods-own-page).
  A new item begins there.
  One from before there was such a page stays where it was, until you change its **Square**.
- **It shares the square** of the item it is made from, or of another on the same page.
  The square shows the first of its items that Link has and can use at his age, and the game's come first: while Link has both, the square and the button show the game's.
  Of several items of yours in one square it shows one at a time.
  Your icon is in the square, whose shape is the game's, and your name and description beside it, but the model over them is that of the item whose square it is (seen in the game 2026-12-27: Din's Fire's crystal over an item made from the light arrow).
- **The ages are the square's.**
  That of the boomerang, the Deku Stick or the Magic Beans is young Link's only, that of the hammer, the Hookshot or the Gerudo's token grown-up Link's only.
  The list puts the squares of either age first.
- **A square of its own** shows it at either age whatever else he has, but only in Quick Select Items, not on the page of the + menu.
  Something Link only has and does not use cannot have one.
- **The squares of the bow and the arrows** only ever show the game's own, so they are not in the list.
  An arrow of yours needs your mod's own page, or another item's square, such as that of Din's Fire, which is shown at either age.
  Quick Select Items has it only while Link has the game's arrow too, wherever else it is.
  With a square of its own, which is in Quick Select Items alone, it is shown nowhere until he has.
  One made with an older Forge stays as it was, with a warning in its Inspector: choose another **Square** there.

### The mod's own page

**Preview.** Seen in the game (2026-12-27, Longshot nightly-1947) with a name of its own and two items: their icons, a name and a description, the gold square and "In Link's hand".
The counts, a page long enough to scroll, and an icon of your own on it were seen in Longshot's test game only.

The + menu has a page more, right after **Items**, once one of your items is on it.
Forge makes it: there is nothing to place or to draw.

- **Its tab** says your mod's name.
  **Page's name**, below **Square**, gives it another, 48 letters at most.
  It is one name for all the items on the page, whichever of them you change it at.
- **A square for each item** Link has, at either age, with how many he has when that is more than one.
  What he does not have yet is an empty square.
- **Beside them** the chosen one's icon, name and description, large.
  A page of a mod cannot show a model that turns, as the game's Items does.
- **Hold** puts the chosen one in Link's hand once the menu is closed, and its square is gold.
  The button then does what it does with the item yours is made from.
  When the game does not let him hold it, the page says so: a boomerang while he is grown up, or an arrow while he has no such arrow of the game's.
  What Link [cannot use](#making-one), or only has, is shown without **Hold**.
  So is one that [does something of your choosing](items-link-uses.md): the page says to choose it in Quick Select Items.
- What he can hold is in Quick Select Items too, as with a square of its own.
- The page's own words (**Hold**, "In Link's hand", "Link can't hold this now.", "Nothing here yet.") are English in every language of the game.

## Giving it to Link

Your items are in the same lists as the game's, under **Your items**, and are kept as `:<id>`:

- **A chest or a pot**, or anything else that holds or drops something: **Contents > Holds** of the placed actor.
- **An actor of your own**: **Drops** in its scene's Inspector.
- **A shop**: [the shopkeeper's goods](shops.md).
- **A conversation**, [of your own](your-own-conversations.md) or [one of the game's](conversations-and-dialog.md#put-something-of-yours-in): **An item for Link**.
- **On the ground in a map**: [drag the scene in its folder into the map](items-link-uses.md#on-the-ground-in-a-map).
- **A rule in Blocks**: [give, take, "Link gets an item", "Link uses an item of yours" and "how many Link holds of"](blocks-triggers-and-actions.md).

What drops it drops a pickup that looks like it and gives it, as with [the game's own items](actor-parameters-links-rails.md#what-an-actor-holds).
Once Link took it, nothing drops it again, except what he counts, such as nuts: that comes each time.
A chest and a shop still give it.
A name with no item in the project is said in the Inspector, and an export leaves it out there with a warning: the chest holds what it does in the game.
A conversation or a rule in Blocks that names it is left out whole.

## Rename and delete

Rename the item's folder to rename its id: letters and digits, a letter first, 24 at most.
Those that lie in maps, and the chests, pots, actors, shops, conversations, [screens](your-own-screens.md) and rules in Blocks that name it follow, in open and closed scenes.
Your scripts are not changed, and Forge names those that hear of it.
Renaming only `item.json` is said, with a button to put it back.

After a delete Forge says what still names the item, and asks to take those that lie in maps out of them.

A new id is a new item for the game: what Link had of the old one in a save is not there any more.

## In the mod

Every item that can be made is in the mod, also one that nothing gives: a script can give it by its name.
Each is one line of Forge's content module (`src/forge-content.ts`, permission `content.add`): Longshot's `item()` with what is different.
Its name in the game is made of the first word of what it is made from, a word made of the mod's id, and its id, such as `Item_M00ea1cb1_MoonDisc`.
Two mods that each have a `MoonDisc` do not meet.
Changing the mod's id changes the names.

An item with the same id as [an actor](your-own-actors.md) or prop of yours is left out with a warning, and so is one whose file cannot be read.
A single setting that cannot be used is left out with a warning, and the rest stays.

### What it needs

- What Link has of your items is kept with the save.
  For that the mod asks for `save.flags`, and Longshot keeps the saves made with it in a folder of their own: the game starts without your earlier saves, and has them again without the mod.
- It needs a Longshot with `content.patch.flagItem` (nightly-1923 and later).
  Longshot 4.3.1 has none, and Link's bag would not take the item there, so the mod's manifest [asks for it](export.md#which-longshot-the-mod-needs) and 4.3.1 keeps the mod off.
- A square of its own needs `content.item.independentSlot`, and so does an item on the mod's own page for Quick Select Items.
  The mod asks for it as it starts, and an older Longshot puts the item in the square of the one it is made from.
- The mod's own page needs `game.pauseMenu.addPage`, and its **Hold** button `items.selectNativeItem`; Longshot 4.3.0 has both by its source.
  The page is a script (`src/forge-items-page.tsx`), which asks for `items.read`, `state.write` and `ui.pausemenu`.
  Without it, in an older Longshot or with a manifest of your own that keeps scripts out, the export or the game's log says so, and Link has the items in Quick Select Items alone.
- <a id="without-the-games-card"></a>**Without the game's card.**
  An item made from something [the game explains](../formats/items-and-shops.md#the-card-that-explains-it), whose use you left as it is, adds a script to the mod (`src/forge-items-cards.ts`), which asks for `items.read`, `state.read`, `state.write` and `storage`.
  Until Link has the game's own item, the game's save says that its card was shown.
  Once he has it, the save says that it was not, and the game explains that one the next time he chooses it for the button or closes the item page of the + menu, not as he gets it.
  A card that the game had shown before is left alone.
  A save keeps this when the mod is taken out: if Link gets the game's own item only after that, the game does not explain it.
  Without the script, the export says that the game will explain your item with the name of its own.

## Files and code

`item.json` holds only what is different:

```json
{
  "from": "Item_Boomerang",
  "name": "Moon Disc",
  "description": "A disc of pale stone.",
  "getMessage": "You got the Moon Disc!",
  "icon": "moon.png",
  "bag": "page",
  "buyPrice": 30
}
```

Other keys: [what Link does with it](items-link-uses.md#files-and-code), [those of a sword, a shield or a tunic](swords-and-shields.md#files-and-code), `sellPrice`, `carry`, `look.model`, and `look.skin` with a picture's file by its texture.
`bag` is `page`, `own` or one of the game's items; without it the item shares the square of `from`.
A new item is made with `page`.
The page's name is in `items/page.json`, `{ "name": "Odds and ends" }`, which is there only while it is not the mod's.

Code: `Forge.Project/OwnItems.cs` (the folder and its file), `OwnItemFacts.cs` (what a game's item has, and which can be copied), `OwnItemEdits.cs`, `OwnItemExport.cs`, `OwnItemPage.cs` (the mod's own page and its script), `OwnItemCards.cs` (the script that holds back the game's card), `OwnItemDrops.cs` (chests and pickups), `OwnItemUsers.cs` (who names it), `ItemChoices.cs` (the list for anything that names an item); add-on `ItemInspector.cs`, `NewItemDialog.cs`, `OwnItemFiles.cs`.
Tests: `OwnItemsTests.cs`, `OwnItemExportTests.cs`, `OwnItemPageTests.cs` and `OwnItemCardsTests.cs` (with Longshot's test game) and, with Godot, `OwnItemEditorTests.cs`; in Blocks and conversations, `OwnItemBlocksTests.cs`.
The game's side: [Items and shops](../formats/items-and-shops.md).
