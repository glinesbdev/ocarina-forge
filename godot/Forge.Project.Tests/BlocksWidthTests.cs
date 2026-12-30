using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Blocks in an editor window as small as Forge is made for.</summary>
[Trait("Area", "Blocks")]
public sealed class BlocksWidthTests : IDisposable
{
    readonly TempFolder _root = new("forge-blocks-width");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task TheCardsFitBesideTheDocksInASmallWindow()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        string project = Path.Combine(_root.Path, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        Blocks.Save(project, [.. GameBlocksTests.OneOfEach(), .. TalkBlocksTests.OneOfEach(), Blocks.NewFunction("Again")], [Blocks.NewRule()], [Blocks.NewTuning()]);

        GodotRun.AddPlugin(project, "wide_check", Check);
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/wide_check/plugin.cfg\""));

        await GodotRun.Checks(project, "WIDE");
    }

    const string Check = """
        @tool
        extends EditorPlugin

        func _enter_tree():
        	run.call_deferred()

        var view
        var blocks

        func expect(what, held):
        	if not held:
        		print("WIDE FAIL ", what)

        func wait(frames = 5):
        	for i in frames:
        		await get_tree().process_frame

        func resize(size):
        	DisplayServer.window_set_size(size)
        	get_tree().root.size = size
        	await wait(60)

        # What of the cards is outside the part of the tab that shows.
        func outside():
        	var room = view.get_global_rect()
        	var found = []
        	for node in blocks.find_children("*", "Control", true, false):
        		if node.is_visible_in_tree() and node.size.x > 0 and (node.global_position.x < room.position.x - 1 or node.global_position.x + node.size.x > room.end.x + 1):
        			found.append(str(blocks.get_path_to(node)))
        	return found

        func run():
        	await wait(90)
        	await resize(Vector2i(1920, 1030))
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait(20)
        	var tab = EditorInterface.get_editor_main_screen().get_node("Forge")
        	tab.find_child("OpenBlocks", true, false).pressed.emit()
        	await wait(40)
        	view = tab.find_child("View", true, false)
        	blocks = tab.find_child("Blocks", true, false)
        	var code = blocks.find_child("CodeSide", true, false)
        	var row = blocks.find_child("Row1", true, false).find_child("When", true, false)
        	var columns = [row.find_child("First", true, false), row.find_child("Second", true, false)]
        	print("WIDE the tab shows %s of a large window" % view.size)
        	expect("the code is not beside the cards in a large window", code.is_visible_in_tree())
        	expect("a row's fields are not beside each other in a large window", columns[0].position.y == columns[1].position.y)
        	expect("a large window does not show %s" % [outside().slice(0, 5)], outside().is_empty())

        	await resize(Vector2i(1280, 720))
        	print("WIDE the tab shows %s of a small window, and Blocks ask for %d" % [view.size, blocks.get_combined_minimum_size().x])
        	expect("the code takes room in a small window", not code.visible)
        	expect("a small window does not show %s" % [outside().slice(0, 5)], outside().is_empty())
        	var bottom = 0
        	for card in blocks.find_child("Row1", true, false).get_parent().get_children():
        		expect("%s is over the one above it" % card.name, card.position.y >= bottom)
        		bottom = card.position.y + card.size.y
        	blocks.find_child("ShowCode", true, false).pressed.emit()
        	await wait(10)
        	expect("the code does not show when it is asked for", code.is_visible_in_tree())
        	blocks.find_child("ShowCode", true, false).pressed.emit()
        	await resize(Vector2i(1920, 1030))
        	expect("the code is back though it was put away", not code.visible)
        	print("WIDE done")
        	get_tree().quit()
        """;
}
