using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class ModelEditsTests
{
    const string Scene = "res://models/Tree/Tree.tscn";

    static readonly string Generated = """
        [gd_scene format=3]

        [ext_resource type="Material" path="res://models/Tree/materials/Bark.tres" id="1_a"]
        [ext_resource type="ArrayMesh" path="res://models/Tree/meshes/Trunk_lod0.res" id="2_b"]
        [ext_resource type="ArrayMesh" path="res://models/Tree/meshes/Trunk_lod1.res" id="3_c"]
        [ext_resource type="Material" path="res://materials/water.tres" id="4_d"]

        [sub_resource type="Skin" id="Skin_1"]
        bind_count = 1

        [node name="Tree" type="Node3D" unique_id=1]
        metadata/ocarina_source = "Model/Tree.bfres"

        [node name="Skeleton" type="Skeleton3D" parent="." unique_id=2]
        bones/0/name = "Root"
        bones/0/position = Vector3(0, 0, 0)

        [node name="Trunk" type="MeshInstance3D" parent="Skeleton" unique_id=3]
        material_override = ExtResource("1_a")
        cast_shadow = 0
        mesh = ExtResource("2_b")
        skin = SubResource("Skin_1")
        skeleton = NodePath("..")
        visibility_range_end = 60.0

        [node name="Trunk_2" type="MeshInstance3D" parent="." unique_id=4]
        material_override = ExtResource("4_d")
        mesh = ExtResource("2_b")

        [node name="Trunk_lod1" type="MeshInstance3D" parent="." unique_id=5]
        material_override = ExtResource("1_a")
        mesh = ExtResource("3_c")

        [node name="AnimationPlayer" type="AnimationPlayer" parent="." unique_id=6]
        autoplay = &"Wait"
        """;

    [Fact]
    public void SaysNothingAboutAGeneratedModel() => Assert.Empty(Check(Generated));

    [Fact]
    public void ReportsAPartPastedFromAnotherModel()
    {
        string edited = Generated.Replace("[sub_resource", """
            [ext_resource type="Material" path="res://models/Room/materials/Gold.tres" id="8_x"]
            [ext_resource type="ArrayMesh" path="res://models/Room/meshes/TriForce_lod0.res" id="9_y"]

            [sub_resource
            """, StringComparison.Ordinal) + """


            [node name="TriForce" type="MeshInstance3D" parent="Skeleton" unique_id=7]
            transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0)
            material_override = ExtResource("8_x")
            mesh = ExtResource("9_y")
            """;
        string warning = Assert.Single(Check(edited));
        Assert.StartsWith(Scene + " has edits the mod does not include: ", warning);
        Assert.Contains("TriForce draws the mesh res://models/Room/meshes/TriForce_lod0.res", warning);
    }

    [Theory]
    [InlineData("cast_shadow = 0", "transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0)", "Trunk changed (transform)")]
    [InlineData("cast_shadow = 0", "visible = false", "Trunk changed (visible)")]
    [InlineData("name=\"Trunk_2\"", "name=\"Trunk2\"", "Trunk2 was added or renamed")]
    [InlineData("material_override = ExtResource(\"1_a\")\ncast", "cast", "Trunk has another material")]
    [InlineData("mesh = ExtResource(\"3_c\")", "mesh = SubResource(\"Box_1\")", "draws a mesh built in the editor")]
    [InlineData("type=\"AnimationPlayer\"", "type=\"OmniLight3D\"", "AnimationPlayer was added (OmniLight3D)")]
    [InlineData("bones/0/name = \"Root\"", "transform = Transform3D()", "the skeleton's transform changed")]
    public void ReportsAChange(string find, string replace, string reason)
    {
        string text = Generated.ReplaceLineEndings("\n");
        Assert.Contains(find, text);
        Assert.Contains(reason, Assert.Single(Check(text.Replace(find, replace, StringComparison.Ordinal))));
    }

    [Fact]
    public void ReportsARemovedPartAndShortensALongList()
    {
        string text = Generated.ReplaceLineEndings("\n");
        string without = text[..text.IndexOf("[node name=\"Trunk_lod1\"", StringComparison.Ordinal)];
        Assert.Contains("the node drawing Trunk_lod1.res was removed", Assert.Single(Check(without)));
        string many = text + string.Concat(Enumerable.Range(0, 6)
            .Select(i => $"\n\n[node name=\"Extra{i}\" type=\"Node3D\" parent=\".\"]"));
        Assert.Contains("; and 2 more", Assert.Single(Check(many)));
    }

    static List<string> Check(string scene)
    {
        string project = Path.Combine(Path.GetTempPath(), "forge-model-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = ProjectPaths.Disk(project, Scene);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, scene);
            var manifest = new ManifestDocument
            {
                Files =
                {
                    [Scene] = new ManifestEntry { Kind = "model" },
                    ["res://models/Tree/meshes/Trunk_lod0.res"] = new ManifestEntry { Kind = "mesh" },
                    ["res://models/Tree/meshes/Trunk_lod1.res"] = new ManifestEntry { Kind = "mesh" },
                },
            };
            return ModelEdits.Check(project, manifest);
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}
