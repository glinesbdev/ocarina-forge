using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Opens a whole editor, so it waits its turn with the other headless editor tests.
[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class GameLibraryTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-library");

    public void Dispose() => _root.Dispose();

    /// <summary>
    /// A project an earlier Forge made, with its Talk dock's file and its docks in the editor's layout, opened after a
    /// refresh of the add-on. A person then uses each section of the Game Library, and drags out of it into the 3D view.
    /// </summary>
    [GodotFact]
    public async Task TheGameLibraryOpensMapsAndPlacesActorsAndBuildings()
    {
        string dump = Dump();
        string project = Path.Combine(_root.Path, "project");
        string map = FieldLoader.DefaultBanc[..^3];
        string template = ProjectScaffold.FindTemplate(null);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", template, "--map", map));
        PrefabRecipes.Save(project, PrefabStampTests.HomeRecipe());
        string talk = Path.Combine(project, "addons", "ocarina_forge", "ConversationDock.cs");
        // It would not compile: the project builds again only when the refresh takes it away.
        File.WriteAllText(talk, "namespace OcarinaForge.Generated;\npublic partial class ConversationDock : Gone { }\n");
        string layout = Path.Combine(project, ".godot", "editor", "editor_layout.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(layout)!);
        File.WriteAllText(layout, OldLayout);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", template, "--map", map));
        Assert.False(File.Exists(talk));

        GodotRun.AddPlugin(project, "library_check", Check.Replace("__MAP__", MapPaths.ForBanc(map).Scene));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/library_check/plugin.cfg\""));

        await GodotRun.Checks(project, "LIBRARY", frames: 15000, minutes: 8);

        // Opened again, the dock the user left in front is in front.
        File.WriteAllText(layout, OldLayout);
        GodotRun.AddPlugin(project, "library_check", AgainCheck);
        await GodotRun.Checks(project, "AGAIN");

        // The building dragged from the game's was saved on the way, once.
        Assert.Equal(2, Directory.GetFiles(Path.Combine(project, "prefabs"), "*.json").Length);
        Assert.Equal(["Land_Hill_House_A_01", "Obj_Lamp", "Obj_Post"], ManifestStore.LoadRequest(project).LibraryActors);
    }

    /// <summary>The made-up game: a home, whose recipe is the project's, and a hill with a house.</summary>
    string Dump()
    {
        string dump = PrefabStampTests.HomeDump(Path.Combine(_root.Path, "dump"));
        string romfs = Path.Combine(dump, "romfs");
        const string house = "Land_Hill_House_A_01";
        File.WriteAllBytes(Path.Combine(romfs, "Model", $"{house}.{house}.bfres"), SyntheticDump.TreeBytes());
        static Dictionary<string, object?> Corner(float value) => new() { ["X"] = value, ["Y"] = value, ["Z"] = value };
        File.WriteAllBytes(Path.Combine(romfs, "RSDB", "ActorInfo.Product.112.rstbl.byml"), BymlWriter.Dump(
            new[] { "Obj_Lamp", house }.Select(actor => (object?)new Dictionary<string, object?>
            {
                ["__RowId"] = actor, ["ModelAabbMin"] = Corner(-3), ["ModelAabbMax"] = Corner(3),
            }).ToList()));
        PrefabFixture.Bank(dump, "Banc/Hill/Hill_Child_Static.bcett.byml",
        [
            new()
            {
                ["Gyaml"] = house, ["Hash"] = new BymlU64(0x700), ["Translate"] = new List<object?> { 10f, 0f, 10f },
            },
        ], []);
        return dump;
    }

    /// <summary>What the editor keeps of an earlier Forge's docks: Flags moved below, and one of the lost ones in front.</summary>
    const string OldLayout = """
        [docks]

        dock_3="Scene,Import"
        dock_3_selected_tab_idx=0
        dock_4="FileSystem,History"
        dock_4_selected_tab_idx=0
        dock_5="Inspector,Signals,Groups,OcarinaForge,Forge Assets,Forge Prefabs,Talk"
        dock_5_selected_tab_idx=6
        dock_6="Flags"
        dock_6_selected_tab_idx=0
        """;

    const string AgainCheck = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	for i in 240:
        		await get_tree().process_frame
        	var library = EditorInterface.get_base_control().find_child("GameLibrary", true, false)
        	if library == null or library.is_visible_in_tree():
        		print("AGAIN FAIL the Game Library is missing, or in front again")
        	print("AGAIN done")
        	get_tree().quit()
        """;

    const string Check = """
        @tool
        extends EditorPlugin

        const MAP = "__MAP__"

        var library
        var search
        var sections
        # The line from the camera through the mouse at the last drop.
        var from_eye
        var along

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("LIBRARY FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func until(test, frames):
        	for i in frames:
        		if test.call():
        			return true
        		await get_tree().process_frame
        	return false

        func find(root, name):
        	var pending = [root]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		if next.name == name:
        			return next
        		pending.append_array(next.get_children(true))
        	return null

        func every(root, type):
        	var found = []
        	var pending = [root]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		if next.is_class(type):
        			found.append(next)
        		pending.append_array(next.get_children(true))
        	return found

        func rows(list):
        	return range(list.item_count).map(func(i): return list.get_item_text(i))

        func holder(title):
        	for node in every(EditorInterface.get_base_control(), "TabContainer"):
        		for i in node.get_tab_count():
        			if node.get_tab_title(i) == title:
        				return node
        	return null

        func titles(tabs):
        	return range(tabs.get_tab_count()).map(func(i): return tabs.get_tab_title(i))

        func type(text):
        	search.text = text
        	search.text_changed.emit(text)
        	await wait(2)

        func run():
        	await wait(120)
        	# The docks go where the layout has them once the first scan is through.
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(60)
        	DisplayServer.window_set_size(Vector2i(1920, 1030))
        	get_tree().root.size = Vector2i(1920, 1030)
        	await wait(30)
        	# A modal dialog takes all input; the editor of this test can show one.
        	for next in every(get_tree().root, "Window"):
        		if next != get_tree().root and next.visible and next.exclusive:
        			next.hide()
        	var base = EditorInterface.get_base_control()
        	library = find(base, "GameLibrary")
        	if library == null:
        		fail("there is no Game Library")
        		finish()
        		return
        	search = library.get_node("Search")
        	sections = library.get_node("Sections")
        	docks()
        	if not library.is_visible_in_tree():
        		fail("the Game Library is not in front in a project that is opened with it for the first time")
        	var tabs = holder("Game Library")
        	tabs.current_tab = titles(tabs).find("Game Library")
        	await wait(5)
        	if titles(sections) != ["Maps", "Actors", "Buildings", "Sounds", "Effects"]:
        		fail("the sections are %s" % [titles(sections)])
        	await maps()
        	await actors()
        	await buildings()
        	finish()

        # Three docks, of which the old layout's Flags is where the user had put it, and nothing of what is gone.
        func docks():
        	var left = titles(holder("Game Library"))
        	if not left.has("FileSystem"):
        		fail("the Game Library is not beside FileSystem but in %s" % [left])
        	var right = titles(holder("OcarinaForge"))
        	if not right.has("Inspector"):
        		fail("OcarinaForge is not beside the Inspector but in %s" % [right])
        	if titles(holder("Flags")).has("Inspector"):
        		fail("Flags is not where the layout has it")
        	for gone in ["Talk", "Forge Assets", "Forge Prefabs"]:
        		if holder(gone) != null:
        			fail("there is still a dock " + gone)
        	var menu = every(EditorInterface.get_base_control(), "PopupMenu").filter(func(it): return rows(it).has("FileSystem"))
        	print("LIBRARY dock menus %s" % [menu.map(func(it): return rows(it))])
        	if not menu.any(func(it): return rows(it).has("Game Library") and rows(it).has("Flags")):
        		fail("Editor Docks does not list the Game Library")
        	for dock in every(EditorInterface.get_base_control(), "EditorDock"):
        		var ours = dock.title in ["Game Library", "OcarinaForge", "Flags"]
        		if ours and not EditorInterface.get_editor_theme().has_icon(dock.icon_name, "EditorIcons"):
        			fail("the editor has no icon " + dock.icon_name)

        func maps():
        	var actors = find(library, "Results")
        	if actors.item_count > 0 or find(library, "Available").item_count > 0 or find(library, "NewFrom").item_count > 0:
        		fail("the dump was read before its section was shown")
        	var list = find(library, "OpenMap").find_child("Maps", true, false)
        	await type("no such map")
        	if list.get_root().get_child_count() != 0:
        		fail("the search does not filter the maps")
        	await type("child hyrule")
        	if list.get_root().get_child_count() != 1:
        		fail("the search does not find the map")
        		return
        	# As a double-click does.
        	list.get_root().get_child(0).get_child(0).select(0)
        	list.item_activated.emit()
        	if not await until(edits_the_map, 2000):
        		fail("the map was not opened: " + find(library, "OpenMap").find_child("Status", true, false).text)
        	# Add maps has the same search.
        	find(library, "AddFold").expand()
        	var available = find(library, "Available")
        	await wait(5)
        	if rows(available) != []:
        		fail("Add maps shows %s, which the search does not hold" % [rows(available)])
        	await type("home")
        	if rows(available) != ["Home (child)"]:
        		fail("Add maps shows %s for home" % [rows(available)])
        	await type("")

        func edits_the_map():
        	var root = EditorInterface.get_edited_scene_root()
        	return root != null and root.scene_file_path == MAP

        func placed(map, prefix):
        	var found = []
        	for node in map.find_children("*", "Node3D", true, false):
        		if str(node.name).begins_with(prefix) and node.owner == map:
        			found.append(node)
        	return found

        func undo(map):
        	var manager = EditorInterface.get_editor_undo_redo()
        	manager.get_history_undo_redo(manager.get_object_history_id(map)).undo()

        # Drags an item of a list to a point of the 3D view, given in shares of its size, with the mouse.
        func drag(list, index, share):
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	list.ensure_current_is_visible()
        	var above = list.get_parent()
        	while above != library:
        		if above is ScrollContainer:
        			above.ensure_control_visible(list)
        			await wait(3)
        		above = above.get_parent()
        	var view = EditorInterface.get_editor_viewport_3d(0).get_parent()
        	var from = list.get_global_transform_with_canvas() * (list.get_item_rect(index).position + Vector2(12, 8))
        	var to = view.get_global_rect().position + view.get_global_rect().size * share
        	button(from, true)
        	await wait(3)
        	move(from, from + Vector2(20, 0))
        	await wait(3)
        	move(from + Vector2(20, 0), to)
        	await wait(3)
        	if not get_viewport().gui_is_dragging():
        		fail("nothing is dragged from %s at %s" % [list.name, from])
        	# What is under the mouse now: what a press on the list shows can make the dock wider and the view smaller.
        	var viewport = EditorInterface.get_editor_viewport_3d(0)
        	var at = (to - view.get_global_rect().position) / view.get_global_rect().size * Vector2(viewport.size)
        	from_eye = viewport.get_camera_3d().project_ray_origin(at)
        	along = viewport.get_camera_3d().project_ray_normal(at)
        	button(to, false)
        	await wait(5)
        	if find(EditorInterface.get_base_control(), "LibraryDrop") != null:
        		fail("the drop area stays after the drag")

        func button(at, pressed):
        	var event = InputEventMouseButton.new()
        	event.button_index = MOUSE_BUTTON_LEFT
        	event.button_mask = MOUSE_BUTTON_MASK_LEFT if pressed else 0
        	event.pressed = pressed
        	event.position = at
        	event.global_position = at
        	Input.parse_input_event(event)

        func move(from, to):
        	var event = InputEventMouseMotion.new()
        	event.button_mask = MOUSE_BUTTON_MASK_LEFT
        	event.position = to
        	event.global_position = to
        	event.relative = to - from
        	Input.parse_input_event(event)

        # How far a point is from what was under the mouse as it let go.
        func off_ray(point):
        	return point.distance_to(from_eye + along * maxf(0, (point - from_eye).dot(along)))

        func actors():
        	sections.current_tab = 1
        	var list = find(library, "Results")
        	if not await until(func(): return list.item_count > 0, 600):
        		fail("the actors were not listed")
        		return
        	var all = list.item_count
        	await type("lamp")
        	if list.item_count != 1 or all < 2:
        		fail("the search shows %d of %d actors" % [list.item_count, all])
        	var page = find(sections, "Actors")
        	var map = EditorInterface.get_edited_scene_root()
        	var model = "res://models/Obj_Lamp.tscn"
        	if not placed(map, "Obj_Lamp").is_empty():
        		fail("the map has a lamp already")

        	# Dragged, with the import on the way.
        	var share = Vector2(0.5, 0.6)
        	await drag(list, 0, share)
        	if not await until(func(): return not placed(map, "Obj_Lamp").is_empty(), 600):
        		fail("the dragged lamp was not placed: " + status(page))
        		return
        	var lamp = placed(map, "Obj_Lamp")[0]
        	print("LIBRARY lamp %s at %s, camera at %s" % [lamp.name, lamp.global_position, from_eye])
        	if off_ray(lamp.global_position) > 0.05:
        		fail("the lamp is at %s, %s from the mouse" % [lamp.global_position, off_ray(lamp.global_position)])
        	if absf(lamp.global_position.y) > 0.05:
        		fail("the lamp is not on the ground plane")
        	if not lamp.has_meta("ocarina_new_hash") or str(lamp.get_parent().name) != "Actors":
        		fail("the lamp is not placed as Add to open map does it")
        	if not status(page).contains("where you let it go"):
        		fail("the dock says " + status(page))
        	undo(map)
        	await wait(2)
        	if not placed(map, "Obj_Lamp").is_empty():
        		fail("one undo does not take the lamp away")

        	# On a mesh in the way, though the mesh has no collision.
        	var wall = MeshInstance3D.new()
        	wall.mesh = BoxMesh.new()
        	map.add_child(wall)
        	wall.global_position = from_eye + along * 2
        	await drag(list, 0, share)
        	if await until(func(): return not placed(map, "Obj_Lamp").is_empty(), 600):
        		lamp = placed(map, "Obj_Lamp")[0]
        		var far = lamp.global_position.distance_to(from_eye)
        		if far > 1.6 or far < 1 or off_ray(lamp.global_position) > 0.05:
        			fail("the lamp is %s m from the camera, not on the box at 2 m" % far)
        		undo(map)
        	else:
        		fail("the lamp was not placed on the box: " + status(page))
        	wall.free()

        	# The button does what it did.
        	list.select(0)
        	list.item_selected.emit(0)
        	for one in every(page, "Button"):
        		if one.text == "Add to open map" and one.is_visible_in_tree():
        			one.pressed.emit()
        			break
        	await wait(5)
        	if placed(map, "Obj_Lamp").size() != 1:
        		fail("the button did not place the lamp: " + status(page))
        	undo(map)
        	await wait(2)
        	await type("")

        func status(page):
        	return " / ".join(every(page, "Label").filter(func(it): return it.is_visible_in_tree()).map(func(it): return it.text))

        func buildings():
        	sections.current_tab = 2
        	await wait(5)
        	var page = find(sections, "Buildings")
        	var map = EditorInterface.get_edited_scene_root()
        	var saved = find(page, "Saved")
        	if rows(saved).size() != 1 or not rows(saved)[0].begins_with("Shed"):
        		fail("the saved buildings are %s" % [rows(saved)])
        	await type("house")
        	if saved.item_count != 0:
        		fail("the search does not filter the saved buildings")
        	await type("")
        	if find(page, "Parts").is_visible_in_tree():
        		fail("a building's parts are shown with none chosen")
        	await drag(saved, 0, Vector2(0.4, 0.6))
        	if not await until(func(): return not placed(map, "Prefab_").is_empty(), 1200):
        		fail("the dragged building was not placed: " + status(page))
        		return
        	var shed = placed(map, "Prefab_")[0]
        	print("LIBRARY shed %s at %s: %s" % [shed.name, shed.global_position, status(page)])
        	if library.get_combined_minimum_size().x > 246:
        		fail("the library asks for a width of %d with a building's parts shown" % library.get_combined_minimum_size().x)
        	if off_ray(shed.global_position) > 0.05:
        		fail("the building is at %s, %s from the mouse" % [shed.global_position, off_ray(shed.global_position)])
        	undo(map)
        	await wait(3)
        	if not placed(map, "Prefab_").is_empty():
        		fail("one undo does not take the building away")

        	# One of the game's own, which is saved first.
        	every(page, "TabContainer")[0].current_tab = 1
        	await wait(3)
        	var finding = every(page, "TabContainer")[0].get_current_tab_control()
        	var maps = every(finding, "OptionButton")[0]
        	for i in maps.item_count:
        		if maps.get_item_text(i) == "Hill_Child":
        			maps.select(i)
        			maps.item_selected.emit(i)
        	for one in every(page, "Button"):
        		if one.is_visible_in_tree() and one.text == "List buildings":
        			one.pressed.emit()
        	await wait(30)
        	var found = every(finding, "ItemList")[0]
        	if found.item_count != 1:
        		fail("Hill_Child has the buildings %s: %s" % [rows(found), status(page)])
        		return
        	await drag(found, 0, Vector2(0.6, 0.6))
        	if not await until(func(): return not placed(map, "Prefab_").is_empty(), 1200):
        		fail("the game's building was not placed: " + status(page))
        		return
        	if rows(saved).size() != 2:
        		fail("the building was not saved: %s" % [rows(saved)])
        	undo(map)
        	await wait(3)

        func finish():
        	print("LIBRARY done")
        	get_tree().quit()
        """;
}
