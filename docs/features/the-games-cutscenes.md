# The game's own cutscenes

**The game's cutscenes**, below the mod's own in the tab's list, has the 82 whose cameras are in a file of their own.
Find one by its name, its map or who is in it (`kokiri saria`).
Choosing one opens it as a scene, `game_cutscenes/<name>.tscn`, on the same Animation panel, with the map around it when the project has that map.
The first time it is made from the game's files.
That takes seconds, or minutes when models have to be read, and the line below the list says what is being read.

- **What it shows:** each shot of the game is a camera under `Place/Cameras`, with the game's own keys as Bezier tracks.
  A shot that looks at a point has that point as a marker, `<shot>_Aim`.
  The performers play the game's clips at their places, and the lines and fades are there.
  Markers in the timeline name the shots.
  What cannot be shown is a note on the card.
- **What is not shown:** effects, sounds, light, faces that change by materials, and what an actor holds.
  179 more of the game's events have a timeline but no such camera, and are not in the list.
- **What the mod can change is the camera.**
  Change the keys as in any Godot animation: drag them, open the Bezier editor, or move a camera and press the key beside its value in the Inspector.
  **Key the camera** gives the shot at the playhead a key at the 3D tab's view, in all of its curves.
  The game's other keys stay, so in a shot with many of them the camera only touches that view and goes back: take out the keys beside it, or hold the view.
  **Hold this view for the whole shot** has it stand still there.
  **Put back the game's shot** and **Put back all shots** give the game's keys again.
  All of it is undone with Ctrl+Z.
- **A shot moved in another way** (a 3D Position Track, a node over it) is taken too, frame by frame, when its scene is open as it is saved.
- **What stays in the scene:** who is where, what they play, when a shot begins and the lines.
  A note says so when one of them was changed.
  The game's words are changed under [Game texts](game-texts.md#game-texts-a-page-of-the-dialog-tab).
  A shot that the game shows twice has one set of keys, and is changed where it is first.
- **Kept** in `mod/.game-cutscenes/<name>.json` as the scene is saved: only the keys that are other than the game's, and the frames of those taken out.
  It can be shared and committed.
  The scene and its folder are the game's data.
  `game_cutscenes/` has its own `.gitignore`, and they must not be shared.
  A project from git makes the scene again with the changes in it.
- **Exported** as one Longshot asset patch for each changed cutscene, `romfs/CameraAnimation/<name>.camera.bfres.zs.lspatch`.
  Longshot makes the whole file from the player's own game.
  The patch has the changed keys.
  Where a curve gets more keys than it had, its other keys may be written anew, and a shot whose every key was moved has every key in it.
  A file of that path in the mod folder is kept, and the changes from the tab are then left out with a warning.
  When two mods change the same cutscene's camera, the one that loads last wins.
- **Seen in the game** (owner, 2026-12-24, nightly-1759): **Hold this view for the whole shot** on the first shot of the opening, `Dm_Kokiri_0030`, which plays on a new save file.
  **Preview** (not seen in the game yet): a shot that moves by changed keys.
  All 82 were opened and saved without a change of their own (2026-12-24).
  They were compared with the game's files, not with the running game side by side.

Code: `Forge.Import/Bfres/CameraFile.cs` ([the format](../formats/cameras.md#camera-animations-camerabfres)), `Forge.Project/GameCutscenes.cs` (the list, what one is made of, what changed, the patch), addon `GameCutsceneScene.cs` (makes and reads the scene) and `CutscenesWorkspace.Games.cs`.
Tests: `CameraFileTests.cs`, `GameCutscenesTests.cs`, `CutscenesWorkspaceTests.cs`.
[How the game puts them together](../formats/cutscenes.md#how-the-games-own-cutscenes-are-put-together).
