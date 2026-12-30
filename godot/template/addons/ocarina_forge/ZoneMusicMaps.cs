using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The trigger areas of a map with music in them, for an export (<see cref="ZoneMusic"/>).</summary>
internal static class ZoneMusicMaps
{
    /// <param name="map">The map's scene, with those of its actors and of what both ages share inside it.</param>
    public static void Add(DumpFolder dump, string banc, Node map, string modId, HashSet<ulong> used,
        Dictionary<string, List<LongshotPackage.PlacementAddition>> additions, List<string> warnings)
    {
        string? target = null;
        foreach (var child in map.GetChildren()) Walk(child, Transform3D.Identity);

        void Walk(Node node, Transform3D parent)
        {
            if (node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)) return;
            var at = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (node.HasMeta(ZoneMusic.Meta) && TriggerAreaMaps.Is(node))
            {
                target ??= FieldLoader.PlacementSources(dump, banc).OrderBy(source => source.Kind == "static" ? 0 : 1).First().Path;
                string path = map.GetPathTo(node).ToString();
                if (ZoneMusic.Add(dump, modId, target, path, node.GetMeta(ZoneMusic.Meta).AsString(), Boxes(node, at), used, additions) is { } why)
                    warnings.Add($"{path}: the music of this area is not exported: {why}.");
            }
            foreach (var child in node.GetChildren()) Walk(child, at);
        }
    }

    /// <summary>An area's boxes as placements: upright, as Forge's own scripts have them.</summary>
    static List<ExitPose> Boxes(Node area, Transform3D at) =>
        [.. TriggerAreaMaps.Boxes(area.Name, "", area, at).Select(box => new ExitPose([(float)box.X, (float)box.Y, (float)box.Z],
            [0, (float)Mathf.DegToRad(box.Yaw), 0], [(float)box.Width, (float)box.Height, (float)box.Depth]))];
}
