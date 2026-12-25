using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

public static partial class ProjectEmitter
{
    static Material WriteMaterial(ModelJob job, ImportedPart part, Dictionary<string, Texture2D> textures,
        IReadOnlySet<string>? failedTextures)
    {
        string path = MaterialPath(job, part);
        if (LayeredMaterial(job, part, textures, failedTextures) is { } layered)
        {
            Save(layered, path);
            layered.SetPathCache(path);
            return layered;
        }
        var material = new StandardMaterial3D { Roughness = 0.85f, ResourceName = ProjectPaths.Safe(ProjectPlan.MaterialKey(part)) };
        if (!part.DoubleSided) material.CullMode = BaseMaterial3D.CullModeEnum.Back;
        else material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        if (part.Alpha == "mask")
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = (float)part.Cutoff;
        }
        else if (part.Alpha == "blend")
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        if (PictureOf(job, part.Texture, textures, failedTextures) is { } texture)
        {
            // Godot reads an albedo picture as sRGB by itself. AlbedoTextureForceSrgb would convert it a second time.
            material.AlbedoTexture = texture;
            // Godot takes a material's colour as sRGB and a vertex's as linear. The game's are both linear.
            if (part.Tint is { } tint) material.AlbedoColor = new Color((float)tint.X, (float)tint.Y, (float)tint.Z).LinearToSrgb();
            material.VertexColorUseAsAlbedo = part.VertexTint is not null;
            if (PictureOf(job, part.Metalness, textures, failedTextures) is { } metalness
                && PictureOf(job, part.Roughness, textures, failedTextures) is { } roughness)
            {
                material.Metallic = 1;
                material.MetallicTexture = metalness;
                material.Roughness = 1;
                material.RoughnessTexture = roughness;
            }
        }
        if (material.AlbedoTexture is null)
        {
            var (r, g, b) = FlatColour.For(part.Material, part.Texture);
            material.AlbedoColor = part.Hair is { } hair ? new Color((float)hair.X, (float)hair.Y, (float)hair.Z).LinearToSrgb() : new Color(r, g, b);
            material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
        }
        Save(material, path);
        material.SetPathCache(path);
        return material;
    }

    static Texture2D? PictureOf(ModelJob job, string name, Dictionary<string, Texture2D> textures, IReadOnlySet<string>? failedTextures)
    {
        if (name.Length == 0 || !job.TexturePaths.TryGetValue(name, out var path) || failedTextures?.Contains(path) == true
            || !ResourceLoader.Exists(path)) return null;
        if (!textures.TryGetValue(path, out var texture)) textures.Add(path, texture = LoadUncached<Texture2D>(path));
        return texture;
    }

    /// <summary>
    /// The material of a part that blends several pictures, or null when it has just one, is see-through, or misses a
    /// picture. It is then drawn with its base picture and tint alone.
    /// </summary>
    static ShaderMaterial? LayeredMaterial(ModelJob job, ImportedPart part, Dictionary<string, Texture2D> textures,
        IReadOnlySet<string>? failedTextures)
    {
        if (part.Mix is not { } mix || part.Alpha != "opaque" && (part.Alpha != "mask" || mix.Kind != MixKind.Covered)) return null;
        Texture2D? Picture(string name) => PictureOf(job, name, textures, failedTextures);
        if (Picture(part.Texture) is not { } basePicture || mix.Pictures.Any(name => Picture(name) is null)) return null;
        static Vector3 Colour(Vec3 value) => new((float)value.X, (float)value.Y, (float)value.Z);
        static Vector4 Four(Vec4 value) => new((float)value.X, (float)value.Y, (float)value.Z, (float)value.W);
        var material = new ShaderMaterial
        {
            Shader = LayeredShader(part.DoubleSided, part.Alpha == "mask"), ResourceName = ProjectPaths.Safe(ProjectPlan.MaterialKey(part)),
        };
        void Place(string name, UvTransform uv)
        {
            if (uv == UvTransform.Identity) return;
            material.SetShaderParameter(name + "_u", new Vector3((float)uv.Xu, (float)uv.Xv, (float)uv.X));
            material.SetShaderParameter(name + "_v", new Vector3((float)uv.Yu, (float)uv.Yv, (float)uv.Y));
        }
        material.SetShaderParameter("base_picture", basePicture);
        material.SetShaderParameter("base_tint", Colour(mix.BaseTint));
        Place("base", mix.BaseUv);
        if (Picture(mix.Over) is { } over)
        {
            material.SetShaderParameter(mix.UsesSecondUvs ? "use_cover" : "use_over", true);
            if (mix.Kind == MixKind.CoveredByPaint) material.SetShaderParameter("cover_by_paint", true);
            material.SetShaderParameter("over_picture", over);
            material.SetShaderParameter("over_tint", Colour(mix.OverTint));
            material.SetShaderParameter("blend", Four(mix.Blend));
            Place("over", mix.OverUv);
            foreach (var (name, picture) in new[] { ("base_height", mix.BaseHeight), ("over_height", mix.OverHeight) })
            {
                if (Picture(picture) is not { } height) continue;
                material.SetShaderParameter("use_" + name, true);
                material.SetShaderParameter(name, height);
                if (GroundPictures.Is(picture)) material.SetShaderParameter(name + "_in_alpha", true);
            }
        }
        if (mix.Kind == MixKind.BlendPatches)
        {
            material.SetShaderParameter("use_patches", true);
            material.SetShaderParameter("patch_first", Colour(mix.PatchFirst));
            material.SetShaderParameter("patch_second", Colour(mix.PatchSecond));
            material.SetShaderParameter("patch_edge", Four(mix.Patches));
        }
        if (Picture(mix.Noise) is { } noise)
        {
            material.SetShaderParameter("noise", noise);
            Place("noise", mix.NoiseUv);
            if (mix.Kind == MixKind.Painted) material.SetShaderParameter("use_paint", true);
            else
            {
                material.SetShaderParameter("use_dirt", true);
                material.SetShaderParameter("dirt_low", Colour(mix.DirtLow));
                material.SetShaderParameter("dirt_high", Colour(mix.DirtHigh));
                material.SetShaderParameter("dirt_levels", Four(mix.DirtLevels));
                material.SetShaderParameter("dirt_amount", (float)mix.DirtAmount);
            }
            if (mix.Kind == MixKind.BlendDirtEdges)
            {
                material.SetShaderParameter("use_dirt_edges", true);
                material.SetShaderParameter("edge_high", Colour(mix.EdgeHigh));
                material.SetShaderParameter("edge_low", Colour(mix.EdgeLow));
            }
        }
        return material;
    }

    /// <summary>Models that are kept from an earlier build refer to these, so every build makes sure of them.</summary>
    static void WriteLayeredShaders()
    {
        foreach (bool masked in new[] { false, true })
        {
            LayeredShader(doubleSided: false, masked);
            LayeredShader(doubleSided: true, masked);
        }
    }

    static readonly Dictionary<string, Shader> LayeredShaders = new(StringComparer.Ordinal);

    /// <summary>The project's shader for layered materials, written first when it is missing or from an older Forge.</summary>
    static Shader LayeredShader(bool doubleSided, bool masked)
    {
        string path = ProjectPaths.LayeredShader(doubleSided, masked), code = LayeredShaderText.Code(doubleSided, masked);
        string disk = ProjectSettings.GlobalizePath(path);
        bool written = File.Exists(disk) && File.ReadAllText(disk) == code;
        if (written && LayeredShaders.TryGetValue(path, out var known) && GodotObject.IsInstanceValid(known)) return known;
        if (!written) Save(new Shader { Code = code }, path);
        return LayeredShaders[path] = LoadUncached<Shader>(path);
    }

    static string MaterialPath(ModelJob job, ImportedPart part) =>
        ProjectPlan.UsesSharedWater(part, job.TexturePaths) ? ProjectPaths.WaterMaterial : job.MaterialPaths[ProjectPlan.MaterialKey(part)];

    static void WriteWater()
    {
        if (ResourceLoader.Exists(ProjectPaths.WaterMaterial)) return;
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.35f, 0.55f, 0.55f, 0.2f),
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.85f,
        };
        Save(material, ProjectPaths.WaterMaterial);
    }
}
