using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// A humanoid's clip (Mixamo, or a rig Godot's importer gave its humanoid names with a BoneMap) put on a game character's
/// skeleton. Godot's own retargeting works when both skeletons are imported with one profile; a game character's skeleton
/// is built by Forge, not imported, so this does the same step itself: each driven bone turns in the world as its
/// humanoid bone turns from its rest, and the hips' movement moves the character's root, scaled to its height. Both
/// skeletons are taken to stand alike (a T-pose, up and facing as Godot's import leaves them); Godot's "Fix Silhouette"
/// import option makes a rig of another rest pose stand so.
/// </summary>
public static class HumanoidRetarget
{
    /// <summary>The bones of a skeleton by their names, in order.</summary>
    public static List<string> Bones(Skeleton3D skeleton) =>
        Enumerable.Range(0, skeleton.GetBoneCount()).Select(skeleton.GetBoneName).ToList();

    /// <summary>The target's bone that is the game's <paramref name="game"/> bone: its own name, or the name Godot gave it.</summary>
    public static int Find(Skeleton3D target, string game)
    {
        int at = target.FindBone(game);
        return at >= 0 ? at : target.FindBone(ProjectPaths.Safe(game));
    }

    /// <summary>The placement of everything above a node in its scene (what an import put above a skeleton).</summary>
    static Transform3D Above(Node node)
    {
        var placed = Transform3D.Identity;
        for (var parent = node.GetParent(); parent is not null; parent = parent.GetParent())
            if (parent is Node3D at) placed = at.Transform * placed;
        return placed;
    }

    static Transform3D[] Globals(Skeleton3D skeleton, Func<int, Transform3D> local)
    {
        var globals = new Transform3D[skeleton.GetBoneCount()];
        for (int i = 0; i < globals.Length; i++)
        {
            int parent = skeleton.GetBoneParent(i);
            globals[i] = parent < 0 ? local(i) : globals[parent] * local(i);
        }
        return globals;
    }

    /// <summary>
    /// The clip on the target: a rotation track for each driven bone and a position track for its root, keyed at
    /// <paramref name="fps"/>, named by the target's bones. Without <paramref name="travel"/> the root keeps only its height
    /// changes, so the character stays where the game puts it. Null, with why, when nothing can be driven.
    /// </summary>
    public static Animation? Run(Skeleton3D source, Animation clip, Skeleton3D target, double fps, bool travel, out string said)
    {
        var match = HumanoidClips.Match(Bones(source), game => Find(target, game) >= 0);
        if (!match.TryGetValue(HumanoidClips.Root, out int hips))
        {
            said = "it has no hips the character's root can follow";
            return null;
        }
        var driven = match.ToDictionary(item => Find(target, item.Key), item => item.Value);
        int root = Find(target, HumanoidClips.Root);

        var position = new Dictionary<int, int>();
        var rotation = new Dictionary<int, int>();
        var scale = new Dictionary<int, int>();
        for (int track = 0; track < clip.GetTrackCount(); track++)
        {
            int bone = source.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames());
            if (bone < 0) continue;
            switch (clip.TrackGetType(track))
            {
                case Animation.TrackType.Position3D: position[bone] = track; break;
                case Animation.TrackType.Rotation3D: rotation[bone] = track; break;
                case Animation.TrackType.Scale3D: scale[bone] = track; break;
            }
        }
        var above = Above(source);
        var turn = above.Basis.GetRotationQuaternion();
        var sourceRest = Globals(source, source.GetBoneRest);
        var targetRest = Globals(target, target.GetBoneRest);
        float sourceHeight = (above * sourceRest[hips]).Origin.Y;
        float size = sourceHeight > 1e-4f ? targetRest[root].Origin.Y / sourceHeight : 1f;

        var made = new Animation { Length = clip.Length, LoopMode = clip.LoopMode };
        var tracks = new Dictionary<int, int>();
        foreach (int bone in driven.Keys.Order())
        {
            int track = made.AddTrack(Animation.TrackType.Rotation3D);
            made.TrackSetPath(track, "Skeleton:" + target.GetBoneName(bone));
            tracks[bone] = track;
        }
        int rootTrack = made.AddTrack(Animation.TrackType.Position3D);
        made.TrackSetPath(rootTrack, "Skeleton:" + target.GetBoneName(root));

        int frames = Math.Max(1, (int)Math.Round(clip.Length * fps));
        for (int frame = 0; frame <= frames; frame++)
        {
            double time = Math.Min(frame / fps, clip.Length);
            var posed = Globals(source, i =>
            {
                var rest = source.GetBoneRest(i);
                var at = position.TryGetValue(i, out int p) ? clip.PositionTrackInterpolate(p, time) : rest.Origin;
                var turned = rotation.TryGetValue(i, out int r) ? clip.RotationTrackInterpolate(r, time) : rest.Basis.GetRotationQuaternion();
                var scaled = scale.TryGetValue(i, out int s) ? clip.ScaleTrackInterpolate(s, time) : rest.Basis.Scale;
                return new Transform3D(new Basis(turned).Scaled(scaled), at);
            });
            var placed = new Transform3D[target.GetBoneCount()];
            for (int i = 0; i < placed.Length; i++)
            {
                int parent = target.GetBoneParent(i);
                var over = parent < 0 ? Transform3D.Identity : placed[parent];
                var rest = target.GetBoneRest(i);
                if (!driven.TryGetValue(i, out int from))
                {
                    placed[i] = over * rest;
                    continue;
                }
                // (the humanoid bone's turn in the world from its rest, given to this bone's rest in the world)
                var world = turn * posed[from].Basis.GetRotationQuaternion() * sourceRest[from].Basis.GetRotationQuaternion().Inverse()
                    * turn.Inverse() * targetRest[i].Basis.GetRotationQuaternion();
                var local = (over.Basis.GetRotationQuaternion().Inverse() * world.Normalized()).Normalized();
                var origin = rest.Origin;
                if (i == root)
                {
                    var moved = above.Basis * (posed[from].Origin - sourceRest[from].Origin) * size;
                    if (!travel) moved = new Vector3(0, moved.Y, 0);
                    origin = over.AffineInverse() * (targetRest[i].Origin + moved);
                    made.PositionTrackInsertKey(rootTrack, time, origin);
                }
                made.RotationTrackInsertKey(tracks[i], time, local);
                placed[i] = over * new Transform3D(new Basis(local).Scaled(rest.Basis.Scale), origin);
            }
        }
        said = $"{driven.Count} bones followed, the hips' movement at {size:0.##} of the rig's size";
        return made;
    }
}
