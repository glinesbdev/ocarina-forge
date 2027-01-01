using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Makes the author's own props (<see cref="OwnProps"/>) of their mesh files, and the scenes that show them in maps.</summary>
public static class PropMaker
{
    /// <summary>
    /// Makes a prop of an OBJ or glTF file, or gives the prop <paramref name="id"/> another mesh. A glTF goes through the
    /// Longshot builder where there is one that can, which lays several materials out on one picture; else Forge reads it, with
    /// its first material's picture. Returns the prop's id and what to tell the user.
    /// </summary>
    public static (string Id, string Said) Make(string project, string file, string? id)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"forge-prop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        string? picture = null, note = null;
        try
        {
            byte[] mesh;
            if (file.EndsWith(".obj", StringComparison.OrdinalIgnoreCase)) mesh = StaticMesh.Write(ObjMesh.Read(File.ReadAllText(file)));
            else
            {
                string builder = Builder(project), said = "";
                if (builder.Length > 0 && OwnProps.FromGltf(builder, file, folder, out said) is { } made) (mesh, picture) = made;
                else
                {
                    var read = GltfMesh.ToObj(file);
                    (picture, note) = (read.Picture, read.Note);
                    mesh = StaticMesh.Write(ObjMesh.Read(read.Obj));
                    if (note is not null)
                        note += builder.Length == 0 ? " With a Longshot builder (v4.3.0), Forge lays every material out on one picture."
                            : $" Longshot's builder could not read the file: {said}";
                }
            }
            id ??= OwnProps.NewId(project, Path.GetFileNameWithoutExtension(file));
            var geometry = OwnProps.Set(project, id, mesh, picture);
            WriteScene(project, id);
            var size = new Vec3(geometry.Max.X - geometry.Min.X, geometry.Max.Y, geometry.Max.Z - geometry.Min.Z);
            double largest = Math.Max(size.X, Math.Max(size.Y, size.Z));
            return (id, FormattableString.Invariant($"{geometry.Triangles:N0} triangles, {size.X:0.##} m wide, {size.Y:0.##} m high, {size.Z:0.##} m deep.")
                + (largest is > 20 or < 0.05 ? " Its size looks wrong for metres: check the file's units." : "")
                + (picture is null && OwnProps.Read(project, id).Pictures.Count == 0 ? " It has no picture, so it is plain grey: choose one." : "")
                + note);
        }
        finally
        {
            try { Directory.Delete(folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            // (Forge's own reader writes its picture beside the folder)
            if (picture is not null && File.Exists(picture)) File.Delete(picture);
        }
    }

    static string Builder(string project)
    {
        string set = BuilderSetting.Entered(project);
        return set.Length > 0 && LongshotBuilder.Has(set, OwnProps.Command) ? set
            : LongshotBuilder.Find(accept: found => LongshotBuilder.Has(found, OwnProps.Command))?.Program ?? "";
    }

    /// <summary>
    /// Writes the scene that stands for the prop in maps, with its pictures as they are now. The pictures are held in the mesh's
    /// own resource, so that the scene opens before the editor has imported them.
    /// </summary>
    public static void WriteScene(string project, string id)
    {
        var mesh = Keep($"res://{OwnProps.Folder}/{id}/{id}.mesh.res", File.ReadAllBytes(OwnProps.Disk(project, id, OwnProps.MeshFile)), slot => OwnProps.Disk(project, id, slot + ".png"));
        var root = new Node3D { Name = id };
        try
        {
            var body = new MeshInstance3D { Name = "Mesh", Mesh = mesh };
            root.AddChild(body);
            body.Owner = root;
            using var scene = new PackedScene();
            Check(scene.Pack(root), OwnProps.Scene(id));
            Check(ResourceSaver.Save(scene, OwnProps.Scene(id)), OwnProps.Scene(id));
        }
        finally { root.Free(); }
    }

    /// <summary>Keeps one of Longshot's meshes as Godot's, as it looks in the game.</summary>
    /// <param name="shown">Where.</param>
    /// <param name="pictures">The file of each of its pictures by its slot. One that is not there is plain.</param>
    internal static ArrayMesh Keep(string shown, byte[] file, Func<string, string> pictures)
    {
        var geometry = StaticMesh.Read(file);
        var (vertices, turns) = (geometry.Mesh.Vertices, geometry.Turns);
        var tangents = new float[vertices.Count * 4];
        for (int i = 0; i < vertices.Count; i++)
        {
            var t = vertices[i].Tangent;
            (tangents[i * 4], tangents[i * 4 + 1], tangents[i * 4 + 2]) = ((float)t.X, (float)t.Y, (float)t.Z);
            // (Godot's points up the picture, Longshot's down it)
            tangents[i * 4 + 3] = -turns[i];
        }
        // Godot's triangles are clockwise from the front.
        int[] indices = [.. geometry.Mesh.Indices];
        for (int i = 0; i + 2 < indices.Length; i += 3) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.Select(v => new Vector3((float)v.Position.X, (float)v.Position.Y, (float)v.Position.Z)).ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = vertices.Select(v => new Vector3((float)v.Normal.X, (float)v.Normal.Y, (float)v.Normal.Z)).ToArray();
        arrays[(int)Mesh.ArrayType.Tangent] = tangents;
        arrays[(int)Mesh.ArrayType.TexUV] = vertices.Select(v => new Vector2((float)v.Uv.U, (float)v.Uv.V)).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices;

        // (what Longshot gives a picture that is left out)
        var material = new StandardMaterial3D { Roughness = 0.6f, Metallic = 0 };
        if (Picture("basecolor") is { } colour) material.AlbedoTexture = colour;
        else material.AlbedoColor = Color.Color8(188, 188, 188);
        if (Picture("normal") is { } normal) (material.NormalEnabled, material.NormalTexture) = (true, normal);
        if (Picture("roughness") is { } rough) (material.Roughness, material.RoughnessTexture) = (1, rough);
        if (Picture("metallic") is { } metal) (material.Metallic, material.MetallicTexture) = (1, metal);
        // The mesh that open maps already show is changed itself: they would go on showing it if another took its place.
        var mesh = ResourceLoader.Exists(shown) ? ResourceLoader.Load(shown) as ArrayMesh : null;
        if (mesh is null)
        {
            mesh = new ArrayMesh();
            mesh.TakeOverPath(shown);
        }
        mesh.ClearSurfaces();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        Check(ResourceSaver.Save(mesh, shown, ResourceSaver.SaverFlags.Compress), shown);
        return mesh;

        ImageTexture? Picture(string slot)
        {
            string picture = pictures(slot);
            if (!File.Exists(picture)) return null;
            using var image = new Image();
            if (image.LoadPngFromBuffer(File.ReadAllBytes(picture)) != Error.Ok) return null;
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
    }

    static void Check(Error error, string file)
    {
        if (error != Error.Ok) throw new IOException($"{file} could not be written ({error}).");
    }
}
