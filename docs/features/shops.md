# The game's shops

What a shopkeeper of the game sells, what it costs and how many there are, changed in the Inspector.

**What was seen in the game** (2026-12-25 to 2026-12-27, Longshot nightly-1947), in the Kokiri shop: [items of your own](your-own-items.md) on a shelf, with a price and a stock that sells out and stays so after a load, words of your own at a sale, and another price for the game's Deku Shield.
So is a copy of that shop, with its shopkeeper and goods, in a new map of one's own (2026-12-27).
Link cannot buy an item of yours that he has and does not count, such as one made from the boomerang: the shop says that he has no room for it.
**Preview:** the rest is not seen in the game yet: other goods of the game's on a shelf, an item no shop of the game sells, and any other of the game's shops.

## Changing one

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

- **The change is the shop's**, not the placement's: it is in every map, and at both ages where the shopkeeper is the same.
- **A copy of the shopkeeper in another map is the same shop**: it has the same goods, and what Link buys at one is sold out at the other too (seen 2026-12-27).
  Forge has no way yet to make it a shop of its own.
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

A shopkeeper you copied to another map has the same goods: what is linked to him as his shelves shows the new ones too.

## In the mod

The shops are lines in Forge's content module (`src/forge-content.ts`), with the permissions `content.add` and `content.patch`:

- a `patch` of the shop's list, with only what is different;
- for one of your items, or one no shop sells, goods of its own that show it, cost its price and give it;
- a `change` of each shelf in the maps, so that the new goods stand there.
  A shelf you took out of a map is passed over.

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

Code: `Forge.Project/Shops.cs` (the file), `ShopFacts.cs` (the game's lists and shelves), `ShopExport.cs`; add-on `ShopInspector.cs`.
Tests: `OwnItemExportTests.cs` and, with Godot, `OwnItemEditorTests.cs`.
The game's side: [Items and shops](../formats/items-and-shops.md).
