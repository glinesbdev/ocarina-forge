using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
public sealed class DialogWorkspaceTests : IDisposable
{
    const string Name = "Test_Talk", Character = "Obj_Tree";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-dialog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static ActionEvent Talk(string name, int next, int answers = 0) => new(name, next, 0, "EventTalk",
    [
        new("ChoiceNumber", answers), new("MessageId", "Talk/Test:Hello"),
    ]);

    /// <summary>A question with two answers that both lead to two plain steps and a goodbye.</summary>
    static Flowchart Chart(string name)
    {
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk", "EventCameraMove"], ["EventQueryTalkChoice2"], []);
        FlowEvent[] events =
        [
            Talk("Ask", 1, answers: 2),
            new SwitchEvent("Pick", 0, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4),
            Talk("No", 4),
            // Two plain steps, which the tab folds into one card. The second answer links to the first.
            new ActionEvent("Cam1", 5, 0, "EventCameraMove", []),
            new ActionEvent("Cam2", 6, 0, "EventCameraMove", []),
            Talk("Bye", -1),
        ];
        return new Flowchart(name, [talker], events, [new("Talk", 0, [])]);
    }

    [Fact]
    public async Task TheDialogTabOpensAConversationAsCards()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(dump, "Event/EventFlow/Test_Talk.bfevfl", SyntheticEventFlow.Write(new EventFile(Name, [Chart(Name)], [])));
        // A character is listed when a flow has its name, and one actor of the map has it.
        Game(dump, "Event/EventFlow/Obj_Tree.bfevfl",
            SyntheticEventFlow.Write(new EventFile(Character, [Chart(Character)], [])));
        Game(dump, Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = Character, ["Hash"] = new BymlU64(0xa1),
                    ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        Game(dump, "Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray())]),
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));

