# Fonts

Read 2026-12-29 from the dump `TheLegendofZeldaOcarinao-cdfd46a54d`.
Used for [screens of your own](../features/your-own-screens.md#its-theme): a project gets five of them, in `res://textures/fonts/`, which its `.gitignore` leaves out as all that is the game's.

## Where they are

`Font2/Scalable/<name>.Nin_Ounce_NVN2.bfotf.zs`, or `.bfttf.zs`: 29 files, each zstd with the dump's dictionaries (`Pack/ZsDic.pack.zs`).
`Font2/Font*.bfarc.zs` beside that folder were not read.

## The file

It is a plain OpenType font whose 32-bit words were changed with a key, by exclusive or:

- The first word is a fixed number, `0x18029A7F` once the key is taken off (little endian): so the key is the file's first word XOR that number.
- The second word is the size of the font in bytes, changed with the same key, and big endian once it is open.
- Every word after that, changed with the same key, is the font: `OTTO`, or `00 01 00 00` for a TrueType one.
  The last word is filled up, so the size says where the font ends.

All 29 open that way.
Forge's reader is `Forge.Import/Fonts/GameFontReader.cs`, which refuses a file that does not come out as a font.
A mod opens the two for numbers in the same way, from the player's own game (`Forge.Project/GameNumbers.cs`).

## Which are which

| Name | Where the game has it |
| --- | --- |
| `ClarimoUDPE-Regular`, `ClarimoUDPE-DemiBold` | Most texts, and the heavier ones |
| `CetraDisplayPro-Medium` | Headings and the names of places |
| `NinDev-Number`, `NinDev-NumberDeco` | The numbers: those of the windows for what Link gets and the timers, and how many there are of an item, on its square. They have the ten digits, a space and `+ , - . / :` |
| `Nin-ZeldaGlyphs-v2-*`, `Nin-ZeldaGlyphs-v3-*`, `External`, `Symbol` | Signs, such as those of the buttons |
| The others | The other languages' letters |

A mod's text in Longshot (`font: "game"`) takes one of the first three by its `fontWeight`: 400 is Regular, 600 is DemiBold and 500 is Cetra Display (`vk_ui.cpp`, nightly-1947).
The others have no name for a mod.
A mod can still read the files (`longshot/romfs`, with `zstd: true` and the permission `romfs.read`), and draw their letters as shapes: that is how [a screen's numbers](../features/your-own-screens.md#the-letters-of-its-numbers) have them.
Both for numbers are `OTTO`, so their outlines are Type 2 charstrings in a `CFF ` table.
A `Canvas` of Longshot's fills one outline at a time, with no holes, so a digit with holes is cut across each of them.
That these three look in the game as they do in Godot was not checked there: Longshot's test game has other letters.
