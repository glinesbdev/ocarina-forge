using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The game's actors and items by name, with the mod's own first, for a box of the Inspector that offers them. (Blocks reads its own, with more to them.)</summary>
internal static class GameNames
{
    static List<(string Name, string Note, bool Dim)>? s_actors, s_items;
    static string s_for = "";
    static bool s_reading;

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>Starts reading the game's names from the project's dump, once for each dump.</summary>
    public static void Request()
    {
        string dump;
        try { dump = ManifestStore.LoadRequest(Project).Dump; }
        catch (InvalidOperationException) { return; }
        if (dump.Length == 0 || s_reading || s_actors is not null && s_for == dump) return;
        s_reading = true;
        Task.Run(() =>
        {
            var packs = DumpFolder.Open(dump).Files("Pack/Actor", "*.pack*").ToList();
            var actors = Blocks.GameActorNames(packs).Select(name => (Name: name, Note: Blocks.SpawnKind(name) ?? "", Dim: false)).Where(actor => actor.Note.Length > 0).ToList();
            return (Actors: actors, Items: Blocks.GameItemNames(packs).Select(name => (Name: name, Note: Blocks.ItemWords(name), Dim: false)).ToList());
        }).ContinueWith(task =>
        {
            if (!task.IsFaulted) (s_actors, s_items, s_for) = (task.Result.Actors, task.Result.Items, dump);
            // (a dump that cannot be read is said where it is chosen)
            else _ = task.Exception;
            s_reading = false;
        });
    }

    /// <summary>The mod's own actors and objects as its other files name them (<c>:PaleWolf</c>), then the game's.</summary>
    public static IEnumerable<(string Name, string Note, bool Dim)> Actors() =>
        Blocks.OwnNames(Project).Select(own => (":" + own.Id, "this mod's · " + (own.Name.Length > 0 ? own.Name : own.From), false)).Concat(s_actors ?? []);

    /// <summary>The game's items.</summary>
    public static IEnumerable<(string Name, string Note, bool Dim)> Items() => s_items ?? [];
}
