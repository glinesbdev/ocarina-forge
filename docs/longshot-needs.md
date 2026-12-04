# What Forge needs from Longshot

Forge builds only on what Longshot's mod API can do, and offers an option only as far as a game run has shown it working
(Blocks' statuses: Proven, Preview, Left out; see [godot-project.md](godot-project.md)). When a feature needs something
the API lacks, or a run shows an API option does not do what its name says, it is listed here with a plan for the
Longshot pull request that would fill it, so it is not lost while Forge's side waits.

Each entry: what Forge needs it for, what Longshot has now (checked against its schema, `game/modapi/schema/*.toml`), the
evidence, and the PR plan. Longshot's own rules for a PR (tested in the game before it opens, a game-free test that
fails on `main`, no game files) are in its `CONTRIBUTING.md`. A Longshot change is started only once the owner agrees.

## In Longshot, waiting for a release

| What | Longshot | Forge uses it for | Forge until then |
|---|---|---|---|
| `player.kill()`: defeat Link through the game's own hit | [MagicBeanDev/Longshot#3143](https://git.magicbean.dev/MagicBeanDev/Longshot/pulls/3143), merged into `main` (2603ac215) | Blocks: set Link's hearts to 0 | Calls it when the builder has it; otherwise leaves him at a quarter heart and warns. Preview until a run with a release |
| A write of Link's magic holds (his magic record, not only the `PlayerStatus.MP` mirror) | [MagicBeanDev/Longshot#3123](https://git.magicbean.dev/MagicBeanDev/Longshot/pulls/3123), open; review fixes and a game run done (2026-12-04) | Blocks: change Link's magic | Preview, with a note that it holds only with a Longshot that has the fix |

## Needed, no PR yet

### The Door of Time's state does not open the door

- **Forge:** the world state `openDoorOfTime` (Blocks: turn a world state on). Left out of the editor until this is fixed.
- **Longshot now:** `world.setState("openDoorOfTime", true)` writes one flag, `Market_Child_TimeTempleDoor_Opened`
  (`STATES` in `game/crates/api/src/services/world.rs`). Its reference (`docs/dev/reference/world.md`) lists "opens the
  door" as what a run must confirm.
