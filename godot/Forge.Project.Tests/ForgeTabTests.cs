using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The Forge tab's open documents, in a whole editor with the real add-ons: opened, closed, renamed, deleted, and there again.</summary>
[Collection("Headless editor")]
[Trait("Area", "Editor")]
public sealed class ForgeTabTests : IDisposable
{
    const string Last = "\"res://addons/ocarina_forge_cutscenes/plugin.cfg\"";

    readonly TempFolder _root = new("forge-tab");
    string Project => Path.Combine(_root.Path, "project");
    /// <summary>What Godot keeps for the user, which starts after each other share.</summary>
    string Settings => Path.Combine(_root.Path, "settings");

    public void Dispose()
    {
        string locked = Path.Combine(ModScripts.Path(Project), "door.ts");
        if (File.Exists(locked)) File.SetAttributes(locked, FileAttributes.Normal);
        _root.Dispose();
    }

    void Make()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(dump);
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null), "--map", SyntheticTalks.Map));
        ModScripts.Create(Project, ModScripts.Templates.First(item => item.Id == "blank"), "main.ts");
        ModScripts.Create(Project, ModScripts.Templates.First(item => item.Id == "map"), "door.ts");
        foreach (string id in new[] { "Fern", "Hello" })
            OwnTalks.Save(Project, id, new OwnTalk { Speaker = id, Steps = [new TalkStep { Id = 1, Do = TalkDo.Say, Text = $"I am {id}." }] });
        Directory.CreateDirectory(Settings);
    }

    /// <summary>Starts the editor with a check, which replaces that of the start before.</summary>
    Task<string> Run(string check)
    {
        GodotRun.AddPlugin(Project, "tab_check", ModFilesDockTests.Shared.Replace("__PROJECT__", Project.Replace('\\', '/')) + Tab + check);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        if (!settings.Contains("tab_check")) File.WriteAllText(shell, settings.Replace(Last, Last + ", \"res://addons/tab_check/plugin.cfg\""));
        return GodotRun.Checks(Project, "FILES", settings: Settings);
    }

    [GodotFact]
    public async Task TheOpenDocumentsAreListedFollowTheirFilesAndComeBackWithTheProject()
    {
        Make();
        string log = await Run(Documents);
        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);

        log = await Run(Again);
        Assert.Contains("the end", log);
        Assert.DoesNotContain("Exception", log);
    }

    /// <summary>Build pressed while Godot is open: Forge's code is put in again.</summary>
    [GodotFact]
    public async Task AfterABuildTheTabTheDocksTheInspectorAndTheExportWork()
    {
        Make();
        string mods = Path.Combine(_root.Path, "own", "mods");
        Directory.CreateDirectory(mods);
        var request = ManifestStore.LoadRequest(Project);
        request.ModsFolder = mods;
        ManifestStore.SaveRequest(Project, request);
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, "Obj_Rupee");
        // (the library lists an actor with a model, which nothing here reads)
        File.WriteAllBytes(Directory.CreateDirectory(Path.Combine(_root.Path, "dump", "romfs", "Model")).FullName + $"/{SyntheticTalks.Who}.{SyntheticTalks.Who}.bfres", [0]);

        string log = await Run(Build.Replace("MODS", mods.Replace('\\', '/'))
            .Replace("__ACTORS__", MapPaths.ForBanc(SyntheticTalks.Map).Actors).Replace("__BANK__", SyntheticTalks.Map));

        Assert.Contains("the end", log);
        // (Godot's own: it can take hold of an object again just as C# has let go of it, forgets what it held, and says so once that
        // object goes: _instance_binding_reference_callback and _instance_binding_free_callback in csharp_script.cpp of 4.7. Whether
        // it happens at a reload hangs on as little as one more tick box. Nothing is lost by it, and nothing of Forge's is in it.)
        log = string.Concat(Regex.Split(log, "(?=(?:ERROR|WARNING): )").Where(part => !(part.StartsWith("ERROR: System.InvalidOperationException: Handle is not initialized.", StringComparison.Ordinal)
            && Regex.IsMatch(part, @"ScriptManagerBridge\.(SetGodotObjectPtr|SwapGCHandleForType)\(") && !part.Contains("OcarinaForge", StringComparison.Ordinal))));
        Assert.DoesNotContain("Exception", log);
        // (before it asks anybody, Godot tries to write down each button's code to have it again, and says of some that it
        // cannot; those controls are made anew. What a headless editor leaves as it closes is not of the build either.)
        string mine = string.Concat(Regex.Split(log, "(?=(?:ERROR|WARNING): )").Where(part => part.StartsWith("ERROR", StringComparison.Ordinal)
            && !new[] { "Failed to encode a path to a custom script", "Unexpected error encoding variable to bytes", "RID allocations of type" }.Any(part.Contains)));
        Assert.True(mine.Length == 0, mine);
    }

    /// <summary>What both starts use.</summary>
    const string Tab = """

        func tab():
        	return EditorInterface.get_editor_main_screen().get_node("Forge")

        func list():
        	return tab().find_child("DocumentList", true, false)

        func documents():
        	return range(list().item_count).map(func(i): return list().get_item_text(i))

        func chosen():
        	var at = list().get_selected_items()
        	return list().get_item_text(at[0]) if at.size() == 1 else ""

        func choose_document(name):
        	var at = documents().find(name)
        	expect("%s is not listed: %s" % [name, documents()], at >= 0)
        	list().select(at)
        	list().item_selected.emit(at)
        	await wait(6)

        func file_menu(id):
        	tab().find_child("FileMenu", true, false).get_popup().id_pressed.emit(id)
        	await wait(6)

        func middle_click(name):
        	list().item_clicked.emit(documents().find(name), Vector2.ZERO, MOUSE_BUTTON_MIDDLE)
        	await wait(6)

        func code():
        	return tab().get_node("View/Pages/ScriptsWorkspace").find_children("*", "CodeEdit", true, false)[0]

        func panel(name):
        	return tab().find_child(name, true, false)

        """;

    const string Documents = """
        func run():
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	expect("it does not start on the start page: " + screen(), screen() == "StartPage" and documents() == [])
        	expect("the search for a conversation of the game is not open", not panel("FinderPanel").folded and not panel("PermissionsPanel").visible)

        	# One of each kind, in the order they are opened.
        	await double_click("res://mod/src/main.ts")
        	await double_click("res://mod/src/door.ts")
        	await double_click("res://mod/talks/Fern.json")
        	tab().OpenFlow("Test", "Free")
        	await wait(10)
        	await file_menu(3)
        	expect("the texts do not come up: " + screen(), screen() == "TextsWorkspace")
        	await file_menu(2)
        	expect("Blocks do not come up: " + screen(), screen() == "BlocksPage")
        	await double_click("res://mod/talks/Hello.json")
        	expect("the documents are %s" % [documents()], documents() == ["main.ts", "door.ts", "Fern", "Test", "Game texts", "Blocks", "Hello"])
        	expect("%s is chosen" % chosen(), chosen() == "Hello" and screen() == "Dialog")
        	await double_click("res://mod/src/main.ts")
        	expect("one that is open is listed twice, or not chosen: %s" % [documents()], documents().size() == 7 and chosen() == "main.ts" and screen() == "ScriptsWorkspace")
        	expect("what the scripts ask for is not beside them", panel("PermissionsPanel").visible and not panel("PermissionsPanel").folded)
        	expect("the search takes room beside a script", panel("FinderPanel").visible and panel("FinderPanel").folded)

        	# A script is as it was left when it comes back, and the search stays as the author wants it.
        	code().set_caret_line(1)
        	await choose_document("door.ts")
        	expect("door.ts does not show", code().text.contains("mapLoaded"))
        	await choose_document("main.ts")
        	expect("the line is lost: %d" % code().get_caret_line(), code().get_caret_line() == 1)
        	panel("FinderPanel").expand()
        	await choose_document("Fern")
        	expect("the conversation does not show", screen() == "Dialog" and says(tab(), "I am Fern."))
        	await choose_document("Test")
        	expect("the game's conversation does not show", not says(tab(), "I am Fern.") and tab().find_child("SelectedCard", true, false).is_visible_in_tree())
        	await choose_document("door.ts")
        	expect("the search is folded again", not panel("FinderPanel").folded)
        	panel("FinderPanel").fold()

        	# What is typed is marked until it is written, by itself or as another document is chosen.
        	code().insert_text_at_caret("// typed\n")
        	await wait(2)
        	expect("nothing marks what is typed: %s" % [documents()], documents()[1] == "door.ts(*)")
        	await choose_document("Fern")
        	expect("it is not written: %s" % [documents()], documents()[1] == "door.ts" and text_of("res://mod/src/door.ts").contains("// typed"))

        	# A file that cannot be written: nothing typed is lost, by a click elsewhere or by Close.
        	await choose_document("door.ts")
        	FileAccess.set_read_only_attribute("res://mod/src/door.ts", true)
        	code().insert_text_at_caret("// kept\n")
        	await wait(2)
        	await choose_document("main.ts")
        	expect("the typed text is gone: " + chosen(), chosen() == "door.ts(*)" and code().text.contains("// kept"))
        	await file_menu(5)
        	expect("it is closed with what is typed", documents()[1] == "door.ts(*)" and code().text.contains("// kept"))
        	expect("nothing says why", told("could not be written"))
        	FileAccess.set_read_only_attribute("res://mod/src/door.ts", false)
        	await file_menu(5)
        	expect("Close does not close: %s" % [documents()], not documents().has("door.ts") and text_of("res://mod/src/door.ts").contains("// kept"))
        	expect("the next one is not chosen: " + chosen(), chosen() == "Fern" and screen() == "Dialog" and says(tab(), "I am Fern."))

        	# The middle button closes one that is not chosen too.
        	await middle_click("Game texts")
        	expect("the middle button does not close: %s" % [documents()], documents() == ["main.ts", "Fern", "Test", "Blocks", "Hello"] and chosen() == "Fern")

        	# Renamed in FileSystem, and deleted: there, and by another program.
        	await rename("res://mod/talks/Fern.json", "Moss.json")
        	await noticed()
        	expect("the name does not follow: %s" % [documents()], documents()[1] == "Moss" and chosen() == "Moss")
        	await rename("res://mod/src/main.ts", "start.ts")
        	for node in walk(get_tree().root):
        		if node is ConfirmationDialog and node.name == "ModFilesMoved":
        			node.hide()
        	await noticed()
        	expect("the script's name does not follow: %s" % [documents()], documents()[0] == "start.ts")
        	await rename("res://mod/src/start.ts", "main.ts")
        	await noticed()
        	await choose_document("Hello")
        	DirAccess.remove_absolute("res://mod/talks/Hello.json")
        	await noticed()
        	expect("a deleted one stays: %s" % [documents()], documents() == ["main.ts", "Moss", "Test", "Blocks"])
        	expect("nobody is told", told("Hello.json was deleted"))

        	# One that cannot be read stays, and says so. Whole again, it is there again.
        	await choose_document("Moss")
        	var whole = text_of("res://mod/talks/Moss.json")
        	await choose_document("Test")
        	write("res://mod/talks/Moss.json", "<<<<<<< HEAD\n" + whole)
        	await noticed()
        	await choose_document("Moss")
        	expect("it is not said that it cannot be read", says(tab(), "until it can be read") and not says(tab(), "I am Fern."))
        	write("res://mod/talks/Moss.json", whole)
        	await noticed()
        	expect("it does not come back", says(tab(), "I am Fern."))

        	# All others, and all.
        	await file_menu(6)
        	expect("the others are not closed: %s" % [documents()], documents() == ["Moss"])
        	await file_menu(7)
        	expect("all are not closed: %s" % [documents()], documents() == [] and screen() == "StartPage")

        	# For the next start.
        	await double_click("res://mod/src/door.ts")
        	await file_menu(2)
        	await double_click("res://mod/talks/Moss.json")
        	await double_click("res://mod/src/main.ts")
        	await choose_document("Moss")
        	print("FILES the end")

        """;

    const string Again = """
        func run():
        	expect("the documents are not there again: %s" % [documents()], documents() == ["door.ts", "Blocks", "Moss", "main.ts"] and chosen() == "Moss")
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	expect("the chosen one does not show: " + screen(), screen() == "Dialog" and says(tab(), "I am Fern."))
        	await choose_document("door.ts")
        	expect("door.ts does not show", code().text.contains("// kept"))
        	print("FILES the end")

        """;

    const string Build = """
        func dock(title):
        	for node in walk(get_tree().root):
        		if node is EditorDock and node.name == title:
        			return node

        func build():
        	var file = FileAccess.open("res://addons/ocarina_forge/ForgeStartPage.cs", FileAccess.READ_WRITE)
        	file.seek_end()
        	file.store_string("\nstatic class Again%d;\n" % Time.get_ticks_msec())
        	file.close()
        	var said = []
        	var code = OS.execute("dotnet", ["build", ProjectSettings.globalize_path("res://OcarinaForge.Generated.csproj"), "--no-restore", "--nologo", "-v", "q"], said, true)
        	expect("the build failed: " + str(said), code == 0)
        	print("FILES built")
        	var orphans = Node.get_orphan_node_ids()
        	await get_tree().create_timer(5).timeout
        	await wait(20)
        	for id in Node.get_orphan_node_ids():
        		var left = instance_from_id(id)
        		# (a cutscene of the game's shows these four, any other leaves them out)
        		if not orphans.has(id) and not str(left.name) in ["Shot", "HoldView", "PutBack", "PutAllBack"]:
        			expect("a build leaves %s %s, a %s" % [left, left.name, left.get_script().resource_path if left.get_script() else "control of Godot"], false)

        func name_row():
        	for node in walk(EditorInterface.get_inspector()):
        		if node is EditorProperty and node.label == "Name":
        			return walk(node).filter(func(part): return part is LineEdit)[0]
        	return null

        func flag_row():
        	for node in walk(EditorInterface.get_inspector()):
        		if node is FoldableContainer and node.title == "Condition":
        			node.folded = false
        		if node is EditorProperty and node.label == "Flag" and node.is_visible_in_tree():
        			return node
        	return null

        func actor_list():
        	return walk(dock("Game Library").find_child("Sections", true, false).get_current_tab_control()).filter(func(node): return node is ItemList)[0]

        func chosen_actor():
        	var list = actor_list()
        	return str(list.get_item_metadata(list.get_selected_items()[0])) if list.get_selected_items().size() > 0 else ""

        func check(when):
        	var titles = ["OcarinaForge", "Game Library", "Flags"]
        	for title in titles:
        		expect("there is not one dock %s %s" % [title, when], walk(get_tree().root).filter(func(node): return node is EditorDock and node.name == title).size() == 1)
        	expect("there is not one of each tab " + when, ["Forge", "Character", "Cutscenes"].all(func(name):
        		return EditorInterface.get_editor_main_screen().get_children().filter(func(node): return str(node.name).begins_with(name)).size() == 1))
        	expect("a dock is not where it was " + when, dock("Flags").get_parent() == dock("OcarinaForge").get_parent())

        	# The tab, with the documents it had.
        	expect("the documents are %s %s" % [documents(), when], documents() == ["main.ts", "Blocks", "Fern"] and chosen() == "Fern")
        	expect("the chosen one does not show %s: %s" % [when, screen()], screen() == "Dialog" and says(tab(), "I am Fern."))
        	await choose_document("main.ts")
        	expect("the script does not show " + when, code().editable and code().text.length() > 0)
        	code().insert_text_at_caret("// %s\n" % when)
        	await get_tree().create_timer(1.6).timeout
        	expect("the script is not written " + when, text_of("res://mod/src/main.ts").contains("// " + when))
        	await choose_document("Blocks")
        	var rows = panel("BlocksPage").find_children("Delete", "Button", true, false).size()
        	panel("BlocksPage").find_child("AddRow", true, false).pressed.emit()
        	await wait(6)
        	expect("no block is added " + when, panel("BlocksPage").find_children("Delete", "Button", true, false).size() == rows + 1)
        	# (the script of the blocks is written, which FileSystem looks at)
        	await wait(60)
        	await double_click("res://mod/talks/Fern.json")
        	expect("a double click opens nothing " + when, chosen() == "Fern" and screen() == "Dialog")

        	# The docks.
        	await bring_up("Flags")
        	var box = dock("Flags").find_children("*", "LineEdit", true, false).filter(func(node): return node.is_visible_in_tree())
        	expect("the Flags dock is empty " + when, box.size() > 0)
        	await bring_up("Game Library")
        	expect("the Game Library is empty " + when, dock("Game Library").find_child("Search", true, false) != null)
        	dock("Game Library").find_child("Sections", true, false).current_tab = 1
        	await wait(5)
        	expect("the Game Library does not follow " + when, dock("Game Library").find_child("Search", true, false).placeholder_text.begins_with("Filter actors"))
        	dock("Game Library").find_child("Sections", true, false).current_tab = 0

        	# The Inspector, with a step to undo.
        	await double_click("res://items/MoonDisc/item.json")
        	await bring_up("Inspector")
        	expect("the Inspector has no rows " + when, name_row() != null)
        	name_row().text = "Moon " + when
        	name_row().text_changed.emit("Moon " + when)
        	await wait(6)
        	expect("the row is not kept " + when, text_of("res://items/MoonDisc/item.json").contains("Moon " + when))

        	# The other tabs.
        	for name in ["Character", "Cutscenes", "Forge"]:
        		EditorInterface.set_main_screen_editor(name)
        		await wait(20)
        		expect("%s does not show %s" % [name, when], EditorInterface.get_editor_main_screen().get_children().any(func(node): return node.visible and str(node.name).begins_with(name)))
        		if name == "Cutscenes":
        			var cutscenes = EditorInterface.get_editor_main_screen().get_children().filter(func(node): return str(node.name).begins_with(name))[0]
        			var count = cutscenes.find_children("*", "ItemList", true, false)[0].item_count
        			cutscenes.find_child("NewCutscene", true, false).pressed.emit()
        			await wait(10)
        			expect("no cutscene is made " + when, cutscenes.find_children("*", "ItemList", true, false)[0].item_count == count + 1)

        	# The export.
        	DirAccess.remove_absolute("MODS/project/mod.toml")
        	EditorInterface.get_base_control().find_child("ExportAgain", true, false).pressed.emit()
        	await get_tree().create_timer(0.5).timeout
        	expect("nothing is exported " + when, FileAccess.file_exists("MODS/project/mod.toml"))

        func run():
        	await double_click("res://mod/src/main.ts")
        	await file_menu(2)
        	await double_click("res://mod/talks/Fern.json")
        	await check("before")

        	# Typed and not written yet, in the tab and in the Inspector.
        	await double_click("res://items/MoonDisc/item.json")
        	expect("the item does not show", name_row() != null)
        	await choose_document("main.ts")
        	code().insert_text_at_caret("// typed last\n")
        	await choose_document("Fern")
        	# What the docks have chosen and are searched for, and a flag that is typed and not added yet.
        	var library = dock("Game Library")
        	library.find_child("Sections", true, false).current_tab = 1
        	library.find_child("Search", true, false).text = "npc"
        	library.find_child("Search", true, false).text_changed.emit("npc")
        	await wait(20)
        	var actors = actor_list()
        	expect("the library lists no actor: " + str(walk(library).filter(func(node): return node is Label or node is ItemList).map(func(node): return str(node.name) + "=" + (node.text if node is Label else str(node.item_count)))), actors.item_count > 0)
        	if actors.item_count > 0:
        		actors.select(actors.item_count - 1)
        	var actor_chosen = chosen_actor()
        	var flag_name = walk(dock("Flags")).filter(func(node): return node is LineEdit and node.placeholder_text.begins_with("Flag name"))[0]
        	flag_name.text = "Typed_Flag"
        	await build()
        	library = dock("Game Library")
        	expect("the library shows another section", library.find_child("Sections", true, false).current_tab == 1)
        	expect("the library's search is empty", library.find_child("Search", true, false).text == "npc")
        	expect("the library lost its actor: %s, not %s" % [chosen_actor(), actor_chosen], actor_chosen != "" and chosen_actor() == actor_chosen)
        	expect("the flag that was typed is lost", walk(dock("Flags")).any(func(node): return node is LineEdit and node.text == "Typed_Flag"))
        	expect("what was typed is lost", text_of("res://mod/src/main.ts").contains("// typed last"))
        	expect("the Inspector lost its rows: %s %s" % [EditorInterface.get_inspector().get_edited_object(), name_row().text if name_row() else ""], name_row() != null and name_row().text == "Moon before")
        	await check("after")
        	var history = EditorInterface.get_editor_undo_redo().get_history_undo_redo(EditorUndoRedoManager.GLOBAL_HISTORY)
        	history.undo()
        	history.undo()
        	await wait(6)
        	expect("a step of before the build is not undone: " + text_of("res://items/MoonDisc/item.json"), not text_of("res://items/MoonDisc/item.json").contains("Moon"))
        	# A second one, on what the first put up, with an actor of a map in the Inspector.
        	EditorInterface.set_main_screen_editor("3D")
        	EditorInterface.open_scene_from_path("__ACTORS__")
        	await wait(20)
        	for i in 100:
        		if EditorInterface.get_edited_scene_root() != null and EditorInterface.get_edited_scene_root().scene_file_path == "__ACTORS__":
        			break
        		await wait(5)
        	var actor = Marker3D.new()
        	actor.set_meta("ocarina_prefab_source", "__BANK__#00000000000000a1")
        	actor.set_meta("ocarina_prefab_actor", "Npc_Test")
        	EditorInterface.get_edited_scene_root().add_child(actor, true)
        	actor.owner = EditorInterface.get_edited_scene_root()
        	EditorInterface.edit_node(actor)
        	await bring_up("Inspector")
        	await wait(20)
        	expect("the actor has no row for a flag", flag_row() != null)
        	await build()
        	expect("the actor lost its rows", EditorInterface.get_inspector().get_edited_object() == actor and flag_row() != null)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	await check("twice")
        	print("FILES the end")

        """;
}
