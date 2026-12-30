using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The Blocks panel and the Flags dock in a real editor: the new triggers, conditions and actions, and the mod's own actors.</summary>
[Trait("Area", "Blocks")]
public sealed class GameBlocksPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-blocks-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task TheNewBlocksAreMadeInThePanelAndReadBack()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        string project = Path.Combine(_root.Path, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        OwnActors.Set(project, "PaleWolf", OwnActors.From, "Enemy_Wolfos");
        OwnActors.Set(project, "PaleWolf", OwnActors.Name, "Pale Wolf");
        TriggerAreas.Put(project, "res://maps/a/Test.tscn", [new("Gate", "KokiriForest_Child", 0, 1, 0, 4, 2, 2), new("Bridge", "KokiriForest_Child", 9, 1, 0, 4, 2, 2)]);
        string sounds = Path.Combine(ModOverlay.Path(project), "sounds");
        Directory.CreateDirectory(sounds);
        File.WriteAllBytes(Path.Combine(sounds, "chime.wav"), []);
        foreach (var (id, maps) in new[] { ("Alone", Array.Empty<string>()), ("Lost", new[] { "KokiriForest_Child" }), ("Other", ["KokiriForest_Child"]) })
        {
            var talk = OwnTalk.New();
            talk.Maps = [.. maps];
            OwnTalks.Save(project, id, talk);
        }
        // One of each new kind, to be read into the panel and written back as it was; then the card the check builds on.
        List<BlockRow> before = [.. GameBlocksTests.OneOfEach(), .. TalkBlocksTests.OneOfEach(),
            Blocks.NewRow("doing", "menu", null) with { And = [new("game:doing", "", "ne", "title")], Then = [Blocks.Log("{game:doing} after {game:before}")] }];
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null), .. before]);
        ProjectFlags.Put(project, new ProjectFlag("Try_Met"));

        GodotRun.AddPlugin(project, "more_check", Check.Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        // What was read into the boxes and written again by the changes to the first card is what it was.
        var after = Blocks.Read(project).Rows;
        Assert.Equal(before.Count + 1, after.Count);
        // (the conversation Lost was then given another name)
        Assert.Equal(Blocks.Serialize([.. before]).Replace("\"Lost\"", "\"Found\""), Blocks.Serialize(after.Skip(1).ToList()));
        Assert.True(Assert.Single(ProjectFlags.Read(project).Flags).Kept);
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(project), KeptFlags.Generated)));
    }

    /// <summary>An editor plugin that turns the first card into one that uses the new blocks, by the boxes and lists a modder uses.</summary>
    internal const string Check = """
        @tool
        extends EditorPlugin

        const MOD = "__MOD__"
        var blocks

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("MORE FAIL ", what)

        func wait(frames = 5):
        	for i in frames:
        		await get_tree().process_frame

        func card(n = 1):
        	return blocks.find_child("Row%d" % n, true, false)

        func first():
        	return JSON.parse_string(FileAccess.get_file_as_string(MOD + "/.blocks/main.json"))["rows"][0]

        func said(root):
        	var found = ""
        	for node in root.find_children("*", "", true, false):
        		if (node is Label or node is RichTextLabel) and node.is_visible_in_tree():
        			found += node.text + "\n"
        	return found

        # Chooses the words in the nth choice (from the end when below 0) that has them.
        func choose(root, words, nth = 0):
        	var having = []
        	for button in root.find_children("*", "OptionButton", true, false):
        		for i in button.item_count:
        			if button.get_item_text(i) == words:
        				having.append([button, i])
        	if having.is_empty() or (nth >= 0 and nth >= having.size()):
        		fail("no choice says " + words)
        		return
        	var found = having[nth]
        	found[0].select(found[1])
        	found[0].item_selected.emit(found[1])
        	await wait()

        # The box with the list of that name: what the list offers, by typing nothing in the box.
        func offers(root, list, nth = 0):
        	var boxes = root.find_children(list, "PanelContainer", true, false)
        	if nth >= boxes.size():
        		fail("no box has the list " + list)
        		return []
        	var box = boxes[nth].get_parent()
        	box.text = ""
        	box.focus_entered.emit()
        	var items = []
        	var names = boxes[nth].get_child(0)
        	for i in names.item_count:
        		items.append(names.get_item_text(i))
        	return items

        func pick(root, list, start, nth = 0):
        	var items = offers(root, list, nth)
        	for i in items.size():
        		if items[i].begins_with(start):
        			root.find_children(list, "PanelContainer", true, false)[nth].get_child(0).item_selected.emit(i)
        			await wait()
        			return
        	fail("%s does not offer %s but %s" % [list, start, items.slice(0, 5)])

        func press(root, name):
        	var button = root.find_child(name, true, false)
        	if button == null or button.disabled:
        		fail("there is no button " + name)
        		return
        	button.pressed.emit()
        	await wait()

        func write(box, text):
        	box.text = text
        	box.text_submitted.emit(text)
        	await wait()

        func hinted(root, hint):
        	for box in root.find_children("*", "LineEdit", true, false):
        		if box.placeholder_text == hint:
        			return box
        	fail("no box says " + hint)
        	return LineEdit.new()

        func run():
        	await wait(120)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait()
        	blocks = EditorInterface.get_editor_main_screen().find_child("Blocks", true, false)
        	EditorInterface.get_editor_main_screen().find_child("OpenBlocks", true, false).pressed.emit()
        	await wait(20)
        	if card() == null:
        		fail("the cards are not shown")
        		return finish()
        	# The areas of the maps are offered to the trigger.
        	await choose(card(), "Link enters an area")
        	if offers(card(), "AreaList") != ["Bridge    [KokiriForest_Child]", "Gate    [KokiriForest_Child]"]:
        		fail("the areas offered are %s" % [offers(card(), "AreaList")])
        	await pick(card(), "AreaList", "Gate")
        	if first()["when"] != {"kind": "enter", "arg": "Gate"}:
        		fail("the area was not kept: %s" % [first()])
        	var area = card().find_children("AreaList", "PanelContainer", true, false)[0].get_parent()
        	await write(area, "Nowhere")
        	if not said(card()).contains("no map has a trigger area called Nowhere"):
        		fail("an area no map has is not said")
        	# Undo and Redo.
        	await press(blocks, "Undo")
        	if first()["when"]["arg"] != "Gate" or said(card()).contains("Nowhere"):
        		fail("Undo did not bring the area back")
        	await press(blocks, "Redo")
        	if first()["when"]["arg"] != "Nowhere":
        		fail("Redo did not work")
        	await press(blocks, "Undo")
        	# A hit on one of the mod's own.
        	await choose(card(), "an actor is hit")
        	var actors = offers(card(), "ActorList")
        	if actors.is_empty() or actors[0] != ":PaleWolf    [this mod's · Pale Wolf]":
        		fail("the mod's own actor is not first: %s" % [actors.slice(0, 3)])
        	await pick(card(), "ActorList", ":PaleWolf")
        	if first()["when"]["arg"] != ":PaleWolf":
        		fail("the own actor was not kept")
        	if said(card()).contains("no actor of its own"):
        		fail("the mod's own actor is said not to be there")
        	await write(card().find_children("ActorList", "PanelContainer", true, false)[0].get_parent(), ":Gone")
        	if not said(card()).contains("no actor of its own called Gone"):
        		fail("an own actor that is not there is not said")
        	await press(blocks, "Undo")
        	# The conditions.
        	await press(card(), "AddCondition")
        	await choose(card(), "the trigger area Link is in")
        	await pick(card(), "AreaList", "Bridge")
        	await press(card(), "AddCondition")
        	await choose(card(), "the time of day", -1)
        	await write(hinted(card(), "hour"), "18.5")
        	await press(card(), "AddCondition")
        	await choose(card(), "a world state", 2)
        	await pick(card(), "StateList", "openForest")
        	print("MORE conditions ", first()["and"])
        	if JSON.stringify(first()["and"]).count("Bridge") != 1 or not JSON.stringify(first()["and"]).contains("18.5") or not JSON.stringify(first()["and"]).contains("openForest"):
        		fail("the conditions were not kept")
        	# The actions, each added under the one before.
        	await choose(card(), "show a message")
        	await write(hinted(card(), "what the message says"), "Hello {link:hearts}")
        	await press(card(), "AddAction")
        	await choose(card(), "wait", -1)
        	for action in [["have Navi call out", "NaviList", "Happy_01"], ["play a sound", "SoundList", "sounds/chime.wav"], ["take Link to a map", "MapList", "HyruleField_Child"], ["make an actor appear", "ActorList", ":PaleWolf"]]:
        		await press(card(), "AddAction")
        		await choose(card(), action[0], -1)
        		var last = card().find_children(action[1], "PanelContainer", true, false).size() - 1
        		await pick(card(), action[1], action[2], last)
        	await choose(card(), "again and again")
        	print("MORE actions ", first()["then"])
        	var made = []
        	for action in first()["then"]:
        		made.append([action["kind"], action.get("text", ""), action.get("name", ""), action.get("op", "")])
        	for want in [["message", "Hello {link:hearts}", "", ""], ["navi", "", "Happy_01", ""], ["sound", "", "sounds/chime.wav", "loop"], ["travel", "", "HyruleField_Child", ""]]:
        		if not made.has(want):
        			fail("%s was not kept: %s" % [want, made])
        	if made.size() != 6 or made[1][0] != "wait" or made[5][0] != "spawn" or made[5][2] != ":PaleWolf":
        		fail("the actions are %s" % [made])
        	if said(card()).contains("Error") or said(card()).contains("Note:"):
        		print("MORE card ", said(card()))
        	# Changing a value of one actor offers the mod's own first too.
        	await press(card(), "AddAction")
        	await choose(card(), "change", -1)
        	# A sound that is not there.
        	var sound = card().find_children("SoundList", "PanelContainer", true, false)[0].get_parent()
        	await write(sound, "sounds/none.ogg")
        	if not said(card()).contains("this mod has no file sounds/none.ogg"):
        		fail("a sound that is not there is not said")
        	await press(blocks, "Undo")
        	await press(blocks, "Undo")
        	await press(blocks, "Undo")
        	var code = FileAccess.get_file_as_string(MOD + "/src/blocks-main.generated.ts")
        	for part in ["own(\"PaleWolf\")", "18.5", "sounds/chime.wav"]:
        		if not code.contains(part):
        			fail("the script has no " + part)
        	# The boxes of a card read from the file are written back as they were: one in each other card is entered again.
        	var n = 2
        	while card(n) != null:
        		for box in card(n).find_children("*", "LineEdit", true, false):
        			if box.is_visible_in_tree() and box.editable:
        				box.text_submitted.emit(box.text)
        				await wait(1)
        				break
        		n += 1
        	if n != 29:
        		fail("there are %d cards" % n)
        	# Read again, the first card shows what was made.
        	blocks.call("Load", ProjectSettings.globalize_path("res://"))
        	await wait(20)
        	var shown = []
        	for box in card().find_children("*", "LineEdit", true, false):
        		if box.visible:
        			shown.append(box.text)
        	for want in [":PaleWolf", "Bridge", "18.5", "openForest", "Hello {link:hearts}", "Happy_01", "sounds/chime.wav"]:
        		if not shown.has(want):
        			fail("read again, no box shows %s: %s" % [want, shown])
        	await flags()
        	await talks()
        	await doings()
        	finish()

        # What the game is doing: heard, and tested.
        func doings():
        	await choose(card(), "the game goes to")
        	var heard = offers(card(), "DoingList")
        	if heard.size() != 6 or heard[0] != "    [any change]" or not heard[2].begins_with("menu    ["):
        		fail("the trigger offers %s" % [heard])
        	await pick(card(), "DoingList", "menu")
        	if first()["when"] != {"kind": "doing", "arg": "menu"}:
        		fail("what the game goes to was not kept: %s" % [first()["when"]])
        	await press(card(), "AddCondition")
        	await choose(card(), "what the game is doing", -1)
        	var tested = offers(card(), "DoingList", 1)
        	if tested.size() != 5:
        		fail("the condition offers %s" % [tested])
        	await pick(card(), "DoingList", "scene", 1)
        	print("MORE doings ", first()["when"], first()["and"])
        	if not JSON.stringify(first()["and"]).contains("scene"):
        		fail("what the game is doing was not kept: %s" % [first()["and"]])
        	await write(card().find_children("DoingList", "PanelContainer", true, false)[0].get_parent(), "sleep")
        	if not said(card()).contains("sleep"):
        		fail("something the game never does is not said: " + said(card()))
        	await press(blocks, "Undo")

        # The mod's own conversations: heard, tested and started, and one that gets another name in the FileSystem dock.
        func talks():
        	await choose(card(), "a conversation ends")
        	var heard = offers(card(), "TalkList")
        	if heard != ["    [any conversation]", "Alone    [this mod's]", "Lost    [this mod's]", "Other    [this mod's]"]:
        		fail("the conversations offered to the trigger are %s" % [heard])
        	await pick(card(), "TalkList", "Lost")
        	if first()["when"] != {"kind": "talk-ends", "arg": "Lost"}:
        		fail("the conversation was not kept: %s" % [first()["when"]])
        	await pick(card(), "TalkList", "    [any")
        	if first()["when"]["arg"] != "":
        		fail("any conversation was not kept: %s" % [first()["when"]])
        	await pick(card(), "TalkList", "Lost")
        	await press(card(), "AddCondition")
        	await choose(card(), "which conversation", -1)
        	await pick(card(), "TalkList", "Other", 1)
        	await press(card(), "AddCondition")
        	await choose(card(), "the conversation open", -1)
        	var open = offers(card(), "TalkList", 2)
        	if open.is_empty() or open[-1] != "none    [no conversation of this mod]":
        		fail("the condition offers %s" % [open])
        	await pick(card(), "TalkList", "none", 2)
        	await choose(card(), "start a conversation")
        	var starts = offers(card(), "TalkList", 3)
        	if starts != ["Lost    [in KokiriForest_Child]", "Other    [in KokiriForest_Child]", "Alone    [needs \"Can start by itself in\", in the conversation]"]:
        		fail("the conversations offered to start are %s" % [starts])
        	await pick(card(), "TalkList", "Alone", 3)
        	print("MORE talks ", first())
        	if first()["then"][0]["kind"] != "talk" or first()["then"][0]["name"] != "Alone":
        		fail("the start was not kept: %s" % [first()["then"][0]])
        	if not said(card()).contains("Note: the conversation Alone cannot start by itself"):
        		fail("a conversation with no map is not said: " + said(card()))
        	await pick(card(), "TalkList", "Lost", 3)
        	if said(card()).contains("cannot start by itself"):
        		fail("the note stays")
        	# (what the dock does at a rename)
        	DirAccess.rename_absolute(MOD + "/talks/Lost.json", MOD + "/talks/Found.json")
        	EditorInterface.get_file_system_dock().files_moved.emit("res://mod/talks/Lost.json", "res://mod/talks/Found.json")
        	await wait(150)
        	if first()["when"]["arg"] != "Found" or first()["then"][0]["name"] != "Found":
        		fail("the blocks do not follow the new name: %s" % [first()])
        	var shown = []
        	for box in card().find_children("*", "LineEdit", true, false):
        		shown.append(box.text)
        	if shown.count("Found") != 2 or shown.has("Lost"):
        		fail("the card does not show the new name: %s" % [shown])

        func flags():
        	var dock = null
        	for found in EditorInterface.get_base_control().find_children("Flags", "VBoxContainer", true, false):
        		if found.has_method("Refresh"):
        			dock = found
        	if dock == null:
        		fail("there is no Flags dock")
        		return
        	var list = dock.find_children("*", "ItemList", true, false)[0]
        	var kept = dock.find_child("Kept", true, false)
        	list.item_selected.emit(0)
        	if kept == null or kept.button_pressed:
        		fail("the flag is shown as kept")
        		return
        	kept.button_pressed = true
        	dock.find_child("SaveFlag", true, false).pressed.emit()
        	await wait()
        	if not list.get_item_text(0).ends_with("kept in the save"):
        		fail("the list says " + list.get_item_text(0))

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
