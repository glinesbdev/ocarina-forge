using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What happens to the maps when the folder of an own actor is renamed or deleted.</summary>
[Trait("Area", "Actors")]
public sealed class OwnActorPlacesTests : IDisposable
{
    const string Wolf = "res://actors/Wolf/Wolf.tscn";
    static readonly HashSet<string> None = [];

    readonly TempFolder _root = new("forge-own-actor-places");

    public void Dispose() => _root.Dispose();

    const string Map = """
        [gd_scene format=3]

        [ext_resource type="PackedScene" uid="uid://abc" path="res://actors/Wolf/Wolf.tscn" id="1_w"]
        [ext_resource type="PackedScene" path="res://actors/WolfCub/WolfCub.tscn" id="2_c"]

        [node name="Map" type="Node3D"]
        metadata/note = "[node name=\"no\" instance=ExtResource(\"1_w\")]
        [node name=\"neither\"]"

        [node name="A" parent="." instance=ExtResource("1_w")]
        transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 1, 2, 3)

        [node name="Under" type="Node3D" parent="A"]

        [node name="AB" parent="." instance=ExtResource("2_c")]

        [node name="B" parent="AB" instance=ExtResource("1_w")]

        [connection signal="ready" from="A" to="." method="gone"]
        [connection signal="ready" from="AB" to="." method="kept"]

        [editable path="A"]
        [editable path="AB"]

        """;

    string Put(string path, string text)
    {
        string file = Path.Combine(_root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text.Replace("\r\n", "\n"));
        return file;
    }

    [Fact]
    public void CountsItsPlacementsAndTheFilesThatNameIt()
    {
        Put("maps/a.tscn", Map);
        Put("maps/b.tscn", Map.Replace("actors/Wolf/", "actors/Other/"));
        Put("addons/c.tscn", Map);
        Put("mod/src/main.ts", "spawn(\"Wolf\");");
        Put("mod/src/blocks.generated.ts", "spawn(\"Wolf\");");
        Put("mod/src/cub.ts", "spawn(\"WolfCub\"); spawn(\"Enemy_M0123abcd_WolfCub\");");
        Put("mod/src/full.ts", "spawn('Enemy_M0123abcd_Wolf');");
        Assert.Equal([new("maps/a.tscn", 2)], OwnActorPlaces.Scenes(_root.Path, Wolf));
        Assert.Equal(["mod/src/full.ts", "mod/src/main.ts"], OwnActorPlaces.Names(_root.Path, "Wolf"));
        // By its colon too, as Longshot finds it.
        Put("mod/src/colon.ts", "actors.spawn(':Wolf'); actors.spawn(\":WolfCub\");");
        Assert.Equal(["mod/src/colon.ts", "mod/src/full.ts", "mod/src/main.ts"], OwnActorPlaces.Names(_root.Path, "Wolf"));
    }

    [Fact]
    public void TheBlocksFollowItsNewIdOrAreSaidToStillHaveTheOldOne()
    {
        Assert.Equal("", OwnActorPlaces.Follow(_root.Path, "Wolf", "Fang", out bool wrong));
        Assert.False(wrong);
        Blocks.Save(_root.Path, [Blocks.NewRow("hit", ":Wolf", null) with { Then = [Blocks.Log("x")] }]);
        Assert.Equal(["a rule in Blocks"], OwnActorPlaces.Names(_root.Path, "Wolf"));
        Assert.Equal("Your blocks say the new name.", OwnActorPlaces.Follow(_root.Path, "Wolf", "Fang", out wrong));
        Assert.False(wrong);
        Assert.Empty(OwnActorPlaces.Names(_root.Path, "Wolf"));
        Assert.Contains("own(\"Fang\")", File.ReadAllText(Blocks.GeneratedPath(_root.Path)));

        // A script the author changed by hand is not written over: the blocks follow, and it is said.
        File.AppendAllText(Blocks.GeneratedPath(_root.Path), "// mine\n");
        Assert.StartsWith("Your blocks say the new name. ", OwnActorPlaces.Follow(_root.Path, "Fang", "Claw", out wrong));
        Assert.True(wrong);
        Assert.True(Blocks.NamesOwn(_root.Path, "Claw"));

        // Blocks that cannot be read stay as they are.
        string file = Path.Combine(ModOverlay.Path(_root.Path), Blocks.Folder, Blocks.FileName), broken = "<<<<<<< " + File.ReadAllText(file);
        File.WriteAllText(file, broken);
        Assert.StartsWith("Your blocks still have the old name: ", OwnActorPlaces.Follow(_root.Path, "Claw", "Tail", out wrong));
        Assert.True(wrong);
        Assert.Equal(broken, File.ReadAllText(file));
        Assert.Equal(["a rule in Blocks"], OwnActorPlaces.Names(_root.Path, "Claw"));
        Assert.Equal("", OwnActorPlaces.Follow(_root.Path, "Cub", "Tail", out wrong));
        Assert.False(wrong);
    }

