using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>A trigger area with a piece of the game's music in it.</summary>
[Trait("Area", "Audio")]
public sealed class ZoneMusicTests : IDisposable
{
    const string Bank = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml";

    readonly TempFolder _root = new("forge-zone-music");
    readonly DumpFolder _dump;

    public ZoneMusicTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticMusic.Add(dump);
        SyntheticMusic.AddMaps(dump);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void AnAreaWithSeveralBoxesIsOneMusicActorThatNamesThemAll()
    {
        List<PlacementAddition> Made(HashSet<ulong> used)
        {
            var additions = new Dictionary<string, List<PlacementAddition>>();
            Assert.Null(ZoneMusic.Add(_dump, "local/mod", Bank, "Areas/Pond", "BGM_ShopActor",
                [new([1, 2, 3], [0, 0.5f, 0], [4, 5, 6]), new([7, 8, 9], [0, 0, 0], [1, 1, 1])], used, additions));
            Assert.Equal(Bank, Assert.Single(additions).Key);
            return additions[Bank];
        }
        var made = Made([]);
        Assert.Equal(["Area", "Area", "BGM_ShopActor"], made.Select(placed => placed.Gyaml));
        Assert.Equal([1f, 2f, 3f], made[0].Translate);
        Assert.Equal([4f, 5f, 6f], made[0].Scale);
        Assert.Equal([0f, 0.5f, 0f], made[0].Rotate);
        Assert.All(made, placed => Assert.Null(placed.Parameters));
        var links = Assert.IsType<List<object?>>(made[2].Extra!["Links"]).Cast<Dictionary<string, object?>>().ToList();
        Assert.Equal(made.Take(2).Select(area => area.Hash), links.Select(link => ((BymlU64)link["Dst"]!).Value));
        Assert.All(links, link => Assert.Equal(made[2].Hash, ((BymlU64)link["Src"]!).Value));
        // The same at every export, and another where one is taken.
        Assert.Equal(made.Select(placed => placed.Hash), Made([]).Select(placed => placed.Hash));
        Assert.DoesNotContain(made[0].Hash, Made([made[0].Hash]).Select(placed => placed.Hash));
    }

    [Fact]
    public void WhatCannotBeInAnAreaIsRefusedWithTheReason()
    {
        var additions = new Dictionary<string, List<PlacementAddition>>();
        Assert.Contains("no box", ZoneMusic.Add(_dump, "local/mod", Bank, "Pond", "BGM_ShopActor", [], [], additions));
        Assert.Contains("no music for an area called BGM_Gone", ZoneMusic.Add(_dump, "local/mod", Bank, "Pond", "BGM_Gone", [new([0, 0, 0], [0, 0, 0], [1, 1, 1])], [], additions));
        Assert.Empty(additions);

        var music = GameMusic.Of(_dump);
        Assert.Equal("BGM_ShopActor", Assert.Single(ZoneMusic.Offered(music)).Actor);
        Assert.Equal("BGM_ShopActor", ZoneMusic.Find(music, "shop actor").Actor);
        Assert.Contains("through a door", Assert.Throws<InvalidOperationException>(() => ZoneMusic.Find(music, "Door Actor")).Message);
        Assert.Contains("called Shopp", Assert.Throws<InvalidOperationException>(() => ZoneMusic.Find(music, "Shopp")).Message);
    }
}

