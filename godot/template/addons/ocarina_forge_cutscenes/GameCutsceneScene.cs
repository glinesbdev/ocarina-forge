using System.Security.Cryptography;
using System.Text;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// One of the game's cutscenes as a scene, <c>res://game_cutscenes/&lt;name&gt;.tscn</c>, for Godot's Animation panel. Each
/// shot is a camera of its own whose curves are the game's keys as Bezier tracks. The performers play the clips of the game's
/// files. The folder is made from the dump and is not for git: what the author changes in the cameras is read from the
/// scene as it is saved and kept with the mod (<see cref="GameCutscenes.WriteChanges"/>).
/// </summary>
public static class GameCutsceneScene
{
    public const string Folder = "res://game_cutscenes/", Place = "Place", Cameras = "Cameras", Sees = "Camera", Library = "event";

    /// <summary>On the scene's root: what of it cannot be shown, and what all but its cameras was as it was made.</summary>
    const string NotesMeta = "ocarina_notes", RestMeta = "ocarina_rest";
    /// <summary>On a shot's node: its name in the game's file, the frame it starts at, and whether the shot was already on before.</summary>
    const string ShotMeta = "ocarina_shot", StartMeta = "ocarina_start", AgainMeta = "ocarina_again";
    /// <summary>On a performer: the file of its clips.</summary>
    const string ClipsMeta = "ocarina_clips";
    /// <summary>Changes with what a scene holds, so that older ones are made again.</summary>
    const string Version = "game-cutscene-1";

    static double Fps => GameCutscenes.Fps;

    public static bool Is(Node? root) => root is Node3D && NameOf(root.SceneFilePath).Length > 0;

    /// <summary>The game's name of the cutscene a scene file is of, or empty.</summary>
    public static string NameOf(string scene) => scene.StartsWith(Folder, StringComparison.Ordinal) && scene.EndsWith(".tscn", StringComparison.Ordinal) && !scene[Folder.Length..].Contains('/')
        ? scene[Folder.Length..^".tscn".Length] : "";

    public static string PathOf(string name) => $"{Folder}{name}.tscn";

    public static IEnumerable<Node3D> Performers(Node root) => root.GetNodeOrNull(Place) is not { } place ? []
        : place.GetChildren().OfType<Node3D>().Where(node => node.HasMeta(CutsceneScene.ActorMeta) && node.Owner is not null);

    public static IReadOnlyList<string> NotesOf(Node root) => root.GetMeta(NotesMeta, "").AsString() is { Length: > 0 } notes ? notes.Split('\n') : [];

    // ---- whether it is there as it should be ----

    static string Disk(string path) => ProjectSettings.GlobalizePath(path);
    static string MarkOf(string name) => Disk($"{Folder}{name}/made.txt");

