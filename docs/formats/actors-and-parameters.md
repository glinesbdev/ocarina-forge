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
| Drops | `DropRef` → `Component/DropParam/...` → `Drop/DropTable/*` → `Drop/DropSubTable/*` | `DropActorName`, `DropProbability`, `DropCreateCount` (not offered by Blocks yet) |

**Who has life.**
311 of the 379 `Npc_` actors have a life component, but 310 start invincible (295 share `NpcCommon`, which is kept in `Pack/ResidentCommon.pack.zs`, not in their packs) and name no `LifeParameters`: they cannot be hurt.
The exception is `Npc_Hylia_ImperialSoldier_Bomb` (the bomb's life, `MaxLife` 1).
Of the 341 `Enemy_` actors, 139 have one, 133 a `MaxLife`, 8 start invincible (the Deku Scrubs, Bongo Bongo's hands, Morpha's tentacle) and 127 take damage; the rest are helpers (`_Dictionary`, `_Attention`, effects).
165 of 997 `Obj_` actors have one (pots, crates, cracked walls).
`RSDB/GameActorInfo` (8,363 rows by actor name) holds `MaxLife` for 697 rows, equal to the `LifeParameters` value for every one, and 100 for the invincible characters.

**Shared files.**
The same file is copied into every pack that uses it, byte for byte (`LifeParameters` 110 distinct files in 282 packs, `DamageParameters` 119 in 344, `DropTable` 102 in 1,063): a Longshot patch or pack-member file names it by its path in the pack, so a change reaches all of those actors (`CharacterExport.Carriers` finds them).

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
