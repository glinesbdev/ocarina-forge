using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Reads the meshes under a node of a shape's scene (<see cref="GearShapes"/>), where they are in the scene and with their materials.</summary>
internal static class GearMeshes
{
    /// <summary>The project's models are the game's.</summary>
    const string Games = "res://models/";

    /// <summary>Everything under it that is shown. The scene needs to be in no tree.</summary>
    public static List<GearSurface> Of(Node3D part, Node root, GearPaints paints, ICollection<string> said)
    {
        var surfaces = new List<GearSurface>();
        bool built = false, game = false;
        if (part.Visible) Walk(part, part.Transform);
        if (built) said.Add($"A CSG shape under {part.Name} is left out: select it and choose CSG > Bake Mesh Instance above the view.");
        if (game) said.Add($"A model of the game's is under {part.Name}, and is left out: a mod must not hold it. To look like another of the game's, choose it at Looks like.");
        return surfaces;

        void Walk(Node node, Transform3D at)
        {
            foreach (var child in node.GetChildren())
            {
                var place = at;
                if (child is Node3D placed)
                {
                    if (!placed.Visible) continue;
                    place = placed.TopLevel ? placed.Transform : at * placed.Transform;
                }
                if (child.SceneFilePath.StartsWith(Games, StringComparison.Ordinal)) { game = true; continue; }
                if (child is CsgShape3D) built = true;
                // (a stand-in for when it is far away would be in the same place)
                if (child is MeshInstance3D { Mesh: { } mesh } body && body.VisibilityRangeBegin <= 0)
                {
                    if (mesh.ResourcePath.StartsWith(Games, StringComparison.Ordinal)) game = true;
                    else for (int index = 0; index < mesh.GetSurfaceCount(); index++) if (Surface(body, mesh, index, place) is { } surface) surfaces.Add(surface);
                }
                Walk(child, place);
            }
        }

        GearSurface? Surface(MeshInstance3D body, Mesh mesh, int index, Transform3D at)
        {
            if (mesh is ArrayMesh made && made.SurfaceGetPrimitiveType(index) != Mesh.PrimitiveType.Triangles)
            {
                said.Add($"{body.Name} has lines or points, which are left out.");
                return null;
            }
            var arrays = mesh.SurfaceGetArrays(index);
            if (arrays.Count == 0 || arrays[(int)Mesh.ArrayType.Vertex].VariantType == Variant.Type.Nil) return null;
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] normals = Has(Mesh.ArrayType.Normal) ? arrays[(int)Mesh.ArrayType.Normal].AsVector3Array() : [];
            Vector2[] uvs = Has(Mesh.ArrayType.TexUV) ? arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() : [];
            float[] tangents = Has(Mesh.ArrayType.Tangent) ? arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array() : [];
            int[] indices = Has(Mesh.ArrayType.Index) ? arrays[(int)Mesh.ArrayType.Index].AsInt32Array() : [.. Enumerable.Range(0, points.Length - points.Length % 3)];
            if (indices.Length < 3) return null;
            bool mirrored = at.Basis.Determinant() < 0;
            // Godot's triangles are clockwise from the front, and the mod's the other way. One that is mirrored is turned already.
            if (!mirrored) for (int i = 0; i + 2 < indices.Length; i += 3) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
            var placed = points.Select(point => at * point).ToArray();
            if (normals.Length != points.Length)
            {
                // (flat ones, which no vertex can share)
                (placed, uvs) = ([.. indices.Select(i => placed[i])], uvs.Length == points.Length ? [.. indices.Select(i => uvs[i])] : []);
                (indices, tangents) = ([.. Enumerable.Range(0, placed.Length)], []);
                normals = new Vector3[placed.Length];
                for (int i = 0; i + 2 < placed.Length; i += 3)
                    normals[i] = normals[i + 1] = normals[i + 2] = Unit((placed[i + 1] - placed[i]).Cross(placed[i + 2] - placed[i]), Vector3.Up);
            }
            else if (!Mathf.IsZeroApprox(at.Basis.Determinant()))
            {
                var turned = at.Basis.Inverse().Transposed();
                normals = [.. normals.Select(normal => Unit(turned * normal, Vector3.Up))];
            }
            var paint = paints.Of(body.GetActiveMaterial(index), body.Name, out var scale, out var offset);
            var vertices = new WriteVertex[placed.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var normal = normals[i];
                var along = tangents.Length == vertices.Length * 4 ? at.Basis * new Vector3(tangents[i * 4], tangents[i * 4 + 1], tangents[i * 4 + 2]) : Vector3.Zero;
                along = Unit(along - normal * along.Dot(normal), Unit(normal.Cross(Math.Abs(normal.Y) < 0.9f ? Vector3.Up : Vector3.Right), Vector3.Right));
                var uv = uvs.Length == vertices.Length ? uvs[i] * scale + offset : Vector2.Zero;
                vertices[i] = new WriteVertex(Of3(placed[i]), Of3(normal), Of3(along), new Vec2(uv.X, uv.Y));
            }
            return new GearSurface(vertices, indices, paint);

            bool Has(Mesh.ArrayType kind) => arrays[(int)kind].VariantType != Variant.Type.Nil;
        }

