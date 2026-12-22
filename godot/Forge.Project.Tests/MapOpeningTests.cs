using System.Diagnostics;
using System.Text.RegularExpressions;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class MapOpeningTests : IDisposable
{
    static readonly ProjectMap Field = new("Hyrule Field", "child", "res://maps/child/HyruleField.tscn");
    static readonly ProjectMap Castle = new("Hyrule Castle", "shared", "res://maps/shared/HyruleCastle.tscn");

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-open-" + Guid.NewGuid().ToString("N"));
    readonly Editor _editor = new();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void TellsAMapSceneFromTheProjectsOtherScenes()
    {
        Assert.True(ProjectMap.IsScene("res://maps/child/HyruleField.tscn"));
        Assert.True(ProjectMap.IsScene("res://maps/shared/ForestTemple.tscn"));
        Assert.True(ProjectMap.IsScene(ProjectPaths.LegacyMapScene));
        // What belongs to a map, a model, a prefab and a scene of the user's are not maps.
        Assert.False(ProjectMap.IsScene("res://maps/child/HyruleField/Actors.scn"));
        Assert.False(ProjectMap.IsScene("res://maps/child/HyruleField/Part.tscn"));
        Assert.False(ProjectMap.IsScene("res://maps/other/HyruleField.tscn"));
        Assert.False(ProjectMap.IsScene("res://models/Obj_Tree/Obj_Tree.tscn"));
        Assert.False(ProjectMap.IsScene("res://main.tscn"));
        Assert.False(ProjectMap.IsScene("res://maps/child/.tscn"));
    }

    /// <summary>A map's own scenes need most of its files, so they are read ahead as the map is.</summary>
    [Fact]
    public void ReadsThePartsOfAMapAheadToo()
    {
        Assert.Equal(new ProjectMap("Hyrule Field, Actors", "child", "res://maps/child/HyruleField/Actors.scn"),
            ProjectMap.Of("res://maps/child/HyruleField/Actors.scn"));
        Assert.Equal(Field, ProjectMap.Of(Field.Scene));
        Assert.Equal(ProjectPaths.LegacyMapScene, ProjectMap.Of(ProjectPaths.LegacyMapScene)?.Scene);
        foreach (string other in new[]
        {
            "res://main.tscn", "res://maps/child/HyruleField/terrain.res", "res://maps/other/HyruleField/Actors.scn",
            "res://maps/child/HyruleField/deeper/Actors.scn", "res://maps/child/HyruleField/.scn",
            "res://models/Obj_Tree/Obj_Tree.tscn", "res://prefabs/House.tscn", "",
        })
            Assert.Null(ProjectMap.Of(other));
    }

    [Fact]
    public void SplitsTheEditorsOpenScenesIntoMapsAndTheRest()
    {
        var (others, maps) = ProjectMap.SplitOpen(
            ["res://main.tscn", "res://maps/child/HyruleField.tscn", "", "res://prefabs/House.tscn",
                "res://maps/child/HyruleField/Actors.scn", "res://maps/shared/ForestTemple.tscn"]);
        Assert.Equal(["res://main.tscn", "res://prefabs/House.tscn"], others);
        Assert.Equal(["res://maps/child/HyruleField.tscn", "res://maps/child/HyruleField/Actors.scn",
            "res://maps/shared/ForestTemple.tscn"], maps);
    }

    [Fact]
    public void ListsTheMapScenesByAgeAndName()
    {
        Assert.Empty(ProjectMap.List(_root));
        foreach (string file in new[]
        {
            "maps/shared/HyruleCastle.tscn", "maps/shared/ForestTemple.tscn", "maps/child/KakarikoVillage.tscn",
            "maps/child/HyruleField.tscn", "maps/adult/HyruleField.tscn", "maps/HyruleField.tscn",
            // What belongs to a map, and other files beside it, are not maps.
            "maps/child/HyruleField/Actors.scn", "maps/child/HyruleField/Inner.tscn",
            "maps/child/HyruleField.tscn.tmp", "maps/Notes.tscn",
        })
        {
            string path = Path.Combine(_root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }

        var maps = ProjectMap.List(_root);

        Assert.Equal(["Hyrule Field (child)", "Kakariko Village (child)", "Hyrule Field (adult)",
            "Forest Temple (shared)", "Hyrule Castle (shared)", "Hyrule Field"], maps.Select(map => map.Title));
        Assert.Equal(["res://maps/child/HyruleField.tscn", "res://maps/child/KakarikoVillage.tscn",
            "res://maps/adult/HyruleField.tscn", "res://maps/shared/ForestTemple.tscn",
            "res://maps/shared/HyruleCastle.tscn", ProjectPaths.LegacyMapScene], maps.Select(map => map.Scene));
    }

    [Fact]
    public void ReadsThenOpensAndLetsGoOnceShown()
    {
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        Assert.True(opening.Busy && opening.Reading);
        Assert.Equal([$"read {Field.Scene}"], _editor.Calls);

        _editor.Progress = 0.5f;
        _editor.Files = 2345;
        opening.Step();
        // A figure that steps back is not shown.
        _editor.Progress = 0.25f;
        opening.Step();
        Assert.Equal(0.5f, opening.Progress);
        Assert.Equal("Reading Hyrule Field (child), 2,345 files so far. You can keep working; "
            + "it opens when it is read.", opening.Message);

        _editor.State = MapRead.Done;
        opening.Step();
        // Held, and not yet opened, so that the message is drawn before the editor stops.
        Assert.False(opening.Reading);
        Assert.True(_editor.Holding);
        Assert.Empty(_editor.Shown);
        Assert.StartsWith("Opening Hyrule Field (child).", opening.Message);

        opening.Step();
        Assert.Equal(Field.Scene, _editor.Shown);
        Assert.False(_editor.Holding);
        Assert.False(opening.Busy);
        Assert.StartsWith("Opened Hyrule Field (child) in ", opening.Message);
        Assert.Equal([$"read {Field.Scene}", $"hold {Field.Scene}", $"open {Field.Scene}", "release"],
            _editor.Calls);
    }

    [Fact]
    public void KeepsWhatWasReadUntilTheEditorShowsTheMap()
    {
        _editor.ShowsAtOnce = false;
        var opening = Done();
        opening.Step();
        opening.Step();
        Assert.True(opening.Busy && _editor.Holding);
        _editor.Shown = Field.Scene;
        opening.Step();
        Assert.False(opening.Busy || _editor.Holding);
    }

    [Fact]
    public void LetsGoWhenTheEditorNeverShowsTheMap()
    {
        _editor.ShowsAtOnce = false;
        var opening = Done();
        for (int i = 0; i <= MapOpening.ShowSteps; i++) opening.Step();
        Assert.False(opening.Busy || _editor.Holding);
        Assert.Contains("did not show", opening.Message);
        Assert.Single(_editor.Calls, call => call.StartsWith("open ", StringComparison.Ordinal));
    }

    [Fact]
    public void SwitchesToAnOpenMapWithoutReading()
    {
        _editor.Tabs.Add(Castle.Scene);
        var opening = new MapOpening(_editor);
        opening.Request(Castle);
        Assert.False(opening.Busy);
        Assert.Equal([$"open {Castle.Scene}"], _editor.Calls);
        Assert.Equal("Switched to Hyrule Castle (shared).", opening.Message);
    }

    [Fact]
    public void StopsReadingAMapThatWasOpenedAnotherWay()
    {
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        // As from the file list. The user may have gone on to another scene since.
        _editor.Tabs.Add(Field.Scene);
        opening.Step();
        Assert.False(opening.Busy || _editor.Holding);
        Assert.Equal("Hyrule Field (child) is open.", opening.Message);
        Assert.Equal([$"read {Field.Scene}", $"hold {Field.Scene}", "release"], _editor.Calls);
    }

    [Fact]
    public void RefusesASecondMapWhileOneIsRead()
    {
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        opening.Request(Castle);
        Assert.Equal("Hyrule Field (child) is still being opened. Open Hyrule Castle (shared) after it.",
            opening.Message);
        opening.Request(Field);
        Assert.Equal("Hyrule Field (child) is already being opened.", opening.Message);
        Assert.Equal([$"read {Field.Scene}"], _editor.Calls);

        _editor.State = MapRead.Done;
        opening.Step();
        opening.Step();
        Assert.Equal(Field.Scene, _editor.Shown);
        // And then the second one can be asked for.
        opening.Request(Castle);
        Assert.True(opening.Reading);
    }

    [Fact]
    public void SwitchesTabsWhileAnotherMapIsRead()
    {
        _editor.Tabs.Add(Castle.Scene);
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        opening.Request(Castle);
        Assert.Equal(Castle.Scene, _editor.Shown);
        Assert.True(opening.Reading);
    }

    [Theory]
    [InlineData(false, true, "needs a Godot with a window")]
    [InlineData(true, false, "could not be read ahead")]
    public void OpensTheUsualWayWhenNothingCanBeReadAhead(bool can, bool starts, string message)
    {
        _editor.CanReadAhead = can;
        _editor.Starts = starts;
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        Assert.Contains(message, opening.Message);
        Assert.False(opening.Reading);
        opening.Step();
        Assert.Equal(Field.Scene, _editor.Shown);
        Assert.False(opening.Busy);
        Assert.DoesNotContain($"hold {Field.Scene}", _editor.Calls);
        Assert.Equal(can, _editor.Calls.Contains($"read {Field.Scene}"));
    }

    [Theory]
    [InlineData(MapRead.Failed, true)]
    [InlineData(MapRead.Done, false)]
    public void OpensTheUsualWayWhenTheReadFails(MapRead state, bool holds)
    {
        _editor.State = state;
        _editor.Holds = holds;
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        opening.Step();
        Assert.Contains("failed. Opening it the usual way", opening.Message);
        opening.Step();
        Assert.Equal(Field.Scene, _editor.Shown);
        Assert.False(opening.Busy || _editor.Holding);
        // The request is taken once, whatever came of it.
        Assert.Single(_editor.Calls, call => call.StartsWith("hold ", StringComparison.Ordinal));
    }

    [Fact]
    public void GivesUpReadingAheadAndOpensTheUsualWay()
    {
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        opening.OpenUsualWay();
        Assert.StartsWith("Stopped reading ahead.", opening.Message);
        Assert.False(opening.Reading);
        Assert.Empty(_editor.Shown);
        opening.Step();
        Assert.Equal([$"read {Field.Scene}", $"hold {Field.Scene}", $"open {Field.Scene}", "release"],
            _editor.Calls);
        Assert.False(opening.Busy || _editor.Holding);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ClosingLeavesNothingBehindAndOpensNothing(int stage)
    {
        _editor.ShowsAtOnce = false;
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        if (stage > 0)
        {
            _editor.State = MapRead.Done;
            opening.Step();
        }
        if (stage > 1) opening.Step();
        int opened = _editor.Calls.Count(call => call.StartsWith("open ", StringComparison.Ordinal));

        opening.Close();
        opening.Close();
        opening.Step();

        Assert.False(opening.Busy || _editor.Holding);
        Assert.Single(_editor.Calls, call => call == $"hold {Field.Scene}");
        Assert.Equal(opened, _editor.Calls.Count(call => call.StartsWith("open ", StringComparison.Ordinal)));
    }

    [Fact]
    public void IgnoresStepsFromInsideTheEditorsOpening()
    {
        MapOpening opening = null!;
        // The editor draws frames while it opens a scene.
        _editor.WhileOpening = () =>
        {
            opening.Step();
            opening.Request(Castle);
            Assert.True(_editor.Holding);
        };
        opening = Done();
        opening.Step();
        opening.Step();
        Assert.False(opening.Busy || _editor.Holding);
        Assert.Equal([$"read {Field.Scene}", $"hold {Field.Scene}", $"open {Field.Scene}", "release"],
            _editor.Calls);
    }

    [Fact]
    public void LetsGoWhenTheEditorThrows()
    {
        _editor.WhileOpening = () => throw new InvalidOperationException("No room.");
        var opening = Done();
        opening.Step();
        opening.Step();
        Assert.False(opening.Busy || _editor.Holding);
        Assert.Equal("Could not open Hyrule Field (child). No room.", opening.Message);
    }

    /// <summary>A headless editor opens maps the usual way: threaded reading there can print errors.</summary>
    [Fact]
    public async Task HeadlessEditorOpensMapsFromTheDock()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string child = FieldLoader.DefaultBanc[..^3];
        const string temple = "Banc/ForestTemple/ForestTemple_Static.bcett.byml";
        Directory.CreateDirectory(Path.Combine(dump, "romfs", Path.GetDirectoryName(temple)!));
        File.Copy(Path.Combine(dump, "romfs", child), Path.Combine(dump, "romfs", temple));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", child, "--map", temple]));

        // A second editor plugin presses the dock's buttons.
        string probe = Path.Combine(project, "addons", "mapprobe");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"probe\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"probe.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "probe.gd"), """
            @tool
            extends EditorPlugin

            func _enter_tree():
            	run.call_deferred()

            func frames(count):
            	for i in count:
            		await get_tree().process_frame

            func run():
            	await frames(2)
            	while EditorInterface.get_resource_filesystem().is_scanning():
            		await get_tree().process_frame
            	await frames(10)
            	var dock = EditorInterface.get_base_control().find_child("OpenMap", true, false)
            	var list = dock.find_child("Maps", true, false)
            	var open = dock.find_child("Open", true, false)
            	var status = dock.find_child("Status", true, false)
            	for i in list.item_count:
            		print("probe item %s %s" % [list.get_item_text(i), "" if list.is_item_separator(i)
            			else list.get_item_metadata(i)])
            	for wanted in ["res://maps/shared/ForestTemple.tscn", "res://maps/child/HyruleField.tscn",
            			"res://maps/shared/ForestTemple.tscn"]:
            		await press(list, open, status, wanted)
            	DirAccess.remove_absolute("res://maps/adult/Gone.tscn")
            	await press(list, open, status, "res://maps/adult/Gone.tscn")
            	# Switched off between the press and the opening: nothing more is opened.
            	EditorInterface.close_scene()
            	await frames(5)
            	choose(list, "res://maps/shared/ForestTemple.tscn")
            	var before = Array(EditorInterface.get_open_scenes())
            	open.pressed.emit()
            	EditorInterface.set_plugin_enabled("ocarina_forge", false)
            	await frames(20)
            	print("probe off enabled %s unchanged %s" % [EditorInterface.is_plugin_enabled("ocarina_forge"),
            		before == Array(EditorInterface.get_open_scenes())])
            	print("probe done")
            	get_tree().quit(0)

            func choose(list, scene):
            	for i in list.item_count:
            		if not list.is_item_separator(i) and list.get_item_metadata(i) == scene:
            			list.select(i)
            			return

            func press(list, open, status, scene):
            	choose(list, scene)
            	open.pressed.emit()
            	print("probe pressed %s says %s" % [scene, status.text])
            	await frames(20)
            	var root = EditorInterface.get_edited_scene_root()
            	print("probe edits %s tabs %d says %s" % [root.scene_file_path if root else "nothing",
            		EditorInterface.get_open_scenes().size(), status.text])
            """);
        string settings = Path.Combine(project, "project.godot");
        const string addon = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string text = File.ReadAllText(settings);
        Assert.Contains(addon, text);
        File.WriteAllText(settings,
            text.Replace(addon, addon + ", \"res://addons/mapprobe/plugin.cfg\"", StringComparison.Ordinal));
        string gone = ProjectPaths.Disk(project, "res://maps/adult/Gone.tscn");
        Directory.CreateDirectory(Path.GetDirectoryName(gone)!);
        File.WriteAllText(gone, "[gd_scene format=3]\n\n[node name=\"Gone\" type=\"Node3D\"]\n");

        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--editor", "--path", project })
            start.ArgumentList.Add(argument);
        // The editor's own settings stay as they are: it writes them where these point.
        foreach (string variable in new[] { "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_DATA_HOME",
            "XDG_CACHE_HOME" })
            start.Environment[variable] = Path.Combine(_root, "settings", variable);
        using var process = Process.Start(start)!;
        var streams = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
        }
        string log = string.Concat(await streams);

        Assert.True(process.ExitCode == 0 && log.Contains("probe done"), log);
        string[] said = log.Split('\n').Select(line => line.Trim())
            .Where(line => line.StartsWith("probe ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["probe item Child", "probe item Hyrule Field res://maps/child/HyruleField.tscn",
            "probe item Adult", "probe item Gone res://maps/adult/Gone.tscn", "probe item Shared",
            "probe item Forest Temple res://maps/shared/ForestTemple.tscn"], said[..6]);
        Assert.Contains("probe pressed res://maps/shared/ForestTemple.tscn says Reading ahead needs a Godot with a "
            + "window. Opening Forest Temple (shared) the usual way.", said);
        // What is edited after each press that opens something, and how many scenes have a tab by then.
        var edits = said.Select(line => Regex.Match(line, @"^probe edits (\S+) tabs (\d+) says (.*)$"))
            .Where(match => match.Success)
            .Select(match => (Scene: match.Groups[1].Value, Tabs: int.Parse(match.Groups[2].Value),
                Says: match.Groups[3].Value)).ToArray();
        const string shared = "res://maps/shared/ForestTemple.tscn";
        Assert.Equal([shared, "res://maps/child/HyruleField.tscn", shared, shared], edits.Select(edit => edit.Scene));
        Assert.StartsWith("Opened Forest Temple (shared) in ", edits[0].Says);
        Assert.StartsWith("Opened Hyrule Field (child) in ", edits[1].Says);
        Assert.Equal("Switched to Forest Temple (shared).", edits[2].Says);
        Assert.Equal("Gone (adult) is no longer in the project.", edits[3].Says);
        // Each map got one tab, and switching or a missing map added none.
        Assert.Equal([0, 1, 1, 1], edits.Select(edit => edit.Tabs - edits[0].Tabs));
        Assert.Contains("probe off enabled false unchanged true", said);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.DoesNotContain("MapOpen", log);
    }

    MapOpening Done()
    {
        _editor.State = MapRead.Done;
        var opening = new MapOpening(_editor);
        opening.Request(Field);
        return opening;
    }

    sealed class Editor : IMapEditor
    {
        public readonly List<string> Calls = [];
        public readonly HashSet<string> Tabs = [];
        public bool CanReadAhead { get; set; } = true;
        public bool Starts = true, Holds = true, Holding, ShowsAtOnce = true;
        public MapRead State = MapRead.Running;
        public float Progress;
        public int Files;
        public string Shown = "";
        public Action? WhileOpening;

        public bool IsOpen(string scene) => Tabs.Contains(scene);
        public bool IsShown(string scene) => Shown == scene;

        public void Open(string scene)
        {
            Calls.Add($"open {scene}");
            WhileOpening?.Invoke();
            Tabs.Add(scene);
            if (ShowsAtOnce) Shown = scene;
        }

        public bool StartRead(string scene)
        {
            Calls.Add($"read {scene}");
            return Starts;
        }

        public MapRead Poll(string scene, out float progress, out int files)
        {
            progress = Progress;
            files = Files;
            return State;
        }

        public bool Hold(string scene)
        {
            Calls.Add($"hold {scene}");
            return Holding = Holds;
        }

        public void Release()
        {
            Calls.Add("release");
            Holding = false;
        }
    }
}
