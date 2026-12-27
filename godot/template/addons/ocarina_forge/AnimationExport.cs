using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The clips a project makes for the game's actors (<see cref="ActorAnimations"/>), in the editor and in an export. They
/// are made, kept and played with Godot's own tools: the Animation panel on the model scene's AnimationPlayer, an
/// <c>AnimationLibrary</c> resource, Godot's importer for a file from another program, and Godot's glTF exporter. Only
/// the game's animation file is not Godot's: Longshot's builder writes it from the glTF (<c>mod anim</c>).
/// </summary>
internal static class AnimationExport
{
    /// <summary>The track kinds a game animation file holds: a bone's position, rotation and scale.</summary>
    static readonly Animation.TrackType[] BoneTracks =
        [Animation.TrackType.Position3D, Animation.TrackType.Rotation3D, Animation.TrackType.Scale3D];

    /// <summary>
    /// The root of the scene given to Godot's glTF exporter. It names a glTF node, and the exporter renames a bone that
    /// has its name (a bone <c>Root</c> under a root <c>Root</c> became <c>Root2</c>), so no bone has this one.
    /// </summary>
    const string ExportRoot = "ForgeClipsExportRoot";

    // ---------------------------------------------------------------- in the editor

    /// <summary>The actor's library of clips, made (empty, saved) when there is none.</summary>
    public static AnimationLibrary Library(string actor)
    {
        string path = ActorAnimations.LibraryPath(actor);
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<AnimationLibrary>(path) is { } found) return found;
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(ActorAnimations.Folder));
        var library = new AnimationLibrary();
        Save(library, path);
        return ResourceLoader.Load<AnimationLibrary>(path);
    }

    /// <summary>
    /// Puts the actor's library on the model scene's AnimationPlayer as <see cref="ActorAnimations.Library"/>, beside the
    /// game's (""), so the Animation panel lists and edits both. A reimport writes the scene again without it; it is put
    /// back here. Returns false when the player has another library of that name.
    /// </summary>
    public static bool Attach(AnimationPlayer player, string actor)
    {
        var library = Library(actor);
        if (player.HasAnimationLibrary(ActorAnimations.Library))
            return player.GetAnimationLibrary(ActorAnimations.Library) == library;
        player.AddAnimationLibrary(ActorAnimations.Library, library);
        return true;
    }

    /// <summary>
    /// A humanoid rig's clips moved onto the character's skeleton (<see cref="HumanoidRetarget"/>), into the actor's
    /// library. A file of one clip takes the name <paramref name="asClip"/> when one is given; otherwise a clip keeps its
    /// name, or takes the file's when its name is Mixamo's every-clip name (<c>mixamo_com</c>).
    /// </summary>
    static string AddHumanoid(Skeleton3D rig, Node scene, Skeleton3D skeleton, string actor, string file, string? asClip,
        bool? loop, bool travel)
    {
        var missing = HumanoidClips.MissingBody(game => HumanoidRetarget.Find(skeleton, game) >= 0);
        if (missing.Count > 0)
            return $"{file} is a humanoid's, but {actor} is not shaped as one: it has no {string.Join(", ", missing.Take(6))}"
                + $"{(missing.Count > 6 ? ", ..." : "")}. Its clips can only be kept by bone name, so none was added.";
        var clips = new List<(string Name, Animation Clip)>();
        foreach (var player in scene.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>())
            foreach (var library in player.GetAnimationLibraryList())
                clips.AddRange(Clips(player.GetAnimationLibrary(library)));
        if (clips.Count == 0) return $"{file} has no animations.";
        string stem = System.IO.Path.GetFileNameWithoutExtension(file);
        var target = Library(actor);
        var added = new List<string>();
        var notes = new List<string>();
        foreach (var (name, clip) in clips)
        {
            string named = clips.Count == 1 && !string.IsNullOrEmpty(asClip) ? asClip
                : name.StartsWith("mixamo", StringComparison.OrdinalIgnoreCase) ? stem : name;
            var made = HumanoidRetarget.Run(rig, clip, skeleton, ActorAnimations.Fps, travel, out var said);
            if (made is null)
            {
                notes.Add($"{name} was left out: {said}");
                continue;
            }
            if (loop is { } loops) made.LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            if (target.HasAnimation(named)) target.RemoveAnimation(named);
            target.AddAnimation(named, made);
            added.Add(named);
            notes.Add(said);
        }
        if (added.Count == 0) return $"None of the clips of {file} could be put on {actor}: {string.Join("; ", notes)}.";
        Save(target, ActorAnimations.LibraryPath(actor));
        return $"Added {string.Join(", ", added)} to your clips, moved from a humanoid's rig onto {actor}'s skeleton "
            + $"({string.Join("; ", notes.Distinct())}{(travel ? "" : "; kept in place")}). It plays only under the name of one "
            + "of the game's clips.";
    }

    /// <summary>A copy of one of the game's clips (the model's library, <see cref="ProjectPaths.Animations"/>), in the actor's library under the same name, to change.</summary>
    /// <param name="clip">The game's name of the clip; the model's library has it as <see cref="ProjectPaths.Safe"/> made it.</param>
    public static string CopyGameClip(string actor, string clip)
    {
        string gamePath = ProjectPaths.Animations(actor);
        var game = ResourceLoader.Exists(gamePath) ? ResourceLoader.Load<AnimationLibrary>(gamePath) : null;
        string inGodot = ProjectPaths.Safe(clip);
        if (game is null || !game.HasAnimation(inGodot)) return $"The project's model of {actor} has no game clip {clip}.";
        if ((int)game.GetMeta(ActorAnimations.FpsMeta, 30) != ActorAnimations.Fps)
            return $"The project's model of {actor} has the game's clips at 30 frames a second, read before the game's rate of "
                + $"{ActorAnimations.Fps} was known: a copy would play at half speed. Build the project again (its models are read "
                + "again), then copy the clip.";
        var library = Library(actor);
        bool had = library.HasAnimation(clip);
        var copy = (Animation)game.GetAnimation(inGodot).Duplicate(true);
        copy.SetMeta(ActorAnimations.FromGameMeta, clip);
        copy.SetMeta(ActorAnimations.FpsMeta, ActorAnimations.Fps);
        if (had) library.RemoveAnimation(clip);
        library.AddAnimation(clip, copy);
        Save(library, ActorAnimations.LibraryPath(actor));
        return $"{(had ? "Replaced" : "Copied")} {clip} into your clips as {ActorAnimations.Library}/{clip}. It holds the game's "
            + "curves, so a mod with it is for you, not to share.";
    }

    /// <summary>
    /// Adds the clips of a file Godot imported (a glTF, FBX or Blender scene, or an animation library) to the actor's.
    /// A humanoid's rig (Mixamo's names, or Godot's humanoid profile's, as a BoneMap gives them) is moved onto the
    /// character's skeleton bone by bone (<see cref="HumanoidRetarget"/>). Any other file's tracks are kept by their bone's
    /// name: the name Godot gives it here, or the game's (as Longshot's <c>mod skeleton</c> names them), made Godot's.
    /// </summary>
    /// <param name="asClip">For a humanoid's file of one clip: the game clip it is to play in place of (its name).</param>
    /// <param name="loop">For a humanoid's clips: loop them (as the game clip they replace does), or leave them as they are.</param>
    /// <param name="travel">For a humanoid's clips: keep the hips' movement across the ground, not only up and down.</param>
    public static string AddFromFile(Skeleton3D skeleton, string actor, string file, string? asClip = null, bool? loop = null,
        bool travel = false)
    {
        var resource = ResourceLoader.Load(file);
        var found = new List<(string Name, Animation Clip)>();
        switch (resource)
        {
            case Animation one: found.Add((System.IO.Path.GetFileNameWithoutExtension(file), one)); break;
            case AnimationLibrary library: found.AddRange(Clips(library)); break;
            case PackedScene scene:
                var root = scene.Instantiate();
                try
                {
                    // (a humanoid's rig: its clips are moved onto the character's skeleton by bone, not kept by name)
                    if (root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>()
                            .FirstOrDefault(rig => HumanoidClips.IsHumanoid(HumanoidRetarget.Bones(rig))) is { } rig)
                        return AddHumanoid(rig, root, skeleton, actor, file, asClip, loop, travel);
                    foreach (var player in root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>())
                        foreach (var name in player.GetAnimationLibraryList())
                            found.AddRange(Clips(player.GetAnimationLibrary(name)));
                }
                finally { root.Free(); }
                break;
            default:
                return $"{file} is not an animation, an animation library or a scene Godot imported.";
        }
        if (found.Count == 0) return $"{file} has no animations.";

        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < skeleton.GetBoneCount(); i++) byName[skeleton.GetBoneName(i)] = skeleton.GetBoneName(i);
        var target = Library(actor);
        var added = new List<string>();
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        int dropped = 0;
        foreach (var (name, source) in found)
        {
            var clip = (Animation)source.Duplicate(true);
            for (int t = clip.GetTrackCount() - 1; t >= 0; t--)
            {
                string bone = BoneOf(clip.TrackGetPath(t));
                if (BoneTracks.Contains(clip.TrackGetType(t))
                    && (byName.TryGetValue(bone, out var ours) || byName.TryGetValue(ProjectPaths.Safe(bone), out ours)))
                {
                    clip.TrackSetPath(t, new NodePath("Skeleton:" + ours));
                    continue;
                }
                if (BoneTracks.Contains(clip.TrackGetType(t)) && bone.Length > 0) unknown.Add(bone);
                clip.RemoveTrack(t);
                dropped++;
            }
            if (clip.GetTrackCount() == 0) continue;
            if (target.HasAnimation(name)) target.RemoveAnimation(name);
            target.AddAnimation(name, clip);
            added.Add(name);
        }
        if (added.Count == 0)
            return $"None of the clips of {file} moves a bone of this skeleton"
                + (unknown.Count > 0 ? $" (it moves {string.Join(", ", unknown.Take(6))})." : ".");
        Save(target, ActorAnimations.LibraryPath(actor));
        return $"Added {string.Join(", ", added)} to your clips."
            + (dropped > 0 ? $" {dropped} tracks were left out: only the bones' position, rotation and scale of this skeleton are kept"
                + (unknown.Count > 0 ? $" ({string.Join(", ", unknown.Take(6))}{(unknown.Count > 6 ? ", ..." : "")} are no bones of it)." : ".") : "");
    }

    /// <summary>
    /// Writes the model scene (the mesh on its skeleton, in Godot's bone names, with the game's clips) as a glTF for another
    /// program, such as Blender, to animate on. It is the game's model: it stays on this PC.
    /// </summary>
    public static string ExportForBlender(Node scene, string file)
    {
        // With the game's clips, which the scene does not hold.
        GameClips.Attach(scene.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault(),
            scene.SceneFilePath);
        var document = new GltfDocument();
        var state = new GltfState();
        var error = document.AppendFromScene(scene, state);
        if (error == Error.Ok) error = document.WriteToFilesystem(state, ProjectSettings.GlobalizePath(file));
        return error == Error.Ok
            ? $"Wrote {file}. Animate it, keep the bones' names and rest pose, and bring the clips back with \"Add clips from a file\". "
                + "It is made of your game's model: do not share it."
            : $"Godot could not write {file}: {error}.";
    }

    /// <summary>
    /// The bone a 3D track moves: <c>Skeleton3D:Spine</c>'s subname, or the node a path ends in. Godot imports a
    /// glTF's joints as a skeleton only when a skin binds them; joints without one (a file of the skeleton alone) come
    /// in as nodes, and their tracks name the node (<c>Root/Skl_Root/Spine</c>).
    /// </summary>
    static string BoneOf(NodePath path) => path.GetSubNameCount() > 0 ? path.GetConcatenatedSubNames()
        : path.GetNameCount() > 0 ? path.GetName(path.GetNameCount() - 1) : "";

    static IEnumerable<(string, Animation)> Clips(AnimationLibrary library) =>
        library.GetAnimationList().Select(name => (name.ToString(), library.GetAnimation(name)));

    static void Save(AnimationLibrary library, string path)
    {
        library.TakeOverPath(path);
        var error = ResourceSaver.Save(library, path);
        if (error != Error.Ok) throw new InvalidOperationException($"Godot could not save {path}: {error}.");
    }

    // ---------------------------------------------------------------- in an export

    /// <summary>
    /// The game's animation files of the project's clips, by their path in the mod, and each actor's files for its
    /// <c>changeActor</c> (<see cref="ActorChanges"/>). A clip that cannot be in the game is left out, with the reason as
    /// a warning.
    /// </summary>
    public static (List<(string Path, byte[] Data)> Files, List<ActorChange> Changes) Collect(DumpFolder dump, string projectDir,
        string builder, List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        var given = new List<(string Actor, IReadOnlyList<string> Files)>();
        var fromGame = new List<string>();
        foreach (string actor in ActorAnimations.Actors(projectDir))
        {
            string shown = $"{ActorAnimations.LibraryPath(actor)}";
            var library = ResourceLoader.Load<AnimationLibrary>(ActorAnimations.LibraryPath(actor));
            if (library is null || library.GetAnimationList().Count == 0) continue;
            if (builder.Length == 0)
            {
                warnings.Add($"{shown}: Longshot's builder with {ActorAnimations.Command} was not found, so these clips are left out. "
                    + "Set it in Editor > Editor Settings > Ocarina Forge.");
                continue;
            }
            var notes = new List<string>();
            var model = ModelLocator.Find(dump, actor, notes);
            if (model is null || model.Model.Skeleton.Count == 0)
            {
                warnings.Add($"{shown}: the dump has no model with a skeleton for {actor}, so its clips are left out.");
                continue;
            }
            new AnimationLocator(dump).Attach(actor, model, notes);
            var bones = model.Model.Skeleton;
            var godot = ActorAnimations.GodotBoneNames(bones.Select(bone => bone.Name));
            var toGame = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < bones.Count; i++) toGame[godot[i]] = bones[i].Name;
            var gameClips = model.Model.Clips.Select(clip => clip.Name).ToHashSet(StringComparer.Ordinal);

            var groups = new Dictionary<bool, List<(string Name, Animation Clip, HashSet<string> Bones)>> { [false] = [], [true] = [] };
            foreach (var name in library.GetAnimationList().Select(item => item.ToString()).Order(StringComparer.Ordinal))
            {
                var clip = Prepare(library.GetAnimation(name), toGame, out var moved, out var leftOut, out var off);
                string at = $"{shown}: {name}";
                if (!gameClips.Contains(name))
                {
                    warnings.Add($"{at} is left out: {actor} plays only the clips its animation state machine names, and none is "
                        + $"{name}. Name it as one of the game's (the Character tab lists them).");
                    continue;
                }
                if (off.Count > 0)
                    warnings.Add($"{at}: its tracks of {string.Join(", ", off.Take(6))}{(off.Count > 6 ? ", ..." : "")} are turned off "
                        + "(each track's checkbox in the Animation panel), so the game file leaves them out.");
                if (leftOut.Count > 0)
                    warnings.Add($"{at}: {string.Join("; ", leftOut)}. A game animation file holds the bones' position, rotation "
                        + "and scale only.");
                if (clip is null)
                {
                    warnings.Add($"{at} is left out: it moves no bone of {actor}'s skeleton.");
                    continue;
                }
                if (Mathf.CeilToInt(clip.Length * ActorAnimations.Fps) > ActorAnimations.MostFrames)
                {
                    warnings.Add($"{at} is left out: it is {clip.Length:0.##} s, and a game clip is at most "
                        + $"{ActorAnimations.MostFrames} frames ({ActorAnimations.MostFrames / (double)ActorAnimations.Fps:0.#} s).");
                    continue;
                }
                if (clip.LoopMode == Animation.LoopModeEnum.Pingpong)
                    warnings.Add($"{at} loops back and forth in Godot. The game has no such loop: it plays it from the start again.");
                if (library.GetAnimation(name).HasMeta(ActorAnimations.FromGameMeta)) fromGame.Add($"{actor}/{name}");
                if (library.GetAnimation(name).HasMeta(ActorAnimations.FromGameMeta)
                    && (int)library.GetAnimation(name).GetMeta(ActorAnimations.FpsMeta, 30) != ActorAnimations.Fps)
                    warnings.Add($"{at} was copied from the game's clips when Forge read them at 30 frames a second: it plays at "
                        + $"half speed in the game. Build the project again, then copy the game's clip again.");
                groups[clip.LoopMode != Animation.LoopModeEnum.None].Add((name, clip, moved));
            }

            var written = new List<string>();
            foreach (var (loop, clips) in groups)
            {
                if (clips.Count == 0) continue;
                string path = ActorAnimations.ModFile(actor, loop);
                if (Write(bones, clips, builder, loop, out var said) is not { } data)
                {
                    // (mod anim before MagicBeanDev/Longshot#4341 refuses a file past 64 KiB: a few seconds of a body's clips)
                    string hint = said.Contains("too large", StringComparison.Ordinal)
                        ? " Longshot's builders before MagicBeanDev/Longshot#4341 (merged 2026-12-20) write no animation file "
                            + "past 64 KiB: use a newer one (Editor > Editor Settings > Ocarina Forge), or make the clips shorter."
                        : "";
                    warnings.Add($"{shown}: Longshot's builder did not write {path}, so {string.Join(", ", clips.Select(c => c.Name))} "
                        + $"{(clips.Count == 1 ? "is" : "are")} left out. It said: {said}{hint}");
                    continue;
                }
                var problems = ActorAnimations.Check(data, clips.ToDictionary(c => c.Name,
                    c => (IReadOnlySet<string>)c.Bones, StringComparer.Ordinal));
                if (problems.Count > 0) warnings.Add($"{path}, read back: {string.Join("; ", problems)}.");
                files.Add((path, data));
                written.Add(path);
            }
            if (written.Count > 0) given.Add((actor, written));
        }
        if (given.Count > 0)
            warnings.Add($"Your clips for {string.Join(", ", given.Select(item => item.Actor))} play in place of the game's of their "
                + "names on every one of those actors, after the game's next start.");
        if (fromGame.Count > 0)
            warnings.Add($"{string.Join(", ", fromGame)} began as copies of the game's clips and hold the game's curves: do not "
                + "share this mod.");
        return (files, [.. given.Select(item => new ActorChange(item.Actor, Clips: item.Files))]);
    }

    /// <summary>
    /// A copy of the clip with only its bone tracks, each named by the game's bone. Null when none is left. What is left
    /// out is said in <paramref name="leftOut"/>, and the bones of tracks turned off in <paramref name="off"/>.
    /// </summary>
    static Animation? Prepare(Animation source, Dictionary<string, string> toGame, out HashSet<string> moved,
        out List<string> leftOut, out List<string> off)
    {
        var clip = (Animation)source.Duplicate(true);
        moved = new HashSet<string>(StringComparer.Ordinal);
        leftOut = [];
        var turnedOff = new SortedSet<string>(StringComparer.Ordinal);
        var kinds = new SortedSet<string>(StringComparer.Ordinal);
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        for (int t = clip.GetTrackCount() - 1; t >= 0; t--)
        {
            var type = clip.TrackGetType(t);
            string bone = clip.TrackGetPath(t).GetConcatenatedSubNames();
            // (Godot's glTF exporter leaves out a track turned off: said here, not found missing after)
            if (!clip.TrackIsEnabled(t))
            {
                turnedOff.Add(bone.Length > 0 ? bone : clip.TrackGetPath(t).ToString());
                clip.RemoveTrack(t);
                continue;
            }
            if (BoneTracks.Contains(type) && toGame.TryGetValue(bone, out var game))
            {
                clip.TrackSetPath(t, new NodePath("Skeleton:" + game));
                moved.Add(game);
                continue;
            }
            if (BoneTracks.Contains(type)) unknown.Add(bone.Length > 0 ? bone : clip.TrackGetPath(t).ToString());
            else kinds.Add(type.ToString());
            clip.RemoveTrack(t);
        }
        off = [.. turnedOff];
        if (kinds.Count > 0) leftOut.Add($"its {string.Join(", ", kinds)} tracks are left out");
        if (unknown.Count > 0) leftOut.Add($"its tracks of {string.Join(", ", unknown.Take(6))} are left out: no bones of the skeleton");
        return clip.GetTrackCount() == 0 ? null : clip;
    }

    static void Own(Node root, Node node)
    {
        foreach (var child in node.GetChildren())
        {
            child.Owner = root;
            Own(root, child);
        }
    }

    /// <summary>One file of clips: the skeleton in the game's bone names and rest pose, as Godot's glTF, then the builder's.</summary>
    static byte[]? Write(List<ImportedBone> bones, List<(string Name, Animation Clip, HashSet<string> Bones)> clips,
        string builder, bool loop, out string said)
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "forge-clips-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        var root = new Node3D { Name = ExportRoot };
        try
        {
            ProjectEmitter.AddSkeleton(root, bones, gameNames: true);
            var library = new AnimationLibrary();
            foreach (var (name, clip, _) in clips) library.AddAnimation(name, clip);
            var player = new AnimationPlayer { Name = "AnimationPlayer" };
            player.AddAnimationLibrary("", library);
            root.AddChild(player);
            // (in the editor Godot's glTF exporter leaves out every node the root does not own)
            Own(root, root);
            var document = new GltfDocument();
            var state = new GltfState();
            string file = System.IO.Path.Combine(folder, loop ? "loop.glb" : "clips.glb");
            var error = document.AppendFromScene(root, state);
            if (error == Error.Ok) error = document.WriteToFilesystem(state, file);
            if (error != Error.Ok)
            {
                said = $"Godot's glTF exporter failed: {error}.";
                return null;
            }
            return ActorAnimations.Write(builder, file, loop, out said);
        }
        finally
        {
            root.Free();
            try { System.IO.Directory.Delete(folder, true); }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
