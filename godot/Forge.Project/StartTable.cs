namespace OcarinaForge.Project;

/// <summary>
/// Changes to the game's start point table, <c>Banc/BancBasedResource/StartPos.byml.zs</c>: for each map, each start
/// point's position and rotation by its name (<c>''</c> for the map's default). The player arrives where the table
/// says, so a moved or new start point changes it as well as its placement. The export writes the changes as a patch of
/// the table, which adds up with other mods' (<see cref="NewMapExport"/>).
/// </summary>
public sealed class StartTable
{
    /// <summary>A start point as the table has it: rotation in radians, then position.</summary>
    public sealed record Entry(float[] Rot, float[] Trans);

    const string Path = "Banc/BancBasedResource/StartPos.byml.zs";

    readonly Dictionary<string, List<(double[] From, Entry To)>> _moved = new(StringComparer.Ordinal);
    readonly Dictionary<string, Dictionary<string, Entry>> _added = new(StringComparer.Ordinal);
    readonly HashSet<(string Map, string Name)> _placed = [];

    public bool Any => _moved.Count > 0 || _added.Count > 0;

    /// <summary>The table's file in the dump, or null.</summary>
    public static string? File(DumpFolder dump) => dump.Exists(Path) ? Path : dump.Exists(Path[..^3]) ? Path[..^3] : null;

    /// <summary>The map a placement file is of, as the table names it: <c>Market_Child</c>.</summary>
    public static string MapOf(string bank)
    {
        string stem = bank[(bank.LastIndexOf('/') + 1)..].Split('.')[0];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (stem.EndsWith(suffix, StringComparison.Ordinal)) return stem[..^suffix.Length];
        return stem;
    }

    /// <summary>The names a map's start points have in the table.</summary>
    public static IReadOnlySet<string> Names(DumpFolder dump, string map)
    {
        if (File(dump) is not { } file || dump.ReadByml(file) is not Dictionary<string, object?> root
            || root.GetValueOrDefault(map) is not Dictionary<string, object?> entries) return new HashSet<string>();
        return entries.Keys.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A start point moved: every entry of its map that stood where it stood moves with it.</summary>
    /// <param name="name">Its name, or empty.</param>
    public void Moved(string map, double[] from, Entry to, string name = "")
    {
        if (name.Length > 0) _placed.Add((map, name));
        if (!_moved.TryGetValue(map, out var list)) _moved.Add(map, list = []);
        list.Add((from, to));
    }

    /// <summary>A new start point, by its name.</summary>
    public void Added(string map, string name, Entry to)
    {
        if (!_added.TryGetValue(map, out var entries)) _added.Add(map, entries = new(StringComparer.Ordinal));
        entries[name] = to;
        _placed.Add((map, name));
    }

    /// <summary>Whether a name is taken by a start point added in this export.</summary>
    public bool Adds(string map, string name) => _added.GetValueOrDefault(map)?.ContainsKey(name) == true;

    /// <summary>The names of the start points of a map that the author placed: those added, and those moved.</summary>
    public IEnumerable<string> Placed(string map) => _placed.Where(item => item.Map == map).Select(item => item.Name);

    /// <summary>Puts the changes in the table. Returns whether anything changed.</summary>
    /// <param name="without">Maps the mod does not have, whose start points stay out of the table.</param>
    public bool Apply(Dictionary<string, object?> root, IReadOnlySet<string>? without = null)
    {
        bool changed = false;
        foreach (var (map, moves) in _moved)
        {
            if (root.GetValueOrDefault(map) is not Dictionary<string, object?> entries) continue;
            foreach (var (from, to) in moves)
            {
                foreach (string name in entries.Keys.ToList())
                {
                    // The table and the placement hold the same position, to the float.
                    if (entries[name] is not Dictionary<string, object?> entry || Numbers(entry.GetValueOrDefault("Trans"))
                            is not { Length: 3 } at || Math.Abs(at[0] - from[0]) + Math.Abs(at[1] - from[1])
                            + Math.Abs(at[2] - from[2]) > 0.05) continue;
                    entries[name] = Write(to);
                    changed = true;
                }
            }
        }
        foreach (var (map, added) in _added)
        {
            if (without?.Contains(map) == true) continue;
            if (root.GetValueOrDefault(map) is not Dictionary<string, object?> entries)
                root[map] = entries = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (name, to) in added)
            {
                entries[name] = Write(to);
                changed = true;
            }
            var sorted = entries.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
            entries.Clear();
            foreach (var (key, value) in sorted) entries[key] = value;
        }
        return changed;
    }

    static Dictionary<string, object?> Write(Entry entry) => new(StringComparer.Ordinal)
    {
        ["Rot"] = entry.Rot.Select(value => (object?)value).ToList(),
        ["Trans"] = entry.Trans.Select(value => (object?)value).ToList(),
    };

    static double[]? Numbers(object? value) => value is List<object?> list
        ? [.. list.Select(item => Convert.ToDouble(item, System.Globalization.CultureInfo.InvariantCulture))] : null;
}
