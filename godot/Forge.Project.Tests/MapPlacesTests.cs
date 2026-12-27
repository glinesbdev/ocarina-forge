using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What a map is given in the editor that has no model: exits, start points, place zones and trigger areas, and chests that stay opened.</summary>
[Collection("Headless editor")]
[Trait("Area", "Maps")]
public sealed class MapPlacesTests : IDisposable
{
    const string Folder = "Banc/KokiriForest/KokiriForest_Child_";
    const string Static = Folder + "Static.bcett.byml", Dynamic = Folder + "Dynamic.bcett.byml";

    readonly TempFolder _root = new("forge-map-places");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task WhatIsAddedToAMapInTheEditorIsInTheMod()
    {
        string dump = Game(), project = Path.Combine(_root.Path, "project"), mods = Path.Combine(_root.Path, "mods");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Static], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(project);
        GodotRun.AddPlugin(project, "places_check", Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/places_check/plugin.cfg\""));
        await GodotRun.Checks(project, "PLACES");

        // Saving the map kept its areas: where the boxes are in the game's map, turned as the node is.
        var areas = TriggerAreas.Read(project).OrderBy(area => area.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(["Cave mouth", "Pond"], areas.Select(area => area.Name));
        var mouth = areas[0];
        Assert.Equal("KokiriForest_Child", mouth.Map);
        Assert.All(new[] { (10, mouth.X), (4, mouth.Y), (-20, mouth.Z), (6, mouth.Width), (4, mouth.Height), (2, mouth.Depth), (90, mouth.Yaw) },
            pair => Assert.Equal(pair.Item1, pair.Item2, 3));

        // As one that was changed outside the editor: the export looks again.
        File.Delete(TriggerAreas.Path(project));
        string said = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/places");
        Assert.Equal(2, TriggerAreas.Read(project).Count);
        string mod = Path.Combine(mods, "places");
        Assert.Contains("Cave mouth", File.ReadAllText(Path.Combine(mod, "src", TriggerAreas.Generated)));
        // An area is nothing of the game's, so nothing is said of it.
        Assert.DoesNotContain("TriggerAreas", said);

        var ops = Directory.EnumerateFiles(Path.Combine(mod, "patches"), "*.json", SearchOption.AllDirectories)
            .SelectMany(file => Ops(JsonNode.Parse(File.ReadAllText(file))!)).ToList();
        string all = string.Join('\n', ops);
        var exits = ops.Where(op => op.Contains("\"New\"") || op.Contains("\"Gate2\"")).ToList();
        Assert.True(exits.Count >= 2, all + said);
        Assert.Contains("FromForest", all);
        // Two exits: each its own group, and each pair in both lists.
        Assert.Equal(2, ops.Count(op => op.Contains("Common_FieldDungeonEntranceSet_bad1")));
        Assert.Contains("SimultaneousGroups", all);
        Assert.Contains("FarDeleteGroups", all);
        Assert.Contains("\"Fresh\"", all);
        Assert.Equal(1, ops.Count(op => op.Contains("LocationArea")));
        Assert.DoesNotContain("not a placement", said);
        Assert.DoesNotContain("is not exported", said);
        Assert.DoesNotContain("has no start point", said);
        Assert.DoesNotContain("moved to", said);

        // Of the two new chests one stays opened.
        string content = File.ReadAllText(Path.Combine(mod, ModOverlay.ContentModule));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(content, "\"4349272251343787229\""));
        Assert.Contains("1 chest that the maps add stay", said);
    }

    /// <summary>The operations of a patch, each as its text.</summary>
    static IEnumerable<string> Ops(JsonNode patch) => patch switch
    {
        JsonArray list => list.OfType<JsonNode>().Select(op => op.ToJsonString()),
        JsonObject one => one.Select(pair => pair.Value).OfType<JsonArray>().SelectMany(list => list.OfType<JsonNode>()).Select(op => op.ToJsonString()),
        _ => [],
    };

    // ---- The made-up game: a map with an exit, a start point, a place zone and a chest.

    string Game()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), romfs = Path.Combine(dump, "romfs");
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Obj_TBox_A_01.Obj_TBox_A_01.bfres"), SyntheticDump.TreeBytes());
        Write(Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Place("Obj_TBox_A_01", 0xc1, 5, dynamic: new() { [DropContents.Actor] = "Item_Bow" }),
                Place(NewExits.Actor, 0xe01, 30, "Gate", NewExits.Settings("HyruleField_Child", "HyruleField_Adult", "FromForest"), 0xe02, 0xe03),
                Place(NewExits.Anchor, 0xe02, 32, NewExits.Go), Place(NewExits.Anchor, 0xe03, 28, NewExits.Horse),
                Place(MapGroups.TriggerActor, 0xe04, 31),
                Place(MapGroups.ZoneActor, 0xf01, 40, dynamic: new() { ["Location"] = "Forest" }),
            },
            ["AiGroups"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Hash"] = new BymlU64(0x6a5), ["Logic"] = "Logic/Module/A/A.logic.module.ain",
                    ["References"] = new List<object?> { Member("Area_1", 0xe04), Member("Exit_1", 0xe01) },
                },
            },
        });
        Write(Dynamic, new Dictionary<string, object?>
            { ["Actors"] = new List<object?> { Place("Obj_Tree", 0xa1, 0), Place("StartPos", 0xa2, 1, "Forest") } });
        Write("RSDB/GameBancInfo.Product.111.rstbl.byml", new List<object?>
            { Row("HyruleField_Adult"), Row("HyruleField_Child"), Row("KokiriForest_Child") });
        Write("Banc/BancBasedResource/StartPos.byml", new Dictionary<string, object?>
        {
            ["HyruleField_Child"] = Spots("", "FromForest"), ["HyruleField_Adult"] = Spots("", "FromForest"), ["KokiriForest_Child"] = Spots("Forest"),
        });
        Write("GameData/GameDataList.Product.110.byml", new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?>() });
        return dump;

        void Write(string path, object value)
        {
            string file = Path.Combine(romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, BymlWriter.Dump(value));
        }

        static object Row(string name) => new Dictionary<string, object?> { ["__RowId"] = name };

        static object Member(string id, ulong hash) =>
            new Dictionary<string, object?> { ["Id"] = id, ["Path"] = id, ["Reference"] = new BymlU64(hash) };

        static object Spots(params string[] names) => names.ToDictionary(name => name, _ => (object?)new Dictionary<string, object?>
            { ["Rot"] = new List<object?> { 0f, 0f, 0f }, ["Trans"] = new List<object?> { 1f, 0f, 0f } });

        static Dictionary<string, object?> Place(string actor, ulong hash, float x, string name = "", Dictionary<string, object?>? dynamic = null, params ulong[] links)
        {
            var placed = new Dictionary<string, object?>
                { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f } };
            if (name.Length > 0) placed["Name"] = name;
            if (dynamic is not null) placed["Dynamic"] = dynamic;
            if (links.Length > 0)
                placed["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
                    { ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(hash) }).ToList();
            return placed;
        }
    }

    // ---- Godot's side

    static readonly string Check = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("PLACES FAIL ", what)

        func same(found, wanted, what):
        	expect(typeof(found) == typeof(wanted) and found == wanted, "%s is %s and not %s" % [what, found, wanted])

        func wait(frames = 8):
        	for i in frames:
        		await get_tree().process_frame

        func press(name):
        	for button in EditorInterface.get_base_control().find_children("Add " + name, "Button", true, false):
        		button.pressed.emit()
        		await wait()
        		return EditorInterface.get_selection().get_selected_nodes()[0]
        	expect(false, "there is no button Add " + name)

        func undo(redo = false):
        	var manager = EditorInterface.get_editor_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(EditorInterface.get_edited_scene_root()))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	await wait()

        func show(node):
        	EditorInterface.get_selection().clear()
        	await wait(2)
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await wait()

        func panel(name):
        	for found in EditorInterface.get_inspector().find_children(name, "", true, false):
        		if not found.is_queued_for_deletion():
        			return found
        	return null

        func choose(key, to):
        	var row = panel("Exit").get_node(key)
        	row.emit_changed(row.get_edited_property(), to)
        	await wait()

        func offered(key):
        	var found = []
        	for button in panel("Exit").get_node(key).find_children("*", "OptionButton", true, false):
        		for i in button.item_count:
        			found.append(button.get_item_text(i))
        	return found

        func says(part, words):
        	for label in part.find_children("*", "Label", true, false):
        		if words in label.text:
        			return true
        	return false

        # As Ctrl+D does it.
        func copy(node, name):
        	var root = EditorInterface.get_edited_scene_root()
        	var made = node.duplicate(DUPLICATE_GROUPS | DUPLICATE_SCRIPTS | DUPLICATE_SIGNALS | DUPLICATE_USE_INSTANTIATION)
        	made.name = name
        	(node.get_parent() if root.is_editable_instance(root.get_node("Actors")) else root).add_child(made)
        	for part in [made] + ([] if made.scene_file_path else made.get_children()):
        		part.owner = root
        	await wait()
        	return made

        func warnings(area):
        	area._look()
        	return "\n".join(area._get_configuration_warnings())

        func run():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	EditorInterface.open_scene_from_path("res://maps/child/KokiriForest.tscn")
        	await wait(10)
        	var root = EditorInterface.get_edited_scene_root()

        	# An exit with its parts, as one step.
        	var exit = await press("Exit")
        	same(String(exit.name), "Exit_New", "the new exit's name")
        	same(root.get_path_to(exit), NodePath("Exits/Exit_New"), "its place")
        	same(exit.get_children().map(func(part): return String(part.name)), ["Anchor_FieldDungeonEntranceGo", "Anchor_HorsePos", "Trigger_Box"], "its parts")
        	expect(exit.owner == root and exit.get_children().all(func(part): return part.owner == root), "a part would not be saved")
        	await undo()
        	expect(not root.has_node("Exits"), "an undo left the exit")
        	await undo(true)
        	expect(exit.is_inside_tree() and exit.owner == root and exit.get_child(2).owner == root, "a redo did not bring it back whole")

        	# Where it leads.
        	await show(exit)
        	expect(panel("Exit") != null, "the exit's lists are not shown")
        	expect(says(panel("Exit"), "leads nowhere for Link as a child"), "nothing says that it leads nowhere")
        	# Link leaves a child's map as a child, so there is nothing to choose for the other age.
        	expect(not says(panel("Exit"), "as an adult") and not panel("Exit").has_node("NextBancParamNameAdult"), "the other age is asked for")
        	same(offered("NextBancParamNameChild"), ["The game's maps", "HyruleField_Child", "KokiriForest_Child"], "the maps for a child")
        	same(offered("NextEventName")[0], "Dm_SY_BancChangeArrive", "the first arrival")
        	await choose("NextBancParamNameChild", "HyruleField_Child")
        	same(exit.get_meta("ocarina_params")["NextBancParamNameAdult"], "HyruleField_Adult", "the map for an adult")
        	expect(says(panel("Exit"), "No start point is chosen"), "nothing says that a start point is missing")
        	same(offered("NextStartPosName"), ["FromForest"], "the start points")
        	await choose("NextStartPosName", "FromForest")
        	same(exit.get_meta("ocarina_params"), {"FirstEventName": "Dm_SY_BancChangeGo", "NextBancParamNameChild": "HyruleField_Child", "NextBancParamNameAdult": "HyruleField_Adult", "NextEventName": "Dm_SY_BancChangeArrive", "NextStartPosName": "FromForest"}, "the exit's settings")
        	await undo()
        	same(exit.get_meta("ocarina_params")["NextStartPosName"], "", "the start point after an undo")
        	await undo(true)
        	expect(not says(panel("Exit"), "nowhere") and not says(panel("Exit"), "No start point"), "a complete exit has a problem")

        	# A copy of the game's exit, and of its place zone.
        	var gate = root.find_child("Exit_Gate", true, false)
        	await copy(gate, "Exit_Gate2")
        	await copy(root.find_child("Zone_*", true, false), "Zone_Copy")

        	# A start point.
        	var start = await press("Start point")
        	start.name = "Start_Fresh"
        	await show(exit)
        	await choose("NextBancParamNameChild", "KokiriForest_Child")
        	expect("Fresh" in offered("NextStartPosName"), "a new start point is not offered: %s" % [offered("NextStartPosName")])
        	await undo()

        	# Trigger areas: by the button, and as Add Child Node makes one.
        	var area = await press("Trigger area")
        	same(area.get_child_count(), 1, "the boxes of a new area")
        	same(area.get_child(0).shape.size, Vector3(4, 3, 4), "the size of a new area")
        	expect("no name of its own" in warnings(area), "an unnamed area has no warning: " + warnings(area))
        	expect(panel("TriggerArea") != null and says(panel("TriggerArea"), "when Link enters an area"), "nothing says what an area is for")
        	area.name = "Cave mouth"
        	area.position = Vector3(10, 2, -20)
        	area.rotation_degrees.y = 90
        	area.get_child(0).shape.size = Vector3(6, 4, 2)
        	area.get_child(0).position.y = 2
        	same(warnings(area), "", "the warnings of an area that is right")
        	same(area.get_child(0, true).text, "Cave mouth", "the name in the view")
        	area.rotation_degrees.x = 20
        	expect("tilted" in warnings(area), "a tilted area has no warning")
        	area.rotation_degrees.x = 0
        	var other = load("res://addons/ocarina_forge/files/trigger_area.gd").new()
        	other.name = "Cave mouth"
        	root.add_child(other)
        	other.owner = root
        	await wait()
        	same(other.get_child_count(), 1, "the boxes of an area added as a node")
        	expect(other.get_child(0).owner == root, "its box would not be saved")
        	expect("2 areas" in warnings(area) and "2 areas" in warnings(other), "two areas of one name have no warning")
        	other.name = "Pond"
        	same(warnings(area), "", "the warnings after a rename")
        	# Taken out and put back, as an undo does.
        	root.remove_child(other)
        	root.add_child(other)
        	other.owner = root
        	await wait()
        	expect(other.get_child_count() == 1 and other.get_child(0).owner == root, "an area put back lost its box")

        	# Chests: the game's own has no tick, a copy has.
        	var chest = root.find_child("Obj_TBox_A_01_c1", true, false)
        	await show(chest)
        	expect(panel("ComesBack") == null, "the game's chest has the tick")
        	await copy(chest, "Kept")
        	var back = await copy(chest, "Back")
        	await show(back)
        	expect(panel("ComesBack") != null, "a new chest has no tick")
        	if panel("ComesBack") != null:
        		panel("ComesBack").button_pressed = true
        		await wait()
        		same(back.get_meta("ocarina_comes_back", false), true, "the tick")
        		await undo()
        		expect(not back.has_meta("ocarina_comes_back") and not panel("ComesBack").button_pressed, "an undo left the tick")
        		await undo(true)
        	EditorInterface.save_scene()
        	await wait(20)
        	print("PLACES done")
        	get_tree().quit()
        """;
}
