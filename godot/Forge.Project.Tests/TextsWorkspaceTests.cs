using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
public sealed class TextsWorkspaceTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-texts-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task TheGameTextsPageRenamesAnAreaInEveryLanguageAndOneLanguageAndPutsItBack()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(dump, Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        Game(dump, "Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            // Hyrule Field's "Field" in the game's key-word colour, as "Ganondorf's Castle" is in a quest's step.
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("HyruleField", [.. "Hyrule "u8,
                    .. SyntheticMsbt.Tag(0, 3, [0, 0]), .. "Field"u8, .. SyntheticMsbt.Tag(0, 3, [0xff, 0xff])]),
                ("KokiriForest", "Kokiri Forest"u8.ToArray())]),
            ["LayoutMsg/GameOver_00.msbt"] = SyntheticMsbt.Write([("Retry", "Continue"u8.ToArray())]),
        }));
        Game(dump, "Mals/EUde.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("KokiriForest", "Kokiri-Wald"u8.ToArray())]),
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));

        string probe = Path.Combine(project, "addons", "texts_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Texts check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"),
            Check.Replace("__FILE__", TextEdits.File(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        string settings = File.ReadAllText(shell);
        File.WriteAllText(shell, settings.Replace("\"res://addons/ocarina_forge/plugin.cfg\"",
            "\"res://addons/ocarina_forge/plugin.cfg\", \"res://addons/texts_check/plugin.cfg\""));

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
        string[] said = log.Split('\n').Where(line => line.StartsWith("TEXTS ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();

        Assert.True(said.Contains("TEXTS done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("TEXTS FAIL", StringComparison.Ordinal)), string.Join('\n', said) + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);
        Assert.False(File.Exists(TextEdits.File(project)), "Use the game's text again left the file");
    }

    static void Game(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    /// <summary>
    /// An editor plugin that opens the Dialog tab's Game texts page, renames Kokiri Forest for every language and gives German its own
    /// name, lists the changed texts, then puts the game's text back.
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const FILE = "__FILE__"

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("TEXTS FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func named(root, name):
        	return root.find_child(name, true, false)

        func file_text():
        	return FileAccess.get_file_as_string(FILE) if FileAccess.file_exists(FILE) else ""

        func find_key(list, key):
        	for i in list.item_count:
        		if str(list.get_item_metadata(i)) == key:
        			return i
        	return -1

        func run():
        	await wait(120)
        	var main = EditorInterface.get_editor_main_screen()
        	var dialog = main.get_node_or_null("Dialog")
        	var tab = main.get_node_or_null("TextsWorkspace")
        	if tab == null or dialog == null:
        		fail("the Dialog tab's pages are not in the main screen")
        		finish()
        		return
        	EditorInterface.set_main_screen_editor("Dialog")
        	await wait(20)
        	if not dialog.is_visible_in_tree() or tab.is_visible_in_tree():
        		fail("the Dialog tab did not open on its conversations")
        	named(dialog, "GameTexts").pressed.emit()
        	await wait(10)
        	if not tab.is_visible_in_tree() or dialog.is_visible_in_tree():
        		fail("Game texts did not show the texts page in the Dialog page's place")
        	var restart = named(tab, "RestartNote")
        	if restart == null or not restart.is_visible_in_tree() or not restart.text.contains("started again"):
        		fail("the page does not say that changed texts need the game started again")
        	var list = named(tab, "Texts")
        	if list.item_count != 2:
        		fail("the area names are not listed: %d items" % list.item_count)
        	var at = find_key(list, "LocationMsg/Location:KokiriForest")
        	if at < 0 or not list.get_item_text(at).begins_with("KokiriForest: Kokiri Forest"):
        		fail("Kokiri Forest is not listed with its name")
        		finish()
        		return
        	list.select(at)
        	list.item_selected.emit(at)
        	await wait(5)
        	var every = named(tab, "Every")
        	every.text = "Forge Test Woods"
        	every.text_changed.emit()
        	# German is the first language of this dump (EUde before USen).
        	var one_language = named(tab, "OneLanguage")
        	one_language.select(0)
        	one_language.item_selected.emit(0)
        	await wait(3)
        	var one = named(tab, "One")
        	one.text = "Forge-Testwald"
        	one.text_changed.emit()
        	await get_tree().create_timer(1.4).timeout
        	var written = file_text()
        	if not written.contains("Forge Test Woods") or not written.contains("\"de_DE\": \"Forge-Testwald\""):
        		fail("the texts were not written: " + written)
        	if find_key(list, "LocationMsg/Location:KokiriForest") < 0 or not list.get_item_text(find_key(list, "LocationMsg/Location:KokiriForest")).contains("Forge Test Woods"):
        		fail("the list does not show the new name")
        	# The changed view lists only it.
        	var view = named(tab, "View")
        	view.select(3)
        	view.item_selected.emit(3)
        	await wait(5)
        	if list.item_count != 1:
        		fail("the changed view lists %d texts" % list.item_count)
        	# The screens' texts are listed by screen.
        	view.select(1)
        	view.item_selected.emit(1)
        	await wait(5)
        	if find_key(list, "LayoutMsg/GameOver_00:Retry") < 0:
        		fail("the Game Over screen's text is not listed")
        	# Back to the area: the game's text again takes it out.
        	view.select(0)
        	view.item_selected.emit(0)
        	await wait(5)
        	at = find_key(list, "LocationMsg/Location:KokiriForest")
        	list.select(at)
        	list.item_selected.emit(at)
        	await wait(5)
        	if every.text != "Forge Test Woods":
        		fail("the open text does not show what was written: " + every.text)
        	named(tab, "Restore").pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(FILE):
        		fail("the texts file is still there: " + file_text())
        	if every.text != "":
        		fail("the box still holds the text")
        	# A coloured game text: drawn in colour, copied with its colour by name, and a selection coloured.
        	at = find_key(list, "LocationMsg/Location:HyruleField")
        	list.select(at)
        	list.item_selected.emit(at)
        	await wait(5)
        	if not named(tab, "GameText").text.contains("[color="):
        		fail("the game's colour is not drawn: " + named(tab, "GameText").text)
        	named(tab, "FromGame").pressed.emit()
        	await wait(3)
        	if every.text != "Hyrule {color:highlight}Field{/color}":
        		fail("the game's text was not copied with its colour: " + every.text)
        	every.text = "Big Field"
        	every.text_changed.emit()
        	every.grab_focus()
        	every.select(0, 0, 0, 3)
        	named(tab, "Highlight").pressed.emit()
        	await wait(3)
        	if every.text != "{color:highlight}Big{/color} Field":
        		fail("the selection was not coloured: " + every.text)
        	if not named(tab, "Preview").text.contains("[color="):
        		fail("the preview does not draw the colour")
        	await get_tree().create_timer(1.4).timeout
        	if not file_text().contains("{color:highlight}Big{/color} Field"):
        		fail("the coloured text was not written: " + file_text())
        	named(tab, "Restore").pressed.emit()
        	await wait(5)
        	# Leaving the tab and coming back keeps the page; Conversations goes back.
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	EditorInterface.set_main_screen_editor("Dialog")
        	await wait(10)
        	if not tab.is_visible_in_tree():
        		fail("coming back to Dialog did not keep the texts page")
        	named(tab, "Conversations").pressed.emit()
        	await wait(10)
        	if tab.is_visible_in_tree() or not dialog.is_visible_in_tree():
        		fail("Conversations did not go back to the Dialog page")
        	finish()

        func finish():
        	print("TEXTS done")
        	get_tree().quit()
        """;
}
