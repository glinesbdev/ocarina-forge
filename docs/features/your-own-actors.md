# Your own actors

**Preview:** seen in the game on 2026-12-26 (Longshot nightly-1947) with a Kokiri (name, another look, something in the hand, a conversation) and a Wolfos (health, attack power, drops, the white look, and one that a Blocks rule made appear).
The other settings, and other kinds of actor, are not seen yet.
A character, an enemy or an object of your own, made from one of the game's: a Kokiri with a name and a conversation of its own, a Wolfos with more health that drops red rupees.
The game's own actor stays as it is, wherever the game places it.
The mod needs Longshot v4.3.0 or newer, whose `actor()` makes the copy on the player's PC.
To change every one of the game's instead, see [A character's look](characters.md#a-characters-look).

## Making one

1. In the **Game Library**'s **Actors**, choose an actor and use **Make my own from this…**, or right-click it.
   Or select an actor placed in a map: its **Actor** section in the Inspector has the same button.
2. Give it a name.
   The line below says which folder it is kept in: `actors/<id>`, with an id made of the name.
3. For a placed one, **Turn the selected one into it** has the new actor stand where the selected one stood, with its settings, its condition and the links you made.
   It is one step to undo, which leaves the new actor in FileSystem.
   The links and the rail the game itself gives the selected one are not carried over.
   When it cannot be turned (a building's part, an actor of a scene inside the open one, one with something of yours under it), the dialog says why.
4. **Make** writes the folder.
   When no placed actor is turned into it, its scene opens.

Nearly every actor of the game can be copied; the dialog says why one cannot.

## In FileSystem

An own actor is a folder in your project: `actors/<id>/<id>.tscn`, the scene, and `actors/<id>/actor.json`, all that is different of it.

- Double-click the scene to edit the actor.
  A double click on `actor.json` opens it too, and the Inspector says in a few words what the actor is.
- Drag the scene into a map to place one, as often as you like.
- Rename the folder to rename the actor's id: letters and digits, a letter first, 24 at most.
  Its scene is renamed with it, and its placements in every map go along.
  Your [blocks](blocks-triggers-and-actions.md) say the new id in every box that holds the actor.
  A [label of your own](your-own-screens.md) over it stays over it.
  Your scripts and content files stay as they are: Forge names those that still say the old id, for you to change.
  A name that is no id is asked about: rename it to one that is, or keep the folder, which is then not in your mod.
- Duplicate the folder to have a second one like it.
- Delete the folder to remove the actor.
  A map does not open with a placement of what is gone, so Forge asks what becomes of them: the game's actor again, or taken out.

Changing placements after a rename or a delete saves the scenes you have open, and opens the changed ones anew, so what you did in them before cannot be undone any more.
A map that needs another file that is not there is left as it is, and named.
A closed scene is backed up under `.ocarina/backups/` before Forge changes it.

## Changing it

Open its scene and select the root.
The Inspector then has these sections.
Each row can be undone, and its arrow puts the game's value back.
A row is there only when the actor it is made from has a value for it that a copy can change; until you set it, it shows the game's.

| Section | Rows |
|---|---|
| **Your actor** | **Made from** (cannot be changed), **Name**, **Health**, **Attack power**, **Seen from** (how near the player must be for it to be there, in metres) |
| **Drops** | **Drops**: as in the game, nothing, or one thing; **How many** |
| **Look** | **Looks like**: another of the game's models with its colours, first those of the same body |
| **Sounds** | **Sounds like**: another of the game's actors ([Music and sound](music-and-sound.md#an-actor-that-sounds-like-another)) |
| **Pictures** | A PNG of yours for each colour picture of its model, and **Paint over the game's picture** |
| **Holds** | **Right hand** and **Left hand**, for characters whose model has them |
| **Conversation** | **Says**: a conversation of your mod, in place of all it says in the game |
| **Shop** and **Goods** | For one made from a shopkeeper: [what it sells](shops.md#shops-of-your-own), apart from the game's shops |

- **Name** is there for characters and enemies whose name the player can read, and is the same in every language.
- **Health** and **Attack power** are there for those that have them in the game.
- **Looks like** refuses a model whose skeleton lacks a bone the actor moves, and names the bones.
  The scene shows the chosen model.
- A look and pictures do not go together: Longshot takes another model or new pictures.
- **Pictures** show in the game, not on the model in the editor.
- **Paint over the game's picture** saves the game's picture in the actor's folder.
  A mod with it is not to be shared, even painted over, and one left unchanged is left out.
- **Drops** does not list what only chests hold in the game.
  A placed actor can still drop such a thing: choose it under its **Contents**.
  An enemy defeated by light or ice may drop what it does in the game, from a list of its own.
- **Holds** cannot leave both hands empty when the game's actor holds something: Longshot has no way to say so.
- **Conversation** is there for characters the player can talk to, unless they share their schedule with others.

A placed one has the usual sections of any placed actor ([Contents, Condition, Connections, Parameters](actor-parameters-links-rails.md)), which are that placement's alone.
**Open <id>** goes to its scene.

## In the mod

Every own actor that can be made is in the mod, also one that no map places: a script or a block can make it appear by its name.
Each is one line in Forge's content module (`src/forge-content.ts`, permission `content.add`): Longshot's `actor()` with what is different.
Placements name it as Longshot does: the first word of the game's actor, a word made of the mod's id, and its id, such as `Npc_M00ea1cb1_Robin`.
The mod's id is the one in your own `mod.toml` when you have one, and else the one you export under, so changing it changes the names.

An own actor is left out, with its placements and a warning, when its file cannot be read or its original cannot be copied.
None is in the mod, with a warning, when the mod cannot hold Forge's content module ([your own manifest](mod-files-and-data-edits.md#your-own-manifest-and-content-module)).
A single setting that cannot be used is left out with a warning, and the rest stays.

Many of the game's characters only stand still because they pass through the ground.
Their copies get the usual body of the same character when its pack has one.
For the others the dialog and the Inspector say that they fall through the floor, or that it is not known.

What happens after one is defeated is as with the game's: [no setting of a placement says it](../formats/actors-and-parameters.md#what-comes-back-after-a-defeat).

## Files and code

`actor.json` holds only what is different:

```json
{
  "from": "Enemy_Wolfos",
  "name": "Snow Fang",
  "health": 60,
  "attack": 16,
  "drops": "Obj_Rupee_Red",
  "dropCount": 3,
  "look": { "model": "Enemy_Wolfos_White" }
}
```

Other keys: `talk`, `range`, `right` and `left` (what it holds), `goods` ([a shop's](shops.md#files-and-code)), and `look.skin` with a picture's file by its texture.

Code: `Forge.Project/OwnActors.cs` (the folder and its file), `OwnActorFacts.cs` (what a game's actor has to change), `OwnActorEdits.cs`, `OwnActorExport.cs`, `OwnActorPlaces.cs` (who places it); add-on `OwnActorMaker.cs`, `OwnActorInspector.cs`, `OwnActorFiles.cs`.
Tests: `OwnActorExportTests.cs`, `OwnActorPlacesTests.cs` and, with Godot, `OwnActorEditorTests.cs`.
