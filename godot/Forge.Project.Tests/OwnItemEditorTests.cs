using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// An author's own items and the game's shops in the editor: made in FileSystem and from the Game Library, edited in the Inspector,
/// given in a chest, a pot and a shop, their folders renamed and deleted in FileSystem, and exported.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "Items")]
public sealed class OwnItemEditorTests : IDisposable
{
    const string Mod = "local/own";

    readonly TempFolder _folder = new("forge-own-item-editor");
    string Root => _folder.Path;
    string Project => Path.Combine(Root, "project");

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task AnItemIsMadeEditedGivenSoldRenamedAndDeleted()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        string list = Path.Combine(dump, "romfs", "GameData", "GameDataList.Product.110.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllBytes(list, BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?>() }));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(ModOverlay.Path(Project)).FullName, LongshotManifest.Toml), $"id = \"{Mod}\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        // (an own actor that drops it: its file follows a rename, with no scene of its own needed for that)
        OwnActors.Set(Project, "SnowFang", OwnActors.From, SyntheticActors.Wolf);
        OwnActors.Set(Project, "SnowFang", OwnActorEdits.DropsKey, ":MoonDisc");
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/item_check/plugin.cfg\""));

        await Run(Makes);
        // Then with none of the maps open, as each has to be written on the disk.
        await Run(Folders);
        await Run(OwnShop);

        string mods = Path.Combine(Root, "mods");
        await GodotRun.Passes(Project, "--", "--export-longshot", mods, "--mod-id", "local/other", "--remove-actors");
        string all = string.Join('\n', Directory.GetFiles(Path.Combine(mods, "other"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".ts" or ".json").Select(File.ReadAllText));
        // Longshot makes the names of the id in the mod's own manifest, not of the one it is exported under.
        string disc = OwnItems.GameName(Mod, new OwnItem("SunDisc", Disc));
        // The page of the items is in the mod, by the name it was given, with the item under its new name.
        string page = File.ReadAllText(Path.Combine(mods, "other", OwnItemPage.ScriptPath));
        foreach (string part in new[] { "const title = \"Odds and ends\";", "id: \":SunDisc\", name: \"Pale \\u0022Moon\\u0022\", text: \"\", icon: \"items/SunDisc/icon.png\"" }) Assert.Contains(part, page);
        Assert.DoesNotContain("Shiny", page);
        foreach (string part in new[] { "ownItem({ id: \"SunDisc\"", "name: \"Pale \\u0022Moon\\u0022\"", "icon: \"items/SunDisc/icon.png\"", $"\"{disc}\"", "PickupSunDisc", "OfferSunDisc",
            "\"Components/PriceParam/BuyingPrice\": 45", "path: \"GoodsList/0/PriceOffset\", value: -3 }" }) Assert.Contains(part, all);
        Assert.DoesNotContain("MoonDisc", all);
        // The other's folder was deleted, and what named it is said by the check in the editor.
        Assert.DoesNotContain("Second", all);
        // The shopkeeper that was added has a shop of its own, and the actor made from one another.
        foreach (string part in new[] { $"from: \"{Keeper}\", components: {{ Shop: {{", "\"GoodsList/2/StockNum\": 2", "ownActor({ id: \"Robin\"", "const ownShops" }) Assert.Contains(part, all);
        string copy = System.Text.RegularExpressions.Regex.Match(all, "\\w+_ShopKokiriForest\\w+").Value;
        Assert.Contains($"\"Gyaml\":\"{copy}\"", all.Replace(": ", ":"));

        async Task Run(string check)
        {
            var maps = MapPaths.ForBanc(Bank);
            GodotRun.AddPlugin(Project, "item_check", (ModFilesDockTests.Shared + Rows + check).Replace("__PROJECT__", Project.Replace('\\', '/')).Replace("__ACTORS__", maps.Actors));
            await GodotRun.Checks(Project, "FILES");
        }
    }

    /// <summary>Reads and changes the rows of Forge's in the Inspector.</summary>
    internal const string InspectorRows = """
        func same(found, wanted, what):
        	expect("%s is %s and not %s" % [what, found, wanted], typeof(found) == typeof(wanted) and found == wanted)

        func section(title):
        	for found in EditorInterface.get_inspector().find_children("*", "FoldableContainer", true, false):
        		if found.title == title and not found.is_queued_for_deletion():
        			return found
        	return null

        func row(title, name):
        	var part = section(title)
        	return null if part == null else part.get_child(0).get_node_or_null(name)

        func value(title, name):
        	var field = row(title, name)
        	return "(no %s/%s)" % [title, name] if field == null else field.get_edited_object().get(field.get_edited_property())

        func edit(title, name, to):
        	var field = row(title, name)
        	if field == null:
        		fail("no field %s/%s" % [title, name])
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait(6)

        # The arrow, as Godot's property editor does it.
        func revert(title, name):
        	var field = row(title, name)
        	if field == null or not field.get_edited_object().property_can_revert(field.get_edited_property()):
        		fail("no arrow at %s/%s" % [title, name])
        		return
        	await edit(title, name, field.get_edited_object().property_get_revert(field.get_edited_property()))

        func noted(title, words):
        	var part = section(title)
        	return part != null and part.find_children("*", "Label", true, false).any(func(label): return words in label.text)


        """;

    internal const string Rows = InspectorRows + """
        const ACTORS = "__ACTORS__"
        const DISC = "res://items/MoonDisc/item.json"
        const SHOP = "res://mod/shops/Npc_Zz_Shop.json"

        func history():
        	return EditorInterface.get_editor_undo_redo().get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)

        func read(path):
        	return JSON.parse_string(FileAccess.get_file_as_string(ProjectSettings.globalize_path(path)))

        func settled():
        	await noticed()
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(30)

        func open_scene(path):
        	EditorInterface.open_scene_from_path(path)
        	await wait(20)
        	return EditorInterface.get_edited_scene_root()

        func placed(hash):
        	for node in walk(EditorInterface.get_edited_scene_root()):
        		if node.get_meta("ocarina_hash", "") == hash:
        			return node
        	fail("nothing of %s is in the map" % hash)
        	return null

        func select(node):
        	EditorInterface.get_selection().clear()
        	await wait(2)
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await wait(6)

        func show(path):
        	EditorInterface.edit_resource(load(path))
        	await wait(10)

        # The dialog, answered with a name.
        func make(called, from):
        	var ask = null
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "NewItem" and node.visible:
        			ask = node
        	if ask == null:
        		fail("no dialog for %s" % called)
        		return
        	expect("an item without a name can be made", ask.get_ok_button().disabled)
        	var name = ask.find_child("ItemName", true, false)
        	name.text = called
        	name.text_changed.emit(called)
        	var list = ask.find_child("MadeFrom", true, false)
        	if not list.is_anything_selected():
        		expect("one made of nothing can be made", ask.get_ok_button().disabled)
        		expect("the list has %d items" % list.item_count, list.item_count == 6)
        		var said = func(): return ask.find_children("*", "Label", true, false).any(func(label): return "cannot use it" in label.text)
        		list.select(1)
        		list.item_selected.emit(1)
        		expect("nothing says that Link cannot use what he uses up", said.call())
        		var search = ask.find_child("Search", true, false)
        		search.text = "flat"
        		search.text_changed.emit("flat")
        		expect("the search leaves %d" % list.item_count, list.item_count == 1)
        		list.select(0)
        		list.item_selected.emit(0)
        		expect("the flat thing is said to be of no use", not said.call())
        	expect("the dialog has another item chosen", list.get_item_metadata(list.get_selected_items()[0]) == from)
        	expect("%s cannot be made" % called, not ask.get_ok_button().disabled)
        	ask.get_ok_button().pressed.emit()
        	await settled()


        """;

    const string Makes = """
        func run():
        	for made in [["disc", 64], ["wide", 32]]:
        		Image.create(64, made[1], false, Image.FORMAT_RGBA8).save_png("res://%s.png" % made[0])
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()

        	# Create New.
        	await menu("res://mod/", "Create")
        	var found_it = false
        	for menu in walk(get_tree().root):
        		if menu is PopupMenu and not found_it:
        			for i in menu.item_count:
        				if menu.get_item_text(i) == "Item..." and not found_it:
        					menu.id_pressed.emit(menu.get_item_id(i))
        					found_it = true
        	await wait(10)
        	expect("Create New has no Item", found_it)
        	await make("Moon disc", "Item_Boomerang")
        	for menu in open_menus():
        		menu.hide()
        	same(read(DISC), {"from": "Item_Boomerang", "name": "Moon disc", "bag": "page"}, "the new item's file")
        	expect("the new item is not in FileSystem", listed(DISC))
        	await bring_up("Inspector")

        	# Its rows: the game's until something is changed.
        	same(value("Item", "from"), "Item_Boomerang", "what it is made from")
        	same(value("Item", "name"), "Moon disc", "its name")
        	expect("the snow fang is not said to name it", noted("Item", "actors/SnowFang/actor.json"))
        	await edit("Item", "name", "Pale \"Moon\"")
        	same(read(DISC).get("name"), "Pale \"Moon\"", "the name in its file")
        	history().undo()
        	await wait(6)
        	same(read(DISC).get("name"), "Moon disc", "the name after an undo")
        	same(value("Item", "name"), "Moon disc", "the row after an undo")
        	history().redo()
        	await wait(6)
        	same(value("Link's bag", "buy_price"), 0, "the game's price")
        	await edit("Link's bag", "buy_price", 45)
        	await edit("Link's bag", "sell_price", 3)
        	await revert("Link's bag", "sell_price")
        	expect("the arrow left a price", not read(DISC).has("sellPrice"))

        	# A new one is on the mod's own page, which has the mod's name until it is given another.
        	const PAGE = "res://items/page.json"
        	same(value("Link's bag", "square"), "The mod's own page", "its square")
        	expect("the page is a change of the square", not row("Link's bag", "square").get_edited_object().property_can_revert(row("Link's bag", "square").get_edited_property()))
        	expect("nothing says what the page does", noted("Link's bag", "Hold puts it in Link's hand"))
        	same(value("Link's bag", "page_name"), "Own", "the page's name")
        	await edit("Link's bag", "page_name", "Odds and ends")
        	same(read(PAGE), {"name": "Odds and ends"}, "the page's file")
        	history().undo()
        	await wait(6)
        	expect("an undo left the page's file", not FileAccess.file_exists(PAGE))
        	same(value("Link's bag", "page_name"), "Own", "the page's name after an undo")
        	history().redo()
        	await wait(6)
        	same(value("Link's bag", "page_name"), "Odds and ends", "the page's name after a redo")
        	await edit("Link's bag", "page_name", "a".repeat(49))
        	expect("a name can be too long", value("Link's bag", "page_name") == "Odds and ends" and noted("Link's bag", "48 letters"))
        	await edit("Link's bag", "square", "With Item_Boomerang")
        	expect("the square is still in the file", not read(DISC).has("bag"))
        	expect("the page is still spoken of", row("Link's bag", "page_name") == null and not noted("Link's bag", "Hold puts it"))
        	expect("the ages of the square are not said", noted("Link's bag", "Only young Link"))
        	await edit("Link's bag", "square", "A square of its own")
        	same(read(DISC).get("bag"), "own", "its square in the file")
        	expect("nothing says where the bag shows it", noted("Link's bag", "Quick Select Items"))
        	await revert("Link's bag", "square")
        	same(read(DISC).get("bag"), "page", "its square after the arrow")
        	same(value("Look", "looks_like"), "As in the game (Item_Boomerang)", "what it looks like")
        	await edit("Item", "icon", load("res://wide.png"))
        	expect("a wide picture is an icon: %s" % read(DISC), not read(DISC).has("icon") and noted("Item", "wide"))
        	await edit("Item", "icon", load("res://disc.png"))
        	same(read(DISC).get("icon"), "disc.png", "its icon")
        	expect("the icon is not beside it", FileAccess.file_exists("res://items/MoonDisc/disc.png"))

        	# From the Game Library.
        	var button = null
        	for found in EditorInterface.get_base_control().find_children("*", "Button", true, false):
        		if found.text == "Make my own from this…" and found.get_parent() is HFlowContainer:
        			button = found
        	var dock = button.get_parent()
        	while not dock.has_method("Find"):
        		dock = dock.get_parent()
        	dock.ShowPage()
        	await wait(20)
        	var choose = func(item):
        		dock.Find(item)
        		await wait(10)
        		for list in dock.find_children("*", "ItemList", true, false):
        			for at in list.item_count:
        				if list.get_item_metadata(at) is String and list.get_item_metadata(at) == item:
        					list.select(at)
        					list.item_selected.emit(at)
        		await wait(5)
        		expect("the library's button cannot be pressed", not button.disabled)
        		button.pressed.emit()
        		await wait(10)
        	await choose.call("Item_Zz_Seeds")
        	await make("Pebbles", "Item_Zz_Seeds")
        	await bring_up("Inspector")
        	expect("nothing says that Link cannot use it", noted("When Link uses it", "Nothing happens by itself"))
        	await choose.call("Item_Zz_Stone")
        	await make("Second", "Item_Zz_Stone")
        	same(read("res://items/Second/item.json"), {"from": "Item_Zz_Stone", "bag": "page"}, "the file of the library's")
        	await bring_up("Inspector")
        	expect("nothing says that it was not seen in the game", noted("Item", "Preview"))
        	expect("a thing Link does not use is said to be of no use", not noted("When Link uses it", "Nothing happens by itself"))
        	expect("a thing he only has can be held", noted("Link's bag", "on this page") and not noted("Link's bag", "Hold"))
        	await edit("Link's bag", "square", "With Item_Zz_Stone")
        	expect("nothing says that only a grown-up Link sees it", noted("Link's bag", "Only grown-up Link"))
        	await revert("Link's bag", "square")

        	# An arrow's own square never shows it. The page does, and another's square.
        	await choose.call("Item_Zz_Arrow")
        	await make("Shiny", "Item_Zz_Arrow")
        	same(read("res://items/Shiny/item.json"), {"from": "Item_Zz_Arrow", "bag": "page"}, "the new arrow's file")
        	await bring_up("Inspector")
        	same(value("Link's bag", "square"), "The mod's own page", "the arrow's square")
        	same(value("Link's bag", "page_name"), "Odds and ends", "the page's name at another item")
        	expect("nothing says that he needs the game's to hold it", noted("Link's bag", "hold it only while he has the game's own Item_Zz_Arrow"))
        	await edit("Link's bag", "square", "Item_Zz_Light")
        	expect("it is not said where the arrow is shown", noted("Link's bag", "page of the + menu") and not noted("Link's bag", "nowhere"))
        	await edit("Link's bag", "square", "With Item_Zz_Arrow")
        	expect("nothing says that the arrow is shown nowhere", noted("Link's bag", "nowhere"))
        	await edit("Link's bag", "square", "A square of its own")
        	expect("nothing says that the arrow needs the game's", noted("Link's bag", "the game's own Item_Zz_Arrow too"))
        	await edit("Link's bag", "square", "Item_Zz_Light")

        	# In a chest and a pot.
        	await open_scene(ACTORS)
        	var chest = placed("0000000000000031")
        	await select(chest)
        	same(value("Contents", "holds"), "Item_Zz_Stone", "what the game's chest holds")
        	await edit("Contents", "holds", ":MoonDisc")
        	same(value("Contents", "holds"), ":MoonDisc", "what the chest holds")
        	expect("a chest is said to have a wrong item", row("Contents", "own_item") == null)
        	await edit("Contents", "holds", ":Nothing")
        	expect("nothing says that there is no such item", noted("Contents", "no item Nothing"))
        	await edit("Contents", "holds", ":MoonDisc")
        	await select(placed("0000000000000034"))
        	await edit("Contents", "holds", ":MoonDisc")
        	expect("nothing says that a pickup of it is dropped", noted("Contents", "a pickup"))

        	# The shop, on its shopkeeper. The first change makes its file, and an undo takes it away.
        	await select(placed("0000000000000032"))
        	same(value("Shop", "list"), "Npc_Zz_Shop", "the shop")
        	expect("it is not said that a change is in every map", noted("Shop", "every map"))
        	expect("the old save is not spoken of", noted("Shop", "stays in his save"))
        	same(value("Goods 0", "price"), 10, "the game's price of the first goods")
        	same(value("Goods 1", "price"), 85, "the game's price of the second goods")
        	expect("the flag of the second goods is not shown", noted("Goods 1", "Town_Open"))
        	expect("the first goods can be sold out", value("Goods 0", "always") == true and row("Goods 0", "stock") == null)
        	expect("there is a file before a change", not FileAccess.file_exists(SHOP))
        	await edit("Goods 0", "price", 3)
        	same(read(SHOP), {"goods": {"0": {"price": 3.0}}}, "the shop's file")
        	history().undo()
        	await wait(6)
        	expect("an undo left the shop's file", not FileAccess.file_exists(SHOP))
        	same(value("Goods 0", "price"), 10, "the price after an undo")
        	history().redo()
        	await wait(6)
        	same(value("Goods 0", "price"), 3, "the price after a redo")
        	# A stock the game's list does not say is no 0, which would read as sold out.
        	same(value("Goods 1", "stock"), "", "the stock that is not said")
        	same(row("Goods 1", "stock").find_children("*", "LineEdit", true, false).map(func(box): return box.placeholder_text), ["Not said"], "what its empty box shows")
        	await edit("Goods 1", "stock", "4")
        	same(read(SHOP)["goods"]["1"], {"stock": 4.0}, "the stock that is given")
        	await edit("Goods 1", "stock", "four")
        	same(value("Goods 1", "stock"), "4", "the stock after a word")
        	await edit("Goods 1", "stock", "")
        	expect("the stock is still given", not read(SHOP)["goods"].has("1"))
        	await edit("Goods 1", "item", ":MoonDisc")
        	same(value("Goods 1", "price"), 45, "the price of the item's own")
        	await edit("Goods 0", "item", ":Second")
        	await revert("Goods 0", "price")
        	expect("nothing says that it has no price", noted("Goods 0", "no price"))
        	await edit("Goods 0", "price", 20)
        	expect("it still says that it has no price", not noted("Goods 0", "no price"))
        	await edit("Goods 0", "item", "Item_Bottle_Zz")
        	expect("a bottle can be sold", value("Goods 0", "item") == ":Second" and noted("Goods 0", "bottle"))

        	# On a shelf, only what is on it.
        	await select(placed("0000000000000102"))
        	expect("a shelf shows other goods", section("Goods 0") == null and section("Goods 2") != null)
        	await edit("Goods 2", "stock", 6)
        	same(read(SHOP)["goods"]["2"], {"stock": 6.0}, "the stock in the file")
        	expect("nothing gives the other list the same", row("Shop", "copy_Npc_Zz_Shop_Early") != null)
        	EditorInterface.save_all_scenes()
        	await settled()

        	# Its file in FileSystem has the same rows.
        	await show(SHOP)
        	expect("the shop's file is no file of Forge's in FileSystem", listed(SHOP))
        	same(value("Goods 2", "stock"), 6, "the stock of the file")
        	print("FILES the end")

        """;

    /// <summary>Renames and deletes the items' folders with the FileSystem dock's own menu.</summary>
    const string Folders = """
        func names(path, word):
        	return FileAccess.get_file_as_string(ProjectSettings.globalize_path(path)).contains(word)

        func close():
        	EditorInterface.close_scene()
        	await wait(10)

        func run():
        	# (Godot opens again what was open last)
        	while EditorInterface.get_edited_scene_root() != null:
        		await close()

        	# With the map closed.
        	await rename("res://items/MoonDisc/", "StarDisc")
        	await settled()
        	expect("the shop still names the old one", names(SHOP, ":StarDisc") and not names(SHOP, ":MoonDisc"))
        	expect("the actor still names the old one", names("res://actors/SnowFang/actor.json", ":StarDisc"))
        	await open_scene(ACTORS)
        	same(placed("0000000000000031").get_meta("ocarina_params", {}).get("Drop__DropActor"), ":StarDisc", "what the closed map's chest holds")

        	# And open.
        	await rename("res://items/StarDisc/", "SunDisc")
        	await settled()
        	same(placed("0000000000000034").get_meta("ocarina_params", {}).get("Drop__DropActor"), ":SunDisc", "what the open map's pot drops")
        	expect("the shop does not name the new one", names(SHOP, ":SunDisc"))
        	await close()
        	await open_scene(ACTORS)
        	same(placed("0000000000000034").get_meta("ocarina_params", {}).get("Drop__DropActor"), ":SunDisc", "what the pot drops on the disk")

        	# A deleted one: what names it is told.
        	# (Godot's own Delete puts it in the system's bin, so this only says what it says after that.)
        	for file in DirAccess.get_files_at("res://items/Second"):
        		DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Second/" + file))
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Second"))
        	EditorInterface.get_file_system_dock().folder_removed.emit("res://items/Second/")
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	var said = walk(get_tree().root).filter(func(node): return node is ConfirmationDialog and node.name == "ModFilesMoved" and node.visible)
        	expect("nothing says what named the deleted one", said.size() == 1 and "items/Second/item.json" in said[0].dialog_text and "mod/shops/Npc_Zz_Shop.json" in said[0].dialog_text)
        	for dialog in said:
        		dialog.hide()
        	await select(placed("0000000000000032"))
        	expect("the shop does not say that it is missing", noted("Goods 0", "no item Second"))
        	print("FILES the end")

        """;

    /// <summary>A shopkeeper added to a map: a shop of its own, that can be the game's, and an actor made from it.</summary>
    const string OwnShop = """
        const MINE = "res://mod/shops/KokiriForest.Npc_Zz_Shop.json"

        func press(title, name):
        	var field = row(title, name)
        	if field == null:
        		fail("no button %s/%s" % [title, name])
        		return
        	field.get_node("Button").pressed.emit()
        	await wait(20)

        func copied(hash):
        	var root = EditorInterface.get_edited_scene_root()
        	var from = placed(hash)
        	var copy = from.duplicate()
        	from.get_parent().add_child(copy, true)
        	copy.owner = root
        	copy.position += Vector3(3, 0, 0)
        	await select(copy)
        	return copy

        func run():
        	await open_scene(ACTORS)
        	await bring_up("Inspector")
        	await copied("0000000000000102")
        	expect("a new shelf has goods", section("Goods 2") == null and noted("Shop", "select that one"))
        	var shelf = EditorInterface.get_selection().get_selected_nodes()[0]
        	shelf.get_parent().remove_child(shelf)
        	shelf.queue_free()
        	var keeper = await copied("0000000000000032")
        	same(value("Shop", "whose"), "Its own", "whose shop it is")
        	expect("it is not said to be apart", noted("Shop", "not in the game's shops") and not noted("Shop", "every map"))
        	expect("nothing says that the saves move", noted("Shop", "folder of their own"))
        	# Until something is changed it has the changes of the game's.
        	expect("it is not said to have the game's changes", noted("Shop", "until you change something here"))
        	same(value("Goods 2", "stock"), 6, "the stock it begins with")
        	var before = read(SHOP)
        	await press("Shop", "keep")
        	expect("the game's shop still has the changes", not FileAccess.file_exists(SHOP))
        	same(read(MINE), before, "the shop's own file")
        	same(value("Goods 2", "stock"), 6, "the stock that was kept")
        	expect("there is something left to keep", row("Shop", "keep") == null)
        	history().undo()
        	await wait(6)
        	same(read(SHOP), before, "the game's shop after an undo")
        	expect("an undo left the shop's file", not FileAccess.file_exists(MINE))
        	expect("the rows do not follow the undo", row("Shop", "keep") != null)
        	history().redo()
        	await wait(6)
        	expect("a redo did not take them apart", FileAccess.file_exists(MINE) and not FileAccess.file_exists(SHOP))
        	await edit("Goods 2", "stock", 2)
        	same(read(MINE)["goods"]["2"], {"stock": 2.0}, "its stock in the file")
        	expect("the game's shop has it too", not FileAccess.file_exists(SHOP))

        	# The game's own shop is as in the game again.
        	await select(placed("0000000000000032"))
        	expect("the game's shopkeeper can have a shop of its own", row("Shop", "whose") == null and noted("Shop", "every map"))
        	same(value("Goods 0", "item"), "As in the game (Shop_Zz_Nuts)", "what the game's sells")
        	await edit("Goods 0", "price", 7)

        	# Sharing it, and back.
        	await select(keeper)
        	same(value("Goods 0", "price"), 20, "its price")
        	await edit("Shop", "whose", "The game's shop")
        	same(value("Goods 0", "price"), 7, "the price of the shop it shares")
        	expect("it is not said to be shared", noted("Shop", "every map"))
        	await revert("Shop", "whose")
        	same(value("Goods 0", "price"), 20, "its price again")
        	same(read(MINE).get("goods", {}).get("2"), {"stock": 2.0}, "its goods after it was shared")
        	# The other list of the shop is this map's too.
        	await press("Shop", "copy_Npc_Zz_Shop_Early")
        	same(read("res://mod/shops/KokiriForest.Npc_Zz_Shop_Early.json").get("goods"), read(MINE)["goods"], "the other list's")
        	history().undo()
        	await wait(6)
        	await settled()
        	expect("its file is not in FileSystem", listed(MINE))
        	await show(MINE)
        	same(value("Goods 2", "stock"), 2, "the stock of its file")

        	# An actor made from it has a shop too, that begins with what this one sells.
        	var other = await copied("0000000000000032")
        	await press("Actor", "make_own")
        	var ask = null
        	for found in EditorInterface.get_base_control().get_children():
        		if found is ConfirmationDialog and found.title == "Make my own actor" and not found.is_queued_for_deletion():
        			ask = found
        	var name = ask.find_child("ActorName", true, false)
        	name.text = "Robin"
        	name.text_changed.emit("Robin")
        	ask.get_ok_button().pressed.emit()
        	await settled()
        	const ROBIN = "res://actors/Robin/actor.json"
        	same(read(ROBIN).get("goods"), read(MINE)["goods"], "the goods of the actor made from it")
        	var robin = walk(EditorInterface.get_edited_scene_root()).filter(func(node): return node.scene_file_path == "res://actors/Robin/Robin.tscn")
        	same(robin.size(), 1, "the count of the actor in the map")
        	await select(robin[0])
        	expect("an own actor's shop can be the game's", row("Shop", "whose") == null and noted("Shop", "every Robin you place"))
        	await edit("Goods 2", "stock", 5)
        	same(read(ROBIN)["goods"]["2"], {"stock": 5.0}, "the stock in the actor's file")
        	same(read(MINE)["goods"]["2"], {"stock": 2.0}, "the stock of the shop it was made from")
        	EditorInterface.save_all_scenes()
        	await settled()
        	await open_scene("res://actors/Robin/Robin.tscn")
        	await select(EditorInterface.get_edited_scene_root())
        	same(value("Goods 2", "stock"), 5, "the stock in the actor's scene")
        	await edit("Goods 2", "stock", 4)
        	same(read(ROBIN)["goods"]["2"], {"stock": 4.0}, "the stock changed in its scene")
        	history().undo()
        	await wait(6)
        	same(value("Goods 2", "stock"), 5, "the stock after an undo in its scene")
        	EditorInterface.save_all_scenes()
        	await wait(10)
        	print("FILES the end")

        """;
}
