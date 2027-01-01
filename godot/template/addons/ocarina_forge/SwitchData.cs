using System.Collections.Concurrent;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the editor needs of the game for "Switches and doors", read once for each dump, in the background and kept for the session: the
/// logic of its actors, its on/off flags, and which placements of a map's file its own logic runs.
/// </summary>
internal static class SwitchData
{
    static readonly ConcurrentDictionary<(string Dump, string Bank), IReadOnlySet<ulong>> s_run = [];
    static readonly ConcurrentDictionary<string, IReadOnlyDictionary<uint, string>> s_flags = [];
    static bool s_reading;

    /// <summary>Why the game's logic could not be read, or empty.</summary>
    public static string Problem { get; private set; } = "";

    /// <summary>Whether all of it is read, for actors of these files. If not, it is read now, and the Inspector's rows are asked again after.</summary>
    public static bool Ready(DumpFolder dump, IEnumerable<string> banks)
    {
        var wanted = banks.Distinct(StringComparer.Ordinal).Where(bank => !s_run.ContainsKey((dump.Root, bank))).ToList();
        if (ActorLogic.Ready(dump) && s_flags.ContainsKey(dump.Root) && wanted.Count == 0) return true;
        if (s_reading || Problem.Length > 0) return false;
        s_reading = true;
        Task.Run(() => Read(dump, wanted)).ContinueWith(task =>
        {
            Problem = task.Exception?.InnerException?.Message ?? "";
            s_reading = false;
            Callable.From(Again).CallDeferred();
        });
        return false;
    }

    /// <summary>The same, and waits for it.</summary>
    public static void Read(DumpFolder dump, IEnumerable<string> banks)
    {
        ActorLogic.Shapes(dump);
        s_flags.GetOrAdd(dump.Root, _ => Try(() => ProjectFlags.Game(dump, out string? _), []));
        foreach (string bank in banks)
            s_run.GetOrAdd((dump.Root, bank), _ => Try<IReadOnlySet<ulong>>(() =>
                PlacementMap.ReadGroups(dump.ReadByml(bank), bank).SelectMany(group => group.Members).ToHashSet(), new HashSet<ulong>()));
    }

    // (a file that cannot be read is said by the rest of the Inspector, and is not to be tried again at each click)
    static T Try<T>(Func<T> read, T otherwise)
    {
        try { return read(); }
        catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException) { return otherwise; }
    }

    static void Again()
    {
        if (ModFileWatch.Current is not { } watch) return;
        foreach (var rows in ModFileWatch.Users(watch).OfType<ActorInspectorPanel>()) rows.Later();
    }

    /// <summary>The kind of a flag of the game's own, or null when it has none of that name.</summary>
    public static string? GameFlag(DumpFolder dump, string name) => s_flags.GetValueOrDefault(dump.Root)?.GetValueOrDefault(Murmur3.Hash32(name));

    /// <summary>Whether one of the game's logic groups has a placement. Of a file that is not read yet nothing is known.</summary>
    public static bool Runs(DumpFolder dump, string bank, ulong hash) => s_run.TryGetValue((dump.Root, bank), out var run) && run.Contains(hash);
}
