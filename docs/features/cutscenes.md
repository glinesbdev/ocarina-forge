# The Cutscenes tab

A **Cutscenes** tab beside Scripts and Character makes cutscenes of the mod's own, and shows [the game's](the-games-cutscenes.md#the-games-own-cutscenes).
A cutscene is a scene in `cutscenes/`, and its timeline is **Godot's own Animation panel**: the camera, the performers, and everything that happens at a time are keys there.
The tab adds what the game has and Godot does not know.
As the scene is saved, it is written for the mod.
It is a plugin of its own, `addons/ocarina_forge_cutscenes`, as a plugin has one tab.

**Seen in the game** (owner, 2026-12-24, nightly-1759): the camera, cuts, and lines in the game's own text box, and, made on the Animation panel, a cutscene with Link put at a place and a character turning to him while lines are said, Link moving, a sound of the game's, a camera that goes and turns with a character, and shots of different fields of view.
Seen on 2026-12-27 (nightly-1947): a cutscene in a new map of one's own, started by a rule in Blocks, with a moment that another rule answers.
**Preview** (never seen in the game): everything else a timeline can do, the [live values](#live-values-in-a-cutscene) but for turning to `{link:position}`, the mod's own box in a game not restarted, cutscenes without lines, and stopping one.

- **Starting one.**
  Open the map it is to play in and press **New cutscene**.
  Its scene opens with the map around it (for the editor only: it is not in the scene's file and is never exported) and the Animation panel shows its timeline.
  The timeline's length is the cutscene's.
  A map's coordinates in Godot are the game's metres, taken from the scene's root.
- **The camera.**
  Look at what it should show in the 3D tab, put the playhead at its time, and press **Key the camera**: it glides there from the key before.
  **Cut to this view** makes it jump instead.
  Both are also beside the 3D tab's tools.
  The keys are Godot's, so they can be dragged, copied and given curves in the panel, and more than one `Camera3D` works too, by keys on `current`.
- **Performers** are who the timeline can move and animate: Link, an actor of the map (of several, the one nearest to the 3D view), or one that the game makes for the cutscene.
  Key their position and rotation as any node's.
  A jump of the position puts them there, and a change over time has them **walk** there with the game's own walking, so their path and speed in between are the game's.
  A change of the rotation alone turns them.
  Hiding one (`visible` off) takes them out of sight; bringing one back is not possible.
- **Animations** are chosen by the game's own names for them, from a list of those the actor has.
  One whose clip is in the project also plays in the editor.
  The others are in the list too, marked as not shown here.
  **Link has his model and animations of the game's files**, the child's or the adult's by the map.
  So has anyone else who is in no map of the project.
  They are read from the dump the first time, during which the editor waits: about a minute for Link, who has 2,214 clips and takes about 380 MB in `models/Player_Child`.
  A cutscene from when he was a plain stand-in gets the model as it opens; save the scene to keep it.
  A new performer who is not from the map stands on the ground where the 3D view looks.
- **What else can happen at the playhead** is in the Animation panel's own **+** menu, in submenus under Godot's kinds of track (**Camera**, **Where someone is in the game**, **Lines and performers**, **The game's sounds and music**, **Flags and scripts**).
  What has values to fill in brings up this tab with the boxes for them.
  It can be: a line, turning to or looking at someone or a place (any node of the scene, such as a `Marker3D`), a mood, an on/off flag or a number set or added to, the picture fading out and in, a shake of the camera, a sound or music by the game's name for it, the map's music stopping and going on, and **a moment** that scripts and blocks hear.
  They are keys on the `Events` node's method track, so the panel can move and copy them; the tab lists them in order and edits their values.
  A sound file of your own goes on an audio track and is copied to `mod/sounds/`.
- **Godot's own tracks** work as in any scene: **+**, then **3D Position Track...** and so on, and a right click on a track inserts a key.
  A right click on a track of the `Events` node lists what can happen.
  The game takes the place, turn and visibility of a performer, the camera's place, turn and field of view, playback of a performer's animations, and audio; other tracks are named in a note.
- **The camera's field of view** (`fov`) is taken too, keyed or not.
  Seen in the game (owner, 2026-12-24): the angle of a shot and a cut to another; a zoom over time is a preview.
  While a game's event plays, which is in every cutscene with a map and lines or anything the game does, Longshot leaves the angle to that event (found 2026-12-24: a shot keyed at 70 degrees was drawn at about 50).
  So the export writes the angle into the event, as the step the game's own events change it by: at once where the picture is cut, and over the frames of a zoom, in as many even parts as an eased zoom needs to stay within 0.1 degrees.
  A zoom that a line stops goes on after it.
  At a cut to another angle the script waits for the event, so that both come together.
  **A changed angle changes the event, so restart the game after the export.**
  In a cutscene without an event the script sets it.
- **Playing it in the 3D tab:** the Animation panel's play buttons move the camera and performers there.
  To see it through the cutscene's camera, choose **Cinematic Preview** in the 3D view's **Perspective** menu.
  Godot does not stop at lines and does not show them; the Cutscenes tab's preview does, for each line's seconds.
- **Undo:** what is on the timeline is undone with Ctrl+Z, as anything in a scene.
  The arrows above the list undo changes to the list, names, maps and settings.
- **What does not come along** is said on the cutscene as a note after saving: a track Forge does not know, such as one that scales a performer.
- **Lines:** **the game's own text box says them**, one after another, and each stays until the player presses A.
  **The camera and everything else on the timeline stand still from the moment the box opens**, also in the middle of a camera move, and go on from there when they do.
  What has the same time as the line starts as its box opens.
  An animation the game is already playing goes on.
  Of the line's own seconds, what nothing happens in is then left out.
  Tick **the rest goes on meanwhile** on a line to have what is within its seconds happen beside the open box; the camera then waits a frame before the end of that time.
  (Until 2026-12-24 every line was of that kind, and the owner's camera was done moving before they had pressed a button.)
  The speaker is a performer, a character of the game (`Npc_Kokiri_Saria_Child`) or any name of your own.
  **The game's box showed no name for one of your own** (owner, 2026-12-24).
  The cause was found on 2026-12-26: the game shows a name only for an actor [its tables say has one](../formats/texts-and-ui.md#the-name-over-the-text-box), so the export now adds such an actor for each name.
  **Preview: not seen in the game since.**
  Many have none: `Npc_Kokiri_006_Child` shows no name in his own talks either.
  Lines that start at the same time are said one after another.
  A line is broken to the box's width, and goes on in another box after three rows.
  No character voices.
  For a question with answers, end [a conversation of your own](your-own-conversations.md) with the cutscene.
  How it is done is under [the event behind a cutscene](#the-event-behind-a-cutscene).
  A cutscene of no map has its lines in a box the mod draws, which goes on by itself, and nobody moves in it.
  The game's own conversations are changed in the [Forge tab](conversations-and-dialog.md#the-games-conversations-in-the-forge-tab).
- **Preview** on the right shows what the cutscene's camera sees at the playhead, with the bars and the line.
  **Show the 3D tab's view** shows what **Key the camera** would take.
  The box there is the mod's own, so lines look different in the game.
  Fades, moods, turns and the game's sounds are not shown.
- **Cutscenes made as a list of shots,** before this, still play as they are.
  **Edit it in the Animation panel** turns one into a scene with the same views and lines.
- **Playing it:** the block **play a cutscene**, or `import { cutscenes } from "./cutscenes.generated.ts"` and `await cutscenes.play("Name")` in a script, which answers `"finished"`, `"skipped"`, `"stopped"` or `"refused"` (the reason goes to the log).
  `cutscenes.stop()`, `cutscenes.playing()`, `cutscenes.ended.on(...)` and `cutscenes.reached.on(...)`
  (a moment, with `cutscene` and `moment`) are there too.
  Blocks also has the triggers **a cutscene ends** (with how it ended as a condition) and **a cutscene reaches a moment** (with which one as a condition), and the condition **the cutscene playing**.
  The game takes no change from a script while its event plays, so a flag that is to change during the cutscene goes on the timeline; one changed by a rule for a moment waits for the end.
  A new name given in the tab reaches the blocks that name the cutscene; a script's own `play("...")` does not change.
- **While one with an event plays** (it has a map, and lines or anything the game does) the game's own event holds Link and handles its display, and the mod moves the camera.
  Link stands and breathes as the game's events have him, and takes no input; before 2026-12-24 he stood frozen, for nothing put him into the event (seen by the owner the same day: he moves now).
  There are no black bars and no **+** to skip.
  It ends with the event: "skipped" when the event was cut short.
  `cutscenes.stop()` gives only the camera back, not the event.
- **While one without an event plays** the mod holds the camera and the controller and hides the game's display.
  In both kinds Link takes no damage.
  The game goes on: actors move, and the music stays.
  It waits up to 10 seconds for the game to be in play, so a rule for a map that has loaded can start one.
  **+** skips one without the game's event, when it may be skipped.
  That kind ends early ("stopped") when a map loads or the game starts an event of its own.
  That includes the pickup window of an item the same rule gives: give it in a rule for **a cutscene ends**.
  Everything is given back in every case, and the flags the timeline sets are set also when it is skipped; the view then cuts back to the game's (Longshot has no glide back).
- **Kept** in `mod/.cutscenes/main.json` (Forge's own, not exported) as it was when its scene was last saved, and written as `mod/src/cutscenes.generated.ts` (the views, lines and times) and `cutscenes-player.generated.tsx` (what plays them).
  One changed by hand is not written over.
  A cutscene that is not complete is left out of the mod, and the export says so.

## The game's sounds and music

The boxes of **A sound of the game's**, **Start music of the game's** and **Stop that music** are searchable lists.
They have the names the game's own events give to its sound system (81 sounds and 51 pieces of music in 1.1.0), each with the events that use it, read from the dump.
Type part of a name, or of an event's: `Kokiri` finds what Kokiri Forest's scenes play.
Any other name can still be typed.

**Names say little, so press Listen before you use one.**
It plays the game's own file in the editor, straight from the dump, and a second press stops it.
The list also has each one's length and its file, whose name often says more: `KokiriSword_Get` is no fanfare but `SE_Dm_Kokiri_0063_Player_Black`, 1.9 s of Link rustling before the picture fades in.
"Goes on" is for one that plays until it is stopped.
The file of 7 names is not known, because they choose among several.
For a fanfare, look among the music: `BGM_ItemGet_Large`, `BGM_ItemGet_Medium`, `BGM_HeartGet`.

These are not all of the game's sounds: footsteps, voices and what else belongs to a character or an object are not known to the sound system by name, and are left out.
Outside a cutscene, a rule in [Blocks](blocks-triggers-and-actions.md#sounds-in-blocks) can have a character make those.

- **The sounds of one cutscene must be of one event.**
  The game keeps each sound with the events that use it ([how](../formats/sounds.md#which-sounds-an-event-knows)), and an event has the sounds of one.
  The export takes the event that has the most of the cutscene's sounds, and names each sound that is left out.
  Music has no such limit.
- **A sound that is not over at the end** holds the last picture until it is, for 5 seconds at most: an event's sounds stop with it.
  One that goes on by itself ends with the cutscene.
  A note says when a sound starts in the last half second.
- **Heard in the game** (owner, 2026-12-24): the sounds of a cutscene with `SE_Demo_Thunder_00` a second in, which also starts the music `BGM_ItemGet_Large`.
  The other names are **Preview**: read from the same data, not tried one by one.

 One of your own is a `.wav` or `.ogg` file on an audio track.

## Following and looking at someone where they are in the game

A place on the map is the same in the editor and in the game, but a character may not be: they walk about, or the cutscene puts them beside Link.
A **CutsceneLive** node goes by where someone is **in the game at that moment**.
It is a general node: it knows nothing of cameras, and whatever is under it goes with it.

1. Select the performer in the Scene dock, put the playhead at the time, and choose **+ > Where someone is in the game > Add a node that follows or looks at someone**.
   It is made with them as its **Follow** target.
   With another node or nothing selected, it is made under that node or the scene, and you choose the targets in the Inspector.
   **CutsceneLive** is in Godot's own **Add Node** window too.
2. Select the new node, look at them in the 3D tab as the picture should be, and choose **Add a camera here and cut to it**.
   Or drag any camera or node onto it in the Scene dock: its keys are changed to the new parent's space, so it stays where it was at each of them (Godot alone leaves the numbers, which puts it somewhere else).
   This is so for every keyed node of a cutscene that gets another parent, and undone with it.
3. Move, turn, zoom and key that camera as any other, with **Key the camera** or Godot's own tracks.
   Its keys are kept from the live node, so they are around the character wherever the game has them.
   To swing round someone, put an ordinary `Node3D` between the two and key its rotation.

In the Inspector:

| Value | What it does |
|---|---|
| **Follow**, **Follow bone**, **Follow weight** | Goes with a performer, a bone of theirs (`Head`, chosen from the model's own), or any other node of the scene. A weight of 0 is at **Home**, between is between |
| **Turn weight** | How far it turns as they turn. At 1 the node's +z is ahead of them, at 0 its own rotation counts. See [the second time it plays](#the-second-time-it-plays) |
| **Look**, **Look bone**, **Look weight** | Turns so that its -z, the way a camera looks, is toward them. The bone is the one the game draws, with the animation that plays |
| **Steady** | Seconds over which a bone's small movements are evened out |

All of them can be keyed, the targets too (a changed target is a jump; key the weight for a soft one).
Live nodes can be under each other: one that follows the feet, with one under it that looks at the head, is a camera that swings round someone and keeps the face in the picture.
A camera put right under a performer goes with them as well.
**Cut to the selected camera** in the same menu goes back to another camera.

Of the scene, only the camera is worked out live.
Performers are moved by the game, by their own keys and steps.
When the game does not have someone, the place the scene has them at is used.
Of several of one kind, the one nearest to where the map has it as the cutscene begins is taken, and kept.
The mod asks for `actors.read`.
**Seen in the game** (owner, 2026-12-24): a camera that goes and turns with a character.
**Preview:** the rest, such as looking at a bone, is checked in the editor and in Longshot's fake game.
Longshot calls reading bones a preview too.

### The second time it plays

The game does not put anyone back when a cutscene ends: a character whom it turned to Link still stands that way, and one who walked is where they went.
Godot's preview begins afresh each time, so this is seen in the game only.
A shot that **turns with** them, before the time the cutscene turns them, is then swung round to another side the next time it plays (seen by the owner, 2026-12-24).
A note on the cutscene says so.
There are two ways to have each play begin alike:

- **The camera goes with them but does not turn.**
  Put it under a live node of its own with a **Turn weight** of 0.
  This suits a wide shot.
  A close shot of a face wants the turn, and is right each time when it begins as they are turned or after.
- **They stand alike.**
  Key the character's place and rotation at 0 s: they are then put there as it starts.

Changing a colour or texture over time and starting particles are not offered: Longshot has no call for them, and whether the game's own events can has not been looked into.

## Live values in a cutscene

Some boxes take a value in braces, by [the names it has in Blocks](blocks.md#the-games-values) and on your screens, for what is only known in the game.
Each box lists what it takes.

| Written | What it is | Where |
|---|---|---|
| `{link:position}`, or another performer's, such as `{Saria:position}` | where they are as it happens | **Put beside someone** |
| `{link:direction}`, or another performer's | the way they face as it happens | **Turn to**, **Look at**, and the way someone faces in **Put beside someone** |
| `{link:rupees}`, `{link:maxRupees}`, `{link:hearts}`, `{link:maxHearts}`, `{link:health}`, `{link:maxHealth}`, `{link:magic}`, `{link:maxMagic}` | the number as the cutscene begins, rounded down | in a line, and in **Set a number flag** |

- **Put beside someone** puts a performer so many metres ahead of, beside and above another, wherever that one is.
- **Around Link**, a box of the cutscene, plays all of it where he is: the camera and everyone put somewhere are to him as they are to the Link of the scene at 0 s.
  He has to be a performer in the saved scene.
  The ground there may be higher or lower, and walls are not looked for.
- **Nobody walks in one around Link:** the game's walking steps take only places of the map.
- **The preview** does not move anyone for **Put beside someone**, and shows a number as it is written.
- An unknown name in braces is said on the cutscene, which is left out of the mod until it is mended.

How: the game's own steps for a place beside an actor, an invisible marker where a direction or a place around Link is needed, and flags of the mod's own that the script sets before it asks for the event ([format](../formats/cutscenes.md#steps-a-cutscene-uses)).
`CutLive.cs` has the values.

## The event behind a cutscene

Longshot has no call that opens the game's text box or starts an event.
So an export writes an event of the mod's own for each complete cutscene that has a map, and lines or anything else the game is to do.
All of it is patches and files made from nothing (no game file is copied):

- two flags, `ForgeCut_<number>_Go` (asks for the event) and `_Cue` (counts up as each box opens and closes, and once at the end);
- a row in `RSDB/EventSetting` and `GameAnalyzedEventInfo`, taken from `Npc_Hylia_MN_0XX_Default_GoBackHome_CheckRestrictedDoor`;
- in those rows, the event whose sounds it borrows, the music it starts, and the flow it calls;
- an event flow of its own, `Event/EventFlow/ForgeCut_<number>.bfevfl.zs`, written [from nothing](../formats/event-flows.md#writing-an-event-flow).
  It first calls the game's own `Common` / `AirStartUp`, which [puts Link into the event](../formats/cutscenes.md#link-in-an-event).
  It stands still at a line; for a line that the rest goes on beside, what happens in its seconds runs beside its box.
  The [steps](../formats/cutscenes.md#steps-a-cutscene-uses) are the game's own actions;
- the lines in `EventFlowMsg/RestrictedDoor`, the same words in every language, and names of your own in `ActorMsg/Npc`, each with an actor in `RSDB/ActorInfo` and `GameActorInfo` that has that name;
- in the cutscene's map an `EventRequestActor`, and a logic group whose module asks for the event while the flag is on ([its format](../formats/behaviour-and-logic.md#a-logic-module-written-from-nothing)).

The script sets the first flag and follows the count.
When the event has not started after three seconds, or the game does not know the flags (it was not started again after the export), the mod draws the lines itself, and the log says why.
**After changing lines, their times or the map, restart the game.**
Longshot takes the new script while the game runs, but the game reads events only as it starts.
So the number is made from the mod's ID and everything the event holds (name, map, lines, times): a game with the older event does not know the new flags, and the whole cutscene plays with the mod's own box until the restart.
A changed place or turn of the camera needs no restart (a changed field of view does), unless the camera then starts to move, or cuts, at another time within a line's seconds: how long the event waits after the line changes with that.
(Seen by the owner on 2026-12-24, before the number held the lines: the new script followed the old one-line event, and the second shot was cut off.)
The flags are never saved.

- **Not made yet:** the game's own camera paths and effects, items in a performer's hand, and choices in a line.

Code: `Forge.Project/Cutscenes.cs` (the file, its checks, the times and views), `CutsceneCues.cs` (what can happen, and the game's step for each), `CutsceneFrames.cs` (what follows or looks at someone), `EventSounds.cs` (the names of sounds and music, and which event has them), `Forge.Import/Events/SoundBanks.cs` and `SoundWave.cs`, `CutsceneEvents.cs` (the game's event), `Cutscenes.player.tsx`, `Forge.Import/Events/EventFlowWriter.cs` and `LogicModuleWriter.cs`, `Forge.Import/Scene/AnimationStates.cs` (an actor's animations by name); addon `ocarina_forge_cutscenes/` (`CutsceneScene.cs` reads a timeline from a scene, `CutsceneStage.cs` puts the map and clips around it).
Tests: `CutscenesTests.cs` and `CutsceneTimelineTests.cs` (played, skipped, stopped and refused in Longshot's fake game when its builder is on this PC), `CutsceneEventsTests.cs` (what the export writes), `EventFlowWriterTests.cs`, and `CutscenesWorkspaceTests.cs` (a headless editor makes one on the Animation panel).
