using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// A style made of others, one in front of the other, each with a place of its own: a frame of a picture on a box, with something in
/// the middle of its edge. It is for a theme or a node as any other style is, and Forge carries it over with a screen.
/// </summary>
[Tool, GlobalClass]
public partial class StyleBoxLayers : StyleBox
{
    Godot.Collections.Array<StyleBoxLayer> _layers = [];

    /// <summary>The first is at the back.</summary>
    [Export]
    public Godot.Collections.Array<StyleBoxLayer> Layers
    {
        get => _layers;
        set
        {
            foreach (var layer in _layers) StyleBoxLayer.Follow(this, layer, false);
            _layers = value ?? [];
            foreach (var layer in _layers) StyleBoxLayer.Follow(this, layer, true);
            EmitChanged();
        }
    }

    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        foreach (var layer in _layers) layer?.Draw(toCanvasItem, rect);
    }

    public override Rect2 _GetDrawRect(Rect2 rect) =>
        _layers.Where(layer => layer is not null).Aggregate(rect, (all, layer) => all.Merge(layer.In(rect)));
}
