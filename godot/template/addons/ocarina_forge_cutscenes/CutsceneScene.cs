using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// A cutscene's scene, <c>res://cutscenes/...tscn</c>, which Godot's Animation panel edits: a <c>Camera</c>, an <c>Events</c>
/// node whose method keys are what happens (<see cref="CutsceneMethods"/>), a <c>Timeline</c> (an AnimationPlayer with the
/// animation <c>Cutscene</c>), and the performers, each an instance of its model. Forge makes such scenes and reads them.
/// </summary>
public static class CutsceneScene
{
    public const string Folder = "res://" + Cutscenes.SceneFolder + "/", Camera = "Camera", Events = "Events", Timeline = "Timeline", Animation = "Cutscene", States = "state";
    public const string EventsScript = "res://addons/ocarina_forge_cutscenes/cutscene_events.gd";

    /// <summary>The node that goes with or looks at someone, wherever they are in the game.</summary>
    public const string LiveScript = "res://addons/ocarina_forge_cutscenes/cutscene_live.gd";

    /// <summary>On a performer: the game's name of the actor, the name its placement has, whether the game makes it for the cutscene, and where the map has it.</summary>
    public const string ActorMeta = "ocarina_actor", InstanceMeta = "ocarina_instance", MadeMeta = "ocarina_made", PlacedMeta = "ocarina_placed", HashMeta = "ocarina_of";

    /// <summary>What x is to the right of someone who faces +z: this is so in Godot, whose places and models are the game's own.</summary>
    public const double RightIs = -1;

    /// <summary>How far ahead of the camera the point it looks at is, in metres.</summary>
    const float LookAhead = 5;
    /// <summary>Two keys closer than this are a jump: there is nothing between them to see.</summary>
    const double Jump = 0.05;
    const double Rate = 1.0 / 30, Cut = 0.005;
    /// <summary>How long before a cut the view before it is keyed again.</summary>
    public const double CutGap = 0.001;

    public static bool Is(Node? root) => root is Node3D && root.SceneFilePath.StartsWith(Folder, StringComparison.Ordinal);

    public static AnimationPlayer? PlayerOf(Node root) => root.GetNodeOrNull<AnimationPlayer>(Timeline);
    public static Animation? AnimationOf(Node root) => PlayerOf(root) is { } player && player.HasAnimation(Animation) ? player.GetAnimation(Animation) : null;

    public static IEnumerable<Node3D> Performers(Node root) => root.GetChildren().OfType<Node3D>().Where(node => node.HasMeta(ActorMeta) && node.Owner is not null);

    public static bool IsLive(Node node) => node is Node3D && node.GetScript().As<Script>()?.ResourcePath == LiveScript;

    // ---- making one ----

    /// <summary>A file in the folder that is not there yet, for a cutscene of this name.</summary>
    public static string FreePath(string name)
    {
        string stem = ProjectPaths.Safe(name);
        for (int n = 1; ; n++)
        {
            string path = $"{Folder}{stem}{(n == 1 ? "" : "_" + n)}.tscn";
            if (!Godot.FileAccess.FileExists(path)) return path;
        }
    }

