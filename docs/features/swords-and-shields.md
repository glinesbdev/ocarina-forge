# Your own swords and shields

A sword or a shield of your own, made from one of the game's: with another name, icon and price, harder or weaker, longer or shorter, with another look or a shape you made, for young Link, grown-up Link or both.
It is [an item of your own](your-own-items.md) like any other, and that page has what all of them have.
This one has what Link wears beside that.

**What was seen in the game** (2026-12-31 and 2027-01-01, Longshot nightly-2083), with mods of Forge's:

- swords and shields with a name, an icon and a sheath of their own, each in the square it is said to be in;
- shapes put together in Godot, for a sword, its sheath and a shield: in Link's hand, on his arm, on his back and in the + menu, with the picture that Forge draws of them;
- shields of boxes that turn about their own middle in the + menu, and sit on his arm and on his back as the game's do;
- a shield made from the Mirror Shield that [fits young Link](#a-shield-too-large-for-young-link): on his arm, blocking a hit as he stands, and on his back once the sword is away;
- the look and the sheath of the Master Sword on a sword made from the Kokiri Sword, and the look of the Mirror Shield on a Deku Shield;
- one made from each of the six but Biggoron's Sword, and a copy of the Master Sword worn by young Link;
- a sword and a shield out of a chest, which Link holds up and turns as he does the game's, and a sword and a shield taken from the ground;
- one worn by both Links in the squares of both, put on from either, and changed for the game's Master Sword and Hylian Shield and back;
- a strength of 4, which took off four times as much as 1;
- the reach: a blade of 3 m hit from 2.49 m away, one of 1.26 m from 1.67 m at most, and one like the Kokiri Sword from 1.46 m;
- what he wears and has is kept by a save and a load, and as Longshot changes his age.

**Preview: not seen in the game yet:** one that Link gets in a conversation or in a shop, one on a shop's shelf, one made from Biggoron's Sword, and [what he wears after the game itself changes his age](#when-link-changes-his-age).

## Making one

- In FileSystem, right-click `res://`, `items/` or a folder of `mod/`, and choose **Create New > Item...**.
  **Swords and shields, which Link wears** head the list.
- Or choose one in the **Game Library** and use **Make my own from this…**.

What it is made from decides what it does in Link's hands.
The dialog and the Inspector say it, as the game's files have it:

| Made from | For | What it does |
| --- | --- | --- |
| Kokiri Sword | young Link | One hand, with the shield in the other. Strength 1. |
| Master Sword | grown-up Link | One hand, with the shield in the other. Strength 2. |
| Biggoron's Sword | grown-up Link | Both hands, so no shield is up while he holds it. Strength 4. |
| Deku Shield | young Link | Of wood: fire burns it, and it is gone. A Like Like can take it. |
| Hylian Shield | both | Too large for young Link, who has it on his back and crouches under it. A Like Like can take it. |
| Mirror Shield | grown-up Link | It throws light back. Too large for young Link as well, where one made from it is for him. |

**The story asks for the game's own by name.**
One made from the Master Sword does nothing at its pedestal.
The Kokiri at the forest's edge want the real Kokiri Sword and Deku Shield, whatever else Link wears.

None can be made from the Giant's Knife, which breaks into a thing the game finds by name, from Dark Link's, or from clothes, boots and masks.

## Changing it

Select or double-click `item.json`: the Inspector has its rows.
Each shows the game's value until you change it, can be undone, and has an arrow that puts the game's back.

| Section | Rows |
| --- | --- |
| **Item** | As for any item, and **Make a picture of it** |
| **Sword** | What it does, **Strength**, **Reach** |
| **Shield** | What it does, and **Fits young Link** for a large one that he wears |
| **Link's bag** | **Worn by**, **Square**, **Price in a shop**, **Worth** |
| **Shape** | **Make a shape of its own** or **Open its shape**, **Choose a mesh file** |
| **Look** | **Looks like** |
| **Pictures**, **Its sheath's pictures** | A PNG of yours for each colour picture of the game's model |

A shield has no numbers: none was found in its files.

- **Strength** is how much a hit takes off, from 1 to 100.
  A jump and a spin take off more, as with the game's.
- **Reach** is how far from Link's hand it hits, in metres, from 0.3 to 10.
  It is the number in the item's file, and [the scene of its shape](#how-far-it-hits) shows it.
- **Worn by** is young Link, grown-up Link or both.
- **Looks like** has the swords for a sword and the shields for a shield.
  A sword's sheath comes with the look.

### A shield too large for young Link

The game marks the Hylian and the Mirror Shield as a grown-up's.
Young Link has such a shield on his back while he fights too, and crouches under it.
One of yours made from them does the same (seen in the game, 2027-01-01).

**Fits young Link** takes that mark off yours, so he holds it on his arm and stands behind it, as he does with the Deku Shield (seen in the game, 2027-01-01).
It is there where the shield is for young Link or for both.
One made from the Deku Shield fits him as it is.

### Where he finds it

A sword or a shield is on the **Equipment** page of the + menu, where Link puts it on.
It is not on your mod's own page, and not in Quick Select.

The page has three squares for swords and three for shields, and a mod cannot add one.
A square shows the first thing in it that Link has and may wear at his age, and the game's come before yours.

- **Where the game has nothing**, which a new one begins with, is a square whose things of the game's are for the other Link.
  For young Link a sword is in the square of the Master Sword or of Biggoron's, for grown-up Link in that of the Kokiri Sword.
  One for both is in one square as a child and in another once he is grown up.
  Each of them has it in the other's square too, after everything else, so he can see it twice and put it on from either.
- **In grey** is what only the other Link can wear, where nothing else is in the square, as with the game's own.
- **In the square of another** it is shown only while Link does not have that one.

There are few such squares: two for a sword and one for a shield as a child, one of each once he is grown up.
Two of yours take different ones where they can.
Where they cannot, the first by its name is shown, and the other only once he does not have that one.
The Inspector and the export say so.

How the game chooses what a square shows is in [what Link wears](../formats/items-and-shops.md#what-link-wears).

### When Link changes his age

The game keeps what each of the two Links wore by its name, and puts it on him again as he comes back to that age.

- **A sword** of yours is put on again like the game's.
- **A shield** of yours is not: the game does that for its own three only, and has him wear none.
  It is still his, on the Equipment page.
- **The first time** he grows up he has the Master Sword on, and the Hylian Shield if he has one.

This is read from the game's own event for it, and was not seen yet.
Longshot's own change of age, which its Debug tab and a mod's `player.setAge()` make, leaves on him what he wears, even what only the other Link can wear (seen in the game).

## A shape of your own

**Choose a mesh file** takes a `.glb`, `.gltf` or `.obj` as it is, for the sword or for its sheath.
A file from outside your project is copied into `items/<id>/mesh/`.
That is all an author with a finished model has to do.

**Make a shape of its own** makes the scene `items/<id>/shape.tscn` and opens it:

- **Sword** and **Sheath**, or **Shield**: put your meshes under these.
  A file dragged in from FileSystem, or a `MeshInstance3D` with one of Godot's boxes and cylinders, moved, turned and scaled as in any scene.
- **Hand** is a small cross where Link's hand is: the middle of the scene.
  The blade goes along +Z (blue), a shield's front looks along +Y (green) with its top at +Z.
  A mesh that clearly lies otherwise is said, with how to turn it.
- **The middle of a shield is not at his hand**, but 8 to 14 cm beside it: the game turns a shield about that point, and hangs it on his back by it.
  The node **Shield** is there already, so put the middle of your mesh at the middle of that node.
  A shield whose middle is more than 10 cm away is said, with where to move it.
- **A flat shield** can have Link's fist show through it, as the game's are hollow behind.
  Move it a few centimetres out, along +Y, and compare it with the see-through one.
- **TheGames** is the game's own, see-through, to line yours up with.
  Hide it with the eye in the Scene dock.
  It is never in your mod.
- **Reach** is where the sword hits, [below](#how-far-it-hits).

Save the scene, and the Inspector says what was made of it: triangles, width and length.
An export makes it again from the scene, so what is in the mod is always what the scene has.
If it cannot be made, the sword has the game's shape and the export says why.

- **Several materials** become one picture, plain colours too.
  Colour, roughness and metal are in it, with a colour over a picture as Godot shows it.
  A picture that repeats is laid out as often as it is seen.
  Where that is too much for one picture of 2048 x 2048, it is made smaller and that is said.
- **Not in it:** relief (normal maps), glow, see-through parts, colours of corners, and a shader of yours.
  Each is said for the material that has it.
- **Metal** shows only where the game's model knows it: a shield made from the Deku Shield and every sheath have none, which is said.
- **Left out and said:** CSG shapes (use **CSG > Bake Mesh Instance**), and the game's own models and pictures.
  A hidden mesh is left out too.
- **An empty Sword or Shield** has the shape of the game's until you put something under it, and the Inspector says so.
- **An empty Sheath** is the game's: that of **Looks like**, which then is called **Its sheath is that of**.
- **To have the game's shape again**, delete `shape.tscn` in FileSystem.

### How far it hits

**Reach** in the scene is a capsule from behind Link's hand to the end of where the sword hits.
Pull its far end by the handle and save, and the number in the Inspector follows.
Change the number, and the open scene follows.

The number in `item.json` is what counts, as a sword without a shape of its own has no scene.
How wide it hits and where that begins stay the game's.
Until you choose a number, a shape of your own hits as far past its tip as the game's sword does past its own.

### A picture of it

**Make a picture of it**, below **Icon**, has Godot draw your shape as the game draws its own: on clear ground, a sword leaning to the right, a shield from its front, with the soft shadow under it.
It is as large as the game's, 683 x 683 for a sword and 341 x 341 for a shield, in the item's folder as `drawn.png` and `drawn_shadow.png`.
Press it again once the shape has changed.

It is for a shape of your own only.
A picture of the game's model would be the game's art, which a mod must not hold.

## Giving it to Link

Everywhere [an item of yours can be given](your-own-items.md#giving-it-to-link): a chest, a pot, an enemy's drop, a shop, a conversation, a quest's reward, a rule in Blocks, and on the ground in a map.
He has it then, and puts it on himself in the + menu.

### As he gets one

Out of a chest and in a conversation, Link holds it up over his head, where it turns, and its name and text are below.
The game has a thing of its own for that, beside the sword or the shield itself, and your mod has a copy of it that looks like yours and gives him yours.
Forge makes it for those that are handed to him that way, and you need do nothing for it.
A rule in Blocks gives him one without a window: use **show it** there.

**In Blocks** yours are in the lists with the game's, marked *this mod's*: [give, take, show it, what he wears, what it was hit with](blocks-triggers-and-actions.md).
**Put on** cannot put on yours: Longshot takes the game's names only.
The card says so where you choose it.

## In the mod

Each is one line of Forge's content module, `item()`, with an entry in the table of the Equipment page's squares.
A mesh is `items/<id>/sword.lsmesh` and `sheath.lsmesh`, or `shield.glb`, with a picture for its colour and one for its roughness.
Beside what other items ask for, the mod asks for `content.patch`, for the table of the squares.
What Link holds up is one more `item()`, named `Held` and its id, for each that a chest or a conversation gives.
That, and one made from the Deku Shield, need a Longshot with `content.item.gameParams`, which the manifest asks for.

## Files and code

`item.json` has these beside [the keys of any item](your-own-items.md#files-and-code):

```json
{
  "from": "Weapon_Sword_Kokiri",
  "strength": 4,
  "reach": 1.6,
  "wornBy": "both",
  "square": "Weapon_Sword_Biggoron",
  "look": { "model": "Weapon_Sword_Master" }
}
```

`wornBy` is `young`, `grownUp` or `both`, `fitsYoung` is `true` for a large shield that young Link holds on his arm, `square` is one of the game's whose square it shares, and `sheath` has the sheath's pictures as `look` has the sword's.
`items/<id>/made/` has what was made of the scene: Forge writes it, and Godot does not look into it.

Code: `Forge.Project/OwnGear.cs` (what the game's six are, and the squares), `GearEdits.cs` (the keys above), `GearShape.cs` (the files made of a scene), `GearAtlas.cs` (one mesh and one picture of several, and the icon), `OwnGearExport.cs`, `GearHeld.cs` (what Link holds up), `OwnItemCopies.cs` (whose each of those is, for Blocks), `GearBlocks.cs`; `Forge.Import/Scene/GlbMesh.cs`; add-on `ItemInspector.Gear.cs`, `GearShapes.cs` (the scene), `GearMeshes.cs` (what is read from it), `GearPortrait.cs` (the icon's picture), `OcarinaPlugin.Gear.cs`.
Tests: `OwnGearTests.cs`, `GearAtlasTests.cs`, `GearBlocksTests.cs` and, with Godot, `GearEditorTests.cs`.
