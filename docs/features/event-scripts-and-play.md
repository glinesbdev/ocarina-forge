# Event scripts and playing a conversation

## Event scripts

Generating a map project converts every event flow and timeline in the dump to a C# script in `res://events/`.
For an existing project, choose **Import event flows** in the dock, or run the command below.
Then build the project to compile the scripts.

```powershell
& $godot --headless --path $project -- --import-events
```

A flow becomes a class on `EventFlow`, and a timeline a class on `EventTimeline`, in the namespace `OcarinaForge.Events`.
The runtime is `addons/ocarina_forge/events/EventRuntime.cs`.
The scripts hold the order of steps, branches, forks, calls between flows, and every parameter.
They do not hold what an action or a query does.
A game supplies that as an `IEventHost`:

```csharp
public partial class MyHost : UnimplementedEventHost
{
    public override Task Perform(EventCall call)
    {
        if (call.Name != "EventTalk") return base.Perform(call);
        GD.Print(TranslationServer.Translate(call.Parameters["MessageId"].AsString()));
        return Task.CompletedTask;
    }
}

await new Npc_Kokiri_Saria_Child().Run(new MyHost(), entryPoint);
```

`UnimplementedEventHost` logs each action and query it has not been taught, once.
An unanswered query returns null and ends the flow, as does a value with no case.
For the true-or-false queries measured so far, in outside notes, case 0 is true.
A flow that loops or calls itself needs a host that waits: the runtime stops a run after 100,000 steps, or 48 nested calls and forks, without a wait.

Fork branches run together and meet at the join.
In a timeline, `Perform` should start the work and return; `Finish` reports the end of a clip and `AdvanceTo` waits for a time in the file's own units.
Sub-timelines and cuts are not played.

`res://events/resources.json` lists the actors, actions, queries, text keys, animation names, camera scenes, and sound names each script refers to.
Only the text has an exporter that matches those names.

**The scripts are an assembly of their own**, `OcarinaForge.Events`, with `EventRuntime.cs`: `addons/ocarina_forge/compile/OcarinaForge.Events.csproj`, which the project's `.csproj` builds through one `Import` line.
They are far more code than the rest (901 files, 37 MB, for the retail dump), so a change to the addon or to a script of yours no longer compiles them again.
Your own scripts can use them as before.
A class of your own on `EventFlow` belongs in `res://events/` if the event player should find it.
A refresh adds the line to the `.csproj` of an earlier project and changes nothing else in it.

The scripts come from the dump: `events/` has its own `.gitignore`, and they must not be committed or shared.
A script is rewritten only when its flow or the converter changes, so an edit stays until then.

## Play a conversation

After **Import event flows** and a build, open `res://addons/ocarina_forge/events/event_player.tscn` and run it with **F6**.
It starts on a short talk, `Npc_Kokiri_008_Child` at `SwordOnly_Choice`.
Pick a flow by name, an entry point, and a language, then choose **Play**.
A language is read the first time it is played.
Click or press Enter to read on, and pick an answer when asked.

`DialogueEventHost` carries out these calls:

- `EventTalk` with its answers, `EventCloseMessageDialog`, and `EventWait` (frames at 30 a second, which has not been measured).
- Fade out and in.
  The preview covers the space above the dialogue box.
  `Length` is taken as half seconds, `Color` 1 as white and 0 as black; neither has been measured.
- Setting a bool or int game flag, adding to an int, and `EventExecuteProgressChallengeStep`, which sets the quest's step as named.
  The game's rules for finished quests and steps backwards are not modelled, and no quest banner appears.
- Queries for bool, int and enum flags, for flag expressions (`BoolExp`, see [formats.md](../formats/flags.md#game-data-flags)), for past events (the flag `HavePlayedEvent.<event>`), and for a value the flow holds (`EventQueryIsBool`).
- Answers, random choices, and the recent-talk flag.
- Questions about the player that the preview answers from settings on the host: a child (`PlayerIsChild`, yes), in the dream world (`InDreamWorld`, no), and wearing armor or any mask (`WornArmor`, none).

For the yes-or-no queries, case 0 is taken to be yes.
That has been measured, outside Forge, for a bool flag; the others follow the same pattern and were not measured.

Flags start at the dump's values in `res://events/gamedata.json` and are not saved.
Playing a flow does not mark it as played.
Array flags are not supported.
An older project gets the enum and expression data from its next build or **Import event flows**.

Every other action is logged and skipped.
Every other query ends the flow, so some conversations stop early.
Colours, page breaks, and inserted int values are shown; emotion, animation, pause, size, and grammar tags are ignored.

Without a screen, `--play-event <Flow>:<Entry>` prints the talk.
`--answers 0,1` picks answers in order, and `--locale` sets the language:

```powershell
& $godot --headless --path $project -- --play-event Npc_Kokiri_008_Child:SwordOnly_Choice --answers 1
```

A game uses the same host with its own `IDialogueView`.
