# Your own quests

Seen in the game on 2026-12-27 (Longshot nightly-1947): two quests made in Forge, from their first step to the end, over saves and loads.
What was checked, how, and what is still Preview, is [at the end](#what-was-checked).

A quest of your own is in **Threads of Time**, the game's quest log, with a title and steps.
Each step says what has happened and what Link is to do next.
Conversations and scripts move it on, and a save keeps where it is.

## Make one

1. In FileSystem, right-click the `mod` folder and choose **Create New > Quest...**.
2. Write its title and press **Create**.
   It is the file `mod/quests/<name>.json`, and it opens in the Inspector.
3. Write **What has happened** and **What to do next** for each step, and **What the log says** at the end.
   The list of a step moves it up or down, removes it, or adds another one below it.
4. In the [Forge tab](your-own-conversations.md), add **A quest to move on** to a conversation, and choose the quest and its step.
5. Export, and start the game again: it reads its quests only as it starts.

What is missing or does not fit is said in the Inspector, at the step it is about.
A quest that is not finished is not exported, and the export says why.

| Row | What it does |
| --- | --- |
| **Title** | Its name in the log |
| **Kind** | A small quest beside the story, or one of the story: they look different in the log |
| **In the log from the start** | It is at its first step as soon as Link can play, in a new game and in one begun without your mod |
| **Opens the quest log** | The log opens to the player with the quest, if the story has not opened it yet |

A step gets its name for scripts and conversations from the first words you write in it.
The name then stays, so you can change the words later.
Every change is one step to undo.

### Before the log is open

**In a new game the player cannot open Threads of Time until the story opens it**: after the Great Deku Tree is beaten, once Link has talked with the owl in Hyrule Field.
Until then your quest moves on all the same, and shows once the log opens.
Tick **Opens the quest log** when yours can begin before that.
The log then has the game's own quests in it too.

## What moves it on

**A conversation**, of your own or one of the game's that you change.
**A quest to move on** takes it to the step you choose, or ends it.
Steps between are passed.
A conversation can also go one way or another by a quest: not begun, before, at or after a step, or done.
So one character can say something else at each step: put the question about the last step first, and end each way with **The end**.

**A rule in [Blocks](blocks-triggers-and-actions.md).**
**move a quest on** takes it to a step or ends it, as a conversation does.
A rule can also wait for a quest to get to a step, and ask where one is: when the quest is done, give Link an item.

**A script.**
Forge writes `mod/src/quests.generated.ts` and has the mod's first script load it.

```ts
import { quests } from "./quests.generated.ts";

await quests.advance("LostHat", "Found");
quests.onStep("LostHat", "done", () => { /* Link gets something for it. */ });
```

| Call | What it does |
| --- | --- |
| `quests.step(quest)` | The step it is at: its name, `""` when it has not begun, `"done"` at the end |
| `quests.is(quest, when, step)` | Whether it is `"before"`, `"at"`, `"from"` (at or after) or `"after"` a step; without a step, `"notStarted"` or `"done"` |
| `quests.advance(quest, step)` | Moves it on, and tells `"moved"`, `"already"` when it is there or further, or `"refused"`; the log says why |
| `quests.complete(quest)` | Ends it |
| `quests.onStep(quest, step, then)` | Calls you each time it comes to a step. An empty name is any quest, or any step. A save that is loaded does not call you |

**A quest never goes back** to an earlier step: the game has no way for it that a mod can use.

## What it changes in the world

An actor can be there at some of its steps only.
Select it, and choose the flag of the quest under **Condition** in the Inspector ([Flags](flags.md#show-or-hide-actors)).
There is one for "at" each step, one for "at or after" each, and one for "done"; the list names them by the quest's title.
They are conditions for the game's own conversations as well, and nothing but the quest should set them.

[One of the game's conversations](conversations-and-dialog.md#put-something-of-yours-in) can move a quest too, and go one way or another by it (**Preview**: not seen in the game yet).

## Rename and delete

Both are done in FileSystem.
At a new name, your conversations and your rules in Blocks follow, and Forge says which it changed.
A script stays as it is: Forge says which still asks for the old name.
To the game and its saves it is the same quest, since those go by the `key` in the file.
When one is deleted, Forge says what still asks for it, and changes nothing.
Do not remove or rename a step in a mod that people play: a save that is at that step begins the quest anew.

## Where a new game starts

Seen in the game on 2026-12-27 (Longshot nightly-1947), with a start point in Kokiri Forest and a mod that skips the opening's scenes (`skips.add`): a new game went there once, and the save did not go there again after a restart.
**Preview:** a start in another map, and the opening played in full.

Select a start point in a map's `Actors` scene ([Exits and start points](exits-and-start-points.md)), and tick **A new game starts here** in the Inspector.
There is one such place in a mod, and it is kept in `mod/new-game.json`.
Untick it, or delete the file, to go back to the game's own.

A new game first plays the game's own opening.
When it is over and Link has been able to move in Kokiri Forest for a second, he is taken to your start point.
If another mod has an opening that does not begin the game's first quest, it takes ten seconds.
It happens once in a save.
A game begun before the mod was there stays where it is, if it has been played for ten minutes or more.

- **He comes as a child.** A map for the adult only cannot be chosen.
- **The story is where the opening leaves it.** Link has no sword and no shield, Mido still stands in the way, and nothing of the forest has happened. He can go back and play it.
- **He has a map of the forest and of the place he starts in** in the pause menu (**Preview** for a start outside the forest).
  The game opens a place's map in the scene of his first arrival, and the trip leaves those scenes out, so the mod does it.
- **What he has from the start** is a rule in [Blocks](blocks.md): when a map has loaded, once, give an item.
- **Saves of its own** for your mod are a line in `mod/mod.toml`: `saves = "separate"`. A player of the mod then begins a new game, and their other saves are left alone.

## What cannot be done yet

- Moving a quest back, or beginning one again that is done.
- A place on the map that the quest points to.
- Its place in Threads of Time: the first small one takes the place of one of the game's (**Song of the Sun**), so the two overlap if both show.
  Forge knows ten other places.
- A picture of its own on the tapestry: at its place there is only the cloth.
- Another text in each language: every language gets the words you wrote.

## What was checked

- **In the game** (owner, 2026-12-25, nightly-1947), with the mod written by hand: the quest was in the log, a conversation moved it Ready, Seek, Return, Complete, and after a load the game walked it to Complete by itself.
- **Outside the game** (December 2026): a quest of three steps and a conversation that begins, moves and ends it were exported from a project with the game's data, accepted by `mod check` of nightly-1947, and compared with the mod above.
- The script was run against a made-up game: a save and a load at each step, a load of an older save, a finished quest, and a game that does not move it.
- **In the game** (owner, 2026-12-27, nightly-1947), with a mod made in Forge: two small quests from their first step to the end, each on a row of its own in the log and with nothing over one another on the tapestry; moved by conversations and by rules in Blocks; an actor there from a step on; and a load at a step in between, after which the rule of that step does not run again.
- **In one small adventure made by hand in Forge** (the same day): a quest moved by a conversation, by rules in Blocks, and to its end by a moment of a cutscene.
- A new game that starts elsewhere (the same day): a start point in Kokiri Forest, with a mod that skips the opening's scenes; an older save stayed where it was.
- **Preview, not seen in the game:** a quest of the story's kind, one that a script of your own moves, a new game that starts in another map, and one after the whole opening.

How the game keeps a quest: [formats/quests.md](../formats/quests.md).
Code: `Forge.Project/OwnQuest.cs` (the file), `OwnQuests.cs`, `OwnQuestCheck.cs` (what is wrong, in words), `OwnQuestExport.cs`, `OwnQuestScript.cs`, `OwnQuestUsers.cs` (what asks for one, and follows its name), `Blocks.Quests.cs` (its blocks), `NewGame.cs`, `VisitMarks.cs` (the maps in the pause menu); in `addons/ocarina_forge`, `QuestInspector.cs`, `NewQuestDialog.cs`, `NewGameInspector.cs` and `files/quest.gd`.
Tests: `OwnQuestTests.cs` and `NewGameTests.cs` (the files, the exports and the scripts), `QuestBlocksTests.cs` and `QuestBlocksPanelTests.cs` (its blocks), and `OwnQuestEditorTests.cs`, which does all of it in a headless editor.
