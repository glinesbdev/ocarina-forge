using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Collection("Headless editor")]
[Trait("Area", "Actors")]
public sealed class ActorInspectorTests : IDisposable
{
    const string Folder = "Banc/KokiriForest/KokiriForest_";
    const string Child = Folder + "Child_Static.bcett.byml.zs", ChildDynamic = Folder + "Child_Dynamic.bcett.byml.zs";
    const string Adult = Folder + "Adult_Static.bcett.byml.zs";
    const string Tables = "Component/Blackboard/BlackboardParamTable/";

    readonly TempFolder _folder = new("forge-actor-inspector");
    string Root => _folder.Path;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ReadsTheTypesDefaultsAndInstanceParametersOfAnActorsTables()
    {
        string dump = Path.Combine(Root, "dump");
        Directory.CreateDirectory(Path.Combine(dump, "romfs"));
        WriteActor(dump, "Enemy_Test");
        var read = ActorParameters.Read(DumpFolder.Open(dump), "Enemy_Test");
        var found = read.ToDictionary(parameter => parameter.Name);

        // The actor's own table first, then its parent's, then the one its parent info lists.
        Assert.Equal(["IsSleep", "Range", "Counter", "Kind", "Offset", "Pose", "Name", "Shared"],
            read.Select(parameter => parameter.Name).OrderBy(name => Array.IndexOf(
                ["IsSleep", "Range", "Counter", "Kind", "Offset", "Pose", "Name", "Shared"], name)));
        Assert.Equal("Name", read[^2].Name);
        Assert.Equal("Shared", read[^1].Name);
        Assert.Equal(false, found["IsSleep"].Default);
        Assert.Equal(2.5f, found["Range"].Default);
        Assert.False(found["Counter"].Instance);
        Assert.Equal(new BymlU32(9), found["Kind"].Default);
        Assert.Equal("EnemyKind", found["Kind"].Enum);
        Assert.Equal(new List<object?> { 1f, 2f, 3f }, found["Offset"].Default);
        Assert.Null(found["Pose"].Default);
        Assert.Equal("String64", found["Name"].StringType);
        Assert.Equal(["IsSleep", "Kind", "Name", "Offset", "Range", "Shared"], ActorParameters
            .Placeable(DumpFolder.Open(dump), "Enemy_Test").Select(parameter => parameter.Name).Order(StringComparer.Ordinal));
        Assert.Empty(ActorParameters.Read(DumpFolder.Open(dump), "Enemy_Missing"));
    }

    [GodotFact]
    public async Task TheInspectorShowsAndChangesWhatIsSetOnPlacedActors()
    {
        string dump = Game(Path.Combine(Root, "dump")), project = Path.Combine(Root, "project");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Child, Adult], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        string obj = Path.Combine(Root, "table.obj");
        File.WriteAllText(obj, "v 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 2 4\nf 1 3 4\nf 2 3 4\n");
        await GodotRun.Passes(project, "--", "--new-prop", obj);
        ProjectFlags.Put(project, new ProjectFlag("My_Flag"));
        ProjectFlags.Put(project, new ProjectFlag("My_Count", Number: true));

        // The same project twice, before anything is set in it: one gets its settings as metadata, as Forge's docks
        // wrote it and an older project holds it, and the other gets them in the Inspector.
        string older = Path.Combine(Root, "older");
        Copy(project, older);
        File.WriteAllText(Path.Combine(older, "edit.gd"), Fill(OlderEdit));
        await GodotRun.Passes(older, "--script", "res://edit.gd");

        GodotRun.AddPlugin(project, "inspector_check", Fill(Check));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        string settings = File.ReadAllText(shell);
        Assert.Contains(forge, settings);
        File.WriteAllText(shell, settings.Replace(forge, forge + ", \"res://addons/inspector_check/plugin.cfg\""));
        await GodotRun.Checks(project, "INSPECTOR");

        var before = await Exported(older);
        var after = await Exported(project);
        // Each of the settings is in it.
        string all = string.Concat(before.Values.Select(System.Text.Encoding.UTF8.GetString));
        foreach (string part in new[] { "My_Flag", "Presence", "\"east\"", "Item_Compass", "Dynamic/Speed", "\"link\"", "\"rail\"" })
            Assert.Contains(part, all);
        Assert.Equal(before.Keys, after.Keys);
        Assert.All(before, file => Assert.True(file.Value.SequenceEqual(after[file.Key]),
            $"{file.Key} differs:\n{System.Text.Encoding.UTF8.GetString(file.Value)}\n{System.Text.Encoding.UTF8.GetString(after[file.Key])}"));

