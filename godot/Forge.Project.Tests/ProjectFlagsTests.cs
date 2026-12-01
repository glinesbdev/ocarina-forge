using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

public sealed class ProjectFlagsTests : IDisposable
{
    const string Flags = "GameData/GameDataList.Product.100.byml";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-flags-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dumpFolder;

    public ProjectFlagsTests()
    {
        _project = Path.Combine(_root, "project");
        _dumpFolder = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Directory.CreateDirectory(_project);
        Game(Flags, new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?>
            {
                ["Bool"] = new List<object?> { Row("Taken") },
                ["Int"] = new List<object?> { Row("Count") },
                ["BoolExp"] = new List<object?> { Row("Taken_And") },
            },
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void KeepsTheFlagsAProjectDeclares()
    {
        Assert.Empty(ProjectFlags.Read(_project).Flags);
        ProjectFlags.Put(_project, new ProjectFlag("My_Met", Default: 1, Note: "met them"));
        ProjectFlags.Put(_project, new ProjectFlag("My_Visits", Number: true, Default: -3));
        ProjectFlags.Put(_project, new ProjectFlag("My_Met", Note: "again"));

        var read = ProjectFlags.Read(_project);
        Assert.Empty(read.Problems);
        Assert.Equal([new ProjectFlag("My_Met", Note: "again"), new ProjectFlag("My_Visits", true, -3)], read.Flags);
        Assert.True(File.Exists(Path.Combine(ModOverlay.Path(_project), ".gdignore")));
        Assert.True(ProjectFlags.Remove(_project, "My_Met"));
        Assert.False(ProjectFlags.Remove(_project, "My_Met"));
        Assert.Equal("My_Visits", Assert.Single(ProjectFlags.Read(_project).Flags).Name);
    }

    [Theory]
    [InlineData("", "needs a name")]
    [InlineData(" A", "space")]
    [InlineData("Mine:Seen", "colon")]
    [InlineData("A\tB", "control")]
    public void RefusesANameAModCannotUse(string name, string why)
    {
        Assert.Contains(why, ProjectFlags.NameProblem(name));
        Assert.Throws<InvalidOperationException>(() => ProjectFlags.Put(_project, new ProjectFlag(name)));
        Assert.False(File.Exists(ProjectFlags.File(_project)));
    }

    [Fact]
    public void TakesANameOfAtMost255Bytes()
    {
        Assert.Null(ProjectFlags.NameProblem(new string('a', 255)));
        Assert.NotNull(ProjectFlags.NameProblem(new string('a', 256)));
        Assert.NotNull(ProjectFlags.NameProblem(new string('é', 128)));
    }

    [Fact]
    public void LeavesAFileItCannotReadWholeAsItIs()
    {
        Directory.CreateDirectory(ModOverlay.Path(_project));
        string text = """
            {"flags":[{"name":"Good"},{"name":"Wrong","kind":"float"},{"name":"Good"},{"name":"Off","default":2}]}
            """;
        File.WriteAllText(ProjectFlags.File(_project), text);
        var read = ProjectFlags.Read(_project);
        Assert.Equal("Good", Assert.Single(read.Flags).Name);
        Assert.Equal(3, read.Problems.Count);
        // Saving would lose the entries that were left out.
        Assert.Throws<InvalidOperationException>(() => ProjectFlags.Put(_project, new ProjectFlag("New")));
        Assert.Throws<InvalidOperationException>(() => ProjectFlags.Remove(_project, "Good"));
        Assert.Equal(text, File.ReadAllText(ProjectFlags.File(_project)));

        File.WriteAllText(ProjectFlags.File(_project), "{");
        Assert.Contains("could not be read", Assert.Single(ProjectFlags.Read(_project).Problems));
    }

    [Fact]
    public void ExportsTheFlagsAsAPatchAndNotTheFile()
    {
        ProjectFlags.Put(_project, new ProjectFlag("My_Met", Default: 1, Note: "private"));
        ProjectFlags.Put(_project, new ProjectFlag("My_Visits", Number: true, Default: 4));
        ProjectFlags.Put(_project, new ProjectFlag("Taken"));
        ProjectFlags.Put(_project, new ProjectFlag("Hand_Made"));
        string patches = Path.Combine(ModOverlay.Path(_project), "patches");
        File.WriteAllText(Path.Combine(patches, "hand.json"),
            $$"""{"target":"{{Flags}}","flags":[{"op":"add","name":"Hand_Made","kind":"bool"}]}""");

        var result = ModOverlay.Collect(DumpFolder.Open(_dumpFolder), _project, LongshotManifest.Toml, "local/mine");

        Assert.Equal(["patches/forge-flags.json", "patches/user/hand.json"],
            result.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        byte[] patch = result.Files.Single(file => file.Path == ProjectFlags.PatchPath).Data;
        var checkedPatch = PatchCheck.Check(DumpFolder.Open(_dumpFolder), patch);
        Assert.Empty(checkedPatch.Refused);
        Assert.Empty(checkedPatch.Warnings);
        using var json = JsonDocument.Parse(patch);
        Assert.Equal(Flags, json.RootElement.GetProperty("target").GetString());
        Assert.Equal(
            ["{\"op\":\"add\",\"name\":\"My_Met\",\"kind\":\"bool\",\"default\":true}",
             "{\"op\":\"add\",\"name\":\"My_Visits\",\"kind\":\"int\",\"default\":4}"],
            json.RootElement.GetProperty("flags").EnumerateArray().Select(op => JsonSerializer.Serialize(op)));
        Assert.DoesNotContain("private", System.Text.Encoding.UTF8.GetString(patch));
        Assert.Contains(result.Warnings, line => line.Contains("Taken is not added. The game has"));
        Assert.Contains(result.Warnings, line => line.Contains("Hand_Made is not added. A patch in mod/patches"));
        Assert.Equal(["bool", "bool", "int"], new[] { "Hand_Made", "My_Met", "My_Visits" }
            .Select(name => result.Flags[Murmur3.Hash32(name)]));
        Assert.False(result.Flags.ContainsKey(Murmur3.Hash32("Taken")));
    }

    [Fact]
    public void WarnsAboutAConditionNoFlagAnswers()
    {
        var added = new Dictionary<uint, string>
        {
            [Murmur3.Hash32("Mine")] = "bool", [Murmur3.Hash32("MyCount")] = "int",
        };
        var warnings = new List<string>();
        ProjectFlags.CheckConditions(DumpFolder.Open(_dumpFolder), added,
            [("A", "Taken"), ("B", "Taken_And"), ("C", "Mine"), ("D", "M0123abcd.Chest"), ("E", "Count"),
             ("F", "MyCount"), ("G", "Typo"), ("H", "Typo"), ("I", "Typo"), ("J", "Typo")], warnings);
        Assert.Equal(3, warnings.Count);
        Assert.StartsWith("E: shown by the flag Count, which is not an on/off flag", warnings[0]);
        Assert.StartsWith("F: shown by the flag MyCount, which is not an on/off flag", warnings[1]);
        Assert.StartsWith("G, H, I and 1 more: shown by the flag Typo, which neither", warnings[2]);
    }

    [Fact]
    public void ReadsWhatANodeSaysOfItsCondition()
    {
        Assert.True(PlacementCondition.TryRead(new Dictionary<string, object?>(), out var none));
        Assert.Null(none);
        Assert.True(PlacementCondition.TryRead(
            new Dictionary<string, object?> { ["FlagName"] = "A", ["IsNegation"] = true }, out var some));
        Assert.Equal(new PlacementCondition("A", WhileOff: true), some);
        Assert.False(PlacementCondition.TryRead("A", out _));
        Assert.False(PlacementCondition.TryRead(new Dictionary<string, object?> { ["IsNegation"] = true }, out _));
    }

    [Fact]
    public void ChangesOnlyWhatDiffersFromTheGamesCondition()
    {
        var plain = Actor(null);
        Assert.Empty(PlacementCondition.Changes(plain, null));
        var add = Assert.Single(PlacementCondition.Changes(plain, new PlacementCondition("A")));
        Assert.Equal((ValueChange.Add, "Presence", 4), (add.Change, add.Path, add.Index));

        var conditional = Actor(new Dictionary<string, object?> { ["FlagName"] = "A", ["IsCheckLazy"] = false });
        Assert.Empty(PlacementCondition.Changes(conditional, new PlacementCondition("A")));
        var remove = Assert.Single(PlacementCondition.Changes(conditional, null));
        Assert.Equal((ValueChange.Remove, "Presence", 4), (remove.Change, remove.Path, remove.Index));
        Assert.Equal(["Set Presence/FlagName B", "Add Presence/IsNegation True"],
            PlacementCondition.Changes(conditional, new PlacementCondition("B", WhileOff: true))
                .Select(edit => $"{edit.Change} {edit.Path} {edit.Value}"));
    }

    [Fact]
    public async Task HeadlessExportGivesActorsTheirConditions()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        Game(Bank, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placement(0xa1, null), Placement(0xa2, "Taken"), Placement(0xa3, "Taken"), Placement(0xa4, null),
                Placement(0xa5, "Taken"),
            },
        });
        Assert.Equal(0, Generator.Run(["new", _dumpFolder, _project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank]));
        ProjectFlags.Put(_project, new ProjectFlag("My_Flag"));

        // The metadata as the Flags dock sets it.
        File.WriteAllText(Path.Combine(_project, "edit.gd"), $$"""
            extends SceneTree

            func _init():
            	var path = "{{MapPaths.ForBanc(Bank).Actors}}"
            	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
            	var plain = find(root, "00000000000000a1")
            	var copy = plain.duplicate()
            	copy.name = "TheCopy"
            	plain.get_parent().add_child(copy)
            	copy.owner = root
            	copy.set_meta("ocarina_presence", {"FlagName": "My_Flag", "IsNegation": true})
            	plain.set_meta("ocarina_presence", {"FlagName": "My_Flag"})
            	find(root, "00000000000000a2").set_meta("ocarina_presence", {"FlagName": "My_Flag"})
            	find(root, "00000000000000a3").set_meta("ocarina_presence", {})
            	find(root, "00000000000000a4").set_meta("ocarina_presence", {"FlagName": "Nobody"})
            	find(root, "00000000000000a5").set_meta("ocarina_presence", {"FlagName": "Taken"})
            	var scene = PackedScene.new()
            	scene.pack(root)
            	ResourceSaver.save(scene, path)
            	quit()

            func find(node, hash):
            	if node.get_meta("ocarina_hash", "") == hash:
            		return node
            	for child in node.get_children():
            		var found = find(child, hash)
            		if found != null:
            			return found
            	return null
            """);
        await Run("--script", "res://edit.gd");
        string mods = Path.Combine(_root, "mods");
        string log = await Run("--", "--export-longshot", mods, "--mod-id", "local/flags");
        Assert.DoesNotContain("SCRIPT ERROR", log);

        string patches = Path.Combine(mods, "flags", "patches");
        using (var flags = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(patches, "forge-flags.json"))))
            Assert.Equal("My_Flag", flags.RootElement.GetProperty("flags")[0].GetProperty("name").GetString());
        Assert.False(File.Exists(Path.Combine(mods, "flags", ProjectFlags.FileName)));
        string bank = Path.Combine(patches, Bank.Replace('/', Path.DirectorySeparatorChar));
        var main = Ops(bank + ".json", "placements");
        // The copy is added with its condition.
        var added = Assert.Single(main, op => op.GetProperty("op").GetString() == "add").GetProperty("value");
        Assert.Equal("{\"FlagName\":\"My_Flag\",\"IsCheckLazy\":false,\"IsNegation\":true}",
            JsonSerializer.Serialize(added.GetProperty("Presence")));
        // The game's condition on another flag is changed, and the one left as it is makes no op.
        Assert.Equal(["0x00000000000000a2 Presence/FlagName My_Flag"],
            main.Where(op => op.GetProperty("op").GetString() == "set").Select(op =>
                $"{op.GetProperty("hash").GetString()} {op.GetProperty("path").GetString()} "
                + op.GetProperty("value").GetString()));
        // A condition new to its actor, or taken from it, goes by the actor's position.
        Assert.Equal(["add Actors/0/Presence", "add Actors/3/Presence", "remove Actors/2/Presence"],
            Ops(bank + ".fields.json", "ops")
                .Select(op => $"{op.GetProperty("op").GetString()} {op.GetProperty("path").GetString()}")
                .Order(StringComparer.Ordinal));
        Assert.Contains("shown by the flag Nobody, which neither the game nor this mod has", log);
        Assert.DoesNotContain("shown by the flag My_Flag", log);

        async Task<string> Run(params string[] arguments)
        {
            var start = new ProcessStartInfo(godot)
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", _project }.Concat(arguments))
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(),
                process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, string.Concat(streams));
            return string.Concat(streams);
        }

        static JsonElement[] Ops(string file, string key)
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            return json.RootElement.GetProperty(key).EnumerateArray().Select(op => op.Clone()).ToArray();
        }

        static Dictionary<string, object?> Placement(ulong hash, string? flag)
        {
            var actor = new Dictionary<string, object?>
            {
                ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(hash),
                ["Translate"] = new List<object?> { (float)(hash & 0xf), 0f, 0f },
            };
            if (flag is not null)
                actor["Presence"] = new Dictionary<string, object?>
                {
                    ["FlagName"] = flag, ["IsCheckLazy"] = false, ["IsNegation"] = false,
                };
            return actor;
        }
    }

    static ActorPlacement Actor(Dictionary<string, object?>? presence) => new()
    {
        Hash = 7, Index = 4,
        SourceRecord = presence is null ? new Dictionary<string, object?>()
            : new Dictionary<string, object?> { ["Presence"] = presence },
    };

    static Dictionary<string, object?> Row(string name) => new() { ["Hash"] = new BymlU32(Murmur3.Hash32(name)) };

    void Game(string path, object document)
    {
        string file = Path.Combine(_dumpFolder, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(document));
    }
}
