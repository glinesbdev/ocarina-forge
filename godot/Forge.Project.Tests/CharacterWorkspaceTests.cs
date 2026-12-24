using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
public sealed class CharacterWorkspaceTests : IDisposable
{
    const string Npc = "Npc_Test_Child";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-character-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static void Game(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    [Fact]
    public async Task TheCharacterTabListsACharacterAndLinksToTheOtherTabs()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(dump, Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = Npc, ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        Game(dump, $"Model/{Npc}.{Npc}.bfres", SyntheticDump.TreeBytes());
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk"], [], []);
        Game(dump, $"Event/EventFlow/{Npc}.bfevfl", SyntheticEventFlow.Write(new EventFile(Npc,
            [new Flowchart(Npc, [talker],
                [new ActionEvent("Ask", -1, 0, "EventTalk", [new("ChoiceNumber", 0), new("MessageId", "Talk/Test:Hello")])],
                [new("Talk", 0, [])])], [])));
        // An item's actor pack: the Blocks item boxes list the game's items from these.
        Game(dump, "Pack/Actor/Item_Bomb.pack", SarcArchive.Pack(new Dictionary<string, byte[]>()));
        // An enemy's pack: the spawn box lists the actors from these.
        Game(dump, "Pack/Actor/Enemy_Octorok.pack", SarcArchive.Pack(new Dictionary<string, byte[]>()));
        // The actor's event performer names an event tree of its pack, which the tab lets the user change.
        Game(dump, $"Pack/Actor/{Npc}.pack", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{Npc}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["EventPerformerRef"] = "?Component/EventPerformerParam/T.engine__component__EventPerformerParam.bgyml",
                },
            }),
            ["Component/EventPerformerParam/T.engine__component__EventPerformerParam.bgyml"] =
                BymlWriter.Dump(new Dictionary<string, object?> { ["EventUniqueAin"] = "Work/AI/Root/Event/T.event.root.ain" }),
            ["AI/T.event.root.ainb"] = SyntheticAinb.Write("OneShotSetNonStructGameDataBool", "GameDataFullName", "Shop_Flag"),
        }));
        Game(dump, "Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray())]),
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));
        Directory.CreateDirectory(ModScripts.Path(project));
        File.WriteAllText(Path.Combine(ModScripts.Path(project), "main.ts"), $"// first\nactors.on(\"{Npc}\");\n");

        string probe = Path.Combine(project, "addons", "character_check");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "plugin.cfg"),
            "[plugin]\nname=\"Character check\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(probe, "check.gd"),
            Check.Replace("__NPC__", Npc).Replace("__PROJECT__", project.Replace('\\', '/'))
                .Replace("__LIBRARY__", Path.Combine(_root, "library.json").Replace('\\', '/'))
                .Replace("__CHANGES__", BlockValues.Changeable.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("__SUBJECTS__", Blocks.Subjects.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("__ACTIONS__", Blocks.ActionChoices.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("__RUN__", Array.FindIndex(Blocks.ActionChoices, item => item.Kind == "run").ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("__TRIGGERS__", Blocks.TriggerKinds.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        string shell = Path.Combine(project, "project.godot");
        const string characters = "\"res://addons/ocarina_forge_characters/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(characters, settings);
        // A project made before the Character tab has the files after a refresh but not the switch: Ocarina Forge's own
        // plugin has to turn it on.
        File.WriteAllText(shell, settings.Replace(characters, "\"res://addons/character_check/plugin.cfg\""));

        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--editor", "--path", project, "--resolution", "1920x1030",
            "--quit-after", "30000" })
            start.ArgumentList.Add(argument);
        foreach (string name in new[] { "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_DATA_HOME",
            "XDG_CACHE_HOME" })
            start.Environment[name] = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        // (Windows gives the user's own settings folder whatever APPDATA says)
        start.Environment[BlockLibrary.Variable] = Path.Combine(_root, "library.json");
        using var process = Process.Start(start)!;
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
        }
        string log = string.Concat(await output);
        string[] said = log.Split('\n').Where(line => line.StartsWith("CHARACTER ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();

        Assert.True(said.Contains("CHARACTER done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith("CHARACTER FAIL", StringComparison.Ordinal)), string.Join('\n', said) + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.True(process.ExitCode == 0, log);
    }

    /// <summary>An editor plugin that opens the Character tab, chooses the character and follows its links.</summary>
    const string Check = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	print("CHARACTER FAIL ", what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func rule_cards(panel):
        	return walk(panel).filter(func(node): return node is PanelContainer and str(node.name).begins_with("Row") and str(node.name).trim_prefix("Row").is_valid_int())

        func walk(node):
        	var found = []
        	var pending = [node]
        	while not pending.is_empty():
        		var next = pending.pop_front()
        		found.append(next)
        		pending.append_array(next.get_children(true))
        	return found

        func find(root, klass, text = ""):
        	for node in walk(root):
        		if node.is_class(klass) and (text == "" or ("text" in node and node.text.contains(text))):
        			return node
        	return null

        func wait_for(root, klass, text):
        	for i in 300:
        		var node = find(root, klass, text)
        		if node != null:
        			return node
        		await get_tree().process_frame
        	return null

        func run():
        	await wait(120)
        	var main = EditorInterface.get_editor_main_screen()
        	var tab = null
        	for child in main.get_children():
        		if child.name == "Character":
        			tab = child
        	if tab == null:
        		fail("the Character tab is not in the main screen")
        		finish()
        		return
        	EditorInterface.set_main_screen_editor("Character")
        	await wait(20)
        	if not tab.is_visible_in_tree():
        		fail("the Character tab did not show")
        	var list = null
        	for i in 300:
        		for node in walk(tab):
        			if node is ItemList and node.item_count > 0:
        				list = node
        		if list != null:
        			break
        		await get_tree().process_frame
        	if list == null or list.get_item_text(0) != "__NPC__":
        		fail("the character is not listed")
        		finish()
        		return
        	list.select(0)
        	list.item_selected.emit(0)
        	var open_dialog = await wait_for(tab, "Button", "Open in Dialog")
        	if open_dialog == null:
        		fail("the conversation has no link to the Dialog tab")
        		finish()
        		return
        	if find(tab, "Label", "Kokiri Forest") == null:
        		fail("the map is not listed")
        	if find(tab, "Label", "Game words") == null:
        		fail("the line of the conversation is not shown")
        	if find(tab, "Label", "Behaviour (") == null:
        		fail("there is no behaviour section")
        	if find(tab, "Label", "Animations (") == null:
        		fail("there is no animations section")
        	var script = find(tab, "Button", "main.ts:2")
        	if script == null:
        		fail("the script that names the character is not linked")
        	else:
        		script.pressed.emit()
        		await wait(10)
        		var scripts = null
        		for child in main.get_children():
        			if child.has_method("OpenScript"):
        				scripts = child
        		var code = find(scripts, "CodeEdit")
        		if code == null or not code.text.contains("actors.on"):
        			fail("the Scripts tab did not open the script")
        		elif code.get_caret_line() != 1:
        			fail("the Scripts tab did not go to the line: %d" % code.get_caret_line())
        	open_dialog.pressed.emit()
        	await wait(30)
        	var dialog = null
        	for child in main.get_children():
        		if child.has_method("OpenFlow"):
        			dialog = child
        	if dialog == null or not dialog.is_visible_in_tree():
        		fail("the Dialog tab did not show")
        	elif find(dialog, "Label", "__NPC__") == null:
        		fail("the Dialog tab did not open the conversation")
        	# A constant of the actor's own event tree is changed and kept in the project.
        	var fold = await wait_for(tab, "Button", "T.event.root.ainb")
        	if fold == null:
        		fail("the event tree is not listed")
        	else:
        		fold.pressed.emit()
        		await wait(5)
        		var constants = await wait_for(tab, "Label", "Change this tree")
        		if constants == null:
        			fail("the constants are not offered")
        		else:
        			var rows = null
        			for node in walk(tab):
        				if node is ItemList and node.item_count > 0 and node.get_item_text(0).contains("Count"):
        					rows = node
        			if rows == null:
        				fail("the constants are not listed")
        			else:
        				rows.select(0)
        				rows.item_selected.emit(0)
        				var box = find(tab, "LineEdit", "")
        				for node in walk(tab):
        					if node is LineEdit and node.placeholder_text == "A int":
        						box = node
        				box.text = "9"
        				find(tab, "Button", "Change").pressed.emit()
        				await wait(5)
        				var kept = "__PROJECT__/mod/characters/__NPC__.edit.json"
        				if not FileAccess.file_exists(kept) or not FileAccess.get_file_as_string(kept).contains('"value": "9"'):
        					fail("the change was not kept in the project: " + kept)
        	# A flag the tree sets can be reacted to: the button makes a script of its own and shows it in the Scripts tab.
        	var react = find(tab, "Button", "React in a script")
        	if react == null:
        		fail("the flag has no React in a script button")
        	else:
        		react.pressed.emit()
        		await wait(20)
        		var hook = "__PROJECT__/mod/src/hook-Shop_Flag.ts"
        		if not FileAccess.file_exists(hook) or not FileAccess.get_file_as_string(hook).contains("flagChanged.on"):
        			fail("the hook script was not made: " + hook)
        		var entry = FileAccess.get_file_as_string("__PROJECT__/mod/src/main.ts")
        		if not entry.contains('import "./hook-Shop_Flag.ts";') or not entry.contains("// first"):
        			fail("main.ts does not import the hook, or lost its own text")
        		var shown = null
        		for child in main.get_children():
        			if child.has_method("OpenScript"):
        				shown = child
        		var editor = find(shown, "CodeEdit")
        		if editor == null or not editor.text.contains("Shop_Flag"):
        			fail("the Scripts tab did not show the hook")
        		# A second press changes nothing.
        		var before = FileAccess.get_file_as_string(hook)
        		react.pressed.emit()
        		await wait(5)
        		if FileAccess.get_file_as_string(hook) != before:
        			fail("a second press changed the hook")
        	# Blocks: React with a block adds a sentence row, and a word is changed where it is read.
        	EditorInterface.set_main_screen_editor("Character")
        	await wait(5)
        	var block = find(tab, "Button", "React with a block")
        	if block == null:
        		fail("the flag has no React with a block button")
        	else:
        		block.pressed.emit()
        		await wait(10)
        		if find(tab, "Button", "Blocks") != null:
        			fail("the Character tab still has a Blocks button")
        		var scripts_tab = null
        		for child in main.get_children():
        			if child.has_method("AddBlock"):
        				scripts_tab = child
        		var panel = null
        		for node in walk(scripts_tab):
        			if node is HSplitContainer and node.name == "Blocks":
        				panel = node
        		var row = null
        		if panel != null:
        			for node in walk(panel):
        				if node is PanelContainer and node.name == "Row1":
        					row = node
        		if panel == null or not panel.is_visible_in_tree() or row == null:
        			fail("the Blocks list did not show a row for the flag")
        		else:
        			var generated = "__PROJECT__/mod/src/blocks-main.generated.ts"
        			var code = FileAccess.get_file_as_string(generated) if FileAccess.file_exists(generated) else ""
        			if not code.contains('when("Shop_Flag"'):
        				fail("the blocks made no code for the flag: " + code)
        			if not FileAccess.get_file_as_string("__PROJECT__/mod/src/main.ts").contains('import "./blocks-main.generated.ts";'):
        				fail("main.ts does not import the generated blocks")
        			var shown = null
        			for node in walk(panel):
        				if node is CodeEdit:
        					shown = node
        			if shown == null or not shown.text.contains('when("Shop_Flag"') or shown.text.contains("flagChanged.on"):
        				fail("the code is not shown beside the blocks")
        			var edits = {}
        			for node in walk(row):
        				if node is LineEdit:
        					edits[node.placeholder_text] = node
        			var op = null
        			for node in walk(row):
        				if node is OptionButton and node.item_count == 9 and node.get_item_text(0) == "has any value":
        					op = node
        			op.select(1)
        			op.item_selected.emit(1)
        			edits["number"].text = "5"
        			edits["number"].text_submitted.emit("5")
        			edits["what the line says"].text = "item {value}"
        			edits["what the line says"].text_submitted.emit("item {value}")
        			await wait(5)
        			code = FileAccess.get_file_as_string(generated)
        			if not code.contains("if (e.value > 5)") or not code.contains("item ${e.value}"):
        				fail("changing the words did not change the code: " + code)
        			if not shown.text.contains("if (e.value > 5)"):
        				fail("the code beside the blocks did not follow")
        			if not FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains('"gt"'):
        				fail("the block file did not keep the change")
        			# The design language: a named card with a badge, rows When/If/Then, the footer.
        			var title = row.find_child("CardName", true, false)
        			if title == null or title.placeholder_text != "Shop_Flag":
        				fail("the card has no name field that defaults to its flag")
        			else:
        				title.text = "Log the shop"
        				title.text_submitted.emit("Log the shop")
        				await wait(5)
        				if not FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains('"name": "Log the shop"'):
        					fail("the rule's name was not kept in the block file")
        				if not FileAccess.get_file_as_string(generated).contains("Row 1, Log the shop:"):
        					fail("the rule's name is not in the code")
        			var badge = row.find_child("Badge", true, false)
        			if badge == null or find(badge, "Label", "Proven") == null:
        				fail("the card shows no Proven badge")
        			for word in ["When", "If", "Then"]:
        				if row.find_child(word, true, false) == null:
        					fail("the card has no " + word + " row")
        			# A flag's rule compares one thing, the new value: a word, not a list of copies of it.
        			if row.find_child("NewValue", true, false) == null:
        				fail("the If row does not say the new value")
        			for node in walk(row):
        				if node is OptionButton and node.item_count > 0 and node.get_item_text(0) == "the new value":
        					fail("the new value is a list of %d" % node.item_count)
        			for action in ["Up", "Down", "Delete"]:
        				if row.find_child(action, true, false) == null:
        					fail("the card header has no " + action + " button")
        			var footer = panel.find_child("Footer", true, false)
        			if footer == null or find(footer, "Label", "Autosaved") == null:
        				fail("the footer does not say Autosaved")
        			if footer == null or find(footer, "Button", "Convert to script") == null:
        				fail("the footer has no Convert to script button")
        			if find(panel, "Button", "Add a row") == null:
        				fail("the panel has no primary Add a row button")
        			if find(panel, "Label", "Blocks of your mod") == null:
        				fail("the panel has no title")
        			# A word that is not complete shows an error on its row and is left out of the code.
        			edits["number"].text = "many"
        			edits["number"].text_submitted.emit("many")
        			await wait(5)
        			var said = false
        			for node in walk(row):
        				if node is Label and node.visible and node.text.contains("not a number"):
        					said = true
        			if not said:
        				fail("the incomplete row shows no error")
        			if FileAccess.get_file_as_string(generated).contains("many"):
        				fail("an incomplete row was written into the code")
        			# Undo takes the change back.
        			var undo = panel.find_child("Undo", true, false)
        			if undo == null or not (undo is Button) or undo.text != "":
        				fail("the Undo icon button is missing")
        			else:
        				undo.pressed.emit()
        			await wait(5)
        			if not FileAccess.get_file_as_string(generated).contains("if (e.value > 5)"):
        				fail("undo did not bring the last complete row back")
        			if not "state.read" in FileAccess.get_file_as_string("__PROJECT__/mod/.scripts.json"):
        				fail("state.read was not ticked for the blocks")
        			# The flag box is a searchable list of the game's flags, and a name outside it is a warning, not an error.
        			var rebuilt = null
        			for node in walk(panel):
        				if node is PanelContainer and node.name == "Row1":
        					rebuilt = node
        			var flag_box = null
        			for node in walk(rebuilt):
        				if node is LineEdit and node.placeholder_text == "flag name":
        					flag_box = node
        			var flag_list = null
        			for tries in 200:
        				flag_box.text = "PlayerStatus"
        				flag_box.text_changed.emit("PlayerStatus")
        				await wait(3)
        				for node in walk(flag_box):
        					if node is ItemList:
        						flag_list = node
        				if flag_list != null and flag_list.item_count > 0:
        					break
        			if flag_list == null or flag_list.item_count == 0:
        				fail("typing in the flag box offered no flags")
        			else:
        				if not flag_list.get_item_text(0).begins_with("PlayerStatus."):
        					fail("the flag list is not filtered by what was typed: " + flag_list.get_item_text(0))
        				if not flag_list.get_item_text(0).contains("PlayerStatus]") and not flag_list.get_item_text(0).contains("· PlayerStatus"):
        					fail("a flag in the list does not say where it comes from: " + flag_list.get_item_text(0))
        				flag_list.item_selected.emit(0)
        				await wait(5)
        				if not flag_box.text.begins_with("PlayerStatus."):
        					fail("choosing a flag did not fill the box")
        				if not FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains("PlayerStatus."):
        					fail("the chosen flag was not kept in the block file")
        			# Typing a letter at a time (insert_text_at_caret is what a key press does): the box keeps the focus while the list shows and narrows on every letter.
        			flag_box.text = ""
        			flag_box.grab_focus()
        			await wait(3)
        			var overlay = flag_list.get_parent()
        			var narrowed = 9999
        			for ch in "PlayerStatus.Cu":
        				flag_box.insert_text_at_caret(ch)
        				flag_box.text_changed.emit(flag_box.text)
        				await wait(2)
        				if not flag_box.has_focus():
        					fail("the flag box lost the focus after typing " + ch)
        					break
        				if flag_list.item_count > narrowed:
        					fail("the list grew when a letter was added: " + ch)
        				narrowed = flag_list.item_count
        			if flag_box.text != "PlayerStatus.Cu":
        				fail("the letters typed one after another did not all arrive: " + flag_box.text)
        			if flag_list.item_count != 1 or not flag_list.get_item_text(0).begins_with("PlayerStatus.CurrentRupee"):
        				fail("the list did not narrow to the flag typed: %d" % flag_list.item_count)
        			if not overlay.visible:
        				fail("the list is not shown while typing")
        			# Down marks a suggestion and Enter picks it.
        			for key_code in [KEY_DOWN, KEY_ENTER]:
        				var pressed_key = InputEventKey.new()
        				pressed_key.pressed = true
        				pressed_key.keycode = key_code
        				flag_box.gui_input.emit(pressed_key)
        				await wait(2)
        			if flag_box.text != "PlayerStatus.CurrentRupee":
        				fail("Down and Enter did not pick the suggestion: " + flag_box.text)
        			if overlay.visible:
        				fail("the list stayed open after Enter picked a flag")
        			# Enter with nothing marked keeps what was typed; Escape closes the list; the box keeps the focus.
        			flag_box.text = "Typed_Name"
        			flag_box.text_changed.emit("Typed_Name")
        			flag_box.text = "Player"
        			flag_box.text_changed.emit("Player")
        			await wait(2)
        			if not overlay.visible:
        				fail("the list did not open for Player")
        			var escape_key = InputEventKey.new()
        			escape_key.pressed = true
        			escape_key.keycode = KEY_ESCAPE
        			flag_box.gui_input.emit(escape_key)
        			await wait(2)
        			if overlay.visible:
        				fail("Escape did not close the list")
        			if not flag_box.has_focus():
        				fail("Escape took the focus from the box")
        			flag_box.text = "Not_A_Real_Flag"
        			flag_box.text_submitted.emit("Not_A_Real_Flag")
        			await wait(5)
        			var warned = false
        			for node in walk(rebuilt):
        				if node is Label and node.visible and node.text.contains("Note: Not_A_Real_Flag is not among"):
        					warned = true
        			if not warned:
        				fail("a name outside the list was not warned about")
        			if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains("Not_A_Real_Flag"):
        				fail("a name outside the list was refused instead of allowed")
        			# A project flag made after the names were read (in the Flags dock) is offered at once, grouped as this mod's.
        			var made_flags = FileAccess.open("__PROJECT__/mod/flags.json", FileAccess.WRITE)
        			made_flags.store_string('{"flags":[{"name":"Block_Made_Late","kind":"bool"}]}')
        			made_flags.close()
        			flag_box.text = "Block_Made"
        			flag_box.text_changed.emit("Block_Made")
        			await wait(3)
        			var late_list = null
        			for node in walk(flag_box):
        				if node is ItemList:
        					late_list = node
        			if late_list == null or late_list.item_count != 1 or not late_list.get_item_text(0).contains("Block_Made_Late") or not late_list.get_item_text(0).contains("this mod"):
        				fail("a project flag made after the names were read was not offered")
        			# More than a log line: another action, another trigger, a condition on a flag, and a damage rule.
        			var more_row = null
        			for node in walk(panel):
        				if node is PanelContainer and node.name == "Row1":
        					more_row = node
        			var add_action = find(more_row, "Button", "Add an action")
        			var add_condition = find(more_row, "Button", "Add a condition")
        			if add_action == null or add_condition == null:
        				fail("the row has no Add an action or Add a condition button")
        			else:
        				add_action.pressed.emit()
        				await wait(5)
        				more_row = null
        				for node in walk(panel):
        					if node is PanelContainer and node.name == "Row1":
        						more_row = node
        				var kinds = []
        				for node in walk(more_row):
        					if node is OptionButton and node.item_count == __ACTIONS__ and node.get_item_text(0) == "write to the log":
        						kinds.append(node)
        				if kinds.size() != 2:
        					fail("Add an action did not add a second action: %d" % kinds.size())
        				else:
        					# A change of a value: chosen, then what it changes from the catalog's list (how many Link holds of an item).
        					kinds[1].select(1)
        					kinds[1].item_selected.emit(1)
        					await wait(5)
        					more_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							more_row = node
        					var values = null
        					for node in walk(more_row):
        						if node is OptionButton and node.visible and node.item_count == __CHANGES__ and node.get_item_text(0) == "Link's hearts":
        							values = node
        					if values == null:
        						fail("choosing change did not show the values to change")
        					else:
        						# What Link wears: put on only if he has it, given first, or taken off, which names nothing.
        						var worn_code = "__PROJECT__/mod/src/blocks-main.generated.ts"
        						for index in values.item_count:
        							if values.get_item_text(index) == "Link's shield":
        								values.select(index)
        								values.item_selected.emit(index)
        								break
        						await wait(5)
        						if not FileAccess.get_file_as_string(worn_code).contains('putOn("shield", "Weapon_Shield_Deku");') or FileAccess.get_file_as_string(worn_code).contains("items.grant"):
        							fail("changing Link's shield did not put on what he has: " + FileAccess.get_file_as_string(worn_code))
        						for step in [["put on, given if he lacks it", 'giveAndPutOn("shield", "Weapon_Shield_Deku");'], ["take off", 'takeOff("shield");'], ["put on, if he has it", 'putOn("shield", "Weapon_Shield_Deku");']]:
        							var how = null
        							for node in walk(panel):
        								if node is OptionButton and node.is_visible_in_tree() and node.item_count == 3 and node.get_item_text(0) == "put on, if he has it":
        									how = node
        							if how == null:
        								fail("a change of Link's shield has no put on / take off choice")
        								break
        							for index in how.item_count:
        								if how.get_item_text(index) == step[0]:
        									how.select(index)
        									how.item_selected.emit(index)
        									break
        							await wait(5)
        							if not FileAccess.get_file_as_string(worn_code).contains(step[1]):
        								fail("choosing " + step[0] + " did not make the call: " + FileAccess.get_file_as_string(worn_code))
        							var worn_name = null
        							for node in walk(panel):
        								if node is LineEdit and node.is_visible_in_tree() and node.placeholder_text == "what he puts on":
        									worn_name = node
        							# A row shows no code of its own, and a long name never widens the panel (which would push the preview and the docks away).
        							if worn_name != null:
        								var blocks_panel = panel.find_child("Panel", true, false)
        								var wide = blocks_panel.get_combined_minimum_size().x
        								worn_name.text = "Weapon_Shield_" + "Long".repeat(60)
        								worn_name.text_changed.emit(worn_name.text)
        								await wait(5)
        								if blocks_panel.get_combined_minimum_size().x > wide:
        									fail("a long name widens the Blocks panel: %d, was %d" % [blocks_panel.get_combined_minimum_size().x, wide])
        								worn_name.text = "Weapon_Shield_Deku"
        								worn_name.text_changed.emit(worn_name.text)
        								await wait(5)
        							if (worn_name == null) != (step[0] == "take off"):
        								fail("the box for what Link puts on is shown or hidden wrongly for " + step[0])
        							if worn_name != null and worn_name.find_child("EquipmentList", true, false) == null:
        								fail("the box for what Link puts on offers no equipment")
        						values = null
        						for node in walk(panel):
        							if node is OptionButton and node.is_visible_in_tree() and node.item_count == __CHANGES__ and node.get_item_text(0) == "Link's hearts":
        								values = node
        						for index in values.item_count:
        							if values.get_item_text(index) == "how many Link holds of":
        								values.select(index)
        								values.item_selected.emit(index)
        								break
        					await wait(5)
        					var generated_more = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        					if not generated_more.contains('giveItem("Item_Bomb", 1);'):
        						fail("choosing give an item did not make the call: " + generated_more)
        					# The give box offers the game's items, not its flags, and warns about a name the game has no item for.
        					var give_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							give_row = node
        					var give_box = null
        					for node in walk(give_row):
        						if node is LineEdit and node.visible and node.placeholder_text == "item":
        							give_box = node
        					if give_box == null or give_box.find_child("ItemList", true, false) == null or give_box.find_child("FlagList", true, false) != null:
        						fail("the give box does not offer items (or still offers flags)")
        					else:
        						give_box.text = "bomb"
        						give_box.text_changed.emit("bomb")
        						var item_list = give_box.find_child("ItemList", true, false).get_child(0)
        						if item_list.item_count != 1 or not item_list.get_item_text(0).begins_with("Item_Bomb"):
        							fail("typing in the give box did not list Item_Bomb: %d" % item_list.item_count)
        						give_box.text_submitted.emit("bomb")
        						await wait(5)
        						var item_note = false
        						for node in walk(panel):
        							if node is Label and node.visible and node.text.contains("no item called bomb") and node.text.contains("Did you mean Item_Bomb?"):
        								item_note = true
        						if not item_note:
        							fail("an item the game does not have gave no note")
        						give_box.text = "Item_Bomb"
        						give_box.text_submitted.emit("Item_Bomb")
        						await wait(5)
        						for node in walk(panel):
        							if node is Label and node.visible and node.text.contains("no item called"):
        								fail("a known item still has a note: " + node.text)
        					if not "items.grant" in FileAccess.get_file_as_string("__PROJECT__/mod/.scripts.json"):
        						fail("items.grant was not ticked for the blocks")
        					more_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							more_row = node
        					add_condition = find(more_row, "Button", "Add a condition")
        					add_condition.pressed.emit()
        					await wait(5)
        					more_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							more_row = node
        					var cond_flag = null
        					for node in walk(more_row):
        						if node is LineEdit and node.placeholder_text == "flag":
        							cond_flag = node
        					if cond_flag == null:
        						fail("Add a condition did not add a flag condition")
        					else:
        						cond_flag.text = "Other_Flag"
        						cond_flag.text_submitted.emit("Other_Flag")
        						await wait(5)
        						if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('read("Other_Flag") === 1'):
        							fail("the flag condition was not made into code")
        						# An either / or group: two map tests joined by or, then by and, then one made a test of Link's hearts, then taken away.
        						var group_row = null
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								group_row = node
        						find(group_row, "Button", "Add an either / or").pressed.emit()
        						await wait(5)
        						var with_group = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        						if not with_group.contains('(state().map === "KokiriForest_Child" || state().map === "KokiriForest_Child")'):
        							fail("the either / or group was not made into code: " + with_group)
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								group_row = node
        						var join = null
        						for node in walk(group_row):
        							if node is OptionButton and node.item_count == 2 and node.get_item_text(0) == "any of these":
        								join = node
        						if join == null:
        							fail("the group has no any / all choice")
        						else:
        							join.select(1)
        							join.item_selected.emit(1)
        							await wait(5)
        							if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('state().map === "KokiriForest_Child" && state().map === "KokiriForest_Child"'):
        								fail("choosing all of these did not join the tests with and")
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								group_row = node
        						var first_in_group = group_row.find_child("Condition2_1", true, false)
        						var subject = null
        						if first_in_group != null:
        							for node in walk(first_in_group):
        								if node is OptionButton and node.get_item_count() == __SUBJECTS__ and node.get_item_text(0) == "a flag":
        									subject = node
        						if subject == null:
        							fail("the group's first test has no subject choice")
        						else:
        							subject.select(3)
        							subject.item_selected.emit(3)
        							await wait(5)
        							if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('stat("life") >= 12 && state().map === "KokiriForest_Child"'):
        								fail("choosing Link's hearts did not change the test: " + FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts"))
        							# Link's shield is picked by the game's name from its own list; a name the game lacks gets a note.
        							for node in walk(panel):
        								if node is PanelContainer and node.name == "Row1":
        									group_row = node
        							subject = null
        							for node in walk(group_row.find_child("Condition2_1", true, false)):
        								if node is OptionButton and node.get_item_count() == __SUBJECTS__:
        									subject = node
        							for index in subject.item_count:
        								if subject.get_item_text(index) == "Link's shield":
        									subject.select(index)
        									subject.item_selected.emit(index)
        									break
        							await wait(5)
        							if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('worn("Shield") === "Weapon_Shield_Deku" && state().map'):
        								fail("choosing Link's shield did not change the test: " + FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts"))
        							for node in walk(panel):
        								if node is PanelContainer and node.name == "Row1":
        									group_row = node
        							var shield_box = null
        							for node in walk(group_row.find_child("Condition2_1", true, false)):
        								if node is LineEdit and node.visible and node.placeholder_text == "name, or none":
        									shield_box = node
        							if shield_box == null or shield_box.find_child("EquipmentList", true, false) == null:
        								fail("the shield's box does not offer shields")
        							else:
        								shield_box.text = "mirror"
        								shield_box.text_changed.emit("mirror")
        								var shield_list = shield_box.find_child("EquipmentList", true, false).get_child(0)
        								if shield_list.item_count != 1 or not shield_list.get_item_text(0).begins_with("Weapon_Shield_Mirror"):
        									fail("typing in the shield's box did not list the Mirror Shield: %d" % shield_list.item_count)
        								shield_box.text_submitted.emit("mirror")
        								await wait(5)
        								var shield_note = false
        								for node in walk(panel):
        									if node is Label and node.visible and node.text.contains("nothing called mirror") and node.text.contains("Did you mean Weapon_Shield_Mirror?"):
        										shield_note = true
        								if not shield_note:
        									fail("a shield the game does not have gave no note")
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								group_row = node
        						var group_line = group_row.find_child("Condition2", true, false)
        						group_line.find_child("RemoveCondition", true, false).pressed.emit()
        						await wait(5)
        						var without_group = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        						if without_group.contains("state().map") or without_group.contains("stat(") or not without_group.contains('read("Other_Flag") === 1'):
        							fail("taking the group away left its code, or took the flag condition with it: " + without_group)
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								more_row = node
        					var triggers = []
        					for node in walk(more_row):
        						if node is OptionButton and node.item_count == __TRIGGERS__ and node.get_item_text(0).begins_with("a game flag"):
        							triggers.append(node)
        					if triggers.size() != 1:
        						fail("the trigger choice was not found")
        					else:
        						for index in triggers[0].item_count:
        							if triggers[0].get_item_text(index) == "Link's equipment changes":
        								triggers[0].select(index)
        								triggers[0].item_selected.emit(index)
        								break
        						await wait(5)
        						if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains("items.equipmentChanged.on((e) => {"):
        							fail("choosing the equipment trigger did not change the code")
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								more_row = node
        						var worn_box = false
        						triggers = []
        						for node in walk(more_row):
        							if node is LineEdit and node.placeholder_text == "to anything" and node.find_child("EquipmentList", true, false) != null:
        								worn_box = true
        							if node is OptionButton and node.item_count == __TRIGGERS__ and node.get_item_text(0).begins_with("a game flag"):
        								triggers.append(node)
        						if not worn_box:
        							fail("the equipment trigger's box does not offer equipment")
        						# What Link blocked with is one test: a shield or Nayru's Love, from one list.
        						for index in triggers[0].item_count:
        							if triggers[0].get_item_text(index) == "Link blocks a hit":
        								triggers[0].select(index)
        								triggers[0].item_selected.emit(index)
        								break
        						await wait(5)
        						find(panel.find_child("Row1", true, false), "Button", "Add a condition").pressed.emit()
        						await wait(5)
        						var tests = null
        						var with_at = -1
        						for node in walk(panel.find_child("Row1", true, false)):
        							if node is OptionButton and node.get_item_text(0) == "what he blocked with":
        								if node.get_item_text(node.selected) != "a flag":
        									fail("a new condition does not start as a flag: " + node.get_item_text(node.selected))
        								for index in node.item_count:
        									if node.get_item_text(index) == "what he blocked with":
        										tests = node
        										with_at = index
        						if tests == null:
        							fail("Link blocks a hit has no test of what he blocked with")
        						else:
        							tests.select(with_at)
        							tests.item_selected.emit(with_at)
        							await wait(5)
        							var with_box = null
        							for node in walk(panel.find_child("Row1", true, false)):
        								if node is LineEdit and node.visible and node.placeholder_text == "shield or nayrusLove":
        									with_box = node
        							if with_box == null or with_box.find_child("EquipmentList", true, false) == null:
        								fail("the box for what he blocked with offers no list")
        							else:
        								with_box.text = "nayru"
        								with_box.text_changed.emit("nayru")
        								var with_list = with_box.find_child("EquipmentList", true, false).get_child(0)
        								if with_list.item_count != 1 or not with_list.get_item_text(0).begins_with("nayrusLove"):
        									fail("typing nayru did not list Nayru's Love: %d" % with_list.item_count)
        								with_box.text = "nayrusLove"
        								with_box.text_submitted.emit("nayrusLove")
        								await wait(5)
        								for node in walk(panel):
        									if node is Label and node.visible and node.text.contains("nothing called nayrusLove"):
        										fail("Nayru's Love gets an unknown name's note")
        						triggers = []
        						for node in walk(panel.find_child("Row1", true, false)):
        							if node is OptionButton and node.item_count == __TRIGGERS__ and node.get_item_text(0).begins_with("a game flag"):
        								triggers.append(node)
        						triggers[0].select(1)
        						triggers[0].item_selected.emit(1)
        						await wait(5)
        						var after_map = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        						if not after_map.contains("mapLoaded.on((e) => {") or after_map.contains("flagChanged"):
        							fail("choosing a map trigger did not change the code: " + after_map)
        					# A map trigger offers the game's maps, not its flags, and warns about a name the game has no map for.
        					var map_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							map_row = node
        					var map_box = null
        					for node in walk(map_row):
        						if node is LineEdit and node.placeholder_text == "any map":
        							map_box = node
        					if map_box == null or map_box.find_child("MapList", true, false) == null or map_box.find_child("FlagList", true, false) != null:
        						fail("the map box does not offer maps (or still offers flags)")
        					else:
        						map_box.text = "kokiriForest"
        						map_box.text_changed.emit("kokiriForest")
        						var map_list = map_box.find_child("MapList", true, false).get_child(0)
        						if map_list.item_count != 1 or not map_list.get_item_text(0).begins_with("KokiriForest_Child"):
        							fail("typing in the map box did not list KokiriForest_Child: %d" % map_list.item_count)
        						map_box.text_submitted.emit("kokiriForest")
        						await wait(5)
        						var map_note = false
        						for node in walk(panel):
        							if node is Label and node.visible and node.text.contains("no map called kokiriForest") and node.text.contains("Did you mean KokiriForest_Child?"):
        								map_note = true
        						if not map_note:
        							fail("a map the game does not have gave no note")
        					# A third action changes Link: rupees, decreased by 5, shown as a line of code too.
        					var link_row = null
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							link_row = node
        					find(link_row, "Button", "Add an action").pressed.emit()
        					await wait(5)
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							link_row = node
        					var third = []
        					for node in walk(link_row):
        						if node is OptionButton and node.item_count == __ACTIONS__ and node.get_item_text(0) == "write to the log":
        							third.append(node)
        					third[2].select(1)
        					third[2].item_selected.emit(1)
        					await wait(5)
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Row1":
        							link_row = node
        					var property = null
        					for node in walk(link_row):
        						if node is OptionButton and node.visible and node.item_count == __CHANGES__ and node.get_item_text(0) == "Link's hearts" and node.selected == 0:
        							property = node
        					if property == null:
        						fail("choosing change did not show the values to change")
        					else:
        						property.select(1)
        						property.item_selected.emit(1)
        						await wait(5)
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Row1":
        								link_row = node
        						var change_op = null
        						var amount = null
        						for node in walk(link_row):
        							if node is OptionButton and node.visible and node.item_count == 3 and node.get_item_text(0) == "set to":
        								change_op = node
        							if node is LineEdit and node.visible and node.placeholder_text == "rupees":
        								amount = node
        						if change_op == null or amount == null:
        							fail("the change of Link's rupees has no set / increase / decrease choice or no rupees box")
        						else:
        							change_op.select(2)
        							change_op.item_selected.emit(2)
        							amount.text = "5"
        							amount.text_submitted.emit("5")
        							await wait(5)
        							var with_link = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        							if not with_link.contains('changeLink("rupees", "sub", 5);'):
        								fail("decreasing Link's rupees did not make the call: " + with_link)
        							# A fourth action makes an actor appear: picked from the actor list, to Link's left, facing him, then at a point of a map.
        							var spawn_row = null
        							for node in walk(panel):
        								if node is PanelContainer and node.name == "Row1":
        									spawn_row = node
        							find(spawn_row, "Button", "Add an action").pressed.emit()
        							await wait(5)
        							for node in walk(panel):
        								if node is PanelContainer and node.name == "Row1":
        									spawn_row = node
        							var spawn_kinds = []
        							for node in walk(spawn_row):
        								if node is OptionButton and node.item_count == __ACTIONS__ and node.get_item_text(0) == "write to the log":
        									spawn_kinds.append(node)
        							spawn_kinds[3].select(2)
        							spawn_kinds[3].item_selected.emit(2)
        							await wait(5)
        							for node in walk(panel):
        								if node is PanelContainer and node.name == "Row1":
        									spawn_row = node
        							var actor_box = null
        							for node in walk(spawn_row):
        								if node is LineEdit and node.visible and node.placeholder_text == "actor type":
        									actor_box = node
        							if actor_box == null or actor_box.find_child("ActorList", true, false) == null:
        								fail("the spawn has no actor box with the actor list")
        							else:
        								actor_box.text = "octorok"
        								actor_box.text_changed.emit("octorok")
        								var actor_list = actor_box.find_child("ActorList", true, false).get_child(0)
        								if actor_list.item_count != 1 or not actor_list.get_item_text(0).begins_with("Enemy_Octorok"):
        									fail("typing in the actor box did not list Enemy_Octorok: %d" % actor_list.item_count)
        								actor_box.text = "Enemy_Octorok"
        								actor_box.text_submitted.emit("Enemy_Octorok")
        								await wait(5)
        								if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('spawnAt("Enemy_Octorok", () => near("front", 2, "none"));'):
        									fail("the spawn was not made into code: " + FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts"))
        								var place_row = spawn_row.find_child("Place4", true, false)
        								var side = null
        								var facing = null
        								for node in walk(place_row):
        									if node is OptionButton and node.get_item_text(0) == "in front of him":
        										side = node
        									if node is OptionButton and node.get_item_text(0) == "facing the default way":
        										facing = node
        								if side == null or facing == null:
        									fail("the spawn's place has no side or facing choice")
        								else:
        									side.select(2)
        									side.item_selected.emit(2)
        									facing.select(2)
        									facing.item_selected.emit(2)
        									await wait(5)
        									if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('spawnAt("Enemy_Octorok", () => near("left", 2, "toward"));'):
        										fail("the side and facing were not made into code: " + FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts"))
        									var kind = null
        									for node in walk(place_row):
        										if node is OptionButton and node.get_item_text(0) == "near Link":
        											kind = node
        									kind.select(1)
        									kind.item_selected.emit(1)
        									await wait(5)
        									for node in walk(panel):
        										if node is PanelContainer and node.name == "Row1":
        											spawn_row = node
        									var use = spawn_row.find_child("UseSelected", true, false)
        									if use == null:
        										fail("a point of a map has no Use the selected button")
        									else:
        										use.pressed.emit()
        										await wait(5)
        										var use_said = false
        										for node in walk(panel):
        											if node is Label and node.text.contains("Open a map's Actors scene and select a node"):
        												use_said = true
        										if not use_said:
        											fail("Use the selected with nothing selected said nothing")
        										var picked_note = false
        										for node in walk(panel):
        											if node is Label and node.visible and node.text.contains("ick the point: select a node"):
        												picked_note = true
        										if not picked_note:
        											fail("a point not picked yet does not say so")
        			var add_rule = find(panel, "Button", "Add a damage rule")
        			if add_rule == null:
        				fail("the panel has no Add a damage rule button")
        			else:
        				add_rule.pressed.emit()
        				await wait(5)
        				var rule_card = null
        				for node in walk(panel):
        					if node is PanelContainer and node.name == "Rule1":
        						rule_card = node
        				if rule_card == null:
        					fail("a damage rule card was not drawn")
        				else:
        					var from_box = null
        					var scale_box = null
        					for node in walk(rule_card):
        						if node is LineEdit and node.placeholder_text == "from any type":
        							from_box = node
        						if node is LineEdit and node.placeholder_text == "multiply by":
        							scale_box = node
        					scale_box.text = "4"
        					scale_box.text_submitted.emit("4")
        					from_box.text = "Enemy_Octorok"
        					from_box.text_submitted.emit("Enemy_Octorok")
        					await wait(5)
        					var with_rule = FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts")
        					if not with_rule.contains("damageTaken.add({") or not with_rule.contains('source: { owner: "Enemy_Octorok" }') or not with_rule.contains("scale: 4,"):
        						fail("the damage rule was not made into code: " + with_rule)
        					if not FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains('"rules"'):
        						fail("the block file did not keep the damage rule")
        					if rule_card.find_child("Badge", true, false) == null:
        						fail("the damage rule has no badge")
        					rule_card.find_child("Copy", true, false).pressed.emit()
        					await wait(5)
        					if FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").count("damageTaken.add({") != 2:
        						fail("the damage rule was not duplicated")
        					panel.find_child("Undo", true, false).pressed.emit()
        					await wait(5)
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Rule1":
        							rule_card = node
        					# What a hit was dealt with offers Link's items by name, before the game's kinds of damage.
        					var dealt_box = null
        					for node in walk(rule_card):
        						if node is LineEdit and node.placeholder_text == "from any type":
        							node.text = ""
        							node.text_submitted.emit("")
        					await wait(5)
        					for node in walk(panel):
        						if node is LineEdit and node.placeholder_text == "with anything":
        							dealt_box = node
        					dealt_box.text = "master"
        					dealt_box.text_changed.emit("master")
        					var dealt_list = dealt_box.find_child("WithList", true, false).get_child(0)
        					if dealt_list.item_count < 1 or not dealt_list.get_item_text(0).begins_with("Weapon_Sword_Master"):
        						fail("the Master Sword is not offered for a hit: %d" % dealt_list.item_count)
        					else:
        						dealt_list.item_selected.emit(0)
        						await wait(5)
        						if not FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains('onlyWhile(() => worn("Weapon") === "Weapon_Sword_Master"'):
        							fail("the rule is not for the Master Sword: " + FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts"))
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Rule1":
        							rule_card = node
        					var remove_rule = rule_card.find_child("Delete", true, false)
        					remove_rule.pressed.emit()
        					await wait(5)
        					if FileAccess.get_file_as_string("__PROJECT__/mod/src/blocks-main.generated.ts").contains("damageTaken"):
        						fail("deleting the damage rule left its code")
        			# A load-time change: its card checks the actor against the game's data (the fixture's Octorok pack is empty).
        			var add_tuning = find(panel, "Button", "Add a load-time change")
        			if add_tuning == null:
        				fail("the panel has no Add a load-time change button")
        			else:
        				add_tuning.pressed.emit()
        				await wait(5)
        				var tuning_card = null
        				for node in walk(panel):
        					if node is PanelContainer and node.name == "Tuning1":
        						tuning_card = node
        				if tuning_card == null:
        					fail("a load-time change card was not drawn")
        				else:
        					var kept = FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json")
        					if not kept.contains('"tunings"') or not kept.contains('"max-health"'):
        						fail("the block file did not keep the load-time change: " + kept)
        					var said_missing = false
        					for node in walk(tuning_card):
        						if node is Label and node.visible and node.text.contains("Enemy_Octorok has no life component"):
        							said_missing = true
        					if not said_missing:
        						fail("the load-time change of an actor with no life did not say so")
        					var tuned = tuning_card.find_child("TuningProperty", true, false)
        					if tuned == null or tuned.item_count != 5 or tuned.get_item_text(0) != "most health":
        						fail("the load-time change does not offer the five properties")
        					else:
        						tuned.select(4)
        						tuned.item_selected.emit(4)
        						await wait(5)
        						for node in walk(panel):
        							if node is PanelContainer and node.name == "Tuning1":
        								tuning_card = node
        						var weapon = tuning_card.find_child("TuningWeapon", true, false)
        						if weapon == null or not weapon.visible:
        							fail("damage taken from shows no weapon")
        						if not FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains('"damage-from"'):
        							fail("choosing damage taken from was not kept")
        					tuning_card.find_child("Copy", true, false).pressed.emit()
        					await wait(5)
        					if FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").count('"damage-from"') != 2:
        						fail("the load-time change was not duplicated")
        					panel.find_child("Undo", true, false).pressed.emit()
        					await wait(5)
        					for node in walk(panel):
        						if node is PanelContainer and node.name == "Tuning1":
        							tuning_card = node
        					var remove_tuning = tuning_card.find_child("Delete", true, false)
        					remove_tuning.pressed.emit()
        					await wait(5)
        					if FileAccess.get_file_as_string("__PROJECT__/mod/.blocks/main.json").contains('"damage-from"'):
        						fail("deleting the load-time change left it in the file")
        			# A function: added, copied under a name of its own, kept in the library, renamed where it is run, and every line copied.
        			var add_function = panel.find_child("AddFunction", true, false)
        			var cards_before = rule_cards(panel).size()
        			add_function.pressed.emit()
        			await wait(5)
        			var cards = rule_cards(panel)
        			if cards.size() != cards_before + 1:
        				fail("Add a function drew no card")
        			else:
        				var function_card = cards[cards_before]
        				var script_path = "__PROJECT__/mod/src/blocks-main.generated.ts"
        				if not FileAccess.get_file_as_string(script_path).contains("function myFunction() {"):
        					fail("the new function is not in the code")
        				function_card.find_child("CopyAction", true, false).pressed.emit()
        				await wait(5)
        				if FileAccess.get_file_as_string(script_path).count("the function ran") < 2:
        					fail("the action was not duplicated: " + FileAccess.get_file_as_string(script_path))
        				find(rule_cards(panel)[cards_before], "Button", "Add a condition").pressed.emit()
        				await wait(5)
        				rule_cards(panel)[cards_before].find_child("CopyCondition", true, false).pressed.emit()
        				await wait(5)
        				var copies = walk(rule_cards(panel)[cards_before]).filter(func(node): return str(node.name).begins_with("CopyCondition"))
        				if copies.size() != 2:
        					fail("the condition was not duplicated: %d" % copies.size())
        				for step in 2:
        					panel.find_child("Undo", true, false).pressed.emit()
        					await wait(5)
        				rule_cards(panel)[cards_before].find_child("Keep", true, false).pressed.emit()
        				await wait(5)
        				if not FileAccess.get_file_as_string("__LIBRARY__").contains("my function"):
        					fail("the star did not keep the function in the library")
        				rule_cards(panel)[cards_before].find_child("Copy", true, false).pressed.emit()
        				await wait(5)
        				var copied = rule_cards(panel)
        				if copied.size() != cards_before + 2 or not FileAccess.get_file_as_string(script_path).contains("function myFunction2() {"):
        					fail("the function was not duplicated under its own name")
        				# The copy runs the first, whose new name it then says.
        				var function_kind = null
        				for node in walk(copied[cards_before + 1]):
        					if node is OptionButton and node.item_count > 0 and node.get_item_text(0) == "write to the log":
        						function_kind = node
        						break
        				if function_kind == null:
        					fail("no action offers to run a function")
        				else:
        					function_kind.select(__RUN__)
        					function_kind.item_selected.emit(__RUN__)
        					await wait(5)
        					var run_box = null
        					for node in walk(rule_cards(panel)[cards_before + 1]):
        						if node is LineEdit and node.visible and node.placeholder_text == "function's name" and node.text == "":
        							run_box = node
        					if run_box == null:
        						fail("running a function has no box for its name")
        					else:
        						run_box.text = "my function"
        						run_box.text_submitted.emit("my function")
        						await wait(5)
        						if not FileAccess.get_file_as_string(script_path).contains("  myFunction();"):
        							fail("the function is not run: " + FileAccess.get_file_as_string(script_path))
        						for node in walk(rule_cards(panel)[cards_before]):
        							if node is LineEdit and node.text == "my function":
        								node.text = "greet"
        								node.text_submitted.emit("greet")
        								break
        						await wait(5)
        						if run_box.text != "greet" or not FileAccess.get_file_as_string(script_path).contains("  greet();"):
        							fail("a function given another name is not run under it: " + run_box.text)
        				# An input: added to "greet", used in its log line, given a value where it is run, then called something else.
        				rule_cards(panel)[cards_before].find_child("AddInput", true, false).pressed.emit()
        				await wait(5)
        				var greet = rule_cards(panel)[cards_before]
        				var runner = rule_cards(panel)[cards_before + 1]
        				var given_box = runner.find_child("Given", true, false)
        				var log_box = null
        				var input_box = null
        				for node in walk(greet):
        					if log_box == null and node is LineEdit and node.visible and node.placeholder_text == "what the line says":
        						log_box = node
        					if node is LineEdit and node.placeholder_text == "input's name":
        						input_box = node
        				if given_box == null or input_box == null or input_box.text != "amount":
        					fail("Add an input drew no box for it on the function or where it is run")
        				else:
        					log_box.text = "greeted {amount} times"
        					log_box.text_submitted.emit(log_box.text)
        					given_box.text = "7"
        					given_box.text_submitted.emit("7")
        					await wait(5)
        					var with_input = FileAccess.get_file_as_string(script_path)
        					if not with_input.contains('greet("7");') or not with_input.contains("greeted ${amount} times"):
        						fail("the input is not in the code: " + with_input)
        					input_box.text = "times"
        					input_box.text_submitted.emit("times")
        					await wait(5)
        					with_input = FileAccess.get_file_as_string(script_path)
        					var given_now = runner.find_child("Given", true, false)
        					if log_box.text != "greeted {times} times" or not with_input.contains("function greet(times:") or not with_input.contains('greet("7");') or given_now.text != "7":
        						fail("an input given another name is not called that everywhere: " + log_box.text + with_input)
        				# A value read when it runs: offered in the box, picked from its list.
        				var live_box = rule_cards(panel)[cards_before + 1].find_child("Given", true, false)
        				if live_box != null:
        					live_box.text = "{hea"
        					live_box.text_changed.emit(live_box.text)
        					await wait(5)
        					var live_list = live_box.find_child("GivenList", true, false).get_child(0)
        					if live_list.item_count != 1 or not live_list.get_item_text(0).begins_with("{hearts}"):
        						fail("the box does not offer Link's hearts then: %d" % live_list.item_count)
        					else:
        						live_list.item_selected.emit(0)
        						await wait(5)
        						if not FileAccess.get_file_as_string(script_path).contains('greet(stat("life") / 4);'):
        							fail("the value read then is not given: " + FileAccess.get_file_as_string(script_path))
        				var library_menu = panel.find_child("Library", true, false)
        				library_menu.about_to_popup.emit()
        				if library_menu.get_popup().get_item_text(0) != "Add my function":
        					fail("the library does not offer the kept function: " + library_menu.get_popup().get_item_text(0))
        				else:
        					library_menu.get_popup().id_pressed.emit(0)
        					await wait(5)
        					if rule_cards(panel).size() != cards_before + 3 or not FileAccess.get_file_as_string(script_path).contains("function myFunction() {"):
        						fail("the library's function was not added to the mod")
        			# The palette from the API has its Preview toggle, on by default.
        			var toggle = find(panel, "CheckButton", "Show Preview blocks")
        			if toggle == null or not toggle.button_pressed:
        				fail("the Show Preview blocks toggle is missing or off")
        	# Playing a clip is the editor's own panel: the model scene opens with its AnimationPlayer selected.
        	var scene = "res://models/__NPC__/__NPC__.tscn"
        	if not FileAccess.file_exists(scene):
        		fail("the project made no model scene: " + scene)
        	else:
        		# The clips are a file beside the scene, which does not name them.
        		var game_clips = AnimationLibrary.new()
        		game_clips.add_animation("Wait", Animation.new())
        		game_clips.add_animation("Walk", Animation.new())
        		ResourceSaver.save(game_clips, "res://models/__NPC__/animations.res")
        		var lines = Array(FileAccess.get_file_as_string(scene).split("\n")).filter(func(line): return not line.begins_with("libraries/"))
        		var rewritten = FileAccess.open(scene, FileAccess.WRITE)
        		rewritten.store_string("\n".join(lines))
        		rewritten.close()
        		tab.call("Preview", scene, "Walk")
        		await wait(30)
        		var root = EditorInterface.get_edited_scene_root()
        		if root == null or root.scene_file_path != scene:
        			fail("the model scene was not opened")
        		else:
        			var chosen = EditorInterface.get_selection().get_selected_nodes()
        			if chosen.is_empty() or not (chosen[0] is AnimationPlayer):
        				fail("the AnimationPlayer was not selected")
        			else:
        				if not chosen[0].has_animation("Wait") or chosen[0].assigned_animation != "Walk":
        					fail("the model scene does not show the game's clips")
        				EditorInterface.save_scene()
        				await wait(10)
        				if FileAccess.get_file_as_string(scene).contains("animations.res"):
        					fail("saving the model scene wrote the game's clips into it")
        				if not chosen[0].has_animation("Wait") or chosen[0].assigned_animation != "Walk":
        					fail("the game's clips were gone after a save")
        	if tab.get_class() == "":
        		fail("unreachable")
        	finish()

        func finish():
        	print("CHARACTER done")
        	get_tree().quit()
        """;
}
