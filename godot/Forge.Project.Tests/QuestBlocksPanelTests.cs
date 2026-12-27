using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own quests and items in the Blocks panel of a real editor: chosen, kept, read back, and followed to a new name.</summary>
[Trait("Area", "Blocks")]
public sealed class QuestBlocksPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-quest-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AQuestItsStepAndAnItemAreChosenInTheCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        OwnItems.Set(project, "MoonDisc", OwnItems.From, SyntheticItems.Disc);
        OwnQuests.Save(project, "Errand", new OwnQuest
        {
            Key = "SubEvent_FTest", Title = "The Errand", End = "It was done.",
            Steps = [new() { Id = "Seek", Text = "Wren lost her hat.", Next = "Look." }, new() { Id = "Found", Text = "It was in the tree.", Next = "Take it." }, new() { Id = "Thanks", Text = "She has it.", Next = "Listen." }],
        });
        OwnQuests.Save(project, "Half", OwnQuest.New(""));
        BlockAction Say(string text) => Blocks.Log(text);
        BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
        // Each new kind, to be read into the panel and written back as it was; then the card the check builds on.
        List<BlockRow> before =
        [
            When("quest", "Errand", Say("a")) with { When = new BlockTrigger("quest", "Errand", "Thanks") }, When("quest", "", Say("b")) with { When = new BlockTrigger("quest", "", "done") },
            When("saved", "", new BlockAction("quest", "Found", "Errand"), new BlockAction("quest", "done", "Errand"), new BlockAction("give-item", "", ":MoonDisc", "1")) with
                { And = [new("quest", "Errand", "before", "Found"), new("quest", "Errand", "done", ""), new("item", ":MoonDisc", "ge", "1")] },
            Blocks.NewFunction("finish") with { Inputs = [new BlockInput("which", "Errand")], Then = [new BlockAction("quest", "done", "{which}")] },
        ];
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null), .. before]);

        string shared = GameBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + Check).Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge_scripts/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        var after = Blocks.Read(project).Rows;
        Assert.Equal(Blocks.Serialize(before).Replace("Errand", "Hat").Replace("{which}", "{quest}").Replace("\"which\"", "\"quest\""), Blocks.Serialize(after.Skip(1).ToList()));
    }

    const string Check = """
        func shows(root, words):
        	for button in root.find_children("*", "OptionButton", true, false):
        		if button.is_visible_in_tree() and button.selected >= 0 and button.get_item_text(button.selected) == words:
        			return true
        	return false

        func run():
        	await wait(120)
        	EditorInterface.set_main_screen_editor("Scripts")
        	await wait()
        	blocks = EditorInterface.get_editor_main_screen().find_child("Blocks", true, false)
        	for button in EditorInterface.get_editor_main_screen().find_children("*", "Button", true, false):
        		if button.text == "Blocks":
        			button.button_pressed = true
        	await wait(20)
        	if card() == null:
        		fail("the cards are not shown")
        		return finish()
        	# The trigger: any quest and step until one is chosen.
        	await choose(card(), "a quest gets to a step")
        	if first()["when"] != {"kind": "quest", "arg": ""} or not shows(card(), "any quest") or not shows(card(), "any step, or its end"):
        		fail("a new rule on a quest is %s" % [first()["when"]])
        	await choose(card(), "Errand: The Errand")
        	await choose(card(), "2: Found")
        	if first()["when"] != {"kind": "quest", "arg": "Errand", "step": "Found"}:
        		fail("the step was not kept: %s" % [first()["when"]])
        	for box in card().find_child("Quest", true, false).get_parent().find_children("*", "LineEdit", false, false):
        		if box.visible:
        			fail("the quest can be typed")
        	await choose(card(), "Done: the quest is over")
        	if first()["when"]["step"] != "done":
        		fail("the end was not kept")
        	await press(blocks, "Undo")
        	if first()["when"]["step"] != "Found" or not shows(card(), "2: Found"):
        		fail("Undo did not bring the step back")
        	# One that is not finished is offered and said.
        	await choose(card(), "Half:  (not finished)")
        	if not said(card()).contains("The quest Half is not finished") or first()["when"].has("step"):
        		fail("the quest that is not finished: %s, %s" % [first()["when"], said(card())])
        	await press(blocks, "Undo")
        	# The question, with the step only where it is about one.
        	await press(card(), "AddCondition")
        	await choose(card(), "a quest")
        	if not shows(card(), "Choose the quest") or not said(card()).to_lower().contains("choose the quest"):
        		fail("a question of no quest is not said: " + said(card()))
        	await choose(card(), "Errand: The Errand", 1)
        	if first()["and"][0]["op"] != "done" or said(card()).to_lower().contains("choose the quest"):
        		fail("the question is %s" % [first()["and"]])
        	await choose(card(), "is before")
        	if not shows(card(), "Choose the step"):
        		fail("no step is asked for")
        	await choose(card(), "3: Thanks", 1)
        	print("MORE question ", first()["and"])
        	if first()["and"][0]["arg"] != "Errand" or first()["and"][0]["op"] != "before" or first()["and"][0]["value"] != "Thanks":
        		fail("the question was not kept: %s" % [first()["and"]])
        	# The action begins at the quest's first step.
        	await choose(card(), "move a quest on")
        	await choose(card(), "Errand: The Errand", 2)
        	if first()["then"][0]["name"] != "Errand" or first()["then"][0]["text"] != "Seek":
        		fail("the action is %s" % [first()["then"]])
        	await choose(card(), "Done: the quest is over", 1)
        	if first()["then"][0]["text"] != "done":
        		fail("the end is not kept: %s" % [first()["then"]])
        	# Items: the author's own first, in an action and in a question.
        	await press(card(), "AddAction")
        	await choose(card(), "change", -1)
        	await choose(card(), "how many Link holds of", -1)
        	var items = offers(card(), "ItemList")
        	if items.is_empty() or items[0] != ":MoonDisc    [this mod's · Moon Disc]" or items.size() < 2:
        		fail("the items offered are %s" % [items.slice(0, 3)])
        	await pick(card(), "ItemList", ":MoonDisc")
        	if first()["then"][1]["name"] != ":MoonDisc" or said(card()).contains("Note:"):
        		fail("the item was not kept: %s, %s" % [first()["then"], said(card())])
        	await write(card().find_children("ItemList", "PanelContainer", true, false)[0].get_parent(), ":Gone")
        	if not said(card()).contains("your project has no item Gone"):
        		fail("an item that is not there is not said: " + said(card()))
        	await press(blocks, "Undo")
        	# A function's input stands for a quest, and its new name is shown in the choice.
        	if not shows(card(5), "{which}: this function's input"):
        		fail("the input is not shown")
        	await write(hinted(card(5), "input's name"), "quest")
        	if not shows(card(5), "{quest}: this function's input"):
        		fail("the input's new name is not shown")
        	# The boxes of a card read from the file are written back as they were.
        	for n in [2, 3, 4]:
        		for box in card(n).find_children("*", "LineEdit", true, false):
        			if box.is_visible_in_tree() and box.editable:
        				box.text_submitted.emit(box.text)
        				await wait(1)
        	# (what the dock does at a rename)
        	DirAccess.rename_absolute(MOD + "/quests/Errand.json", MOD + "/quests/Hat.json")
        	EditorInterface.get_file_system_dock().files_moved.emit("res://mod/quests/Errand.json", "res://mod/quests/Hat.json")
        	await wait(150)
        	if first()["when"]["arg"] != "Hat" or first()["and"][0]["arg"] != "Hat" or first()["then"][0]["name"] != "Hat":
        		fail("the blocks do not follow the new name: %s" % [first()])
        	if not shows(card(), "Hat: The Errand") or shows(card(), "Errand (gone)"):
        		fail("the card does not show the new name")
        	var code = FileAccess.get_file_as_string(MOD + "/src/blocks-main.generated.ts")
        	for part in ["quests.onStep(\"Hat\", \"Found\"", "quests.is(\"Hat\", \"before\", \"Thanks\")", "quests.complete(\"Hat\")", "own(\"MoonDisc\")"]:
        		if not code.contains(part):
        			fail("the script has no " + part)
        	finish()

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
