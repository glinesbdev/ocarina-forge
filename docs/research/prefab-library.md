# Prefab library: turning Forge Assets into whole, placeable things

Research done on 2026-11-30 on `romfs-fallback` `f3124cf`, a v3.2.0 dump (data tables 111), and Longshot's modding docs at `e58f22d68`. Measurements came from a throwaway C# probe over Forge's own readers. Nothing was built into Forge, opened in Godot, or run in the game.

It follows [asset-library.md](asset-library.md), which covers moving one placement and was written for the earlier editor.

## Verdict

**Feasible, with one real limit: collision.** A prefab can be a list of the game's own placements around a building, placed together and exported as new actors. The game already holds their models, textures, behaviour and sounds. What a mod has to carry is the map's side: placements, links, rails, groups, flags and baked collision. Forge can write most of those today. It cannot yet bring every collision shape, and no game file records which furniture belongs to which house, so Forge has to guess and let the user correct it.

## What the game stores

| Question | Answer |
| --- | --- |
| Does a house know its furniture? | No parent field or link was seen. Lon Lon's furniture is loose placements around the house. |
| Is there another grouping? | `AiGroups` tie actors to a logic module (a bed to its sleep event). They group behaviour, not buildings. |
| Indoor volumes? | `IndoorAreaBox` marks Lon Lon's rooms, but all 35 in the dump are in 3 map-ages. Not a general key. |
| Model size? | `RSDB/ActorInfo` gives `ModelAabbMin`/`ModelAabbMax` (7,264 of 8,363 actors). No model has to be read. |
| Pieces of one shell? | Often share an origin: `Land_LonLon_House_A_01`, `_A_02` and `Land_LonLon_Interior_A_26`. |

## Finding a building's contents

Take the chosen actor and every `Land_` placement at its origin; then every placement of either bank whose position lies inside one of their model boxes, turned and scaled as the mesh is placed.

| Building (child map) | Placements inside | Drawn | Distinct actors | Drawn pieces beside the shells, same place in child and adult |
| --- | --- | --- | --- | --- |
| Lon Lon house | 176 | 138 | 94 | 101 (of 135 as a child, 131 as an adult) |
| Kakariko house `A_01` | 95 | 63 | 45 | 55 (of 60 and 56) |

These were measured with the code [built since](#built-so-far). The first measurements turned each box by the placement's Y angle only, which was wrong: [the game writes many turns with all three angles](../formats.md#grouping-placements-into-buildings), and the Kakariko house is one. They gave it 88 placements, with cliffs and rocks that are not in its box.

What it gets right: the interior, furniture, plants, doors, beds and the people and animals in the house.

What it gets wrong:

- **Neighbours.** The Kakariko box also takes two fences, and pieces named `HouseOutside` that may belong to the house or to a neighbour.
- **Pivots.** The test is the placement's position, not its mesh. `House_A_01`'s own box does not contain its origin, so without the shared-origin step the other two shell pieces are lost.
- **Variation.** Kakariko house `A_04`'s box holds 19 placements as a child and 39 as an adult. A prefab needs age variants.
- Only counts and name lists were read. Nobody has compared a result with the building on screen.

So the guess is a **starting list**. Sensible defaults, by layer:

| Layer | Examples | Default |
| --- | --- | --- |
| Structure | the shells | on |
| Furnishing | `Land_LonLon_Interior_*`, lamps, pillows | on |
| Fixtures | doors, hinges, beds | on |
| Occupants | `Npc_`, `Animal_`, `Enemy_` | off |
| Pickups | pots, chests, heart pieces | off |
| Gameplay (not drawn) | anchors, areas, event requests | on only when a chosen part needs it |
| Surroundings | cliffs, rocks, fences, anything larger than the shell | off |

Pieces found in the same relative place in both ages are the firmest evidence and could be marked as such. Name family (`Land_LonLon_`) is a second hint, not a rule: the Lon Lon house uses a Gerudo torch.

## What has to come along

### Already in the game: nothing to ship

An actor's pack names its model, physics, AI, animation and parameters, and `ActorInfo` its effect and sound users. The game loads them by actor name in any map. A `Enemy_Peahat_Larva` added to Hyrule Castle, which never places it, behaved fully (owner, in game). That is one actor; others may expect something their home map provides, which is untested.

### Belongs to the map: the prefab must carry it

| Item | Seen in the two test houses | Forge today | Needed |
| --- | --- | --- | --- |
| Placement and its `Dynamic` | 23 with settings (Lon Lon) | Copies only from maps in the project | Read the source from the dump by bank and hash |
| `Links` | 2 leave, 20 enter (Lon Lon); 10 and 4 (Kakariko) | A copy gets no game links | Write them in the `add`, pointed at the new hashes |
| Invisible actors | anchors, areas, event requests | The library does not list them | Marker nodes that export |
| Rails | 1 follower (Kakariko, child) | New rails export | Copy the rail into the target's static bank |
| `AiGroups` | bed set 2/2; ranch minigame 16/20 | Not written | See below |
| `Presence` | Talon, on a story flag | Not copied (an earlier version of this table said it was) | Choose: keep, drop, or a new flag |
| Baked collision | 115 pieces (Lon Lon) | Copied or brought, with gaps | See below |

**Links must not be followed blindly.** Following every link both ways grows Lon Lon from 176 to 204 placements, and Kakariko from 95 to 216 (282 with groups). Take links whose both ends are chosen, bring the hidden placements a chosen part links to, offer the drawn ones, and report the rest.

**Groups.** A group wholly inside the selection (the bed and its event) should come; a partly selected one should be listed and dropped. Longshot has no group patch. A generic `ops` `add` to `AiGroups/-` might work, but how it types the 64-bit hashes is unchecked; the other route is the existing changed-copy-of-the-map-file fallback. Whether a logic module works in a second map is unknown.

**Schedules** are per actor, not per placement, and name places through the placement's links and rails, so link order should be kept. Two placements of one character share one day. A different day needs a copied actor (Longshot's `actor()` content call), which Forge does not generate.

