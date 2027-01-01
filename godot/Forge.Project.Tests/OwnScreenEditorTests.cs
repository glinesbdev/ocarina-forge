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
        Assert.Equal((OwnScreens.LeftEnd, null), (screens["Tag"].Stands, screens["Purse"].Stands));
        Assert.Equal(["Yes", "No"], OwnScreens.ButtonsOf(screens["Ask"]));
        var window = screens["Ask"].Root;
        Assert.Equal((0.2, "ease-in"), (Math.Round(window.Exit!.Duration, 3), window.Exit.Easing));
        Assert.Equal([0f, 1f], window.Enter!.Opacity!);
        Assert.Equal([24f, 0f], OwnScreens.All(window).First(node => node.Name == "Middle").Enter!.Y!);
        Assert.Equal("link:hearts", OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Hearts").Bar!.Shows);
        Assert.Equal(("flag:Snow_Seen", "state:menu"), (OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Clock").While, OwnScreens.All(screens["Purse"].Root).First(node => node.Name == "Clock").Unless));
        Assert.Equal([GameDoing.Play, GameDoing.Menu, GameDoing.Loading], screens["Purse"].There!);
        Assert.All(["Ask", "Notes", "Layout", "Tag"], name => Assert.Null(screens[name].There));
        Assert.Equal(["lockOn"], screens["Purse"].InPlaceOf);
        Assert.All(["Ask", "Notes", "Layout", "Tag"], name => Assert.Null(screens[name].Hides));
        // Half its width and 12 on, twice as large, and half as large again with all that from its corner; it comes from where it is without the 12.
        var moved = OwnScreens.All(screens["Layout"].Root).First(node => node.Name == "Moved");
        Assert.Equal((78f, 10f, 3f, -18f, 0f), (moved.Moved![0], moved.Moved[1], moved.Zoom!.Value, moved.Enter!.X![0], moved.Enter.X[1]));
        Assert.Equal([160f, 50f], OwnScreens.All(screens["Layout"].Root).First(node => node.Name == "most of all").Most!);

        // A picture is turned, about the middle of its node or not; nothing else is.
        var turns = OwnScreens.All(screens["Layout"].Root).Where(node => node.Turn is not null).ToDictionary(node => node.Name, node => node.Turn!);
        Assert.Equal(["Turned", "Turns"], turns.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((0.5, 0.1, null), (turns["Turns"].Duration, turns["Turns"].Delay, turns["Turns"].Places));
        Assert.Equal([0f, 45f], turns["Turns"].Angles);
        Assert.Equal([90f], turns["Turned"].Angles);
        Assert.Equal([-48f, 16f], turns["Turned"].Places!);

        // As one that was changed outside the editor: the export looks again, and sees the same.
        string kept = File.ReadAllText(OwnScreens.Path(Project));
        File.Delete(OwnScreens.Path(Project));
        string mods = Path.Combine(_folder.Path, "mods");
        string said = await GodotRun.Passes(Project, "--", "--export-longshot", mods, "--mod-id", "local/screens");
        Assert.Equal(kept, File.ReadAllText(OwnScreens.Path(Project)));
        string mod = Path.Combine(mods, "screens"), script = File.ReadAllText(Path.Combine(mod, "src", OwnScreens.Generated));
        foreach (string part in new[] { "own(\"SnowFang\")", "seen[\"time:clock\"]", "<World " }) Assert.Contains(part, script);
        // (the game's icons are named and not in the mod)
        string picture = Path.Combine(mod, OwnScreens.PictureFile("res://shown.png"));
        Assert.Equal(OwnScreens.Turned(screens.Values).Select(item => item.File).Append(OwnScreens.PictureFile("res://shown.png")).Order(StringComparer.Ordinal),
            Directory.GetFiles(Path.Combine(mod, OwnScreens.Pictures)).Select(file => $"{OwnScreens.Pictures}/{Path.GetFileName(file)}").Order(StringComparer.Ordinal));
        foreach (var (file, _, drawn) in OwnScreens.Turned(screens.Values)) Assert.Equal(drawn.Size, PngImage.Decode(File.ReadAllBytes(Path.Combine(mod, file))) is var (_, across, down) ? (across, down) : default);
        Assert.Contains($"<Icon item={{\"{SyntheticIcons.Item}\"}}", script);
        Assert.Contains($"<Icon mapIcon={{\"{SyntheticIcons.Dot}\"}}", script);
        Assert.DoesNotContain(Directory.EnumerateFiles(mod, "*.png", SearchOption.AllDirectories), GameIcons.Is);
        Assert.Contains($"src={{\"{OwnScreens.Pictures}/{Path.GetFileName(picture)}\"}}", script);
        var (_, width, height) = PngImage.Decode(File.ReadAllBytes(picture));
        Assert.Equal((192, 96), (width, height)); // (shown at 64 x 32, and Longshot has little room for a mod's pictures)
        Assert.Contains("(yours: Ask, Layout, Purse)", said);
        Assert.Contains("\"Odd\" is in the game without its rotation", said);
        Assert.Contains("its animation \"exit\", the track Odd:modulate: only a screen's topmost node moves as it goes", said);
        Assert.Contains("its scale, which is not the same across and down: change its size instead", said);
        Assert.Contains("its animation \"enter\", the track Odd:offset_transform_position: the node's offset transform is not enabled", said);
        Assert.Contains("its animation \"enter\", the track Odd:rotation: only a TextureRect with a picture of your own is turned", said);
        Assert.Contains("its animation \"enter\", its loop: the game plays it once, and what it moves stays as the last key has it", said);
        Assert.Contains("its animation \"wobble\": only \"enter\" and \"exit\" are played", said);
        Assert.Contains("\"Tick\" is not in the game, with all that is in it: Forge carries no CheckBox over", said);
        Assert.Contains("\"Taken\" is in the game without its picture: it was taken from your game", said);

        // A project that an older Forge made has its Main.cs still, which exports before the window is ready for more.
        string main = Path.Combine(Project, "Main.cs"), newer = File.ReadAllText(main);
        File.WriteAllText(main, newer.Replace("Callable.From(() => ExportLongshot(output, args)).CallDeferred();", "ExportLongshot(output, args);"));
        Assert.NotEqual(newer, File.ReadAllText(main));
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        File.Delete(OwnScreens.Path(Project));
        said = await GodotRun.Passes(Project, "--", "--export-longshot", Path.Combine(_folder.Path, "older", "mods"), "--mod-id", "local/screens");
        Assert.DoesNotContain("could not be laid out", said);
        Assert.Equal(kept, File.ReadAllText(OwnScreens.Path(Project)));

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
    /// nothing wrong. The dump has hardly a picture and no font but two made up for numbers, so this is as it is for a game that lacks them too.
    /// </summary>
    [GodotFact]
    public async Task EveryLookOfTheGamesIsMadeAndShown()
    {
        string dump = SyntheticDump.Write(Path.Combine(_folder.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        SyntheticIcons.Write(dump);
        SyntheticFonts.WriteNumbers(dump);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, Project, [SyntheticItems.Bank], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(Project);
        // (a square for the two pictures an earlier Forge had the light round a button of)
        Directory.CreateDirectory(Path.Combine(Project, "textures", "icons", "frames"));
        foreach (string light in new[] { "Glow", "Line" }) File.Copy(Path.Combine(Project, "forge-icon.png"), Path.Combine(Project, "textures", "icons", "frames", $"CmnBtnCursor{light}_00.png"));
        string shell = Path.Combine(Project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/screen_check/plugin.cfg\""));
        GodotRun.AddPlugin(Project, "screen_check", (ModFilesDockTests.Shared + OwnItemEditorTests.InspectorRows + Check[..Check.IndexOf("func run()", StringComparison.Ordinal)] + Looks)
            .Replace("__PROJECT__", Project.Replace('\\', '/')));
        await GodotRun.Checks(Project, "FILES", minutes: 10);

        var made = OwnScreens.Read(Project).Where(screen => screen.Name.StartsWith("Made", StringComparison.Ordinal)).ToList();
        Assert.Equal([(OwnScreens.Hud, 16), (OwnScreens.Label, 3), (OwnScreens.Page, 3), (OwnScreens.Window, 7)], made.GroupBy(screen => screen.Kind).Select(group => (group.Key, group.Count())).Order());
        Assert.Equal(["it is over no one yet. Choose an actor for it on the topmost node."], made.SelectMany(OwnScreens.Problems).Distinct());
        Assert.Single(made, screen => screen is { ByTaking: true, ByRule: true, Stays: 4 });
        // What someone says begins over them, a little above and beside.
        Assert.Equal([7f, -7f], Assert.Single(made, screen => screen.Stands == OwnScreens.LeftEnd).Root.Moved!);
        // Every window says what it hears: the keys the game's A and B are on do nothing in one.
        Assert.All(made.Where(screen => screen.Kind == OwnScreens.Window), screen => Assert.Equal(["confirm", "back"], OwnScreens.All(screen.Root).Select(node => node.Prompt).OfType<string>().TakeLast(2)));
        // (the sample that stands for a value in Godot is not what the game shows)
        Assert.Contains(made, screen => OwnScreens.All(screen.Root).Any(node => node.Text?.Text == "{link:rupees}"));
        // What was taken: how many he has in the game's letters, and of how many only where something limits it.
        var taken = OwnScreens.All(made.Single(screen => screen.ByTaking).Root).ToList();
        Assert.Equal([("-{item:taken}", GameFonts.Number), ("{item:left}", GameFonts.Number), ("/", GameFonts.Number), ("{item:total}", GameFonts.Number)], taken.Where(node => node.Text is not null).Select(node => (node.Text!.Text, node.Text.Numbers ?? "")));
        Assert.Equal("item:total > 0", Assert.Single(taken, node => node.While is not null).While);
        Assert.Contains(made, screen => OwnScreens.All(screen.Root).Any(node => node.Text is { Text: "{item:Item_Bomb:count}", Numbers: GameFonts.NumberDeco }));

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
            ScreenBlocksPanelTests.Write(Project, name, OwnScreens.Hud, ScreenBlocksPanelTests.Shows(name, "hud", "{item:MoonDisc:count} of {item:MoonDiscs:count}", more: "metadata/_screen_while = \"item:MoonDisc:count\""));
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
            Assert.Equal(("{item:SunDisc:count} of {item:MoonDiscs:count}", "item:SunDisc:count", ":DarkFang"), (words.Text!.Text, words.While, screens[name + "Tag"].Over));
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

        	# The most a node is: less than the least it asks for, and in a row its room is no more than that.
        	var most = at(add(root, "Most", HBoxContainer.new(), root), 560, 560, 500, 70)
        	button(most, "most across", root, E | F).custom_maximum_size = Vector2(150, -1)
        	button(most, "most down", root, E | F).custom_maximum_size = Vector2(-1, 45)
        	var free = at(button(root, "most of all", root), 560, 640, 200, 60)
        	free.custom_maximum_size = Vector2(160, 50)
        	free.grow_horizontal = Control.GROW_DIRECTION_BOTH
        	free.grow_vertical = Control.GROW_DIRECTION_BOTH

        	# Drawn elsewhere and larger, with its place as it was.
        	var moved = at(add(root, "Moved", ColorRect.new(), root), 1100, 420, 60, 40)
        	moved.scale = Vector2(1.5, 1.5)
        	moved.offset_transform_enabled = true
        	moved.offset_transform_position = Vector2(12, 0)
        	moved.offset_transform_position_ratio = Vector2(0.5, 0)
        	moved.offset_transform_scale = Vector2(2, 2)

        	# What is not carried over is said, and nothing else is moved by it.
        	var odd = at(add(root, "Odd", ColorRect.new(), root), 1100, 500, 50, 50)
        	odd.rotation = 0.2
        	odd.scale = Vector2(1, 2)
        	at(add(root, "Tick", CheckBox.new(), root), 1100, 600, 100, 30)
        	var shown = add(root, "Shown", TextureRect.new(), root)
        	shown.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
        	shown.texture = load("res://shown.png")
        	at(shown, 900, 200, 64, 32)
        	# One that turns as it comes, and one that is turned about its corner.
        	for name in ["Turns", "Turned"]:
        		at(add(root, name, TextureRect.new(), root), 900, 260, 64, 32).expand_mode = TextureRect.EXPAND_IGNORE_SIZE
        		root.get_node(name).texture = load("res://shown.png")
        	root.get_node("Turns").offset_transform_enabled = true
        	root.get_node("Turned").rotation = PI / 2
        	var taken = at(add(root, "Taken", TextureRect.new(), root), 1000, 200, 64, 32)
        	taken.texture = load("res://textures/taken.png")
        	for name in ["Disc", "Dot"]:
        		at(add(root, name, TextureRect.new(), root), 1000, 240, 64, 32).expand_mode = TextureRect.EXPAND_IGNORE_SIZE
        	add(root, "Shut", ColorRect.new(), root).visible = false
        	var library = AnimationLibrary.new()
        	var comes = Animation.new()
        	for name in ["Moved", "Odd"]:
        		var track = comes.add_track(Animation.TYPE_VALUE)
        		comes.track_set_path(track, "%s:offset_transform_position" % name)
        		comes.track_insert_key(track, 0.0, Vector2.ZERO)
        		comes.track_insert_key(track, 0.2, Vector2(12, 0))
        	for name in ["Turns", "Odd"]:
        		var turning = comes.add_track(Animation.TYPE_VALUE)
        		comes.track_set_path(turning, "%s:%s" % [name, "offset_transform_rotation" if name == "Turns" else "rotation"])
        		comes.track_insert_key(turning, 0.1, 0.0)
        		comes.track_insert_key(turning, 0.6, PI / 4)
        	comes.loop_mode = Animation.LOOP_LINEAR
        	library.add_animation("enter", comes)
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
        	# (what it takes the place of: nothing, until the author ticks some of it)
        	same(value("Screen", "hides"), 0, "what it hides of the game's HUD")
        	await edit("Screen", "hides", 1 | 4)
        	same(root.get_meta("_screen_hides", 0), 5, "the number of what it hides")
        	expect("a piece that is there in play is said to hide nothing", not noted("Screen", "whole HUD"))
        	await edit("Screen", "there", 4)
        	expect("nothing says that it never hides the whole", noted("Screen", "whole HUD"))
        	await edit("Screen", "there", 1 | 2 | 8)
        	await edit("Screen", "hides", 0)
        	expect("nothing is kept as something", not root.has_meta("_screen_hides"))
        	await edit("Screen", "hides", 4)
        	await edit("Screen", "shown", "When a rule shows it")
        	same(root.get_meta("_screen_by_rule", false), true, "its metadata")
        	await undo()
        	expect("an undo left it", not root.has_meta("_screen_by_rule"))
        	same(value("Screen", "shown"), "From the start", "the row after an undo")
        	await select(named("Clock"))
        	expect("a node of a screen has what the screen is", section("Screen") == null)
        	await edit("In the game", "while", "flag:Snow_Seen")
        	same(named("Clock").get_meta("_screen_while", ""), "flag:Snow_Seen", "what it waits for")
        	await edit("In the game", "while", "item:")
        	expect("a value of nothing is kept", value("In the game", "while") == "flag:Snow_Seen" and noted("In the game", "no value"))
        	await edit("In the game", "unless", "state:menu")
        	same(named("Clock").get_meta("_screen_unless", ""), "state:menu", "what it goes for")
        	await edit("In the game", "unless", "state:nothing")
        	same(value("In the game", "unless"), "state:menu", "what it goes for, after one that is not there")
        	named("Clock").text = "Time {time:clock} {nothing}"
        	await select(named("Hearts"))
        	same(value("In the game", "shows"), "link:hearts", "what the bar shows")
        	await select(named("Clock"))
        	expect("nothing says that there is no such value", noted("In the game", "{nothing}"))
        	named("Clock").text = "Time {time:clock}"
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
        	# Over the head of one whose model the project has: 1.2 m of it are seen, and a stand-in for afar is taller.
        	expect("the height of no one can be had", row("Screen", "head") == null)
        	var tall = Node3D.new()
        	for part in [[1.2, 0.0], [3.0, 40.0]]:
        		var body = MeshInstance3D.new()
        		body.mesh = BoxMesh.new()
        		body.mesh.size = Vector3(1, part[0], 1)
        		body.position.y = part[0] / 2
        		body.visibility_range_begin = part[1]
        		tall.add_child(body)
        		body.owner = tall
        	var packed = PackedScene.new()
        	packed.pack(tall)
        	tall.free()
        	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://models/Npc_Tall"))
        	same(ResourceSaver.save(packed, "res://models/Npc_Tall/Npc_Tall.tscn"), OK, "the tall one is written")
        	await edit("Screen", "over", "Npc_Tall")
        	row("Screen", "head").get_child(0).pressed.emit()
        	await wait(10)
        	same(value("Screen", "above"), 1.4, "the height over a head")
        	await edit("Screen", "over", ":SnowFang")
        	expect("it still says that it is over no one", not noted("Screen", "Choose who"))
        	await edit("Screen", "above", 2.5)
        	await edit("Screen", "within", 30.0)
        	await revert("Screen", "within")
        	expect("the arrow left a value", not root.has_meta("_screen_within"))
        	same(value("Screen", "stands"), "Its middle", "what a new label stands by")
        	await edit("Screen", "stands", "Its left end")
        	same(root.get_meta("_screen_stands"), "left", "what the label stands by")
        	await edit("Screen", "shown", "When a rule shows it")
        	await save()

        	# One made by hand, with a part in it. The part is no screen, and saving it keeps what it is in.
        	var picture = Image.create(640, 320, false, Image.FORMAT_RGBA8)
        	picture.fill(Color.CORAL)
        	picture.save_png("res://shown.png")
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
        		same(looks.size(), [16, 7, 3, 3][kind], "how many looks there are of kind %d" % kind)
        		for look in looks:
        			expect("\"%s\" is not said to be the game's" % look, look.begins_with("The game's: "))
        			count += 1
        			await make("Made %d" % count, kind, look)
        			var root = EditorInterface.get_edited_scene_root()
        			same(root.theme.resource_path, "res://ui/game.tres", "the theme of " + look)
        			await stands(root, look)
        			if look == "The game's: what was taken from Link":
        				await takes(root)
        			if look == "The game's: what was given to Link":
        				await gives(root)
        	same(standing, ["what was taken from Link", "what was given to Link", "what Link found", "the name of a place", "a new quest", "what Navi tells of an enemy", "what an item is"].map(func(look): return "The game's: " + look), "what comes from somewhere")
        	# The theme is one of Godot's, with a type for each of the game's boxes and texts.
        	var theme = load("res://ui/game.tres")
        	for type in [["TalkBox", "PanelContainer"], ["ChoiceButton", "Button"], ["PlaceName", "Label"], ["CurlLine", "HSeparator"], ["LifeBar", "ProgressBar"]]:
        		same(String(theme.get_type_variation_base(type[0])), type[1], "what %s is for" % type[0])
        	# The light round the button that is chosen, with the keys or with the mouse: a line outside it, and nothing on its words.
        	lit(theme, "Button")
        	var light = theme.get_stylebox("focus", "Button").Layers
        	expect("the mouse does not light a button", theme.get_stylebox("hover", "Button").Layers.slice(-1) == light)
        	await older(theme)
        	print("FILES the end")

        var standing = []

        # What comes from somewhere ends where it is laid out: Godot puts it where the animation ends, and a save keeps it there.
        func stands(root, look):
        	await wait(5)
        	var enter = root.get_node("Moves").get_animation("enter") if root.has_node("Moves") else null
        	for track in (enter.get_track_count() if enter else 0):
        		var path = enter.track_get_path(track)
        		if path.get_concatenated_subnames() != "position":
        			continue
        		standing.append(look)
        		var node = root.get_node(NodePath(path.get_concatenated_names()))
        		var first = enter.track_get_key_value(track, 0)
        		var last = enter.track_get_key_value(track, enter.track_get_key_count(track) - 1)
        		expect("%s is at %s and its animation ends at %s" % [look, node.position, last], node.position.distance_to(last) < 1.0)
        		expect("%s comes from %s, which is not near %s" % [look, first, last], first != last and first.distance_to(last) <= 40.0)

        func lit(theme, type):
        	var layers = theme.get_stylebox("focus", type).Layers
        	expect("the light of %s covers it" % type, layers.size() == 1 and layers[0].Box is StyleBoxFlat and not layers[0].Box.draw_center and layers[0].OffsetLeft <= -4)

        # A theme an earlier Forge made, whose light covered the words. It is put right with the next screen, but for what was changed by hand.
        func older(theme):
        	for type in ["Button", "ChoiceButton"]:
        		var face = theme.get_stylebox("normal", type).Layers
        		theme.get_stylebox("hover", type).Layers = face
        		theme.get_stylebox("pressed", type).Layers = theme.get_stylebox("pressed", type).Layers.slice(0, face.size() + 1)
        	var layers = theme.get_stylebox("focus", "Button").Layers.slice(0, 0)
        	for name in ["Glow", "Line"]:
        		var box = StyleBoxTexture.new()
        		box.texture = load("res://textures/icons/frames/CmnBtnCursor%s_00.png" % name)
        		if name == "Glow":
        			box.modulate_color = Color(1, 0.96, 0.81, 0.5)
        		var layer = load("res://addons/ocarina_forge/StyleBoxLayer.cs").new()
        		layer.Box = box
        		layer.Scale = 0.4
        		for side in ["OffsetLeft", "OffsetTop"]:
        			layer.set(side, -10.0)
        		for side in ["OffsetRight", "OffsetBottom"]:
        			layer.set(side, 10.0)
        		layers.append(layer)
        	theme.get_stylebox("focus", "Button").Layers = layers
        	var mine = StyleBoxFlat.new()
        	mine.bg_color = Color.RED
        	theme.set_stylebox("hover", "ChoiceButton", mine)
        	theme.set_color("font_color", "Button", Color.RED)
        	theme.remove_type("Title")
        	# (its numbers had the letters of the other texts, and one of them has another size now)
        	# (the words of a balloon were too high in it, where it has the game's picture, which this project has not)
        	var balloon = theme.get_stylebox("panel", "MapPlate").duplicate()
        	for side in [["left", 22], ["top", 9], ["right", 22], ["bottom", 17]]:
        		balloon.set("content_margin_" + side[0], side[1])
        	theme.set_stylebox("panel", "Balloon", balloon)
        	for item in [["NumberText", 28], ["LessText", 50]]:
        		theme.clear_font("font", item[0])
        		theme.set_font_size("font_size", item[0], item[1])
        	theme.remove_meta("_forge_look")
        	same(ResourceSaver.save(theme, "res://ui/game.tres"), OK, "the older theme is written")
        	await make("Later", 1, "The game's: a question of the game")
        	var now = ResourceLoader.load("res://ui/game.tres", "", ResourceLoader.CACHE_MODE_IGNORE_DEEP)
        	lit(now, "Button")
        	expect("the mouse does not light a button of an older theme", now.get_stylebox("hover", "Button").Layers.size() == now.get_stylebox("normal", "Button").Layers.size() + 1)
        	expect("a button that is pressed is not lit", now.get_stylebox("pressed", "Button").Layers.size() == now.get_stylebox("normal", "Button").Layers.size() + 2)
        	same([now.get_stylebox("panel", "Balloon").content_margin_top, now.get_stylebox("panel", "Balloon").content_margin_bottom], [13.0, 11.0], "the room round the words of an older balloon")
        	var kept = now.get_stylebox("hover", "ChoiceButton")
        	expect("what was changed by hand is lost", kept is StyleBoxFlat and kept.bg_color == Color.RED and now.get_color("font_color", "Button") == Color.RED)
        	same(String(now.get_type_variation_base("Title")), "Label", "the heading that was not in it")
        	var letters = "res://textures/fonts/NinDev-Number.otf"
        	expect("the numbers do not have the game's letters", now.has_font("font", "NumberText") and now.get_font("font", "NumberText").resource_path == letters and now.get_font_size("font_size", "NumberText") == 30)
        	expect("the number that was changed by hand has another look", not now.has_font("font", "LessText") and now.get_font_size("font_size", "LessText") == 50)

        # The rows of a screen that shows what was given.
        func gives(root):
        	await select(root)
        	same(value("Screen", "shown"), "When a rule gives something", "when what was given is shown")
        	same(value("Screen", "stays"), 2.5, "how long a gift stays")
        	for node in walk(root):
        		if node is TextureRect and node.get_meta("_screen_taken", false):
        			await select(node)
        			same(value("In the game", "taken"), true, "that it shows what was given")
        			expect("it is said that nothing is given", not noted("In the game", "knows what that was"))
        			await select(root)
        			await edit("Screen", "shown", "When a rule shows it")
        			expect("nothing of a gift is left", not root.has_meta("_screen_by_giving"))
        			await select(node)
        			expect("nothing says that nothing is given", noted("In the game", "knows what that was"))
        			return
        	fail("it has no picture of what was given")

        # The rows of a screen that shows what was taken.
        func takes(root):
        	await select(root)
        	same(value("Screen", "shown"), "When a rule takes something", "when it is shown")
        	same(value("Screen", "stays"), 2.5, "how long it stays")
        	await edit("Screen", "stays", 4.0)
        	expect("it is said that it was not seen in the game", not noted("Screen", "not seen in the game yet"))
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
        	expect("nothing says that nothing is taken", noted("In the game", "knows what that was"))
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
        	await edit("In the game", "shows", "x{link:rupees}")
        	same(value("In the game", "shows"), "x{link:rupees}", "a text with a value")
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
        		expect("%s does not follow the item: %s" % [name, text], "{item:SunDisc:count} of {item:MoonDiscs:count}" in text and "\"item:SunDisc:count\"" in text)
        	root = EditorInterface.get_edited_scene_root()
        	same(root.get_child(0).text, "{item:SunDisc:count} of {item:MoonDiscs:count}", "what the open scene shows")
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
