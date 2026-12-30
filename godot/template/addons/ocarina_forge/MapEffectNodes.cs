using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The effects of a map as markers in its scene, put there as the lamps are (<see cref="MapLampNodes"/>).</summary>
internal static class MapEffectNodes
{
    /// <summary>
    /// Puts the game's effects in a map that has not had them yet. It is no step to undo and does not mark the scene as changed:
    /// effects that are as the game has them are nothing of the mod.
    /// </summary>
    public static void Fill(Node3D map, DumpFolder dump)
    {
        if (map.HasMeta(MapEffects.FilledMeta)) return;
        var found = MapEffects.In(FieldLoader.PlacementSources(dump, map.GetMeta("ocarina_banc").AsString()).SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)));
        if (found.Count == 0) return;
        if (map.GetNodeOrNull<Node3D>(MapEffects.Group) is not { } group)
        {
            map.AddChild(group = new Node3D { Name = MapEffects.Group });
            group.Owner = map;
        }
        foreach (var effect in found)
        {
            var node = New(effect.Gyaml);
            node.Transform = ProjectEmitter.ToTransform(effect.Matrix());
            node.SetMeta("ocarina_hash", $"{effect.Hash:x16}");
            group.AddChild(node, true);
            node.Owner = map;
        }
        map.SetMeta(MapEffects.FilledMeta, true);
    }

    public static Marker3D New(string actor)
    {
        var node = new Marker3D { Name = ProjectPaths.Safe(MapEffects.Words(actor).Word), GizmoExtents = 0.5f };
        node.SetMeta(MapGroups.MarkerMeta, MapEffects.Kind);
        node.SetMeta(MapEffects.ActorMeta, actor);
        return node;
    }
}
