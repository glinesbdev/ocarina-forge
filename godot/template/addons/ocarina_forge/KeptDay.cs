using System.Globalization;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>A part of a day as its character's node keeps it. Both the rail and the place stay kept when what it does changes.</summary>
/// <param name="From">In minutes since midnight. One that is the only part of its day keeps its hour for when another is added.</param>
/// <param name="Place">The path from the character to a <see cref="Marker3D"/>, or empty.</param>
/// <param name="Rail">The path from the character to a <see cref="Path3D"/>, or empty.</param>
internal sealed record KeptPart(int From, DayDoes Does, string Place = "", string Rail = "", string Animation = "",
    bool Runs = false, bool AtOnce = false, bool InBed = false)
{
    /// <summary>The path that counts for what it does.</summary>
    public string At => Does == DayDoes.Walks ? Rail : Place;
}

/// <summary>A day in place of the usual one, as the character's node keeps it.</summary>
internal sealed record KeptOther(string Flag, bool WhileOff, IReadOnlyList<KeptPart> Parts);

/// <summary>
/// A character's day as its node in the map keeps it: metadata with node paths to its places and its rail, as its links are.
/// So the scene saves it, a duplicate of the character has it too, and Godot corrects the paths when a node is renamed.
/// </summary>
internal sealed record KeptDay(IReadOnlyList<KeptPart> Parts, IReadOnlyList<KeptOther> Others)
{
    internal const string Meta = "ocarina_day";
    /// <summary>The node of a map that new places go under.</summary>
    internal const string PlacesNode = "Places";

    public static readonly KeptDay None = new([], []);

    // In the scene's file, so they are never changed.
    static readonly (DayDoes Does, string Name)[] Names =
        [(DayDoes.Walks, "walk"), (DayDoes.Goes, "go"), (DayDoes.Sleeps, "sleep"), (DayDoes.GoesHome, "home")];

    public bool Empty => Parts.Count == 0 && Others.Count == 0;

    /// <summary>The parts of the usual day, or of another one counted from 0.</summary>
    public IReadOnlyList<KeptPart> Of(int other) => other < 0 ? Parts : Others[other].Parts;

    /// <summary>The same with other parts in one of its days.</summary>
    public KeptDay With(int other, IReadOnlyList<KeptPart> parts) => other < 0 ? this with { Parts = parts }
        : this with { Others = [.. Others.Select((had, at) => at == other ? had with { Parts = parts } : had)] };

    /// <summary>What a node keeps: no parts when it has no day.</summary>
    public static KeptDay Read(Node node)
    {
        if (!node.HasMeta(Meta) || node.GetMeta(Meta) is not { VariantType: Variant.Type.Dictionary } kept) return None;
        var day = kept.AsGodotDictionary();
        return new KeptDay(PartsOf(day), [.. Maps(day, "others").Select(other =>
            new KeptOther(Text(other, "flag"), Is(other, "off"), PartsOf(other)))]);

        static IReadOnlyList<KeptPart> PartsOf(Godot.Collections.Dictionary of) => [.. Maps(of, "parts").Select(part =>
            new KeptPart(Math.Clamp(part.TryGetValue("from", out var from) ? from.AsInt32() : 0, 0, 24 * 60 - 1),
                Names.FirstOrDefault(item => item.Name == Text(part, "does"), Names[1]).Does, Text(part, "place"), Text(part, "rail"),
                Text(part, "animation"), Is(part, "runs"), Is(part, "at_once"), Is(part, "in_bed")))];

        static IEnumerable<Godot.Collections.Dictionary> Maps(Godot.Collections.Dictionary of, string key) =>
            of.TryGetValue(key, out var list) && list.VariantType == Variant.Type.Array
                ? list.AsGodotArray().Where(item => item.VariantType == Variant.Type.Dictionary).Select(item => item.AsGodotDictionary()) : [];
        static string Text(Godot.Collections.Dictionary of, string key) => of.TryGetValue(key, out var value) ? value.AsString() : "";
        static bool Is(Godot.Collections.Dictionary of, string key) => of.TryGetValue(key, out var value) && value.AsBool();
    }

