# Your own conversations

**Preview:** seen in the game on 2026-12-26 (Longshot nightly-1947): a conversation of an actor of your own with questions of two and three answers, going back to a question, "the first time", a flag, an item and a cutscene after it, and one that a Blocks rule started with nobody there.
One of the game's characters saying yours, and one that starts by itself in a map, are not seen yet.
What else was checked, and how, is [at the end](#what-was-checked).

A conversation of your own has lines, questions with answers, and things that happen: a flag, an item, a cutscene.
A character of yours can say it, one of the game's characters can say it, and it can start by itself, with nobody to talk to.
To change one of the game's own instead, with the same steps, see [Conversations and dialog](conversations-and-dialog.md).

## Make one

1. Open the [**Forge** tab](editor.md#the-forge-tab) and press **New conversation...**, on its start page or in its **File** menu.
   In FileSystem it is **Create New > Conversation...** in the menu of a folder.
2. Give it a name and press **Create**.
   It begins with one line and opens as cards, as the game's conversations do.
   It is the file `mod/talks/<name>.json`, with a speech balloon as its picture in FileSystem.
3. Click a card, and change what it says or does on the right.
4. Press the **+** where something should come, and choose what.

They are all in `mod/talks` in FileSystem, and a double click opens one.
One whose file cannot be read has a red mark in the list of open documents, and its tooltip says why: it is not in the mod until that is put right.

| Step | What it does |
| --- | --- |
| **A line of text** | Somebody says it. Name nobody, and it is the character Link talks to |
| **A question with answers** | It is asked, and Link has 2 to 4 answers. Each answer is a way of its own, side by side |
| **The first time, and after that** | Goes one way the first time and another way every time after. It is kept with the save |
| **One way or another** | Goes one way or the other by one of [the things below](#what-a-way-can-go-by) |
| **A flag to turn on or off, or a number** | Turns a [flag](flags.md) of your mod's on or off. One that holds a number is set to it, or added to: below 0 takes off |
| **A quest to move on** | Takes [a quest of your own](your-own-quests.md) to a step, or ends it |
| **An item for Link** | Link gets it, holds it up and reads its text, as the game's own characters give things |
| **Rupees to give or take** | Link gets them or gives them, and the count is shown on the screen |
| **A cutscene, which ends it** | The conversation is over, and a [cutscene](cutscenes.md) of your mod's plays |
| **Go on at another step** | Goes on at the step you choose: back to the question, say |
| **The end** | It is over here |

A way whose end is reached goes on below, where the ways meet again.
Rupees and numbers were seen in the game in [a conversation of the game's](conversations-and-dialog.md#what-was-checked), which gets the same steps; in one of your own they are **Preview**.

### What a way can go by

| It goes by | One way | The other |
| --- | --- | --- |
| **A flag** | A flag of your mod's or an on/off flag of the game's is on | It is off |
| **Where one of your quests is** | [Your quest](your-own-quests.md) is not begun, before, at or after a step, or done (seen in the game: at a step, and done) | It is not |
| **The hour of the day** | Between two hours (**Preview**) | Outside them |
| **A flag that holds a number** | It is exactly, less than or more than what you write (seen in a conversation of the game's). The game's own can be looked at too | It is not |
| **How many rupees Link has** | He has at least so many (seen in the game with a mod made by hand) | He has fewer |
| **An item in his bag** | He has it (seen in a conversation of the game's) | He has not |
| **Whether Link is a child or grown up** | A child (**Preview**) | Grown up |

**Move a step** by dragging its card onto another: it goes before it.
Its menu (a right click) moves, copies, cuts, pastes and deletes it, and so do Alt+Up, Alt+Down, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+D and Delete.
**Undo** and **Redo** are the buttons at the top, and Ctrl+Z on a card.
A change is written to the file as you leave the field.

## What the game's text box takes

What does not fit is said on the right as you type it, and marked on the card.

- **A line** is broken to the width of the box for you, and three rows are a box.
  An empty line begins a new box.
  The right side says how many boxes it fills.
- **An answer** is one line of at most 33 characters.
  The game's own have at most 26, so a longer one is let through with a note: see whether it fits.
- **A question** has 2 to 4 answers: the game has no box for more.
  The button that goes back chooses the last answer, so make that the "no".
- **An item** is one that Link's bag has a place for, as in the list.
  [Your own items](your-own-items.md) come first there (one given by a conversation was seen in the game on 2026-12-27).
  One that is gone or cannot be made is said at the step, and an export leaves the conversation out until you choose another.
  What is in a bottle cannot be given: nothing says which bottle.
  Nor can what Link never holds up in the game: the Master Sword, a medallion, a song or the small wallet, say.
  The list for this step leaves these out, and dims one of your own that is made from them.
  The Deku Shield, a mask or a tunic is handed over as the thing the game holds up for it; Forge finds that, and you choose the shield itself.
  Arrows, Deku Seeds and Bombchus come as a handful of 3, 3 and 5, as the game has no single one to hold up, and the step says so.
  The file name of one of your own may have 16 letters at most here (a sword, a shield or a tunic: any), since the game reads no more of it; a longer one is said at the step.
  A few items make the game save by itself, and that is said.
- **Rupees** that Link gives: when he may have fewer, it is said, with what to put before it.
- **A flag** you turn on or off is one of your mod's.
  The game's own can only be looked at, since its story and its saves go by them.
- **A quest** is one of your mod's, and never goes back to an earlier step: one that is further already stays where it is.
- **The hours** are whole ones, as in the game's own conversations.
  An end before the beginning is the next morning: from 21:00 until 4:00 is the night.
  It is for characters with [a day](daily-routines.md), who say one thing at the well and another at home.
- **A cutscene** ends the conversation.
  One that belongs to a map plays in that map only.

A conversation that is not finished is not exported, and the export says which step is why.

## Who says it

**A character of your own.**
Open the character's scene and choose the conversation in the Inspector ([Characters](characters.md)).

**One of the game's characters.**
The right side has **This character says it**: search the character there and press Enter.
It is said in place of what they say when Link talks to them, wherever they stand.
**The game's story goes first.**
A character says different things at different times, and what does more than talk stays the game's: where something is given or sold, a quest moves on, a flag is set that the game looks at elsewhere, or a scene plays.
The right side lists what is lost and what stays, each with the reason.
A character whose every talk is needed by the story is refused.
Of the 262 characters of the game's that say something, 91 can say yours always, 31 at some times, and 140 not at all (counted in 1.1.0).
Some of the game's characters share what they say, and then all of them say yours; that is listed too.

**Nobody.**
Under **Can start by itself in**, add each map it should be able to start in.
A rule in [Blocks](blocks-triggers-and-actions.md) (**start a conversation**) or a script ([below](#start-it-from-a-script)) then starts it there, with nobody to talk to: a sign, a voice, something that happens as Link opens a door.
**Who speaks then** is the name over the box for the lines that name nobody.

### The name over the box

A line's **Who says it** can be one of the game's characters or any name of your own.
The game shows a name only for an actor its tables say has one, so the export adds an actor for each name of your own.
That is also why [a cutscene's](cutscenes.md) own names were not shown, and it is mended for both.
Seen in the game on 2026-12-26 (Longshot nightly-1947) over the lines of a conversation.

## Start it from a script

Without a script, [Blocks](blocks-triggers-and-actions.md) starts one, and does something when one begins or ends.

With at least one conversation, Forge writes `mod/src/talks.generated.ts` and has the mod's first script load it.

```ts
import { talks } from "./talks.generated";

const how = await talks.start("LostSword");
if (how === "ended") { /* Link has read it to its end. */ }

talks.onEnd("LostSword", ({ cutscene }) => { /* Also when a character said it. */ });
```

| Call | What it does |
| --- | --- |
| `talks.start(name)` | Starts it where Link is. Tells `"ended"` when it is over, or `"refused"` when it could not start; the log says why: another one is open, the map is not one it can start in, or the game is busy |
| `talks.running()` | The name of the one that is open, or nothing |
| `talks.isOpen(name)` | Whether that one is open; without a name, whether any is |
| `talks.onStart(name, then)`, `talks.onEnd(name, then)` | Calls you as it begins and ends, whoever says it. An empty name is any conversation. The end tells which cutscene follows, if one does. From `onEnd` you can start the next one, or the same again |

That a "first time" was is kept with the save by another script Forge writes, `mod/src/kept-flags.generated.ts`, together with your [flags kept in the save](flags.md).
You have nothing to tick for it, and its flag is in no list of flags.
A flag a conversation sets lasts until the game quits, unless you tick **Kept in the save** for it in the [Flags dock](flags.md).
Forge writes both files again with every change; one you changed yourself stays as it is, and Forge says so.

## Rename and delete

Both are done in FileSystem; **Show in FileSystem** on the right side goes there.
**Duplicate**, in the menu of the open documents, makes a copy under another name.
At a new name, your blocks and the characters of yours that say it follow, and Forge says which it changed.
A script of yours stays as it is: Forge says which still asks for the old name, and **Put back** undoes the rename, in the blocks and characters too.
When one is deleted, Forge says what still asks for it, and changes nothing.
A renamed conversation is a new one to the game, so its "first time" comes again in a save that had it.

## What an export writes

**Restart the game after an export:** it reads its events and texts only as it starts.
For each conversation, with `<key>` a name made from the mod's ID and the conversation's name:

| File in the mod | Holds |
| --- | --- |
| `romfs/Event/EventFlow/<key>.bfevfl.zs` | The conversation, [written from nothing](../formats/event-flows.md#a-conversation-written-from-nothing) |
| `romfs/Event/EventFlow/<key>_S.bfevfl.zs` | The same for starting by itself |
| `romfs/Logic/ForgeConversation_<...>.logic.module.ainb` | What starts it in a map while its flag is on |
| `patches/forge-talks/texts/<language>/<name>.json` | Its lines and answers, the same words in every language |
| `patches/forge-talks/flags.json` | Its flags: where it is, its first times, and the one that asks for it |
| `patches/forge-talks/events0.json`, `events1.json` | Its rows in the game's two tables of events |
| `patches/forge-talks/characters0.json`, `characters1.json` | The rows of the game's characters that say it |
| `patches/forge-talks/speakers0.json`, `speakers1.json`, `texts/<language>/names.json` | An actor and a text for each name of your own over the box |
| `patches/forge-talks/Banc/<map>...json` | The actors that start it in a map, and their logic |

The flows are files of the mod's own under names the game does not have, so no other mod's changes are in their way.
Two mods that give the same character of the game's a conversation are: the later one wins.

## What cannot be done yet

- A voice, a character's look on their face, or a camera of its own during a line.
- More than one character moving in a conversation: others can speak by name, and stay where they are.
- Taking an item from Link. Rupees can be taken: that is a price.
- Hearing it in the editor: there is no "play from here".

## What was checked

- Outside the game (December 2026): a conversation with a question, ways, flags, a first time, an item and a cutscene was exported from a project with the game's data, read back by Forge's flow reader, and accepted by `mod check` of Longshot's nightly-1947 with no problems.
- The list of flows a conversation calls is made by the rule that gives the game's own list for 2,037 of the 2,037 events that can be compared.
- The script was run against a made-up game: starting, refusing, the end, a cutscene after it, a map left in the middle, and the save.
- The step of a line, the step of a question and the row are of the kind a hand-made test mod had that the owner played.
- In the game (owner, 2026-12-26, nightly-1947): the box opened with the right name, each answer went its way, a long answer among three, the item was held up, the cutscene followed, the "first time" was kept over a save, quitting and a load, and a Blocks rule started one with nobody there.
- In the game (owner, 2026-12-27, nightly-1947): conversations that ask for a quest's step, move it on and give an item of your own.
- By the hour (2026-12-31): an exported flow asks it as the game's own flows do, with whole hours, and a hand-made mod that asks it so said one thing in the morning and another at noon in the game (nightly-2083). One made with Forge was not seen.
- **Not seen in the game:** one of the game's characters saying one, and whether one that starts by itself does so in every part of a big map.

Code: `Forge.Project/OwnTalk.cs` (the file and its steps), `OwnTalkGraph.cs`, `OwnTalkCheck.cs` (what is wrong, in words), `OwnTalkFlow.cs` (the event flow), `HandedItems.cs` (what Link holds up as he gets an item), `OwnTalkExport.cs`, `OwnTalkCharacters.cs` (the game's characters), `OwnTalkScript.cs`, `OwnTalkCards.cs`, `OwnTalkUsers.cs` (what asks for one, and follows its name), `Blocks.Talks.cs` (its blocks), `OwnEvents.cs` (shared with the cutscenes); in `addons/ocarina_forge`, `DialogWorkspace.Own.cs`, `DialogWorkspace.OwnFields.cs`, `NewTalkDialog.cs` and `files/talk.gd`.
Tests: `OwnTalkTests.cs` (what is exported, and the script), `OwnTalkFilesTests.cs`, `TalkBlocksTests.cs` (its blocks), and `OwnTalkWorkspaceTests.cs`, which makes, changes, renames and deletes one in a headless editor.
