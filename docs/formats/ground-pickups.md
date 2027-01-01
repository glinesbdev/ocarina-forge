# Ground pickups

**What a dropper drops is spawned as it is.**
`Drop__DropActor` names an actor, and a pot, rock, plant or enemy spawns that actor where it breaks or dies.
The game's droppers only drop pickups (`Obj_Rupee_*`, `Obj_Heart`, `Obj_MagicJar_Small`, `Obj_Fairy`, `Obj_DekuSeed`, ...).
Only chests (`Obj_TBox_*`) hold `Item_*` and `TBox_*` values, and they hand them over in their get scene.
Dropped by an enemy, `Item_Range_Bow` lies on the ground and cannot be picked up; so does `TBox_Rupee_Red` dropped by a Skulltula, while `Obj_Rupee_Red` from the same Skulltula is picked up (owner's runs, 2026-12-17).
An `Item_` actor is a pouch actor (`$parent` `Item_EventObject_Base`, dummy physics) with no pickup behaviour.

**A pickup names what it gives in its pack.**
Ground pickups are children of `Obj_Item_Base`.
Each names the item it gives in its `PouchContentParam.PouchActor`, or gives itself when it has none (rupees, hearts, `Obj_Heart_Piece`).
No component reads the item from a placement's `Dynamic`.
`Obj_Arrow_Fire` gives `Item_Arrow_Fire` with the game's "Link holds it up" scene, and differs from `Obj_Item_Base` only in five components: `ActorNameRef`, `ModelInfoRef`, `GameParameterTableRef` (all three `Item_Arrow_Fire`'s), `PouchContentRef` (`$parent` the item's own param, with `PouchActor` and `PickedUpEmitXlinkKey` `Item_PickedUp_Arrow_Fire`), and its physics.
It has no behaviour of its own and no placement parameters.
`Obj_ScrubBusinessSeed` is a pickup with no `GameParameterTableRef`.

**The game's own pickup of a chest's value** is named as the value without its first part, where the dump has it: `Obj_Rupee_Blue` / `_Green` / `_Red` / `_Purple` / `_Gold`, `Obj_ArrowBundle_Medium` / `_Large`, `Obj_Shield_Deku` / `_Hylian`, `Obj_MagicJar_Large` (for `Tbox_MagicJar_Large`), `Obj_Dungeon_SmallKey` and `Obj_ScrubBusinessSeed`.
The other chest values of the game have none: `Item_Arrow_Ice`, `Item_BombBag_Small`, `Item_BombBundle_Small`, `Item_BombchuBundle_Small`, `Item_Boomerang`, `Item_DekuStickBundle_Small`, `Item_Dungeon_BossKey` / `_Compass` / `_Map`, `Item_Gauntlet_Gold` / `_Silver`, `Item_GlassTruth`, `Item_Hammer`, `Item_HeavyBoot`, `Item_HoverBoot`, `Item_Hookshot`, `Item_Longshot`, `Item_Range_Bow`, `Item_Range_SlingShot`, `Item_Shield_Mirror`, `Item_Sword_Kokiri` and `TBox_DekuNutBundle`.
Each has a `ModelInfoRef` and an `ActorNameRef`; `Item_Dungeon_*` and `TBox_DekuNutBundle` have no `GameParameterTableRef`.

**Forge's export** (`GroundPickups`): a non-chest placement (`DropContents.IsChest` false) whose `Drop__DropActor` is an `Item_` or `TBox_` value drops the game's own pickup above, or else a copy that Forge's content module declares with Longshot's `actor()`.
The copy is made from `Obj_Arrow_Fire`, with `PouchActor` set to the item, the item's model (`modelOf`), and its `GameParameterTableRef` when it has one (else removed), copied (`add`) from an actor whose pack holds the table's file: the item's own, else the actor the file is named for.
Longshot copies an `add` only out of the donor's pack (or finds it in the new pack already), and makes no pack at all for a file in neither ("is not in the pack it is copied from").
No actor's pack holds an `ActorSystem/ActorName/*` file, not even `Obj_Arrow_Fire`'s (the bow's `ActorNameRef` names `Weapon_Range_Bow`'s), so the copy keeps the fire arrow's `ActorNameRef`: the first in-game run added the bow's, and Longshot made no pack for it, so the enemy dropped nothing (2026-12-17).
Of the dump's 22 copies, 15 take a table; each table is in its donor's pack.
Each copy also takes the item's `AnimationRef` (every copied item has one in its own pack: `Item_Common_Animation` and its model's own).
Longshot holds a copy's model to the bones its animations move: the fire arrow's move `Effect_0`, a bone of its own model that the bow's and 15 other items' models lack, so the second in-game run left the bow's copy out ("its model is not Obj_Arrow_Fire's skeleton", 2026-12-17).
With each item's own animations, a check of every copy's model against its animation files' bones, as Longshot counts them, finds none missing.

