using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The trigger areas of the maps' scenes (<c>files/trigger_area.gd</c>), kept in the project's list of them
/// (<see cref="TriggerAreas"/>) as a scene is saved and before an export.
/// </summary>
internal static class TriggerAreaMaps
{
    public const string Script = "res://addons/ocarina_forge/files/trigger_area.gd";

    const string Maps = "res://maps/";

    public static bool Is(Node node)
    {
        if (node is not Area3D) return false;
        for (var script = node.GetScript().As<Script>(); script is not null; script = script.GetBaseScript())
            if (script.ResourcePath == Script) return true;
        return false;
    }

    /// <summary>
    /// The areas of a scene under <c>maps/</c>, one for each box. A map shows other scenes of the map inside it (its actors,
    /// what both ages share), whose areas are theirs. A scene of the author's own that a map places has none of its own.
    /// </summary>
    /// <param name="maps">The maps the scene is of, by the game's names.</param>
    public static List<TriggerArea> Of(Node root, IReadOnlyList<string> maps) =>
        [.. Held(root, Is).SelectMany(area => maps.SelectMany(map => Boxes(area.Node.Name, map, area.Node, area.At)))];

    /// <summary>The nodes of a kind that are a map's scene's own, as <see cref="Of"/> has it, and where each is in the map.</summary>
    public static List<(Node Node, Transform3D At)> Held(Node root, Func<Node, bool> kind)
    {
        var found = new List<(Node, Transform3D)>();
        // The export leaves out the root's own place too.
        foreach (var child in root.GetChildren()) Walk(child, Transform3D.Identity);
        return found;

        void Walk(Node node, Transform3D parent)
        {
            if (node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)) return;
            var at = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (kind(node) && Holds(node)) found.Add((node, at));
            foreach (var child in node.GetChildren()) Walk(child, at);
        }

        bool Holds(Node node)
        {
            var owner = node.Owner;
            while (owner is not null && owner != root && !owner.SceneFilePath.StartsWith(Maps, StringComparison.Ordinal))
                owner = owner.Owner;
            return owner == root;
        }
    }

    /// <summary>The boxes of one area, which is at a place in the map.</summary>
    public static IEnumerable<TriggerArea> Boxes(string name, string map, Node area, Transform3D at) =>
        from box in area.GetChildren().OfType<CollisionShape3D>()
        where box is { Disabled: false, Shape: BoxShape3D }
        select Area(name, map, at * box.Transform, ((BoxShape3D)box.Shape).Size);

    /// <summary>A map's scene is in the metres and with the axes of the game's map, so a box is where its node is.</summary>
    static TriggerArea Area(string name, string map, Transform3D at, Vector3 size)
    {
        var b = at.Basis;
        return new TriggerArea(name, map, at.Origin.X, at.Origin.Y, at.Origin.Z,
            size.X * b.X.Length(), size.Y * b.Y.Length(), size.Z * b.Z.Length(), Mathf.RadToDeg(Mathf.Atan2(-b.X.Z, b.X.X)));
    }

    /// <summary>The maps a scene is of, by the game's names: both ages' for one they share. None for a scene of no map.</summary>
    public static List<string> MapsOf(string projectDir, string scene, List<string>? bancs = null) =>
        [.. (bancs ?? [.. ActorMaps.Bancs(projectDir)]).Where(banc =>
        {
            var paths = MapPaths.ForBanc(banc);
            return scene == paths.Scene || scene == paths.Actors
                || scene.StartsWith($"{Maps}shared/{paths.Name}/actors/", StringComparison.Ordinal);
        }).Select(Blocks.GameMapName).Distinct(StringComparer.Ordinal)];

    /// <summary>A scene was saved: its areas go in the list, if it is a map's.</summary>
    public static void Saved(string path)
    {
        if (!path.StartsWith(Maps, StringComparison.Ordinal)) return;
        var root = EditorInterface.Singleton.GetOpenSceneRoots().FirstOrDefault(open => open.SceneFilePath == path);
        if (root is null) return;
        string projectDir = ProjectSettings.GlobalizePath("res://");
        try
        {
            // A save of a map without areas, as nearly all are, reads no more than the list.
            if (!Any(root) && !TriggerAreas.Scenes(projectDir).Contains(path)) return;
            foreach (string said in TriggerAreas.Put(projectDir, path, Of(root, MapsOf(projectDir, path)))) GD.PushWarning(said);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The trigger areas of {path} are not kept: {ex.Message}");
        }

        static bool Any(Node node) => Is(node)
            || (!node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal) && node.GetChildren().Any(Any));
    }

    /// <summary>
    /// Brings the list up to date with the saved maps, for an export: a map may have been changed outside the editor, or
    /// hold a scene of the author's that was. Only scenes that name the script are read.
    /// </summary>
    public static void Refresh(string projectDir, List<string> warnings)
    {
        try
        {
            string folder = ProjectPaths.Disk(projectDir, Maps);
            var bancs = ActorMaps.Bancs(projectDir).ToList();
            var held = new Dictionary<string, bool>(StringComparer.Ordinal);
            var with = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(file => Path.GetExtension(file) is ".tscn" or ".scn")
                    .Select(file => Maps + Path.GetRelativePath(folder, file).Replace('\\', '/'))
                    .Where(scene => MapsOf(projectDir, scene, bancs).Count > 0 && Named(scene, held)).ToList() : [];
            foreach (string scene in TriggerAreas.Scenes(projectDir).Except(with, StringComparer.Ordinal).ToList())
                warnings.AddRange(TriggerAreas.Put(projectDir, scene, []));
            foreach (string scene in with.Order(StringComparer.Ordinal))
            {
                using var packed = ModelStubLoader.Load(scene)
                    ?? throw new InvalidOperationException($"{scene} could not be opened.");
                var root = packed.Instantiate();
                try { warnings.AddRange(TriggerAreas.Put(projectDir, scene, Of(root, MapsOf(projectDir, scene, bancs)))); }
                finally { root.Free(); }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            warnings.Add($"The trigger areas of the maps are as they were last kept: {ex.Message}");
        }
    }

    /// <summary>Whether a scene, or one of the author's own inside it, names the script.</summary>
    static bool Named(string scene, Dictionary<string, bool> held)
    {
        if (held.TryGetValue(scene, out bool known)) return known;
        held[scene] = false;
        foreach (string dependency in ResourceLoader.GetDependencies(scene))
        {
            // (an id, a type and a path, or the path alone)
            string path = dependency[(dependency.LastIndexOf("::", StringComparison.Ordinal) is var at and >= 0 ? at + 2 : 0)..];
            if (path == Script) return held[scene] = true;
            if (path.GetExtension() is "tscn" or "scn" && !path.StartsWith("res://models/", StringComparison.Ordinal)
                && !path.StartsWith(Maps, StringComparison.Ordinal) && ResourceLoader.Exists(path) && Named(path, held))
                return held[scene] = true;
        }
        return false;
    }
}