    /// <summary>What a scene is made of: the game's files and what the author changed.</summary>
    static string Stamp(DumpFolder dump, string project, string name)
    {
        string kept = Path.Combine(ModOverlay.Path(project), GameCutscenes.Folder, name + ".json");
        string changes = File.Exists(kept) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(kept))) : "none";
        return SourceHash.Of(dump, [GameCutscenes.CameraPath(name), $"Event/EventFlow/{name}.bfevfl.zs"], Version) + " " + changes;
    }

    /// <summary>Whether the scene is there and has the changes that are kept: a project from git has those without the scene.</summary>
    public static bool Current(DumpFolder dump, string project, string name) => Godot.FileAccess.FileExists(PathOf(name)) && File.Exists(MarkOf(name))
        && File.ReadAllText(MarkOf(name)) == Stamp(dump, project, name);

    static void Mark(DumpFolder dump, string project, string name) => File.WriteAllText(MarkOf(name), Stamp(dump, project, name));

    // ---- making it ----

    /// <summary>Makes the scene, a step at a time as each can take long. Each step first gives the words for what it does.</summary>
    public static IEnumerator<string> Make(DumpFolder dump, string project, string name)
    {
        yield return $"Reading {name} from the game's files.";
        var game = GameCutscenes.Read(dump, name);
        var changes = GameCutscenes.ReadChanges(project, name);
        var notes = game.Notes.ToList();
        Directory.CreateDirectory(Disk(Folder + name));
        // The game's animations, camera and words: not for git.
        if (Disk(Folder + ".gitignore") is var ignore && !File.Exists(ignore)) File.WriteAllText(ignore, "*\n");
        var models = new Dictionary<string, string>(StringComparer.Ordinal);
        var actors = game.Cast.Select(part => part.Actor).Distinct(StringComparer.Ordinal).ToList();
        bool read = false;
        for (int i = 0; i < actors.Count; i++)
        {
            string scene = ProjectPaths.ModelScene(actors[i]);
            if (!Godot.FileAccess.FileExists(scene))
            {
                yield return $"Reading {actors[i]}'s model from the game's files ({i + 1} of {actors.Count}). Each is read once, and the editor waits meanwhile.";
                try { scene = ProjectEmitter.ImportActor(actors[i]); }
                catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException)
                {
                    GD.Print($"Cutscenes: {actors[i]} is not shown: {ex.Message}");
                    notes.Add($"{actors[i]} is not shown: no model of it can be read.");
                    continue;
                }
                read = true;
            }
            models[actors[i]] = scene;
        }
        var clips = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var playing = game.Cast.Where(part => part.ClipSet.Length > 0 && models.ContainsKey(part.Actor)).ToList();
        for (int i = 0; i < playing.Count; i++)
        {
            yield return $"Reading {playing[i].Node}'s animations for {name} ({i + 1} of {playing.Count}).";
            var library = ClipsOf(dump, playing[i], game.Frames);
            var saved = ResourceSaver.Save(library, ClipPath(name, playing[i]), ResourceSaver.SaverFlags.Compress);
            if (saved != Error.Ok) throw new InvalidOperationException($"{ClipPath(name, playing[i])} could not be written: {saved}.");
            clips[playing[i].Node] = [.. library.GetAnimationList().Select(clip => clip.ToString())];
            int lost = playing[i].Plays.Count(play => !clips[playing[i].Node].Contains(ProjectPaths.Safe(play.Clip)));
            if (lost > 0) notes.Add($"{playing[i].Node}: {lost} of {playing[i].Plays.Count} animations are not in the cutscene's file, so they are not shown.");
        }
        yield return $"Putting {name} together.";
        Build(game, changes, models, clips, notes, new GameLines(dump));
        Mark(dump, project, name);
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        if (read) files.Scan(); else files.UpdateFile(PathOf(name));
    }

    static string ClipPath(string name, GamePerformer part) => $"{Folder}{name}/{part.Node}.res";

    /// <summary>The clips a performer plays, on its model's bones.</summary>
    static AnimationLibrary ClipsOf(DumpFolder dump, GamePerformer part, double frames)
    {
        if (ModelLocator.Find(dump, part.Actor, []) is not { } found) return new AnimationLibrary();
        var wanted = part.Plays.Select(play => play.Clip).ToHashSet(StringComparer.Ordinal);
        var model = found.Model;
        model.Clips = [.. FskaReader.ReadFile(dump.Read(GameCutscenes.ClipFile(part.ClipSet))).Where(clip => wanted.Contains(clip.Name)).Select(clip => clip.CopyForRig())];
        SkinBinder.Apply(model);
        model.Settle();
        var bones = ActorAnimations.GodotBoneNames(model.Skeleton.Select(bone => bone.Name));
        var library = ProjectEmitter.Library(model.Clips, [.. model.Skeleton.Select((bone, i) => (bone.Name, bones[i]))]);
        // The last pose of each stays until the next one begins.
        for (int i = 0; i < part.Plays.Count; i++)
            if (ProjectPaths.Safe(part.Plays[i].Clip) is var clip && library.HasAnimation(clip))
                library.GetAnimation(clip).Length = Math.Max(library.GetAnimation(clip).Length, (float)(((i + 1 < part.Plays.Count ? part.Plays[i + 1].Start : frames) - part.Plays[i].Start) / Fps + 0.05));
        return library;
    }

    static void Build(GameCutscene game, Dictionary<(string, CameraChannel), GameChannelChange> changes, Dictionary<string, string> models, Dictionary<string, HashSet<string>> clips,
        List<string> notes, GameLines words)
    {
        var root = new Node3D { Name = game.Name };
        try
        {
            var place = Under(root, new Node3D { Name = Place, Position = new Vector3((float)game.Place[0], (float)game.Place[1], (float)game.Place[2]) });
            var cameras = Under(place, new Node3D { Name = Cameras });
            var events = Under(root, new Node { Name = CutsceneScene.Events });
            events.SetScript(ResourceLoader.Load<Script>(CutsceneScene.EventsScript));
            var player = Under(root, new AnimationPlayer { Name = CutsceneScene.Timeline });
            var animation = new Animation { Length = (float)Math.Max(1 / Fps, game.Frames / Fps), Step = (float)(1 / Fps) };
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cut in game.Cuts)
            {
                int times = seen[cut.Shot] = seen.GetValueOrDefault(cut.Shot) + 1;
                Shot(root, cameras, animation, game.Shots.First(shot => shot.Name == cut.Shot), cut.Start, times, channel => changes.GetValueOrDefault((cut.Shot, channel)));
                animation.AddMarker(times == 1 ? cut.Shot : $"{cut.Shot} ({times})", cut.Start / Fps);
            }
            foreach (var part in game.Cast.Where(part => models.ContainsKey(part.Actor))) Perform(root, place, animation, part, models[part.Actor], clips.GetValueOrDefault(part.Node), game);
            foreach (var line in game.Lines)
            {
                // (more than a third are a breath or a shout, with no words)
                if (words.Plain(line.Message) is { } said && string.IsNullOrWhiteSpace(said)) continue;
                string who = line.Speaker.Length == 0 ? "" : words.Plain($"ActorMsg/Npc:{line.Speaker}_Name") ?? line.Speaker;
                Call(animation, line.Start, "say", [who, words.Plain(line.Message)?.Replace('\n', ' ') ?? line.Message, Math.Round(line.Duration / Fps, 3), true]);
            }
            foreach (var fade in game.Fades) Call(animation, fade.Start, fade.In ? "fade_in" : "fade_out", [fade.White, 1]);
            var library = new AnimationLibrary();
            library.AddAnimation(CutsceneScene.Animation, animation);
            player.AddAnimationLibrary("", library);
            root.SetMeta(NotesMeta, string.Join('\n', notes));
            root.SetMeta(RestMeta, Rest(root, animation));
            var packed = new PackedScene();
            var done = packed.Pack(root);
            if (done == Error.Ok) done = ResourceSaver.Save(packed, PathOf(game.Name));
            if (done != Error.Ok) throw new InvalidOperationException($"{PathOf(game.Name)} could not be written: {done}.");
        }
        finally { root.Free(); }

        static void Call(Animation animation, double frame, string method, IEnumerable<Variant> values)
        {
            double at = frame / Fps;
            int track = CutsceneScene.MethodTrack(animation, at) ?? animation.AddTrack(Animation.TrackType.Method);
            animation.TrackSetPath(track, CutsceneScene.Events);
            animation.TrackInsertKey(track, at, CutsceneMethods.Key(method, values));
        }
    }

    static T Under<T>(Node over, T node) where T : Node
    {
        over.AddChild(node);
        node.Owner = over.Owner ?? over;
        return node;
    }

    /// <summary>
    /// A shot is a camera with the game's keys. One that aims is a live node (<c>cutscene_live.gd</c>) that looks at a
    /// marker, with the camera on it, whose lean is its own turn about where it looks.
    /// </summary>
    static void Shot(Node3D root, Node3D cameras, Animation animation, CameraShot shot, double start, int times, Func<CameraChannel, GameChannelChange?> change)
    {
        float At(CameraChannel channel) => (float)shot.At(channel, 0);
        string stem = ProjectPaths.Safe(shot.Name) + (times == 1 ? "" : "_" + times);
        var camera = new Camera3D { Near = Math.Clamp(At(CameraChannel.Near), 0.01f, 1), Far = Math.Clamp(At(CameraChannel.Far), 100, 8000), Fov = Math.Clamp(Mathf.RadToDeg(At(CameraChannel.Angle)), 1, 179) };
        Node3D node = shot.Aims ? new Node3D() : camera;
        node.Name = stem;
        node.Position = new Vector3(At(CameraChannel.X), At(CameraChannel.Y), At(CameraChannel.Z));
        Under(cameras, node);
        var look = new Vector3(At(CameraChannel.LookX), At(CameraChannel.LookY), At(CameraChannel.LookZ));
        if (shot.Aims)
        {
            Under(cameras, new Marker3D { Name = stem + "_Aim", Position = look });
            node.SetScript(ResourceLoader.Load<Script>(CutsceneScene.LiveScript));
            node.Set("look", new NodePath($"../{stem}_Aim"));
            camera.Name = Sees;
            camera.Rotation = new Vector3(0, 0, At(CameraChannel.Lean));
            Under(node, camera);
        }
        else node.Rotation = look;
        node.SetMeta(ShotMeta, shot.Name);
        node.SetMeta(StartMeta, start);
        if (times > 1) node.SetMeta(AgainMeta, true);
        foreach (var channel in GameCutscenes.Shown(shot.Aims))
        {
            int track = animation.AddTrack(Animation.TrackType.Bezier);
            animation.TrackSetPath(track, TrackPath(root, node, shot.Aims, channel));
            Fill(animation, track, GameCutscenes.Beziers(GameCutscenes.Apply(GameCutscenes.Knots(shot.Of(channel)), change(channel))), start, Unit(channel));
        }
        int sees = animation.AddTrack(Animation.TrackType.Value);
        animation.TrackSetPath(sees, root.GetPathTo(camera) + ":current");
        animation.ValueTrackSetUpdateMode(sees, Animation.UpdateMode.Discrete);
        animation.TrackInsertKey(sees, start / Fps, true);
    }

    /// <summary>What a channel's value is times in Godot: its cameras have degrees.</summary>
    static double Unit(CameraChannel channel) => channel == CameraChannel.Angle ? 180 / Math.PI : 1;

    static NodePath TrackPath(Node root, Node3D shot, bool aims, CameraChannel channel)
    {
        string own = root.GetPathTo(shot);
        return channel switch
        {
            CameraChannel.X => own + ":position:x", CameraChannel.Y => own + ":position:y", CameraChannel.Z => own + ":position:z",
            CameraChannel.LookX => own + (aims ? "_Aim:position:x" : ":rotation:x"), CameraChannel.LookY => own + (aims ? "_Aim:position:y" : ":rotation:y"),
            CameraChannel.LookZ => own + (aims ? "_Aim:position:z" : ":rotation:z"), CameraChannel.Angle => own + (aims ? $"/{Sees}:fov" : ":fov"),
            _ => own + $"/{Sees}:rotation:z",
        };
    }

    static void Fill(Animation animation, int track, IReadOnlyList<GameBezier> keys, double start, double unit)
    {
        foreach (var (time, value) in InGodot(keys, start, unit)) animation.TrackInsertKey(track, time, value);
    }

    /// <summary>The keys as a Bezier track takes them: the time, and the value with both handles, from it, in seconds.</summary>
    static IEnumerable<(double Time, Variant Value)> InGodot(IReadOnlyList<GameBezier> keys, double start, double unit) => keys.Select(key => ((start + key.Frame) / Fps,
        (Variant)new Godot.Collections.Array { (float)(key.Value * unit), (float)(key.InFrame / Fps), (float)(key.InValue * unit), (float)(key.OutFrame / Fps), (float)(key.OutValue * unit) }));

    static void Perform(Node3D root, Node3D place, Animation animation, GamePerformer part, string model, HashSet<string>? clips, GameCutscene game)
    {
        if (ResourceLoader.Load<PackedScene>(model) is not { } scene) return;
        var node = scene.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
        node.Name = part.Node;
        node.Transform = ProjectEmitter.ToTransform(part.Matrix());
        node.SetMeta(CutsceneScene.ActorMeta, part.Actor);
        Under(place, node);
        if (part.Plays.Count == 0 && part.Away.Count == 0) return;
        // Someone is there while a clip of theirs runs.
        int seen = animation.AddTrack(Animation.TrackType.Value);
        animation.TrackSetPath(seen, root.GetPathTo(node) + ":visible");
        animation.ValueTrackSetUpdateMode(seen, Animation.UpdateMode.Discrete);
        animation.TrackInsertKey(seen, 0, part.Plays.Count == 0 || part.Plays[0].Start <= 0);
        if (clips is not null && CutsceneStage.PlayerOf(node) is { } player)
        {
            node.SetMeta(ClipsMeta, ClipPath(game.Name, part));
            int track = animation.AddTrack(Animation.TrackType.Animation);
            animation.TrackSetPath(track, root.GetPathTo(player));
            foreach (var play in part.Plays.Where(play => clips.Contains(ProjectPaths.Safe(play.Clip))))
                animation.TrackInsertKey(track, play.Start / Fps, $"{Library}/{ProjectPaths.Safe(play.Clip)}");
        }
        for (int i = 0; i < part.Plays.Count; i++)
        {
            double end = part.Plays[i].Start + part.Plays[i].Duration;
            animation.TrackInsertKey(seen, part.Plays[i].Start / Fps, true);
            if (end < game.Frames - 1 && (i + 1 == part.Plays.Count || part.Plays[i + 1].Start > end + 1)) animation.TrackInsertKey(seen, end / Fps, false);
        }
        foreach (double away in part.Away) animation.TrackInsertKey(seen, away / Fps, false);
    }

    // ---- what it has while the editor shows it ----

    /// <summary>Puts the cutscene's clips on its performers, without their being part of the scene. The players that have them.</summary>
    public static List<AnimationPlayer> Dress(Node root)
    {
        var players = new List<AnimationPlayer>();
        foreach (var node in Performers(root))
        {
            if (node.GetMeta(ClipsMeta, "").AsString() is not { Length: > 0 } path || CutsceneStage.PlayerOf(node) is not { } player) continue;
            if (!player.HasAnimationLibrary(Library) && ResourceLoader.Exists(path) && ResourceLoader.Load<AnimationLibrary>(path) is { } clips) player.AddAnimationLibrary(Library, clips);
            players.Add(player);
        }
        return players;
    }

    /// <summary>The map's own copies of who is in the cutscene are not drawn: the game has them play it.</summary>
    public static void Hide(Node root, Node3D map)
    {
        var cast = Performers(root).Select(node => node.GetMeta(CutsceneScene.ActorMeta).AsString()).ToHashSet(StringComparer.Ordinal);
        foreach (var node in map.FindChildren("*", "Node3D", true, false).OfType<Node3D>())
            if (node.Visible && node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal) && node.SceneFilePath.GetFile().GetBaseName() is var actor
                // (some have a model of their own for a cutscene, in the place of the one there)
                && (cast.Contains(actor) || Performers(root).Any(part => part.GetMeta(CutsceneScene.ActorMeta).AsString() == actor + "_demo" && part.GlobalPosition.DistanceTo(node.GlobalPosition) < 6)))
                node.Visible = false;
    }

    // ---- its shots ----

    /// <summary>A shot of the open scene.</summary>
    /// <param name="Again">The game shows a shot a second time: what counts is changed where it is first.</param>
    public sealed record ShotNode(Node3D Node, Camera3D Camera, string Name, double Start, bool Again)
    {
        public bool Aims => Node != Camera;
    }

    public static List<ShotNode> Shots(Node root) => root.GetNodeOrNull($"{Place}/{Cameras}") is not { } cameras ? []
        : [.. cameras.GetChildren().OfType<Node3D>().Where(node => node.HasMeta(ShotMeta)).Select(node => (Node: node, Camera: node as Camera3D ?? node.GetNodeOrNull<Camera3D>(Sees)))
            .Where(item => item.Camera is not null).Select(item => new ShotNode(item.Node, item.Camera!, item.Node.GetMeta(ShotMeta).AsString(), item.Node.GetMeta(StartMeta, 0).AsDouble(), item.Node.HasMeta(AgainMeta)))
            .OrderBy(shot => shot.Start)];

    /// <summary>The shot that is seen at a time.</summary>
    public static ShotNode? ShotAt(Node root, Animation animation, double time) => CutsceneScene.CameraAt(root, animation, time) is { } camera
        ? Shots(root).FirstOrDefault(shot => shot.Camera == camera) : null;

    /// <summary>The channel's one enabled Bezier track, or -1.</summary>
    static int TrackOf(Node root, Animation animation, ShotNode shot, CameraChannel channel) =>
        animation.FindTrack(TrackPath(root, shot.Node, shot.Aims, channel), Animation.TrackType.Bezier) is var track && track >= 0 && animation.TrackIsEnabled(track) ? track : -1;

    static List<GameBezier> KeysOf(Animation animation, int track, double start, double unit) => [.. Enumerable.Range(0, animation.TrackGetKeyCount(track)).Select(key =>
    {
        Vector2 into = animation.BezierTrackGetKeyInHandle(track, key), from = animation.BezierTrackGetKeyOutHandle(track, key);
        return new GameBezier(Math.Round(animation.TrackGetKeyTime(track, key) * Fps - start, 4), animation.BezierTrackGetKeyValue(track, key) / unit, into.X * Fps, into.Y / unit, from.X * Fps, from.Y / unit);
    })];

    // ---- reading what the author changed ----

    public sealed record Changes(Dictionary<(string Shot, CameraChannel Channel), GameChannelChange> Found, List<string> Notes);

    /// <summary>What of the cameras is other than the game's.</summary>
    /// <param name="play">Shows the scene at a time, or null when it is not the one the editor has open.</param>
    /// <param name="kept">What was changed before, which stays for a shot that cannot be read without playing it.</param>
    public static Changes Read(Node root, GameCutscene game, IReadOnlyDictionary<(string Shot, CameraChannel Channel), GameChannelChange> kept, Action<double>? play)
    {
        var found = new Dictionary<(string, CameraChannel), GameChannelChange>();
        var notes = new List<string>();
        if (CutsceneScene.AnimationOf(root) is not { } animation) throw new InvalidOperationException($"The scene has no AnimationPlayer {CutsceneScene.Timeline} with an animation {CutsceneScene.Animation} any more. Close it without saving, or delete it: it is made again from the game's files.");
        var there = Shots(root);
        foreach (var shot in game.Shots.Where(shot => game.Cuts.Any(cut => cut.Shot == shot.Name)))
        {
            var nodes = there.Where(node => node.Name == shot.Name).ToList();
            if (nodes.FirstOrDefault(node => !node.Again) is not { } node || node.Aims != shot.Aims)
            {
                notes.Add($"The camera of the shot {shot.Name} is not there as it was made, so the mod leaves that shot as the game has it.");
                continue;
            }
            if (Plain(root, animation, node)) Compare(shot, node, channel => FromTrack(root, animation, node, channel, shot));
            else if (play is not null) Compare(shot, node, Sampled(root, node, shot, play));
            else
            {
                foreach (var (of, change) in kept.Where(item => item.Key.Shot == shot.Name)) found[of] = change;
                notes.Add($"{shot.Name} is moved by more than its own Bezier tracks. Open this scene and save it again to have its changes in the mod.");
            }
            foreach (var again in nodes.Where(other => other.Again))
                if (!Plain(root, animation, again) || GameCutscenes.Shown(shot.Aims).Any(channel => GameCutscenes.Diff(GameCutscenes.Apply(GameCutscenes.Knots(shot.Of(channel)), kept.GetValueOrDefault((shot.Name, channel))),
                    FromTrack(root, animation, again, channel, shot), CameraFile.Least(channel, shot.Aims)) is not null))
                    notes.Add($"The game shows {shot.Name} more than once, with one set of keys: change it where it is first, at {node.Start / Fps:0.0} s. The one at {again.Start / Fps:0.0} s follows once the scene is made again.");
        }
        if (root.GetMeta(RestMeta, "").AsString() is { Length: > 0 } was && was != Rest(root, animation))
            notes.Add("The mod gets the changes to the cameras. What else you changed here (who is where, what they play, the lines, when a shot begins) stays in this scene.");
        return new Changes(found, notes);

        void Compare(CameraShot shot, ShotNode node, Func<CameraChannel, List<GameKnot>> now)
        {
            foreach (var channel in GameCutscenes.Shown(shot.Aims))
                if (GameCutscenes.Diff(GameCutscenes.Knots(shot.Of(channel)), now(channel), CameraFile.Least(channel, shot.Aims)) is { } change) found[(shot.Name, channel)] = change;
        }
    }

    /// <summary>Whether a shot goes by its own Bezier tracks alone, so that its keys can be the game's keys.</summary>
    static bool Plain(Node root, Animation animation, ShotNode shot)
    {
        var aim = shot.Aims ? shot.Node.GetParent().GetNodeOrNull<Node3D>(shot.Node.Name + "_Aim") : null;
        if (shot.Aims && (aim is null || shot.Camera.Position.Length() > 1e-4 || !shot.Node.Get("follow").AsNodePath().IsEmpty || shot.Node.Get("look").AsNodePath() != new NodePath($"../{aim.Name}")
            || shot.Node.Get("look_weight").AsDouble() < 1)) return false;
        if (shot.Node.GetParent() is not Node3D { Name: var over } cameras || over != Cameras || !cameras.Transform.IsEqualApprox(Transform3D.Identity)) return false;
        var own = GameCutscenes.Shown(shot.Aims).Select(channel => TrackPath(root, shot.Node, shot.Aims, channel).ToString()).ToHashSet(StringComparer.Ordinal);
        var moves = new List<string> { root.GetPathTo(shot.Node), root.GetPathTo(shot.Camera), root.GetPathTo(cameras) };
        if (aim is not null) moves.Add(root.GetPathTo(aim));
        for (int track = 0; track < animation.GetTrackCount(); track++)
        {
            string path = animation.TrackGetPath(track);
            if (!animation.TrackIsEnabled(track) || animation.TrackGetKeyCount(track) == 0 || !moves.Contains(path.Split(':')[0]) || path.EndsWith(":current", StringComparison.Ordinal)) continue;
            if (animation.TrackGetType(track) != Animation.TrackType.Bezier || !own.Contains(path)) return false;
        }
        return true;
    }

    static List<GameKnot> FromTrack(Node root, Animation animation, ShotNode node, CameraChannel channel, CameraShot shot)
    {
        int track = TrackOf(root, animation, node, channel);
        if (track >= 0 && animation.TrackGetKeyCount(track) > 0)
            return GameCutscenes.Knots(KeysOf(animation, track, node.Start, Unit(channel)), shot.Frames, CameraFile.Least(channel, shot.Aims));
        // Without a track it is as its node is.
        var path = TrackPath(root, node.Node, node.Aims, channel);
        double value = root.GetNode(path.ToString().Split(':')[0]).GetIndexed(new NodePath(path.ToString()[(path.ToString().IndexOf(':') + 1)..])).AsDouble();
        return [new GameKnot(0, value / Unit(channel), 0, 0)];
    }

    /// <summary>Where a shot's camera is in each frame as Godot plays it, however it is moved, as the keys a camera of the game can have.</summary>
    static Func<CameraChannel, List<GameKnot>> Sampled(Node root, ShotNode node, CameraShot shot, Action<double> play)
    {
        int frames = Math.Max(1, shot.Frames);
        var values = new double[frames + 1][];
        var place = root.GetNode<Node3D>(Place);
        for (int frame = 0; frame <= frames; frame++)
        {
            play((node.Start + frame) / Fps);
            Settle(node.Camera);
            var aim = shot.Aims ? new Vector3((float)shot.At(CameraChannel.LookX, frame), (float)shot.At(CameraChannel.LookY, frame), (float)shot.At(CameraChannel.LookZ, frame)) : (Vector3?)null;
            values[frame] = ViewOf(place.GlobalTransform.AffineInverse() * node.Camera.GlobalTransform, node.Camera.Fov, aim, frame > 0 ? values[frame - 1] : [.. shot.Keys.Select(keys => (double)keys[0].Value)]);
        }
        return channel =>
        {
            int i = (int)channel;
            double least = CameraFile.Least(channel, shot.Aims);
            if (Enumerable.Range(0, frames + 1).All(frame => Math.Abs(values[frame][i] - shot.At(channel, frame)) < least)) return GameCutscenes.Knots(shot.Of(channel));
            return GameCutscenes.Fitted(at => (int)Math.Clamp(at, 0, frames) is var from && from == frames ? values[frames][i] : values[from][i] + (values[from + 1][i] - values[from][i]) * (at - from), frames, least, step: 1);
        };
    }

    /// <summary>What goes with or looks at something is put there once a frame, and not by a seek.</summary>
    public static void Settle(Node node)
    {
        var over = new List<Node>();
        for (Node? at = node; at is not null; at = at.GetParent()) if (CutsceneScene.IsLive(at)) over.Insert(0, at);
        foreach (var live in over) live.Call("settle");
    }

    /// <summary>A view as the values of a shot's channels, by <see cref="CameraChannel"/>.</summary>
    /// <param name="where">The camera, from the cutscene's place.</param>
    /// <param name="aim">The point a shot that aims looks at now: the new one is as far ahead.</param>
    /// <param name="near">The values it has now: of the angles that are the same turn, the ones nearest to these are taken.</param>
    static double[] ViewOf(Transform3D where, double fov, Vector3? aim, IReadOnlyList<double> near)
    {
        var values = near.ToArray();
        var basis = where.Basis.Orthonormalized();
        (values[(int)CameraChannel.X], values[(int)CameraChannel.Y], values[(int)CameraChannel.Z]) = (where.Origin.X, where.Origin.Y, where.Origin.Z);
        values[(int)CameraChannel.Angle] = fov * Math.PI / 180;
        if (aim is { } point)
        {
            var ahead = where.Origin - basis.Z * Math.Max(1, point.DistanceTo(where.Origin));
            (values[(int)CameraChannel.LookX], values[(int)CameraChannel.LookY], values[(int)CameraChannel.LookZ]) = (ahead.X, ahead.Y, ahead.Z);
            var up = Math.Abs(basis.Z.Y) > 0.999f ? Vector3.Forward : Vector3.Up;
            var leans = Basis.LookingAt(-basis.Z, up).Inverse() * basis;
            values[(int)CameraChannel.Lean] = Nearest(Math.Atan2(leans.X.Y, leans.X.X), near[(int)CameraChannel.Lean]);
        }
        else
        {
            var turn = basis.GetEuler();
            values[(int)CameraChannel.LookX] = turn.X;
            values[(int)CameraChannel.LookY] = Nearest(turn.Y, near[(int)CameraChannel.LookY]);
            values[(int)CameraChannel.LookZ] = Nearest(turn.Z, near[(int)CameraChannel.LookZ]);
        }
        return values;

        static double Nearest(double angle, double to) => angle + Math.Round((to - angle) / Math.Tau) * Math.Tau;
    }

    /// <summary>
    /// What all but the cameras' own keys is: the performers' places, and the keys of every track that is not a camera's. Only
    /// whether it changed matters.
    /// </summary>
    static string Rest(Node root, Animation animation)
    {
        var said = new StringBuilder();
        said.Append((float)animation.Length);
        string cameras = $"{Place}/{Cameras}/";
        foreach (var node in Performers(root))
        {
            // (by the axes: one turn has more than one set of angles, and a scene comes back with another than it was made with)
            said.Append('|').Append(node.Name);
            foreach (var part in new[] { node.Position * 100, node.Basis.X * 200, node.Basis.Y * 200, node.Basis.Z * 200 })
                said.Append(' ').Append((int)Math.Round(part.X)).Append(' ').Append((int)Math.Round(part.Y)).Append(' ').Append((int)Math.Round(part.Z));
        }
        for (int track = 0; track < animation.GetTrackCount(); track++)
        {
            string path = animation.TrackGetPath(track);
            if (path.StartsWith(cameras, StringComparison.Ordinal) && !path.EndsWith(":current", StringComparison.Ordinal)) continue;
            said.Append('|').Append(path).Append(animation.TrackIsEnabled(track));
            for (int key = 0; key < animation.TrackGetKeyCount(track); key++)
                said.Append(',').Append((int)Math.Round((float)animation.TrackGetKeyTime(track, key) * Fps)).Append('=').Append(animation.TrackGetKeyValue(track, key).ToString());
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(said.ToString())));
    }

    /// <summary>Reads a scene that was saved and keeps what it changes. What to say about it, and whether anything is other than before.</summary>
    public static (Changes Read, bool New) Keep(DumpFolder dump, string project, string name, Node root, Action<double>? play)
    {
        var read = Read(root, GameCutscenes.Read(dump, name), GameCutscenes.ReadChanges(project, name), play);
        bool changed = GameCutscenes.WriteChanges(project, name, read.Found);
        Directory.CreateDirectory(Disk(Folder + name));
        Mark(dump, project, name);
        return (read, changed);
    }

    // ---- keys the tab makes ----

    /// <summary>All the keys a track is to have.</summary>
    public sealed record TrackKeys(int Track, List<(double Time, Variant Value)> Keys);

    /// <summary>The camera of a shot is at a view at a time: one more key in each channel, with the curve smooth through it.</summary>
    /// <param name="view">The view, from the scene's root.</param>
    /// <param name="whole">The shot has no other key: it holds that view.</param>
    public static List<TrackKeys> KeyAt(Node3D root, Animation animation, ShotNode shot, CameraShot game, Transform3D view, double fov, double time, bool whole)
    {
        double frame = Math.Clamp(Math.Round(time * Fps - shot.Start, 3), 0, game.Frames);
        var place = root.GetNode<Node3D>(Place);
        var tracks = GameCutscenes.Shown(shot.Aims).ToDictionary(channel => channel, channel => FromTrack(root, animation, shot, channel, game));
        double Value(CameraChannel channel) => tracks.TryGetValue(channel, out var knots) ? CameraShot.At(GameCutscenes.Keys(knots), frame) : 0;
        var now = Enumerable.Range(0, 11).Select(i => Value((CameraChannel)i)).ToArray();
        var aim = shot.Aims ? new Vector3((float)now[(int)CameraChannel.LookX], (float)now[(int)CameraChannel.LookY], (float)now[(int)CameraChannel.LookZ]) : (Vector3?)null;
        var values = ViewOf(place.Transform.AffineInverse() * view, fov, aim, now);
        var made = new List<TrackKeys>();
        foreach (var (channel, knots) in tracks)
        {
            int track = TrackOf(root, animation, shot, channel);
            if (track < 0) throw new InvalidOperationException($"The track {TrackPath(root, shot.Node, shot.Aims, channel)} is gone or switched off, so the camera cannot be keyed.");
            double value = values[(int)channel];
            // (what holds still and does so at this value goes on as it was)
            if (knots.Count == 1 && Math.Abs(value - knots[0].Value) < CameraFile.Least(channel, shot.Aims)) continue;
            var keys = whole ? [new GameKnot(0, value, 0, 0)] : GameCutscenes.With(knots, frame, value);
            made.Add(new TrackKeys(track, [.. InGodot(GameCutscenes.Beziers(keys), shot.Start, Unit(channel))]));
        }
        return made;
    }

    /// <summary>The keys the game has for a shot.</summary>
    public static List<TrackKeys> Original(Node root, Animation animation, ShotNode shot, CameraShot game) => [.. GameCutscenes.Shown(shot.Aims)
        .Select(channel => (Channel: channel, Track: TrackOf(root, animation, shot, channel))).Where(item => item.Track >= 0)
        .Select(item => new TrackKeys(item.Track, [.. InGodot(GameCutscenes.Beziers(GameCutscenes.Knots(game.Of(item.Channel))), shot.Start, Unit(item.Channel))]))];
}
