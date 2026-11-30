using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>An actor's own settings: the <c>Dynamic</c> values of its placement.</summary>
public static class PlacementParameters
{
    public const string Key = "Dynamic";

    public static IReadOnlyDictionary<string, object?>? Of(ActorPlacement actor) =>
        actor.SourceRecord?.GetValueOrDefault(Key) as IReadOnlyDictionary<string, object?>;

    /// <summary>
    /// The settings an editor holds, each in the type the game has. A value that does not fit its type is left as the
    /// game has it, and named in <paramref name="warnings"/>.
    /// </summary>
    public static Dictionary<string, object?> Typed(IReadOnlyDictionary<string, object?>? original,
        IReadOnlyDictionary<string, object?> edited, string name, ICollection<string> warnings)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in edited)
        {
            bool had = original is not null && original.ContainsKey(key);
            object? written = had ? PatchValues.As(original![key], value) : PatchValues.New(value);
            if (value is null)
                warnings.Add($"{name}: the parameter {key} has no value and is left out.");
            else if (written is null)
            {
                warnings.Add($"{name}: the parameter {key} is {Kind(original![key])} in the game, and {value} is not "
                    + "one. The game's value is kept.");
                written = original[key];
            }
            if (written is not null) result.Add(key, written);
        }
        return result;
    }

    /// <summary>What a mod changes to give a placement the edited settings.</summary>
    public static List<ValueEdit> Compare(ActorPlacement actor, IReadOnlyDictionary<string, object?> edited,
        string name, ICollection<string> warnings)
    {
        var original = Of(actor);
        var typed = Typed(original, edited, name, warnings);
        var changes = new List<ValueEdit>();
        if (original is null)
        {
            if (typed.Count > 0)
                changes.Add(new ValueEdit(actor.Hash, Key, ValueChange.Add, typed, actor.Index));
            return changes;
        }
        foreach (var (key, value) in typed)
        {
            string path = $"{Key}/{PatchValues.Part(key)}";
            if (!original.TryGetValue(key, out var had))
                changes.Add(new ValueEdit(actor.Hash, path, ValueChange.Add, value, actor.Index));
            else if (!PatchValues.Same(had, value))
                changes.Add(new ValueEdit(actor.Hash, path, ValueChange.Set, value, actor.Index));
        }
        foreach (string key in original.Keys.Where(key => !edited.ContainsKey(key)))
            changes.Add(new ValueEdit(actor.Hash, $"{Key}/{PatchValues.Part(key)}", ValueChange.Remove,
                Index: actor.Index));
        return changes;
    }

    static string Kind(object? value) => value switch
    {
        bool => "true or false",
        string => "text",
        float or double or BymlF64 => "a number",
        int or long or BymlS64 => "a whole number",
        uint or ulong or BymlU32 or BymlU64 => "a whole number from 0",
        IList<object?> => "a list",
        _ => "another kind of value",
    };
}

/// <summary>What else in a map's file names a placement that a mod removes.</summary>
public static class PlacementReferences
{
    /// <summary>
    /// The removed placements that a placement left in the file links to, or that an AI group of the file names.
    /// </summary>
    public static IEnumerable<(ulong Hash, int Placements, int Groups)> Find(object? bank, IReadOnlySet<ulong> removed)
    {
        if (bank is not Dictionary<string, object?> root) yield break;
        var linked = new Dictionary<ulong, int>();
        var grouped = new Dictionary<ulong, int>();
        foreach (var actor in Entries(root.GetValueOrDefault("Actors")))
        {
            if (Number(actor.GetValueOrDefault("Hash")) is { } own && removed.Contains(own)) continue;
            foreach (ulong target in Entries(actor.GetValueOrDefault("Links"))
                .Select(link => Number(link.GetValueOrDefault("Dst"))).OfType<ulong>().Distinct())
                if (removed.Contains(target)) linked[target] = linked.GetValueOrDefault(target) + 1;
        }
        foreach (var group in Entries(root.GetValueOrDefault("AiGroups")))
            foreach (ulong target in Entries(group.GetValueOrDefault("References"))
                .Select(item => Number(item.GetValueOrDefault("Reference"))).OfType<ulong>().Distinct())
                if (removed.Contains(target)) grouped[target] = grouped.GetValueOrDefault(target) + 1;
        foreach (ulong hash in linked.Keys.Union(grouped.Keys).Order())
            yield return (hash, linked.GetValueOrDefault(hash), grouped.GetValueOrDefault(hash));

        static IEnumerable<Dictionary<string, object?>> Entries(object? list) =>
            (list as List<object?>)?.OfType<Dictionary<string, object?>>() ?? [];
    }

