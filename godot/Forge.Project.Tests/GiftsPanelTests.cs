using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The tick that shows a gift the game does not, in the Blocks panel of a real editor: there from the start for such an item, gone for one the game shows, and undone with the choice.</summary>
[Trait("Area", "Blocks")]
public sealed class GiftsPanelTests : IDisposable
{
    const string Gear = "Weapon_Shield_Deku";

    readonly TempFolder _root = new("forge-gifts-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AGiftTheGameDoesNotShowIsTickedAndHasItsScreen()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        GameGiftsTests.AddToBag(dump, (Gear, []));
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        ModOverlay.Create(project);
        // One kept from before there was a tick, and a damage rule that does more.
        var old = Blocks.NewRow("map", "", null) with { Then = [new BlockAction("give-item", Name: Gear, Number: "1")] };
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null) with { Then = [Blocks.Log("a")] }, old]);
        string helpers = Path.Combine(ModScripts.Path(project), "blocks-helpers.generated.ts");
        Assert.DoesNotContain("showGiven", File.ReadAllText(helpers));

        string shared = GameBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + Check).Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        Assert.Equal(Blocks.Serialize([old]), Blocks.Serialize([Blocks.Read(project).Rows[1]]));
        Assert.Contains("screens.gave(", File.ReadAllText(helpers));
        // What the tick made is a sibling of what shows what was taken, and says nothing of a number for one thing.
        var given = Assert.Single(OwnScreens.Read(project));
        Assert.Equal(("Given", OwnScreens.Hud, true, false, true, OwnScreens.UsualStay), (given.Name, given.Kind, given.ByGiving, given.ByTaking, given.ByRule, given.Stays));
        Assert.True(OwnScreens.PicturesTaken(given));
        // It is over Link and goes with him, with the item above his hat and not on it, and no light of its own.
        Assert.True(given.OverLink);
        Assert.Empty(OwnScreens.Problems(given));
        var nodes = OwnScreens.All(given.Root).Skip(1).ToDictionary(node => node.Name);
        Assert.Equal(("{item:name}", "{item:has}"), (nodes["Name"].Text!.Text, nodes["Count"].Text!.Text));
        Assert.Equal(("item:has > 1", "item:total > 0"), (nodes["Counts"].While, nodes["Of"].While));
        Assert.DoesNotContain("Light", nodes.Keys);
    }

    const string Check = """
        const GEAR = "Weapon_Shield_Deku"
        const COUNTED = "Item_Zz_Seeds"

        func run():
        	await wait(150)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait()
        	blocks = EditorInterface.get_editor_main_screen().find_child("Blocks", true, false)
        	EditorInterface.get_editor_main_screen().find_child("OpenBlocks", true, false).pressed.emit()
        	await wait(40)
        	if card() == null:
        		fail("the cards are not shown")
        		return finish()
        	# One from before says it, and is not ticked.
        	if ticks(2).size() != 1 or ticks(2)[0].button_pressed or not said(card(2)).contains("the game does not show " + GEAR):
        		fail("an old gift: %d ticks, %s" % [ticks(2).size(), said(card(2))])
        	if ResourceLoader.exists("res://ui/Given.tscn"):
        		fail("the screen is there before anything asks for it")
        	# A new action gives a bomb, which this game knows nothing of.
        	await choose(card(), "change")
        	await choose(card(), "how many Link holds of")
        	expect(false, false, "an item this game has not got")
        	await write(items(), COUNTED)
        	expect(false, false, "what the game shows")
        	if not items().tooltip_text.contains("The game shows this one"):
        		fail("the box does not say that the game shows it: " + items().tooltip_text)
        	# Gear is ticked as it is chosen, its screen is made, and the panel says so.
        	await write(items(), GEAR)
        	expect(true, true, "gear")
        	if not FileAccess.file_exists("res://ui/Given.tscn") or not "_screen_by_giving" in FileAccess.get_file_as_string("res://ui/Given.tscn") or "_screen_by_rule" in FileAccess.get_file_as_string("res://ui/Given.tscn"):
        		fail("no screen was made for it")
        	if not text_of(blocks).contains("res://ui/Given.tscn, just made"):
        		fail("the panel does not say that it made a screen")
        	if said(card()).contains("does not show") or said(card()).contains("no screen of"):
        		fail("a ticked gift has a note: " + said(card()))
        	# The choice and its tick are one step.
        	await press(blocks, "Undo")
        	if first()["then"][0]["name"] != COUNTED:
        		fail("Undo did not bring the other item back: %s" % [first()["then"]])
        	expect(false, false, "what an undo brought back")
        	await press(blocks, "Redo")
        	expect(true, true, "what a redo brought back")
        	# Taken away, it stays away.
        	ticks()[0].button_pressed = false
        	await wait(40)
        	if first()["then"][0].get("show") != false or said(card()).contains("does not show"):
        		fail("the tick was not taken away: %s, %s" % [first()["then"], said(card())])
        	await write(hinted(card(), "how many"), "2")
        	expect(true, false, "one whose tick was taken away")
        	await press(blocks, "Undo")
        	await press(blocks, "Undo")
        	expect(true, true, "one whose tick came back")
        	# Put on, and given if he lacks it.
        	await choose(card(), "Link's shield")
        	await write(items(), GEAR)
        	if not ticks().is_empty() or first()["then"][0].has("show"):
        		fail("what is only put on has a tick: %s" % [first()["then"]])
        	await choose(card(), "put on, given if he lacks it")
        	expect(true, true, "what is given to be put on")
        	# What a function is given can be either.
        	await choose(card(), "how many Link holds of")
        	await choose(card(), "decrease by")
        	if not ticks().is_empty() or first()["then"][0].has("show"):
        		fail("what is taken has the tick of a gift: %s" % [first()["then"]])
        	await choose(card(), "increase by")
        	await write(items(), GEAR)
        	expect(true, true, "the last")
        	if FileAccess.file_exists("res://ui/Given 2.tscn"):
        		fail("a second screen was made")
        	finish()

        func ticks(n = 1):
        	return card(n).find_children("ShowGiven", "CheckBox", true, false).filter(func(box): return box.is_visible_in_tree())

        func expect(there, on, what):
        	if (ticks().size() == 1) != there or there and ticks()[0].button_pressed != on or (first()["then"][0].get("show") == true) != on:
        		fail("%s: %d ticks, %s" % [what, ticks().size(), first()["then"]])

        func items():
        	for box in card().find_children("*", "LineEdit", true, false):
        		if box.is_visible_in_tree() and (box.text.begins_with("Item_") or box.text.begins_with("Weapon_")):
        			return box
        	fail("there is no box for the item")
        	return LineEdit.new()

        func text_of(root):
        	var all = ""
        	for label in root.find_children("*", "Label", true, false) + root.find_children("*", "RichTextLabel", true, false):
        		all += label.text + "\n"
        	return all

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
