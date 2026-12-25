using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

public static partial class ProjectEmitter
{
    static void WriteGroundHeightMap(BakedFieldHeightMap ground, string banc, MapPaths paths)
    {
        var bytes = new byte[ground.Samples.Length * sizeof(float)];
        Buffer.BlockCopy(ground.Samples, 0, bytes, 0, bytes.Length);
        if (!BitConverter.IsLittleEndian)
        {
            for (int offset = 0; offset < bytes.Length; offset += sizeof(float))
                Array.Reverse(bytes, offset, sizeof(float));
        }
        int size = BakedFieldHeightMap.Size;
        var image = Image.CreateFromData(size, size, false, Image.Format.Rf, bytes);
        image.ResourceName = "Hyrule Field Baked Ground";
        image.SetMeta("world_origin_xz", new Vector2I(BakedFieldHeightMap.Origin, BakedFieldHeightMap.Origin));
        image.SetMeta("metres_per_sample", 1);
        image.SetMeta("source_banc", banc);
        Save(image, paths.GroundHeightMap, ResourceSaver.SaverFlags.Compress);
    }

    static Resource[] AddTerrain(Node3D map, ImportedField field, ImportedPart terrain, MapPaths paths)
    {
        string disk = ProjectSettings.GlobalizePath(paths.TerrainShader);
        Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
        RunJournal.Writing(disk);
        File.WriteAllText(disk, TerrainShaderText.Code);
        // Seen from its back, the ground would be lit as if the sun were under it.
        var mesh = MakeMesh(terrain, reverseWinding: true, flipV: true);
        Save(mesh, paths.TerrainMesh);
        mesh.SetPathCache(paths.TerrainMesh);
        var (material, shader) = TerrainMaterial(field, paths);
        Save(material, paths.TerrainMaterial);
        material.SetPathCache(paths.TerrainMaterial);
        var body = new TerrainAlbedo
        {
            Name = "Terrain",
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        map.AddChild(body);
        int triangles = terrain.Indices.Count / 3;
        int stride = triangles > 20000 ? triangles / 20000 : 1;
        var vertices = new Vector3[terrain.Positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            var point = terrain.Positions[i];
            vertices[i] = new Vector3((float)point.X, (float)point.Y, (float)point.Z);
        }
        var indices = new List<int>(Math.Min(triangles, 20000) * 3);
        for (int tri = 0; tri < triangles; tri += stride)
        {
            indices.Add(terrain.Indices[tri * 3]);
            indices.Add(terrain.Indices[tri * 3 + 1]);
            indices.Add(terrain.Indices[tri * 3 + 2]);
        }
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(vertices, indices.ToArray());
        Save(occluder, paths.TerrainOccluder);
        occluder.SetPathCache(paths.TerrainOccluder);
        map.AddChild(new OccluderInstance3D { Name = "TerrainOccluder", Occluder = occluder });
        return shader is null ? [mesh, material, occluder] : [mesh, material, occluder, shader];
    }

    static (Material Material, Shader? Shader) TerrainMaterial(ImportedField field, MapPaths paths)
    {
        var images = new Godot.Collections.Array<Image>();
        for (int i = 0; i < field.TerrainAlbedo.Count; i++)
        {
            var picture = Picture(field.TerrainAlbedo[i], field.Report);
            if (picture is null)
            {
                images.Clear();
                break;
            }
            images.Add(picture);
        }
        if (images.Count > 0)
        {
            var uniform = UniformLayers(images);
            if (uniform.Count == images.Count && SaveLayers(uniform, paths))
            {
                var shader = new Shader { Code = TerrainShaderText.Code };
                shader.SetPathCache(paths.TerrainShader);
                return (new ShaderMaterial { Shader = shader }, shader);
            }
            field.Report.AddReason("terrain texture array was rejected");
        }
        return (new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.38f, 0.22f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1,
        }, null);
    }

    /// <summary>
    /// Every terrain layer becomes RGBA8 at one size. Mips are rebuilt when the array is created,
    /// because a PNG stores the base level. The array itself is not saved: <c>ResourceSaver</c>
    /// writes a <c>Texture2DArray</c> whose images are null on the next load.
    /// </summary>
    static Godot.Collections.Array<Image> UniformLayers(Godot.Collections.Array<Image> images)
    {
        var prepared = new List<Image>();
        foreach (var source in images)
        {
            var copy = (Image)source.Duplicate();
            if (copy.IsCompressed()) copy.Decompress();
            if (copy.GetFormat() != Image.Format.Rgba8) copy.Convert(Image.Format.Rgba8);
            if (copy.GetWidth() <= 0 || copy.GetHeight() <= 0) continue;
            prepared.Add(copy);
        }
        var uniform = new Godot.Collections.Array<Image>();
        if (prepared.Count == 0) return uniform;
        int width = prepared.Max(image => image.GetWidth());
        int height = prepared.Max(image => image.GetHeight());
        width = Math.Clamp(width, 4, 1024);
        height = Math.Clamp(height, 4, 1024);
        foreach (var image in prepared)
        {
            if (image.GetWidth() != width || image.GetHeight() != height)
                image.Resize(width, height, Image.Interpolation.Lanczos);
            if (image.HasMipmaps()) image.ClearMipmaps();
            uniform.Add(image);
        }
        return uniform;
    }

    static bool SaveLayers(Godot.Collections.Array<Image> layers, MapPaths paths)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            string disk = ProjectSettings.GlobalizePath(paths.TerrainLayer(i));
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            RunJournal.Writing(disk);
            if (layers[i].SavePng(disk) != Error.Ok) return false;
        }
        return true;
    }
}
