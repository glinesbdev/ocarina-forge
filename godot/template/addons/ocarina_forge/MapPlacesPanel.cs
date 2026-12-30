using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Buttons that add to the open map what has no model: an exit, a start point, a trigger area, a sound and a lamp.</summary>
[Tool]
public partial class MapPlacesPanel : VBoxContainer
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    Label? _status;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        AddChild(new Label { Text = "Add to the open map" });
        Button("Exit", "A way out of this map that Link walks into: the exit with the box he walks into, the place he walks to and "
            + "the place his horse waits. Choose where it leads in the Inspector.", MethodName.AddExit);
        Button("Start point", "A place where Link arrives in this map. Name its node Start_ and a name, by which exits choose it.",
            MethodName.AddStart);
        Button("Trigger area", "A named box that starts something of your mod when Link walks into it or out of it.",
            MethodName.AddArea);
        Button("Sound", "One of your sounds, heard from a place in this map. Drag its file onto Stream in the Inspector.", MethodName.AddSound);
        Button("Lamp", "A light of the game's. Choose which in the Inspector, or change its colour and energy there.", MethodName.AddLamp);
        AddChild(_status = new Label { Name = "PlacesStatus", AutowrapMode = TextServer.AutowrapMode.WordSmart });
    }

    void Button(string text, string tip, StringName pressed)
    {
        var button = new Godot.Button { Name = $"Add {text}", Text = $"Add {text.ToLowerInvariant()}", TooltipText = tip };
        button.Connect(BaseButton.SignalName.Pressed, new Callable(this, pressed));
        AddChild(button);
    }

    void AddExit() => Add(MapPlaces.Exit(), MapGroups.Exits, "Added an exit where the middle of the view is. Choose where it leads in the "
        + "Inspector, then turn and move it as one: Link walks out toward Anchor_FieldDungeonEntranceGo, through the box (Trigger_Box).");

    void AddStart() => Add(MapPlaces.Start(), MapGroups.StartPoints, "Added a start point where the middle of the view is. Link looks along "
        + "its blue arrow (Z). Give its node a name after Start_, by which exits choose it.");

    void AddArea() => Add(MapPlaces.Area(), "TriggerAreas", "Added a trigger area where the middle of the view is. Name it for the place, and "
        + "size it with the handles of its Box.");

    void AddSound() => Add(PlacedSoundMaps.New(), "Sounds", "Added a sound where the middle of the view is. Drag one of your sound files "
        + "onto Stream in the Inspector.");

    void AddLamp() => Add(MapLightView.NewLamp(), MapLamps.Group, "Added a lamp where the middle of the view is. Choose its light in the Inspector, or change its colour and energy there.");

    void Add(Node3D node, string group, string done)
    {
        _status!.Text = MapPlaces.Add(node, group, UndoRedo) ?? done;
    }
}

/// <summary>Makes the nodes of what a map can be given that has no model, and puts them in the open map.</summary>
internal static class MapPlaces
{
    /// <summary>
    /// A new exit as the game's own stand: the exit itself 13 metres above the box, the horse's place behind it in the map and the
    /// place Link walks to before it, with the ground at the box. It looks along Z, into the map.
    /// </summary>
    public static Node3D Exit()
    {
        const float up = 13, back = 3.25f;
        var exit = Marker(NewExits.ExitPrefix + "New", MapGroups.Exit, 2);
        exit.Position = new Vector3(0, up, back);
        exit.SetMeta(MapEdits.ParametersMeta, MapEdits.ToVariant(NewExits.Settings()));
        var go = Marker(NewExits.AnchorPrefix + NewExits.Go, MapGroups.Anchor, 1);
        go.Position = new Vector3(0, -up, -4.3f - back);
        var horse = Marker(NewExits.AnchorPrefix + NewExits.Horse, MapGroups.Anchor, 1);
        horse.Position = new Vector3(0, -up, 8.25f - back);
        var box = Marker(NewExits.BoxPrefix + "Box", MapGroups.Trigger, 0.5f);
        // A metre of it is below the ground, for ground that is not level.
        box.Position = new Vector3(0, 1 - up, -back);
        box.Scale = new Vector3(5, 4, 4.5f);
        foreach (var part in new[] { go, horse, box }) exit.AddChild(part);
        return exit;
    }

    public static Node3D Start() => Marker(MapGroups.StartPrefix + "New", MapGroups.Start, 2);

    public static Node3D Area()
    {
        var area = ResourceLoader.Load<GDScript>(TriggerAreaMaps.Script).New().As<Area3D>();
        area.Name = "New area";
        var shape = new BoxShape3D { Size = area.GetScript().As<Script>().GetScriptConstantMap()["SIZE"].AsVector3() };
        area.AddChild(new CollisionShape3D { Name = "Box", Shape = shape, Position = new Vector3(0, shape.Size.Y / 2, 0) });
        return area;
    }

    static Marker3D Marker(string name, string kind, float extents)
    {
        var marker = new Marker3D { Name = name, GizmoExtents = extents };
        marker.SetMeta(MapGroups.MarkerMeta, kind);
        return marker;
    }

    /// <summary>
    /// Puts a node in the open map where the view looks, under the group of its kind, and selects it: one step to undo.
    /// Returns why it could not, or null.
    /// </summary>
    /// <param name="at">Where instead.</param>
    public static string? Add(Node3D node, string group, EditorUndoRedoManager? undo, Vector3? at = null)
    {
        if (AssetLibraryDock.OpenMap() is not { } map || undo is null)
        {
            node.Free();
            return "Open a map scene under maps/ first.";
        }
        var parent = map.GetNodeOrNull(group);
        node.Position += at ?? Middle(map) ?? Vector3.Zero;
        if (parent is Node3D moved) node.Transform = moved.GlobalTransform.AffineInverse() * node.Transform;
        undo.CreateAction($"Add {node.Name}", UndoRedo.MergeMode.Disable, map);
        if (parent is null) Put(map, parent = new Node3D { Name = group });
        Put(parent, node);
        undo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        return null;

        void Put(Node to, Node added)
        {
            undo.AddDoMethod(to, Node.MethodName.AddChild, added, true);
            undo.AddDoProperty(added, Node.PropertyName.Owner, map);
            foreach (var part in added.GetChildren()) undo.AddDoProperty(part, Node.PropertyName.Owner, map);
            undo.AddDoReference(added);
            undo.AddUndoMethod(to, Node.MethodName.RemoveChild, added);
        }
    }

    /// <summary>The ground in the middle of the 3D view, or a point before the camera when it looks at nothing.</summary>
    static Vector3? Middle(Node map)
    {
        if (EditorInterface.Singleton.GetEditorViewport3D(0).GetCamera3D() is not { } camera) return null;
        Vector3 from = camera.GlobalPosition, along = -camera.GlobalBasis.Z;
        return LibraryDrag.Ground(map, from, along, camera.Far) ?? from + along * 6;
    }
}
