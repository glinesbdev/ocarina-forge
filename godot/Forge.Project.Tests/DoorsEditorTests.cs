using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticDoors;

namespace OcarinaForge.Project.Tests;

/// <summary>A door of a dungeon in a real editor: its lock, its bars, whose keys open it and what is drawn on it, and what its scene then exports.</summary>
[Collection("Headless editor")]
[Trait("Area", "Maps")]
public sealed class DoorsEditorTests : IDisposable
{
    const string Static = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml", MapChest = "Obj_TBox_A_02", SmallChest = "Obj_TBox_A_01";

    readonly TempFolder _folder = new("forge-doors-editor");

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task ADoorIsLockedAndBarredInTheInspectorAndExported()
    {
        string dump = Game(Path.Combine(_folder.Path, "dump")), project = Path.Combine(_folder.Path, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", Static));
        var (entry, bank) = NewMaps.Add(project, "Cellar", "KokiriForest_Child", blank: false);
        MapAdding.Apply(project, NewMaps.Open(ManifestStore.LoadRequest(project)), [bank], replaceExisting: false);
        Assert.Equal(0, GodotRun.Forge("reimport", project));
        GodotRun.AddPlugin(project, "doors_check", Check.Replace("__SCENE__", MapPaths.ForBanc(bank).Actors).Replace("__GAME__", MapPaths.ForBanc(Static).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/doors_check/plugin.cfg\""));
        await GodotRun.Checks(project, "DOORS");
        Assert.Equal(NewMaps.OwnDungeon, Assert.Single(ManifestStore.LoadRequest(project).NewMaps).Dungeon);

        string mods = Path.Combine(_folder.Path, "mods");
        string said = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/doors");
        string mod = Path.Combine(mods, "doors");
        var patches = Directory.GetFiles(Path.Combine(mod, "patches"), "*.json", SearchOption.AllDirectories).Select(File.ReadAllText).ToList();
        string added = string.Concat(patches.Where(text => text.Contains(Hinged)));
        // One lock on the gate, as its bars are behind it, and two on each of the doors on hinges, of which one is a copy of the game's.
        Assert.Equal(5, Times(added, $"\"{Lock}\""));
        Assert.Equal(1, Times(added, $"\"{Bars}\""));
        Assert.Equal(1, Times(added, $"\"{BossLock}\""));
        Assert.Contains("4 doors", said);
        Assert.Contains("locked doors", said);
        Assert.DoesNotContain("do not open", said);

        static int Times(string text, string word) => text.Split(word).Length - 1;
    }

    static string Game(string root)
    {
        string dump = SyntheticDump.Write(root), romfs = Path.Combine(dump, "romfs");
        SyntheticSwitches.Add(dump);
        SyntheticDoors.Add(dump);
        foreach (string actor in SyntheticDoors.Actors.Concat([Lock, BossLock, Bars, SyntheticSwitches.Step, SmallChest, MapChest]).Distinct())
            File.WriteAllBytes(Path.Combine(romfs, "Model", $"{actor}.{actor}.bfres"), SyntheticDump.TreeBytes());
        var locked = Place(Hinged, 0xb1, 3);
        locked["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(0xb2), ["Gyaml"] = "Reference", ["Src"] = new BymlU64(0xb1) } };
        SyntheticSwitches.Put(dump, Static, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Place(SyntheticSwitches.Step, 0xa1, 1), locked, Place(Lock, 0xb2, 3), Place(Gate, 0xb3, 5), Place(Boss, 0xb4, 7), Place(Cell, 0xb5, 9),
                Holds(SmallChest, 0xc1, 11, DungeonKeys.SmallKey), Holds(MapChest, 0xc2, 13, "Item_Dungeon_Map"), Place(Bars, 0xb6, 15),
            },
            ["Rails"] = new List<object?>(),
            ["FilePath"] = "Work/Banc/Scene/KokiriForest/KokiriForest_Child.bcett.json",
        }));
        // (which chests hold what is read of the game's packed files alone)
        SyntheticSwitches.Put(dump, "Banc/Zz/Zz_Room_Static.bcett.byml.zs", ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
            { ["Actors"] = new List<object?> { Holds(MapChest, 0xd1, 0, "Item_Dungeon_Map"), Holds(SmallChest, 0xd2, 0, DungeonKeys.SmallKey) } })));
        SyntheticSwitches.Put(dump, "RSDB/GameBancInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?> { new Dictionary<string, object?> { ["__RowId"] = "KokiriForest_Child", ["BancPath"] = "Work/Banc/Scene/KokiriForest/KokiriForest_Child.bcett.json" } }));
        SyntheticSwitches.Put(dump, "Banc/GameBancParam/KokiriForest_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
            { ["Banc"] = new Dictionary<string, object?> { ["Main"] = "Work/Banc/Scene/KokiriForest/KokiriForest_Child.bcett.json" } }));
        SyntheticSwitches.Put(dump, "RSDB/DungeonParam.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?>
            { new Dictionary<string, object?> { ["__RowId"] = NewMaps.OwnDungeon, ["TargetGameData"] = new BymlU32(6) } }));
        SyntheticSwitches.Put(dump, $"{NewMapSource.DungeonFolder}/{NewMaps.OwnDungeon}.game__scene__DungeonParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?> { ["TargetGameData"] = new BymlU32(6) }));
        return dump;

        static Dictionary<string, object?> Place(string actor, ulong hash, float x) =>
            new() { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f } };
        static Dictionary<string, object?> Holds(string actor, ulong hash, float x, string item)
        {
            var placed = Place(actor, hash, x);
            placed[PlacementParameters.Key] = new Dictionary<string, object?> { [DropContents.Actor] = item };
            return placed;
        }
    }

    const string Check = """
        @tool
        extends EditorPlugin

        const SCENE = "__SCENE__"
        const GAME = "__GAME__"
        var part_name = "Switches and doors"

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("DOORS FAIL ", what)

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
        		if found.title == part_name and not found.is_queued_for_deletion():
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
        	# (Ctrl+Z goes through the editor's own, which says so)
        	manager.version_changed.emit()
        	await wait()

        func flags():
        	var found = {}
        	for flag in JSON.parse_string(FileAccess.get_file_as_string("res://mod/flags.json"))["flags"]:
        		found[flag["name"]] = "kept" if flag.get("kept", false) else "resets" if flag.get("resets", false) else ""
        	return found

        # One from the Game Library, as it puts them in a scene.
        func library(actor, name, x):
        	var root = EditorInterface.get_edited_scene_root()
        	var made = load("res://models/%s/%s.tscn" % [actor, actor]).instantiate(PackedScene.GEN_EDIT_STATE_INSTANCE)
        	made.name = name
        	made.set_meta("ocarina_new_hash", "40000000000000%02x" % x)
        	root.add_child(made, true)
        	made.owner = root
        	made.position = Vector3(x, 0, 0)
        	return made

        func copy(node):
        	var made = node.duplicate()
        	node.get_parent().add_child(made, true)
        	made.owner = EditorInterface.get_edited_scene_root()
        	return made

        # What the scene's file is to hold.
        func owned(root):
        	return root.find_children("*", "", true, false).filter(func(node): return node.owner == root).size()

        func drawn(door):
        	await wait()
        	return EditorInterface.get_base_control().get_tree().root.find_children("DoorView", "", true, false)[0].Places(door)

        func run():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	EditorInterface.open_scene_from_path(GAME)
        	await wait(10)
        	var root = EditorInterface.get_edited_scene_root()
        	await select([find(root, "b1")])
        	for i in 300:
        		if not says("Reading the game"):
        			break
        		await wait(1)
        	expect(says("cannot have two") and row("locked_with") == null, "a door of the game's: %s %s" % [shown(), texts()])
        	await select([copy(find(root, "b1"))])
        	same(value("locked_with"), "A small key", "the lock of a copy of the game's")
        	expect(says("This map counts no keys, so no key opens it. Only a new map"), "a map of the game's: %s" % [texts()])
        	expect(row("own_dungeon") == null, "a map of the game's gets a dungeon")

        	EditorInterface.open_scene_from_path(SCENE)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	var step = find(root, "a1")
        	var nodes = owned(root)

        	# A plain gate begins with nothing, and looking leaves it so.
        	var gate = library("Obj_Zz_SwitchShutter", "MyGate", 20)
        	await select([gate])
        	same(value("locked_with"), "Nothing", "what a new gate is locked with")
        	expect(row("keys_go_to") == null and row("comes_back_locked") == null and row("own_dungeon") == null, "a plain gate: %s" % [shown()])
        	expect(gate.get_meta_list().all(func(meta): return not meta in ["ocarina_locked_with", "ocarina_barred_front", "ocarina_barred_behind"]), "looking changed the gate")
        	same((await drawn(gate)).size(), 0, "what is drawn on a plain gate")

        	# Its lock, and whose keys.
        	await edit("locked_with", "A small key")
        	same(gate.get_meta("ocarina_locked_with", ""), "small_key", "the lock in the scene")
        	expect(says("This map counts no keys, so no key opens it.") and row("keys_go_to") == null, "a map without keys: %s" % [texts()])
        	same((await drawn(gate)).size(), 2, "the locks drawn on a gate")
        	await undo(gate)
        	expect(not gate.has_meta("ocarina_locked_with"), "an undo left the lock")
        	same((await drawn(gate)).size(), 0, "what is drawn after an undo")
        	await undo(gate, true)
        	await press("own_dungeon")
        	expect(row("keys_go_to") != null and row("own_dungeon") == null, "a map with its own dungeon: %s %s" % [shown(), texts()])
        	same(value("keys_go_to"), "Its own dungeon", "whose keys")
        	var manager = EditorInterface.get_editor_undo_redo()
        	var global = manager.get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)
        	global.undo()
        	await wait(10)
        	expect(row("own_dungeon") != null, "an undo left the dungeon: %s" % [shown()])
        	global.redo()
        	await wait(10)
        	expect(row("own_dungeon") == null, "a redo did not give the dungeon")
        	expect(says("2 doors here are locked with a small key, and 1 small key is to find here."), "the count: %s" % [texts()])

        	# Its bars: a switch by the node, and both sides.
        	await edit("barred_behind_on_0", step)
        	var flag = step.get_meta("ocarina_turns_on", "")
        	expect(flag.length() > 0, "no flag was made")
        	same(Array(gate.get_meta("ocarina_barred_behind", [])), [flag], "what the bars behind wait for")
        	same(flags().get(flag), "kept", "the new flag")
        	same(value("barred_behind_1"), step, "the switch in the gate's row")
        	expect(says("the lock is on the other side alone"), "a lock and bars: %s" % [texts()])
        	same((await drawn(gate)).size(), 2, "one lock and the bars")
        	await edit("barred_front_on_0", step)
        	expect(says("those in front are not"), "bars on both sides of a locked gate: %s" % [texts()])
        	await undo(gate)
        	expect(not gate.has_meta("ocarina_barred_front"), "an undo left the bars in front")
        	await select([step])
        	expect("MyGate" in str(value("used_by")), "what the switch works: %s" % value("used_by"))
        	# The flag's new name is the gate's too.
        	await edit("turns_on", "My_Bars")
        	same(Array(gate.get_meta("ocarina_barred_behind", [])), ["My_Bars"], "the bars after the flag's new name")

        	# What is drawn is no part of the scene, and goes with the door.
        	same(owned(root), nodes + 1, "the nodes of the scene")
        	var before = await drawn(gate)
        	gate.position += Vector3(0, 0, 4)
        	gate.rotation = Vector3(0, PI / 2, 0)
        	await wait()
        	var after = await drawn(gate)
        	for i in before.size():
        		var moved = gate.transform * Transform3D(Basis(), Vector3(20, 0, 0)).affine_inverse() * before[i]
        		expect(after[i].is_equal_approx(moved), "%s was drawn at %s and not %s" % [i, after[i], moved])

        	# A second one is a door of its own.
        	var second = copy(gate)
        	await select([second])
        	same(value("locked_with"), "A small key", "the lock of a duplicate")
        	await edit("locked_with", "Nothing")
        	same(gate.get_meta("ocarina_locked_with", ""), "small_key", "the first after the second was unlocked")
        	second.free()

        	# The other kinds.
        	var hinged = library("Obj_Zz_Door", "MyDoor", 24)
        	await select([hinged])
        	expect(row("barred_front_on_0") == null and row("barred_behind_on_0") == null, "a door on hinges: %s %s" % [shown(), texts()])
        	await edit("locked_with", "A small key")
        	expect(not says("Preview"), "a played door is a Preview")
        	expect(says("3 doors here are"), "the count: %s" % [texts()])
        	await edit("comes_back_locked", true)
        	same(hinged.get_meta("ocarina_comes_back", false), true, "what a load does")
        	var boss = library("Obj_Zz_Door_Boss", "MyBoss", 28)
        	await select([boss])
        	same(value("locked_with"), "The boss key", "what a boss door begins with")
        	expect(not says("Preview"), "a played boss door is a Preview")
        	await edit("locked_with", "Nothing")
        	expect(says("Preview"), "a boss door without a lock is no Preview: %s" % [texts()])
        	await edit("locked_with", "The boss key")
        	expect(row("barred_front_on_0") == null and row("barred_behind_on_0") != null, "a boss door: %s" % [shown()])
        	var cell = library("Obj_Zz_Door_Cell", "MyCell", 32)
        	await select([cell])
        	expect(says("does not open") and row("locked_with") == null, "a cell: %s" % [texts()])
        	cell.free()
        	await select([copy(find(root, "b1"))])
        	same(value("locked_with"), "A small key", "the lock of a copy of the game's in a new map")

        	# A chest: what it holds counts here, and the game has a map in another.
        	part_name = "Contents"
        	var chest = library("Obj_TBox_A_01", "MyChest", 36)
        	chest.rotation = Vector3(0, 1, 0)
        	chest.set_meta("ocarina_params", {"Drop__DropActor": "Item_Dungeon_Map"})
        	await select([chest])
        	expect(says("It has it in Obj_TBox_A_02"), "a map in a small chest: %s %s" % [shown(), texts()])
        	expect(not says("counted nowhere"), "a map with a dungeon counts nothing")
        	await press("change_chest")
        	await wait(10)
        	var made = root.find_children("*", "", true, false).filter(func(node): return node.scene_file_path.ends_with("Obj_TBox_A_02.tscn") and node.get_meta("ocarina_params", {}).get("Drop__DropActor") == "Item_Dungeon_Map")
        	same(made.size(), 1, "the chests changed")
        	if made.size() == 1:
        		expect(made[0].position == Vector3(36, 0, 0) and is_equal_approx(made[0].rotation.y, 1), "the new chest's place")
        		expect(chest.get_parent() == null, "the old chest is still there")
        		await undo(root)
        		expect(chest.get_parent() != null and made[0].get_parent() == null, "the undo of a change")

        	EditorInterface.save_scene()
        	await wait(10)
        	EditorInterface.reload_scene_from_path(SCENE)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	part_name = "Switches and doors"
        	await select([root.find_child("MyGate", true, false)])
        	same(value("barred_behind_1"), find(root, "a1"), "the switch after a save")
        	same((await drawn(root.find_child("MyGate", true, false))).size(), 2, "what is drawn after a save")
        	print("DOORS done")
        	get_tree().quit()
        """;
}
