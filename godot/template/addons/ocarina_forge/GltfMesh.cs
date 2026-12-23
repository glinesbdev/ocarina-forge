using Godot;
using OcarinaForge.Import;

namespace OcarinaForge.Generated;

/// <summary>Reads the author's glTF files, with Godot's own reader.</summary>
public static class GltfMesh
{
    /// <summary>
    /// A glTF's meshes as one OBJ (<see cref="ObjMesh"/>): each mesh placed by its nodes, in its rest pose, its triangles
    /// turned to OBJ's counter-clockwise (Godot's are clockwise from the front). A skinned mesh is placed as Godot draws it
    /// at its skeleton's rest (each vertex by its bones' rest and bind matrices, weighed), and keeps its bones by name and
    /// weights (<c>vw</c> lines) for the export to find in the actor's skeleton. A mesh with no skin, in a file with one,
    /// has no bones: it moves with the bone chosen for the mesh.
    /// </summary>
    public static (string Obj, string? Picture, string? Note) ToObj(string path)
    {
        var document = new GltfDocument();
        // (its pictures kept in memory: extracted, Godot would write them beside the file)
        var state = new GltfState { HandleBinaryImageMode = GltfState.HandleBinaryImageModeEnum.EmbedAsUncompressed };
        if (document.AppendFromFile(path, state) != Error.Ok) throw new InvalidOperationException($"{Path.GetFileName(path)} could not be read as glTF.");
        var root = document.GenerateScene(state);
        var positions = new List<Vec3>();
        var normals = new List<Vec3>();
        var uvs = new List<Vec2>();
        var triangles = new List<int>();
        var bones = new List<IReadOnlyList<(string Bone, double Weight)>>();
        bool skinned = false;
        // (the picture: the first material's albedo texture, else its colour; how many materials there were)
        Image? picture = null;
        Color? colour = null;
        var materials = new HashSet<Material>();
        static Transform3D Placed(Node node)
        {
            var transform = Transform3D.Identity;
            for (var at = node; at is not null; at = at.GetParent())
                if (at is Node3D spatial) transform = spatial.Transform * transform;
            return transform;
        }
        try
        {
            // (in the editor, a glTF's meshes come as importer meshes: each made the mesh it stands for, in its place)
            void Convert(Node node)
            {
                foreach (var child in node.GetChildren()) Convert(child);
                if (node is not ImporterMeshInstance3D { Mesh: { } importer } from || node.GetParent() is not { } parent) return;
                var made = new MeshInstance3D
                {
                    Name = from.Name, Transform = from.Transform, Mesh = importer.GetMesh(), Skin = from.Skin,
                    Skeleton = from.SkeletonPath,
                };
                foreach (var child in from.GetChildren()) child.Reparent(made, keepGlobalTransform: false);
                int at = from.GetIndex();
                parent.RemoveChild(from);
                parent.AddChild(made);
                parent.MoveChild(made, at);
                from.Free();
            }
            Convert(root);

            void Walk(Node node, Transform3D parent)
            {
                var transform = node is Node3D spatial ? parent * spatial.Transform : parent;
                if (node is MeshInstance3D { Mesh: { } mesh })
                    for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                    {
                        var arrays = mesh.SurfaceGetArrays(surface);
                        if (((MeshInstance3D)node).GetActiveMaterial(surface) is BaseMaterial3D material && materials.Add(material))
                        {
                            if (picture is null && material.AlbedoTexture?.GetImage() is { } image)
                            {
                                picture = (Image)image.Duplicate();
                                if (picture.IsCompressed()) picture.Decompress();
                                picture.Convert(Image.Format.Rgba8);
                            }
                            colour ??= material.AlbedoColor;
                        }
                        // Forge's own material of several pictures: its base picture stands for it.
                        else if (((MeshInstance3D)node).GetActiveMaterial(surface) is ShaderMaterial layered && materials.Add(layered)
                            && layered.GetShaderParameter("base_picture").As<Texture2D>()?.GetImage() is { } basePicture)
                        {
                            if (picture is null)
                            {
                                picture = (Image)basePicture.Duplicate();
                                if (picture.IsCompressed()) picture.Decompress();
                                picture.Convert(Image.Format.Rgba8);
                            }
                            var tint = layered.GetShaderParameter("base_tint").AsVector3();
                            colour ??= new Color(tint.X, tint.Y, tint.Z).LinearToSrgb();
                        }
                        if (mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(surface) != Mesh.PrimitiveType.Triangles) continue;
                        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                        int start = positions.Count;
                        var basis = transform.Basis.Inverse().Transposed();
                        // (a skin: each bind's bone name and its matrix at rest, from the skeleton's place in the file)
                        var instance = (MeshInstance3D)node;
                        var skeleton = instance.Skin is not null && !instance.Skeleton.IsEmpty
                            ? instance.GetNodeOrNull<Skeleton3D>(instance.Skeleton) : null;
                        var boneIds = skeleton is not null ? arrays[(int)Mesh.ArrayType.Bones].AsInt32Array() : [];
                        var boneWeights = skeleton is not null ? arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array() : [];
                        int per = vertices.Length > 0 && boneIds.Length == boneWeights.Length ? boneIds.Length / vertices.Length : 0;
                        var bindNames = new List<string>();
                        var bindMatrices = new List<Transform3D>();
                        if (skeleton is not null && per > 0)
                        {
                            var skin = instance.Skin!;
                            var at = Placed(skeleton);
                            for (int bind = 0; bind < skin.GetBindCount(); bind++)
                            {
                                string bindName = skin.GetBindName(bind);
                                int bone = bindName.Length > 0 ? skeleton.FindBone(bindName) : skin.GetBindBone(bind);
                                bindNames.Add(bone >= 0 && bone < skeleton.GetBoneCount() ? skeleton.GetBoneName(bone) : bindName);
                                bindMatrices.Add(bone >= 0 && bone < skeleton.GetBoneCount()
                                    ? at * skeleton.GetBoneGlobalRest(bone) * skin.GetBindPose(bind) : transform);
                            }
                            skinned = true;
                        }
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            var place = transform;
                            var weights = new List<(string, double)>();
                            if (bindNames.Count > 0)
                            {
                                // (the rest place, as Godot draws it: each bone's matrix, weighed)
                                var sum = new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero);
                                float total = 0;
                                for (int k = 0; k < per; k++)
                                {
                                    int bind = boneIds[i * per + k];
                                    float weight = boneWeights[i * per + k];
                                    if (weight <= 0 || bind < 0 || bind >= bindNames.Count) continue;
                                    var m = bindMatrices[bind];
                                    sum = new Transform3D(sum.Basis.X + m.Basis.X * weight, sum.Basis.Y + m.Basis.Y * weight,
                                        sum.Basis.Z + m.Basis.Z * weight, sum.Origin + m.Origin * weight);
                                    total += weight;
                                    weights.Add((bindNames[bind], weight));
                                }
                                if (total > 0)
                                    place = new Transform3D(sum.Basis.X / total, sum.Basis.Y / total, sum.Basis.Z / total, sum.Origin / total);
                            }
                            var p = place * vertices[i];
                            positions.Add(new Vec3(p.X, p.Y, p.Z));
                            var normalBasis = bindNames.Count > 0 ? place.Basis.Inverse().Transposed() : basis;
                            var n = i < normal.Length ? (normalBasis * normal[i]).Normalized() : Vector3.Up;
                            normals.Add(new Vec3(n.X, n.Y, n.Z));
                            uvs.Add(i < uv.Length ? new Vec2(uv[i].X, uv[i].Y) : new Vec2(0, 0));
                            bones.Add(weights);
                        }
                        int count = index.Length > 0 ? index.Length : vertices.Length;
                        for (int i = 0; i + 2 < count; i += 3)
                        {
                            int a = index.Length > 0 ? index[i] : i, b = index.Length > 0 ? index[i + 1] : i + 1,
                                c = index.Length > 0 ? index[i + 2] : i + 2;
                            triangles.AddRange([start + a, start + c, start + b]);
                        }
                    }
                foreach (var child in node.GetChildren()) Walk(child, transform);
            }
            Walk(root, Transform3D.Identity);
        }
        finally { root.Free(); }
        if (triangles.Count == 0) throw new InvalidOperationException($"{Path.GetFileName(path)} has no triangle meshes, so the mesh you had is kept. "
            + "Exporting from Blender with \"Selected Objects\", select the mesh as well as the armature.");
        string? png = null, note = null;
        if (picture is null && colour is { } plain && plain != Colors.White)
        {
            // (a material with a colour and no texture: a picture of that colour)
            picture = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            picture.Fill(plain);
        }
        if (picture is not null)
        {
            png = Path.Combine(Path.GetTempPath(), $"forge-picture-{Guid.NewGuid():N}.png");
            if (picture.SavePng(png) != Error.Ok) png = null;
            else if (materials.Count > 1)
                note = $" It has {materials.Count} materials: the mesh is painted with the first's picture, by its texture coordinates.";
        }
        return (ObjMesh.Write(positions, normals, uvs, triangles, $"Made by Ocarina Forge from {Path.GetFileName(path)}.",
            skinned ? bones : null), png, note);
    }
}
