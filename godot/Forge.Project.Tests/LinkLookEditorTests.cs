using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticLink;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// How Link looks, and a tunic of the author's own, in the editor: the file from the Create New menu, its rows with undo and arrows, a
/// picture given and painted over, another model for the grown-up, a name that is refused, and what of it is in the mod.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "Items")]
public sealed class LinkLookEditorTests : IDisposable
{
    readonly TempFolder _folder = new("forge-link-editor");
    string Root => _folder.Path;
    string Project => Path.Combine(Root, "project");

    public void Dispose() => _folder.Dispose();

    void Build()
    {
        string dump = SyntheticDump.Write(Path.Combine(Root, "dump"));
        SyntheticActors.Write(dump);
        SyntheticGear.Write(dump);
        SyntheticLink.Write(dump);
        // (a game's picture to read: its cloth is green, with one line in it)
        string textures = Directory.CreateDirectory(Path.Combine(dump, "romfs", "Tex")).FullName;
        byte[] green = [.. Enumerable.Range(0, 64).SelectMany(at => at < 8 ? new byte[] { 20, 40, 20, 255 } : [60, 120, 40, 255])];
        foreach (string texture in new[] { Cloth, GoronCloth })
            File.WriteAllBytes(Path.Combine(textures, texture + ".bntx.zs"), ZstdFrames.Compress(BntxWriter.Write(texture, true, BntxWriter.AsItIs, green, 8, 8)));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(ModOverlay.Path(Project)).FullName, LongshotManifest.Toml), "id = \"local/own\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        byte[] mine = [.. Enumerable.Range(0, 64).SelectMany(at => new byte[] { (byte)(at * 4), 10, 200, 255 })];
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(Project, "art")).FullName, "mine.png"), PngImage.Encode(mine, 8, 8));
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/link_check/plugin.cfg\""));
    }

    async Task Run(string check)
    {
        GodotRun.AddPlugin(Project, "link_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + GearEditorTests.Rows + Rows + check).Replace("__PROJECT__", Project.Replace('\\', '/')));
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

    static (int R, int G, int B) Mean(string png)
    {
        var (rgba, width, height) = PngImage.Decode(File.ReadAllBytes(png));
        long[] sums = new long[3];
        for (int at = 0; at < rgba.Length; at++) if (at % 4 < 3) sums[at % 4] += rgba[at];
        return ((int)(sums[0] / (width * height)), (int)(sums[1] / (width * height)), (int)(sums[2] / (width * height)));
    }

    [GodotFact]
    public async Task HisClothesArePaintedUndoneAndExported()
    {
        Build();
        await Run(Painted);
        var look = LinkLooks.Read(Project);
        Assert.Equal("#a02040", look["young"].Colours[Dark]);
        Assert.Equal([Cloth], look["young"].Skin.Keys);
        Assert.Equal("Player_Adult_Dark", look["grownUp"].Model);

        var (folder, content, log) = await Export("first");
        Assert.Contains("gameModel(\"Player_Adult_Dark\")", content);
        foreach (string actor in new[] { "Player_Child", "PouchPlayer_Child", "Dm_Player_Child_Op", "Dm_Obj_ChildHat_A_01", "Player_Adult", "PouchPlayer_Adult", "Player_Base" }) Assert.Contains($"actor: \"{actor}\"", content);
        var pictures = Directory.GetFiles(Path.Combine(folder, "skins"), "*.png", SearchOption.AllDirectories);
        string shorts = Assert.Single(pictures, file => Path.GetFileName(file).StartsWith(Dark, StringComparison.Ordinal));
        var (r, g, b) = Mean(shorts);
        Assert.True(Math.Abs(r - 0xa0) < 3 && Math.Abs(g - 0x20) < 3 && Math.Abs(b - 0x40) < 3, $"{r} {g} {b}");
        string cloth = Assert.Single(pictures, file => file.Contains("young", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(file).StartsWith(Cloth, StringComparison.Ordinal));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Project, "art", "mine.png")), File.ReadAllBytes(cloth));
        // The game's own, saved to paint over and left as it was, is left out.
        Assert.Contains(GoronCloth, log);
        Assert.DoesNotContain(pictures, file => Path.GetFileName(file).StartsWith(GoronCloth, StringComparison.Ordinal));
    }

    [GodotFact]
    public async Task ATunicOfTheAuthorsHasItsRows()
    {
        Build();
        await Run(Tunic);
        var (folder, content, _) = await Export("first");
        Assert.Contains("id: \"Redtunic\"", content);
        Assert.Contains("from: \"Armor_Adult_Goron\"", content);
        Assert.True(File.Exists(OwnItems.Disk(Project, "Redtunic", GearIcon.File)));
        Assert.Contains(Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories), file => Path.GetFileName(file).StartsWith(GoronCloth, StringComparison.Ordinal));
    }

    [GodotFact]
    public async Task WithoutTheGameTheFileStaysAsItIs()
    {
        Build();
        Directory.Move(Path.Combine(Root, "dump"), Path.Combine(Root, "gone"));
        await Run("""
            func run():
            	write_json(LINK, {"young": {"colours": {"Angin_Tile_A_Alb": "#102030"}}})
            	await settled()
            	await bring_up("Inspector")
            	await show(LINK)
            	expect("nothing says that the dump is gone", noted("Young Link", "dump cannot be read"))
            	expect("there are rows without the game", row("Young Link", CLOTH) == null)
            	same(read(LINK), {"young": {"colours": {"Angin_Tile_A_Alb": "#102030"}}}, "the file")

            """);
    }

    const string Rows = """
        const LINK = "res://looks/Link.json"
        const RED = "res://items/Redtunic/item.json"
        const CLOTH = "colour_Angin_Tile_A_Alb"
        const GORON = "colour_Mt_Angin_Armor_Adult_Goron_Alb"

        # The game's own is read while the editor goes on.
        func shown(title, name):
        	for i in 2000:
        		if row(title, name) != null:
        			return
        		await wait(1)
        	fail("no row %s/%s" % [title, name])

        # (a row with something at its end)
        func inner(title, name):
        	var field = row(title, name)
        	return field.get_child(0) if field is HBoxContainer else field

        func close(found, wanted, what):
        	expect("%s is %s and not %s" % [what, found, wanted], found is Color and absf(found.r - wanted.r) < 0.02 and absf(found.g - wanted.g) < 0.02 and absf(found.b - wanted.b) < 0.02)

        func back(path):
        	var undo = EditorInterface.get_editor_undo_redo()
        	undo.get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY).undo()
        	await wait(10)

        func give(title, name, path):
        	var field = inner(title, name)
        	if field == null:
        		fail("no picture %s/%s" % [title, name])
        		return
        	field.emit_changed(field.get_edited_property(), load(path))
        	await settled()

        func new_file(line):
        	await menu("res://", "Create")
        	var pressed = false
        	for popup in walk(get_tree().root):
        		if is_instance_valid(popup) and popup is PopupMenu and not pressed:
        			for i in popup.item_count:
        				if popup.get_item_text(i) == line and not pressed:
        					pressed = true
        					popup.id_pressed.emit(popup.get_item_id(i))
        	expect("no line %s" % line, pressed)
        	for popup in open_menus():
        		popup.hide()
        	await settled()


        """;

    const string Painted = """
        func run():
        	await new_file("Link's Look")
        	expect("no file was made", FileAccess.file_exists(LINK))
        	await bring_up("Inspector")
        	await show(LINK)
        	await shown("Young Link", CLOTH)
        	await shown("His Zora Tunic", "colour_Mt_Angin_Armor_Adult_Zora_Alb")
        	for i in 300:
        		if section("Young Link's pictures").find_child("Small", true, false) != null:
        			break
        		await wait(1)
        	expect("no small picture of the game's is shown", section("Young Link's pictures").find_child("Small", true, false) != null)
        	expect("nothing says why he has no other model", noted("Young Link", "none has all the bones"))
        	# What is shown first is the mean of the game's picture.
        	close(value("Young Link", CLOTH), Color8(55, 110, 38), "the game's cloth")
        	expect("an arrow with nothing changed", not row("Young Link", CLOTH).get_edited_object().property_can_revert(row("Young Link", CLOTH).get_edited_property()))

        	await edit("Young Link", CLOTH, Color("206080"))
        	same(read(LINK), {"young": {"colours": {"Angin_Tile_A_Alb": "#206080"}}}, "a colour in the file")
        	await back(LINK)
        	same(read(LINK).get("young", {}), {}, "the file after undo")
        	await edit("Young Link", CLOTH, Color("206080"))
        	await revert("Young Link", CLOTH)
        	same(read(LINK).get("young", {}), {}, "the file after the arrow")
        	await edit("Young Link", "colour_Angin_Tile_A_Dark_Alb", Color("a02040"))

        	# A picture takes the place of a colour, and a colour that of a picture.
        	await edit("Young Link", CLOTH, Color("206080"))
        	await give("Young Link's pictures", "Angin_Tile_A_Alb", "res://art/mine.png")
        	same(read(LINK).get("young").get("skin", {}).keys(), ["Angin_Tile_A_Alb"], "the picture in the file")
        	same(read(LINK).get("young").get("colours"), {"Angin_Tile_A_Dark_Alb": "#a02040"}, "the colours beside it")
        	expect("the picture was not copied", FileAccess.file_exists("res://looks/Link/young/Angin_Tile_A_Alb.png"))
        	expect("nothing says that it has a picture", noted("Young Link", "it has a picture of yours"))
        	await edit("Young Link", CLOTH, Color("206080"))
        	expect("the colour left the picture", not read(LINK).get("young").has("skin"))
        	await give("Young Link's pictures", "Angin_Tile_A_Alb", "res://art/mine.png")

        	# The game's own, to paint over.
        	var left = row("His Goron Tunic's pictures", "paint_over").get_node("Button").get_popup()
        	same(left.item_count, 1, "the pictures to paint over")
        	await press("His Goron Tunic's pictures", "paint_over", 0)
        	await settled()
        	expect("nothing was saved", FileAccess.file_exists("res://looks/Link/goronTunic/Mt_Angin_Armor_Adult_Goron_Alb.png"))

        	# Another model, with all of his bones.
        	await edit("Grown-up Link", CLOTH, Color("204020"))
        	for i in 2000:
        		if not noted("Grown-up Link", "is looking for"):
        			break
        		await wait(1)
        	await edit("Grown-up Link", "looks_like", "Player_Adult_Dark")
        	same(read(LINK).get("grownUp").get("model"), "Player_Adult_Dark", "the model in the file")
        	expect("his colour is shown with another model", row("Grown-up Link", CLOTH) == null and section("Grown-up Link's pictures") == null)
        	expect("nothing says why", noted("Grown-up Link", "are not used"))
        	expect("his colour is gone", read(LINK).get("grownUp").has("colours"))

        	# It is read only by its own name, so that stays.
        	DirAccess.rename_absolute(ProjectSettings.globalize_path(LINK), ProjectSettings.globalize_path("res://looks/Hero.json"))
        	EditorInterface.get_file_system_dock().files_moved.emit(LINK, "res://looks/Hero.json")
        	await settled()
        	for node in walk(get_tree().root):
        		if node is AcceptDialog and node.visible and node.ok_button_text == "Put back":
        			expect("nothing says what is read", "only from looks/Link.json" in node.dialog_text)
        			node.get_ok_button().pressed.emit()
        			break
        	await settled()
        	expect("the file is not back", FileAccess.file_exists(LINK) and not FileAccess.file_exists("res://looks/Hero.json"))
        	# The menu shows the one that is there.
        	var was = FileAccess.get_file_as_string(LINK)
        	await new_file("Link's Look")
        	same(FileAccess.get_file_as_string(LINK), was, "the file after the menu was used again")

        """;

    const string Tunic = """
        func run():
        	write_json(RED, {"from": "Armor_Adult_Goron", "name": "Red Tunic"})
        	await settled()
        	await bring_up("Inspector")
        	await show(RED)
        	await shown("Look", GORON)
        	expect("a tunic has a shape", section("Shape") == null)
        	expect("it asks who wears it", not row("Link's bag", "worn_by") is EditorProperty and noted("Link's bag", "grown-up Link"))
        	same([value("Tunic", "keepsOutHeat"), value("Tunic", "breathesUnderWater"), value("Tunic", "likeLikeTakesIt")], [true, false, true], "what the game's does")
        	# Without a colour no picture of it is drawn.
        	await press("Item", "draw")
        	expect("the game's own can be drawn", noted("Item", "Choose a colour"))

        	await edit("Tunic", "breathesUnderWater", true)
        	expect("nothing says what has no room", noted("Tunic", "\"A Like Like can take it\" is left out"))
        	expect("what has no room is said to be so", not noted("Tunic", "in it. A Like Like can take it."))
        	await edit("Tunic", "likeLikeTakesIt", false)
        	expect("it still says that one has no room", not noted("Tunic", "is left out"))
        	same(read(RED).get("breathesUnderWater"), true, "a box in the file")
        	same(read(RED).get("likeLikeTakesIt"), false, "another in the file")
        	await revert("Tunic", "likeLikeTakesIt")
        	expect("the arrow left a box", not read(RED).has("likeLikeTakesIt"))

        	same(value("Link's bag", "before"), false, "what its square shows first")
        	expect("nothing says when it is not seen", noted("Link's bag", "this one is not shown"))
        	await edit("Link's bag", "before", true)
        	same(read(RED).get("before"), true, "its place in the file")
        	expect("nothing says what is hidden now", noted("Link's bag", "is not shown there"))

        	await edit("Look", GORON, Color("c01818"))
        	same(read(RED).get("colours"), {"Mt_Angin_Armor_Adult_Goron_Alb": "#c01818"}, "its colour in the file")
        	await press("Item", "draw")
        	await settled()
        	expect("no picture of it was made", read(RED).has("icon"))
        	await edit("Look", "looks_like", "Armor_Adult_Zora")
        	expect("its colour is shown with the other's look", row("Look", GORON) == null and noted("Look", "its colour is not used"))
        	await revert("Look", "looks_like")
        	expect("its colour is gone", row("Look", GORON) != null)

        """;
}