    /// <summary>Writes the scene of a cutscene: empty, or with the shots and lines of one made before Forge used the Animation panel.</summary>
    public static CutTimeline Make(Cutscene scene, string path)
    {
        double seconds = scene.Shots.Any(shot => shot.From is not null) ? Math.Max(Cutscenes.ShortestShot, scene.Seconds) : 5;
        var root = new Node3D { Name = ProjectPaths.Safe(scene.Name) };
        try
        {
            root.AddChild(new Camera3D { Name = Camera, Current = true, Fov = 50, Far = 4000 });
            var events = new Node { Name = Events };
            events.SetScript(ResourceLoader.Load<Script>(EventsScript));
            root.AddChild(events);
            var player = new AnimationPlayer { Name = Timeline };
            root.AddChild(player);
            var animation = new Animation { Length = (float)seconds, Step = 1f / 30 };
            Shots(scene, animation, root.GetNode<Camera3D>(Camera));
            var library = new AnimationLibrary();
            library.AddAnimation(Animation, animation);
            player.AddAnimationLibrary("", library);
            foreach (var child in root.GetChildren()) child.Owner = root;
            var packed = new PackedScene();
            var done = packed.Pack(root);
            DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(Folder));
            if (done == Error.Ok) done = ResourceSaver.Save(packed, path);
            if (done != Error.Ok) throw new InvalidOperationException($"{path} could not be written: {done}.");
        }
        finally { root.Free(); }
        return new CutTimeline(path, seconds, [], [], [], [], scene.Shots.FirstOrDefault()?.Blend ?? 0);
    }

    static void Shots(Cutscene scene, Animation animation, Camera3D camera)
    {
        double begins = 0;
        bool first = true;
        foreach (var shot in scene.Shots)
        {
            if (shot.From is { } from)
            {
                // Godot's own easing of a key: 2 starts softly, 0.5 stops softly, -2 does both.
                float ease = shot.To is null ? 1 : shot.Ease switch { "even" => 1, "in" => 2, "out" => 0.5f, _ => -2 };
                bool glides = !first && shot.Blend > 0;
                if (!first && !glides) KeyCamera(animation, camera, begins - CutGap, Cutscenes.ViewAt(scene, begins - CutGap)!);
                if (glides) KeyCamera(animation, camera, begins, Cutscenes.ViewAt(scene, begins)!, -2);
                KeyCamera(animation, camera, begins + (glides ? shot.Blend : 0), glides ? Cutscenes.ViewAt(scene, begins + shot.Blend)! : from, ease);
                if (shot.To is { } to) KeyCamera(animation, camera, begins + shot.Seconds - (shot == scene.Shots[^1] ? 0 : 2 * CutGap), to);
                if (first) { camera.Transform = Transform(from); camera.Fov = (float)from.Fov; }
                first = false;
            }
            foreach (var line in shot.AllLines)
            {
                double at = begins + line.Start;
                animation.TrackInsertKey(MethodTrack(animation, at) ?? AddMethodTrack(animation), at, CutsceneMethods.Key("say", [line.Speaker, line.Text, line.Seconds, line.Meanwhile]));
            }
            begins += shot.Seconds;
        }
    }

    static void KeyCamera(Animation animation, Camera3D camera, double at, CutView view, float ease = 1)
    {
        var where = Transform(view);
        foreach (var (type, path, value) in CameraKeys(camera.Name, where, (float)view.Fov))
        {
            int track = animation.FindTrack(path, type);
            if (track < 0) { track = animation.AddTrack(type); animation.TrackSetPath(track, path); }
            animation.TrackInsertKey(track, at, value, ease);
        }
    }

    /// <summary>The keys that put a camera somewhere: the tracks Godot itself makes for a camera's place, turn and angle.</summary>
    public static (Animation.TrackType Type, NodePath Path, Variant Value)[] CameraKeys(string camera, Transform3D where, float fov) =>
    [
        (Godot.Animation.TrackType.Position3D, camera, where.Origin), (Godot.Animation.TrackType.Rotation3D, camera, where.Basis.GetRotationQuaternion()),
        (Godot.Animation.TrackType.Value, camera + ":fov", fov),
    ];

    /// <summary>A method track of the Events node with no key at this time (a track holds one key at a time), or null.</summary>
    public static int? MethodTrack(Animation animation, double time)
    {
        for (int track = 0; track < animation.GetTrackCount(); track++)
            if (animation.TrackGetType(track) == Godot.Animation.TrackType.Method && animation.TrackGetPath(track) == Events
                && animation.TrackFindKey(track, time, Godot.Animation.FindMode.Approx) < 0) return track;
        return null;
    }

    static int AddMethodTrack(Animation animation)
    {
        int track = animation.AddTrack(Godot.Animation.TrackType.Method);
        animation.TrackSetPath(track, Events);
        return track;
    }

    // ---- views ----

    public static Transform3D Transform(CutView view)
    {
        var at = Vector(view.At);
        var ahead = Vector(view.Look) - at;
        if (ahead.LengthSquared() < 1e-6f) return new Transform3D(Basis.Identity, at);
        return new Transform3D(Level(ahead) * new Basis(Vector3.Back, -Mathf.DegToRad((float)view.Roll)), at);
    }

    static Basis Level(Vector3 ahead) => Basis.LookingAt(ahead, Math.Abs(ahead.Normalized().Y) > 0.999f ? Vector3.Forward : Vector3.Up);

    public static CutView View(Transform3D where, double fov)
    {
        var basis = where.Basis.Orthonormalized();
        var look = where.Origin - basis.Z * LookAhead;
        var leans = Level(-basis.Z).Inverse() * basis;
        return new CutView(Point(where.Origin), Point(look), Math.Round(Math.Clamp(fov, Cutscenes.LeastFov, Cutscenes.MostFov), 3),
            Math.Round(-Mathf.RadToDeg(Mathf.Atan2(leans.X.Y, leans.X.X)), 3) + 0.0);
    }

    public static CutPoint Point(Vector3 value) => new(Math.Round(value.X, 3) + 0.0, Math.Round(value.Y, 3) + 0.0, Math.Round(value.Z, 3) + 0.0);
    static Vector3 Vector(CutPoint point) => new((float)point.X, (float)point.Y, (float)point.Z);

    /// <summary>
    /// The camera the cutscene sees from at a time: of several, the one whose <c>current</c> was switched on last, which is
    /// how Godot's own animations cut from one camera to another; else <c>Camera</c>, or the first there is.
    /// </summary>
    public static Camera3D? CameraAt(Node root, Animation animation, double time)
    {
        Camera3D? found = null;
        double since = -1;
        for (int track = 0; track < animation.GetTrackCount(); track++)
        {
            if (animation.TrackGetType(track) != Godot.Animation.TrackType.Value || !animation.TrackIsEnabled(track)) continue;
            string path = animation.TrackGetPath(track);
            if (!path.EndsWith(":current", StringComparison.Ordinal) || root.GetNodeOrNull(path[..^8]) is not Camera3D camera) continue;
            for (int key = 0; key < animation.TrackGetKeyCount(track); key++)
                if (animation.TrackGetKeyTime(track, key) is var at && at <= time + 1e-6 && at > since && animation.TrackGetKeyValue(track, key).AsBool())
                    (found, since) = (camera, at);
        }
        return found ?? root.GetNodeOrNull<Camera3D>(Camera) ?? root.FindChildren("*", "Camera3D", true, false).OfType<Camera3D>().FirstOrDefault();
    }

    // ---- reading one ----

    /// <summary>What a saved scene is as a cutscene. What cannot be in the game is in its notes.</summary>
    /// <param name="near">A node of the editor to read it beside: a scene is read as Godot plays it, which takes a tree.</param>
    /// <param name="states">The animations an actor has, by the game's names, or none when they are not known.</param>
    /// <param name="around">It plays around Link (<see cref="CutTimeline.Around"/>).</param>
    public static CutTimeline Read(string path, Node near, Func<string, IReadOnlyList<AnimationState>> states, double blend, bool around = false)
    {
        // (with stand-ins for the models: only where they are matters, and reading them takes long)
        using var packed = ModelStubLoader.Load(path) ?? throw new InvalidOperationException($"{path} could not be read.");
        var root = packed.Instantiate();
        // (a world of its own, or its camera would be the editor's)
        var stage = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
        stage.AddChild(root);
        near.AddChild(stage);
        try { return new Reader(path, root, states).Read(blend, around); }
        finally
        {
            near.RemoveChild(stage);
            stage.Free();
        }
    }

    sealed class Reader(string path, Node root, Func<string, IReadOnlyList<AnimationState>> states)
    {
        readonly List<string> _notes = [];
        readonly List<CutCue> _cues = [];
        readonly List<CutLine> _lines = [];
        readonly Dictionary<string, SortedSet<double>> _moves = new(StringComparer.Ordinal);
        readonly HashSet<string> _jumps = new(StringComparer.Ordinal);
        readonly Dictionary<string, CutFrame> _frames = new(StringComparer.Ordinal);
        readonly Dictionary<(string, string), double> _heights = [];
        readonly HashSet<Node> _asked = [];
        readonly Dictionary<string, int> _times = new(StringComparer.Ordinal);

        sealed record Pose(double Time, Vector3 At, double Turn);

        public CutTimeline Read(double blend, bool around)
        {
            if (PlayerOf(root) is not { } player || AnimationOf(root) is not { } source)
                throw new InvalidOperationException($"{path} has no AnimationPlayer {Timeline} with an animation {Animation}: that is what Forge reads.");
            var performers = Performers(root).ToDictionary(node => node.Name.ToString(), StringComparer.Ordinal);
            var animation = (Animation)source.Duplicate(true);
            var stops = new SortedSet<double> { 0, source.Length };
            for (int track = animation.GetTrackCount() - 1; track >= 0; track--)
            {
                if (!Track(animation, track, performers)) animation.RemoveTrack(track);
                else for (int key = 0; key < animation.TrackGetKeyCount(track); key++) stops.Add(animation.TrackGetKeyTime(track, key));
            }
            var library = new AnimationLibrary();
            library.AddAnimation(Animation, animation);
            foreach (var name in player.GetAnimationLibraryList()) player.RemoveAnimationLibrary(name);
            player.AddAnimationLibrary("", library);
            player.AssignedAnimation = Animation;

            // Every frame of it in order, and just before each key too: a jump there is a cut.
            double end = source.Length;
            var times = new SortedDictionary<double, bool>();
            for (int frame = 0; frame * Rate < end; frame++) times[Math.Round(frame * Rate, 6)] = false;
            double last = -1;
            foreach (double stop in stops.Where(stop => stop >= 0 && stop <= end))
            {
                // (two keys next to each other are how a cut of one camera is keyed: nothing between them is seen)
                if (stop - last <= Cut) foreach (double between in times.Keys.Where(time => time > last && time < stop).ToList()) times.Remove(between);
                else if (stop > 0.0005) times.TryAdd(stop - 0.0005, false);
                times[stop] = true;
                last = stop;
            }
            var camera = new List<CutKey>();
            var poses = performers.Keys.ToDictionary(name => name, _ => new List<Pose>(), StringComparer.Ordinal);
            (double Time, CutView View, string In)? before = null;
            foreach (var (time, stop) in times)
            {
                player.Seek(time, update: true);
                if (CameraAt(root, animation, time) is { } sees)
                {
                    var (within, frame) = Inside(sees, time);
                    var view = View(within, sees.Fov);
                    // Nothing moves a quarter of a metre in so short a time: it is somewhere else.
                    if (before is { } was && (was.In != frame || time - was.Time <= Cut + 1e-6 && (Far(was.View.At, view.At) > 0.25 || Far(was.View.Look, view.Look) > 0.5)))
                    {
                        if (camera[^1].Time < was.Time) camera.Add(new CutKey(time, was.View, was.In)); else camera[^1] = new CutKey(time, was.View, was.In);
                    }
                    camera.Add(new CutKey(time, view, frame));
                    before = (time, view, frame);
                }
                foreach (var (name, node) in performers)
                    if (time == 0 || stop && _moves.TryGetValue(name, out var keys) && keys.Any(key => Math.Abs(key - time) < 1e-6)) poses[name].Add(PoseOf(node, time));
            }
            string? link = around ? performers.FirstOrDefault(item => item.Value.GetMeta(ActorMeta).AsString() == CutsceneCues.Link).Key : null;
            foreach (var (name, node) in performers) Moves(node, poses[name], start: name != link);
            foreach (var (name, _) in performers.Where(item => item.Value.GetParent() != root)) _notes.Add($"{name} is not right under the scene's root.");
            foreach (var live in root.FindChildren("*", "Node3D", true, false).Where(IsLive))
                if (!_times.ContainsKey(root.GetPathTo(live)))
                    _notes.Add($"The camera does not go by {live.Name}: drag the camera onto it in the Scene dock (its keys come along and stay where they are), or add another camera with the + menu.");
            var found = performers.Values.Select(PerformerOf).ToList();
            var frames = _frames.Values.Select(frame => frame with { Keys = CutFrame.Fewer(frame.Keys), Follow = Thinned(frame.Follow), Look = Thinned(frame.Look) }).ToList();
            var people = frames.SelectMany(frame => new[] { frame.Follow, frame.Look }).OfType<CutTarget>().Select(to => to.Who).Where(who => who.Length > 0).Distinct()
                .Select(who => new CutPerson(who, Point(poses[who][0].At), poses[who][0].Turn, performers[who].HasMeta(PlacedMeta) ? Point(performers[who].GetMeta(PlacedMeta).AsTransform3D().Origin) : null)).ToList();
            // The tracks were read from the last to the first; what shares a time goes by their order in the panel.
            var made = new CutTimeline(path, Math.Round(end, 3), Fewer(camera), [.. Enumerable.Reverse(_lines).OrderBy(line => line.Start)],
                [.. Enumerable.Reverse(_cues).OrderBy(cue => cue.Time)], found, blend, null,
                !around ? null : link is null ? new CutAround(null, 0) : new CutAround(Point(poses[link][0].At), poses[link][0].Turn),
                frames.Count > 0 ? frames : null, people.Count > 0 ? people : null);
            _notes.AddRange(CutFrame.Swung(made));
            return made with { Notes = _notes.Count > 0 ? [.. _notes.Distinct()] : null };

            static CutTarget? Thinned(CutTarget? target) => target?.Keys is { } keys ? target with { Keys = CutFrame.Fewer(keys) } : target;
        }

        // ---- what goes by where someone is in the game ----

        /// <summary>Where a node is in the space of the nearest node it is under (or that it is) whose place only the game knows; else in the scene's.</summary>
        (Transform3D Where, string In) Inside(Node3D node, double time)
        {
            for (Node? over = node; over is not null && over != root; over = over.GetParent())
            {
                bool performs = over.HasMeta(ActorMeta) && over.GetParent() == root;
                if (!performs && !IsLive(over)) continue;
                if (performs && over != node && Parts(node, over)) _notes.Add($"{node.Name} is on a part of {over.Name}'s model, which the game does not take: it goes with where they stand. For a bone, use a live node (the + menu) and choose the bone there.");
                string id = performs ? Frame(over.Name, "", new CutTarget(over.Name), null, 0, [time, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0]) : Live((Node3D)over, time);
                return (((Node3D)over).GlobalTransform.Orthonormalized().AffineInverse() * node.GlobalTransform, id);
            }
            return (Within(node), "");
        }

        /// <summary>Whether something between the two is of the model, not of this scene.</summary>
        bool Parts(Node node, Node over)
        {
            for (Node? at = node; at is not null && at != over; at = at.GetParent()) if (at.Owner != root || at is BoneAttachment3D) return true;
            return false;
        }

        string Live(Node3D node, double time)
        {
            if (!_asked.Add(node)) { _notes.Add($"{node.Name} follows or looks at what goes by {node.Name} itself: the game leaves that out."); return ""; }
            try
            {
                var (over, frame) = node.GetParent() is Node3D parent && parent != root ? Inside(parent, time) : (Transform3D.Identity, "");
                over = over.Orthonormalized();
                var follow = Target(node, "follow", time);
                var look = Target(node, "look", time);
                double turns = follow is null ? 0 : node.Get("turn_weight").AsDouble();
                var own = over * node.Transform.Orthonormalized();
                var at = follow is null ? own.Origin : over * node.Get("home").AsVector3();
                var turn = (turns > 0 || look is not null ? over : own).Basis.GetRotationQuaternion();
                return Frame(root.GetPathTo(node), frame, follow, look, node.Get("steady").AsDouble(),
                    [time, at.X, at.Y, at.Z, turn.X, turn.Y, turn.Z, turn.W, follow is null ? 0 : node.Get("follow_weight").AsDouble(), turns, look is null ? 0 : node.Get("look_weight").AsDouble()]);
            }
            finally { _asked.Remove(node); }
        }

        /// <summary>Whom or what a live node goes with or looks at at this time.</summary>
        CutTarget? Target(Node3D of, string which, double time)
        {
            var path = of.Get(which).AsNodePath();
            if (path is null || path.IsEmpty) return null;
            if (of.GetNodeOrNull(path) is not Node3D node) { _notes.Add($"{of.Name} has no node {path} to {(which == "look" ? "look at" : "follow")}."); return null; }
            for (Node? over = node; over is not null && over != root; over = over.GetParent())
                if (over.HasMeta(ActorMeta) && over.GetParent() == root && (over == node || Parts(node, over)))
                {
                    string bone = of.Get(which + "_bone").AsString().Trim();
                    if (over != node) _notes.Add($"{of.Name} has a part of {over.Name}'s model to {(which == "look" ? "look at" : "follow")}: choose {over.Name} and the bone's name.");
                    return new CutTarget(over.Name, bone, bone.Length > 0 ? Height((Node3D)over, bone) : 0);
                }
            var (where, frame) = Inside(node, time);
            var ahead = where.Basis.Z;
            return new CutTarget("", "", 0, frame, [[time, where.Origin.X, where.Origin.Y, where.Origin.Z, Mathf.RadToDeg(Mathf.Atan2(ahead.X, ahead.Z))]]);
        }

        /// <summary>One frame is kept for a node with the same targets: with others keyed, it is another from then on.</summary>
        string Frame(string name, string over, CutTarget? follow, CutTarget? look, double steady, double[] row)
        {
            static string Of(CutTarget? to) => to is null ? "-" : $"{to.Who}|{to.Bone}|{to.In}|{to.Keys is null}";
            string key = $"{name}|{over}|{Of(follow)}|{Of(look)}|{steady}";
            if (!_frames.TryGetValue(key, out var frame))
            {
                int n = _times[name] = _times.GetValueOrDefault(name) + 1;
                _frames[key] = new CutFrame(n == 1 ? name : $"{name} ({n})", over, [row], follow, look, steady);
                return _frames[key].Id;
            }
            // (it can be asked for more than once at a time)
            if (frame.Keys[^1][0] >= row[0]) return frame.Id;
            // (a quaternion and its opposite are one turn, but not half way between)
            var last = frame.Keys[^1];
            if (Enumerable.Range(4, 4).Sum(i => last[i] * row[i]) < 0) for (int i = 4; i < 8; i++) row[i] = -row[i];
            frame.Keys.Add(row);
            foreach (var (kept, now) in new[] { (frame.Follow, follow), (frame.Look, look) })
                if (kept?.Keys is { } keys && now?.Keys is [var next])
                {
                    next[4] = keys[^1][4] + Mathf.Wrap(next[4] - keys[^1][4], -180, 180);
                    keys.Add(next);
                }
            return frame.Id;
        }

        /// <summary>How high a bone is on someone who stands, by their model.</summary>
        double Height(Node3D who, string bone)
        {
            if (_heights.TryGetValue((who.Name, bone), out double height)) return height;
            height = 1;
            var model = who.SceneFilePath.Length > 0 ? ResourceLoader.Load<PackedScene>(who.SceneFilePath)?.Instantiate() : null;
            if ((model ?? who).FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().FirstOrDefault() is { } skeleton)
            {
                if (skeleton.FindBone(bone) is >= 0 and var index)
                {
                    var at = skeleton.GetBoneGlobalRest(index);
                    for (Node3D? node = skeleton; node is not null && node != model && node != who; node = node.GetParent() as Node3D) at = node.Transform * at;
                    height = Math.Round(at.Origin.Y * who.Scale.Y, 3);
                }
                else _notes.Add($"{who.Name} has no bone {bone}: a metre above their feet is taken.");
            }
            model?.Free();
            return _heights[(who.Name, bone)] = height;
        }

        static double Far(CutPoint a, CutPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

        Transform3D Within(Node3D node) => ((Node3D)root).GlobalTransform.AffineInverse() * node.GlobalTransform;

        Pose PoseOf(Node3D node, double time)
        {
            var at = Within(node);
            var ahead = at.Basis.Z;
            return new Pose(time, at.Origin, Math.Round(Mathf.RadToDeg(Mathf.Atan2(ahead.X, ahead.Z)), 2));
        }

        static CutPerformer PerformerOf(Node3D node) => new(node.Name, node.GetMeta(ActorMeta).AsString(), node.GetMeta(InstanceMeta, "").AsString(), node.GetMeta(MadeMeta, false).AsBool());

        /// <summary>Reads one track; false when it does not move anything the sampling below has to see.</summary>
        bool Track(Animation animation, int track, Dictionary<string, Node3D> performers)
        {
            if (!animation.TrackIsEnabled(track)) return false;
            string whole = animation.TrackGetPath(track), target = whole.Split(':')[0], property = whole.Contains(':') ? whole[(whole.IndexOf(':') + 1)..] : "";
            string first = target.Split('/')[0];
            int keys = animation.TrackGetKeyCount(track);
            double At(int key) => Math.Round(animation.TrackGetKeyTime(track, key), 3);
            switch (animation.TrackGetType(track))
            {
                case Godot.Animation.TrackType.Method:
                    for (int key = 0; key < keys; key++)
                    {
                        if (target != Events || CutsceneMethods.Read(animation.TrackGetKeyValue(track, key)) is not { } call)
                        {
                            _notes.Add($"The game does not run {target}'s method at {At(key)} s: only those of the {Events} node.");
                            continue;
                        }
                        var (line, cue) = CutsceneMethods.Told(call.Method, call.Values, At(key), Place);
                        if (line is not null) _lines.Add(line);
                        if (cue is not null) { _cues.Add(cue); if (cue.Kind == "play") Known(cue, performers); }
                    }
                    return false;
                case Godot.Animation.TrackType.Animation:
                    if (!performers.TryGetValue(first, out var plays)) { _notes.Add($"The animations of {target} are not played in the game: it is no performer."); return false; }
                    for (int key = 0; key < keys; key++)
                    {
                        string name = animation.AnimationTrackGetKeyAnimation(track, key);
                        if (name is "" or "[stop]") continue;
                        if (StateOf(plays, name) is { } state) _cues.Add(new CutCue("play", At(key), first, state));
                        else _notes.Add($"{first} does not play {name} at {At(key)} s in the game: no animation the game can ask {plays.GetMeta(ActorMeta).AsString()} for begins with that clip. Choose one of the library {States}.");
                    }
                    return false;
                case Godot.Animation.TrackType.Audio:
                    for (int key = 0; key < keys; key++)
                        if (Sound(animation.AudioTrackGetKeyStream(track, key)) is { } file) _cues.Add(new CutCue("own-sound", At(key), Name: file));
                        else _notes.Add($"The sound at {At(key)} s is not in the game: use a .wav or .ogg file of the project.");
                    return false;
            }
            if (!performers.TryGetValue(target, out _))
            {
                if (performers.ContainsKey(first) && root.GetNodeOrNull(target)?.Owner != root) { _notes.Add($"The game does not take the track {whole}: of a performer, only its own place, turn and visibility."); return false; }
                return true; // (a camera, or what one hangs on)
            }
            if (property == "visible")
            {
                for (int key = 0; key < keys; key++)
                    if (!animation.TrackGetKeyValue(track, key).AsBool()) _cues.Add(new CutCue("hide", At(key), target));
                    else if (key > 0) _notes.Add($"{target} is not shown again at {At(key)} s: the game's events have a step to hide someone, and none is known that shows them.");
                return false;
            }
            if (property is not ("" or "position" or "rotation" or "rotation_degrees" or "quaternion" or "transform" or "global_position" or "global_rotation" or "basis"
                or "position:x" or "position:y" or "position:z" or "rotation:x" or "rotation:y" or "rotation:z")
                || animation.TrackGetType(track) is Godot.Animation.TrackType.Scale3D or Godot.Animation.TrackType.BlendShape)
            {
                _notes.Add($"The game does not take the track {whole}: of a performer, only its own place, turn and visibility.");
                return false;
            }
            if (!_moves.TryGetValue(target, out var times)) _moves[target] = times = [];
            for (int key = 0; key < keys; key++) times.Add(animation.TrackGetKeyTime(track, key));
            if (animation.TrackGetInterpolationType(track) == Godot.Animation.InterpolationType.Nearest && !property.StartsWith("rot", StringComparison.Ordinal)
                && animation.TrackGetType(track) != Godot.Animation.TrackType.Rotation3D) _jumps.Add(target);
            return true;
        }

        /// <summary>Where another node of the scene is; null for a performer, and for a name that is no node's.</summary>
        CutPoint? Place(string name) => name.Length > 0 && root.GetNodeOrNull(name) is Node3D node && !(node.HasMeta(ActorMeta) && node.GetParent() == root)
            ? Point(Within(node).Origin) : null;

        void Known(CutCue cue, Dictionary<string, Node3D> performers)
        {
            if (!performers.TryGetValue(cue.Actor, out var who) || states(who.GetMeta(ActorMeta).AsString()) is not { Count: > 0 } known) return;
            if (known.All(state => state.Name != cue.Name))
                _notes.Add($"{cue.Actor} may not play {cue.Name} at {cue.Time} s: the game's data has no animation of that name for {who.GetMeta(ActorMeta).AsString()}.");
        }

        /// <summary>The name the game asks for a clip by: that of the library of such names, or of the first that begins with the clip.</summary>
        string? StateOf(Node3D who, string clip)
        {
            if (clip.StartsWith(States + "/", StringComparison.Ordinal)) return clip[(States.Length + 1)..];
            var known = states(who.GetMeta(ActorMeta).AsString());
            return (known.FirstOrDefault(state => state.Name == clip) ?? known.FirstOrDefault(state => state.Clips.FirstOrDefault() == clip))?.Name;
        }

        /// <summary>A sound file of the project's, in the mod's folder: one outside it is copied there.</summary>
        static string? Sound(Resource? stream)
        {
            string from = stream?.ResourcePath ?? "";
            if (!from.StartsWith("res://", StringComparison.Ordinal) || !(from.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || from.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))) return null;
            if (from.StartsWith($"res://{ModOverlay.Folder}/", StringComparison.Ordinal)) return from[$"res://{ModOverlay.Folder}/".Length..];
            string file = ProjectSettings.GlobalizePath(from), name = "sounds/" + ProjectPaths.Safe(from.GetFile());
            string to = System.IO.Path.Combine(ModOverlay.Path(ProjectSettings.GlobalizePath("res://")), name);
            if (!File.Exists(file)) return null;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
            if (!File.Exists(to) || !File.ReadAllBytes(to).AsSpan().SequenceEqual(File.ReadAllBytes(file))) File.Copy(file, to, overwrite: true);
            return name;
        }

        /// <summary>
        /// A performer's keys as the game does them: put at the first, then walking or turning to each next one as it leaves the
        /// one before. One whose node only stands where the map has it is left to the game.
        /// </summary>
        /// <param name="start">Whether it is put at its first place: Link is not, in a cutscene around him.</param>
        void Moves(Node3D node, List<Pose> poses, bool start)
        {
            string who = node.Name;
            var first = poses[0];
            var placed = node.HasMeta(PlacedMeta) ? node.GetMeta(PlacedMeta).AsTransform3D() : (Transform3D?)null;
            bool moves = _moves.ContainsKey(who);
            if (start && (moves || placed is not { } was || was.Origin.DistanceTo(first.At) > 0.05f || was.Basis.Z.Normalized().Dot(Facing(first.Turn)) < 0.998f))
                _cues.Insert(0, new CutCue("place", 0, who, At: Point(first.At), Turn: first.Turn));
            for (int i = 1; i < poses.Count; i++)
            {
                var (from, to) = (poses[i - 1], poses[i]);
                double took = to.Time - from.Time, far = from.At.DistanceTo(to.At), turned = Math.Abs(Mathf.Wrap(to.Turn - from.Turn, -180, 180));
                double starts = Math.Round(from.Time, 3), ends = Math.Round(to.Time, 3);
                if (far > 0.05)
                {
                    if (took <= Jump || _jumps.Contains(who)) _cues.Add(new CutCue("place", ends, who, At: Point(to.At), Turn: to.Turn));
                    // (Link's speed is a share of his fastest, about 5 metres a second; a character walks at its own)
                    else _cues.Add(new CutCue("walk", starts, who, Amount: Math.Round(Math.Clamp(far / took / 5, 0.1, 1), 2), At: Point(to.At), Turn: to.Turn));
                }
                else if (turned > 2)
                    _cues.Add(took <= Jump || _jumps.Contains(who) ? new CutCue("place", ends, who, At: Point(to.At), Turn: to.Turn)
                        : new CutCue("turn", starts, who, At: Point(to.At + Facing(to.Turn) * 3)));
            }

            static Vector3 Facing(double turn) => new(Mathf.Sin(Mathf.DegToRad((float)turn)), 0, Mathf.Cos(Mathf.DegToRad((float)turn)));
        }

        /// <summary>The keys that are needed: one that lies on the way from the one before to the one after is not.</summary>
        static List<CutKey> Fewer(List<CutKey> keys)
        {
            const int Most = 90;
            var kept = new List<CutKey>();
            for (int at = 0; at < keys.Count;)
            {
                kept.Add(keys[at]);
                if (at == keys.Count - 1) break;
                int next = at + 1;
                while (next + 1 < keys.Count && next + 1 - at <= Most && keys[next + 1].Time > keys[next].Time && keys[next].Time > keys[at].Time && Fits(at, next + 1)) next++;
                at = next;
            }
            return [.. kept.Select(key => key with { Time = Math.Round(key.Time, 3) })];

            bool Fits(int from, int to)
            {
                for (int i = from + 1; i < to; i++)
                {
                    var (a, b, view) = (keys[from], keys[to], keys[i].View);
                    if (a.In != b.In || a.In != keys[i].In) return false;
                    var on = Cutscenes.Mix(a.View, b.View, (keys[i].Time - a.Time) / (b.Time - a.Time));
                    if (Far(on.At, view.At) > 0.003 || Far(on.Look, view.Look) > 0.006 || Math.Abs(on.Fov - view.Fov) > 0.05 || Math.Abs(on.Roll - view.Roll) > 0.05) return false;
                }
                return true;
            }
        }
    }

    /// <summary>A copy of a cutscene's scene under another name (without the first's ID, which is one file's).</summary>
    public static void Copy(string from, string to) => File.WriteAllText(ProjectSettings.GlobalizePath(to),
        Regex.Replace(File.ReadAllText(ProjectSettings.GlobalizePath(from)), @"^(\[gd_scene[^\]]*?) uid=""[^""]*""", "$1"));
}
