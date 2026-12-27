# Adding, moving and removing baked collision

### Added bodies for new placements

With **Copy baked collision** on ([export](../features/export.md#export-a-longshot-placement-mod)), `Forge.Import/Scene/BakedCollisionCopy.cs` gives a new placement bodies, through `CompoundFile.cs` and `CompoundImport.cs`.
It makes no shapes.
For a copy of a placement that has bodies, it takes the file covering the new position, and there the copied placement's bodies, or else those of a placement of the same actor, provided all of them there have the same shapes, flags, and materials and stand at their actor.
A newly placed actor of a map that places it gets collision only when every placement of it there has some.
Where the destination file has no placement to copy, the shape is [brought from another file](#bringing-a-shape-from-another-maps-file).
It refuses a source whose row has bytes past the `SRTHash` (a group) and any file that breaks a rule above.

For each new placement it appends an actor row (its hash, `SRTHash` the low 32 bits of the hash, which the added placement is given too), rebuilds the lookup, appends a body record per source body (same flags and materials) and an instance (the source's bytes with the new transform, flags, shape tag, and leaf node), and updates the counts.
A box goes into the leaf node whose boxes grow least.
A full leaf node is split three and two: into its parent when that has a free box, else below itself.
Heights, leaf counts, parent boxes, the compound's box, radius (only raised), shape-key sum, and instance bits follow.
The leaf box is the box around the source box's corners under the new transform, so a turned copy's box can be larger than a new bake's.
The file grows; current Longshot sizes its resource table from the files it serves (`docs/modding/files.md`, "The resource size table"), so the export does this for `mod.toml` mods only.

Checked without the game on 2026-11-30:

- All 1,772 files read and written back with no change were the same, byte for byte.
- 43,006 bodies added to the 244 files that have any, and 10,470 added through the export's entry point to 190 files (a duplicate 1 m off of up to 60 baked placements in each bank, and a few new placements), passed a separate Python reader that checks the rules above and that every earlier row, body, instance, leaf box, shape, and untouched section is as it was.
  Of 8,209 asked for in the second run, 61 were refused: 35 with nothing to copy in the covering file, 21 from a group, 5 whose actor's collision differs.
- Trees grew by at most 8 levels in the first run, where hundreds of copies crowd a few places.
- A Market project generated from the dump, both banners duplicated 3 m along X in its `Actors.scn`, exported headless with `--copy-collision`: two `add` ops with their `SRTHash`, a `Market_Child` file 528 bytes longer whose two new bodies passed the same Python reader at those places, and `longshot-builder mod check` (`mod-api` build) with no problems, only its warning about a game file in `romfs/`.
  The packed file's zstd frame states its unpacked length, which Longshot's size estimate reads.

**First in-game result** (owner, 2026-11-30): a tree duplicated in Hyrule Castle (`Land_Kokiri_Tree_A_01`), exported with the option on, was solid, and the player could not walk through it.
The mod held a changed `HyruleCastle_X4_Z3` file.
So the game took a grown file and a body added to it, and the copy did without `Bakeable` here.
It stayed, with full collision, after leaving the map and coming back.
Open questions: whether anything outside this file counts bodies; whether any actor needs `Bakeable`; what happens at a tile's edge; and new asset-library actors, whose bodies are not yet tried.
The records of water planes, which the file keeps by placement hash, are not copied.

**A library actor baked elsewhere** got nothing at first (owner, 2026-11-30): `Land_LonLon_House_A_01`, added to Hyrule Castle from the asset library with **Copy baked collision** on, had no collision.
Its home placements (Hyrule Field, dynamic file, both ages) are `Bakeable` with baked bodies; the castle's files hold no such shape, and the export wrote a plain `add` (no `Bakeable`, `Phive`, or `SRTHash`).
Forge says nothing in this case: with no placement of the actor in the destination map, `BakedCollisionCopy` skips it without a warning.
The dump does ship the actor's own shapes (`Phive/Shape/Dcc/Land_LonLon_House_A_01__{Physical,Airwall,StairSlope,StairStep}.Nin_Ounce_NVN2.bphsh.zs`); whether the game can be made to build collision from them at run time is not known.
A building is several placements: `Land_LonLon_House_A_02` and `Land_LonLon_Interior_A_26` share the house's origin there, with more props, interiors, and two static doors around it.

### Bringing a shape from another map's file

Worked out on 2026-11-30 from the dump, with a prototype kept outside the repository.
**It worked in the game** (owner, the same day): the house added to Hyrule Castle was solid to the player and to an added enemy, its walls could not be walked through, and the doorway stayed open.
It stayed so after leaving the map and coming back.
The export does it since the same day (`CompoundImport.cs`, `BakedActors.cs`).
Longshot's modding docs at `e58f22d68` were searched first: nothing there gives an added actor collision, and `content.md` says nobody can make baked collision yet.

- **Which placements are baked.**
  Over every placement file: 57,878 placements are baked and say `Bakeable` true, 24,632 are baked without the key, 31,349 are neither, and 6,975 say true without a body.
  Of 5,122 actors baked somewhere, only 10 also have a placement without.
  So being baked goes with the actor, and `Bakeable` does not decide it.
  What makes the game skip an actor's own shapes was not found.
- **Compounds match by layer.**
  A body's flag bytes at `+0x04` and `+0x05` name its compound.
  `HyruleField_Child_X7_Z8` and `HyruleCastle_X4_Z3` both have compounds for the house's layers (0/6, 0/7, 0/8).
  Their type tables are byte for byte the same for 6 and 8 and differ for 7, so item type numbers are mapped by type name.
- **A mesh shape is a block.**
  It runs from its offset to the next shape an instance places, and holds all its items: the mesh, its tag table, tree, sections, primitives, and bytes.
  The house's four blocks are 62,768, 1,744, 992, and 832 bytes.
  Nothing refers into one from outside but its instance.
  Out of one, a single 4-byte word reads as a distance to an item, inside vertex bytes, taken as chance.
  Nested compounds do refer outside their blocks, and most shapes with a mass do.
- **A shape's mass is written later.**
  Of the 17,948 shapes that the game's bodies use, nested compounds aside, 910 refer outside their blocks, all of them `hknpConvexShape` (of 1,025), and all to one thing: the entry of their properties (`hknpShapeProperties::Entry`, `+0x00`) names an `hknpShapeMassProperties` that stands after one or more later shapes.
  Nothing is shared: the files have 4,458 of these entries and as many masses, 64 bytes each, with no reference in them.
  A brought shape takes its mass along, put right after its block, and the entry's distance is written anew.
- **Materials go along.**
  A body's run of entries in the two material sections is appended to the destination's, and the seventh and eighth counts at `0xC510`, which equal those sections' lengths over 16, grow with them.
- **The prototype** appends the block to the destination compound's data, at the same offset modulo 16, and its item records to the item list, then adds the body as [for a copy](#added-bodies-for-new-placements).
  It gave the added house its four bodies in the castle's file, which held a duplicated tree already: the file passed the strict reader, the 444 earlier bodies were unchanged, the brought bytes and items matched the source's, and `longshot-builder mod check` found no problems.
- **In the export**, the donor of a copy is the placement copied; of a new library actor, one of up to six of the game's placements of it, looked for in the file covering each, whose bodies stand at their actor.
  A shape is taken as its block up to the next item that is a shape, and refused when an 8-byte word in it, outside the raw data items (`hkUint8`, mesh primitives, quantised tree nodes, a hull's edges, masses), reads as the distance to an item outside the block that is not its mass.
  Counting the raw items too refused the house itself, by chance bytes among its vertices.
- **Checked** on 2026-11-30: the export of a copy of the owner's project gave the house the same shapes, materials, flags, and transforms (to seven digits) as the file tried in the game.
  150 baked actors into each of Hyrule Castle, the Market, and Kokiri Forest: 135, 142, and 136 added; the others refused for a nested compound, a convex shape whose mass stands outside its block, a missing layer, or a type the destination does not describe.
  Each written file passed the strict reader with its earlier bodies unchanged.
  Only the one house has been tried in the game.
- **Checked again** on 2026-12-27, with the masses: every shape of the game brought into the Market's file, the Deku Tree's and the Forest Temple's, written, and read back the same as in its own file.
  Into the Market's, 893 of the 1,025 convex shapes could be brought, 52 before; the Market's types do not describe the rest.
  Not seen in the game yet.
- **Open:** a layer the destination file has no compound for; shapes other than meshes; a shape that reaches past the destination tile; what the material entries mean.

**A furnished house, copied by hand** (owner, 2026-11-30): 11 placements of the child Lon Lon house pasted from Hyrule Field into Hyrule Castle in Godot (the three meshes at its origin, both doors and their hinges, both beds, two barrels), under one parent turned 165 degrees, and exported with **Copy baked collision**.
All were `add`s without `Links` or groups; the nine with baked collision got `SRTHash` and bodies.
In the game, everything the owner tried worked, collision and the doors among it.
The front door carried its `CheckEventNameIndoor` (`Minigame_FindOutCucco_CheckDoor`) into the castle.
Not reported: sleeping in the bed, or how sound, camera, and light are indoors without the indoor areas.

### Gaps in moving, seen while reading this

Not changed.
A moved instance keeps its flags byte, so a move that first gives an instance a rotation or a scale leaves the bit for it clear (11,768 instances have no rotation bit and 65,981 no scale bit).
A move also leaves the compound's own box as it was, so collision moved outside it may be missed.
Neither effect was watched in the game.

### Removed placements keep their baked collision

Seen in the game on 2026-11-29 (`mod-api` `816d23549`, Windows): a mod removed `Obj_GanonCastle_TatteredFlag_A_01` `0xab4748203f1f787b` from `Market_Child_Dynamic`.
The banner was gone and the player still hit it.
`Phive/StaticCompoundBody/Market/Market_Child.Nin_Ounce_NVN2.bphsc.zs` has a row for that hash with one body (526), and nothing else is placed there.
That file has 1199 actor rows, 469 with bodies.
A row's `SRTHash` differs from the placement's for many placements in both kinds of file (4,593 of 11,482 dynamic and 1,333 of 3,161 static ones with bodies, over all maps), the banner's among them, so a differing `SRTHash` does not by itself switch a body off.

266 placements with a `Presence` condition have baked bodies, such as gossip stones that disappear, rubble in the Shadow Temple, and conditional air walls (`FldObj_AirWall_Npc`).
That suggests the game switches a body off while its placement is not present.
**Confirmed in the game the same day:** with the banner given a `Presence` on a new flag that is never set in place of the `remove` (`ops` `add` `Actors/73/Presence` with `FlagName`, `IsCheckLazy` false, `IsNegation` false, and a `flags` `add` of that bool flag to `GameDataList.Product.110`), the banner was not there and the player walked through its place.
All 2,793 `Presence` values in the dump's map files are `{ FlagName, IsCheckLazy, IsNegation }`; with `IsNegation` false the placement is present while the flag is set.
Not tried in the game: replacing the condition of a placement that already has one, an actor in a static file, and hiding more than one.

### Moved placements keep their baked collision

Reported from the game on 2026-11-29: the two Market banners moved by a mod's `placements` `set` of `Translate` were drawn at their new places, and Forge's export had warned that the bake stays.
Checked the same day on a scratch copy of `Market_Child`'s file, without the game:

- It holds 1199 actor rows, 605 bodies, and 7 compounds (423, 28, 28, 78, 1, 35, and 12 instances).
  Banner `0xab4748203f1f787b` is body 526, instance 402 of the first compound; `0xf528af4adf2d3ba5` is body 527, instance 403.
  Each instance's position equals the placement's `Translate`.
- The Python patcher in Git history (`a6e425e^:ocarina_forge/formats/phive.py`, `patch_compound_transform`, see [`collisionFollow`](#what-collisionfollow-writes)) moves both instances and refits the tree.
  The file keeps its length and about 20 bytes change for each banner.
- A mod carries a binary patch of the file, `romfs/<path>.lspatch`, on Longshot v4.2.0 or later ([how](longshot-patches-and-manifest.md#a-binary-patch-of-a-game-file-lspatch)), and the whole changed file on older ones.
  Two mods changing one map's file conflict either way.
  At a start with mod files, `mod-api` `816d23549` fits the resource size table itself (its `docs/modding/files.md`, "The resource size table"), so the mod need not ship one.

The Godot export does this since the same day ([Move baked collision](../features/export.md#export-a-longshot-placement-mod)), in `Forge.Import/Scene/BakedCollisionMove.cs`, a C# port of that patcher.
For the two banners its file matched the Python patcher's byte for byte, given the same numbers; from a Godot project, where positions are 32-bit, 42 bytes differ from the game's file.
It recompresses with the dictionary id of the game's file, changes an actor in every file that holds it or in none, and fits a root node that holds leaves itself.
Longshot's `mod check` accepts such a mod and warns that a `.zs` file under `romfs/` must not be shared.
On 2026-11-30 the owner reported that moved collision worked in the game.

### What `collisionFollow` writes

The collision methods below are research notes from the earlier Python exporter.
The Godot export has its `bake` method as **Move baked collision** (see [Moved placements keep their baked collision](#moved-placements-keep-their-baked-collision)), without the `SRTHash` variant or a size table, which current Longshot makes itself.

`srt` is variant B.
A pose move keeps `Hash` and `Phive.Placement.ID`.
Export mints a new `SRTHash`: the CRC-32 of `ocarina-forge-collision-follow-b:` plus the 16-digit actor hash, skipping 0, bumped until no other actor in the banc has it.
Save Longshot mod adds a placements `set` of `SRTHash` (an `add` only when the key was missing).
Build mod writes that same u32 into the banc.
No `.bphsh` and no `.bphsc` is shipped.
The shape is unchanged.
Re-minting the hash is a new value in the data structure, not a new shape.
It does not move the baked row.

`bake` leaves `SRTHash` alone, so a lookup by hash and `SRTHash` can still hit the same row.
Each tile that contains the actor is copied, the instance transform is moved, and that compound's SIMD tree is refit.
Static and Dynamic bancs that share a tile are applied to that tile together.
One starts from the dump, and the next does not overwrite it with a fresh copy.
A tile that does not mention the actor is left out.
A tile that mentions the actor and cannot be patched fails the export, so a half-updated world is not shipped.
The unpacked length stays the same.
The bytes differ, so the size-table entry still grows by 1024 (`align8(old + 1024)`), and the whole table is shipped.
A missing row is an error.
It is not invented.
The frame is recompressed with the dictionary id from the source frame.
`.bphsc.zs` is not in the suffix table, so the id is not assumed to be 1.
A scene with no `StaticCompoundBody` directory warns and does not fail.
An actor that is in no tile is logged.
The class `.bphsh` is not rewritten in either mode.

### Kokiri sign, in game

`Obj_Kokiri_Signboard_A_01` (`KokiriForest_013`, `0x4a13f8880eb01a43`) has both of these:

- An actor-side ControllerSet.
  It follows `Translate`.
  That is why `off` still has collision at the new spot.
- A baked compound row in `KokiriForest_Child_X1_Z2.bphsc`.

`off` moves the mesh and the ControllerSet.
The vanilla bake row stays where it was, and that is an invisible box at the old spot.
`bake` moves that row.
The old spot is clear.
Bake mode is required for this sign.
The sign still felt solid at the new pose because the ControllerSet follows `Translate`.
That did not show that the broadphase had moved.

`Land_Kokiri_House_Outside_B_02` (`0xd471946eaeb8e44f`) is only the front facade, and its collision is bake-only.
In `KokiriForest_Child_X1_Z2` the actor is one compound row, `first = last = 322`, instance 290.
The compound's node array is 222 nodes at file offset `0x243f0`, immediately after the 555 instances.
Instance 290's leaf is node 45, slot 1.
Its world box was `[-12.327, 111.089, 10.580]`–`[-7.840, 115.976, 13.766]`, which overlaps the moved facade by about 0.49 m.
That was the strip that collided.
A refit that treated every `0` in `m_data` as a child index stopped the export with "SIMD tree node has two parents", because empty lanes and the other shapes' trees repeat that sentinel.
With those lanes ignored, the same +4 X move writes the leaf `[-8.3268, 111.0895, 10.5798]`–`[-3.8402, 115.9762, 13.7664]`.
The shape bytes were not rewritten.

`examples/collision-follow-test` generates `scenes/` from the dump on each run and deletes the previous scene yaml first, so an earlier `--id` is not exported again.
That folder is gitignored.
Do not commit it.
The steps, including the house-facade command, are in that example's README.
