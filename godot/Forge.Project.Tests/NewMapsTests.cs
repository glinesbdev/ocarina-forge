using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Collection("Headless editor")]
[Trait("Area", "Maps")]
public sealed class NewMapsTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Table = "RSDB/GameBancInfo.Product.111.rstbl.byml";
    const string StartPos = "Banc/BancBasedResource/StartPos.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-newmaps-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public NewMapsTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(Table, BymlWriter.Dump(new List<object?>
        {
            Row("HyruleField_Child", "HyruleField"), Row("KokiriForest_Child", "KokiriForest"), Row("Market_Child", "Market"),
        }));
        // Hundreds of pieces, none of which the export is to speak of one by one.
        Game(Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = Enumerable.Range(1, 300).Select(i => (object?)new Dictionary<string, object?>
            {
                ["Gyaml"] = i == 1 ? "StartPos" : "Obj_Tree", ["Hash"] = new BymlU64(0xa00 + (ulong)i),
                ["Translate"] = new List<object?> { (float)(i % 17), 0f, (float)(i / 17) },
                ["Name"] = i == 1 ? "Forest" : "",
            }).Concat(
            [
                // An exit, which has no model: the map shows it as a marker, with the anchors it links to under it.
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "FieldAndDungeonEntranceEventRequestActor", ["Hash"] = new BymlU64(0xe01), ["Name"] = "Gate",
                    ["Translate"] = new List<object?> { 30f, 0f, 30f },
                    ["Dynamic"] = new Dictionary<string, object?>
                    {
                        ["NextBancParamNameChild"] = "HyruleField_Child", ["NextStartPosName"] = "A",
                    },
                    ["Links"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["Dst"] = new BymlU64(0xe02), ["Gyaml"] = "Reference", ["Src"] = new BymlU64(0xe01) },
                        new Dictionary<string, object?> { ["Dst"] = new BymlU64(0xe03), ["Gyaml"] = "Reference", ["Src"] = new BymlU64(0xe01) },
                    },
                },
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "DestinationAnchor", ["Hash"] = new BymlU64(0xe02), ["Name"] = "FieldDungeonEntranceGo",
                    ["Translate"] = new List<object?> { 32f, 0f, 30f },
                },
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "DestinationAnchor", ["Hash"] = new BymlU64(0xe03), ["Name"] = "HorsePos",
                    ["Translate"] = new List<object?> { 30f, 0f, 33f },
                },
                // Its trigger, the box the player walks into, tied to it by a logic group.
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Area", ["Hash"] = new BymlU64(0xe04),
                    ["Translate"] = new List<object?> { 30f, 0f, 28f },
                    ["Scale"] = new List<object?> { 5.5f, 5f, 11f },
                },
            ]).ToList(),
            ["AiGroups"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Hash"] = new BymlU64(0x6a5),
                    ["Logic"] = "Logic/Module/Common_FieldDungeonEntranceSet/Common_FieldDungeonEntranceSet_1.logic.module.ain",
                    ["References"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["Id"] = "Area_1", ["Path"] = "Area_1", ["Reference"] = new BymlU64(0xe04) },
                        new Dictionary<string, object?> { ["Id"] = "Exit_1", ["Path"] = "Exit_1", ["Reference"] = new BymlU64(0xe01) },
                    },
                },
            },
            ["FilePath"] = "Work/Banc/Scene/KokiriForest/KokiriForest_Child.bcett.json",
        }));
        Game("Banc/GameBancParam/KokiriForest_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?>
            {
                ["Banc"] = new Dictionary<string, object?>
                    { ["Main"] = "Work/Banc/Scene/KokiriForest/KokiriForest_Child.bcett.json" },
            }));
        Game("Banc/Market/Market_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>(),
        }));
        Game(StartPos, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["HyruleField_Child"] = new Dictionary<string, object?> { ["A"] = Spot(5, 0, 5) },
            // The map's default start and its named one stand in the same place, as the game's often do.
            ["KokiriForest_Child"] = new Dictionary<string, object?> { [""] = Spot(1, 0, 0), ["Forest"] = Spot(1, 0, 0) },
        }));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void ANewMapIsNumberedAfterTheLastAndKeepsItsSourcesAge()
    {
        Assert.Equal("Zz01_ForgeWoods_Child", NewMaps.NameFor("Forge woods!", "LostWood_Child", []));
        Assert.Equal("Zz03_Dungeon", NewMaps.NameFor("Dungeon (adult)", "ForestTemple",
            [new NewMapEntry { Name = "Zz01_A_Child" }, new NewMapEntry { Name = "Zz02_B" }]));
        Assert.Throws<InvalidOperationException>(() => NewMaps.NameFor(" - ", "ForestTemple", []));
        // Every new name sorts after the game's last map, and after the new maps made before it.
        Assert.True(string.CompareOrdinal("Zz01_A_Child", "ZoraRiver_Child") > 0);
        Assert.True(string.CompareOrdinal("Zz10_A", "Zz09_Zzzz") > 0);
    }

    [Fact]
    public void AddingAMapRefusesWhatCannotBeMade()
    {
        string project = Project();
        Assert.Throws<InvalidOperationException>(() => NewMaps.Add(project, "Woods", "NoSuchMap", blank: false));
        // A blank map needs a map with no terrain.
        Assert.Throws<InvalidOperationException>(() => NewMaps.Add(project, "Woods", "KokiriForest_Child", blank: true));
        Assert.Throws<InvalidOperationException>(() => NewMaps.Add(project, "Woods", "DarkLinkStage", blank: false));
        Assert.Empty(ManifestStore.LoadRequest(project).NewMaps);

        var (entry, bank) = NewMaps.Add(project, "Forge Woods", "KokiriForest_Child", blank: false);

        Assert.Equal("Zz01_ForgeWoods_Child", entry.Name);
        Assert.Equal("Banc/KokiriForest/Zz01_ForgeWoods_Child_Static.bcett.byml", bank);
        var saved = Assert.Single(ManifestStore.LoadRequest(project).NewMaps);
        Assert.Equal(("Forge Woods", "KokiriForest_Child", "copy"), (saved.Label, saved.From, saved.Kind));
        // Blocks lists it beside the game's maps.
        Assert.Equal([("Zz01_ForgeWoods_Child", "Forge Woods · child · yours")], NewMaps.Named(ManifestStore.LoadRequest(project)));
        Assert.Equal("Zz02_Square_Child", NewMaps.Add(project, "Square", "Market_Child", blank: true).Entry.Name);
    }

    [Fact]
    public void TheExportSaysOnceForEachMapThatItIsTheGamesFiles()
    {
        var request = new ProjectRequest
        {
            Dump = _dump,
            NewMaps = [new NewMapEntry { Name = "Zz01_ForgeWoods_Child", Label = "Forge Woods", From = "KokiriForest_Child" }],
        };
        var dump = NewMaps.Open(request);
        var warnings = new List<string>();

        var result = NewMapExport.Collect(dump, request, allowed: true, [], warnings);

        string warning = Assert.Single(warnings);
        Assert.Contains("Zz01_ForgeWoods_Child", warning);
        Assert.Contains("do not share", warning);
        var paths = result.Files.Select(file => file.Path).ToList();
        Assert.Contains("romfs/Banc/KokiriForest/Zz01_ForgeWoods_Child_Static.bcett.byml", paths);
        Assert.Contains("romfs/Banc/GameBancParam/Zz01_ForgeWoods_Child.game__banc__GameBancParam.bgyml", paths);
        Assert.Empty(result.Left);
        // The row goes after the game's, made from its source's, with the new map's own placements.
        var patch = JsonNode.Parse(result.Files.Single(file => file.Path == NewMapExport.TablePatch).Data)!;
        Assert.Equal(Table, (string?)patch["target"]);
        var row = patch["rows"]![0]!;
        Assert.Equal(("add", "Zz01_ForgeWoods_Child", "KokiriForest_Child"),
            ((string?)row["op"], (string?)row["key"], (string?)row["from"]));
        Assert.Equal("Work/Banc/Scene/KokiriForest/Zz01_ForgeWoods_Child.bcett.json", (string?)row["set"]!["BancMain"]);
        // The start points of its source, under its own name, beside every map's: a patch of the table, never a copy.
        Assert.DoesNotContain("romfs/" + StartPos, paths);
        var table = (Dictionary<string, object?>)Apply(dump.ReadByml(StartPos), JsonNode.Parse(result.Files.Single(file =>
            file.Path == $"{NewMapExport.Patches}/{StartPos}.json").Data)!["ops"]!.AsArray())!;
        Assert.Equal(["HyruleField_Child", "KokiriForest_Child", "Zz01_ForgeWoods_Child"], table.Keys);
        Assert.Equal(["", "Forest"], ((Dictionary<string, object?>)table["Zz01_ForgeWoods_Child"]!).Keys);

        // Without game files, the map is left out with one warning, and its changes with it.
        warnings.Clear();
        var left = NewMapExport.Collect(dump, request, allowed: false, [], warnings);
        Assert.Empty(left.Files);
        Assert.Contains("Banc/KokiriForest/Zz01_ForgeWoods_Child_Static.bcett.byml", left.Left);
        Assert.Contains("Use game files where patches cannot", Assert.Single(warnings));
    }

    [Fact]
    public void ANewStaticPlacementWithNoCollisionRowGoesToTheDynamicLayer()
    {
        const string market = "Banc/Market/Market_Child_Static.bcett.byml";
        string dynamic = Bank.Replace("_Static.", "_Dynamic.");
        Game(dynamic, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>() }));
        // A wall of the game's, with a row in the baked collision, and a shield in a shop, with none.
        Game("Banc/Town/Town_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Gyaml"] = "Land_Wall_A_01", ["Hash"] = new BymlU64(0xb1), ["Translate"] = new List<object?> { 1f, 0f, 0f } },
                new Dictionary<string, object?> { ["Gyaml"] = "Shop_Shield", ["Hash"] = new BymlU64(0xb2), ["Translate"] = new List<object?> { 2f, 0f, 0f } },
                new Dictionary<string, object?> { ["Gyaml"] = "Obj_StepSwitch_A_01", ["Hash"] = new BymlU64(0xb3), ["Translate"] = new List<object?> { 3f, 0f, 0f } },
            },
        }));
        Game("Phive/StaticCompoundBody/Town/Town_Child.Nin_Ounce_NVN2.bphsc", Import.Tests.CompoundFixture.File(new Import.Tests.CompoundFixture.Actor(0xb1, [1, 0, 0]),
            new Import.Tests.CompoundFixture.Actor(0xb3, [3, 0, 0])));
        static LongshotPackage.PlacementAddition Placed(ulong hash, uint? srt = null,
            IReadOnlyDictionary<string, object?>? extra = null, string actor = "Land_Wall_A_01") =>
            new(hash, actor, [0, 0, 0], [0, 0, 0], [1, 1, 1], SrtHash: srt, Extra: extra);
        // A shopkeeper that links to its anchor, as a prefab brings them: the anchor has no link of its own.
        var links = new Dictionary<string, object?>
        {
            ["Links"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Dst"] = new BymlU64(0x4000000000000006), ["Gyaml"] = "Reference", ["Name"] = "Reference",
                    ["Src"] = new BymlU64(0x4000000000000005),
                },
            },
        };
        var additions = new Dictionary<string, List<LongshotPackage.PlacementAddition>>
        {
            // Bare, with a collision row, linked to the map's own placement, and a link's two ends among the new ones.
            [Bank] = [Placed(0x4000000000000001), Placed(0x4000000000000002, 2), Placed(0x4000000000000003),
                Placed(0x4000000000000005, extra: links), Placed(0x4000000000000006), Placed(0x4000000000000007)],
            // A map with no dynamic file keeps it, with a warning.
            [market] = [Placed(0x4000000000000004), Placed(0x4000000000000008, actor: "Shop_Shield"),
                Placed(0x4000000000000009, actor: "Obj_StepSwitch_A_01")],
        };
        var changes = new Dictionary<string, LongshotPackage.BankChanges> { [Bank] = new() };
        changes[Bank].Links.Add(new LongshotPackage.PlacementLink(0x4000000000000003, 0xa02, Rail: false));
        // A member of a placement group stays with its group, which the static file's header names.
        changes[Bank].PlacementGroups.Add(new LongshotPackage.PlacementGroupAddition(0x900,
            new Dictionary<string, object?>(), [], [0x4000000000000007], 0, LongshotPackage.GroupHeader.List, 0, false));
        var warnings = new List<string>();

        NewPlacements.ToDynamicLayer(DumpFolder.Open(_dump), additions, changes, warnings);

        Assert.Equal([0x4000000000000001ul], additions[dynamic].Select(placed => placed.Hash));
        // (the anchor stays with the placement that links to it: a link from the static file to the dynamic one finds
        // nothing, and an event that follows it crashes the game)
        Assert.Equal([0x4000000000000002ul, 0x4000000000000003, 0x4000000000000005, 0x4000000000000006,
                0x4000000000000007],
            additions[Bank].Select(placed => placed.Hash));
        Assert.Equal([0x4000000000000004ul, 0x4000000000000008, 0x4000000000000009], additions[market].Select(placed => placed.Hash));
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, warning => warning.StartsWith($"{Bank}: Land_Wall_A_01 x4 may not show") && warning.Contains("linked or grouped"));
        // (nothing is said of the shield: the game's own show without a row; nor of the step switch: a mod's own was pressed without one)
        Assert.Contains(warnings, warning => warning.StartsWith($"{market}: Land_Wall_A_01 may not show") && warning.Contains("no dynamic layer"));

        // A character with a day stays where its schedule looks for it.
        var day = new Dictionary<string, List<LongshotPackage.PlacementAddition>> { [Bank] = [Placed(0x4000000000000001), Placed(0x4000000000000009)] };
        NewPlacements.ToDynamicLayer(DumpFolder.Open(_dump), day, new Dictionary<string, LongshotPackage.BankChanges>(), [], new HashSet<ulong> { 0x4000000000000001 });
        Assert.Equal([0x4000000000000001ul], day[Bank].Select(placed => placed.Hash));
    }

    [Fact]
    public void ABarePlacementGetsTheNamedAnchorsItsGamePlacementLinksTo()
    {
        string dynamic = Bank.Replace("_Static.", "_Dynamic.");
        const string gate = "FieldAndDungeonEntranceEventRequestActor";
        // (the game's gate stands unturned at 30, 0, 30 with its anchors 2 m along X and 3 m along Z; this one is a
        // quarter turn about the up axis at 100, 5, 100)
        var additions = new Dictionary<string, List<LongshotPackage.PlacementAddition>>
        {
            [dynamic] =
            [
                new(0x4000000000000001, gate, [100, 5, 100], [0, (float)(Math.PI / 2), 0], [1, 1, 1]),
                new(0x4000000000000002, "Obj_Tree", [0, 0, 0], [0, 0, 0], [1, 1, 1]),
                new(0x4000000000000003, gate, [0, 0, 0], [0, 0, 0], [1, 1, 1]),
            ],
        };
        var changes = new Dictionary<string, LongshotPackage.BankChanges> { [dynamic] = new() };
        // (one linked in the map already is left as it is)
        changes[dynamic].Links.Add(new LongshotPackage.PlacementLink(0x4000000000000003, 0xa02, Rail: false));
        var warnings = new List<string>();

        Assert.Equal(2, NewPlacements.NamedAnchors(DumpFolder.Open(_dump), additions, changes, warnings));

        var list = additions[dynamic];
        Assert.Equal(5, list.Count);
        var anchors = list.Skip(3).ToList();
        Assert.All(anchors, anchor => Assert.Equal("DestinationAnchor", anchor.Gyaml));
        Assert.Equal(["FieldDungeonEntranceGo", "HorsePos"], anchors.Select(anchor => (string?)anchor.Extra!["Name"]));
        Assert.Equal([100f, 5f, 98f], anchors[0].Translate.Select(value => MathF.Round(value, 3)));
        Assert.Equal([103f, 5f, 100f], anchors[1].Translate.Select(value => MathF.Round(value, 3)));
        Assert.Equal((float)(Math.PI / 2), anchors[0].Rotate[1], 4);
        var links = ((List<object?>)list[0].Extra!["Links"]!).Cast<Dictionary<string, object?>>().ToList();
        Assert.Equal(anchors.Select(anchor => anchor.Hash), links.Select(link => PlacementMap.Hash(link["Dst"])));
        Assert.All(links, link => Assert.Equal(0x4000000000000001ul, PlacementMap.Hash(link["Src"])));
        Assert.Null(list[1].Extra);
        Assert.Null(list[2].Extra);
        Assert.Contains($"{gate} (2)", Assert.Single(warnings));

        // (the same export makes the same anchors)
        var again = new Dictionary<string, List<LongshotPackage.PlacementAddition>>
        {
            [dynamic] = [new(0x4000000000000001, gate, [100, 5, 100], [0, (float)(Math.PI / 2), 0], [1, 1, 1])],
        };
        NewPlacements.NamedAnchors(DumpFolder.Open(_dump), again, changes, []);
        Assert.Equal(anchors.Select(anchor => anchor.Hash), again[dynamic].Skip(1).Select(anchor => anchor.Hash));

        // One with a day is placed by Longshot, which gives it no such links: said, and left as it is.
        var day = new Dictionary<string, List<LongshotPackage.PlacementAddition>>
        {
            [dynamic] = [new(0x4000000000000001, gate, [100, 5, 100], [0, 0, 0], [1, 1, 1])],
        };
        warnings.Clear();
        Assert.Equal(0, NewPlacements.NamedAnchors(DumpFolder.Open(_dump), day, changes, warnings, days: new HashSet<ulong> { 0x4000000000000001 }));
        Assert.Null(Assert.Single(day[dynamic]).Extra);
        Assert.Contains("with a day of yours", Assert.Single(warnings));
    }

    [GodotFact]
    public async Task HeadlessANewMapIsImportedEditedAndExported()
    {
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, GodotRun.Forge("new", _dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));
        var (entry, bank) = NewMaps.Add(project, "Forge Woods", "KokiriForest_Child", blank: false);
        MapAdding.Apply(project, NewMaps.Open(ManifestStore.LoadRequest(project)), [bank], replaceExisting: false);
        Assert.Equal(0, GodotRun.Forge("reimport", project));
        var paths = MapPaths.ForBanc(bank);
        Assert.True(File.Exists(ProjectPaths.Disk(project, paths.Scene)), paths.Scene);

        // A tree of the new map moved, and the game map's exit pointed at the new map.
        File.WriteAllText(Path.Combine(project, "edit.gd"), $$"""
            extends SceneTree

            func _init():
            	var path = "{{paths.Actors}}"
            	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
            	var tree = find(root, "Obj_Tree_a05")
            	if tree == null:
            		printerr("no tree")
            		quit(1)
            		return
            	print("tree under ", tree.get_parent().name)
            	tree.position = Vector3(40, 0, 2)
            	# The start point moved, a new one made by duplicating it, and the exit moved with its anchors and trigger.
            	var start = find(root, "Start_Forest")
            	var gate_here = find(root, "Exit_Gate")
            	if start == null or gate_here == null or find(gate_here, "Anchor_HorsePos") == null or find(gate_here, "Trigger_e04") == null:
            		printerr("no start point, exit, anchor or trigger")
            		quit(1)
            		return
            	print("start under ", start.get_parent().name)
            	start.position = Vector3(20, 0, 20)
            	var arrive = start.duplicate()
            	arrive.name = "Start_Arrive"
            	start.get_parent().add_child(arrive)
            	arrive.owner = root
            	arrive.position = Vector3(22, 0, 20)
            	gate_here.position = Vector3(35, 0, 30)
            	save(root, path)
            	var forest_path = "{{MapPaths.ForBanc(Bank).Actors}}"
            	var forest = load(forest_path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
            	var gate = find(forest, "Exit_Gate")
            	if gate == null:
            		printerr("no exit")
            		quit(1)
            		return
            	print("exit under ", gate.get_parent().name, " leads to ", gate.get_meta("ocarina_params")["NextBancParamNameChild"])
            	var settings = gate.get_meta("ocarina_params")
            	settings["NextBancParamNameChild"] = "{{entry.Name}}"
            	gate.set_meta("ocarina_params", settings)
            	save(forest, forest_path)
            	quit()

            func save(root, path):
            	var scene = PackedScene.new()
            	scene.pack(root)
            	ResourceSaver.save(scene, path)

            func find(node, name):
            	if String(node.name) == name:
            		return node
            	for child in node.get_children():
            		var found = find(child, name)
            		if found != null:
            			return found
            	return null
            """);
        string edit = await GodotRun.Passes(project, "--script", "res://edit.gd");
        // Actors are grouped by kind under their area, and exits are markers in a group of their own.
        Assert.Contains("tree under Obj", edit);
        Assert.Contains("exit under Exits leads to HyruleField_Child", edit);
        Assert.Contains("start under StartPoints", edit);
        // The Add maps dock sets the dungeon the new map belongs to.
        Game($"{NewMapSource.DungeonFolder}/BottomOfTheWell.game__scene__DungeonParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?> { ["TargetGameData"] = new BymlU32(996379930) }));
        Game(DungeonTableFile, BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "BottomOfTheWell", ["TargetGameData"] = new BymlU32(996379930) },
            new Dictionary<string, object?> { ["__RowId"] = NewMaps.OwnDungeon, ["TargetGameData"] = new BymlU32(6) },
        }));
        Game($"{NewMapSource.DungeonFolder}/{NewMaps.OwnDungeon}.game__scene__DungeonParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?> { ["TargetGameData"] = new BymlU32(6) }));
        // (a project that took it by the game's name, before it was offered as the map's own)
        NewMaps.SetDungeon(project, entry.Name, NewMaps.OwnDungeon);
        File.WriteAllText(Path.Combine(project, "dungeon.gd"), """
            extends SceneTree

            func _initialize():
            	create_timer(60).timeout.connect(func(): quit(2))
            	var dock = load("res://addons/ocarina_forge/MapAddDock.cs").new()
            	dock.name = "AddMaps"
            	root.add_child(dock)
            	check.call_deferred(dock)

            func check(dock):
            	await process_frame
            	dock.ShowPage()
            	var own = dock.find_child("OwnFold", true, false)
            	print("own maps shown ", own.visible)
            	own.expand()
            	var maps = dock.find_child("DungeonMap", true, false)
            	var dungeon = dock.find_child("Dungeon", true, false)
            	if maps == null or dungeon == null:
            		var children = []
            		for child in dock.get_children(true):
            			children.append(String(child.name))
            		print("dungeon controls missing, children: ", ", ".join(children), " script ", dock.get_script())
            		quit(3)
            		return
            	print("dungeon maps ", maps.item_count, " ", maps.get_item_metadata(maps.selected))
            	var names = []
            	for i in dungeon.item_count:
            		names.append(dungeon.get_item_text(i))
            	print("dungeons ", ", ".join(names), " chosen ", dungeon.selected)
            	var note = dock.find_child("OwnDungeonNote", true, false)
            	print("its note ", note.visible)
            	dungeon.select(2)
            	dungeon.item_selected.emit(2)
            	print("then its note ", note.visible)
            	print("said ", dock.find_child("Status", true, false).text)
            	quit()
            """);
        string chose = await GodotRun.Passes(project, "--script", "res://dungeon.gd");
        Assert.Contains("own maps shown true", chose);
        Assert.Contains($"dungeon maps 1 {entry.Name}", chose);
        Assert.Contains("dungeons As KokiriForest_Child: none, Its own, BottomOfTheWell chosen 1", chose);
        Assert.Contains("\nits note true", chose);
        Assert.Contains("then its note false", chose);
        Assert.Contains($"said {entry.Name} belongs to BottomOfTheWell", chose);
        Assert.Equal("BottomOfTheWell", Assert.Single(ManifestStore.LoadRequest(project).NewMaps).Dungeon);
        string mods = Path.Combine(_root, "mods");
        string log = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/new-map");

        string mod = Path.Combine(mods, "new-map");
        // The map's own files, as copies of its source's, under its name.
        Assert.True(File.Exists(Path.Combine(mod, "romfs", bank)), log);
        string param = Path.Combine(mod, "romfs", "Banc", "GameBancParam",
            "Zz01_ForgeWoods_Child.game__banc__GameBancParam.bgyml");
        Assert.True(File.Exists(param));
        Assert.Equal(NewMapSource.DungeonParamPath("Zz01_ForgeWoods_Child"),
            ((Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(param))!)["DungeonParam"]);
        var own = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(Path.Combine(mod, "romfs",
            NewMapSource.DungeonFile("Zz01_ForgeWoods_Child"))))!;
        Assert.Equal((true, new BymlU32(996379930)), (own["IsFieldData"], own["TargetGameData"]));
        Assert.True(File.Exists(Path.Combine(mod, NewMapExport.DungeonTablePatch)));
        Assert.True(File.Exists(Path.Combine(mod, NewMapExport.TablePatch)));
        // The move is a patch of the new map's own file, not of the game's; the exit, a patch of the game's map.
        var patches = Directory.EnumerateFiles(Path.Combine(mod, "patches"), "*.json", SearchOption.AllDirectories)
            .Select(File.ReadAllText).ToList();
        string moved = Assert.Single(patches, text => text.Contains("a05\""));
        Assert.Contains("Zz01_ForgeWoods_Child_Static", moved);
        // The start point, the exit, its anchors and its trigger moved in the new map's file.
        foreach (string hash in new[] { "a01\"", "e01\"", "e02\"", "e03\"", "e04\"" }) Assert.Contains(hash, moved);
        string added = Assert.Single(patches, text => text.Contains("\"Arrive\"") && text.Contains("placements"));
        Assert.Contains("Zz01_ForgeWoods_Child", added);
        // Where the player arrives: the new map's moved start, under every name that stood there, and the new one.
        Assert.False(File.Exists(Path.Combine(mod, "romfs", StartPos)));
        var table = (Dictionary<string, object?>)Apply(DumpFolder.Open(_dump).ReadByml(StartPos), JsonNode.Parse(
            File.ReadAllText(Path.Combine(mod, NewMapExport.Patches, StartPos + ".json")))!["ops"]!.AsArray())!;
        float[] Trans(string map, string name) => [.. ((List<object?>)((Dictionary<string, object?>)
            ((Dictionary<string, object?>)table[map]!)[name]!)["Trans"]!).Select(Convert.ToSingle)];
        Assert.Equal([20f, 0, 20], Trans("Zz01_ForgeWoods_Child", ""));
        Assert.Equal([20f, 0, 20], Trans("Zz01_ForgeWoods_Child", "Forest"));
        Assert.Equal([22f, 0, 20], Trans("Zz01_ForgeWoods_Child", "Arrive"));
        Assert.Equal([1f, 0, 0], Trans("KokiriForest_Child", "Forest"));
        string exit = Assert.Single(patches, text => text.Contains("NextBancParamNameChild"));
        Assert.Contains("KokiriForest_Child_Static", exit);
        Assert.Contains("e01\"", exit);
        Assert.Contains("\"Zz01_ForgeWoods_Child\"", exit);
        Assert.DoesNotContain("NextStartPosName", exit);
        // One line about the new map, however many pieces it has.
        Assert.Single(log.Split('\n'), line => line.Contains("Zz01_ForgeWoods_Child (") && line.Contains("do not share"));
        Assert.DoesNotContain("duplicate exported", log);
    }

    /// <summary>A blank map keeps the start points of the map it was made from, over nothing: an added one of the same name is where Link arrives.</summary>
    [GodotFact]
    public async Task HeadlessAnAddedStartPointTakesThePlaceOfABlankMapsOwn()
    {
        Game("Banc/Market/Market_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            // (this one the game's exit of the same name receives Link at)
            ["Actors"] = new List<object?> { Placed("FieldAndDungeonEntranceEventRequestActor", 0xb01, 70, "Way", NewExits.Settings("HyruleField_Child", "", "A")) },
        }));
        Game("Banc/Market/Market_Child_Dynamic.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            // The game has two of one name here, and its table the second.
            ["Actors"] = new List<object?> { Placed("StartPos", 0xb11, 71, "Way"), Placed("StartPos", 0xb12, 80, "Spot"), Placed("StartPos", 0xb13, 90, "Spot") },
        }));
        Game("Banc/GameBancParam/Market_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Banc"] = new Dictionary<string, object?> { ["Main"] = "Work/Banc/Scene/Market/Market_Child.bcett.json" },
        }));
        Game(StartPos, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["HyruleField_Child"] = new Dictionary<string, object?> { ["A"] = Spot(5, 0, 5) },
            ["KokiriForest_Child"] = new Dictionary<string, object?> { ["Forest"] = Spot(1, 0, 0) },
            ["Market_Child"] = new Dictionary<string, object?> { ["Spot"] = Spot(90, 0, 0), ["Way"] = Spot(71, 0, 0) },
        }));
        string project = Path.Combine(_root, "blank");
        Assert.Equal(0, GodotRun.Forge("new", _dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));
        var (entry, bank) = NewMaps.Add(project, "Cave", "Market_Child", blank: true);
        MapAdding.Apply(project, NewMaps.Open(ManifestStore.LoadRequest(project)), [bank], replaceExisting: false);
        Assert.Equal(0, GodotRun.Forge("reimport", project));

        // Start points of the author's own: a name the map has, one that an exit has too, one twice, and what is no name.
        File.WriteAllText(Path.Combine(project, "edit.gd"), $$"""
            extends SceneTree

            func _init():
            	var path = "{{MapPaths.ForBanc(bank).Scene}}"
            	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
            	var group = Node3D.new()
            	group.name = "StartPoints"
            	root.add_child(group)
            	group.owner = root
            	for item in [["Start_Spot", 3], ["Start_Way", 4], ["Start_Mine", 5], ["Start_No name", 6]]:
            		var start = Marker3D.new()
            		start.name = item[0]
            		start.set_meta("ocarina_marker", "start")
            		start.position = Vector3(item[1], 0, 0)
            		group.add_child(start)
            		start.owner = root
            	var scene = PackedScene.new()
            	scene.pack(root)
            	ResourceSaver.save(scene, path)
            	quit()
            """);
        await GodotRun.Passes(project, "--script", "res://edit.gd");
        string mods = Path.Combine(_root, "mods");
        string log = await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/blank");

        string romfs = Path.Combine(mods, "blank", "romfs");
        Assert.False(File.Exists(Path.Combine(romfs, StartPos)));
        var ops = JsonNode.Parse(File.ReadAllText(Path.Combine(mods, "blank", NewMapExport.Patches, StartPos + ".json")))!["ops"]!.AsArray();
        var table = (Dictionary<string, object?>)((Dictionary<string, object?>)Apply(DumpFolder.Open(_dump).ReadByml(StartPos), ops)!)[entry.Name]!;
        float X(string name) => Convert.ToSingle(((List<object?>)((Dictionary<string, object?>)table[name]!)["Trans"]!)[0]);
        Assert.Equal((3f, 71f, 5f), (X("Spot"), X("Way"), X("Mine")));
        Assert.DoesNotContain("No name", table.Keys);
        Assert.Contains("Start_Way: this new start point is not exported: the map has a start point named Way already. Name its node Start_<name>", log);
        Assert.Contains("this new start point is not exported: No name is no name for one.", log);
        Assert.DoesNotContain("Start_Spot: this new start point", log);
        // Both of the map's own of that name stand where the author's does.
        string moved = string.Join('\n', Directory.EnumerateFiles(Path.Combine(mods, "blank", "patches"), "*.json", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("b12\"", moved);
        Assert.Contains("b13\"", moved);
        Assert.DoesNotContain("b11\"", moved);
        // The game shows the map once it finds an exit of the start point's name, so each has one.
        Assert.Contains("\"Spot\"", moved);
        Assert.Contains("\"Mine\"", moved);

        static object Placed(string actor, ulong hash, float x, string name, Dictionary<string, object?>? settings = null)
        {
            var placed = new Dictionary<string, object?>
                { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Name"] = name, ["Translate"] = new List<object?> { x, 0f, 0f } };
            if (settings is not null) placed["Dynamic"] = settings;
            return placed;
        }
    }

    string Project()
    {
        string project = Path.Combine(_root, "plain");
        Directory.CreateDirectory(project);
        ManifestStore.SaveRequest(project, new ProjectRequest { Dump = _dump, SelectedBancs = [Bank] });
        return project;
    }

    /// <summary>A project with two new maps imported: each its scene, actors and an event script, and Godot's ids.</summary>
    (string Project, NewMapEntry First, NewMapEntry Second) TwoNewMaps()
    {
        string project = Project();
        var (first, firstBank) = NewMaps.Add(project, "Forge Woods", "KokiriForest_Child", blank: false);
        var (second, secondBank) = NewMaps.Add(project, "Square", "Market_Child", blank: true);
        var request = ManifestStore.LoadRequest(project);
        request.SelectedBancs.AddRange([firstBank, secondBank]);
        request.Banc = secondBank;
        ManifestStore.SaveRequest(project, request);
        var manifest = new ManifestDocument { Banc = secondBank };
        foreach (var (entry, bank) in new[] { (first, firstBank), (second, secondBank) })
        {
            var paths = MapPaths.ForBanc(bank);
            string events = $"res://events/{entry.Name}_Field_ChildToAdult.cs";
            foreach (var (path, kind) in new[] { (paths.Scene, "map"), (paths.Actors, "map-actors"), (events, "event-script") })
            {
                // The sources of a map are its own files and the game's models it places.
                manifest.Files[path] = new ManifestEntry { Kind = kind, Sources = [bank, "Model/Obj_Tree.bfres.zs"] };
                Write(project, path, entry.Name);
                Write(project, path + ".uid", "uid://x");
            }
        }
        manifest.Files["res://models/Obj_Tree/Obj_Tree.tscn"] = new ManifestEntry
        {
            Kind = "model", Sources = ["Model/Obj_Tree.bfres.zs"],
        };
        Write(project, "res://models/Obj_Tree/Obj_Tree.tscn", "tree");
        ManifestStore.Save(project, manifest);
        // A game map with an exit to the second new map.
        Write(project, MapPaths.ForBanc(Bank).Actors, $"NextBancParamNameChild = \"{second.Name}\"");
        return (project, first, second);
    }

    static void Write(string project, string resPath, string text)
    {
        string file = ProjectPaths.Disk(project, resPath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    [Fact]
    public void OnlyTheNewestNewMapCanBeDeleted()
    {
        var (project, first, second) = TwoNewMaps();
        string before = File.ReadAllText(Path.Combine(project, ProjectPaths.Request));

        Assert.Equal(second.Name, NewMaps.Deletable(ManifestStore.LoadRequest(project))?.Name);
        var refused = Assert.Throws<InvalidOperationException>(() => NewMaps.Delete(project, first.Name));
        Assert.Contains($"Only the newest new map, {second.Name}", refused.Message);
        Assert.Throws<InvalidOperationException>(() => NewMaps.Delete(project, "Zz09_None"));
        Assert.Equal(before, File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
    }

    [Fact]
    public void DeletingTheNewestNewMapRemovesItsFilesAndKeepsItsNumber()
    {
        var (project, first, second) = TwoNewMaps();
        var paths = MapPaths.ForBanc(ManifestStore.LoadRequest(project).SelectedBancs[^1]);

        var plan = NewMaps.PlanDelete(project, second.Name);
        Assert.Equal(3, plan.Files.Count);
        // The exit that leads to it is named; the map's own files and the shared model are not.
        Assert.Equal([MapPaths.ForBanc(Bank).Actors], plan.Mentions);

        var (done, backup) = NewMaps.Delete(project, second.Name);

        foreach (string path in done.Files)
        {
            Assert.False(File.Exists(ProjectPaths.Disk(project, path)), path);
            Assert.False(File.Exists(ProjectPaths.Disk(project, path) + ".uid"), path);
            Assert.True(File.Exists(Path.Combine(backup, ProjectPaths.Disk(project, path)[(project.Length + 1)..])), path);
        }
        Assert.False(Directory.Exists(Path.GetDirectoryName(ProjectPaths.Disk(project, paths.Actors))));
        Assert.True(File.Exists(Path.Combine(backup, ".ocarina", "project.json")));
        // The first new map, the game's map and the shared model stay.
        Assert.True(File.Exists(ProjectPaths.Disk(project, "res://models/Obj_Tree/Obj_Tree.tscn")));
        var request = ManifestStore.LoadRequest(project);
        Assert.Equal([first.Name], request.NewMaps.Select(entry => entry.Name));
        Assert.Equal([second.Name], request.DeletedNewMaps);
        Assert.DoesNotContain(request.SelectedBancs, bank => bank.Contains(second.Name, StringComparison.Ordinal));
        Assert.DoesNotContain(second.Name, request.Banc, StringComparison.Ordinal);
        var manifest = ManifestStore.Load(project)!;
        Assert.Equal(4, manifest.Files.Count);
        Assert.DoesNotContain(second.Name, manifest.Banc, StringComparison.Ordinal);
        // Its number is not given out again, and the first map is now the one that can be deleted.
        Assert.Equal("Zz03_Again_Child", NewMaps.Add(project, "Again", "Market_Child", blank: true).Entry.Name);
        NewMaps.Delete(project, "Zz03_Again_Child");
        Assert.Equal(first.Name, NewMaps.Deletable(ManifestStore.LoadRequest(project))?.Name);
    }

    [Fact]
    public void ASharedNewMapNamesTheGamesFilesAndPatchesWhatItChanges()
    {
        string dynamic = Bank.Replace("_Static.", "_Dynamic.");
        Game(dynamic, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>() }));
        Game("Sound/Scenery/KokiriForest_Child.bgyml", [1, 2, 3]);
        var request = new ProjectRequest
        {
            Dump = _dump,
            NewMaps =
            [
                new NewMapEntry { Name = "Zz01_ForgeWoods_Child", Label = "Forge Woods", From = "KokiriForest_Child" },
                new NewMapEntry { Name = "Zz02_Empty_Child", Label = "Empty", From = "KokiriForest_Child", Kind = "blank" },
            ],
        };
        var dump = NewMaps.Open(request);
        var warnings = new List<string>();

        var result = NewMapExport.Collect(dump, request, allowed: true, [], warnings, share: true);

        // None of the game's files is in the mod: Longshot copies each, from the player's own game.
        Assert.DoesNotContain(result.Files, file => file.Path.StartsWith("romfs/", StringComparison.Ordinal));
        Assert.Contains(("Sound/Scenery/KokiriForest_Child.bgyml", "Sound/Scenery/Zz01_ForgeWoods_Child.bgyml"), result.Aliases);
        Assert.Contains((Bank, "Banc/KokiriForest/Zz02_Empty_Child_Static.bcett.byml"), result.Aliases);
        Assert.Contains(NewMapExport.RestartNote, warnings);
        Assert.All(warnings.Where(warning => warning.Contains("Zz0", StringComparison.Ordinal)),
            warning => Assert.Contains("holds none of the game's files", warning));

        // Each changed file's patch makes of the game's file exactly the file the new map serves.
        foreach (var (from, to) in result.Aliases)
        {
            var patch = result.Files.SingleOrDefault(file => file.Path == $"{NewMapExport.Patches}/{to}.json");
            if (to.StartsWith("Sound/", StringComparison.Ordinal))
            {
                Assert.Null(patch.Data);
                continue;
            }
            object? made = Byml.Load(dump.Read(from));
            if (patch.Data is not null)
            {
                var json = JsonNode.Parse(patch.Data)!;
                Assert.Equal(to, (string?)json["target"]);
                made = Apply(made, json["ops"]!.AsArray());
            }
            Assert.True(PatchValues.Same(Byml.Load(dump.Read(to)), made), to);
        }
        // The blank map keeps its start point and its exit with the anchors it links to: the 299 trees go.
        var blank = JsonNode.Parse(result.Files.Single(file =>
            file.Path == $"{NewMapExport.Patches}/Banc/KokiriForest/Zz02_Empty_Child_Static.bcett.byml.json").Data)!;
        Assert.True(blank["ops"]!.AsArray().Count(op => (string?)op!["op"] == "remove") == 299);

        // The tables gain each map's entry by a patch, made from its source's, not a whole copy of the game's file.
        var table = JsonNode.Parse(result.Files.Single(file =>
            file.Path == $"{NewMapExport.Patches}/Banc/BancBasedResource/StartPos.byml.json").Data)!;
        Assert.Equal(StartPos, (string?)table["target"]);
        var added = table["ops"]!.AsArray().Where(op => (string?)op!["op"] == "add").Select(op => (string?)op!["path"]);
        Assert.Equal(["/Zz01_ForgeWoods_Child", "/Zz02_Empty_Child"], added);
        // Longshot applies a mod's patch files in the byte order of their names, folder by folder: these first, since
        // the user's edits of the map (patches/Banc/..., patches/user/...) are made against what they give.
        string first = NewMapExport.Patches["patches/".Length..];
        Assert.All(new[] { "Banc", "blocks", "flows", "forge-new-maps.json", "user", "texts" },
            other => Assert.True(string.CompareOrdinal(first, other) < 0, other));

        // Forge's content module names them, after what it had.
        var files = new List<(string Path, byte[] Data)> { (ModOverlay.ContentModule, "sound({});\n"u8.ToArray()) };
        var manifest = ModOverlay.AddAliases(files, new ModManifest(), result.Aliases);
        Assert.Equal(ModOverlay.ContentModule, manifest.Content);
        Assert.Contains("content.add", manifest.Permissions);
        string module = System.Text.Encoding.UTF8.GetString(Assert.Single(files).Data);
        Assert.StartsWith("sound({});", module);
        Assert.Contains("import { alias } from \"longshot/content\";", module);
        Assert.Contains($"[\"{Bank}\", \"Banc/KokiriForest/Zz02_Empty_Child_Static.bcett.byml\"],", module);
    }

    [Fact]
    public void ASharedNewMapsGrownCollisionIsMadeFromTheGamesOnThePlayersPc()
    {
        const string source = "Phive/StaticCompoundBody/KokiriForest/KokiriForest_Child.bphsc";
        const string own = "Phive/StaticCompoundBody/KokiriForest/Zz01_ForgeWoods_Child.bphsc";
        Game(source, [1, 2, 3]);
        var request = new ProjectRequest
        {
            Dump = _dump,
            NewMaps = [new NewMapEntry { Name = "Zz01_ForgeWoods_Child", Label = "Forge Woods", From = "KokiriForest_Child" }],
        };
        var dump = NewMaps.Open(request);
        var warnings = new List<string>();

        // The export grew it: the game's file is named for it, and the patch goes over that (GameFileChanges).
        var result = NewMapExport.Collect(dump, request, allowed: true, ["romfs/" + own], warnings, share: true, made: ["romfs/" + own]);
        Assert.Contains((source, own), result.Aliases);
        Assert.DoesNotContain(result.Files, file => file.Path.StartsWith("romfs/", StringComparison.Ordinal));
        Assert.Contains("changed by patches. It holds none of the game's files.", warnings[0]);

        // One of the author's own is theirs: nothing is served in its place.
        warnings.Clear();
        result = NewMapExport.Collect(dump, request, allowed: true, ["romfs/" + own], warnings, share: true);
        Assert.DoesNotContain((source, own), result.Aliases);
        Assert.Contains($"1 is your own, from mod/romfs: {own}.", warnings[0]);
    }

    [Fact]
    public void ANewMapsDungeonIsSavedWithItAndExportedAsItsDungeonParam()
    {
        const string Well = "BottomOfTheWell";
        Game($"{NewMapSource.DungeonFolder}/{Well}.game__scene__DungeonParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?> { ["TargetGameData"] = new BymlU32(996379930) }));
        // The dungeon table: only a row whose keys count toward a dungeon can be chosen.
        Game(DungeonTableFile, BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = Well, ["TargetGameData"] = new BymlU32(996379930) },
            new Dictionary<string, object?> { ["__RowId"] = "KokiriForest_Child", ["IsFieldData"] = true },
        }));
        Game($"{NewMapSource.DungeonFolder}/KokiriForest_Child.game__scene__DungeonParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?> { ["IsFieldData"] = true }));
        // A map that names its dungeon through its parent, as the game's adult maps do.
        Game($"Banc/GameBancParam/{Well}.game__banc__GameBancParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?> { ["DungeonParam"] = NewMapSource.DungeonParamPath(Well) }));
        Game("Banc/GameBancParam/Well_Adult.game__banc__GameBancParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?> { ["$parent"] = $"Work/Banc/GameBancParam/{Well}.game__banc__GameBancParam.gyml" }));
        var game = DumpFolder.Open(_dump);
        Assert.Equal([Well], NewMaps.Dungeons(game));
        Assert.Equal(Well, NewMaps.DungeonOf(game, "Well_Adult"));
        Assert.Null(NewMaps.DungeonOf(game, "KokiriForest_Child"));
        Assert.Null(NewMaps.DungeonOf(game, "NoSuchMap"));

        string project = Project();
        var (entry, _) = NewMaps.Add(project, "Forge Woods", "KokiriForest_Child", blank: false);
        Assert.DoesNotContain("\"dungeon\"", File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
        Assert.Throws<InvalidOperationException>(() => NewMaps.SetDungeon(project, entry.Name, "NoSuchDungeon"));
        Assert.Throws<InvalidOperationException>(() => NewMaps.SetDungeon(project, entry.Name, "KokiriForest_Child"));
        Assert.Throws<InvalidOperationException>(() => NewMaps.SetDungeon(project, "Zz09_None", Well));

        Assert.Equal(("Its own", Well), (NewMaps.DungeonWord(NewMaps.OwnDungeon), NewMaps.DungeonWord(Well)));
        NewMaps.SetDungeon(project, entry.Name, Well);

        var request = ManifestStore.LoadRequest(project);
        Assert.Equal(Well, Assert.Single(request.NewMaps).Dungeon);
        Assert.Contains("\"dungeon\": \"BottomOfTheWell\"", File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
        var dump = NewMaps.Open(request);
        string param = $"Banc/GameBancParam/{entry.Name}.game__banc__GameBancParam.bgyml";
        var served = (Dictionary<string, object?>)dump.ReadByml(param)!;
        Assert.Equal(NewMapSource.DungeonParamPath(entry.Name), served["DungeonParam"]);
        // Only the parameter file names it: the placement files are as the source's.
        Assert.DoesNotContain("DungeonParam", ((Dictionary<string, object?>)dump.ReadByml(
            "Banc/KokiriForest/Zz01_ForgeWoods_Child_Static.bcett.byml")!).Keys);

        // A shared export patches it into the game's parameter file of the source, and makes the map's own dungeon
        // entry of the dungeon's, as a file and as a row of the dungeon table.
        var result = NewMapExport.Collect(dump, request, allowed: true, [], [], share: true);
        var patch = JsonNode.Parse(result.Files.Single(file => file.Path == $"{NewMapExport.Patches}/{param}.json").Data)!;
        Assert.Contains(patch["ops"]!.AsArray(), op => (string?)op!["path"] == "/DungeonParam"
            && (string?)op["value"] == NewMapSource.DungeonParamPath(entry.Name));
        string own = NewMapSource.DungeonFile(entry.Name);
        Assert.Contains((NewMapSource.DungeonFile(Well), own), result.Aliases);
        var entryPatch = JsonNode.Parse(result.Files.Single(file => file.Path == $"{NewMapExport.Patches}/{own}.json").Data)!;
        Assert.Contains(entryPatch["ops"]!.AsArray(), op => (string?)op!["path"] == "/IsFieldData");
        var rows = JsonNode.Parse(result.Files.Single(file => file.Path == NewMapExport.DungeonTablePatch).Data)!;
        Assert.Equal(DungeonTableFile, (string?)rows["target"]);
        var row = Assert.Single(rows["rows"]!.AsArray())!;
        Assert.Equal(("add", entry.Name, Well), ((string?)row["op"], (string?)row["key"], (string?)row["from"]));
        Assert.True((bool)row["set"]!["IsFieldData"]!);
        Assert.Single(row["set"]!["RoomParam"]!.AsArray());
        // Copies, when not shared: the entry's file is in the mod.
        var copies = NewMapExport.Collect(dump, request, allowed: true, [], [], share: false);
        Assert.Contains(copies.Files, file => file.Path == "romfs/" + own);
        Assert.Contains(copies.Files, file => file.Path == NewMapExport.DungeonTablePatch);

        // What is added to it loses its room; to a game map, it keeps it.
        var additions = new Dictionary<string, List<LongshotPackage.PlacementAddition>>(StringComparer.Ordinal)
        {
            [$"Banc/KokiriForest/{entry.Name}_Static.bcett.byml"] =
                [Added(0x1, new Dictionary<string, object?> { ["DefaultDungeonRoomIndex"] = 4, ["Depth"] = 2 }), Added(0x2, null)],
            [Bank] = [Added(0x3, new Dictionary<string, object?> { ["DefaultDungeonRoomIndex"] = 4 })],
        };
        var said = new List<string>();
        NewMapExport.DropRooms(dump, additions, said);
        Assert.Equal(new Dictionary<string, object?> { ["Depth"] = 2 },
            additions[$"Banc/KokiriForest/{entry.Name}_Static.bcett.byml"][0].Parameters);
        Assert.True(additions[Bank][0].Parameters!.ContainsKey("DefaultDungeonRoomIndex"));
        Assert.Contains(said, line => line.StartsWith($"{entry.Name}: 1 added pieces", StringComparison.Ordinal));
        // With no dungeon, the table is left alone.
        var none = new ProjectRequest
        {
            Dump = _dump, NewMaps = [new NewMapEntry { Name = entry.Name, Label = "x", From = "KokiriForest_Child" }],
        };
        Assert.DoesNotContain(NewMapExport.Collect(NewMaps.Open(none), none, allowed: true, [], [], share: false).Files,
            file => file.Path == NewMapExport.DungeonTablePatch);

        // Back to its source's: none, and the setting leaves the project's file.
        NewMaps.SetDungeon(project, entry.Name, null);
        request = ManifestStore.LoadRequest(project);
        Assert.Null(Assert.Single(request.NewMaps).Dungeon);
        Assert.DoesNotContain("DungeonParam", ((Dictionary<string, object?>)NewMaps.Open(request).ReadByml(param)!).Keys);
        Assert.DoesNotContain("\"dungeon\"", File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
    }

    const string DungeonTableFile = "RSDB/DungeonParam.Product.111.rstbl.byml";
    const string PlaceTableFile = "RSDB/Location.Product.111.rstbl.byml";

    [Fact]
    public void ANewMapNamedOnTheGameTextsPageIsAPlaceOfItsOwn()
    {
        // The Market: its place, a zone of it and one of the Temple of Time's door, its dog's draw, its name.
        Game("Banc/GameBancParam/Market_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?>
            {
                ["BaseLocation"] = NewMapSource.LocationPath("Market"), ["IsRaffleRichardAppearPos"] = true,
            }));
        Game("Banc/Market/Market_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                // The Market's zone shows only after a story scene, as the game's does.
                Zone(0x1, "Market", "HavePlayedEvent.Dm_HrlCastle_0005"), Zone(0x2, "TimeTemple"),
            },
        }));
        Game("Banc/BancBasedResource/LocationArea.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Market_Child"] = new Dictionary<string, object?>
            {
                ["Dungeon"] = new List<object?>(), ["LargeZone"] = new List<object?>(),
                ["Zone"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["LocationName"] = NewMapSource.LocationPath("Market") },
                    new Dictionary<string, object?> { ["LocationName"] = NewMapSource.LocationPath("TimeTemple") },
                },
            },
        }));
        Game(PlaceTableFile, BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["IsShowLocationUIFirstTimeInDemo"] = true, ["__RowId"] = NewMapSource.LocationPath("Market") },
        }));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("Market", "Hyrule Castle Town"u8.ToArray())]),
        }));
        Game("Mals/EUde.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("Market", "Marktplatz"u8.ToArray())]),
        }));
        var game = DumpFolder.Open(_dump);
        Assert.Equal("Market", NewMapSource.PlaceOf(game, "Market_Child"));
        Assert.Null(NewMapSource.PlaceOf(game, "KokiriForest_Child"));

        string project = Project();
        var (entry, _) = NewMaps.Add(project, "Forge Town", "Market_Child", blank: false);
        Assert.Equal("Zz01_ForgeTown", entry.PlaceName);
        string param = $"Banc/GameBancParam/{entry.Name}.game__banc__GameBancParam.bgyml";
        string bank = $"Banc/Market/{entry.Name}_Static.bcett.byml";

        // Until it is named it is the Market: only the dog's draw is gone, from every new map.
        var request = ManifestStore.LoadRequest(project);
        var dump = NewMaps.Open(request);
        var served = (Dictionary<string, object?>)dump.ReadByml(param)!;
        Assert.Equal(NewMapSource.LocationPath("Market"), served["BaseLocation"]);
        Assert.DoesNotContain("IsRaffleRichardAppearPos", served.Keys);
        Assert.Equal(["Market", "TimeTemple"], Zones(dump, bank));
        Assert.True(Conditioned(dump, bank, 0x1));
        Assert.Equal(("Zz01_ForgeTown", "Market"), NewMaps.Places(dump, request).Select(place => (place.Place, place.From)).Single());
        Assert.DoesNotContain(NewMapExport.Collect(dump, request, allowed: true, [], [], share: true, projectDir: project).Files,
            file => file.Path == NewMapExport.PlaceTablePatch);

        // Named: its own place, in its parameters, its Market zone (not the temple's door) and its zones' table.
        TextEdits.Put(project, new OwnText(TextEdits.PlaceFile, entry.PlaceName, "Forge Town",
            new Dictionary<string, string> { ["de_DE"] = "Schmiedestadt" }));
        Assert.Single(NewMaps.SetPlace(project, entry.PlaceName, own: true));
        Assert.Contains("\"place\": true", File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
        request = ManifestStore.LoadRequest(project);
        dump = NewMaps.Open(request);
        served = (Dictionary<string, object?>)dump.ReadByml(param)!;
        Assert.Equal(NewMapSource.LocationPath("Zz01_ForgeTown"), served["BaseLocation"]);
        Assert.Equal(["Zz01_ForgeTown", "TimeTemple"], Zones(dump, bank));
        // The Market's story no longer decides whether its zone is there.
        Assert.False(Conditioned(dump, bank, 0x1));

        var warnings = new List<string>();
        var result = NewMapExport.Collect(dump, request, allowed: true, [], warnings, share: true, projectDir: project);
        // A row of no settings: one with IsShowLocationUIFirstTimeInDemo, as the Market's, waits for a first-visit scene.
        var rows = JsonNode.Parse(result.Files.Single(file => file.Path == NewMapExport.PlaceTablePatch).Data)!;
        Assert.Equal(PlaceTableFile, (string?)rows["target"]);
        var row = Assert.Single(rows["rows"]!.AsArray())!;
        Assert.Equal(("add", NewMapSource.LocationPath("Zz01_ForgeTown")), ((string?)row["op"], (string?)row["key"]));
        Assert.Equal(["__RowId"], row["value"]!.AsObject().Select(pair => pair.Key));
        var zones = JsonNode.Parse(result.Files.Single(file =>
            file.Path == $"{NewMapExport.Patches}/Banc/BancBasedResource/LocationArea.byml.json").Data)!.ToJsonString();
        Assert.Contains(NewMapSource.LocationPath("Zz01_ForgeTown"), zones);
        Assert.Contains(NewMapSource.LocationPath("TimeTemple"), zones);
        // Its name in every language, a language's own where it has one.
        Assert.Equal("Forge Town", PlaceText(result, "USen"));
        Assert.Equal("Schmiedestadt", PlaceText(result, "EUde"));
        // The Game texts' own export leaves the place to the map, and says nothing of it.
        var said = new List<string>();
        Assert.Empty(TextEdits.Collect(DumpFolder.Open(_dump), project, tags: true, said));
        Assert.DoesNotContain(said, line => line.Contains("Zz01_ForgeTown", StringComparison.Ordinal));

        // With no name of its own on the page, it is called as its source.
        TextEdits.Write(project, []);
        result = NewMapExport.Collect(dump, request, allowed: true, [], [], share: true, projectDir: project);
        Assert.Equal("Hyrule Castle Town", PlaceText(result, "USen"));
        Assert.Equal("Marktplatz", PlaceText(result, "EUde"));

        // Taken back: the Market again.
        Assert.Single(NewMaps.SetPlace(project, entry.PlaceName, own: false));
        Assert.DoesNotContain("\"place\"", File.ReadAllText(Path.Combine(project, ProjectPaths.Request)));
        Assert.Equal(["Market", "TimeTemple"], Zones(NewMaps.Open(ManifestStore.LoadRequest(project)), bank));
    }

    static Dictionary<string, object?> Zone(ulong hash, string place, string? flag = null)
    {
        var zone = new Dictionary<string, object?>
        {
            ["Gyaml"] = "LocationArea", ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { 0f, 0f, 0f },
            ["Dynamic"] = new Dictionary<string, object?> { ["Location"] = place },
        };
        if (flag is not null) zone["Presence"] = new Dictionary<string, object?> { ["FlagName"] = flag, ["IsNegation"] = false };
        return zone;
    }

    static bool Conditioned(DumpFolder dump, string bank, ulong hash) =>
        ((List<object?>)((Dictionary<string, object?>)dump.ReadByml(bank)!)["Actors"]!).Cast<Dictionary<string, object?>>()
            .Single(actor => actor["Hash"] is BymlU64 own && own.Value == hash).ContainsKey("Presence");

    static List<string?> Zones(DumpFolder dump, string bank) =>
        [.. ((List<object?>)((Dictionary<string, object?>)dump.ReadByml(bank)!)["Actors"]!)
            .Cast<Dictionary<string, object?>>().Where(actor => (string?)actor["Gyaml"] == "LocationArea")
            .Select(actor => ((Dictionary<string, object?>)actor["Dynamic"]!)["Location"] as string)];

    static string? PlaceText(NewMapFiles result, string code)
    {
        var patch = JsonNode.Parse(result.Files.Single(file =>
            file.Path == $"{TextEdits.PatchFolder}/{code}/LocationMsg.Location.places.json").Data)!;
        var op = Assert.Single(patch["texts"]!.AsArray())!;
        Assert.Equal("Zz01_ForgeTown", (string?)op["label"]);
        return (string?)op["text"];
    }

    static LongshotPackage.PlacementAddition Added(ulong hash, Dictionary<string, object?>? parameters) =>
        new(hash, "Obj_Pot", [0, 0, 0], [0, 0, 0], [1, 1, 1], parameters);

    [Fact]
    public void APatchKeepsTheTypesOfWhatItAdds()
    {
        var before = new Dictionary<string, object?> { ["A"] = 1 };
        var after = new Dictionary<string, object?>
        {
            ["A"] = 1,
            ["B"] = new Dictionary<string, object?> { ["Hash"] = new BymlU64(5), ["Size"] = 2f, ["Count"] = 3 },
        };

        var ops = PatchDiff.Ops(before, after);

        Assert.Equal("add", (string?)ops[0]!["op"]);
        Assert.Equal("/B", (string?)ops[0]!["path"]);
        Assert.Equal("2.0", ops[0]!["value"]!["Size"]!.ToJsonString());
        // A JSON whole number is an int to Longshot, so the 64-bit hash is set again with its type.
        var retyped = Assert.Single(ops.Skip(1));
        Assert.Equal(("set", "/B/Hash", "uint64"), ((string?)retyped!["op"], (string?)retyped["path"], (string?)retyped["type"]));
        Assert.Empty(PatchDiff.Ops(after, after));
    }

    /// <summary>
    /// Longshot's ops, as its files.md says: a path from the root, a dictionary's key or a list's index. A path with an
    /// empty part is refused.
    /// </summary>
    internal static object? Apply(object? root, JsonArray ops)
    {
        foreach (var op in ops)
        {
            string[] parts = Parts((string)op!["path"]!);
            object? parent = At(parts[..^1]);
            string last = parts[^1];
            object? value = op["value"] is { } json ? FromJson(json, (string?)op["type"])
                : (string?)op["from"] is { } from ? Byml.Load(BymlWriter.Dump(At(Parts(from))!)) : null;
            switch ((string)op["op"]!, parent)
            {
                case ("add", Dictionary<string, object?> map) when map.ContainsKey(last):
                    throw new InvalidOperationException($"{op["path"]} is there already");
                case ("remove", Dictionary<string, object?> map): map.Remove(last); break;
                case ("remove", List<object?> list): list.RemoveAt(int.Parse(last)); break;
                case (_, Dictionary<string, object?> map): map[last] = value; break;
                case ("set", List<object?> list): list[int.Parse(last)] = value; break;
                default: throw new InvalidOperationException($"no such op: {op.ToJsonString()}");
            }
        }
        return root;

        object? At(string[] parts)
        {
            object? at = root;
            foreach (string part in parts)
                at = at is Dictionary<string, object?> map ? map[part] : ((List<object?>)at!)[int.Parse(part)];
            return at;
        }

        static string[] Parts(string path)
        {
            string[] parts = path[1..].Split('/').Select(part => part.Replace("~1", "/").Replace("~0", "~")).ToArray();
            return parts.All(part => part.Length > 0) ? parts : throw new InvalidOperationException($"{path} has an empty part");
        }
    }

    static object? FromJson(JsonNode node, string? type) => node switch
    {
        JsonObject map => map.ToDictionary(pair => pair.Key, pair => FromJson(pair.Value!, null), StringComparer.Ordinal),
        JsonArray list => list.Select(item => FromJson(item!, null)).ToList(),
        _ when type == "uint64" => new BymlU64(node.GetValue<ulong>()),
        _ when type == "uint" => new BymlU32(node.GetValue<uint>()),
        _ when type == "int64" => new BymlS64(node.GetValue<long>()),
        _ when node.GetValueKind() == System.Text.Json.JsonValueKind.String => node.GetValue<string>(),
        _ when node.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => node.GetValue<bool>(),
        _ when node.ToJsonString().IndexOfAny(['.', 'E', 'e']) >= 0 => node.GetValue<float>(),
        _ => node.GetValue<long>() is var whole && whole is >= int.MinValue and <= int.MaxValue ? (object)(int)whole : whole,
    };

    static Dictionary<string, object?> Spot(float x, float y, float z) => new()
    {
        ["Rot"] = new List<object?> { 0f, 0f, 0f },
        ["Trans"] = new List<object?> { x, y, z },
    };

    static Dictionary<string, object?> Row(string name, string folder) => new()
    {
        ["__RowId"] = name,
        ["BancMain"] = $"Work/Banc/Scene/{folder}/{name}.bcett.json",
    };

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
