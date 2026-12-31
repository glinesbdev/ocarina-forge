# Trigger areas

A trigger area is a box in a map that starts something of your mod when Link walks into it or out of it.
Seen in the game on 2026-12-26 (Longshot nightly-1947): a turned area in Kokiri Forest started its Blocks rules as Link walked in and out.

1. Open a map's scene (under `maps/`) and look at the place.
2. Press **Add trigger area** under **Add to the open map** in the OcarinaForge dock.
   Or use Godot's own **Add Child Node** and choose `ForgeTriggerArea`.
3. Rename the node for the place, such as `Cave mouth`.
   A name starts with a letter and has letters, digits, spaces and `_`, at most 48.
   The map shows it above the box.
4. Select its `Box` and drag Godot's handles to size it.
   Move and turn the area as any node; it stands upright in the game, so turn it about the up axis only.
5. Choose the name where something starts from an area, or where [a marker on the map](blocks-triggers-and-actions.md) is put: in [Blocks](blocks.md), or in a script with `areas.onEnter("Cave mouth", ...)` from `./areas.generated.ts`.

Save the scene, and the area is in the mod: there is nothing to export for the map itself.
An area under `Actors` in a scene that both ages share is in both maps; one in a map's own scene is in that map alone.
An area can have several boxes (more `CollisionShape3D` with a `BoxShape3D`): Link is in it when he is in one of them.
Two areas of one map with the same name count as one, and both say so.

**Where Link is** is the place of his feet.
A box that starts at the ground holds him; one that floats above it does not, however tall he is.
He is also told to be in an area when the map loads with him in it, and out of it when the map goes.

A yellow triangle beside the node says what is wrong: no name of its own, a name that cannot be used, the same name twice, no box, no size, tilted.
The Inspector says which rules, cutscenes and scripts have the area's name.

**Music here** has a piece of the game's heard in the area, in place of the map's ([how](music-and-sound.md#a-zone-with-its-own-music)).
An area that is there for its music alone needs no name.

**Where they work.**
In every map that Forge opens: the game's, your own new maps, and dungeons, each of which is a map file of its own.
A house, shop or grotto has its room in the map it belongs to, so an area in it is one of that map's.
The game names a map by its file, and Forge gives the same name, so an area works only in the map it was saved with.

**What is in the mod.**
`mod/.areas/` has each scene's boxes, and `mod/src/areas.generated.ts` all of them with the script that watches Link; Forge writes both when a map is saved and before an export.
A box is written as its middle, half its size and its turn in the map's metres, the same as the game's placements.
Checked on 2026-12-26 with an area on a start point of Kokiri Forest: the box had the start point's own numbers.

Code: `TriggerAreas.cs` (the boxes and the script), `TriggerAreaMaps.cs` (the areas of a scene), `files/trigger_area.gd` (the node), `TriggerAreaInspector.cs`.
Tests: `TriggerAreasTests.cs`, `MapPlacesTests.cs`.
