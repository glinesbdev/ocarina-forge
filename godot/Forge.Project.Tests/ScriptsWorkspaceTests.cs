using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
[Trait("Area", "Blocks")]
public sealed class ScriptsWorkspaceTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-scripts-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [GodotFact]
    public async Task TheForgeTabMakesEditsAndDeletesScripts()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string bank = Path.Combine(dump, "romfs", Bank);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));

        GodotRun.AddPlugin(project, "scripts_check",
            Check.Replace("__SRC__", Path.Combine(project, "mod", "src").Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/scripts_check/plugin.cfg\""));

        await GodotRun.Checks(project, "SCRIPTS");
    }

    /// <summary>A map the author made is a map of the game to Blocks, and a name no map has still gets its note.</summary>
    [GodotFact]
    public async Task BlocksKnowsTheProjectsOwnMaps()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        Blocks.Save(project, [Blocks.NewRow("map", "Zz01_ForgeWoods_Child", null), Blocks.NewRow("map", "No_Such_Map", null)]);
        var request = ManifestStore.LoadRequest(project);
        request.NewMaps.Add(new NewMapEntry { Name = "Zz01_ForgeWoods_Child", Label = "Forge Woods", From = "KokiriForest_Child" });
        ManifestStore.SaveRequest(project, request);
        GodotRun.AddPlugin(project, "maps_check", MapsCheck);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/maps_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MAPS");
    }

    /// <summary>An editor plugin that opens Blocks and reads the notes under its two rules.</summary>
    const string MapsCheck = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	run.call_deferred()

        func notes(root):
        	var found = ""
        	for node in root.find_children("*", "", true, false):
        		if (node is Label or node is RichTextLabel) and node.text.contains("no map called"):
        			found += node.text + "\n"
        	return found

        func run():
        	for i in 120:
        		await get_tree().process_frame
        	EditorInterface.set_main_screen_editor("Forge")
        	var blocks = EditorInterface.get_editor_main_screen().find_child("Blocks", true, false)
        	EditorInterface.get_editor_main_screen().find_child("OpenBlocks", true, false).pressed.emit()
        	for i in 1200:
        		await get_tree().process_frame
        		if notes(blocks) != "":
        			break
        	print("MAPS notes ", notes(blocks))
        	if not notes(blocks).contains("No_Such_Map"):
        		print("MAPS FAIL a name no map has got no note")
        	if notes(blocks).contains("Zz01_ForgeWoods_Child"):
        		print("MAPS FAIL the author's own map is said not to be there")
        	print("MAPS done")
        	get_tree().quit()
        """;

    /// <summary>An editor plugin that opens the Forge tab, makes two scripts, types in one, and deletes one.</summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const SRC = "__SRC__"

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("SCRIPTS FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func walk(node):
        	var found = []
        	var pending = [node]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		found.append(next)
        		pending.append_array(next.get_children(true))
        	return found

        func find(root, klass, text = ""):
        	for node in walk(root):
        		if node.is_class(klass) and (text == "" or ("text" in node and node.text == text)):
        			return node
        	return null

        func says_empty(blocks):
        	for node in walk(blocks):
        		if node is Label and node.text.begins_with("No rows yet") and node.is_visible_in_tree():
        			return true
        	return false

        # The Delete buttons of the rows.
        func rows(blocks):
        	return walk(blocks).filter(func(node): return node is Button and node.name == "Delete" and node.is_visible_in_tree())

        func file_text(name):
        	var path = SRC + "/" + name
        	return FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else ""

        # A new script, by the window that asks for its name and what it starts as.
        func make(tab, template):
        	tab.find_child("FileMenu", true, false).get_popup().id_pressed.emit(1)
        	await wait(5)
        	for node in walk(EditorInterface.get_base_control()):
        		if node is ConfirmationDialog and node.name == "NewModScript":
        			var starts = node.find_child("StartsAs", true, false)
        			starts.select(template)
        			starts.item_selected.emit(template)
        			node.get_ok_button().pressed.emit()
        			break
        	await wait(30)

        func run():
        	# (Godot still looks through the project: it has no reader for the first script yet)
        	await wait(40)
        	var main = EditorInterface.get_editor_main_screen()
        	var tab = main.get_node_or_null("Forge")
        	if tab == null:
        		fail("the Forge tab is not in the main screen")
        		finish()
        		return
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	if not tab.is_visible_in_tree():
        		fail("the Forge tab did not show")
        	var page = tab.get_node("View/Pages/ScriptsWorkspace")
        	var code = find(page, "CodeEdit")
        	if code.editable:
        		fail("the code field is open with no script")
        	# The first script is the entry, whatever the template.
        	await make(tab, 1)
        	if not file_text("main.ts").begins_with("import { mapLoaded }"):
        		fail("the first script is not src/main.ts from the template: " + file_text("main.ts"))
        	if not code.editable or not code.text.contains("mapLoaded.on"):
        		fail("the new script is not in the code field")
        	var box = find(tab, "CheckBox", "state.read")
        	if box == null or not box.button_pressed:
        		fail("state.read was not ticked for the map template")
        	if not FileAccess.file_exists(SRC + "/../.scripts.json"):
        		fail("the permissions were not kept")
        	# Typing is kept without pressing Save.
        	code.text = code.text + "\n// typed here\n"
        	code.text_changed.emit()
        	await get_tree().create_timer(1.6).timeout
        	if not file_text("main.ts").contains("// typed here"):
        		fail("what was typed was not written")
        	# A second script is imported by the entry, so that the game runs it.
        	await make(tab, 4)
        	if not FileAccess.file_exists(SRC + "/behaviour.ts"):
        		fail("the behaviour script was not made")
        	if not file_text("main.ts").contains('import "./behaviour.ts";'):
        		fail("the entry does not import the new script: " + file_text("main.ts"))
        	if not (find(tab, "CheckBox", "actors.write").button_pressed):
        		fail("actors.write was not ticked for the behaviour template")
        	# The list shows both, and choosing the first opens it.
        	var files = tab.find_child("DocumentList", true, false)
        	if files.item_count != 2 or files.get_item_text(0) != "main.ts":
        		fail("the file list is wrong: %d items" % files.item_count)
        	files.item_selected.emit(0)
        	await wait(5)
        	if not code.text.contains("typed here") or not code.text.contains('import "./behaviour.ts";'):
        		fail("choosing main.ts did not open what is on disk")
        	# Deleting the second takes its import out of the entry.
        	files.item_selected.emit(1)
        	await wait(5)
        	find(page, "Button", "Delete").pressed.emit()
        	await wait(5)
        	find(page, "ConfirmationDialog").confirmed.emit()
        	await wait(10)
        	if FileAccess.file_exists(SRC + "/behaviour.ts"):
        		fail("the script was not deleted")
        	if files.item_count != 1:
        		fail("the deleted script is still open")
        	if file_text("main.ts").contains("behaviour.ts"):
        		fail("the import of the deleted script stayed in the entry")
        	# The permissions follow the code: typing code that needs one ticks it, says so, and Undo takes it back.
        	files.item_selected.emit(0)
        	await wait(5)
        	code.text = code.text + "\nimport { grant } from 'longshot/items';\ngrant('x');\n"
        	code.text_changed.emit()
        	await get_tree().create_timer(1.6).timeout
        	var grant = find(tab, "CheckBox", "items.grant")
        	if grant == null or not grant.button_pressed:
        		fail("items.grant was not ticked by itself after typing")
        	var note = null
        	for node in walk(tab):
        		if node is Label and node.text.begins_with("Added items.grant"):
        			note = node
        	if note == null:
        		fail("the tab did not say what it added")
        	var undo = tab.find_child("PermissionsPanel", true, false).find_children("*", "Button", true, false).filter(func(node): return node.text == "Undo")[0]
        	if undo == null or not undo.visible:
        		fail("there is no Undo for what was added")
        	else:
        		undo.pressed.emit()
        		await wait(5)
        		if find(tab, "CheckBox", "items.grant").button_pressed:
        			fail("Undo did not untick it")
        		if undo.visible:
        			fail("the note stayed after Undo")
        	# What the game will ask is said, and the player's grant is not written by Forge.
        	var asks = false
        	for node in walk(tab):
        		if node is Label and node.text.contains("you will be asked to allow"):
        			asks = true
        	if not asks:
        		fail("the tab does not say the game asks for the permissions")
        	if FileAccess.get_file_as_string(SRC + "/../.scripts.json").contains('"granted"'):
        		fail("a grant was written")
        	# A script changed outside Godot: coming back to the tab ticks what it needs.
        	var outside = FileAccess.open(SRC + "/outside.ts", FileAccess.WRITE)
        	outside.store_string("import { press } from 'longshot/input';\npress('a');\n")
        	outside.close()
        	tab.call("Shown")
        	await wait(5)
        	if not find(tab, "CheckBox", "input.write").button_pressed:
        		fail("input.write was not ticked for a script made outside Godot")
        	# Blocks takes the place of the editor. What is typed is written first, and the editor then shows what Blocks wrote.
        	files.item_selected.emit(0)
        	await wait(5)
        	code.text = code.text + "\n// typed before blocks\n"
        	code.text_changed.emit()
        	var show_blocks = func():
        		tab.find_child("FileMenu", true, false).get_popup().id_pressed.emit(2)
        		await wait(10)
        	var blocks = tab.find_child("Blocks", true, false)
        	if blocks == null:
        		fail("the Forge tab has no Blocks")
        		finish()
        		return
        	if blocks.is_visible_in_tree():
        		fail("Blocks shows before it is opened")
        	await show_blocks.call()
        	if not blocks.is_visible_in_tree() or code.is_visible_in_tree():
        		fail("Blocks did not take the place of the editor")
        	if find(page, "Button", "Delete").is_visible_in_tree() or files.item_count != 2 or not files.is_selected(1) or files.get_item_text(1) != "Blocks":
        		fail("a script can be deleted while Blocks is shown")
        	if not file_text("main.ts").contains("// typed before blocks"):
        		fail("what was typed was not written before Blocks was shown")
        	# With no rows the page says what to do: again when it is shown again, and when its last row is taken away.
        	if not says_empty(blocks):
        		fail("Blocks does not say that it has no rows")
        	files.item_selected.emit(0)
        	await wait(5)
        	await show_blocks.call()
        	if not says_empty(blocks):
        		fail("Blocks shown again does not say that it has no rows")
        	for turn in 2:
        		blocks.find_child("AddRow", true, false).pressed.emit()
        		await wait(5)
        		if says_empty(blocks) or rows(blocks).size() != 1:
        			fail("the new row is not in Blocks")
        			break
        		rows(blocks)[0].pressed.emit()
        		await wait(5)
        		if not says_empty(blocks) or rows(blocks).size() != 0:
        			fail("Blocks does not say that its last row is gone")
        	tab.call("AddBlock", "Shop_Flag")
        	await wait(10)
        	if not FileAccess.file_exists(SRC + "/blocks-main.generated.ts"):
        		fail("the script the blocks make is not there")
        	files.item_selected.emit(0)
        	await wait(10)
        	if blocks.is_visible_in_tree() or not code.is_visible_in_tree():
        		fail("choosing the script did not bring the editor back")
        	if not code.text.contains('import "./blocks-main.generated.ts";') or not code.text.contains("// typed before blocks"):
        		fail("the open script does not show what Blocks wrote")
        	# Choosing a script goes back to the editor, and the tab keeps Blocks when it is left and shown again.
        	await show_blocks.call()
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(5)
        	if not blocks.is_visible_in_tree() or code.is_visible_in_tree():
        		fail("Blocks did not stay when the tab was shown again")
        	files.item_selected.emit(0)
        	await wait(5)
        	if blocks.is_visible_in_tree() or not code.is_visible_in_tree():
        		fail("choosing a script did not bring the editor back")
        	finish()

        func finish():
        	print("SCRIPTS done")
        	get_tree().quit()
        """;
}
