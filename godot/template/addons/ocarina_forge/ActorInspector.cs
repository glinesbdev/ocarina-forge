using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shows what the game knows of the selected placed actors at the top of Godot's Inspector: what they are, what they
/// hold, when they are there, what they are linked to and their parameters (<see cref="ActorSettings"/>).
/// </summary>
[Tool]
internal partial class ActorInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => Actors(@object).Any();

    public override void _ParseBegin(GodotObject @object) =>
        AddCustomControl(new ActorInspectorPanel { UndoRedo = UndoRedo, Actors = [.. Actors(@object)] });

    /// <summary>The placed actors among what the Inspector shows. For several nodes that is an object of Godot's own.</summary>
    /// <remarks>Godot asks about nothing at all too, for each value of a JSON file it shows.</remarks>
    static IEnumerable<Node> Actors(GodotObject? shown) => shown switch
    {
        null => [],
        Node node => ActorSettings.IsPlaced(node) || ActorSettings.OwnIdOf(node) is not null ? [node] : [],
        _ when shown.GetClass() == "MultiNodeEdit" =>
            EditorInterface.Singleton.GetSelection().GetSelectedNodes().Where(ActorSettings.IsPlaced),
        _ => [],
    };
}

/// <summary>The rows of placed actors, and the lines in the 3D view to what they are linked to.</summary>
[Tool]
internal partial class ActorInspectorPanel : FieldsPanel
{
    public Node[] Actors { get; set; } = [];

    readonly ActorSettings _settings = new();
    IReadOnlyList<(Node3D From, Node3D To)> _connected = [];
    ActorLines? _lines;
    DoorArrow? _arrow;

    protected override FieldSettings Settings => _settings;
    protected override string About => "This actor's settings";

    protected override void Open() => _settings.Edit(Actors);

    /// <summary>The 3D view's lines follow what they join as it is moved.</summary>
    public override void _Process(double delta)
    {
        _lines?.Show(_connected);
        _arrow?.Show(_settings.Door);
        // What its day needs is read in the background.
        if (_settings.DayArrived()) Later();
    }

    protected override void Shown()
    {
        _connected = _settings.Connected();
        if (_connected.Count > 0) _lines ??= new ActorLines();
        _lines?.Show(_connected);
        if (_settings.Door is not null) _arrow ??= new DoorArrow();
        _arrow?.Show(_settings.Door);
    }

    protected override void Closed()
    {
        _arrow?.Dispose();
        _arrow = null;
        _lines?.Dispose();
        _lines = null;
    }
}
