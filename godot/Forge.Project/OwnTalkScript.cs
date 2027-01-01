using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// <see cref="OwnTalks.Generated"/>: what of an own conversation the game's events cannot do by themselves. It starts one
/// for a script, says when one is over, and plays the cutscene that follows. That a "first time" was is kept in the save by
/// <see cref="KeptFlags"/>, as every flag of the mod that is.
/// </summary>
public static class OwnTalkScript
{
    public const string Marker = "// Written by Ocarina Forge from your conversations (mod/talks). Do not edit: change them in the Dialog tab.";

    /// <summary>The script's second line, with the hash of all that comes after it: so it is known when the author has changed it.</summary>
    const string Mark = "// Forge knows this file by ";

    public static string Path(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), OwnTalks.Generated);

    /// <summary>The script is there and is not as Forge wrote it, so Forge leaves it alone.</summary>
    public static bool ChangedByHand(string projectDir) => File.Exists(Path(projectDir)) && !IsForges(File.ReadAllText(Path(projectDir)));

    static bool IsForges(string text)
    {
        string head = Marker + "\n" + Mark;
        if (!text.StartsWith(head, StringComparison.Ordinal)) return false;
        int end = text.IndexOf('\n', head.Length);
        return end > 0 && text[head.Length..end] == Blocks.Hash(text[(end + 1)..]);
    }

    /// <summary>
    /// Writes the script when the project has conversations, or when something imports it (<paramref name="needed"/>): a
    /// script that is imported and not there stops the whole mod. The flags kept in the save follow. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        bool written = Write(projectDir, needed);
        KeptFlags.Refresh(projectDir);
        return written;
    }

    static bool Write(string projectDir, bool needed)
    {
        string script = Path(projectDir);
        bool there = File.Exists(script), any = OwnTalks.Ids(projectDir).Count > 0;
        if (!there && !needed && !any || ChangedByHand(projectDir)) return false;
        string code = Compile(projectDir, out bool scenes);
        try { if (scenes) Cutscenes.Refresh(projectDir, needed: true); }
        catch (InvalidOperationException) { } // (cutscenes this Forge cannot read: said with them)
        if (there && File.ReadAllText(script) == code) return false;
        OwnTalks.Put(script, code);
        // (who takes the import out of the entry module has done so on purpose, so it is only put there with a new script)
        if (!there && any) ModScripts.AddImported(projectDir, OwnTalks.Generated);
        else if (ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return true;
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <param name="scenes">Whether the script plays a cutscene, and so imports the cutscenes' own.</param>
    public static string Compile(string projectDir, out bool scenes)
    {
        var world = TalkWorld.Of(projectDir, dump: null);
        var list = new StringBuilder();
        scenes = false;
        foreach (var (id, talk) in OwnTalks.All(projectDir))
        {
            if (!Finished(talk, world)) { list.Append($"  // {id} is not finished, so it is left out.\n"); continue; }
            string key = OwnTalks.Key(projectDir, id);
            var plays = OwnTalkFlow.Scenes(talk);
            scenes |= plays.Count > 0;
            var maps = (talk.Maps ?? []).Select(map => map.Trim()).Where(map => map.Length > 0).Distinct(StringComparer.Ordinal);
            list.Append($"  {Quote(id)}: {{ at: {Quote(OwnTalkFlow.StateFlag(key))}, go: {Quote(OwnTalkFlow.GoFlag(key))}, maps: [{string.Join(", ", maps.Select(Quote))}], ")
                .Append($"scenes: [{string.Join(", ", plays.Select(Quote))}] }},\n");
        }
        string body = Code.Replace("\r", "")
            .Replace("//TALKS\n", list.ToString())
            .Replace("//IMPORTS\n", scenes ? $"import {{ cutscenes }} from \"./{Cutscenes.Generated}\";\n" : "")
            .Replace("PLAY(scene)", scenes ? "void cutscenes.play(scene)" : "log.warn(`${id}: no cutscene ${scene}.`)");
        return $"{Marker}\n{Mark}{Blocks.Hash(body)}\n{body}";
    }

    /// <summary>One that is not finished is not exported, so the game has none of its flags.</summary>
    static bool Finished(OwnTalk talk, TalkWorld world) => !OwnTalkCheck.Problems(talk, world).Any(problem => problem.Stops);

    /// <summary>The flags that say that a "first time" was, of every conversation that is finished. <see cref="KeptFlags"/> keeps them in the save.</summary>
    public static List<string> FirstTimes(string projectDir)
    {
        var flags = new List<string>();
        var edits = Conversations.Changed(projectDir).Select(flow => (Flow: flow, Conversations.Read(projectDir, flow).Edit)).Where(item => item.Edit.Talks.Count > 0).ToList();
        if (OwnTalks.Ids(projectDir).Count + edits.Count == 0) return flags;
        var world = TalkWorld.Of(projectDir, dump: null);
        foreach (var (id, talk) in OwnTalks.All(projectDir))
        {
            if (!Finished(talk, world)) continue;
            string key = OwnTalks.Key(projectDir, id);
            var reached = new OwnTalkGraph(talk).Reached;
            flags.AddRange(talk.All().Where(step => step.Do == TalkDo.Once && reached.Contains(step.Id)).Select(step => OwnTalkFlow.OnceFlag(key, step)));
        }
        foreach (var (flow, edit) in edits) flags.AddRange(GameTalkFlow.FirstTimes(new GameTalkEdit(edit), GameTalkFlow.Key(projectDir, flow), world));
        return flags;
    }

    const string Code = """
        // In a script: import { talks } from "./talks.generated.ts"; then await talks.start("its name").
        import { flagChanged, flags, mapLoaded, state, update } from "longshot/game";
        import log from "longshot/log";
        //IMPORTS

        /** The flags of a conversation (where it is, and that it is asked for), the maps it can start in, and the cutscenes that can follow it. */
        type Talk = { at: string; go: string; maps: readonly string[]; scenes: readonly string[] };

        const all: Readonly<Record<string, Talk>> = {
        //TALKS
        };

        /** What is told of a conversation that began or is over. `cutscene`: the one that plays now, or "". */
        export type TalkEvent = { talk: string; cutscene: string };
        type Listener = { talk: string; fn: (e: TalkEvent) => void };

        const starting: Listener[] = [], ending: Listener[] = [];
        const open = new Set<string>();
        /** What a script asked for and that is not over. */
        type Asked = { id: string; began: boolean };
        let asked: Asked | null = null;

        function tell(listeners: Listener[], talk: string, cutscene: string): void {
          for (const listener of [...listeners]) {
            if (listener.talk !== "" && listener.talk !== talk) continue;
            try { listener.fn({ talk, cutscene }); }
            catch (error) { log.error(`The conversation "${talk}": ${error}`); }
          }
        }

        // The conversation's own flag says where it is: 1 while it runs, 2 when it is over, from 3 on over with a cutscene to play.
        function moved(id: string, talk: Talk, at: number): void {
          if (at === 1) {
            open.add(id);
            if (asked?.id === id) asked.began = true;
            tell(starting, id, "");
          } else if (at >= 2) {
            open.delete(id);
            // (before anyone is told: they may start the next one, or this one again)
            if (asked?.id === id) asked = null;
            const scene = talk.scenes[at - 3] ?? "";
            tell(ending, id, scene);
            if (scene !== "") PLAY(scene);
          }
        }

        /** The game takes a mod's new flags as it starts. Until then it does not know them. */
        const unknown = "the game does not know it yet. Start the game again after an export.";

        for (const [id, talk] of Object.entries(all)) {
          try { flagChanged.on((e) => moved(id, talk, Number(e.value)), { flag: talk.at }); }
          catch { log.warn(`The conversation "${id}": ${unknown}`); }
        }

        // One that a new map cut short never said that it is over. Its flag goes back, so that the next time is seen to begin.
        const cut = new Set<string>();
        mapLoaded.on(() => { for (const id of open) cut.add(id); open.clear(); if (asked?.began) asked = null; });
        update.on(() => {
          if (cut.size === 0 || state().mode !== "play") return;
          for (const id of [...cut]) if (open.has(id) || flags.set(all[id].at, 0)) cut.delete(id);
        });

        function known(id: string): Talk | undefined {
          const talk = Object.hasOwn(all, id) ? all[id] : undefined;
          if (!talk) log.warn(`The mod has no conversation "${id}", or it is not finished.`);
          return talk;
        }

        /** The seconds the game may take until it is in play, and until the conversation begins. */
        const PATIENCE = 10;

        /**
         * Starts a conversation with nobody there, in one of the maps chosen for it in the Dialog tab. Answers when it is over
         * ("ended"), or "refused" when it did not begin, and the log says why.
         */
        function start(id: string): Promise<"ended" | "refused"> {
          const refuse = (why: string) => { log.warn(`The conversation "${id}" does not start: ${why}`); return "refused" as const; };
          const talk = known(id);
          if (!talk) return Promise.resolve("refused" as const);
          if (talk.maps.length === 0) return Promise.resolve(refuse("no map is chosen for it (\"Can start by itself in\" in the Dialog tab)."));
          if (asked || open.size > 0) return Promise.resolve(refuse(`"${asked?.id ?? [...open][0]}" is not over.`));
          const mine: Asked = { id, began: false };
          asked = mine;
          return new Promise((answer) => {
            let waited = 0, sent = false;
            const done = (how: "ended" | "refused") => { wait.off(); if (asked === mine) asked = null; answer(how); };
            const wait = update.on((f) => {
              try {
                // (by now another may be asked for)
                if (asked !== mine) return done("ended");
                if (mine.began) return;
                waited += f.dt;
                if (waited > PATIENCE) {
                  if (sent) flags.set(talk.go, 0);
                  return done(refuse(sent ? "the game did not begin it." : "the game was not in play."));
                }
                if (sent || state().mode !== "play") return;
                const map = state().map ?? "";
                if (!talk.maps.includes(map)) return done(refuse(`it can start in ${talk.maps.join(", ")}, and this is ${map}.`));
                if (flags.set(talk.go, 1)) { sent = true; waited = 0; }
              } catch { done(refuse(unknown)); }
            });
          });
        }

        export const talks = {
          start,
          /** The conversation that runs now, or "". */
          running(): string { return [...open][0] ?? ""; },
          /** Whether a conversation runs now: the one named, or any. */
          isOpen(id = ""): boolean { return id === "" ? open.size > 0 : open.has(id); },
          /** Calls fn each time the conversation begins, with whoever has it or by itself. "" is any conversation. */
          onStart(id: string, fn: (e: TalkEvent) => void): void { if (id === "" || known(id)) starting.push({ talk: id, fn }); },
          /** Calls fn each time the conversation is over. "" is any conversation. */
          onEnd(id: string, fn: (e: TalkEvent) => void): void { if (id === "" || known(id)) ending.push({ talk: id, fn }); },
        };

        """;
}
