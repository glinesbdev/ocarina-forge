# Actor gameplay parameters

Read from every actor pack of the `modding-with-editor` dump on 2026-12-03 (8,373 packs; `ActorFacter` in `Forge.Project/ActorFacts.cs` reads them).
An actor's `Actor/<actor>.engine__actor__ActorParam.bgyml` names its components under `Components` (references such as `Work/Component/LifeParam/X.game__component__LifeParam.gyml`, read as the pack's `.bgyml`), with `$parent` chains of ActorParam and component files whose values the child's override.
There is no category field: actors are told apart by their name (`Enemy_`, `Npc_`, `Obj_`, `Animal_`...; bosses are `Enemy_DungeonBoss_*` and `Enemy_MiddleBoss_*`) or by `DefaultAffiliation` of `RSDB/GameActorInfo` (Enemy 158, Friendly 351, Neutral 41, DomesticAnimal 19, Player 6).

| What | Where | Field |
|---|---|---|
| Life | `LifeRef` → `Component/LifeParam/...` | `InitInvincibilityType` (a Murmur3 hash: 438106750 and 3123364675 start the actor invincible, names not known; 3069107721 is `None`), `LifeParameters` and `DamageParameters` references |
| Most life | `Life/LifeParameters/<x>.game__life__LifeParameters.bgyml` | `MaxLife` (Octorok 1, Stalfos 18, Gohma 21, Ganondorf 70) |
| Damage taken | `Life/DamageParameters/...` | `ExternalDamageParameters.DamageRates`: a hash-keyed map of float rates, 19 keys; 18 named (SmallWeapon, LargeWeapon, ThrustWeapon, Arrow, Bomb, Boomerang, Hookshot, Hammer, Fire, Beam, Shockwave, Shield, Body, Bottle, and, matched on 2026-12-24 from Longshot's `DamageType` names, SlingshotBullet, Spike, Impulse, Durability); `0xc6ad0ab5` is not known. A Stalfos takes 0 from the boomerang and hookshot; a pot 100 from a bomb |
| Attack | `GameParameterTableRef` → `Components.gamebalance_AttackParam` → `GameBalance/AttackParam/...` | `BaseAttackPower` (Octorok 1, Stalfos 2, Ganon 16), `AttackParams[]` |
| Sight and hearing | `PerceptionReceiverRef` → `Component/PerceptionReceiverParam/...` | `SightParam.DiscoverHorizontalRange` / `AlertHorizontalRange` (Stalfos 50 / 40), `HearingParam.Range` (30) |
| Drops | `DropRef` → `Component/DropParam/...` → `Drop/DropTable/*` → `Drop/DropSubTable/*` | `DropActorName`, `DropProbability`, `DropCreateCount`, `Type` (995674644 for `Obj_Rupee_*`, 126134492 for other actors) (not offered by Blocks yet) |

**Who has life.**
311 of the 379 `Npc_` actors have a life component, but 310 start invincible (295 share `NpcCommon`, which is kept in `Pack/ResidentCommon.pack.zs`, not in their packs) and name no `LifeParameters`: they cannot be hurt.
The exception is `Npc_Hylia_ImperialSoldier_Bomb` (the bomb's life, `MaxLife` 1).
Of the 341 `Enemy_` actors, 139 have one, 133 a `MaxLife`, 8 start invincible (the Deku Scrubs, Bongo Bongo's hands, Morpha's tentacle) and 127 take damage; the rest are helpers (`_Dictionary`, `_Attention`, effects).
165 of 997 `Obj_` actors have one (pots, crates, cracked walls).
`RSDB/GameActorInfo` (8,363 rows by actor name) holds `MaxLife` for 697 rows, equal to the `LifeParameters` value for every one, and 100 for the invincible characters.

**Shared files.**
The same file is copied into every pack that uses it, byte for byte (`LifeParameters` 110 distinct files in 282 packs, `DamageParameters` 119 in 344, `DropTable` 102 in 1,063): a Longshot patch or pack-member file names it by its path in the pack, so a change reaches all of those actors (`CharacterExport.Carriers` finds them).

## Copies of an actor

Found on 2026-12-26 while making [actors of the author's own](../features/your-own-actors.md) with Longshot's `actor()`.
All 1,769 `Enemy_`, `Npc_`, `Animal_` and `Obj_` actors were declared as copies with every setting their files allow except looks and pictures.
Longshot's content code (nightly-1947) applied them to the game's files without a refusal, and the packs it wrote were read back.
None has been seen in the game.

- **Paths a file does not say itself.**
  Longshot adds a value or a reference that only the file's `$parent` has to the copy (`"LifeParameters/MaxLife"` of `Enemy_Guay`, whose file has no `LifeParameters`), as its content page says.
  It refuses a path into a list or a group that only the parent has: `DropTableResourceList/0/SubTableList/0/Items/0/DropActorName` of `Enemy_Moblin_Club`, `Enemy_Gibdo` and `Enemy_Dekubaba_Withered`.
  Two ways round that were tried, and both are written as asked.
  - A path **through the parent's name**, as through any reference: `DropTableResourceList/0/$parent/SubTableList/0/Items/0/DropActorName` of `Enemy_Gibdo`.
    The parent's file is copied and changed, and the copy names it as its parent.
    Values keep the game's types, and Forge uses this one.
    Longshot's page does not mention it.
  - The **whole list** as the value of its path.
    Its whole numbers are then signed ones where the game's (`Type`, `DropCreateCount`) are unsigned, and whether the game reads them was not tried.
  - The parent has to be in the actor's own pack, and a path goes through four files at most.
  - The code for this is the same in v4.3.0.
- **Health** is in `MaxLife` of the LifeParameters and of the `GameActorInfo` row, which agree for every actor.
  Which one the game reads is not known, so a copy gets both.
- **Attack power** is in a file the GameParameterTable names with a reference.
  Longshot gives a copied file the copy's name only when the table is the copy's own, so it takes two copies: the first gets the table and the changed file, and the second is a copy of the first.
  From nightly-1992 on, Longshot's `gameParams` (`{ gamebalance_AttackParam: { set: { BaseAttackPower: 16 } } }`) gives a copy its own entry of the table and would replace the first copy.
  Forge does not use it, as neither v4.3.0 nor nightly-1947 has it, and it was only read, not tried.
- **Drops** are a list of tables with lists of items; the first table is the usual one.
  Others are for enemies defeated by light or ice.
  Some have no items of their own (`Enemy_Amos_AlwaysRespawn`, the Gerudo thieves).
- **Names.**
  A character's name is `<actor>_Name` in the characters' texts, an enemy's in `ActorMsg/Enemy.msbt`.
  The `ActorName` of the `ActorInfo` row says whose name it is, and a variant names the enemy it is a variant of.
- **Passing through the ground.**
  Many characters who only stand have a body whose move state is `Free`, in a physics file named `..._ThroughGround`, so a copy somewhere else falls.
  The packs of the Kokiri, Hylians, Gorons, Zoras, `Npc_Kaepora`, King Zora, the guide Poe and `Npc_DekuTreeChild` also hold a standing one.
  Those of `Npc_Kakashi_DefaultActor`, `Npc_Bonooru`, `Npc_Pierre` and `Npc_Pierre_CallOcarina` do not.
- **Conversations.**
  A character's schedule file has an `OnPlayerTalk` entry in each of its schedules.
  `Npc_Goron_005_Child`, `Npc_Goron_007_Child`, `Npc_Hylia_Soldier_003` and `Npc_Gerudo_008` have none that can be changed.
  The files of the first three, and the parent of the last one's, are neither in their packs nor by themselves in the RomFS, where Longshot looks for them.
  Some objects and animals have one: gossip stones, tombstones, cows and the blue frog.

### What comes back after a defeat

No parameter of a placement says whether an enemy comes back.
The actor's kind does, through a component that names one of these settings:

| Setting (`ActorGameDataSetting`) | Actors |
|---|---|
| `AlwaysRespawn` | 668 |
| `NoRespawn` | 116 |
| `BancResetNoItemWarp` | 112 (most enemies) |
| `BancReset` | 58 |
| `SupplyObject` | 26 |
| `Fairy` | not counted |

Those files are in no actor pack and nowhere in the RomFS, so what each does is known only by its name.
`IsRespawn` of the `GameActorInfo` row is true for all of them but the `AlwaysRespawn` ones.
The game's placements use flags instead (`Presence`), as a mod can: a condition on a flag that a script or a block turns on when the enemy is defeated.
Longshot also has `actors.despawn` with `respawn` and counts defeats in `DefeatedEnemyNum.<enemy>`; neither was tried.

## A model's colour variation

Several characters share one model and differ only by a **colour variation**: a material animation (`.fmab`) drawn at a frame.
`Npc_Kokiri_007_Child` and `Npc_Kokiri_008_Child` both use `Npc_Kokiri_MC_003` (the same ModelInfo project and FMDB) and look different because of the frame (read from the v3.2.0 dump, 2026-12-20).
The variation is kept in three places, which agree for each actor:

- the **ModelInfo component**: `ModelVariationAnims: [{ Fmab: "Work/Model/CmnTex/.../CmnTex_Chara_Npc_Kokiri_MC_003_Color.fmab", Frame: 1 }]` (007), `Frame: 0` (008);
- the **RSDB/ActorInfo row**: `ModelVariationFmabName: CmnTex_Chara_Npc_Kokiri_MC_003_Color`, and `ModelVariationFmabFrame: 1` on 007 (008's row has no `ModelVariationFmabFrame`: frame 0 is left out);
- the **RSDB/GameActorInfo row**: `ModelVariationAnims: [{ Fmab, Frame, IsPlay: true }]`, as the component.

Which one the game reads has not been seen.
Longshot's `modelOf` sets only the model's project and FMDB, so an actor given another character's model keeps its own variation: a game run (2026-12-19) gave 008 007's model and nothing changed.
Forge's Look section carries the chosen character's variation into the component and the rows (`ActorLooks.Variation`), only at paths the actor's own files have, since Longshot sets a row's fields only where the row has them.
Longshot's own test vectors set `ModelVariationAnims/0/Frame` in ModelInfo and `ModelVariationFmabFrame` in ActorInfo on an item.

## Link's figures

Seven actors are Link, and a change of how he looks has to be made for each:

| Model | Actors with it |
| --- | --- |
| `Player_Child` | `Player_Child`, and `PouchPlayer_Child` in the + menu |
| `Player_Child_Op` | `Dm_Player_Child_Op`, in the opening |
| `Dm_Obj_ChildHat_A_01` | `Dm_Obj_ChildHat_A_01`, his cap in the opening |
| `Player_Adult` | `Player_Adult`, `PouchPlayer_Adult` in the + menu, and `Player_Base` |

`Player_Event` has no model.
The cloth is `Angin_Tile_A_Alb` in all of them but the cap of the opening, and `Angin_Tile_A_Dark_Alb`, his shorts, in the two models of the child.
Those reach from 0.42 m to 0.6 m above the ground, and the hem of his tunic to 0.38 m, so they are seen from below only.
That cap has only the darker one, so in the opening it takes the colour of the shorts (seen 2027-01-01).
A mod's picture for the first on both figures of each age changed the tunic and the cap, in play and in the + menu (seen 2026-12-31, nightly-2083).
The same cloth is on others who are not Link: Mido, Saria, his bed, the ocarina's holder and Dark Link.

**Only one model has all the bones** that the grown-up's clips move: `Player_Adult_Dark`, which is `Enemy_MiddleBoss_DarkLink`.
None has all of the child's: the nearest, `Player_Child_Op`, lacks 18.
`Player_Adult_Dark` names Link's own pictures, and is dark by its materials.
