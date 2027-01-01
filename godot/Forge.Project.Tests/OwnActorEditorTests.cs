using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// An author's own actors in the editor: made from a placed one and from the Game Library, edited in the Inspector, placed, their
/// folders renamed and deleted in FileSystem, and exported.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "Actors")]
public sealed class OwnActorEditorTests : IDisposable
{
    const string Child = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs", Mod = "local/own";

    readonly TempFolder _folder = new("forge-own-actor-editor");
    string Root => _folder.Path;

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task AnActorIsMadeEditedPlacedRenamedAndDeleted()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump")), project = Path.Combine(Root, "project");
        SyntheticActors.Write(dump);
        BymlU64 Hash(ulong hash) => new(hash);
        string bank = Path.Combine(dump, "romfs", Child);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = SyntheticActors.Girl, ["Hash"] = Hash(0xa1), ["Translate"] = new List<object?> { 1f, 2f, 3f },
                    ["Dynamic"] = new Dictionary<string, object?> { ["Speed"] = 2.5f }, ["Presence"] = new PlacementCondition("Town_Open").Value,
                },
                new Dictionary<string, object?> { ["Gyaml"] = SyntheticActors.Wolf, ["Hash"] = Hash(0xa2), ["Translate"] = new List<object?> { 4f, 0f, 0f } },
            },
            ["Rails"] = new List<object?>(),
        })));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Child], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        // The mod's own id, which is not the one it is exported under: Longshot makes the actors' names of this one.
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(ModOverlay.Path(project)).FullName, LongshotManifest.Toml),
            $"id = \"{Mod}\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        var maps = MapPaths.ForBanc(Child);
        GodotRun.AddPlugin(project, "own_check", Check.Replace("__ACTORS__", maps.Actors).Replace("__MAP__", maps.Scene));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/own_check/plugin.cfg\""));
        await GodotRun.Checks(project, "OWN");
        // Then their folders, in an editor that has none of the maps open yet. A rule names one of them.
        Blocks.Save(project, [Blocks.NewRow("hit", ":ZeldaOne", null) with { Then = [Blocks.Log("hit")] }]);
        GodotRun.AddPlugin(project, "own_check", (ModFilesDockTests.Shared + Folders).Replace("__ACTORS__", maps.Actors).Replace("__MAP__", maps.Scene));
        await GodotRun.Checks(project, "FILES");

        string mods = Path.Combine(Root, "mods");
        await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/other", "--remove-actors");
        string all = string.Join('\n', Directory.GetFiles(Path.Combine(mods, "other"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".ts" or ".json").Select(File.ReadAllText));
        string girl = OwnActors.GameName(Mod, new OwnActor("Zelma", SyntheticActors.Girl)), wolf = OwnActors.GameName(Mod, new OwnActor("SnowFang", SyntheticActors.Wolf));
        foreach (string part in new[] { "id: \"Zelma\"", $"from: \"{SyntheticActors.Girl}\"", "name: \"Zuri\"", $"\"{girl}\"", "own(\"Zelma\")" }) Assert.Contains(part, all);
        Assert.DoesNotContain("ZeldaOne", all);
        // The wolf's folder was deleted, and its placement is the game's wolf again.
        Assert.DoesNotContain(wolf, all);
        Assert.DoesNotContain("SnowFang", all);
        Assert.Contains($"\"{SyntheticActors.Wolf}\"", all);
    }

    const string Check = """
        @tool
        extends EditorPlugin

        const ACTORS = "__ACTORS__"
        const MAP = "__MAP__"

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("OWN FAIL ", what)

        func same(found, wanted, what):
        	expect(typeof(found) == typeof(wanted) and found == wanted, "%s is %s and not %s" % [what, found, wanted])

        func wait(frames = 6):
        	for i in frames:
        		await get_tree().process_frame

        func scanned():
        	await wait(5)
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(20)

        func each(node):
        	var all = [node]
        	for child in node.get_children():
        		all.append_array(each(child))
        	return all

        func placed(id):
        	return each(EditorInterface.get_edited_scene_root()).filter(func(node): return node.scene_file_path == "res://actors/%s/%s.tscn" % [id, id])

        func open(path):
        	EditorInterface.open_scene_from_path(path)
        	await wait(20)
        	return EditorInterface.get_edited_scene_root()

        func select(node):
        	EditorInterface.get_selection().clear()
        	await wait(2)
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await wait()

        func section(title):
        	for found in EditorInterface.get_inspector().find_children("*", "FoldableContainer", true, false):
        		if found.title == title and not found.is_queued_for_deletion():
        			return found
        	return null

        func row(title, name):
        	var part = section(title)
        	return null if part == null else part.get_child(0).get_node_or_null(name)

        func value(title, name):
        	var field = row(title, name)
        	return "(no %s/%s)" % [title, name] if field == null else field.get_edited_object().get(field.get_edited_property())

        func edit(title, name, to):
        	var field = row(title, name)
        	if field == null:
        		expect(false, "no field %s/%s" % [title, name])
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait()

        # The arrow, as Godot's property editor does it.
        func revert(title, name):
        	var field = row(title, name)
        	if field == null or not field.get_edited_object().property_can_revert(field.get_edited_property()):
        		expect(false, "no arrow at %s/%s" % [title, name])
        		return
        	await edit(title, name, field.get_edited_object().property_get_revert(field.get_edited_property()))

        func press(title, name):
        	var button = row(title, name)
        	if button == null:
        		expect(false, "no button %s/%s" % [title, name])
        		return
        	button.get_node("Button").pressed.emit()
        	await wait(20)

        func says(title, words):
        	var part = section(title)
        	return part != null and part.find_children("*", "Label", true, false).any(func(label): return words in label.text)

        func undo(redo = false):
        	var manager = EditorInterface.get_editor_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(EditorInterface.get_edited_scene_root()))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	await wait()

        func told(id):
        	return JSON.parse_string(FileAccess.get_file_as_string("res://actors/%s/actor.json" % id))

        # The dialog, answered with a name.
        func make(called, turn = null):
        	var ask = null
        	for found in EditorInterface.get_base_control().get_children():
        		if found is ConfirmationDialog and found.title == "Make my own actor" and not found.is_queued_for_deletion():
        			ask = found
        	if ask == null:
        		expect(false, "no dialog for %s" % called)
        		return
        	expect(ask.get_ok_button().disabled, "an actor without a name can be made")
        	var name = ask.find_child("ActorName", true, false)
        	name.text = called
        	name.text_changed.emit(called)
        	expect(not ask.get_ok_button().disabled, "%s cannot be made" % called)
        	expect(called.to_pascal_case() in ask.find_child("Kept", true, false).text, "the dialog does not say where it is kept")
        	expect((ask.find_child("Turn", true, false) != null) == (turn != null), "the dialog offers to turn the wrong ones")
        	ask.get_ok_button().pressed.emit()
        	await scanned()

        func run():
        	await scanned()
        	var up = EditorInterface.get_inspector()
        	while up != null:
        		if up.get_parent() is TabContainer:
        			up.get_parent().current_tab = up.get_index()
        		up = up.get_parent()

        	# From one placed in the map, which becomes it.
        	var root = await open(ACTORS)
        	var girl = each(root).filter(func(node): return node.get_meta("ocarina_hash", "") == "00000000000000a1")[0]
        	var place = girl.transform
        	girl.set_meta("ocarina_day", {"parts": [{"does": "goes", "place": "../../Places/Well"}]})
        	await select(girl)
        	await press("Actor", "make_own")
        	await make("Zelda one", true)
        	var made = placed("ZeldaOne")
        	same(made.size(), 1, "the count of the new actor in the map")
        	if made.is_empty():
        		print("OWN done")
        		get_tree().quit()
        		return
        	expect(not girl.is_inside_tree() and made[0].transform == place, "it does not stand where the other stood")
        	same(made[0].get_meta("ocarina_params", {}), {"Speed": 2.5}, "its parameters")
        	same(made[0].get_meta("ocarina_presence", {}).get("FlagName"), "Town_Open", "its condition")
        	same(made[0].get_meta("ocarina_day", {}), girl.get_meta("ocarina_day"), "its day")
        	made[0].remove_meta("ocarina_day")
        	girl.remove_meta("ocarina_day")
        	await undo()
        	expect(girl.is_inside_tree() and not made[0].is_inside_tree(), "an undo did not bring the game's back")
        	await undo(true)
        	expect(not girl.is_inside_tree() and made[0].is_inside_tree(), "a redo did not turn it again")
        	EditorInterface.save_scene()
        	await wait(10)
        	await select(made[0])
        	same(value("Actor", "made_from"), "Npc_Zz_Girl", "what the placed one is made from")
        	await press("Actor", "open_own")

        	# Its scene, and what the Inspector has for it.
        	root = EditorInterface.get_edited_scene_root()
        	same(root.scene_file_path, "res://actors/ZeldaOne/ZeldaOne.tscn", "the scene its button opens")
        	await select(root)
        	same(value("Your actor", "made_from"), "Npc_Zz_Girl", "what it is made from")
        	same(value("Your actor", "name"), "Zelda one", "its name")
        	expect(row("Your actor", "health") == null and section("Drops") == null, "a character has health or drops")
        	expect(section("Conversation") != null, "a character has no conversation")
        	await edit("Your actor", "name", "Zuri")
        	same(told("ZeldaOne").get("name"), "Zuri", "the name in its file")
        	await undo()
        	same(told("ZeldaOne").get("name"), "Zelda one", "the name after an undo")
        	await undo(true)
        	await edit("Your actor", "range", 90.0)
        	expect(told("ZeldaOne").has("range"), "the range is not kept")
        	await revert("Your actor", "range")
        	expect(not told("ZeldaOne").has("range"), "the arrow left a range")
        	EditorInterface.save_scene()
        	await wait(10)

        	# From the Game Library, whose button opens the new scene.
        	var button = null
        	for found in EditorInterface.get_base_control().find_children("*", "Button", true, false):
        		if found.text == "Make my own from this…" and found.get_parent() is HFlowContainer:
        			button = found
        	expect(button != null and button.disabled, "the library's button is not there, or can be pressed with nothing chosen")
        	var dock = button.get_parent()
        	while not dock.has_method("Find"):
        		dock = dock.get_parent()
        	dock.ShowPage()
        	await wait(20)
        	dock.Find("Enemy_Zz_Wolf")
        	await wait(10)
        	for list in dock.find_children("*", "ItemList", true, false):
        		for at in list.item_count:
        			if list.get_item_metadata(at) is String and list.get_item_metadata(at) == "Enemy_Zz_Wolf":
        				list.select(at)
        				list.item_selected.emit(at)
        	await wait(5)
        	expect(not button.disabled, "the library's button cannot be pressed")
        	button.pressed.emit()
        	await wait(10)
        	await make("Snow fang")
        	root = EditorInterface.get_edited_scene_root()
        	same(root.scene_file_path, "res://actors/SnowFang/SnowFang.tscn", "the scene of the one from the library")
        	await select(root)
        	same(value("Your actor", "health"), 24, "the game's health")
        	same(value("Your actor", "attack"), 8, "the game's attack power")
        	expect(section("Conversation") == null, "an enemy has a conversation")
        	await edit("Your actor", "health", 60)
        	await edit("Your actor", "attack", 16)
        	await edit("Drops", "drops", "Npc_Equipment_001")
        	await edit("Drops", "drop_count", 3)
        	same(value("Your actor", "health"), 60, "its own health")
        	var body = root.get_node("Model").scene_file_path
        	same(value("Look", "looks_like"), "As in the game (Enemy_Zz_Wolf)", "the game's look")
        	await edit("Look", "looks_like", "Enemy_Zz_Wolf_Pale")
        	same(told("SnowFang").get("look"), {"model": "Enemy_Zz_Wolf_Pale"}, "its look")
        	expect(root.get_node("Model").scene_file_path.get_file() == "Enemy_Zz_Wolf_Pale.tscn", "the scene does not show its look")
        	await undo()
        	expect(not told("SnowFang").has("look") and root.get_node("Model").scene_file_path == body, "an undo left the look")
        	await undo(true)
        	expect(told("SnowFang").has("look") and root.get_node("Model").scene_file_path != body, "a redo did not bring the look")
        	await edit("Look", "looks_like", "As in the game (Enemy_Zz_Wolf)")
        	expect(not told("SnowFang").has("look") and root.get_node("Model").scene_file_path == body, "the game's look is not back")
        	await undo()
        	await revert("Your actor", "health")
        	expect(not told("SnowFang").has("health"), "the arrow left the health")
        	EditorInterface.save_scene()
        	await wait(10)

        	# Dropped in the map as Godot drops a scene from FileSystem.
        	root = await open(MAP)
        	var fang = load("res://actors/SnowFang/SnowFang.tscn").instantiate(PackedScene.GEN_EDIT_STATE_INSTANCE)
        	root.add_child(fang, true)
        	fang.owner = root
        	fang.position = Vector3(2, 0, 4)
        	await select(fang)
        	same(value("Actor", "made_from"), "Enemy_Zz_Wolf", "what the dropped one is made from")
        	expect(row("Actor", "open_own") != null and row("Actor", "make_own") == null, "the dropped one has the wrong button")
        	EditorInterface.save_scene()
        	await wait(10)
        	print("OWN done")
        	get_tree().quit()

        """;

    /// <summary>Renames their folders with the FileSystem dock's own menu, and once outside the editor, and deletes one.</summary>
    const string Folders = """
        const ACTORS = "__ACTORS__"
        const MAP = "__MAP__"

        func ask():
        	return get_tree().get_first_node_in_group("ocarina_own_actors").get_node("OwnActorAsk")

        func settled():
        	await noticed()
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(30)

        func placed(map, id):
        	EditorInterface.open_scene_from_path(map)
        	await wait(20)
        	return walk(EditorInterface.get_edited_scene_root()).filter(func(node): return node.scene_file_path == "res://actors/%s/%s.tscn" % [id, id]).size()

        func close():
        	EditorInterface.close_scene()
        	await wait(10)

        # What the file on disk says it needs, which another PC's Godot goes by.
        func needs(map, id):
        	return Array(ResourceLoader.get_dependencies(map)).any(func(needed): return needed.ends_with("::res://actors/%s/%s.tscn" % [id, id]))

        func run():
        	# (Godot opens again what was open last)
        	while EditorInterface.get_edited_scene_root() != null:
        		await close()

        	# The map's actors are a closed scene in Godot's binary form, whose placement goes along.
        	await rename("res://actors/ZeldaOne/", "Zelda")
        	await settled()
        	expect("the scene is not named for its folder", FileAccess.file_exists("res://actors/Zelda/Zelda.tscn") and not FileAccess.file_exists("res://actors/Zelda/ZeldaOne.tscn"))
        	expect("nothing says that its placement went along", told("ZeldaOne is now Zelda. 1 placement went with it. Your blocks say the new name."))
        	expect("the closed map does not need the renamed one", needs(ACTORS, "Zelda"))
        	expect("the renamed one is not placed", await placed(ACTORS, "Zelda") == 1)

        	# Renamed outside the editor, with the scene that places it open.
        	DirAccess.rename_absolute(ProjectSettings.globalize_path("res://actors/Zelda"), ProjectSettings.globalize_path("res://actors/Zed"))
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	expect("the open map does not place the renamed one", await placed(ACTORS, "Zed") == 1)
        	expect("the open map is not saved with it", needs(ACTORS, "Zed"))

        	# And with the dock, whose rename has Godot read the open map again without it.
        	await rename("res://actors/Zed/", "Zelma")
        	await settled()
        	expect("the open map lost the renamed one", await placed(ACTORS, "Zelma") == 1)
        	expect("the open map is not saved with the renamed one", needs(ACTORS, "Zelma"))
        	await close()

        	# A name that is no id is asked about.
        	await rename("res://actors/SnowFang/", "snow fang!")
        	await settled()
        	expect("nothing asks about a name that is no id", ask().visible and ask().dialog_text.contains("snow fang!"))
        	ask().get_ok_button().pressed.emit()
        	await settled()
        	expect("it is not renamed to its id", FileAccess.file_exists("res://actors/SnowFang/SnowFang.tscn") and FileAccess.file_exists("res://actors/SnowFang/actor.json"))
        	expect("the placement is lost", await placed(MAP, "SnowFang") == 1)

        	# A deleted one, with the map open: its placements are the game's again.
        	# (Godot's own Delete puts it in the system's bin, so this only says what it says after that.)
        	for file in DirAccess.get_files_at("res://actors/SnowFang"):
        		DirAccess.remove_absolute(ProjectSettings.globalize_path("res://actors/SnowFang/" + file))
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://actors/SnowFang"))
        	EditorInterface.get_file_system_dock().folder_removed.emit("res://actors/SnowFang/")
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	expect("nothing asks about the placements of a deleted one: " + ask().dialog_text, ask().visible and ask().dialog_text.contains("(1 placement) still places SnowFang"))
        	ask().get_ok_button().pressed.emit()
        	await settled()
        	expect("the deleted one is still placed", await placed(MAP, "SnowFang") == 0 and not needs(MAP, "SnowFang"))
        	expect("the game's does not stand there", walk(EditorInterface.get_edited_scene_root()).any(func(node): return node.scene_file_path.get_file() == "Enemy_Zz_Wolf.tscn" and node.position == Vector3(2, 0, 4)))

        """;
}
