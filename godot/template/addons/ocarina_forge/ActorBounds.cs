using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>How large the actors are, as their models in the project have it. The game tells a mod nothing of it.</summary>
internal static class ActorBounds
{
    /// <summary>
    /// How far above the top of someone's model the game has what they say, in metres. (Measured on a picture of the game, with a
    /// Kokiri child of 1.19 m.)
    /// </summary>
    public const double OverHead = 0.18;

    /// <summary>The scene an actor's model is in, by its name: the game's, or one of the author's (<c>:Name</c>). Null when the project has none.</summary>
    public static string? SceneOf(string actor)
    {
        if (actor.Trim() is not { Length: > 0 } name) return null;
        string scene = Blocks.IsOwn(name, out string id) ? OwnActors.Scene(id) : ProjectPaths.ModelScene(name);
        return ResourceLoader.Exists(scene, "PackedScene") ? scene : null;
    }

    /// <summary>How high the highest point of a model is over the point it stands on, in metres, or null for one without a mesh.</summary>
    public static double? Top(string scene)
    {
        if (ResourceLoader.Load<PackedScene>(scene)?.Instantiate() is not { } model) return null;
        float? top = null;
        Walk(model, Transform3D.Identity);
        model.Free();
        return top;

        void Walk(Node node, Transform3D within)
        {
            if (node is Node3D { Visible: false }) return;
            // (where an actor is put in a map is the map's, and its size is its own)
            if (node is Node3D placed) within *= node == model ? new Transform3D(placed.Basis, Vector3.Zero) : placed.Transform;
            // (a far-away stand-in is not what is seen)
            if (node is MeshInstance3D { Mesh: { } mesh, VisibilityRangeBegin: 0 })
            {
                float end = (within * mesh.GetAabb()).End.Y;
                top = top is { } had ? Math.Max(had, end) : end;
            }
            foreach (var child in node.GetChildren()) Walk(child, within);
        }
    }
}
