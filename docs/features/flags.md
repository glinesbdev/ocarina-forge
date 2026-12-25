# Flags

The **Flags** dock declares flags of your own.
Which flag shows an actor is set on the actor, in the Inspector.

**Declare a flag.**
Give it a name, choose **On or off** or **Number**, say what it starts as, and press **Save flag**.
Forge keeps the list in `mod/flags.json`, which you can also edit; the note beside a flag stays in the project.
An export writes one `flags` patch, `patches/forge-flags.json`, that adds them to the game's newest flag list.
Choose a name no other mod is likely to use, such as one that starts with your mod's name: names are the game's own, shared by every mod.
A name is at most 255 bytes, without colons.
The export leaves out, with a warning, a name the game has already and one your own patch in `mod/patches` adds.

**A flag lasts from the game's start until it quits.**
No save keeps it.
It is not cleared by loading a save without quitting ([seen in the game](../formats/flags.md#a-flag-over-a-save-and-a-load)).
Longshot's saved values for scripts do not work on the build tried, so Forge offers no flag that lasts.

### Show or hide actors

Select one or more actors in a map's `Actors` scene.
The Inspector's **Condition** section says when they are there:

| Shown | The selected actors |
| --- | --- |
| **As in the game** | Have the game's own condition, if any. **In the game** says what it is |
| **While flag is on** / **While flag is off** | Are there only while the flag is on, or off |
| **Always** | Have no condition, even where the game gives them one |

**Flag** takes one of your project's flags or any on/off flag of the game, and offers both as you type.
A copy, a new actor, or a building's part has no condition of the game's, so it is always there until you say otherwise.
The arrow beside **Shown** takes your condition away.
A change goes to all the selected actors and is one step to undo.
It is kept in the node's metadata as `ocarina_presence`: a dictionary with `FlagName`, `IsNegation`, and `IsCheckLazy`, or an empty one for no condition.
An actor in a scene both ages share gets the condition in both.
A copy has no condition unless you give it one, even when the actor copied has one in the game.
The editor does not hide anything.

The export gives a new placement its condition with it.
For one of the game's placements it writes only what differs: a changed value by the actor's ID; a condition added to an actor that had none, or taken away, by the actor's position in the map's list on a current build, with the same caution about other mods as [a parameter](actor-parameters-links-rails.md#actor-parameters).
It warns about a condition on a flag that neither the game nor your `mod/` folder adds, and on a flag that is not on or off.
A flag that a script's content module declares (`M<8 digits>.<name>`) is not checked.

Conditions on new flags have worked in the game from hand-written patches ([a pot and a rock](../formats/flags.md#a-flow-that-sets-a-new-flag)).
A mod made with the Flags dock, which set conditions then, was played on 2026-12-01, on a guard of Hyrule Castle and a flag that starts on.
Set to show while it is off, he was not in the game, nor was his collision or any interaction; set to show while it is on, he was there as normal ([the notes](../formats/flags.md#a-condition-added-to-one-of-the-games-placements)).
Something has to set the flag: a [conversation change](conversations-and-dialog.md#conversations), a hand-written [`flow` patch](mod-files-and-data-edits.md#files-of-your-mod), or a script.
A project made before this dock needs a rebuild with the builder, or its addon refreshed, to get it.