- **Evidence:** the owner's runs (2026-12-04, a new game): the log said `set openDoorOfTime on` as Market_Child loaded,
  also with the flag already on before the map was made, and the door stayed shut. The game's own opening event
  (`DoorOfTime_OpenDoor`) plays the cutscene, then saves a switch of its own event trigger (`EventTriggerSetEventBool` on
  the door's `EventProxyRequestActor`), then sets the named flag. That switch is one of the save's switches keyed by a
  64-bit number, not by a name; the key is not the trigger's placement id.
- **PR plan:** find how the game keys an event trigger's saved switch (read where `EventTriggerSetEventBool` stores it,
  and compare a save before and after the song), then let a world state name such switches beside its flags (a second
  kind of entry in `STATES`, written through the game's own setter, journaled for undo like placements). Unit test: the
  state writes both. Game run: a new game, the state set, the door open on reaching it, and after a save and a load.

### Taking away a placed object (`despawn`) does not take the Temple of Time's door

- **Forge:** an option to remove an actor (planned; not offered).
- **Longshot now:** `actors.despawn` (`actors.remove`, Preview) asks the game's own delete at Link's next update.
- **Evidence:** a test mod (2026-12-04) despawned `Obj_TimeTemple_Door_A_01` on both visits to Market_Child: `despawn`
  answered true and Longshot logged "deleted at Link's next update", yet the door stayed in the actor list for the 10 s
  watched and went only with a load. No error. The door is a static, bakeable placement with its own moving body.
- **PR plan:** find why the game's delete passes over it (a static or bakeable actor may refuse the event delete; check
  what the game's own events use to remove such objects), and either make `despawn` use that path or answer false with
  the reason. Unit test for the refusal; game run: the door gone and the doorway passable.

### A hit's `sourceKind` says `other` for a blow from Link

- **Forge:** the hit's "whose hit" (player / other), as a condition and the log hole `{kind}`. Left out of the editor until
  this is fixed: test "who dealt it is Player" instead, which a run showed right.
- **Longshot now:** `ActorDamage.sourceKind` (and `DamageWhere.sourceKind` of the damage rules) comes from one bit of the hit
  actor's life component (`layout::rules::LIFE_FROM_PLAYER`, life component +0x1370, bit 0: set is `player`), read in
  `game_core::rules::life` when the life is lowered. Its docs say "read from the game's code, not confirmed by a run yet".
- **Evidence:** the owner's run (2026-12-04, `d6b5bd512`): a rule on `actors.damaged` for `Enemy_Tektite_Blue` logging
  `{kind} {source} {owner} {amount}` wrote `other Player Player 1` for a blow from Link: the source and owner name him,
  the kind does not. A second run logged the same `other Player Player` for his slingshot (1), sword (1) and charged sword (2). A damage rule with `where: { sourceKind: "player" }` would then miss Link's blows too.
- **PR plan:** read the bit on a few hits in the game (Link's sword, his arrow, an enemy's rock, a fall) to find what it
  holds at the life apply, or whether it is set later or elsewhere (another field of the damage calculator); fix the
  read, or derive `player` from the hit's owner being Link where the game links one. Unit test on the read; game run:
  Link's sword and arrow read `player`, an Octorok's rock `other`, and the damage rules' `sourceKind` agree.

### An event when a hit is blocked

- **Forge:** a trigger "when a hit is blocked", with what blocked it (a shield, Nayru's Love) as a field (Blocks'
  events catalog).
- **Longshot now:** nothing: `actors.damaged` reports hits that lowered a life; a blocked hit never gets there.
- **PR plan:** find the game's guard path (where a shield or a magic barrier turns a hit away), note each block on the
  game's thread as `damaged` notes hits, and tell it at the next frame: `actors.guarded` with the actor that blocked, what
  blocked it (shield or barrier, by the game's own name), and the source and owner as `damaged` has them. Fake-game
  support and a unit test; game run: a Deku Shield and Nayru's Love each blocking an Octorok's rock.

### An event when Link uses an item

- **Forge:** a trigger "when Link uses an item", with the item as a field.
- **Longshot now:** no event. `ItemReason` has `used`, but only `items.granted` (gains) carries a reason, and removals
  are not reported. Stand-ins Forge could use, each to be confirmed by a run: a consumable's count dropping, magic
  dropping (Din's Fire, Nayru's Love, Farore's Wind), a projectile appearing near Link.
- **PR plan:** report the pouch's decreases with their reason (an `items.used` event, or `items.changed` with gains and
  losses), from the same place `granted` is noted; and, for items that are not consumed (the hookshot, the boomerang,
  the ocarina), the game's item-use action. Unit test with the fake game's pouch; game run: a bomb, an arrow, a magic
  spell and the hookshot each reported once.

### What Link hit with (the weapon or item behind a hit)

- **Forge:** "damage to an enemy from an item" (a sword, a charged sword, the slingshot, the bow, bombs, the hammer), as a
  field of the hit event and of the damage rules, and the list of things that maps "Bow" or "Slingshot" to it. The list
  waits for this: with what Longshot gives now, every hit from Link reads the same. The hit triggers ("an actor is hit", "Link is hit") are built on `actors.damaged`; their "what hit"
  is the projectile or, for a blow, Link.
- **Longshot now:** `actors.damaged` and `rules.damage*` `where.source` give the actor that hit, documented as the
  projectile for a shot. The game knows the weapon (an actor's damage rates are per weapon), but the API does not give it.
- **Evidence:** the owner's run (2026-12-04): hits on a Tektite with the slingshot, the sword and a charged sword logged
  `sourceType` and `ownerType` `Player` for all three (sizes 1, 1, 2): even the slingshot's seed is not named. Not yet
  tried: the bow, bombs, the boomerang, the hammer.
- **PR plan:** read the hit's attack kind where the game picks a damage rate for it, and add it to `ActorDamage` and
  `DamageWhere` (`weapon`, by the game's own names of the rates). Unit test; game run: a sword, the hammer and a Deku
  stick each named on an Octorok.