**Events** named by a placement are global files, but may expect actors or cameras of their home map. Warn.

### Collision

Measured with the export's own `BakedCollisionCopy`:

| What was brought | Into | Given collision | Refused |
| --- | --- | --- | --- |
| Lon Lon house set | Hyrule Castle | 104 of 115 | 11 |
| Lon Lon house set | Kokiri Forest | 103 of 115 | 12 |
| Kakariko house set | Hyrule Castle | 30 of 38 | 8, including the house shell |
| Kakariko house set | Kokiri Forest | 32 of 38 | 6, including the house shell |
| 88 building shells, one at a time | Hyrule Castle | 68 | 20 (18: no such kind of collision there) |
| 88 building shells | Kokiri Forest | 72 | 16 |

The refusals are of four kinds: a nested compound shape; a convex shape sharing data; a destination tile with no compound for the shape's layer; and a shape type the destination file does not describe. Some refused rows are invisible volumes (`IndoorAreaBox`), so a room may lose its indoor behaviour as well as walls. Written files were only built, not checked beyond Forge's own re-read, and not played. **Closing these four gaps in `CompoundImport` is what stands between this and a house that is solid anywhere.**

### Cannot travel

Navigation meshes, baked lighting, terrain, culling data and the map's environment settings are made for a map. Longshot cannot make new ones or new maps. Expect characters to path poorly and interiors to be lit differently. Neither has been observed.

## Scripts, textures and shaders

Two different things get these names.

**The game's own** stay in the game, as above. For the Godot project, Forge writes models, albedo materials and animation clips, and converts event flows to C#. Its material writer sets albedo, culling and transparency only, and does not translate the game's shaders, so a prefab will look as models look now.

**The user's own** changes are what a prefab should be able to bundle: patches, edited data files, text, textures, music and `src/` scripts from the project's `mod/` folder. A recipe would list the files that belong to it, and adding the prefab to a project would copy them in. Three limits:

- A replaced texture changes **every** use of it in the game. A retextured house that leaves other houses alone needs copied actors with skins.
- Longshot's docs describe screen shaders (`gfx`) over the whole picture. No way to give one object its own shader was found.
- A shared prefab with scripts is code from someone else. Show it and the permissions it asks for before copying.

## Proposed design

