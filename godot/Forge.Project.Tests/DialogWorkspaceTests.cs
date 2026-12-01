using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class DialogWorkspaceTests : IDisposable
{
    const string Name = "Test_Talk";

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

    /// <summary>A question with two answers that both lead to a goodbye.</summary>
    static Flowchart Chart()
    {
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk"], ["EventQueryTalkChoice2"], []);
        FlowEvent[] events =
        [
            Talk("Ask", 1, answers: 2),
            new SwitchEvent("Pick", 0, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4),
            Talk("No", 4),
            Talk("Bye", -1),
        ];
        return new Flowchart(Name, [talker], events, [new("Talk", 0, [])]);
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
        Game(dump, "Event/EventFlow/Test_Talk.bfevfl", SyntheticEventFlow.Write(new EventFile(Name, [Chart()], [])));
        Game(dump, "Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray())]),
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]]));

        string probe = Path.Combine(project, "addons", "dialog_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Dialog check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"), Check);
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
        	var list
        	for node in walk(dialog):
        		if node is LineEdit and search == null:
        			search = node
        		if node is ItemList and list == null:
        			list = node
        	if search == null or list == null:
        		fail("the search box or the list was not found")
        		finish()
        		return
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
        	if not shown.any(func(text): return text.begins_with("Goes on at Bye")):
        		fail("the second answer does not link to Bye")
        	var bottom
        	for node in walk(EditorInterface.get_base_control()):
        		if node.get_class() == "EditorBottomPanel":
        			bottom = node
        	var window = get_tree().root.size
        	if bottom == null or bottom.get_global_rect().end.y > window.y + 1:
        		fail("the bottom panel is not inside the window with the Dialog tab shown")
        	finish()

        func finish():
        	print("DIALOG done")
        	get_tree().quit(1 if failed else 0)
        """;
}
