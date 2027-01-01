# Items and shops

Read from the game's files (2026-12-26).
What was seen in the game says so.

## Items

**What makes an actor an item of Link's** is a row in `RSDB/PouchActorInfo`, with `PouchTabCategory`, `BuyingPrice`, `SellingPrice` and more, and a place in a list of the bag's page: `ItemArray` (what he uses) or `CollectArray` (what he only has), each a square with one or more `Actor`.
An item in no square is in the save but not shown.
`Item_Boomerang`'s row has no prices.

**Which item a square shows** (read from the code of nightly-1947's game, 2026-12-27) is the first `Actor` that Link has and that his age may use, `IsUsableAdult` or `IsUsableChild`; one that is not written is off.
With none it is the first, which is then not shown as he has not got it.
The + menu's pages and Quick Select Items ask the same function, for `CollectArray` too.

- A square with `IsChangeActorEquipState` is another matter: in `ItemArray` those of the normal, fire, ice and light arrow.
  There the game takes the first or the second `Actor` by what is on the bow's button, and never looks at a third, so what a mod adds to it is not shown at any age.
- Quick Select Items leaves out what `AssignableItem` says is the bow or an arrow (`Bow`, `FireArrow`, `IceArrow`, `LightArrow`) unless Link has the game's own one of that value.
  A copy of an arrow has the same value, so in a square of its own it is not shown before he has the game's.

A copy of the light arrow that young Link bought was not in the arrow's square, and was in Din's Fire's with its own icon, name and description (both seen 2026-12-27).
The rest is read from the code only.

**A page of a mod's own** is a script's (`createPausePage` of `longshot/ui`), so nothing above decides what it shows.
What the game lets Link hold is still asked of the game: `nativeItemEligible` of `longshot/items` goes by the rules of Quick Select Items, and `selectNativeItem` puts it in his hand, in play only.
Both read from Longshot's source (nightly-1947) and tried in its test game.

**The model at the right of the page** is the one `PouchActorShort` of the entry names, such as `Pouch_DinFire`.
Longshot's `slot` copies the entry of the item whose square it is, so the model is that item's.
With `slot: { id }` it copies the one of the item yours is made from.

**What it gives** is `PouchActor` in its `PouchContent` component.
Only some items name themselves there, the boomerang among them: a copy that keeps it gives the game's item.
What is counted names its bag there too, `SmallBagActor`, and the bag's row says how many fit, `AfterExpansionMaxNum`.

**What a button does** is found by the `AssignableItem` of the item's row, such as `Bomb`, and not by the item: the game takes out its own item of that value.
`PouchStockable` says that Link has a number of it, and for one in `ItemArray` that using it takes one away.
That number is the game's own item's too, so a copy with the same value shows in Quick Select Items but cannot be used: with no Bombs of the game's, Link takes out a copy of `Item_Bomb` and puts it away at once (seen 2026-12-27).
A copy of `Item_Boomerang`, which has no number, works.

### What the game shows as Link gets it

The pickup window over Link, which Longshot asks for with `show: true`, is only for what is counted.
It takes the row of the item in `RSDB/PouchActorInfo`, or, where that has a `BundleActor`, the row of the actor it names, and shows nothing unless `PouchStockable` is true.
It shows nothing either where `PouchSpecialDeal` is `SmallKey`, `HeartContainer`, `HeartPiece` or `TokenGold`: the game counts those in ways of its own.
Of the 395 rows of the game, 71 are shown: rupees, ammunition and its bundles, magic beans, and the seeds of the Business Scrubs.
A dungeon's item has the row of its first three words, `Item_Dungeon_SmallKey` for `Item_Dungeon_SmallKey_FireTemple`.
To set `PouchStockable` on a sword is no way to have it shown: it says that Link can have several of it.

**Its texts** are in `ActorMsg/PouchContent.msbt`: `<name>_Name`, `_Caption`, `_GetMessage` and `_GetCaption`.
The name is the `ActorName` of its row in `RSDB/ActorInfo`, which is not always the actor: goods and chests' contents have that of what is in them.
Longshot's notes say that the box around a thing Link gets waits for ever for a text no file has, so an item of a mod always has all four.

**Icons** are 341 x 341.

**In the save** an item is kept by its name, in lists made as the game starts.
A mod's item needs a place in them, which Longshot adds (`content.patch.flagItem`).

### The card that explains it

At the lower left the game can show a card with an item's name, a line on what it does, and its button.
The cards are a list, `Game/UI/ActionGuideTutorialSetTable/ActionGuideTable` in the boot pack, with their buttons, and their words are in `LayoutMsg/ActionGuide_00.msbt` as `Guide_Boomerang_00` and `Msg_Boomerang`.
The game shows them in two places.

- **As something comes to the button.**
  The game takes the value the button has for it, `AssignableItem` of its row in `RSDB/PouchActorInfo`, and asks for the card of the same name, once in a save.
  It does so at the moment it changes the button: as Link chooses the item, and also as he gets it, while the chest's event still runs.
  The card itself comes once he can move again.
  Where the button has that value already, nothing changes and nothing is asked, as with the boomerang while a disc made from it is on the button.
  As the item page of the + menu closes, it asks again for what is on the button.
  22 of the values have one: `AlarmCucco`, `Bomb`, `Bombchu`, `Boomerang`, `Bow`, `DekuNut`, `DekuStick`, `DinFire`, `FaroreWind`, `FireArrow`, `FishingRod`, `Hammer`, `Hookshot`, `IceArrow`, `LightArrow`, `Longshot`, `MagicBean`, `NayruLove`, `ScrubBusinessSeed`, `SheikahWarp`, `SlingShot` and `ZeldaLetter`.
  All bottles have the card `Bottle`.
  Nothing of the item's own file is asked, so a copy has the card of the one it is made from, with that one's name (seen in the game 2026-12-31, also with the switch below off).
- **As Link gets it**, from the event `ActionGuide`.
  Whether it does is `IsOpenActionGuide` in the item's `PouchContentParam`, with a card named by `ActionGuideType` there, a hash of its name, which the row in `RSDB/PouchActorInfo` has in plain letters.
  That event has only the cards of the + menu and its shortcuts, not that of the boomerang.

Which cards were shown is in the save: `ActionGuide_IsEnd.<card>`, a plain switch of `GameData/GameDataList`, which a mod can write in play (`flags.set`).
Forge turns `IsOpenActionGuide` off in a copy and in the pickup that gives it, and adds a script that sets the switch of the button's card until Link has the game's own item.
It does so from the start of a save, since no mod can write the switch while an event runs: set once the mod's item had come out of a chest, it was too late, and the card came all the same (seen in the game 2026-12-31).
Once he has the game's own, the script turns the switch back, and the game explains that one the next time it asks.
The + menu's list of what the game explained has none of these cards, so a switch set early does not show there.
Seen in the game 2026-12-31 (nightly-2083, a new save file): a disc made from the boomerang came without a card, from a window of the mod's and out of a chest, and the boomerang's own card came as soon as the + menu had been opened and closed.
(How the game does all this was read in its program and its events; that choosing the item for the button asks as well is known from there alone.)

### A number of its own

A copy counts by itself with `FixedMaxNum` in its row and in its own `PouchContent`, where `EnableStock` is true, `GetType` is the hash of `Small`, and `MaxNumGameData` and `SmallBagActor` are empty (seen 2026-12-30, nightly-2083).
With the game's `MaxNumGameData` the bag takes none until Link has the bag that it names.
Longshot reads ZR for such an item once a script calls `items.registerUsable`, and shows the number `items.setUsableCount` gives, which it forgets at a load.

A pickup made as an `item()` gives the copy when its `ActorInfo` row names it in `ActorName`; without that row the game's own bomb went into the bag (seen 2026-12-30).
One that gives several says `BundleActor` and `BundleActorNum` in both places and `IsBundle` in its `PouchContent`, as the game's bundle of three arrows does (seen 2026-12-30: one on the ground gave three).

### What Link lifts

What has `LiftableRef` in its actor file can be lifted.
Its `LiftableParam` has, as murmur3_32 hashes of the words with seed 0:

- `LiftGrade`: `None` (anyone), `Low` (Goron Bracelet; the game's bomb), `Middle` (Silver Gauntlets), `High` (Golden Gauntlets).
- `PutThrowPossibility`: `PutAndThrow` or `ThrowOnly`.
  A pot, a rock and grass have the second.
- `LiftableType`: `Bomb`, `Tsubo`, `Stone` and more, which says how Link holds it.

A mod changes the grade of a thing of its own with `components: { Liftable: { LiftGrade } }` (seen 2026-12-30).
A script has Link lift one by making it 0.5 m before him and pressing A.
A bomb is lit as he lifts it.
While an item of a mod's is chosen Longshot keeps ZL and ZR from the game, so what he holds can be set down with A but not thrown; once another is chosen it can be (seen 2026-12-30).
A Deku Nut bursts only when the game itself has Link throw it (read from the files and Longshot's calls: none throws one).

## Shops

**The shopkeeper** has a component `ShopRef`, a file in `Component/ShopParam/`.
Its `GoodsList` has an entry for each shelf:

| Key | What |
| --- | --- |
| `Actor` | The goods, a `Shop_*` actor |
| `StockNum` | How many there are; -1 is never sold out. Not in every entry |
| `PriceOffset` | Rupees added to the goods' own price. Not in every entry |
| `ConditionalPriceOffsetList` | The same while a flag is on, for a price the story changes |
| `Release` | The flags that put it on sale (`ReleaseGameData`) and take it off (`SoldOutGameData`), each with whether it is looked at |
| `IsDefaultFocus` | Where the shop begins |

A list whose `$parent` is another shop's says all of its entries again.
`IsBottleShop` is a shop that fills bottles from a list of its own.
The mask shop lends its goods, which the story counts.

**Two shopkeepers can be one shop**, as the Kokiri one for both ages (`Npc_Kokiri_001_Shop_Child`), and one can have two: `Npc_Kokiri_001_Shop_Child_ShortStock` stands there until the flag `Meet_DekuTree_IsAfter_Step02_Exp`.

**The goods** are actors with the look of what they sell.
Their price is `BuyingPrice` in the file their `GameParameterTable` names as `PriceParam`, and in their row of `RSDB/PouchActorInfo`.
What they give is `PouchActor` of their `PouchContent`, and their `ActorName` in `RSDB/ActorInfo` is what they give: with a name of their own, the shop took the rupees and gave nothing (the first run of 2026-12-25).
The shop asks for the text `<ActorName>_ShopCaption`, which only things a shop of the game sells have.

**The shelves** are placements in the map's `_Static` file, each with the goods as its actor and its number in `Dynamic.ShopItemIndex` (none is 0).
The shopkeeper's placement names them by `Links` called `ForSale`, eight for each.
What stands on the shelf is that placement's actor, and what is bought is the list's: a change of the goods changes both.

**What Link has already** the shop does not sell him again when it is a thing he does not count: it says that he has no room for it (a mod's copy of `Item_Boomerang`, seen 2026-12-27).

**In the save**, `Shop_SoldNum.<shopkeeper>.<number>` counts what was bought of each shelf.
The shopkeeper there is the actor, not the list of goods: the Kokiri one for a child and for an adult have one list and a count each.
Every placement of that actor, in any map, has the same count (a copy of the Kokiri shop in a new map, seen 2026-12-27).
In `GameDataList` the struct `Shop_SoldNum` has a member for each of 13 shopkeepers, named as the actor, whose value is a struct of its own, `Shop_SoldNum.<shopkeeper>`.
That one has eight members, `0` to `7`, each an `Int` (`ResetTypeValue` 2, `SaveFileIndex` 0).
So a shopkeeper of a name of its own has no count unless a mod adds one.
Longshot's flag op `item` does: with the game's shopkeeper as `from`, `Shop_SoldNum` gets a member of the new name with eight counters like the game's (tried on the game's own file, outside the game, for all 13).
The game then counts for that shopkeeper, apart from the one it is made from (a copy of the Kokiri one, seen 2026-12-27; not looked at after a load).
The count stays when the goods are others, so with a stock, what is put in the place of something Link bought can be sold out from the start.
That it is compared with `StockNum` is how the numbers read, and was not looked for in the game's code.