    static ulong? Number(object? value) => value switch
    {
        BymlU64 number => number.Value,
        ulong number => number,
        BymlS64 number => unchecked((ulong)number.Value),
        BymlU32 number => number.Value,
        int number => unchecked((uint)number),
        _ => null,
    };
}

/// <summary>A point of a rail. <paramref name="In"/> and <paramref name="Out"/> are the places its curve leaves toward.</summary>
/// <param name="Extra">The point's other values, such as a walker's wait there.</param>
public sealed record RailPoint(ulong Hash, float[] Position, float[]? In = null, float[]? Out = null,
    IReadOnlyDictionary<string, object?>? Extra = null);

/// <summary>The lines a map's actors move along.</summary>
public static class MapRails
{
    /// <summary>The most points Longshot takes in one rail.</summary>
    public const int MaxPoints = 256;

    static readonly string[] Computed = ["Hash", "Translate", "Control0", "Control1", "NextDistance", "PrevDistance"];

    /// <summary>The rails of a map's file by their hash.</summary>
    public static IEnumerable<(ulong Hash, IReadOnlyDictionary<string, object?> Rail)> Read(object? bank)
    {
        if ((bank as Dictionary<string, object?>)?.GetValueOrDefault("Rails") is not List<object?> rails) yield break;
        foreach (var rail in rails.OfType<Dictionary<string, object?>>())
            if (rail.GetValueOrDefault("Hash") is BymlU64 hash)
                yield return (hash.Value, rail);
    }

    public static List<RailPoint> Points(IReadOnlyDictionary<string, object?> rail)
    {
        var found = new List<RailPoint>();
        foreach (var point in (rail.GetValueOrDefault("Points") as List<object?>)
            ?.OfType<Dictionary<string, object?>>() ?? [])
        {
            if (Vector(point.GetValueOrDefault("Translate")) is not { } position) continue;
            var extra = point.Where(pair => !Computed.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            found.Add(new RailPoint(point.GetValueOrDefault("Hash") is BymlU64 hash ? hash.Value : 0, position,
                Vector(point.GetValueOrDefault("Control0")), Vector(point.GetValueOrDefault("Control1")),
                extra.Count == 0 ? null : extra));
        }
        return found;
    }

    /// <summary>
    /// Whether the edited line is the one the game has: the same ends, points, and curves, within the precision of the
    /// editor.
    /// </summary>
    public static bool Unchanged(IReadOnlyDictionary<string, object?> original, bool closed,
        IReadOnlyList<RailPoint> points)
    {
        var had = Points(original);
        if (original.GetValueOrDefault("IsClosed") is true != closed || had.Count != points.Count) return false;
        return had.Zip(points).All(pair => Close(pair.First.Position, pair.Second.Position)
            && Close(pair.First.In ?? pair.First.Position, pair.Second.In ?? pair.Second.Position)
            && Close(pair.First.Out ?? pair.First.Position, pair.Second.Out ?? pair.Second.Position));
    }

    static bool Close(float[] a, float[] b) =>
        a.Zip(b).All(pair => Math.Abs(pair.First - pair.Second) <= 0.001f + 0.000001f * Math.Abs(pair.First));

    /// <summary>
    /// A rail as the game writes one, without its hash. Each point's distances are the lengths of the curves to its
    /// neighbours.
    /// </summary>
    /// <param name="original">The game's rail this one changes, whose other values it keeps.</param>
    public static Dictionary<string, object?> Build(string kind, bool closed, IReadOnlyList<RailPoint> points,
        IReadOnlyDictionary<string, object?>? original = null)
    {
        if (points.Count is < 2 or > MaxPoints)
            throw new InvalidOperationException($"A rail has 2 to {MaxPoints} points.");
        if (points.Any(point => point.Hash == 0) || points.Select(point => point.Hash).Distinct().Count() != points.Count)
            throw new InvalidOperationException("Each point of a rail needs a hash of its own.");
        int spans = closed ? points.Count : points.Count - 1;
        var lengths = new float[spans];
        for (int i = 0; i < spans; i++) lengths[i] = Length(points[i], points[(i + 1) % points.Count]);

        var rail = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (original is not null)
            foreach (var (key, value) in original)
                if (key is not ("Hash" or "Points" or "IsClosed")) rail.Add(key, value);
        if (original is null && kind.Length > 0)
        {
            rail["Gyaml"] = kind;
            rail["Name"] = kind;
        }
        rail["IsClosed"] = closed;
        var written = new List<object?>(points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var entry = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (key, value) in point.Extra ?? new Dictionary<string, object?>())
                if (!Computed.Contains(key)) entry[key] = value;
            if (!entry.ContainsKey("Gyaml") && original is null && kind.Length > 0) entry["Gyaml"] = kind;
            entry["Hash"] = $"0x{point.Hash:x16}";
            entry["Translate"] = List(point.Position);
            if (point.In is not null) entry["Control0"] = List(point.In);
            if (point.Out is not null) entry["Control1"] = List(point.Out);
            if (i < spans) entry["NextDistance"] = lengths[i];
            if (i > 0 || closed) entry["PrevDistance"] = lengths[(i - 1 + spans) % spans];
            written.Add(entry);
        }
        rail["Points"] = written;
        return rail;

        static List<object?> List(float[] values) => values.Select(value => (object?)value).ToList();
    }

