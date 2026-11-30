using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Models made in memory, to be looked at. Nothing is written into the project.</summary>
public static partial class ProjectEmitter
{
    /// <summary>The long edge of a preview's textures.</summary>
    const int PreviewTexture = 256;

    /// <summary>
    /// A node showing an actor's model as the dump has it, in its bind pose and nearest detail, or null when nothing of
    /// it is drawn.
    /// </summary>
    internal static Node3D? PreviewModel(FieldActor actor)
    {
        if (actor.Model is not { } model) return null;
        var drawn = model.Parts.Where(ProjectPaths.Drawn).ToArray();
        var near = drawn.Where(part => part.Lod == 0).ToArray();
        var textures = new Dictionary<string, Texture2D?>(StringComparer.Ordinal);
        var report = new LoadReport();
        var root = new Node3D();
        foreach (var part in near.Length > 0 ? near : drawn)
        {
            var material = new StandardMaterial3D { Roughness = 0.85f };
            material.CullMode = part.DoubleSided ? BaseMaterial3D.CullModeEnum.Disabled
                : BaseMaterial3D.CullModeEnum.Back;
            if (part.Alpha == "mask")
            {
                material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                material.AlphaScissorThreshold = (float)part.Cutoff;
            }
            else if (part.Alpha == "blend")
                material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            if (part.Texture.Length > 0 && actor.Textures.TryGetValue(part.Texture, out var image))
            {
                if (!textures.TryGetValue(part.Texture, out var texture))
                    textures.Add(part.Texture, texture = PreviewPicture(image, report));
                material.AlbedoTexture = texture;
                material.AlbedoTextureForceSrgb = image.Srgb;
            }
            if (material.AlbedoTexture is null)
            {
                var (r, g, b) = FlatColour.For(part.Material, part.Texture);
                material.AlbedoColor = new Color(r, g, b);
                material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
            }
            root.AddChild(new MeshInstance3D
            {
                Mesh = MakeMesh(part, reverseWinding: true),
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        if (root.GetChildCount() > 0) return root;
        root.Free();
        return null;
    }

    static Texture2D? PreviewPicture(CompressedTexture image, LoadReport report)
    {
        // A desktop graphics card may not sample ASTC, so it is unpacked.
        using var picture = image.Codec == GpuCodec.Astc
            ? AstcTranscode.Decode(image, report, PreviewTexture) : Picture(image, report);
        return picture is null ? null : ImageTexture.CreateFromImage(picture);
    }
}
