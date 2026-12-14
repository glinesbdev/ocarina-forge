namespace OcarinaForge.Project;

/// <summary>A placement with no model, shown in a map as a marker.</summary>
/// <param name="Parent">The node it goes under, from the Actors scene's root.</param>
/// <param name="Kind"><see cref="MapGroups.Exit"/>, <see cref="MapGroups.Start"/> or <see cref="MapGroups.Anchor"/>.</param>
/// <param name="Matrix">Its transform under its parent: an anchor's is from its exit.</param>
public sealed record MapMarker(string Parent, string Name, string Kind, ActorPlacement Actor, double[] Matrix);

/// <summary>
/// How a map's Actors scene is laid out: under each area, a node for each kind of actor, named for the part of its
/// name before the first underscore (<c>Land</c>, <c>Obj</c>, <c>Enemy</c>, <c>Npc</c>...), one for the exits and one
/// for the start points. Exits and start points have no model, so they are markers.
/// </summary>
public static class MapGroups
{
    /// <summary>The node that holds an area's exits.</summary>
    public const string Exits = "Exits";

    /// <summary>The node that holds an area's start points.</summary>
    public const string StartPoints = "StartPoints";

    /// <summary>Metadata a marker carries: what kind of placement it shows.</summary>
    public const string MarkerMeta = "ocarina_marker";

    public const string Exit = "exit", Start = "start", Anchor = "anchor";

    /// <summary>The prefix of a start point's node; the rest of the name is the start point's.</summary>
    public const string StartPrefix = "Start_";

    /// <summary>The group an actor goes in: <c>Land</c> for <c>Land_Kokiri_Rock_B_01</c>.</summary>
    public static string Of(string gyaml)
    {
        int cut = gyaml.IndexOf('_');
        string kind = cut > 0 ? gyaml[..cut] : "Other";
        // A node name cannot hold some characters, and one must not be the name of a group of markers.
        kind = ProjectPaths.Safe(kind);
        return kind is Exits or StartPoints ? "Other" : kind;
    }

    /// <summary>
    /// Whether a placement leads to another map: its settings name the map for a child or an adult
    /// (<c>NextBancParamNameChild</c>, <c>NextBancParamNameAdult</c>), as the game's exits do.
    /// </summary>
    public static bool IsExit(ActorPlacement placement) => placement.Hash != 0
        && PlacementParameters.Of(placement) is { } settings
        && (settings.ContainsKey("NextBancParamNameChild") || settings.ContainsKey("NextBancParamNameAdult"));

    /// <summary>Whether a placement is a start point, where the player arrives in the map.</summary>
    public static bool IsStart(ActorPlacement placement) => placement.Hash != 0 && placement.Gyaml == "StartPos";

    /// <summary>An exit's node name: its own name in the map, or its actor and hash.</summary>
    public static string ExitName(ActorPlacement exit) => ProjectPaths.Safe(exit.Name.Length > 0
        ? $"Exit_{exit.Name}" : $"Exit_{exit.Gyaml}_{exit.Hash:x}");

    /// <summary>A start point's node name: <c>Start_</c> and its name, or its hash when it has none.</summary>
    public static string StartName(ActorPlacement start) =>
        ProjectPaths.Safe(StartPrefix + (start.Name.Length > 0 ? start.Name : $"{start.Hash:x}"));

    /// <summary>
    /// The markers of a map's placements: its exits, each with the anchors it links to (where the player walks to on
    /// leaving, where the horse waits) under it, and its start points.
    /// </summary>
    /// <param name="area">The area a placement belongs to.</param>
    public static List<MapMarker> Markers(IReadOnlyList<ActorPlacement> placements, Func<ActorPlacement, string> area)
    {
        var byHash = placements.Where(placement => placement.Hash != 0).GroupBy(placement => placement.Hash)
            .ToDictionary(group => group.Key, group => group.First());
        var markers = new List<MapMarker>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        string Unique(string parent, string stem)
        {
            string name = stem;
            for (int suffix = 2; !taken.Add($"{parent}/{name}"); suffix++) name = $"{stem}_{suffix}";
            return name;
        }
        foreach (var exit in placements.Where(IsExit).OrderBy(exit => exit.Hash))
        {
            string parent = $"{area(exit)}/{Exits}";
            string name = Unique(parent, ExitName(exit));
            double[] matrix = exit.Matrix();
            markers.Add(new MapMarker(parent, name, Exit, exit, matrix));
            var inverse = BindPose.Invert(matrix);
            foreach (ulong to in Links(exit))
            {
                if (!byHash.TryGetValue(to, out var anchor) || anchor.Gyaml != "DestinationAnchor") continue;
                string under = $"{parent}/{name}";
                markers.Add(new MapMarker(under, Unique(under, ProjectPaths.Safe(
                    "Anchor_" + (anchor.Name.Length > 0 ? anchor.Name : $"{anchor.Hash:x}"))), Anchor, anchor,
                    BindPose.Multiply(inverse, anchor.Matrix())));
            }
        }
        foreach (var start in placements.Where(IsStart).OrderBy(start => start.Hash))
        {
            string parent = $"{area(start)}/{StartPoints}";
            markers.Add(new MapMarker(parent, Unique(parent, StartName(start)), Start, start, start.Matrix()));
        }
        return markers;
    }

    /// <summary>The placements a placement links to.</summary>
    static IEnumerable<ulong> Links(ActorPlacement placement)
    {
        if (placement.SourceRecord?.GetValueOrDefault("Links") is not IEnumerable<object?> links) yield break;
        foreach (var link in links.OfType<IReadOnlyDictionary<string, object?>>())
            if (link.GetValueOrDefault("Dst") is BymlU64 to) yield return to.Value;
    }
}
