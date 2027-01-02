using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
[Trait("Area", "Dialogue")]
public sealed class DialogWorkspaceTests : IDisposable
{
    const string Name = "Test_Talk", Character = "Obj_Tree";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-dialog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static ActionEvent Talk(string name, int next, int answers = 0) => new(name, next, 1, "EventTalk",
    [
        new("ChoiceNumber", answers), new("MessageId", "Talk/Test:Hello"),
    ]);

    /// <summary>A question with two answers that both lead to two plain steps and a goodbye.</summary>
    static Flowchart Chart(string name)
    {
        // The game's flag actor is what a patch needs to add a step.
        var data = new FlowActor("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []);
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk", "EventCameraMove", GameFlow.TextBalloon], ["EventQueryTalkChoice2"], []);
        FlowEvent[] events =
        [
            Talk("Ask", 1, answers: 2),
            new SwitchEvent("Pick", 1, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4),
            Talk("No", 4),
            // Two plain steps, which the tab folds into one card. The second answer links to the first.
            new ActionEvent("Cam1", 5, 1, "EventCameraMove", []),
            new ActionEvent("Cam2", 6, 1, "EventCameraMove", []),
            Talk("Bye", -1),
            // Said by an entry point of its own.
            Talk("Else", -1),
        ];
        // The goodbye is reached from Talk, sooner from Near, and at once from Nearest.
        return new Flowchart(name, [data, talker], events,
            [new("Talk", 0, []), new("Later", 7, []), new("Near", 5, []), new("Nearest", 6, [])]);
    }

    [GodotFact]
    public async Task TheDialogTabOpensAConversationAsCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(dump, "Event/EventFlow/Test_Talk.bfevfl", SyntheticEventFlow.Write(new EventFile(Name, [Chart(Name)], [])));
        // A character is listed when a flow has its name, and one actor of the map has it.
        Game(dump, "Event/EventFlow/Obj_Tree.bfevfl",
            SyntheticEventFlow.Write(new EventFile(Character, [Chart(Character)], [])));
        Game(dump, Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = Character, ["Hash"] = new BymlU64(0xa1),
                    ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        Game(dump, "Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray())]),
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));

        GodotRun.AddPlugin(project, "dialog_check", Check.Replace("__ACTORS__", MapPaths.ForBanc(Bank).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/dialog_check/plugin.cfg\""));

        await GodotRun.Checks(project, "DIALOG");
    }

