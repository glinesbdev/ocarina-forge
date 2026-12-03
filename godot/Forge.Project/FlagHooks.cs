using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// "React in a script": a script of the mod that listens to one of the game's flags with <c>flagChanged</c> and calls a
/// function the player fills in. The script is a file of its own in <c>mod/src</c> (the entry module imports it), so no
/// script of the player's is touched. Heard in the game for <c>PlayerStatus.*</c> and the <c>Shop_*</c> flags of the
/// Kokiri shop's tree (see docs/research/flag-listen-test.ts).
/// </summary>
public static class FlagHooks
{
    /// <summary>A flag name a script can hold in quotes: letters, digits, underscore, dot (a struct path) and colon.</summary>
    public static bool ValidFlag(string flag) => Regex.IsMatch(flag, @"^[A-Za-z0-9_][A-Za-z0-9_.:]*$") && flag.Length <= 96;

    /// <summary>The file for a flag's hook, such as <c>hook-Shop_SelectItemIndex.ts</c>.</summary>
    public static string FileName(string flag) => "hook-" + Regex.Replace(flag, @"[^A-Za-z0-9_-]", "-") + ".ts";

    /// <summary>
    /// Makes the hook script for a flag, unless the mod has one already: then nothing is written and the name is
    /// returned, so a script the player has changed is never overwritten. Ticks <c>state.read</c>, and makes the entry
    /// module (<c>src/main.ts</c>) when the mod has none, so that the game starts the hook.
    /// </summary>
    /// <returns>The script's file name, and whether it was made now.</returns>
    public static (string Name, bool Created) Add(string projectDir, string flag)
    {
        if (!ValidFlag(flag))
            throw new InvalidOperationException($"\"{flag}\" is not a flag name a script can listen to.");
        string name = FileName(flag);
        if (File.Exists(Path.Combine(ModScripts.Path(projectDir), name))) return (name, false);
        if (!ModScripts.HasEntry(projectDir))
            ModScripts.Create(projectDir, ModScripts.Templates.First(item => item.Id == "blank"), Path.GetFileName(ModScripts.Entry));
        ModScripts.Create(projectDir, new ScriptTemplate("hook", "React to a flag", "", name, ["state.read"], Text(flag)), name);
        return (name, true);
    }

    /// <summary>The script's text.</summary>
    public static string Text(string flag) => $$"""
        // Runs react() when the game's flag "{{flag}}" changes. Made by Ocarina Forge's Character tab: change react().
        // It listens once the game knows the flag (the game's flags exist after the first map), so it asks again at each map.
        import { flags, flagChanged, mapLoaded } from "longshot/game";
        import log from "longshot/log";

        const FLAG = "{{flag}}";

        // `previous` and `value` are the numbers the flag held before and now (a switch is 0 or 1).
        function react(previous: number, value: number) {
          log.info(`${FLAG}: ${previous} -> ${value}`);
        }

        let listening = false;
        function listen() {
          if (listening) return;
          try {
            if (!flags.has(FLAG)) return;
            flagChanged.on((e) => react(e.previous, e.value), { flag: FLAG });
            listening = true;
          } catch (e) {
            log.warn(`Cannot listen to ${FLAG}: ${e}`);
          }
        }

        listen();
        mapLoaded.on(() => listen());

        """;
}
