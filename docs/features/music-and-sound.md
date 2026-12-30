# Music and sound

Heard in the game on 2026-12-30 (Longshot nightly-2083), as Forge wrote it: the pieces of Kokiri Forest, Link's house and a shop replaced, areas with music of their own and the map's again outside them, sounds with a place in a map, wolves that sound like a Stalchild, and the Lost Woods with Goron City's music.
What was not heard yet says **Preview** below.

## Your own music in place of the game's

1. Put a `.ogg`, `.wav` or `.mp3` file in the project, anywhere but the folders of `mod/` that Godot does not import, such as `res://music/`.
2. Select it in the FileSystem dock and look at Godot's **Import** tab.
   Turn **Loop** on for music that goes round, set **Loop Offset** (or **Loop Begin** of a `.wav`) where it goes back to, and press **Reimport**.
3. Choose which piece of the game's it is played in place of: in the [Game Library](#listen-to-the-games-music), or on [a map](#a-maps-music).
4. Export.

The choice is the whole mod's: the game plays one piece in several places, and yours is heard in all of them.

- **How it sounds.**
  It is as loud as your file is, with what the game does to that piece: compare it with the game's by **Listen**.
  The game's files have 48,000 samples a second in 4 bits each, and Forge makes yours into that.
  A `.wav` with **Compress > Mode** on PCM in the Import tab is taken as it is; the usual QOA loses a little first.
- **Stereo and mono.**
  A piece keeps its channels: a mono sound goes to both sides of a stereo piece, and a stereo sound is mixed for a mono one.
- **What cannot be replaced** says so where you choose it: sounds with more than two channels, in Opus, or that the game plays from an archive.
- **A loop** can only go forward.
  A sound without one is played once and then there is silence, and the export says so where the game's goes round.
- Making the game's kind of sound takes about a second for three minutes of stereo, and is kept in `.ocarina/music`.
- It needs the export's **Use Game Files Where Patches Cannot**, which is on unless you turned it off.

Files named for the game's piece in `mod/music/`, such as `mod/music/BGM_House.ogg`, still work.
Godot does not import those, so there is no loop to set: where the game's piece goes round, yours does too, all of it.
To have it go back to a later place, choose the sound in the editor instead, or use a `.wav` file that has such a loop in it.

**What is in the mod.**
`mod/.music/main.json` is the list, one line a piece.
The export has the sound whole, `romfs/Sound/Resource/Stream/<name>.bwav`, since all of it is yours, and a patch of the game's archives for what the game knows of it ([why](../formats/sounds.md#the-archives)).
Longshot's checker gives a warning for each such file, as it cannot tell yours from the game's.
None of this is Longshot's `sound()`, so a mod can have both music and textures.
A `sound()` in your own content module stays yours, and the export says that it is likely to crackle.

Code: `Forge.Import/Events/` (`DspAdpcm.cs`, `StreamFile.cs`, `OwnSound.cs`, `SoundArchive.cs`), `Forge.Project/OwnMusic.cs`, `GameStreams.cs`, `ModParts.Audio.cs`; addon `MusicMaker.cs`.
Tests: `StreamFileTests.cs`, `OwnMusicTests.cs`.

## Listen to the game's music

The **Game Library** dock has a page **Sounds** with the game's 132 pieces of music and its 8,808 other long sounds.

- Type in the box above the list: a part of a name, or of a place it is heard in, such as `kokiri`.
- Double-click a line to listen to it, and again to stop.
  A piece of several parts plays them in turn; open the line for each part alone.
- Choose a line to see, below the list, where the game plays it and what is heard there.
  For music these are maps, areas in maps, and events; for other sounds the characters, creatures, things and events that play it.
  Of the other sounds, 6,137 have somebody who is known to play them.
