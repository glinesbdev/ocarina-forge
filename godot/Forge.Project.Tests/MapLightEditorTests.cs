using System.Collections.Concurrent;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The game's light in a map scene that is open in the editor, and what the Inspector has of it.</summary>
[Collection("Headless editor")]
[Trait("Area", "Visuals")]
public sealed class MapLightEditorTests : IDisposable
{
    const string Static = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml";

    readonly TempFolder _root = new("forge-map-light");

    public void Dispose() => _root.Dispose();

    string Project()
    {
        string dump = SyntheticLight.Write(SyntheticDump.Write(Path.Combine(_root.Path, "dump"))), project = Path.Combine(_root.Path, "project");
        var log = new ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Static], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(project);
        return project;
    }

    static void Add(string project, string check)
    {
        GodotRun.AddPlugin(project, "light_check", Common + check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string text = File.ReadAllText(shell);
        if (!text.Contains("light_check")) File.WriteAllText(shell, text.Replace(forge, forge + ", \"res://addons/light_check/plugin.cfg\""));
    }

    [GodotFact]
    public async Task AMapIsSeenInTheGamesLightAndStaysAsItIs()
    {
        string project = Project();
        Add(project, View);
        await GodotRun.Checks(project, "LIGHT");
    }

    [GodotFact]
    public async Task TheLampsOfAMapAreGodotsOwnLights()
    {
        string project = Project();
        Add(project, Lamps);
        await GodotRun.Checks(project, "LIGHT");
        // Opened and saved, with the game's lamps in it, a map has nothing for the mod.
        File.Move(Path.Combine(project, "maps/child/HyruleField.tscn"), Path.Combine(_root.Path, "changed.tscn"));
        File.Move(Path.Combine(project, "untouched.tscn"), Path.Combine(project, "maps/child/HyruleField.tscn"));
        Assert.Empty(await Export(project, "untouched"));

        File.Move(Path.Combine(_root.Path, "changed.tscn"), Path.Combine(project, "maps/child/HyruleField.tscn"), true);
        var files = await Export(project, "changed");
        string mod = Directory.GetDirectories(Path.Combine(_root.Path, "changed", "mods")).Single();
        string patch = File.ReadAllText(Path.Combine(mod, $"{LightDocs.Folder}/{Path.GetFileNameWithoutExtension(LampFiles.FileOf(SyntheticLight.Map))}.bgyml.json"));
        Assert.Contains("PlacementSetting/DoorA/Position/X", patch);
        Assert.DoesNotContain("PlacementSetting/DoorA/Latitude", patch);
        Assert.Contains("PlacementSetting/DoorA/SpotLightSetting", patch);
        Assert.Single(files, file => file.Contains("LocationalLightSpotSetting"));
        Assert.Contains("\"remove\"", patch);
        Assert.Contains("PlacementSetting/Lost", patch);
        Assert.Contains("\"Fire2\"", patch);
        Assert.Contains("\"OmniLight3D\"", patch);
        var own = files.Where(file => file.Contains("LocationalLightPointSetting")).ToList();
        // One for the copy that was made green, one for the light of Godot's own.
        Assert.Equal(2, own.Count);
        Assert.Contains(own, file => file.Contains("Fire2_"));
        Assert.Contains(own, file => file.Contains("OmniLight3D_"));
    }

    [GodotFact]
    public async Task AMapLooksLikeAnotherPlace()
    {
        string project = Project();
        Add(project, Look);
        await GodotRun.Checks(project, "LIGHT");
        await Export(project, "looks");
        string patch = File.ReadAllText(Directory.GetFiles(Path.Combine(_root.Path, "looks", "mods"), Path.GetFileName(MapLightFiles.FileOf(SyntheticLight.Map)) + ".json", SearchOption.AllDirectories).Single());
        Assert.Contains(SyntheticLight.World("Town"), patch);
    }

    [GodotFact]
    public async Task ALightOfOnesOwnIsMadeAndChangedInTheInspector()
    {
        string project = Project();
        Add(project, Own);
        await GodotRun.Checks(project, "LIGHT");
        var light = OwnLights.Read(project, "Dawn");
        Assert.Equal((SyntheticLight.Map, 1), (light.From, light.Count));
        Assert.Equal(1, ((LightColour)light.Times["clear/Noon"]["BgDifColor"]).G, 3);
        var files = await Export(project, "own");
        Assert.Single(files, file => file.Contains("ResEnvPalette/Dawn_Noon_"));
        Assert.Single(files, file => file.Contains("WorldParam/Dawn_"));
    }

    [GodotFact]
    public async Task TheEffectsOfAMapAreMarkersOneCanMove()
    {
        string project = Project(), romfs = Path.Combine(_root.Path, "dump", "romfs"), bank = Path.Combine(romfs, "Banc/HyruleField/HyruleField_Child_Dynamic.bcett.byml");
        var map = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(bank))!;
        Dictionary<string, object?> Effect(string actor, ulong hash, float x) => new() { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 2f, 3f } };
        var shown = Effect("EftLoc_HyruleField_Fire_00", 0x4000000000000a02, 20);
        shown["Presence"] = new Dictionary<string, object?> { ["FlagName"] = "Burning", ["IsCheckLazy"] = false, ["IsNegation"] = false };
        ((List<object?>)map["Actors"]!).AddRange([Effect("EftLoc_HyruleField_Fog_00", 0x4000000000000a01, 10), shown, Effect("EftLoc_HyruleField_Smoke_00", 0x4000000000000a03, 30)]);
        File.WriteAllBytes(bank, BymlWriter.Dump(map));
        Directory.CreateDirectory(Path.Combine(romfs, "Pack/Actor"));
        foreach (string actor in new[] { "EftLoc_HyruleField_Fog_00", "EftLoc_HyruleField_Fire_00", "EftLoc_HyruleField_Smoke_00", "EftLoc_IceCavern_Aurora" })
            File.WriteAllBytes(Path.Combine(romfs, "Pack/Actor", actor + ".pack.zs"), []);
        Add(project, Effects);
        await GodotRun.Checks(project, "LIGHT");
        File.Move(Path.Combine(project, "maps/child/HyruleField.tscn"), Path.Combine(_root.Path, "changed.tscn"));
        File.Move(Path.Combine(project, "untouched.tscn"), Path.Combine(project, "maps/child/HyruleField.tscn"));
        Assert.Empty(await Export(project, "untouched"));

        File.Move(Path.Combine(_root.Path, "changed.tscn"), Path.Combine(project, "maps/child/HyruleField.tscn"), true);
        await Export(project, "changed", "--remove-actors");
        var changes = Directory.GetFiles(Path.Combine(_root.Path, "changed", "mods"), "HyruleField_Child_Dynamic*.json", SearchOption.AllDirectories)
            .SelectMany(file => System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!["placements"]!.AsArray()).Select(change => change!.AsObject()).ToList();
        Assert.Equal(["0x4000000000000a01"], changes.Where(change => change["op"]!.GetValue<string>() == "set").Select(change => change["hash"]!.GetValue<string>()).Distinct());
        Assert.Equal(["0x4000000000000a03"], changes.Where(change => change["op"]!.GetValue<string>() == "remove").Select(change => change["hash"]!.GetValue<string>()));
        var added = changes.Where(change => change["op"]!.GetValue<string>() == "add").Select(change => change["value"]!).ToDictionary(value => value["Gyaml"]!.GetValue<string>());
        Assert.Equal(["EftLoc_HyruleField_Fire_00", "EftLoc_IceCavern_Aurora"], added.Keys.Order());
        // A copy is there when the one it was copied from is.
        Assert.Equal("Burning", added["EftLoc_HyruleField_Fire_00"]["Presence"]!["FlagName"]!.GetValue<string>());
        Assert.Null(added["EftLoc_IceCavern_Aurora"]["Presence"]);
    }

    async Task<List<string>> Export(string project, string folder, params string[] more)
    {
        string mods = Path.Combine(_root.Path, folder, "mods");
        Directory.CreateDirectory(mods);
        await GodotRun.Passes(project, ["--", "--export-longshot", mods, "--mod-id", "local/lamps", .. more]);
        return [.. Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(mods, file).Replace('\\', '/'))];
    }

    // ---- Godot's side

    const string Common = """
        @tool
        extends EditorPlugin

        const MAP = "res://maps/child/HyruleField.tscn"

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("LIGHT FAIL ", what)

        func same(found, wanted, what):
        	var equal = is_equal_approx(found, wanted) if found is float and wanted is float else typeof(found) == typeof(wanted) and found == wanted
        	expect(equal, "%s is %s and not %s" % [what, found, wanted])

        func wait(frames = 8):
        	for i in frames:
        		await get_tree().process_frame

        func ready():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	EditorInterface.open_scene_from_path(MAP)
        	await wait(10)
        	return EditorInterface.get_edited_scene_root()

        func show(node):
        	EditorInterface.get_selection().clear()
        	await wait(2)
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await wait()

        func panel(name):
        	for found in EditorInterface.get_inspector().find_children(name, "", true, false):
        		if not found.is_queued_for_deletion():
        			return found
        	return null

        func says(part, words):
        	for label in part.find_children("*", "Label", true, false):
        		if words in label.text and label.is_visible_in_tree():
        			return true
        	return false

        # The rows of the Inspector whose properties begin so.
        func shown(starts):
        	var found = []
        	for row in EditorInterface.get_inspector().find_children("*", "EditorProperty", true, false):
        		for start in starts.split(" "):
        			if not row.is_queued_for_deletion() and str(row.get_edited_property()).begins_with(start) and row.get_edited_object() is Light3D:
        				found.append(str(row.get_edited_property()))
        	return found

        # Its sections that show no row.
        func sections():
        	return EditorInterface.get_inspector().find_children("*", "EditorInspectorSection", true, false).filter(func(s):
        		return s.visible and not s.is_queued_for_deletion() and s.find_children("*", "EditorProperty", true, false).is_empty()).map(func(s): return str(s))

        func undo(node, redo = false):
        	var manager = EditorInterface.get_editor_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(node))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	await wait()

        # Which lines of a scene's file are others. (The first has the file's id, which Godot may give anew.)
        func unchanged(before, after):
        	var was = before.split("\n")
        	var now = after.split("\n")
        	for i in range(1, max(was.size(), now.size())):
        		var a = was[i] if i < was.size() else ""
        		var b = now[i] if i < now.size() else ""
        		if a != b:
        			expect(false, "line %d of the scene is %s and was %s" % [i + 1, b, a])

        func save():
        	EditorInterface.save_scene()
        	await wait(20)
        	return FileAccess.get_file_as_string(MAP)


        """;

    const string View = """
        func run():
        	var root = await ready()
        	var first = await save()
        	var view = root.get_world_3d()
        	var own = root.get_node("WorldEnvironment").environment
        	expect(view.environment != own, "the map is not shown in the game's light")
        	var sun = root.get_node_or_null("ForgeGameSun")
        	expect(sun != null and sun.owner == null and not sun in root.get_children(), "the game's sun is not there, or is one of the scene's")
        	await show(root)
        	var light = panel("MapLight")
        	expect(light != null, "the Inspector has no light")
        	expect(light.find_child("Game", true, false).button_pressed, "the switch is off")
        	expect(says(light, "Close to the game's light"), "nothing says that it is not the same")
        	expect(not light.find_child("Cloudy", true, false).is_visible_in_tree(), "a place with one sky has a cloudy one")
        	var hour = light.find_child("Hour", true, false)
        	expect(hour.is_visible_in_tree(), "there is no hour")
        	hour.value = 12
        	await wait()
        	expect(says(light, "12:00  Day"), "the time of day is not said")
        	var noon = [sun.light_energy, sun.light_color, view.environment.fog_density]
        	expect(noon[2] > 0 and view.environment.fog_enabled, "there is no mist")
        	hour.value = 23
        	await wait()
        	expect(says(light, "23:00  Night"), "the night is not said")
        	expect(sun.light_energy > noon[0] * 1.9 and sun.light_color != noon[1] and view.environment.fog_density < noon[2], "the hour changes nothing: %s" % [noon])
        	light.find_child("Mist", true, false).button_pressed = false
        	await wait()
        	expect(not view.environment.fog_enabled, "the mist stays")

        	# The editor's own light, by one click, and back.
        	light.find_child("Game", true, false).button_pressed = false
        	await wait()
        	expect(view.environment == own and root.get_node_or_null("ForgeGameSun") == null, "the plain light is not back")
        	expect(not hour.is_visible_in_tree() and says(light, "plain light"), "the panel does not say so")
        	light.find_child("Game", true, false).button_pressed = true
        	await wait()
        	expect(view.environment != own and root.has_node("ForgeGameSun"), "the game's light is not back")

        	# It is how one looks at the map, so the map is not changed.
        	expect(not MAP in EditorInterface.get_unsaved_scenes(), "looking at it changed the scene")
        	unchanged(first, await save())

        	# Another scene and back.
        	EditorInterface.open_scene_from_path("res://maps/child/HyruleField/Actors.scn")
        	await wait(10)
        	EditorInterface.open_scene_from_path(MAP)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	expect(root.get_world_3d().environment != root.get_node("WorldEnvironment").environment and root.has_node("ForgeGameSun"), "the light is gone after another scene")
        	print("LIGHT done")
        	get_tree().quit()
        """;

    const string Own = """
        func choose(rows, name, words):
        	for part in rows.find_children(name, "EditorProperty", true, false):
        		var options = part.find_children("*", "OptionButton", true, false)[0]
        		for i in options.item_count:
        			if options.get_item_text(i) == words:
        				options.select(i)
        				options.item_selected.emit(i)
        				await wait()
        				return
        	expect(false, "there is no %s to choose at %s" % [words, name])

        func set_value(name, value):
        	var part = panel("Rows").find_children(name, "EditorProperty", true, false)[0]
        	part.emit_changed(part.get_edited_property(), value)
        	await wait()

        func run():
        	var root = await ready()
        	await show(root)
        	var rows = panel("MapLook")
        	for button in rows.find_children("*", "Button", true, false):
        		if button.text == "Change this light":
        			button.pressed.emit()
        			break
        	await wait(60)
        	same(root.get_meta("ocarina_light", ""), "lights/HyruleFieldChild", "the map's light")
        	expect(FileAccess.file_exists("res://lights/HyruleFieldChild.json"), "there is no file of it")
        	rows = panel("Rows")
        	expect(rows != null, "its file is not open in the Inspector")
        	expect(not says(rows, "does not have this light"), "it says that the open map has another light")
        	await choose(rows, "time", "Night")
        	await choose(panel("Rows"), "time", "Day")
        	var sun = root.get_node("ForgeGameSun")
        	var colour = sun.light_color
        	await set_value("BgDifColor", Color(0, 1, 0))
        	same(sun.light_color, Color(0, 1, 0), "the sun in the map")
        	expect(FileAccess.get_file_as_string("res://lights/HyruleFieldChild.json").contains("clear/Noon"), "the change is not in the file")
        	var options = panel("Rows").find_children("time", "EditorProperty", true, false)[0].find_children("*", "OptionButton", true, false)[0]
        	same(options.get_item_text(options.selected), "Day *", "the time with a change")
        	var watch = get_tree().get_first_node_in_group("forge_mod_file_watch")
        	await undo(watch)
        	await wait(60)
        	expect(sun.light_color.is_equal_approx(colour), "the map does not follow an undo")
        	await undo(watch, true)
        	await wait(60)
        	same(sun.light_color, Color(0, 1, 0), "the sun after a redo")
        	await set_value("BgDifIntensity", 0.0)
        	expect(says(panel("Rows"), "The strength is 0"), "it does not say that a colour with no strength is not seen")
        	await set_value("BgDifIntensity", null)
        	expect(not says(panel("Rows"), "The strength is 0"), "the strength is not as before")

        	# Another name, in FileSystem: the map follows.
        	DirAccess.rename_absolute("res://lights/HyruleFieldChild.json", "res://lights/Dawn.json")
        	EditorInterface.get_file_system_dock().files_moved.emit("res://lights/HyruleFieldChild.json", "res://lights/Dawn.json")
        	await wait(20)
        	same(root.get_meta("ocarina_light", ""), "lights/Dawn", "the map's light after a new name")
        	same(root.get_node("ForgeGameSun").light_color, Color(0, 1, 0), "the sun after a new name")
        	await show(root)
        	await save()
        	print("LIGHT done")
        	get_tree().quit()
        """;

    const string Look = """
        func choose(rows, words):
        	var options = rows.find_children("*", "OptionButton", true, false)[0]
        	for i in options.item_count:
        		if options.get_item_text(i) == words:
        			options.select(i)
        			options.item_selected.emit(i)
        			await wait()
        			return
        	expect(false, "there is no %s to choose" % words)

        func run():
        	var root = await ready()
        	await show(root)
        	panel("MapLight").find_child("Hour", true, false).value = 12
        	await wait()
        	var sun = root.get_node("ForgeGameSun")
        	var colour = sun.light_color
        	var rows = panel("MapLook")
        	expect(rows != null, "the Inspector has no row for the light")
        	var options = rows.find_children("*", "OptionButton", true, false)[0]
        	same(options.get_item_text(options.selected), "As the game has it", "what is chosen")
        	await choose(rows, "Town_Child")
        	same(root.get_meta("ocarina_light", ""), "Town_Child", "the choice")
        	expect(sun.light_color != colour, "the other place's light is not shown")
        	rows = panel("MapLook")
        	expect(says(rows, "Only the light is the other place's"), "nothing says what the choice is of")
        	expect(panel("MapLight").find_child("Cloudy", true, false).is_visible_in_tree(), "the other place's cloudy sky is not offered")
        	await undo(root)
        	expect(not root.has_meta("ocarina_light"), "the choice stays after an undo")
        	same(sun.light_color, colour, "the light after an undo")
        	await undo(root, true)
        	expect(sun.light_color != colour, "the light does not follow a redo")
        	await choose(panel("MapLook"), "As the game has it")
        	expect(not root.has_meta("ocarina_light"), "the choice stays")
        	await choose(panel("MapLook"), "Town_Child")
        	await save()
        	print("LIGHT done")
        	get_tree().quit()
        """;

    const string Effects = """
        func run():
        	var root = await ready()
        	var group = root.get_node_or_null("Effects")
        	expect(group != null and group.owner == root, "the map has no effects")
        	same(group.get_children().map(func(n): return str(n.name)), ["Fire", "Fog", "Smoke"], "the effects")
        	expect(not MAP in EditorInterface.get_unsaved_scenes(), "the effects marked the scene as changed")
        	same(group.get_node("Fog").position, Vector3(10, 2, 3), "the place of the fog")
        	await save()
        	DirAccess.copy_absolute(MAP, "res://untouched.tscn")
        	await show(group.get_node("Fog"))
        	expect(says(panel("Effect"), "The game has it in this map"), "the Inspector does not say what it is")

        	group.get_node("Fog").position.y = 9
        	group.get_node("Smoke").free()
        	var copy = group.get_node("Fire").duplicate()
        	group.add_child(copy, true)
        	copy.owner = root
        	copy.position.x = 50

        	# One of another place's, out of the Game Library.
        	var library = EditorInterface.get_base_control().find_child("GameLibrary", true, false)
        	var sections = library.find_child("Sections", true, false)
        	sections.current_tab = 4
        	await wait()
        	library.find_child("Search", true, false).text = "ice aurora"
        	library.find_child("Search", true, false).text_changed.emit("ice aurora")
        	var list = sections.get_tab_control(4).find_child("Results", true, false)
        	same(list.item_count, 1, "the effects found")
        	expect("shows nothing" in list.get_item_text(0), "it is not said that it shows nothing")
        	list.select(0)
        	list.item_selected.emit(0)
        	sections.get_tab_control(4).find_child("Place", true, false).pressed.emit()
        	await wait()
        	same(group.get_children().map(func(n): return str(n.name)), ["Fire", "Fog", "Fire2", "Aurora"], "the effects with new ones")
        	await undo(group)
        	same(group.get_child_count(), 3, "the effects after an undo")
        	await undo(group, true)
        	await show(group.get_node("Aurora"))
        	expect(says(panel("Effect"), "shows nothing in another"), "the Inspector does not say that it shows nothing")
        	await save()

        	# Those that were taken out stay out.
        	EditorInterface.reload_scene_from_path(MAP)
        	await wait(20)
        	same(EditorInterface.get_edited_scene_root().get_node("Effects").get_child_count(), 4, "the effects after a reload")
        	print("LIGHT done")
        	get_tree().quit()
        """;

    const string Lamps = """
        func run():
        	var root = await ready()
        	var group = root.get_node_or_null("Lamps")
        	expect(group != null and group.owner == root, "the map has no lamps")
        	same(group.get_children().map(func(n): return str(n.name)), ["DoorA", "Fire", "Lost"], "the lamps")
        	expect(not MAP in EditorInterface.get_unsaved_scenes(), "the lamps marked the scene as changed")
        	var door = group.get_node("DoorA")
        	var fire = group.get_node("Fire")
        	expect(door is SpotLight3D and fire is OmniLight3D and fire.position == Vector3(4, 5, 6), "the lamps are not what the game has")
        	expect((-door.basis.z).is_equal_approx(Vector3(1, 0, 0)), "the spot shines toward %s" % [-door.basis.z])
        	expect(fire.light_color.r > fire.light_color.b and fire.light_energy > 1, "the flame is %s, %s" % [fire.light_color, fire.light_energy])
        	await save()
        	DirAccess.copy_absolute(MAP, "res://untouched.tscn")

        	# Another light of the game's, and back.
        	await show(fire)
        	var rows = panel("Lamp")
        	expect(rows != null, "the Inspector has nothing of the lamp")
        	expect(says(rows, "It flickers in the game"), "the flicker is not said")
        	expect(not says(rows, "a light of its own for this lamp"), "it says that the lamp is changed")
        	expect(says(rows, "more range makes a stronger light"), "it does not say what the range does")
        	expect(says(rows, "is baked into the map around it"), "it does not speak of the baked light")
        	expect(not says(rows, "Its Attenuation is") and rows.find_child("fade", true, false) == null, "it warns of an attenuation as the game's")
        	# Of Godot's own rows, those that the game has something for.
        	same(shown("light_ shadow_ omni_ distance_fade_ editor_only"), ["omni_range", "light_color", "light_energy"], "the rows of the flame")
        	same(sections(), [], "the sections without a row")
        	var options = rows.find_children("*", "OptionButton", true, false)[0]
        	var energy = fire.light_energy
        	var at = -1
        	for i in options.item_count:
        		if options.get_item_text(i).begins_with("White"):
        			at = i
        	expect(at >= 0, "there is no white light")
        	options.select(at)
        	options.item_selected.emit(at)
        	await wait()
        	same(fire.get_meta("ocarina_lamp_light"), "White", "the light")
        	expect(fire.light_energy != energy, "the energy did not follow")
        	await undo(fire)
        	same(fire.get_meta("ocarina_lamp_light"), "Flame", "the light after an undo")
        	same(fire.light_energy, energy, "the energy after an undo")

        	# A copy, in another colour.
        	var copy = fire.duplicate()
        	group.add_child(copy, true)
        	copy.owner = root
        	copy.position.x = 20
        	copy.light_color = Color(0, 1, 0)
        	await show(copy)
        	rows = panel("Lamp")
        	expect(says(rows, "a light of its own for this lamp"), "it does not say that the light is the mod's own")
        	expect(not says(rows, "is baked into the map around it"), "a copy is taken for the game's lamp")

        	# One that fades in another way than the game's.
        	copy.omni_attenuation = 0.12
        	await show(copy)
        	rows = panel("Lamp")
        	expect(says(rows, "Its Attenuation is 0.12."), "it does not say that the attenuation is not the game's")
        	var had = [copy.omni_range, copy.light_energy]
        	rows.find_child("fade", true, false).get_node("Button").pressed.emit()
        	await wait()
        	same(copy.omni_attenuation, 2.0, "the attenuation")
        	same([copy.omni_range, copy.light_energy], had, "what was right before")
        	expect(not says(panel("Lamp"), "Its Attenuation is"), "it still warns of the attenuation")
        	await undo(copy)
        	expect(copy.omni_attenuation < 1, "the attenuation was not undone")
        	await undo(copy, true)

        	# One whose range was made larger, which is a stronger light, and then one with more energy, which goes further.
        	copy.omni_range *= 2
        	await show(copy)
        	rows = panel("Lamp")
        	expect(says(rows, "a stronger light in the game") and not says(rows, "Its light ends"), "it does not say that it is a stronger light")
        	rows.find_child("fade", true, false).get_node("Button").pressed.emit()
        	await wait()
        	same(copy.light_energy, had[1] * 4, "the energy that goes with the range")
        	same(copy.omni_range, had[0] * 2, "the range it was given")
        	expect(panel("Lamp").find_child("fade", true, false) == null, "it is still not as in the game")
        	copy.omni_range = 1.5
        	await show(copy)
        	expect(says(panel("Lamp"), "Its light ends 1.5 m away here"), "it does not say that the light ends early")
        	panel("Lamp").find_child("fade", true, false).get_node("Button").pressed.emit()
        	await wait()
        	same(copy.omni_range, had[0] * 2, "the range that goes with the energy")
        	await undo(copy)
        	same(copy.omni_range, 1.5, "the range after an undo")
        	copy.omni_range = had[0]
        	copy.light_energy = had[1]
        	await show(door)
        	same(shown("light_ shadow_ spot_ distance_fade_ editor_only"), ["spot_range", "spot_angle", "light_color", "light_energy"], "the rows of the spot")

        	# A lamp of the game's fades in as it does there, until it is set otherwise.
        	rows = panel("Lamp")
        	expect(says(rows, "Nearer than 2 m it gives less light"), "it does not say that the spot fades in")
        	expect(not says(rows, "a light of its own for this lamp"), "it says that the spot is changed")
        	var near = rows.find_children("*", "EditorSpinSlider", true, false)
        	same(near.size(), 1, "the numbers of the spot that can be set")
        	same(near[0].value, 2.0, "the distance the spot fades in over")
        	near[0].value = 0
        	await wait()
        	same(door.get_meta("ocarina_lamp_near"), 0.0, "the distance that was set")
        	rows = panel("Lamp")
        	expect(not says(rows, "it gives less light"), "it still says that the spot fades in")
        	expect(says(rows, "a light of its own for this lamp"), "it does not say that the light is the mod's own")
        	await undo(door)
        	expect(not door.has_meta("ocarina_lamp_near"), "the distance was not undone")
        	expect(says(panel("Lamp"), "Nearer than 2 m it gives less light"), "the Inspector did not follow the undo")
        	await undo(door, true)

        	# One with another of the game's lights is bright up to the lamp.
        	var spot = door.duplicate()
        	group.add_child(spot, true)
        	spot.owner = root
        	spot.remove_meta("ocarina_lamp_near")
        	await show(spot)
        	expect(says(panel("Lamp"), "Nearer than 2 m"), "a copy is another light than the game's")
        	options = panel("Lamp").find_children("*", "OptionButton", true, false)[0]
        	for i in options.item_count:
        		if not options.is_item_separator(i) and i != options.selected:
        			options.select(i)
        			options.item_selected.emit(i)
        			break
        	await wait()
        	same(spot.get_meta("ocarina_lamp_light"), "DoorWarm", "the light of the copy")
        	expect(not says(panel("Lamp"), "it gives less light"), "a light that was chosen fades in")
        	expect(says(panel("Lamp"), "a light of its own for this lamp"), "it does not say that the copy has a light of the mod's own")
        	spot.free()
        	door.position.x = 11
        	group.get_node("Lost").free()
        	var light = OmniLight3D.new()
        	root.add_child(light, true)
        	light.owner = root
        	light.position = Vector3(1, 1, 1)
        	await show(light)
        	rows = panel("Lamp")
        	expect(rows != null and says(rows, "a light of its own for this lamp"), "a light of Godot's own is no lamp")
        	expect(says(rows, "its range does not"), "it does not say that only the energy counts")

        	# A new one, and it is a step to undo.
        	var button = EditorInterface.get_base_control().find_child("Add Lamp", true, false)
        	expect(button != null, "there is no button for a lamp")
        	button.pressed.emit()
        	await wait()
        	same(group.get_child_count(), 4, "the lamps with the new one")
        	await undo(group)
        	same(group.get_child_count(), 3, "the lamps after an undo")
        	await save()

        	# Lamps that were taken out stay out.
        	EditorInterface.reload_scene_from_path(MAP)
        	await wait(20)
        	root = EditorInterface.get_edited_scene_root()
        	same(root.get_node("Lamps").get_children().map(func(n): return str(n.name)), ["DoorA", "Fire", "Fire2"], "the lamps after a reload")
        	print("LIGHT done")
        	get_tree().quit()
        """;
}