**A prefab is a recipe, not assets.** A small JSON file in the project (`prefabs/<name>.json`): for each part the source bank and hash, the actor, its transform relative to the prefab's origin, its layer and whether it is on; the age variant; chosen links, rails and groups; flag choices; attached mod files. Models and textures are read from each user's own dump, so a recipe holds no game assets. It does hold positions read from the game, so whether to publish recipes is the owner's call.

**Placing stamps ordinary actors.** The dock creates a group node under `Actors` holding one model instance (or marker) per chosen part, each with new metadata naming its source (`bank#hash`) and a new placement hash. The exporter already walks nested nodes and composes their transforms, so moving or turning the group works, and parts can be deleted or moved one by one. The group node must stand at the building, with its parts' positions relative to it: in a hand test (2026-11-30) a group left at the map's origin, with parts holding their source positions, had a selection box hundreds of metres long and turned the house about a point 259 m away. A linked Godot prefab instance was considered; it would need export to read overrides inside instances, for little gain at first.

**Partial import** is the same tree with checkboxes: tick a layer, or one wall. "Add this actor only" stays as it is now. Note that a wall is a part only if the game made it a separate actor; a shell mesh such as `House_A_01` cannot be cut.

**Browsing.** Candidate buildings can be listed from the dump at run time. Of 7,457 placed actors, 2,211 are `Land_` with a box at least 4 × 2.5 × 4 m, and 476 of those have a building word in the name. Both filters are rough. Users save the ones they care about as recipes. Readable names are still unresearched.

**Thumbnails.** Render the imported model, or the assembled prefab, in an editor `SubViewport` when first shown, and cache under `.ocarina/thumbnails/` (never committed). Headless Godot cannot render, so this needs the windowed editor and has not been tried. Reading the Lon Lon house's 73 distinct drawn actors of the one-box set took 4.2 s and 732 MB in Forge's readers alone, before Godot writes anything, so import must run in batches with progress and cancel, and thumbnails must be on demand. Drawing them in C# without Godot is the fallback, and more work.

## Built so far

