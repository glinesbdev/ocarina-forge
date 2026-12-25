# Editor docks

Forge has three docks:

- **Game Library**, a tab beside FileSystem: what the game has, as FileSystem is what the mod has.
  Its sections are **Maps** ([open and add](maps-open-and-add.md), [new maps](new-maps.md)), **Actors** ([the asset library and your own props](assets-and-props.md#asset-library)) and **Buildings** ([prefabs](prefabs.md)).
  The search box at the top filters the section shown; several words must all match.
  A section reads the dump only when it is first shown, not as the editor starts.
  **Drag an actor or a building into the 3D view** to place it where you let go, as one step to undo (below).
- **OcarinaForge**, beside the Inspector: import, rails and walking, and export.
- **Flags**, beside the Inspector: [your flags](flags.md#flags).

Each can be moved, closed, and opened again under **Editor > Editor Docks**, and the editor remembers where it was.
The Game Library is in front the first time a project is opened with it.
The left column can be too narrow for its tab beside FileSystem and History: the arrow at the end of the tabs brings it up, or widen the column.
A saved layout that names Forge's earlier docks (**Forge Assets**, **Forge Prefabs**, **Talk**) is still read: the editor passes over those names, and **OcarinaForge** and **Flags** stay where you had put them.
Where a window is too short for a dock, that dock scrolls.
A message at the bottom of a scrolling dock can end below what is shown, so scroll down for the rest.
A project made earlier gets this with a build with this Forge, or its addon refreshed by the builder.
Close the editor first.

Before this, the docks could push Godot's bottom panel, with **Output**, off the screen until the tall dock's tab had been shown once.
The editor makes its side column as tall as the tallest dock in it, counting the tabs that are not shown, and a wrapping label that has not been laid out yet and has no least width wraps almost every letter.
In a 2560×1377 window the Flags dock asked for a height of 1,925 and Forge Assets for 1,252.

When you add a dock or a control to one (Godot 4.7):

- Add it with `OcarinaPlugin.AddDock`, which makes the `EditorDock`, and its controls through `DockScroll.Around`.
  The container then asks for no height of its content.
- Give a wrapping label outside a scroll container a least width (`CustomMinimumSize`).
- A scroll container asks for room for its scrollbar until its dock has been shown, so the column can start a few pixels wider than it ends.
- Keep it narrow: in a 1280-pixel window the left column has 246 pixels for a dock before it pushes the docks on the right out of the window.
  Give a list of choices `FitToLongestItem = false`, and put a row of several buttons in an `HFlowContainer`.

`DockHeightTests` opens the headless editor and fails when a dock asks for more than 500 pixels of height before any tab is shown, the bottom panel leaves a 1920×1030 or 1280×720 window, the docks ask for more width than the smaller one has, a long message makes a dock taller than 500, or a control cannot be scrolled into its dock in the 1280×720 window.
Add a new dock's tab name to its list.
A separate probe found the bottom panel inside a 1920×1030 window at editor display scales 125% and 150% too.
These runs were headless, on Windows.
On 2026-12-25 the Game Library and OcarinaForge were also looked at in an editor window, at 1920×1030 and 1280×720.

### Dragging into the 3D view

While something of the Game Library is dragged, a clear control (`LibraryDrag.cs`) lies over each 3D view and takes the drop.
It is placed on the nearest mesh of the open map under the mouse, else on the ground plane (y = 0) up to 50 m away, else in front of the camera.
A model the project lacks is imported after the drop, and a building of the game's is saved in the project first.
Godot's own drop of a scene file is not used: the scene must exist before the drag begins, the node goes under whatever is selected, and it does not know a building's parts.
The picture and name follow the mouse, but the model itself is not shown in the view before the drop, as Godot shows a scene's.
`GameLibraryTests` does this with mouse input in a headless editor.

## Features of Godot that are hidden

Longshot's game runs none of Godot, so Forge hides what cannot work with it, using an **editor feature profile** named *Ocarina Forge*: **Script** (GDScript and C# never run in the game; write TypeScript in the Scripts tab), **Game** (it runs the project in Godot, not Longshot's game; Forge has no bridge to Longshot's game (its docs mention a control bridge in dev mode, which Forge does not use), so the game is not played from the editor) and **Asset Store** (nothing there is made for the game).
The Play buttons stay, and the 2D and 3D views are untouched.
A checkbox in the Ocarina Forge dock, **Hide Script, Game and Asset Store**, turns it off for the project.

- **The profile is the editor's, not the project's:** Godot keeps the current profile for every project.
  Forge puts its profile on when a Forge project opens and puts back the one you had when it closes (kept in the project's editor metadata).
  If you chose a profile of your own, Forge leaves it and says so in the dock; its own profile file is still written, so that you can pick it in Editor > Manage Feature Profiles (listed after a restart).
  After a crash the profile may stay on; choose another in Editor > Manage Feature Profiles.
- **The first time needs a restart:** the editor lists its profiles as it starts, so a profile made while it runs cannot be switched to (checked: the call logs an error and does nothing).
  The first Forge project to open writes `feature_profiles/Ocarina Forge.profile` in the editor's settings folder and asks to restart; from then on it applies at once.
- **No plugin can hide just one main tab otherwise,** and a profile has only these features: 3D, Script, Asset Store, Game, the Scene, Node, FileSystem, Import, History, Signals and Groups docks.
  The Scene, Node, FileSystem, Import, History, Signals and Groups docks are left as they are: they were not looked at, and Forge's own tools use the scene tree.

Code: `template/addons/ocarina_forge/EditorFeatures.cs`, hooked in `OcarinaPlugin.cs`.
Test: `EditorFeatureTests.cs` (two headless editor starts).

The editor's top row has room for so many tabs.
When it is wider than the window, Forge's own tabs show only their pictures, with the name as their tip (`MainTabs.cs`), or the row would push the docks out of the window.

## Sections in Godot's Inspector

What is set on one node belongs in Godot's Inspector, not in a dock.
[A placed actor's sections](actor-parameters-links-rails.md#what-the-inspector-shows-of-a-placed-actor) are made by an `EditorInspectorPlugin` (`ActorInspector.cs`).
Seen in Godot 4.7.2 while making it:

- `_ParseBegin` puts a control above the node's own properties.
  For several selected nodes the plugin gets one object of the class `MultiNodeEdit`, and the nodes are those of `EditorInterface.GetSelection()`.
- `EditorInspector.InstantiatePropertyEditor` makes Godot's own field for a property of any object, node picker included.
  Used outside an `EditorInspector`, its `PropertyChanged` has to be answered, and `_update_editor_property_status` called for the revert arrow.
- An `EditorInspector` of one's own inside the plugin's control works too, but shows either no folding or no tooltips of one's own.
- The first metadata a node gets, or the last it loses, has Godot build the whole Inspector again, which ends a drag.
  A number therefore changes when it is let go (`DeferredDragMode`).

## The editors' design language

Every editor of the Forge plugins (Blocks, Dialog and its Game texts page, Scripts, Character, the dock) follows one design language, set from the owner's mockup of the Blocks tab: [docs/research/editor-design-language.md](../research/editor-design-language.md) (tokens, building blocks, how each editor maps onto them, how it follows Godot's theme).
The pieces are built once in `addons/ocarina_forge/ForgeUi.cs`, which the other addons use (all addons compile into one assembly, and `ocarina_forge` is always copied): `ForgeUi` (colour, spacing and icon tokens read from the editor theme and `EditorScale`, with plain fallbacks outside the editor), `ForgeButton` (primary, secondary, icon, danger), `ForgeBadge` (icon, word and tooltip: Proven, Documented, Preview, error, saved), `ForgeCard` (a name, editable or fixed, a badge and icon-button actions, a body of rows), `ForgeRow` (a coloured icon and word, then a first and a second column, with the thin line joining rows), `ForgeFooter` (the save state on the left, the controls on the right), `ForgePanel` (a title with tools, a body, a footer) and `ForgeError` (an inline error).
Icons are Godot's own (`GetEditorTheme().GetIcon(name, "EditorIcons")`), colours its theme colours, sizes times `GetEditorScale()`.
**Using it:** an editor builds its controls through these pieces and does not set colours or pixel sizes itself.
Moved over so far: Blocks (all of it), Scripts (cards for the permissions and the builder, button kinds, a footer that says Autosaved or Unsaved changes), Character (each section of a character is a card), Dialog (the flow's cards are shared cards with a kind icon and a Game / yours badge, the + points are icon buttons, the side column, the lists and the top bar are cards and bars, a footer; drawing in `DialogWorkspace.Look.cs`) the Flags dock (button kinds), and Game texts (built on them: cards for the game's text and yours, a footer).
The node names a test can rely on: `Row<n>` (a block's card), `CardName`, `Badge`, `Up`, `Down`, `Delete`, `When`/`If`/`Then`, `Undo`, `Redo`, `AddRow`, `Footer`, `Convert`.
