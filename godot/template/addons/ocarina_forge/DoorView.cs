using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shows the locks and bars of the doors a map adds, as the export builds them. They are drawn without a node: the scene has the door alone,
/// so nothing of them is selected, saved or exported twice.
/// </summary>
[Tool]
internal partial class DoorView : Node
{
    /// <summary>One lock, or one side's bars.</summary>
    /// <param name="Offset">Where it is from the door.</param>
    sealed record Piece(Node3D Door, string Actor, Transform3D Offset)
    {
        public List<(Rid Instance, Transform3D Within)> Drawn { get; } = [];
        public Transform3D At { get; set; }
        public bool Visible { get; set; } = true;
    }

    readonly List<Piece> _pieces = [];
    readonly Dictionary<string, List<(Mesh Mesh, Transform3D Within, Material?[] Materials)>> _models = new(StringComparer.Ordinal);
    readonly HashSet<string> _tried = new(StringComparer.Ordinal);
    bool _waits;

    /// <summary>How many locks and bars are drawn, for the tests: the scene has nothing to count.</summary>
    public int Count => _pieces.Count;

    /// <summary>Where the pieces of a door are drawn.</summary>
    public Godot.Collections.Array<Transform3D> Places(Node3D door) => [.. _pieces.Where(piece => piece.Door == door).Select(piece => piece.At)];

    public void SceneOpened(Node _) => Follow();

    /// <summary>Something was changed, done or undone.</summary>
    public void Follow()
    {
        if (_waits) return;
        _waits = true;
        Callable.From(Look).CallDeferred();
    }

    void Look()
    {
        _waits = false;
        if (!IsInsideTree()) return;
        var wanted = new List<Piece>();
        try
        {
            if (EditorInterface.Singleton.GetEditedSceneRoot() is { } scene)
                foreach (var door in PlacedDoor.In(scene)) wanted.AddRange(Pieces(door));
        }
        // (the Inspector says what is wrong with the dump, or with the door)
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException) { wanted.Clear(); }
        if (wanted.SequenceEqual(_pieces, Same.As)) return;
        Close();
        Import([.. wanted.Select(piece => piece.Actor).Distinct().Where(actor => !_models.ContainsKey(actor) && _tried.Add(actor) && !ResourceLoader.Exists(ProjectPaths.ModelScene(actor)))]);
        foreach (var piece in wanted) Draw(piece);
    }

    static IEnumerable<Piece> Pieces(PlacedDoor door)
    {
        if (door.Plan is not { } plan) yield break;
        var half = new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        foreach (var part in plan.Parts.Where(part => part.Shown))
        {
            var at = new Transform3D(Basis.FromScale(new Vector3(part.Scale[0], part.Scale[1], part.Scale[2])), Vector3.Zero);
            if (part.Round) at = half * at;
            at = new Transform3D(Basis.Identity, new Vector3(part.At[0], part.At[1], part.At[2])) * at;
            yield return new Piece(door.Node, part.Actor, plan.Turned ? half * at : at);
        }
    }

    /// <summary>The locks' and bars' models come into the project with the first door that has them.</summary>
    static void Import(List<string> actors)
    {
        if (actors.Count == 0) return;
        try { ProjectEmitter.ImportActors(actors); }
        // (while maps are being added nothing can be: plain shapes do)
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException or UnauthorizedAccessException) { }
    }

    void Draw(Piece piece)
    {
        _pieces.Add(piece);
        var scenario = piece.Door.GetWorld3D().Scenario;
        (piece.At, piece.Visible) = (piece.Door.GlobalTransform * piece.Offset, piece.Door.IsVisibleInTree());
        foreach (var (mesh, within, materials) in Model(piece.Actor))
        {
            var instance = RenderingServer.InstanceCreate2(mesh.GetRid(), scenario);
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] is { } material) RenderingServer.InstanceSetSurfaceOverrideMaterial(instance, i, material.GetRid());
            RenderingServer.InstanceSetTransform(instance, piece.At * within);
            RenderingServer.InstanceSetVisible(instance, piece.Visible);
            piece.Drawn.Add((instance, within));
        }
    }

    List<(Mesh Mesh, Transform3D Within, Material?[] Materials)> Model(string actor)
    {
        if (_models.TryGetValue(actor, out var known)) return known;
        string path = ProjectPaths.ModelScene(actor);
        var found = new List<(Mesh, Transform3D, Material?[])>();
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path)?.Instantiate() is { } model)
        {
            Walk(model, Transform3D.Identity);
            model.Free();
        }
        if (found.Count > 0) return _models[actor] = found;
        // Without its model: a plate for a lock, and a see-through one for bars.
        bool held = DungeonDoors.IsLock(actor);
        var plain = new BoxMesh
        {
            Size = held ? new Vector3(0.6f, 0.6f, 0.3f) : new Vector3(2, 2.4f, 0.06f),
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.65f, 0.2f, held ? 1 : 0.5f), Transparency = held ? BaseMaterial3D.TransparencyEnum.Disabled : BaseMaterial3D.TransparencyEnum.Alpha },
        };
        return [(plain, new Transform3D(Basis.Identity, new Vector3(0, held ? 1.1f : 1.2f, 0)), [])];

        void Walk(Node at, Transform3D above)
        {
            var here = at is Node3D { } spatial && at != model ? above * spatial.Transform : above;
            if (at is MeshInstance3D { Visible: true, Mesh: { } mesh } shown)
                found.Add((mesh, here, [.. Enumerable.Range(0, mesh.GetSurfaceCount()).Select(shown.GetSurfaceOverrideMaterial)]));
            foreach (var child in at.GetChildren()) Walk(child, here);
        }
    }

    /// <summary>They go where the door is moved to, and are out of sight with it.</summary>
    public override void _Process(double delta)
    {
        foreach (var piece in _pieces)
        {
            bool there = IsInstanceValid(piece.Door) && piece.Door.IsInsideTree(), visible = there && piece.Door.IsVisibleInTree();
            if (visible != piece.Visible)
            {
                piece.Visible = visible;
                foreach (var (instance, _) in piece.Drawn) RenderingServer.InstanceSetVisible(instance, visible);
            }
            if (!there || piece.Door.GlobalTransform * piece.Offset is var at && at == piece.At) continue;
            piece.At = piece.Door.GlobalTransform * piece.Offset;
            foreach (var (instance, within) in piece.Drawn) RenderingServer.InstanceSetTransform(instance, piece.At * within);
        }
    }

    public void Close()
    {
        foreach (var (instance, _) in _pieces.SelectMany(piece => piece.Drawn)) RenderingServer.FreeRid(instance);
        _pieces.Clear();
    }

    public override void _ExitTree() => Close();

    sealed class Same : IEqualityComparer<Piece>
    {
        public static readonly Same As = new();
        public bool Equals(Piece? one, Piece? other) => one!.Door == other!.Door && one.Actor == other.Actor && one.Offset == other.Offset && IsInstanceValid(one.Door);
        public int GetHashCode(Piece piece) => piece.Actor.GetHashCode(StringComparison.Ordinal);
    }
}