    /// <summary>
    /// The edited points with the hashes and other values of the game's: those of the point at the same place, or else
    /// of the point with the same number when the rail has as many as before.
    /// </summary>
    public static List<RailPoint> Merge(IReadOnlyDictionary<string, object?> original, IReadOnlyList<RailPoint> edited)
    {
        var had = Points(original);
        var match = new RailPoint?[edited.Count];
        var used = new HashSet<int>();
        for (int i = 0; i < edited.Count; i++)
        {
            int at = Enumerable.Range(0, had.Count)
                .Where(index => !used.Contains(index) && Close(had[index].Position, edited[i].Position))
                .OrderBy(index => Math.Abs(index - i)).DefaultIfEmpty(-1).First();
            if (at < 0) continue;
            used.Add(at);
            match[i] = had[at];
        }
        if (had.Count == edited.Count)
            for (int i = 0; i < edited.Count; i++)
                if (match[i] is null && used.Add(i)) match[i] = had[i];
        return edited.Select((point, i) => match[i] is { Hash: not 0 } from
            ? point with { Hash = from.Hash, Extra = from.Extra } : point).ToList();
    }

    /// <summary>The length of the curve from one point to the next.</summary>
    public static float Length(RailPoint from, RailPoint to)
    {
        float[] a = from.Position, b = from.Out ?? from.Position, c = to.In ?? to.Position, d = to.Position;
        const int steps = 128;
        double length = 0, x = a[0], y = a[1], z = a[2];
        for (int step = 1; step <= steps; step++)
        {
            double t = (double)step / steps, u = 1 - t;
            double At(int k) => u * u * u * a[k] + 3 * t * u * u * b[k] + 3 * t * t * u * c[k] + t * t * t * d[k];
            double nx = At(0), ny = At(1), nz = At(2);
            length += Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y) + (nz - z) * (nz - z));
            (x, y, z) = (nx, ny, nz);
        }
        return (float)length;
    }

    static float[]? Vector(object? value) => value is List<object?> { Count: 3 } list && list.All(item => item is float or int)
        ? list.Select(Convert.ToSingle).ToArray() : null;
}
