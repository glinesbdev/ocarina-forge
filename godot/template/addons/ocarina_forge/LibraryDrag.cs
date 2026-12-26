using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Dragging out of the Game Library into the 3D view. While something of the library is dragged, one of these lies over
/// each 3D view and takes the drop. Godot's own drop of a scene file is not used: it needs the model to be in the project
/// before the drag begins, it puts the node under whatever is selected, such as another actor, and it knows no buildings.
/// </summary>
[Tool]
public partial class LibraryDrag : Control
{
    /// <summary>What the drag data's <c>type</c> says, so that only these controls take it.</summary>
    const string Type = "ocarina_forge_library";
    /// <summary>As Godot's own drop: how far away the ground plane may be, when there is no mesh under the mouse.</summary>
    const float FarthestGround = 50;

    /// <summary>The 3D view this one lies over, and the control that shows it.</summary>
    SubViewport? _view;
    Control? _holder;
    Action<Func<double, Vector3>>? _drop;

    /// <summary>Begins the drag of a list's item: what the list's drag function returns.</summary>
    /// <param name="status">Says what happens.</param>
    /// <param name="place">Places it. It is given the point under the mouse, for how far off it is wanted when nothing is there.</param>
    public static Variant Start(ItemList from, int index, string name, Label status, Action<Func<double, Vector3>> place)
    {
        if (AssetLibraryDock.OpenMap() is not { } map)
        {
            status.Text = $"Open a map scene under maps/, then drag {name} into it.";
            return default;
        }
        var shown = new HBoxContainer();
        if (from.GetItemIcon(index) is { } picture)
            shown.AddChild(new TextureRect
            {
                Texture = picture, CustomMinimumSize = new Vector2(ForgeUi.Px(48), ForgeUi.Px(48)),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            });
        shown.AddChild(new Label { Text = name });
        from.SetDragPreview(shown);
        for (int i = 0; i < 4; i++)
        {
            var view = EditorInterface.Singleton.GetEditorViewport3D(i);
            if (view?.GetParent() is not Control { } holder || !holder.IsVisibleInTree()) continue;
            var area = new LibraryDrag { Name = "LibraryDrop", _view = view, _holder = holder, _drop = Drop };
            EditorInterface.Singleton.GetBaseControl().AddChild(area);
            area.Follow();
        }
        return new Godot.Collections.Dictionary { ["type"] = Type, ["name"] = name };

        void Drop(Func<double, Vector3> point)
        {
            status.Text = $"Importing {name}. The editor waits until it finishes.";
            // After the drop has ended, which an import would hold up.
            Callable.From(() => { if (AssetLibraryDock.OpenMap() == map) place(point); }).CallDeferred();
        }
    }

    /// <summary>The view can change its size during the drag, when what a press on the list shows makes the dock wider.</summary>
    void Follow()
    {
        if (_holder is null || !IsInstanceValid(_holder)) return;
        GlobalPosition = _holder.GlobalPosition;
        Size = _holder.Size;
    }

    public override void _Process(double delta) => Follow();

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd) return;
        Visible = false;
        QueueFree();
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().GetValueOrDefault("type").AsString() == Type
        && AssetLibraryDock.OpenMap() is not null;

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (_view?.GetCamera3D() is not { } camera || AssetLibraryDock.OpenMap() is not { } map) return;
        // The view can be drawn smaller than it is shown (Half Resolution).
        var at = atPosition * (_view.Size / Size);
        Vector3 from = camera.ProjectRayOrigin(at), along = camera.ProjectRayNormal(at);
        // Where it was let go: an import takes a moment, and the view may be turned meanwhile.
        var ground = Ground(map, from, along, camera.Far)
            ?? (new Plane(Vector3.Up, 0).IntersectsRay(from, along) is { } plane && from.DistanceTo(plane) <= FarthestGround
                ? plane : null);
        _drop?.Invoke(away => ground ?? from + along * (float)away);
    }

    /// <summary>The nearest point of the map's meshes along a ray. The game's maps show their ground with meshes.</summary>
    internal static Vector3? Ground(Node map, Vector3 from, Vector3 along, float far)
    {
        float nearest = far;
        Vector3? found = null;
        foreach (var node in map.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false))
        {
            // A far-away stand-in is not what the camera shows.
            if (node is not MeshInstance3D { VisibilityRangeBegin: 0 } body || !body.IsVisibleInTree()) continue;
            var into = body.GlobalTransform.AffineInverse();
            Vector3 start = into * from, end = into * (from + along * nearest);
            var box = body.GetAabb();
            if (!box.HasPoint(start) && !box.IntersectsSegment(start, end)) continue;
            // The mesh keeps its triangles, which the editor needs for clicks on it too.
            if (body.Mesh?.GenerateTriangleMesh() is not { } triangles) continue;
            var hit = triangles.IntersectSegment(start, end);
            if (hit.Count == 0) continue;
            var point = body.GlobalTransform * hit["position"].AsVector3();
            if (from.DistanceTo(point) is var distance && distance >= nearest) continue;
            (nearest, found) = (distance, point);
        }
        return found;
    }
}
