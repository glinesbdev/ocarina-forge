using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The light an author chose for a map: that of another place of the game's, or one of their own (<see cref="OwnLights"/>). The
/// map's scene says it, and an export gives the map that one's parameters of the light and its set of effects of the air.
/// </summary>
public static class MapLooks
{
    /// <summary>What the first node of a map's scene says: the place, as the game names its map, or <c>lights/</c> and the name of an own light. Nothing for the map's own.</summary>
    public const string Meta = "ocarina_light";

    /// <summary>The game's maps that say how they are lit, by name.</summary>
    /// <param name="game">The game's files, without what the project changes.</param>
    public static List<string> Places(LightFiles game) =>
        [.. game.All(MapLightFiles.Folder, MapLightFiles.Ending).Where(path => game.Dump.NewMapOf(path) is null).Select(LightFiles.NameOf)
            .Where(name => NewMaps.Copyable(name) && MapLightFiles.Of(game, name) is { World.Length: > 0 } of && game.Raw(of.World) is not null).Order(StringComparer.Ordinal)];

    /// <summary>What a map's scene says for a light of the author's own.</summary>
    public static string Named(string id) => $"{OwnLights.Folder}/{id}";

    /// <summary>The own light a map's scene names, or null.</summary>
    public static string? OwnOf(string look) => look.StartsWith(OwnLights.Folder + "/", StringComparison.Ordinal) ? look[(OwnLights.Folder.Length + 1)..] : null;

    /// <summary>Gives a map the light that was chosen for it.</summary>
    /// <param name="look">What its scene says (<see cref="Meta"/>).</param>
    /// <param name="word">The mod's word, for the names of its files (<see cref="GroundPickups.Word"/>).</param>
    /// <param name="left">Gets what of an own light is left out.</param>
    /// <returns>Why it cannot be, or empty.</returns>
    public static string Put(LightDocs docs, string projectDir, string map, string look, string word, ISet<string>? left = null)
    {
        if (look.Length == 0) return "";
        var game = docs.Game;
        if (MapLightFiles.Of(game, map) is not { } had) return "the game has no parameter file for this map, so it cannot be given another light";
        string world, set;
        if (OwnOf(look) is { } id)
            try
            {
                (world, set, var without) = OwnLights.Build(docs, id, OwnLights.Read(projectDir, id), word);
                left?.UnionWith(without);
            }
            catch (InvalidOperationException ex) { return ex.Message; }
        else if (MapLightFiles.Of(game, look) is { World.Length: > 0 } of && game.Raw(of.World) is not null) (world, set) = (of.World, of.EnvSet);
        else return $"the game has no place {look} to take the light from";
        if (had.World == world && had.EnvSet == set) return "";
        var values = docs.Change(MapLightFiles.FileOf(map));
        if (had.World != world) values[MapLightFiles.WorldKey] = LightFiles.ReferenceTo(world);
        if (had.EnvSet != set) values[MapLightFiles.EnvSetKey] = set;
        return "";
    }

    /// <summary>
    /// Gives the maps of a mod the light chosen for each. A map that has its light from one of them, as an adult's from the
    /// child's, keeps what it had: the choice is for one map.
    /// </summary>
    public static void Add(LightDocs docs, string projectDir, IEnumerable<MapLightNodes> maps, string word, List<string> warnings)
    {
        var left = new SortedSet<string>(StringComparer.Ordinal);
        var given = new List<string>();
        foreach (var map in maps.Where(map => map.Look.Length > 0))
            if (Put(docs, projectDir, map.Map, map.Look, word, left) is { Length: > 0 } why) warnings.Add($"{map.Path}: {why}. It has the light it had.");
            else given.Add(map.Map);
        warnings.AddRange(left);
        var game = docs.Game;
        foreach (string below in given.SelectMany(map => MapLightFiles.Below(game, map)).Except(given).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (was, now) = (MapLightFiles.Of(game, below)!, MapLightFiles.Of(docs.Files(), below)!);
            if (was.World != now.World) docs.Change(MapLightFiles.FileOf(below))[MapLightFiles.WorldKey] = was.World.Length > 0 ? LightFiles.ReferenceTo(was.World) : "";
            if (was.EnvSet != now.EnvSet) docs.Change(MapLightFiles.FileOf(below))[MapLightFiles.EnvSetKey] = was.EnvSet;
        }
    }
}
