using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Making a conversation of the author's own in the Forge tab and in FileSystem, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Dialogue")]
public sealed class OwnTalkWorkspaceTests : IDisposable
{
    readonly TempFolder _root = new("forge-talk-tab");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    /// <summary>A project with the real add-ons.</summary>
    /// <returns>The dump it is of.</returns>
    string Make()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", SyntheticTalks.Map));
        return dump;
    }

    async Task<string> Run(string check)
    {
        GodotRun.AddPlugin(Project, "talk_check", ModFilesDockTests.Shared.Replace("__PROJECT__", Project.Replace('\\', '/')) + check);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        Assert.Contains(last, settings);
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/talk_check/plugin.cfg\""));
        return await GodotRun.Checks(Project, "FILES");
    }

    [GodotFact]
    public async Task OpeningOneAfterAnotherChangesNoneOfThem()
    {
        Make();
        foreach (var (id, who, words) in new[] { ("Fern", "Fern", "I lost my sword."), ("Hello", "Some rando", "What are you doing here?"), ("Voice", "A voice", "Boo.") })
            OwnTalks.Save(Project, id, new OwnTalk { Speaker = who, Steps = [new TalkStep { Id = 1, Do = TalkDo.Say, Text = words, Speaker = who + "?" }] });

        string log = await Run(Check[..Check.IndexOf("func run", StringComparison.Ordinal)] + """
            const NAMES = ["Fern", "Hello", "Voice"]

            # The Inspector's own button to save the file it shows.
            func press_save():
            	for node in walk(EditorInterface.get_base_control()):
            		if node is MenuButton and node.tooltip_text.begins_with("Save the currently edited resource"):
            			expect("the button saves nothing", not node.disabled and node.get_popup().get_item_text(0) == "Save")
            			node.get_popup().id_pressed.emit(node.get_popup().get_item_id(0))
            			await wait(20)
            			return
            	fail("the Inspector has no button to save")

            func texts():
            	return NAMES.map(func(id): return text_of("res://mod/talks/%s.json" % id))

            func run():
            	EditorInterface.set_main_screen_editor("Forge")
            	await wait(20)
            	var was = texts()
            	for id in ["Hello", "Voice", "Fern", "Voice", "Hello"]:
            		tab().OpenTalk(id)
            		await wait(10)
            		expect("%s does not show its own words" % id, part("Text").text == talk(id).steps[0].text)
            		expect("opening %s changed one: %s" % [id, texts()], texts() == was)

            	# What is typed goes to the one it was typed in, also when another is opened from the field.
            	part("Text").grab_focus()
            	part("Text").text = "Who said you could come here?"
            	tab().OpenTalk("Voice")
            	await wait(10)
            	expect("what was typed is lost", talk("Hello").steps[0].text == "Who said you could come here?")
            	expect("it went to another too: " + str(texts()), texts()[0] == was[0] and texts()[2] == was[2])

            	# One of the game's in between.
            	tab().OpenFlow("Test", "Free")
            	await wait(10)
            	tab().OpenTalk("Fern")
            	await wait(10)
            	expect("another was changed by way of the game's: " + str(texts()), texts()[0] == was[0] and texts()[2] == was[2])

            	# Opened from FileSystem, Godot has a copy of its own, which the Inspector's button saves.
            	await double_click("res://mod/talks/Fern.json")
            	expect("the file does not open", screen() == "Dialog" and shown("OwnTalk"))
            	await fill("Text", "I lost my shield.")
            	await noticed()
            	var written = text_of("res://mod/talks/Fern.json")
            	expect("the Inspector does not show it", EditorInterface.get_inspector().get_edited_object().resource_path == "res://mod/talks/Fern.json")
            	await press_save()
            	expect("Godot wrote over it: " + text_of("res://mod/talks/Fern.json"), written.contains("shield") and text_of("res://mod/talks/Fern.json") == written)
            	print("FILES the end")

            """);

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
    }

    [GodotFact]
    public async Task AConversationIsMadeChangedUndoneRenamedAndDeleted()
    {
        string dump = Make();
        ProjectFlags.Put(Project, new ProjectFlag("Helped"));
        Cutscenes.Save(Project, [new Cutscene("View", "", false, true, [new CutShot(1, new CutView(new CutPoint(0, 1, 2), new CutPoint(0, 1, 0)))])]);
        OwnActors.Set(Project, "Robin", OwnActors.From, SyntheticTalks.Who);
        OwnActors.Set(Project, "Robin", OwnActors.Talk, "LostSword");

        string log = await Run(Check);

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
        // What the tab made is what an export takes.
        var talk = OwnTalks.Read(Project, "Kept");
        Assert.Empty(OwnTalkCheck.Problems(talk, TalkWorld.Of(Project, DumpFolder.Open(dump))));
        Assert.Equal(["Field_Child"], talk.Maps);
        Assert.Equal([SyntheticTalks.Who], talk.Characters);
        Assert.Equal([TalkDo.Say, TalkDo.Ask, TalkDo.Set, TalkDo.Give, TalkDo.Say, TalkDo.Cutscene], talk.All().Select(step => step.Do));
        Assert.Equal(["Yes, of course", "No"], talk.All().First(step => step.Do == TalkDo.Ask).Answers!.Select(answer => answer.Text));
    }

    internal const string Check = """
        func tab():
        	return EditorInterface.get_editor_main_screen().get_node("Forge")

        func dialog():
        	return tab().get_node("View/Pages/Dialog")

        # The names in the list of open documents.
        func documents():
        	var list = part("DocumentList", tab())
        	return range(list.item_count).map(func(i): return list.get_item_text(i))

        func part(name, root = null):
        	for node in walk(dialog() if root == null else root):
        		if str(node.name) == name and (not node is Control or node.is_visible_in_tree()):
        			return node
        	fail("the tab has no " + name)
        	return null

        func shown(name):
        	return walk(dialog()).any(func(node): return str(node.name) == name and node is Control and node.is_visible_in_tree())

        func talk(id = "LostSword"):
        	return JSON.parse_string(text_of("res://mod/talks/%s.json" % id))

        func click(step, button = MOUSE_BUTTON_LEFT, twice = false):
        	var event = InputEventMouseButton.new()
        	event.button_index = button
        	event.pressed = true
        	event.double_click = twice
        	part("OwnCard%d" % step).gui_input.emit(event)
        	await wait(6)

        # The + right above a card.
        func plus(card):
        	var box = part(card).get_parent()
        	for node in box.get_children():
        		if node is MenuButton:
        			return node
        	fail("no + above " + card)

        func add(card, kind):
        	plus(card).get_popup().id_pressed.emit(kind)
        	await wait(6)

        func fill(name, text):
        	var field = null
        	for node in walk(dialog()):
        		if str(node.name) == name and (node is LineEdit or node is TextEdit) and node.is_visible_in_tree():
        			field = node
        	if field == null:
        		fail("the tab has no field " + name)
        		return
        	field.grab_focus()
        	field.text = text
        	if field is LineEdit:
        		field.text_submitted.emit(text)
        	else:
        		field.release_focus()
        	await wait(6)

        func press(name):
        	part(name).pressed.emit()
        	await wait(6)

        func pick(name, text):
        	var field = part(name)
        	for i in field.item_count:
        		if field.get_item_text(i).begins_with(text):
        			field.select(i)
        			field.item_selected.emit(i)
        			await wait(6)
        			return
        	fail("%s offers no %s" % [name, text])

        func problem():
        	return part("Problems", part("OwnStep")).text if shown("Problems") else ""

        func status(text):
        	return says(dialog(), text)

        func run():
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)

        	# A new one, by its name.
        	part("NewConversation", tab()).pressed.emit()
        	await wait(6)
        	var ask = null
        	for node in walk(EditorInterface.get_base_control()):
        		if node is ConfirmationDialog and node.name == "NewConversation":
        			ask = node
        	expect("a name of nothing can be made", ask.get_ok_button().disabled)
        	var name = walk(ask).filter(func(node): return node is LineEdit)[0]
        	name.text = "lost sword"
        	name.text_changed.emit("lost sword")
        	expect("the dialog does not say what it makes", says(ask, "mod/talks/LostSword.json"))
        	ask.get_ok_button().pressed.emit()
        	await wait(40)
        	expect("no file was made", FileAccess.file_exists("res://mod/talks/LostSword.json"))
        	expect("the Forge tab does not show it", screen() == "Dialog" and says(dialog(), "Hello there!"))
        	expect("it is not listed: %s" % [documents()], documents() == ["LostSword"] and part("DocumentList", tab()).is_selected(0))
        	expect("the game's fields still show", not shown("SelectedCard") and not shown("Result"))
        	expect("a script that starts it was not made", FileAccess.file_exists("res://mod/src/talks.generated.ts") and text_of("res://mod/src/main.ts").contains("talks.generated"))
        	await get_tree().create_timer(3).timeout

        	# What is typed is written as the field is left, and shown on the card.
        	await fill("Text", "I lost my sword.\n\nIt was a very good one, and I would give a great deal to have it back here with me again.")
        	expect("the text is not written: " + str(talk()), talk().steps[0].text.begins_with("I lost my sword."))
        	expect("the boxes are not counted", part("Boxes").text.begins_with("2 boxes"))
        	part("Text").text = ""
        	part("Text").text_changed.emit()
        	expect("nothing is said of no words", problem() == "Write what is said.")
        	part("Text").text = talk().steps[0].text
        	part("Text").text_changed.emit()
        	expect("it is still said", problem() == "")

        	# A question, with the answers the game's box takes.
        	await add("OwnEnd", 1)
        	expect("no question was added", talk().steps.size() == 2 and talk().steps[1].do == "ask" and shown("OwnCard2"))
        	await fill("Answer1", "Yes, of course")
        	expect("the answer is not over its way", says(dialog(), "Yes, of course") and talk().steps[1].answers[0].text == "Yes, of course")
        	expect("two answers can become one", part("RemoveAnswer").disabled)
        	await press("AddAnswer")
        	await press("AddAnswer")
        	expect("there can be a fifth answer", talk().steps[1].answers.size() == 4 and part("AddAnswer").disabled and "at most 4" in part("AddAnswer").tooltip_text)
        	expect("an empty answer is not marked", problem().contains("Answer 3"))
        	expect("the status does not say so", status("still to finish"))
        	await press("Undo")
        	await press("Undo")
        	expect("undo does not take the answers back", talk().steps[1].answers.size() == 2 and shown("Answer2") and not shown("Answer3"))
        	await press("Redo")
        	expect("redo does not bring one back", talk().steps[1].answers.size() == 3)
        	await press("Undo")

        	# Its first way: a flag, an item, instead of the line there. (3 is the line of the first answer, 4 of the second.)
        	await add("OwnCard3", 4)
        	expect("the flag did not go into the way", talk().steps[1].answers[0].steps[0].do == "set")
        	expect("no flag is no problem", problem().contains("Choose which"))
        	await fill("Flag", "Nothing_Known")
        	expect("a flag the mod does not have is not said: " + problem(), problem().contains("Neither the game nor this mod has the flag") )
        	await fill("Flag", "Helped")
        	expect("the mod's flag is not good: " + problem(), problem() == "")
        	await add("OwnCard3", 5)
        	await fill("Item", "Item_Soup")
        	expect("what is in a bottle can be given: " + problem(), problem().contains("in a bottle"))
        	await fill("Item", "Obj_Rupee")
        	expect("an item is not good: " + problem(), problem() == "")
        	await click(3)
        	expect("the line's fields do not show", part("Text").text == "Good!")
        	await press("Delete")
        	expect("the line is still there", not shown("OwnCard3") and talk().steps[1].answers[0].steps.size() == 2)

        	# The end is a cutscene. Another way goes back to the question, and a step goes somewhere else by dragging.
        	await add("OwnEnd", 6)
        	var last = talk().steps[2].id
        	await pick("Cutscene", "View")
        	expect("the cutscene is not kept", talk().steps[2].cutscene == "View" and problem() == "")
        	await add("OwnCard4", 7)
        	var back = talk().steps[1].answers[1].steps[0].id
        	expect("nowhere to go is no problem", problem().contains("Choose where"))
        	await pick("To", "2:")
        	expect("it does not go back to the question", talk().steps[1].answers[1].steps[0].to == 2)
        	expect("nothing says that the line behind it is not reached", says(dialog(), "Look"))
        	await click(back, MOUSE_BUTTON_LEFT, true)
        	expect("a double click does not go to the question", shown("Answer1"))
        	await click(back)
        	var key = InputEventKey.new()
        	key.keycode = KEY_DELETE
        	key.pressed = true
        	part("OwnCard%d" % back).gui_input.emit(key)
        	await wait(6)
        	expect("the Delete key does not delete it", not shown("OwnCard%d" % back) and shown("OwnCard4"))
        	await drag("OwnCard4", "OwnCard5")
        	expect("it is not moved: " + str(talk()), talk().steps[1].answers[0].steps[0].id == 4 and talk().steps[1].answers[1].get("steps", []).is_empty())
        	await press("Undo")
        	expect("the move is not undone", talk().steps[1].answers[0].steps[0].id == 5 and talk().steps[1].answers[1].steps[0].id == 4)
        	await drag("OwnCard2", "OwnCard5")
        	expect("a question goes into itself", talk().steps[1].id == 2 and talk().steps[1].answers[0].steps.size() == 2)

        	# Where it can start, and who of the game's says it.
        	await fill("Maps", "Nowhere")
        	expect("a map the game does not have goes in", not talk().has("maps") and status("no map called Nowhere"))
        	await fill("Maps", "Field_Child")
        	expect("the map is not kept", talk().get("maps") == ["Field_Child"] and says(dialog(), "talks.start(\"LostSword\")"))
        	await fill("Characters", "Npc_Nobody")
        	expect("a character the game does not have goes in", not talk().has("characters"))
        	await fill("Characters", "Npc_Test")
        	await get_tree().create_timer(2).timeout
        	expect("the character is not kept: " + str(talk()), talk().get("characters") == ["Npc_Test"])
        	expect("what is lost is not said: " + part("CharacterWords").text, part("CharacterWords").text.contains("In place of what they say") and part("CharacterWords").text.contains("stays the game's"))

        	# Changed by another program.
        	var held = text_of("res://mod/talks/LostSword.json")
        	write("res://mod/talks/LostSword.json", held.replace("I lost my sword.", "Somebody took it."))
        	await noticed()
        	expect("the tab does not read it again", status("Somebody took it."))
        	expect("the undo is of another text", part("Undo").disabled)

        	# Renamed in FileSystem: the tab goes with it, and so does the character that says it, with nothing to ask.
        	await rename("res://mod/talks/LostSword.json", "Kept.json")
        	var said = null
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "ModFilesMoved":
        			said = node
        	expect("it is asked about: " + said.dialog_text, not said.visible)
        	expect("Robin does not follow", text_of("res://actors/Robin/actor.json").contains("\"Kept\""))
        	await wait(5)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(5)
        	expect("the list does not follow", documents() == ["Kept"])
        	await click(1)
        	await fill("Text", "Somebody has it.")
        	expect("a change goes to the old file", not FileAccess.file_exists("res://mod/talks/LostSword.json") and talk("Kept").steps[0].text == "Somebody has it.")
        	expect("the script does not follow", text_of("res://mod/src/talks.generated.ts").contains("Kept") and not text_of("res://mod/src/talks.generated.ts").contains("LostSword"))

        	# One of the game's opens beside it as before, and a double click in FileSystem brings it back.
        	tab().OpenFlow("Test", "Free")
        	await wait(10)
        	expect("the game's conversation does not show", shown("SelectedCard") and shown("Result") and not shown("OwnStep") and not shown("OwnTalk"))
        	expect("its steps can be taken out", not shown("Delete"))
        	await double_click("res://mod/talks/Kept.json")
        	expect("the file does not open its conversation", screen() == "Dialog" and status("Somebody has it.") and shown("OwnTalk"))

        	# A second one, deleted in FileSystem while it is open.
        	tab().find_child("DocumentMenu", true, false).id_pressed.emit(9)
        	await wait(20)
        	expect("no copy was made", FileAccess.file_exists("res://mod/talks/Kept2.json") and documents() == ["Kept", "Test", "Kept2"])
        	expect("the copy has the character too", not talk("Kept2").has("characters"))
        	await noticed()
        	await menu("res://mod/talks/Kept2.json", "Delete")
        	for node in walk(EditorInterface.get_file_system_dock()):
        		if node is ConfirmationDialog and node.visible:
        			node.get_ok_button().pressed.emit()
        	await wait(30)
        	expect("the file is still there", not FileAccess.file_exists("res://mod/talks/Kept2.json"))
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(5)
        	expect("the tab still shows it: %s" % [documents()], documents() == ["Kept", "Test"] and not shown("OwnTalk"))
        	print("FILES the end")

        func mouse(pressed, at):
        	var event = InputEventMouseButton.new()
        	event.button_index = MOUSE_BUTTON_LEFT
        	event.pressed = pressed
        	event.button_mask = MOUSE_BUTTON_MASK_LEFT if pressed else 0
        	event.position = at
        	event.global_position = at
        	Input.parse_input_event(event)
        	await wait(2)

        # Drags a card with the mouse to another.
        func drag(from, to):
        	var pane = part(to).get_parent()
        	while not pane is ScrollContainer:
        		pane = pane.get_parent()
        	# (some of both in sight: the window of a headless editor is small)
        	pane.ensure_control_visible(part(from))
        	await wait(5)
        	pane.ensure_control_visible(part(to))
        	await wait(5)
        	var middle = (part(from).get_global_rect().get_center().x + part(to).get_global_rect().get_center().x) / 2
        	pane.scroll_horizontal += int(middle - pane.get_global_rect().get_center().x)
        	await wait(5)
        	var seen = pane.get_global_rect().intersection(tab().get_node("View").get_global_rect())
        	var start = part(from).get_global_rect().intersection(seen).get_center()
        	var end = part(to).get_global_rect().intersection(seen).get_center()
        	await mouse(true, start)
        	for i in 11:
        		var event = InputEventMouseMotion.new()
        		event.position = start.lerp(end, i / 10.0)
        		event.global_position = event.position
        		event.relative = (end - start) / 10.0
        		event.button_mask = MOUSE_BUTTON_MASK_LEFT
        		Input.parse_input_event(event)
        		await wait(1)
        	await mouse(false, end)
        	await wait(6)

        """;
}