        static Vec3 Of3(Vector3 v) => new(v.X, v.Y, v.Z);
        static Vector3 Unit(Vector3 v, Vector3 none) => v.LengthSquared() > 1e-12f ? v.Normalized() : none;
    }
}

/// <summary>Reads Godot's materials as what a thing of Link's can have: a colour, how rough it is, and how much it is metal.</summary>
/// <param name="said">Gets what of a material the mod does not have.</param>
internal sealed class GearPaints(ICollection<string> said)
{
    readonly Dictionary<Material, GearPaint> _read = [];
    readonly Dictionary<Texture2D, GearPicture?> _pictures = [];

    // (as Godot draws a mesh without a material)
    static readonly GearPaint Bare = new(null, (1, 1, 1), null, 0, 1, null, 0, 0);

    public GearPaint Of(Material? material, string on, out Vector2 scale, out Vector2 offset)
    {
        (scale, offset) = (Vector2.One, Vector2.Zero);
        if (material is null) return Bare;
        if (material is not BaseMaterial3D made)
        {
            if (_read.TryAdd(material, Bare)) said.Add($"{on} has a shader of yours, which the mod cannot have, so it is white: give it a StandardMaterial3D.");
            return Bare;
        }
        (scale, offset) = (new Vector2(made.Uv1Scale.X, made.Uv1Scale.Y), new Vector2(made.Uv1Offset.X, made.Uv1Offset.Y));
        if (_read.TryGetValue(made, out var known)) return known;
        var left = new List<string>();
        if (made.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) left.Add("what is see-through is solid");
        if (made.EmissionEnabled) left.Add("it does not glow");
        if (made.NormalEnabled && made.NormalTexture is not null) left.Add("its normal map is left out");
        if (made.VertexColorUseAsAlbedo) left.Add("colours painted on its corners are left out");
        if (made.Uv1Triplanar) left.Add("its picture is not laid on from three sides");
        if (made.CullMode != BaseMaterial3D.CullModeEnum.Back) left.Add("its back is not seen");
        if (left.Count > 0) said.Add($"{on} in the game: {string.Join(", ", left)}.");
        var colour = made.AlbedoColor;
        GearPicture? rough, metal;
        int roughOf, metalOf;
        if (made is OrmMaterial3D)
            (rough, roughOf, metal, metalOf) = (Picture(made.OrmTexture), 1, Picture(made.OrmTexture), 2);
        else
            (rough, roughOf, metal, metalOf) = (Picture(made.RoughnessTexture), (int)made.RoughnessTextureChannel, Picture(made.MetallicTexture), (int)made.MetallicTextureChannel);
        // (Godot's fifth channel is the grey of all, which a grey picture has in its first)
        var paint = new GearPaint(Picture(made.AlbedoTexture), (colour.R, colour.G, colour.B), rough, roughOf == 4 ? 0 : roughOf, made is OrmMaterial3D ? 1 : made.Roughness, metal, metalOf == 4 ? 0 : metalOf,
            made is OrmMaterial3D ? (made.OrmTexture is null ? 0 : 1) : made.Metallic);
        // (two materials that are alike share their part of the picture)
        return _read[made] = _read.Values.FirstOrDefault(other => other == paint) ?? paint;
    }

    GearPicture? Picture(Texture2D? texture)
    {
        if (texture is null) return null;
        if (_pictures.TryGetValue(texture, out var known)) return known;
        string path = texture.ResourcePath;
        if (path.StartsWith("res://textures/", StringComparison.Ordinal))
        {
            said.Add($"{path.GetFile()} is a picture of the game's, which a mod must not hold, so it is left out.");
            return _pictures[texture] = null;
        }
        // (the file itself has all its colours: what Godot made of it may be packed for the screen)
        using var read = path.GetExtension().ToLowerInvariant() is "png" or "jpg" or "jpeg" or "webp" or "tga" or "bmp" && Godot.FileAccess.FileExists(path) ? Image.LoadFromFile(ProjectSettings.GlobalizePath(path)) : null;
        using var image = read is { } whole && !whole.IsEmpty() ? (Image)whole.Duplicate() : texture.GetImage()?.Duplicate() as Image;
        if (image is null || image.IsEmpty() || image.IsCompressed() && image.Decompress() != Error.Ok)
        {
            said.Add($"The picture {(path.Length > 0 ? path.GetFile() : texture.ResourceName)} could not be read, so it is left out.");
            return _pictures[texture] = null;
        }
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        if (Math.Max(image.GetWidth(), image.GetHeight()) is var side && side > GearAtlas.MostAlone)
            image.Resize(Math.Max(image.GetWidth() * GearAtlas.MostAlone / side, 1), Math.Max(image.GetHeight() * GearAtlas.MostAlone / side, 1), Image.Interpolation.Lanczos);
        return _pictures[texture] = new GearPicture(image.GetData(), image.GetWidth(), image.GetHeight());
    }
}
