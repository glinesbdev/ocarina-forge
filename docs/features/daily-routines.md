# Daily routines

A character's day: by the clock of the game it walks a rail, goes to a place and does something there, sleeps, or goes home.
It is set in the Inspector, for one of the game's characters or [one of your own](your-own-actors.md), with places and rails that are nodes of the map.

Days made with Forge were seen in the game on 2026-12-31 (nightly-2083, as a child in Kokiri Forest).
[What was seen, and what was not](#what-was-seen-in-the-game) is below.

## Give a character a day

1. Open a map's scene or its `Actors` scene and select the character.
2. In the Inspector's **Day** section press **Add a part**.
   A part is one line, such as "9:00 at Well, sits on the ground"; click it for its settings.
3. Choose what it **Does**, and its place or rail.
   **New place** makes a place on the ground beside the character, under `Places`; move it where you want it.
4. Add the next part and give it its hour, and so on.
5. Press **Show its day in the map** and pull the hour.

Save the scene, and the day is in the mod.

| Setting | What it is |
| --- | --- |
| **From** | The hour it begins to do this, until the next part's. A day with one part has none: it holds at every hour |
| **Does** | **Walks a rail**, **Goes to a place**, **Sleeps at a place** or **Goes home** |
| **Rail** | A `Path3D` of the map, the game's or [a new one](actor-parameters-links-rails.md#links-and-rails), with Godot's node picker or dragged from the scene tree |
| **Place** | A `Marker3D` of the map. Its blue arrow (Z) is the way the character faces |
| **Animation** | What it does at the place, of what its body has. The names are the game's; those that say little have a word beside them |
| **Skips the walk** | It is put at the place without walking there, as soon as Link cannot see it happen |
| **Walks or runs** | How it gets there. Running is offered only where the body has a run that arrives |
| **In a bed** | For a place on one of the game's beds. It lies on top of the blanket |

**Before the first hour** of a day the last part of the evening still holds.

**Goes home** is a place to stand, best out of sight, behind a door for one.
The game does not take the character away there.

**Sleeps** is a place with an animation that sleeps.
Lying down, sitting on the ground and sitting on a chair are different animations, and few characters have all of them.
With **Skips the walk** it stands at its bed for about a second and then lies; no animation of lying down comes between.

**Skips the walk** waits for Link.
While he is near, or would see the character appear at its place, the game leaves it where it is, also after the hour has come.
Once he is away, it is at its place.
A character whose part begins while Link is somewhere else is there when he comes.

**A place** is any `Marker3D`; those of **New place** are together under `Places`, beside `Rails`.
Moving, turning, renaming and deleting it are Godot's own, and the day follows.
Several parts and several characters can name the same place, but two characters who stand on one place push each other.

**In the game** says what the character does by itself.
A usual day of yours takes the place of all of that, also of its days in the story.
Only at the steps of a few quests, which give a character a day of their own, does the game's go first; the section says so for the 45 characters who have such a step.

What a character says when Link talks to it stays as it is.
To have it say something else by the hour, choose **The hour of the day** in [a conversation of your own](your-own-conversations.md).

## Another day while a flag is on

**Add another day for when a flag is on** gives the character a second day, for a [flag of your project's](flags.md) or an on/off flag of the game's, while it is on or while it is off.
The last one that holds is its day.
The change comes at once, also while Link watches; only a part that skips the walk waits for him to be away.
A flag that a [Blocks](blocks.md) rule, a conversation or a cutscene sets does it; nothing more is needed.

A character can have only other days, and keeps the game's own for the rest of the time.
Longshot has one set of places and rails for all days of a character, so this does not work where the game's own days of this character go to places too; the section says so where it is.
Give it a usual day of yours as well then.

## See it before you play

**Show its day in the map** puts a stand-in where the character is at the hour of the slider, with its animation, and draws its ways between the places.
**Preview the characters' day** in the OcarinaForge dock shows all characters of the open map that have a day, or the selected ones.
The preview follows as you change a place or a part.
It is never saved.

How long a way takes is not shown: in the game a character sets off at the hour, and is there when it is.

The section also looks at the ground that the game's characters find their way on, and says when

- a place or a point of the rail is beside, above or below that ground (**Put ... on the ground** moves the place there);
- no way leads from the place before to this one: characters take no ladder and no jump;
- the way is narrow somewhere: characters got through such places, and got stuck at one. At the door of Link's house one stood still for a moment before going in, and came out without stopping;
- another character stands where this one goes.

It does not know what else is in the way: the fire pit of Kokiri Forest is not in that ground, for one.
Hyrule Field's ground is in tiles that are not read for this, so nothing is said there, and the ways are drawn as straight lines.

## One day for all of a kind

The game has one schedule for an actor, not for each one placed.
So a day of one of the game's characters is the day of every one of that kind, in all maps.
For this one alone press **Make my own from this...** at the top of the Inspector and give yours the day.
Two placements of one character cannot each have a day: the second is refused where you make it, and by the export when they are in different maps.

## What a day cannot have

These are Longshot's, and the section says them where you meet them.

- At most 10 parts a day, no two at the same hour.
- At most 9 places in all days of a character together.
  One it goes to twice counts twice.
- One rail in all its days together, one home and one bed.
- A rail of at most 64 points that lie at least 0.65 m apart.
  The curves of its handles are kept with points put in between.
- Everything in the same map, and that the child's or the adult's.
  A character that both ages share, one in the map's dynamic file, and maps with no age in their file's name have no days.
- A character that came with [a new map of your own](new-maps.md) from the one that was copied has none; one you put there has.
- A new character with a day cannot have a **Condition**: give it another day for that flag instead.
- One that keeps a shop has none: its goods stay where they are.
- A rail under **Connections** and a day exclude each other.
  A day walks its rail by itself.

## Which characters can have one

**Most can walk.**
Of the 318 characters with a schedule 234 can.
Five of those, two girls of Kokiri Forest as child and adult, lack some steps of their walk and are lent them: they walk with the boys' clips, which the mod names and does not hold.

**The others can only skip the walk.**
The game never has them walk: their animations have an empty place where the walk should be, and a girl like that had no normal steps in the game.
Among them are three more girls of the forest (`Npc_Kokiri_009`, `012` and `013`), Saria, Fado and the young Zelda.
The section says it, and offers no walk for them.

**A few have ways of their own.**
Most characters share one brain, which keeps to a schedule; 229 of the 318 do.
Of the others some keep watch, play music or swing a stick besides, and 19 have no brain at all; the section says so, and whether they keep to a day was not seen.
One kind was: Mido and the boy `Npc_Kokiri_007_Child` stand in Link's way by nature.
In the game that boy walked to a place though he was to skip the walk, and went back to stand in Link's way.

## When it does not do what you set

- **The clock stands still.**
  The game holds it at times.
  A new game stays at 6:00 until Link first comes to Hyrule Field.
  After that it stops at 15:00 each day, until the scene that plays in Hyrule Field has been; so a part of the evening does not come before that.
  An hour later than 15:00 that is set by hand runs on.
  Longshot's Debug > Cheats > World > Time of day sets the hour.
- **The character is not there.**
  Far from Link it is not in the game at all.
  When he comes back it is where its hour has it.
- **It has not left yet.**
  In the game they left 2 to 3 seconds after the hour turned.

## What was seen in the game

With days written by hand for Longshot and with days made with Forge (nightly-2083, 2026-12-31), as a child in Kokiri Forest:

- a small ring walked with a stop, and three places by the hour with sitting, stretching and the right way to face, by characters of the mod's own and by one of the game's;
- normal walking with lent clips, by a character of the mod's own and by one of the game's, where both had slid before;
- sleep at a place outside and in a house, and a home behind a door, in and out again, also in a day made with Forge;
- a day changed by a flag while Link watched, and another day beside the one a character of the game has;
- the right place after going away and coming back, and after saving and loading;
- talks that go by the hour;
- a day of six parts;
- a grown-up's run to three places, where she slowed down and stopped;
- a grown-up who skips the walk, also in Link's bed;
- a child of the forest who skips the walk: it stayed where it was while Link stood 2 m away, and was at its place once he was some 30 m off.

Not seen yet: another map, and a rail with handles.

## In the mod

The day is kept in the metadata `ocarina_day` of the character's node, with the paths of its places and rail; it is the only place.
A project without one exports what it did before.

The export writes Longshot's `schedule()`, and `path()` for the rail, into Forge's content module (`src/forge-content.ts`, permission `content.add`).
A rail that only a day walks is not a rail of the map's patch as well.
A new character with a day is placed by Longshot's `place()` there, not by a patch, with its parameters in `patches/`.
Longshot names what it makes itself, so anchors and names of the character's prefab part are left out for it.
The mod asks for Longshot 4.3.0 or later, and one that lends a walk for the feature `content.animationFile`, which nightlies have since nightly-2000 and no release has yet.

`mod check` knows no wrong animation and no wrong entry point, so an animation that is chosen here is one whose clip was found in the game's files.

Code: `Forge.Project/CharacterDay.cs` (the day and what stops it), `DayPaths.cs` (a rail as points), `DayContent.cs` and `DayParts.cs` (the export), `DayGround.cs` (what the ground says); `Forge.Import/Scene/ActorDay.cs` (the game's day), `WalkingBody.cs` (what a body can do), `Forge.Import/Terrain/MapNavigation.cs`; add-on `KeptDay.cs`, `DayMaps.cs`, `DayFacts.cs`, `ActorInspectorDay.cs`, `DayFields.cs`, `WalkPreviewDay.cs`, `MapEditDockDay.cs`.
Tests: `CharacterDayTests.cs`, `WalkingBodyTests.cs` (with Longshot's builder) and, with Godot, `CharacterDayEditorTests.cs`.
The game's side: [Schedules](../formats/registering-events.md#a-characters-day), [bodies and their clips](../formats/animations.md#which-bodies-walk-run-and-sleep), [navigation of a map](../formats/terrain.md#the-navigation-of-a-single-map).
