using System.Text;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticWalkers;

namespace OcarinaForge.Project.Tests;

/// <summary>A day made in the Inspector of a real editor, shown at an hour, and in the mod.</summary>
[Collection("Headless editor")]
[Trait("Area", "Actors")]
public sealed class CharacterDayEditorTests : IDisposable
{
    const string Child = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs";

    readonly TempFolder _folder = new("forge-day-editor");
    string Root => _folder.Path;

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task ADayIsMadeInTheInspectorShownAndExported()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump")), project = Path.Combine(Root, "project");
        Write(dump);
        static Dictionary<string, object?> Place(string actor, ulong hash, float x, params object?[] links)
        {
            var placed = new Dictionary<string, object?> { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f } };
            if (links.Length > 0) placed["Links"] = links.ToList();
            return placed;
        }
        string bank = Path.Combine(dump, "romfs", Child);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Place(Boy, 0xa1, 0), Place(Lass, 0xa2, 3), Place(Lass, 0xa3, 6), Place(Still, 0xa4, 9), Place(Doll, 0xa5, 12) }, ["Rails"] = new List<object?>(),
        })));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Child], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ProjectFlags.Put(project, new ProjectFlag("Feast"));

        GodotRun.AddPlugin(project, "day_check", Check.Replace("__SCENE__", MapPaths.ForBanc(Child).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/day_check/plugin.cfg\""));
        await GodotRun.Checks(project, "DAY");

        string mods = Path.Combine(Root, "mods");
        await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/set");
        string mod = Path.Combine(mods, "set");
        string module = File.ReadAllText(Path.Combine(mod, ModOverlay.ContentModule));
        // The boy walks a curve with handles, which is points to Longshot, and has another day for a flag.
        Assert.Contains($"actor: \"{Boy}\", placement: \"00000000000000a1\", map: \"KokiriForest\", age: \"child\"", module);
        Assert.Contains("{ at: \"6:00\", walk: \"0x", module);
        Assert.Contains("{ at: \"8:00\", go: [", module);
        Assert.Contains("animation: \"Act_Wave\"", module);
        Assert.Contains("{ flag: \"Feast\", actions: [", module);
        Assert.InRange(module.Split("dayPath({")[1].Split("] });")[0].Split('\n').Length, 6, 66);
        // The girl's body is lent the walk, and only one of her two places has the day.
        Assert.Contains($"actor: \"{Lass}\", placement: \"00000000000000a2\"", module);
        Assert.Equal(2, module.Split("daySchedule({").Length - 1);
        Assert.Contains($"changeActor({{ actor: \"{Lass}\", animations: [{{ made: ", module);
        // The curve is no rail of the map besides.
        string rest = string.Concat(Directory.GetFiles(mod, "*.json", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.DoesNotContain("Rails/", rest);
        string toml = File.ReadAllText(Path.Combine(mod, "mod.toml"));
        Assert.Contains(DayActors.MadeAnimations, toml);
        Assert.Contains("content.animationFile", toml);
    }

    const string Check = """
        @tool
        extends EditorPlugin

        const WALKS = 0
        const GOES = 1
        const SLEEPS = 2

        func _enter_tree():
        	start.call_deferred()

        func start():
        	await run()
        	print("DAY done")
        	get_tree().quit()

        func expect(ok, what):
        	if not ok:
        		print("DAY FAIL ", what)

        func same(found, wanted, what):
        	expect(typeof(found) == typeof(wanted) and found == wanted, "%s is %s and not %s" % [what, found, wanted])

        func wait(frames = 6):
        	for i in frames:
        		await get_tree().process_frame

        func find(node, hash):
        	if node.get_meta("ocarina_hash", "") == hash.lpad(16, "0"):
        		return node
        	for child in node.get_children():
        		var found = find(child, hash)
        		if found != null:
        			return found
        	return null

        func select(nodes):
        	var selection = EditorInterface.get_selection()
        	selection.clear()
        	await wait(2)
        	for node in nodes:
        		selection.add_node(node)
        	if nodes.size() == 1:
        		EditorInterface.edit_node(nodes[0])
        	await wait()

        # What the game's files say of a character comes from the background.
        func ready_day():
        	for i in 5000:
        		if row("in_the_game") != null:
        			return
        		await wait(1)
        	expect(false, "no section Day")

        func day():
        	for found in EditorInterface.get_inspector().find_children("*", "FoldableContainer", true, false):
        		if found.title == "Day" and not found.is_queued_for_deletion():
        			return found.get_child(0)
        	return null

        func row(name):
        	var part = day()
        	return null if part == null else part.get_node_or_null(name)

        func edit(name, to):
        	var field = row(name)
        	if field == null:
        		expect(false, "no field %s" % name)
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait()

        func press(name):
        	var field = row(name)
        	if field == null:
        		expect(false, "no button %s" % name)
        		return
        	field.find_children("*", "Button", true, false)[0].pressed.emit()
        	await wait()

        func line(name):
        	var field = row(name)
        	return "" if field == null else field.find_children("*", "Button", true, false)[0].text

        func says(words):
        	var part = day()
        	if part != null:
        		for label in part.find_children("*", "Label", true, false):
        			if words in label.text:
        				return true
        	return false

        # By the steps the editor's own undo takes.
        func undo(redo = false):
        	var manager = get_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(EditorInterface.get_edited_scene_root()))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	manager.emit_signal("version_changed")
        	await wait()

        func run():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	# (Godot fills no Inspector that is behind another tab)
        	var dock = EditorInterface.get_base_control().find_child("Inspector", true, false)
        	if dock != null and dock.get_parent() is TabContainer:
        		dock.get_parent().current_tab = dock.get_index()
        	EditorInterface.open_scene_from_path("__SCENE__")
        	await wait(10)
        	var root = EditorInterface.get_edited_scene_root()
        	var boy = find(root, "a1")
        	var lass = find(root, "a2")
        	var other = find(root, "a3")

        	await select([find(root, "a4")])
        	await wait(200)
        	expect(row("add") == null, "one without a schedule can have a day")

        	# One who cannot walk, and whose brain does more than keep to a day.
        	await select([find(root, "a5")])
        	await ready_day()
        	expect(says("This character cannot walk") and says("stands in Link's way"), "nothing is said of the doll")
        	await press("add")
        	expect(row("part1_gait") == null, "the doll is asked how it walks")
        	expect(not says("Turn on Skips the walk"), "the doll's first part walks")
        	await press("part1_new_place")
        	expect(not says("Choose the place"), "the doll's place is not taken")
        	await undo()
        	await undo()

        	await select([boy])
        	await ready_day()
        	expect(not boy.has_meta("ocarina_day"), "looking changed the character")
        	expect(not says("cannot walk") and not says("Link's way"), "the boy is told what the doll is")
        	await press("add")
        	expect(row("part1_from") == null, "the only part has an hour")
        	expect(says("Choose the place"), "a part without a place is taken")
        	await press("part1_new_place")
        	var places = root.get_node("Places")
        	same(places.get_child_count(), 1, "the new places")
        	expect(places.get_child(0) is Marker3D and places.get_child(0).owner == root, "the new place is not kept")
        	expect(not says("Choose the place"), "the new place is not the part's")
        	await undo()
        	expect(root.get_node_or_null("Places") == null or root.get_node("Places").get_child_count() == 0, "an undo left the place")
        	expect(says("Choose the place"), "an undo left the place in the part")
        	await undo()
        	expect(not boy.has_meta("ocarina_day"), "an undo left the day")
        	await undo(true)
        	await undo(true)
        	same(root.get_node("Places").get_child_count(), 1, "the place after a redo")
        	await edit("part1_animation", "Act_Wave")
        	root.get_node("Places").get_child(0).position = Vector3(4, 0, 4)

        	# A curve with handles.
        	var curve = Path3D.new()
        	curve.name = "Bow"
        	curve.curve = Curve3D.new()
        	curve.curve.add_point(Vector3(0, 0, 0), Vector3.ZERO, Vector3(0, 0, 6))
        	curve.curve.add_point(Vector3(8, 0, 0), Vector3(0, 0, 6))
        	root.add_child(curve)
        	curve.owner = root
        	await press("add")
        	await edit("part1_from", 8 * 60)
        	await edit("part2_from", 6 * 60)
        	await edit("part2_does", WALKS)
        	expect(says("Choose the rail"), "a walk without a rail is taken")
        	await edit("part2_rail", curve)
        	await edit("part2_gait", 1)
        	same(line("part2_line") if row("part2_line") else line("part1_line"), "6:00 runs Bow", "a part in one line")
        	await edit("part2_from", 8 * 60)
        	expect(says("Two parts begin at 8:00"), "two parts at one hour are taken")
        	await undo()
        	expect(not says("Two parts begin"), "an undo left the hour")

        	# Another day while a flag is on.
        	await press("add_other")
        	expect(says("Choose the flag"), "another day without a flag is taken")
        	await edit("other1_flag", "Feast")
        	await press("other1_add")
        	await edit("other1_part1_does", SLEEPS)
        	await press("other1_part1_new_place")
        	expect(not says("Choose"), "something is left to choose")

        	# One day for all of a kind.
        	await select([lass])
        	await ready_day()
        	await press("add")
        	await press("part1_new_place")
        	await select([other])
        	await ready_day()
        	await press("add")
        	expect(not other.has_meta("ocarina_day") and says("is the same character and has a day too"), "two of a kind have a day each")

        	# Where they are at an hour.
        	await select([])
        	var maps = EditorInterface.get_base_control().get_tree().get_first_node_in_group("ocarina_map_edit_dock")
        	var show = maps.find_children("*", "Button", true, false).filter(func(b): return b.text.begins_with("Preview the characters'"))[0]
        	show.pressed.emit()
        	await wait(20)
        	var hour = maps.find_child("DayHour", true, false)
        	hour.set("Minutes", 9 * 60)
        	hour.emit_signal("HourChanged", 9 * 60)
        	await wait()
        	var bodies = root.find_children("Walking_*", "", true, false)
        	same(bodies.size(), 2, "the characters shown")
        	var stand = bodies.filter(func(b): return b.name.contains(boy.name))[0]
        	same(stand.global_position, Vector3(4, 0, 4), "where the boy is at nine")
        	expect(stand.owner == null and root.find_children("Walking_*", "", true, true).is_empty(), "what is shown is kept in the scene")
        	show.pressed.emit()
        	await wait()
        	expect(root.find_children("Walking_*", "", true, false).is_empty(), "the characters stay after the preview")

        	EditorInterface.save_scene()
        	await wait(20)
        	EditorInterface.reload_scene_from_path("__SCENE__")
        	await wait(20)
        	root = EditorInterface.get_edited_scene_root()
        	await select([find(root, "a1")])
        	await ready_day()
        	expect(row("part1_line") != null and row("part2_line") != null and row("other1_flag") != null, "the day is not there after opening the scene again")
        """;
}
