using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A map's music in the Inspector of its scene, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class MapMusicEditorTests : IDisposable
{
    readonly TempFolder _root = new("forge-map-music");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AMapsMusicIsHeardChangedAndUndoneInTheInspector()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticMusic.Add(dump);
        SyntheticMusic.AddMaps(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", "Banc/HyruleField/HyruleField_Child_Static.bcett.byml"));
        Directory.CreateDirectory(Path.Combine(Project, "music"));
        File.WriteAllBytes(Path.Combine(Project, "music", "mine.wav"), SyntheticMusic.Wav(44100, 44100, 440, 660));
        Directory.CreateDirectory(Path.Combine(Project, "maps", "child"));
        File.WriteAllText(Path.Combine(Project, "maps", "child", "HyruleField.tscn"),
            "[gd_scene format=3]\n\n[node name=\"HyruleField\" type=\"Node3D\"]\nmetadata/ocarina_banc = \"Banc/HyruleField/HyruleField_Child_Static.bcett.byml\"\n");
        GodotRun.AddPlugin(Project, "music_check", ModFilesDockTests.Shared.Replace("__PROJECT__", Project.Replace('\\', '/')) + Check);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/music_check/plugin.cfg\""));

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
        Assert.Equal("Town_Child", OwnMusic.Maps(Project)["HyruleField_Child"]);
        Assert.Equal("res://music/mine.wav", Assert.Single(OwnMusic.Choices(Project)).Value);
        // It was made as it was chosen.
        Assert.Single(Directory.GetFiles(Path.Combine(Project, ".ocarina", "music"), "*.bwav"));
    }

    const string Check = """

        const LIST = "res://mod/.music/main.json"

        func inspector():
        	return EditorInterface.get_inspector()

        func panel():
        	for node in walk(inspector()):
        		if node.name == "MapMusic":
        			return node
        	return null

        func property(label):
        	for node in walk(panel()):
        		if node is EditorProperty and node.label == label:
        			return node
        	fail("no row " + label)
        	return null

        func part(node, type):
        	for found in walk(node):
        		if found.is_class(type):
        			return found
        	fail("no %s in %s" % [type, node])
        	return null

        func sounds_like(name):
        	var box = part(property("Sounds like"), "LineEdit")
        	box.text = name
        	box.text_submitted.emit(name)
        	await wait(10)

        func undo():
        	var undo_redo = get_undo_redo()
        	undo_redo.get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY).undo()
        	await wait(10)

        func listen(node):
        	for found in walk(node.get_parent()):
        		if found.name == "Listen":
        			return found
        	fail("no Listen")
        	return null

        func run():
        	EditorInterface.open_scene_from_path("res://maps/child/HyruleField.tscn")
        	await wait(30)
        	var root = EditorInterface.get_edited_scene_root()
        	EditorInterface.edit_node(root)
        	for i in 200:
        		await wait(2)
        		if panel() != null and says(panel(), "in 3 parts"):
        			break
        	expect("the piece is not said", says(panel(), "Plain, in 3 parts."))
        	for button in walk(panel()).filter(func(node): return node.name == "Listen"):
        		expect("a button to listen is as high as the text beside it", button.size_flags_vertical == Control.SIZE_SHRINK_BEGIN)
        	expect("the areas of the map it is not of are shown", not says(panel(), "Music in its areas"))

        	# Listening, and stopping.
        	listen(property("Day 1")).pressed.emit()
        	var player = null
        	for i in 100:
        		await wait(2)
        		player = get_tree().root.find_child("ForgeMusicListener", true, false)
        		if player != null and player.playing:
        			break
        	expect("nothing is heard", player != null and player.playing)
        	expect("the button does not stop it", listen(property("Day 1")).tooltip_text == "Stop")
        	listen(property("Day 1")).pressed.emit()
        	await wait(5)
        	expect("it goes on", not player.playing and listen(property("Day 1")).tooltip_text != "Stop")

        	# Another map's.
        	await sounds_like("Hillz")
        	expect("a map there is none of is taken", says(panel(), "no map called Hillz") and not FileAccess.file_exists(LIST))
        	await sounds_like("Town_Child")
        	expect("the choice is not kept", text_of(LIST).contains("\"HyruleField_Child\": \"Town_Child\""))
        	expect("the other map's music is not told", says(panel(), "Town_Child has no music for the whole map."))
        	await undo()
        	expect("the undo leaves it", not FileAccess.file_exists(LIST) and says(panel(), "in 3 parts"))

        	# A sound of the author's.
        	var picker = part(property("Day 1"), "EditorResourcePicker")
        	picker.resource_changed.emit(AudioStreamWAV.new())
        	await wait(10)
        	expect("a sound of no file is taken", says(panel(), "Choose a sound file of your project") and not FileAccess.file_exists(LIST))
        	picker = part(property("Shop"), "EditorResourcePicker")
        	picker.resource_changed.emit(load("res://music/mine.wav"))
        	await wait(10)
        	expect("the sound is not kept", text_of(LIST).contains("\"BGM_Shop\": \"res://music/mine.wav\""))
        	expect("it is not said that it ends", says(panel(), "mine.wav is played once"))
        	await undo()
        	expect("the undo leaves the sound", not FileAccess.file_exists(LIST))
        	picker = part(property("Shop"), "EditorResourcePicker")
        	picker.resource_changed.emit(load("res://music/mine.wav"))
        	await wait(10)
        	await sounds_like("Town_Child")
        	await wait(100)
        	print("the end")
        """;
}