        async Task<SortedDictionary<string, byte[]>> Exported(string from)
        {
            string mods = Path.Combine(Root, "export", Path.GetFileName(from), "mods");
            await GodotRun.Passes(from, "--", "--export-longshot", mods, "--mod-id", "local/set");
            string mod = Path.Combine(mods, "set");
            return new(Directory.GetFiles(mod, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(mod, file), File.ReadAllBytes), StringComparer.Ordinal);
        }

        string Fill(string script) => script.Replace("__SCENE__", MapPaths.ForBanc(Child).Actors).Replace("__BANK__", Child)
            .Replace("__SHARED__", MapPaths.ForBanc(Child).SharedActors("KokiriForest"));
    }

    static void Copy(string from, string to)
    {
        foreach (string source in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    // ---- The made-up game: a map of both ages with chests, pots, enemies, a rail, and an actor both ages share.

    static string Game(string root)
    {
        string dump = SyntheticDump.Write(root), romfs = Path.Combine(dump, "romfs");
        WriteActor(dump, "Enemy_Test");
        foreach (string actor in new[] { "Enemy_Test", "Obj_TBox", "Obj_Pot", "Obj_Twin" })
            File.WriteAllBytes(Path.Combine(romfs, "Model", $"{actor}.{actor}.bfres"), SyntheticDump.TreeBytes());
        var twin = new Dictionary<string, object?> { ["Speed"] = 1f };
        Bank(Child,
        [
            Place("Enemy_Test", 0xa1, 1, new() { ["Range"] = 3.5f, ["IsSleep"] = true, ["Kind"] = new BymlU32(2), ["Team"] = "west" }, "Town_Open"),
            Place("Enemy_Test", 0xa2, 2, null), Place("Enemy_Test", 0xa3, 3, new() { ["Range"] = 1f }),
            Place("Obj_TBox", 0xc1, 5, new() { [DropContents.Actor] = "Item_Bow", [DropContents.Scene] = "Temple_GetBow" }),
            Place("Obj_TBox", 0xc2, 6, new() { [DropContents.Actor] = "Item_Compass", [DropContents.Scene] = "Well_GetCompass" }),
            Place("Obj_Pot", 0xc3, 7, new() { [DropContents.Table] = "Table_Heart" }),
            Place("Obj_Pot", 0xc4, 8, new() { [DropContents.Actor] = "Obj_Rupee_Red" }),
            Place("Obj_Twin", 0xd1, 9, twin),
        ], Rail());
        Bank(ChildDynamic, [Place("Obj_Tree", 0xf1, 10, null)], []);
        Bank(Adult, [Place("Obj_Twin", 0xe1, 9, twin), Place("Obj_Tree", 0xe2, 4, null)], []);
        return dump;

        void Bank(string path, List<object?> actors, List<object?> rails) => Write(dump, path, ZstdFrames.Compress(
            BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = actors, ["Rails"] = rails })));

        static Dictionary<string, object?> Place(string actor, ulong hash, float x, Dictionary<string, object?>? parameters, string? flag = null)
        {
            var placed = new Dictionary<string, object?>
            {
                ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f },
            };
            if (parameters is not null) placed["Dynamic"] = parameters;
            if (flag is not null) placed["Presence"] = new PlacementCondition(flag).Value;
            return placed;
        }

        static List<object?> Rail() =>
        [
            new Dictionary<string, object?>
            {
                ["Gyaml"] = "Guide", ["Name"] = "Guide", ["Hash"] = new BymlU64(0xb1), ["IsClosed"] = false,
                ["Points"] = new[] { 0f, 4f }.Select((x, at) => (object?)new Dictionary<string, object?>
                    { ["Hash"] = new BymlU64(0xb2 + (ulong)at), ["Translate"] = new List<object?> { x, 0f, 0f } }).ToList(),
            },
        ];
    }

    static void Write(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    /// <summary>An actor whose tables declare parameters: its own, its parent table's, and its parent info's. It never walks.</summary>
    static void WriteActor(string dump, string actor)
    {
        Write(dump, $"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{actor}.engine__actor__ActorParam.bgyml"] = Byml(new()
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["BlackboardRef"] = $"Work/Component/Blackboard/BlackboardInfo/{actor}.engine__component__BlackboardInfo.gyml",
                    ["AIScheduleRef"] = "Work/Component/AIScheduleParam/Still.game__component__AIScheduleParam.gyml",
                },
            }),
            [$"Component/Blackboard/BlackboardInfo/{actor}.engine__component__BlackboardInfo.bgyml"] = Byml(new()
            {
                ["$parent"] = "Work/Component/Blackboard/BlackboardInfo/Common.engine__component__BlackboardInfo.gyml",
                ["BlackboardParamTables"] = new List<object?> { $"Work/{Tables}Own.engine__component__BlackboardParamTable.gyml" },
            }),
            [$"{Tables}Own.engine__component__BlackboardParamTable.bgyml"] = Byml(new()
            {
                ["$parent"] = $"Work/{Tables}Base.engine__component__BlackboardParamTable.gyml",
                ["BlackboardParamBoolArray"] = Entry("IsSleep", false),
                ["BlackboardParamF32Array"] = Entry("Range", 2.5f),
                ["BlackboardParamS32Array"] = Entry("Counter", 4, instance: false),
                ["BlackboardParamU32Array"] = Entry("Kind", new BymlU32(9), ("EnumClassName", "EnemyKind")),
                ["BlackboardParamVec3fArray"] = Entry("Offset", new Dictionary<string, object?> { ["X"] = 1f, ["Y"] = 2f, ["Z"] = 3f }),
                ["BlackboardParamMtx34fArray"] = Entry("Pose", null),
            }),
            [$"{Tables}Base.engine__component__BlackboardParamTable.bgyml"] = Byml(new()
                { ["BlackboardParamStringArray"] = Entry("Name", "abc", ("StringParamType", "String64")) }),
        })));
        // A schedule with nothing that walks a rail.
        Write(dump, "Component/AIScheduleParam/Still.game__component__AIScheduleParam.bgyml.zs", ZstdFrames.Compress(Byml(new()
        {
            ["DefaultSchedule"] = new Dictionary<string, object?>
            {
                ["ActionSchedule"] = new List<object?>
                    { new Dictionary<string, object?> { ["ActionType"] = new BymlU32(Murmur3.Hash32("Action1")) } },
            },
            ["ConditionalSchedule"] = new List<object?>(),
        })));
        Write(dump, "Pack/ResidentCommon.pack", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Component/Blackboard/BlackboardInfo/Common.engine__component__BlackboardInfo.bgyml"] = Byml(new()
                { ["BlackboardParamTables"] = new List<object?> { $"Work/{Tables}Common.engine__component__BlackboardParamTable.gyml" } }),
            [$"{Tables}Common.engine__component__BlackboardParamTable.bgyml"] = Byml(new()
                { ["BlackboardParamBoolArray"] = Entry("Shared", true) }),
        }));

        static byte[] Byml(Dictionary<string, object?> value) => BymlWriter.Dump(value);

        static List<object?> Entry(string name, object? value, (string Key, string Value)? more = null, bool instance = true)
        {
            var entry = new Dictionary<string, object?> { ["BBKey"] = name, ["IsInstanceParam"] = instance };
            if (value is not null) entry["InitVal"] = value;
            if (more is { } added) entry[added.Key] = added.Value;
            return [entry];
        }
    }

    // ---- Godot's side

    /// <summary>All five settings as metadata, as Forge's docks wrote them.</summary>
    const string OlderEdit = """
        extends SceneTree

        func _init():
        	var root = load("__SCENE__").instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
        	var first = find(root, "a1")
        	var second = find(root, "a2")
        	var third = find(root, "a3")
        	first.set_meta("ocarina_params", {"Range": 5.0, "IsSleep": true, "Kind": 2, "Team": "east"})
        	first.set_meta("ocarina_link", [first.get_path_to(second), first.get_path_to(third)])
        	first.set_meta("ocarina_presence", {})
        	second.set_meta("ocarina_link", second.get_path_to(first))
        	second.set_meta("ocarina_presence", {"FlagName": "My_Flag", "IsNegation": true, "IsCheckLazy": false})
        	var rail = Path3D.new()
        	rail.name = "Walk"
        	rail.curve = Curve3D.new()
        	rail.curve.add_point(Vector3(1, 0, 0))
        	rail.curve.add_point(Vector3(1, 0, 6))
        	root.add_child(rail)
        	rail.owner = root
        	second.set_meta("ocarina_rail", second.get_path_to(rail))
        	find(root, "c1").set_meta("ocarina_params", {"Drop__DropActor": "Item_Compass", "GetEventName": "Well_GetCompass"})
        	save(root, "__SCENE__")
        	var shared = load("__SHARED__").instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
        	find(shared, "d1").set_meta("ocarina_child_params", {"Speed": 4.0})
        	find(shared, "d1").set_meta("ocarina_adult_params", {"Speed": 1.0})
        	save(shared, "__SHARED__")
        	quit()

        func save(root, path):
        	var scene = PackedScene.new()
        	scene.pack(root)
        	ResourceSaver.save(scene, path)

        func find(node, hash):
        	if node.get_meta("ocarina_hash", "") == hash.lpad(16, "0"):
        		return node
        	for child in node.get_children():
        		var found = find(child, hash)
        		if found != null:
        			return found
        	return null
        """;

    const string Check = """
        @tool
        extends EditorPlugin

        const SCENE = "__SCENE__"
        const SHARED = "__SHARED__"
        const AS_IN_GAME = 0
        const WHILE_ON = 1
        const WHILE_OFF = 2
        const ALWAYS = 3

        func _enter_tree():
        	run.call_deferred()

        func expect(ok, what):
        	if not ok:
        		print("INSPECTOR FAIL ", what)

        func same(found, wanted, what):
        	expect(typeof(found) == typeof(wanted) and found == wanted, "%s is %s and not %s" % [what, found, wanted])

        func wait(frames = 6):
        	for i in frames:
        		await get_tree().process_frame

        func find(node, hash):
        	if node.get_meta("ocarina_hash", "") == hash.lpad(16, "0"):
        		return node
        	for child in node.get_children():
        		var found = find(child, hash)
        		if found != null:
        			return found
        	return null

        func select(nodes):
        	var selection = EditorInterface.get_selection()
        	selection.clear()
        	await wait(2)
        	for node in nodes:
        		selection.add_node(node)
        	if nodes.size() == 1:
        		EditorInterface.edit_node(nodes[0])
        	await wait()

        func section(title):
        	for found in EditorInterface.get_inspector().find_children("*", "FoldableContainer", true, false):
        		if found.title == title and not found.is_queued_for_deletion():
        			return found
        	return null

        func row(title, name):
        	var part = section(title)
        	return null if part == null else part.get_child(0).get_node_or_null(name)

        func value(title, name):
        	var field = row(title, name)
        	if field == null:
        		return "(no %s/%s)" % [title, name]
        	return field.get_edited_object().get(field.get_edited_property())

        func edit(title, name, to):
        	var field = row(title, name)
        	if field == null:
        		expect(false, "no field %s/%s" % [title, name])
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait()

        # The arrow, as Godot's property editor does it.
        func revert(title, name):
        	var field = row(title, name)
        	if field == null or not field.get_edited_object().property_can_revert(field.get_edited_property()):
        		expect(false, "no arrow at %s/%s" % [title, name])
        		return
        	await edit(title, name, field.get_edited_object().property_get_revert(field.get_edited_property()))

        func arrow(title, name):
        	var field = row(title, name)
        	return field != null and field.get_edited_object().property_can_revert(field.get_edited_property())

        func says(title, words):
        	var part = section(title)
        	if part != null:
        		for label in part.find_children("*", "Label", true, false):
        			if words in label.text:
        				return true
        	return false

        func undo(node, redo = false):
        	var manager = EditorInterface.get_editor_undo_redo()
        	var history = manager.get_history_undo_redo(manager.get_object_history_id(node))
        	if redo:
        		history.redo()
        	else:
        		history.undo()
        	await wait()

        func options(title, name):
        	var found = []
        	for button in row(title, name).find_children("*", "OptionButton", true, false):
        		for i in button.item_count:
        			found.append(("-- " if button.is_item_separator(i) else "") + button.get_item_text(i))
        	return found

        func run():
        	while EditorInterface.get_resource_filesystem().is_scanning():
        		await wait(1)
        	await wait(10)
        	EditorInterface.open_scene_from_path(SCENE)
        	await wait(10)
        	var root = EditorInterface.get_edited_scene_root()
        	var first = find(root, "a1")
        	var second = find(root, "a2")
        	var third = find(root, "a3")
        	var tree = find(root, "f1")

        	var untouched = first.get_meta_list()
        	await select([first])
        	same(value("Actor", "actor"), "Enemy_Test", "the actor")
        	same(value("Actor", "placement"), "0x00000000000000a1 in KokiriForest_Child_Static", "its placement")
        	expect(section("Contents") == null, "an enemy that holds nothing has contents")
        	same(value("Condition", "shown"), AS_IN_GAME, "the condition of an untouched actor")
        	same(value("Condition", "in_the_game"), "Town_Open is on", "the game's condition")
        	same(value("Parameters", "Range"), 3.5, "a parameter the game sets")
        	same(value("Parameters", "Kind"), 2, "an unsigned one")
        	same(value("Parameters", "Team"), "west", "one no table declares")
        	same(value("Parameters", "Name"), "abc", "one with its first value")
        	same(value("Parameters", "Offset"), Vector3(1, 2, 3), "a vector")
        	expect(row("Parameters", "Counter") == null, "a parameter that is no instance's is shown")
        	expect(first.get_meta_list() == untouched, "looking changed an actor: %s" % [first.get_meta_list()])

        	# Parameters: the whole set is kept, an undo and the arrow leave nothing behind.
        	await edit("Parameters", "Range", 5.0)
        	same(first.get_meta("ocarina_params"), {"Range": 5.0, "IsSleep": true, "Kind": 2, "Team": "west"}, "the changed parameters")
        	same(value("Parameters", "Range"), 5.0, "the changed parameter")
        	expect(arrow("Parameters", "Range") and not arrow("Parameters", "Kind"), "the wrong parameters have an arrow")
        	await undo(first)
        	expect(not first.has_meta("ocarina_params"), "an undo left parameters")
        	same(value("Parameters", "Range"), 3.5, "the parameter after an undo")
        	await undo(first, true)
        	same(value("Parameters", "Range"), 5.0, "the parameter after a redo")
        	await edit("Parameters", "Offset", Vector3(4, 5, 6))
        	same(first.get_meta("ocarina_params")["Offset"], [4.0, 5.0, 6.0], "a vector's list")
        	await edit("Parameters", "Shared", false)
        	await edit("Parameters", "Shared", true)
        	expect(not first.get_meta("ocarina_params").has("Shared"), "what the actor starts with is kept")
        	await revert("Parameters", "Offset")
        	await revert("Parameters", "Range")
        	expect(not first.has_meta("ocarina_params"), "the arrows left parameters")

        	# The condition.
        	await edit("Condition", "shown", WHILE_OFF)
        	same(first.get_meta("ocarina_presence")["FlagName"], "Town_Open", "the flag of the game's condition")
        	same(first.get_meta("ocarina_presence")["IsNegation"], true, "its other side")
        	await edit("Condition", "flag", "My_Flag")
        	same(first.get_meta("ocarina_presence")["FlagName"], "My_Flag", "another flag")
        	same(value("Condition", "shown"), WHILE_OFF, "the side with another flag")
        	await edit("Condition", "flag", "My_Count")
        	expect(says("Condition", "holds a number"), "a number is taken as a condition")
        	same(first.get_meta("ocarina_presence")["FlagName"], "My_Flag", "the flag after a refused one")
        	await edit("Condition", "shown", ALWAYS)
        	same(first.get_meta("ocarina_presence"), {}, "always shown")
        	same(value("Condition", "shown"), ALWAYS, "what always shows")
        	await revert("Condition", "shown")
        	expect(not first.has_meta("ocarina_presence"), "the arrow left a condition")
        	await select([second])
        	await edit("Condition", "shown", WHILE_OFF)
        	expect(says("Condition", "Name the flag") and not second.has_meta("ocarina_presence"), "a condition without a flag")
        	await edit("Condition", "flag", "My_Flag")
        	same(second.get_meta("ocarina_presence"), {"FlagName": "My_Flag", "IsCheckLazy": false, "IsNegation": true}, "a new condition")
        	await undo(second)
        	expect(not second.has_meta("ocarina_presence"), "an undo left a condition")

        	# Links and the rail.
        	var walk = rail(root)
        	await select([first])
        	await edit("Connections", "links_to", second)
        	same(first.get_meta("ocarina_link"), first.get_path_to(second), "a link")
        	await edit("Connections", "links_to_2", tree)
        	same(first.get_meta("ocarina_link"), [first.get_path_to(second), first.get_path_to(tree)], "two links")
        	expect(says("Connections", "a link stays within one file"), "nothing says that a link leaves its file")
        	await edit("Connections", "links_to_2", null)
        	same(first.get_meta("ocarina_link"), first.get_path_to(second), "the link that is left")
        	expect(not says("Connections", "one file"), "the warning stays")
        	await edit("Connections", "links_to", first)
        	expect(says("Connections", "linked to itself"), "an actor links to itself")
        	first.set_meta("ocarina_link", NodePath("../Gone"))
        	await select([first])
        	same(value("Connections", "links_to"), "../Gone", "a link that leads nowhere")
        	expect(says("Connections", "No actor is at ../Gone"), "nothing says that a link leads nowhere")
        	await revert("Connections", "links_to")
        	expect(not first.has_meta("ocarina_link"), "the arrow left a link")
        	await edit("Connections", "follows_rail", walk)
        	same(first.get_meta("ocarina_rail"), first.get_path_to(walk), "a rail")
        	same(value("Connections", "follows_rail"), walk, "the rail's field")
        	expect(says("Connections", "its schedule never walks a rail"), "nothing says that it will not walk")
        	await revert("Connections", "follows_rail")
        	expect(not first.has_meta("ocarina_rail"), "the arrow left a rail")
        	await select([tree])
        	await edit("Connections", "follows_rail", walk)
        	expect(says("Connections", "only actors of the map's static file"), "nothing says that a dynamic actor follows no rail")
        	await undo(tree)

        	# What chests and pots hold.
        	var chest = find(root, "c1")
        	await select([chest])
        	same(value("Contents", "holds"), "Item_Bow", "what a chest holds")
        	same(options("Contents", "holds").slice(0, 4), ["Item_Bow", "Item_Compass", "-- Other actors use", "Obj_Rupee_Red"], "the list")
        	same(value("Contents", "opening_scene"), "Temple_GetBow", "its scene")
        	expect(row("Parameters", "Drop__DropActor") == null, "what it holds is shown twice")
        	await edit("Contents", "holds", "Item_Compass")
        	same(chest.get_meta("ocarina_params"), {"Drop__DropActor": "Item_Compass"}, "another item leaves the scene out")
        	same(value("Contents", "opening_scene"), "None", "no scene")
        	same(options("Contents", "opening_scene"), ["None", "Well_GetCompass"], "the scenes of the new item")
        	await edit("Contents", "opening_scene", "Well_GetCompass")
        	same(chest.get_meta("ocarina_params")["GetEventName"], "Well_GetCompass", "a scene")
        	await revert("Contents", "holds")
        	expect(not chest.has_meta("ocarina_params"), "the arrow left contents")
        	await select([find(root, "c3")])
        	same(value("Contents", "drops_from"), "Table_Heart", "a pot's table")
        	await select([find(root, "c4")])
        	await edit("Contents", "holds", "Item_Bow")
        	expect(says("Contents", "Only chests hold Item_Bow"), "nothing says that a pot holds a chest's item")
        	await undo(find(root, "c4"))

        	# Several at once: one step to undo, and each keeps what is its own.
        	await select([first, second, third])
        	same(value("Actor", "actors"), "Enemy_Test x3", "three actors")
        	await edit("Condition", "shown", WHILE_ON)
        	for each in [first, second, third]:
        		same(each.get_meta("ocarina_presence")["FlagName"], "Town_Open", "the flag of " + each.name)
        	await edit("Condition", "flag", "My_Flag")
        	for each in [first, second, third]:
        		same(each.get_meta("ocarina_presence")["FlagName"], "My_Flag", "the new flag of " + each.name)
        	await edit("Parameters", "Range", 9.0)
        	same(first.get_meta("ocarina_params"), {"Range": 9.0, "IsSleep": true, "Kind": 2, "Team": "west"}, "the first's parameters")
        	same(second.get_meta("ocarina_params"), {"Range": 9.0}, "the second's parameters")
        	await undo(first)
        	expect([first, second, third].all(func(each): return not each.has_meta("ocarina_params")), "an undo left some")
        	await revert("Condition", "shown")
        	expect([first, second, third].all(func(each): return not each.has_meta("ocarina_presence")), "the arrow left some")
        	await select([first, chest, tree])
        	expect(section("Parameters") == null and section("Contents") == null, "unlike actors share parameters")
        	await edit("Connections", "follows_rail", walk)
        	expect([first, chest, tree].all(func(each): return each.has_meta("ocarina_rail")), "not all follow the rail")
        	await undo(first)

        	# A duplicate, a new actor, a prop, and a building's part with no model.
        	var copy = first.duplicate()
        	first.get_parent().add_child(copy, true)
        	copy.owner = root
        	await select([copy])
        	same(value("Actor", "placement"), "New, a copy of 0x00000000000000a1 in KokiriForest_Child_Static", "a duplicate")
        	same(value("Condition", "shown"), ALWAYS, "a duplicate's condition")
        	same(value("Parameters", "Range"), 3.5, "a duplicate's parameter")
        	await edit("Parameters", "Range", 7.0)
        	expect(copy.has_meta("ocarina_params") and not first.has_meta("ocarina_params"), "a duplicate changes the one it copies")
        	await select([first])
        	same(value("Actor", "placement"), "0x00000000000000a1 in KokiriForest_Child_Static", "the one that was copied")
        	var added = load("res://models/Enemy_Test/Enemy_Test.tscn").instantiate()
        	var prop = load("res://props/Table/Table.tscn").instantiate()
        	var part = Marker3D.new()
        	part.set_meta("ocarina_prefab_source", "__BANK__#00000000000000a1")
        	part.set_meta("ocarina_prefab_actor", "Enemy_Test")
        	for each in [added, prop]:
        		each.set_meta("ocarina_new_hash", "4000000000000abc")
        	for each in [added, prop, part]:
        		root.add_child(each, true)
        		each.owner = root
        		await select([each])
        		expect(value("Actor", "placement").begins_with("New"), "%s is not new" % each.name)
        		await edit("Condition", "shown", WHILE_ON)
        		await edit("Condition", "flag", "My_Flag")
        		expect(each.has_meta("ocarina_presence"), "%s has no condition" % each.name)
        		await edit("Connections", "links_to", first)
        		expect(each.has_meta("ocarina_link"), "%s has no link" % each.name)
        	expect(section("Parameters") != null, "a marker has no parameters")
        	same(value("Parameters", "Range"), 3.5, "a building's part has its placement's parameters")
        	await edit("Parameters", "Range", 2.0)
        	same(part.get_meta("ocarina_params")["Team"], "west", "a part's other parameters")
        	await select([added])
        	same(value("Parameters", "Range"), 2.5, "a new actor's parameter")
        	await edit("Parameters", "Range", 6.0)
        	same(added.get_meta("ocarina_params"), {"Range": 6.0}, "a new actor's parameters")
        	await select([prop])
        	await edit("Connections", "follows_rail", walk)
        	expect(says("Connections", "do not follow rails"), "nothing says that a prop follows no rail")
        	# What is no placed actor has none of this.
        	await select([walk])
        	expect(section("Actor") == null, "a rail is shown as an actor")

        	# All five settings, saved with the scene and read back.
        	EditorInterface.reload_scene_from_path(SCENE)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	first = find(root, "a1")
        	second = find(root, "a2")
        	expect(not first.has_meta("ocarina_params") and root.get_node_or_null("Walk") == null, "the scene was not read again")
        	walk = rail(root)
        	await select([first])
        	await edit("Parameters", "Range", 5.0)
        	await edit("Parameters", "Team", "east")
        	await edit("Connections", "links_to", second)
        	await edit("Connections", "links_to_2", find(root, "a3"))
        	await edit("Condition", "shown", ALWAYS)
        	await select([second])
        	await edit("Connections", "links_to", first)
        	await edit("Connections", "follows_rail", walk)
        	await edit("Condition", "shown", WHILE_OFF)
        	await edit("Condition", "flag", "My_Flag")
        	await select([find(root, "c1")])
        	await edit("Contents", "holds", "Item_Compass")
        	await edit("Contents", "opening_scene", "Well_GetCompass")
        	EditorInterface.save_scene()
        	await wait(10)
        	EditorInterface.reload_scene_from_path(SCENE)
        	await wait(10)
        	root = EditorInterface.get_edited_scene_root()
        	await select([find(root, "a2")])
        	same(value("Condition", "flag"), "My_Flag", "the flag after a save")
        	same(value("Condition", "shown"), WHILE_OFF, "the condition after a save")
        	same(value("Connections", "links_to"), find(root, "a1"), "the link after a save")
        	same(value("Connections", "follows_rail"), root.get_node("Walk"), "the rail after a save")
        	await select([find(root, "a1")])
        	same(value("Parameters", "Team"), "east", "the parameter after a save")

        	# An actor both ages share.
        	EditorInterface.open_scene_from_path(SHARED)
        	await wait(10)
        	var twin = find(EditorInterface.get_edited_scene_root(), "d1")
        	await select([twin])
        	same(value("Actor", "childplacement"), "0x00000000000000d1 in KokiriForest_Child_Static", "the child's placement")
        	same(value("Actor", "adultplacement"), "0x00000000000000e1 in KokiriForest_Adult_Static", "the adult's placement")
        	twin.set_meta("ocarina_params", {"Speed": 3.0})
        	await select([twin])
        	same(value("Child parameters", "Speed"), 3.0, "an older set for both ages")
        	await revert("Adult parameters", "Speed")
        	same(value("Adult parameters", "Speed"), 1.0, "the adult's own")
        	same(value("Child parameters", "Speed"), 3.0, "the child's, still the older one")
        	twin.remove_meta("ocarina_params")
        	twin.remove_meta("ocarina_adult_params")
        	await select([twin])
        	await edit("Child parameters", "Speed", 4.0)
        	same(twin.get_meta("ocarina_child_params"), {"Speed": 4.0}, "the child's parameters")
        	expect(not twin.has_meta("ocarina_adult_params"), "the adult's were set too")
        	# One of each age with no time between them. With one name Godot would make them one step, whose undo is the
        	# child's alone. The steps before are far enough back not to be merged with.
        	await get_tree().create_timer(1.0).timeout
        	var fields = [row("Child parameters", "Speed"), row("Adult parameters", "Speed")]
        	fields[0].emit_changed(fields[0].get_edited_property(), 5.0)
        	fields[1].emit_changed(fields[1].get_edited_property(), 2.0)
        	await wait()
        	same(twin.get_meta("ocarina_adult_params", {}), {"Speed": 2.0}, "the adult's parameters")
        	await undo(twin)
        	expect(not twin.has_meta("ocarina_adult_params"), "an undo left the adult's")
        	same(twin.get_meta("ocarina_child_params", {}), {"Speed": 5.0}, "the child's after an undo of the adult's")
        	await edit("Child parameters", "Speed", 4.0)
        	EditorInterface.save_scene()
        	await wait(10)

        	# No dump: one line says so, and what needs none still works.
        	var kept = FileAccess.get_file_as_string("res://.ocarina/project.json")
        	var settings = JSON.parse_string(kept)
        	for nowhere in ["", "C:/nowhere/at/all"]:
        		settings["dump"] = nowhere
        		write("res://.ocarina/project.json", JSON.stringify(settings))
        		EditorInterface.inspect_object(EditorInterface.get_edited_scene_root())
        		await select([twin])
        		expect(says("Actor", "The game dump cannot be read"), "nothing says that there is no dump")
        		expect(section("Child parameters") == null, "there are parameters without a dump")
        	await edit("Condition", "shown", ALWAYS)
        	same(twin.get_meta("ocarina_presence"), {}, "a condition without a dump")
        	await undo(twin)
        	write("res://.ocarina/project.json", kept)
        	print("INSPECTOR done")
        	get_tree().quit()

        func write(path, text):
        	var file = FileAccess.open(path, FileAccess.WRITE)
        	file.store_string(text)
        	file.close()

        func rail(root):
        	var made = Path3D.new()
        	made.name = "Walk"
        	made.curve = Curve3D.new()
        	made.curve.add_point(Vector3(1, 0, 0))
        	made.curve.add_point(Vector3(1, 0, 6))
        	root.add_child(made)
        	made.owner = root
        	return made
        """;
}
