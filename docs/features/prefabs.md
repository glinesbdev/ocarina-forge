# Prefabs

A prefab is a building with what belongs to it, placed in a map as ordinary actors.
A **recipe** names the game's placements that make it up.
This is part of [the prefab library](../research/prefab-library.md).
**Buildings** in the **Game Library** dock makes recipes, shows their parts to tick, and places them.
One building has been tried whole in the game: the Lon Lon house in Hyrule Castle, where the owner reported on 2026-11-30 that its collision, doors, and sleeping in the bed worked.

A project made before that dock needs a build with this Forge, or its addon refreshed by the builder, to get it.
Close the editor first.

## Make a recipe

In the Game Library's **Buildings**, under **Find buildings**:

1. Choose a map (the open one is chosen to begin with) and **List buildings**.
   The list has the game's maps, as a recipe is made from the game's files.
   With [a copy you made](new-maps.md) of one open, the map it is a copy of is chosen.
   It lists the meshes large enough to be a building, those with a building's word in their name first, with their size.
   The first 40 listed get a [picture](#pictures); the search box at the top of the dock narrows both lists by name.
2. Select one, change its name if you like, and choose **Save**, or double-click it.
   Forge writes `prefabs/<name>.json`, with a variant for each age that has the building where this one stands, and shows it under **Saved**.
   An existing recipe is not replaced.
   Or drag it into the 3D view of an open map: it is saved the same way and placed where you let go ([how](editor.md#dragging-into-the-3d-view)), and one saved before is placed as it was saved.

The same from a terminal, which also says what is in each layer:

```powershell
dotnet run --project godot\Forge.Cli -- prefab D:\dump KakarikoVillage_Child
dotnet run --project godot\Forge.Cli -- prefab D:\dump HyruleField_Child Land_LonLon_House_A_01
dotnet run --project godot\Forge.Cli -- prefab D:\dump HyruleField_Child Land_LonLon_House_A_01 --save D:\project --name lonlon-house
```

1. With a map only, it lists the meshes large enough to be a building, up to 40, those with a building's word in their name first.
   A map is named by its files' shared name, such as `Market_Child`, or by a path `list-maps` shows.
2. With an actor, it prints what it takes to be that building: the placements inside the model boxes of the actor and the other meshes at its origin, and what stands just outside them, in layers.
   `[x]` marks what is chosen to begin with.
   When the map places the actor more than once, add `--placement <hash>`.
3. `--save` writes `prefabs/<name>.json` into the project, with a variant for each age that has the building where this one stands.
   An existing recipe is not replaced.

**It is a guess**, because no game file says what belongs to a building.
Expect neighbouring pieces in, look through **Nearby** for pieces that belong, and check the list.

| Layer | What it holds | Chosen |
| --- | --- | --- |
| Structure | the actor and the other meshes at its origin | yes |
| Furnishing | other drawn pieces, plants among them | yes |
| Fixtures | objects such as doors and beds | yes |
| Occupants | characters, animals, enemies, and a golden skulltula's web | no |
| Pickups | pots, chests, items, goods | no |
| Gameplay | anchors, areas, event requests | when a chosen part links to them, or a `Common_` logic group needs them |
| Nearby | drawn pieces up to 2.5 m outside the boxes, such as barrels against a wall, or a neighbour's | no |
| Surroundings | cliffs, rocks, fences, wheel tracks, meshes wider than the building | no |

A logic group comes along when every member is chosen and its module's name starts with `Common_`, as the bed's does.
Others are named for a map or an event, such as a door shut during a game, and start off.

A recipe holds each part's placement file, hash, actor, layer and whether it is chosen, and which logic groups come along.
It holds no positions, settings or models.
A group is checked again at export: one with a member that is not in the map is left out.
The hidden placements that any listed part links to are listed too, unchosen, so that ticking a character later brings its anchors; a recipe saved before 2026-11-30 may lack some.

## Choose its parts

Select a recipe under **Saved**.
Its parts appear below, by layer and then by actor, each with a [picture](#pictures); the selected one is shown larger.
A part's tooltip gives its actor and where it stands beside the actor the recipe was made around, in metres.

- Tick or untick a part, all of one actor, or a whole layer.
  Ticking a part also ticks the hidden placements it needs, such as a bed's event request, and unticking it unticks them.
  What you ticked by hand stays.
  The dock says what changed along with your click.
- **Logic groups**, at the end, are what run things such as a bed's sleeping, or a boss room and its warp.
  Each line starts with how many of its members are ticked and expands to show what it holds, logic modules among them.
  Ticking a group ticks its members.
  A `Common_` group is added whenever all its members are ticked; any other only when you tick it.
  Every member of a building's group is listed, wherever it stands.
  A line saying **not listed** is from a recipe saved earlier: save the building again to be able to add that group.
- **Untick all**, then tick what you want, to take a single piece, such as one wall.
  A wall is a part only where the game made it an actor of its own: a building's mesh cannot be cut.
- **Save ticks** writes them into the recipe.
  **Revert** goes back to the file.
  **Save as new** writes them as another recipe and leaves this one as it was.
  Ticks not saved are kept until the editor closes, and are what **Add to open map** places.

## Place a recipe

1. A recipe from another project goes in this project's `prefabs/` folder.
2. Open a map scene under `maps/`.
   In the Game Library's **Buildings**, select the recipe under **Saved**, or drag it into the 3D view to place it at once with the choices below as they are.
3. **Variant** is the map's own age to begin with.
   A map both ages share, such as Hyrule Castle, has no age, and shows the recipe's first variant (child, for a recipe saved from a child map).
   What is shown is what is placed.
4. **Keep story conditions** (on) gives each part the condition the game gives its placement (`Presence`), so a part may show only before or after a story event.
   Turned off, parts the game shows in turns are all there at once, such as two beds in one place.
   The box is greyed out when no ticked part has such a condition.
   What a logic group checks, such as how far a quest has come, is inside its logic and is not changed by this box.
5. **Include indoor areas** (off) also places the invisible volumes that mark the rooms as indoors.
   The game test above had them on; whether an interior needs them is not known.
6. Choose **Add to open map**.
   Forge reads the ticked parts from the dump and imports the models they need, a few at a time with a progress bar.
   **Cancel** stops between two steps: nothing is added to the map, and the models imported by then stay in the project.
   Then it adds one node, `Prefab_<name>`, in front of the camera.
   Under it is a branch for each layer, with a model for each part, or a marker for a part that has none: anchors, areas, event requests, and plants.
   Undo removes it.
7. Move or turn the `Prefab_<name>` node to place the building.
   It stands at the middle of the building, at the height of the actor the recipe was made around.
   Delete, move, or duplicate parts as you like; a duplicate of the whole node is a second prefab.
   Save the map.

From a terminal, for a project created by this version, with the map closed in the editor.
`--map` is the map's scene or its `maps/<age>/<map>/Actors.scn`.
The scene as it was is copied to `.ocarina/backups/`.
`--at` is the position beside the `Actors` node; `--age child|adult`, `--indoor-areas`, and `--drop-conditions` are the options above.

```powershell
& $godot --headless --path $project -- --place-prefab lonlon-house --map res://maps/shared/HyruleCastle.tscn --at 40,105,-12
```

**A build that writes the map again keeps placed prefabs.**
When a build, a reimport, an update of Forge, or **Add maps** writes a map's scene and `Actors.scn` again (an older Forge made them, or the other age is added), it first takes out every `Prefab_<name>` node, that is every node with `ocarina_prefab` metadata, from both files, with its position, its turn, and everything under it, parts you moved, deleted, or added included.
After the map is written it puts each one back in the file it came from, under the same parent (the `Actors` node in the map scene, or the root of `Actors.scn`); a name the new scene already uses gets a number.
The build log says so for each map: `generate map res://maps/<age>/<map>.tscn kept 3 placed prefabs: Prefab_A, Prefab_B, Prefab_C (copies of the old scenes are in .ocarina/backups/<date-time>)`.
If a prefab cannot be put back, the build reports an error naming the map, the prefabs, and that backup folder; copy them across from there.
Nothing else added by hand is carried over: instances from the actor library, moved game actors, and other edits come back as the dump has them, and stay only in the backup.
A map whose files are current is not written, so its scenes are left as they are.

To list the prefabs in a scene from a terminal: `& $godot --headless --path $project -- --prefabs-in res://maps/child/<map>/Actors.scn` prints the name, recipe, position, and number of parts of each.

## Pictures

The docks draw a picture of an actor, or of a building's meshes, when one is first needed, and keep it under `.ocarina/thumbnails/<importer version>-<look>/`, which is never committed.
A model the project does not have is read from the dump on another thread and drawn without being written into the project.
One picture is made at a time, and none during an import.
A part with no model, such as an anchor or a plant, has none, and a very thin one may not show.
A recipe's picture is redrawn after its file changes.
Delete the folder to have them all drawn again.
A headless Godot draws none.

## What export writes for a prefab

Each part is exported as a new placement, read from the dump at export.
Its metadata says what it is: `ocarina_prefab_source` (the placement's file and hash), `ocarina_prefab_actor`, and `ocarina_new_hash`.
A part keeps these wherever you move it in the map.

| From the game's placement | In the new one |
| --- | --- |
| Position, turn, size | Your node's |
| `Dynamic` | As it is, or with your [parameters](actor-parameters-links-rails.md#actor-parameters) |
| `Links` | In the game's order, pointed at the parts of the same prefab that stand for what they led to. A link to something not placed is left out and named in a warning. A part you moved out of its prefab node still links and is linked while there is no second copy it could be confused with. |
| `Presence` | The part's own [condition](flags.md#show-or-hide-actors), which the Inspector shows and changes. A flag of your own must be declared in the [Flags](flags.md#flags) dock or added by a patch in your [mod files](mod-files-and-data-edits.md#files-of-your-mod). |
| `MoveRadius` | As it is, or farther when a linked part was moved farther off |
| `IsPhysicsStable`, `IsForceActive`, `ExtraCreateRadius` | As they are |
| Baked collision | With [Copy baked collision](export.md#export-a-longshot-placement-mod), the same shapes. Some are refused: one warning for each reason, naming the actors, how many of each and the prefab nodes they are under (a reason only one actor has names its node). |
| `Name` | As it is. Logic and events may look a placement up by it, such as an anchor. A map may already have a placement of the same name; what then happens has not been tried. |
| Logic groups the recipe brings | Added when every member is placed under the prefab node, else left out with a warning that names the actors of the missing members. Nothing is said of a node that has none of its parts left. Their logic modules go with them, each under a new number. |
| Logic groups left off | A group of the source map that is off though every member is placed under the prefab node is named in a warning: the game runs none of its logic, so a door it opens stays shut (the Well's Room 02 door, 2026-12-16). The map's main logic is not named, nor a group another prefab node of the same map adds. |
| `SimultaneousGroups`, `FarDeleteGroups` | The lists naming what was placed, or what an added group holds ([how](../formats/buildings-and-logic-groups.md#sub-modules-and-what-runs-a-boss-room)) |
| `Rails` | Each rail a part follows in its own map is copied into the file the part is added to, moved and turned as the part was, under a new hash, and the part follows the copy. The parts of one prefab node that follow the same rail share one copy; two nodes each get their own. A part you set to follow a rail in the editor keeps yours. A part bound for a dynamic file, whose map holds rails only in its static one, goes without, as does a rail of more than 256 points; both are named in a warning. |
| `Bakeable` | Not copied |

Parts go in the map's static or dynamic file, as their placements do, but a part bound for the static file that gets no row in the map's baked collision goes in the dynamic one, as a copy does.
Logic groups are added only to a mod for a current Longshot build; Longshot has no patch for them, so Forge appends them to the file's `AiGroups` list ([how](../formats/buildings-and-logic-groups.md#adding-a-logic-group)).
In the game, a bed's group and a boss room's two groups have worked in another map: the bed could be slept in, and the room's warp pad took the player out.
No other kind of group has been tried.

**A boss room is the hardest case.**
Its logic may wait on a quest step or a flag, or start an event that expects its own map, and it can change your save: try it with a save you can lose.
A room can be in more than one map, run differently in each.
The Phantom Ganon room under `ForestTemple` follows the Sage of Forest quest; the copy under `DreamWorld/PhantomGanonStage` is the boss challenge's, and waits on flags of that challenge.
The temple's room, placed in Hyrule Field with both its groups, was tried on a save past the boss: the warp pad worked as in the base game and no boss appeared.
Its boss door came too, and stayed locked without the key until the door was moved aside in the editor, which took its lock and lattice with it.
A locked door that a prefab brings keeps its lock, which takes a key of the dungeon the map belongs to, and stays unlocked after a load (seen on 2027-01-01 with the Forest Temple's door on hinges).
A boss may also need what its room links it to: a new Phantom Ganon from the asset library, with no links, did nothing in the game, where a Ganondorf placed the same way worked ([why](../formats/buildings-and-logic-groups.md#sub-modules-and-what-runs-a-boss-room)).
On 2026-12-17 the temple's room, placed in a blank map with its `ForestTemple_Level_Room_22_Prefab` group and every member, on a save before the boss, started the fight as Link walked in: the appearance scene and the boss music played.
Its painting riders ride rails, and before rails came with prefabs none rode out; with the rails copied, the phantoms rode out of the paintings, the boss could be beaten, and the room ran on as in the base game, through the Forest Medallion and the story flags that follow it.
A group with a member missing is left out, and the room then shows its after-the-boss state, the warp and the Heart Container, behind an invisible wall the boss logic would remove: keep the arena's gate, which the logic opens and shuts.
