# Link's look

Link in other clothes: a colour of yours for the cloth, pictures of yours for anything else of him, and for the grown-up another of the game's models.
It is one file, `looks/Link.json`, for both of him and for the two tunics of the game's.
A tunic that is a new thing of its own, and leaves the game's as they are, is [an item of yours](swords-and-shields.md#tunics).

**What was seen in the game** (2026-12-31 and 2027-01-01, Longshot nightly-2083), with a mod made with this file:

- a colour for the clothes and the cap of young and grown-up Link, as he walks about and in the + menu;
- young Link asleep as Navi wakes him: his clothes in their colour, and the cap beside him in that of his shorts;
- those shorts, from below, as he climbs a ladder;
- a picture for what is no cloth, the boots of the grown-up, as he walks about and in the + menu;
- the game's Zora Tunic in another colour as he wears it;
- all of it after a load, and as Longshot changes his age.

With a mod made by hand that does the same: Dark Link's model on the grown-up, running, rolling, his sword and shield, his face, and in the + menu.

**Preview: not seen in the game yet:** the Goron Tunic in another colour, the two tunics on the ground and on a shop's shelf, Link in other cutscenes, and Dark Link's model from this file and while he swims, climbs, rides or uses the Hookshot.

## Making it

In FileSystem, right-click `res://`, `looks/` or a folder of `mod/`, and choose **Create New > Link's Look**.
There is one of it, so no name is asked, and it is opened if it is there already.
Select or double-click `looks/Link.json` later, and the Inspector has its rows.
Each shows the game's until you change it, can be undone, and has an arrow that puts the game's back.

| Section | Rows |
| --- | --- |
| **Young Link** | A portrait, **Clothes**, **Shorts** |
| **Grown-up Link** | A portrait, **Looks like**, **Clothes** |
| **His Goron Tunic**, **His Zora Tunic** | The colour of the cloth |
| **…'s pictures**, one for each of the four | A PNG of yours for each colour picture, and **Paint over the game's picture** |

- **A colour** is for the cloth: Forge makes a picture of it with a weave of its own, and the game's folds, seams and dirt stay, as they are in other files.
- **The portrait** is the game's model with what you chose, for you to see in the editor only.
  The game adds light, dirt and a tint that Forge does not draw, so take it for the colours and not for how he will look.
- **Pictures** are named by what they are for where that is known, such as the eyes or the trim of the hood.
  One of yours can be of any size, with everything in it where the game's picture has it: **Paint over the game's picture** begins with a copy of that.
  That copy is the game's art, so do not share a mod with it: the export says which those are.
- **A picture goes before a colour** where a cloth has both.
- **The shorts** of young Link end above the hem of his tunic, so they are hidden as he stands.

### Everywhere he is seen

The game has several figures of him, and the file changes all of them.
With only one of them changed he would wear the old clothes in the + menu or as Navi wakes him.

| Part | Its figures |
| --- | --- |
| Young Link | In play, in the + menu, as Navi wakes him, and his cap beside him there, which has the colour of his shorts |
| Grown-up Link | In play, in the + menu, and the one he is based on |
| The Goron Tunic, the Zora Tunic | As he wears it, on the ground, and on a shop's shelf |

It changes the looks in games that are already going on too, after the game's next start.
It does not change while the game runs: a mod cannot do that.

### Another model for the grown-up

**Looks like** has the game's models that have every bone his movements use.
Few do: Longshot refuses a model that lacks one, and the whole change with it.
Forge looks for them once, which takes half a minute, and remembers them for this game.
There is one, **Dark Link**.

With another model he has its colours: Longshot takes another model or new pictures, not both.
His own colours and pictures are then not shown, and stay in the file until you choose his own look again.

A tunic is put over him as before, whatever his model is.
Young Link has no such row: none of the game's models has all of his bones.

### What stays as in the game

- **The films.**
  What runs on the title screen, the story before a new game and some later scenes are videos, 26 in all (`Event/Movie/*.webm`), and no colour reaches them.
  Link is in green on the title screen whatever the file has (seen in the game).
- **The picture of his clothes, of the Goron Tunic and of the Zora Tunic in the + menu.**
  Longshot can change one, with a file of the game's own kind at `UI/Tex/Icon/<actor>.bntx.zs`, and its shadow at `UI/Tex/IconSh/<actor>_Sh.bntx.zs`.
  Forge does not make that kind of file.
  If you have one, put it into the mod's folder yourself, at `romfs/UI/Tex/Icon/Armor_Adult_Goron.bntx.zs` and the like (read in Longshot's docs, not seen in the game).
  A tunic of your own can have any picture.
- **Parts of him**: one part replaced, a mesh of yours, boots, masks and gauntlets.
- **Others in the same cloth**, such as Mido, Saria and Link's bed.
- **Navi and Epona.** Epona is an actor as any other: choose her in the Character tab.

## With a look of the Character tab

The Character tab writes `looks/<actor>.json` for one actor, and can do so for a figure of Link's too.
Where both change the same figure, `looks/Link.json` is used and the export says so.
Clips of the Character tab for Link go into the same change, so they are kept.

`looks/Link.json` is found by its name.
Renamed or moved it is not read, and Forge offers to put it back, as it does for `flags.json`.
Delete it to have Link as in the game again.

## In the mod

One `changeActor` for each figure, in Forge's content module, with the pictures beside it.
A figure that gets animations of yours too is changed in copies of its files, as other actors are ([how](../formats/actor-files-and-changes.md)).
A colour is a picture of 512 x 512 in one colour, and one file for all figures that have that cloth.
A project without `looks/Link.json` exports as before.

## Files and code

```json
{
  "young": { "colours": { "<texture>": "#6b3fa0" } },
  "grownUp": { "model": "Player_Adult_Dark" },
  "goronTunic": { "skin": { "<texture>": "cloth.png" } }
}
```

`young`, `grownUp`, `goronTunic` and `zoraTunic` are the four parts, and what a part does not name is the game's.
`colours` has a colour by the name of the cloth's texture, `skin` a PNG in `looks/Link/<part>/`, `fromGame` those that began as the game's, and `model` is for `grownUp` only.
What cannot be read is left out and said, and the rest is used.

Code: `Forge.Project/LinkLooks.cs` (the file, the figures, the models that fit, the export), `ClothPicture.cs` (a colour as a picture of cloth), `ActorLooks.cs` (what it shares with the looks of other actors); add-on `LinkLookSettings.cs` (the rows), `LinkGame.cs` (what is read of the game), `LinkPortrait.cs`.
Tests: `LinkLooksTests.cs` and, with Godot, `LinkLookEditorTests.cs`.