        string probe = Path.Combine(project, "addons", "dialog_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Dialog check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"), Check.Replace("__ACTORS__", MapPaths.ForBanc(Bank).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/dialog_check/plugin.cfg\""));

        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--editor", "--path", project, "--resolution", "1920x1030",
            "--quit-after", "20000" })
            start.ArgumentList.Add(argument);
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
        string[] said = log.Split('\n').Where(line => line.StartsWith("DIALOG ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();
        string report = string.Join('\n', said);

        Assert.True(said.Contains("DIALOG done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("DIALOG FAIL", StringComparison.Ordinal)), report + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);
    }

    static void Game(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    /// <summary>
    /// An editor plugin that opens the Dialog tab, searches for the flow, chooses it, and reads the cards it drew. The
    /// tab must also leave the bottom panel inside the window.
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        var failed = false

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	failed = true
        	print("DIALOG FAIL ", what)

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

        func run():
        	await wait(90)
        	var main = EditorInterface.get_editor_main_screen()
        	var dialog = main.get_node_or_null("Dialog")
        	if dialog == null:
        		fail("the Dialog tab is not in the main screen")
        		finish()
        		return
        	EditorInterface.set_main_screen_editor("Dialog")
        	await wait(20)
        	if not dialog.is_visible_in_tree():
        		fail("the Dialog tab did not show")
        	var search
        	var lists = []
        	for node in walk(dialog):
        		if node is LineEdit and search == null:
        			search = node
        		if node is ItemList:
        			lists.append(node)
        	# The characters of the open map come first, then the conversations.
        	if search == null or lists.size() != 2:
        		fail("the search box or the list was not found")
        		finish()
        		return
        	var list = lists[1]
        	search.text = "Test_Talk"
        	search.text_submitted.emit("Test_Talk")
        	await wait(5)
        	if list.item_count != 1:
        		fail("the search found %d conversations, not 1" % list.item_count)
        		finish()
        		return
        	list.item_selected.emit(0)
        	await wait(10)
        	var titles = []
        	var shown = []
        	for node in walk(dialog):
        		if node is Label:
        			shown.append(node.text)
        	for text in shown:
        		if text in ["Asks", "Says", "Answer 0", "Answer 1", "The conversation ends"]:
        			titles.append(text)
        	print("DIALOG labels: ", titles)
        	for wanted in ["Asks", "Says", "Answer 0", "Answer 1", "The conversation ends"]:
        		if not titles.has(wanted):
        			fail("no card or lane named " + wanted)
        	if not shown.has("Game words"):
        		fail("the game's line is not shown")
        	if not shown.any(func(text): return text.begins_with("Goes on at Cam1")):
        		fail("the second answer does not link to Cam1")
        	await go_to_folded(dialog)
        	await list_characters(dialog, lists[0], list)
        	var bottom
        	for node in walk(EditorInterface.get_base_control()):
        		if node.get_class() == "EditorBottomPanel":
        			bottom = node
        	var window = get_tree().root.size
        	if bottom == null or bottom.get_global_rect().end.y > window.y + 1:
        		fail("the bottom panel is not inside the window with the Dialog tab shown")
        	finish()

        func panel_of(dialog, title, tip_start):
        	for node in walk(dialog):
        		if node is PanelContainer and node.tooltip_text.begins_with(tip_start):
        			for label in walk(node):
        				if label is Label and label.text.begins_with(title):
        					return node
        	return null

        # A double-click on a link selects the step it names and opens the fold that holds it.
        func go_to_folded(dialog):
        	var link = panel_of(dialog, "Goes on at Cam1", "Double-click")
        	var target = panel_of(dialog, "Camera move", "Cam1")
        	var detail
        	var scroll
        	for node in walk(dialog):
        		if node is RichTextLabel:
        			detail = node
        		# Popups hold scroll areas of their own: the card area is the one that holds "Pad".
        		if node is ScrollContainer and node.get_node_or_null("Pad") != null:
        			scroll = node
        	if link == null or target == null or detail == null or scroll == null:
        		fail("the link, the step it names, the detail, or the scroll was not found")
        		return
        	if target.is_visible_in_tree():
        		fail("the step in the fold was shown before the link was used")
        	var click = InputEventMouseButton.new()
        	click.button_index = MOUSE_BUTTON_LEFT
        	click.pressed = true
        	click.double_click = false
        	link.gui_input.emit(click)
        	await wait(5)
        	if target.is_visible_in_tree():
        		fail("one click on a link went to the step")
        	click.double_click = true
        	link.gui_input.emit(click)
        	await wait(5)
        	if not target.is_visible_in_tree():
        		fail("the double-click did not open the fold that holds the step")
        	if not detail.text.contains("[b]Camera move[/b]"):
        		fail("the step was not selected: " + detail.text)
        	var view = scroll.get_global_rect().grow(1)
        	if not view.encloses(target.get_global_rect()):
        		fail("the step is at %s, outside the scroll area %s (scrolled %d, %d of at most %d, %d)" % [target.get_global_rect(), view, scroll.scroll_horizontal, scroll.scroll_vertical, scroll.get_h_scroll_bar().max_value, scroll.get_v_scroll_bar().max_value])

        # With a map's actors open, the tab lists the characters that have a conversation and opens it.
        func list_characters(dialog, actors, found):
        	if actors.item_count != 0:
        		fail("characters were listed with no scene open")
        	EditorInterface.open_scene_from_path("__ACTORS__")
        	await wait(30)
        	EditorInterface.set_main_screen_editor("2D")
        	await wait(10)
        	EditorInterface.set_main_screen_editor("Dialog")
        	# The schedules are read apart from the editor.
        	for i in 200:
        		if actors.item_count > 0:
        			break
        		await wait(5)
        	if actors.item_count != 1 or not actors.get_item_text(0).begins_with("Obj_Tree"):
        		fail("the open map's characters: %d listed" % actors.item_count)
        		return
        	actors.item_selected.emit(0)
        	await wait(10)
        	if found.item_count != 1:
        		fail("the character's conversations: %d listed, not 1" % found.item_count)
        	var titled = false
        	for node in walk(dialog):
        		if node is Label and node.text == "Obj_Tree":
        			titled = true
        	if not titled:
        		fail("the character's conversation was not opened")

        func finish():
        	print("DIALOG done")
        	get_tree().quit(1 if failed else 0)
        """;
}
