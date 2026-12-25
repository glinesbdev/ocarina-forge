using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Lines in the 3D view from the selected actors to the actors they link to and the rails they follow. They are drawn
/// without a node, so the scene does not change, and only for what is selected, so a large map costs nothing.
/// </summary>
internal sealed class ActorLines : IDisposable
{
    readonly ArrayMesh _mesh = new();
    readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true,
        // None of the axes' colours, nor the selection's.
        AlbedoColor = new Color(0.95f, 0.45f, 0.95f),
    };
    Rid _instance;
    Vector3[] _ends = [];

    /// <summary>Draws the lines as they are now, or none.</summary>
    public void Show(IReadOnlyList<(Node3D From, Node3D To)> lines)
    {
        // One of them may have been deleted since.
        var there = lines.Where(line => GodotObject.IsInstanceValid(line.From) && line.From.IsInsideTree()
            && GodotObject.IsInstanceValid(line.To) && line.To.IsInsideTree()).ToList();
        Vector3[] ends = [.. there.SelectMany(line => new[] { line.From.GlobalPosition, End(line.From.GlobalPosition, line.To) })];
        if (ends.SequenceEqual(_ends)) return;
        _ends = ends;
        _mesh.ClearSurfaces();
        if (ends.Length == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = ends;
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        _mesh.SurfaceSetMaterial(0, _material);
        if (!_instance.IsValid)
            _instance = RenderingServer.InstanceCreate2(_mesh.GetRid(), there[0].From.GetWorld3D().Scenario);
    }

    /// <summary>An actor's own place, or the nearest point of a rail.</summary>
    static Vector3 End(Vector3 from, Node3D to) => to is Path3D { Curve.PointCount: > 0 } rail
        ? rail.ToGlobal(rail.Curve.GetClosestPoint(rail.ToLocal(from))) : to.GlobalPosition;

    public void Dispose()
    {
        if (_instance.IsValid) RenderingServer.FreeRid(_instance);
        _instance = default;
        _mesh.Dispose();
        _material.Dispose();
    }
}
