using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class DockHeightTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-docks-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [GodotFact]
    public async Task HeadlessEditorKeepsTheBottomPanelOnScreen()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string project = Path.Combine(_root, "project");
        // A map project has every dock.
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));

        // A map of the author's own, whose name is on a button.
        var request = ManifestStore.LoadRequest(project);
        request.NewMaps.Add(new NewMapEntry { Name = "Zz01_ForgeTownTest_Child", Label = "Forge Town Test", From = "Market_Child" });
        ManifestStore.SaveRequest(project, request);

        GodotRun.AddPlugin(project, "dock_check", Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/dock_check/plugin.cfg\""));

        await GodotRun.Checks(project, "DOCKS");
    }

    /// <summary>
    /// An editor plugin that measures Forge's docks. As the editor opens, no dock may ask for much height and the
    /// bottom panel must be in the window, whichever tab is then shown. A long message must not change that, and in a
    /// short window every control of a dock must still scroll into it.
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const DOCKS = ["Game Library", "OcarinaForge", "Flags"]
        # Well under what the editor's side column has on a 1920x1080 screen.
        const MOST = 500

        var failed = false
        # The column of each dock: the library's is FileSystem's, the others' the Inspector's.
        var columns = {}
        var bottom: Control

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	failed = true
        	print("DOCKS FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func resize(size):
        	DisplayServer.window_set_size(size)
        	get_tree().root.size = size
        	await wait(60)

        func walk(node, internal):
        	var found = []
        	var pending = [node]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		found.append(next)
        		pending.append_array(next.get_children(internal))
        	return found

        func tab_of(title):
        	for i in columns[title].get_tab_count():
        		if columns[title].get_tab_title(i) == title:
        			return i
        	return -1

        func dock_of(title):
        	return columns[title].get_tab_control(tab_of(title))

        func check_bottom(when):
        	var window = get_tree().root.size
        	var rect = bottom.get_global_rect()
        	if rect.size.y <= 0 or rect.end.y > window.y + 1:
        		fail("%s: the bottom panel is at %d to %d in a window %d tall" % [when, rect.position.y, rect.end.y, window.y])

        # A dock's section that is too wide pushes the docks on the right out of a short window.
        func check_width(when):
        	var main = EditorInterface.get_base_control().find_child("DockHSplitMain", true, false)
        	if main.get_combined_minimum_size().x > get_tree().root.size.x:
        		fail("%s: the docks ask for a width of %d, in a window %d wide" % [when, main.get_combined_minimum_size().x,
        			get_tree().root.size.x])

        func check_heights(when, titles):
        	for title in titles:
        		var height = dock_of(title).get_combined_minimum_size().y
        		print("DOCKS %s: %s asks for %d" % [when, title, height])
        		if height > MOST:
        			fail("%s: %s asks for a height of %d, more than %d" % [when, title, height, MOST])

        func run():
        	await wait(90)
        	await resize(Vector2i(1920, 1030))
        	for node in walk(EditorInterface.get_base_control(), true):
        		if node.get_class() == "EditorBottomPanel":
        			bottom = node
        		if node is TabContainer:
        			for i in node.get_tab_count():
        				if node.get_tab_title(i) in DOCKS:
        					columns[node.get_tab_title(i)] = node
        	if bottom == null or columns.size() != DOCKS.size():
        		fail("the docks or the bottom panel were not found")
        		finish()
        		return

        	# Before any tab is shown: the editor counts hidden tabs, and has not laid them out.
        	check_heights("as opened", DOCKS)
        	check_bottom("as opened")
        	for title in DOCKS:
        		var column = columns[title]
        		for i in column.get_tab_count():
        			column.current_tab = i
        			await wait(10)
        			check_bottom("showing " + column.get_tab_title(i))

        	var tabs = EditorInterface.get_base_control().find_child("EditorMainScreenButtons", true, false)
        	var clipped = func(): return tabs.get_children().filter(func(tab): return tab.clip_text).map(func(tab): return tab.text)
        	if not clipped.call().is_empty():
        		fail("a wide window does not name the tabs: %s" % [clipped.call()])
        	await resize(Vector2i(1280, 720))
        	# The editor's top row fits: Forge's tabs show their pictures there, and are still found by name.
        	if tabs.get_parent().get_combined_minimum_size().x > 1280 or clipped.call() != ["Dialog", "Scripts", "Character", "Cutscenes"]:
        		fail("the top row is %d wide, with %s as pictures" % [tabs.get_parent().get_combined_minimum_size().x, clipped.call()])
        	for title in DOCKS:
        		columns[title].current_tab = tab_of(title)
        		await wait(10)
        		check_bottom("short window, showing " + title)
        		check_width("showing " + title)
        		await check_reach(title, dock_of(title))

        	# A report on many actors.
        	var long = "A line of a long report.\n".repeat(60)
        	for title in DOCKS:
        		for node in walk(dock_of(title), false):
        			if node is Label and node.autowrap_mode != TextServer.AUTOWRAP_OFF:
        				node.text = long
        	await resize(Vector2i(1920, 1030))
        	if not clipped.call().is_empty():
        		fail("the tabs' names did not come back: %s" % [clipped.call()])
        	check_heights("with long messages", DOCKS)
        	check_bottom("with long messages")
        	finish()

        func check_reach(title, dock):
        	# A dock's own tabs hide some of its controls, and so do its folds.
        	var pages = [[null, 0]]
        	for node in walk(dock, false):
        		if node is FoldableContainer:
        			node.folded = false
        		if node is TabContainer:
        			for i in node.get_tab_count():
        				pages.append([node, i])
        	var reached = 0
        	for page in pages:
        		if page[0] != null:
        			page[0].current_tab = page[1]
        			await wait(5)
        			check_width("%s, showing %s" % [title, page[0].get_tab_title(page[1])])
        		for node in walk(dock, false):
        			var used = node is BaseButton or node is LineEdit or node is TextEdit or node is ItemList \
        				or node is Tree or node is SpinBox
        			if not used or not node.is_visible_in_tree():
        				continue
        			var above = node.get_parent()
        			while above != dock.get_parent():
        				if above is ScrollContainer:
        					above.ensure_control_visible(node)
        					await wait(2)
        				above = above.get_parent()
        			var view = dock.get_global_rect().intersection(Rect2(Vector2.ZERO, get_tree().root.size)).grow(1)
        			if view.encloses(node.get_global_rect()):
        				reached += 1
        			else:
        				fail("%s: %s '%s' cannot be reached: it is at %s, the dock shows %s" % [title, node.get_class(),
        					str(node.get("text")).left(40), node.get_global_rect(), view])
        	print("DOCKS %s: %d controls reached" % [title, reached])
        	if reached == 0:
        		fail(title + " has no control to reach")

        func finish():
        	print("DOCKS done")
        	get_tree().quit(1 if failed else 0)
        """;
}
