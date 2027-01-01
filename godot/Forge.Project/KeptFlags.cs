using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// The mod's flags that are kept in the save: those the author ticked (<see cref="ProjectFlag.Kept"/>), and those that say that a
/// "first time" of a conversation was (<see cref="OwnTalkScript.FirstTimes"/>), which no list shows. The game itself keeps none
/// that a mod adds: it forgets them when it quits. So Forge writes a script, <c>mod/src/kept-flags.generated.ts</c>, that keeps
/// their values in Longshot's data for the save slot (<c>storage.save</c>) and gives them back to the game when a save loads. The
/// rules of Blocks read and set such a flag through it. A flag that resets on load (<see cref="ProjectFlag.Resets"/>) is in no save:
/// the same script puts it back to the value it starts with at each load, which the game does not do either.
/// </summary>
public static class KeptFlags
{
    public const string Generated = "kept-flags.generated.ts";
    /// <summary>The first line of the script; the second holds the hash of the rest, so that one changed by hand is left as it is.</summary>
    public const string Marker = "// Written by Ocarina Forge from mod/flags.json and mod/talks. Do not edit: change the flags in Project flags, and the conversations in the Dialog tab.";

    static string ScriptPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    /// <summary>The author's flags that the script looks after: those kept in the save and those that reset on load.</summary>
    public static List<ProjectFlag> Of(string projectDir) => [.. ProjectFlags.Read(projectDir).Flags.Where(flag => flag.Kept || flag.Resets)];

    /// <summary>All that the script keeps.</summary>
    static List<ProjectFlag> All(string projectDir)
    {
        var flags = Of(projectDir);
        var names = flags.Select(flag => flag.Name).ToHashSet(StringComparer.Ordinal);
        return [.. flags, .. OwnTalkScript.FirstTimes(projectDir).Where(names.Add).Select(name => new ProjectFlag(name, Kept: true))];
    }

    /// <summary>Whether anything is kept, so that the script is needed.</summary>
    public static bool Any(string projectDir) => All(projectDir).Count > 0;