- Drop a sound of yours on **Your own in its place** to have it played instead ([above](#your-own-music-in-place-of-the-games)).
  The list shows your file's name beside each one you replaced.

Voices are not listed.
What you hear is made of your game files at that moment, and nothing of it is kept in the project.

Code: `Forge.Project/SoundLibrary.cs`; addon `SoundLibraryDock.cs`, `MusicListener.cs`.
Tests: `SoundLibraryTests.cs`.

## A map's music

Open a map and select its root, the first node of the Scene dock.
The Inspector begins with **Music**.

- **Sounds like** has the map sound like another one of the game's: type a part of a map's name, or of its music's, and choose.
  The other map's background noises and echo come with the music, as the game keeps them together.
  Empty it, or press its arrow, for the game's own again.
  A new map sounds like the one it is made from until you choose another.
  An adult's map that has its music from the child's keeps it when you choose another for the child's: a choice is for one map.
  **Preview:** a new map that sounds like another was not heard in the game yet.
- **The piece** heard there is under it, with its parts: the game puts a morning, a day, an evening and a night together from several sounds.
  The button with the triangle plays a part, or the whole piece in turn.
- **Your own**: drop a sound from FileSystem on a part, and the game plays it in place of that part ([above](#your-own-music-in-place-of-the-games)).
  Where else the game plays the part is said, since yours is heard there too.
  Some parts are left after some seconds, which a part's tooltip and a line under your sound say: a longer sound is cut off there.
- **Music in its areas** has the pieces of the game's own areas in the map, such as a shop's.

The names are the game's, in words: it has no others for its music.
Where a name says nothing, such as Hyrule Field's parts, they are numbered; which of those are for battle is not in the game's files.
The music of an enemy battle is no map's, so it is not listed here.

Every choice can be undone.

**What is in the mod.**
`mod/.music/main.json` also has a line for each map that sounds like another.
The game has the name of what is heard in a map in two places ([which](../formats/sounds.md#what-is-heard-in-a-map)), and the export changes both.
`patches/forge-sounds-of-maps.json` has `SoundSceneryName` of the map's row in the game's table of maps, and for a new map it comes after the patch that adds its row, as patches are made in the order of their names.
`patches/forge-sounds-of-maps/<map>.json` has the same name in the map's parameter file; where the mod has that file whole, it is changed there.

Code: `Forge.Project/GameMusic.cs` (the game's pieces and where they are heard), `MapSounds.cs`, `Forge.Import/Scene/MapParams.cs`; addon `MapMusicInspector.cs`, `MusicSettings.cs`, `MusicListener.cs`.
Tests: `GameMusicTests.cs`, `MapMusicEditorTests.cs`.

## A zone with its own music

1. Add a [trigger area](trigger-areas.md) to a map and size its box to the place.
2. In its Inspector, under **Music here**, type a part of a piece's name and choose from the list.
   The triangle beside it plays the piece.
3. Save the map and export.

The piece is heard while Link is in the area, and the map's own again outside.
**Silence** is one of the pieces: no music there.

- **Which pieces.**
  The game has 35 of them for areas, and Forge offers the 18 that it plays by an area alone.
  The others come through a shop's door that is open by day, or along a path, and the Inspector says so when you type one.
- **Your own piece.**
  The sounds of the chosen piece are under it: drop yours on one, as on [a map](#a-maps-music).
  It is heard then wherever the game plays that piece, which is said there.
- **The shape** is a box, upright, and turned as the area is.
  The game also has round zones, but a trigger area has boxes only; a yellow triangle beside the node says so for any other shape.
  An area with several boxes is one zone.
- An area that is there for its music needs no name.
  One with a name can start rules of Blocks as well.
- A rule cannot change the music: the area does it by itself.
- Where two zones overlap, the game chooses by an order of its own that cannot be set here.

**What is in the mod.**
A patch of the map's file adds the zone as the game's own are made ([how](../formats/sounds.md#zones-with-their-own-music)).

Code: `Forge.Project/ZoneMusic.cs`; addon `ZoneMusicInspector.cs`, `ZoneMusicMaps.cs`.
Tests: `ZoneMusicTests.cs`.

## A sound with a place in a map

1. Open a map, look at the place and press **Add sound** under **Add to the open map** in the OcarinaForge dock.
   It is Godot's own `AudioStreamPlayer3D`, so **Add Child Node** makes the same.
2. Drag one of your sound files from FileSystem onto **Stream** in the Inspector.
3. Move the node to where the sound comes from.
4. Save the map and export.

**In the game**, at the top of the Inspector, says when it is heard, how far, and which of Godot's settings are not in the game.

| In Godot | In the game |
|---|---|
| **Autoplay** | On, it plays when the map opens; off, a rule in Blocks or a script plays it |
| The **Loop** of the file's Import tab | It plays again and again, always from its very start |
| **Volume dB** (and **Max dB**, if lower) | The same, up to +6 dB |
| **Pitch Scale** | The same, from 0.25 to 4 |
| **Unit Size** | Up to so many metres from the camera it is at its loudest |
| **Max Distance** | Not heard from so many metres on; without one, from ten times **Unit Size** |
| Attenuation model and filter, emission angle, Doppler, bus, area mask, panning strength, polyphony | Not there |

It stops when Link leaves the map, and starts anew when he comes back.
A sound in a scene that both ages share is in both maps.
A scene of your own can have sounds in it, and they are heard wherever a map has the scene.

**By a rule:** [Blocks](blocks-triggers-and-actions.md#sounds-in-blocks) plays it, stops it and asks whether it is playing, by the node's name.

**By a script:** `import { sounds } from "./sounds.generated.ts";`, then `sounds.play("Bell")`, `sounds.stop("Bell")` and `sounds.isPlaying("Bell")`, with the node's name.
They act on the map Link is in.

**Files and limits.**
A `.ogg` file goes into the mod as it is, and so does a `.wav` of plain samples; an `.mp3` file becomes a `.wav` at the export, as the game's scripts cannot read it.
A file may have 16 MB as `.wav`, which is about a minute and a half of stereo: use `.ogg` for anything longer.
An `.ogg` of 20 seconds or more is read as it plays, and 8 of those can play at once; of all sounds 32 can.
What does not fit is said when the map is saved, or at the export.

**What is in the mod.**
`mod/.sounds/main.json` is the list of them, `mod/src/sounds.generated.ts` the script that plays them, and `sounds/maps/` in the export has their files.
The script asks for the permission `audio`.

Code: `Forge.Project/PlacedSounds.cs`, `Forge.Import/Events/WavFile.cs`; addon `PlacedSoundMaps.cs`, `PlacedSoundInspector.cs`.
Tests: `PlacedSoundsTests.cs`.

## An actor that sounds like another

**Preview:** one of the game's with only the other's voice was heard in the game; the two voices together, and an actor of your own, were not yet.

**One of the game's**, for every one the game places:

1. Select one of them in a map, or open its page in the **Character** tab.
2. In **Sounds of every one**, type a part of a name into **Sounds like** and choose one of the names.
   Empty, or the arrow, gives the game's back.
3. Export, and start the game again.

It has the other's sounds, and its own for whatever the other has no sound for.
The game asks for some cries by name, so by default two voices can be heard at once.
Turn **Its own voice too** off to hear only the other's: where the other has no cry, there is then none.

Several of the game's actors can have the same sounds, as an enemy and its variants do.
They change together, which the Inspector says, and there is one choice for all of them.
Your own actors made from one of them change with it, unless they have a choice of their own.

**One of your own** ([Your own actors](your-own-actors.md)): open its scene, select the root and set **Sounds like** under **Sounds**.
It has the other's sounds alone: whatever the other has no sound for is silent.

1,513 actors of the game have sounds of their own; in the Inspector the rows are not there for the others, and the Character tab says so.
Each name says whose sounds that actor has, if they are another's.

**What is in the mod.**
The choice for the game's actors is in `mod/.music/main.json`, and becomes `sounds` in a `changeActor()` of the content module.
Such a mod requires a Longshot that has `content.changeActor.sounds`, which no release has yet (nightly-2083 has it).
The choice for your own is `sounds` in the actor's `actor.json`, and works with the Longshot that your own actors need anyway.
If your own content module changes the same actor, yours counts and Forge says so.

Code: `Forge.Project/ActorSounds.cs`; addon `ActorSoundInspector.cs`.
Tests: `ActorSoundsTests.cs`.
