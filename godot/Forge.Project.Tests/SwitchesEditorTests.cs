using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticSwitches;

namespace OcarinaForge.Project.Tests;

/// <summary>"Switches and doors" in the Inspector of a real editor, and what its scene then exports.</summary>
[Collection("Headless editor")]
[Trait("Area", "Actors")]
public sealed class SwitchesEditorTests : IDisposable
{
    const string Folder = "Banc/KokiriForest/KokiriForest_";
    const string Static = Folder + "Child_Static.bcett.byml.zs", Dynamic = Folder + "Child_Dynamic.bcett.byml.zs";

    readonly TempFolder _folder = new("forge-switches");
    string Root => _folder.Path;

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task ASwitchAndAGateAreTiedInTheInspectorAndExported()
    {
        string dump = Game(Path.Combine(Root, "dump")), project = Path.Combine(Root, "project");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Static], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ProjectFlags.Put(project, new ProjectFlag("My_Count", Number: true));
        ProjectFlags.Put(project, new ProjectFlag("My_Plain"));
        GodotRun.AddPlugin(project, "switches_check", Check.Replace("__SCENE__", MapPaths.ForBanc(Static).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/switches_check/plugin.cfg\""));
        await GodotRun.Checks(project, "SWITCHES");

        string mods = Path.Combine(Root, "mods");
        string said = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/set");
        string mod = Path.Combine(mods, "set");
        var patch = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(Path.Combine(mod, "patches"), "*Child_Static*", SearchOption.AllDirectories)
            .Single(file => File.ReadAllText(file).Contains("AiGroups"))))!["ops"]!.AsArray();
        var groups = patch.Where(op => ((string)op!["path"]!).StartsWith("AiGroups", StringComparison.Ordinal)).ToList();
        var modules = Directory.GetFiles(Path.Combine(mod, "romfs", "Logic"), "ForgeTie_*.logic.module.ainb").Select(file => AinbFile.Read(File.ReadAllBytes(file))).ToList();
        // The step switch, the timed one, the chest and its copy, the new torch, the counter, and the gate that waits for them.
        Assert.Equal(7, modules.Count);
        Assert.Equal(7, groups.Count);
        // The mod's own chest has a switch of its own in the save, by its number: without it, it is shut again after a load and gives its key twice.
        var chests = groups.Select(op => op!["value"]!["References"]![0]!).Where(member => ((string)member["Id"]!).StartsWith(Chest, StringComparison.Ordinal))
            .Select(member => member["Reference"]!.GetValue<ulong>()).ToList();
        Assert.Contains(0xa4UL, chests);
        ulong own = Assert.Single(chests, hash => hash != 0xa4);
        string content = string.Concat(Directory.GetFiles(Path.Combine(mod, "src"), "*.ts", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains($"  [\"{own}\", \"4349272251343787229\"],", content);
        Assert.Contains("flags: [{ op: \"item\", name, from, saved: true }]", content);
        Assert.DoesNotContain($"[\"{0xa4}\"", content);
        var gate = Assert.Single(modules, module => module.Nodes.Any(node => node.Name == "ActorLogicShutter"));
        Assert.Contains(gate.Nodes, node => node.Name == "OperateAND");
        var counter = Assert.Single(modules, module => module.Nodes.Any(node => node.Name == "ActorLogicEnemyCounter"));
        Assert.Contains(counter.Nodes.SelectMany(node => node.Inputs), input => input.Name == "MaxNum" && input.Value is 2);
        // What the game keeps in the map's dynamic file, and a new torch of that kind, are in the static one with their logic.
        Assert.DoesNotContain(Directory.GetFiles(mod, "*Child_Dynamic*", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains(Torch));
        Assert.DoesNotContain("Switches and doors is not exported", said);
    }

    static string Game(string root)
    {
        string dump = SyntheticDump.Write(root), romfs = Path.Combine(dump, "romfs");
        Add(dump);
        foreach (string actor in Classes.Keys)
            File.WriteAllBytes(Path.Combine(romfs, "Model", $"{actor}.{actor}.bfres"), SyntheticDump.TreeBytes());
        Bank(Static, [Place(Step, 0xa1, 1), Place(Timed, 0xa2, 2), Place(Gate, 0xa3, 3), Place(Chest, 0xa4, 4), Place(Enemy, 0xe1, 5), Place(Enemy, 0xe2, 7),
            Place(Gate, 0xb2, 9), Place(Bare, 0xd1, 11)],
            [new Dictionary<string, object?>
            {
                ["Hash"] = new BymlU64(0x99), ["Logic"] = "Logic/Module/Zz/Zz_All_0001.logic.module.ain",
                ["References"] = new List<object?> { new Dictionary<string, object?> { ["Id"] = "One", ["Path"] = "One", ["Reference"] = new BymlU64(0xa3) } },
            }]);
        Bank(Dynamic, [Place(Torch, 0xf1, 12), Place(Enemy, 0xf2, 13)], null);
        return dump;

        void Bank(string path, List<object?> actors, List<object?>? groups)
        {
            var bank = new Dictionary<string, object?> { ["Actors"] = actors, ["Rails"] = new List<object?>() };
            if (groups is not null) bank["AiGroups"] = groups;
            string file = Path.Combine(romfs, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, ZstdFrames.Compress(BymlWriter.Dump(bank)));
        }

        static Dictionary<string, object?> Place(string actor, ulong hash, float x) =>
            new() { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f } };
    }

    const string Check = """
        @tool
        extends EditorPlugin

        const SCENE = "__SCENE__"
        const PART = "Switches and doors"

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("SWITCHES FAIL ", what)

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

        func section():
        	for found in EditorInterface.get_inspector().find_children("*", "FoldableContainer", true, false):
        		if found.title == PART and not found.is_queued_for_deletion():
        			return found
        	return null

        func row(name):
        	var part = section()
        	return null if part == null else part.get_child(0).get_node_or_null(name)

        func value(name):
        	var field = row(name)
        	return "(no %s)" % name if field == null else field.get_edited_object().get(field.get_edited_property())

        func edit(name, to):
        	var field = row(name)
        	if field == null:
        		expect(false, "no field %s: %s" % [name, shown()])
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait()

        func revert(name):
        	var field = row(name)
        	if field == null or not field.get_edited_object().property_can_revert(field.get_edited_property()):
        		expect(false, "no arrow at %s" % name)
        		return
        	await edit(name, field.get_edited_object().property_get_revert(field.get_edited_property()))

        func press(name):
        	var field = row(name)
        	if field == null:
        		expect(false, "no button %s: %s" % [name, shown()])
        		return
        	field.get_node("Button").pressed.emit()
        	await wait(10)

        func shown():
        	var part = section()
        	return [] if part == null else part.get_child(0).get_children().map(func(each): return str(each.name))

        func says(words):
        	var part = section()
        	if part != null:
        		for label in part.find_children("*", "Label", true, false):
        			if words in label.text:
        				return true
        	return false

        func texts():
        	var part = section()
        	return [] if part == null else part.find_children("*", "Label", true, false).map(func(each): return each.text)

        func undo(node, redo = false):
        	var manager = EditorInterface.get_editor_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(node))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	await wait()

        func flags():
        	var found = {}
        	for flag in JSON.parse_string(FileAccess.get_file_as_string("res://mod/flags.json"))["flags"]:
        		found[flag["name"]] = "kept" if flag.get("kept", false) else "resets" if flag.get("resets", false) else ""
        	return found

        # What the list of the Flags dock says of one.
        func docked(flag):
        	for list in EditorInterface.get_base_control().get_tree().root.find_children("*", "ItemList", true, false):
        		for i in list.item_count:
        			if list.get_item_text(i).begins_with(flag + ": "):
        				return list.get_item_text(i)
        	return ""

        func waits(node):
        	return Array(node.get_meta("ocarina_waits_for", []))

        func run():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	EditorInterface.open_scene_from_path(SCENE)
        	await wait(10)
        	var root = EditorInterface.get_edited_scene_root()
        	var step = find(root, "a1")
        	var timed = find(root, "a2")
        	var grouped = find(root, "a3")
        	var chest = find(root, "a4")
        	var gate = find(root, "b2")
        	var enemies = [find(root, "e1"), find(root, "e2")]
        	var before = flags()

        	# What the game's logic is, is read in the background the first time.
        	await select([gate])
        	for i in 300:
        		if not says("Reading the game"):
        			break
        		await wait(1)
        	same(value("waits_on_0"), null, "a gate that waits for nothing: %s" % [shown()])
        	expect(gate.get_meta_list().all(func(meta): return not meta.begins_with("ocarina_waits")), "looking changed the gate")

        	# Naming a switch makes its flag, in one step to undo.
        	await edit("waits_on_0", step)
        	var flag = step.get_meta("ocarina_turns_on", "")
        	expect(flag.length() > 0 and "StepSwitch" in flag, "the new flag is %s" % flag)
        	same(waits(gate), [flag], "what the gate waits for")
        	same(flags().get(flag), "kept", "the new flag in the project")
        	same(value("waits_1"), step, "the switch in the gate's row")
        	await undo(gate)
        	expect(not step.has_meta("ocarina_turns_on") and not gate.has_meta("ocarina_waits_for"), "an undo left a tie")
        	same(flags(), before, "the flags after an undo")
        	await undo(gate, true)
        	same(step.get_meta("ocarina_turns_on", ""), flag, "the switch after a redo")
        	same(flags().get(flag), "kept", "the flag after a redo")

        	# The switch's own rows: what it works, and what a load does.
        	await select([step])
        	same(value("turns_on"), flag, "what the switch turns on")
        	same(value("used_by"), str(gate.name), "what it works")
        	same(value("resets"), false, "a new switch resets on load")
        	expect(not says("Preview"), "a played actor is a Preview")
        	await edit("resets", true)
        	same(flags().get(flag), "resets", "the flag that resets")
        	expect(not says("Preview"), "a reset is called unseen")
        	await undo(step)
        	same(flags().get(flag), "kept", "the flag after an undo of that")
        	await edit("turns_on", "My_Count")
        	expect(says("holds a number"), "a number is a switch")
        	await edit("turns_on", "Zz_Told")
        	expect(says("the game's own"), "a flag of the game's is turned on")
        	same(step.get_meta("ocarina_turns_on", ""), flag, "the flag after refused ones")
        	# What was tied to it stays tied under another name.
        	await edit("turns_on", "My_Cellar")
        	same(waits(gate), ["My_Cellar"], "the gate after its switch got another flag")
        	same(flags().get("My_Cellar"), "kept", "a flag made by its name")
        	await edit("turns_on", "My_Plain")
        	expect(says("neither kept in the save nor"), "nothing says how long a flag stays")
        	await press("keep")
        	same(flags().get("My_Plain"), "kept", "the flag after the button")
        	same(value("resets"), false, "the box after the button")

        	# A second one, that goes off by itself.
        	await select([gate])
        	await edit("waits_on_1", timed)
        	var other = timed.get_meta("ocarina_turns_on", "")
        	same(waits(gate), ["My_Plain", other], "two to wait for")
        	same(flags().get(other), "resets", "a timed switch's flag")
        	expect(not says("Preview"), "a gate that waits for several is called unseen")
        	await edit("waits_on_2", gate)
        	expect(says("cannot wait for itself"), "a gate waits for itself")
        	await edit("waits_flag_2", "Nobody_Has_This")
        	expect(says("There is no flag Nobody_Has_This"), "an unknown flag is taken")
        	await edit("waits_flag_2", "My_Count")
        	expect(says("holds a number"), "a number is waited for")
        	await edit("waits_flag_2", "Zz_Told")
        	same(waits(gate), ["My_Plain", other, "Zz_Told"], "a flag of the game's to wait for")
        	same(value("waits_3_flag"), "Zz_Told", "its row")
        	await revert("waits_3_flag")
        	same(waits(gate).size(), 2, "the lines after the arrow")
        	await select([timed])
        	expect(row("resets") == null and says("goes off when its time is up"), "a timed switch: %s" % [shown()])

        	# What cannot be done is said.
        	await select([grouped])
        	expect(says("cannot have two") and row("waits_on_0") == null, "a gate of the game's logic: %s" % [shown()])
        	await select([find(root, "f1")])
        	expect(says("dynamic file") and row("turns_on") == null, "a torch of the dynamic file: %s" % [shown()])
        	await select([find(root, "d1")])
        	expect(says("no logic of its own"), "an actor without logic: %s" % [shown()])
        	await select([gate])
        	await edit("waits_1", find(root, "f1"))
        	expect(says("dynamic file"), "a torch of the dynamic file is taken")
        	await edit("waits_1", find(root, "d1"))
        	expect(says("turns nothing on"), "what turns nothing on is taken")
        	same(waits(gate), ["My_Plain", other], "the lines after refused ones")

        	# A chest that appears, and what it holds stays its own.
        	await select([chest])
        	expect(row("waits_on_0") != null and row("waits_on_0").label == "Appears when", "a chest's row")
        	await edit("waits_on_0", step)
        	same(waits(chest), ["My_Plain"], "what the chest waits for")
        	# A second one is the mod's own, and holds a small key.
        	var keyed = chest.duplicate()
        	chest.get_parent().add_child(keyed, true)
        	keyed.owner = root
        	keyed.set_meta("ocarina_params", {"Drop__DropActor": "Item_Dungeon_SmallKey"})
        	same(waits(keyed), ["My_Plain"], "what the copy of the chest waits for")

        	# A torch from the library, which burns from the start: nothing waits for it.
        	var torch = load("res://models/Obj_CandleStick_A_02/Obj_CandleStick_A_02.tscn").instantiate()
        	torch.name = "NewTorch"
        	torch.set_meta("ocarina_new_hash", "4000000000000abc")
        	step.get_parent().add_child(torch, true)
        	torch.owner = root
        	await select([torch])
        	await edit("lit", true)
        	same(torch.get_meta("ocarina_lit", false), true, "a lit torch")
        	expect(row("turns_on") == null, "a lit torch turns something on")
        	await select([gate])
        	await edit("waits_on_2", torch)
        	expect(says("burns from the start"), "a lit torch is waited for")

        	# A duplicated switch shares its flag until it is given one of its own.
        	var copy = step.duplicate()
        	step.get_parent().add_child(copy, true)
        	copy.owner = root
        	await select([copy])
        	expect(says("one of them is enough"), "nothing says that two switches share a flag")
        	await press("own_flag")
        	expect(copy.get_meta("ocarina_turns_on") != "My_Plain" and flags().has(copy.get_meta("ocarina_turns_on")), "the copy's own flag")
        	copy.free()

        	# Enemies come back: a counter takes the place of their flags.
        	await select([enemies[0]])
        	await edit("turns_on", "My_Beaten")
        	expect(says("It comes back when the map loads again"), "nothing says that an enemy comes back")
        	await undo(enemies[0])
        	var doors = waits(gate)
        	await select([gate])
        	await edit("waits_on_2", enemies[0])
        	await edit("waits_on_3", enemies[1])
        	same(waits(gate).size(), 4, "two enemies more to wait for")
        	var folder = enemies[0].get_parent()
        	var actors = folder.get_child_count()
        	await press("count_together")
        	same(folder.get_child_count(), actors + 1, "the actors with a counter: %s" % [texts()])
        	var counter = folder.get_child(actors)
        	expect(str(counter.name).begins_with("Obj_EnemyCounter_A_01_"), "the counter is %s" % counter.name)
        	same(Array(counter.get_meta("ocarina_link", [])).map(func(path): return counter.get_node(path)), enemies, "what it counts")
        	same(waits(gate), doors + [counter.get_meta("ocarina_turns_on")], "the counter in place of the enemies")
        	same(counter.position, Vector3(6, 0, 0), "the counter's place")
        	await undo(gate)
        	expect(folder.get_child_count() == actors and waits(gate).size() == 4, "the undo of a counter")
        	await undo(gate, true)
        	same(waits(gate).size(), 3, "the redo of a counter")
        	for enemy in enemies:
        		enemy.remove_meta("ocarina_turns_on")
        	await select([counter])
        	expect(says("It counts 2 enemies"), "the counter's own rows: %s" % [shown()])
        	await select([enemies[0], find(root, "f2")])
        	await press("count")
        	expect(says("cannot be counted"), "an enemy of the dynamic file is counted")

        	EditorInterface.save_scene()
        	await wait(10)
        	EditorInterface.reload_scene_from_path(SCENE)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	await select([find(root, "b2")])
        	same(value("waits_1"), find(root, "a1"), "the switch after a save")
        	expect(value("waits_3") is Node3D, "the counter after a save")

        	# A switch that is gone: the flag stays, and it is said.
        	find(root, "a1").free()
        	await select([find(root, "b2")])
        	same(value("waits_1_flag"), "My_Plain", "the row of a switch that is gone")
        	expect(says("Nothing in this scene turns on My_Plain"), "nothing says that a switch is gone")
        	print("SWITCHES done")
        	get_tree().quit()
        """;
}
