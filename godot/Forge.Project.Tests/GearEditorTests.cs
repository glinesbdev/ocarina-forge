using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticGear;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// A sword and a shield of the author's own in the editor: what the Inspector has for them, a shape put together in a scene, moved, undone
/// and chosen from a file, how far it hits by the scene's handle, and what of all that is in the mod.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "Items")]
public sealed class GearEditorTests : IDisposable
{
    readonly TempFolder _folder = new("forge-gear-editor");
    string Root => _folder.Path;
    string Project => Path.Combine(Root, "project");

    public void Dispose() => _folder.Dispose();

    void Build()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump"));
        SyntheticActors.Write(dump);
        SyntheticGear.Write(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(ModOverlay.Path(Project)).FullName, LongshotManifest.Toml), "id = \"local/own\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/gear_check/plugin.cfg\""));
    }

    async Task Run(string check)
    {
        GodotRun.AddPlugin(Project, "gear_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + Rows + check).Replace("__PROJECT__", Project.Replace('\\', '/')).Replace("__ACTORS__", MapPaths.ForBanc(SyntheticItems.Bank).Actors).Replace("__OUTSIDE__", Path.Combine(Root, "outside").Replace('\\', '/')));
        await GodotRun.Checks(Project, "FILES");
    }

    /// <summary>The mod of an export, by the name of the run.</summary>
    async Task<(string Folder, string Content, string Log)> Export(string run)
    {
        string mods = Path.Combine(Root, run, "mods");
        string log = await GodotRun.Passes(Project, "--", "--export-longshot", mods, "--mod-id", "local/other", "--remove-actors");
        string folder = Path.Combine(mods, "other");
        return (folder, string.Join('\n', Directory.GetFiles(folder, "*.ts", SearchOption.AllDirectories).Select(File.ReadAllText)), log);
    }

    static MeshGeometry Mesh(string folder, string file) => StaticMesh.Read(File.ReadAllBytes(Path.Combine(folder, "items", "Boxblade", file))).Mesh;

    static void Near(Vec3 from, Vec3 to, MeshGeometry mesh)
    {
        foreach (var (wanted, found) in new[] { (from.X, mesh.Min.X), (from.Y, mesh.Min.Y), (from.Z, mesh.Min.Z), (to.X, mesh.Max.X), (to.Y, mesh.Max.Y), (to.Z, mesh.Max.Z) })
            Assert.True(Math.Abs(wanted - found) < 0.001, $"from {mesh.Min} to {mesh.Max}, and not from {from} to {to}");
    }

    static (byte, byte, byte) ColourOf(string file, MeshGeometry mesh, Func<WriteVertex, bool> which)
    {
        var (rgba, width, height) = PngImage.Decode(File.ReadAllBytes(file));
        var uv = mesh.Vertices.First(which).Uv;
        int at = (Math.Min((int)(uv.V * height), height - 1) * width + Math.Min((int)(uv.U * width), width - 1)) * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2]);
    }

    [GodotFact]
    public async Task ASwordIsGivenAShapeMovedUndoneAndExported()
    {
        Build();
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "outside")).FullName, "plate.glb"), GlbMesh.Write(OwnGearTests.Box(new(-0.3, -0.05, -0.4), new(0.3, 0.05, 0.4))));
        var middle = GearModel.Of(DumpFolder.Open(Path.Combine(Root, "dump")), SyntheticGear.Deku)!.Middle;
        await Run(Makes.Replace("__MIDDLE__", FormattableString.Invariant($"{middle.X}, {middle.Y}, {middle.Z}")));
        // (a file with its middle at its own zero is where the game turns the shield)
        Near(new(middle.X - 0.3, middle.Y - 0.05, middle.Z - 0.4), new(middle.X + 0.3, middle.Y + 0.05, middle.Z + 0.4), GearShape.Mesh(Project, "Plate", GearShape.Shield)!);
        Assert.True(GearEdits.Read(Project, "Boxblade").Worn == GearEdits.ByBoth, File.ReadAllText(OwnItems.Disk(Project, "Boxblade", "item.json")));

        // What is in the mod is what the scene has, to the millimetre, and each box has its colour.
        var (folder, content, log) = await Export("first");
        var blade = Mesh(folder, "sword.lsmesh");
        Near(new(-0.15, -0.05, -0.1), new(0.15, 0.05, 1.3), blade);
        string colours = Path.Combine(folder, "items", "Boxblade", "sword_colour.png");
        Assert.Equal((255, 0, 0), ColourOf(colours, blade, vertex => vertex.Position.Z > 1.2));
        Assert.Equal((0, 0, 255), ColourOf(colours, blade, vertex => vertex.Position.X > 0.14));
        // (the made-up game's sword has no metal to put this one's in, which is said)
        Assert.Equal((255, 255, 255), ColourOf(GearShape.PictureFile(Project, "Boxblade", GearShape.Sword, GearShape.Metal), blade, vertex => vertex.Position.X > 0.14));
        Near(new(-0.1, -0.04, 0.1), new(0.1, 0.04, 1.35), Mesh(folder, "sheath.lsmesh"));
        // The scene's handle was pulled to 2 m, and the number since set to 2.5.
        Assert.Equal(2.5, GearEdits.Read(Project, "Boxblade").Reach);
        foreach (string part in new[] { "id: \"Boxblade\"", "shape: \"", "BaseAttack", "IsUsableAdult: true", "IsUsableChild: true" }) Assert.Contains(part, content);
        Assert.Contains("no metal in the game", log);
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) Assert.DoesNotContain(Path.GetExtension(file), new[] { ".tscn", ".res", ".txt" });
        Assert.False(Directory.Exists(Path.Combine(folder, "items", "Plate", "mesh")));
        Assert.Contains("a CSG shape under Sword".ToLowerInvariant(), log.ToLowerInvariant());

        // What is made of the scene is made again at each export, whatever is there.
        Directory.Delete(OwnItems.Disk(Project, "Boxblade", GearShape.Made), true);
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "items", "Boxblade", "sword.lsmesh")), File.ReadAllBytes(Path.Combine((await Export("again")).Folder, "items", "Boxblade", "sword.lsmesh")));

        await Run(Folders);
        Assert.False(Directory.Exists(Path.Combine(Project, "items", "Boxblade")));
        var renamed = await Export("renamed");
        // A chest holds what Link holds up, which gives him the sword.
        Assert.Contains("heldGear({ id: \"HeldLongblade\", from: \"Item_Sword_Kokiri\"", renamed.Content);
        Assert.Contains($"Item_{GroundPickups.Word("local/own")}_HeldLongblade", string.Join('\n', Directory.GetFiles(Path.Combine(renamed.Folder, "patches"), "*", SearchOption.AllDirectories).Select(File.ReadAllText)));
        Assert.True(File.Exists(Path.Combine(renamed.Folder, "items", "Longblade", "sword.lsmesh")));
        Assert.DoesNotContain("Boxblade", renamed.Content);
        // The copy has its own, and the shield the mesh that was chosen for it.
        Assert.True(File.Exists(Path.Combine(renamed.Folder, "items", "Copyblade", "sword.lsmesh")));
        Assert.True(File.Exists(Path.Combine(renamed.Folder, "items", "Plate", "shield.glb")));

        // A scene that cannot be read is no reason to have an old shape in the mod.
        File.WriteAllText(OwnItems.Disk(Project, "Longblade", GearShape.File), "[gd_scene format=3]\n");
        var broken = await Export("broken");
        Assert.False(File.Exists(Path.Combine(broken.Folder, "items", "Longblade", "sword.lsmesh")));
        Assert.Contains("Its shape is the game's until this is put right", broken.Log);
    }

    [GodotFact]
    public async Task AShapeIsMadeWithoutTheGame()
    {
        Build();
        Directory.Move(Path.Combine(Root, "dump"), Path.Combine(Root, "gone"));
        await Run("""
            func run():
            	write_json(BLADE, {"from": "Weapon_Sword_Kokiri"})
            	await settled()
            	await bring_up("Inspector")
            	await show(BLADE)
            	expect("nothing says that the dump is gone", noted("Item", "dump cannot be read"))
            	await press("Shape", "make")
            	await settled()
            	var root = EditorInterface.get_edited_scene_root()
            	expect("no scene is open, and the rows say: " + notes(), root != null and root.scene_file_path == SCENE)
            	if root != null:
            		expect("the scene has no place for the sword", root.has_node("Sword") and root.has_node("Sheath") and root.has_node("Hand"))
            		await put(root, "Sword", Vector3(0.1, 0.1, 1), Vector3(0, 0, 0.5), Color.RED)
            		await saved()
            		await show(BLADE)
            		expect("the rows do not say what was made", noted("Shape", "12 triangles"))

            """);
        Near(new(-0.05, -0.05, 0), new(0.05, 0.05, 1), GearShape.Mesh(Project, "Boxblade", GearShape.Sword)!);
    }

    internal const string Rows = """
        const BLADE = "res://items/Boxblade/item.json"
        const GLASS = "res://items/Glass/item.json"
        const SCENE = "res://items/Boxblade/shape.tscn"

        func read(path):
        	return JSON.parse_string(FileAccess.get_file_as_string(ProjectSettings.globalize_path(path)))

        func write_json(path, value):
        	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(path.get_base_dir()))
        	write(path, JSON.stringify(value))
        	EditorInterface.get_resource_filesystem().scan()

        func settled():
        	await wait(30)
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(30)

        func show(path):
        	EditorInterface.edit_resource(load(path))
        	await wait(10)

        func press(title, name, chosen = -1):
        	var field = row(title, name)
        	if field == null:
        		fail("no button %s/%s" % [title, name])
        		return
        	if chosen < 0:
        		field.get_node("Button").pressed.emit()
        	else:
        		field.get_node("Button").get_popup().index_pressed.emit(chosen)
        	await wait(20)

        func put(root, part, size, at, colour, metal = 0.0):
        	var node = MeshInstance3D.new()
        	node.mesh = BoxMesh.new()
        	node.mesh.size = size
        	node.mesh.material = StandardMaterial3D.new()
        	node.mesh.material.albedo_color = colour
        	node.mesh.material.metallic = metal
        	root.get_node(part).add_child(node, true)
        	node.owner = root
        	node.position = at
        	return node

        func saved():
        	expect("the scene could not be saved", EditorInterface.save_scene() == OK)
        	await wait(20)

        func near(found, wanted, what):
        	expect("%s is %s and not %s" % [what, found, wanted], abs(found - wanted) < 0.002)

        func capsule():
        	return EditorInterface.get_edited_scene_root().get_node("Reach/Shape")

        func far():
        	var shape = capsule()
        	return (shape.transform * Vector3(0, shape.shape.height / 2, 0)).z

        func notes():
        	return ", ".join(section("Shape").find_children("*", "Label", true, false).map(func(label): return label.text))

        func dialog(name):
        	for node in walk(get_tree().root):
        		if node is Window and node.name.begins_with(name) and node.visible:
        			return node
        	fail("no window %s" % name)
        	return null


        """;

    const string Makes = """
        func run():
        	# A new one: swords and shields are apart in the list, and neither the page of the mod nor a use is set.
        	await menu("res://mod/", "Create")
        	for popup in walk(get_tree().root):
        		if popup is PopupMenu:
        			for i in popup.item_count:
        				if popup.get_item_text(i) == "Item..." and dialogless():
        					popup.id_pressed.emit(popup.get_item_id(i))
        	await wait(10)
        	var ask = dialog("NewItem")
        	var list = ask.find_child("MadeFrom", true, false)
        	same(list.get_item_text(0), "Swords, shields and tunics, which Link wears", "the first heading")
        	expect("a heading can be chosen", not list.is_item_selectable(0))
        	same(list.get_item_metadata(1), "Weapon_Sword_Kokiri", "the first of them")
        	same(list.get_item_text(7), "Items he uses or has", "the second heading")
        	var name = ask.find_child("ItemName", true, false)
        	name.text = "Boxblade"
        	name.text_changed.emit("Boxblade")
        	list.select(1)
        	list.item_selected.emit(1)
        	expect("nothing says what the game asks for", walk(ask).any(func(node): return node is Label and "one made from it does not count there" in node.text))
        	ask.get_ok_button().pressed.emit()
        	for popup in open_menus():
        		popup.hide()
        	await settled()
        	same(read(BLADE), {"from": "Weapon_Sword_Kokiri"}, "the new sword's file")

        	# Its rows.
        	await bring_up("Inspector")
        	await show(BLADE)
        	same(value("Sword", "strength"), 1, "its strength")
        	near(value("Sword", "reach"), 0.9, "its reach")
        	same(value("Link's bag", "worn_by"), "Young Link", "who wears it")
        	same(value("Link's bag", "square"), "Where the game has nothing", "its square")
        	expect("it has what a used item has", section("When Link uses it") == null and row("Link's bag", "page_name") == null and row("Link's bag", "carry") == null)
        	expect("nothing says where it is", noted("Link's bag", "where the game has nothing for him"))
        	expect("its price is not there", row("Link's bag", "buy_price") != null and row("Link's bag", "sell_price") != null)
        	expect("no picture of the sheath's is there", section("Its sheath's pictures") != null)
        	await edit("Sword", "strength", 4)
        	same(read(BLADE).get("strength"), 4.0, "the strength in its file")
        	await revert("Sword", "strength")
        	expect("the arrow left a strength", not read(BLADE).has("strength"))
        	await edit("Sword", "strength", 4)
        	await edit("Link's bag", "worn_by", "Both")
        	same(read(BLADE).get("wornBy"), "both", "who wears it in its file")
        	await edit("Link's bag", "square", "With the Weapon_Sword_Kokiri")
        	same(read(BLADE).get("square"), "Weapon_Sword_Kokiri", "its square in its file")
        	expect("nothing says when it is not seen", noted("Link's bag", "this one is not shown"))
        	await revert("Link's bag", "square")
        	await edit("Look", "looks_like", "Weapon_Sword_Master")
        	same(read(BLADE).get("look"), {"model": "Weapon_Sword_Master"}, "its look")
        	expect("there are pictures of a look that has none", section("Pictures") == null)
        	await revert("Look", "looks_like")
        	# A picture of the game's own is not made.
        	await press("Item", "draw")
        	expect("the game's own can be drawn", noted("Item", "the game's art"))

        	# Its shape.
        	await press("Shape", "make")
        	await settled()
        	var root = EditorInterface.get_edited_scene_root()
        	if root == null or root.scene_file_path != SCENE:
        		fail("the shape's scene is not open")
        		return
        	same(Array(root.get_children().map(func(node): return str(node.name))), ["Sword", "Sheath", "Hand", "Reach", "TheGames"], "the scene's nodes")
        	var ghosts = root.get_node("TheGames").find_children("*", "MeshInstance3D", true, false)
        	expect("the game's own is not see-through", ghosts.size() > 0 and ghosts.all(func(node): return node.material_override != null and node.material_override.albedo_color.a < 0.5))
        	# (the same model is an actor in a map)
        	EditorInterface.edit_node(root.get_node("TheGames/Sword"))
        	await wait(10)
        	expect("the game's own beside it has the rows of a placed actor", section("Condition") == null and section("Actor") == null)
        	near(far(), 0.9, "the scene's reach")
        	near(capsule().shape.radius, 0.1, "how wide it hits")
        	await show(BLADE)
        	expect("nothing says that the sword is empty", noted("Shape", "Nothing is under Sword yet"))
        	var blade = put(root, "Sword", Vector3(0.1, 0.1, 1.4), Vector3(0, 0, 0.6), Color.RED)
        	put(root, "Sword", Vector3(0.1, 0.02, 0.3), Vector3(0, 0, 0.1), Color.BLUE, 1.0).rotation_degrees = Vector3(0, 90, 0)
        	put(root, "Sheath", Vector3(0.2, 0.08, 1.25), Vector3(0, 0, 0.725), Color.GREEN)
        	put(root, "Sword", Vector3(9, 9, 9), Vector3.ZERO, Color.WHITE).visible = false
        	var csg = CSGBox3D.new()
        	root.get_node("Sword").add_child(csg)
        	csg.owner = root
        	await saved()
        	await show(BLADE)
        	expect("the rows do not say what was made: %s" % notes(), noted("Shape", "Sword: 24 triangles, 0.3 m wide, 1.4 m long"))
        	expect("nothing says that the CSG shape is left out", noted("Shape", "CSG"))
        	# Not chosen, it hits as far past the tip as the game's does past its own.
        	expect("the reach did not follow the shape", value("Sword", "reach") > 1.3)
        	near(far(), value("Sword", "reach"), "the scene's reach with a shape")

        	# The handle, and the number.
        	capsule().shape.height = 2.1
        	capsule().position = Vector3(0, 0, 0.95)
        	await saved()
        	near(read(BLADE).get("reach"), 2.0, "the reach of the handle in the file")
        	await show(BLADE)
        	near(value("Sword", "reach"), 2.0, "the reach of the handle in the Inspector")
        	await edit("Sword", "reach", 2.5)
        	near(far(), 2.5, "the scene's reach after the Inspector's")
        	await saved()
        	near(read(BLADE).get("reach"), 2.5, "the Inspector's reach after the scene was saved")

        	# A move is undone, and what goes in the mod with it.
        	var undo = EditorInterface.get_editor_undo_redo()
        	undo.create_action("Move", UndoRedo.MERGE_DISABLE, root)
        	undo.add_do_property(blade, "position", Vector3(0, 0, 1.6))
        	undo.add_undo_property(blade, "position", blade.position)
        	undo.commit_action()
        	await saved()
        	await show(BLADE)
        	expect("the mesh did not follow", noted("Shape", "2.25 m long"))
        	undo.get_history_undo_redo(undo.get_object_history_id(root)).undo()
        	await saved()
        	await show(BLADE)
        	expect("the mesh did not follow the undo", noted("Shape", "1.4 m long"))

        	# In maps it is that shape too.
        	var lying = load("res://items/Boxblade/Boxblade.tscn").instantiate()
        	expect("the game's sword lies on the ground", lying.get_node("Model") is MeshInstance3D and lying.get_node("Model").mesh.get_aabb().size.z > 1.3)
        	lying.free()

        	# A shield whose mesh is a file from elsewhere.
        	write_json("res://items/Plate/item.json", {"from": "Weapon_Shield_Deku"})
        	await settled()
        	await show("res://items/Plate/item.json")
        	expect("a shield has a sword's numbers", section("Shield") != null and row("Shield", "strength") == null and row("Shield", "reach") == null)
        	await press("Shape", "choose")
        	var files = dialog("ChooseShape")
        	files.file_selected.emit("__OUTSIDE__/plate.glb")
        	files.hide()
        	await settled()
        	await show("res://items/Plate/item.json")
        	expect("the file is not its shape: %s" % notes(), noted("Shape", "Shield: 12 triangles, 0.6 m wide, 0.8 m long"))
        	expect("the file is not in the project", FileAccess.file_exists("res://items/Plate/mesh/plate.glb"))
        	var plate = EditorInterface.get_edited_scene_root()
        	same(plate.scene_file_path, "res://items/Plate/shape.tscn", "the open scene")
        	same(plate.get_node("Shield").get_child_count(), 1, "the things in the shield")
        	expect("the shield is not where the game turns one: %s" % plate.get_node("Shield").position, plate.get_node("Shield").position.is_equal_approx(Vector3(__MIDDLE__)))
        	expect("one that is there is said to be askew: %s" % notes(), not noted("Shape", "Its middle is"))

        	# Undone, the shield is the game's again.
        	history().undo()
        	await wait(10)
        	expect("an undo left the shape", not FileAccess.file_exists("res://items/Plate/shape.tscn") and noted("Shape", "has the shape of the game's"))
        	history().redo()
        	await wait(10)
        	expect("a redo left no shape", noted("Shape", "Shield: 12 triangles"))

        	# Who is too small for a shield is young Link, and only one he wears can fit him.
        	expect("a small one can be made to fit him", row("Shield", "fits_young") == null)
        	write_json(GLASS, {"from": "Weapon_Shield_Mirror"})
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	await show(GLASS)
        	expect("nothing says it is too large", noted("Shield", "too large for young Link"))
        	expect("one he does not wear can be made to fit him", row("Shield", "fits_young") == null)
        	await edit("Link's bag", "worn_by", "Both")
        	same(value("Shield", "fits_young"), false, "it fits him as the game has it")
        	await edit("Shield", "fits_young", true)
        	same(read(GLASS).get("fitsYoung"), true, "that it fits him in its file")
        	history().undo()
        	await wait(10)
        	expect("an undo left that it fits him", not read(GLASS).has("fitsYoung") and value("Shield", "fits_young") == false)
        	await edit("Shield", "fits_young", true)
        	await revert("Shield", "fits_young")
        	expect("the arrow left that it fits him", not read(GLASS).has("fitsYoung"))

        func history():
        	return EditorInterface.get_editor_undo_redo().get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)

        func dialogless():
        	return not walk(get_tree().root).any(func(node): return node is Window and node.name.begins_with("NewItem") and node.visible)

        """;

    /// <summary>The item's folder copied, renamed and deleted in FileSystem.</summary>
    const string Folders = """
        func run():
        	while EditorInterface.get_edited_scene_root() != null:
        		EditorInterface.close_scene()
        		await wait(10)
        	# (as Godot's Duplicate leaves it)
        	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://items/Copyblade"))
        	for file in ["item.json", "shape.tscn"]:
        		DirAccess.copy_absolute(ProjectSettings.globalize_path("res://items/Boxblade/" + file), ProjectSettings.globalize_path("res://items/Copyblade/" + file))
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	await rename("res://items/Boxblade/", "Longblade")
        	await settled()
        	await bring_up("Inspector")
        	await show("res://items/Longblade/item.json")
        	expect("the shape stayed behind", noted("Shape", "Sword: 24 triangles"))
        	await press("Shape", "open")
        	await settled()
        	same(EditorInterface.get_edited_scene_root().scene_file_path, "res://items/Longblade/shape.tscn", "the renamed one's scene")
        	await show("res://items/Copyblade/item.json")
        	expect("the copy has no shape", noted("Shape", "Sword: 24 triangles"))
        	# (the first in the order of their names is the one that is seen)
        	expect("the first says that another is before it", not noted("Link's bag", "before it"))
        	await show("res://items/Longblade/item.json")
        	expect("nothing says that two are in one square", noted("Link's bag", "Your Copyblade is in that square before it"))

        	# One that is deleted leaves nothing behind.
        	write_json("res://items/Gone/item.json", {"from": "Weapon_Sword_Kokiri"})
        	await settled()
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Gone/item.json"))
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://items/Gone"))
        	EditorInterface.get_file_system_dock().folder_removed.emit("res://items/Gone/")
        	await settled()

        	# The map's chest gets one.
        	EditorInterface.open_scene_from_path("__ACTORS__")
        	await settled()
        	var chests = EditorInterface.get_edited_scene_root().find_children("*", "Node3D", true, false).filter(func(node): return node.get_meta("ocarina_hash", "") == "0000000000000031")
        	same(chests.size(), 1, "the map's chests")
        	var held = chests[0].get_meta("ocarina_params", {}).duplicate()
        	held["Drop__DropActor"] = ":Longblade"
        	chests[0].set_meta("ocarina_params", held)
        	EditorInterface.mark_scene_as_unsaved()
        	EditorInterface.save_scene()
        	await settled()

        """;
}
