using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What an open cutscene's scene is given in the editor without being part of it: the map it plays in, around it, and the
/// game's animations on its performers.
/// </summary>
internal sealed class CutsceneStage(string project)
{
    const string Backdrop = "ForgeMap", Keeper = "ForgeCutsceneKeeper";

    DumpFolder? _dump;
    string _dumpPath = "";
    string _loading = "", _for = "";

    /// <summary>The game's files, or null when the project has none to read.</summary>
    public DumpFolder? Dump
    {
        get
        {
            try
            {
                var request = ManifestStore.LoadRequest(project);
                if (_dump is null || _dumpPath != request.Dump) (_dump, _dumpPath) = (NewMaps.Open(request), request.Dump);
            }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException) { _dump = null; }
            return _dump;
        }
    }

    /// <summary>The animations of an actor by the game's names. Link's are the child's, who has all of them.</summary>
    public IReadOnlyList<AnimationState> StatesOf(string actor) =>
        Dump is { } dump ? AnimationStates.Of(dump, actor == CutsceneCues.Link ? "Player_Event" : actor) : [];

    // ---- the map ----

    public static Node3D? MapOf(Node root) => root.GetNodeOrNull<Node3D>(Backdrop);

    static string? MapScene(string map) => map.Length > 0 && MapPaths.ForBanc(map + "_Static.bcett.byml").Scene is var scene && Godot.FileAccess.FileExists(scene) ? scene : null;

    /// <summary>Starts reading the map of an open cutscene. Answers what is the matter when it cannot be shown.</summary>
    public string Show(Node root, string map)
    {
        Dress(root);
        if (MapOf(root) is { } there)
        {
            if (there.SceneFilePath == MapScene(map)) return "";
            root.RemoveChild(there);
            there.QueueFree();
        }
        if (map.Length == 0) return "";
        if (MapScene(map) is not { } scene) return $"The project does not have the map {map}, so the cutscene has nothing around it. Add the map to see it.";
        if (_loading == scene && _for == root.SceneFilePath) return "";
        if (ResourceLoader.LoadThreadedRequest(scene, "PackedScene") != Error.Ok) return $"{scene} could not be read.";
        (_loading, _for) = (scene, root.SceneFilePath);
        return "";
    }

    public bool Loading => _loading.Length > 0;

    /// <summary>Called each frame: puts the map around the cutscene once it is read. True as that is done.</summary>
    public bool Step(Node? root)
    {
        if (_loading.Length == 0) return false;
        var status = ResourceLoader.LoadThreadedGetStatus(_loading);
        if (status == ResourceLoader.ThreadLoadStatus.InProgress) return false;
        string scene = _loading;
        _loading = "";
        if (status != ResourceLoader.ThreadLoadStatus.Loaded || ResourceLoader.LoadThreadedGet(scene) is not PackedScene packed) return true;
        if (root is null || root.SceneFilePath != _for || MapOf(root) is not null) return true;
        var map = packed.Instantiate<Node3D>();
        map.Name = Backdrop;
        // Without an owner it is not part of the scene: saving leaves it out.
        root.AddChild(map);
        Hide(root);
        return true;
    }

    static string AgeOf(Node3D map) => map.GetMeta("ocarina_age", "child").AsString();

    static ulong HashOf(Node3D node, string age) => LongshotExport.PlacementHash(node, age) is var hash && hash != 0 ? hash
        : ulong.TryParse(node.GetMeta(LongshotExport.NewHashMeta, "").AsString(), System.Globalization.NumberStyles.HexNumber, null, out hash) ? hash : 0;

    /// <summary>The map's own copies of the performers are not drawn, or each would stand there twice.</summary>
    public static void Hide(Node root)
    {
        if (MapOf(root) is not { } map) return;
        if (GameCutsceneScene.Is(root)) { GameCutsceneScene.Hide(root, map); return; }
        var taken = CutsceneScene.Performers(root).Select(node => node.GetMeta(CutsceneScene.HashMeta, "").AsString()).Where(hash => hash.Length > 0).ToHashSet();
        foreach (var (node, hash) in Actors(map))
            if (taken.Contains(hash.ToString("x16")) == node.Visible) node.Visible = !node.Visible;
    }

    static IEnumerable<(Node3D Node, ulong Hash)> Actors(Node3D map)
    {
        string age = AgeOf(map);
        return map.FindChildren("*", "Node3D", true, false).OfType<Node3D>()
            .Where(node => node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)).Select(node => (node, HashOf(node, age))).Where(item => item.Item2 != 0);
    }

    /// <summary>Where a ray first meets the map around the cutscene (its ground and walls, not what stands on it), or null.</summary>
    static (Vector3 At, Vector3 Normal)? Meets(Node root, Vector3 from, Vector3 way, float far)
    {
        if (MapOf(root) is not { } map) return null;
        (Vector3 At, Vector3 Normal)? nearest = null;
        foreach (var mesh in Own(map))
        {
            var into = mesh.GlobalTransform.AffineInverse();
            Vector3 start = into * from, end = into * (from + way * far);
            if (!mesh.GetAabb().Grow(0.01f).HasPoint(start) && !mesh.GetAabb().Grow(0.01f).IntersectsSegment(start, end)) continue;
            if (mesh.Mesh?.GenerateTriangleMesh() is not { } triangles || triangles.IntersectSegment(start, end) is not { Count: > 0 } hit) continue;
            var at = mesh.GlobalTransform * hit["position"].AsVector3();
            if (nearest is null || at.DistanceSquaredTo(from) < nearest.Value.At.DistanceSquaredTo(from))
                nearest = (at, (mesh.GlobalBasis.Inverse().Transposed() * hit["normal"].AsVector3()).Normalized());
        }
        return nearest;

        static IEnumerable<MeshInstance3D> Own(Node of)
        {
            foreach (var child in of.GetChildren())
            {
                if (child.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)) continue;
                if (child is MeshInstance3D { Visible: true } mesh) yield return mesh;
                foreach (var deeper in Own(child)) yield return deeper;
            }
        }
    }

    /// <summary>The ground a view looks at: what it meets, or else what is under a point ahead of it.</summary>
    public static Vector3 GroundSeen(Node3D root, Transform3D view, float ahead)
    {
        var eye = root.GlobalTransform * view.Origin;
        var way = (root.GlobalBasis * -view.Basis.Z).Normalized();
        var point = eye + way * ahead;
        if (Meets(root, eye, way, 40) is { } met)
        {
            // (a wall is stood before, not in)
            point = met.At - (met.Normal.Y < 0.5f ? way * 0.6f : Vector3.Zero);
        }
        if (Meets(root, point + Vector3.Up * 0.5f, Vector3.Down, 60) is { } under) point = under.At;
        return root.GlobalTransform.AffineInverse() * point;
    }

    /// <summary>How far above a place the ground is that hides who stands there; 0 when it does not.</summary>
    static float Sunk(Node root, Vector3 at) => Meets(root, at + Vector3.Up * 2.5f, Vector3.Down, 2.49f) is { } ground ? Math.Max(0, ground.At.Y - at.Y) : 0;

    // ---- the performers ----

    public static string ActorName(Node3D node) => node.SceneFilePath.GetFile().GetBaseName();

    /// <summary>The actors the map around the cutscene has, the nearest to a point first.</summary>
    public static List<(string Actor, Node3D Node, ulong Hash, float Far)> InMap(Node root, Vector3 near) => MapOf(root) is not { } map ? []
        : [.. Actors(map).Select(item => (ActorName(item.Node), item.Node, item.Hash, item.Node.GlobalPosition.DistanceTo(near))).OrderBy(item => item.Item4)];

    /// <summary>The game's model of who plays a part: Link's is the child's or the adult's, by the map.</summary>
    string ModelActor(string actor) => actor != CutsceneCues.Link ? actor : MapNow.EndsWith("_Adult", StringComparison.Ordinal) ? "Player_Adult" : "Player_Child";

    readonly HashSet<string> _without = new(StringComparer.Ordinal);

    /// <summary>
    /// The model scene of an actor, or null when the game's files have none. One that no map of the project places, as Link,
    /// is read from them the first time, with its animations, as the Asset library does.
    /// </summary>
    string? ModelOf(string actor)
    {
        actor = ModelActor(actor);
        string scene = ProjectPaths.ModelScene(actor);
        if (Godot.FileAccess.FileExists(scene)) return scene;
        if (_without.Contains(actor)) return null;
        try
        {
            scene = ProjectEmitter.ImportActor(actor);
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
            return scene;
        }
        catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.Print($"Cutscenes: {actor} is shown as a post: {ex.Message}");
            _without.Add(actor);
            return null;
        }
    }

    /// <summary>Whether adding an actor reads its model from the game's files first, which takes some seconds.</summary>
    public bool Reads(string actor) => !_without.Contains(ModelActor(actor)) && !Godot.FileAccess.FileExists(ProjectPaths.ModelScene(ModelActor(actor)));

    /// <summary>The performers that are a post, or Link of the other age, and can have the model they should.</summary>
    public List<Node3D> Miscast(Node root) => [.. CutsceneScene.Performers(root).Where(node => node.GetParent() == root && node.GetMeta(CutsceneScene.ActorMeta).AsString() is var actor
        && (node.SceneFilePath.Length == 0 || actor == CutsceneCues.Link && MapNow.Length > 0 && node.SceneFilePath != ProjectPaths.ModelScene(ModelActor(actor))) && !_without.Contains(ModelActor(actor))
        // (what was hung on it by hand would be lost)
        && node.GetChildren().All(child => child.Owner != root || child.Name.ToString() is "Body" or "Nose"))];

    /// <summary>The same performer with its model of the game, for the place of the one that is there; null when there is none.</summary>
    public Node3D? Recast(Node3D was)
    {
        if (ModelOf(was.GetMeta(CutsceneScene.ActorMeta).AsString()) is not { } model || ResourceLoader.Load<PackedScene>(model) is not { } scene) return null;
        var node = scene.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
        node.Name = was.Name;
        (node.Transform, node.Visible) = (was.Transform, was.Visible);
        // (a post was put where the view looked, which could be under the ground)
        if (was.SceneFilePath.Length == 0 && !was.HasMeta(CutsceneScene.PlacedMeta)) node.Position += Vector3.Up * Sunk(was.GetParent(), was.GlobalPosition);
        foreach (var meta in new[] { CutsceneScene.ActorMeta, CutsceneScene.InstanceMeta, CutsceneScene.MadeMeta, CutsceneScene.PlacedMeta, CutsceneScene.HashMeta })
            if (was.HasMeta(meta)) node.SetMeta(meta, was.GetMeta(meta));
        return node;
    }

    /// <summary>
    /// A performer for the scene: one the map has, where it has it (<paramref name="from"/>), Link, or an actor the game is
    /// to make for the cutscene. It is not yet in the scene.
    /// </summary>
    public Node3D Make(Node root, string actor, (Node3D Node, ulong Hash)? from, Vector3 at)
    {
        var node = ModelOf(actor) is { } model && ResourceLoader.Load<PackedScene>(model) is { } scene ? scene.Instantiate<Node3D>(PackedScene.GenEditState.Instance) : Stand();
        string stem = actor;
        for (int n = 2; root.HasNode(stem); n++) stem = $"{actor}_{n}";
        node.Name = stem;
        node.SetMeta(CutsceneScene.ActorMeta, actor);
        if (from is { } placed)
        {
            var where = ((Node3D)root).GlobalTransform.AffineInverse() * placed.Node.GlobalTransform;
            node.Transform = where;
            node.SetMeta(CutsceneScene.PlacedMeta, where);
            node.SetMeta(CutsceneScene.HashMeta, placed.Hash.ToString("x16"));
            if (InstanceOf(placed.Hash) is { Length: > 0 } own) node.SetMeta(CutsceneScene.InstanceMeta, own);
        }
        else
        {
            node.Position = at;
            if (actor != CutsceneCues.Link) node.SetMeta(CutsceneScene.MadeMeta, true);
        }
        return node;

        // Someone the game's files have no model of: a post as tall as Link, with a nose that shows where it faces.
        static Node3D Stand()
        {
            var stand = new Node3D();
            var body = new MeshInstance3D { Name = "Body", Mesh = new CapsuleMesh { Radius = 0.2f, Height = 1.2f }, Position = new Vector3(0, 0.6f, 0) };
            var nose = new MeshInstance3D { Name = "Nose", Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.2f) }, Position = new Vector3(0, 1, 0.25f) };
            stand.AddChild(body);
            stand.AddChild(nose);
            return stand;
        }
    }

    /// <summary>The name a placement has in the game's files, which tells it from others of its actor; empty for most.</summary>
    string InstanceOf(ulong hash)
    {
        if (Dump is not { } dump) return "";
        string map = MapNow;
        foreach (string kind in new[] { "Static", "Dynamic" })
            foreach (string folder in map.Length == 0 ? [] : Directory.GetDirectories(Path.Combine(dump.Romfs, "Banc")))
                foreach (string end in new[] { ".zs", "" })
                    if ($"Banc/{Path.GetFileName(folder)}/{map}_{kind}.bcett.byml{end}" is var bank && dump.Exists(bank)
                        && ActorList.Read(dump.ReadByml(bank), bank).FirstOrDefault(item => item.Hash == hash) is { } found) return found.Name;
        return "";
    }

    /// <summary>The game's name of the map of the cutscene that is open.</summary>
    public string MapNow { get; set; } = "";

    /// <summary>
    /// Puts the game's clips on each performer's AnimationPlayer, and beside them the same by the names the game asks for
    /// them by (the library <see cref="CutsceneScene.States"/>), for the Animation panel's playback tracks to choose from.
    /// </summary>
    public void Dress(Node root)
    {
        var players = new Godot.Collections.Array<AnimationPlayer>();
        foreach (var node in CutsceneScene.Performers(root))
        {
            if (PlayerOf(node) is not { } player) continue;
            GameClips.Attach(player, node.SceneFilePath);
            if (!player.HasAnimationLibrary(CutsceneScene.States) && player.HasAnimationLibrary(""))
            {
                var clips = player.GetAnimationLibrary("");
                var library = new AnimationLibrary();
                foreach (var state in StatesOf(node.GetMeta(CutsceneScene.ActorMeta).AsString()))
                    if (AnimationStates.Shown(state, clip => clips.HasAnimation(clip)) is { } clip && !library.HasAnimation(state.Name)
                        && IsLibraryName(state.Name)) library.AddAnimation(state.Name, clips.GetAnimation(clip));
                player.AddAnimationLibrary(CutsceneScene.States, library);
            }
            players.Add(player);
        }
        if (GameCutsceneScene.Is(root)) players.AddRange(GameCutsceneScene.Dress(root));
        if (players.Count == 0) return;
        if (root.GetNodeOrNull(Keeper) is not { } keeper)
        {
            keeper = new Node { Name = Keeper };
            keeper.SetScript(ResourceLoader.Load<Script>("res://addons/ocarina_forge_cutscenes/cutscene_keeper.gd"));
            root.AddChild(keeper);
        }
        keeper.Set("players", players);
    }

    static bool IsLibraryName(string name) => name.Length > 0 && !name.AsSpan().ContainsAny("/:,[");

    public static AnimationPlayer? PlayerOf(Node3D performer) =>
        performer.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
}
