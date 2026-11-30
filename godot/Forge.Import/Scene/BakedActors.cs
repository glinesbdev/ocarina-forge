namespace OcarinaForge.Import;

/// <summary>
/// Where the game places an actor, and whether it bakes that actor's collision into the maps. Read once, when first
/// asked.
/// </summary>
public sealed class BakedActors(DumpFolder dump)
{
    /// <summary>How many of an actor's placements are looked at. Being baked goes with the actor.</summary>
    const int Looked = 6;

    Dictionary<string, List<(string Bank, ActorPlacement Actor)>>? _placed;
    readonly Dictionary<string, CompoundFile?> _files = new(StringComparer.Ordinal);
    readonly Dictionary<string, bool> _has = new(StringComparer.Ordinal);

    /// <summary>Whether a placement of the actor, in any map, has baked collision.</summary>
    /// <param name="near">The placement file it matters for: maps of its age are looked at first.</param>
    public bool Has(string actor, string near)
    {
        if (!_has.TryGetValue(actor, out bool found))
            _has.Add(actor, found = Places(actor, near).Any(place => Solid(place.Bank, place.Actor)));
        return found;
    }

    /// <summary>A few of the game's placements of an actor, in different maps where there are several.</summary>
    internal IReadOnlyList<(string Bank, ActorPlacement Actor)> Places(string actor, string near)
    {
        _placed ??= Read();
        if (!_placed.TryGetValue(actor, out var all)) return [];
        string age = Age(near);
        // One of each map first, of the same age before the others.
        return [.. all.GroupBy(place => place.Bank)
            .SelectMany(bank => bank.OrderBy(place => place.Actor.Hash).Select((place, rank) => (place, rank)))
            .OrderBy(item => item.rank)
            .ThenBy(item => Age(item.place.Bank) == age ? 0 : 1)
            .ThenBy(item => item.place.Bank, StringComparer.Ordinal)
            .Take(Looked).Select(item => item.place)];

        static string Age(string bank) => bank.Contains("_Adult", StringComparison.Ordinal) ? "adult"
            : bank.Contains("_Child", StringComparison.Ordinal) ? "child" : "";
    }

    /// <summary>The collision file of the map that holds a placement's bodies, or null when none does.</summary>
    /// <param name="all">
    /// Look through every file of the map, not only the one covering the placement, which has it but for large pieces
    /// and placements on an edge. A map can have hundreds.
    /// </param>
    internal CompoundFile? FileOf(string bank, ActorPlacement actor, bool all = false)
    {
        var files = BakedCollision.Files(dump, bank).ToList();
        if (files.Count == 0) return null;
        IEnumerable<string> order = files;
        try
        {
            string covering = BakedCollisionCopy.Covering(files, CollisionPose.Of(actor).Translate);
            order = all ? files.OrderBy(file => file == covering ? 0 : 1) : [covering];
        }
        catch (ImportException)
        {
            // A map divided another way: every file is looked at.
        }
        foreach (string path in order)
        {
            if (!_files.TryGetValue(path, out var parsed))
            {
                var data = dump.Read(path);
                _files.Add(path, parsed = BakedCollision.Solid(data).Count > 0 ? CompoundFile.Parse(data) : null);
            }
            if (parsed is not null && parsed.BodiesOf(actor.Hash).Count > 0) return parsed;
        }
        return null;
    }

    bool Solid(string bank, ActorPlacement actor)
    {
        try
        {
            return FileOf(bank, actor) is not null;
        }
        catch (ImportException)
        {
            return false;
        }
    }

    /// <summary>Every placement of the game's, by its actor.</summary>
    Dictionary<string, List<(string Bank, ActorPlacement Actor)>> Read()
    {
        var found = new Dictionary<string, List<(string, ActorPlacement)>>(StringComparer.Ordinal);
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return found;
        foreach (string file in Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            string bank = Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/');
            List<ActorPlacement> actors;
            try
            {
                actors = ActorList.Read(dump.ReadByml(bank), bank);
            }
            catch (ImportException)
            {
                continue;
            }
            foreach (var actor in actors.Where(actor => actor.Hash != 0))
            {
                if (!found.TryGetValue(actor.Gyaml, out var list)) found.Add(actor.Gyaml, list = []);
                list.Add((bank, actor));
            }
        }
        return found;
    }
}
