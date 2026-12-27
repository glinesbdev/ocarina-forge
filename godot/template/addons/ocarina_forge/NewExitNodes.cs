using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

/// <summary>The exits a project's maps add, read from their markers for an export (<see cref="NewExits"/>).</summary>
internal sealed class NewExitNodes(DumpFolder dump, ProjectRequest request, string modId, StartTable starts, List<string> warnings)
{
    readonly NewExits _exits = new(dump, modId, warnings);
    readonly List<(string Path, string From, IReadOnlyDictionary<string, object?> Settings, IReadOnlyDictionary<string, object?>? Had)> _leads = [];
    readonly HashSet<(string Bank, string Name)> _names = [];
    readonly HashSet<string> _moved = new(StringComparer.Ordinal);
    readonly List<(string Map, string Start)> _arrivals = [];

    public IReadOnlySet<ulong> Hashes => _exits.Hashes;

    /// <summary>A new exit: one added, a copy of one of the map's, or one pasted from another map.</summary>
    /// <param name="target">The map's static file, or its only one.</param>
    /// <param name="original">The game's exit it is a copy of, or null.</param>
    /// <param name="placements">The map's placements, with the anchors of that one.</param>
    public void Add(string target, LongshotExport.Marker marker, IReadOnlyList<LongshotExport.Marker> all, ActorPlacement? original,
        ILookup<ulong, (ActorPlacement actor, string Path)> placements, string age, HashSet<ulong> used,
        Dictionary<string, List<PlacementAddition>> additions)
    {
        string name = marker.Node.Name;
        if (name.StartsWith(NewExits.ExitPrefix, StringComparison.Ordinal)) name = name[NewExits.ExitPrefix.Length..];
        if (Pose(marker) is not { } pose) return;
        ExitPose? box = null;
        var anchors = new List<(string, ExitPose)>();
        foreach (var part in all.Where(part => part.Node.GetParent() == marker.Node))
        {
            if (part.Kind == MapGroups.Anchor)
            {
                // (one the game gave no name was no use to it, or to the copy)
                string called = placements[part.Hash].FirstOrDefault().actor?.Name ?? "";
                if (called.Length == 0) called = part.Node.Name.ToString().TrimPrefix(NewExits.AnchorPrefix);
                if (anchors.Any(anchor => anchor.Item1 == called))
                    warnings.Add($"{part.Path}: the exit has two of these, and the first counts.");
                else if (Pose(part) is { } at) anchors.Add((called, at));
            }
            else if (part.Kind == MapGroups.Trigger)
            {
                if (box is not null) warnings.Add($"{part.Path}: an exit has one box, so this one is not exported.");
                else box = Pose(part);
            }
        }
        var edited = MapEdits.Parameters(marker.Node, age, marker.Path, warnings);
        var had = original is null ? null : PlacementParameters.Of(original);
        var settings = edited is null ? had ?? NewExits.Settings() : PlacementParameters.Typed(had, edited, marker.Path, warnings);
        if (placements.SelectMany(group => group).Any(item => item.actor.Name == name && MapGroups.IsExit(item.actor)) || !_names.Add((target, name)))
        {
            warnings.Add($"{marker.Path}: this new exit is not exported: the map has an exit named {name} already. "
                + $"Name its node {NewExits.ExitPrefix}<name>, with a name of its own.");
            return;
        }
        if (_exits.Add(target, new NewExit(marker.Path, name, settings, pose, box, anchors), used, additions) != 0)
            _leads.Add((marker.Path, StartTable.MapOf(target), settings, null));
    }

    /// <summary>One of the game's exits was given other settings.</summary>
    /// <param name="original">It as the game has it: what is wrong with that already is not said.</param>
    /// <param name="target">The file it is in.</param>
    public void Changed(Node node, ActorPlacement original, string target, string age, string path)
    {
        // (its problems were said as it was read)
        if (MapEdits.Parameters(node, age, path, []) is { } settings) _leads.Add((path, StartTable.MapOf(target), settings, PlacementParameters.Of(original)));
    }

    /// <summary>One of the game's exits or start points of a map was moved.</summary>
    public void Moved(string map) => _moved.Add(map);

    /// <summary>A start point the author added in the place of the map's own of the same name.</summary>
    public void Arrival(string map, string name) => _arrivals.Add((map, name));

    /// <summary>Adds the exits that receive Link at the project's start points (<see cref="Arrivals"/>).</summary>
    /// <param name="newMaps">Whether the mod has the project's new maps.</param>
    public void Receive(MapEdits changes, IReadOnlyDictionary<string, List<PlacementEdit>> edits,
        Dictionary<string, List<PlacementAddition>> additions, HashSet<ulong> used, bool newMaps)
    {
        var left = newMaps ? [] : request.NewMaps.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        var leads = _leads.SelectMany(lead => NewExitChoices.Ages(lead.From).Select(age =>
            (Map: Text(lead.Settings, age == "child" ? NewExits.ChildMap : NewExits.AdultMap), Start: Text(lead.Settings, NewExits.StartPoint))))
            .Concat(_arrivals);
        _exits.Hashes.UnionWith(Arrivals.Add(dump, modId, leads.Where(lead => !left.Contains(lead.Map)),
            _moved.Where(map => !left.Contains(map)), [.. _exits.Boxes.Where(box => !left.Contains(StartTable.MapOf(box.Bank)))],
            edits, additions, changes.Banks, used, warnings));

        static string Text(IReadOnlyDictionary<string, object?> settings, string key) => settings.GetValueOrDefault(key) as string ?? "";
    }

    /// <summary>
    /// Ties the exits to their boxes and looks at where they lead, once every map is read: a start point may be new too.
    /// </summary>
    public void Finish(MapEdits changes)
    {
        _exits.Finish(changes.Bank);
        if (_leads.Count == 0) return;
        var choices = new NewExitChoices(dump, request.NewMaps);
        foreach (var (path, from, settings, had) in _leads)
            warnings.AddRange(choices.Problems(settings, from, starts.Placed)
                .Except(had is null ? [] : choices.Problems(had, from, starts.Placed)).Select(problem => $"{path}: {problem}"));
    }

    ExitPose? Pose(LongshotExport.Marker marker)
    {
        if (LongshotExport.TryPose(marker.Transform, new ActorPlacement(), out var angles, out var scale))
            return new ExitPose(Numbers(marker.Transform.Origin), Numbers(angles), Numbers(scale));
        warnings.Add($"{marker.Path}: it has an unsupported transform, such as a skew, and is not exported.");
        return null;

        static float[] Numbers(Vector3 value) => [value.X, value.Y, value.Z];
    }
}
