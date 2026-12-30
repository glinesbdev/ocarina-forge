using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The sounds with a place in the project's maps, and the script that plays them.</summary>
[Trait("Area", "Audio")]
public sealed class PlacedSoundsTests : IDisposable
{
    const string Child = "res://maps/child/Test.tscn", Adult = "res://maps/adult/Test.tscn";

    readonly TempFolder _root = new("forge-placed");
    string Project => _root.Path;
    string Script => Path.Combine(ModScripts.Path(Project), PlacedSounds.Generated);

    public void Dispose() => _root.Dispose();

    static PlacedSound Sound(string name, string source = "res://sounds/bell.ogg", string map = "test-field") =>
        new(name, map, 3, 1, -2, source, 0.5, 1, 4, 40, Loops: true, Starts: true, Seconds: 2);

    [Fact]
    public void KeepsTheSoundsOfEachSceneAndHasTheModPlayThem()
    {
        // A map without sounds leaves nothing behind.
        Assert.Empty(PlacedSounds.Put(Project, Child, []));
        Assert.False(Directory.Exists(ModOverlay.Path(Project)));

        Assert.Empty(PlacedSounds.Put(Project, Child, [Sound("Bell"), Sound("Brook", "res://sounds/long.ogg") with { Seconds = 90 }]));
        Assert.Empty(PlacedSounds.Put(Project, Adult, [Sound("Bell", map: "other-field")]));
        Assert.Equal(["Bell", "Brook"], PlacedSounds.Names(Project));
        Assert.Contains($"import \"./{PlacedSounds.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry)));
        Assert.Contains("audio", ModScripts.Permissions(Project));
        string script = File.ReadAllText(Script);
        Assert.Contains("file: \"sounds/maps/sounds/bell.ogg\", at: { x: 3, y: 1, z: -2 }, options: { volume: 0.5, pitch: 1, near: 4, far: 40, loop: true }, starts: true, long: false", script);
        Assert.Contains("\"Brook\"", script);
        Assert.Equal(1, script.Split("long: true").Length - 1);

        // The script stays when the last is gone, as the entry module imports it, and asks for nothing.
        PlacedSounds.Put(Project, Child, []);
        PlacedSounds.Put(Project, Adult, []);
        Assert.DoesNotContain("longshot/", File.ReadAllText(Script));
        Assert.Contains("audio", ModScripts.Unused(Project));
    }

    [Fact]
    public void SaysWhatCannotBeHeard()
    {
        var said = PlacedSounds.Put(Project, Child, [Sound("Bell"), Sound("Empty", ""), Sound("Inside", "res://maps/child/Test.tscn::AudioStreamWAV_1"), Sound("Odd", "res://a.tres")]);
        Assert.Equal(3, said.Count);
        Assert.Contains("Drag one of your files onto Stream", said[0]);
        Assert.Contains("not a file of the project", said[1]);
        Assert.Contains("a.tres is of a kind", said[2]);
        Assert.Equal(["Bell"], PlacedSounds.Names(Project));

        said = PlacedSounds.Put(Project, Child, [.. Enumerable.Range(0, 33).Select(number => Sound($"Bell {number}") with { Seconds = number < 9 ? 60 : 2 })]);
        Assert.Contains("33 sounds that start with it", said[0]);
        Assert.Contains("9 sounds of 20 seconds or more", said[1]);
        // Those a script plays are not all played at once.
        Assert.Empty(PlacedSounds.Put(Project, Child, [.. Enumerable.Range(0, 33).Select(number => Sound($"Bell {number}") with { Starts = false })]));
    }

    [Fact]
    public void AScriptChangedByHandIsLeftAndADeletedOneIsWrittenAgain()
    {
        PlacedSounds.Put(Project, Child, [Sound("Bell")]);
        string mine = File.ReadAllText(Script) + "// mine\n";
        File.WriteAllText(Script, mine);
        Assert.Contains("changed by hand", Assert.Single(PlacedSounds.Put(Project, Child, [Sound("Horn")])));
        Assert.Equal(mine, File.ReadAllText(Script));
        File.Delete(Script);
        string path = $"mod/{ModScripts.Folder}/{PlacedSounds.Generated}";
        Assert.True(ScriptImports.IsGenerated(path["mod/".Length..]));
        Assert.Contains("from the mod's maps' sounds", Assert.Single(ModFileChanges.Deleted(Project, [path]).Done));
        Assert.Contains("\"Horn\"", File.ReadAllText(Script));
        File.WriteAllText(PlacedSounds.Path(Project), "{}");
        Assert.Throws<InvalidOperationException>(() => PlacedSounds.Put(Project, Child, [Sound("Bell")]));
    }

    [Fact]
    public void GodotsDistancesBecomeLongshots()
    {
        Assert.Equal((4, 40), PlacedSounds.Distances(4, 40));
        // Godot's own first values have no end.
        Assert.Equal((10, 100), PlacedSounds.Distances(10, 0));
        // It ends before it would grow quieter, and the near end is always nearer than the far one.
        var (near, far) = PlacedSounds.Distances(10, 5);
        Assert.Equal((4.5, 5), (near, far));
        Assert.Equal((1000, 10000), (Math.Round(PlacedSounds.Distances(1000, 0).Near), PlacedSounds.Distances(1000, 0).Far));
    }

    [Fact]
    public void AWavFileIsPlainOrIsMadeSo()
    {
        var sound = new OwnSound([[0, 0.5f, -1], [0, 0, 1]], 22050);
        byte[] made = WavFile.Make(sound);
        Assert.Equal(44 + 12, made.Length);
        Assert.True(WavFile.IsPlain(made));
        Assert.Equal(-32767, BitConverter.ToInt16(made, 44 + 8));
        made[20] = 2; // ADPCM
        Assert.False(WavFile.IsPlain(made));
        Assert.False(WavFile.IsPlain("RIFF"u8));
        Assert.False(WavFile.IsPlain("ID3"u8));
        Assert.Equal("sounds/maps/music/a.wav", PlacedSounds.InMod("res://music/a.mp3"));
    }

    [Fact]
    public void TheFilesAreInTheMod()
    {
        var dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(Project, "dump")));
        Directory.CreateDirectory(Path.Combine(Project, "sounds"));
        byte[] bell = WavFile.Make(new OwnSound([new float[100]], 48000));
        File.WriteAllBytes(Path.Combine(Project, "sounds", "bell.wav"), bell);
        File.WriteAllText(Path.Combine(Project, "sounds", "song.mp3"), "not imported");
        PlacedSounds.Put(Project, Child, [Sound("Bell", "res://sounds/bell.wav"), Sound("Again", "res://sounds/bell.wav"), Sound("Song", "res://sounds/song.mp3"), Sound("Gone")]);
        var mod = ModOverlay.Collect(dump, Project, LongshotManifest.Toml, "local/test");
        var (path, data) = Assert.Single(mod.Files, file => file.Path.StartsWith("sounds/", StringComparison.Ordinal));
        Assert.Equal("sounds/maps/sounds/bell.wav", path);
        Assert.Equal(bell, data);
        Assert.Contains(mod.Files, file => file.Path == $"{ModScripts.Folder}/{PlacedSounds.Generated}");
        Assert.Equal(["res://sounds/song.mp3: not heard in test-field: Godot has not imported it as a sound yet. Open the project in Godot once.",
            "res://sounds/bell.ogg: not heard in test-field: the file is not there."], mod.Warnings);
    }

    [LongshotFact]
    public void TheyPlayWhereTheyAreInLongshotsFakeGame()
    {
        PlacedSounds.Put(Project, Child, [Sound("Bell", "res://sounds/bell.wav"), Sound("Horn", "res://sounds/bell.wav") with { Starts = false, Loops = false }, Sound("Away", "res://sounds/bell.wav", "other-field")]);
        string entry = Path.Combine(ModOverlay.Path(Project), ModScripts.Entry);
        File.WriteAllText(entry, $$"""
            import { sounds } from "./{{PlacedSounds.Generated}}";
            import player from "longshot/player";
            import { update } from "longshot/game";
            let was = 0;
            update.on(() => {
              const x = player.state()?.position.x ?? 0;
              if (x !== was) { if (x === 1) sounds.play("Horn"); if (x === 2) sounds.stop("Horn"); if (x === 3) sounds.play("Nothing"); }
              was = x;
            });
            """ + "\n");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "plays with the map": { fake: true, run: async (game, assert) => {
                const to = async (x) => { game.setPlayer({ position: { x, y: 0, z: 0 } }); await game.frames(3); };
                game.enterMap("test-field");
                await to(0);
                assert.equal(game.audio.plays.length, 1);
                const bell = game.audio.plays[0];
                assert.equal(bell.sound, "sounds/maps/sounds/bell.wav");
                assert.equal(JSON.stringify(bell.at), JSON.stringify({ x: 3, y: 1, z: -2 }));
                assert.ok(bell.loop && bell.volume === 0.5, JSON.stringify(bell));
                // Two sounds of one file share it.
                await to(1);
                assert.equal(game.audio.voices.length, 2);
                assert.equal(game.audio.sounds.length, 1);
                await to(2);
                assert.equal(game.audio.voices.length, 1);
                await to(3);
                assert.ok(game.logs.some((l) => l.text === 'This map has no sound called "Nothing".'), JSON.stringify(game.logs));
                // It goes on past its end, and stops as the map is left.
                await game.frames(200);
                assert.equal(game.audio.voices.length, 1);
                game.enterMap("quiet-field");
                await to(0);
                assert.equal(game.audio.voices.length, 0);
                assert.equal(game.audio.sounds.length, 0);
                game.enterMap("other-field");
                await to(0);
                assert.equal(game.audio.voices.length, 1);
                assert.equal(game.audio.plays.length, 3);
              } },
            };
            """, more: mod =>
            {
                string file = Path.Combine(mod, PlacedSounds.InMod("res://sounds/bell.wav"));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, WavFile.Make(new OwnSound([new float[48000]], 48000)));
            });
    }
}

/// <summary>A sound put in a map in the editor: what the Inspector says of it, and what an export has of it.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class PlacedSoundsEditorTests : IDisposable
{
    readonly TempFolder _root = new("forge-placed-editor");

    public void Dispose() => _root.Dispose();

    /// <summary>A second of silence, as the frames of an .mp3 file are.</summary>
    static byte[] Mp3() => [.. Enumerable.Range(0, 40).SelectMany(_ => new byte[] { 0xFF, 0xFB, 0x90, 0x64 }.Concat(new byte[413]))];

    [GodotFact]
    public async Task ASoundOfAMapIsInTheMod()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project"), mods = Path.Combine(_root.Path, "mods");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, ["Banc/HyruleField/HyruleField_Child_Static.bcett.byml"], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(project);
        Directory.CreateDirectory(Path.Combine(project, "sounds"));
        File.WriteAllBytes(Path.Combine(project, "sounds", "bell.wav"), WavFile.Make(new OwnSound([new float[24000]], 48000)));
        File.WriteAllBytes(Path.Combine(project, "sounds", "song.mp3"), Mp3());
        GodotRun.AddPlugin(project, "placed_check", ModFilesDockTests.Shared.Replace("__PROJECT__", project.Replace('\\', '/')) + Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/placed_check/plugin.cfg\""));
        string said = await GodotRun.Checks(project, "FILES");
        Assert.Contains("the end", said);
        Assert.DoesNotContain("Exception", said);

        // Saving the map kept them.
        var sounds = PlacedSounds.Read(project).OrderBy(sound => sound.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(["Bell", "Song"], sounds.Select(sound => sound.Name));
        Assert.Equal(new PlacedSound("Bell", "HyruleField_Child", 10, 2, -20, "res://sounds/bell.wav", 0.5012, 1.5, 4, 40, false, true, 0.5), sounds[0]);
        Assert.Equal((11, false), (sounds[1].X, sounds[1].Starts));

        // As maps that were changed outside the editor: the export looks again, and makes what the game's scripts cannot read.
        File.Delete(PlacedSounds.Path(project));
        said = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/placed");
        Assert.Equal(2, PlacedSounds.Read(project).Count);
        string mod = Path.Combine(mods, "placed");
        Assert.Contains("\"Bell\"", File.ReadAllText(Path.Combine(mod, "src", PlacedSounds.Generated)));
        Assert.Equal(File.ReadAllBytes(Path.Combine(project, "sounds", "bell.wav")), File.ReadAllBytes(Path.Combine(mod, "sounds", "maps", "sounds", "bell.wav")));
        byte[] made = File.ReadAllBytes(Path.Combine(mod, "sounds", "maps", "sounds", "song.wav"));
        Assert.True(WavFile.IsPlain(made));
        Assert.InRange(made.Length, 2 * 40000, 4 * 50000);
        Assert.DoesNotContain("not heard", said);
        Assert.DoesNotContain("Sounds/", said);
    }

    const string Check = """

        func panel():
        	for node in walk(EditorInterface.get_inspector()):
        		if node.name == "PlacedSound" and not node.is_queued_for_deletion():
        			return node
        	return null

        func set_undone(object, property, value):
        	var undo_redo = get_undo_redo()
        	undo_redo.create_action("Set " + property)
        	undo_redo.add_do_property(object, property, value)
        	undo_redo.add_undo_property(object, property, object.get(property))
        	undo_redo.commit_action()
        	await wait(10)

        func run():
        	EditorInterface.open_scene_from_path("res://maps/child/HyruleField.tscn")
        	await wait(30)
        	var root = EditorInterface.get_edited_scene_root()
        	for button in EditorInterface.get_base_control().find_children("Add Sound", "Button", true, false):
        		button.pressed.emit()
        	await wait(10)
        	var bell = EditorInterface.get_selection().get_selected_nodes()[0]
        	expect("it is no sound of Godot's", bell is AudioStreamPlayer3D and bell.owner == root and bell.autoplay)
        	EditorInterface.edit_node(bell)
        	await wait(10)
        	expect("nothing says that it has no sound", says(panel(), "Drag one of your files onto Stream"))
        	await set_undone(bell, "stream", load("res://sounds/bell.wav"))
        	expect("it is not said when it plays", says(panel(), "once from when the map opens"))
        	expect("it is not said how far it is heard", says(panel(), "silent from 40 m"))
        	expect("it is not said that it is unseen", says(panel(), "Preview"))
        	expect("something is not in the game", not says(panel(), "Only in Godot"))
        	await set_undone(bell, "doppler_tracking", AudioStreamPlayer3D.DOPPLER_TRACKING_IDLE_STEP)
        	await set_undone(bell, "panning_strength", 0.5)
        	expect("what is not in the game is not said", says(panel(), "Doppler, Panning Strength"))
        	await set_undone(bell, "autoplay", false)
        	expect("it is not said how it is played", says(panel(), "sounds.play(\"New sound\")"))
        	await set_undone(bell, "autoplay", true)
        	bell.name = "Bell"
        	bell.position = Vector3(10, 2, -20)
        	bell.volume_db = -6
        	bell.pitch_scale = 1.5
        	var song = AudioStreamPlayer3D.new()
        	song.name = "Song"
        	song.stream = load("res://sounds/song.mp3")
        	bell.add_child(song)
        	song.owner = root
        	song.position = Vector3(1, 0, 0)
        	EditorInterface.save_scene()
        	await wait(10)
        	print("the end")
        """;
}
