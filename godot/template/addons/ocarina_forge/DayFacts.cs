using System.Collections.Concurrent;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the game's files say of a character for the Day section, and the ground of the open map: read once in the background, as
/// some of it takes a second or two, and kept for the session.
/// </summary>
/// <param name="Game">The day the game gives it, or null when it has no schedule.</param>
/// <param name="Story">Steps of the story give it another day.</param>
/// <param name="Keeper">It keeps a shop.</param>
/// <param name="Brain">What decides what it does next (<see cref="ActorBehaviour.Brain"/>).</param>
internal sealed record DayFacts(ActorDay? Game, WalkingBody Body, bool Story, bool Keeper, string Brain = "")
{
    /// <summary>One at a time, on a dump of its own: the one the editor holds is not read from two threads.</summary>
    static readonly object s_turn = new();
    static readonly ConcurrentDictionary<string, Task<DayFacts?>> s_actors = new(StringComparer.Ordinal);
    static readonly ConcurrentDictionary<string, Task<MapNavigation?>> s_grounds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The facts of an actor, or null while they are read (<paramref name="reading"/>) and when they cannot be.</summary>
    public static DayFacts? Of(string projectDir, DumpFolder dump, string actor, out bool reading) => Now(s_actors.GetOrAdd($"{dump.Root}\n{actor}", _ => Read(() =>
    {
        var own = DumpFolder.Open(dump.Root);
        var day = ActorDay.Read(own, actor, path => DataEdits.Edited(own, ModOverlay.Path(projectDir), path));
        return day is null ? new DayFacts(null, new WalkingBody(false, false, [], "", [], []), false, false)
            : new DayFacts(day, WalkingBody.Of(own, actor), StoryDays.Of(own).Contains(actor), OwnShops.Like(own, actor) is not null, ActorBehaviour.Brain(own, actor));
    })), out reading);

    /// <summary>The walking ground of a map, or null while it is read and when the game has none that Forge can read.</summary>
    public static MapNavigation? Ground(string projectDir, string banc, out bool reading) => Now(s_grounds.GetOrAdd($"{projectDir}\n{banc}", _ => Read(() =>
        MapNavigation.Of(NewMaps.Open(ManifestStore.LoadRequest(projectDir)), banc))), out reading);

    static Task<T?> Read<T>(Func<T?> read) where T : class => Task.Run(() =>
    {
        try { lock (s_turn) return read(); }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException or ArgumentException) { return null; }
    });

    static T? Now<T>(Task<T?> task, out bool reading) where T : class
    {
        reading = !task.IsCompleted;
        return task.IsCompletedSuccessfully ? task.Result : null;
    }
}
