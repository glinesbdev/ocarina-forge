# Visual scripting in the Character tab: a design (2026-12-02)

The Dialog and Scripts tabs named here are one [Forge tab](../features/editor.md#the-forge-tab) now.

Status: **design only, nothing built.** Written for the owner's ask: people who do not code should make mod behaviour
with blocks, built into the Character tab, so they see what an actor does and change it. Read from Longshot's
`longshot-mod-api-next` docs and from the types the builder itself writes (`longshot-builder mod types`). No Longshot
change is asked for.

## What is proven in the game, and what is not

| Proven by a run (owner's) | Not workable / unproven |
|---|---|
| A Forge script changes damage: `damageTaken.add({ scale: 4.0, where: { source: { owner: "Enemy_Octorok" } } })` (4x the base damage) | New tree nodes through `tree({ add, patch })`: crashed the game |
| A script hears game flags with `flagChanged.on(fn, { flag })` and `state.read`: `PlayerStatus.CurrentRupee`, `PlayerStatus.Life`, `Shop_IsUpdatableStockNumDisplay`, `Shop_SelectItemIndex`, `Shop_SelectItemPrice` (docs/research/flag-listen-test.ts) | RomFS constant edits: they load (log shows the merge), their effect is unproven |
| The Character tab's **React in a script** hook (a generated `hook-<flag>.ts` with the `flags.has` guard and a `mapLoaded` retry) runs; the Scripts tab ticks `state.read` itself | `where.sourceKind`, `where.source`, heals/falls/rupees scales and most actor writes are **Preview** in Longshot's own docs ("read from the game's code, not confirmed by a run") |

**Update (2026-12-02): the first slice ran in the game.** The owner built two rows in the Blocks list and ran them: row 1 (a game flag changes, write to the log) and row 2 (`Shop_SelectItemIndex` is more than 0, write `looking at item: {value}`). `start-log.txt` showed no line for the values 0 and -1 and a line for every value above 0. So the **trigger** (`flagChanged.on` guarded by `flags.has` and retried at `mapLoaded`), the **condition** (`e.value > N`) and the **log action** are **Proven by a real game run**, as blocks and not only as a checked script. The palette marks them Proven.

**Update (2026-12-02), the palette from the schema:** built. `longshot-builder mod types` is read (`Forge.Project/ApiPalette.cs`): events, functions, interface methods and records with their `@permission`, `@feature`, `@since` tags and a Preview mark from the description (and from Longshot's rules guide for the scale rules, whose generated description does not say it). On Longshot's current build it reads 1,003 members (299 tagged with a permission, 55 with a Preview mark) and offers the triggers and actions of the game, actors, items, rules, player and log modules. The three blocks Forge can build are checked against it (`ApiPalette.Verify`: the call exists and its permission is the one the block says); the rest are listed as "not buildable yet". The Blocks list has a "Show Preview blocks" toggle (on) that hides the Preview ones. The flag box offers every game flag Forge can name (see `godot-project.md`, Blocks).

Everything below leans on the left column; anything from the right column is marked in the palette (see "Preview").

## 1. Model: graph to code, one way

- **Source of truth:** a block file per mod, `mod/.blocks/<name>.json`. It is Forge's own data (like `mod/.scripts.json`):
  **not exported** and not read by Longshot. Several files are allowed (one per character or per idea); each compiles
  separately.
- **Output:** Forge compiles each block file to a generated TypeScript file in the mod's scripts folder, **`mod/src/blocks-<name>.generated.ts`**
  (flat, because the Scripts tab lists a flat folder; the name passes `ModScripts.ValidName`). First line, always:
  `// Written by Ocarina Forge from mod/.blocks/<name>.json. Do not edit: change the blocks.` The file is imported once by `main.ts`
  with the same mechanism the Scripts tab already has (`ModScripts.Create` adds `import "./<file>";`; FlagHooks does the
  same). It is regenerated whenever the block file changes; if the marker line is gone (the owner edited it), Forge does not overwrite
  it: it says so, and writes `…generated.new.ts` beside it for comparison. Deleting the block file asks whether to delete the generated file too.
- **No reading back.** Hand-written TypeScript is never turned into blocks. The two ways meet in one direction:
  **Convert to script** copies the generated file's text into a normal script (`<name>.ts`, header replaced by "Made from blocks, now yours"),
  removes the block file's generated output and its import, and keeps the block file as `…json.bak` so nothing is lost. After that it is the
  owner's code, and the Scripts tab treats it like any script (check, permissions, edit).
- **Permissions** are not stored in the block file: they come from the generated code, through the mechanism that already exists
  (`ModScripts.AddNeeded` reads the imports and calls; each block also declares its permission, see section 2, and the generator
  asserts the two agree, so a block can never need a permission the detector misses). The Scripts tab note "Added state.read for src/blocks-x.generated.ts" appears as for any script.
- **Check:** the generated file is part of the mod, so `ScriptCheck` (Longshot's `mod check`) runs on it like any script. A block that fails the check
  shows its error on the block (the check reports `file:line`; the generator keeps a line to block map).

## 2. First shape: "When / If / Then" rows

Not a free-form node graph (that can come later, compiled to the same code). A **row** is one behaviour:

```
WHEN  <trigger>   [IF <condition> [AND <condition>...]]   THEN  <action> [, <action>...]
```

plus one kind of row with no trigger, **ALWAYS**, for rules (`damageTaken.add(...)` is data, applied from the next frame until the mod stops).

### Triggers

| Trigger (block) | Compiles to | Permission | Status |
|---|---|---|---|
| A game flag changes (name from a list or typed) | `flagChanged.on((e) => {...}, { flag })`, with the `flags.has` guard and the `mapLoaded` retry of `FlagHooks` (a flag the game does not have yet is refused at `on()`) | `state.read` | **Proven** (`PlayerStatus.*`, `Shop_*`) |
| The map loads | `mapLoaded.on((e) => {...})` (`e.map`) | `state.read` | Documented (`longshot/game`); used by the map template, a run of it not recorded |
| An actor of type X appears / is hit / dies | `spawned.on(fn, { type })`, `damaged.on(fn, { type })`, `died.on(fn, { type })` of `longshot/actors` (every field of the filter must hold; payload has `actor`, `key`, `type`, `file`, `frame`; `damaged` adds `amount`, `life`, `sourceKind`, `sourceType`, `ownerType`) | `actors.read` | Documented (actors.md "Events"); **not run** by us. `sourceKind`/owner fields are Preview |
| An actor's own component callback (`onSpawn`, `onDamaged`, `onUpdate`, ...) | `component(...)` + `attach("Type", c)` of `longshot/behaviour` | `actors.read` (+ `actors.write` for writes) | **Preview** ("built and checked in the fake game, not yet played"). Left out of slice 1 |
| Every N seconds / once after a delay | `after(seconds, fn)` of `longshot/game` | `state.read` | Documented, not run |
| The mod starts | top-level statements | none | trivial |

### Conditions (compile to `if (...)` inside the trigger's callback)

| Condition | Compiles to |
|---|---|
| The flag's value is / is not / above / below N | `e.value === N` (flag trigger), or `flags.get("Name") > N` elsewhere (`state.read`) |
| It changed from A to B | `e.previous === A && e.value === B` |
| The actor is of type X / the hit is at least N quarter hearts | `e.type === "..."`, `e.amount >= N` |
| The map is X | `state().map === "KokiriForest_Child"` (`state()` of `longshot/game`, `state.read`) |
| A flag has value N (another flag) | `flags.get("Name") === N` (`state.read`) |

### Actions

| Action | Compiles to | Permission | Status |
|---|---|---|---|
| Write to the game's log | `log.info(\`...\`)` (text with `{flag}`, `{value}`, `{previous}`, `{map}`, `{type}` holes filled from the event) | none | **Proven** (hooks) |
| Scale damage Link takes / enemies take (optionally only from owner type X, only of size) | `damageTaken.add({ scale, add, min, max, where })` / `damageDealt.add(...)` of `longshot/rules` | `state.write` (and the manifest needs `multiplayer = "all"`, which Forge writes already for `state.write`) | `scale` and `where.source.owner` **proven**; `where.sourceKind` Preview |
| Set a flag / Link's life / rupees | `flags.set(name, v)`, `player.set({ life })` | `state.write` | Documented with write limits (denied flags, ranges: the schema's `[[range]]`/deny tables) and "only while in play"; **not run** by us. Only flags of the player's own mod (declared content flags) in slice 2+ |
| Give an item | `grant(item, options)` of `longshot/items` | `items.grant` (+ multiplayer rules) | Documented, not run |
| Spawn / remove an actor | `spawn(...)`, `despawn(...)` | `actors.spawn`, `actors.remove` | Documented, high risk; **Preview** parts; later |
| Scale heals / falls / rupees | `heals.add`, `falls.add`, `rupees.add` | `state.write` | **Preview** (docs: not confirmed by a run) |

### Where the palette comes from: the schema, not hand-written blocks

Longshot builds `types/longshot.d.ts` (13,492 lines) from its own TOML schema, and `longshot-builder mod types <folder>` writes it
(Forge already finds that builder for the Scripts tab's check; `mod permissions --output json` lists every permission with its risk and the
words the player is told). Every exported function, method and event there carries **machine-readable JSDoc tags**:
`@permission state.write`, `@feature game.flagChanged`, `@since 0.1`, `@throws`, `@param`, and a description whose text says "Preview" where the docs do.
Forge reads that file (one small JSDoc reader, no TypeScript compiler):

1. **Events** (`export const x: Event<Payload, Filter>` / `WatchedEvent<..>`) become **trigger** blocks; the filter record's fields
   become the block's fields (`ActorFilter`: `type`, `file`, `key`; `FlagFilter`: `flag`); the payload record's fields become the
   `{holes}` and the condition operands (`FlagChange`: `flag`, `value`, `previous`, `frame`).
2. **Functions/methods with `@permission`** become **action** candidates; parameters (`DamageRule`'s `scale`, `add`, `min`, `max`, `where`)
   become fields with their types, ranges ("0 to 1000") and docs as the block's help text.
3. The block's **permission** is the tag, so a new API member gets the right permission with no Forge change.
4. **Preview/limited** is derived from the doc text ("Preview", "not confirmed by a run") and from `@feature` (`has("<feature>")` can be checked
   in the generated code: blocks whose feature is absent can wrap in `if (has("..."))`, or refuse); a curated overlay file in Forge
   (`proven.json`: block id -> "run by the owner on <date>") promotes blocks to **Proven**, so the UI says what has actually been seen in a game.
5. **Curation still matters:** the d.ts has 311 members tagged with a permission, most useless for a non-coder (gfx, ipc, memory...). Forge ships a **curated allow-list**
   with friendly names ("When a flag changes") over the generated entries, and the palette has an "All API" section (collapsed, with a "you
   are leaving the safe part" note) for the rest. Unsafe tiers (`memory.*`, `hooks.unsafe`, `exefs`) never appear.
6. A Longshot version that renames something makes the check/generation fail with the tag it could not find, not silent wrong code.

## 3. Where it lives in the UI

- **A Blocks section in the Character tab** (the owner wants it there), below Behaviour and above Scripts, per character. The tab already knows
  (from the dump) the actor's type, its maps, conversations, and the named flags its trees set or read. A **Blocks** page also opens from a
  main "Blocks" entry in the tab's header for rows that are not about one character (rules, the map, Link's flags). Rows are stored in
  `mod/.blocks/<character or "mod">.json`.
- **Ready-made blocks from what Forge decodes.** For the picked character:
  - each named flag/number of its trees (what React-in-a-script offers already) becomes **"When <Actor>'s <label> changes"**, label from a small
    friendly-name table (`Shop_SelectItemIndex` -> "shop cursor moves", `Shop_IsUpdatableStockNumDisplay` -> "buy screen opens or closes") with
    the raw name under it; unknown names keep the raw name;
  - the actor's type gives **"When <Actor> appears / is hit / dies"** and condition "the actor is <Actor>" (`spawned/damaged/died` with `{ type }`);
  - each conversation (Dialog tab) can offer "When <Actor>'s <conversation> starts" **only if** a start can be heard: not proven, so not offered until
    a flag or event for it is found (the Near/Talk entries are flow entry points, not flags);
  - its maps give the "the map is <Map>" condition.
- **Code beside the blocks.** Split view: left the rows (cards like the Dialog tab's), right a read-only code view of the generated TypeScript with the
  line of the selected block highlighted (and the other way: selecting code lines selects the block). A "Copy" button and the **Convert to script** button.
  Each block's help shows its API call, permission and status chip: **Proven**, **Documented**, **Preview**.
- **Check results** from `ScriptCheck` are shown on the blocks; the permission note and Undo of the Scripts tab appear as now.
- **Limits** (Longshot's, from behaviour.md/game-events.md/rules.md), counted by the compiler over the whole mod's blocks and **warned, never silently exceeded**:
  64 rules a mod, 64 components a mod, 16 components a type, 64 actor types, 256 actors with components, **512 `onUpdate` calls a frame**,
  **256 flags watched at once (all mods together; Forge can only count its own: warn at 32)**, one subscription per flag (a row that names the same
  flag twice shares one `flagChanged.on` in the generated code), 64 `damageTaken`/`damageDealt` rules. `onUpdate` blocks come with a rate and a default of 10 a second.
  Costs "nothing is listened to until used" are quoted in the block's help.

## 4. Risks, open questions, and the recommended first slice

Risks and untested things (each stays visible in the UI until a run shows it):

- Actor events (`spawned/damaged/died`) and every Preview rule, write and component: never run by us. Expect surprises (the source fields for the hit, key changes of an actor after a map change).
- A flag the game does not have (typos): refused at `on()`; the generated guard only logs. The block editor should offer names the dump knows, and the generator should warn about a flag it cannot find in the dump or the documented list.
- `flagChanged` misses a change and its change back within one frame, and tells nothing at the first read (documented); blocks must say "changes", not "is set".
- Writes need `state.write`/`items.grant`/`actors.write` and a `multiplayer = "all"` manifest; the owner is asked in the game once (the Scripts tab says so already). A row that writes must show the risk word from `mod permissions` (medium/high).
- Generated code and hand code in one mod: two scripts can both write the same rule or flag; the compiler can only see its own rows.
- New nodes in trees, calling script from a tree, and trees at all: **out** (crashed/unproven). Blocks never write trees; the Character tab's tree edits stay separate.
- The d.ts reader depends on the tags staying; the curated allow-list depends on the schema's names. A version check against `api` in `mod.toml` and a compile-time `has("<feature>")` for Preview blocks guard it.
- The generated file is never hand-edited; if the owner edits it anyway, we do not overwrite (marker check). Convert to script is the exit.
- Undo/redo of block edits and the format of the block file need a version number from the start (`"format": 1`).

### Recommended first vertical slice (small, testable in the game)

One of each, no new concepts, everything already proven:

- **Trigger:** "a game flag changes" (the Character tab's decoded flags; `Shop_SelectItemIndex` for `Npc_Kokiri_001_Shop_Child`).
- **Condition:** the flag's new value is above / below / equal N (compiles to a `value` comparison).
- **Action:** write to the log, with `{value}`/`{previous}` holes.
- **Output:** `mod/.blocks/<name>.json` -> `mod/src/blocks-<name>.generated.ts`, imported by `main.ts`, `state.read` auto-ticked, checked by `mod check` (the generated file is the same pattern as `flag-listen-test.ts` which passed).
- **Owner's in-game test:** in the Kokiri shop, "when Shop_SelectItemIndex changes and value > 0, log 'looking at item {value}'": `start-log.txt` shows the line only for items past the first, not for the cursor at 0, proving the condition ran in the game.
- **UI:** a minimal Blocks section for one character: pick a decoded flag, pick a condition, type the message, see the generated code at the right, a status chip "Proven".

Pieces and rough size (each its own commit, with tests):

1. Block file model + compiler (`Forge.Project/Blocks.cs`: records, JSON read/write with a format number, generator to TypeScript, line map, marker): about 1 day; unit tests by comparing generated text and, with the real builder, `mod check`.
2. Writing/importing the generated file through the Scripts mechanism, marker check, Convert to script: half a day; reuses `ModScripts.Create`/`AddNeeded`.
3. Palette reader for `types/longshot.d.ts` (JSDoc tags -> blocks) with the curated allow-list and `proven.json` overlay: about 1 day; tested against a stored copy of the real d.ts (not committed: generated from the player's builder at run time; a small synthetic d.ts in tests).
4. Blocks section in the Character tab (flag picker from decoded trees, condition, message, code view, status chips): about 1 to 2 days, with a headless editor test like the Dialog and Scripts ones.
5. Slice 2 (after the owner tests slice 1): the **ALWAYS** row with the proven damage rule (`damageTaken.add({ scale, where.source.owner })`), then actor triggers, then Preview blocks behind a "Preview" chip.

## Open questions for the owner

1. Is "When / If / Then" rows the right first look, or should the rows be cards in a vertical list like the Dialog tab's (my proposal: yes, cards)?
2. Should **Convert to script** be one-way and removable (it is, here), or must the blocks stay editable after it?
3. May the palette include **Preview** blocks at all (marked) or only Proven and Documented ones?
4. One block file per character or one per mod? (Proposal: per character, plus one "mod" file.)
