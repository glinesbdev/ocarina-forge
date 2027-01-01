using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Making a quest in FileSystem and the Inspector, and moving it on in the Forge tab, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Quests")]
public sealed class OwnQuestEditorTests : IDisposable
{
    readonly TempFolder _root = new("forge-quest-tab");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AQuestIsMadeWrittenUndoneMovedOnRenamedAndDeleted()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticQuests.Add(dump);
        SyntheticItems.Write(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", SyntheticTalks.Map));
        OwnItems.Set(Project, "Hat", OwnItems.From, SyntheticItems.Stone);
        OwnTalks.Save(Project, "Wren", OwnTalk.New());
        string shared = OwnTalkWorkspaceTests.Check;
        GodotRun.AddPlugin(Project, "quest_check", ModFilesDockTests.Shared.Replace("__PROJECT__", Project.Replace('\\', '/'))
            + shared[..shared.IndexOf("func run", StringComparison.Ordinal)] + Check);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/quest_check/plugin.cfg\""));

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
        // What was made is what an export takes, until the quest was deleted.
        var talk = OwnTalks.Read(Project, "Wren");
        Assert.Equal([TalkDo.If, TalkDo.Say, TalkDo.Quest, TalkDo.Give], talk.All().Select(step => step.Do));
        Assert.All(talk.All().Where(step => step.Quest is not null), step => Assert.Equal("Hat", step.Quest));
        Assert.Contains(OwnTalkCheck.Problems(talk, TalkWorld.Of(Project, DumpFolder.Open(dump))), problem => problem.Text.Contains("no quest called Hat"));
    }

    const string Check = """
        const FILE = "res://mod/quests/TheLostHat.json"

        func quest(path = FILE):
        	return JSON.parse_string(text_of(path))

        func inspector():
        	return EditorInterface.get_inspector()

        func section(title):
        	for node in walk(inspector()):
        		if node is FoldableContainer and node.title == title:
        			return node
        	return null

        # The text box of a row, in a section.
        func row(title, label):
        	if section(title) == null:
        		fail("the Inspector has no section " + title)
        		return null
        	for node in walk(section(title)):
        		if node is EditorProperty and node.label == label:
        			for part in walk(node):
        				if part is LineEdit or part is TextEdit or part is CheckBox or part is OptionButton:
        					return part
        	fail("%s has no row %s" % [title, label])
        	return null

        # Types a text letter by letter, as an author does.
        func type(title, label, text):
        	row(title, label).grab_focus()
        	row(title, label).text = ""
        	for letter in text:
        		var field = row(title, label)
        		expect("the keyboard left %s at \"%s\"" % [label, field.text], field.has_focus())
        		if field is TextEdit:
        			field.insert_text_at_caret(letter)
        		else:
        			field.insert_text_at_caret(letter)
        			field.text_changed.emit(field.text)
        		await wait(3)

        func tick(point):
        	EditorInterface.edit_node(point)
        	await wait(10)
        	expect("the tick is on already", not row("New game", "A new game starts here").button_pressed)
        	row("New game", "A new game starts here").button_pressed = true
        	row("New game", "A new game starts here").pressed.emit()
        	await wait(10)

        func choose_in(title, line):
        	for node in walk(section(title)):
        		if node is MenuButton:
        			for i in node.get_popup().item_count:
        				if node.get_popup().get_item_text(i) == line:
        					node.get_popup().index_pressed.emit(i)
        					await wait(6)
        					return
        	fail("%s has no %s" % [title, line])

        func run():
        	# Create New, on the project's own folder: the menu's entry opens the dialog.
        	await menu("res://mod/", "Create")
        	var made = false
        	for popup in walk(get_tree().root):
        		if popup is PopupMenu:
        			for i in popup.item_count:
        				if popup.get_item_text(i) == "Quest..." and not made:
        					made = true
        					popup.id_pressed.emit(popup.get_item_id(i))
        	for popup in open_menus():
        		popup.hide()
        	await wait(10)
        	var ask = null
        	for node in walk(EditorInterface.get_base_control()):
        		if node is ConfirmationDialog and node.name == "NewQuest":
        			ask = node
        	expect("Create New has no Quest", made)
        	expect("its Quest asks for nothing", ask != null)
        	if ask == null:
        		return
        	expect("a quest of no title can be made", ask.get_ok_button().disabled)
        	var title = walk(ask).filter(func(node): return node is LineEdit)[0]
        	title.text = "The Lost Hat"
        	title.text_changed.emit("The Lost Hat")
        	expect("the dialog does not say what it makes", says(ask, "mod/quests/TheLostHat.json"))
        	ask.get_ok_button().pressed.emit()
        	await wait(40)
        	expect("no file was made", FileAccess.file_exists(FILE) and quest().title == "The Lost Hat" and quest().key.begins_with("SubEvent_F"))
        	expect("no script was made", text_of("res://mod/src/main.ts").contains("quests.generated"))
        	await bring_up("Inspector")
        	await wait(10)
        	expect("the Inspector does not show it", section("Quest") != null and section("Step 1") != null and section("When it is done") != null)
        	expect("nothing says that nothing moves it", says(inspector(), "Nothing moves it yet"))
        	expect("it has the button of a file with an editor", not says(inspector(), "Open in"))
        	var history = EditorInterface.get_editor_undo_redo().get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)

        	# A second step. Its first text names it once it is all typed, and what it lacks goes from beside it.
        	await choose_in("Step 1", "Add a step below it")
        	expect("no step was added", quest().steps.size() == 2 and section("Step 2") != null)
        	expect("nothing says what it lacks", says(section("Step 2"), "Write what the log says at this step") and says(section("Step 2"), "Write what Link is to do next"))
        	await type("Step 2", "What has happened", "The hat is found.")
        	expect("the text is not kept: %s" % quest().steps[1], quest().steps[1].text == "The hat is found." and quest().steps[1].id == "TheHatIsFound")
        	expect("it is still said to lack a text", not says(section("Step 2"), "Write what the log says"))
        	await type("Step 2", "What to do next", "Bring it back.")
        	await type("Step 2", "What has happened", "You have it.")
        	expect("the id does not stay: %s" % quest().steps[1], quest().steps[1].text == "You have it." and quest().steps[1].id == "TheHatIsFound" and quest().steps[1].next == "Bring it back.")
        	history.undo()
        	await wait(6)
        	expect("undo does not bring the text back: %s" % quest().steps[1], quest().steps[1].text == "The hat is found." and row("Step 2", "What has happened").text == "The hat is found.")
        	history.redo()
        	await wait(6)
        	expect("redo does not either", quest().steps[1].text == "You have it.")

        	# Moved, removed, brought back.
        	await choose_in("Step 2", "Move it up")
        	expect("the step does not move", quest().steps[0].id == "TheHatIsFound" and row("Step 1", "What has happened").text == "You have it.")
        	history.undo()
        	await wait(6)
        	await choose_in("Step 1", "Remove it")
        	expect("the step is not removed", quest().steps.size() == 1 and section("Step 2") == null)
        	history.undo()
        	await wait(6)
        	expect("undo does not bring it back", quest().steps.size() == 2 and quest().steps[0].id == "Begin")

        	# The rest of its rows.
        	row("Quest", "In the log from the start").button_pressed = true
        	row("Quest", "In the log from the start").pressed.emit()
        	await wait(6)
        	expect("the tick is not kept", quest().get("fromStart") == true)
        	var kind = row("Quest", "Kind")
        	kind.item_selected.emit(1)
        	await wait(6)
        	expect("the kind is not kept: " + quest().kind, quest().kind == "main")
        	await type("When it is done", "What the log says", "All is well.")
        	expect("the end is not kept", quest()["end"] == "All is well.")
        	await noticed()

        	# A conversation goes by it and moves it on.
        	tab().OpenTalk("Wren")
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(10)
        	await add("OwnCard1", 2)
        	await pick("GoesBy", "The hour of the day")
        	await pick("Until", "20:00")
        	expect("the hours are not kept: %s" % talk("Wren"), talk("Wren").steps[0].from == 6 and talk("Wren").steps[0].until == 20 and not talk("Wren").steps[0].has("flag") and problem() == "")
        	expect("the card does not say the hours", says(dialog(), "Is it between 6:00 and 20:00?"))
        	await pick("Until", "6:00")
        	expect("the same hour twice is no problem: " + problem(), problem().contains("Both hours are the same"))
        	await pick("GoesBy", "Where one of your quests is")
        	expect("a quest has hours: %s" % talk("Wren"), not talk("Wren").steps[0].has("from") and not talk("Wren").steps[0].has("until"))
        	expect("the only quest is not chosen: %s" % talk("Wren"), talk("Wren").steps[0].quest == "TheLostHat" and not talk("Wren").steps[0].has("flag"))
        	expect("a step to choose is no problem: " + problem(), problem().contains("Choose a step of the quest"))
        	await pick("Step", "2: TheHatIsFound")
        	expect("the step is not kept: %s" % talk("Wren"), talk("Wren").steps[0].step == "TheHatIsFound" and problem() == "")
        	expect("the card does not say it", says(dialog(), "Is TheLostHat at TheHatIsFound?"))
        	await pick("When", "done")
        	expect("a quest that is done has a step: %s" % talk("Wren"), talk("Wren").steps[0]["when"] == "done" and not talk("Wren").steps[0].has("step") and not shown("Step"))
        	await press("Undo")
        	expect("undo does not bring the step back", talk("Wren").steps[0].step == "TheHatIsFound" and shown("Step"))
        	await add("OwnEnd", 9)
        	expect("the new step is no quest's: %s" % talk("Wren"), talk("Wren").steps[-1].do == "quest")
        	expect("no quest is no problem: " + problem(), problem().contains("Choose which of the mod's quests"))
        	await pick("Quest", "TheLostHat: The Lost Hat")
        	expect("it does not go to the first step: %s" % talk("Wren").steps[-1], talk("Wren").steps[-1].step == "Begin")
        	await pick("Step", "Done")
        	expect("it does not end: %s" % talk("Wren").steps[-1], not talk("Wren").steps[-1].has("step") and problem() == "" and says(dialog(), "TheLostHat → done"))
        	await add("OwnEnd", 5)
        	await fill("Item", ":Cap")
        	expect("an item the mod does not have is good: " + problem(), problem().contains("your project has no item Cap"))
        	await fill("Item", ":Hat")
        	expect("the mod's item is not good: " + problem(), problem() == "")

        	# Renamed in FileSystem: the conversation follows. A step that is taken out is said there at once.
        	await rename(FILE, "Hat.json")
        	await noticed()
        	expect("the conversation does not follow: %s" % talk("Wren"), talk("Wren").steps[0].quest == "Hat")
        	await double_click("res://mod/quests/Hat.json")
        	await bring_up("Inspector")
        	expect("the Inspector does not say who names it", says(inspector(), "Named by mod/talks/Wren.json"))
        	expect("it leaves the tab for " + screen(), screen() == "Dialog")
        	await click(talk("Wren").steps[0].id)
        	await choose_in("Step 2", "Remove it")
        	await noticed()
        	expect("the step that is gone is not said: " + problem(), problem().contains("has no step TheHatIsFound any more"))
        	history.undo()
        	await noticed()
        	expect("it is said of one that is back: " + problem(), problem() == "")
        	await menu("res://mod/quests/Hat.json", "Delete")
        	for node in walk(EditorInterface.get_file_system_dock()):
        		if node is ConfirmationDialog and node.visible:
        			node.get_ok_button().pressed.emit()
        	await wait(30)
        	var said = ""
        	for node in walk(get_tree().root):
        		if node is AcceptDialog and node.visible:
        			said += node.dialog_text
        	expect("the file is still there", not FileAccess.file_exists("res://mod/quests/Hat.json"))
        	expect("nobody says who still asks for it: " + said, said.contains("mod/talks/Wren.json still asks for it") or told("still asks for it"))

        	# Where a new game starts is a tick on a map's start point, and there is one for the project.
        	EditorInterface.open_scene_from_path("res://maps/child/Field.tscn")
        	await wait(20)
        	var open_map = EditorInterface.get_edited_scene_root()
        	var points = ["Gate", "Well"].map(func(name):
        		var marker = Marker3D.new()
        		marker.name = "Start_" + name
        		marker.set_meta("ocarina_marker", "start")
        		open_map.add_child(marker)
        		marker.owner = open_map
        		return marker)
        	const PLACE = "res://mod/new-game.json"
        	await tick(points[0])
        	expect("the place is not kept", quest(PLACE) == {"map": "Field_Child", "start": "Gate"})
        	expect("no script asks for it", text_of("res://mod/src/main.ts").contains("new-game.generated"))
        	await tick(points[1])
        	expect("the other point is not taken", quest(PLACE).start == "Well")
        	history.undo()
        	await wait(6)
        	expect("undo does not bring the first one back: %s" % text_of(PLACE), quest(PLACE).start == "Gate" and not row("New game", "A new game starts here").button_pressed)
        	expect("nothing says where it starts", says(inspector(), "It starts at Gate in Field_Child now."))
        	history.undo()
        	await wait(6)
        	expect("undo does not go back to the game's own", quest(PLACE) == {})
        	print("FILES the end")

        """;
}
