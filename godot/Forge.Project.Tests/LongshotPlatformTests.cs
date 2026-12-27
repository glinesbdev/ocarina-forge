using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's export in Godot's own Project > Export, on its command line and by the button beside the play buttons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class LongshotPlatformTests : IDisposable
{
    const string Forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
    const string Mod = "me/window-test";

    /// <summary>Another preset of the author's, as Godot writes one.</summary>
    const string Other = """
        [preset.0]

        name="Mine"
        platform="Linux"
        dedicated_server=false
        custom_features=""
        export_filter="all_resources"
        include_filter=""
        exclude_filter=""
        export_path="game.x86_64"

        [preset.0.options]

        ssh_remote_deploy/run_script="#!/usr/bin/env bash
        [preset.1]"

        """;

    readonly TempFolder _root = new("forge-window");
    string Project => Path.Combine(_root.Path, "project");
    string Dump => Path.Combine(_root.Path, "dump");
    string Preset => ExportPreset.PathOf(Project);

    public void Dispose() => _root.Dispose();

    void Make()
    {
        Assert.Equal(0, GodotRun.Forge("new", SyntheticDump.Write(Dump), Project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        Directory.CreateDirectory(ModScripts.Path(Project));
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "main.ts"), "export {};\n");
        var request = ManifestStore.LoadRequest(Project);
        request.RemoveActors = true;
        request.CopyCollision = true;
        ManifestStore.SaveRequest(Project, request);
    }

    async Task<T> With<T>(string script, Func<Task<T>> run)
    {
        GodotRun.AddPlugin(Project, "export_check", script);
        string shell = Path.Combine(Project, "project.godot"), settings = File.ReadAllText(shell);
        Assert.Contains(Forge, settings);
        File.WriteAllText(shell, settings.Replace(Forge, Forge + ", \"res://addons/export_check/plugin.cfg\""));
        try { return await run(); }
        finally { File.WriteAllText(shell, settings); }
    }

    [GodotFact]
    public async Task HeadlessEditorExportsFromGodotsOwnWindow()
    {
        Make();
        File.WriteAllText(Preset, Other);
        string first = Path.Combine(_root.Path, "first", "mods"), second = Path.Combine(_root.Path, "second", "mods");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);

        await With(Window.Replace("FIRST", first.Replace('\\', '/')).Replace("SECOND", second.Replace('\\', '/'))
            .Replace("ROOT", _root.Path.Replace('\\', '/')).Replace("DUMP", Dump.Replace('\\', '/')),
            () => GodotRun.Checks(Project, "EXPORT", settings: Path.Combine(_root.Path, "settings")));

        // What goes with the project to others names no folder of this computer. The other preset is as it was.
        string presets = File.ReadAllText(Preset);
        Assert.DoesNotContain("forge-window", presets);
        Assert.Contains("run_script=\"#!/usr/bin/env bash\n[preset.1]\"", presets);
        Assert.Equal(Mod, ExportPreset.Read(Project)!.Id);
        Assert.False(File.Exists(Path.Combine(Project, "game.x86_64")));

        // An older Forge finds the same in the project's own file.
        var request = ManifestStore.LoadRequest(Project);
        Assert.Equal((true, true), (request.RemoveActors, request.CopyCollision));
        Assert.Equal(Path.GetFullPath(second), Path.GetFullPath(request.ModsFolder));

        // The preset's command line writes the same files, into the folder kept on this computer or the one it is given.
        var made = Files(Path.Combine(second, "window-test"));
        Assert.NotEmpty(made);
        Assert.Equal(made, Files(Path.Combine(first, "window-test")));
        Directory.Delete(Path.Combine(second, "window-test"), true);
        await Command(0, ExportPreset.Platform);
        Assert.Equal(made, Files(Path.Combine(second, "window-test")));
        string third = Path.Combine(_root.Path, "third", "mods");
        await Command(0, ExportPreset.Platform, third);
        Assert.Equal(made, Files(Path.Combine(third, "window-test")));
        await Command(0, ExportPreset.Platform, Path.Combine(_root.Path, "one.lsmod"));
        Assert.True(File.Exists(Path.Combine(_root.Path, "one.lsmod")));
        Assert.Equal(presets, File.ReadAllText(Preset));

        // So does the older command, by the preset's own ID.
        string fourth = Path.Combine(_root.Path, "fourth", "mods");
        await GodotRun.Passes(Project, "--", "--export-longshot", fourth);
        Assert.Equal(made, Files(Path.Combine(fourth, "window-test")));

        // What stops an export is said, and the command fails.
        Assert.Contains("not named mods", await Command(1, ExportPreset.Platform, Path.Combine(_root.Path, "elsewhere", "mod.toml")));
        File.WriteAllText(Preset, presets.Replace($"\"{Mod}\"", "\"no owner\""));
        Assert.Contains("Enter a mod ID", await Command(1, ExportPreset.Platform, third));
    }

    /// <summary>Build pressed while Godot is open: the add-on's scripts are put in again, on the nodes and platform that are there.</summary>
    [GodotFact]
    public async Task HeadlessEditorStillExportsAfterARebuild()
    {
        Make();
        string mods = Path.Combine(_root.Path, "own", "mods");
        Directory.CreateDirectory(mods);
        var request = ManifestStore.LoadRequest(Project);
        request.ModsFolder = mods;
        ManifestStore.SaveRequest(Project, request);

        var (_, log) = await With(Rebuild.Replace("MODS", mods.Replace('\\', '/')), () => GodotRun.Editor(Project));

        Assert.True(log.Contains("REBUILD done") && !log.Contains("REBUILD FAIL") && !log.Contains("SCRIPT ERROR"), log);
        // Other parts of the add-on do have errors after a rebuild, so only those of the export are looked for.
        string mine = string.Concat(Regex.Split(log, "(?=(?:ERROR|WARNING): )").Where(part => part.StartsWith("ERROR", StringComparison.Ordinal)
            && new[] { "LongshotPlatform", "LongshotExportWindow", "OcarinaPlugin.Export", "EditorExportPlatformExtension", "ExportAgain",
                "OpenExport" }.Any(part.Contains)));
        Assert.True(mine.Length == 0, mine);
    }

    async Task<string> Command(int code, params string[] arguments)
    {
        var (ended, output) = await GodotRun.Export(Project, Path.Combine(_root.Path, "settings"), arguments);
        Assert.True((ended != 0) == (code != 0), output);
        return output;
    }

    static List<(string, string)> Files(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(file => (Path.GetRelativePath(folder, file), Convert.ToHexString(File.ReadAllBytes(file))))];

    /// <summary>
    /// The way a modder goes: the dock's button, the window with the preset made of the project's settings, what it says of a
    /// wrong ID and a missing dump, an export to each of two folders, and one more by the button beside the play buttons.
    /// </summary>
    const string Window = """
        @tool
        extends EditorPlugin

        var failed = false
        var dialog: Window

        func _enter_tree():
        	run.call_deferred()

        func fail(what):
        	failed = true
        	print("EXPORT FAIL ", what)

        func expect(what, holds):
        	if not holds:
        		fail(what)

        func wait(frames):
        	for i in frames:
        		await get_tree().process_frame

        func all(node, type):
        	return node.find_children("*", type, true, false)

        func button(text):
        	for found in all(dialog, "Button"):
        		if found.text == text:
        			return found
        	fail("no button " + text)

        # All that the window says in red or yellow.
        func said():
        	var words = ""
        	for type in ["Label", "RichTextLabel"]:
        		for found in all(dialog, type):
        			if found.is_visible_in_tree():
        				words += (found.get_parsed_text() if found is RichTextLabel else found.text) + "\n"
        	return words

        func option(key):
        	for found in all(all(dialog, "TabContainer")[0], "EditorProperty"):
        		if found.get_edited_property() == key:
        			return found
        	fail("no option " + key)

        func files():
        	for found in all(dialog, "EditorFileDialog"):
        		if found.visible:
        			return found

        func choose(path):
        	button("Export Project...").pressed.emit()
        	await wait(5)
        	var chooser = files()
        	if chooser == null:
        		fail("no file dialog")
        		return
        	print("EXPORT chooser ", chooser.title, " ", chooser.current_path)
        	chooser.hide()
        	chooser.file_selected.emit(path)
        	await wait(10)

        func toasts():
        	var words = ""
        	for found in all(EditorInterface.get_editor_toaster(), "Label"):
        		words += found.text + "\n"
        	return words

        func run():
        	await wait(120)
        	var root = get_tree().root
        	# (what Godot asks at its first start)
        	for found in all(root, "AcceptDialog"):
        		found.hide()
        	var dock = EditorInterface.get_base_control().find_child("OpenExport", true, false)
        	expect("the dock's button is not there", dock != null)
        	dock.pressed.emit()
        	await wait(10)
        	dialog = all(root, "ProjectExportDialog")[0]
        	expect("the window did not open", dialog.visible)
        	var preset = dialog.get_current_preset()
        	expect("the preset is not chosen", preset.get_preset_name() == "Longshot Mod")
        	expect("the made ID is %s" % preset.get("mod/id"), preset.get("mod/id") == "local/project")
        	expect("the project's settings are not in it", preset.get("maps/remove_deleted_actors") and preset.get("maps/copy_baked_collision"))
        	expect("the path is " + preset.get_export_path(), preset.get_export_path() == "mod.toml")

        	# What is for games is out of sight, and back for a preset of another platform.
        	var tabs = all(dialog, "TabContainer")[0]
        	var list = all(dialog, "ItemList")[0]
        	expect("a section for games shows", tabs.is_tab_hidden(1) and tabs.is_tab_hidden(tabs.get_tab_count() - 1) and not tabs.is_tab_hidden(0))
        	expect("PCK/ZIP shows", not dialog.get_ok_button().visible)
        	var path = all(dialog, "EditorPropertyPath").filter(func(row): return row.get_edited_property() == "export_path")
        	expect("the export path shows", path.size() == 1 and not path[0].is_visible_in_tree())
        	list.select(0)
        	list.item_selected.emit(0)
        	await wait(5)
        	expect("the other preset is not whole", not tabs.is_tab_hidden(1) and dialog.get_ok_button().visible and path[0].is_visible_in_tree())
        	list.select(1)
        	list.item_selected.emit(1)
        	await wait(5)
        	expect("the preset is not tidied again", tabs.is_tab_hidden(1))
        	var row = option("maps/remove_deleted_actors")
        	expect("no words for an option: " + row.tooltip_text, "taken out of the game" in row.tooltip_text)

        	# What stops an export is there before anything is written.
        	var export = button("Export Project...")
        	expect("a good preset is stopped: " + said(), not export.disabled)
        	expect("the missing folder is not named: " + said(), "Choose Longshot's mods folder" in said())
        	preset.set("mod/id", "wrong")
        	list.item_selected.emit(1)
        	await wait(5)
        	expect("a wrong ID is not said: " + said(), export.disabled and "Enter a mod ID" in said())
        	preset.set("mod/id", "me/window-test")
        	DirAccess.rename_absolute("DUMP", "DUMP-away")
        	list.item_selected.emit(1)
        	await wait(5)
        	expect("a missing dump is not said: " + said(), export.disabled and "the dump folder is not there" in said())
        	DirAccess.rename_absolute("DUMP-away", "DUMP")
        	list.item_selected.emit(1)
        	await wait(5)

        	# The button beside the play buttons has no folder yet, so it says what to choose.
        	var again = EditorInterface.get_base_control().find_child("ExportAgain", true, false)
        	expect("the button is not beside the play buttons", again.get_parent().get_child(again.get_index() - 1).get_class() == "EditorRunBar")
        	again.pressed.emit()
        	await wait(5)
        	expect("the missing folder is not in a toast: " + toasts(), "Choose Longshot's mods folder" in toasts())

        	await choose("FIRST/mod.toml")
        	expect("nothing was written", FileAccess.file_exists("FIRST/window-test/mod.toml"))
        	expect("the folder is not kept: %s" % preset.get("longshot/mods_folder"), str(preset.get("longshot/mods_folder")).replace("\\", "/") == "FIRST")
        	expect("the preset has a path of this computer: " + preset.get_export_path(), preset.get_export_path() == "mod.toml")

        	# The folder of a mod in it stands for the mods folder too.
        	DirAccess.make_dir_absolute("SECOND/window-test")
        	await choose("SECOND/window-test/mod.toml")
        	expect("the second folder has no mod", FileAccess.file_exists("SECOND/window-test/mod.toml"))
        	expect("a mod is in a mod", not DirAccess.dir_exists_absolute("SECOND/window-test/window-test"))

        	# A folder that is none is refused, and nothing is written there.
        	await choose("ROOT/elsewhere/mod.toml")
        	expect("a wrong folder was written to", not DirAccess.dir_exists_absolute("ROOT/elsewhere"))
        	expect("the preset has the wrong path", preset.get_export_path() == "mod.toml")

        	dialog.hide()
        	for found in all(root, "AcceptDialog"):
        		found.hide()
        	DirAccess.remove_absolute("SECOND/window-test/mod.toml")
        	again.pressed.emit()
        	await wait(5)
        	expect("the button wrote nothing", FileAccess.file_exists("SECOND/window-test/mod.toml"))
        	expect("the button does not say where: " + toasts(), "Exported to" in toasts())
        	expect("the button does not say what it wrote: " + toasts(), "files was new or changed" in toasts())
        	again.pressed.emit()
        	await wait(5)
        	expect("a second export does not say that nothing changed: " + toasts(), "Nothing changed: all" in toasts())
        	expect("the button opened the window", not dialog.visible)
        	expect("a game was started", not EditorInterface.is_playing_scene())
        	# (Godot saves the presets a moment after a change)
        	await get_tree().create_timer(2).timeout
        	print("EXPORT done")
        	get_tree().quit(1 if failed else 0)
        """;

    const string Rebuild = """
        @tool
        extends EditorPlugin

        var failed = false

        func _enter_tree():
        	run.call_deferred()

        func expect(what, holds):
        	if not holds:
        		failed = true
        		print("REBUILD FAIL ", what)

        func again():
        	return EditorInterface.get_base_control().find_child("ExportAgain", true, false)

        func export(when):
        	DirAccess.remove_absolute("MODS/project/mod.toml")
        	again().pressed.emit()
        	await get_tree().create_timer(0.5).timeout
        	var words = ""
        	for found in EditorInterface.get_editor_toaster().find_children("*", "Label", true, false):
        		words += found.text + "\n"
        	expect("nothing was exported " + when + ": " + words, FileAccess.file_exists("MODS/project/mod.toml"))

        func run():
        	await get_tree().create_timer(3).timeout
        	# (what Godot asks at its first start)
        	for found in get_tree().root.find_children("*", "AcceptDialog", true, false):
        		if found.visible:
        			print("REBUILD hides ", found.title, ": ", found.dialog_text)
        			found.hide()
        	await export("at first")
        	var source = "res://addons/ocarina_forge/LongshotPlatform.cs"
        	var file = FileAccess.open(source, FileAccess.READ_WRITE)
        	file.seek_end()
        	file.store_string("\nstatic class Again;\n")
        	file.close()
        	var said = []
        	var code = OS.execute("dotnet", ["build", ProjectSettings.globalize_path("res://OcarinaForge.Generated.csproj"), "--no-restore", "--nologo", "-v", "q"], said, true)
        	expect("the build failed: " + str(said), code == 0)
        	print("REBUILD built")
        	await get_tree().create_timer(5).timeout
        	await export("after a rebuild")
        	var root = get_tree().root
        	EditorInterface.get_base_control().find_child("OpenExport", true, false).pressed.emit()
        	await get_tree().create_timer(0.5).timeout
        	var dialog = root.find_children("*", "ProjectExportDialog", true, false)[0]
        	expect("the window did not open", dialog.visible)
        	expect("the preset is there %d times" % dialog.find_children("*", "ItemList", true, false)[0].item_count, dialog.find_children("*", "ItemList", true, false)[0].item_count == 1)
        	expect("the window is not tidied", dialog.find_children("*", "TabContainer", true, false)[0].is_tab_hidden(1))
        	dialog.hide()
        	await get_tree().create_timer(0.2).timeout
        	print("REBUILD done")
        	get_tree().quit(1 if failed else 0)
        """;
}
