using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own screens in the Blocks panel of a real editor: chosen, kept, read back, and followed to a new name.</summary>
[Trait("Area", "Blocks")]
public sealed class ScreenBlocksPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-screen-panel");

    public void Dispose() => _root.Dispose();

    /// <summary>A window with two buttons, as it is saved by Godot.</summary>
    internal const string Window = """
        [gd_scene format=3]

        [node name="Ask" type="VBoxContainer"]
        metadata/_screen = "window"

        [node name="Yes" type="Button" parent="."]
        text = "Yes"

        [node name="No" type="Button" parent="."]
        text = "No"
        metadata/_screen_closes = true

        """;

    /// <summary>One label, on the HUD or over someone.</summary>
    /// <param name="more">Lines of the topmost node, and of the text.</param>
    internal static string Shows(string name, string kind, string text, string over = "", string more = "") => $"""
        [gd_scene format=3]

        [node name="{name}" type="Control"]
        metadata/_screen = "{kind}"
        {over}

        [node name="Words" type="Label" parent="."]
        text = "{text}"
        {more}

        """;

    /// <summary>Writes scenes to the project as Godot has them and puts them in the list, as saving them there does.</summary>
    internal static void Write(string project, string name, string kind, string text, params string[] buttons)
    {
        Directory.CreateDirectory(Path.Combine(project, OwnScreens.Folder));
        File.WriteAllText(Path.Combine(project, OwnScreens.Folder, name + ".tscn"), text);
        OwnScreens.Put(project, OwnScreens.SceneOf(name), new(OwnScreens.SceneOf(name), kind, new ScreenNode
        {
            Name = name, Class = "VBoxContainer", Children = [.. buttons.Select(button => new ScreenNode { Name = button, Class = "Button", Text = new(button, 16, 23, "#ffffff") })],
        }));
    }

    [GodotFact]
    public async Task AScreenItsButtonAndWhetherItIsShownAreChosenInTheCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        ModOverlay.Create(project);
        Write(project, "Ask", OwnScreens.Window, Window, "Yes", "No");
        Write(project, "Purse", OwnScreens.Hud, Shows("Purse", "hud", "{link:rupees}"));
        Write(project, "Notes", OwnScreens.Page, Shows("Notes", "page", "Mine"), "Read");
        BlockAction Say(string text) => Blocks.Log(text);
        BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
        // Each new kind, to be read into the panel and written back as it was; then the card the check builds on.
        List<BlockRow> before =
        [
            When("screen-button", "Ask", new("screen", Name: "Purse", Number: "2.5"), new("screen", Name: "Ask", Op: "hide")) with { And = [new("button:name", "", "eq", "Yes"), new("screen", "Ask", "false", "")] },
            When("screen-button", "", Say("{button:name} of {screen:name}")) with { And = [new("screen:name", "", "ne", "Ask"), new("screen", "Purse", "true", "")] },
            Blocks.NewFunction("clear") with { Inputs = [new BlockInput("which", "Ask, Purse", "screen")], Then = [new("screen", Name: "{which}", Op: "hide")] },
        ];
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null), .. before]);

        string shared = GameBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + Check).Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        var after = Blocks.Read(project).Rows;
        Assert.Equal(Blocks.Serialize(before).Replace("\"Ask", "\"Duel"), Blocks.Serialize(after.Skip(1).ToList()));
        Assert.Contains("screens.took(", File.ReadAllText(Path.Combine(ModScripts.Path(project), "blocks-helpers.generated.ts")));
        // The screen the tick made is one of the mod's, not there from the start, and what it says is what was taken.
        var taken = OwnScreens.Read(project).Single(screen => screen.Name == "Taken");
        Assert.Equal((OwnScreens.Hud, true, true, OwnScreens.UsualStay), (taken.Kind, taken.ByTaking, taken.ByRule, taken.Stays));
        Assert.True(OwnScreens.PicturesTaken(taken));
        Assert.Subset(OwnScreens.All(taken.Root).SelectMany(node => ScreenValues.Pieces(node.Text?.Text ?? "", taken.Has)).Where(piece => piece.Value is not null).Select(piece => piece.Text).ToHashSet(), new HashSet<string> { "item:taken", "item:left" });
        Assert.Empty(OwnScreens.Problems(taken));
    }

    const string Check = """
        func names(items):
        	return items.map(func(item): return item.get_slice("    [", 0))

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
        	# The trigger offers what has a button, and any.
        	await choose(card(), "a button of a screen is pressed")
        	if first()["when"] != {"kind": "screen-button", "arg": ""}:
        		fail("a new rule on a button is %s" % [first()["when"]])
        	var offered = names(offers(card(), "ScreenList"))
        	if offered != ["any screen", "Ask", "Notes"] and offered != ["", "Ask", "Notes"]:
        		fail("the screens with buttons are %s" % [offered])
        	await pick(card(), "ScreenList", "Ask")
        	if first()["when"]["arg"] != "Ask":
        		fail("the screen was not kept: %s" % [first()["when"]])
        	# Which button: those of that screen.
        	await press(card(), "AddCondition")
        	await choose(card(), "which button")
        	offered = names(offers(card(), "ButtonList"))
        	if offered != ["Yes", "No"]:
        		fail("the buttons are %s" % [offered])
        	await pick(card(), "ButtonList", "No")
        	if first()["and"][0]["subject"] != "button:name" or first()["and"][0]["value"] != "No" or said(card()).contains("Note:"):
        		fail("the button was not kept: %s, %s" % [first()["and"], said(card())])
        	# Whether one is shown.
        	await press(card(), "AddCondition")
        	await choose(card(), "a screen", 1)
        	await pick(card(), "ScreenList", "Purse", 1)
        	await choose(card(), "is not shown")
        	if first()["and"][1]["subject"] != "screen" or first()["and"][1]["arg"] != "Purse" or first()["and"][1]["op"] != "false":
        		fail("the question was not kept: %s" % [first()["and"]])
        	# The action: for some seconds, or hidden, which has none.
        	await choose(card(), "show or hide a screen")
        	offered = names(offers(card(), "ScreenList", 2))
        	if offered != ["Ask", "Purse"]:
        		fail("the screens a rule can show are %s" % [offered])
        	await pick(card(), "ScreenList", "Purse", 2)
        	await write(hinted(card(), "seconds"), "3")
        	if first()["then"][0]["name"] != "Purse" or first()["then"][0]["number"] != "3":
        		fail("the action is %s" % [first()["then"]])
        	await choose(card(), "hide it")
        	if first()["then"][0]["op"] != "hide" or seen("seconds"):
        		fail("the hiding is %s" % [first()["then"]])
        	await press(blocks, "Undo")
        	if first()["then"][0].get("op", "") != "" or first()["then"][0]["number"] != "3":
        		fail("Undo did not bring the showing back: %s" % [first()["then"]])
        	# One that is not there is said, and so is a page, which no rule shows.
        	await write(card().find_children("ScreenList", "PanelContainer", true, false)[2].get_parent(), "Gone")
        	if not said(card()).contains("no screen called Gone"):
        		fail("a screen that is not there is not said: " + said(card()))
        	await press(blocks, "Undo")
        	await write(card().find_children("ScreenList", "PanelContainer", true, false)[2].get_parent(), "Notes")
        	if not said(card()).contains("a page of the + menu"):
        		fail("a page that is shown is not said: " + said(card()))
        	await press(blocks, "Undo")
        	# The game's own HUD: a part or all of it, for some seconds, or shown again, which has none.
        	await press(card(), "AddAction")
        	await choose(card(), "hide or show the game's HUD", -1)
        	if first()["then"][1]["name"] != "everything":
        		fail("a new one hides %s" % [first()["then"]])
        	offered = names(offers(card(), "HudList", 0))
        	if offered.size() != 7 or offered[0] != "everything" or not "lockOn" in offered:
        		fail("the parts of the HUD are %s" % [offered])
        	await pick(card(), "HudList", "minimap", 0)
        	await write(last_hinted(card(), "seconds"), "4")
        	if first()["then"][1]["name"] != "minimap" or first()["then"][1]["number"] != "4":
        		fail("the hiding of the HUD is %s" % [first()["then"]])
        	await choose(card(), "show it again", -1)
        	if first()["then"][1]["op"] != "show" or last_hinted(card(), "seconds") != hinted(card(), "seconds"):
        		fail("the showing of the HUD is %s" % [first()["then"]])
        	await press(card(), "AddCondition")
        	await choose(card(), "the game's HUD", -1)
        	await pick(card(), "HudList", "lockOn", 0)
        	await choose(card(), "is not hidden", -1)
        	if first()["and"][2]["subject"] != "hud" or first()["and"][2]["arg"] != "lockOn" or first()["and"][2]["op"] != "false":
        		fail("the question of the HUD was not kept: %s" % [first()["and"]])
        	for n in 12:
        		if first()["then"].size() > 1:
        			await press(blocks, "Undo")
        	if first()["then"].size() != 1 or first()["and"].size() != 2 or first()["then"][0]["number"] != "3":
        		fail("Undo did not take the HUD's back: %s" % [first()])
        	# What a rule takes is shown when its box is ticked: a screen for it is made, once.
        	expect_tick(false, "an action that shows a screen")
        	await press(card(), "AddAction")
        	await choose(card(), "change", -1)
        	await choose(card(), "Link's rupees", -1)
        	await choose(card(), "increase by", -1)
        	expect_tick(false, "a rise of the rupees")
        	await choose(card(), "decrease by", -1)
        	expect_tick(true, "a fall of the rupees")
        	await choose(card(), "how many Link holds of", -1)
        	await choose(card(), "decrease by", -1)
        	expect_tick(true, "an action that takes an item")
        	await pick(card(), "ItemList", "Item_")
        	if first()["then"][1].has("show"):
        		fail("a new action shows what it takes: %s" % [first()["then"]])
        	await tick(true)
        	if first()["then"][1].get("show") != true or not ticked():
        		fail("the tick was not kept: %s" % [first()["then"]])
        	if not FileAccess.file_exists("res://ui/Taken.tscn") or not FileAccess.file_exists("res://ui/game.tres"):
        		fail("the tick makes no screen")
        	if not "_screen_by_taking" in FileAccess.get_file_as_string("res://ui/Taken.tscn") or "_screen_by_rule" in FileAccess.get_file_as_string("res://ui/Taken.tscn"):
        		fail("the screen it makes does not open by itself")
        	if said(card()).contains("no screen of this mod shows"):
        		fail("the screen it makes is not seen: " + said(card()))
        	await tick(false)
        	if first()["then"][1].has("show"):
        		fail("the tick cannot be taken away: %s" % [first()["then"]])
        	await tick(true)
        	if FileAccess.file_exists("res://ui/Taken 2.tscn"):
        		fail("a second tick makes a second screen")
        	# What Link gets has a tick of its own, for what the game does not show.
        	await choose(card(), "increase by", -1)
        	expect_tick(false, "an action that gives an item")
        	if first()["then"][1].get("show") != true or not FileAccess.file_exists("res://ui/Given.tscn"):
        		fail("what is given and the game does not show is not ticked: %s" % [first()["then"]])
        	await press(blocks, "Undo")
        	expect_tick(true, "the same after an undo")
        	if not ticked():
        		fail("Undo did not bring the tick back")
        	# The boxes of a card read from the file are written back as they were.
        	for n in [2, 3, 4]:
        		for box in card(n).find_children("*", "LineEdit", true, false):
        			if box.is_visible_in_tree() and box.editable:
        				box.text_submitted.emit(box.text)
        				await wait(1)
        	# (what the dock does at a rename)
        	DirAccess.rename_absolute(ProjectSettings.globalize_path("res://ui/Ask.tscn"), ProjectSettings.globalize_path("res://ui/Duel.tscn"))
        	EditorInterface.get_file_system_dock().files_moved.emit("res://ui/Ask.tscn", "res://ui/Duel.tscn")
        	await wait(150)
        	if first()["when"]["arg"] != "Duel" or card().find_children("ScreenList", "PanelContainer", true, false)[0].get_parent().text != "Duel":
        		fail("the blocks do not follow the new name: %s" % [first()])
        	var code = FileAccess.get_file_as_string(MOD + "/src/blocks-main.generated.ts")
        	for part in ["e.screen === \"Duel\"", "e.button === \"No\"", "!screens.isShown(\"Purse\")", "screens.show(\"Purse\", 3)", "screens.hide(\"Duel\")", "takeItem(\"Item_Boomerang\", 1, true)"]:
        		if not code.contains(part):
        			fail("the script has no " + part)
        	finish()

        func ticks():
        	return card().find_children("ShowTaken", "CheckBox", true, false).filter(func(box): return box.is_visible_in_tree())

        func ticked():
        	return ticks().size() == 1 and ticks()[0].button_pressed

        func tick(on):
        	if ticks().is_empty():
        		fail("there is no tick")
        		return
        	ticks()[0].button_pressed = on
        	await wait(40)

        func expect_tick(there, what):
        	if (ticks().size() == 1) != there:
        		fail("%s has %d ticks" % [what, ticks().size()])

        # The last box with that hint that is to be seen.
        func last_hinted(root, hint):
        	var found = null
        	for box in root.find_children("*", "LineEdit", true, false):
        		if box.placeholder_text == hint and box.is_visible_in_tree():
        			found = box
        	return found

        # Whether a box with that hint is still to be seen.
        func seen(hint):
        	for box in card().find_children("*", "LineEdit", true, false):
        		if box.placeholder_text == hint and box.is_visible_in_tree():
        			return true
        	return false

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
