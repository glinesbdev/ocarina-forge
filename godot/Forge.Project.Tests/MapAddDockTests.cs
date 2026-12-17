using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Opens a whole editor, so it waits its turn with the other headless editor tests.
[Collection("Headless editor")]
public sealed class MapAddDockTests : IDisposable
{
    const string Held = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string First = "Banc/Graveyard/Graveyard_Child_Static.bcett.byml";
    const string Second = "Banc/Market/Market_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-addmaps-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task TheDockAddsMapsToAnOpenProjectAndCancelPutsItBack()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        foreach (string bank in new[] { Held, First, Second })
        {
            string path = Path.Combine(dump, "romfs", bank);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Actors"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f },
                    },
                },
            }));
        }
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Held]));
        Assert.False(File.Exists(ProjectPaths.Disk(project, MapPaths.ForBanc(First).Scene)));

        string probe = Path.Combine(project, "addons", "add_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Add check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"), Check
            .Replace("__FIRST__", First).Replace("__SECOND__", Second)
            .Replace("__FIRST_SCENE__", MapPaths.ForBanc(First).Scene)
            .Replace("__SECOND_SCENE__", MapPaths.ForBanc(Second).Scene)
            .Replace("__HELD_SCENE__", MapPaths.ForBanc(Held).Scene));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/add_check/plugin.cfg\""));

        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--editor", "--path", project, "--resolution", "1920x1030",
            "--quit-after", "40000" })
            start.ArgumentList.Add(argument);
        foreach (string name in new[] { "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_DATA_HOME",
            "XDG_CACHE_HOME" })
            start.Environment[name] = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        using var process = Process.Start(start)!;
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
        }
        string log = string.Concat(await output);
        string[] said = log.Split('\n').Where(line => line.StartsWith("ADDMAPS ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();

        Assert.True(said.Contains("ADDMAPS done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("ADDMAPS FAIL", StringComparison.Ordinal)), string.Join('\n', said) + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);

        // The second try, after the cancelled one, is what is left on disk.
        var request = ManifestStore.LoadRequest(project);
        Assert.Contains(First, request.SelectedBancs);
        Assert.DoesNotContain(Second, request.SelectedBancs);
        Assert.True(File.Exists(ProjectPaths.Disk(project, MapPaths.ForBanc(First).Scene)));
        Assert.False(File.Exists(ProjectPaths.Disk(project, MapPaths.ForBanc(Second).Scene)));
        Assert.True(ManifestStore.Load(project)!.Files.ContainsKey(MapPaths.ForBanc(First).Scene));
        Assert.False(Directory.Exists(Path.Combine(project, ".ocarina", "run")));
    }

    /// <summary>
    /// An editor plugin that uses the dock as a person would: Find, choose two maps, Add, Cancel once the first is
    /// written (the project must be as it was), then choose one map and Add (it must be in the project and open).
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const FIRST = "__FIRST__"
        const SECOND = "__SECOND__"
        const FIRST_SCENE = "__FIRST_SCENE__"
        const SECOND_SCENE = "__SECOND_SCENE__"
        const HELD_SCENE = "__HELD_SCENE__"

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("ADDMAPS FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func find(root, name):
        	var pending = [root]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		if next.name == name:
        			return next
        		pending.append_array(next.get_children(true))
        	return null

        func until(test, frames):
        	for i in frames:
        		if test.call():
        			return true
        		await get_tree().process_frame
        	return false

        func select(list, bank, extend):
        	for i in list.item_count:
        		if list.get_item_metadata(i) == bank:
        			list.select(i, not extend)
        			list.multi_selected.emit(i, true)
        			return true
        	return false

        func run():
        	await wait(120)
        	var base = EditorInterface.get_base_control()
        	var dock = find(base, "AddMaps")
        	if dock == null:
        		fail("the dock has no Add maps")
        		finish()
        		return
        	var list = dock.get_node("Available")
        	var add = dock.get_node("Row/Add") if dock.has_node("Row/Add") else find(dock, "Add")
        	var cancel = find(dock, "Cancel")
        	var status = dock.get_node("Status")
        	var progress = dock.get_node("Progress")
        	if list.visible:
        		fail("the list shows before the maps were looked for")
        	dock.get_node("Find").pressed.emit()
        	await wait(2)
        	if not list.visible or list.item_count != 3:
        		fail("the list holds %d maps, not the three the project lacks (the dump's own, and two more)" % list.item_count)
        	for i in list.item_count:
        		if list.get_item_metadata(i) == "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml":
        			fail("a map the project holds is offered")
        	if not add.disabled:
        		fail("Add maps works with nothing chosen")
        	# First: two maps, and Cancel once the first is written.
        	select(list, FIRST, false)
        	select(list, SECOND, true)
        	await wait(2)
        	if add.disabled:
        		fail("Add maps is off with two maps chosen: " + dock.get_node("Notice").text)
        	add.pressed.emit()
        	if not dock.Busy:
        		fail("the dock is not busy after Add maps: " + status.text)
        	if not await until(func(): return progress.value >= 50.0 or not dock.Busy, 3000):
        		fail("the import never reached the second map")
        	if not dock.Busy:
        		fail("the import ended before it could be cancelled: " + status.text)
        	if not FileAccess.file_exists(FIRST_SCENE):
        		fail("the first map was not written before the second began")
        	cancel.pressed.emit()
        	if not await until(func(): return not dock.Busy, 3000):
        		fail("Cancel did not end the import")
        	if FileAccess.file_exists(FIRST_SCENE) or FileAccess.file_exists(SECOND_SCENE):
        		fail("Cancel left a map behind")
        	if not status.text.contains("as it was"):
        		fail("Cancel did not say the project is as it was: " + status.text)
        	var request = FileAccess.get_file_as_string("res://.ocarina/project.json")
        	if request.contains("Graveyard") or request.contains("Market"):
        		fail("Cancel left the maps in the project's request")
        	if list.item_count != 3:
        		fail("the maps are not offered again after Cancel")
        	# Then one map, to the end.
        	select(list, FIRST, false)
        	await wait(2)
        	add.pressed.emit()
        	if not await until(func(): return not dock.Busy, 6000):
        		fail("adding a map did not end: " + status.text)
        	if not FileAccess.file_exists(FIRST_SCENE):
        		fail("the map was not written: " + status.text)
        	if not FileAccess.get_file_as_string("res://.ocarina/project.json").contains("Graveyard"):
        		fail("the map is not in the project's request")
        	if list.item_count != 2:
        		fail("the added map is still offered: %d" % list.item_count)
        	if not status.text.begins_with("Added 1 map"):
        		fail("the dock did not say what it added: " + status.text)
        	if not await until(func(): return EditorInterface.get_open_scenes().has(FIRST_SCENE), 1500):
        		fail("the first added map was not opened")
        	print("ADDMAPS status ", status.text)
        	await double_click_opens_with_the_dock(base)
        	finish()

        # A double-click on a map in the FileSystem dock goes to Open map, which says so in its status; the editor's own
        # opening would leave that status as it was.
        func double_click_opens_with_the_dock(base):
        	var open_status = find(find(base, "OpenMap"), "Status")
        	var before = open_status.text
        	# The dock makes the rows of a folder's files as it is opened.
        	EditorInterface.get_file_system_dock().navigate_to_path(HELD_SCENE)
        	await wait(5)
        	var tree = null
        	var item = null
        	var pending = [EditorInterface.get_file_system_dock()]
        	while item == null and not pending.is_empty():
        		var next = pending.pop_front()
        		if next is Tree and next.is_visible_in_tree():
        			tree = next
        			item = find_item(tree.get_root(), HELD_SCENE)
        		pending.append_array(next.get_children(true))
        	if item == null:
        		fail("the FileSystem dock does not list " + HELD_SCENE)
        		return
        	var parent = item.get_parent()
        	while parent != null:
        		parent.collapsed = false
        		parent = parent.get_parent()
        	tree.scroll_to_item(item)
        	item.select(0)
        	await wait(5)
        	var rect = tree.get_item_area_rect(item, 0)
        	var at = tree.get_global_transform_with_canvas() * (rect.position + rect.size / 2)
        	# A modal dialog takes all input; the editor of this test shows one ("Restart the editor?").
        	var stack = [get_tree().root]
        	while not stack.is_empty():
        		var next = stack.pop_back()
        		if next is Window and next != get_tree().root and next.visible and next.exclusive:
        			next.hide()
        		stack.append_array(next.get_children(true))
        	await wait(2)
        	for twice in [false, true]:
        		var down = InputEventMouseButton.new()
        		down.button_index = MOUSE_BUTTON_LEFT
        		down.pressed = true
        		down.double_click = twice
        		down.position = at
        		down.global_position = at
        		Input.parse_input_event(down)
        		var up = down.duplicate()
        		up.pressed = false
        		up.double_click = false
        		Input.parse_input_event(up)
        		await wait(3)
        	if not await until(func(): return EditorInterface.get_open_scenes().has(HELD_SCENE), 1500):
        		fail("a double-click on a map in the FileSystem dock did not open it")
        	elif open_status.text == before or not open_status.text.begins_with("Opened Kokiri Forest"):
        		fail("the map was opened by the editor, not Open map: " + open_status.text)
        	print("ADDMAPS double-click ", open_status.text)

        func find_item(item, path):
        	while item != null:
        		if str(item.get_metadata(0)) == path:
        			return item
        		var found = find_item(item.get_first_child(), path)
        		if found != null:
        			return found
        		item = item.get_next()
        	return null

        func finish():
        	print("ADDMAPS done")
        	get_tree().quit()
        """;
}
