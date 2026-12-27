using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class LongshotPackageTests
{
    [Fact]
    public void WritesOnlyChangedBanksAndKeepsExistingPackageOnAnEmptyExport()
    {
        string path = Path.Combine(Path.GetTempPath(), $"forge-{Guid.NewGuid():N}.lsmod");
        const string bank = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs";
        try
        {
            var edits = new Dictionary<string, List<LongshotPackage.PlacementEdit>>
            {
                [bank] = [new(0xfcd602cf82539d10UL, "Translate", [10, 20, -30]),
                    new(0xfcd602cf82539d10UL, "Scale", [2, 0.5f, 2], AddsField: true, Index: 7)],
                ["Banc/HyruleField/HyruleField_Adult_Static.bcett.byml.zs"] = [],
            };
            var notes = new List<string>();
            Assert.True(LongshotPackage.Write(path, "local/field-edits", "Field edits", edits, notes: notes));
            Assert.Contains("1 scale or rotation value is added", Assert.Single(notes));
            Assert.False(LongshotPackage.Write(path, "local/field-edits", "Field edits", new Dictionary<string, List<LongshotPackage.PlacementEdit>>()));
            using var archive = ZipFile.OpenRead(path);
            Assert.Equal(new[] { "mod.toml", $"patches/{bank}.fields.json", $"patches/{bank}.json", "romfs/" },
                archive.Entries.Select(entry => entry.FullName));
            // Current Longshot refuses a placement "add" that names a field, so the field is added by position.
            using var fields = JsonDocument.Parse(archive.GetEntry($"patches/{bank}.fields.json")!.Open());
            var added = Assert.Single(fields.RootElement.GetProperty("ops").EnumerateArray());
            Assert.Equal("add", added.GetProperty("op").GetString());
            Assert.Equal("Actors/7/Scale", added.GetProperty("path").GetString());
            Assert.Equal(new[] { "2.0", "0.5", "2.0" },
                added.GetProperty("value").EnumerateArray().Select(value => value.GetRawText()));
            using var manifest = new StreamReader(archive.GetEntry("mod.toml")!.Open());
            Assert.Equal(Manifest("local/field-edits", "Field edits"), manifest.ReadToEnd());
            using var patch = JsonDocument.Parse(archive.GetEntry($"patches/{bank}.json")!.Open());
            Assert.Equal(bank, patch.RootElement.GetProperty("target").GetString());
            var changes = patch.RootElement.GetProperty("placements");
            var set = Assert.Single(changes.EnumerateArray());
            Assert.Equal("0xfcd602cf82539d10", set.GetProperty("hash").GetString());
            Assert.Equal("set", set.GetProperty("op").GetString());
            Assert.Equal(-30, set.GetProperty("value")[2].GetInt32());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WritesAModFolderAndReplacesOnlyItsOwnPatches()
    {
        string root = Path.Combine(Path.GetTempPath(), $"forge-folder-{Guid.NewGuid():N}");
        string mods = Path.Combine(root, "mods");
        const string child = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs";
        const string adult = "Banc/HyruleField/HyruleField_Adult_Static.bcett.byml.zs";
        const string id = "local/field-edits";
        try
        {
            Directory.CreateDirectory(mods);
            string folder = LongshotPackage.ModFolder(mods, id);
            Assert.Equal(Path.Combine(mods, "field-edits"), folder);
            Assert.True(LongshotPackage.WriteFolder(mods, id, "Field edits", Edits(child, adult)));
            Assert.True(Directory.Exists(Path.Combine(folder, "romfs")));
            using (var patch = JsonDocument.Parse(File.ReadAllBytes(Patch(child))))
                Assert.Equal(child, patch.RootElement.GetProperty("target").GetString());

            string manifest = Path.Combine(folder, "mod.toml");
            Assert.Equal(Manifest(id, "Field edits"), File.ReadAllText(manifest));
            Assert.False(File.Exists(Path.Combine(folder, "mod.json")));
            File.WriteAllText(manifest, "edited");
            string handWritten = Path.Combine(folder, "patches", "mine.json");
            File.WriteAllText(handWritten, "mine");
            Assert.True(LongshotPackage.WriteFolder(mods, id, "Field edits", Edits(child)));
            Assert.True(File.Exists(Patch(child)));
            Assert.False(File.Exists(Patch(adult)));
            Assert.Equal("edited", File.ReadAllText(manifest));
            Assert.Equal("mine", File.ReadAllText(handWritten));

            Assert.False(LongshotPackage.WriteFolder(mods, id, "Field edits", Edits()));
            Assert.True(File.Exists(Patch(child)));
            Assert.Empty(Directory.GetFiles(folder, "*.forge-tmp", SearchOption.AllDirectories));

            string Patch(string bank) => Path.Combine(folder, "patches", bank + ".json");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void WritesOnlyTheFilesThatChanged()
    {
        const string child = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs";
        const string adult = "Banc/HyruleField/HyruleField_Adult_Static.bcett.byml.zs";
        const string id = "local/field-edits";
        var old = new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc);
        using var root = new TempFolder("forge-only-changed");
        string mods = Path.Combine(root.Path, "mods");
        Directory.CreateDirectory(mods);
        string folder = LongshotPackage.ModFolder(mods, id);

        // (the manifest and two patches of maps, and two files made elsewhere)
        var count = Export(Edits(child, adult), "one", "two");
        Assert.Equal((5, 0, 0), (count.Written, count.Same, count.Removed));
        Assert.Equal("5 of 5 files were new or changed.", count.ToString());

        // Nothing changed: not even Forge's own list of the files is touched.
        Age();
        count = Export(Edits(child, adult), "one", "two");
        Assert.Equal((0, 5, 0), (count.Written, count.Same, count.Removed));
        Assert.Equal("Nothing changed: all 5 files were up to date.", count.ToString());
        Assert.Empty(Touched());

        // One of them has other bytes, as many as before.
        count = Export(Edits(child, adult), "one", "TWO");
        Assert.Equal((1, 4, 0), (count.Written, count.Same, count.Removed));
        Assert.Equal("1 of 5 files was new or changed.", count.ToString());
        Assert.Equal(["romfs/b.bin"], Touched());
        Assert.Equal("TWO", File.ReadAllText(Path.Combine(folder, "romfs", "b.bin")));

        // One is no longer in the mod.
        Age();
        count = Export(Edits(child), "one", "TWO");
        Assert.Equal((0, 4, 1), (count.Written, count.Same, count.Removed));
        Assert.Equal("No file was written, and 1 no longer needed was removed.", count.ToString());
        Assert.Equal([LongshotPackage.Marker], Touched());
        Assert.False(File.Exists(Path.Combine(folder, "patches", adult + ".json")));

        // One that something else changed or took away since is put right.
        File.WriteAllText(Path.Combine(folder, "romfs", "a.bin"), "not");
        File.Delete(Path.Combine(folder, "romfs", "b.bin"));
        Age();
        count = Export(Edits(child), "one", "TWO");
        Assert.Equal((2, 2, 0), (count.Written, count.Same, count.Removed));
        Assert.Equal(["romfs/a.bin", "romfs/b.bin"], Touched());
        Assert.Equal("one", File.ReadAllText(Path.Combine(folder, "romfs", "a.bin")));

        LongshotPackage.FileCount Export(Dictionary<string, List<LongshotPackage.PlacementEdit>> edits, string a, string b)
        {
            var written = new LongshotPackage.FileCount();
            Assert.True(LongshotPackage.WriteFolder(mods, id, "Field edits", edits,
                patches: [("romfs/a.bin", Encoding.UTF8.GetBytes(a)), ("romfs/b.bin", Encoding.UTF8.GetBytes(b))], count: written));
            return written;
        }
        IEnumerable<string> All() => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories);
        void Age()
        {
            foreach (string file in All()) File.SetLastWriteTimeUtc(file, old);
        }
        string[] Touched() => [.. All().Where(file => File.GetLastWriteTimeUtc(file) != old)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void RefusesAFolderForgeDidNotWriteAndAFolderThatIsNotMods()
    {
        string root = Path.Combine(Path.GetTempPath(), $"forge-folder-{Guid.NewGuid():N}");
        string mods = Path.Combine(root, "mods");
        var edits = Edits("Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs");
        try
        {
            string other = Path.Combine(mods, "by-hand");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "mod.json"), "by hand");
            Assert.Throws<InvalidOperationException>(() => LongshotPackage.WriteFolder(mods, "local/by-hand", "By hand", edits));
            Assert.Equal("by hand", File.ReadAllText(Path.Combine(other, "mod.json")));
            Assert.Single(Directory.GetFileSystemEntries(other));
            Assert.Throws<ArgumentException>(() => LongshotPackage.WriteFolder(other, "local/nested", "Nested", edits));

            Assert.Equal(mods, LongshotPackage.FindModsFolder(root));
            Assert.Equal(mods, LongshotPackage.FindModsFolder(Path.Combine(root, "romfs") + Path.DirectorySeparatorChar));
            Assert.Null(LongshotPackage.FindModsFolder(other));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void KeepsOneFolderToOneModAndNamesAnEarlierExportLeftBehind()
    {
        string root = Path.Combine(Path.GetTempPath(), $"forge-names-{Guid.NewGuid():N}");
        string mods = Path.Combine(root, "mods");
        var edits = Edits("Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs");
        try
        {
            Directory.CreateDirectory(mods);
            Assert.True(LongshotPackage.WriteFolder(mods, "local/town", "town", edits));
            var error = Assert.Throws<InvalidOperationException>(() =>
                LongshotPackage.WriteFolder(mods, "other/town", "town", edits));
            Assert.Contains("holds the mod local/town", error.Message);

            // An export left two folders deep beside the one in use is not moved over it.
            string earlier = Path.Combine(mods, "local", "town");
            Directory.CreateDirectory(earlier);
            File.WriteAllText(Path.Combine(earlier, LongshotPackage.Marker), "[]");
            var notes = new List<string>();
            Assert.True(LongshotPackage.WriteFolder(mods, "local/town", "town", edits, notes: notes));
            Assert.Contains("Delete the earlier folder", Assert.Single(notes));
            Assert.True(Directory.Exists(earlier));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    static string Manifest(string id, string name) =>
        "#:schema https://longshot.magicbean.dev/schemas/mod.schema.json\n"
        + $"id = \"{id}\"\nname = \"{name}\"\nversion = \"0.1.0\"\n";

    [Theory]
    [InlineData("profile.json", "mod.toml")]
    [InlineData("mods.json", "mod.json")]
    [InlineData("longshot.exe", "mod.json")]
    [InlineData("romfs/", "mod.json")]
    [InlineData("", "mod.toml")]
    public void WritesTheManifestTheModsFoldersBuildReads(string beside, string manifest)
    {
        string root = Path.Combine(Path.GetTempPath(), $"forge-manifest-{Guid.NewGuid():N}");
        string mods = Path.Combine(root, "mods");
        try
        {
            Directory.CreateDirectory(mods);
            if (beside.EndsWith('/')) Directory.CreateDirectory(Path.Combine(root, beside));
            else if (beside.Length > 0) File.WriteAllText(Path.Combine(root, beside), "{}");
            var notes = new List<string>();

            Assert.True(LongshotPackage.WriteFolder(mods, "local/edits", "edits",
                Edits("Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs"), notes: notes));

            string folder = LongshotPackage.ModFolder(mods, "local/edits");
            Assert.Equal(manifest, Assert.Single(Directory.GetFiles(folder, "mod.*").Select(Path.GetFileName)));
            var adds = new Dictionary<string, List<LongshotPackage.PlacementEdit>>
            {
                ["Banc/HyruleField/HyruleField_Adult_Static.bcett.byml.zs"] =
                    [new(5, "Scale", [2, 2, 2], AddsField: true, Index: 0)],
            };
            Assert.True(LongshotPackage.WriteFolder(mods, "local/adds", "adds", adds));
            string[] written = Directory.GetFiles(LongshotPackage.ModFolder(mods, "local/adds"), "*.json",
                SearchOption.AllDirectories).Where(file => file.Contains("patches")).ToArray();
            // Builds from before profiles add the field by the placement's hash; current ones by its position.
            Assert.Equal(manifest == "mod.json" ? "placements" : "ops",
                JsonDocument.Parse(File.ReadAllBytes(Assert.Single(written))).RootElement.EnumerateObject()
                    .Last().Name);
            if (manifest == "mod.json")
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, manifest)));
                Assert.Equal("local/edits", json.RootElement.GetProperty("id").GetString());
            }
            if (beside == "profile.json") Assert.Contains("new to this profile", Assert.Single(notes));
            else Assert.Empty(notes);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void TurnsAnEarlierExportsManifestIntoTomlAndKeepsWhatWasAdded()
    {
        string root = Path.Combine(Path.GetTempPath(), $"forge-manifest-{Guid.NewGuid():N}");
        string mods = Path.Combine(root, "mods");
        var edits = Edits("Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs");
        try
        {
            Directory.CreateDirectory(mods);
            File.WriteAllText(Path.Combine(root, "mods.json"), "{}");
            Assert.True(LongshotPackage.WriteFolder(mods, "local/edits", "edits", edits));
            string folder = LongshotPackage.ModFolder(mods, "local/edits");
            string json = Path.Combine(folder, "mod.json"), toml = Path.Combine(folder, "mod.toml");
            File.WriteAllText(json, """
                { "$schema": "x", "id": "local/edits", "name": "My \"best\" mod \u00e9\n", "version": "1.2.0",
                  "author": null, "game": { "builds": ["*"] }, "settings": [ { "id": "a", "on": true, "max": 3.5 } ],
                  "odd key": [] }
                """);

            // The folder is now read by a build with profiles.
            File.Delete(Path.Combine(root, "mods.json"));
            File.WriteAllText(Path.Combine(root, "profile.json"), "{}");
            var notes = new List<string>();
            Assert.True(LongshotPackage.WriteFolder(mods, "local/edits", "edits", edits, notes: notes));

            // A profile takes the mod one folder up, and the earlier one goes with it.
            Assert.False(Directory.Exists(Path.Combine(mods, "local")));
            folder = LongshotPackage.ModFolder(mods, "local/edits");
            Assert.Equal(Path.Combine(mods, "edits"), folder);
            json = Path.Combine(folder, "mod.json");
            toml = Path.Combine(folder, "mod.toml");
            Assert.False(File.Exists(json));
            Assert.True(File.Exists(json + ".bak"));
            Assert.Equal(3, notes.Count);
            Assert.Contains(notes, note => note.StartsWith("Moved the mod from", StringComparison.Ordinal));
            Assert.Contains(notes, note => note.Contains("mod.json is now mod.toml"));
            Assert.Contains(notes, note => note.Contains("new to this profile"));
            File.WriteAllText(Path.Combine(root, "profile.json"),
                """{ "mods": [ { "id": "local/edits", "on": true, "path": "mods/edits" } ] }""");
            Assert.Equal(new[]
            {
                "#:schema https://longshot.magicbean.dev/schemas/mod.schema.json",
                "id = \"local/edits\"",
                "name = \"My \\\"best\\\" mod \u00e9\\u000A\"",
                "version = \"1.2.0\"",
                "game = { builds = [\"*\"] }",
                "settings = [{ id = \"a\", on = true, max = 3.5 }]",
                "\"odd key\" = []",
            }, File.ReadAllLines(toml));

            // From then on the mod.toml is the user's.
            File.WriteAllText(toml, "edited");
            Assert.True(LongshotPackage.WriteFolder(mods, "local/edits", "edits", edits));
            Assert.Equal("edited", File.ReadAllText(toml));

            // A manifest that cannot be read is left alone.
            File.Delete(toml);
            File.WriteAllText(json, "{ broken");
            notes.Clear();
            Assert.True(LongshotPackage.WriteFolder(mods, "local/edits", "edits", edits, notes: notes));
            Assert.False(File.Exists(toml));
            Assert.Equal("{ broken", File.ReadAllText(json));
            Assert.Contains("cannot be read", Assert.Single(notes));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    static Dictionary<string, List<LongshotPackage.PlacementEdit>> Edits(params string[] banks) =>
        banks.ToDictionary(bank => bank, _ => new List<LongshotPackage.PlacementEdit> { new(1, "Translate", [1, 2, 3]) });

    [GodotFact]
    public async Task HeadlessExportAddsActorsCopiedFromAnotherMap()
    {
        using var root = new TempFolder("forge-copy");
        string basePath = root.Path;
        string dump = SyntheticDump.Write(Path.Combine(basePath, "dump"));
        string destination = FieldLoader.DefaultBanc[..^3];
        const string source = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
        WriteBank(source, 0x90);
        WriteBank(source.Replace("_Static", "_Dynamic", StringComparison.Ordinal), 0x91);
        string project = Path.Combine(basePath, "project");
        Assert.Equal(0, GodotRun.Forge("new", dump, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", destination, "--map", source));

        // Paste one actor onto the map root and one under Actors, as the editor saves them.
        string scene = ProjectPaths.Disk(project, MapPaths.ForBanc(destination).Scene);
        var lines = File.ReadAllLines(scene).ToList();
        lines.Insert(1, $"\n[ext_resource type=\"PackedScene\" path=\"{ProjectPaths.ModelScene("Obj_Tree")}\" id=\"copied\"]");
        foreach (var (name, parent, hash) in new[] { ("RootCopy", ".", 0x91), ("ActorsCopy", "Actors", 0x90) })
        {
            lines.Add($"\n[node name=\"{name}\" parent=\"{parent}\" instance=ExtResource(\"copied\")]");
            lines.Add("transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 5, 6, 7)");
            lines.Add($"metadata/ocarina_hash = \"{hash:x16}\"");
        }
        // Parts a mod cannot hold: a mesh on its own under Actors, and one added inside a placed actor.
        Assert.Empty(ModelEdits.Check(project, ManifestStore.Load(project)!));
        lines.Add("\n[node name=\"LoosePart\" type=\"MeshInstance3D\" parent=\"Actors\"]");
        lines.Add("\n[node name=\"AddedPart\" type=\"MeshInstance3D\" parent=\"Actors/ActorsCopy\"]");
        // A copy made local: the metadata without the instance, and its mesh as an ordinary node.
        lines.Add("\n[node name=\"LocalCopy\" type=\"Node3D\" parent=\"Actors\"]\nmetadata/ocarina_hash = \"0000000000000090\"");
        lines.Add("\n[node name=\"LocalPart\" type=\"MeshInstance3D\" parent=\"Actors/LocalCopy\"]");
        // Changes inside actors, as Editable Children saves them: a hidden mesh, and a node added further in.
        lines.Add("\n[node name=\"Leaves\" parent=\"RootCopy\"]\nvisible = false");
        lines.Add("\n[node name=\"DeepPart\" type=\"MeshInstance3D\" parent=\"Actors/ActorsCopy/Skeleton\"]");
        lines.Add("\n[editable path=\"RootCopy\"]\n[editable path=\"Actors/ActorsCopy\"]");
        File.WriteAllLines(scene, lines);
        File.AppendAllText(ProjectPaths.Disk(project, ProjectPaths.ModelScene("Obj_Tree")),
            "\n[node name=\"Lamp\" type=\"OmniLight3D\" parent=\".\"]\n");
        string po = ProjectPaths.Disk(project, "res://locale/en_US.po");
        File.WriteAllText(po, File.ReadAllText(po).Replace("quiet", "loud", StringComparison.Ordinal));

        string mods = Path.Combine(basePath, "mods");
        var (code, log) = await GodotRun.Project(project, "--", "--export-longshot", mods, "--mod-id", "local/copies");
        string folder = Path.Combine(mods, "copies");
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "mod.toml")), log);

        Assert.True(Directory.Exists(Path.Combine(folder, "romfs")));
        Assert.Contains("Actors/LoosePart: a mesh on its own", log);
        Assert.Contains("Actors/ActorsCopy/AddedPart: added inside an actor", log);
        Assert.Contains("Lamp was added (OmniLight3D)", log);
        Assert.Contains("Actors/LocalCopy: not an instance of its model scene", log);
        Assert.DoesNotContain("LocalPart", log);
        Assert.Contains("RootCopy/Leaves: this part of the actor was changed", log);
        Assert.Contains("Actors/ActorsCopy/Skeleton/DeepPart: added inside an actor", log);
        // The generated actors themselves raise nothing.
        Assert.Equal(1, log.Split("this part of the actor was changed").Length - 1);
        Assert.Equal(2, log.Split("added inside an actor").Length - 1);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.DoesNotContain("ERROR:", log);
        // Both copies are in the dynamic file, the one from a static file too: it has no row in the map's baked
        // collision, which a static piece is drawn through.
        string dynamicBank = destination.Replace("_Static", "_Dynamic", StringComparison.Ordinal);
        using (var patch = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "patches", dynamicBank + ".json"))))
        {
            var added = patch.RootElement.GetProperty("placements").EnumerateArray().ToArray();
            Assert.Equal(2, added.Length);
            Assert.All(added, item =>
            {
                Assert.Equal("add", item.GetProperty("op").GetString());
                Assert.Equal("Obj_Tree", item.GetProperty("value").GetProperty("Gyaml").GetString());
                Assert.Equal(6, item.GetProperty("value").GetProperty("Translate")[1].GetDouble());
                Assert.False(item.GetProperty("value").TryGetProperty("SRTHash", out _));
            });
        }
        Assert.False(File.Exists(Path.Combine(folder, "patches", destination + ".json")));
        Assert.Single(Directory.GetFiles(Path.Combine(folder, "patches", "Banc"), "*", SearchOption.AllDirectories));
        Assert.Contains("loud", File.ReadAllText(Path.Combine(folder, "patches", "text", "USen", "ActorMsg.Tree.json")));
        void WriteBank(string bank, ulong hash)
        {
            string path = Path.Combine(dump, "romfs", bank);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Actors"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["Gyaml"] = "Obj_Tree", ["Hash"] = new BymlU64(hash),
                        ["Translate"] = new List<object?> { 0f, 0f, 0f },
                    },
                },
            }));
        }
    }

    [Theory]
    [InlineData("local/my-field", true)]
    [InlineData("owner.name/m1_mod", true)]
    [InlineData("local/a..b", false)]
    [InlineData("local/-map", false)]
    [InlineData("system/map", false)]
    [InlineData("Local/map", false)]
    public void ValidatesLongshotIds(string id, bool valid) => Assert.Equal(valid, LongshotPackage.ValidId(id));
}
