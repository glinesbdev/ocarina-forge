using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The on/off flags of the game that a conversation can check or set, by name, for the Dialog tab's search boxes. The dump
/// holds only the hash of each flag's name, so the names are the ones found in its text (see <see cref="GameFlagCatalog"/>):
/// read once in the background, away from the editor's thread, and kept for the session. The project's own on/off flags are
/// read each time, so one made a moment ago is offered.
/// </summary>
public static class GameFlagNames
{
    static FlagCatalog? s_game;
    static string s_for = "";
    static bool s_reading;

    /// <summary>Starts reading the game's flag names, once for each dump.</summary>
    public static void Request(string project, string dumpPath)
    {
        if (dumpPath.Length == 0 || s_reading || (s_game is not null && s_for == dumpPath)) return;
        s_reading = true;
        Task.Run(() =>
        {
            try { return GameFlagCatalog.Build(DumpFolder.Open(dumpPath), project, ApiPalette.FallbackFlags); }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException) { return FlagCatalog.Empty; }
        }).ContinueWith(task =>
        {
            if (!task.IsFaulted && task.Result.Flags.Count > 0)
            {
                s_game = task.Result;
                s_for = dumpPath;
            }
            s_reading = false;
        });
    }

    /// <summary>True once the game's names are read.</summary>
    public static bool Ready => s_game is not null;

    /// <summary>The on/off flags a conversation can name: the project's own first, then the game's.</summary>
    /// <param name="quests">Those that say where the mod's quests are, too. Only to look at: the quests' script writes them.</param>
    public static FlagCatalog Bools(string project, bool quests = true)
    {
        var mine = ProjectFlags.Read(project).Flags.Where(flag => !flag.Number)
            .Select(flag => new GameFlag(flag.Name, "bool", "this mod", true)).OrderBy(flag => flag.Name, StringComparer.Ordinal).ToList();
        if (quests) mine.AddRange(OwnQuests.Conditions(project).Select(flag => new GameFlag(flag.Flag, "bool", flag.Says, true)));
        var names = mine.Select(flag => flag.Name).ToHashSet();
        var game = s_game?.Flags.Where(flag => flag.Kind == "bool" && flag.Group == "game" && !names.Contains(flag.Name)) ?? [];
        return new FlagCatalog([.. mine, .. game], new Dictionary<string, int>(), s_game?.TableTotal ?? 0, s_game?.Named ?? 0);
    }
}