    static void Game(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    /// <summary>
    /// An editor plugin that opens the Forge tab, searches for the flow, chooses it, and reads the cards it drew. The
    /// tab must also leave the bottom panel inside the window.
    /// </summary>
    const string Check = """
        @tool
        extends EditorPlugin

        var failed = false
        var tab

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	failed = true
        	print("DIALOG FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func find_text(root, text):
        	for node in walk(root):
        		if node is Label and node.text == text:
        			return true
        	return false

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
        	tab = main.get_node_or_null("Forge")
        	var dialog = main.get_node_or_null("Forge/View/Pages/Dialog")
        	if dialog == null:
        		fail("the Forge tab is not in the main screen")
        		finish()
        		return
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	if not tab.is_visible_in_tree():
        		fail("the Forge tab did not show")
        	var search
        	var lists = []
        	for card in ["Characters", "Conversations"]:
        		for node in walk(tab.find_child(card, true, false)):
        			if node is LineEdit and search == null:
        				search = node
        			if node is ItemList:
        				lists.append(node)
        	# The characters of the open map, then the conversations.
        	if search == null or lists.size() < 2:
        		fail("the search box or the list was not found")
        		finish()
        		return
        	var list = lists[1]
        	search.text = "Test_Talk"
        	search.text_submitted.emit("Test_Talk")
        	await wait(5)
        	if list.item_count != 1:
        		fail("the search found %d conversations, not 1" % list.item_count)
        		finish()
        		return
        	list.item_selected.emit(0)
        	await wait(10)
        	if not dialog.is_visible_in_tree():
        		fail("the conversation did not come up")
        	var titles = []
        	var shown = []
        	for node in walk(dialog):
        		if node is Label:
        			shown.append(node.text)
        	for text in shown:
        		if text in ["Asks", "Says", "Answer 1", "Answer 2", "The conversation ends"]:
        			titles.append(text)
        	print("DIALOG labels: ", titles)
        	for wanted in ["Asks", "Says", "Answer 1", "Answer 2", "The conversation ends"]:
        		if not titles.has(wanted):
        			fail("no card or lane named " + wanted)
        	if not shown.has("Game words"):
        		fail("the game's line is not shown")
        	if not shown.any(func(text): return text.begins_with("Goes on at Cam1")):
        		fail("the second answer does not link to Cam1")
        	# The design language: the flow's cards are shared cards with a kind icon, a name and a badge.
        	var flow_cards = []
        	var inserts = []
        	for node in walk(dialog):
        		if node.name == "FlowCard" and node is PanelContainer:
        			flow_cards.append(node)
        		if node.name == "Insert" and node is MenuButton:
        			inserts.append(node)
        	if flow_cards.size() < 3:
        		fail("the flow's cards are not shared cards: %d" % flow_cards.size())
        	for card in flow_cards:
        		if card.find_child("Header", true, false) == null or card.find_child("KindIcon", true, false) == null:
        			fail("a flow card has no header or kind icon")
        			break
        	var game_badges = 0
        	for card in flow_cards:
        		var badge = card.find_child("Badge", true, false)
        		if badge != null and badge.visible and find_text(badge, "Game"):
        			game_badges += 1
        	if game_badges == 0:
        		fail("no flow card says Game in a badge")
        	if inserts.is_empty() or inserts[0].text != "" or inserts[0].icon == null:
        		fail("the + insert points are not icon buttons")
        	for name in ["SelectedCard", "Characters", "Conversations", "TopBar"]:
        		if tab.find_child(name, true, false) == null:
        			fail("the Forge tab has no " + name + " card or bar")
        	if dialog.find_child("Footer", true, false) == null:
        		fail("the conversation has no footer")
        	await go_to_folded(dialog)
        	await change_a_line(dialog)
        	await change_a_balloon(dialog)
        	await change_when_searched(dialog)
        	await say_and_set(dialog, list)
        	await open_at_a_change(dialog, list)
        	await change_game_text(dialog)
        	await list_characters(dialog, lists[0], list)
        	var bottom
        	for node in walk(EditorInterface.get_base_control()):
        		if node.get_class() == "EditorBottomPanel":
        			bottom = node
        	var window = get_tree().root.size
        	if bottom == null or bottom.get_global_rect().end.y > window.y + 1:
        		fail("the bottom panel is not inside the window with the Forge tab shown")
        	finish()

        func panel_of(dialog, title, tip_start):
        	for node in walk(dialog):
        		if node is PanelContainer and node.tooltip_text.begins_with(tip_start):
        			for label in walk(node):
        				if label is Label and label.text.begins_with(title):
        					return node
        	return null

        # A double-click on a link selects the step it names and opens the fold that holds it.
        func go_to_folded(dialog):
        	var link = panel_of(dialog, "Goes on at Cam1", "Double-click")
        	var target = panel_of(dialog, "Camera move", "Cam1")
        	var detail
        	var scroll
        	for node in walk(dialog):
        		if node is RichTextLabel:
        			detail = node
        		# Popups hold scroll areas of their own: the card area is the one that holds "Pad".
        		if node is ScrollContainer and node.get_node_or_null("Pad") != null:
        			scroll = node
        	if link == null or target == null or detail == null or scroll == null:
        		fail("the link, the step it names, the detail, or the scroll was not found")
        		return
        	if target.is_visible_in_tree():
        		fail("the step in the fold was shown before the link was used")
        	var click = InputEventMouseButton.new()
        	click.button_index = MOUSE_BUTTON_LEFT
        	click.pressed = true
        	click.double_click = false
        	link.gui_input.emit(click)
        	await wait(5)
        	if target.is_visible_in_tree():
        		fail("one click on a link went to the step")
        	click.double_click = true
        	link.gui_input.emit(click)
        	await wait(5)
        	if not target.is_visible_in_tree():
        		fail("the double-click did not open the fold that holds the step")
        	if not detail.text.contains("[b]Camera move[/b]"):
        		fail("the step was not selected: " + detail.text)
        	var view = scroll.get_global_rect().grow(1)
        	if not view.encloses(target.get_global_rect()):
        		fail("the step is at %s, outside the scroll area %s (scrolled %d, %d of at most %d, %d)" % [target.get_global_rect(), view, scroll.scroll_horizontal, scroll.scroll_vertical, scroll.get_h_scroll_bar().max_value, scroll.get_v_scroll_bar().max_value])

        func button_of(dialog, text, tip = ""):
        	for node in walk(dialog):
        		if node is Button and node.text == text and (tip == "" or node.tooltip_text.begins_with(tip)):
        			return node
        	return null

        # How many times the graph's first card is drawn: a redraw that leaves the old one makes it two.
        func asks_cards(dialog):
        	var count = 0
        	for node in walk(dialog):
        		if node is Label and node.text == "Asks":
        			count += 1
        	return count

        func edit_file():
        	return ProjectSettings.globalize_path("res://") + "mod/flows/Test_Talk.edit.json"

        func saved():
        	return FileAccess.file_exists(edit_file()) and FileAccess.get_file_as_string(edit_file()).contains("Hello there")

        # The + before a step of the game's, as it is drawn now.
        func plus(dialog, step):
        	for node in walk(dialog):
        		if node is PanelContainer and node.name.begins_with("FlowCard") and node.tooltip_text == step:
        			return node.get_parent().get_node_or_null("Insert")
        	return null

        func field(dialog, name):
        	return dialog.find_child("OwnStep", true, false).find_child(name, true, false)

        func click_on(card):
        	var click = InputEventMouseButton.new()
        	click.button_index = MOUSE_BUTTON_LEFT
        	click.pressed = true
        	card.gui_input.emit(click)
        	await wait(5)

        const SAY = 0
        const SET = 4
        const BALLOON = 11

        # A + adds a line, the fields change it, and undo and redo take it out and put it back.
        func change_a_line(dialog):
        	var add = plus(dialog, "Ask")
        	if add == null:
        		fail("the + before the question was not found")
        		return
        	var once = asks_cards(dialog)
        	if once != 1:
        		fail("the graph holds the Asks card %d times before the change" % once)
        	add.get_popup().id_pressed.emit(SAY)
        	# At once, before any frame: the old drawing is not still in the tree beside the new one.
        	if asks_cards(dialog) != once:
        		fail("the graph holds the Asks card %d times right after adding a line" % asks_cards(dialog))
        	await wait(5)
        	if asks_cards(dialog) != once:
        		fail("the graph holds the Asks card %d times after adding a line" % asks_cards(dialog))
        	if not FileAccess.file_exists(edit_file()):
        		fail("adding a line saved nothing")
        		return
        	var text = field(dialog, "Text")
        	if text == null or not text.is_visible_in_tree() or text.text != "New line":
        		fail("the new line was not selected for editing")
        		return
        	text.text = "Hello there"
        	text.focus_exited.emit()
        	await wait(5)
        	if not saved():
        		fail("the new text was not saved")
        	if asks_cards(dialog) != once:
        		fail("the graph holds the Asks card %d times after the text was saved" % asks_cards(dialog))
        	var undo = button_of(dialog, "Undo")
        	var redo = button_of(dialog, "Redo")
        	undo.pressed.emit()
        	await wait(5)
        	if saved():
        		fail("undo left the text")
        	undo.pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(edit_file()):
        		fail("a second undo left the added line")
        	redo.pressed.emit()
        	redo.pressed.emit()
        	await wait(5)
        	if not saved():
        		fail("redo did not bring the text back")
        	undo.pressed.emit()
        	undo.pressed.emit()
        	await wait(5)

        # The + offers a text balloon: it is a card of its own kind, saved as a balloon, and undone like any change.
        func change_a_balloon(dialog):
        	var add = plus(dialog, "Ask")
        	add.about_to_popup.emit()
        	var menu = add.get_popup()
        	if menu.get_item_text(menu.get_item_index(BALLOON)) != "A text balloon":
        		fail("the + menu has no text balloon choice")
        		return
        	menu.id_pressed.emit(BALLOON)
        	await wait(5)
        	if not texts_file().contains('"balloon": true'):
        		fail("adding a text balloon did not save a balloon: " + texts_file())
        		return
        	var text = field(dialog, "Text")
        	if text == null or text.text != "New text balloon":
        		fail("the new balloon was not selected for editing")
        		return
        	if not (dialog_has_label(dialog, "Text balloon") and dialog_has_label(dialog, "Yours")):
        		fail("the balloon's card does not say it is a text balloon")
        	text.text = "Balloon words"
        	text.focus_exited.emit()
        	await wait(5)
        	if not texts_file().contains("Balloon words") or not texts_file().contains('"balloon": true'):
        		fail("the balloon text was not saved: " + texts_file())
        	# What this test added is taken out, so the next ones start from a flow with no change.
        	var undo = button_of(dialog, "Undo")
        	undo.pressed.emit()
        	undo.pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(edit_file()):
        		fail("undo left the balloon")

        func texts_file():
        	return FileAccess.get_file_as_string(edit_file()) if FileAccess.file_exists(edit_file()) else "no file"

        # What is put in can wait for any flag found by searching, and a flag to set is searched for too.
        func change_when_searched(dialog):
        	var made = FileAccess.open(ProjectSettings.globalize_path("res://") + "mod/flags.json", FileAccess.WRITE)
        	made.store_string('{"flags":[{"name":"Dlg_First","kind":"bool"},{"name":"Dlg_Searched","kind":"bool"}]}')
        	made.close()
        	plus(dialog, "Ask").get_popup().id_pressed.emit(SAY)
        	await wait(5)
        	await click_on(dialog.find_child("Part*", true, false))
        	var when = field(dialog, "PartWhen")
        	if when == null:
        		fail("the place has no choice of when")
        		return
        	when.select(1)
        	when.item_selected.emit(1)
        	await wait(5)
        	var search = field(dialog, "PartFlag")
        	if search == null or not search.is_visible_in_tree():
        		fail("the flag search box is not shown for a flag condition")
        		return
        	search.text = "Dlg_Searched"
        	search.text_submitted.emit("Dlg_Searched")
        	await wait(5)
        	if not texts_file().contains("Dlg_Searched"):
        		fail("the searched flag was not made the condition: " + texts_file())
        	search.text = "Dlg_"
        	search.text_changed.emit("Dlg_")
        	await wait(3)
        	var offered = null
        	for node in walk(search):
        		if node is ItemList:
        			offered = node
        	if offered == null or offered.item_count != 2 or not offered.get_item_text(0).contains("this mod"):
        		fail("the flag search did not offer the project's flags")
        	search.text = "Dlg_Searched"
        	var undo = button_of(dialog, "Undo")
        	for tries in 4:
        		undo.pressed.emit()
        	await wait(5)
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://") + "mod/flags.json")

        # A line and a flag after it, the result as the mod leaves it, and a conversation that opens at the entry point with a change.
        func say_and_set(dialog, list):
        	var made = FileAccess.open(ProjectSettings.globalize_path("res://") + "mod/flags.json", FileAccess.WRITE)
        	made.store_string('{"flags":[{"name":"Dlg_First","kind":"bool"}]}')
        	made.close()
        	var entries
        	for node in walk(dialog):
        		if node is OptionButton and node.item_count == 4 and node.get_item_text(1) == "Later":
        			entries = node
        	if entries == null:
        		fail("the entry points are missing")
        		return
        	plus(dialog, "Ask").get_popup().id_pressed.emit(SAY)
        	await wait(5)
        	var text = field(dialog, "Text")
        	text.text = "Hello there"
        	text.focus_exited.emit()
        	await wait(5)
        	# (the + before what comes after yours)
        	var ending = dialog.find_child("OwnEnd", true, false)
        	if ending == null or not find_text(ending, "The game goes on"):
        		fail("the frame does not say how it goes on")
        		return
        	ending.get_parent().get_node("Insert").get_popup().id_pressed.emit(SET)
        	await wait(5)
        	var flag = field(dialog, "Flag")
        	flag.text = "Dlg_First"
        	flag.text_submitted.emit("Dlg_First")
        	await wait(5)
        	if not texts_file().contains("Hello there") or not texts_file().contains("Dlg_First") or texts_file().contains("talks"):
        		fail("the line and the flag are not saved as one change of the first form: " + texts_file())
        	# The result, to read.
        	var result = dialog.find_child("Result", true, false)
        	result.button_pressed = true
        	await wait(5)
        	if dialog.find_child("Insert", true, false) != null:
        		fail("the result can be changed")
        	var added = panel_of(dialog, "Hello there", "")
        	if added == null or not find_text(added, "Yours"):
        		fail("the result does not show the added line as yours")
        	else:
        		await click_on(added)
        	result.button_pressed = false
        	await wait(5)
        	await click_on(panel_of(dialog, "Asks", ""))
        	if not walk(dialog).any(func(node): return node is RichTextLabel and node.text.contains("said by whoever Link is talking to")):
        		fail("the step does not say who would say a new line")
        	var undo = button_of(dialog, "Undo")
        	for tries in 4:
        		undo.pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(edit_file()):
        		fail("undo left the line and its flag: " + texts_file())
        	# The other entry point gets a change, and is the one My changes opens.
        	entries.select(1)
        	entries.item_selected.emit(1)
        	await wait(5)
        	plus(dialog, "Else").get_popup().id_pressed.emit(SAY)
        	await wait(5)
        	button_of(tab, "My changes").pressed.emit()
        	await wait(5)
        	entries.select(0)
        	list.item_selected.emit(0)
        	await wait(5)
        	if entries.selected != 1:
        		fail("the conversation does not open at the entry point with a change")
        	undo.pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(edit_file()):
        		fail("undo after opening it again left the line")
        	entries.select(0)
        	entries.item_selected.emit(0)
        	await wait(5)
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://") + "mod/flags.json")

        func write_changes(text):
        	DirAccess.make_dir_recursive_absolute(edit_file().get_base_dir())
        	var file = FileAccess.open(edit_file(), FileAccess.WRITE)
        	file.store_string(text)
        	file.close()

        # My changes opens a conversation at the entry point last picked for it, else at the one that comes soonest to the
        # change and shows what leads to it, with the change selected and in view.
        func open_at_a_change(dialog, list):
        	var entries
        	var scroll
        	for node in walk(dialog):
        		if node is OptionButton and node.item_count == 4 and node.get_item_text(3) == "Nearest":
        			entries = node
        		if node is ScrollContainer and node.get_node_or_null("Pad") != null:
        			scroll = node
        	if entries == null or scroll == null:
        		fail("the entry points or the cards were not found")
        		return
        	var pick = func(name):
        		for index in entries.item_count:
        			if entries.get_item_text(index) == name:
        				entries.select(index)
        				entries.item_selected.emit(index)
        		await wait(5)
        	var opens_at = func(name, what):
        		button_of(tab, "My changes").pressed.emit()
        		await wait(5)
        		list.item_selected.emit(0)
        		await wait(5)
        		if entries.get_item_text(entries.selected) != name:
        			fail("%s: the conversation opens at %s, not %s" % [what, entries.get_item_text(entries.selected), name])
        	var line_shown = func(what):
        		var line = field(dialog, "Text")
        		if line == null or line.text != "So long":
        			fail(what + ": the change is not selected")
        		var card
        		for node in walk(dialog):
        			if node is Label and node.text == "So long" and node.is_visible_in_tree():
        				card = node
        		if card == null or not scroll.get_global_rect().grow(1).encloses(card.get_global_rect()):
        			fail(what + ": the change is not in view: %s in %s, scrolled %d of %d, %d of %d" % [card.get_global_rect() if card != null else null, scroll.get_global_rect(), scroll.scroll_horizontal, scroll.get_h_scroll_bar().max_value, scroll.scroll_vertical, scroll.get_v_scroll_bar().max_value])
        	write_changes('{"steps": [{"step": "Bye", "changes": [{"say": "So long", "then": "before"}]}]}')
        	await opens_at.call("Near", "with no entry point picked")
        	line_shown.call("with no entry point picked")
        	await pick.call("Talk")
        	await opens_at.call("Talk", "after Talk was picked")
        	line_shown.call("after Talk was picked")
        	await pick.call("Later")
        	await opens_at.call("Talk", "after a look at an entry point without a change")
        	write_changes('{"steps": [], "texts": [{"step": "Else", "file": "Talk/Test", "label": "Hello", "text": "Other words"}]}')
        	await opens_at.call("Later", "with only a text of the game's changed")
        	if panel_of(dialog, "Says", "Else") == null:
        		fail("the changed text's step is not shown")
        	# A change of the file outside the tab is read again.
        	DirAccess.remove_absolute(edit_file())
        	var told = false
        	for i in 400:
        		await wait(1)
        		told = walk(dialog).any(func(node): return node is Label and node.text.contains("was changed outside this tab, so it was read again"))
        		if told:
        			break
        		OS.delay_msec(10)
        	if not told:
        		fail("the tab did not read the file again after a change outside it")
        	await pick.call("Talk")

        # A game line is written over from the card's own fields, and taken back.
        func change_game_text(dialog):
        	var card = panel_of(dialog, "Says", "Yes")
        	if card == null:
        		fail("the Says card of the step Yes was not found")
        		return
        	var click = InputEventMouseButton.new()
        	click.button_index = MOUSE_BUTTON_LEFT
        	click.pressed = true
        	card.gui_input.emit(click)
        	await wait(5)
        	var text = dialog.find_child("GameWords", true, false)
        	if text == null or not text.is_visible_in_tree() or text.text != "Game words":
        		fail("the game's text was not offered for change")
        		return
        	# A new text counts for this step alone, until the author says it is for everywhere.
        	text.text = "Changed words"
        	text.focus_exited.emit()
        	await wait(5)
        	if not texts_file().contains('"here"') or texts_file().contains('"texts"'):
        		fail("the text for this step alone was not saved: " + texts_file())
        	var where = dialog.find_child("TextWhere", true, false)
        	where.select(1)
        	where.item_selected.emit(1)
        	await wait(5)
        	if not texts_file().contains('"texts"') or not texts_file().contains("Changed words") or not texts_file().contains("Talk/Test"):
        		fail("the written-over text was not saved: " + texts_file())
        		return
        	if not dialog_has_label(dialog, "Changed words"):
        		fail("the card does not show the new text")
        	# Another game card must still be selectable once a text is written over.
        	var other = panel_of(dialog, "Asks", "")
        	if other == null:
        		fail("the Asks card was not found")
        		return
        	other.gui_input.emit(click)
        	await wait(5)
        	var detail
        	for node in walk(dialog):
        		if node is RichTextLabel and node.bbcode_enabled and node.text.contains("[b]"):
        			detail = node
        	if detail == null or not detail.text.contains("[b]Asks[/b]"):
        		fail("another card could not be selected after a text was changed: " + (detail.text if detail != null else "no detail"))
        		return
        	# Clicking away from a text that was typed but not left yet saves it and still moves the selection.
        	card = panel_of(dialog, "Says", "Yes")
        	card.gui_input.emit(click)
        	await wait(5)
        	text = dialog.find_child("GameWords", true, false)
        	text.text = "Typed then clicked away"
        	other = panel_of(dialog, "Asks", "")
        	# The box that has the keyboard lets go as the click lands, before the card hears the click, and that saves
        	# and draws every card again: the card that is clicked is an old one by then.
        	text.focus_exited.emit()
        	other.gui_input.emit(click)
        	await wait(5)
        	for node in walk(dialog):
        		if node is RichTextLabel and node.bbcode_enabled and node.text.contains("[b]"):
        			detail = node
        	if not detail.text.contains("[b]Asks[/b]"):
        		fail("clicking away from a typed text lost the click: " + detail.text)
        		return
        	if not texts_file().contains("Typed then clicked away"):
        		fail("clicking away did not save the typed text")
        		return
        	card = panel_of(dialog, "Says", "Yes")
        	card.gui_input.emit(click)
        	await wait(5)
        	button_of(dialog, "Use the game's text again").pressed.emit()
        	await wait(5)
        	if FileAccess.file_exists(edit_file()):
        		fail("taking the text back left it in the file: " + texts_file())

        func dialog_has_label(dialog, text):
        	for node in walk(dialog):
        		if node is Label and node.text == text:
        			return true
        	return false

        # With a map's actors open, the tab lists the characters that have a conversation and opens it.
        func list_characters(dialog, actors, found):
        	if actors.item_count != 0:
        		fail("characters were listed with no scene open")
        	EditorInterface.open_scene_from_path("__ACTORS__")
        	await wait(30)
        	EditorInterface.set_main_screen_editor("2D")
        	await wait(10)
        	EditorInterface.set_main_screen_editor("Forge")
        	# The schedules are read apart from the editor.
        	for i in 200:
        		if actors.item_count > 0:
        			break
        		await wait(5)
        	if actors.item_count != 1 or not actors.get_item_text(0).begins_with("Obj_Tree"):
        		fail("the open map's characters: %d listed" % actors.item_count)
        		return
        	actors.item_selected.emit(0)
        	await wait(10)
        	if found.item_count != 1:
        		fail("the character's conversations: %d listed, not 1" % found.item_count)
        	var titled = false
        	for node in walk(dialog):
        		if node is Label and node.text == "Obj_Tree":
        			titled = true
        	if not titled:
        		fail("the character's conversation was not opened")

        func finish():
        	print("DIALOG done")
        	get_tree().quit(1 if failed else 0)
        """;
}
