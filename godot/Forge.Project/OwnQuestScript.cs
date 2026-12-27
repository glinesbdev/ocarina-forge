using System.Text;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// <see cref="OwnQuests.Generated"/>: what of an own quest the game does not do by itself. The game forgets which step a quest a
/// mod adds is at when a save is loaded, so the script keeps it in the save's data of the mod and walks the quest back to it. It
/// also moves a quest for other scripts, and keeps the on/off flags in line that actors and the game's conversations can go by.
/// </summary>
public static class OwnQuestScript
{
    public const string Marker = "// Written by Ocarina Forge from your quests (mod/quests). Do not edit: change them in the Inspector.";

    /// <summary>The script's second line, with the hash of all that comes after it: so it is known when the author has changed it.</summary>
    const string Mark = "// Forge knows this file by ";

    public static string Path(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), OwnQuests.Generated);

    /// <summary>The script is there and is not as Forge wrote it, so Forge leaves it alone.</summary>
    public static bool ChangedByHand(string projectDir)
    {
        if (!File.Exists(Path(projectDir))) return false;
        string[] parts = File.ReadAllText(Path(projectDir)).Split('\n', 3);
        return parts.Length < 3 || parts[0] != Marker || parts[1] != Mark + Blocks.Hash(parts[2]);
    }

    /// <summary>
    /// Writes the script when the project has quests, or when something imports it (<paramref name="needed"/>): a script that is
    /// imported and not there stops the whole mod. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        string script = Path(projectDir);
        bool there = File.Exists(script), any = OwnQuests.Ids(projectDir).Count > 0;
        if (!there && !needed && !any || ChangedByHand(projectDir)) return false;
        string code = Compile(projectDir);
        if (there && File.ReadAllText(script) == code) return false;
        OwnTalks.Put(script, code);
        // (who takes the import out of the entry module has done so on purpose, so it is only put there with a new script)
        if (!there && any) ModScripts.AddImported(projectDir, OwnQuests.Generated);
        else if (ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return true;
    }

    public static string Compile(string projectDir)
    {
        static string Quote(string text) => JsonSerializer.Serialize(text);
        var list = new StringBuilder();
        var finished = OwnQuests.Finished(projectDir).ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (string id in OwnQuests.Ids(projectDir))
        {
            if (!finished.TryGetValue(id, out var item)) { list.Append($"  // {id} is not finished, so it is left out.\n"); continue; }
            string[] names = [OwnQuests.NotReady, OwnQuests.Ready, .. item.Quest.StepIds, OwnQuests.Complete];
            list.Append($"  {Quote(id)}: quest({Quote(item.Key)}, [{string.Join(", ", names.Select(Quote))}],\n")
                .Append($"    [{string.Join(", ", names.Select(name => Murmur3.Hash32(name)))}], {(item.Quest.FromStart ? "true" : "false")}, {(item.Quest.OpensLog ? "true" : "false")}),\n");
        }
        string body = Code.Replace("\r", "").Replace("//QUESTS\n", list.ToString());
        return $"{Marker}\n{Mark}{Blocks.Hash(body)}\n{body}";
    }

    const string Code = """
        // In a script: import { quests } from "./quests.generated.ts"; then quests.advance("its name", "a step").
        import { flags, mapLoaded, state, update } from "longshot/game";
        import log from "longshot/log";
        import { save } from "longshot/storage";

        /** The first two of a quest's steps are the game's own for one that has not begun, and the last is for one that is done. */
        const FIRST = 2;
        /** The seconds of play the game may take for a quest to be where it is sent. */
        const PATIENCE = 20;
        /** The seconds of play the game may take, after a load, to forget the step it held before. */
        const SETTLE = 2;

        /** What is told of a quest that moved. A step is its name, "" for a quest that has not begun, "done" for one that is done. */
        export type QuestEvent = { quest: string; step: string; previous: string };
        type Waiting = { to: number; answer: (how: "moved" | "refused") => void };
        type Quest = {
          key: string; steps: readonly string[]; values: readonly number[]; fromStart: boolean; opensLog: boolean;
          /** Where it is to the mod, by its place in steps: what the save says, until the game has walked there. */
          at: number;
          /** Where the script is walking it, and for how long. */
          goal: number; walked: number; walking: boolean;
          /** The save was read, and the game is in play with it. */
          ready: boolean; settled: number;
          /** Its on/off flags may not say where it is. */
          stale: boolean; waiting: Waiting[]; said: boolean;
        };

        function quest(key: string, steps: readonly string[], values: readonly number[], fromStart: boolean, opensLog: boolean): Quest {
          return { key, steps, values, fromStart, opensLog, at: 0, goal: 0, walked: 0, walking: false, ready: false, settled: 0, stale: true, waiting: [], said: false };
        }

        const all: Readonly<Record<string, Quest>> = {
        //QUESTS
        };

        const listeners: { quest: string; step: string; fn: (e: QuestEvent) => void }[] = [];
        const nameOf = (q: Quest, at: number) => at < FIRST ? "" : at === q.steps.length - 1 ? "done" : q.steps[at];

        /** Where the game has the quest, or -1 while it does not know it. A mod's own steps have no names in the game's files, so they are known by their values. */
        function held(q: Quest): number {
          const flag = `Step_${q.key}`;
          return flags.has(flag) ? q.values.indexOf(flags.get(flag) >>> 0) : -1;
        }

        /** Reads from the save where the quests are. */
        function read(): void {
          for (const [id, q] of Object.entries(all)) {
            let kept: unknown = null;
            try { kept = save.get(`${q.key}_Step`); } catch (error) { log.warn(`The quest "${id}" cannot be read from the save: ${error}`); }
            const at = typeof kept === "string" ? q.steps.indexOf(kept) : 0;
            if (at < 0) log.warn(`The quest "${id}": the save has it at the step ${kept}, which it no longer has. It has not begun.`);
            q.at = q.goal = Math.max(at, 0);
            q.ready = q.walking = q.said = false;
            q.settled = q.walked = 0;
            q.stale = true;
            for (const one of q.waiting.splice(0)) one.answer("refused");
          }
        }

        function keep(id: string, q: Quest): void {
          try { save.set(`${q.key}_Step`, q.steps[q.at]); } catch (error) { log.warn(`The quest "${id}" cannot be kept in the save: ${error}`); }
        }

        /**
         * The game leaves a step for the next one while the step's own flag is on: that is the only way a script can move a quest.
         * So the flags of all the steps before the goal go on, and off again once it is there. False while the game takes none.
         */
        function send(q: Quest, from: number, to: number): boolean {
          let taken = true;
          for (let i = 1; i < q.steps.length - 1; i++) {
            const flag = `${q.key}_Leave_${q.steps[i]}`, on = i >= from && i < to ? 1 : 0;
            if (flags.get(flag) !== on && !flags.set(flag, on)) taken = false;
          }
          return taken;
        }

        /** The on/off flags that say where it is, for actors and the game's conversations. False while the game does not take them. */
        function show(q: Quest): boolean {
          let taken = true;
          const put = (flag: string, on: boolean) => { if (flags.get(flag) !== (on ? 1 : 0) && !flags.set(flag, on ? 1 : 0)) taken = false; };
          const last = q.steps.length - 1;
          for (let i = FIRST; i < last; i++) {
            put(`${q.key}_At_${q.steps[i]}`, q.at === i);
            put(`${q.key}_From_${q.steps[i]}`, q.at >= i);
          }
          put(`${q.key}_Done`, q.at === last);
          // (Threads of Time opens to the player by these two, which the story sets a little later)
          if (q.opensLog && q.at >= FIRST) for (const flag of ["UI_IsFinishChallengeMenuOpenEvent", "UI_IsOpenChallengeMenuOnce"]) if (flags.has(flag)) put(flag, true);
          return taken;
        }

        function moved(id: string, q: Quest, to: number): void {
          const e: QuestEvent = { quest: id, step: nameOf(q, to), previous: nameOf(q, q.at) };
          q.at = to;
          q.goal = Math.max(q.goal, to);
          q.stale = true;
          keep(id, q);
          if (e.step === e.previous) return;
          for (const one of [...listeners]) {
            if (one.quest !== "" && one.quest !== id || one.step !== "" && one.step !== e.step) continue;
            try { one.fn({ ...e }); } catch (error) { log.error(`The quest "${id}": ${error}`); }
          }
        }

        function each(id: string, q: Quest, play: boolean, dt: number): void {
          const now = held(q);
          if (now < 0) {
            // The game takes a mod's new flags as it starts. Until then it does not know them.
            if (play && !q.said) { q.said = true; log.warn(`The game does not know the quest "${id}" yet. Start the game again after an export.`); }
            return;
          }
          if (!q.ready) {
            if (!play) return;
            q.settled += dt;
            // (a load takes a quest back to its beginning, so one that is further than its save is from before the load)
            if (now > Math.max(q.at, 1) && q.settled < SETTLE) return;
            if (now > Math.max(q.at, 1)) log.warn(`The quest "${id}" is at ${q.steps[now]} in the game and at ${q.steps[q.at]} in the save. It goes on from ${q.steps[now]}.`);
            q.ready = true;
            if (q.fromStart) q.goal = Math.max(q.goal, FIRST);
          }
          // (on the way to where the script sends it, the steps it only passes are not told)
          if (now > q.at && now >= FIRST && now >= q.goal) moved(id, q, now);
          for (const one of q.waiting.filter((one) => q.at >= one.to)) { q.waiting.splice(q.waiting.indexOf(one), 1); one.answer("moved"); }
          if (!play) return;
          if (now < q.goal) {
            if (q.walked < PATIENCE) {
              q.walking = true;
              q.walked += dt;
              // (from the first of the two steps before it begins, the game goes on by itself)
              send(q, Math.max(now, 1), q.goal);
            } else if (q.walking) {
              log.warn(`The quest "${id}" does not go to ${q.steps[q.goal]}: the game has it at ${q.steps[now]}.`);
              q.walking = !send(q, 0, 0);
              q.goal = q.at;
              for (const one of q.waiting.splice(0)) one.answer("refused");
            }
          } else if (q.walking) {
            q.walking = !send(q, 0, 0);
            if (!q.walking) q.walked = 0;
          }
          if (q.stale) q.stale = !show(q);
        }

        read();
        save.loaded.on(read);
        mapLoaded.on(() => { for (const q of Object.values(all)) q.stale = true; });
        let title = false;
        update.on((f) => {
          const mode = state().mode;
          // (a new game loads no save, and comes from the title screen as every load does)
          if (mode === "title") { title = true; return; }
          if (mode === "loading") return;
          if (title) { title = false; read(); }
          for (const [id, q] of Object.entries(all)) {
            try { each(id, q, mode === "play", f.dt); }
            catch (error) { if (!q.said) { q.said = true; log.error(`The quest "${id}": ${error}`); } }
          }
        });

        function known(id: string): Quest | undefined {
          const q = Object.hasOwn(all, id) ? all[id] : undefined;
          if (!q) log.warn(`The mod has no quest "${id}", or it is not finished.`);
          return q;
        }

        /** The place of a step by its name, -1 for one the quest has not got. */
        function placeOf(id: string, q: Quest, step: string): number {
          const at = step === "done" ? q.steps.length - 1 : step === "" ? 0 : q.steps.indexOf(step, FIRST);
          const wrong = at < 0 || step !== "done" && at === q.steps.length - 1;
          if (wrong) log.warn(`The quest "${id}" has no step "${step}".`);
          return wrong ? -1 : at;
        }

        /**
         * Moves a quest on to a step, or begins it there; the steps between are passed. A quest never goes back, so one that is
         * there or further stays ("already"). "refused": there is no such quest or step, or the game did not do it, and the log says so.
         */
        function advance(id: string, step: string): Promise<"moved" | "already" | "refused"> {
          const q = known(id), to = q ? placeOf(id, q, step) : -1;
          if (!q || to < 0) return Promise.resolve("refused" as const);
          if (q.at >= to) return Promise.resolve("already" as const);
          if (q.goal < to) { q.goal = to; q.walked = 0; }
          return new Promise((answer) => q.waiting.push({ to, answer }));
        }

        export const quests = {
          /** The step a quest is at: its name, "" when it has not begun, "done" when it is done. */
          step(id: string): string { const q = known(id); return q ? nameOf(q, q.at) : ""; },
          /** Whether a quest is "before", "at" or "after" a step, has reached it ("from"), has "notStarted", or is "done". */
          is(id: string, when: "notStarted" | "before" | "at" | "from" | "after" | "done", step = ""): boolean {
            const q = known(id);
            if (!q) return false;
            if (when === "notStarted") return q.at < FIRST;
            if (when === "done") return q.at === q.steps.length - 1;
            const to = placeOf(id, q, step);
            return to >= 0 && (when === "before" ? q.at < to : when === "at" ? q.at === to : when === "from" ? q.at >= to : q.at > to);
          },
          advance,
          /** Ends a quest, wherever it is. */
          complete(id: string): Promise<"moved" | "already" | "refused"> { return advance(id, "done"); },
          /** Calls fn each time a quest comes to a step, by a conversation or a script. "" as the quest or the step is any; "done" is the end. A save that loads is no such time. */
          onStep(id: string, step: string, fn: (e: QuestEvent) => void): void {
            if (id !== "") { const q = known(id); if (!q || step !== "" && placeOf(id, q, step) < 0) return; }
            listeners.push({ quest: id, step, fn });
          },
        };

        """;
}
