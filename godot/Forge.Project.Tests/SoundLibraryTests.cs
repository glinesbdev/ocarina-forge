using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The game's music and long sounds in the Game Library.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class SoundLibraryTests : IDisposable
{
    readonly TempFolder _root = new("forge-sound-library");
    readonly string _dump;

    public SoundLibraryTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticMusic.Add(_dump);
        SyntheticMusic.AddMaps(_dump);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void MusicComesFirstThenTheSoundsWithWhoPlaysThemAndNoVoices()
    {
        var dump = DumpFolder.Open(_dump);
        var all = SoundLibrary.Of(dump);
        Assert.Same(all, SoundLibrary.Of(dump));
        // Each stream is in one place, but for those of several pieces.
        Assert.Equal(SoundLibrary.Music, all[0].Group);
        Assert.DoesNotContain(all, sound => sound.Name.StartsWith("NV_"));
        var plain = all.Single(sound => sound.Name == "BGM_Plain");
        Assert.Equal(3, plain.Parts.Count);
        Assert.StartsWith("Heard in Hills (child) and Hyrule Field (child)", plain.Where);
        Assert.Equal((SoundLibrary.Music, ""), all.Where(sound => sound.Name == "BGM_Lost").Select(sound => (sound.Group, sound.Where)).Single());
        var cry = all.Single(sound => sound.Name == "SE_Enemy_Bat_Cry_01");
        Assert.Equal(("Enemies", "Enemy Bat Cry 1", "Played by Enemy_Bat, the event Chest_Opened"), (cry.Group, cry.Words, cry.Where));
        Assert.Equal("Others", all.Single(sound => sound.Name == "SE_Odd_01").Group);
        Assert.DoesNotContain(all, sound => sound.Name == "BGM_Silence");

        List<string> Find(params string[] words) => [.. all.Where(sound => sound.Has(words)).Select(sound => sound.Name)];
        // By what it is heard in too, and every word counts.
        Assert.Contains("BGM_Plain", Find("hills"));
        Assert.Equal(["SE_Enemy_Bat_Cry_01"], Find("bat", "cry"));
        Assert.Empty(Find("bat", "hills"));
    }

    [GodotFact]
    public async Task ThePageListsPlaysAndReplacesThem()
    {
        string project = Path.Combine(_root.Path, "project");
        Assert.Equal(0, GodotRun.Forge("new", _dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", "Banc/HyruleField/HyruleField_Child_Static.bcett.byml"));
        Directory.CreateDirectory(Path.Combine(project, "music"));
        File.WriteAllBytes(Path.Combine(project, "music", "mine.wav"), SyntheticMusic.Wav(44100, 44100, 440, 660));
        GodotRun.AddPlugin(project, "sounds_check", ModFilesDockTests.Shared.Replace("__PROJECT__", project.Replace('\\', '/')) + Check);
        string shell = Path.Combine(project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/sounds_check/plugin.cfg\""));

        string log = await GodotRun.Checks(project, "FILES");

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
        Assert.Equal("BGM_Shop", Assert.Single(OwnMusic.Choices(project)).Key);
    }

    const string Check = """

        var page
        var list

        func search(text):
        	var box = page.get_parent().get_parent().get_parent().get_node("Search")
        	box.text = text
        	box.text_changed.emit(text)
        	await wait(5)

        # The line whose text begins so, opened down to it.
        func line(text, under = null):
        	for item in (list.get_root() if under == null else under).get_children():
        		if item.get_text(0).begins_with(text):
        			return item
        		var found = line(text, item)
        		if found != null:
        			return found
        	return null

        func pick(text):
        	var item = line(text)
        	if item == null:
        		fail("no line " + text)
        		return null
        	item.select(0)
        	await wait(10)
        	return item

        func panel():
        	for child in page.get_children():
        		if child.name.begins_with("Sound") and not child.is_queued_for_deletion():
        			return child
        	return null

        func run():
        	page = EditorInterface.get_base_control().find_child("SoundLibrary*", true, false)
        	for node in walk(EditorInterface.get_base_control()):
        		if node is VBoxContainer and node.name == "Sounds":
        			page = node
        	expect("there is no page", page != null)
        	page.get_parent().get_parent().current_tab = 3
        	list = page.get_node("List")
        	for i in 200:
        		await wait(2)
        		if list.get_root() != null:
        			break
        	expect("the music is not first", list.get_root().get_child(0).get_text(0).begins_with("Music ("))
        	var enemies = line("Enemies (1)")
        	expect("the sounds are listed before they are looked at", enemies != null and enemies.collapsed and line("Enemy Bat Cry 1") == null)
        	enemies.collapsed = false
        	await wait(3)
        	expect("a group does not open", line("Enemy Bat Cry 1") != null)

        	expect("the names leave room for a mark that none has", not list.is_column_expanding(1))
        	await search("bat cry")
        	expect("the search does not find it", line("Enemy Bat Cry 1") != null and line("Music (") == null)
        	await pick("Enemy Bat Cry 1")
        	expect("who plays it is not said", says(panel(), "Played by Enemy_Bat, the event Chest_Opened."))
        	list.item_activated.emit()
        	var player = null
        	for i in 100:
        		await wait(2)
        		player = get_tree().root.find_child("ForgeMusicListener", true, false)
        		if player != null and player.playing:
        			break
        	expect("nothing is heard", player != null and player.playing)
        	list.item_activated.emit()
        	await wait(5)
        	expect("it goes on", not player.playing)

        	await search("voice of nobody")
        	expect("nothing says that nothing is found", says(page, "Voices are not listed"))
        	await search("")
        	var shop = await pick("Play")
        	var picker = null
        	for node in walk(panel()):
        		if node.is_class("EditorResourcePicker"):
        			picker = node
        	picker.resource_changed.emit(load("res://music/mine.wav"))
        	await noticed()
        	expect("the list does not show whose it is", shop.get_text(1) == "mine.wav" and line("Shop").get_text(1) == "mine.wav")
        	expect("whose it is has no room", list.is_column_expanding(1))
        	await wait(100)
        	print("the end")
        """;
}
