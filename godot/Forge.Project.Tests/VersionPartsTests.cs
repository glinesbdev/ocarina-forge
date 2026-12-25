using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The versions that decide whether a made project's files are written again. Each feature holds its own part; the
/// joined texts and the hashes made from them are held here letter for letter, since a change rebuilds every project.
/// A feature that raises its part raises it here too.
/// </summary>
public sealed class VersionPartsTests
{
    const string Uv = "bfres-uv-origin-1", Tint = "bfres-tint-8", Rig = "bfres-rig-binding-3", Water = "bfres-water-surface-2";

    /// <summary>For each kind of model, the version in its hash and manifest entry, and that hash.</summary>
    static readonly (bool Uvs, bool Rigged, bool Water, string Version, string Hash)[] Models =
    [
        (false, false, false, Tint,
            "7e8fc1fd14c09ee4c2413fd1ed983e85848ed52d3703c7fd972bd8d0343cdacd"),
        (false, false, true, $"{Tint}|{Water}",
            "23beea0e51c1575025f97f2f8b6e517202d74a77dcccf10109d87708827bb409"),
        (false, true, false, $"{Tint}|{Rig}",
            "6b4707ff5d0503b23deaf56d6aa4673bf5bafe7889567c2bb71f03f38cd3f2af"),
        (false, true, true, $"{Tint}|{Rig}|{Water}",
            "80cd92be5686daedc6a8f3b5ba7d90a510ca47101c91c3314d40650498536bef"),
        (true, false, false, $"{Uv}|{Tint}",
            "420d57b03f328cec21c3edcb6257b63be16b7b24cf972f493113b87be489fd5c"),
        (true, false, true, $"{Uv}|{Tint}|{Water}",
            "a2f65c09e99d03356e3e63ee519e1cf62122c696c8c4f0aa5e4360f6ba5a889f"),
        (true, true, false, $"{Uv}|{Tint}|{Rig}",
            "b8743dbdf03c7ede43d3a22d8d5b89ed312f0fa0543c0daf1fa75ecd6df3a175"),
        (true, true, true, $"{Uv}|{Tint}|{Rig}|{Water}",
            "882c15d236badf88fc81c13af361bad5cf85a9cbb2b182361b1f4fc9d16f0b2d"),
    ];

