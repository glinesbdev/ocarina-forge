using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>One selectable map variant. Static and Dynamic banks are imported together.</summary>
public sealed record MapChoice(string Name, string Age, string Banc, string Scene);

public static class MapSelection
{
    public static IReadOnlyList<MapChoice> Discover(DumpFolder dump)
    {
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return [];
        var candidates = Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(dump.Romfs, path).Replace('\\', '/'))
            // A new map of the user's is served from the game's map it is made from.
            .Concat(dump.NewMaps.SelectMany(dump.NewMapBanks))
            .Where(path => path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal)
                || path.EndsWith(".bcett.byml", StringComparison.Ordinal))
            .Select(path => (Path: path, Map: MapPaths.ForBanc(path)))
            .OrderByDescending(entry => Path.GetFileName(entry.Path).Contains("_Static.bcett", StringComparison.Ordinal))
            .ThenByDescending(entry => entry.Path.EndsWith(".zs", StringComparison.Ordinal))
            .ThenBy(entry => entry.Path, StringComparer.Ordinal);
        return candidates.DistinctBy(entry => entry.Map.Scene)
            .Select(entry => new MapChoice(DisplayName(entry.Map.Name), entry.Map.Age, entry.Path, entry.Map.Scene))
            .OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Age == "child" ? 0 : 1)
            .ThenBy(choice => choice.Banc, StringComparer.Ordinal).ToArray();
    }

    public static List<string> Resolve(DumpFolder dump, IEnumerable<string> selected)
    {
        var requested = selected.ToHashSet(StringComparer.Ordinal);
        var choices = Discover(dump).Where(choice => requested.Contains(choice.Banc)).Select(choice => choice.Banc).ToList();
        if (choices.Count == 0 || choices.Count != requested.Count)
            throw new ImportException("Some selected maps no longer exist in the dump. Reload the map list.");
        return choices;
    }

    internal static string DisplayName(string name) =>
        Regex.Replace(name.Replace('_', ' '), "(?<=[a-z0-9])(?=[A-Z])", " ");
}
