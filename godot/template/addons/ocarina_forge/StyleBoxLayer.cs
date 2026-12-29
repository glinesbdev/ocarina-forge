using Godot;

namespace OcarinaForge.Generated;

/// <summary>One of the styles of <see cref="StyleBoxLayers"/>, with its place as a Control has one: anchors from 0 to 1, and px from them.
/// (It has a file of its own, since Godot finds a class by the name of its file.)</summary>
[Tool, GlobalClass]
public partial class StyleBoxLayer : Resource
{
    StyleBox? _box;
    float _scale = 1, _anchorLeft, _anchorTop, _anchorRight = 1, _anchorBottom = 1, _offsetLeft, _offsetTop, _offsetRight, _offsetBottom;

    [Export]
    public StyleBox? Box
    {
        get => _box;
        set
        {
            Follow(this, _box, false);
            _box = value;
            Follow(this, _box, true);
            EmitChanged();
        }
    }

    /// <summary>How large it is drawn: the corners of a picture's frame are else as large as the picture's dots.</summary>
    [Export(PropertyHint.Range, "0.05,4,0.001,or_greater")] public float Scale { get => _scale; set => Set(ref _scale, Math.Max(value, 0.01f)); }

    [ExportGroup("Anchors")]
    [Export(PropertyHint.Range, "0,1,0.001,or_less,or_greater")] public float AnchorLeft { get => _anchorLeft; set => Set(ref _anchorLeft, value); }
    [Export(PropertyHint.Range, "0,1,0.001,or_less,or_greater")] public float AnchorTop { get => _anchorTop; set => Set(ref _anchorTop, value); }
    [Export(PropertyHint.Range, "0,1,0.001,or_less,or_greater")] public float AnchorRight { get => _anchorRight; set => Set(ref _anchorRight, value); }
    [Export(PropertyHint.Range, "0,1,0.001,or_less,or_greater")] public float AnchorBottom { get => _anchorBottom; set => Set(ref _anchorBottom, value); }

    [ExportGroup("Offsets")]
    [Export(PropertyHint.None, "suffix:px")] public float OffsetLeft { get => _offsetLeft; set => Set(ref _offsetLeft, value); }
    [Export(PropertyHint.None, "suffix:px")] public float OffsetTop { get => _offsetTop; set => Set(ref _offsetTop, value); }
    [Export(PropertyHint.None, "suffix:px")] public float OffsetRight { get => _offsetRight; set => Set(ref _offsetRight, value); }
    [Export(PropertyHint.None, "suffix:px")] public float OffsetBottom { get => _offsetBottom; set => Set(ref _offsetBottom, value); }

    void Set(ref float field, float value)
    {
        field = value;
        EmitChanged();
    }

    /// <summary>Where it is on a box.</summary>
    internal Rect2 In(Rect2 rect)
    {
        var from = rect.Position + new Vector2(_anchorLeft * rect.Size.X + _offsetLeft, _anchorTop * rect.Size.Y + _offsetTop);
        var to = rect.Position + new Vector2(_anchorRight * rect.Size.X + _offsetRight, _anchorBottom * rect.Size.Y + _offsetBottom);
        return new Rect2(from, new Vector2(Math.Max(0, to.X - from.X), Math.Max(0, to.Y - from.Y)));
    }

    internal void Draw(Rid item, Rect2 rect)
    {
        if (_box is null || In(rect) is var at && !at.HasArea()) return;
        if (_scale == 1)
        {
            _box.Draw(item, at);
            return;
        }
        // (what a node draws stands from its own corner, so that is what the canvas is put back to)
        RenderingServer.CanvasItemAddSetTransform(item, new Transform2D(0, new Vector2(_scale, _scale), 0, at.Position));
        _box.Draw(item, new Rect2(Vector2.Zero, at.Size / _scale));
        RenderingServer.CanvasItemAddSetTransform(item, Transform2D.Identity);
    }

    /// <summary>Has a resource say that it changed when one in it does. (By the method's name, since a delegate would keep Godot from taking a new build of the project.)</summary>
    internal static void Follow(Resource outer, Resource? inner, bool on)
    {
        if (inner is null) return;
        var say = new Callable(outer, Resource.MethodName.EmitChanged);
        if (on == inner.IsConnected(Resource.SignalName.Changed, say)) return;
        if (on) inner.Connect(Resource.SignalName.Changed, say);
        else inner.Disconnect(Resource.SignalName.Changed, say);
    }
}
