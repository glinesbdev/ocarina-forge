namespace OcarinaForge.Import;

/// <summary>The maps' parameter files (<c>GameBancParam</c>). What a map's own does not say, the game takes from its parent's.</summary>
public static class MapParams
{
    public const string Folder = "Banc/GameBancParam", Ending = ".game__banc__GameBancParam.bgyml", Parent = "$parent";

    /// <summary>How many parents are followed, at most.</summary>
    const int Deep = 8;

    /// <summary>A map's parameter file.</summary>
    public static string FileOf(string map) => $"{Folder}/{map}{Ending}";

    /// <summary>What a map's own file says, without its parents', or null when it has none.</summary>
    public static Dictionary<string, object?>? Read(DumpFolder dump, string map) =>
        dump.Exists(FileOf(map)) ? dump.ReadByml(FileOf(map)) as Dictionary<string, object?> : null;

    /// <summary>What a map has of a key, by its own file or the nearest parent's that says it, or null.</summary>
    public static object? Value(DumpFolder dump, string map, string key)
    {
        for (int step = 0; step <= Deep && Read(dump, map) is { } values; step++)
        {
            if (values.TryGetValue(key, out var value)) return value;
            if (ParentOf(values) is not { } parent) return null;
            map = parent;
        }
        return null;
    }

    /// <summary>The maps that have a map's file as their parent, near or far: what is changed in it reaches them where they say nothing else.</summary>
    public static List<string> Below(DumpFolder dump, string map)
    {
        var parents = dump.Files(Folder, "*" + Ending).Select(path => path[(Folder.Length + 1)..^Ending.Length]).Distinct(StringComparer.Ordinal)
            .ToDictionary(name => name, name => ParentOf(Read(dump, name)), StringComparer.Ordinal);
        return [.. parents.Keys.Where(name => name != map && Chain(name).Contains(map)).Order(StringComparer.Ordinal)];

        IEnumerable<string> Chain(string name)
        {
            for (int step = 0; step < Deep && parents.GetValueOrDefault(name) is { } parent; step++) yield return name = parent;
        }
    }

    /// <summary>A parent is named as <c>Work/Banc/GameBancParam/&lt;map&gt;.game__banc__GameBancParam.gyml</c>.</summary>
    static string? ParentOf(Dictionary<string, object?>? values) =>
        values?.GetValueOrDefault(Parent) is string { Length: > 0 } parent ? parent[(parent.LastIndexOf('/') + 1)..].Split('.')[0] : null;
}
