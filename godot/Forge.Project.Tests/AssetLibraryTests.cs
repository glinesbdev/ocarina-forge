using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class AssetLibraryTests
{
    const string KokiriDynamic = "Banc/KokiriForest/KokiriForest_Child_Dynamic.bcett.byml";

    /// <summary>
    /// A synthetic dump with two more actors: a lamp that only another map places, and a post that no map places.
    /// </summary>
    static string Dump(string root)
    {
        string dump = SyntheticDump.Write(root);
        string romfs = Path.Combine(dump, "romfs");
        foreach (string actor in new[] { "Obj_Tree", "Obj_Lamp", "Obj_Post", "Obj_Ghost", "AirWall_A" })
        {
            string pack = Path.Combine(romfs, "Pack", "Actor", actor + ".pack");
            Directory.CreateDirectory(Path.GetDirectoryName(pack)!);
            File.WriteAllBytes(pack, SarcArchive.Pack(new Dictionary<string, byte[]> { ["Actor/note.txt"] = [1] }));
        }
        foreach (string actor in new[] { "Obj_Lamp", "Obj_Post", "AirWall_A" })
            File.WriteAllBytes(Path.Combine(romfs, "Model", $"{actor}.{actor}.bfres"), SyntheticDump.TreeBytes());
        string bank = Path.Combine(romfs, KokiriDynamic);
        Directory.CreateDirectory(Path.GetDirectoryName(bank)!);
        File.WriteAllBytes(bank, Bank("Obj_Lamp", 0x90));
        File.WriteAllBytes(Path.Combine(romfs, KokiriDynamic.Replace("_Dynamic", "_Static")), Bank("Obj_Tree", 0x91));
        return dump;

        static byte[] Bank(string gyaml, ulong hash) => BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = gyaml, ["Hash"] = new BymlU64(hash),
                    ["Translate"] = new List<object?> { 0f, 0f, 0f },
                },
            },
        });
    }

    static string Temp() => Path.Combine(Path.GetTempPath(), "forge-library-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ListsActorsThatHaveAModelWithoutReadingAMap()
    {
        var dump = DumpFolder.Open(Dump(Temp()));
        var notes = new List<string>();

        // The ghost has a pack and no model; the air wall is never drawn.
        Assert.Equal(new[] { "Obj_Lamp", "Obj_Post" },
            ActorLibrary.Discover(dump, notes).Where(name => name != "Obj_Tree"));
        Assert.Empty(notes);
        var field = FieldLoader.LoadActors(dump, ["Obj_Lamp", "Obj_Ghost"]);
        Assert.Equal("Obj_Lamp", Assert.Single(field.Actors, actor => actor.Model is not null).Placement.Gyaml);
    }

    [Fact]
    public void FindsHowTheDumpsMapsPlaceActors()
    {
        var dump = DumpFolder.Open(Dump(Temp()));
        var notes = new List<string>();

        var placed = ActorLibrary.Placed(dump, notes);

        Assert.Equal("dynamic", placed["Obj_Lamp"]);
        Assert.Equal("static", placed["Obj_Tree"]);
        Assert.False(placed.ContainsKey("Obj_Post"));
        Assert.Empty(notes);
        Assert.Equal(new[] { "Obj_Lamp" },
            ActorLibrary.Placed(dump, notes, new HashSet<string> { "Obj_Lamp", "Obj_Post" }).Keys);
    }

    [Fact]
    public async Task HeadlessImportAndExportPlaceAnActorNoMapOfTheProjectHas()
    {
        string root = Temp();
        string dump = Dump(Path.Combine(root, "dump"));
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string project = Path.Combine(root, "project");
        string template = ProjectScaffold.FindTemplate(null);
        string map = FieldLoader.DefaultBanc[..^3];
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Build()
        {
            log.Clear();
            Assert.True(Generator.BuildSelected(dump, project, [map], godot, template, log.Enqueue) == 0,
                string.Join(Environment.NewLine, log));
        }
        async Task<(int Code, string Output)> Godot(params string[] arguments)
        {
            var start = new ProcessStartInfo(godot) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", project, "--" }.Concat(arguments))
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            return (process.ExitCode, string.Concat(streams));
        }

        Build();
        string lamp = ProjectPaths.ModelScene("Obj_Lamp"), post = ProjectPaths.ModelScene("Obj_Post");
        Assert.False(File.Exists(ProjectPaths.Disk(project, lamp)));
        foreach (string actor in new[] { "Obj_Lamp", "Obj_Post" })
        {
            var imported = await Godot("--import-actor", actor);
            Assert.True(imported.Code == 0, imported.Output);
            Assert.Contains($"{actor} is in {ProjectPaths.ModelScene(actor)}", imported.Output);
            // The dock warns about the post, which no map places.
            Assert.Equal(actor == "Obj_Post", imported.Output.Contains($"No map in this dump places {actor}."));
        }
        Assert.True(File.Exists(ProjectPaths.Disk(project, lamp)));
        Assert.Equal(new[] { "Obj_Lamp", "Obj_Post" }, ManifestStore.LoadRequest(project).LibraryActors);
        Assert.Equal("model", ManifestStore.Load(project)!.Files[lamp].Kind);
        var missing = await Godot("--import-actor", "Obj_Ghost");
        Assert.NotEqual(0, missing.Code);

        // A later build keeps the library models, without writing them again.
        Build();
        Assert.Contains("generate library unchanged Obj_Lamp", log);
        Assert.Equal("model", ManifestStore.Load(project)!.Files[lamp].Kind);
        Assert.Equal(new[] { "Obj_Lamp", "Obj_Post" }, ManifestStore.LoadRequest(project).LibraryActors);

        // Place both, and a second instance of an actor the map has, as the editor saves new instances. The lamp
        // is turned a quarter about Y.
        string scene = ProjectPaths.Disk(project, MapPaths.ForBanc(map).Scene);
        var lines = File.ReadAllLines(scene).ToList();
        int resources = 1;
        foreach (var (id, path) in new[] { ("lamp", lamp), ("post", post), ("tree", ProjectPaths.ModelScene("Obj_Tree")) })
            lines.Insert(resources, $"\n[ext_resource type=\"PackedScene\" path=\"{path}\" id=\"{id}\"]");
        foreach (var (name, id, basis) in new[]
        {
            ("Obj_Lamp_new1", "lamp", "-4.371139e-08, 0, 1, 0, 1, 0, -1, 0, -4.371139e-08"),
            ("Obj_Post_4000000000000abc", "post", "1, 0, 0, 0, 1, 0, 0, 0, 1"),
            // A duplicate of the post, which keeps its metadata.
            ("Obj_Post_4000000000000abd", "post", "1, 0, 0, 0, 1, 0, 0, 0, 1"),
            ("Obj_Tree2", "tree", "1, 0, 0, 0, 1, 0, 0, 0, 1"),
        })
        {
            lines.Add($"\n[node name=\"{name}\" parent=\"Actors\" instance=ExtResource(\"{id}\")]");
            lines.Add($"transform = Transform3D({basis}, 5, 6, 7)");
            if (id == "post") lines.Add("metadata/ocarina_new_hash = \"4000000000000abc\"");
        }
        File.WriteAllLines(scene, lines);

        string mods = Path.Combine(root, "mods");
        var export = await Godot("--export-longshot", mods, "--mod-id", "local/library");
        Assert.True(export.Code == 0, export.Output);
        Assert.Contains("added Obj_Lamp to ", export.Output);
        Assert.Contains("No map in the dump places this actor", export.Output);
        Assert.DoesNotContain("unsupported transform", export.Output);

        // The map has a Static and a Dynamic bank. The lamp goes where the game places lamps.
        var added = new Dictionary<string, (string Bank, JsonElement Value)>(StringComparer.Ordinal);
        var posts = new List<string>();
        string patches = Path.Combine(mods, "library", "patches", "Banc");
        foreach (string file in Directory.GetFiles(patches, "*.json", SearchOption.AllDirectories))
        {
            using var patch = JsonDocument.Parse(File.ReadAllBytes(file));
            foreach (var placement in patch.RootElement.GetProperty("placements").EnumerateArray())
            {
                Assert.Equal("add", placement.GetProperty("op").GetString());
                var value = placement.GetProperty("value").Clone();
                string gyaml = value.GetProperty("Gyaml").GetString()!;
                if (gyaml == "Obj_Post") posts.Add(placement.GetProperty("hash").GetString()!);
                added.TryAdd(gyaml, (Path.GetFileName(file), value));
            }
        }
        Assert.Equal(new[] { "Obj_Lamp", "Obj_Post", "Obj_Tree" }, added.Keys.Order(StringComparer.Ordinal));
        // The placement has the hash in the actor's name; its duplicate gets another.
        Assert.Equal(2, posts.Distinct().Count());
        Assert.Single(posts, hash => hash.EndsWith("4000000000000abc", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("_Dynamic", added["Obj_Lamp"].Bank);
        // Its map places it in the static file, but with no row in the baked collision it goes in the dynamic one.
        Assert.Contains("_Dynamic", added["Obj_Post"].Bank);
        Assert.Equal(6, added["Obj_Lamp"].Value.GetProperty("Translate")[1].GetDouble());
        Assert.Equal(Math.PI / 2, Math.Abs(added["Obj_Lamp"].Value.GetProperty("Rotate")[1].GetDouble()), 5);
    }
}