    /// <summary>
    /// Writes the script when a flag is kept, or when it is there already and is not what the flags make now. With no flag kept any
    /// more it stays, for the scripts that import it, and does nothing. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir)
    {
        var flags = All(projectDir);
        string file = ScriptPath(projectDir), code = Compile(flags);
        bool there = File.Exists(file);
        if (!there && flags.Count == 0) return false;
        if (there && (File.ReadAllText(file) == code || ChangedByHand(file))) return false;
        Directory.CreateDirectory(ModScripts.Path(projectDir));
        RunJournal.Writing(file);
        File.WriteAllText(file, code);
        // (what a script needs is asked for once the entry module imports it)
        if (!there) ModScripts.AddImported(projectDir, Generated);
        else if (ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return true;
    }

    /// <summary>Whether the script is there and is not as Forge wrote it.</summary>
    public static bool ChangedByHand(string projectDirOrFile)
    {
        string file = projectDirOrFile.EndsWith(Generated, StringComparison.Ordinal) ? projectDirOrFile : ScriptPath(projectDirOrFile);
        if (!File.Exists(file)) return false;
        string[] parts = File.ReadAllText(file).Split('\n', 3);
        return parts.Length < 3 || parts[0] != Marker || parts[1] != "// " + Blocks.Hash(parts[2]);
    }

    /// <summary>The script. <c>kept.has</c>, <c>get</c>, <c>set</c> and <c>changed</c> are what the rules of Blocks use.</summary>
    public static string Compile(IReadOnlyList<ProjectFlag> flags)
    {
        string body = flags.Count == 0 ? Empty : Code.Replace("{{flags}}", string.Concat(flags.Select(flag =>
            $"\n  {JsonSerializer.Serialize(flag.Name)}: flag({(flag.Number ? "true" : "false")}, {flag.Default}),")), StringComparison.Ordinal);
        body = body.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (flags.Any(flag => flag.Resets)) body = WithResets(body, flags);
        return new StringBuilder(Marker).Append('\n').Append("// ").Append(Blocks.Hash(body)).Append('\n').Append(body).ToString();
    }

    /// <summary>The script with flags in it that reset on load: they are given back to the game as the others are, and no save has them.</summary>
    static string WithResets(string body, IReadOnlyList<ProjectFlag> flags)
    {
        Put("A new game starts with the values the flags are declared with.\n", text => text
            + "// Those that reset on load are in no save: each load gives them the values they are declared with.\n");
        Put("""type Kept = { number: boolean; start: number;""", text => text + " resets: boolean;");
        Put("function flag(number: boolean, start: number): Kept {", _ => "function flag(number: boolean, start: number, resets = false): Kept {");
        Put("return { number, start, now: start,", _ => "return { number, start, resets, now: start,");
        Put("    try { value = save.get(name); }", _ => "    if (!one.resets) try { value = save.get(name); }");
        Put("  all[name].now = value;\n", text => text + "  if (all[name].resets) return;\n");
        foreach (var flag in flags.Where(flag => flag.Resets))
            Put($"\n  {JsonSerializer.Serialize(flag.Name)}: flag({(flag.Number ? "true" : "false")}, {flag.Default}", text => text + ", true");
        return body;

        void Put(string there, Func<string, string> now)
        {
            int at = body.IndexOf(there, StringComparison.Ordinal);
            if (at < 0) throw new InvalidOperationException($"The script that keeps flags has no \"{there}\".");
            body = body[..at] + now(there) + body[(at + there.Length)..];
        }
    }

    const string Empty = """
        // No flag is kept in the save now.
        type Change = { previous: number; value: number };
        export const kept = {
          has: (_flag: string): boolean => false,
          get: (_flag: string): number => 0,
          set: (_flag: string, _value: number): void => {},
          changed: (_flag: string, _run: (e: Change) => void): void => {},
        };

        """;

    const string Code = """
        // The game forgets a mod's flags when it quits. These are kept in the save slot's own data of this mod: read when a save
        // loads, given back to the game as play begins, and written as they change. What the save file holds is what they were at the
        // last save, as with everything else in it. A new game starts with the values the flags are declared with.
        import { flags, state, update } from "longshot/game";
        import log from "longshot/log";
        import { save } from "longshot/storage";

        type Change = { previous: number; value: number };
        // now: its value. given: the game has it too. heard: the value the rules were last told.
        type Kept = { number: boolean; start: number; now: number; given: boolean; tries: number; heard: number; run: Array<(e: Change) => void> };

        function flag(number: boolean, start: number): Kept {
          return { number, start, now: start, given: false, tries: 0, heard: start, run: [] };
        }

        const all: Record<string, Kept> = {{{flags}}
        };

        function read() {
          for (const name of Object.keys(all)) {
            const one = all[name];
            let value: unknown = null;
            try { value = save.get(name); } catch (err) { log.warn(`Cannot read ${name} from the save: ${err}`); }
            one.now = one.heard = typeof value === "number" ? value : one.start;
            one.given = false;
            one.tries = 0;
          }
        }

        function keep(name: string, value: number) {
          all[name].now = value;
          try { save.set(name, value); } catch (err) { log.warn(`Cannot keep ${name} in the save: ${err}`); }
        }

        read();
        save.loaded.on(() => read());
        update.on(() => {
          const mode = state().mode;
          if (mode === "title" || mode === "loading") return;
          const play = mode === "play";
          for (const name of Object.keys(all)) {
            const one = all[name];
            try {
              if (flags.has(name)) {
                const game = flags.get(name);
                if (one.given) {
                  // (a map, a conversation, a cutscene or another script set it, and the game may save before play goes on)
                  if (game !== one.now) keep(name, game);
                } else if (!play) continue;
                else if (game === one.now) one.given = true;
                else if (one.tries++ < 60) flags.set(name, one.now);
                else if (one.tries === 61) log.warn(`The game does not take the kept value of ${name}.`);
              }
            } catch (err) {
              if (one.tries++ < 1) log.warn(`Cannot give ${name} back to the game: ${err}`);
            }
            if (!play || one.now === one.heard) continue;
            const e = { previous: one.heard, value: one.now };
            one.heard = one.now;
            for (const run of one.run) run(e);
          }
        });

        export const kept = {
          /** Whether a flag is one of these. */
          has: (name: string): boolean => name in all,
          /** Its value now, 0 or 1 for one that is on or off. */
          get(name: string): number {
            const one = all[name];
            // (what a map or a cutscene set this frame has not come through update yet)
            return one.given && flags.has(name) ? flags.get(name) : one.now;
          },
          /** Changes it, in the game and in the save's data. */
          set(name: string, value: number) {
            const one = all[name];
            const to = one.number ? Math.round(value) : value !== 0 ? 1 : 0;
            if (to === kept.get(name)) return;
            keep(name, to);
            one.given = false;
            one.tries = 0;
          },
          /** Runs a function when its value changes in play. A save that loads with another value is no change. */
          changed(name: string, run: (e: Change) => void) {
            all[name].run.push(run);
          },
        };

        """;
}
