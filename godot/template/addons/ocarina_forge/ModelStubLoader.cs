using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// While <see cref="Load"/> runs, reads map scenes with an empty node in place of each model, so that finding where
/// actors stand does not load their meshes and textures. A model the scenes reach into is loaded as it is, so that
/// changes inside it can be seen. Only this thread's loads are answered, and the stand-ins are never cached.
/// </summary>
[Tool]
public partial class ModelStubLoader : ResourceFormatLoader
{
    /// <summary>A scene that maps place as one thing: a model, or a prop, an actor or an item of the author's.</summary>
    static bool Placed(string path) => path.StartsWith("res://models/", StringComparison.Ordinal) || OwnProps.IdOf(path) is not null
        || OwnActors.IdOf(path) is not null || OwnItemGround.IdOf(path) is not null;

    [ThreadStatic] static ModelStubLoader? _loading;

    readonly Dictionary<string, PackedScene> _stubs = new(StringComparer.Ordinal);
    readonly HashSet<string> _real = new(StringComparer.Ordinal);

    public override string[] _GetRecognizedExtensions() => ["tscn"];

    public override bool _RecognizePath(string path, StringName type) => _loading == this
        && Placed(path) && path.EndsWith(".tscn", StringComparison.Ordinal)
        && !_real.Contains(path);

    public override Variant _Load(string path, string originalPath, bool useSubThreads, int cacheMode)
    {
        if (!_stubs.TryGetValue(path, out var stub))
        {
            var root = new Node3D { Name = path.GetFile().GetBaseName() };
            stub = new PackedScene();
            var packed = stub.Pack(root);
            root.Free();
            if (packed != Error.Ok) return Variant.From(packed);
            // The instance reports this as its scene. A path cache does not enter the resource cache.
            stub.SetPathCache(path);
            _stubs.Add(path, stub);
        }
        return Variant.From(stub);
    }

    /// <summary>The saved map scene as it is on disk, with stand-ins for the models nothing in it reaches into.</summary>
    public static PackedScene? Load(string path)
    {
        using var loader = new ModelStubLoader();
        var previous = _loading;
        ResourceLoader.AddResourceFormatLoader(loader, atFront: true);
        _loading = loader;
        try
        {
            var scene = Read(path);
            if (scene is null) return null;
            var reached = Reached(scene.GetState());
            if (reached.Count == 0) return scene;
            scene.Dispose();
            loader._real.UnionWith(reached);
            return Read(path);
        }
        finally
        {
            _loading = previous;
            ResourceLoader.RemoveResourceFormatLoader(loader);
        }

        static PackedScene? Read(string path) =>
            ResourceLoader.Load<PackedScene>(path, cacheMode: ResourceLoader.CacheMode.IgnoreDeep);
    }

    /// <summary>The models that a node of these scenes sits inside of: one added there, or one changed there.</summary>
    static HashSet<string> Reached(SceneState state)
    {
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        var nodes = new List<string>();
        Walk(state, "");
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (string node in nodes)
        {
            for (int slash = node.LastIndexOf('/'); slash > 0; slash = node.LastIndexOf('/', slash - 1))
                if (actors.TryGetValue(node[..slash], out var model)) reached.Add(model);
        }
        return reached;

        void Walk(SceneState scene, string prefix)
        {
            for (int i = 0; i < scene.GetNodeCount(); i++)
            {
                string path = scene.GetNodePath(i).ToString().TrimPrefix("./");
                if (path == ".") path = prefix;
                else if (prefix.Length > 0) path = $"{prefix}/{path}";
                nodes.Add(path);
                if (scene.GetNodeInstance(i) is not { } instance) continue;
                if (Placed(instance.ResourcePath)) actors[path] = instance.ResourcePath;
                else Walk(instance.GetState(), path);
            }
        }
    }
}
