using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Draws a sword or a shield of the author's for Link's bag, as the game has its own there: a sword leaning to the right, a shield from its front.</summary>
internal static class GearPortrait
{
    /// <summary>The picture and its shadow, or null when nothing is seen.</summary>
    /// <param name="body">The mesh, as Link holds it. It is freed.</param>
    public static async Task<(byte[] Icon, byte[] Shadow)?> Of(MeshInstance3D body, GearKind kind)
    {
        int side = GearIcon.Side(kind), drawn = side * GearIcon.Times;
        // (the edges come out soft as it is made smaller, each by how much of it is seen)
        var view = Thumbnails.View(drawn, out var camera);
        try
        {
            EditorInterface.Singleton.GetBaseControl().AddChild(view);
            view.AddChild(body);
            Aim(camera, body.Mesh.GetAabb(), kind);
            // Metal shows what is around it, and there is nothing: a plain sky, which the picture itself does not have.
            if (view.GetChildren().OfType<WorldEnvironment>().FirstOrDefault()?.Environment is { } around)
                (around.Sky, around.ReflectedLightSource) = (new Sky { SkyMaterial = new ProceduralSkyMaterial() }, Godot.Environment.ReflectionSource.Sky);
            view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            await view.ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
            if (!GodotObject.IsInstanceValid(view)) return null;
            using var image = view.GetTexture().GetImage();
            if (image is null || image.IsEmpty()) return null;
            image.Convert(Image.Format.Rgba8);
            return GearIcon.Made(image.GetData(), drawn, side);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(view))
            {
                if (GodotObject.IsInstanceValid(body) && body.GetParent() is null) body.Free();
                view.QueueFree();
            }
        }
    }

    /// <summary>Points the camera at its flat side, with the blade up, so that all of it is just in the picture.</summary>
    internal static void Aim(Camera3D camera, Aabb box, GearKind kind)
    {
        float lean = Mathf.DegToRad(kind == GearKind.Sword ? (float)GearIcon.Slant : 0);
        // (seen from +Y, what is at -X is on the right)
        var (right, up) = (Vector3.Left * Mathf.Cos(lean) + Vector3.Back * Mathf.Sin(lean), Vector3.Back * Mathf.Cos(lean) - Vector3.Left * Mathf.Sin(lean));
        var middle = box.GetCenter();
        float half = Enumerable.Range(0, 8).Max(corner => box.GetEndpoint(corner) - middle is var at ? Math.Max(Math.Abs(at.Dot(right)), Math.Abs(at.Dot(up))) : 0), deep = box.Size.Y / 2;
        camera.Projection = Camera3D.ProjectionType.Orthogonal;
        camera.Size = Math.Max(half * 2 * 1.04f, 0.01f);
        camera.Transform = new Transform3D(new Basis(right, up, Vector3.Up), middle + Vector3.Up * (deep + 1));
        (camera.Near, camera.Far) = (0.05f, deep * 2 + 2);
        camera.Current = true;
    }
}
