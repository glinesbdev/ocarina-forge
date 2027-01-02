# Conversations and dialog

This page is about changing the game's own conversations: what is said in them, and what happens.
To make one of your own, for a character or for nobody, see [Your own conversations](your-own-conversations.md).

Lines, flags and the game's own texts have been changeable for long.
The rest was [seen in the game](#what-was-checked) on 2027-01-01 (Longshot nightly-2083): questions, ways, a gift, rupees, an answer sent elsewhere, changed values, a text changed only here, and a sign without a check of its own.
**Preview: not seen in the game yet:** a quest to move on, a text balloon, and ways by the hour, by a quest or by Link's age.

## The game's conversations in the Forge tab

A conversation of the game opens in the [**Forge** tab](editor.md#the-forge-tab), in projects made with game data.

**Find it** under **Game conversations**, on the left below the open documents.
Search it by the name of its flow, which usually has the character's name.
**My changes** lists those you changed, and **Selected actor** those of what is selected in the scene.
**Characters** lists who is in the map that is open and has a conversation; several of one kind show as "x3".
A character whose conversation is not in its schedule, or is started by the map's logic, is not listed: search for its flow.

**Choose where it starts** at the top.
A character says different things in different states of the story, and each state starts the conversation at an entry point.
A conversation you changed opens at the entry point you last picked, or at the one that comes to your change soonest.

**Read the cards.**
Each step stands below the one before it.
A question, and a check, has a way for each answer, side by side.
Where ways come together, the step is shown once, and the others say **Goes on at ...**: a double click goes there.
Steps that say nothing (a camera, a wait, an animation) are folded into "3 game steps": press it to see them.
Cards of the game say **Game**.
What is yours stands in a frame that says **Yours**.

## Put something of yours in

Press a **+** and choose what.
It is what [your own conversations](your-own-conversations.md#make-one) have, with the same cards, the same fields on the right, the same menu, keys and dragging, and steps can be copied from one kind to the other.

| Step | In a conversation of the game's |
| --- | --- |
| **A line of text** | Said by whoever Link is talking to, by another character, or under a name of your own. Where nobody speaks, such as at a sign, it is Navi who says it unless you name somebody |
| **A question with answers** | 2 to 4 answers, each with a way of its own |
| **The first time, and after that** | Kept with the save |
| **One way or another** | By a flag, a quest of yours, the hour, a number, rupees, an item in his bag, or whether Link is a child |
| **A flag to turn on or off, or a number** | A flag of your mod's, or an on/off flag of the game's: that changes its story or its saves, and is said |
| **An item for Link**, **Rupees to give or take**, **A quest to move on** | As in your own |
| **A text balloon** | The short line over a character's head. Not where nobody can have one, and that is said |
| **Go on at another step** | One of the game's, or one of yours in the same frame. **Click it among the cards**, or search it by its name or by what is said there |
| **The end** | The conversation is over |

A cutscene at the end is not among them: [end a conversation of your own](your-own-conversations.md) with it.

**Where the + stands is who it counts for.**
Its tooltip says it.

- **Before a step:** for everybody who comes to that step, from wherever. It names the ways that lead there.
- **Below an answer:** only after this answer, or only on this side of a check.
- **At the top:** only for when the conversation starts at this entry point.

Where only one way leads to a step they are the same, and there is one **+**.
To send one of the game's answers somewhere else, press the **+** of that answer and choose **Go on at another step**.
Where the game's conversation comes back to a step, nothing can be put before it for everybody, and its **+** says so.
Behind the last step nothing can be put either: put it before the last step.

**When, and what comes after**, are on the right when you click the head of the frame ("Always").

| Field | Choices |
| --- | --- |
| **When** | Always, or while a flag is on or off |
| **After yours** | **The game goes on**, **In place of this step of the game's**, or **The conversation ends** |

**Something else while a flag is on or off** adds a second set of steps at the same place.
**The first that fits is the one that happens**, and with none fitting the game goes on as before.
So one that is always done has to be last; the buttons beside **Delete** change the order.

**What is lost is said once.**
When your steps end the conversation, take the place of a step, or go on further down, the right side names what the game then does not do: a flag it sets, an item it gives, a quest it moves.
An item for Link with no "first time" and no check before it gets a note, since he can have it again at every talk.
What still needs something (an item that is not chosen, an answer with no words) is marked on its card, and an export leaves that place out until it is right.

## Change what the game's steps say

Click a card that says something: **Change this text** is on the right.

- **Only here:** this step alone says your words.
  A question can be changed this way with its answers, and what each answer leads to stays the same.
- **Wherever the game uses it:** the game's text itself is changed.
  This also works in a conversation nothing else can be changed in.

The game's colours, pauses and other tags are gone where you change a text, and the export says so.
**Use the game's text again** takes it back, and so does typing the game's own words.

Navi's balloon names an entry of her table and not a text, so the card asks **Which of Navi's lines is this?** with her 245 lines.
The list begins at a best guess where there is one, and says that it is a guess ([why](../formats/event-flows.md#navis-speech-balloons)).

## Change what the game's steps do

Click a card: **Change what it does** has its values, with a field that fits each.
A pause is in seconds, a flag and an item are searched, an animation is chosen from those the conversation uses or typed.
The arrow beside a changed value brings the game's back.
**All its values** has the rest, by the game's own names.
What cannot be changed is grey, and its tooltip says why: a list of numbers, or a value the conversation's caller gives.
Where the step hands Link an item, the list has those [Link can hold up](your-own-conversations.md#what-the-games-text-box-takes).

To leave a step out, press the **+** above it, open the frame's head, and choose **In place of this step of the game's** with nothing in the frame.

## See it, undo it

**Show with my changes**, under the cards, shows the conversation as the exported mod leaves it.
Steps of yours that go back to one before them are one card there, **Your steps that can come again**.
Turn it off to go on.
**Undo** and **Redo** are at the top, and Ctrl+Z on a card of yours.
They are of this conversation alone, and last until the editor closes or something else changes its file.
Everything is written to `mod/flows/<flow>.edit.json` as you leave a field.
There is no "play from here": Longshot cannot load a mod again in a running game, and the preview player plays the game's own conversation.

## What the export writes

The mod holds your words and the names of the game's steps, and nothing of the game's files.

| File in the mod | Holds |
| --- | --- |
| `patches/forge-talk/<flow>.json` | Your steps, and what leads to them |
| `patches/forge-talk-text/<language>/<flow>/<message file>.json` | Your lines and answers, **the same words in every language** |
| `patches/forge-talk-replace/<language>/<flow>/<message file>.json` | The game's texts you changed wherever it uses them |
| `patches/forge-talk-own/` | The flags of your first times, and an actor and a text for each name of your own over the box |
| `patches/forge-talk-flag.json` | One flag that is always on, where a step needs it to be led to |
| `romfs/Event/EventFlow/<key>_R<n>.bfevfl.zs` | Steps that go back to one before them, such as a question asked again: no patch can lead back |

**Which Longshot it needs.**
Lines, flags, a text changed only here and changed values go into any build the export is for.
Anything more needs nightly-1914, and something of yours at one answer of the game's needs nightly-1981.
The export asks for them by name only when the mod uses them, so an older game says what is missing and leaves the mod off ([the table](../formats/longshot-patches-and-manifest.md)).
An older Forge does not read such a file and says which part it does not know.
Mods for older builds (`mod.json`) get no conversation changes.

**Flags set by a conversation last until the game quits**, unless the flag is [kept in the save](flags.md#flags).
A flag can show or hide actors at once.

**Two mods, or a patch of your own, on one conversation.**
Longshot applies every patch in turn, so two mods' changes before one step both happen, one after the other.
Of two that put something at the same answer, the later one wins.
The export warns when your own patches in `mod/patches` change a conversation the tab also changes.

## What cannot be done

| Not possible | Why |
| --- | --- |
| Changing three of the game's 640 conversations (`Meet_GreatFairy`, `SubEvent_GetGlassTruth`, `DungeonHint_CommonModule`) | They have no entry point, so nothing leads into them that a mod could change. A text "wherever the game uses it" still can be |
| Something before a step the conversation comes back to | A patch would lead round to itself for ever. 612 steps in 49 conversations are in such a round. An answer that leads there can have it |
| Something behind the last step | Nothing leads from there. Put it before the step, or end it |
| In place of a question or a check | It goes more than one way. Put yours before it, or go on at another step from there |
| A question of yours between the game's question and the step that looks at the answer | Link's last answer is then the one to yours. It is said: ask before the game's question, or after one of its answers |
| A new line for Navi's own balloon | Her lines are in a table no patch adds to. Change one of hers, or let her say a line in the text box |
| A cutscene of yours at the end, a voice, a camera for a line | Not made yet |

## What was checked

- **Against Longshot's own patch code, outside the game** (2027-01-01): [random changes of every kind](../formats/event-flows.md#what-forge-writes-for-them) in all 637 conversations that can be changed came out as Forge shows them.
- **In the game** (2026-12-31, nightly-2083, from a mod made by hand): a question of two and of three answers, a gift once in a talk, rupees checked, one answer of the game's sent to another line, a changed pause, text and animation, and Navi's lines after a sign.
- **In the game** (2027-01-01, nightly-2083, a mod made with Forge): a question with four answers, a way back to it, rupees given, taken and too few, a Deku Shield as a gift, ways by what is in the bag and by a number, lines before the game's own, a question in place of the game's words, a longer wait, another animation, one answer of the game's sent to another step, and two lines before a notice board opens.
  Two faults were found and put right: the gift named the shield Link wears, which [closed the game](../formats/event-flows.md#a-conversation-written-from-nothing), and a number was asked for [in the frame it was changed in](../formats/event-flows.md#dialogue-calls).
- **In the game** (2026-12-01, a mod made with Forge): while a flag is off a character says a new line, turns it on and ends the talk.
- **Not seen in the game:** what is Preview above, several changes at one step, and everything in a conversation of another language than English.

Code, without Godot types: `Forge.Project/GameTalkEdit.cs` (the changes as steps of an own conversation), `GameTalkPlaces.cs` (the **+**), `GameTalkCheck.cs` (what is wrong or lost, in words), `GameTalkFlow.cs` (the patch), `GameTalkExport.cs`, `GameStepValues.cs` (the values of a step), `Conversations.cs` (the file), `ConversationExport.cs` (lines and flags alone), `FlowPatching.cs` (a patch as Longshot applies it), `DialogCards.cs`; in the add-on, `DialogWorkspace*.cs`.
Tests: `GameTalkTests.cs`, `ConversationTests.cs`, `DialogCardsTests.cs`, `DialogEditingTests.cs`, and in a headless editor `DialogWorkspaceTests.cs` and `GameTalkWorkspaceTests.cs`.