/// <summary>An arrow on the floor through the selected door, to where it leads, with the word for that side. Drawn without a node, as <see cref="ActorLines"/>.</summary>
internal sealed class DoorArrow : IDisposable
{
    readonly ArrayMesh _arrow = new();
    readonly TextMesh _word;
    readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        AlbedoColor = new Color(0.95f, 0.45f, 0.95f),
    };
    Rid _arrowDrawn, _wordDrawn;
    bool _shown;

    public DoorArrow()
    {
        const float shaft = 0.12f, head = 0.35f, from = -1.6f, neck = 1.5f, tip = 2.1f;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[]
        {
            new(-shaft, 0, from), new(shaft, 0, from), new(shaft, 0, neck), new(-shaft, 0, from), new(shaft, 0, neck), new(-shaft, 0, neck), new(-head, 0, neck), new(head, 0, neck), new(0, 0, tip),
        };
        _arrow.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _arrow.SurfaceSetMaterial(0, _material);
        _word = new TextMesh { Text = "behind", FontSize = 48, PixelSize = 0.008f, Depth = 0, Material = _material };
    }

    /// <summary>Draws it at a door as that stands now, or nowhere.</summary>
    public void Show(PlacedDoor? door)
    {
        bool shown = door is not null && GodotObject.IsInstanceValid(door.Node) && door.Node.IsInsideTree() && door.Node.IsVisibleInTree();
        if (shown)
        {
            if (!_arrowDrawn.IsValid)
            {
                var scenario = door!.Node.GetWorld3D().Scenario;
                _arrowDrawn = RenderingServer.InstanceCreate2(_arrow.GetRid(), scenario);
                _wordDrawn = RenderingServer.InstanceCreate2(_word.GetRid(), scenario);
            }
            var floor = door!.Node.GlobalTransform * new Transform3D(Basis.Identity, door.Middle + new Vector3(0, 0.05f, 0));
            RenderingServer.InstanceSetTransform(_arrowDrawn, floor);
            // Flat on the floor, to be read by one who stands in front.
            var flat = new Basis(Vector3.Up, Mathf.Pi) * new Basis(Vector3.Right, -Mathf.Pi / 2);
            RenderingServer.InstanceSetTransform(_wordDrawn, floor * new Transform3D(flat, new Vector3(0, 0, 2.5f)));
        }
        if (shown == _shown || !_arrowDrawn.IsValid) return;
        _shown = shown;
        RenderingServer.InstanceSetVisible(_arrowDrawn, shown);
        RenderingServer.InstanceSetVisible(_wordDrawn, shown);
    }

    public void Dispose()
    {
        if (_arrowDrawn.IsValid) RenderingServer.FreeRid(_arrowDrawn);
        if (_wordDrawn.IsValid) RenderingServer.FreeRid(_wordDrawn);
        (_arrowDrawn, _wordDrawn) = (default, default);
        _arrow.Dispose();
        _word.Dispose();
        _material.Dispose();
    }
}
