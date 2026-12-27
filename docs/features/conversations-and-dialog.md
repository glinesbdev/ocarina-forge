# Conversations and dialog

This page is about changing what the game's conversations say.
To make one of your own, with questions and answers, see [Your own conversations](your-own-conversations.md).

### Conversations

The [**Forge** tab](#the-games-conversations-in-the-forge-tab) adds and replaces a character's lines, and has a conversation check and set your [flags](flags.md#flags).
The export writes Longshot patches, so the mod holds your lines and the names of the game's steps, and nothing of the game's files.
An earlier Forge also had a **Talk** dock for this: the tab reads and writes the same files, so changes made there are kept, and a rebuild or a refresh of the addon takes the dock away.

**Find the conversation.**
The tab lists the characters of the open map.
Or select a character in a map's `Actors` scene and press **Talks of the selected character**: it lists the entry points the character's schedule starts for talking and for coming near, and the states of the story they belong to (the tooltip names them).
Or enter part of a flow's name and press **Find**; a character's flow usually has the character's name.
**My changes** lists the flows you changed.
One opens with your change selected, at the entry point you last picked for it or made a change at.
Several entry points can lead to the same step: before you picked one, it is the one that comes to your change soonest and shows the steps right before it.
Events a map's logic or a placement's settings start are not listed under a character.

**Choose a step.**
Pick an entry point; a conversation with a change opens at one that reaches it.
The cards show each step it can reach, with the English text of talk steps, read from your dump.
Click the step you want to change; the right side shows its whole text, who would say a new line there, and whether other entry points share the step.
A step shared by several entries changes in all of them.
A character often says different lines in different states of the story, from different entries or behind the game's own flag checks, so change the step your save will reach.

**Make a change** with the **+** above the step:

| Field | Choices |
| --- | --- |
| When | **Always**, or while one of your on/off flags (or an on/off flag of the game, by name) is on, or off |
| The line | What the character says. Break lines yourself. A blank line starts a new box. The game's tags work as in the [text files](game-texts.md#text-in-an-exported-mod), so a brace is written twice |
| Sets these flags | On/off flags switched on or off after the line. Search each (the box lists your flags first, then every on/off flag of the game whose name Forge found in the dump, as in Blocks), or type a name, and press **Set this flag** |
| After it | In place of the game's step, the game's step runs (your line comes first), or the conversation ends |

A change needs a line, a flag to set, or both.
A step can have several changes: **the first whose flag fits is the one that happens**, and with none fitting the game's step runs as before.
**Move up** changes their order; a new change goes before an **Always** one, which nothing can follow.
For "first time, then afterwards": add *while Met is off*: say the first line, set `Met` on, in place; then *Always*: say the other line, in place.

The changes are saved in `mod/flows/<flow>.edit.json` as you make them, and a change the export would leave out is refused with the reason.
**Show with my changes**, under the cards, shows the conversation as the exported mod leaves it, with added steps marked **Yours**; turn it off to go on changing it.
The preview player still plays the game's own flow.

**What the export writes:**

| File in the mod | Holds |
| --- | --- |
| `patches/forge-talk/<flow>.json` | A `flow` patch: your new steps and the flag checks that lead to them |
| `patches/forge-talk-text/<language>/<flow>/<message file>.json` | A `texts` patch adding your lines, **the same text in every language** |
| `patches/forge-talk-flag.json` | One flag of the mod that is always on, when a change needs it (Longshot adds a step only behind a flag check) |

**What cannot be done this way.**
A `flow` patch only adds an action step, of a character and an action the flow already has, and a check of an on/off flag ([the layout](../formats/event-flows.md#adding-and-replacing-lines-by-patch)).
So:

| Not possible | Why |
| --- | --- |
| Any change to 291 of the game's 640 conversations | They have no check for the patch to use. The tab says so |
| Lines in 60 of the other 349 | No talk step in them can be copied. Changes there can only set flags |
| Setting flags in 25 of the 349 | They have no action that sets one |
| New answers to choose from, or a new question | A patch adds no question. A line put in place of a question keeps the game's answers. [A conversation of your own](your-own-conversations.md) has them |
| Checking a number flag or the game's expressions, or giving an item | A patch adds only the on/off check, and no new action or character |
| Skipping a step with several ways on | Put the change before it, or end the conversation there |

Only a changed or new flow file could do these.
Forge writes game files where [patches cannot](export.md#changes-a-patch-cannot-say), and it can write a flow file, but only for events that are new: the [Cutscenes tab](cutscenes.md#the-cutscenes-tab)'s and [your own conversations](your-own-conversations.md).
So where a patch is not enough, make a conversation of your own and give it to the character.

**Flags set this way last until the game quits**, unless the flag is kept in the save ([Project flags](flags.md#flags)).
A conversation that sets one of the game's own flags changes the story or the save; the tab and the export warn.
A flag a conversation sets can show or hide actors at once ([Flags](flags.md#flags)).
Mods for older builds (`mod.json`) get no conversation changes.

**Two mods, or a patch of your own, on one flow.**
Longshot applies every patch of a flow in turn.
A check a later patch puts before a step also moves what earlier ones added that leads there, so two changes to the same step chain, and a hand-written patch in `mod/patches` for the same flow should be tried together with the tab's changes.
The export warns when your own patches change a flow the tab also changes, and when the steps of a hand-written patch lead round to themselves.

Patches of these shapes were applied by Longshot's own code outside the game to every conversation a patch can change, and one exported from the Talk dock passed Longshot's `mod check` ([the checks](../formats/event-flows.md#adding-and-replacing-lines-by-patch)).
A mod made with that dock was played on 2026-12-01 and reported as working: while a project flag is off, a character says a new line, switches the flag on, and ends the talk ([the notes](../formats/event-flows.md#adding-and-replacing-lines-by-patch)).
A game's step that runs after a change, several changes at once, and the other forms have not been tried in the game.

### The game's conversations in the Forge tab

A conversation of the game opens in the [**Forge** tab](editor.md#the-forge-tab) (projects made with game data only).
It shows one entry point of a game conversation as cards instead of a list: each step below the one before it, a question split into a lane for each answer ("Yes, it is on" and "No, it is off" for a flag check), a step several routes reach shown once with a "Goes on at ..." link from the others (**double-click the link** to select that step and scroll it into view, opening the fold it is in), and runs of steps that are not lines (camera, animation, waiting) folded into one "N game steps" card.
Game cards are locked and show the game's own line, read from the dump when it opens and never saved.
A card shows how many changes the project has there; clicking one shows its step name and the entry points that reach it on the right.

**Find it** under **Game conversations**, on the left below the open documents.
Search it by the name of its flow, press **My changes** for those you changed, or **Selected actor** for those of what is selected in the scene.

**Characters** in the same place lists who is in the open map.
As the panel is shown, Forge looks at the actors of the scene open in the editor (a map, or its Actors scene), works out which of the game's actors each is, and lists those that have a conversation (several of one kind show as "x3", and the tooltip names them).
Choosing one lists its conversations and opens the first.
The schedules are read in the background, so the editor stays usable; the list is made again when another scene is open, or with **Look in the open map again** (after adding or removing actors).
A character the game starts no conversation for, or whose conversation is not in its schedule, is not listed; search for its flow by name.

[The ones you make yourself](your-own-conversations.md) open in the same cards.

Choose the entry the conversation starts at from the top.
**Changing a line or setting a flag.**
A **+** above a game step asks for **A line of text**, **A flag to set**, or **A text balloon**.
**Also set a flag**, under a line's text, has the same change set flags too.
A line is added before the step; a flag change is a green card (**Yours: sets a flag**, `flag → on`) that sets the flag on and goes on to the game's step, and its flag is picked from the project's flags and the flags the open conversation's own steps set or check, or typed.
It shows as a blue card in a frame above the step (**Yours**; with several, **Yours, the first that fits**), starting as "New line" (a text balloon starts as "New text balloon" and its card says **Yours: a text balloon**; a character's own balloon step of the game shows as **Text balloon** instead of **Says**) with the text selected, and goes on to the game's step.
Click a blue card to change it on the right: **When** (always, or while a project flag is on or off), the **line** (a count says how many boxes it is and its longest line against the game's 73 characters, and warns when a box would hold more than 3 lines), **Sets these flags** (the way the game's own set-flag steps do: pick one of the project's flags or type the name of any on/off flag of the game's, choose on or off, and press **Set this flag**; **Remove selected** takes one out; a change may set flags and say no line; a game flag is allowed with a note, since its story may depend on it; a name the game and the project do not have is refused with the reason), and **After it** (the game's step runs, the conversation ends, or in place of the game's step), with **Move up**, **Move down**, and **Remove**.
A change is kept when the cursor leaves the line or another field is changed, and is written at once to `mod/flows/<flow>.edit.json` (Export the mod to try it).
It is checked first as the export would make it, and not saved with the reason when it cannot be a patch.
**A text balloon** is the short line over a character's head (a "Near" line), not the dialog box: it exports as an `EventTriggerBalloonMessage` step (the nearest one in the same flow is copied for its settings, else the usual `IsChallenge` false, `DisplayFrame` 180, `IsIgnoreDisplayKeepDepth`, `IsDisplayInTerror` and `NotOverriddenByInterestBalloon` false, when the flow's `Npc_EventStarter` has that action; a flow without either refuses it with the reason), with a new label `Near_ForgeTalk_<hash>_<n>` in the balloon's message file (`EventFlowMsg/<flow>`, created in every language when the dump lacks it), through the same texts patch a new line uses.
It is saved as `"balloon": true` on the change in `mod/flows/<flow>.edit.json`.
**Not tried in the game yet.**
Navi's balloons stay replace-only (her lines are in a table a patch cannot add to).
A change that always happens has to be last; one that waits for a flag needs a flag declared in the Flags tab.
**Undo** and **Redo** are buttons at the top (not Ctrl+Z); the history lasts until the editor closes, or until something else changes the conversation's file.
A conversation no patch can change (see [Changes a patch cannot say](export.md#changes-a-patch-cannot-say)) shows no **+**.

**Flags in a change.**
The picker of "While a flag is on / off" lists your flags and those the open conversation uses; the box under it, **Or search every on/off flag of the game**, finds any other (typing narrows the list, choosing one makes it the condition).
The names are read from the dump once in the background (about 3,100 of the game's flags have a name Forge can find; the rest are known by hash only), and only on/off flags are listed, since a conversation can only check or set those.
A game flag the story or the save depends on changes them when set: the export notes it as before.
Your own flags are read each time, so one made a moment ago is offered.

**Changing the game's own text.**
Click a game card that says a line (**Says**, a character's line, including the short "Near" lines a character says nearby) or Navi's balloon, and **Change this text** appears on the right with the text in a box.
Write the new text; it is kept when the cursor leaves the box, shown on the card, and exported as a texts patch that sets the game's existing label (`patches/forge-talk-replace/<language>/<flow>/<message file>.json`, the same words in every language that has the file).
**Use the game's text again** takes it back, and so does typing the game's own words.
It changes that text everywhere the game uses it, and drops the game's own tags in it (colours, expressions); the export says so.
A question's text is left alone, since its answers are part of it.
It does not need the conversation to be one a patch can add steps to.
Navi's balloon names an entry of her table, not a message, so the card asks **Which of Navi's lines is this?** and lists her 245 lines (`EventFlowMsg/NaviChat`) for you to pick from; Forge does not know how the step's `Index` finds its entry (see [formats.md](../formats/event-flows.md#navis-speech-balloons)).
The change is not in Undo and Redo.
A new line for Navi's balloon cannot be added, since her lines come from a table a patch cannot add to; change one of hers instead.
With no line chosen, the list starts on a **best guess** (an amber note says so): the entry of her table whose condition names a flag the conversation checks or sets, when the conversation has one balloon step; the list stays, so choose another if it is wrong.
Only about 20 of the 188 balloon steps have such a link.

**Change this flag.**
Choosing one of the game's own set-flag cards ("Sets a flag") offers **Change what it sets**.
It adds a change of yours in place of the game's step that sets the same flag the other way and goes on to what followed; choose that card to change the flag (add another, remove the first) or the value.
A step that already has a change that always happens takes no second one: set that change's **After it** to "In place of the game's step".
A game step cannot be skipped without setting something, since a change must say a line or set a flag.

Not there yet for the game's conversations: number flags, new questions, and changing a game line in place (a change is added before it; use **After it: in place of the game's step** to replace).
There is no "play from here": Longshot cannot reload a mod in a running game.
The design is in [dialogue-editors.md](../research/dialogue-editors.md#design-draft-the-dialog-tab-2026-12-01-for-review-nothing-built).

Code: `Forge.Project/DialogCards.cs` (the cards) and `DialogEditing.cs` (adding, replacing, moving, and checking changes), no Godot types; addon `DialogWorkspace.cs` and `DialogWorkspace.Editing.cs`, `DialogWorkspace.Finder.cs` (the search on the left).
Tests: `DialogCardsTests.cs`, `DialogEditingTests.cs`, and `DialogWorkspaceTests.cs`, which opens one in a headless editor, adds and changes a line, and undoes and redoes it.
