using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
public sealed class CutscenesWorkspaceTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-cutscenes-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task TheCutscenesTabMakesACutsceneFromTheMapsViews()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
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
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));

        // A block that plays the cutscene, which a new name in the tab reaches.
        Blocks.Save(project, [new BlockRow(new BlockTrigger("map", ""), new ValueCondition("any", "0"), [], [new BlockAction("cutscene", Name: "My cutscene")])]);

        string probe = Path.Combine(project, "addons", "cutscenes_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Cutscenes check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"),
            Check.Replace("__MOD__", Path.Combine(project, "mod").Replace('\\', '/')).Replace("__MAP__", MapPaths.ForBanc(Bank).Scene));
        string shell = Path.Combine(project, "project.godot");
        const string own = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(own, settings);
        // A project made before the Cutscenes tab has the files after a refresh but not the switch: Ocarina Forge's own
        // plugin has to turn it on.
        File.WriteAllText(shell, settings.Replace(own, "\"res://addons/cutscenes_check/plugin.cfg\""));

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
        string[] said = log.Split('\n').Where(line => line.StartsWith("CUTSCENES ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();

        Assert.True(said.Contains("CUTSCENES done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("CUTSCENES FAIL", StringComparison.Ordinal)), string.Join('\n', said) + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);

        var scene = Assert.Single(Cutscenes.Read(project).Scenes);
        Assert.Empty(Cutscenes.ProblemsOf(scene, [scene]));
        Assert.Equal(("Saria waits", "KokiriForest_Child", 2), (scene.Name, scene.Map, scene.Shots.Count));
        Assert.NotNull(scene.Shots[0].To);
        Assert.NotEqual(scene.Shots[0].From, scene.Shots[0].To);
        Assert.Equal(new CutLine("Saria", "You came!", 0.5, 2), Assert.Single(scene.Shots[0].AllLines));
        Assert.Equal("Saria waits", Assert.Single(Blocks.Read(project).Rows).Then[0].Name);
        // What the tab wrote is what Longshot reads.
        if (Environment.GetEnvironmentVariable("LONGSHOT_BUILDER") is { Length: > 0 } builder)
        {
            var check = ScriptCheck.Run(builder, project, "local/test");
            Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        }
    }

    /// <summary>An editor plugin that opens a map, makes a cutscene of two shots and a line from its views, and plays the preview.</summary>
    const string Check = """
        @tool
        extends EditorPlugin

        const MOD = "__MOD__"

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("CUTSCENES FAIL ", what)

        func expect(ok, what):
        	if not ok:
        		fail(what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func named(root, name):
        	return root.find_child(name, true, false)

        func press(root, name):
        	var button = named(root, name)
        	if button == null or button.disabled:
        		fail("no button to press: " + name)
        		return
        	button.pressed.emit()
        	await wait(3)

        func type(box, text):
        	box.text = text
        	box.text_submitted.emit(text)
        	await wait(3)

        func words(root):
        	var found = []
        	for label in root.find_children("*", "Label", true, false):
        		if label.is_visible_in_tree():
        			found.append(label.text)
        	return " | ".join(found)

        func run():
        	await wait(120)
        	EditorInterface.open_scene_from_path("__MAP__")
        	await wait(30)
        	EditorInterface.set_main_screen_editor("Cutscenes")
        	await wait(20)
        	var tab = named(EditorInterface.get_editor_main_screen(), "Cutscenes")
        	if tab == null or not tab.is_visible_in_tree():
        		fail("the Cutscenes tab did not show")
        		print("CUTSCENES done")
        		get_tree().quit()
        		return
        	expect(named(tab, "AddShot").disabled, "a shot can be added to no cutscene")
        	await press(tab, "NewCutscene")
        	expect(words(tab).contains("Take where the camera starts"), "a shot without a view is not said to be incomplete")
        	var camera = EditorInterface.get_editor_viewport_3d(0).get_camera_3d()
        	await press(tab, "UseStart")
        	expect(named(tab, "Map").text == "KokiriForest_Child", "the map was not taken: " + named(tab, "Map").text)
        	var preview = named(tab, "PreviewCamera")
        	expect(preview.global_position.distance_to(camera.global_position) < 0.01, "the preview is not where the 3D view was")
        	expect(preview.global_basis.z.distance_to(camera.global_basis.z) < 0.01, "the preview does not look where the 3D view did")
        	expect(named(tab, "PreviewView").world_3d == EditorInterface.get_edited_scene_root().get_world_3d(), "the preview does not show the map")
        	camera.global_position += Vector3(3, 1, 0)
        	var moved = camera.global_position
        	await press(tab, "UseEnd")
        	expect(preview.global_position.distance_to(moved) < 0.05, "the preview does not show the shot's end")
        	await press(tab, "AddLine")
        	await type(named(tab, "Who"), "Saria")
        	await type(named(tab, "Says"), "You came!")
        	named(tab, "LineStart").value = 0.5
        	named(tab, "LineSeconds").value = 2
        	await wait(3)
        	named(tab, "Time").value = 1.0
        	await wait(3)
        	expect(named(tab, "LineBox").visible and named(tab, "Said").text == "You came!" and named(tab, "Speaker").text == "Saria", "the line does not show at its time")
        	named(tab, "Time").value = 0.1
        	await wait(3)
        	expect(not named(tab, "LineBox").visible, "the line shows before its time")
        	await type(named(tab, "Scene").find_child("CardName", true, false), "Saria waits")
        	await press(tab, "AddShot")
        	await press(named(tab, "Shot2"), "UseStart")
        	await press(named(tab, "Shot2"), "CopyShot")
        	expect(named(tab, "Shot3") != null, "the shot was not duplicated")
        	await press(tab, "Undo")
        	expect(named(tab, "Shot3") == null and named(tab, "Shot2") != null, "undo did not take the copy away")
        	await press(tab, "Redo")
        	await press(tab, "Undo")
        	# (a cutscene of another map is not given this one's views)
        	await type(named(tab, "Map"), "Other_Map")
        	await press(named(tab, "Shot2"), "UseStart")
        	expect(words(tab).contains("KokiriForest_Child is open"), "a view of another map was taken: " + words(tab))
        	await press(tab, "Undo")
        	named(tab, "Time").value = 0
        	await press(tab, "PlayPreview")
        	await wait(10)
        	expect(named(tab, "Time").value > 0, "the preview does not play")
        	await press(tab, "PlayPreview")
        	print("CUTSCENES done")
        	get_tree().quit()
        """;
}
