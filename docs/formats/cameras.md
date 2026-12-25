# Cameras

### The camera's angle in an event

`EventMoveToTargetPosCamera` of `EventCamera` (2,029 uses in the 1.1.0 dump's events) has the vertical angle in `TargetFovy`, 50 in about half of them, with `FovySetType` 0 nearly always and the time of the move in `MoveTime`.
Longshot (nightly-1759) gives a mod's camera override its place and direction during an event, but not its angle: its lens step leaves event cameras out.

What its parameters mean is read from how the game's events use them (2026-12-24):

| Parameter | Meaning |
|---|---|
| `FovySetType` | 0: `TargetFovy` is the angle itself. 1: it is added to the one there is |
| `PosVectorSetType`, `AtVectorSetType` | What the camera's place and the point it looks at are counted from. 0: the map. 1: where they are now, so 0,0,0 keeps them. 3 and 4: the first and second actor of the step |
| `MoveTime` | Frames, 30 a second. 0 is at once |
| `StartAccelerateRate`, `EndRecelerateRate` | How softly the move begins and ends. 0 for both is taken to be an even move |

About a dozen of the game's own steps change nothing but the angle (`Dm_WaterTemple_0021` over 41 frames, `FairySpirit_AppearPoint` to 55 degrees).
Forge's cutscenes write such steps: type 1 with 0,0,0 for the place and the point, type 0 for the angle, and not waited for.
**Seen in the game** (owner, 2026-12-24, nightly-1759): the angle as a cutscene begins and at a cut.
Not seen yet: a move over time, and so whether it is even.

## Camera animations (.camera.bfres)

`CameraAnimation/<name>.camera.bfres.zs` has the cameras of a cutscene: 236 files with 1,290 shots in the 1.1.0 dump, read and written again on 2026-12-24 (`Forge.Import/Bfres/CameraFile.cs`).
It is an FRES of version 10 with scenes (`FSCN`) and no models.
Offsets are from the start of the file.

| Offset | Field |
| --- | --- |
| `+0x18` | u32, where `_RLT` is |
| `+0x1C` | u32, the file's size |
| `+0x98` | the array of `FSCN`, 0x60 bytes each. 0 in 49 files, which hold another file instead (pointer at `+0xB8`) |

An `FSCN` is a shot: its name at `+0x08` and its one camera, an `FCAM`, at `+0x18`.
The `FCAM`:

| Offset | Field |
| --- | --- |
| `+0x04` | u16 flags. `0x100`: the camera has angles, else a point it looks at. `0x400` is always there (perspective). `0x004`: loops |
| `+0x08`, `+0x10`, `+0x18` | the name, the curves, the base values |
| `+0x30` | i32, the frames, 60 a second |
| `+0x3A` | u8, how many curves |

**The base values** are 11 floats, which stand for what has no curve: near, far, aspect, the vertical angle in radians, the place (x, y, z), then the angles in radians or the point looked at (x, y, z), and a lean.
The angles turn about y, then x, then z, and the camera looks along its own -z: they are a Godot `Camera3D`'s `rotation` as it is.
The lean is the camera's own turn about z, and counts only with a point.
754 shots have angles and 536 a point.

**A curve** is 0x30 bytes:

| Offset | Field |
| --- | --- |
| `+0x00`, `+0x08` | its frames, its keys |
| `+0x10` | u16 flags. Bits 0-1 the frames' type (1: u16 in 32nds of a frame, 2: u8), bits 2-3 the keys' (0: float, 1: u16, 2: u8), `0x400`: the frames have the scale at `+0x20` |
| `+0x12` | u16, how many keys |
| `+0x14` | i32, which base value, as a byte offset |
| `+0x18`, `+0x1C` | float, the first and last frame |
| `+0x20`, `+0x24`, `+0x28` | float, the frames' scale, the values' scale, the values' offset |

All 5,279 are cubic, with a value and a slope for each frame in it (Hermite).
When the keys are whole numbers, two floats come before them: the slopes' scale and offset.
**A corner is two keys on one frame** with the same value and two slopes, 36,972 times.
Never do two on one frame have other values.

**`_RLT`** ends the file: the magic, its own offset, the number of sections (6) and 0, then 24 bytes for each section (a pointer, the offset, the size, the first entry, the number of entries) and 8 for each entry (u32 position, u16 structs, u8 pointers in each, u8 other words between).
**Every pointer has to be in it.**
The first section is the file's data, so what is added goes before the table and makes that section longer.
In 78 files the last section has the file it holds, with a pointer of its own.

**Writing one:** Forge changes only the curves that are to be changed.
A key that stays keeps its bytes.
A curve with as many keys as before is written where it was; one with more or fewer gets new arrays before a moved `_RLT`, and so does a value that had no curve.
Checked on every file of the dump with 2,892 changes: the changed values read back, nothing else differs, and a [Longshot asset patch](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/files.md#asset-patches) gives the same file.
The patch has a median of 121 bytes.
Longshot's own builder (nightly-1759) makes the same file of such a patch as Forge does.
**Seen in the game** (owner, 2026-12-24, nightly-1759): the first shot of `Dm_Kokiri_0030` held at one view, in a file that grew by 120 bytes, so its `_RLT` was a moved one.
A shot that moves by changed keys was not seen yet.

## Cutscene cameras (`CameraAnimation/*.camera.bfres.zs`)

Counted in one dump of the game (2026-12-24; its files say `Product.110`).
Forge does not read these files; this is what was seen on the way.

- 236 files with about 1,290 camera shots; 261 event files hold timelines.
  A timeline plays a shot with `EventMoveCameraAnimationInstructions` (967 uses).
- The file is a BFRES whose scene animation (`FSCN`) holds camera animations (`FCAM`, version word 0x500), one for each shot.
- In an `FCAM`, the last frame's number is at +0x30.
  The base values are floats, behind the pointer at +0x18: near, far, the picture's shape, angle of view (radians), position (x, y, z), direction (x, y, z), twist.
  Curves change them over the frames.
- Shots are 290 frames long at the median, 2,719 at most.
  In `Dm_Awake_Fire` each of the 14 shots has as many frames as its clip on the timeline.
- **Not worked out:** frames per second, and whether the direction is angles or a point to look at.