    /// <summary>What the node is to keep of it, or null for nothing. Only what an author chose is written.</summary>
    public Variant? Value
    {
        get
        {
            if (Empty) return null;
            var day = new Godot.Collections.Dictionary { ["parts"] = List(Parts) };
            if (Others.Count > 0)
                day["others"] = new Godot.Collections.Array(Others.Select(other =>
                {
                    var one = new Godot.Collections.Dictionary { ["flag"] = other.Flag, ["parts"] = List(other.Parts) };
                    if (other.WhileOff) one["off"] = true;
                    return Variant.From(one);
                }));
            return day;

            static Godot.Collections.Array List(IReadOnlyList<KeptPart> parts) => new(parts.Select(part =>
            {
                var one = new Godot.Collections.Dictionary { ["from"] = part.From, ["does"] = Names.First(item => item.Does == part.Does).Name };
                // (as paths and not as text: Godot corrects those as nodes are renamed or moved)
                if (part.Place.Length > 0) one["place"] = new NodePath(part.Place);
                if (part.Rail.Length > 0) one["rail"] = new NodePath(part.Rail);
                if (part.Animation.Length > 0) one["animation"] = part.Animation;
                if (part.Runs) one["runs"] = true;
                if (part.AtOnce) one["at_once"] = true;
                if (part.InBed) one["in_bed"] = true;
                return Variant.From(one);
            }));
        }
    }

    /// <summary>The day with its places and its rail in map coordinates. A place or a rail that is gone is left empty.</summary>
    /// <param name="map">The root of the map the character is in.</param>
    /// <param name="rail">A rail of one of the game's files by its hash, for the stops its points have.</param>
    public CharacterDay InMap(Node node, Node map, Func<string, ulong, IReadOnlyDictionary<string, object?>?> rail)
    {
        // Two nodes can have one name, and a day takes them for two.
        var named = new Dictionary<string, Node>(StringComparer.Ordinal);
        return new CharacterDay(Placed(Parts), [.. Others.Select(other => new OtherDay(other.Flag, other.WhileOff, Placed(other.Parts)))]);

        IReadOnlyList<DayPart> Placed(IReadOnlyList<KeptPart> parts) => [.. parts.Select(part =>
        {
            var at = part.At.Length == 0 ? null : node.GetNodeOrNull(part.At);
            // The hour of a day's only part means nothing: it holds all day.
            return new DayPart(parts.Count > 1 ? part.From : null, part.Does,
                part.Does != DayDoes.Walks && at is Marker3D place ? Spot(place) : null,
                part.Does == DayDoes.Walks && at is Path3D path && RailOf(path, map, rail) is { } line ? new DayRail(Name(path), line.Points, line.Closed) : null,
                part.Does is DayDoes.Goes or DayDoes.Sleeps ? part.Animation : "", part.Runs && !(part.AtOnce && part.Does != DayDoes.Walks),
                part.AtOnce && part.Does != DayDoes.Walks, part.InBed && part.Does == DayDoes.Sleeps);
        })];

        DaySpot Spot(Marker3D place)
        {
            var where = Where(place, map);
            return new DaySpot(Name(place), Floats(where.Origin), Mathf.RadToDeg(MathF.Atan2(where.Basis.Z.X, where.Basis.Z.Z)));
        }

        string Name(Node of)
        {
            string name = of.Name.ToString();
            return named.TryAdd(name, of) || named[name] == of ? name : map.GetPathTo(of).ToString();
        }
    }

    /// <summary>Where a node is in its map, as an export puts it there: the map's own root counts for nothing.</summary>
    internal static Transform3D Where(Node node, Node map)
    {
        var transform = Transform3D.Identity;
        for (Node? at = node; at is not null && at != map; at = at.GetParent())
            if (at is Node3D spatial)
            {
                transform = spatial.Transform * transform;
                if (spatial.TopLevel) break;
            }
        return transform;
    }

    /// <summary>A rail node's curve in map coordinates, with the stops of the game's rail it shows, or null when it is no line.</summary>
    internal static (IReadOnlyList<RailPoint> Points, bool Closed, string Kind)? RailOf(Path3D path, Node map, Func<string, ulong, IReadOnlyDictionary<string, object?>?> rail)
    {
        if (path.Curve is not { PointCount: >= 2 } curve) return null;
        var transform = Where(path, map);
        var points = new List<RailPoint>();
        for (int i = 0; i < curve.PointCount; i++)
        {
            var at = curve.GetPointPosition(i);
            Vector3 toward = curve.GetPointIn(i), away = curve.GetPointOut(i);
            points.Add(new RailPoint(0, Floats(transform * at), toward.IsZeroApprox() ? null : Floats(transform * (at + toward)),
                away.IsZeroApprox() ? null : Floats(transform * (at + away))));
        }
        string kind = path.GetMeta(MapEdits.RailKindMeta, "Guide").AsString();
        string bank = path.GetMeta(MapEdits.RailBankMeta, "").AsString();
        if (bank.Length > 0 && ulong.TryParse(path.GetMeta(MapEdits.RailHashMeta, "").AsString(), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out ulong hash) && rail(bank, hash) is { } original)
        {
            points = MapRails.Merge(original, points);
            kind = original.GetValueOrDefault("Gyaml") as string ?? "Rail";
        }
        return (points, curve.Closed, kind);
    }

    static float[] Floats(Vector3 value) => [value.X, value.Y, value.Z];
}
