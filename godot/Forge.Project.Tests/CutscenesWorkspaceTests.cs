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

    /// <summary>Opens the project in an editor, whose check plugin prints what went wrong, and that it is done.</summary>
    async Task Passes(string godot, string project)
    {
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
    }

    /// <summary>Godot, or null when it is not there and need not be.</summary>
    static string? Godot()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (!string.IsNullOrEmpty(godot) && File.Exists(godot)) return godot;
        if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
        return null;
    }

    static void AddCheck(string project, string script)
    {
        string probe = Path.Combine(project, "addons", "cutscenes_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Cutscenes check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"), script);
    }

    [Fact]
    public async Task AChangedCameraOfTheGamesOwnCutsceneIsKeptWithTheMod()
    {
        if (Godot() is not { } godot) return;
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        GameCutscenesTests.Game(dump);
        string bank = Path.Combine(dump, "romfs", Bank);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>() }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot, "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));
        string kept = Path.Combine(project, "mod", GameCutscenes.Folder, GameCutscenesTests.Name + ".json");
        AddCheck(project, Helpers + GameCheck.Replace("__KEPT__", kept.Replace('\\', '/')).Replace("__NAME__", GameCutscenesTests.Name));
        string shell = Path.Combine(project, "project.godot");
        const string own = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(own, own + ", \"res://addons/cutscenes_check/plugin.cfg\""));
        await Passes(godot, project);

        // The game's own keys are nowhere in what the mod keeps: two keys of one shot are.
        var changes = GameCutscenes.ReadChanges(project, GameCutscenesTests.Name);
        Assert.All(changes, change => Assert.Equal(("C01-0", 0), (change.Key.Shot, change.Value.Gone.Count)));
        Assert.All(changes, change => Assert.All(change.Value.Set, knot => Assert.Equal(45, knot.Frame, 2)));
        var x = changes[("C01-0", CameraChannel.X)].Set.Single();
        Assert.Equal(12 - 100, x.Value, 2);
        var game = DumpFolder.Open(dump);
        var warnings = new List<string>();
        var (_, patch) = Assert.Single(GameCutscenes.Collect(game, project, [], warnings));
        Assert.Empty(warnings);
        var shot = CameraFile.Read(LsPatch.Apply(game.Read(GameCutscenes.CameraPath(GameCutscenesTests.Name)), patch))[0];
        Assert.Equal(12 - 100, shot.At(CameraChannel.X, 45), 2);
        Assert.Equal(3, shot.At(CameraChannel.X, 30), 2);
        Assert.Equal("*", File.ReadAllText(Path.Combine(project, "game_cutscenes", ".gitignore")).Trim());
    }

    [Fact]
    public async Task TheCutscenesTabMakesACutsceneInGodotsAnimationPanel()
    {
        if (Godot() is not { } godot) return;
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // Link's model, which no map places: the tab reads it when he is added.
        string models = Path.Combine(dump, "romfs", "Model");
        File.Copy(Path.Combine(models, "Obj_Tree.Obj_Tree.bfres"), Path.Combine(models, "Player_Child.Player_Child.bfres"));
        // An event of the game's with a sound and music, which are offered by name.
        const string scene = "Dm_Kokiri_0063";
        string flow = Path.Combine(dump, "romfs", "Event", "EventFlow", scene + ".bfevfl");
        Directory.CreateDirectory(Path.GetDirectoryName(flow)!);
        File.WriteAllBytes(flow, SyntheticEventFlow.Write(new EventFile(scene,
        [
            new Flowchart(scene, [new FlowActor("SoundSystemActor", "", "", ["EventSoundStartSound", "EventTriggerStartBgmSimple"], [], [])],
                [
                    new ActionEvent("Step", -1, 0, "EventSoundStartSound", [new("SLinkKey", "Sword_Get")]),
                    new ActionEvent("Step", -1, 0, "EventTriggerStartBgmSimple", [new("BGMName", "BGM_Test")]),
                ], [new("Start", 0, [])]),
        ], [])));
        // Its file is known by the sound links, so its length is shown and it can be heard.
        foreach (var (path, data) in new[]
        {
            ("SLink2/slink2.Product.110.bslnk", CutsceneTimelineTests.SoundLinks(($"Event_{scene}", ["Sword_Get"]))),
            ("RSDB/EventSetting.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?> { CutsceneTimelineTests.Row(scene, true) })),
            ("Sound/Resource/Stream/SE_Sword_Get.bwav", CutsceneTimelineTests.Wave(30)),
        })
        {
            string to = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllBytes(to, data);
        }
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
        // One from before Forge used the Animation panel.
        static CutView From(double x) => new(new CutPoint(x, 3, 8), new CutPoint(0, 1, 0), 40);
        Cutscenes.Save(project, [new Cutscene("Old one", "KokiriForest_Child", true, true,
        [
            new CutShot(1, From(0), From(4), "even", 0, [new CutLine("Saria", "Hello", 0.25, 0.5)]), new CutShot(1, From(-5), null, "smooth", 0, [new CutLine("", "...", 0.25, 0.5)]),
        ])]);

        AddCheck(project, (Helpers + Check).Replace("__MOD__", Path.Combine(project, "mod").Replace('\\', '/')).Replace("__MAP__", MapPaths.ForBanc(Bank).Scene));
        string shell = Path.Combine(project, "project.godot");
        const string own = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(own, settings);
        // A project made before the Cutscenes tab has the files after a refresh but not the switch: Ocarina Forge's own
        // plugin has to turn it on.
        File.WriteAllText(shell, settings.Replace(own, "\"res://addons/cutscenes_check/plugin.cfg\""));

        await Passes(godot, project);

        var scenes = Cutscenes.Read(project).Scenes;
        Assert.Equal(["Old one", "Saria waits", "Close by"], scenes.Select(item => item.Name));
        Assert.All(scenes, item => Assert.Empty(Cutscenes.ProblemsOf(item, scenes)));

        // The old one's shots became keys: the same views at the same times.
        var old = scenes[0];
        Assert.Empty(old.Shots);
        Assert.Equal((2, 2), (old.Timeline!.Seconds, old.Timeline.Lines.Count));
        Assert.Equal(new CutLine("Saria", "Hello again", 0.25, 0.5), old.Timeline.Lines[0]);
        foreach (var (time, x) in new[] { (0.0, 0.0), (0.5, 2), (0.99, 3.96), (1, -5), (2, -5) })
        {
            var view = Cutscenes.ViewAt(old, time)!;
            Assert.True(Math.Abs(view.At.X - x) < 0.05 && Math.Abs(view.Fov - 40) < 0.01, $"at {time}: {view}");
        }
        Assert.InRange(old.Timeline.Camera.Count, 4, 12);

        var made = scenes[1].Timeline!;
        string all = System.Text.Json.JsonSerializer.Serialize(made);
        Assert.Equal(("KokiriForest_Child", 5.0, 0.5), (scenes[1].Map, made.Seconds, made.Blend));
        Assert.Equal(new CutLine("Obj_Tree", "You came!", 1, 2), made.Lines[0]);
        Assert.Equal(["You came!", "You have {rupees}.", "Spend them."], made.Lines.Select(line => line.Text));
        Assert.Null(made.Around);
        // The camera glides up to two seconds, stands, and cuts at three.
        double Along(double time) => Cutscenes.ViewAt(scenes[1], time)!.At.X - Cutscenes.ViewAt(scenes[1], 0)!.At.X;
        Assert.True(Math.Abs(Along(1) - 1.5) < 0.05 && Math.Abs(Along(2) - 3) < 0.05 && Math.Abs(Along(2.99) - 3) < 0.05 && Math.Abs(Along(3) - 13) < 0.05, all);
        Assert.Equal([new CutPerformer("Obj_Tree", "Obj_Tree"), new CutPerformer("Link", "Link"), new CutPerformer("Obj_Tree_2", "Obj_Tree", Made: true)], made.Performers);
        Assert.Equal(["place Link", "place Obj_Tree", "place Obj_Tree_2", "flag Met_Saria", "look Link", "walk Obj_Tree", "moment half_way", "number ForgeCount", "put Obj_Tree_2"],
            made.Cues.OrderBy(cue => cue.Time).ThenBy(cue => cue.Kind == "place" ? 0 : 1).ThenBy(cue => cue.Kind + cue.Actor, StringComparer.Ordinal).Select(cue => $"{cue.Kind} {(cue.Actor.Length > 0 ? cue.Actor : cue.Name)}"));
        var walk = made.Cues.Single(cue => cue.Kind == "walk");
        Assert.Equal((1.0, new CutPoint(4, 0, 0)), (walk.Time, walk.At));
        Assert.Equal(new CutPoint(9, 1, 2), made.Cues.Single(cue => cue.Kind == "look").At);
        Assert.Equal("{rupees}", made.Cues.Single(cue => cue.Kind == "number").Live);
        Assert.Equal("{link_position}", made.Cues.Single(cue => cue.Kind == "put").Name);
        Assert.Contains(made.AllNotes, note => note.Contains("Obj_Tree:scale"));
        Assert.Equal("Saria waits", Assert.Single(Blocks.Read(project).Rows).Then[0].Name);
        // What goes by where someone is in the game is kept in that one's space, and what looks at them knows whom.
        var close = scenes[2].Timeline!;
        string told = System.Text.Json.JsonSerializer.Serialize(close);
        Assert.Equal(["", "With_Obj_Tree", "Live"], close.Camera.Select(key => key.In).Distinct());
        Assert.True(close.Camera.All(key => key.In == (key.Time < 1 ? "" : key.Time < 4 ? "With_Obj_Tree" : "Live") || key.Time is 1 or 4), told);
        Assert.Equal((2, "Obj_Tree", "Obj_Tree"), (close.Frames!.Count, close.Frames[0].Follow?.Who, close.Frames[1].Look?.Who));
        Assert.Equal([1, 1, 0], close.Frames[0].Keys.Single()[8..]);
        Assert.Equal([1, 0, 8], close.Frames[1].Keys.Single()[1..4]);
        Assert.Equal(new CutPerson("Obj_Tree", new(1, 0, 0), 0, new(1, 0, 0)), Assert.Single(close.People!));
        Assert.Empty(close.AllNotes);
        // What Forge puts around it for the editor is not in the file.
        string file = File.ReadAllText(ProjectPaths.Disk(project, made.Scene));
        Assert.DoesNotContain("ForgeMap", file);
        Assert.DoesNotContain("KokiriForest.tscn", file);
        Assert.DoesNotContain("ForgeCutsceneKeeper", file);
        // What the tab wrote is what Longshot reads.
        if (Environment.GetEnvironmentVariable("LONGSHOT_BUILDER") is { Length: > 0 } builder)
        {
            var check = ScriptCheck.Run(builder, project, "local/test");
            Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        }
    }

    /// <summary>An editor plugin that makes a cutscene for an open map: camera keys, a cut, a line, performers and what they do; and turns an old one into a scene.</summary>
    const string Helpers = """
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

        func at(tab, time):
        	named(tab, "Time").value = time
        	await wait(3)

        func add(tab, words):
        	# (the + of Godot's Animation panel: its own kinds of track are first, and what a cutscene does is in submenus)
        	var button = plus()
        	for time in 2:
        		button.about_to_popup.emit()
        	var menu = button.get_popup()
        	expect(menu.item_count == 9 + 1 + 5, "the + menu has %d items" % menu.item_count)
        	for item in range(9, menu.item_count):
        		var submenu = menu.get_item_submenu_node(item)
        		if submenu == null:
        			continue
        		for i in submenu.item_count:
        			if submenu.get_item_text(i) == words:
        				submenu.id_pressed.emit(submenu.get_item_id(i))
        				await wait(3)
        				return
        	fail("nothing to add called " + words)

        func plus():
        	for button in EditorInterface.get_base_control().find_children("*", "MenuButton", true, false):
        		if button.get_parent().get_parent().get_class() == "AnimationTimelineEdit":
        			return button

        func things(tab):
        	var list = named(tab, "Things")
        	var found = []
        	for i in list.item_count:
        		found.append(list.get_item_text(i))
        	return " | ".join(found)


        """;

    const string GameCheck = """
        func open():
        	for i in 2400:
        		await wait(1)
        		var root = EditorInterface.get_edited_scene_root()
        		if root and root.scene_file_path == "res://game_cutscenes/__NAME__.tscn":
        			await wait(30)
        			return root
        	fail("its scene did not open")

        func run():
        	await wait(120)
        	EditorInterface.set_main_screen_editor("Cutscenes")
        	await wait(20)
        	var tab = named(EditorInterface.get_editor_main_screen(), "Cutscenes")
        	var games = named(tab, "Games")
        	expect(games.item_count == 1 and games.get_item_text(0).contains("__NAME__"), "the game's cutscenes are not listed: %d" % games.item_count)
        	var find = named(tab, "FindGame")
        	for item in [["nobody", 0], ["kokiri obj_tree", 1], ["", 1]]:
        		find.text = item[0]
        		find.text_changed.emit(item[0])
        		expect(games.item_count == item[1], "finding '%s' gave %d" % [item[0], games.item_count])
        	games.select(0)
        	games.item_selected.emit(0)
        	var root = await open()
        	if root == null:
        		print("CUTSCENES done")
        		get_tree().quit()
        		return
        	expect(tab.is_visible_in_tree(), "the tab is not shown after its scene opened")
        	var animation = root.get_node("Timeline").get_animation("Cutscene")
        	expect(animation.get_marker_names() == PackedStringArray(["C01-0", "C02-0", "C01-0 (2)"]), "the shots are %s" % animation.get_marker_names())
        	expect(root.has_node("Place/Obj_Tree") and root.get_node("Place/Obj_Tree").global_position.distance_to(Vector3(101, 0, -3)) < 0.01, "who stands there does not")
        	expect(things(tab).contains("A tree: Who goes there?") and things(tab).count("A tree") == 1, "the lines are: " + things(tab))
        	expect(words(tab).contains("Shot C01-0, 1 of 3"), "the shot is not said: " + words(tab))
        	expect(words(tab).contains("C99-0"), "what cannot be shown is not said: " + words(tab))
        	expect(not named(tab, "CutCamera").is_visible_in_tree(), "a cut can be added")
        	await at(tab, 0.5)
        	var x = animation.find_track("Place/Cameras/C01-0:position:x", Animation.TYPE_BEZIER)
        	expect(abs(animation.bezier_track_interpolate(x, 0.5) - 3) < 0.001, "the camera is at %f" % animation.bezier_track_interpolate(x, 0.5))
        	expect(abs(named(tab, "PreviewCamera").global_position.x - 103) < 0.01, "the preview is at %s" % named(tab, "PreviewCamera").global_position)

        	# As it is, it changes nothing.
        	await press(tab, "SaveScene")
        	await wait(20)
        	expect(not FileAccess.file_exists("__KEPT__"), "a scene nobody changed changes the game's")
        	expect(words(tab).contains("as the game has it"), "it is not said to be the game's: " + words(tab))

        	# The 3D view, as a key of the shot at the playhead.
        	var eye = EditorInterface.get_editor_viewport_3d(0).get_camera_3d()
        	eye.global_transform = Transform3D(Basis.from_euler(Vector3(-0.2, 0.4, 0)), Vector3(12, 5, 4))
        	await at(tab, 0.75)
        	var keys = animation.track_get_key_count(x)
        	await press(tab, "KeyCamera")
        	expect(animation.track_get_key_count(x) == keys + 1, "the camera got %d keys" % (animation.track_get_key_count(x) - keys))
        	expect(root.get_node("Place/Cameras/C01-0").global_position.distance_to(eye.global_position) < 0.01, "the camera is not where the 3D view is")
        	for i in 200:
        		if words(tab).contains("Not saved"):
        			break
        		await wait(1)
        	expect(words(tab).contains("Not saved"), "it is not said that the scene has changes: " + words(tab))
        	await press(tab, "SaveScene")
        	await wait(20)
        	expect(FileAccess.file_exists("__KEPT__"), "the change is not kept: " + words(tab))
        	expect(words(tab).contains("Your mod changes it."), "it is not said that the shot is changed: " + words(tab))
        	var was = FileAccess.get_file_as_string("__KEPT__")

        	# A view for a whole shot that looks at a point, undone by the game's own.
        	await at(tab, 2)
        	await press(tab, "HoldView")
        	var y = animation.find_track("Place/Cameras/C02-0:position:y", Animation.TYPE_BEZIER)
        	expect(animation.track_get_key_count(y) == 1, "a held shot has %d keys" % animation.track_get_key_count(y))
        	expect(root.get_node("Place/Cameras/C02-0/Camera").global_basis.z.distance_to(eye.global_basis.z) < 0.01, "the held shot does not look where the view does")
        	await press(tab, "SaveScene")
        	await wait(20)
        	expect(FileAccess.get_file_as_string("__KEPT__").contains("C02-0"), "the held shot is not kept")
        	await press(tab, "PutBack")
        	expect(animation.track_get_key_count(y) == 61, "the game's shot came back with %d keys" % animation.track_get_key_count(y))
        	await press(tab, "SaveScene")
        	await wait(20)
        	expect(FileAccess.get_file_as_string("__KEPT__") == was, "what is kept is not what it was before the shot was held")

        	# The game shows the first shot again, with the same keys.
        	await at(tab, 3.5)
        	await press(tab, "KeyCamera")
        	expect(words(tab).contains("a second time"), "it is not said why the second showing takes no key: " + words(tab))

        	# Made again, as from git: the change is in it.
        	EditorInterface.close_scene()
        	await wait(10)
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://game_cutscenes/__NAME__.tscn"))
        	games.select(0)
        	games.item_selected.emit(0)
        	root = await open()
        	if root != null:
        		animation = root.get_node("Timeline").get_animation("Cutscene")
        		expect(abs(animation.bezier_track_interpolate(x, 0.75) + 88) < 0.01, "made again, the camera is at %f" % animation.bezier_track_interpolate(x, 0.75))
        	print("CUTSCENES done")
        	get_tree().quit()
        """;

    const string Check = """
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
        	await press(tab, "NewCutscene")
        	await wait(60)
        	var root = EditorInterface.get_edited_scene_root()
        	expect(root.scene_file_path == "res://cutscenes/My_cutscene.tscn", "its scene did not open: " + root.scene_file_path)
        	expect(tab.is_visible_in_tree(), "the tab is not shown after its scene opened")
        	expect(named(tab, "Map").text == "KokiriForest_Child", "the map was not taken: " + named(tab, "Map").text)
        	expect(words(tab).contains("Say what the camera sees") or root.get_node("Camera") != null, "nothing is said of the camera")
        	for i in 600:
        		if root.has_node("ForgeMap"):
        			break
        		await wait(1)
        	expect(root.has_node("ForgeMap"), "the map did not come up around it: " + words(tab))
        	var panels = EditorInterface.get_base_control().find_children("*", "AnimationPlayerEditor", true, false)
        	expect(panels.size() == 1 and panels[0].is_visible_in_tree(), "the Animation panel is not shown")
        	var frame = panels[0].find_children("*", "SpinBox", true, false)[0]

        	# The camera.
        	var eye = EditorInterface.get_editor_viewport_3d(0).get_camera_3d()
        	var animation = root.get_node("Timeline").get_animation("Cutscene")
        	await press(tab, "KeyCamera")
        	expect(animation.get_track_count() == 3, "keying the camera made %d tracks" % animation.get_track_count())
        	expect(root.get_node("Camera").global_position.distance_to(eye.global_position) < 0.01, "the camera is not where the 3D view is")
        	expect(named(tab, "PreviewCamera").global_position.distance_to(eye.global_position) < 0.01, "the preview is not where the 3D view was")
        	expect(named(tab, "PreviewCamera").global_basis.z.distance_to(eye.global_basis.z) < 0.01, "the preview does not look where the 3D view did")
        	expect(named(tab, "PreviewView").world_3d == root.get_world_3d(), "the preview does not show the scene")
        	eye.global_position += Vector3(3, 0, 0)
        	await at(tab, 2)
        	expect(abs(frame.value - 2) < 0.01, "the panel's playhead did not follow: %f" % frame.value)
        	await press(tab, "KeyCamera")
        	eye.global_position += Vector3(10, 0, 0)
        	await at(tab, 3)
        	await press(tab, "CutCamera")
        	expect(animation.track_get_key_count(0) == 4, "a cut is two keys: there are %d" % animation.track_get_key_count(0))
        	# The panel's playhead is the tab's.
        	frame.value = 1
        	await wait(5)
        	expect(named(tab, "Playhead").text == "At 1.00 s", "the tab does not follow the panel's playhead: " + named(tab, "Playhead").text)

        	# Someone of the map, Link, and one the game is to make.
        	named(tab, "PerformerName").text = "Obj_Tree"
        	await press(tab, "AddPerformer")
        	var tree = root.get_node_or_null("Obj_Tree")
        	expect(tree != null and tree.position.distance_to(Vector3(1, 0, 0)) < 0.01, "the map's actor did not come: " + words(tab))
        	var hidden = 0
        	for node in root.get_node("ForgeMap").find_children("*", "Node3D", true, false):
        		if node.scene_file_path == "res://models/Obj_Tree/Obj_Tree.tscn" and not node.visible:
        			hidden += 1
        	expect(hidden == 1, "the map's own copy of a performer is drawn too")
        	await press(tab, "AddPerformer")
        	expect(words(tab).contains("Write who"), "nobody was added")
        	for who in ["Link", "Obj_Tree"]:
        		named(tab, "Made").button_pressed = who == "Obj_Tree"
        		named(tab, "PerformerName").text = who
        		await press(tab, "AddPerformer")
        		# (Link's model is read from the game's files first)
        		for i in 600:
        			if root.has_node("Link"):
        				break
        			await wait(1)
        	expect(root.has_node("Link") and root.has_node("Obj_Tree_2"), "Link and a made one did not come: " + words(tab))
        	expect(root.get_node("Link").scene_file_path == "res://models/Player_Child/Player_Child.tscn", "Link has not the model of the game's files: " + root.get_node("Link").scene_file_path)
        	EditorInterface.get_selection().clear()

        	# A line, and what happens beside it.
        	await at(tab, 1)
        	await press(tab, "AddLine")
        	expect(named(tab, "Who").text == "Obj_Tree", "the line is not the performer's: " + named(tab, "Who").text)
        	await type(named(tab, "Says"), "You came!")
        	named(tab, "LineSeconds").value = 2
        	await wait(3)
        	expect(named(tab, "LineBox").visible and named(tab, "Said").text == "You came!", "the line does not show at its time")
        	await at(tab, 0.5)
        	expect(not named(tab, "LineBox").visible, "the line shows before its time")
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	await add(tab, "Set a flag")
        	await wait(10)
        	expect(tab.is_visible_in_tree(), "the tab did not come up to fill in what was added")
        	await type(named(tab, "Flag"), "Met_Saria")
        	await at(tab, 1.5)
        	await add(tab, "Tell scripts and blocks")
        	await type(named(tab, "Moment"), "half way")
        	expect(things(tab) == "0.50 s   flag Met_Saria is turned on | 1.00 s   Obj_Tree: You came! | 1.50 s   moment half way", "what happens is not listed: " + things(tab))
        	# (an undo of the editor's takes back what the tab did, and the list follows)
        	var undo = get_undo_redo().get_history_undo_redo(get_undo_redo().get_object_history_id(root))
        	undo.undo()
        	undo.redo()
        	await wait(40)
        	expect(things(tab).contains("moment half way"), "undo and redo did not come back: " + things(tab))
        	await type(named(tab, "Moment"), "half_way")
        	named(tab, "At").value = 4
        	await wait(3)
        	expect(things(tab).ends_with("4.00 s   moment half_way"), "it did not move: " + things(tab))
        	# A place to look at, two things at one time, and a walk keyed as Godot keys it.
        	var door = Marker3D.new()
        	door.name = "Door"
        	door.position = Vector3(9, 1, 2)
        	root.add_child(door)
        	door.owner = root
        	named(tab, "Time").value = 1.0
        	await add(tab, "Look at")
        	await type(named(tab, "Performer"), "Link")
        	await type(named(tab, "Target"), "Door")
        	var walk = animation.add_track(Animation.TYPE_POSITION_3D)
        	animation.track_set_path(walk, "Obj_Tree")
        	animation.track_insert_key(walk, 1.0, Vector3(1, 0, 0))
        	animation.track_insert_key(walk, 2.0, Vector3(4, 0, 0))
        	var scaled = animation.add_track(Animation.TYPE_VALUE)
        	animation.track_set_path(scaled, "Obj_Tree:scale")
        	animation.track_insert_key(scaled, 0.0, Vector3.ONE)

        	# What is only known in the game, and two lines at one time.
        	await at(tab, 4.5)
        	await add(tab, "Put beside someone")
        	await type(named(tab, "Performer"), "Obj_Tree_2")
        	await type(named(tab, "Place"), "{link_position}")
        	await add(tab, "Set a number flag")
        	await type(named(tab, "Flag"), "ForgeCount")
        	await type(named(tab, "Amount"), "{rupees}")
        	# (a walk goes to a place of the map, which one made around Link does not have)
        	await press(tab, "SaveScene")
        	await wait(60)
        	named(tab, "Around").button_pressed = true
        	await wait(40)
        	expect(words(tab).contains("nobody can walk"), "a walk in a cutscene around Link is not refused: " + words(tab))
        	named(tab, "Around").button_pressed = false
        	await wait(40)
        	expect(not words(tab).contains("nobody can walk"), "it is refused still: " + words(tab))
        	for text in ["You have {rupees}.", "Spend them."]:
        		await press(tab, "AddLine")
        		await type(named(tab, "Says"), text)

        	named(tab, "Blend").value = 0.5
        	await wait(3)
        	await type(named(tab, "Scene").find_child("CardName", true, false), "Saria waits")
        	await wait(40)
        	expect(words(tab).contains("Not saved"), "it is not said that the timeline has changes: " + words(tab))
        	await press(tab, "SaveScene")
        	await wait(60)
        	expect(words(tab).contains("Autosaved") and not words(tab).contains("Not saved"), "it is not said that it is saved: " + words(tab))
        	expect(root.has_node("ForgeMap"), "saving took the map away")
        	await at(tab, 0)
        	await press(tab, "PlayPreview")
        	await wait(10)
        	expect(named(tab, "Time").value > 0 and frame.value > 0, "the preview does not play")
        	# It stands still at the line for its two seconds, and goes on from there.
        	for i in 600:
        		if named(tab, "LineBox").visible:
        			break
        		await wait(1)
        	await get_tree().create_timer(1).timeout
        	expect(named(tab, "LineBox").visible and abs(frame.value - 1) < 0.01, "the preview does not stand still at the line: %f" % frame.value)
        	await get_tree().create_timer(1.5).timeout
        	expect(not named(tab, "LineBox").visible and frame.value > 1.1 and frame.value < 2.5, "it does not go on after the line: %f" % frame.value)
        	await press(tab, "PlayPreview")

        	# One made before is turned into a scene.
        	named(tab, "Scenes").item_selected.emit(0)
        	await wait(10)
        	expect(not named(tab, "KeyCamera").is_visible_in_tree(), "a list of shots has a timeline")
        	await press(tab, "Convert")
        	await wait(40)
        	expect(EditorInterface.get_edited_scene_root().scene_file_path == "res://cutscenes/Old_one.tscn", "the old one's scene did not open")
        	expect(things(tab).contains("Saria: Hello"), "its lines did not come: " + things(tab))

        	# A camera that goes by where someone is: a node that follows them, a camera under it, keyed as any.
        	await press(tab, "NewCutscene")
        	await wait(60)
        	root = EditorInterface.get_edited_scene_root()
        	expect(root.scene_file_path == "res://cutscenes/My_cutscene_2.tscn" or root.scene_file_path == "res://cutscenes/My_cutscene.tscn", "no third scene: " + root.scene_file_path)
        	for i in 600:
        		if root.has_node("ForgeMap"):
        			break
        		await wait(1)
        	eye = EditorInterface.get_editor_viewport_3d(0).get_camera_3d()
        	await at(tab, 0)
        	await press(tab, "KeyCamera")
        	named(tab, "Made").button_pressed = false
        	named(tab, "PerformerName").text = "Obj_Tree"
        	await press(tab, "AddPerformer")
        	await wait(20)
        	tree = root.get_node("Obj_Tree")
        	var chosen = EditorInterface.get_selection()
        	chosen.clear()
        	chosen.add_node(tree)
        	await wait(3)
        	await add(tab, "Add a node that follows or looks at someone")
        	var live = root.get_node_or_null("With_Obj_Tree")
        	expect(live is CutsceneLive and live.owner == root and live.follow == NodePath("../Obj_Tree"), "no live node came: " + words(tab))
        	expect(chosen.get_selected_nodes() == [live], "it is not selected")
        	await wait(3)
        	expect(live.global_position.distance_to(tree.global_position) < 0.01, "it is not where the tree is: %s" % live.global_position)
        	await at(tab, 1)
        	await add(tab, "Add a camera here and cut to it")
        	var second = live.get_node_or_null("Camera2")
        	expect(second != null and second.global_position.distance_to(eye.global_position) < 0.01, "the camera is not at the 3D view: " + words(tab))
        	eye.global_position += Vector3(0, 2, 0)
        	await at(tab, 3)
        	await press(tab, "KeyCamera")
        	expect(second.global_position.distance_to(eye.global_position) < 0.01, "the second camera was not keyed")
        	var from_tree = second.global_position - tree.global_position
        	tree.position += Vector3(10, 0, 0)
        	await wait(5)
        	expect((second.global_position - tree.global_position).distance_to(from_tree) < 0.01, "the camera did not go with the tree")
        	tree.position -= Vector3(10, 0, 0)
        	# The first camera, dragged under the live node as the Scene dock does it: it stays where it was at every key.
        	var first = root.get_node("Camera")
        	var clip = root.get_node("Timeline").get_animation("Cutscene")
        	await at(tab, 0)
        	var stood = first.global_transform
        	var drag = func(over, path):
        		var manager = get_undo_redo()
        		manager.create_action("Reparent Node", 0, root)
        		var parent = first.get_parent()
        		manager.add_do_method(first, "reparent", over)
        		manager.add_do_property(first, "owner", root)
        		manager.add_undo_method(first, "reparent", parent)
        		manager.add_undo_property(first, "owner", root)
        		for i in clip.get_track_count():
        			var old = str(clip.track_get_path(i))
        			var mine = str(root.get_path_to(first))
        			if old == mine or old.begins_with(mine + ":"):
        				manager.add_do_method(clip, "track_set_path", i, NodePath(path + old.substr(mine.length())))
        				manager.add_undo_method(clip, "track_set_path", i, NodePath(old))
        		manager.commit_action()
        	drag.call(live, "With_Obj_Tree/Camera")
        	await get_tree().create_timer(0.5).timeout
        	await at(tab, 0.5)
        	await at(tab, 0)
        	expect(first.get_parent() == live and first.global_transform.is_equal_approx(stood), "the camera moved away under its new parent: %s, not %s" % [first.global_transform, stood])
        	undo = get_undo_redo().get_history_undo_redo(get_undo_redo().get_object_history_id(root))
        	undo.undo()
        	undo.undo()
        	await get_tree().create_timer(0.5).timeout
        	await at(tab, 0.5)
        	await at(tab, 0)
        	expect(first.get_parent() == root and first.global_transform.is_equal_approx(stood), "it is not back after an undo: %s" % first.global_transform)
        	# A sound of the game's is found by the scene it is in, and music is not among the sounds.
        	await at(tab, 2)
        	await add(tab, "A sound of the game's")
        	await wait(10)
        	var sound = named(tab, "Sound")
        	sound.grab_focus()
        	sound.text = "kokiri_0063"
        	sound.text_changed.emit(sound.text)
        	await wait(3)
        	var offered = named(sound, "SoundList").find_children("*", "ItemList", true, false)[0]
        	expect(offered.item_count == 1 and offered.get_item_text(0) == "Sword_Get    [30.0 s, file SE_Sword_Get; Dm_Kokiri_0063]", "the sounds offered are %d" % offered.item_count)
        	offered.item_selected.emit(0)
        	await wait(5)
        	expect(things(tab).contains("Sword_Get"), "the sound was not taken: " + things(tab))
        	var heard = tab.find_children("*", "AudioStreamPlayer", true, false)[0]
        	named(tab, "Listen").pressed.emit()
        	await wait(3)
        	expect(heard.playing and absf(heard.stream.get_length() - 30.0) < 0.1, "the sound is not heard")
        	named(tab, "Listen").pressed.emit()
        	await wait(3)
        	expect(not heard.playing, "the sound does not stop")
        	await add(tab, "Start music of the game's")
        	await wait(10)
        	named(tab, "Music").grab_focus()
        	await wait(3)
        	offered = named(named(tab, "Music"), "MusicList").find_children("*", "ItemList", true, false)[0]
        	expect(offered.item_count == 1 and offered.get_item_text(0).begins_with("BGM_Test"), "the music offered is wrong")
        	offered.item_selected.emit(0)
        	await wait(5)
        	expect(things(tab).contains("BGM_Test"), "the music was not taken: " + things(tab))
        	# (and one that looks, halfway there)
        	chosen.clear()
        	await add(tab, "Add a node that follows or looks at someone")
        	var looks = root.get_node_or_null("Live")
        	looks.position = Vector3(1, 0, 8)
        	looks.look = NodePath("../Obj_Tree")
        	await wait(3)
        	expect((-looks.global_basis.z).distance_to(Vector3(0, 0, -1)) < 0.01, "it does not look at the tree")
        	chosen.clear()
        	chosen.add_node(looks)
        	await at(tab, 4)
        	await add(tab, "Add a camera here and cut to it")
        	await type(named(tab, "Scene").find_child("CardName", true, false), "Close by")
        	await wait(40)
        	await press(tab, "SaveScene")
        	await wait(60)
        	# A scene that another program changes is read again as the mod is exported, without the tab being shown.
        	EditorInterface.set_main_screen_editor("3D")
        	await get_tree().create_timer(1.5).timeout
        	var changed = "res://cutscenes/Old_one.tscn"
        	var words = FileAccess.get_file_as_string(changed)
        	expect(words.contains("\"Hello\""), "the old one's scene has no Hello")
        	var file = FileAccess.open(changed, FileAccess.WRITE)
        	file.store_string(words.replace("\"Hello\"", "\"Hello again\""))
        	file.close()
        	var export = named(EditorInterface.get_base_control(), "OcarinaForge").find_children("*", "EditorFileDialog", true, false).filter(func(dialog): return dialog.file_mode == EditorFileDialog.FILE_MODE_OPEN_DIR)
        	expect(export.size() == 1, "the export's dialogs are %d" % export.size())
        	if export.size() > 1: print("CUTSCENES FAIL ", export.map(func(dialog): return dialog.title))
        	export[0].dir_selected.emit(ProjectSettings.globalize_path("res://exported"))
        	await wait(10)
        	print("CUTSCENES done")
        	get_tree().quit()
        """;
}
