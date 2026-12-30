using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>What happens when Link uses an own item, chosen in the Inspector, and one on the ground of a map: placed, renamed, deleted and exported.</summary>
[Collection("Headless editor")]
[Trait("Area", "Items")]
public sealed class OwnItemUseEditorTests : IDisposable
{
    const string Mod = "local/own", Pot = "Obj_Pot_Zz";

    readonly TempFolder _folder = new("forge-own-item-use-editor");
    string Root => _folder.Path;
    string Project => Path.Combine(Root, "project");

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task WhatLinkDoesWithAnItemIsChosenAndOneLiesOnTheGround()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        OwnItemUseTests.Liftable(dump, Seeds, Seeds, "Stone", "None", "PutAndThrow");
        OwnItemUseTests.Liftable(dump, Pot, Pot, "Tsubo", "None", "ThrowOnly");
        string list = Path.Combine(dump, "romfs", "GameData", "GameDataList.Product.110.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllBytes(list, BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?>() }));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(ModOverlay.Path(Project)).FullName, LongshotManifest.Toml), $"id = \"{Mod}\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/item_check/plugin.cfg\""));

        await Run(Chosen);
        string[] first = await Export("first");
        Assert.Contains("FixedMaxNum: 12", first[0]);
        Assert.Contains("id: \"Pebbles\"", first[1]);
        Assert.Contains($"thing: \"{Pot}\"", first[1]);
        // The two on the ground: one is taken for good, the other there again after a load.
        string pickup = OwnItemDrops.PickupName(Project, Mod, "Pebbles");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(first[2], $"\"Gyaml\": ?\"{pickup}\""));
        Assert.Contains("PickupPebbles", first[0]);

        // With the map open, then deleted.
        await Run(Renamed);
        string[] second = await Export("second");
        Assert.Contains("id: \"Gravel\"", second[1]);
        Assert.Contains(OwnItemDrops.PickupName(Project, Mod, "Gravel"), second[2]);
        Assert.DoesNotContain("Pebbles", string.Join('\n', second));
        await Run(Deleted);
        string[] third = await Export("third");
        Assert.DoesNotContain("Gravel", string.Join('\n', third));

        async Task Run(string check)
        {
            var maps = MapPaths.ForBanc(Bank);
            GodotRun.AddPlugin(Project, "item_check", (ModFilesDockTests.Shared + OwnItemEditorTests.Rows + Rows + check).Replace("__PROJECT__", Project.Replace('\\', '/')).Replace("__ACTORS__", maps.Actors).Replace("__MAP__", maps.Scene));
            await GodotRun.Checks(Project, "FILES");
        }

        // The content, the script of what he uses, and all there is in the mod's files.
        async Task<string[]> Export(string name)
        {
            string mods = Path.Combine(Root, name, "mods");
            await GodotRun.Passes(Project, "--", "--export-longshot", mods, "--remove-actors");
            string mod = Directory.GetDirectories(mods).Single(), content = Path.Combine(mod, ModOverlay.ContentModule), script = Path.Combine(mod, OwnItemUseScript.ScriptPath);
            return [File.Exists(content) ? File.ReadAllText(content) : "", File.Exists(script) ? File.ReadAllText(script) : "",
                string.Join('\n', Directory.GetFiles(mod, "*", SearchOption.AllDirectories).Where(file => Path.GetExtension(file) is ".ts" or ".json").Select(File.ReadAllText))];
        }
    }

    const string Rows = """
        const MAP = "__MAP__"
        const USE = "When Link uses it"
        const PEBBLES = "res://items/Pebbles/item.json"
        const HUB = "res://mod/src/items.generated.ts"

        func press(title, name):
        	var field = row(title, name)
        	if field == null:
        		fail("no button %s/%s" % [title, name])
        		return
        	field.get_node("Button").pressed.emit()
        	await wait(30)

        func options(title, name):
        	var field = row(title, name)
        	var all = []
        	if field != null:
        		for box in field.find_children("*", "OptionButton", true, false):
        			for at in box.item_count:
        				if not box.is_item_separator(at):
        					all.append(box.get_item_text(at))
        	return all

        func lying(id):
        	return walk(EditorInterface.get_edited_scene_root()).filter(func(node): return node.scene_file_path == "res://items/%s/%s.tscn" % [id, id])


        """;

    const string Chosen = """
        func run():
        	await open_scene(MAP)
        	await menu("res://mod/", "Create")
        	var found_it = false
        	for menu in walk(get_tree().root):
        		if menu is PopupMenu and not found_it:
        			for i in menu.item_count:
        				if menu.get_item_text(i) == "Item..." and not found_it:
        					menu.id_pressed.emit(menu.get_item_id(i))
        					found_it = true
        	await wait(10)
        	for menu in open_menus():
        		menu.hide()
        	for ask in walk(get_tree().root).filter(func(node): return node is ConfirmationDialog and node.name == "NewItem" and node.visible):
        		var name = ask.find_child("ItemName", true, false)
        		name.text = "Pebbles"
        		name.text_changed.emit("Pebbles")
        		var list = ask.find_child("MadeFrom", true, false)
        		for at in list.item_count:
        			if list.get_item_metadata(at) == "Item_Zz_Seeds":
        				list.select(at)
        				list.item_selected.emit(at)
        		expect("the dialog does not say what he does with it", ask.find_children("*", "Label", true, false).any(func(label): return "throws it" in label.text))
        		ask.get_ok_button().pressed.emit()
        	await settled()
        	same(read(PEBBLES), {"from": "Item_Zz_Seeds", "bag": "page", "whenUsed": "throws"}, "the new item's file")
        	expect("a script cannot hear of it", "Pebbles" in text_of(HUB))
        	expect("it has no scene for the maps", FileAccess.file_exists("res://items/Pebbles/Pebbles.tscn"))
        	await bring_up("Inspector")

        	same(value(USE, "when_used"), "He takes it out and throws it", "what happens")
        	same(value(USE, "takes_out"), "Itself", "what he takes out")
        	same(value(USE, "lift"), "Anyone", "who can lift it")
        	same(value(USE, "most"), 30, "how many he can carry")
        	expect("it is not said that he chooses it again", noted(USE, "chooses yours again"))
        	expect("the page still speaks of Hold", noted("Link's bag", "Quick Select Items") and not noted("Link's bag", "Hold puts it"))
        	expect("nothing gives the way back to his bag", value(USE, "puts_back") == true)

        	await edit(USE, "most", 12)
        	same(read(PEBBLES).get("mostCarried"), 12.0, "the number in the file")
        	history().undo()
        	await wait(6)
        	expect("an undo left the number", not read(PEBBLES).has("mostCarried"))
        	same(value(USE, "most"), 30, "the number after an undo")
        	history().redo()
        	await wait(6)
        	same(value(USE, "most"), 12, "the number after a redo")
        	await edit(USE, "at_once", 5)
        	same(read(PEBBLES).get("atOnce"), 5.0, "how many at once")
        	await revert(USE, "at_once")
        	await edit(USE, "lift", options(USE, "lift")[1])
        	same(read(PEBBLES).get("lift"), "low", "who can lift it, in the file")
        	await revert(USE, "lift")
        	expect("the arrow left who can lift it", not read(PEBBLES).has("lift"))

        	# The game's things come in a moment.
        	for i in 40:
        		if "Obj_Pot_Zz" in options(USE, "takes_out"):
        			break
        		await wait(10)
        	expect("the pot cannot be taken out: %s" % [options(USE, "takes_out")], "Obj_Pot_Zz" in options(USE, "takes_out"))
        	expect("a thing nobody lifts can be", not "Item_Boomerang" in options(USE, "takes_out"))
        	await edit(USE, "takes_out", "Obj_Pot_Zz")
        	same(read(PEBBLES).get("takesOut"), "Obj_Pot_Zz", "what he takes out, in the file")
        	expect("the pot can be put back", row(USE, "puts_back") == null and noted(USE, "only throw it"))
        	expect("who can lift the game's pot can be changed", row(USE, "lift") != null and row(USE, "lift").read_only)

        	# Seeds of the dump burst nowhere, and a script's do what the script says.
        	await edit(USE, "when_used", "Something of yours happens")
        	same(read(PEBBLES).get("whenUsed"), "yours", "what happens, in the file")
        	expect("the lines for a script are not shown", noted(USE, "items.Pebbles.used.on") and row(USE, "takes_out") == null)
        	var usual = options(USE, "when_used")[0]
        	await edit(USE, "when_used", usual)
        	expect("the game's use is still in the file", not read(PEBBLES).has("whenUsed"))
        	expect("nothing says that he cannot use it as it is", noted(USE, "hoose what happens"))
        	expect("a script hears of what the game does", not FileAccess.file_exists(HUB) or not "Pebbles" in text_of(HUB))
        	history().undo()
        	await wait(6)
        	expect("the undo does not tell the scripts", "Pebbles" in text_of(HUB))
        	history().undo()
        	await wait(6)
        	same(value(USE, "when_used"), "He takes it out and throws it", "what happens after two undos")

        	# In a shared square nothing of the author's can happen.
        	await edit("Link's bag", "square", "With Item_Zz_Seeds")
        	expect("a shared square is not said to be in the way", noted(USE, "Nothing happens"))
        	await revert("Link's bag", "square")

        	# On the ground, twice: with the button, and as a node like any.
        	await press("Item", "put_one")
        	same(lying("Pebbles").size(), 1, "those on the ground")
        	if lying("Pebbles").is_empty():
        		fail("%s" % [section("Item").find_children("*", "Label", true, false).map(func(label): return label.text)])
        		return
        	var one = lying("Pebbles")[0]
        	one.position = Vector3(1, 0, 1)
        	var copy = one.duplicate()
        	one.get_parent().add_child(copy, true)
        	copy.owner = EditorInterface.get_edited_scene_root()
        	copy.position = Vector3(4, 0, 1)
        	await select(copy)
        	expect("nothing says whose it is", noted("Actor", "your item Pebbles"))
        	expect("it can be made an actor", row("Actor", "make_own") == null)
        	var ticks = EditorInterface.get_inspector().find_children("*", "CheckBox", true, false).filter(func(box): return box.text == "Comes back after a load")
        	expect("it cannot come back after a load", ticks.size() == 1)
        	for tick in ticks:
        		tick.button_pressed = true
        	await wait(6)
        	await press("Actor", "open_own")
        	same(value("Item", "from"), "Item_Zz_Seeds", "the item that opens from it")
        	EditorInterface.save_all_scenes()
        	await settled()
        	await select(one)
        	await show(PEBBLES)
        	expect("the map is not said to have it", noted("Item", MAP.trim_prefix("res://")))
        	print("FILES the end")

        """;

    const string Renamed = """
        func run():
        	await open_scene(MAP)
        	same(lying("Pebbles").size(), 2, "those on the ground at first")
        	await rename("res://items/Pebbles/", "Gravel")
        	await settled()
        	await settled()
        	same(lying("Gravel").size(), 2, "those on the ground in the open map")
        	expect("the scripts do not hear the new name", "Gravel" in text_of(HUB) and not "Pebbles" in text_of(HUB))
        	EditorInterface.save_all_scenes()
        	await settled()
        	print("FILES the end")

        """;

    const string Deleted = """
        func run():
        	await open_scene(MAP)
        	same(lying("Gravel").size(), 2, "those on the ground before")
        	for file in DirAccess.get_files_at("res://items/Gravel"):
        		DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Gravel/" + file))
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Gravel"))
        	EditorInterface.get_file_system_dock().folder_removed.emit("res://items/Gravel/")
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	var asked = walk(get_tree().root).filter(func(node): return node is ConfirmationDialog and node.name == "OwnActorAsk" and node.visible)
        	expect("nobody asks about those on the ground", asked.size() == 1)
        	for ask in asked:
        		expect("the answer is %s" % ask.ok_button_text, ask.ok_button_text == "Take them out")
        		ask.get_ok_button().pressed.emit()
        	await settled()
        	same(lying("Gravel").size(), 0, "those on the ground after")
        	print("FILES the end")

        """;
}