    [Fact]
    public void ModelsKeepTheirVersionsAndHashes()
    {
        InTemp(root =>
        {
            var dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(root, "dump")));
            var actual = new List<(bool, bool, bool, string, string)>();
            foreach (var row in Models)
            {
                var field = FieldLoader.Load(dump);
                var model = field.Actors.First(actor => actor.Model is not null).Model!;
                var positions = new List<Vec3> { new(0, 0, 0), new(1, 0, 0), new(0, 0, 1) };
                model.Parts.Clear();
                model.Skeleton.Clear();
                model.Clips.Clear();
                model.Parts.Add(new ImportedPart
                {
                    Name = row.Water ? "water_top" : "Trunk", Material = "Mt_Bark", Positions = positions, Indices = [0, 1, 2],
                    Uvs = row.Uvs ? [new(0, 0), new(1, 0), new(0, 1)] : null,
                });
                if (row.Rigged) model.Clips.Add(new ImportedClip { Name = "Sway" });

                var job = ProjectPlan.Build(dump, field, null, Path.Combine(root, "project"));
                var planned = Assert.Single(job.Models);
                var entry = ProjectPlan.ToManifest(job).Files[ProjectPaths.ModelScene("Obj_Tree")];
                Assert.Equal(planned.Version, entry.Version);
                Assert.Equal(planned.Hash, entry.Hash);
                actual.Add((row.Uvs, row.Rigged, row.Water, planned.Version, planned.Hash));
            }
            Assert.Equal(Models, actual);
        });
    }

    [Fact]
    public void MapsAndPicturesKeepTheirVersionsAndHashes()
    {
        InTemp(root =>
        {
            string folder = SyntheticDump.Write(Path.Combine(root, "dump"));
            var dump = DumpFolder.Open(folder);
            var field = FieldLoader.Load(dump);
            var actor = field.Actors.First(item => item.Model is not null);
            string name = actor.Textures.Keys.Order(StringComparer.Ordinal).First();
            string project = Path.Combine(root, "project");

            Assert.Equal("godot-project-7", ProjectPlan.ImporterVersion);
            Assert.Equal(new[] { "area-placements-14", "area-placements-14|baked-terrain-mesh-4" }, ProjectPlan.MapVersions);
            var plain = ProjectPlan.Build(dump, field, null, project);
            Assert.Equal("godot-project-7", ProjectPlan.ToManifest(plain).Importer);
            Assert.Equal("3067d46498fbe47f1bc27ab0087b9a513da627742d89ba7d661e457639e6d21e",
                Map(plain, "area-placements-14"));
            var solid = Assert.Single(plain.Textures, texture => texture.Name == name);

            // A picture with see-through pixels: its first colour is not the larger one, and its indices are all 3.
            var image = new CompressedTexture
            {
                Name = name, Width = 4, Height = 4, Codec = GpuCodec.Bc1, Blocks = [0, 0, 0, 0, 255, 255, 255, 255],
            };
            foreach (var placed in field.Actors.Where(item => item.Model is not null)) placed.Textures[name] = image;
            // A ground tile, which is only looked for, so that the terrain is baked onto the ground.
            string ground = Path.Combine(folder, "romfs", "Phive", "StaticCompoundBody", "HyruleField");
            Directory.CreateDirectory(ground);
            File.WriteAllBytes(Path.Combine(ground, "HyruleField_Child_X0_Z0.Nin_Ounce_NVN2.bphsc"), [1, 2, 3]);

            var baked = ProjectPlan.Build(dump, field, null, project);
            Assert.Equal("3a4a3d74d89fda2f85a3a6e6439d015280bf82af1afcc4f3277aadddac0e7376",
                Map(baked, "area-placements-14|baked-terrain-mesh-4"));
            var seen = Assert.Single(baked.Textures, texture => texture.Name == name);
            Assert.Equal("c75ad7049f4f188554c39dabdf91dc10a5002cdb2768b49b09e954741cf0e850", solid.Hash);
            Assert.Equal("c9e04d8a965f2e7dce63930df9a2d76e1bef2e54080ed7066c371704f6acceb3", seen.Hash);
        });

        static string Map(ProjectJob job, string version)
        {
            var entry = ProjectPlan.ToManifest(job).Files[job.Map.Paths.Scene];
            Assert.Equal(version, job.Map.Version);
            Assert.Equal(version, entry.Version);
            Assert.Equal(job.Map.Hash, entry.Hash);
            return entry.Hash;
        }
    }

    [Fact]
    public void ScriptsTextsAndFlagsKeepTheirHashes()
    {
        InTemp(root =>
        {
            string folder = SyntheticDump.Write(Path.Combine(root, "dump"));
            Directory.CreateDirectory(Path.Combine(folder, "romfs", "GameData"));
            File.WriteAllBytes(Path.Combine(folder, "romfs", "GameData", "GameDataList.Product.100.byml"),
                BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?>() }));
            var dump = DumpFolder.Open(folder);
            string project = Path.Combine(root, "project");

            Assert.Equal("ab3ba64913c5b322ad12d25495708904adcb6fb2912f5a0ea7d6ba269866d784",
                EventScripts.Export(dump, null, project).Files["res://events/Sample_Demo.cs"].Hash);
            Assert.Equal("ad590080cd86158247f9ca358fabb9c070608d38c60bdaa7f62cabb6765957e7",
                GameText.Export(dump, null, project).Files["res://locale/en_US.po"].Hash);
            Assert.Equal("1c7330174fced817fc9001cd575221a875bcc18c0ec0785503b6e0fe369da2d2",
                Assert.Single(GameDataDefaults.Export(dump, null, project, [])).Value.Hash);
        });
    }

    /// <summary>
    /// Read from the source, so that the add-ons' parts and ones nobody joins yet are seen too.
    /// </summary>
    [Fact]
    public void NoTwoPartsShareAName()
    {
        var part = new Regex(@"const string \w*Version = ""([a-z0-9-]+)-\d+""");
        var names = new[] { "Forge.Import", "Forge.Project", "template" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Source(), folder), "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => part.Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .ToList();
        Assert.Contains("bfres-tint", names);
        Assert.Contains("area-placements", names);
        Assert.Empty(names.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key));
    }

    /// <summary>The <c>godot</c> folder.</summary>
    static string Source([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;

    static void InTemp(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-versions-" + Guid.NewGuid().ToString("N"));
        try { test(root); }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
