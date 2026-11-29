namespace OcarinaForge.Import;

/// <summary>
/// The actors of a dump that have a model of their own, found from their actor packs. No map is read.
/// </summary>
public static class ActorLibrary
{
    /// <summary>
    /// Names the actors a map would draw whose pack holds a model or names one, or that have a model file of the
    /// same name. Whether the model can be read is only known when it is imported.
    /// </summary>
    public static List<string> Discover(DumpFolder dump, List<string> notes)
    {
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pack in dump.Files("Pack/Actor", "*"))
        {
            string file = pack[(pack.LastIndexOf('/') + 1)..];
            int end = file.IndexOf(".pack", StringComparison.OrdinalIgnoreCase);
            if (end <= 0 || !(file.EndsWith(".pack", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".pack.zs", StringComparison.OrdinalIgnoreCase))) continue;
            string actor = file[..end];
            if (found.Contains(actor) || ActorList.SkipReason(actor).Length > 0) continue;
            if (dump.Exists($"Model/{actor}.{actor}.bfres.zs") || dump.Exists($"Model/{actor}.{actor}.bfres"))
            {
                found.Add(actor);
                continue;
            }
            try
            {
                var archive = new SarcArchive(dump.Read(pack));
                if (archive.Names.Any(name => name.Contains("ModelInfo", StringComparison.Ordinal)
                        || name.EndsWith(".bfres", StringComparison.OrdinalIgnoreCase)))
                    found.Add(actor);
            }
            catch (ImportException exc) { notes.Add($"{pack}: {exc.Message}"); }
        }
        return [.. found];
    }

    /// <summary>
    /// The actors the dump's maps place, each with the kind of bank it was first seen in: <c>static</c> or
    /// <c>dynamic</c>. Reads the placement files under <c>Banc/</c>. An actor that is missing is placed by no map;
    /// the game may still create it some other way.
    /// </summary>
    /// <param name="wanted">When given, only these are looked for, and reading stops once all are found.</param>
    public static Dictionary<string, string> Placed(DumpFolder dump, List<string> notes,
        IReadOnlySet<string>? wanted = null)
    {
        var placed = new Dictionary<string, string>(StringComparer.Ordinal);
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root) || wanted is { Count: 0 }) return placed;
        var banks = Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/'))
            .Where(path => path.EndsWith(".bcett.byml", StringComparison.Ordinal)
                || path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal))
            .Select(path => (Path: path, Kind: path.Contains("_Dynamic.bcett", StringComparison.Ordinal)
                ? "dynamic" : "static"))
            // Map by map, each static bank before its dynamic one.
            .OrderBy(bank => bank.Path.Replace("_Dynamic.", ".").Replace("_Static.", "."), StringComparer.Ordinal)
            .ThenByDescending(bank => bank.Kind, StringComparer.Ordinal);
        foreach (var (path, kind) in banks)
        {
            try
            {
                foreach (var actor in ActorList.Read(dump.ReadByml(path), kind))
                    if (wanted?.Contains(actor.Gyaml) != false) placed.TryAdd(actor.Gyaml, kind);
            }
            catch (Exception exc) when (exc is ImportException or IOException) { notes.Add($"{path}: {exc.Message}"); }
            if (placed.Count == wanted?.Count) break;
        }
        return placed;
    }
}
