using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The mod's own screens in the editor: made in FileSystem, set up in the Inspector and kept as they are saved. Then the same scene is
/// laid out by Godot and by Longshot, and exported.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "UI")]
public sealed class OwnScreenEditorTests : IDisposable
{
    readonly TempFolder _folder = new("forge-own-screen-editor");
    string Project => Path.Combine(_folder.Path, "project");

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task AScreenIsMadeLaidOutAndExported()
    {
        string dump = SyntheticDump.Write(Path.Combine(_folder.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        SyntheticIcons.Write(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        Assert.Equal(5, GameIcons.Files(Project).Count());
        ModOverlay.Create(Project);
        OwnActors.Set(Project, "SnowFang", OwnActors.From, SyntheticActors.Wolf);
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/screen_check/plugin.cfg\""));
        GodotRun.AddPlugin(Project, "screen_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + Check).Replace("__PROJECT__", Project.Replace('\\', '/')));
        await GodotRun.Checks(Project, "FILES");

        // What was saved is kept, by its scene.
        var screens = OwnScreens.Read(Project).ToDictionary(screen => screen.Name);
        Assert.Equal(["Ask", "Layout", "Notes", "Purse", "Tag"], screens.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((OwnScreens.Label, ":SnowFang", 2.5, true), (screens["Tag"].Kind, screens["Tag"].Over, screens["Tag"].Above, screens["Tag"].ByRule));
        Assert.Equal(["Yes", "No"], OwnScreens.ButtonsOf(screens["Ask"]));
        var window = screens["Ask"].Root;
        Assert.Equal((0.2, "ease-in"), (Math.Round(window.Exit!.Duration, 3), window.Exit.Easing));
        Assert.Equal([0f, 1f], window.Enter!.Opacity!);
        Assert.Equal([24f, 0f], OwnScreens.All(window).First(node => node.Name == "Middle").Enter!.Y!);
        Assert.Equal("hearts", OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Hearts").Bar!.Shows);
        Assert.Equal(("Snow_Seen", "state:menu"), (OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Clock").While, OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Clock").Unless));
        Assert.Equal([GameDoing.Play, GameDoing.Menu, GameDoing.Loading], screens["Purse"].There!);
        Assert.All(["Ask", "Notes", "Layout", "Tag"], name => Assert.Null(screens[name].There));

        // As one that was changed outside the editor: the export looks again, and sees the same.
        string kept = File.ReadAllText(OwnScreens.Path(Project));
        File.Delete(OwnScreens.Path(Project));
        string mods = Path.Combine(_folder.Path, "mods");
        string said = await GodotRun.Passes(Project, "--", "--export-longshot", mods, "--mod-id", "local/screens");
        Assert.Equal(kept, File.ReadAllText(OwnScreens.Path(Project)));
        string mod = Path.Combine(mods, "screens"), script = File.ReadAllText(Path.Combine(mod, "src", OwnScreens.Generated));
        foreach (string part in new[] { "own(\"SnowFang\")", "seen.clock", "<World " }) Assert.Contains(part, script);
        // (the game's icons are named and not in the mod)
        string picture = Assert.Single(Directory.GetFiles(Path.Combine(mod, OwnScreens.Pictures)));
        Assert.Contains($"<Icon item={{\"{SyntheticIcons.Item}\"}}", script);
        Assert.Contains($"<Icon mapIcon={{\"{SyntheticIcons.Dot}\"}}", script);
        Assert.DoesNotContain(Directory.EnumerateFiles(mod, "*.png", SearchOption.AllDirectories), GameIcons.Is);
        Assert.Contains($"src={{\"{OwnScreens.Pictures}/{Path.GetFileName(picture)}\"}}", script);
        var (_, width, height) = PngImage.Decode(File.ReadAllBytes(picture));
        Assert.Equal((192, 96), (width, height)); // (shown at 64 x 32, and Longshot has little room for a mod's pictures)
        Assert.Contains("(yours: Ask, Layout)", said);
        Assert.Contains("\"Odd\" is in the game without its rotation", said);
        Assert.Contains("its animation \"exit\", the track Odd:modulate: only a screen's topmost node moves as it goes", said);
        Assert.Contains("its animation \"wobble\": only \"enter\" and \"exit\" are played", said);
        Assert.Contains("\"Tick\" is not in the game, with all that is in it: Forge carries no CheckBox over", said);
        Assert.Contains("\"Taken\" is in the game without its picture: it was taken from your game", said);

        // Longshot has every button where Godot has it. (What a text needs is not the same in both, so the buttons are as large as the scene says.)
        if (Environment.GetEnvironmentVariable("LONGSHOT_BUILDER") is not { Length: > 0 }) return;
        var places = JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(Path.Combine(Project, "places.json")))!;
        Assert.True(places.Count > 25, $"{places.Count} places");
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), "import { screens } from \"./screens.generated.tsx\";\nimport { flagChanged } from \"longshot/game\";\nflagChanged.on(() => screens.show(\"Layout\"), { flag: \"Do\" });\n");
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(Project);
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const places = {{JsonSerializer.Serialize(places)}};
            export default {
              "every button is where Godot has it": { fake: true, run: async (game, assert) => {
                game.setFlag("Do", 0);
                game.enterMap("test-field");
                await game.frames(10);
                game.setFlag("Do", 1);
                await game.frames(90);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
                const nodes = game.ui.nodes("window").filter((node) => node.kind === "Pressable");
                const wrong = [];
                for (const [name, place] of Object.entries(places)) {
                  const node = nodes.find((one) => one.props.label === name);
                  if (!node) { wrong.push(`${name} is not there`); continue; }
                  const at = game.ui.layout(node), is = [at.x, at.y, at.width, at.height].map((side) => side / 1.5);
                  if (is.some((side, i) => Math.abs(side - place[i]) > 1)) wrong.push(`${name} ${is.map((side) => side.toFixed(1))} and not ${place}`);
                }
                assert.equal(wrong.join("\n"), "");
              } },
            };
            """, more: folder => CopyFolder(Path.Combine(mod, OwnScreens.Pictures), Path.Combine(folder, OwnScreens.Pictures)));
    }

    /// <summary>
    /// Every screen that looks like one of the game's: made with the dialog, kept with nothing left out, and shown by Longshot with
    /// nothing wrong. The dump has hardly a picture and no font, so this is as it is for a game that lacks them too.
    /// </summary>
    [GodotFact]
    public async Task EveryLookOfTheGamesIsMadeAndShown()
    {
        string dump = SyntheticDump.Write(Path.Combine(_folder.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        SyntheticIcons.Write(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(Project);
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/screen_check/plugin.cfg\""));
        GodotRun.AddPlugin(Project, "screen_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + Check[..Check.IndexOf("func run()", StringComparison.Ordinal)] + Looks)
            .Replace("__PROJECT__", Project.Replace('\\', '/')));
        await GodotRun.Checks(Project, "FILES", minutes: 10);

        var made = OwnScreens.Read(Project).Where(screen => screen.Name.StartsWith("Made", StringComparison.Ordinal)).ToList();
        Assert.Equal([(OwnScreens.Hud, 15), (OwnScreens.Label, 3), (OwnScreens.Page, 3), (OwnScreens.Window, 7)], made.GroupBy(screen => screen.Kind).Select(group => (group.Key, group.Count())).Order());
        Assert.Equal(["it is over no one yet. Choose an actor for it on the topmost node."], made.SelectMany(OwnScreens.Problems).Distinct());
        Assert.Single(made, screen => screen is { ByTaking: true, ByRule: true, Stays: 4 });
        Assert.Contains(made, screen => OwnScreens.All(screen.Root).Any(node => node.Prompt == "confirm"));
        // (the sample that stands for a value in Godot is not what the game shows)
        Assert.Contains(made, screen => OwnScreens.All(screen.Root).Any(node => node.Text?.Text == "{rupees}"));

        if (Environment.GetEnvironmentVariable("LONGSHOT_BUILDER") is not { Length: > 0 }) return;
        var names = made.Where(screen => screen.Kind is OwnScreens.Hud or OwnScreens.Window).Select(screen => screen.Name).ToList();
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), $$"""
            import { screens } from "./screens.generated.tsx";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            const names = {{JsonSerializer.Serialize(names)}};
            // (some are there from the start, and Longshot shows eight at once)
            for (const name of names) screens.hide(name);
            flagChanged.on((e) => {
              for (const name of names) screens.hide(name);
              if (e.value === 0) return;
              screens.show(names[e.value - 1]);
              log.info(`shown ${names[e.value - 1]} ${screens.isShown(names[e.value - 1])}`);
            }, { flag: "Do" });
            """);
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const names = {{JsonSerializer.Serialize(names)}};
            export default {
              "each of them is shown": { fake: true, run: async (game, assert) => {
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 500 });
                await game.frames(10);
                for (let i = 1; i <= names.length; i++) {
                  game.setFlag("Do", i);
                  await game.frames(20);
                  assert.equal(game.faults.length, 0, `${names[i - 1]}: ${JSON.stringify(game.faults)}`);
                  assert.ok(game.ui.nodes().length > 2, `${names[i - 1]} is not there`);
                }
                const said = game.logs.map((line) => line.text), shown = said.filter((text) => text.startsWith("shown") && text.endsWith("true"));
                assert.equal(shown.length, names.length, said.join("\n"));
              } },
            };
            """);
    }

    /// <summary>What a screen names gets another name, and so does the screen: in scenes that are open and in ones that are not.</summary>
    [GodotFact]
    public async Task AScreenFollowsWhatIsRenamed()
    {
        string dump = SyntheticDump.Write(Path.Combine(_folder.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(Project);
        OwnActors.Set(Project, "SnowFang", OwnActors.From, SyntheticActors.Wolf);
        File.WriteAllText(OwnActors.Disk(Project, "SnowFang", "SnowFang.tscn"), "[gd_scene format=3]\n\n[node name=\"SnowFang\" type=\"Node3D\"]\n");
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, SyntheticItems.Disc);
        foreach (string name in new[] { "Open", "Closed" })
        {
            ScreenBlocksPanelTests.Write(Project, name, OwnScreens.Hud, ScreenBlocksPanelTests.Shows(name, "hud", "{item:MoonDisc} of {item:MoonDiscs}", more: "metadata/_screen_while = \"item:MoonDisc\""));
            ScreenBlocksPanelTests.Write(Project, name + "Tag", OwnScreens.Label, ScreenBlocksPanelTests.Shows(name + "Tag", "label", "The pale one", over: "metadata/_screen_over = \":SnowFang\""));
            var tag = OwnScreens.Read(Project).Single(screen => screen.Name == name + "Tag");
            OwnScreens.Put(Project, tag.Scene, tag with { Over = ":SnowFang" });
        }
        ScreenBlocksPanelTests.Write(Project, "Ask", OwnScreens.Window, ScreenBlocksPanelTests.Window, "Yes", "No");
        Blocks.Save(Project, [Blocks.NewRow("screen-button", "Ask", null) with { Then = [new("screen", Name: "Closed", Op: "hide")] }]);
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/screen_check/plugin.cfg\""));
        GodotRun.AddPlugin(Project, "screen_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + Check[..Check.IndexOf("func run()", StringComparison.Ordinal)] + Renames)
            .Replace("__PROJECT__", Project.Replace('\\', '/')));
        await GodotRun.Checks(Project, "FILES");

        var screens = OwnScreens.Read(Project).ToDictionary(screen => screen.Name);
        Assert.Equal(["Closed", "ClosedTag", "Duel", "Open", "OpenTag"], screens.Keys.Order(StringComparer.Ordinal));
        foreach (string name in new[] { "Open", "Closed" })
        {
            var words = OwnScreens.All(screens[name].Root).Single(node => node.Class == "Label");
            Assert.Equal(("{item:SunDisc} of {item:MoonDiscs}", "item:SunDisc", ":DarkFang"), (words.Text!.Text, words.While, screens[name + "Tag"].Over));
        }
        var rule = Assert.Single(Blocks.Read(Project).Rows);
        Assert.Equal(("Duel", "Closed"), (rule.When.Arg, rule.Then[0].Name));
        Assert.Contains("\"Duel\"", File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated)));
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }

    const string Check = """
        func open_scene(path):
        	EditorInterface.open_scene_from_path(path)
        	await wait(20)
        	return EditorInterface.get_edited_scene_root()

        func select(node):
        	EditorInterface.get_selection().clear()
        	await wait(2)
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await bring_up("Inspector")
        	await wait(6)

        # With the keys, as the editor's own undo tells the Inspector.
        func undo():
        	var typed = get_viewport().gui_get_focus_owner()
        	if typed != null:
        		typed.release_focus()
        	for pressed in [true, false]:
        		var event = InputEventKey.new()
        		event.keycode = KEY_Z
        		event.ctrl_pressed = true
        		event.pressed = pressed
        		Input.parse_input_event(event)
        		await wait(2)
        	await wait(6)

        func settled():
        	await noticed()
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(30)

        # The dialog, answered.
        func make(called, kind, starts = ""):
        	await menu("res://mod/", "Create")
        	var found_it = false
        	for menu in walk(get_tree().root):
        		if menu is PopupMenu and not found_it:
        			for i in menu.item_count:
        				if menu.get_item_text(i) == "Screen..." and not found_it:
        					expect("Screen has no icon", menu.get_item_icon(i) != null)
        					menu.id_pressed.emit(menu.get_item_id(i))
        					found_it = true
        	await wait(10)
        	expect("Create New has no Screen", found_it)
        	for menu in open_menus():
        		menu.hide()
        	var ask = null
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "NewScreen" and node.visible:
        			ask = node
        	if ask == null:
        		fail("no dialog for %s" % called)
        		return
        	expect("a screen without a name can be made", ask.get_ok_button().disabled)
        	var name = ask.find_child("ScreenName", true, false)
        	for typed in ["9 lives", called]:
        		name.text = typed
        		name.text_changed.emit(typed)
        		expect("%s is wrong" % typed, ask.get_ok_button().disabled == (typed != called))
        	var kinds = ask.find_child("Kind", true, false)
        	kinds.select(kind)
        	kinds.item_selected.emit(kind)
        	var like = ask.find_child("StartsFrom", true, false)
        	expect("a new screen does not start as the simple one", like.selected == 0)
        	for i in like.item_count:
        		if starts != "" and like.get_item_text(i) == starts:
        			like.select(i)
        			like.item_selected.emit(i)
        	expect("there is no \"%s\"" % starts, starts == "" or like.selected > 0)
        	ask.get_ok_button().pressed.emit()
        	await settled()
        	asked("after making %s" % called)
        	var root = EditorInterface.get_edited_scene_root()
        	expect("the new screen is not open", root != null and root.scene_file_path == "res://ui/%s.tscn" % called)

        # What a dialog of the editor's own says, which would be in the way of the rest.
        func asked(when):
        	for node in walk(get_tree().root):
        		if node is AcceptDialog and node.visible and not node.name.begins_with("New"):
        			var words = node.find_children("*", "RichTextLabel", true, false).map(func(label): return label.get_parsed_text())
        			fail("%s, the editor asks: %s %s %s" % [when, node.title, node.dialog_text, words])
        			node.hide()

        func named(name):
        	return EditorInterface.get_edited_scene_root().find_child(name, true, false)

        func save():
        	EditorInterface.save_scene()
        	await wait(10)
        	asked("after saving")

        func add(parent, name, node, root):
        	node.name = name
        	parent.add_child(node)
        	node.owner = root
        	return node

        # A button whose place is compared.
        func button(parent, name, root, across = Control.SIZE_FILL, down = Control.SIZE_FILL, ratio = 1.0):
        	var made = add(parent, name, Button.new(), root)
        	made.text = name
        	# (wider than its words, which are not as wide in the game as in Godot)
        	made.custom_minimum_size = Vector2(130, 40)
        	made.size_flags_horizontal = across
        	made.size_flags_vertical = down
        	made.size_flags_stretch_ratio = ratio
        	return made

        func box(border, pad):
        	var made = StyleBoxFlat.new()
        	made.bg_color = Color("334455")
        	made.border_color = Color("ff8800")
        	made.set_border_width_all(border)
        	made.set_content_margin_all(pad)
        	return made

        func at(node, x, y, width, height):
        	node.position = Vector2(x, y)
        	node.size = Vector2(width, height)
        	return node

        func write_scene(root, path):
        	var packed = PackedScene.new()
        	expect("%s cannot be packed" % path, packed.pack(root) == OK)
        	expect("%s cannot be saved" % path, ResourceSaver.save(packed, path) == OK)
        	root.free()

        # Each kind of node, with buttons in it.
        func layout():
        	var part = PanelContainer.new()
        	part.name = "Part"
        	button(part, "In a part", part)
        	write_scene(part, "res://ui/Part.tscn")

        	var root = Control.new()
        	root.name = "Layout"
        	root.set_anchors_preset(Control.PRESET_FULL_RECT)
        	root.set_meta("_screen", "window")
        	const E = Control.SIZE_EXPAND
        	const F = Control.SIZE_FILL
        	const C = Control.SIZE_SHRINK_CENTER
        	const Z = Control.SIZE_SHRINK_END

        	var row = add(root, "Row", HBoxContainer.new(), root)
        	row.set_anchors_preset(Control.PRESET_TOP_WIDE)
        	row.offset_left = 20
        	row.offset_right = -20
        	row.offset_top = 10
        	row.offset_bottom = 80
        	button(row, "row", root)
        	button(row, "row wide", root, E | F)
        	button(row, "row twice", root, E | C, C, 2.0)
        	button(row, "row end", root, E | Z, Z)
        	button(row, "row top", root, F, Control.SIZE_SHRINK_BEGIN)

        	var column = at(add(root, "Column", VBoxContainer.new(), root), 20, 90, 200, 380)
        	column.alignment = BoxContainer.ALIGNMENT_CENTER
        	column.add_theme_constant_override("separation", 12)
        	button(column, "column", root)
        	button(column, "column middle", root, C)
        	button(column, "column end", root, Z)

        	var tall = at(add(root, "Tall", BoxContainer.new(), root), 20, 500, 200, 200)
        	tall.vertical = true
        	button(tall, "tall", root)
        	button(tall, "tall fills", root, F, E | F)

        	var grid = at(add(root, "Grid", GridContainer.new(), root), 240, 90, 430, 200)
        	grid.columns = 3
        	grid.add_theme_constant_override("h_separation", 7)
        	grid.add_theme_constant_override("v_separation", 9)
        	for i in 7:
        		button(grid, "grid %d" % i, root, (E | F) if i == 1 else F, C if i == 3 else F)

        	var flow = at(add(root, "Flow", HFlowContainer.new(), root), 240, 310, 300, 150)
        	for i in 5:
        		button(flow, "flow %d" % i, root)

        	var margin = at(add(root, "Margin", MarginContainer.new(), root), 560, 310, 200, 150)
        	for side in [["left", 10], ["top", 20], ["right", 30], ["bottom", 40]]:
        		margin.add_theme_constant_override("margin_" + side[0], side[1])
        	button(margin, "margin", root)

        	var panel = at(add(root, "Panel", PanelContainer.new(), root), 780, 310, 200, 150)
        	panel.add_theme_stylebox_override("panel", box(4, 12))
        	button(panel, "panel", root)
        	button(panel, "panel middle", root, C, C)

        	var center = at(add(root, "Center", CenterContainer.new(), root), 1000, 310, 200, 150)
        	button(center, "center", root)

        	var plain = at(add(root, "Plain", Panel.new(), root), 240, 480, 300, 200)
        	plain.add_theme_stylebox_override("panel", box(6, 0))
        	var corner = button(plain, "corner", root)
        	corner.set_anchors_preset(Control.PRESET_BOTTOM_RIGHT)
        	corner.offset_left = -150
        	corner.offset_top = -60
        	corner.offset_right = -10
        	corner.offset_bottom = -10
        	at(button(plain, "placed", root), 15, 25, 140, 50)
        	var part_way = button(plain, "part way", root)
        	part_way.anchor_left = 0.25
        	part_way.anchor_right = 0.75
        	part_way.offset_top = 90
        	part_way.offset_bottom = 130

        	var scroll = at(add(root, "Scroll", ScrollContainer.new(), root), 680, 90, 200, 200)
        	var list = add(scroll, "List", VBoxContainer.new(), root)
        	list.size_flags_horizontal = E | F
        	button(list, "scrolled", root)
        	button(list, "scrolled too", root)

        	var grows = add(root, "Grows", PanelContainer.new(), root)
        	grows.set_anchors_preset(Control.PRESET_CENTER)
        	grows.grow_horizontal = Control.GROW_DIRECTION_BOTH
        	grows.grow_vertical = Control.GROW_DIRECTION_BOTH
        	grows.offset_top = 200
        	grows.offset_bottom = 200
        	grows.offset_left = 0
        	grows.offset_right = 0
        	button(grows, "grows", root)

        	var made = load("res://ui/Part.tscn").instantiate()
        	add(root, "Made", made, root)
        	at(made, 900, 120, 150, 60)

        	# What is not carried over is said, and nothing else is moved by it.
        	var odd = at(add(root, "Odd", ColorRect.new(), root), 1100, 500, 50, 50)
        	odd.rotation = 0.2
        	at(add(root, "Tick", CheckBox.new(), root), 1100, 600, 100, 30)
        	var shown = add(root, "Shown", TextureRect.new(), root)
        	shown.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
        	shown.texture = load("res://shown.png")
        	at(shown, 900, 200, 64, 32)
        	var taken = at(add(root, "Taken", TextureRect.new(), root), 1000, 200, 64, 32)
        	taken.texture = load("res://textures/taken.png")
        	for name in ["Disc", "Dot"]:
        		at(add(root, name, TextureRect.new(), root), 1000, 240, 64, 32).expand_mode = TextureRect.EXPAND_IGNORE_SIZE
        	add(root, "Shut", ColorRect.new(), root).visible = false
        	var library = AnimationLibrary.new()
        	for item in ["exit", "wobble"]:
        		var animation = Animation.new()
        		var track = animation.add_track(Animation.TYPE_VALUE)
        		animation.track_set_path(track, "Odd:modulate")
        		animation.track_insert_key(track, 0.0, Color.WHITE)
        		animation.track_insert_key(track, 0.2, Color.TRANSPARENT)
        		library.add_animation(item, animation)
        	add(root, "Plays", AnimationPlayer.new(), root).add_animation_library("", library)
        	write_scene(root, "res://ui/Layout.tscn")

        # Where Godot's own layout has the buttons, with its own theme.
        func places():
        	var view = SubViewport.new()
        	view.size = Vector2i(1280, 720)
        	var usual = Control.new()
        	usual.theme = ThemeDB.get_default_theme()
        	usual.size = Vector2(1280, 720)
        	view.add_child(usual)
        	usual.add_child(load("res://ui/Layout.tscn").instantiate())
        	get_tree().root.add_child(view)
        	await wait(10)
        	var found = {}
        	for node in walk(view):
        		if node is Button and node.get_class() == "Button" and node.is_visible_in_tree():
        			var rect = node.get_global_rect()
        			found[node.text] = [rect.position.x, rect.position.y, rect.size.x, rect.size.y]
        	write("res://places.json", JSON.stringify(found))
        	view.queue_free()
        	await wait(3)

        func run():
        	# A piece of the HUD.
        	await make("Purse", 0)
        	var root = EditorInterface.get_edited_scene_root()
        	expect("the 2D view is not shown: %s" % screen(), "Canvas" in screen())
        	await select(root)
        	same(value("Screen", "kind"), "On the screen while playing", "what it is")
        	same(value("Screen", "shown"), "From the start", "when it is shown")
        	# (as the game's own HUD, until the author ticks more)
        	same(value("Screen", "there"), 1, "what the game is doing while it is there")
        	await edit("Screen", "there", 0)
        	expect("nothing says that it is never there", noted("Screen", "never there"))
        	await edit("Screen", "there", 1 | 2)
        	same(root.get_meta("_screen_there", 0), 3, "its number")
        	await edit("Screen", "there", 1)
        	expect("the usual is kept", not root.has_meta("_screen_there"))
        	# (one that an older Forge had stay without the HUD)
        	root.set_meta("_screen_without_hud", true)
        	await select(named("Clock"))
        	await select(root)
        	same(value("Screen", "there"), 31, "an older one that is always there")
        	await edit("Screen", "there", 1 | 2 | 8)
        	expect("the old word is still there", not root.has_meta("_screen_without_hud"))
        	await edit("Screen", "shown", "When a rule shows it")
        	same(root.get_meta("_screen_by_rule", false), true, "its metadata")
        	await undo()
        	expect("an undo left it", not root.has_meta("_screen_by_rule"))
        	same(value("Screen", "shown"), "From the start", "the row after an undo")
        	await select(named("Clock"))
        	expect("a node of a screen has what the screen is", section("Screen") == null)
        	await edit("In the game", "while", "Snow_Seen")
        	same(named("Clock").get_meta("_screen_while", ""), "Snow_Seen", "what it waits for")
        	await edit("In the game", "while", "item:")
        	expect("a value of nothing is kept", value("In the game", "while") == "Snow_Seen" and noted("In the game", "no value"))
        	await edit("In the game", "unless", "state:menu")
        	same(named("Clock").get_meta("_screen_unless", ""), "state:menu", "what it goes for")
        	await edit("In the game", "unless", "state:nothing")
        	same(value("In the game", "unless"), "state:menu", "what it goes for, after one that is not there")
        	named("Clock").text = "Time {clock} {nothing}"
        	await select(named("Hearts"))
        	same(value("In the game", "shows"), "hearts", "what the bar shows")
        	await select(named("Clock"))
        	expect("nothing says that there is no such value", noted("In the game", "{nothing}"))
        	named("Clock").text = "Time {clock}"
        	await save()

        	# A window.
        	await make("Ask", 1)
        	await select(named("Yes"))
        	same(value("In the game", "closes"), true, "that it closes the window")
        	named("Yes").rotation = 0.5
        	named("Yes").toggle_mode = true
        	await select(named("No"))
        	await select(named("Yes"))
        	expect("nothing says that its rotation is left out", noted("In the game", "its rotation") and noted("In the game", "Toggle Mode"))
        	named("Yes").rotation = 0
        	named("Yes").toggle_mode = false
        	await select(named("Moves"))
        	expect("nothing says what is played", noted("In the game", "\"enter\""))
        	await save()

        	# A page, whose size is the menu's.
        	await make("Notes", 2)
        	root = EditorInterface.get_edited_scene_root()
        	await select(root)
        	same(value("Screen", "after"), "Items", "what it comes after")
        	expect("its size is wrong", row("Screen", "fit") == null)
        	root.size = Vector2(1000, 500)
        	await select(named("Heading"))
        	await select(root)
        	expect("nothing says that its size is wrong", noted("Screen", "1276 x 599"))
        	row("Screen", "fit").get_child(0).pressed.emit()
        	await wait(10)
        	expect("its size is still wrong: %s" % root.size, root.size == Vector2(1276, 599) and row("Screen", "fit") == null)
        	await edit("Screen", "tab", "My notes")
        	await save()

        	# A label.
        	await make("Tag", 3)
        	root = EditorInterface.get_edited_scene_root()
        	await select(root)
        	expect("nothing says that it is over no one", noted("Screen", "Choose who"))
        	await edit("Screen", "over", ":SnowFang")
        	expect("it still says that it is over no one", not noted("Screen", "Choose who"))
        	await edit("Screen", "above", 2.5)
        	await edit("Screen", "within", 30.0)
        	await revert("Screen", "within")
        	expect("the arrow left a value", not root.has_meta("_screen_within"))
        	await edit("Screen", "shown", "When a rule shows it")
        	await save()

        	# One made by hand, with a part in it. The part is no screen, and saving it keeps what it is in.
        	Image.create(640, 320, false, Image.FORMAT_RGBA8).save_png("res://shown.png")
        	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://textures"))
        	Image.create(64, 32, false, Image.FORMAT_RGBA8).save_png("res://textures/taken.png")
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	layout()
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()
        	root = await open_scene("res://ui/Part.tscn")
        	await select(root)
        	same(value("Screen", "kind"), "A part of other screens", "what the part is")
        	root = await open_scene("res://ui/Layout.tscn")
        	await select(named("Tick"))
        	expect("nothing says that there is no such node", noted("In the game", "CheckBox"))
        	await select(named("Taken"))
        	expect("nothing says whose picture it is", noted("In the game", "taken from your game"))
        	# One of the game's icons: named in its row, and dragged in as any other picture.
        	await select(named("Disc"))
        	await edit("In the game", "item", "Item_MoonDisc")
        	var icon = "res://textures/icons/items/Item_MoonDisc.png"
        	expect("Godot does not show the icon", named("Disc").texture != null and named("Disc").texture.resource_path == icon)
        	await undo()
        	expect("an undo left the icon", named("Disc").texture == null)
        	await edit("In the game", "item", "Item_MoonDisc")
        	named("Dot").texture = load("res://textures/icons/menus/DotMask_00.png")
        	await select(named("Dot"))
        	same(value("In the game", "item"), "DotMask_00", "the icon that was dragged in")
        	await select(named("Shut"))
        	expect("nothing says that it is hidden", noted("In the game", "The eye beside it is closed"))
        	await select(named("Plays"))
        	expect("nothing says what does not move", noted("In the game", "only a screen's topmost node moves") and noted("In the game", "the animation \"wobble\""))
        	await save()
        	var list = "res://mod/.screens/main.json"
        	expect("the part is not in the list", "In a part" in text_of(list))
        	root = await open_scene("res://ui/Part.tscn")
        	root.get_child(0).text = "In the part"
        	EditorInterface.mark_scene_as_unsaved()
        	await save()
        	expect("a part's change is not in the screen: ", "In the part" in text_of(list))
        	await places()
        """;

    const string Looks = """
        func offered(kind):
        	var found = []
        	await menu("res://mod/", "Create")
        	for menu in walk(get_tree().root):
        		if menu is PopupMenu and found.is_empty():
        			for i in menu.item_count:
        				if menu.get_item_text(i) == "Screen..." and found.is_empty():
        					menu.id_pressed.emit(menu.get_item_id(i))
        					found.append("")
        	await wait(10)
        	for menu in open_menus():
        		menu.hide()
        	for ask in walk(get_tree().root):
        		if ask is ConfirmationDialog and ask.name == "NewScreen" and ask.visible:
        			var kinds = ask.find_child("Kind", true, false)
        			kinds.select(kind)
        			kinds.item_selected.emit(kind)
        			var like = ask.find_child("StartsFrom", true, false)
        			found = range(1, like.item_count).map(func(i): return like.get_item_text(i))
        			ask.hide()
        	await wait(10)
        	return found

        func run():
        	var count = 0
        	for kind in 4:
        		var looks = await offered(kind)
        		same(looks.size(), [15, 7, 3, 3][kind], "how many looks there are of kind %d" % kind)
        		for look in looks:
        			expect("\"%s\" is not said to be the game's" % look, look.begins_with("The game's: "))
        			count += 1
        			await make("Made %d" % count, kind, look)
        			var root = EditorInterface.get_edited_scene_root()
        			same(root.theme.resource_path, "res://ui/game.tres", "the theme of " + look)
        			if look == "The game's: what was taken from Link":
        				await takes(root)
        	# The theme is one of Godot's, with a type for each of the game's boxes and texts.
        	var theme = load("res://ui/game.tres")
        	for type in [["TalkBox", "PanelContainer"], ["ChoiceButton", "Button"], ["PlaceName", "Label"], ["CurlLine", "HSeparator"], ["LifeBar", "ProgressBar"]]:
        		same(String(theme.get_type_variation_base(type[0])), type[1], "what %s is for" % type[0])
        	print("FILES the end")

        # The rows of a screen that shows what was taken.
        func takes(root):
        	await select(root)
        	same(value("Screen", "shown"), "When a rule takes something", "when it is shown")
        	same(value("Screen", "stays"), 2.5, "how long it stays")
        	await edit("Screen", "stays", 4.0)
        	expect("nothing says that it was not seen in the game", noted("Screen", "not seen in the game yet"))
        	await edit("Screen", "shown", "When a rule shows it")
        	expect("it still has how long it stays", row("Screen", "stays") == null)
        	var picture = null
        	var count = null
        	for node in walk(root):
        		if node is TextureRect and node.get_meta("_screen_taken", false):
        			picture = node
        		if node is Label and node.get_meta("_screen_shows", "") != "" and count == null:
        			count = node
        	if picture == null or count == null:
        		fail("it has no picture or no number of what was taken")
        		return
        	await select(picture)
        	expect("nothing says that nothing is taken", noted("In the game", "knows what was taken"))
        	await select(root)
        	await edit("Screen", "shown", "When a rule takes something")
        	await select(picture)
        	same(value("In the game", "taken"), true, "that it shows what was taken")
        	expect("a picture of what was taken can be an icon too", row("In the game", "item") == null)
        	# A text that stands for a value, for a text with one, and for a button.
        	await select(count)
        	var was = value("In the game", "shows")
        	await edit("In the game", "shows", "nothing {of_that_name}")
        	same(value("In the game", "shows"), was, "a value that there is not")
        	await edit("In the game", "shows", "x{rupees}")
        	same(value("In the game", "shows"), "x{rupees}", "a text with a value")
        	expect("nothing says what is only seen here", noted("In the game", "is only what you see here"))
        	await edit("In the game", "button", "confirm (A)")
        	same(count.get_meta("_screen_button", ""), "confirm", "the button it shows")
        	await undo()
        	await undo()
        	same(value("In the game", "shows"), was, "the value after an undo")
        	await save()
        """;

    const string Renames = """
        const RULES = "res://mod/.blocks/main.json"

        # What the editor says at its bottom right, in the order it was said.
        func toasts():
        	var said = []
        	for node in walk(EditorInterface.get_editor_toaster()):
        		if node is Label and node.text != "":
        			said.append(node.text)
        	return "\n".join(said)

        func run():
        	while EditorInterface.get_edited_scene_root() != null:
        		EditorInterface.close_scene()
        		await wait(10)
        	EditorInterface.get_resource_filesystem().scan()
        	await settled()

        	# An item, with one of the screens that show it open and not saved since a change.
        	var root = await open_scene("res://ui/Open.tscn")
        	root.get_child(0).tooltip_text = "Typed before"
        	EditorInterface.mark_scene_as_unsaved()
        	await rename("res://items/MoonDisc/", "SunDisc")
        	await settled()
        	for name in ["Open", "Closed"]:
        		var text = text_of("res://ui/%s.tscn" % name)
        		expect("%s does not follow the item: %s" % [name, text], "{item:SunDisc} of {item:MoonDiscs}" in text and "\"item:SunDisc\"" in text)
        	root = EditorInterface.get_edited_scene_root()
        	same(root.get_child(0).text, "{item:SunDisc} of {item:MoonDiscs}", "what the open scene shows")
        	expect("the change before it is lost", root.get_child(0).tooltip_text == "Typed before" and "Typed before" in text_of("res://ui/Open.tscn"))

        	# An actor, with one of the labels over it open.
        	root = await open_scene("res://ui/OpenTag.tscn")
        	await rename("res://actors/SnowFang/", "DarkFang")
        	await settled()
        	for name in ["OpenTag", "ClosedTag"]:
        		expect("%s does not follow the actor" % name, "_screen_over = \":DarkFang\"" in text_of("res://ui/%s.tscn" % name))
        	same(EditorInterface.get_edited_scene_root().get_meta("_screen_over", ""), ":DarkFang", "who the open label is over")
        	expect("nothing says that the labels went along: " + toasts(), "over it" in toasts())

        	# A screen: the list, the script and the rules take its new name, open or not.
        	root = await open_scene("res://ui/Ask.tscn")
        	await rename("res://ui/Ask.tscn", "Duel.tscn")
        	await settled()
        	same(EditorInterface.get_edited_scene_root().scene_file_path, "res://ui/Duel.tscn", "where the open scene is")
        	expect("the rules do not follow the screen", "\"Duel\"" in text_of(RULES) and not "\"Ask\"" in text_of(RULES))
        	await save()
        	expect("the old name is back in the list", not "ui/Ask.tscn" in text_of("res://mod/.screens/main.json"))

        	# A name that no screen can have, and back again.
        	await rename("res://ui/Closed.tscn", "9 lives.tscn")
        	await settled()
        	expect("nothing says that it is no screen: " + toasts(), "is no screen of your mod" in toasts())
        	expect("it is still in the list", not "Closed.tscn" in text_of("res://mod/.screens/main.json"))
        	await rename("res://ui/9 lives.tscn", "Closed.tscn")
        	await settled()
        	expect("it is not in the list again", "ui/Closed.tscn" in text_of("res://mod/.screens/main.json"))

        	# A deleted one that a rule names.
        	# (Godot's own Delete puts it in the system's bin, so this only says what it says after that.)
        	var text = text_of("res://ui/Closed.tscn")
        	DirAccess.remove_absolute(ProjectSettings.globalize_path("res://ui/Closed.tscn"))
        	EditorInterface.get_file_system_dock().file_removed.emit("res://ui/Closed.tscn")
        	await settled()
        	expect("nothing says that a rule names it: " + toasts(), "still names the screen Closed" in toasts())
        	expect("a deleted one is in the list", not "Closed.tscn" in text_of("res://mod/.screens/main.json"))
        	write("res://ui/Closed.tscn", text)
        	await open_scene("res://ui/Closed.tscn")
        	EditorInterface.mark_scene_as_unsaved()
        	await save()
        	print("FILES the end")
        """;
}
