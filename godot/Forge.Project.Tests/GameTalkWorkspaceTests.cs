using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Putting steps of the author's own into the game's conversations in the Forge tab, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Dialogue")]
public sealed class GameTalkWorkspaceTests : IDisposable
{
    const string Name = "Test_Talk", Sign = "Test_Sign";

    readonly TempFolder _root = new("forge-game-talk-tab");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task TheGamesConversationTakesWhatAnOwnOneHas()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(dump);
        foreach (var (name, talks) in new[] { (Name, true), (Sign, false) })
            File.WriteAllBytes(Path.Combine(DumpFolder.Open(dump).Romfs, $"Event/EventFlow/{name}.bfevfl"), SyntheticEventFlow.Write(new EventFile(name, [GameTalkTests.Chart(talks) with { Name = name }], [])));
        File.WriteAllBytes(Path.Combine(DumpFolder.Open(dump).Romfs, "Mals/USen.Product.110.sarc"), SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game hello"u8.ToArray()), ("Ask", "Game asks"u8.ToArray()), ("0001", "Game yes"u8.ToArray()), ("0002", "Game no"u8.ToArray()), ("No", "Game no more"u8.ToArray()), ("Bye", "Game bye"u8.ToArray())]),
            [OwnEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([("Npc_Test_Name", "x"u8.ToArray())]),
        }));
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", SyntheticTalks.Map));
        ProjectFlags.Put(Project, new ProjectFlag("Helped"));
        ProjectFlags.Put(Project, new ProjectFlag("Count", Number: true));
        OwnTalks.Save(Project, "Mine", new OwnTalk { Steps = [new TalkStep { Id = 1, Do = TalkDo.Say, Text = "Mine alone" }] });

        const string helpers = OwnTalkWorkspaceTests.Check;
        GodotRun.AddPlugin(Project, "talk_check", ModFilesDockTests.Shared.Replace("__PROJECT__", Project.Replace('\\', '/'))
            + helpers[..helpers.IndexOf("func run", StringComparison.Ordinal)] + Check + helpers[helpers.IndexOf("func mouse", StringComparison.Ordinal)..]);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        Assert.Contains(last, settings);
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/talk_check/plugin.cfg\""));
        string log = await GodotRun.Checks(Project, "FILES");

        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
        // What the tab made is what an export takes.
        var (edit, problems) = Conversations.Read(Project, Name);
        Assert.Empty(problems);
        Assert.Equal([new TalkSpot(TalkAt.Way, "Pick", 1)], edit.Talks.Select(item => item.At));
        var mod = ModOverlay.Collect(DumpFolder.Open(dump), Project, LongshotManifest.Toml, "local/test");
        Assert.DoesNotContain(mod.Warnings, line => line.Contains("not exported"));
        Assert.Contains(mod.Files, file => file.Path == $"patches/forge-talk/{Name}.json");
        Assert.Contains(mod.Files, file => file.Path == $"patches/forge-talk/{Sign}.json");
    }

    const string Check = """
        func file(flow = "Test_Talk"):
        	var path = "res://mod/flows/%s.edit.json" % flow
        	return JSON.parse_string(text_of(path)) if FileAccess.file_exists(path) else {"steps": []}

        func placed(key = "talks"):
        	return file().get(key, [])

        # A + by what it says of who comes by there, and with a step's name the one before that step.
        func insert(tip, step = ""):
        	for node in walk(dialog()):
        		if node is MenuButton and node.name == "Insert" and node.is_visible_in_tree() and node.tooltip_text.contains(tip):
        			if step == "" or node.get_parent().get_children().any(func(other): return other is PanelContainer and other.tooltip_text == step):
        				return node
        	fail("no + that says %s %s" % [tip, step])
        	return null

        func put(at, kind):
        	at.get_popup().id_pressed.emit(kind)
        	await wait(6)

        func game(step):
        	for node in walk(dialog()):
        		if node is PanelContainer and str(node.name).begins_with("FlowCard") and node.tooltip_text == step:
        			return node
        	fail("no card for " + step)
        	return null

        func click_game(step):
        	var event = InputEventMouseButton.new()
        	event.button_index = MOUSE_BUTTON_LEFT
        	event.pressed = true
        	game(step).gui_input.emit(event)
        	await wait(6)

        func run():
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	tab().OpenFlow("Test_Talk", "Talk")
        	await wait(10)

        	# One + is enough before a step that one way leads to. Where more do, each way has its own.
        	expect("the + does not say who comes by", insert("however Link gets here", "Wait") != null)
        	expect("the answer's own + is for more than that answer", insert("only after this answer") != null)
        	var menu = insert("before this step", "Ask")
        	menu.about_to_popup.emit()
        	var kinds = range(menu.get_popup().item_count).map(func(i): return menu.get_popup().get_item_text(i))
        	expect("a cutscene at the end is offered: %s" % [kinds], not kinds.any(func(text): return text.contains("cutscene")))
        	expect("rupees are not offered", kinds.any(func(text): return text.contains("upees")))

        	# A check in one answer's way, by each thing a way can go by.
        	await put(insert("only after this answer"), 2)
        	expect("nothing was put into the way: %s" % [file()], placed().size() == 1 and placed()[0].step == "Pick" and placed()[0].answer == 1)
        	expect("the frame does not say whose it is", says(dialog(), "Yours"))
        	await pick("GoesBy", "How many rupees")
        	await fill("Rupees", "10")
        	expect("it does not go by rupees: %s" % [file()], placed()[0].steps[0].rupees == 10)
        	await pick("GoesBy", "An item")
        	await fill("Item", "Obj_Rupee")
        	expect("it does not go by the item: %s" % [file()], placed()[0].steps[0].item == "Obj_Rupee" and not placed()[0].steps[0].has("rupees"))
        	await pick("GoesBy", "Whether Link is a child")
        	expect("it does not go by his age: %s" % [file()], placed()[0].steps[0].get("young") == true and problem() == "")
        	await pick("GoesBy", "A flag that holds")
        	await fill("Flag", "Helped")
        	expect("an on/off flag can be compared: " + problem(), problem() != "")
        	await fill("Flag", "Count")
        	await fill("Number", "3")
        	expect("it does not go by the number: %s %s" % [file(), problem()], placed()[0].steps[0].number == 3 and problem() == "")

        	# Counting, rupees, and a step of the game's to go on at, which a click chooses.
        	await put(plus("OwnEnd"), 4)
        	await fill("Flag", "Count")
        	await pick("Value", "Add to it")
        	await fill("Number", "2")
        	var steps = placed()[0].steps
        	expect("it does not count: %s" % [steps], steps.any(func(step): return step.do == "set" and step.get("number") == 2 and step.get("add") == true))
        	await press("Undo")
        	await press("Undo")
        	expect("undo does not go back: %s" % [placed()], not placed()[0].steps.any(func(step): return step.get("add") == true))
        	await press("Redo")
        	await press("Redo")
        	expect("redo does not go forward", placed()[0].steps.any(func(step): return step.get("add") == true))
        	var way = part("OwnCard1").get_parent().find_children("OwnEnd", "", true, false)
        	expect("the ways do not say that they go on", way.size() >= 2)
        	await put(way[0].get_parent().get_node("Insert"), 7)
        	expect("nowhere to go is no problem", problem().contains("Choose the step"))
        	await press("PickStep")
        	expect("nothing says what to click", status("Click"))
        	await click_game("Bye")
        	expect("the click did not choose it: %s" % [file()], text_of("res://mod/flows/Test_Talk.edit.json").contains("\"at\": \"Bye\""))
        	expect("its words are not shown", part("AtWords").text.contains("Game bye") and problem() == "")
        	expect("the click chose the card too", shown("OwnStep"))
        	await press("GoToStep")
        	expect("it does not go to the step", shown("GameText") and part("GameWords").text == "Game bye")

        	# What comes after, and what the game then does not do.
        	await put(insert("before this step", "Count"), 0)
        	await fill("Text", "In between")
        	expect("a plain line is not in the first form: %s" % [file()], file().steps == [{"step": "Count", "changes": [{"say": "In between", "then": "before"}]}] and placed().size() == 1)
        	for node in walk(dialog()):
        		if str(node.name).begins_with("Part") and node is PanelContainer and node.is_visible_in_tree() and node.get_parent().get_parent().find_children("*", "Label", true, false).any(func(label): return label.text == "In between"):
        			var event = InputEventMouseButton.new()
        			event.button_index = MOUSE_BUTTON_LEFT
        			event.pressed = true
        			node.gui_input.emit(event)
        			break
        	await wait(6)
        	await pick("PartAfter", "In place of")
        	expect("what is lost is not said", shown("Notes") and part("Notes").text.contains("Story"))
        	await press("Delete")
        	expect("the place is still there: %s" % [file()], file().steps.is_empty() and placed().size() == 1)

        	# A value of the game's, and back.
        	await click_game("Wait")
        	expect("the time is not in seconds", part("ValueFrames").text == "1")
        	await fill("ValueFrames", "2.5")
        	expect("the time is not kept: %s" % [file()], placed("values") == [{"step": "Wait", "set": {"Frames": 75.0}}])
        	await fill("ValueFrames", "soon")
        	part("ValueFrames").text_changed.emit("soon")
        	expect("no number is no problem", part("ValueProblems").text.contains("type a number") and placed("values")[0].set.Frames == 75)
        	await press("BackFrames")
        	expect("the game's is not back: %s" % [file()], placed("values").is_empty() and part("ValueFrames").text == "1")

        	# A question in other words, only here, with one of its answers.
        	await click_game("Ask")
        	expect("the answers are not there", part("GameAnswer1").text == "Game yes" and part("GameAnswer2").text == "Game no")
        	await fill("GameWords", "My question")
        	await fill("GameAnswer2", "My no")
        	expect("they are not kept: %s" % [file()], placed("here") == [{"step": "Ask", "text": "My question", "answers": [null, "My no"]}])
        	expect("the cards do not show them", says(dialog(), "My question") and says(dialog(), "My no") and says(dialog(), "Game yes"))
        	part("Result").button_pressed = true
        	await wait(6)
        	expect("the result does not show them", says(dialog(), "My question") and not dialog().find_children("Insert", "", true, false).any(func(node): return node.is_visible_in_tree()))
        	part("Result").button_pressed = false
        	await wait(6)

        	# For one entry point alone.
        	tab().OpenFlow("Test_Talk", "Later")
        	await wait(10)
        	await put(insert("only for when it starts at Later"), 0)
        	expect("it is not at the entry point: %s" % [file()], placed().any(func(one): return one.get("entry") == "Later"))
        	await press("Undo")
        	expect("it is not undone", not placed().any(func(one): return one.has("entry")))

        	# An own conversation in between has an undo of its own.
        	tab().OpenTalk("Mine")
        	await wait(10)
        	await fill("Text", "Mine still")
        	await press("Undo")
        	expect("the own one is not undone", talk("Mine").steps[0].text == "Mine alone")
        	expect("the game's went with it", placed("here").size() == 1 and placed().size() == 1)

        	# One where nobody speaks: Navi does, and the card says so.
        	tab().OpenFlow("Test_Sign", "Talk")
        	await wait(10)
        	await put(insert("before this step"), 0)
        	expect("the line is nobody's", says(dialog(), "Navi says") and part("Speaker").placeholder_text == "Navi")
        	await fill("Speaker", "A voice")
        	expect("the name is not kept: %s" % [file("Test_Sign")], file("Test_Sign").talks[0].steps[0].speaker == "A voice" and says(dialog(), "A voice says"))
        	print("FILES the end")

        """;
}
