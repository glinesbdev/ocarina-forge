using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Boxes of several names in the Blocks panel of a real editor: added, taken away, pasted, undone, and given to a function's list.</summary>
[Trait("Area", "Blocks")]
public sealed class BlockListsPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-list-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task SeveralNamesHaveABoxEachInTheCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticActors.Write(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        foreach (string id in new[] { "Bubble1", "Bubble2" }) OwnActors.Set(project, id, OwnActors.From, "Enemy_Wolfos");
        ProjectFlags.Put(project, new ProjectFlag("Door_A"));
        var any = new ValueCondition("any", "0");
        // Each kind of list, to be read into the panel and written back as it was; then the cards the check builds on.
        BlockRow finish = Blocks.NewFunction("finish encounter") with
        {
            Inputs = [new BlockInput("enemies", "", "actor"), new BlockInput("doors", "Door_A", "flag")],
            And = [new BlockCondition("defeated", "{enemies}", "all", "")], Then = [new BlockAction("set-flag", Name: "{doors}", Number: "1")],
        };
        List<BlockRow> before =
        [
            finish,
            new(new BlockTrigger("died", ":Bubble1, :Bubble2", null, "all"), any, [new BlockCondition("defeated", ":Bubble1, :Bubble2", "notAll", "")],
                [new BlockAction("run", Name: "finish encounter") { Inputs = new() { ["enemies"] = ":Bubble1, :Bubble2", ["doors"] = "Door_A, Door_B" } }]),
            new(new BlockTrigger("map", "KokiriForest_Child, HyruleField_Child"), any, [], [Blocks.Log("{map:file}")]),
            new(new BlockTrigger("item", "Item_Bomb, Item_DekuNut"), any, [], [Blocks.Log("{item:file}")]),
        ];
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null), .. before]);

        string shared = GameBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + Check).Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        // The function's first input was then given another name, which follows into the cards that run it.
        var after = Blocks.Read(project).Rows;
        Assert.Equal(Blocks.Serialize(before).Replace("\"enemies\"", "\"foes\"").Replace("{enemies}", "{foes}"), Blocks.Serialize([.. after.Skip(1).Take(4)]));
        Assert.All(Blocks.AllProblems(after), Assert.Empty);
    }

    const string Check = """
        func names(root, list):
        	var found = []
        	for panel in root.find_children(list, "PanelContainer", true, false):
        		if panel.get_parent().is_visible_in_tree():
        			found.append(panel.get_parent().text)
        	return found

        func box_of(root, list, nth):
        	return root.find_children(list, "PanelContainer", true, false)[nth].get_parent()

        func rows():
        	return JSON.parse_string(FileAccess.get_file_as_string(MOD + "/.blocks/main.json"))["rows"]

        # The visible button of that name (each box has one, and most are hidden).
        func push(root, name):
        	for button in root.find_children(name, "Button", true, false):
        		if button.is_visible_in_tree():
        			button.pressed.emit()
        			await wait()
        			return
        	fail("no button %s is shown" % name)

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
        	# What the file has is shown a box each.
        	if names(card(3), "ActorList") != [":Bubble1", ":Bubble2", ":Bubble1", ":Bubble2"] or names(card(3), "GivenList") != [":Bubble1", ":Bubble2", "Door_A", "Door_B"]:
        		fail("the boxes of a kept rule are %s and %s" % [names(card(3), "ActorList"), names(card(3), "GivenList")])
        	if card(3).find_child("AnyOrAll", true, false).selected != 1:
        		fail("a kept rule does not say all of these")
        	# One name, one more, and all of them.
        	await choose(card(), "actors are defeated")
        	if names(card(), "ActorList") != [""]:
        		fail("a new rule on defeated actors has the boxes %s" % [names(card(), "ActorList")])
        	await pick(card(), "ActorList", ":Bubble1")
        	if first()["when"] != {"kind": "died", "arg": ":Bubble1"}:
        		fail("one name is kept as %s" % [first()["when"]])
        	await push(card(), "AddName")
        	if first()["when"]["arg"] != ":Bubble1" or names(card(), "ActorList").size() != 2:
        		fail("an empty box was kept, or none came")
        	await pick(card(), "ActorList", ":Bubble2", 1)
        	await choose(card(), "all of these")
        	if first()["when"] != {"kind": "died", "arg": ":Bubble1, :Bubble2", "which": "all"}:
        		fail("two names and all of them are kept as %s" % [first()["when"]])
        	if card().find_child("*", true, false) == null or not blocks.find_children("*", "CodeEdit", true, false)[0].text.contains("allDefeated([own(\"Bubble1\"), own(\"Bubble2\")]"):
        		fail("the code shown does not wait for all")
        	# Taken away, and back with Undo.
        	await push(card(), "RemoveName")
        	if first()["when"]["arg"] != ":Bubble2" or names(card(), "ActorList") != [":Bubble2"]:
        		fail("a name taken away leaves %s" % [first()["when"]])
        	await press(blocks, "Undo")
        	if names(card(), "ActorList") != [":Bubble1", ":Bubble2"]:
        		fail("Undo shows the boxes %s" % [names(card(), "ActorList")])
        	# Several pasted into one box have a box each; one that is nobody's is said.
        	await write(box_of(card(), "ActorList", 1), ":Bubble2,:Gone")
        	if names(card(), "ActorList") != [":Bubble1", ":Bubble2", ":Gone"] or first()["when"]["arg"] != ":Bubble1, :Bubble2, :Gone":
        		fail("pasted names are %s" % [names(card(), "ActorList")])
        	if not said(card()).contains("no actor of its own called Gone"):
        		fail("a name nobody has is not said: " + said(card()))
        	await press(blocks, "Undo")
        	# The condition.
        	await press(card(), "AddCondition")
        	await choose(card(), "these actors")
        	if not said(card()).contains("name the actors"):
        		fail("a condition on nobody is not said: " + said(card()))
        	await write(box_of(card(), "ActorList", 2), ":Bubble1, :Bubble2")
        	await choose(card(), "are not all defeated")
        	if first()["and"] != [{"subject": "defeated", "arg": ":Bubble1, :Bubble2", "op": "notAll", "value": ""}]:
        		fail("the condition is kept as %s" % [first()["and"]])
        	# A function's list is given a box each, and what the rule's event brought is offered.
        	await choose(card(), "run a function", -1)
        	await pick(card(), "FunctionList", "finish encounter")
        	if names(card(), "GivenList") != ["", ""]:
        		fail("the function's lists have the boxes %s" % [names(card(), "GivenList")])
        	if not said(card()).contains("Add actors or objects to enemies for finish encounter"):
        		fail("a list given nothing is not said: " + said(card()))
        	var offered = offers(card(), "GivenList")
        	if not offered.any(func(item): return item.begins_with("{actor:file}")) or not offered.any(func(item): return item.begins_with(":Bubble1")):
        		fail("the list is offered %s" % [offered.slice(0, 6)])
        	await pick(card(), "GivenList", ":Bubble1")
        	await push(card().find_child("Given1", true, false), "AddName")
        	await pick(card(), "GivenList", "{actor:file}", 1)
        	if first()["then"][0]["inputs"] != {"enemies": ":Bubble1, {actor:file}"}:
        		fail("the list is given as %s" % [first()["then"]])
        	if said(card()).contains("Note:") or said(card()).contains("finish encounter:"):
        		fail("the finished card says " + said(card()))
        	# An input's new name follows into the lists and conditions that hold it.
        	await write(hinted(card(2), "input's name"), "foes")
        	if names(card(2), "ActorList") != ["", "{foes}"] or not first()["then"][0]["inputs"].has("foes"):
        		fail("the new name: %s, %s" % [names(card(2), "ActorList"), first()["then"]])
        	# A new function's input, made a list and one value again.
        	await press(blocks, "AddFunction")
        	var made = card(6)
        	await press(made, "AddInput")
        	await choose(card(6), "a list of items")
        	if rows()[5]["inputs"] != [{"name": "items", "value": "", "list": "item"}] or names(card(6), "ItemList") != [""]:
        		fail("a list of items is %s" % [rows()[5]["inputs"]])
        	await choose(card(6), "one value")
        	if rows()[5]["inputs"][0].has("list") or not card(6).find_children("Names", "", true, false).is_empty():
        		fail("one value again is %s" % [rows()[5]["inputs"]])
        	# The boxes of the cards read from the file are written back as they were.
        	for n in [2, 3, 4, 5]:
        		for box in card(n).find_children("*", "LineEdit", true, false):
        			if is_instance_valid(box) and box.is_visible_in_tree() and box.editable:
        				box.text_submitted.emit(box.text)
        				await wait(1)
        	finish()

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
