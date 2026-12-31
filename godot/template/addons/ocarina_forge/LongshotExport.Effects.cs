using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

internal static partial class LongshotExport
{
    /// <summary>
    /// Exports a map's effects: a moved one moves the game's, a copy or an added one is a new one, and one that is gone is taken
    /// out as a deleted actor is. Takes them out of <paramref name="markers"/>.
    /// </summary>
    static void Effects(DumpFolder dump, string modId, Node3D map, IReadOnlyList<(string Path, string Kind)> sources, ILookup<ulong, (ActorPlacement actor, string Path)> placements, List<Marker> markers,
        Dictionary<string, List<PlacementEdit>> edits, Dictionary<string, List<PlacementAddition>> additions, HashSet<ulong> used, MapEdits changes, Collision collision, List<string> warnings)
    {
        var mine = markers.Where(marker => marker.Kind == MapEffects.Kind).ToList();
        markers.RemoveAll(marker => marker.Kind == MapEffects.Kind);
        // The game has most of them in the file that is not of the ground.
        string target = sources.OrderBy(source => source.Kind == "dynamic" ? 0 : 1).First().Path;
        foreach (var same in mine.GroupBy(marker => marker.Hash).OrderBy(same => same.Key))
        {
            var game = same.Key != 0 && placements[same.Key].ToList() is [var one] && MapEffects.IsEffect(one.actor.Gyaml) ? one : default;
            // Of copies, one that stands where the game has it is the game's. They are all alike.
            var original = game.actor is null ? null : same.Where(marker => Actor(marker) == game.actor.Gyaml)
                .OrderBy(marker => marker.Transform.IsEqualApprox(ProjectEmitter.ToTransform(game.actor.Matrix())) ? 0 : 1).FirstOrDefault();
            if (original is not null)
            {
                if (!edits.TryGetValue(game.Path, out var list)) edits.Add(game.Path, list = []);
                AddPoseChanges(original.Path, game.actor!, original.Transform, list, warnings, original.Node);
                changes.Present(game.Path, same.Key);
                changes.Place(original.Key, game.Path, same.Key, game.actor);
            }
            foreach (var marker in same.Where(marker => marker != original).OrderBy(marker => marker.Path, StringComparer.Ordinal))
            {
                string actor = Actor(marker);
                if (!MapEffects.IsEffect(actor) || !dump.Files("Pack/Actor", actor + ".pack*").Any())
                {
                    warnings.Add($"{marker.Path}: the game has no effect named {(actor.Length > 0 ? actor : "nothing")}, so it is not exported.");
                    continue;
                }
                // One the game has only while something in the story is so is copied with that.
                var when = game.actor?.Gyaml == actor && PlacementCondition.TryRead(game.actor.SourceRecord?.GetValueOrDefault(PlacementCondition.Key), out var held) ? held : null;
                AddCopy(modId, game.Path ?? target, new ActorPlacement { Gyaml = actor }, marker.Transform, marker.Path, marker.Key, null, used, additions, changes, collision, null, warnings, condition: when);
                if (MapEffects.Tried.GetValueOrDefault(actor) == EffectSeen.ShowsNothing && placements.All(group => group.All(item => item.actor.Gyaml != actor)))
                    warnings.Add($"{marker.Path}: this effect was seen to show nothing in another place's map.");
            }
        }
        if (!map.HasMeta(MapEffects.FilledMeta)) return;
        foreach (var effect in MapEffects.In(placements.SelectMany(group => group).Select(item => item.actor)))
            changes.Absent(placements[effect.Hash].Single().Path, effect);

        static string Actor(Marker marker) => marker.Node.GetMeta(MapEffects.ActorMeta, "").AsString();
    }
}