    [Fact]
    public void TakesThemOutWithWhatIsUnderThemAndNothingElse()
    {
        string map = Put("maps/a.tscn", Map), open = Put("maps/open.tscn", Map);
        string before = File.ReadAllText(map);
        Assert.Equal(2, OwnActorPlaces.TakeOut(_root.Path, Wolf, new HashSet<string> { "res://maps/open.tscn" }));
        string after = File.ReadAllText(map);
        foreach (string gone in new[] { "Wolf.tscn", "name=\"A\"", "Under", "name=\"B\"", "\"gone\"", "[editable path=\"A\"]" }) Assert.DoesNotContain(gone, after);
        foreach (string kept in new[] { "WolfCub", "name=\"AB\"", "\"kept\"", "[editable path=\"AB\"]", "[node name=\\\"neither\\\"]" }) Assert.Contains(kept, after);
        Assert.Equal(before, File.ReadAllText(open));
    }

    [Fact]
    public void ARenamedFoldersSceneGetsItsNameAndItsPlacementsGoAlong()
    {
        string map = Put("maps/a.tscn", Map);
        // (Godot has moved the folder and what names the files in it)
        File.WriteAllText(map, File.ReadAllText(map).Replace("actors/Wolf/Wolf.tscn", "actors/Fang/Wolf.tscn"));
        Put("actors/Fang/actor.json", "{\"from\":\"Enemy_Wolfos\"}");
        Put("actors/Fang/Wolf.tscn", "[gd_scene format=3 uid=\"uid://abc\"]\n\n[node name=\"Wolf\" type=\"Node3D\"]\n\n[node name=\"Model\" parent=\".\"]\n");
        Assert.Equal("Wolf.tscn", OwnActorPlaces.FormerScene(_root.Path, OwnActors.Files, "Fang"));
        Assert.Equal(2, OwnActorPlaces.RenameScene(_root.Path, OwnActors.Files, "Fang", "Wolf.tscn", None));
        Assert.Null(OwnActorPlaces.FormerScene(_root.Path, OwnActors.Files, "Fang"));
        string scene = File.ReadAllText(OwnActors.Disk(_root.Path, "Fang", "Fang.tscn"));
        Assert.Contains("[node name=\"Fang\" type", scene);
        Assert.Contains("[node name=\"Model\"", scene);
        Assert.Contains("uid=\"uid://abc\" path=\"res://actors/Fang/Fang.tscn\"", File.ReadAllText(map));

        // Another scene in its place is not the one Godot knows by that id.
        OwnActorPlaces.Repoint(_root.Path, OwnActors.Scene("Fang"), "res://models/Enemy_Wolfos/Enemy_Wolfos.tscn", same: false, None);
        Assert.Contains("[ext_resource type=\"PackedScene\" path=\"res://models/Enemy_Wolfos/Enemy_Wolfos.tscn\"", File.ReadAllText(map));
    }

    [Fact]
    public void AFolderWhoseNameIsNoIdIsNamedWithOne()
    {
        Put("actors/pale wolf/actor.json", "{\"from\":\"Enemy_Wolfos\"}");
        Put("actors/Fine/actor.json", "{\"from\":\"Enemy_Wolfos\"}");
        Put("actors/no actor/notes.txt", "");
        Assert.Equal([("pale wolf", "PaleWolf")], OwnActorPlaces.Misnamed(_root.Path, OwnActors.Files));
    }
}