/// <summary>The same in a whole editor with the real add-ons, and its export.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class ZoneMusicEditorTests : IDisposable
{
    readonly TempFolder _root = new("forge-zone-music-editor");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AnAreasMusicIsChosenInTheInspectorAndIsInTheMod()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project"), mods = Path.Combine(_root.Path, "mods");
        SyntheticMusic.Add(dump);
        SyntheticMusic.AddMaps(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, ["Banc/HyruleField/HyruleField_Child_Static.bcett.byml"], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(project);
        GodotRun.AddPlugin(project, "zone_check", ModFilesDockTests.Shared.Replace("__PROJECT__", project.Replace('\\', '/')) + Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/zone_check/plugin.cfg\""));

        string said = await GodotRun.Checks(project, "FILES");
        Assert.Contains("the end", said);
        Assert.DoesNotContain("Exception", said);

        said = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/zones");
        Assert.DoesNotContain("New area", said);
        Assert.DoesNotContain("BGM_ShopActor", said);
        var patch = Directory.EnumerateFiles(Path.Combine(mods, "zones", "patches"), "*.json", SearchOption.AllDirectories)
            .Select(file => JsonNode.Parse(File.ReadAllText(file))!).Single(patch => patch.ToJsonString().Contains("BGM_ShopActor"));
        Assert.Contains("_Static", (string)patch["target"]!);
        var added = patch["placements"]!.AsArray().Where(op => (string?)op!["op"] == "add").Select(op => op!["value"]!).ToList();
        var area = Assert.Single(added, op => (string?)op["Gyaml"] == "Area");
        Assert.Equal([10, 5, -20], area["Translate"]!.AsArray().Select(value => Math.Round((double)value!, 3)));
        Assert.Equal([6, 4, 2], area["Scale"]!.AsArray().Select(value => Math.Round((double)value!, 3)));
        Assert.Equal([0, 0.785, 0], area["Rotate"]!.AsArray().Select(value => Math.Round((double)value!, 3)));
        Assert.Null(area["Dynamic"]);
        Assert.Equal(9, Math.Round((double)Assert.Single(added, op => (string?)op["Gyaml"] == "BGM_ShopActor")["Translate"]![1]!, 3));
    }

    const string Check = """

        func panel():
        	for node in walk(EditorInterface.get_inspector()):
        		if node.name == "ZoneMusic" and not node.is_queued_for_deletion():
        			return node
        	return null

        func music():
        	for node in walk(panel()):
        		if node is EditorProperty and node.label == "Music":
        			return node
        	fail("no row of music")
        	return null

        func pick_music(name):
        	var box = music().find_children("*", "LineEdit", true, false)[0]
        	box.text = name
        	box.text_submitted.emit(name)
        	await wait(10)

        func undo(root):
        	var undo_redo = get_undo_redo()
        	undo_redo.get_history_undo_redo(undo_redo.get_object_history_id(root)).undo()
        	await wait(10)

        func run():
        	EditorInterface.open_scene_from_path("res://maps/child/HyruleField.tscn")
        	await wait(30)
        	var root = EditorInterface.get_edited_scene_root()
        	var area = load("res://addons/ocarina_forge/files/trigger_area.gd").new()
        	area.name = "New area"
        	root.add_child(area)
        	area.owner = root
        	area.position = Vector3(10, 3, -20)
        	area.rotation_degrees.y = 45
        	await wait(10)
        	area.get_child(0).shape.size = Vector3(6, 4, 2)
        	area.get_child(0).position.y = 2
        	EditorInterface.edit_node(area)
        	for i in 200:
        		await wait(2)
        		if panel() != null and not says(panel(), "being read") and panel().find_children("*", "LineEdit", true, false):
        			break
        	expect("an area without a name is right", "no name of its own" in "\n".join(area._problems()))
        	await pick_music("Door Actor")
        	expect("one of a door is taken", says(panel(), "through a door") and not area.has_meta("ocarina_zone_music"))
        	await pick_music("Shop Actor")
        	expect("the choice is not kept", area.get_meta("ocarina_zone_music", "") == "BGM_ShopActor")
        	expect("it is not said that it is unseen", says(panel(), "Preview"))
        	expect("there is no way to listen", panel().find_children("Listen", "", true, false).size() == 2)
        	expect("music alone needs a name", area._problems().is_empty())
        	await undo(root)
        	expect("the undo leaves it", not area.has_meta("ocarina_zone_music"))
        	await pick_music("Shop Actor")
        	EditorInterface.save_scene()
        	await wait(10)
        	print("the end")
        """;
}
