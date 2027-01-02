using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Pictures of actors and buildings for the docks, drawn when first asked for and kept under
/// <c>.ocarina/thumbnails/</c>. A model the project has is drawn from its scene; any other is read from the dump on
/// another thread and drawn without being written into the project. One picture is made at a time.
/// </summary>
[Tool]
public partial class Thumbnails : Node
{
    public const int Edge = 192;

    sealed record Wanted(string File, string[] Actors, Func<IReadOnlyDictionary<string, Node3D>, Node3D?> Compose);

    readonly LinkedList<Wanted> _waiting = new();
    readonly Dictionary<string, List<Action<Texture2D>>> _asked = new(StringComparer.Ordinal);
    readonly Dictionary<string, Texture2D> _held = new(StringComparer.Ordinal);
    /// <summary>What has nothing to show, so that it is not read again.</summary>
    readonly HashSet<string> _blank = new(StringComparer.Ordinal);
    SubViewport? _view;
    Camera3D? _camera;
    Wanted? _now;
    Task<ImportedField>? _reading;
    DumpFolder? _dump;
    string _dumpPath = "";
    bool _drawing;

    /// <summary>Nothing new is started while this is set, such as during an import.</summary>
    public bool Paused { get; set; }

    /// <summary>A headless Godot draws nothing.</summary>
    public static bool CanDraw => DisplayServer.GetName() != "headless";

    /// <summary>How many pictures are still to be made.</summary>
    public int Pending => _waiting.Count + (_now is null ? 0 : 1);

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    /// <summary>Raise it when the pictures would look different: they are then drawn anew.</summary>
    const string Look = "look-2";

    /// <summary>The picture's file. A newer importer draws them anew.</summary>
    public static string FileOf(string projectDir, string key) => Path.Combine(projectDir, ".ocarina", "thumbnails",
        $"{ProjectPlan.ImporterVersion}-{Look}",
        string.Join('/', key.Split('/').Select(ProjectPaths.Safe)) + ".png");

    public static string ActorKey(string actor) => $"actors/{actor}";

    /// <summary>A picture already made, or null.</summary>
    /// <param name="since">A picture drawn before this time does not count.</param>
    public Texture2D? Cached(string key, DateTime? since = null)
    {
        string file = FileOf(ProjectDir, key);
        if (since is { } time && File.Exists(file) && File.GetLastWriteTimeUtc(file) < time)
        {
            _held.Remove(file);
            _blank.Remove(file);
            return null;
        }
        return Held(file);
    }

    /// <summary>The picture of an actor's model.</summary>
    public void Actor(string actor, Action<Texture2D> done) => Want(ActorKey(actor), [actor],
        models => models.Values.FirstOrDefault(), done);

    /// <summary>A picture of several actors, set as <paramref name="compose"/> sets them.</summary>
    /// <param name="since">A picture drawn before this time is drawn again.</param>
    public void Want(string key, IReadOnlyList<string> actors,
        Func<IReadOnlyDictionary<string, Node3D>, Node3D?> compose, Action<Texture2D> done,
        DateTime? since = null)
    {
        if (Cached(key, since) is { } held)
        {
            done(held);
            return;
        }
        string file = FileOf(ProjectDir, key);
        if (!CanDraw || _blank.Contains(file) || actors.Count == 0) return;
        if (_asked.TryGetValue(file, out var waiting))
        {
            waiting.Add(done);
            return;
        }
        _asked.Add(file, [done]);
        _waiting.AddLast(new Wanted(file, actors.Distinct().ToArray(), compose));
    }

    /// <summary>Makes a picture the next one, such as for what was just selected.</summary>
    public void Hurry(string key)
    {
        string file = FileOf(ProjectDir, key);
        for (var node = _waiting.First; node is not null; node = node.Next)
        {
            if (node.Value.File != file) continue;
            _waiting.Remove(node);
            _waiting.AddFirst(node);
            return;
        }
    }

    /// <summary>Forgets what is waiting, such as when another list is shown.</summary>
    public void Drop()
    {
        foreach (var wanted in _waiting) _asked.Remove(wanted.File);
        _waiting.Clear();
    }

    Texture2D? Held(string file)
    {
        if (_held.TryGetValue(file, out var texture)) return texture;
        if (!File.Exists(file)) return null;
        using var image = Image.LoadFromFile(file);
        if (image is null || image.IsEmpty()) return null;
        return _held[file] = ImageTexture.CreateFromImage(image);
    }

    public override void _Process(double delta)
    {
        if (_drawing) return;
        if (_now is null)
        {
            if (Paused || _waiting.First is not { } first) return;
            _now = first.Value;
            _waiting.RemoveFirst();
            Read(_now);
            return;
        }
        if (_reading is { IsCompleted: false }) return;
        Draw(_now);
    }

    void Read(Wanted wanted)
    {
        _reading = null;
        try
        {
            string[] missing = wanted.Actors
                .Where(actor => !Godot.FileAccess.FileExists(ProjectPaths.ModelScene(actor))).ToArray();
            if (missing.Length == 0) return;
            string path = ManifestStore.LoadRequest(ProjectDir).Dump;
            if (_dump is null || _dumpPath != path) (_dump, _dumpPath) = (DumpFolder.Open(path), path);
            var dump = _dump;
            _reading = Task.Run(() => FieldLoader.LoadActors(dump, missing, animations: false));
        }
        catch (Exception ex)
        {
            _reading = Task.FromException<ImportedField>(ex);
        }
    }

