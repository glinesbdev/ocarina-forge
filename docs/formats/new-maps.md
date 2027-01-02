# New maps

Found on 2026-12-09 with a local test mod on Longshot's `mod-api` build `6c06d9810` (Windows 10), the owner playing.
A copy of `LostWood_Adult` named `ZzForgeWoods_Adult`, entered from Kokiri Forest (adult), loaded and was changed.
The research and every step are in `docs/research/custom-maps-and-models.md`; Forge's feature is in [godot-project.md](../features/new-maps.md#new-maps).

**What makes a map.**
A row of `RSDB/GameBancInfo.Product.111.rstbl.byml.zs` (80 rows: `__RowId`, the map's name; `BancMain`, `Work/Banc/Scene/<folder>/<map>.bcett.json`; `SoundSceneryName`), and files named for the map:

- `Banc/<folder>/<map>_Static.bcett.byml.zs` and `_Dynamic` (each with `FilePath`, the `BancMain` path);
- `Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml` (`$parent`, `Banc.Main`, `BakeUSD`, and the rest; what is not set comes from the parent, the terrain among it);
- `Phive/StaticCompoundBody/<folder>/<map>_X<i>_Z<j>.Nin_Ounce_NVN2.bphsc.zs` (collision tiles), `Phive/NavMesh/<map>`, `Phive/VolumeStats`, `PreComputedCulling/<map>/`, `Bake/Light`, `Bake/Scene/<map>_G_*`, `Bake/Probe/Scene/<map>/`, foliage, `Game/BakeSceneLayerConfig`, `Game/VolumeStatsAABB`: 136 files for `LostWood_Adult`;
- an entry under the map's name in the dictionary files of `Banc/BancBasedResource/`: `StartPos` (every start point by name: without it Link fell through empty fog), `MapParam`, `LocationArea`, `GmdReset` (`NoEscapeRangeArea`, `AlternativeAnchor` and `StaticGameDataArea` have none for the Lost Woods).

**Whose name a folder has** (read on the dump, 2027-01-01).
`<folder>` above is the map's area, the one in its `Banc.Main` path, and may hold several maps (`Market` has `Market_Child` and `Market_Adult`).
It is so in `Banc/`, `Phive/StaticCompoundBody/`, `Phive/VolumeStats/` and `Foliage/Placement/Scene/`; the folders in `PreComputedCulling/` and `Bake/Probe/Scene/` have the map's own name.
15 maps are called the same as their area, all of them dungeons, castles or the Chamber of Sages (`IceCavern`, `ForestTemple`, `BottomOfTheWell`, `HyruleCastle`, ...).
A copy keeps the area's folder there too: Forge once named it for the copy, and the game, which looked in the folder of `Banc.Main`, found no placements and no collision; Link fell for ever behind a black screen (owner, 2027-01-01).
In the area's folder the same copy had its floor, doors, chests and enemies (the same day).
A plant file has two names, `<map>.<plant scene>.<kind>.flnt.zs`: the second is the `FoliageScene` of the parameter file, which a copy keeps, so only the first is the copy's (Longshot's own content call names them so).
What only has the name inside its own (`Obj_IceCavern_Door_A_01`, its model and sounds, and the ground's tiles) is not the map's: it is found by its own name and is not copied.

Files the placements name by path (logic modules under `Logic/`, terrain through `TerrainSceneName`, world manager, minimap and render textures) stay the game's and are shared.

**Saves record a map by its row's place.**
A typed patch's `rows` `add` puts a row at its sorted place.
A row named `ForgeTestStage` (between `Dodongo...` and `KokiriForest...`) made a Kokiri Forest save's Load screen offer only Delete, marked corrupted; renamed to sort after every row (`Zz...`), the same save loaded.
A new map's row must always come last.

**Entered by an exit.**
An exit's `Dynamic/NextBancParamNameChild` / `Adult` set to the new name (a typed `placements` `set`) leads to it, with the start point named as before.
Dream World stages (`DarkLinkStage`, `EnemyMuseum`) are black through a door, the game's own as much as a copy: they are entered by sleeping in a bed (`LinkSleepInBed`).

**Left by an exit: what fires it.**
An exit (`FieldAndDungeonEntranceEventRequestActor`) has no shape of its own: its pack holds an AI (`BancChangeEventRequest`) and blackboard settings, no Phive shape, and the map's compound has no body for it.
The player sets it off by walking into an `Area` (a box: its `Scale`), which an `AiGroups` entry ties to it (`Logic/Module/Common_FieldDungeonEntranceSet/Common_FieldDungeonEntranceSet_bad1.logic.module.ain`, `References`: the area and the exit, nothing else).
Market's exit to Hyrule Castle (`0xf49d9a2b2f5510eb`) stands at y 112, its area (`0x905d7331a7f1f607`, scale 5.5 × 5 × 11) at y 99.7 on the road below.
The exit also links to two `DestinationAnchor`s (`FieldDungeonEntranceGo`, where the player walks on leaving; `HorsePos`), and a `ChangeBancBeforehandAnchor` links to it (`LoadRadius` 50: the next map loads beforehand).
A blank map that kept the exit but none of these: walking where the exit was moved to did nothing (owner, 2026-12-15).
So a blank map keeps, for each exit, its anchors, that anchor and the group with its area, and Forge shows the area under the exit so it moves with it.
With them kept, and the exit and its area moved into a Well room in a blank Market, walking into the area led to Hyrule Castle (owner, 2026-12-15, Longshot `main` 4c0213675 test build).

**Every exit of the game** (read on the dump, 2026-12-26): 161 placements, all in `_Static` files, each naming a map for both ages and a start point.
151 are in a group of that logic file, whose two `References` are the area and then the exit, with `Id` and `Path` always `Area_6674` and `FieldAndDungeonEntranceEventRequestActor_57cf`.
Those are fixed names, not made from the placements' hashes: they are written in the logic file itself (`Logic/Common_FieldDungeonEntranceSet_bad1.logic.module.ainb`), which finds its two placements by them.
With names made from the new placements' hashes instead, walking into the area did nothing (owner, 2026-12-26, `nightly-1947`).
The same pair is in the map's `SimultaneousGroups` and `FarDeleteGroups`, which hold hashes alone.
The other ten, in `FinalBattleField` and four Dream World stages, are in no such group and have no area.
Seen from the exit, which looks into the map, the middle values are: the area 13 metres lower and 3.25 behind, 5 × 4 × 4.5 in size; `FieldDungeonEntranceGo` 4.3 behind the area; `HorsePos` 8.25 before it; the start point 9.9 before it, all three on the ground.
51 have no `ChangeBancBeforehandAnchor`, so an exit can do without.
Doors, shops, houses, grottos and holes use none of this: they change no map.
Forge's new exits are written so; in Kokiri Forest, with the patches applied by the builder of `nightly-1947`, a new exit had the same keys, links and list entries as the map's own, and walking into its area left the map (owner, 2026-12-26).
What differs: the game's placements have `SRTHash` and `Phive/Placement/ID`, and new ones get neither.
All 4,820 `Area` placements of the game that were counted, exits' boxes among them, also have a row in the map's collision file that says they have no body, and new ones have no row.
An `Area` makes its own sensor from its pack (`Phive/RigidBodySensorParam/Area`), as a pot does, and new pots work without a row.

**Arriving: what lifts the loading screen** (read on the dump, 2026-12-26 and 2026-12-27).
After a map change that an event asked for, two things alone lift it (`Sequence/AfterChangeBanc.module.ainb`): an event that starts in the new map, or the events' own black screen (`EventFade_00`) being fully up.
The one that starts is the trip's `BootEventName`. When that is empty the game asks for the map's own (`BootEvent` of its `GameBancParam`), as it does for every save that is loaded.
None of the game's 80 maps sets `BootEvent`, so that is a default of the game's code; it is most likely `DefaultBootEvent`, which no trip names (not confirmed).
A trip that names none and is the last step of its event was seen opening its map (owner, 2026-12-27, `nightly-1947`, after loading a save).
A map opens behind the loading screen, and the arrival event is what waits for that screen to clear (`UISystemActor.EventWaitCloseLoadingFade`, the last step of `Dm_SY_BancChangeArrive`).
The game asks for that event with a starter: the `FieldAndDungeonEntranceEventRequestActor` of the arrived map whose `Name` is the start point's (`Sequence/AfterChangeBanc.module.ainb`; `Dm_SY_BancChangeGo` hands the start point's name on as the starter's).
The `StartPos` placement is not the starter.
Without such an exit the graph waits 120 frames and then asks for the event with no starter, but in the game the screen stayed black: a new map with a start point `FromForest` and no exit of that name opened, its sounds and the menu could be heard, and nothing showed (owner, 2026-12-26, `nightly-1947`).
Every arrival of the game's own exits has one: 309 of 309, counting each exit once for each age.
It is most often the exit that leads back, 14 metres from its start point in the middle case and 25 at most.
Where no way leads back the game places one bare, in the `_Dynamic` file, 5 metres above the start point: a `Name`, `Dynamic/IsNoDisplayMapIcon`, and no destination, link, group or area (`FinalBattleField_Entrance`).
Of the 370 named start points in the game's table 225 have no exit of their name, and no exit leads to them: events take Link there, and the one looked at names a starter itself (`SubEvent_AllBossBattle`, `DreamRematch` in the boss stages).
A name can have more than one placement: `Market_Child` has two `StartPos` named `EntrancePos`, 90 metres apart, and its row in the table is the second (read on the dump, 2026-12-26).
Forge adds such a bare exit for each start point that a project adds, for each that one of its exits leads to and that has none, and for one whose exit was taken out (`Arrivals`).
With them the same map showed, and Link went in, back out by its own exit to an added start point in Kokiri Forest, and in again (owner, 2026-12-26, `nightly-1947`).

**Changed like any map.**
In the copy: added `Obj_Pot_A_01` placements drew and broke; unbaked mushrooms removed were gone; a removed baked piece (`Land_LostWood_WoodTunnel_A_01`) **stopped being drawn**, the cliff behind it showing (so the lighting bake does not draw pieces of itself), its collision staying in the tile; an added copy of a baked piece (`Land_Kokiri_Rock_B_01`) drew only without `Bakeable` (with it, nothing showed), had no collision, and was solid once `BakedCollisionCopy` gave it the original's body in the copied tile.

**A map's dungeon** (read on the dump, 2026-12-17).
Small keys, and the map, compass and boss key, are counted per dungeon.
The game finds a map's dungeon through its parameter file (`Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml`), whose `DungeonParam` names a file of `Scene/Component/DungeonParam/` (24 files) as `Work/Scene/Component/DungeonParam/<name>.game__scene__DungeonParam.gyml`.
A parameter file may leave it to its parent (`$parent`, as `DeathMountainCrater_Adult` does to `_Child`).
A dungeon file holds `TargetGameData`, the murmur3 hash of the dungeon's name (`BottomOfTheWell` 996379930, `GerudoFortress` 3425387737), `RoomParam`, one entry per room (`Label`, `RoomStep` with Navi's hints, `IsHintEmpty`, `IsBossRoom`, `EnvParamFile` naming a `DungeonRoomEnvParam` for the room's lighting, `EnvConditionParam`, `LoopEvent`), and `IsFieldData: true` for a field map's (`GerudoFortress_Adult`, whose keys count; `KokiriForest_Child`, `ZoraDomain_Adult` and others, with no `TargetGameData`, for the room lighting alone; `DreamWorld`, the boss-rematch stages').
Placements name their room by `Dynamic/DefaultDungeonRoomIndex` (532 kinds of placement carry it) and by `DungeonRoomArea`; the pause map's rooms are `DungeonRoomCenterAnchor`, `DungeonRoomIdAnchor` and `DungeonAreaCenterAnchor` placements.
The maps with a `DungeonParam`: the nine dungeons, `BottomOfTheWell`, `IceCavern`, `GerudoTrainingGround`, `InsideGanonCastle`, `FinalBattleField`, `GerudoFortress_Adult`, the field maps above, and every Dream World stage (`DreamWorld`).
Of these only `FinalBattleField` counts keys and has no door or chest of the game's that uses them, so Forge gives it to a new map as a dungeon of its own ([the doors of dungeons](dungeon-doors.md)).
`Market_Child` has none.
Beside it, the game's dungeons set in the parameter file `AreaIndex` (a number per area, 2 for the Well), `BaseLocation` (a row of `RSDB/Location`, whose `Category` and `DisplayType` are the hash of `Dungeon` for a dungeon; it is the location the map shows), `WorldMapLocationType`, `AgonyStoneReactType` and `EnvSetName` (`Dungeon` for every indoor dungeon).
`LocationArea` placements hold only `Dynamic/Location` (the dungeon's name in the Well); no placement names a dungeon for its keys.
The same entries are rows of `RSDB/DungeonParam.Product.111.rstbl.byml.zs` (`__RowId` the file's name; 14 have a `TargetGameData`).
`Game/AdjacentRoomsInfo/<dungeon>.game__AdjacentRoomsInfo.bgyml` lists, for 14 dungeons, which rooms touch (`From`, `To`).
Gerudo Fortress, a field map whose keys count, has no placement with a room number and no room areas.
Seen in the game (owner, 2026-12-17): in a copy of `Market_Child`, a chest holding `Item_Dungeon_SmallKey` played its get scene and the log said it granted the key, but no key count rose.
With the map's `DungeonParam` set to the Well's own entry, the pieces of the Well room prefabs placed in it (room numbers 1 and 3 to 12; the Forest Temple room's 29) did not appear, chest and enemies with them, and the light changed: the game makes a placement with a room number only in its room's reach, which a map without the dungeon's room areas never is.
A `DungeonRoomArea` placement has no `Dynamic` settings, so where its room number comes from is not known.
Forge's new maps get a field entry of their own instead (`docs/features/new-maps.md`, "Its dungeon"): with it, in the owner's run of 2026-12-17, the pieces came back, the chest's small key counted toward the Well (the count showed it) and opened a locked door in the map.
Which of the entry's file and its table row the game reads is not known; Forge writes both.

**A new map's place** (read on the dump and seen in the game, 2026-12-17; research notes `docs/research/new-map-identity.md`, untracked).
Where the game says Link is comes from three things, none of them `AreaIndex`:

- **Places** are the 36 rows of `RSDB/Location.Product.111.rstbl.byml.zs`, keyed `Work/Location/<place>.game__location__Location.gyml`; no pack holds such a file, the row is all there is.
  A row has at most `Category` and `DisplayType` (the hash of `Dungeon` on 13), `IsShowLocationUIFirstTimeInDemo` (33 rows; not Mirage Desert, Inside Ganondorf's Castle, the Lost Woods) and `HasDisplayTypeForAdult` (the Market).
  A place's name is the label `<place>` of `LocationMsg/Location.msbt` ("Market" is "Hyrule Castle Town").
- **Area zones** are `LocationArea` placements in a map, each with `Dynamic/Location` (the place's name, `Market`), a box (`Scale`; no body in the collision file: the sensor comes from the actor's own pack) and sometimes a `Presence` (the Market's appears only once `HavePlayedEvent.Dm_HrlCastle_0005` is set).
  The map's entry of `Banc/BancBasedResource/LocationArea.byml.zs` lists them again (`LocationName` the row path, `PointDataList` their ids).
  A map's parameter file names its default place, `BaseLocation`, on base maps only (an `_Adult` map has its parent's; boss rooms have none).
- **What the player sees.**
  The save list's caption is `CaptionData.LocationName` (a `String64` in the save, not an enum): the zone the player stands in, else the map's `BaseLocation`.
  Seen: a blank Market copy with a zone named `ZzForgeTown`, a new row and a new label "Forge Town" saved as "Forge Town"; with the zone set to `LonLonRanch` and then `DesertColossus` (with `BaseLocation` still `ZzForgeTown`) it saved as those.
  The zone's logic (`AI/LocationArea.root.ainb` in `Pack/Actor/LocationArea.pack.zs`, read with `AinbFile`) calls `OneShotRequestOpenLocationUI` with `IsSmallSize` and `IsRequestedByArea` while the player's body touches its sensor (layer 2), with `IsNeedOpenUI` = not (`QueryIsShowLocationUIFirstTimeInDemo(Location)` combined, by a `QueryGenericMultiBool` of mode 1, with not `IsVisitLocation.<Location>`), and `OneShotRequestUnregisterLocation` on leaving; it sets no flag.
  The big card of a first visit is in each place's first-arrival scene (`Dm_<place>_0000` flows call the location UI), which sets `IsVisitLocation.<place>`, a struct of exactly the 36 places, so a new place has no visit flag.
  In those runs no card showed, in a zone around the start point or crossed on foot, and `IsVisitLocation.DesertColossus` was never set.
  Hence a new place's row is given no settings, so the zone does not wait for a first-visit scene.
  **Seen (owner, 2026-12-17, run 6, bridge watching):** with a row of no settings (`{ "__RowId": ... }`, a `rows` `add` with `value`), the zone `ZzForgeTown` (centre (-34.9, 100, 40), `Scale` 200 x 200 x 20) showed the card "Forge Town" when the player walked from the start point at z 61 to z 57: so a zone's `Scale` looks like half its size, as Phive boxes are.
  And with Forge's export (run 9): the zone, without its `Presence`, at the start point (scale 1176 x 8 x 402) showed the card on arriving, the player standing still: a card shows on arriving inside a zone too.
  The runs without a card were a row with `IsShowLocationUIFirstTimeInDemo` (runs 1 to 5) and the Market zone's `Presence` on a save that had not played `Dm_HrlCastle_0005` (run 8).
  <a id="visited"></a>**The pause menu has a map of a place only once its mark is on** (owner, 2026-12-30, nightly-2083): with `IsVisitLocation.KokiriForest` set by a mod and nothing else of Link's first morning played, the forest's map was there, with the mod's marker on it.
  Kakariko Village, where a mod's trip had taken Link, was "???" in the same game, its mark being off.
  A new game that starts elsewhere, `world.travel` and Longshot's own teleport all leave out the scene that sets it.
  With the mark set by Forge as a trip ended there, the village's map was there too, with the mod's marker on it (round 7).
  The three places without `IsShowLocationUIFirstTimeInDemo` have no such scene, and their mark comes with the card of their zone: a save made after trips to the Lost Woods, Kakariko Village and Hyrule Field, by a mod without this, had the mark of the Lost Woods alone.
  In all 80 parameter files a map's name without `_Child`, `_Adult` and `_Alternative` is its place, for every map that has a mark; boss rooms have none.
  Beside the menu, the marks are read by the zones' cards, three logic modules of Hyrule Field, a line of Navi's about the Market, and the scene in the Temple of Time.
- **`AreaIndex`** (0 to 30 in the parameter file; shared by both ages of a place except the Market, 23 child and 22 adult; 1 for all of Hyrule Castle and Ganon's Castle; 0 for boss rooms, Dream World stages and `SageRoom`) is what the game stores as `System_CurrentBancIndex` on arriving (watched: 23 in a Market copy; an unnamed int `0x37c3f735` took the previous map's, 20).
  No data file reads it and no save array has 31 entries; what uses it is in the code.
  A new map keeps its source's.
- `IsRaffleRichardAppearPos` (on `Market_Child` and one more) makes the game draw where Richard, the Market's dog, appears: a Market copy set `SubEvent_FindRichard_RandomAppear_03` on arrival.
  No new map keeps it.
- Also per place, not changed by Forge yet: `WorldMapLocationType` (the hash of a world-map spot's name, `Market`, `Field`, `Village`; one drawn into the map screen's layout), the pause map's entry in `Game/MapMenuInfo/MapMenuInfo.game__ui__MapMenuInfo.bgyml` (maps by `BancName`, their pictures, the warp-song markers; a new map is in none), `MapParam`'s collectible markers, `SoundSceneryName`, `SariaSongPlaceMessageChild` / `Adult` (Saria's line about where Link is).
  A copy also keeps its source's placement ids, so its chests and Gold Skulltulas (`IsTreasureBoxOpen.<id>`, `IsGoldSkullDead_<id>`) are its source's.

Forge's new map with a place of its own (`NewMapSource.Place`): `BaseLocation` and the zones (and table entries) that named its source's place name `<map without its age>`, without the source's `Presence`; the export adds that row with no settings (`patches/forge-new-maps-places.json`) and its name in every language archive that has `LocationMsg/Location` (`patches/forge-texts/<archive>/LocationMsg.Location.places.json`).
Every map shows its zones as markers (`Actors/<area>/Places/Zone_<place>_<hash>`), moved and scaled like any placement.

**Maps with no terrain** (their parameter file and parents name no `TerrainSceneName`): `Market_Child`, `Market_Adult`, `ForestTemple`, `WaterTemple`, `ShadowTemple`, `InsideTheDekuTree`, `InsideJabuJabuBelly`, `GanonCastle`, `InsideGanonCastle`, `SageRoom`, `CrumblingGanonCastle`, and Dream World stages.
Such a map is all placed pieces.
`InsideTheDekuTree` still has ground, which actors bring (**Terrains that actors bring**).

**Sinking a whole tile.**
Moving every instance of a compound down by one distance and every box of its search tree by the same keeps the file valid: no box changes size, so no node needs another.
Forge's `CompoundFile.Sink` does this for a blank map (10 km down), but for the bodies of the placements the map keeps: KeroJester's map notes say an area takes its trigger from its body, as music zones' areas did not play on new maps, but no `Area` of the game has a body there (**Every exit of the game**).
With some bodies kept, the sunk instances' leaf boxes move and every inner node is made again from its children.
Played on 2026-12-14 (below): a blank Market with its bodies 10 km down, outside the ±1000 m world box, plays.
A piece of the source map placed in its blank map again (a prefab of Market in a blank Market) takes its own sunk bodies, moved to where it now stands: bringing them from the game's file instead failed for `Land_HrlCity_Shop_Inside_C`, whose `hknpConvexShape` was then refused, and the shop had no floor (owner, 2026-12-15; such shapes are brought since 2026-12-27, [how](collision-edits.md#bringing-a-shape-from-another-maps-file)).

**A new map made on the player's PC** (Longshot nightly-1542 `8517336a`, 2026-12-15; owner's run, Forge's **Share new maps**).
Longshot's `alias({ from, to })` in a content module serves one of the player's own game files at another path: at the start the content stage copies it into `modcache` (log: `content: 87 alias (its module run, made now)`), and it is then one of the mod's RomFS files.
**Typed patches apply to such a copy** as to a file the mod ships: the blank map's placement file was served "made of the mods' copies", with no op left out.
Facts that matter:
- A start where the mod still waits for a permission (`content.add`) runs no content module, so it makes no copy: every patch of those paths is dropped ("is in no file, and no pack carries it"), and the map, missing its placements, never finishes loading.
  The grant is saved in `profile.json` (`"granted": ["content.add"]`), and the next start makes them.
- A mod's patch files apply in the byte order of their paths, folder by folder (`add_patches`, `game/crates/api/src/loader/mod.rs`: each folder's entries sorted by name, depth first), so `patches/00-...` comes before `patches/Banc/...`.
  A `set` of a whole list applied after another patch's `add` to that list (`.../-`) replaces what it added.
- An asset patch (`.lspatch`) applied only to the game's own file at the same path in that build.
  From v4.2.0 it also applies to an `alias`'s copy ([how](longshot-patches-and-manifest.md#a-binary-patch-of-a-game-file-lspatch)), so the changed collision file of a new map is a patch now.

**Static layers** (KeroJester's map notes, §80j, §86): a static placement is drawn only through its row in the compound file (not checked here), and one static placement without `SRTHash` hides the whole static layer.
**The game did not show the second (2026-12-16):** a blank Market's static file held 186 new placements without `SRTHash` (areas, anchors, shutters, water planes, enemies) beside the Well room's, which had a row; the room drew, was solid and its water lowered.
The dynamic layer takes anything.
Forge's export puts a new placement bound for a static file in the dynamic one when it gets no row in the baked collision, unless it is linked or grouped with the static file's.
