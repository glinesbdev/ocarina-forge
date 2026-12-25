namespace OcarinaForge.Project;

/// <summary>Groups placements by area and pairs identical placements across the two ages.</summary>
public sealed class MapAreas
{
    /// <summary>The part of a map's version for how its areas and placements are written.</summary>
    public const string Version = "area-placements-14";

    public sealed record SharedActor(ActorPlacement Child, ActorPlacement Adult, string Area);

    static readonly Dictionary<string, string> HyruleLandmarks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LonLon"] = "LonLon", ["LonLonRanch"] = "LonLon",
        ["LakeHrl"] = "LakeHrl", ["LakeHyrl"] = "LakeHrl",
        ["Kokiri"] = "Kokiri", ["GerudoValley"] = "GerudoValley", ["Gerudo"] = "Gerudo",
        ["Kakariko"] = "Kakariko", ["Graveyard"] = "Graveyard", ["DampeGrave"] = "Graveyard",
        ["HrlCastle"] = "HrlCastle", ["DeathMountain"] = "DeathMountain",
        ["ZoraRiver"] = "ZoraRiver", ["ZoraRiverFar"] = "ZoraRiver",
    };

    readonly Dictionary<(string Banc, ulong Hash), string> _areas = new();
    readonly Dictionary<(string Banc, ulong Hash), SharedActor> _shared = new();
    public List<string> Bancs { get; } = [];
    public List<string> Sources { get; } = [];
    public List<string> SharedNames { get; } = [];
    public string Area(string banc, ActorPlacement actor) =>
        _areas.GetValueOrDefault((banc, actor.Hash), MapPaths.ForBanc(banc).Name);
    public SharedActor? Shared(string banc, ActorPlacement actor) => _shared.GetValueOrDefault((banc, actor.Hash));

    public static MapAreas Read(DumpFolder dump, string requested)
    {
        string first = FieldLoader.FindBanc(dump, requested)
            ?? throw new ImportException($"placement file is not in this dump: {requested}");
        var paths = MapPaths.ForBanc(first);
        string ageToken = paths.Age == "child" ? "_Child_" : "_Adult_";
        string otherToken = paths.Age == "child" ? "_Adult_" : "_Child_";
        string? other = paths.Age == "shared" ? null
            : FieldLoader.FindBanc(dump, first.Replace(ageToken, otherToken, StringComparison.Ordinal));
        return ReadSelected(dump, other is not null && other != first ? [first, other] : [first]);
    }

    public static MapAreas ReadSelected(DumpFolder dump, IEnumerable<string> banks)
    {
        var result = new MapAreas();
        result.Bancs.AddRange(banks.OrderBy(banc => MapPaths.ForBanc(banc).Age == "child" ? 0 : 1));
        var placements = result.Bancs.ToDictionary(banc => banc, banc => FieldLoader.ReadPlacements(dump, banc));
        result.Sources.AddRange(result.Bancs.SelectMany(banc => FieldLoader.PlacementSources(dump, banc)).Select(row => row.Path));
        result.Group(placements, MapPaths.ForBanc(result.Bancs[0]).Name);
        if (result.Bancs.Count == 2) result.Pair(placements[result.Bancs[0]], placements[result.Bancs[1]]);
        return result;
    }

    void Group(Dictionary<string, List<ActorPlacement>> placements, string map)
    {
        var anchors = map == "HyruleField" ? placements.Values.SelectMany(actors => actors)
            .Where(actor => actor.Draw && (actor.Gyaml.StartsWith("Land_", StringComparison.Ordinal)
                || actor.Gyaml.StartsWith("Obj_", StringComparison.Ordinal) || actor.Gyaml.StartsWith("FldObj_", StringComparison.Ordinal)))
            .Select(actor => (Name: Landmark(actor.Gyaml), actor.X, actor.Y, actor.Z))
            .Where(anchor => anchor.Name is not null).Distinct().OrderBy(anchor => anchor.Name, StringComparer.Ordinal).ToArray()
            : [];
        foreach (var (banc, actors) in placements)
        foreach (var actor in actors)
        {
            string? area = map == "HyruleField" ? Landmark(actor.Gyaml) : null;
            if (area is null)
            {
                double best = 70 * 70;
                foreach (var anchor in anchors)
                {
                    double dx = actor.X - anchor.X, dy = actor.Y - anchor.Y, dz = actor.Z - anchor.Z;
                    double distance = dx * dx + 4 * dy * dy + dz * dz;
                    if (distance >= best) continue;
                    best = distance;
                    area = anchor.Name;
                }
            }
            _areas[(banc, actor.Hash)] = area ?? map;
        }
    }

    void Pair(List<ActorPlacement> child, List<ActorPlacement> adult)
    {
        var candidates = adult.Where(CanPair).ToLookup(Signature);
        foreach (var group in child.Where(CanPair).GroupBy(Signature))
        {
            var matches = candidates[group.Key];
            if (group.Count() != 1 || matches.Count() != 1) continue;
            var a = group.First();
            var b = matches.First();
            if (!SameValue(a.SourceRecord, b.SourceRecord, "actor")) continue;
            string area = Area(Bancs[0], a);
            var shared = new SharedActor(a, b, area);
            _shared.Add((Bancs[0], a.Hash), shared);
            _shared.Add((Bancs[1], b.Hash), shared);
        }
        SharedNames.AddRange(_shared.Values.Select(item => item.Area).Distinct().Order(StringComparer.Ordinal));
    }

    static string? Landmark(string name) => name.Split('_').Select(token => HyruleLandmarks.GetValueOrDefault(token))
        .FirstOrDefault(value => value is not null);

    static bool CanPair(ActorPlacement actor) => actor.Draw && actor.Hash != 0 && actor.SourceRecord is not null;
    static (string, string, Vec3, Vec3, Vec3) Signature(ActorPlacement a) =>
        (a.Gyaml, a.Source, new(a.X, a.Y, a.Z), new(a.Rx, a.Ry, a.Rz), new(a.Sx, a.Sy, a.Sz));

    // These identifiers can differ between ages. The binary shared node records
    // both editions' values. All other fields, including links and rails, must agree.
    static bool IgnoreIdentity(string scope, string key) => (scope, key) is
        ("actor", "Hash" or "SRTHash") or ("actor.Phive.Placement", "ID");

    static bool SameValue(object? a, object? b, string scope)
    {
        if (a is IReadOnlyDictionary<string, object?> left && b is IReadOnlyDictionary<string, object?> right)
        {
            if (left.Keys.Count(key => !IgnoreIdentity(scope, key)) != right.Keys.Count(key => !IgnoreIdentity(scope, key))) return false;
            return left.All(item => IgnoreIdentity(scope, item.Key) || (right.TryGetValue(item.Key, out var value)
                && SameValue(item.Value, value, $"{scope}.{item.Key}")));
        }
        if (a is List<object?> l && b is List<object?> r)
            return l.Count == r.Count && l.Zip(r).All(pair => SameValue(pair.First, pair.Second, scope + "[]"));
        if (a is byte[] bytes && b is byte[] other) return bytes.AsSpan().SequenceEqual(other);
        return Equals(a, b);
    }
}
