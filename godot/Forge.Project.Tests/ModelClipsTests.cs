using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class ModelClipsTests
{
    const string Scene = "res://models/Npc_A/Npc_A.tscn", Library = "res://models/Npc_A/animations.res";
    const string Resource = "[ext_resource type=\"AnimationLibrary\" path=\"" + Library + "\" id=\"17_k65pi\"]\n";
    const string Own = "[ext_resource type=\"AnimationLibrary\" uid=\"uid://b1\" path=\"res://animations/Npc_A.tres\" id=\"18_aa\"]\n";
    const string Game = "libraries/ = ExtResource(\"17_k65pi\")\n", Mod = "libraries/mod = ExtResource(\"18_aa\")\n";

    static string Text(string resources, string libraries) =>
        "[gd_scene format=3]\n\n[ext_resource type=\"ArrayMesh\" path=\"res://models/Npc_A/meshes/Body_lod0.res\" id=\"1_a\"]\n"
        + resources + "\n[node name=\"Npc_A\" type=\"Node3D\"]\n\n[node name=\"AnimationPlayer\" type=\"AnimationPlayer\" parent=\".\"]\n"
        + "deterministic = true\n" + libraries + "\n[node name=\"Body\" type=\"MeshInstance3D\" parent=\".\"]\nmesh = ExtResource(\"1_a\")\n";

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void TheGamesClipsGoAndEverythingElseStays(string line)
    {
        Assert.Equal(Library, ModelClips.LibraryOf(Scene));
        Assert.Equal(Text(Own, Mod).ReplaceLineEndings(line),
            ModelClips.Without(Text(Resource + Own, Game + Mod).ReplaceLineEndings(line), Library));
    }

    [Fact]
    public void ASceneWithoutThemIsLeftAlone()
    {
        Assert.Null(ModelClips.Without(Text("", ""), Library));
        Assert.Null(ModelClips.Without(Text("", "libraries/ = SubResource(\"AnimationLibrary_x\")\n"), Library));
        // Another library in the place of the game's is a person's.
        Assert.Null(ModelClips.Without(Text(Own, "libraries/ = ExtResource(\"18_aa\")\n"), Library));
        // Still used under another name: only the player's game clips go.
        Assert.Equal(Text(Resource, "libraries/copy = ExtResource(\"17_k65pi\")\n"),
            ModelClips.Without(Text(Resource, Game + "libraries/copy = ExtResource(\"17_k65pi\")\n"), Library));
    }

    [Fact]
    public void ItIsDoneOnceForAProject()
    {
        string project = Path.Combine(Path.GetTempPath(), "forge-clips-apart-" + Guid.NewGuid().ToString("N"));
        string disk = ProjectPaths.Disk(project, Scene);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllText(disk, Text(Resource, Game));
            var manifest = new ManifestDocument();
            manifest.Files[Scene] = new ManifestEntry { Kind = "model" };
            manifest.Files["res://models/Gone/Gone.tscn"] = new ManifestEntry { Kind = "model" };
            Assert.Equal(1, ModelClips.Detach(project, manifest));
            Assert.Equal(Text("", ""), File.ReadAllText(disk));
            ManifestStore.Save(project, manifest);
            File.WriteAllText(disk, Text(Resource, Game));
            Assert.Equal(0, ModelClips.Detach(project, ManifestStore.Load(project)!));
        }
        finally
        {
            if (Directory.Exists(project)) Directory.Delete(project, true);
        }
    }
}
