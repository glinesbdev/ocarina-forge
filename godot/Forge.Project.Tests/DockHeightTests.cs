using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Collection("Headless editor")]
public sealed class DockHeightTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-docks-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task HeadlessEditorKeepsTheBottomPanelOnScreen()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string project = Path.Combine(_root, "project");
        // A map project has every dock.
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]]));

        string probe = Path.Combine(project, "addons", "dock_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Dock check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"), Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/dock_check/plugin.cfg\""));

        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--editor", "--path", project, "--resolution", "1920x1030",
            "--quit-after", "20000" })
            start.ArgumentList.Add(argument);
        // The editor's settings and saved layout are its own, not those of whoever runs the tests.
        foreach (string name in new[] { "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_DATA_HOME",
            "XDG_CACHE_HOME" })
            start.Environment[name] = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        using var process = Process.Start(start)!;
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
        }
        string log = string.Concat(await output);
        string[] said = log.Split('\n').Where(line => line.StartsWith("DOCKS ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();
        string report = string.Join('\n', said);

        Assert.True(said.Contains("DOCKS done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("DOCKS FAIL", StringComparison.Ordinal)), report);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);
    }

    /// <summary>
    /// An editor plugin that measures Forge's docks. As the editor opens, no dock may ask for much height and the
    /// bottom panel must be in the window, whichever tab is then shown. A long message must not change that, and in a
    /// short window every control of a dock must still scroll into it.
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const DOCKS = ["OcarinaForge", "Forge Assets", "Forge Prefabs", "Flags", "Talk"]
        # Well under what the editor's side column has on a 1920x1080 screen.
        const MOST = 500

        var failed = false
        var column: TabContainer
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
        	for i in column.get_tab_count():
        		if column.get_tab_title(i) == title:
        			return i
        	return -1

        func check_bottom(when):
        	var window = get_tree().root.size
        	var rect = bottom.get_global_rect()
        	if rect.size.y <= 0 or rect.end.y > window.y + 1:
        		fail("%s: the bottom panel is at %d to %d in a window %d tall" % [when, rect.position.y, rect.end.y, window.y])

        func check_heights(when, titles):
        	for title in titles:
        		var height = column.get_tab_control(tab_of(title)).get_combined_minimum_size().y
        		print("DOCKS %s: %s asks for %d" % [when, title, height])
        		if height > MOST:
        			fail("%s: %s asks for a height of %d, more than %d" % [when, title, height, MOST])

        func run():
        	await wait(90)
        	await resize(Vector2i(1920, 1030))
        	for node in walk(EditorInterface.get_base_control(), true):
        		if node.get_class() == "EditorBottomPanel":
        			bottom = node
        		if node is TabContainer and range(node.get_tab_count()).any(
        				func(i): return node.get_tab_title(i) == DOCKS[0]):
        			column = node
        	if column == null or bottom == null or DOCKS.any(func(title): return tab_of(title) < 0):
        		fail("the docks or the bottom panel were not found")
        		finish()
        		return

        	# Before any tab is shown: the editor counts hidden tabs, and has not laid them out.
        	check_heights("as opened", DOCKS)
        	check_bottom("as opened")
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
        		column.current_tab = tab_of(title)
        		await wait(10)
        		check_bottom("short window, showing " + title)
        		await check_reach(title, column.get_current_tab_control())

        	# A report on many actors. Talk keeps its message, which is short, in view below its scroll.
        	var long = "A line of a long report.\n".repeat(60)
        	var reporting = DOCKS.filter(func(title): return title != "Talk")
        	for title in reporting:
        		for node in walk(column.get_tab_control(tab_of(title)), false):
        			if node is Label and node.autowrap_mode != TextServer.AUTOWRAP_OFF:
        				node.text = long
        	await resize(Vector2i(1920, 1030))
        	if not clipped.call().is_empty():
        		fail("the tabs' names did not come back: %s" % [clipped.call()])
        	check_heights("with long messages", reporting)
        	check_bottom("with long messages")
        	finish()

        func check_reach(title, dock):
        	# A dock's own tabs hide some of its controls.
        	var pages = [[null, 0]]
        	for node in walk(dock, false):
        		if node is TabContainer:
        			for i in node.get_tab_count():
        				pages.append([node, i])
        	var reached = 0
        	for page in pages:
        		if page[0] != null:
        			page[0].current_tab = page[1]
        			await wait(5)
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
