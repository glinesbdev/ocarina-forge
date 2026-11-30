using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

public sealed class MapChangesTests
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    [Fact]
    public void ParametersKeepTheGamesTypesAndNameOnlyWhatChanged()
    {
        var actor = Actor(new()
        {
            ["Count"] = 3, ["Rate"] = 0.4f, ["Name"] = "x", ["On"] = true,
            ["Place"] = new List<object?> { 0f, 0f, -1f },
        });
        var warnings = new List<string>();
        // An editor holds every number as 64 bits, so an untouched copy changes nothing.
        var untouched = new Dictionary<string, object?>
        {
            ["Count"] = 3L, ["Rate"] = (double)0.4f, ["Name"] = "x", ["On"] = true,
            ["Place"] = new List<object?> { 0d, 0d, -1d },
        };
        Assert.Empty(PlacementParameters.Compare(actor, untouched, "actor", warnings));

        var edited = new Dictionary<string, object?>(untouched)
        {
            ["Count"] = 5.0, ["Rate"] = 2L, ["On"] = "yes", ["New/One"] = 2.5, ["Place"] = new List<object?> { 1L, 2L, 3L },
        };
        edited.Remove("Name");
        var changes = PlacementParameters.Compare(actor, edited, "actor", warnings).ToDictionary(change => change.Path);

        Assert.Equal(5, changes.Count);
        Assert.Equal((ValueChange.Set, (object?)5), (changes["Dynamic/Count"].Change, changes["Dynamic/Count"].Value));
        Assert.Equal(2f, changes["Dynamic/Rate"].Value);
        Assert.Equal(new object?[] { 1f, 2f, 3f }, (List<object?>)changes["Dynamic/Place"].Value!);
        Assert.Equal((ValueChange.Add, (object?)2.5f),
            (changes["Dynamic/New~1One"].Change, changes["Dynamic/New~1One"].Value));
        Assert.Equal(ValueChange.Remove, changes["Dynamic/Name"].Change);
        // A value of the wrong kind is left as the game has it.
        Assert.Contains("On is true or false", Assert.Single(warnings));
    }

    [Fact]
    public void GivesAnActorWithoutParametersTheWholeSet()
    {
        var warnings = new List<string>();
        var change = Assert.Single(PlacementParameters.Compare(Actor(null),
            new Dictionary<string, object?> { ["Count"] = 2L }, "actor", warnings));
        Assert.Equal(("Dynamic", ValueChange.Add, 4), (change.Path, change.Change, change.Index));
        Assert.Equal(2, ((Dictionary<string, object?>)change.Value!)["Count"]);
        Assert.Empty(PlacementParameters.Compare(Actor(null), new Dictionary<string, object?>(), "actor", warnings));
        Assert.Empty(warnings);
    }

    [Fact]
    public void WritesEachKindOfChangeInTheOrderLongshotAppliesThem()
    {
        string path = Path.Combine(Path.GetTempPath(), $"forge-{Guid.NewGuid():N}");
        string mods = Path.Combine(path, "mods");
        var changes = new BankChanges();
        changes.Removals.AddRange([9, 1]);
        changes.Values.Add(new ValueEdit(2, "Dynamic/Count", ValueChange.Set, 7, 0));
        changes.Values.Add(new ValueEdit(2, "Dynamic/Big", ValueChange.Add, new BymlU32(8), 0));
        changes.Values.Add(new ValueEdit(3, "Dynamic", ValueChange.Add,
            new Dictionary<string, object?> { ["Rate"] = 2f, ["Id"] = new BymlU64(6) }, 1));
        changes.Values.Add(new ValueEdit(4, "Dynamic/Old", ValueChange.Remove, Index: 2));
        // A removed placement keeps no other change.
        changes.Values.Add(new ValueEdit(9, "Dynamic/Count", ValueChange.Set, 7, 3));
        changes.Links.Add(new PlacementLink(2, 3, false));
        changes.Links.Add(new PlacementLink(5, 0x40, true));
        changes.Rails.Add(new RailEdit(0x40, MapRails.Build("Guide", false,
            [new RailPoint(1, [0, 0, 0]), new RailPoint(2, [3, 0, 4])]), Replaces: true));
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Bank] = [new(5, "Obj_Tree", [0, 0, 0], [0, 0, 0], [1, 1, 1],
                new Dictionary<string, object?> { ["Rate"] = 1f, ["Mask"] = new BymlU32(3) })],
        };
        try
        {
            Directory.CreateDirectory(mods);
            var notes = new List<string>();
            Assert.True(WriteFolder(mods, "local/changes", "changes", new Dictionary<string, List<PlacementEdit>>(),
                additions, notes: notes, changes: new Dictionary<string, BankChanges> { [Bank] = changes }));
            string patches = Path.Combine(ModFolder(mods, "local/changes"), "patches");
            string[] files = Directory.GetFiles(patches, "*.json", SearchOption.AllDirectories)
                .Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal).ToArray();
            string name = Path.GetFileName(Bank);
            // Longshot applies them in this order.
            Assert.Equal(new[] { ".0rails", ".fields", "", ".later", ".remove" }.Select(kind => name + kind + ".json"),
                files);

            var rails = Ops(".0rails", "rails");
            Assert.Equal(new[] { "remove", "add" }, rails.Select(op => op.GetProperty("op").GetString()));
            var rail = rails[1].GetProperty("value");
            Assert.Equal("5.0", rail.GetProperty("Points")[0].GetProperty("NextDistance").GetRawText());
            Assert.Equal("0x0000000000000002", rail.GetProperty("Points")[1].GetProperty("Hash").GetString());
            Assert.False(rail.GetProperty("Points")[1].TryGetProperty("NextDistance", out _));

            Assert.Equal(new[]
            {
                "add Actors/0/Dynamic/Big uint 8", "add Actors/1/Dynamic  {\"Rate\":2.0,\"Id\":6}",
                "remove Actors/2/Dynamic/Old  ",
            }, Ops(".fields", "ops").Select(op => string.Join(" ", Text(op, "op"), Text(op, "path"), Text(op, "type"),
                Compact(op, "value"))).Order(StringComparer.Ordinal));

            var main = Ops("", "placements");
            Assert.Equal("Dynamic/Count", Text(main[0], "path"));
            Assert.Equal("{\"Rate\":1.0,\"Mask\":3}", Compact(main[1].GetProperty("value"), "Dynamic"));

            Assert.Equal(new[]
            {
                // Numbers Longshot would give another type are set again with theirs.
                "0x0000000000000003 Dynamic/Id uint64", "0x0000000000000005 Dynamic/Mask uint",
                "0x0000000000000002 link 0x0000000000000003", "0x0000000000000005 rail 0x0000000000000040",
            }.Order(StringComparer.Ordinal), Ops(".later", "placements").Select(op =>
                op.TryGetProperty("path", out var at) ? $"{Text(op, "hash")} {at.GetString()} {Text(op, "type")}"
                : op.TryGetProperty("link", out var link) ? $"{Text(op, "hash")} link {link.GetString()}"
                : $"{Text(op, "hash")} rail {Text(op, "rail")}").Order(StringComparer.Ordinal));

            Assert.Equal(new[] { "0x0000000000000001", "0x0000000000000009" },
                Ops(".remove", "placements").Select(op => Text(op, "hash")));
            Assert.Contains("3 actor parameters are added or removed", Assert.Single(notes));

            JsonElement[] Ops(string kind, string key)
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(
                    Path.Combine(patches, Bank.Replace('/', Path.DirectorySeparatorChar) + kind + ".json")));
                Assert.Equal(Bank, json.RootElement.GetProperty("target").GetString());
                return json.RootElement.GetProperty(key).EnumerateArray().Select(op => op.Clone()).ToArray();
            }
        }
        finally
        {
            Directory.Delete(path, true);
        }

        static string Text(JsonElement op, string key) =>
            op.TryGetProperty(key, out var value) ? value.GetString()! : "";
        static string Compact(JsonElement op, string key) => op.TryGetProperty(key, out var value)
            ? JsonSerializer.Serialize(value) : "";
    }

    [Fact]
    public void HidesAnActorWithBakedCollisionAndRemovesItOnAnOlderBuild()
    {
        string path = Path.Combine(Path.GetTempPath(), $"forge-{Guid.NewGuid():N}");
        string mods = Path.Combine(path, "mods");
        const string list = "GameData/GameDataList.Product.100.byml.zs";
        var changes = new BankChanges();
        changes.Hidden.Add(new HiddenPlacement(2, 5, false, list));
        changes.Hidden.Add(new HiddenPlacement(3, 6, true, list));
        // A hidden actor keeps no other change.
        changes.Values.Add(new ValueEdit(2, "Dynamic/Count", ValueChange.Set, 7, 5));
        var banks = new Dictionary<string, BankChanges> { [Bank] = changes };
        try
        {
            Directory.CreateDirectory(mods);
            var notes = new List<string>();
            Assert.True(WriteFolder(mods, "local/hide", "hide", new Dictionary<string, List<PlacementEdit>>(),
                notes: notes, changes: banks));
            string folder = ModFolder(mods, "local/hide");
            Assert.Equal(new[] { $"{Path.GetFileName(Bank)}.fields.json", $"{Path.GetFileName(Bank)}.json",
                    "forge-hidden.json" },
                Directory.GetFiles(Path.Combine(folder, "patches"), "*.json", SearchOption.AllDirectories)
                    .Select(Path.GetFileName).Order(StringComparer.Ordinal));
            using (var fields = Read($"{Bank}.fields.json"))
            {
                var added = Assert.Single(fields.RootElement.GetProperty("ops").EnumerateArray().ToArray());
                Assert.Equal("Actors/5/Presence", added.GetProperty("path").GetString());
                Assert.Equal("{\"FlagName\":\"Forge.local.hide.NeverSet\",\"IsCheckLazy\":false,\"IsNegation\":false}",
                    JsonSerializer.Serialize(added.GetProperty("value")));
            }
            // A placement the game already gives a condition has that one replaced, by its ID.
            using (var main = Read($"{Bank}.json"))
                Assert.Equal(new[] { "Presence/FlagName", "Presence/IsNegation" }, main.RootElement
                    .GetProperty("placements").EnumerateArray().Select(op => op.GetProperty("path").GetString()));
            using (var flags = Read("forge-hidden.json"))
                Assert.Equal(list, flags.RootElement.GetProperty("target").GetString());
            Assert.Contains("the mod hides them", Assert.Single(notes));
            Assert.Contains("position", notes[0]);

            File.WriteAllText(Path.Combine(path, "mods.json"), "{}");
            notes.Clear();
            Assert.True(WriteFolder(mods, "local/old", "old", new Dictionary<string, List<PlacementEdit>>(),
                notes: notes, changes: banks));
            string old = ModFolder(mods, "local/old");
            Assert.Equal($"{Path.GetFileName(Bank)}.remove.json", Path.GetFileName(Assert.Single(
                Directory.GetFiles(Path.Combine(old, "patches"), "*.json", SearchOption.AllDirectories))));
            Assert.Contains("invisible wall", Assert.Single(notes));

            JsonDocument Read(string file) =>
                JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "patches", file)));
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }

    [Fact]
    public void LeavesOutLinksAndRailsForABuildWithoutThem()
    {
        string path = Path.Combine(Path.GetTempPath(), $"forge-{Guid.NewGuid():N}");
        string mods = Path.Combine(path, "mods");
        var changes = new BankChanges();
        changes.Links.Add(new PlacementLink(2, 3, false));
        changes.Rails.Add(new RailEdit(0x40, new Dictionary<string, object?>(), false));
        try
        {
            Directory.CreateDirectory(mods);
            File.WriteAllText(Path.Combine(path, "mods.json"), "{}");
            var notes = new List<string>();
            Assert.False(WriteFolder(mods, "local/old", "old", new Dictionary<string, List<PlacementEdit>>(),
                notes: notes, changes: new Dictionary<string, BankChanges> { [Bank] = changes }));
            Assert.Contains("1 actor links and 1 rails are not exported", Assert.Single(notes));
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }

    [Fact]
    public void LeavesARomfsFileTheUserPutInTheExportedMod()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-romfs-" + Guid.NewGuid().ToString("N"));
        try
        {
            string mods = Path.Combine(root, "mods");
            const string path = "romfs/Phive/StaticCompoundBody/Town/Town_Child.bphsc.zs";
            var none = new Dictionary<string, List<LongshotPackage.PlacementEdit>>();
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [("patches/a.json", [1])]);
            string file = Path.Combine(mods, "town", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, [9]);

            var notes = new List<string>();
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [(path, [2])], notes: notes);
            Assert.Equal([9], File.ReadAllBytes(file));
            Assert.Contains(notes, note => note.Contains("is not a file Forge wrote"));
            // Nor is it removed by an export that no longer has one.
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [("patches/a.json", [1])]);
            Assert.Equal([9], File.ReadAllBytes(file));

            // One Forge wrote is replaced, and goes when the export has none.
            File.Delete(file);
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [(path, [2])]);
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [(path, [3])]);
            Assert.Equal([3], File.ReadAllBytes(file));
            LongshotPackage.WriteFolder(mods, "local/town", "town", none, patches: [("patches/a.json", [1])]);
            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void MovesCollisionUnlessTheProjectSaysNot()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-request-" + Guid.NewGuid().ToString("N"));
        try
        {
            // A project saved before the choice existed.
            Directory.CreateDirectory(Path.Combine(root, ".ocarina"));
            File.WriteAllText(Path.Combine(root, ".ocarina", "project.json"), """{ "dump": "d" }""");
            var request = ManifestStore.LoadRequest(root);
            Assert.True(request.MoveCollision);
            request.MoveCollision = false;
            ManifestStore.SaveRequest(root, request);
            Assert.False(ManifestStore.LoadRequest(root).MoveCollision);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void KeepsAPointsOwnValuesWhenARailIsEdited()
    {
        var game = new Dictionary<string, object?>
        {
            ["Gyaml"] = "Guide", ["Name"] = "Guide", ["Hash"] = new BymlU64(0x40), ["IsClosed"] = true,
            ["Points"] = new List<object?>
            {
                Point(1, [0, 0, 0], 30f), Point(2, [10, 0, 0], null), Point(3, [10, 0, 10], null),
            },
        };
        var same = new List<RailPoint> { new(0, [0, 0, 0]), new(0, [10, 0, 0]), new(0, [10, 0, 10]) };
        Assert.True(MapRails.Unchanged(game, true, same));
        Assert.False(MapRails.Unchanged(game, false, same));

        // The second point moved, and one was put in front of it.
        var merged = MapRails.Merge(game, [new(11, [0, 0, 0]), new(12, [5, 1, 0]), new(13, [12, 0, 0]),
            new(14, [10, 0, 10])]);
        Assert.Equal(new ulong[] { 1, 12, 13, 3 }, merged.Select(point => point.Hash));
        Assert.Equal(30f, merged[0].Extra!["Dynamic"] is Dictionary<string, object?> wait ? wait["WaitFrame"] : null);

        var rail = MapRails.Build("", true, merged, game);
        Assert.Equal("Guide", rail["Gyaml"]);
        Assert.False(rail.ContainsKey("Hash"));
        var last = (Dictionary<string, object?>)((List<object?>)rail["Points"]!)[3]!;
        Assert.Equal((float)Math.Sqrt(200), (float)last["NextDistance"]!, 3);
        Assert.Throws<InvalidOperationException>(() => MapRails.Build("Guide", false, [new(1, [0, 0, 0])]));

        static Dictionary<string, object?> Point(ulong hash, float[] at, float? wait)
        {
            var point = new Dictionary<string, object?>
            {
                ["Hash"] = new BymlU64(hash), ["Translate"] = at.Select(value => (object?)value).ToList(),
            };
            if (wait is not null) point["Dynamic"] = new Dictionary<string, object?> { ["WaitFrame"] = wait };
            return point;
        }
    }

    [Fact]
    public async Task HeadlessExportWritesRemovalsParametersLinksAndRails()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string basePath = Path.Combine(Path.GetTempPath(), "forge-changes-" + Guid.NewGuid().ToString("N"));
        string dump = SyntheticDump.Write(Path.Combine(basePath, "dump"));
        string file = Path.Combine(dump, "romfs", Bank);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                // It follows the rail that grows, with a radius that reaches no farther than the rail does now.
                Placement(0xa1, new() { ["Count"] = 3, ["Name"] = "x" }, links: 0xa3, rail: 0xb1),
                Placement(0xa2, null), Placement(0xa3, null), Placement(0xa4, null),
            },
            ["Rails"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Guide", ["Name"] = "Guide", ["Hash"] = new BymlU64(0xb1), ["IsClosed"] = false,
                    ["Points"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["Hash"] = new BymlU64(0xb2),
                            ["Translate"] = new List<object?> { 0f, 0f, 0f } },
                        new Dictionary<string, object?> { ["Hash"] = new BymlU64(0xb3),
                            ["Translate"] = new List<object?> { 4f, 0f, 0f } },
                    },
                },
            },
        }));
        // The actor that gets moved and one that gets removed have collision baked into the map.
        var bake = CompoundFixture.File(new CompoundFixture.Actor(0xa1, [1f, 0, 0]),
            new CompoundFixture.Actor(0xa3, [3f, 0, 0]));
        string compound = Path.Combine(dump, "romfs", "Phive", "StaticCompoundBody", "KokiriForest",
            "KokiriForest_Child.Nin_Ounce_NVN2.bphsc");
        Directory.CreateDirectory(Path.GetDirectoryName(compound)!);
        File.WriteAllBytes(compound, bake);
        string flagList = Path.Combine(dump, "romfs", "GameData", "GameDataList.Product.100.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(flagList)!);
        File.WriteAllBytes(flagList, BymlWriter.Dump(new Dictionary<string, object?>
            { ["Data"] = new Dictionary<string, object?> { ["Bool"] = new List<object?>() } }));
        string project = Path.Combine(basePath, "project");
        try
        {
            Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
                "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));
            string mods = Path.Combine(basePath, "mods");

            // An export of the untouched map changes nothing.
            string quiet = await Run("--export-longshot", mods, "--mod-id", "local/changes", "--remove-actors");
            Assert.False(Directory.Exists(Path.Combine(mods, "changes", "patches", "Banc")), quiet);

            // The edits as the editor makes them: an actor deleted and one copied, parameters changed, a link, a new
            // rail that an actor follows, and one of the game's rails moved.
            File.WriteAllText(Path.Combine(project, "edit.gd"), $$"""
                extends SceneTree

                func _init():
                	var path = "{{MapPaths.ForBanc(Bank).Actors}}"
                	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
                	var first = find(root, "00000000000000a1")
                	var second = find(root, "00000000000000a2")
                	find(root, "00000000000000a3").free()
                	find(root, "00000000000000a4").free()
                	first.set_meta("ocarina_params", {"Count": 5, "Extra": 2.5})
                	var copy = first.duplicate()
                	copy.name = "TheCopy"
                	first.get_parent().add_child(copy)
                	copy.owner = root
                	first.position = Vector3(1, 0, 9)
                	second.set_meta("ocarina_params", {"On": true})
                	second.set_meta("ocarina_link", second.get_path_to(first))
                	var rails = Node3D.new()
                	rails.name = "Rails"
                	root.add_child(rails)
                	rails.owner = root
                	var added = rail(root, rails, "Walk", [Vector3(1, 0, 0), Vector3(1, 0, 6)])
                	second.set_meta("ocarina_rail", second.get_path_to(added))
                	var moved = rail(root, rails, "Guide_b1", [Vector3(0, 0, 0), Vector3(8, 0, 0)])
                	moved.set_meta("ocarina_rail_hash", "00000000000000b1")
                	moved.set_meta("ocarina_rail_bank", "{{Bank}}")
                	var scene = PackedScene.new()
                	scene.pack(root)
                	ResourceSaver.save(scene, path)
                	quit()

                func rail(root, parent, name, points):
                	var node = Path3D.new()
                	node.name = name
                	node.curve = Curve3D.new()
                	for point in points:
                		node.curve.add_point(point)
                	parent.add_child(node)
                	node.owner = root
                	return node

                func find(node, hash):
                	if node.get_meta("ocarina_hash", "") == hash:
                		return node
                	for child in node.get_children():
                		var found = find(child, hash)
                		if found != null:
                			return found
                	return null
                """);
            await Run("--script", "res://edit.gd", userArguments: false);
            string log = await Run("--export-longshot", mods, "--mod-id", "local/changes", "--remove-actors");

            string patches = Path.Combine(mods, "changes", "patches",
                Bank.Replace('/', Path.DirectorySeparatorChar));
            // The actor with baked collision is hidden, and the other removed.
            var removed = Assert.Single(Ops(".remove", "placements"));
            Assert.Equal("0x00000000000000a4", removed.GetProperty("hash").GetString());
            Assert.Contains("the mod removes 2 actors from the game: Obj_Tree x2", log);
            Assert.Contains("is named by 1 other placements", log);
            Assert.Contains("1 deleted actor has collision baked into the map, so the mod hides it", log);
            using (var flags = JsonDocument.Parse(File.ReadAllBytes(
                       Path.Combine(mods, "changes", "patches", "forge-hidden.json"))))
            {
                Assert.Equal("GameData/GameDataList.Product.100.byml",
                    flags.RootElement.GetProperty("target").GetString());
                Assert.Equal("Forge.local.changes.NeverSet",
                    flags.RootElement.GetProperty("flags")[0].GetProperty("name").GetString());
            }

            var main = Ops("", "placements");
            var sets = main.Where(op => op.GetProperty("op").GetString() == "set").ToArray();
            Assert.Equal(["Dynamic/Count", "Translate"],
                sets.Select(op => op.GetProperty("path").GetString()!).Order(StringComparer.Ordinal));
            Assert.Equal(5, sets.Single(op => op.GetProperty("path").GetString() == "Dynamic/Count")
                .GetProperty("value").GetInt32());
            // The moved actor's baked collision goes with it, without being asked.
            string bakedPath = Path.Combine(mods, "changes", "romfs", "Phive", "StaticCompoundBody", "KokiriForest",
                "KokiriForest_Child.Nin_Ounce_NVN2.bphsc");
            var taken = File.ReadAllBytes(bakedPath);
            Assert.Equal([1f, 0, 9], CompoundFixture.Position(taken, 0));
            Assert.Equal([3f, 0, 0], CompoundFixture.Position(taken, 1));
            // A copy of it goes without unless that is asked for.
            Assert.Equal(bake.Length, taken.Length);
            Assert.Contains("so the copy has none. Turn on \"Copy baked collision\"", log);
            Assert.Contains("Moved the baked collision of 1 actor.", log);
            Assert.Contains("do not share this mod", log);
            Assert.DoesNotContain("stays where it was", log);
            var added = Assert.Single(main, op => op.GetProperty("op").GetString() == "add");
            Assert.False(added.GetProperty("value").TryGetProperty("SRTHash", out _));
            Assert.Equal("{\"Count\":5,\"Extra\":2.5}",
                JsonSerializer.Serialize(added.GetProperty("value").GetProperty("Dynamic")));

            Assert.Equal(new[]
                {
                    "add Actors/0/Dynamic/Extra", "add Actors/1/Dynamic", "add Actors/2/Presence",
                    "remove Actors/0/Dynamic/Name",
                },
                Ops(".fields", "ops").Select(op =>
                    $"{op.GetProperty("op").GetString()} {op.GetProperty("path").GetString()}")
                    .Order(StringComparer.Ordinal));

            var rails = Ops(".0rails", "rails");
            Assert.Equal(new[] { "add", "add", "remove" },
                rails.Select(op => op.GetProperty("op").GetString()!).Order(StringComparer.Ordinal));
            var replaced = rails.Single(op => op.GetProperty("op").GetString() == "add"
                && op.GetProperty("hash").GetString() == "0x00000000000000b1").GetProperty("value");
            Assert.Equal("0x00000000000000b2", replaced.GetProperty("Points")[0].GetProperty("Hash").GetString());
            Assert.Equal(8, replaced.GetProperty("Points")[1].GetProperty("Translate")[0].GetDouble());
            string walk = rails.Single(op => op.GetProperty("op").GetString() == "add"
                && op.GetProperty("hash").GetString() != "0x00000000000000b1").GetProperty("hash").GetString()!;

            var later = Ops(".later", "placements");
            Assert.Contains(later, op => op.TryGetProperty("link", out var link)
                && link.GetString() == "0x00000000000000a1" && op.GetProperty("hash").GetString() == "0x00000000000000a2");
            Assert.Contains(later, op => op.TryGetProperty("rail", out var rail) && rail.GetString() == walk);
            // Set to follow it again, so Longshot widens its radius.
            Assert.Contains(later, op => op.TryGetProperty("rail", out var rail)
                && rail.GetString() == "0x00000000000000b1"
                && op.GetProperty("hash").GetString() == "0x00000000000000a1");

            // A build from before profiles has no patches for links and rails: they go into a copy of the map's file.
            string game = Path.Combine(basePath, "game");
            Directory.CreateDirectory(Path.Combine(game, "mods"));
            File.WriteAllText(Path.Combine(game, "mods.json"), "{}");
            string old = Path.Combine(game, "mods", "local", "changes");
            string copyPath = Path.Combine(old, "romfs", Bank.Replace('/', Path.DirectorySeparatorChar));
            string oldLog = await Run("--export-longshot", Path.Combine(game, "mods"), "--mod-id", "local/changes",
                "--remove-actors");
            string oldPatches = Path.Combine(old, "patches", Bank.Replace('/', Path.DirectorySeparatorChar));
            Assert.False(File.Exists(oldPatches + ".0rails.json"), oldLog);
            Assert.Contains("The mod holds changed copies of the game's files", oldLog);
            Assert.DoesNotContain("are not exported", oldLog);
            var copied = Byml.Load(File.ReadAllBytes(copyPath));
            var placed = ActorList.Read(copied, "static").ToDictionary(actor => actor.Hash, actor => actor.SourceRecord!);
            Assert.Contains((List<object?>)placed[0xa2]["Links"]!, item => item is Dictionary<string, object?> link
                && link["Dst"] is BymlU64 { Value: 0xa1 });
            ulong walked = Convert.ToUInt64(walk, 16);
            Assert.Contains((List<object?>)placed[0xa2]["Rails"]!, item => item is Dictionary<string, object?> link
                && link["Dst"] is BymlU64 dst && dst.Value == walked);
            Assert.True((float)placed[0xa1]["MoveRadius"]! > 7);
            var lines = MapRails.Read(copied).ToDictionary(item => item.Hash, item => item.Rail);
            Assert.Equal(8f, MapRails.Points(lines[0xb1])[1].Position[0]);
            Assert.Equal(2, MapRails.Points(lines[walked]).Count);
            // The removed actor's collision is moved out of reach, so it is removed rather than hidden.
            Assert.Contains("Removed the baked collision of 1 removed actor", oldLog);
            Assert.DoesNotContain("invisible wall", oldLog);
            var sunk = File.ReadAllBytes(Path.Combine(old, "romfs", "Phive", "StaticCompoundBody", "KokiriForest",
                "KokiriForest_Child.Nin_Ounce_NVN2.bphsc"));
            Assert.Equal([3f, -10000, 0], CompoundFixture.Position(sunk, 1));
            Assert.False(File.Exists(Path.Combine(old, "patches", "forge-hidden.json")));
            Assert.Contains("only to a mod for a current Longshot build", oldLog);
            using (var gone = JsonDocument.Parse(File.ReadAllBytes(oldPatches + ".remove.json")))
                Assert.Equal(2, gone.RootElement.GetProperty("placements").GetArrayLength());

            // Turned off, the copy is taken out again and the log says what is missing.
            string without = await Run("--export-longshot", Path.Combine(game, "mods"), "--mod-id", "local/changes",
                "--remove-actors", "--patches-only");
            Assert.False(File.Exists(copyPath));
            Assert.Contains("are not exported", without);
            Assert.Contains("invisible wall", without);
            Assert.DoesNotContain("SCRIPT ERROR", log);

            // Without the choice to remove actors, the deleted one stays in the game.
            string kept = await Run("--export-longshot", mods, "--mod-id", "local/changes");
            Assert.False(File.Exists(patches + ".remove.json"));
            Assert.False(File.Exists(Path.Combine(mods, "changes", "patches", "forge-hidden.json")));
            Assert.Contains("They stay in the game", kept);
            Assert.True(File.Exists(bakedPath));
            // Turned off, the export takes its collision file out again and says where the collision stays.
            string left = await Run("--export-longshot", mods, "--mod-id", "local/changes", "--keep-collision");
            Assert.False(File.Exists(bakedPath));
            Assert.Contains("its collision is baked into the map and stays where it was", left);
            // Asked for, the copy gets a body of its own, and the placement the SRTHash its row holds.
            string with = await Run("--export-longshot", mods, "--mod-id", "local/changes", "--remove-actors",
                "--copy-collision");
            Assert.Contains("Added baked collision for 1 new actor", with);
            var twice = Assert.Single(Ops("", "placements"), op => op.GetProperty("op").GetString() == "add");
            ulong copy = Convert.ToUInt64(twice.GetProperty("hash").GetString(), 16);
            Assert.Equal((uint)copy, twice.GetProperty("value").GetProperty("SRTHash").GetUInt32());
            var grown = CompoundFixture.Read(File.ReadAllBytes(bakedPath));
            Assert.Equal((uint)copy, grown.SrtHashes[copy]);
            // Where the actor stood when it was copied, though the one copied has moved since.
            Assert.Equal([1f, 0, 0], Assert.Single(grown.Bodies[copy]).Position);
            Assert.Equal([1f, 0, 9], grown.Bodies[0xa1][0].Position);

            // Left for a check against Longshot's own reader.
            if (Environment.GetEnvironmentVariable("FORGE_KEEP_MOD") is { Length: > 0 } keep)
            {
                await Run("--export-longshot", mods, "--mod-id", "local/changes", "--remove-actors");
                Copy(Path.Combine(mods, "changes"), Path.Combine(keep, "mod"));
                File.Copy(file, Path.Combine(keep, "base.byml"), true);
            }

            JsonElement[] Ops(string kind, string key)
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(patches + kind + ".json"));
                return json.RootElement.GetProperty(key).EnumerateArray().Select(op => op.Clone()).ToArray();
            }
        }
        finally
        {
            try { Directory.Delete(basePath, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        async Task<string> Run(string first, string second, string? third = null, string? fourth = null,
            string? fifth = null, string? sixth = null, bool userArguments = true)
        {
            var start = new ProcessStartInfo(godot)
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            var arguments = new List<string> { "--headless", "--path", project };
            if (userArguments) arguments.Add("--");
            arguments.AddRange(new[] { first, second, third, fourth, fifth, sixth }.OfType<string>());
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(),
                process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, string.Concat(streams));
            return string.Concat(streams);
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

        static Dictionary<string, object?> Placement(ulong hash, Dictionary<string, object?>? parameters,
            ulong links = 0, ulong rail = 0)
        {
            var actor = new Dictionary<string, object?>
            {
                ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(hash),
                ["Translate"] = new List<object?> { (float)(hash & 0xf), 0f, 0f },
            };
            if (parameters is not null) actor["Dynamic"] = parameters;
            if (rail != 0)
            {
                actor["MoveRadius"] = 4f;
                actor["Rails"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Dst"] = new BymlU64(rail), ["Gyaml"] = "Reference",
                        ["Name"] = "Reference" },
                };
            }
            if (links != 0)
                actor["Links"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Dst"] = new BymlU64(links), ["Src"] = new BymlU64(hash),
                        ["Gyaml"] = "Reference", ["Name"] = "Reference" },
                };
            return actor;
        }
    }

    static ActorPlacement Actor(Dictionary<string, object?>? parameters) => new()
    {
        Hash = 7, Index = 4,
        SourceRecord = parameters is null ? new Dictionary<string, object?>()
            : new Dictionary<string, object?> { ["Dynamic"] = parameters },
    };
}
