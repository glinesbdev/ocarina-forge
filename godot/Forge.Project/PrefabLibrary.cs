using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A recipe file of a project.</summary>
/// <param name="Recipe">Null when the file cannot be read, with the reason in <paramref name="Problem"/>.</param>
public sealed record PrefabEntry(string File, PrefabRecipe? Recipe, string Problem)
{
    public string Name => Path.GetFileNameWithoutExtension(File);
}

/// <summary>The recipes a project holds, and the dump's buildings they can be made from.</summary>
public static class PrefabLibrary
{
    /// <summary>Every recipe file in the project's <c>prefabs/</c> folder, by name.</summary>
    public static List<PrefabEntry> List(string projectDir)
    {
        string folder = Path.Combine(projectDir, PrefabRecipes.Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.GetFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase).Select(file =>
        {
            try { return new PrefabEntry(file, PrefabRecipes.Load(file), ""); }
            catch (Exception exc) when (exc is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                return new PrefabEntry(file, null, exc.Message);
            }
        }).ToList();
    }

    /// <summary>The maps of a dump that place actors, each as <see cref="PlacementMap.Name"/> spells it.</summary>
    public static List<string> Maps(DumpFolder dump)
    {
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/'))
            .Where(path => path.EndsWith(".bcett.byml", StringComparison.Ordinal)
                || path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal))
            .Where(path => path.Contains("_Static.", StringComparison.Ordinal)
                || path.Contains("_Dynamic.", StringComparison.Ordinal))
            .Select(PlacementMap.NameOf).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The map to look for buildings in while this one is open, such as <c>Market_Child</c>: itself, or for a copy the author
    /// made of one of the game's, that one. A recipe is read from the game's files, which have no map of the author's. Empty
    /// for a blank one, which has none of its shell's buildings.
    /// </summary>
    /// <param name="open">A placement file of the open map.</param>
    public static string MapFor(string open, IEnumerable<NewMapEntry> own)
    {
        string map = PlacementMap.NameOf(open).Split('/')[^1];
        return own.FirstOrDefault(entry => entry.Name == map) is not { } entry ? map : entry.Blank ? "" : entry.From;
    }

    /// <summary>
    /// A recipe for the building around a placement, with a variant for each age that has it where this one stands.
    /// </summary>
    /// <param name="other">The same map in the other age, when it has one.</param>
    /// <param name="building">The building as this map has it.</param>
    public static PrefabRecipe Create(PlacementMap map, MapPlacement origin,
        IReadOnlyDictionary<string, ModelBox> boxes, string name, PlacementMap? other, out Building building)
    {
        building = BuildingFinder.Find(map, origin, boxes, other);
        var buildings = new List<Building> { building };
        if (other is not null && BuildingFinder.Counterpart(other, origin.Actor) is { } same
            && boxes.ContainsKey(same.Gyaml))
            buildings.Add(BuildingFinder.Find(other, other.Placements.First(item => item.Actor == same), boxes, map));
        return PrefabRecipes.From(name, buildings);
    }

    /// <summary>The same map in the other age, or null when there is none to load.</summary>
    public static PlacementMap? OtherAge(DumpFolder dump, PlacementMap map) =>
        map.OtherAge is { } twin && PlacementMap.Exists(dump, twin) ? PlacementMap.Load(dump, twin) : null;
}
