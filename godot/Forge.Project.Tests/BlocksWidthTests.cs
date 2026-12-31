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

        # What asks for more room than it did: the innermost of it.
        func wider(than):
        	var found = []
        	for node in blocks.find_children("*", "Control", true, false):
        		if node.is_visible_in_tree() and node.get_combined_minimum_size().x > than.get(node, 0) + 1:
        			found.append(node)
        	return found.filter(func(node): return not found.any(func(other): return node.is_ancestor_of(other))).map(func(node): return "%s (%s, %d, was %d)" % [blocks.get_path_to(node), node.get_class(), node.get_combined_minimum_size().x, than.get(node, 0)])

        func widths():
        	var all = {}
        	for node in blocks.find_children("*", "Control", true, false):
        		if node.is_visible_in_tree():
        			all[node] = node.get_combined_minimum_size().x
        	return all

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
        	var rows = 0
        	for tools in blocks.find_child("Panel", true, false).find_children("Tools", "HBoxContainer", true, false):
        		var fields = tools.get_parent().get_node_or_null("Fields")
        		if fields != null and tools.get_child_count() > 0 and tools.is_visible_in_tree():
        			rows += 1
        			expect("%s is not at the right of its row's first line" % blocks.get_path_to(tools), absf(tools.global_position.y - fields.global_position.y) < 4 and tools.global_position.x >= fields.global_position.x + fields.size.x)
        	expect("the rows have nothing to remove them with (%d)" % rows, rows > 20)

        	await resize(Vector2i(1280, 720))
        	print("WIDE the tab shows %s of a small window, and Blocks ask for %d" % [view.size, blocks.get_combined_minimum_size().x])
        	expect("the code takes room in a small window", not code.visible)
        	for node in EditorInterface.get_base_control().find_children("*", "EditorBottomPanel", true, false):
        		print("WIDE the bottom panel ends at %d of %d, and Blocks ask for a height of %d" % [node.get_global_rect().end.y, get_tree().root.size.y, blocks.get_combined_minimum_size().y])
        		expect("Blocks push the bottom panel out of a small window", node.get_global_rect().end.y <= get_tree().root.size.y + 1)
        	expect("a small window does not show %s" % [outside().slice(0, 5)], outside().is_empty())
        	var bottom = 0
        	for card in blocks.find_child("Row1", true, false).get_parent().get_children():
        		expect("%s is over the one above it" % card.name, card.position.y >= bottom)
        		bottom = card.position.y + card.size.y
        	# However long a name is, the cards ask for no more room.
        	var cards = blocks.find_child("Panel", true, false)
        	var asked = cards.get_combined_minimum_size().x
        	for field in cards.find_children("*", "LineEdit", true, false):
        		if not is_instance_valid(field) or not field.is_visible_in_tree() or not field.editable:
        			continue
        		var was = field.text
        		var before = widths()
        		var path = str(blocks.get_path_to(field))
        		field.text = "Long".repeat(60)
        		field.text_changed.emit(field.text)
        		await wait(5)
        		if cards.get_combined_minimum_size().x > asked:
        			expect("a long name in %s takes %d and not %d: %s" % [path, cards.get_combined_minimum_size().x, asked, wider(before)], false)
        		if is_instance_valid(field):
        			field.text = was
        			field.text_changed.emit(was)
        			await wait(5)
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