Step 1 (2026-11-30, on `prefab-library`): `BuildingFinder`, `PlacementMap` and `ModelBoxes` in `Forge.Import`, recipes in `Forge.Project/PrefabRecipe.cs`, and the `prefab` command ([how to use it](../godot-project.md#make-a-recipe)). Two differences from the design above:

- **A recipe holds no positions**, only each part's bank, hash and actor. Everything else is read from the user's dump when it is used, so a recipe carries none of the game's data. A part moved by hand will need a field of its own later.
- **Gameplay parts** are chosen when a chosen part links to them, through as many hidden placements as that leads to, or when they are the hidden members of a logic group whose drawn members are all chosen.

Run on the dump: both ages of the Lon Lon house save as one recipe, with 120 of the child's 188 placements chosen, the bed's group among them. Candidates are meshes from 4 x 2.5 x 4 m up to 100 m wide, without cliffs, rocks, fences and wheel tracks, those with a building's word first.

Step 2 (2026-11-30): `PrefabStamp` and `PrefabExport` in `Forge.Project`, `PrefabPlacer` in the addon, a **Prefabs** section in the Forge Assets dock (moved to [its own dock](#the-dock) in step 3), and export of what is placed ([how to use it](../godot-project.md#prefabs)). It differs from the design above in these ways:

- **Presence** is kept or dropped when placing, and kept as node metadata, so a flag of one's own can be written there.
- **Links** are written whole in each new placement, because Longshot's `link` keeps one link for each kind of target.
- **Groups** go in as an `ops` `add` to `AiGroups/-`, with hashes large enough that Longshot types them as the game does ([why](../formats.md#adding-a-logic-group)). No game file is copied for them.
- **Shared maps** have no age, so the variant can be chosen when placing.
- **Rails** and attached mod files are not brought (step 5).

The child recipe with the owner's ten barrels ticked (130 parts) was placed into a copy of a Hyrule Castle project and exported: 5 links, the bed group, one story condition, and collision for the parts that have it but seven (nested compound, a box shape the destination does not describe, a convex shape sharing data). The patches applied with Longshot's own applier. The adult variant (142 parts) was placed with the dock's button in a headless editor, undone, redone, and saved. 

**Played** (owner, 2026-11-30): the child house with its indoor areas, placed in Hyrule Castle from the dock. Everything the owner tried worked, collision, doors, and sleeping in the bed among it. The exported mod held 135 parts, 5 links, the bed group, and the door sign's story condition. How the indoor areas change sound, camera, or light, and the frame rate, were not reported.

**Checked by drawing** the Lon Lon recipe from the game's meshes, from above, floor by floor and in both ages (a throwaway renderer; not Godot, not the game). The rooms' furniture was in, and the barn, gate, fences and trees were out. Four things were wrong, and the defaults changed for them:

- A wheel track across the road was chosen as furniture. Wheel tracks are now **Surroundings**.
- A golden skulltula's web was chosen without the skulltula. It now goes with **Occupants**.
- As an adult, a one-member group, `RestrictedDoor_Single_Minigame_LonLonRanch`, came with the door. Only `Common_` groups come by themselves now.
- Ten barrels and sacks against the outside wall, up to 2.1 m past the model box, were not listed. A **Nearby** layer now offers what stands within 2.5 m, unchosen, since the same reach takes in a neighbour's pieces.

**Played** (owner, 2026-11-30): 11 of the house's pieces pasted into Hyrule Castle by hand worked in the game, collision and doors included ([details](../formats.md#bringing-a-shape-from-another-maps-file)). So doors work without their links, and the front door worked there with the ranch's cucco-game setting (`CheckEventNameIndoor`) kept: copy settings as they are, and do not strip this one unless it is seen to misbehave.

Still open for step 2: whether `IndoorAreaBox` and `SoundOcclusionArea`, left off, are needed for an interior to behave as one. Plants have no model here, so no drawing shows them.

### The dock

Step 3 (2026-11-30): `PrefabLibrary` and `PrefabSelection` in `Forge.Project`; `PrefabDock`, `Thumbnails` and `PreviewEmitter` in the addon ([how to use it](../godot-project.md#prefabs)).

- Pictures are drawn in the dock's own `SubViewport`. A model the project lacks is built in memory from the dump, so browsing writes nothing but the pictures. One actor took 3 to 300 ms to read, and a character with animations 1.9 s, which are skipped for pictures.
- A recipe now also lists, unchosen, the hidden placements any listed part links to. Without that a character ticked later had no anchors to come with.
- Importing goes four actors at a time between redraws of the editor.

Seen in a windowed editor on a copy of a project (Windows, Godot 4.7.2): 108 buildings of Kakariko listed with 40 pictures in 19 s; a building saved from the list, its parts unticked by a click, one saved alone and placed; the Lon Lon house's 188 parts pictured in a few seconds; an import cancelled with nothing added. The owner has since saved and placed the temple's boss room from the dock (below).

### Groups that hold modules

The owner's first boss room (2026-11-30) was scenery: no group came. Forge counted a group's logic modules as missing placements, so no boss room's group could be ticked or exported. Fixed the same day: modules go with their group under new numbers, every member of a building's group is listed, names are copied, and the game's `SimultaneousGroups` and `FarDeleteGroups` entries follow ([format notes](../formats.md#sub-modules-and-what-runs-a-boss-room)). In the game (owner, 2026-11-30), the temple's room with both groups in Hyrule Field: the warp pad worked; the boss did not appear on a save past it, so the fight is untried.

## Order of work

1. **Recipes and discovery** in `Forge.Import`/`Forge.Project`, with synthetic tests and a command that prints a building's parts.
2. **Stamp and export** (built and played 2026-11-30): sources read from the dump, parameters, link rewrite, presence choice, marker nodes, whole logic groups.
3. **Dock** (built 2026-11-30, [below](#the-dock)): prefab list, part tree with checkboxes, thumbnails, batched import.
4. **Collision gaps**, one refusal kind at a time. Could move ahead of 3 if solid buildings matter more than browsing.
5. **Groups, rails, schedules, attached mod files.**

## To learn in the game before relying on it

- Frame rate with a whole furnished house. One placed whole in another map worked.
- Whether a copied bed needs its group, or its links alone. With both, as Forge writes them, it worked.
- Whether a character copied with its anchors follows its day.
- Whether an `IndoorAreaBox` brought along changes sound, camera or lighting indoors, compared with a house placed without them.
- Frame rate with a few furnished houses added to one map.
