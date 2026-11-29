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
}
