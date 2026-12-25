using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Each of these opens a whole editor, and with other tests' Godot runs in the way their time limits are missed.
[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class EditorFeatureTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-features-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The editor lists its feature profiles as it starts, so a profile made while it runs cannot be switched to until
    /// the next start: the first start makes the file, the second hides the tabs, and closing puts back what was.
    /// </summary>
    [GodotFact]
    public async Task HidesWhatLongshotCannotRunAndPutsTheProfileBack()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string bank = Path.Combine(dump, "romfs", Bank);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(0xa1), ["Translate"] = new List<object?> { 1f, 0f, 0f },
                },
            },
        }));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));

        GodotRun.AddPlugin(project, "features_check", Check);
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/features_check/plugin.cfg\""));

        string profile = Path.Combine(_root, "config", "Godot", "feature_profiles", "Ocarina Forge.profile");

        // First start: the profile file is made, and nothing is hidden yet.
        var first = await Start(project);
        Assert.True(File.Exists(profile), first);
        Assert.Contains("FEATURES tabs 2D=true 3D=true Script=true Game=true Store=true", first);
        Assert.DoesNotContain("SCRIPT ERROR", first);
        string written = File.ReadAllText(profile);
        Assert.Contains("\"script\"", written);
        Assert.Contains("\"asset_lib\"", written);
        Assert.Contains("\"game\"", written);

        // Second start: the three tabs are hidden, ours and the 3D view are not, and the profile is the one on.
        var second = await Start(project);
        Assert.Contains("FEATURES profile Ocarina Forge", second);
        Assert.Contains("FEATURES tabs 2D=true 3D=true Script=false Game=false Store=false Dialog=true Scripts=true", second);
        Assert.DoesNotContain("SCRIPT ERROR", second);
        // Closing the project put back the profile the user had, which was none.
        string saved = File.ReadAllText(Directory.EnumerateFiles(Path.Combine(_root, "config", "Godot"), "editor_settings-*.tres").First());
        Assert.Contains("_default_feature_profile = \"\"", saved);

        // A profile of the user's own is left on, and Forge's is still made so that the editor lists it.
        File.Delete(profile);
        string folder = Path.GetDirectoryName(profile)!;
        File.WriteAllText(Path.Combine(folder, "Mine.profile"),
            "{\n\t\"disabled_classes\": [],\n\t\"disabled_editors\": [],\n\t\"disabled_features\": [],\n\t\"disabled_properties\": [],\n\t\"type\": \"feature_profile\"\n}");
        string editorSettings = Directory.EnumerateFiles(Path.Combine(_root, "config", "Godot"), "editor_settings-*.tres").First();
        File.WriteAllText(editorSettings, File.ReadAllText(editorSettings).Replace("_default_feature_profile = \"\"", "_default_feature_profile = \"Mine\""));
        var third = await Start(project);
        Assert.True(File.Exists(profile), third);
        Assert.Contains("FEATURES profile Mine", third);
        Assert.Contains("FEATURES tabs 2D=true 3D=true Script=true Game=true Store=true", third);
        Assert.Contains("_default_feature_profile = \"Mine\"", File.ReadAllText(editorSettings));
    }

    /// <summary>The same editor settings for every start, so that the second one finds the profile the first one made.</summary>
    async Task<string> Start(string project) => (await GodotRun.Editor(project, settings: _root)).Output;

    /// <summary>An editor plugin that says which tabs are shown and which feature profile is on.</summary>
    const string Check = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	run.call_deferred()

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

        func run():
        	await wait(150)
        	var shown = {}
        	for node in walk(EditorInterface.get_base_control()):
        		if node is Button and node.text in ["2D", "3D", "Script", "Game", "Asset Store", "Dialog", "Scripts"]:
        			shown[node.text] = node.visible
        	print("FEATURES profile ", EditorInterface.get_current_feature_profile())
        	print("FEATURES tabs 2D=%s 3D=%s Script=%s Game=%s Store=%s%s" % [shown.get("2D"), shown.get("3D"), shown.get("Script"),
        		shown.get("Game"), shown.get("Asset Store"),
        		"" if not shown.has("Dialog") else " Dialog=%s Scripts=%s" % [shown.get("Dialog"), shown.get("Scripts")]])
        	get_tree().quit()
        """;
}