**What a pickup gives.**
The game's pickups give the actor the pouch keeps, which is not always the item a chest holds: `Obj_Shield_Deku` gives `Weapon_Shield_Deku`, `Obj_Armor_Goron` gives `Armor_Adult_Goron`.
That actor is the item's `ActorName` in `RSDB/ActorInfo` (`Item_Range_Bow`'s is `Weapon_Range_Bow`, the name the save's inventory uses), and each pickup's own `ActorInfo` row names it too.
A copy's rows are the fire arrow's, so in the third in-game run the bow's copy played the get scene with the Fire Arrow's text and put nothing in the pouch (2026-12-17).
The copy now gives that actor (`PouchActor`) and sets its `ActorInfo` `ActorName` to it (`rows`).
9 of the 22 copied items differ from it: the bow, slingshot, Kokiri Sword, Mirror Shield, both boots, both gauntlets and the Lens of Truth.
Still unlike the game's pickups: an `actor()` copy gets no `PouchActorInfo` row (only `item()` copies do, and an `item()` copy of the fire arrow would keep its row's `ExpansionAvility: MPMaxUP` and `MPMax`, which `pouch` can set but not remove).
That run gave the Fairy Bow's text but nothing: the Insert menu's `inv_bow` stayed 0.
So a copy is now an `item()` (as Longshot's own working pickup, `seven-rupee`'s, is), with a `pouch` row of the given actor's values and each key only the fire arrow's row has set to what a row without it means: `ExpansionAvility: "None"`, `MPMax: 0`, `IsNotOpenStockNumDisplay: false` (and `Empty` for `AssignableItem`, `""` for an actor path).
`None` for `ExpansionAvility` is a guess: no row of the game spells it.
In the fifth in-game run (2026-12-17) a Skulltula dropped the bow's copy and it gave the Fairy Bow: its get scene, then the Insert menu's `inv_bow` 1, with `inv_magic_meter` and `inv_fire_arrow` unchanged; the slingshot's copy worked the same.
Left the map and come back, the enemy dropped the bow again, and that pickup played no get scene (a drop is not remembered as taken).

**One that lies in a map from the start** and gives an own item is the same copy, placed by the map's file: `PouchActor` and the `ActorInfo` `ActorName` are the own item, and what it is made from is the fire arrow's pickup.
Its placement keeps it taken, not the switch below ([when Link uses your item](../features/items-link-uses.md#on-the-ground-in-a-map)).
Not seen in the game yet.

**Kept taken.**
A drop has no placement, so no `bool64` flag of the game's can remember it, and Forge's [switches for new placements](flags.md#what-a-placement-remembers) cannot do this either.
The export adds a script, `src/forge-pickups.ts`: when Link picks up a copy (`granted` of `longshot/items`, reason `pickedUp`, which names the copy itself, `Obj_<word>_ItemRangeSlingShot`, as an `item()` has its own pouch row; or what it gives), it sets that copy's switch (`pickup.<id>`, a `switch` in mod.toml's `saveFlags`, kept with the save by `save.flags` of `longshot/storage`), and a copy that appears while its switch is set is taken away (`despawn`, on `spawned` filtered by its file).
It logs `pickups: <item> picked up: ...` and `pickups: <copy> taken away: picked up before`.
The script is the mod's entry when the project has no script of its own; else the mod's copy of `src/main.ts` imports it.
It asks for `actors.read`, `actors.remove` (high), `actors.write`, `items.read` and `storage`.
A rule in Blocks that waits for [an item of your own](../features/your-own-items.md) hears it all the same: its code knows the names of the copies on the ground, in a shop and [held up by Link](items-and-shops.md#what-link-wears), and takes each as the item it gives.
The switch is one per copy, so any dropper of the same item stops dropping it once one is picked up; an item given another way (a chest, `reason` `event`) sets nothing.
Longshot nightly-1542's fake game ran it: the switch set on a pickup, the next drop's `despawn` answered true, a pickup given by an event set nothing (the fake game does not take its own actors away, so the drop's going is not seen there).
The first in-game run set nothing: the script matched only what a copy gives, and the game named the copy (2026-12-17).
The second set the switch and asked for the next drop on its first frame: the despawn was answered true and the game kept the drop, which Link picked up again.
The script now asks again every 0.2 s (`every` of `longshot/time`, which needs no permission; `update.on` needs `state.read`) until `removed` tells it gone.
The third run: the game deleted the drop after 6 asks, about a second (it seems to take no delete while the drop is thrown out), and nothing was given again; the drop showed for that second, so it is now also hidden the first time the script sees it (`setVisible`, which needs `actors.write`).
The game's chest also gives the bow's smallest quiver with it (Longshot's `WEAPON_AMMO`), which a pickup does not.
Its game name is `Obj_<word>_<id>`: the word is `M` and the FNV-1a 32 of the mod's id in 8 lower-case hex digits, and the id is the value without underscores (`ItemRangeBow`), cut to 16 characters plus 8 hex digits of its hash past Longshot's 24.
Longshot nightly-1542's `mod test` accepted these declarations and named a copy for the mod `local/pickup-check` `Obj_M294364e0_ItemRangeBow` (2026-12-17).
Not run in the game yet.
What to watch for:

- The copy keeps the fire arrow's `PouchContentParam` keys other than `PouchActor` (category, get offset, the `Item_PickedUp_Arrow_Fire` effect), and its physics, sized for an arrow.
- The pickup is picked up with the A button (`PickUpItem`), as the fire arrow is.
- A drop has no placement of its own, so nothing remembers it was taken: an enemy that comes back drops it again.
  A pickup *placed* in a map needs a `bool64` saved row for its placement hash, as the game's heart pieces have (`Bool64bitKey`, `ResetTypeValue` 24); the export adds one for each ([What a placement remembers](flags.md#what-a-placement-remembers)).
- `Obj_Dungeon_SmallKey` counts only in a map with a dungeon (`DungeonParam`).
