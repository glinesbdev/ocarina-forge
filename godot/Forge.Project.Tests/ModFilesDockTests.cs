using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The author's mod in Godot's FileSystem dock, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class ModFilesDockTests : IDisposable
{
    const string Talk = "Test_Talk", Actor = "Obj_Tree", Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly TempFolder _root = new("forge-files");
    string Project => Path.Combine(_root.Path, "project");
    string Mod => ModOverlay.Path(Project);

    public void Dispose() => _root.Dispose();

    void Put(string path, string text)
    {
        string file = Path.Combine(Mod, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>A project with a file of every kind, as the Forge before this one left it, then updated as the builder does.</summary>
    void Make(string check)
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        void Game(string path, byte[] data)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        var data = new FlowActor("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []);
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk"], [], []);
        foreach (string flow in new[] { Talk, "Test_Other" })
            Game($"Event/EventFlow/{flow}.bfevfl", SyntheticEventFlow.Write(new EventFile(flow, [new Flowchart(flow, [data, talker],
                [new ActionEvent("Hi", -1, 1, "EventTalk", [new("MessageId", "Talk/Test:Hello")])], [new("Talk", 0, [])])], [])));
        Game(Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Gyaml"] = Actor, ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f } },
            },
        }));
        Game($"Pack/Actor/{Actor}.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]> { ["Actor/none.txt"] = [1] }));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray())]),
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("KokiriForest", "Kokiri Forest"u8.ToArray()), ("HyruleField", "Hyrule Field"u8.ToArray())]),
        }));
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));

        Conversations.PutText(Project, Talk, "Hi", new TextChange("Hi", "Talk/Test", "Hello", "My words"));
        CharacterEdits.Put(Project, Actor, "AI/Test.engine__ai.ainb", new TreeChange(0, "param", "Count", "9"), remove: false);
        ActorLooks.SetModel(Project, Actor, "Obj_Rock");
        ModScripts.Create(Project, ModScripts.Templates.First(item => item.Id == "blank"), "main.ts");
        ModScripts.Create(Project, ModScripts.Templates.First(item => item.Id == "map"), "door.ts");
        Blocks.Save(Project, [Blocks.NewRow("map", "KokiriForest_Child", null)]);
        Cutscenes.Save(Project, [Cutscenes.New([])]);
        ProjectFlags.Put(Project, new ProjectFlag("My_Flag"));
        TextEdits.Put(Project, new OwnText("LocationMsg/Location", "KokiriForest", "My Woods"));
        PrefabRecipes.Save(Project, new PrefabRecipe { Name = "Shed", Variants =
        [
            new PrefabVariant { Age = "child", Map = "Banc/KokiriForest/KokiriForest_Child", Origin = new PrefabSource { Bank = Bank, Hash = "00000000000000a1", Actor = Actor },
                Parts = [new PrefabPart { Bank = Bank, Hash = "00000000000000a1", Actor = Actor, Layer = "logic", On = true }] },
        ] });
        OwnActors.Set(Project, "Sapling", OwnActors.From, Actor);
        OwnActors.Set(Project, "NoScene", OwnActors.From, Actor);
        File.WriteAllText(OwnActors.Disk(Project, "Sapling", "Sapling.tscn"), "[gd_scene format=3]\n\n[node name=\"Sapling\" type=\"Node3D\"]\n");
        Put("mod.toml", "id = \"local/files\"\nname = \"Files\"\nentry = \"src/main.ts\"\n");
        Put("romfs/picture.png", "not a picture");
        Put("src/parts/key.ts", "export const key = 1;\n");
        // (Godot complains of this one if anything but the author opens it)
        Put("notes/broken.json", "{ \"half\": ");
        // As the Forge before this one had it.
        foreach (string file in Directory.EnumerateFiles(Mod, ".gdignore", SearchOption.AllDirectories)) File.Delete(file);
        Put(".gdignore", "");
        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), Project);

        GodotRun.AddPlugin(Project, "files_check", (Shared + check).Replace("__PROJECT__", Project.Replace('\\', '/')));
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        const string last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";
        Assert.Contains(last, settings);
        File.WriteAllText(shell, settings.Replace(last, last + ", \"res://addons/files_check/plugin.cfg\""));
    }

    /// <summary>
    /// What Godot or an add-on complained of, without what every headless editor says. Now and then Godot's last words, when
    /// all is written and it closes, are that it was asked for an object it no longer has ("slot_max"): it says no more than that.
    /// </summary>
    static string[] Errors(string log) => [.. log.Split('\n').Where(line => line.StartsWith("ERROR", StringComparison.Ordinal)
        && !line.Contains("RID allocations of type", StringComparison.Ordinal) && !line.Contains("\"slot >= slot_max\" is true", StringComparison.Ordinal)
        || line.Contains("Exception", StringComparison.Ordinal)).Select(line => line.Trim()).Distinct()];

    [GodotFact]
    public async Task ADoubleClickAndEnterOpenEveryKindOfFileInItsEditor()
    {
        Make(Opens);

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        // Godot writes nothing of its own beside the author's files.
        foreach (string folder in new[] { Mod, Path.Combine(Project, "looks"), Path.Combine(Project, "prefabs") })
            Assert.DoesNotContain(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories), file => file.EndsWith(".uid") || file.EndsWith(".import"));
    }

    [GodotFact]
    public async Task AFileWithRowsIsEditedInTheInspectorAndEachChangeIsAStepToUndo()
    {
        Make(Rows);
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "MoonDisc", "price", 40);

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        Assert.Contains("the end", log);
        // What something else wrote is what is left.
        Assert.Equal("{ \"from\": \"Item_Bomb\" }", File.ReadAllText(OwnItems.Disk(Project, "MoonDisc", OwnItems.File)));
    }

    [GodotFact]
    public async Task TheFilesAreThereWhileTheProjectsCodeIsNotBuilt()
    {
        Make(Lists[..Lists.IndexOf("func run", StringComparison.Ordinal)] + """
            func run():
            	for path in ["flows/Test_Talk.edit.json", "characters/Obj_Tree.edit.json", "src/main.ts", "src/blocks-main.generated.ts", "src/parts/key.ts", "mod.toml", "flags.json"]:
            		await choose("res://mod/" + path)
            	var icon = item("res://mod/src/main.ts").get_icon(0)
            	expect("a script has no icon of Forge's", icon != null and icon.resource_path.ends_with("/files/script.svg"))
            	print("FILES the end")

            """);
        Directory.Delete(Path.Combine(Project, ".godot"), true);
        // The first start reads what classes the project has, and the files with them from the next on.
        await GodotRun.Editor(Project, frames: 400);

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.Contains("the end", log);
        // Only Godot's own words for each add-on it cannot start.
        Assert.All(Errors(log), line => Assert.True(line.Contains("assembly", StringComparison.OrdinalIgnoreCase) || line.Contains("C#") || line.Contains("Unable to load addon script"), line));
    }

    [GodotFact]
    public async Task FilesMadeWhileTheEditorRunsAreListedAndTheRulesAreForgesOwn()
    {
        Make(Lists[..Lists.IndexOf("func run", StringComparison.Ordinal)] + Rules);
        string[] paths =
        [
            "mod/flows/A.edit.json", "mod/flows/A.json", "mod/flows/deep/A.edit.json", "mod/flows/.edit.json", "mod/characters/A.edit.json", "mod/talks/Lost2.json", "mod/talks/lost_sword.json", "mod/talks/2Lost.json", "mod/talks/ALongerNameThanLongshotTakes.json", "mod/talks/deep/Lost.json", "mod/talks/Lost.txt",
            "mod/src/a.ts", "mod/src/a.tsx", "mod/src/a.mts",
            "mod/src/a.js", "mod/src/a.cjs", "mod/src/deep/a.ts", "mod/lib/a.ts", "mod/src/blocks-main.generated.ts", "mod/src/blocks-helpers.generated.ts", "mod/src/cutscenes.generated.ts",
            "mod/src/cutscenes-player.generated.tsx", "mod/flags.json", "mod/texts.json", "mod/deep/flags.json", "mod/mod.toml", "mod/README.md", "mod/notes/a.txt", "mod/a.png", "mod/a",
            "actors/Wolf/actor.json", "actors/pale_wolf/actor.json", "actors/actor.json", "actors/Wolf/deep/actor.json", "actors/Wolf/other.json", "mod/actors/Wolf/actor.json",
            "items/Disc/item.json", "items/moon_disc/item.json", "items/Disc/actor.json", "items/Disc/icon.png", "mod/quests/Lost.json", "mod/quests/lost_sword.json", "mod/quests/deep/Lost.json", "quests/Lost.json", "mod/shops/Npc_Zz_Shop.json", "mod/shops/zz_shop.json", "mod/shops/Npc_Zz-Shop.json", "mod/shops/deep/Shop.json", "shops/Shop.json",
            "mod/shops/Zz01_Village.Npc_Zz_Shop.json", "mod/shops/Zz-1.2.Npc_Zz_Shop.json", "mod/shops/Npc_A.Npc_Zz_Shop.json", "mod/shops/_Map.Npc_Zz_Shop.json", "mod/shops/Map_.Npc_Zz_Shop.json", "mod/shops/.Npc_Zz_Shop.json", "mod/shops/Map.Zz_Shop.json", "mod/shops/Map.Npc_Zz.Shop.json",
            "looks/A.json", "looks/A/b.png", "looks/deep/A.json", "prefabs/A.json", "prefabs/A.txt", "scenes/a.ts", "README.md", "mod.ts", "maps/a.json", "addons/ocarina_forge/a.toml",
        ];
        File.WriteAllLines(Path.Combine(Project, "expected.txt"), paths.Select(path => $"{path} {(ModFiles.Of(path) is { } file ? ModFiles.ClassOf(file) : "")}"));

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        Assert.Contains("the end", log);
    }

    [GodotFact]
    public async Task RenamesMovesAndDeletesInTheDockAreFollowedOrSaid()
    {
        Make(Moves);
        Directory.CreateDirectory(Path.Combine(Mod, "characters", "old"));

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        Assert.Contains("the end", log);
        Assert.Equal(["Test_Other.edit.json"], Directory.GetFiles(Path.Combine(Mod, "flows")).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(Mod, "characters", Actor + ".edit.json")));
    }

    [GodotFact]
    public async Task GodotsOwnCopyOfAFileIsNotWrittenOverIt()
    {
        Make("""
            func run():
            	var files = ["mod/talks/Hello.json", "mod/flows/Test_Talk.edit.json", "mod/characters/Obj_Tree.edit.json", "mod/flags.json", "mod/texts.json",
            		"looks/Obj_Tree.json", "prefabs/Shed.json", "actors/Sapling/actor.json", "mod/notes/numbers.json"].map(func(path): return "res://" + path)
            	var held = files.map(func(path): return load(path))
            	for i in files.size():
            		expect("%s is no JSON to Godot" % files[i], held[i] is JSON)
            	await noticed()
            	# Changed on disk, by Forge or by another program.
            	for path in files:
            		write(path, text_of(path) + "\n\n")
            	await noticed()
            	for i in files.size():
            		var text = text_of(files[i])
            		if files[i] != "res://mod/notes/numbers.json":
            			expect("Godot has the old text of " + files[i], held[i].get_parsed_text() == text)
            		# As Godot itself reads a changed file again when its window comes to the front.
            		ResourceLoader.load(files[i], "", ResourceLoader.CACHE_MODE_REPLACE)
            		expect("Godot keeps the text now", held[i].get_parsed_text() == "")
            		EditorInterface.get_inspector().edit(held[i])
            		await noticed()
            		expect("%s cannot be saved" % files[i], ResourceSaver.save(held[i]) == OK)
            		expect("Godot wrote %s in its own form: %s" % [files[i], text_of(files[i])], text_of(files[i]) == text)
            	# What was edited as text is saved.
            	held[8].parse("{ \"a\": 2 }", true)
            	ResourceSaver.save(held[8])
            	expect("an edited text is not saved", text_of(files[8]) == "{ \"a\": 2 }")
            	print("FILES the end")

            """);
        OwnTalks.Save(Project, "Hello", OwnTalk.New());
        Put("notes/numbers.json", "{ \"a\": 1 }\n");

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        Assert.Contains("the end", log);
    }

    [GodotFact]
    public async Task ChangesFromOutsideWinUnlessSomethingIsTyped()
    {
        Make(Outside);

        string log = await GodotRun.Checks(Project, "FILES");

        Assert.True(Errors(log).Length == 0, string.Join('\n', Errors(log)));
        Assert.Contains("the end", log);
        // Each text that lost to something typed is there, and no other.
        string kept = Path.Combine(Project, Backups.Folder);
        Assert.Equal(["mod/.blocks/main.json", "mod/.cutscenes/main.json", "mod/flows/Test_Talk.edit.json", "mod/src/main.ts", "mod/texts.json", "prefabs/Shed.json"],
            Directory.EnumerateFiles(kept, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(kept, file).Replace('\\', '/').Split('/', 2)[1])
                .Order(StringComparer.Ordinal));
    }

    /// <summary>What every check uses: the dock's list, and the mouse and the keyboard.</summary>
    internal const string Shared = """
        @tool
        extends EditorPlugin

        const PROJECT = "__PROJECT__"

        func _enter_tree():
        	start.call_deferred()

        func fail(what):
        	print("FILES FAIL ", what)

        func finish():
        	print("FILES done")
        	get_tree().quit()

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func walk(node):
        	var found = []
        	var pending = [node]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		found.append(next)
        		pending.append_array(next.get_children(true))
        	return found

        func start():
        	var fs = EditorInterface.get_resource_filesystem()
        	await wait(30)
        	while fs.is_scanning():
        		await wait(1)
        	await wait(120)
        	while fs.is_scanning():
        		await wait(1)
        	await quiet()
        	await run()
        	finish()

        # The editor's own questions take the input of the whole window.
        func quiet():
        	for node in walk(get_tree().root):
        		if node is Window and node != get_tree().root and node.visible and node.exclusive:
        			node.hide()
        	await wait(5)

        func tree():
        	for node in walk(EditorInterface.get_file_system_dock()):
        		if node is Tree and node.is_visible_in_tree():
        			return node
        	return null

        func item(path):
        	var pending = [tree().get_root()]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		if next.get_metadata(0) is String and next.get_metadata(0) == path:
        			return next
        		pending.append_array(next.get_children())
        	return null

        func listed(path):
        	return EditorInterface.get_resource_filesystem().get_file_type(path) != ""

        # The part of the editor that is shown, and in the Forge tab the editor of the document.
        func screen():
        	for node in EditorInterface.get_editor_main_screen().get_children():
        		if node is Control and node.visible:
        			if node.name == "Forge":
        				for page in node.get_node("View/Pages").get_children():
        					if page.visible:
        						return str(page.name)
        			return str(node.name)
        	return ""

        func says(root, text):
        	for node in walk(root):
        		if (node is Label or node is Button) and node.is_visible_in_tree() and node.text.contains(text):
        			return true
        	return false

        func bring_up(title):
        	for node in walk(get_tree().root):
        		if node is EditorDock and node.name == title:
        			node.make_visible()
        	await wait(5)

        # The file chosen in the dock, in view. False when the dock does not list it.
        func choose(path):
        	await bring_up("FileSystem")
        	EditorInterface.get_file_system_dock().navigate_to_path(path)
        	await wait(10)
        	if item(path) == null:
        		fail(path + " is not listed")
        		return false
        	tree().scroll_to_item(item(path))
        	await wait(5)
        	return true

        func double_click(path):
        	if not await choose(path):
        		return
        	var at = tree().get_global_transform_with_canvas() * tree().get_item_area_rect(item(path), 0).get_center()
        	# (a message of Godot's may lie over the dock in so small a window, and goes by itself)
        	for i in 100:
        		if not walk(EditorInterface.get_editor_toaster()).any(func(node): return node is PanelContainer and node.is_visible_in_tree() and node.get_global_rect().has_point(at)):
        			break
        		await get_tree().create_timer(0.1).timeout
        	for step in [[true, false], [false, false], [true, true], [false, false]]:
        		var event = InputEventMouseButton.new()
        		event.button_index = MOUSE_BUTTON_LEFT
        		event.pressed = step[0]
        		event.double_click = step[1]
        		event.position = at
        		event.global_position = at
        		Input.parse_input_event(event)
        		await wait(2)
        	await wait(30)

        func open_menus():
        	return walk(get_tree().root).filter(func(node): return node is PopupMenu and node.visible)

        # Chooses a line of the dock's own menu for a file.
        func menu(path, line):
        	if not await choose(path):
        		return
        	var at = tree().get_global_transform_with_canvas() * tree().get_item_area_rect(item(path), 0).get_center()
        	for pressed in [true, false]:
        		var event = InputEventMouseButton.new()
        		event.button_index = MOUSE_BUTTON_RIGHT
        		event.pressed = pressed
        		event.position = at
        		event.global_position = at
        		Input.parse_input_event(event)
        		await wait(2)
        	await wait(10)
        	for menu in open_menus():
        		for i in menu.item_count:
        			if menu.get_item_text(i).begins_with(line):
        				var under = menu.get_item_submenu_node(i)
        				if under != null:
        					under.about_to_popup.emit()
        					await wait(3)
        					return
        				var id = menu.get_item_id(i)
        				menu.hide()
        				await wait(3)
        				menu.id_pressed.emit(id)
        				await wait(10)
        				return
        	fail("the menu of %s has no %s" % [path, line])

        func rename(path, name):
        	await menu(path, "Rename")
        	# A name takes a moment to type, longer than the watch waits between two looks.
        	await get_tree().create_timer(0.8).timeout
        	for node in walk(get_tree().root):
        		if node is LineEdit and node.is_visible_in_tree() and node.has_focus():
        			node.text = name
        			node.text_submitted.emit(name)
        			await wait(20)
        			return
        	fail("no box to rename %s in" % path)

        func text_of(path):
        	return FileAccess.get_file_as_string(path)

        func write(path, text):
        	var file = FileAccess.open(path, FileAccess.WRITE)
        	file.store_string(text)
        	file.close()

        func kept(path, text):
        	var folder = DirAccess.open("res://.ocarina/backups")
        	if folder == null:
        		return false
        	return Array(folder.get_directories()).any(func(run): return text_of("res://.ocarina/backups/%s/%s" % [run, path.trim_prefix("res://")]).contains(text))

        # The watch looks every half second.
        func noticed():
        	await get_tree().create_timer(1.3).timeout
        	await wait(10)

        func expect(what, is_so):
        	if not is_so:
        		fail(what)

        func told(text):
        	for node in walk(EditorInterface.get_editor_toaster()):
        		if (node is Label or node is RichTextLabel) and node.text.contains(text):
        			return true
        	return false

        func enter(path):
        	if not await choose(path):
        		return
        	item(path).select(0)
        	tree().grab_focus()
        	await wait(2)
        	for pressed in [true, false]:
        		var event = InputEventKey.new()
        		event.keycode = KEY_ENTER
        		event.physical_keycode = KEY_ENTER
        		event.pressed = pressed
        		Input.parse_input_event(event)
        		await wait(2)
        	await wait(30)

        """;

    /// <summary>Whether the dock lists the files with their icons, and nothing was opened to do so.</summary>
    const string Lists = """
        func lists():
        	for file in [["flows/Test_Talk.edit.json", "conversation"], ["src/main.ts", "script"], ["src/blocks-main.generated.ts", "blocks"], ["mod.toml", "text_file"],
        			["src/parts/key.ts", "script"], ["characters/Obj_Tree.edit.json", "character"], ["flags.json", "flags"], ["notes/broken.json", "text_file"]]:
        		var path = "res://mod/" + file[0]
        		if not await choose(path):
        			continue
        		expect(path + " is loaded", not ResourceLoader.has_cached(path))
        		# (at a project's first start the files get their icons a few at a time)
        		var icon = ""
        		var began = Time.get_ticks_msec()
        		while Time.get_ticks_msec() - began < 15000:
        			var row = item(path)
        			icon = row.get_icon(0).resource_path if row != null and row.get_icon(0) != null else ""
        			if icon.ends_with("/files/%s.svg" % file[1]):
        				break
        			await wait(5)
        		expect("%s has the icon '%s'" % [path, icon], icon.ends_with("/files/%s.svg" % file[1]))

        func run():
        	await lists()
        	print("FILES the end")

        """;

    /// <summary>The loader's rules beside those of the C# code, and files that come and go on disk.</summary>
    const string Rules = """
        func run():
        	await lists()
        	for line in text_of("res://expected.txt").split("\n", false):
        		var path = line.get_slice(" ", 0)
        		var wanted = line.get_slice(" ", 1).strip_edges()
        		var kind = ForgeFileLoader.kind("res://" + path)
        		expect("%s is %s, and %s to Forge" % [path, kind, wanted], ("" if kind == "" else "Forge" + kind) == wanted)

        	# A file made or deleted by anyone is in the list, or gone from it, without a look at the whole project.
        	write("res://mod/flows/Test_Other.edit.json", "{}")
        	await noticed()
        	expect("a new conversation is not listed", listed("res://mod/flows/Test_Other.edit.json"))
        	DirAccess.remove_absolute("res://mod/flows/Test_Other.edit.json")
        	await noticed()
        	expect("a deleted conversation is still listed", not listed("res://mod/flows/Test_Other.edit.json"))
        	DirAccess.make_dir_absolute("res://prefabs/none")
        	write("res://looks/Obj_New.json", "{}")
        	await noticed()
        	expect("a new look is not listed", listed("res://looks/Obj_New.json"))
        	# Text files outside the mod are as they were.
        	write("res://notes.ts", "x")
        	write("res://notes.txt", "x")
        	EditorInterface.get_resource_filesystem().scan()
        	await noticed()
        	expect("a script outside the mod is listed", not listed("res://notes.ts"))
        	for path in ["res://notes.txt", "res://addons/ocarina_forge/plugin.cfg"]:
        		var type = EditorInterface.get_resource_filesystem().get_file_type(path)
        		expect("%s is of the type '%s'" % [path, type], type == "TextFile")
        	print("FILES the end")

        """;

    /// <summary>Renames, moves and deletes files with the dock's own menu.</summary>
    const string Moves = """
        func ask():
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "ModFilesMoved":
        			return node
        	return null

        func scripts_tab():
        	return EditorInterface.get_editor_main_screen().get_node("Forge/View/Pages/ScriptsWorkspace")

        func code():
        	for node in walk(scripts_tab()):
        		if node is CodeEdit and node.editable:
        			return node

        func run():
        	# A script renamed with a word just typed in it.
        	await double_click("res://mod/src/door.ts")
        	code().set_caret_line(0)
        	code().insert_text_at_caret("// typed\n")
        	await wait(2)
        	await rename("res://mod/src/door.ts", "gate.ts")
        	expect("door.ts is still there", not FileAccess.file_exists("res://mod/src/door.ts"))
        	expect("what was typed is not in gate.ts", text_of("res://mod/src/gate.ts").contains("// typed"))
        	expect("main.ts does not import gate.ts: " + text_of("res://mod/src/main.ts"), text_of("res://mod/src/main.ts").contains("./gate.ts") and not text_of("res://mod/src/main.ts").contains("./door.ts"))
        	expect("the tab does not show gate.ts", says(scripts_tab(), "gate.ts"))
        	expect("a question comes up for a good name", not ask().visible)
        	expect("nothing says that the imports follow", told("follow the new name"))
        	await noticed()
        	expect("the tab lost gate.ts", says(scripts_tab(), "gate.ts") and code() != null and code().text.contains("// typed"))

        	# A conversation: another of the game's, then one it does not have.
        	await rename("res://mod/flows/Test_Talk.edit.json", "Test_Other.edit.json")
        	expect("a question comes up for a conversation of the game", not ask().visible)
        	await rename("res://mod/flows/Test_Other.edit.json", "Test_Othre.edit.json")
        	expect("nothing is said of a name the game does not have", ask().visible and ask().dialog_text.contains("no conversation called Test_Othre"))
        	ask().get_ok_button().pressed.emit()
        	await wait(20)
        	expect("it is not put back", FileAccess.file_exists("res://mod/flows/Test_Other.edit.json") and not FileAccess.file_exists("res://mod/flows/Test_Othre.edit.json"))
        	expect("the dock does not list it under its name", listed("res://mod/flows/Test_Other.edit.json") and not listed("res://mod/flows/Test_Othre.edit.json"))

        	# Kept under the bad name, it is said in the Inspector, which can put it back too.
        	await rename("res://mod/flows/Test_Other.edit.json", "Test_Othre.edit.json")
        	ask().hide()
        	await double_click("res://mod/flows/Test_Othre.edit.json")
        	await bring_up("Inspector")
        	var back = null
        	for node in walk(EditorInterface.get_inspector()):
        		if node.name == "RenameBack":
        			back = node
        	expect("the Inspector does not say what is wrong", walk(EditorInterface.get_inspector()).any(func(node): return node is Label and node.text.contains("no conversation called Test_Othre")))
        	expect("the Inspector has no Rename back", back != null)
        	if back != null:
        		back.pressed.emit()
        		await wait(20)
        	expect("the Inspector does not put it back", FileAccess.file_exists("res://mod/flows/Test_Other.edit.json"))

        	# Into a folder Forge does not read.
        	var file = "res://mod/characters/Obj_Tree.edit.json"
        	await menu(file, "Move")
        	for node in walk(get_tree().root):
        		if node is AcceptDialog and node.visible:
        			for inside in walk(node):
        				if inside is Tree:
        					var pending = [inside.get_root()]
        					while not pending.is_empty():
        						var next = pending.pop_front()
        						if next.get_metadata(0) is String and next.get_metadata(0) == "res://mod/characters/old/":
        							next.select(0)
        						pending.append_array(next.get_children())
        			await wait(3)
        			node.get_ok_button().pressed.emit()
        			await wait(20)
        			break
        	expect("the file is not moved", FileAccess.file_exists("res://mod/characters/old/Obj_Tree.edit.json"))
        	expect("nothing is said of the folder", ask().visible and ask().dialog_text.contains("only from mod/characters/"))
        	ask().get_ok_button().pressed.emit()
        	await wait(20)

        	# Deleted. (Godot's own Delete puts it in the system's bin, so this only says what it says after that.)
        	await double_click("res://mod/src/gate.ts")
        	code().insert_text_at_caret("// typed last\n")
        	await wait(1)
        	DirAccess.remove_absolute("res://mod/src/gate.ts")
        	EditorInterface.get_file_system_dock().file_removed.emit("res://mod/src/gate.ts")
        	await wait(10)
        	expect("main.ts still imports what is gone", not text_of("res://mod/src/main.ts").contains("./gate.ts"))
        	expect("the tab still has the deleted script", code() == null or not says(scripts_tab(), "gate.ts"))
        	await noticed()
        	expect("the deleted script is there again", not FileAccess.file_exists("res://mod/src/gate.ts"))
        	expect("what was typed in it is lost", kept("res://mod/src/gate.ts", "// typed last"))

        	# Create New, on the folder of the conversations.
        	await menu("res://mod/flows/", "Create")
        	var made = false
        	for menu in walk(get_tree().root):
        		if menu is PopupMenu and not made:
        			for i in menu.item_count:
        				if menu.get_item_text(i) == "Mod Script..." and not made:
        					menu.id_pressed.emit(menu.get_item_id(i))
        					made = true
        	await wait(10)
        	var dialog = null
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "NewModScript" and node.visible:
        			dialog = node
        	expect("Create New has no Mod Script", made and dialog != null)
        	if dialog != null:
        		var name = dialog.find_child("ScriptName", true, false)
        		name.text = "main"
        		name.text_changed.emit("main")
        		expect("a name that is taken can be used", dialog.get_ok_button().disabled and says(dialog, "main.ts is already there"))
        		name.text = "fade"
        		name.text_changed.emit("fade")
        		expect("a good name cannot be used", not dialog.get_ok_button().disabled)
        		dialog.get_ok_button().pressed.emit()
        		await wait(30)
        	expect("the script is not made", FileAccess.file_exists("res://mod/src/fade.ts") and text_of("res://mod/src/main.ts").contains("./fade.ts"))
        	expect("the new script is not opened", screen() == str(scripts_tab().name) and says(scripts_tab(), "fade.ts"))
        	expect("the new script is not in FileSystem", listed("res://mod/src/fade.ts"))
        	print("FILES the end")

        """;

    /// <summary>Writes the files of each tab as another program would, with nothing typed in the tab and with something typed.</summary>
    const string Outside = """
        func main():
        	return EditorInterface.get_editor_main_screen()

        func field(root, text):
        	for node in walk(root):
        		if (node is LineEdit or node is TextEdit) and node.editable and node.is_visible_in_tree() and node.text.contains(text):
        			return node
        	return null

        func click_on(control):
        	var at = control.get_global_transform_with_canvas() * (control.size / 2)
        	for pressed in [true, false]:
        		var event = InputEventMouseButton.new()
        		event.button_index = MOUSE_BUTTON_LEFT
        		event.pressed = pressed
        		event.position = at
        		event.global_position = at
        		Input.parse_input_event(event)
        		await wait(2)
        	await wait(5)

        func outside(path, old, new):
        	var text = text_of(path)
        	expect("%s has no %s" % [path, old], text.contains(old))
        	write(path, text.replace(old, new))

        func run():
        	# A script. Nothing typed: the disk is right.
        	var path = "res://mod/src/main.ts"
        	await double_click(path)
        	var code = null
        	for node in walk(main()):
        		if node is CodeEdit and node.editable and node.is_visible_in_tree():
        			code = node
        	write(path, text_of(path) + "// from git\n")
        	await noticed()
        	expect("the script is not read again", code.text.contains("// from git"))
        	# Typed and not written: it wins, and the other is kept.
        	code.set_caret_line(0)
        	code.insert_text_at_caret("// typed\n")
        	await wait(1)
        	write(path, "// pulled\n")
        	await noticed()
        	await noticed()
        	expect("the typed script is lost", text_of(path).contains("// typed") and code.text.contains("// typed"))
        	expect("the pulled script is lost", kept(path, "// pulled"))
        	expect("nobody is told of the script", told("mod/src/main.ts was changed outside"))
        	# Another change after that is read again.
        	write(path, text_of(path) + "// again\n")
        	await noticed()
        	expect("the script is not read again after typing", code.text.contains("// again"))

        	# The game's texts.
        	path = "res://mod/texts.json"
        	await double_click(path)
        	for list in walk(main()):
        		if list is ItemList and list.is_visible_in_tree():
        			for i in list.item_count:
        				if list.get_item_text(i).contains("My Woods"):
        					list.select(i)
        					list.item_selected.emit(i)
        	await wait(5)
        	var box = field(main(), "My Woods")
        	expect("the texts page does not show My Woods", box != null)
        	outside(path, "My Woods", "Their Woods")
        	await noticed()
        	expect("the texts are not read again", box.text == "Their Woods")
        	# A text typed here goes among those that came meanwhile.
        	box.text = "Typed Woods"
        	box.text_changed.emit()
        	await wait(1)
        	outside(path, "\"texts\": [", "\"texts\": [ { \"file\": \"LocationMsg/Location\", \"label\": \"HyruleField\", \"text\": \"Pulled Field\" },")
        	await noticed()
        	expect("a text is lost: " + text_of(path), text_of(path).contains("Typed Woods") and text_of(path).contains("Pulled Field"))
        	expect("a copy is kept where nothing is lost", not kept(path, ""))
        	# The same text changed on both sides.
        	box.text = "Mine"
        	box.text_changed.emit()
        	await wait(1)
        	outside(path, "Typed Woods", "Theirs")
        	await noticed()
        	expect("the typed text is lost", text_of(path).contains("Mine") and text_of(path).contains("Pulled Field"))
        	expect("the other text is lost", kept(path, "Theirs"))
        	# A file that git left broken is not written over.
        	var whole = text_of(path)
        	write(path, "<<<<<<< HEAD\n" + whole)
        	box.text = "Mine again"
        	box.text_changed.emit()
        	await noticed()
        	expect("a broken file is written over", text_of(path).begins_with("<<<<<<<"))
        	expect("what is typed is gone from the box", box.text == "Mine again")
        	write(path, whole)
        	await noticed()
        	expect("what was typed is not written once the file is whole", text_of(path).contains("Mine again") and text_of(path).contains("Pulled Field"))

        	# A conversation.
        	path = "res://mod/flows/Test_Talk.edit.json"
        	await double_click(path)
        	expect("the conversation does not show its text", says(main(), "My words"))
        	outside(path, "My words", "Their words")
        	await noticed()
        	expect("the conversation is not read again", says(main(), "Their words"))
        	for node in walk(main()):
        		if node is Label and node.is_visible_in_tree() and node.text.contains("Their words"):
        			await click_on(node)
        			break
        	box = field(main(), "Their words")
        	expect("the conversation's text cannot be typed in", box != null)
        	box.grab_focus()
        	box.text = "Typed words"
        	outside(path, "Their words", "Pulled words")
        	await noticed()
        	expect("the typed words are lost", text_of(path).contains("Typed words"))
        	expect("the pulled words are lost", kept(path, "Pulled words"))

        	# Blocks.
        	path = "res://mod/.blocks/main.json"
        	await double_click("res://mod/src/blocks-main.generated.ts")
        	outside(path, "KokiriForest_Child", "HyruleField_Child")
        	await noticed()
        	box = field(main(), "HyruleField_Child")
        	expect("the blocks are not read again", box != null)
        	box.grab_focus()
        	box.text = "LostWoods_Child"
        	outside(path, "HyruleField_Child", "DeathMountain_Child")
        	await noticed()
        	expect("the typed block is lost: " + text_of(path), text_of(path).contains("LostWoods_Child"))
        	expect("the pulled block is lost", kept(path, "DeathMountain_Child"))

        	# Cutscenes.
        	path = "res://mod/.cutscenes/main.json"
        	await double_click("res://mod/src/cutscenes.generated.ts")
        	var name = JSON.parse_string(text_of(path))
        	name = name[name.keys().filter(func(key): return key.to_lower() == "scenes")[0]][0]
        	name = name[name.keys().filter(func(key): return key.to_lower() == "name")[0]]
        	outside(path, "\"" + name + "\"", "\"The pulled one\"")
        	await noticed()
        	box = field(main(), "The pulled one")
        	expect("the cutscenes are not read again", box != null)
        	box.grab_focus()
        	box.text = "The typed one"
        	outside(path, "The pulled one", "Pulled again")
        	await noticed()
        	expect("the typed cutscene is lost", text_of(path).contains("The typed one"))
        	expect("the pulled cutscene is lost", kept(path, "Pulled again"))

        	# Flags, whose file Godot has loaded too.
        	path = "res://mod/flags.json"
        	await double_click(path)
        	var held = load(path)
        	outside(path, "My_Flag", "Their_Flag")
        	await noticed()
        	expect("the flags are not read again", walk(get_tree().root).any(func(node): return node is ItemList and node.is_visible_in_tree() and range(node.item_count).any(func(i): return node.get_item_text(i).begins_with("Their_Flag"))))
        	expect("Godot holds on to its old copy", str(held.data).contains("Their_Flag"))

        	# A building, with ticks that are not saved.
        	path = "res://prefabs/Shed.json"
        	await double_click(path)
        	expect("the building is not chosen", says(get_tree().root, "Untick all"))
        	for node in walk(get_tree().root):
        		if node is Button and node.is_visible_in_tree() and node.text == "Untick all":
        			node.pressed.emit()
        	outside(path, "\"logic\"", "\"static\"")
        	await noticed()
        	for node in walk(get_tree().root):
        		if node is Button and node.is_visible_in_tree() and node.text == "Save ticks":
        			node.pressed.emit()
        	await wait(5)
        	expect("the ticks are not saved", text_of(path).contains("\"on\": false"))
        	expect("the other building is lost", kept(path, "\"static\""))

        	# A character: its page follows.
        	path = "res://looks/Obj_Tree.json"
        	await double_click(path)
        	await wait(60)
        	expect("the look is not shown", says(main(), "Obj_Rock"))
        	outside(path, "Obj_Rock", "Obj_Stone")
        	await noticed()
        	await wait(60)
        	expect("the look is not read again", says(main(), "Obj_Stone"))
        	print("FILES the end")

        """;

    /// <summary>Opens a file of each kind with the mouse and the keyboard, and reads what came up and what the Inspector says.</summary>
    const string Rows = """
        const DISC = "res://items/MoonDisc/item.json"

        func on_disk():
        	return JSON.parse_string(FileAccess.get_file_as_string(PROJECT + "/items/MoonDisc/item.json"))

        func field():
        	for node in walk(EditorInterface.get_inspector()):
        		if node is EditorProperty and node.label == "Name":
        			return walk(node).filter(func(part): return part is LineEdit)[0]
        	return null

        func type(text):
        	field().text = text
        	field().text_changed.emit(text)
        	await wait(5)

        func run():
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	var three = screen()
        	await double_click(DISC)
        	expect("it leaves the 3D view for " + screen(), screen() == three)
        	# (a first start gives the files their icons a few at a time)
        	var until = Time.get_ticks_msec() + 20000
        	while not item(DISC).get_icon(0).resource_path.ends_with("/files/item.svg") and Time.get_ticks_msec() < until:
        		await wait(5)
        	expect("it has no icon of its own", item(DISC).get_icon(0).resource_path.ends_with("/files/item.svg"))
        	await bring_up("Inspector")
        	expect("it has no row for its name", field() != null)
        	expect("it has the button of a file with an editor", not says(EditorInterface.get_inspector(), "Open in"))
        	var history = EditorInterface.get_editor_undo_redo().get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)

        	# A space is there before the word that follows it.
        	field().grab_focus()
        	await type("Moon")
        	await type("Moon ")
        	expect("the space is gone: \"%s\"" % field().text, field().text == "Moon ")
        	await type("Moon Plate")
        	expect("the name is not kept: %s" % on_disk(), on_disk().get("name") == "Moon Plate" and on_disk()["price"] == 40)
        	expect("the step has another name: " + history.get_current_action_name(), history.get_current_action_name() == "Change name: MoonDisc")
        	history.undo()
        	await wait(5)
        	expect("one undo does not take the name out: %s" % on_disk(), not on_disk().has("name") and on_disk()["price"] == 40)
        	# (not given one, it is called by its folder's name)
        	expect("the row shows \"%s\" after it" % field().text, field().text == "Moon Disc")
        	history.redo()
        	await wait(5)
        	expect("redo does not bring it back: %s" % on_disk(), on_disk().get("name") == "Moon Plate" and field().text == "Moon Plate")

        	# Something else writes the file: it is shown, and an undo leaves it.
        	field().release_focus()
        	var other = FileAccess.open(PROJECT + "/items/MoonDisc/item.json", FileAccess.WRITE)
        	other.store_string("{ \"from\": \"Item_Bomb\" }")
        	other.close()
        	await get_tree().create_timer(1.5).timeout
        	await wait(5)
        	expect("the row still shows \"%s\"" % field().text, field().text == "Moon Disc")
        	history.undo()
        	await wait(5)
        	expect("nothing says that it was changed by something else", told("changed by something else"))
        	print("FILES the end")

        """;

    const string Opens = """
        func rows():
        	return walk(EditorInterface.get_inspector()).filter(func(node): return (node is EditorProperty or node.get_class() in ["EditorInspectorCategory", "EditorInspectorSection"] or node is Button and node.text == "Add Metadata") and node.is_visible_in_tree()).size()

        func dock(title):
        	for node in walk(get_tree().root):
        		if node is EditorDock and node.name == title:
        			return node
        	return null

        func check(path, how, tab, text, inspector):
        	if path.contains("flags") and not dock("Flags").is_visible_in_tree():
        		fail("%s of %s does not bring up the Flags dock" % [how, path])
        	if path.contains("prefabs") and not dock("Game Library").is_visible_in_tree():
        		fail("%s of %s does not bring up the Game Library" % [how, path])
        	var main = EditorInterface.get_editor_main_screen()
        	if screen() != tab:
        		fail("%s of %s shows %s" % [how, path, screen()])
        	if tab == "":
        		return
        	if path.contains("blocks-main") and not main.find_child("Blocks", true, false).is_visible_in_tree():
        		fail("%s of %s does not show Blocks" % [how, path])
        	if text != "" and not says(main, text):
        		fail("%s of %s: the tab does not say %s" % [how, path, text])
        	if rows() != 0:
        		fail("the Inspector shows %d of Godot's rows for %s" % [rows(), path])
        	# (the Flags dock lies over it)
        	await bring_up("Inspector")
        	if not says(EditorInterface.get_inspector(), inspector):
        		fail("the Inspector does not say \"%s\" of %s" % [inspector, path])

        func run():
        	var scripts = "ScriptsWorkspace"
        	# (what the summaries hide is there for anything else)
        	EditorInterface.edit_node(EditorInterface.get_edited_scene_root())
        	await wait(10)
        	var usual = rows()
        	expect("the Inspector shows no rows of a node", usual > 5)
        	var three = ""
        	EditorInterface.set_main_screen_editor("3D")
        	await wait(5)
        	three = screen()
        	print("FILES in 3D the main screen is ", three)
        	for hidden in ["res://mod/romfs", "res://mod/textures", "res://mod/data", "res://mod/patches", "res://mod/music"]:
        		if EditorInterface.get_resource_filesystem().get_filesystem_path(hidden) != null:
        			fail(hidden + " is listed")
        	var files = [
        		["res://mod/flows/Test_Talk.edit.json", "Dialog", "Test_Talk", "1 text written over", "conversation"],
        		["res://mod/src/main.ts", scripts, "main.ts  (the game starts here)", "starts your mod's scripts here", "script"],
        		["res://mod/src/door.ts", scripts, "door.ts", "Imported by src/main.ts", "script"],
        		["res://mod/src/blocks-main.generated.ts", "BlocksPage", "", "(1 rule)", "blocks"],
        		["res://mod/src/cutscenes.generated.ts", "Cutscenes", "", "the mod's cutscenes (1)", "cutscenes"],
        		["res://mod/mod.toml", scripts, "mod/mod.toml", "Your own manifest", "text_file"],
        		["res://mod/README.md", scripts, "mod/README.md", "What each folder here is for", "text_file"],
        		["res://mod/.scripts.json", scripts, "", "the permissions ticked there", "text_file"],
        		["res://mod/characters/Obj_Tree.edit.json", "Character", "Obj_Tree", "what the game's Obj_Tree does: 1 value", "character"],
        		["res://looks/Obj_Tree.json", "Character", "Obj_Tree", "as the game's Obj_Rock", "character"],
        		["res://mod/texts.json", "TextsWorkspace", "", "1 text of the game", "texts"],
        		["res://mod/flags.json", three, "", "My_Flag", "flags"],
        		["res://prefabs/Shed.json", three, "", "The building Shed", "prefab"],
        	]
        	for file in files:
        		if not listed(file[0]):
        			fail(file[0] + " is not in FileSystem")
        			continue
        		EditorInterface.set_main_screen_editor("3D")
        		await wait(5)
        		await double_click(file[0])
        		if file[1] == "Character":
        			await wait(60)
        		await check(file[0], "a double click", file[1], file[2], file[3])
        		# (the Game Library lies over it)
        		await bring_up("FileSystem")
        		var icon = item(file[0]).get_icon(0)
        		if icon == null or not icon.resource_path.ends_with("/files/%s.svg" % file[4]):
        			fail("%s has the icon %s" % [file[0], icon.resource_path if icon else "none"])
        		# Again, with the keyboard, the same file still being the one the Inspector shows.
        		EditorInterface.set_main_screen_editor("3D")
        		await wait(5)
        		await enter(file[0])
        		await check(file[0], "Enter", file[1], file[2], file[3])
        		# And from the Inspector.
        		EditorInterface.set_main_screen_editor("3D")
        		await wait(5)
        		for node in walk(EditorInterface.get_inspector()):
        			if node.name == "OpenModFile":
        				node.pressed.emit()
        		await wait(30)
        		await check(file[0], "the Inspector's button", file[1], file[2], file[3])
        	EditorInterface.edit_node(EditorInterface.get_edited_scene_root())
        	await wait(10)
        	expect("a node has %d of its %d rows after the files" % [rows(), usual], rows() == usual)

        	# An own actor's file opens its scene.
        	await double_click("res://actors/Sapling/actor.json")
        	var opened = EditorInterface.get_edited_scene_root()
        	print("FILES actor: ", screen(), " ", opened.scene_file_path, " ", EditorInterface.get_inspector().get_edited_object(), " ", says(EditorInterface.get_inspector(), "An actor of your own"))
        	expect("the actor's file shows " + screen(), screen() == three)
        	expect("the actor's file opens " + opened.scene_file_path, opened.scene_file_path == "res://actors/Sapling/Sapling.tscn")
        	await double_click("res://actors/NoScene/actor.json")
        	expect("nothing says that the scene is not there", told("NoScene.tscn is not there"))
        	print("FILES actor: ", screen(), " ", says(EditorInterface.get_inspector(), "An actor of your own"))

        """;
}
