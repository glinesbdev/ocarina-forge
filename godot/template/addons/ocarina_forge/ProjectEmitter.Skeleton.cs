using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

public static partial class ProjectEmitter
{
    /// <param name="gameNames">Names the bones as the game does, for a glTF of clips (<see cref="AnimationExport"/>).</param>
    internal static List<(string Original, string Unique)> AddSkeleton(Node3D root, List<ImportedBone> bones,
        bool gameNames = false)
    {
        var skeleton = new Skeleton3D { Name = "Skeleton" };
        var names = new List<(string, string)>();
        // An export maps a clip's bones back to the game's by their place, so both name them in this one way.
        var godot = ActorAnimations.GodotBoneNames(bones.Select(bone => bone.Name));
        for (int i = 0; i < bones.Count; i++)
        {
            string name = gameNames ? bones[i].Name : godot[i];
            names.Add((bones[i].Name, name));
            skeleton.AddBone(name);
        }
        for (int i = 0; i < bones.Count; i++)
        {
            var bone = bones[i];
            if (bone.Parent >= 0 && bone.Parent < bones.Count && bone.Parent != i)
                skeleton.SetBoneParent(i, bone.Parent);
            var quat = new Quaternion((float)bone.Rx, (float)bone.Ry, (float)bone.Rz, (float)bone.Rw);
            if (quat.LengthSquared() < 1e-8f) quat = Quaternion.Identity;
            else quat = quat.Normalized();
            var scale = new Vector3((float)bone.Sx, (float)bone.Sy, (float)bone.Sz);
            // Scaled in the bone's own axes, as the pose is. Basis.Scaled scales in the parent's.
            var rest = new Transform3D(new Basis(quat) * Basis.FromScale(scale), new Vector3((float)bone.Px, (float)bone.Py, (float)bone.Pz));
            skeleton.SetBoneRest(i, rest);
            skeleton.SetBonePosePosition(i, rest.Origin);
            skeleton.SetBonePoseRotation(i, quat);
            skeleton.SetBonePoseScale(i, scale);
        }
        root.AddChild(skeleton);
        return names;
    }

    internal static AnimationLibrary Library(List<ImportedClip> clips, List<(string Original, string Unique)> bones)
    {
        var library = new AnimationLibrary();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var boneNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (original, unique) in bones) boneNames.TryAdd(original, unique);
        foreach (var clip in clips)
        {
            var animation = new Animation { Length = Math.Max(clip.FrameCount / (float)ActorAnimations.Fps, 1f / ActorAnimations.Fps) };
            animation.LoopMode = clip.Loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            foreach (var track in clip.Bones)
            {
                if (!boneNames.TryGetValue(track.Bone, out var bone)) continue;
                var keys = track.Keys;
                if (keys.Count == 0) continue;
                var path = new NodePath("Skeleton:" + bone);
                int pos = animation.AddTrack(Animation.TrackType.Position3D);
                int rot = animation.AddTrack(Animation.TrackType.Rotation3D);
                int scale = animation.AddTrack(Animation.TrackType.Scale3D);
                animation.TrackSetPath(pos, path);
                animation.TrackSetPath(rot, path);
                animation.TrackSetPath(scale, path);
                float end = 0;
                foreach (var key in keys)
                {
                    float time = key.Frame / (float)ActorAnimations.Fps;
                    end = Math.Max(end, time);
                    animation.PositionTrackInsertKey(pos, time, new Vector3(key.Px, key.Py, key.Pz));
                    var quat = new Quaternion(key.Rx, key.Ry, key.Rz, key.Rw);
                    quat = quat.LengthSquared() < 1e-8f ? Quaternion.Identity : quat.Normalized();
                    animation.RotationTrackInsertKey(rot, time, quat);
                    animation.ScaleTrackInsertKey(scale, time, new Vector3(
                        key.Sx == 0 ? 1 : key.Sx, key.Sy == 0 ? 1 : key.Sy, key.Sz == 0 ? 1 : key.Sz));
                }
                if (end > animation.Length) animation.Length = end;
            }
            if (animation.GetTrackCount() == 0) continue;
            string name = ProjectPaths.Safe(clip.Name);
            if (name.Length == 0) name = "clip";
            string uniqueName = name;
            int n = 2;
            while (!used.Add(uniqueName)) uniqueName = name + "_" + n++;
            library.AddAnimation(uniqueName, animation);
        }
        library.SetMeta(ActorAnimations.FpsMeta, ActorAnimations.Fps);
        return library;
    }
}
