using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The blocks of a marker on the map, and of a prompt at a button, in the Blocks panel of a real editor.</summary>
[Trait("Area", "Blocks")]
public sealed class MapMarkersPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-marker-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task AMarkersPlacePictureAndWordsAreChosenInTheCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticIcons.Write(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        GameIcons.Write(project, DumpFolder.Open(dump));
        ModOverlay.Create(project);
        Directory.CreateDirectory(Path.Combine(project, "pictures"));
        File.WriteAllBytes(Path.Combine(project, "pictures", "tent.png"), PngImage.Encode([.. Enumerable.Repeat((byte)255, 64)], 4, 4));
        TriggerAreas.Put(project, "res://maps/a/Test.tscn", [new("Gate", "KokiriForest_Child", 0, 1, 0, 4, 2, 2)]);
        BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
        // Each way, to be read into the panel and written back as it was; then the card the check builds on.
        List<BlockRow> before =
        [
            When("died", "", new("marker", Name: "Camp", Which: "point", At: new("point", Map: "KokiriForest_Child", X: "1", Y: "2", Z: "3", Label: "Tent"), Icon: "res://pictures/tent.png", Caption: "Our camp"),
                new("marker", "Gate", "Way out", Which: "area", Icon: "MapIconWell_00"), new("marker", Name: "Fell", Which: "event"), new("marker", Name: "Me", Which: "link")),
            When("saved", "", new BlockAction("marker", Name: "Camp", Op: "remove", Which: "point", At: new("point", Map: "KokiriForest_Child", X: "4", Y: "5", Z: "6"))),
            When("enter", "Gate", new BlockAction("prompt", Name: "Read", Which: "X")), When("prompt-pressed", "Read", new BlockAction("prompt", Name: "Read", Op: "hide", Which: "X")),
            Blocks.NewFunction("show it") with { Inputs = [new BlockInput("where", "Gate", "area")], Then = [new BlockAction("marker", "{where}", "Spot", Which: "area")] },
        ];
        Blocks.Save(project, [Blocks.NewRow("saved", "", null), .. before]);

        string shared = GameBlocksPanelTests.Check, sounds = SoundBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + sounds[..sounds.IndexOf("func run()", StringComparison.Ordinal)] + Check)
            .Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        Assert.Equal(Blocks.Serialize(before).Replace("pictures/tent", "pictures/camp"), Blocks.Serialize(Blocks.Read(project).Rows.Skip(1).ToList()));
    }

    const string Check = """
        func scene_of(folder):
        	for name in DirAccess.get_files_at(folder):
        		if name.get_extension() in ["tscn", "scn"]:
        			var root = load(folder.path_join(name)).instantiate()
        			var found = root.has_meta("ocarina_banc")
        			root.free()
        			if found:
        				return folder.path_join(name)
        	for name in DirAccess.get_directories_at(folder):
        		var found = scene_of(folder.path_join(name))
        		if found != "":
        			return found
        	return ""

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
        	await choose(card(), "put a marker on the map")
        	if then()["kind"] != "marker" or then()["which"] != "point" or not said(card()).contains("Give the marker a name"):
        		fail("a new marker is %s: %s" % [then(), said(card())])
        	# The names of the other rules' are offered, to move one.
        	if names(offers(card(), "MarkerList")) != ["Camp", "Fell", "Me", "Spot", "Way out"]:
        		fail("the markers are %s" % [offers(card(), "MarkerList")])
        	await write(box("MarkerList"), "Camp")
        	if not said(card()).contains("nothing picked yet") or not said(card()).contains("Pick the point"):
        		fail("the point that is missing is not said: " + said(card()))
        	# The point of what is selected in a map.
        	var path = scene_of("res://maps")
        	EditorInterface.open_scene_from_path(path)
        	await wait(60)
        	var root = EditorInterface.get_edited_scene_root()
        	var spot = Marker3D.new()
        	spot.name = "Tent"
        	root.add_child(spot)
        	spot.owner = root
        	spot.position = Vector3(3, 4.5, -6)
        	EditorInterface.get_selection().clear()
        	EditorInterface.get_selection().add_node(spot)
        	await wait(5)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(5)
        	await press(card(), "UseSelected")
        	var at = then()["at"]
        	if at["x"] != "3" or at["y"] != "4.5" or at["z"] != "-6" or at["label"] != "Tent" or at["map"] == "" or not said(card()).contains("Tent in " + at["map"]):
        		fail("the point is %s: %s" % [at, said(card())])
        	# Its picture: one of the game's, or a file of the project; and the words under it.
        	if names(offers(card(), "MarkerIconList")) != ["MapIconWell_00", "Clear_00", "DotMask_00"]:
        		fail("the pictures are %s" % [offers(card(), "MarkerIconList")])
        	var icon = card().find_child("Picture", true, false)
        	await pick(card(), "MarkerIconList", "MapIconWell")
        	icon = card().find_child("Picture", true, false)
        	if then()["icon"] != "MapIconWell_00" or icon.texture == null or icon.texture.resource_path.get_file() != "MapIconWell_00.png":
        		fail("the picture is %s" % [then()])
        	await drop(box("MarkerIconList"), ["res://textures/icons/menus/DotMask_00.png"])
        	if then()["icon"] != "DotMask_00":
        		fail("one of the game's that is dragged is %s" % [then()])
        	await drop(box("MarkerIconList"), ["res://textures/icons/items/Item_MoonDisc.png"])
        	if then()["icon"] != "DotMask_00":
        		fail("an item's picture is taken: %s" % [then()])
        	await drop(box("MarkerIconList"), ["res://pictures/tent.png"])
        	icon = card().find_child("Picture", true, false)
        	if then()["icon"] != "res://pictures/tent.png" or icon.texture == null:
        		fail("a picture of the project is %s" % [then()])
        	await write(hinted(card(), "words under it"), "The camp")
        	if then()["caption"] != "The camp" or said(card()).contains("Note:"):
        		fail("the words are said: " + said(card()).replace("\n", " / "))
        	await write(box("MarkerIconList"), "MapIconNone_00")
        	if not said(card()).contains("the game has no picture called MapIconNone_00"):
        		fail("a picture the game has not is not said: " + said(card()))
        	await press(blocks, "Undo")
        	# Another place: what it needs is asked for, and the picture stays.
        	var where = card().find_child("MarkerAt", true, false)
        	var places = range(where.item_count).map(func(i): return where.get_item_text(i))
        	if places != ["at a point of a map", "at a trigger area", "at the nearest to Link of", "where Link is"]:
        		fail("a marker is put %s" % [places])
        	await choose(card(), "at a trigger area")
        	if card().find_child("UseSelected", true, false) != null or not said(card()).contains("Name the trigger area"):
        		fail("the area is not asked for: " + said(card()))
        	await pick(card(), "AreaList", "Gate")
        	if then()["which"] != "area" or then()["text"] != "Gate" or then()["icon"] != "res://pictures/tent.png":
        		fail("the area is %s" % [then()])
        	await write(box("AreaList"), "Nowhere")
        	if not said(card()).contains("no map has a trigger area called Nowhere, so it is not put"):
        		fail("an area no map has is not said: " + said(card()))
        	await choose(card(), "at the nearest to Link of")
        	if then()["text"] != "" or not said(card()).contains("Name the actor"):
        		fail("the area's name is kept for an actor: %s" % [then()])
        	await write(box("ActorList"), "Enemy_Octorok")
        	if then()["text"] != "Enemy_Octorok":
        		fail("the actor is %s" % [then()])
        	# Taken away, it has its name only; and all is there again when it is put.
        	await choose(card(), "take it away")
        	if then()["op"] != "remove" or card().find_child("MarkerAt", true, false) != null or card().find_child("MarkerIconList", true, false) != null:
        		fail("what is taken away is %s" % [then()])
        	await write(box("MarkerList"), "Gone")
        	if not said(card()).contains("no rule puts a marker called Gone"):
        		fail("a marker no rule puts is not said: " + said(card()))
        	await choose(card(), "put it")
        	if then()["which"] != "nearest" or then()["text"] != "Enemy_Octorok" or then()["icon"] != "res://pictures/tent.png" or then()["caption"] != "The camp":
        		fail("where it was is lost: %s" % [then()])
        	# A prompt at a button: its word, its button, and the rule that waits for it.
        	await choose(card(), "show a prompt at a button")
        	if then()["kind"] != "prompt" or then()["which"] != "Y" or not said(card()).contains("Write the word"):
        		fail("a new prompt is %s: %s" % [then(), said(card())])
        	await write(box("PromptList"), "Take it")
        	await choose(card(), "at A")
        	if then()["name"] != "Take it" or then()["which"] != "A" or then().get("text", "") != "" or said(card()).contains("Note:"):
        		fail("the prompt is %s: %s" % [then(), said(card())])
        	await choose(card(), "hide it")
        	if card().find_child("PromptAt", true, false) != null or then()["op"] != "hide" or not said(card()).contains("no rule shows a prompt with the word Take it"):
        		fail("a prompt that is hidden is %s: %s" % [then(), said(card())])
        	await pick(card(), "PromptList", "Read")
        	if then()["name"] != "Read" or then()["which"] != "A" or said(card()).contains("Note:"):
        		fail("the prompt to hide is %s: %s" % [then(), said(card())])
        	await choose(card(), "the button of a prompt is pressed")
        	await write(card().find_children("PromptList", "PanelContainer", true, false)[0].get_parent(), "Reed")
        	if first()["when"] != {"kind": "prompt-pressed", "arg": "Reed"} or not said(card()).contains("no rule shows a prompt with the word Reed"):
        		fail("the rule waits for %s: %s" % [first()["when"], said(card())])
        	# The boxes of a card read from the file are written back as they were.
        	for n in range(2, 7):
        		for one in card(n).find_children("*", "LineEdit", true, false):
        			if one.is_visible_in_tree() and one.editable:
        				one.text_submitted.emit(one.text)
        				await wait(1)
        	# (what the dock does at a rename)
        	DirAccess.rename_absolute(ProjectSettings.globalize_path("res://pictures/tent.png"), ProjectSettings.globalize_path("res://pictures/camp.png"))
        	EditorInterface.get_file_system_dock().files_moved.emit("res://pictures/tent.png", "res://pictures/camp.png")
        	await wait(150)
        	if card(2).find_children("MarkerIconList", "PanelContainer", true, false)[0].get_parent().text != "res://pictures/camp.png":
        		fail("the cards do not follow the new name of a picture: " + card(2).find_children("MarkerIconList", "PanelContainer", true, false)[0].get_parent().text)
        	finish()

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
