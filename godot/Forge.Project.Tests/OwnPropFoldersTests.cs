using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What becomes of the maps and of what a prop looks like when the folder of an own prop is renamed, copied or deleted.</summary>
[Collection("Headless editor")]
[Trait("Area", "Actors")]
public sealed class OwnPropFoldersTests : IDisposable
{
    const string Child = "Banc/Town/Town_Child_Static.bcett.byml.zs";

    readonly TempFolder _root = new("forge-prop-folders");

    public void Dispose() => _root.Dispose();

    string Put(string path, string text)
    {
        string file = Path.Combine(_root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    static string Scene(string folder, string name) => $"""
        [gd_scene format=3 uid="uid://scene"]

        [ext_resource type="ArrayMesh" uid="uid://mesh" path="res://props/{folder}/{name}.mesh.res" id="1_m"]

        [node name="{name}" type="Node3D"]

        [node name="Mesh" type="MeshInstance3D" parent="."]
        mesh = ExtResource("1_m")

        """.Replace("\r\n", "\n");

    [Theory]
    [InlineData("Stool")] // (renamed in FileSystem: Godot names the new folder)
    [InlineData("Table")] // (renamed or copied outside the editor)
    public void ARenamedPropsSceneAndItsMeshGetItsName(string named)
    {
        Put("props/Stool/mesh.lsmesh", "");
        Put("props/Stool/Table.mesh.res", "what it looks like");
        Put("props/Stool/Table.tscn", Scene(named, "Table"));
        string map = Put("maps/a.tscn", $"[gd_scene format=3]\n\n[ext_resource type=\"PackedScene\" uid=\"uid://scene\" path=\"res://props/Stool/Table.tscn\" id=\"1\"]\n\n"
            + "[node name=\"Map\" type=\"Node3D\"]\n\n[node name=\"T\" parent=\".\" instance=ExtResource(\"1\")]\n");
        Assert.Equal("Table.tscn", OwnActorPlaces.FormerScene(_root.Path, OwnProps.Files, "Stool"));
        Assert.Equal(1, OwnActorPlaces.RenameScene(_root.Path, OwnProps.Files, "Stool", "Table.tscn", new HashSet<string>()));
        Assert.Equal(["Stool.mesh.res", "Stool.tscn", "mesh.lsmesh"],
            Directory.EnumerateFiles(Path.Combine(_root.Path, "props", "Stool")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        string scene = File.ReadAllText(OwnProps.Disk(_root.Path, "Stool", "Stool.tscn"));
        Assert.Contains("[ext_resource type=\"ArrayMesh\" path=\"res://props/Stool/Stool.mesh.res\" id=\"1_m\"]\n", scene);
        Assert.Contains("[node name=\"Stool\" type=\"Node3D\"]", scene);
        Assert.Contains("uid=\"uid://scene\" path=\"res://props/Stool/Stool.tscn\"", File.ReadAllText(map));
    }

    [Fact]
    public void AFolderWhoseNameIsNoIdIsSaidByTheExport()
    {
        Put("props/old table/mesh.lsmesh", "");
        var warnings = new List<string>();
        Assert.Empty(OwnProps.Collect(_root.Path, warnings).Props);
        Assert.Contains("Rename it, to OldTable for example.", Assert.Single(warnings));
    }

    [GodotFact]
    public async Task ThePlacementsOfAPropFollowItsFolderInTheEditor()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        string bank = Path.Combine(dump, "romfs", Child);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 2f, 3f } },
            },
            ["Rails"] = new List<object?>(),
        })));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Child], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        string obj = Put("table.obj", OwnPropsTests.Box);
        await GodotRun.Passes(project, "--", "--new-prop", obj);
        var maps = MapPaths.ForBanc(Child);
        GodotRun.AddPlugin(project, "prop_check", (ModFilesDockTests.Shared + Check).Replace("__ACTORS__", maps.Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/prop_check/plugin.cfg\""));
        await GodotRun.Checks(project, "FILES");

        string mods = Path.Combine(_root.Path, "mods");
        await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/props", "--remove-actors");
        string all = string.Join('\n', Directory.GetFiles(Path.Combine(mods, "props"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".ts" or ".json").Select(File.ReadAllText));
        Assert.Contains($"\"{OwnProps.GameName("local/props", "Stool")}\"", all);
        Assert.DoesNotContain("Table", all);
        Assert.DoesNotContain("Bench", all);
    }

    const string Check = """
        const ACTORS = "__ACTORS__"

        func ask():
        	return get_tree().get_first_node_in_group("ocarina_own_actors").get_node("OwnActorAsk")

        func scene(id):
        	return "res://props/%s/%s.tscn" % [id, id]

        func shape(id):
        	return "res://props/%s/%s.mesh.res" % [id, id]

        func settled():
        	await noticed()
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(30)

        func placed(id):
        	EditorInterface.open_scene_from_path(ACTORS)
        	await wait(20)
        	return walk(EditorInterface.get_edited_scene_root()).filter(func(node): return node.scene_file_path == scene(id))

        func close():
        	EditorInterface.close_scene()
        	await wait(10)

        # What the file on disk says it needs, which another PC's Godot goes by.
        # (with the UID before it, for a file that has one)
        func needs(file, needed):
        	return Array(ResourceLoader.get_dependencies(file)).any(func(one): return one.ends_with(needed))

        func put(id):
        	EditorInterface.open_scene_from_path(ACTORS)
        	await wait(20)
        	var root = EditorInterface.get_edited_scene_root()
        	var node = load(scene(id)).instantiate(PackedScene.GEN_EDIT_STATE_INSTANCE)
        	root.add_child(node, true)
        	node.owner = root
        	EditorInterface.mark_scene_as_unsaved()
        	EditorInterface.save_scene()
        	await wait(10)

        func run():
        	while EditorInterface.get_edited_scene_root() != null:
        		await close()
        	await put("Table")
        	await close()
        	expect("the map's actors are not placed in a closed scene", needs(ACTORS, scene("Table")))

        	# In a closed scene in Godot's binary form.
        	await rename("res://props/Table/", "Desk")
        	await settled()
        	expect("its scene and mesh are not named for the folder", FileAccess.file_exists(scene("Desk")) and FileAccess.file_exists(shape("Desk")) and not FileAccess.file_exists("res://props/Desk/Table.mesh.res"))
        	expect("nothing says that its placement went along", told("Your prop Table is now Desk. 1 placement went with it."))
        	expect("the closed map does not need the renamed one", needs(ACTORS, scene("Desk")))
        	expect("the renamed one is not placed", (await placed("Desk")).size() == 1)

        	# In an open one, which Godot reads again without it.
        	await rename("res://props/Desk/", "Stool")
        	await settled()
        	var stool = await placed("Stool")
        	expect("the open map lost the renamed one", stool.size() == 1)
        	expect("the open map is not saved with it", needs(ACTORS, scene("Stool")))
        	if stool.size() == 1:
        		var mesh = stool[0].get_node("Mesh").mesh
        		expect("what stands there shows no mesh of its name: %s" % ("none" if mesh == null else mesh.resource_path), mesh != null and mesh.resource_path == shape("Stool"))

        	# A copy, placed beside it and then deleted.
        	DirAccess.make_dir_absolute(ProjectSettings.globalize_path("res://props/Bench"))
        	for file in DirAccess.get_files_at("res://props/Stool"):
        		DirAccess.copy_absolute(ProjectSettings.globalize_path("res://props/Stool/" + file), ProjectSettings.globalize_path("res://props/Bench/" + file))
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	expect("nothing says that it is a copy", told("Your prop Bench is a copy of Stool."))
        	expect("the copy shows the mesh of the other", needs(scene("Bench"), shape("Bench")))
        	expect("the other lost its placement to the copy", (await placed("Stool")).size() == 1)
        	await put("Bench")
        	# (Godot's own Delete puts it in the system's bin, so this only says what it says after that.)
        	for file in DirAccess.get_files_at("res://props/Bench"):
        		DirAccess.remove_absolute(ProjectSettings.globalize_path("res://props/Bench/" + file))
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://props/Bench"))
        	EditorInterface.get_file_system_dock().folder_removed.emit("res://props/Bench/")
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	expect("nothing asks about the placements of a deleted one: " + ask().dialog_text, ask().visible and ask().dialog_text.contains("(1 placement) still places Bench") and ask().ok_button_text == "Take them out")
        	ask().get_ok_button().pressed.emit()
        	await settled()
        	expect("the deleted one is still placed", (await placed("Bench")).is_empty() and not needs(ACTORS, scene("Bench")))
        	expect("the other went with it", (await placed("Stool")).size() == 1)

        """;
}
