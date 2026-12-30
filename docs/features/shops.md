# Shops

What a shopkeeper sells, what it costs and how many there are, changed in the Inspector: in the game's shops, and in shops of your own.

**What was seen in the game** (2026-12-25 to 2026-12-27, Longshot nightly-1947), in the Kokiri shop: [items of your own](your-own-items.md) on a shelf, with a price and a stock that sells out and stays so after a load, words of your own at a sale, and another price for the game's Deku Shield.
So is a copy of that shop, with its shopkeeper and goods, in a new map of one's own (2026-12-27).
So is [a shop of your own](#shops-of-your-own) there, made from the Kokiri one (2026-12-27): it sells other goods than the forest's, and what Link buys in it is not counted in the forest's.
Link cannot buy an item of yours that he has and does not count, such as one made from the boomerang: the shop says that he has no room for it.
**Preview:** the rest is not seen in the game yet: whether a shop of your own that is sold out stays so after a load, one made from another shop than the Kokiri one, other goods of the game's on a shelf, an item no shop of the game sells, and any other of the game's shops.

## Changing what is sold

1. Open a map with a shop, and select its shopkeeper, or something on a shelf.
2. The Inspector has a section **Shop**, and one for each of the goods, numbered from 0 as the game does.
   On something that stands on a shelf, only that shelf's.

| Row | What |
| --- | --- |
| **Sells** | Goods of any of the game's shops, one of your items, or an item no shop of the game sells |
| **Price** | What it costs here, 1 to 999 rupees |
| **Never sold out** | There are always more of it |
| **Stock** | How many Link can buy before it is sold out. "Not said" is where the game's list gives no number |
| **The shop says** | For what no shop of the game sells: what is read of it on the shelf. Empty, it is the item's name and description |

Each shows the game's until you change it, can be undone, and has an arrow that puts the game's back.
The changes are in `mod/shops/<shop>.json`, which has the same rows when you select it in FileSystem.
A shop with no change left has no file.

- **The change is the shop's**, not the placement's: one of the game's shop is in every map where the game has that shopkeeper, and at both ages where it is the same one.
  A shopkeeper you add has [a shop of its own](#shops-of-your-own).
- **The number of goods stays**: there are as many as shelves in the map.
- **Some shops have a second list** for before a point of the story, such as the Kokiri shop before the Great Deku Tree.
  A button gives that one the same changes.
- **What Link bought before** is in his save by its place on the shelf.
  With a stock you give, goods he bought before can be sold out in an old save.
- **What the story does stays**: goods that come on sale or are sold out with a flag still do, whatever stands there, and the section names the flag.
  Only a price of yours ends what the story takes off the price.
- An item without a price in the game needs one here, or in the item's own settings.
- The 3D view goes on showing the game's goods.

The shop that fills bottles and the one that lends masks cannot be changed, and the Inspector says why.
Neither can a bottle, a sword, a shield or clothes that no shop of the game sells be put on a shelf; those the game does sell can.

## Shops of your own

A shopkeeper you add to a map has a shop of its own, whether you copied it, brought it from another map or placed it from the Game Library.
Its goods, prices and stock are apart from the game's shop, and what Link buys in one is not sold out in the other.

1. Select the shopkeeper you added.
   **Shop** says **Its own**, and which of the game's shops it begins as.
2. Change the goods as above.
   The changes are in `mod/shops/<map>.<shop>.json`.

- **It begins as the game's shop is in your mod.**
  If you changed the game's shop, the shop of your own has those changes too, until you change something in it.
- **Keep the changes here only** is there when the game's shop has changes.
  It leaves them in this shop, and the game's shop is as in the game again.
  It is one step to undo.
- **The game's shop**, chosen in the row **Shop**, makes it the same shop as the game's: the same goods, and sold out together.
  What you changed in your own shop is kept for when you go back.
- **One shop for each map**: two copies of the same shopkeeper in one map are one shop, and another map's is another shop.
- **[An actor of your own](your-own-actors.md) made from a shopkeeper** has a shop too, wherever you place it.
  It begins with what the one you made it from sells.
  Its scene and each one you place have the same section, and the changes are in its `actor.json`.
- Select the shopkeeper, not a shelf: a shelf you added says so.

What stays the game's shop:

- the game's own shopkeepers in the game's own maps;
- the shopkeeper of a [new map](new-maps.md) that you made as a copy of a map with a shop in it;
- one that Longshot cannot copy, such as the mask seller.

What the player notices:

- **The saves move.**
  For the count of what Link bought, the mod adds to what the game saves, so Longshot keeps the saves made with it in a folder of their own: the game starts without the saves made before, and has them again without the mod.
  A mod with chests or pickups that stay taken does that already.
- It needs a Longshot that has `content.patch.flagItem`; with an older one, nothing counts what Link bought there.

[Blocks](blocks-triggers-and-actions.md) that name the game's shopkeeper do not mean the one with a shop of its own, and the export says so.
Name an actor of your own there.

## In the mod

The shops are lines in Forge's content module (`src/forge-content.ts`), with the permissions `content.add` and `content.patch`:

- a `patch` of the shop's list, with only what is different;
- for one of your items, or one no shop sells, goods of its own that show it, cost its price and give it;
- a `change` of each shelf in the maps, so that the new goods stand there.
  A shelf you took out of a map is passed over.

A shop of your own is an `actor` made from the game's shopkeeper, with only what is different of its list, and the placements name it.
A `patch` of the game's list of flags gives it a count for each shelf (permission `save.flags`).
Its name is made of the map and the shopkeeper, so it is the same at every export, and the count in a save stays its own.

Two mods that change the same place of one shop do not go together: the game has one of the two changes.

## Files and code

```json
{
  "goods": {
    "5": { "price": 15, "stock": 3 },
    "7": { "item": ":StarDisc", "stock": -1, "text": "It comes back when thrown." }
  }
}
```

A stock of -1 is never sold out.

A shop of a map has the same file, `<map>.<shop>.json`; without `goods` in it, it has those of the game's shop.
`"shared": true` in it makes it the game's shop.
An own actor's goods are the key `goods` in its `actor.json`.

Code: `Forge.Project/Shops.cs` (the file), `ShopFacts.cs` (the game's lists and shelves), `OwnShops.cs` (who has a shop of its own), `ShopExport.cs`; add-on `ShopInspector.cs`.
Tests: `OwnItemExportTests.cs`, `OwnShopTests.cs` and, with Godot, `OwnItemEditorTests.cs`.
The game's side: [Items and shops](../formats/items-and-shops.md).