    async void Draw(Wanted wanted)
    {
        _drawing = true;
        Node3D? shown = null;
        var models = new Dictionary<string, Node3D>(StringComparer.Ordinal);
        try
        {
            var read = _reading is null ? null : await _reading;
            foreach (string actor in wanted.Actors)
            {
                var found = read?.Actors.FirstOrDefault(item => item.Placement.Gyaml == actor);
                var model = found is not null ? ProjectEmitter.PreviewModel(found)
                    : ResourceLoader.Load<PackedScene>(ProjectPaths.ModelScene(actor))?.Instantiate<Node3D>();
                if (model is not null) models[actor] = model;
            }
            shown = models.Count > 0 ? wanted.Compose(models) : null;
            if (shown is null)
            {
                _blank.Add(wanted.File);
                return;
            }
            Prepare();
            _view!.AddChild(shown);
            if (!Frame(_camera!, shown))
            {
                _blank.Add(wanted.File);
                return;
            }
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
            if (!IsInstanceValid(this)) return;
            using var image = _view.GetTexture().GetImage();
            if (image is null || image.IsEmpty() || image.IsInvisible())
            {
                _blank.Add(wanted.File);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(wanted.File)!);
            if (image.SavePng(wanted.File) != Error.Ok) return;
            var texture = _held[wanted.File] = ImageTexture.CreateFromImage(image);
            if (_asked.TryGetValue(wanted.File, out var waiting))
                foreach (var done in waiting) done(texture);
        }
        catch (Exception ex)
        {
            _blank.Add(wanted.File);
            GD.PushWarning($"no picture for {string.Join(", ", wanted.Actors)}: {ex.Message}");
        }
        finally
        {
            // The ones composed into the picture are freed with it; the rest were not used.
            foreach (var model in models.Values)
                if (IsInstanceValid(model) && model != shown && model.GetParent() is null) model.Free();
            if (shown is not null && IsInstanceValid(shown))
            {
                shown.GetParent()?.RemoveChild(shown);
                shown.QueueFree();
            }
            _asked.Remove(wanted.File);
            _now = null;
            _reading = null;
            _drawing = false;
        }
    }

    void Prepare()
    {
        if (_view is not null) return;
        AddChild(_view = View(Edge, out _camera));
        _view.Msaa3D = Viewport.Msaa.Msaa4X;
    }

    /// <summary>A view with a clear ground and the light the pictures have, drawn when it is told to.</summary>
    internal static SubViewport View(int edge, out Camera3D camera)
    {
        var view = new SubViewport { Size = new Vector2I(edge, edge), OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White, AmbientLightEnergy = 0.5f,
            },
        });
        // A light from over the camera's shoulder, and a weaker one for the sides it leaves dark.
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40, 20, 0), LightEnergy = 1.2f });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20, -100, 0), LightEnergy = 0.5f });
        camera = new Camera3D { Fov = 30 };
        view.AddChild(camera);
        return view;
    }

    /// <summary>Points the camera at everything shown, from in front, to the side, and above, to fill the picture.</summary>
    internal static bool Frame(Camera3D camera, Node3D shown)
    {
        Aabb? all = null;
        var corners = new List<Vector3>();
        Walk(shown);
        if (all is not { } box) return false;
        var middle = box.GetCenter();
        float radius = Math.Max(box.Size.Length() / 2, 0.05f);
        var from = new Vector3(0.65f, 0.5f, 1).Normalized();
        var right = Vector3.Up.Cross(from).Normalized();
        var up = from.Cross(right);
        // Far enough back that every corner of every mesh is inside the view.
        float half = MathF.Tan(Mathf.DegToRad(camera.Fov) / 2);
        float distance = Math.Max(0.05f, corners.Max(corner =>
        {
            var at = corner - middle;
            return Math.Max(Math.Abs(at.Dot(right)), Math.Abs(at.Dot(up))) / half + at.Dot(from);
        })) * 1.05f;
        camera.Position = middle + from * distance;
        camera.LookAt(middle);
        camera.Near = Math.Max(0.01f, distance - radius * 1.5f);
        camera.Far = distance + radius * 1.5f;
        camera.Current = true;
        return true;

        void Walk(Node node)
        {
            if (node is MeshInstance3D { Mesh: not null } body)
            {
                // A far-away stand-in would be drawn over the model, and the model not at all from the camera's place.
                if (body.VisibilityRangeBegin > 0) body.Visible = false;
                else
                {
                    body.VisibilityRangeEnd = 0;
                    var own = body.Mesh.GetAabb();
                    for (int corner = 0; corner < 8; corner++)
                        corners.Add(body.GlobalTransform * own.GetEndpoint(corner));
                    var bounds = body.GlobalTransform * own;
                    all = all is { } had ? had.Merge(bounds) : bounds;
                }
            }
            foreach (var child in node.GetChildren()) Walk(child);
        }
    }
}
