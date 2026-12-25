using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The versions that decide whether a made project's files are written again. Each feature holds its own part. What is
/// held here is which parts a file has and their order, not their numbers, so that a feature raises its part in its own
/// file only.
/// </summary>
public sealed class VersionPartsTests
{
    const string Uv = "bfres-uv-origin", Tint = "bfres-tint", Rig = "bfres-rig-binding", Water = "bfres-water-surface";

    [Theory]
    [InlineData(false, false, false, Tint)]
    [InlineData(false, false, true, Tint + "|" + Water)]
    [InlineData(false, true, false, Tint + "|" + Rig)]
    [InlineData(false, true, true, Tint + "|" + Rig + "|" + Water)]
    [InlineData(true, false, false, Uv + "|" + Tint)]
    [InlineData(true, false, true, Uv + "|" + Tint + "|" + Water)]
    [InlineData(true, true, false, Uv + "|" + Tint + "|" + Rig)]
    [InlineData(true, true, true, Uv + "|" + Tint + "|" + Rig + "|" + Water)]
    public void AModelHasThePartsOfWhatItHolds(bool uvs, bool rigged, bool water, string parts)
    {
        InTemp(root =>
        {
            var dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(root, "dump")));
            var field = FieldLoader.Load(dump);
            var model = field.Actors.First(actor => actor.Model is not null).Model!;
            model.Parts.Clear();
            model.Skeleton.Clear();
            model.Clips.Clear();
            model.Parts.Add(new ImportedPart
            {
                Name = water ? "water_top" : "Trunk", Material = "Mt_Bark", Indices = [0, 1, 2],
                Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 0, 1)],
                Uvs = uvs ? [new(0, 0), new(1, 0), new(0, 1)] : null,
            });
            if (rigged) model.Clips.Add(new ImportedClip { Name = "Sway" });

            var job = ProjectPlan.Build(dump, field, null, Path.Combine(root, "project"));
            var planned = Assert.Single(job.Models);
            var entry = ProjectPlan.ToManifest(job).Files[ProjectPaths.ModelScene("Obj_Tree")];
            Assert.Equal(parts, Names(planned.Version));
            Assert.Equal((planned.Version, planned.Hash), (entry.Version, entry.Hash));
        });
    }

    [Fact]
    public void AMapHasAPartForItsBakedTerrain()
    {
        Assert.Equal(new[] { "area-placements", "area-placements|baked-terrain-mesh" }, ProjectPlan.MapVersions.Select(Names));
        InTemp(root =>
        {
            string folder = SyntheticDump.Write(Path.Combine(root, "dump"));
            var dump = DumpFolder.Open(folder);
            var field = FieldLoader.Load(dump);
            string project = Path.Combine(root, "project");
            Assert.Equal(ProjectPlan.MapVersions[0], ProjectPlan.Build(dump, field, null, project).Map.Version);

            // A ground tile, which is only looked for, so that the terrain is baked onto the ground.
            string ground = Path.Combine(folder, "romfs", "Phive", "StaticCompoundBody", "HyruleField");
            Directory.CreateDirectory(ground);
            File.WriteAllBytes(Path.Combine(ground, "HyruleField_Child_X0_Z0.Nin_Ounce_NVN2.bphsc"), [1, 2, 3]);
            Assert.Equal(ProjectPlan.MapVersions[1], ProjectPlan.Build(dump, field, null, project).Map.Version);
        });
    }

    /// <summary>A hash made another way would write every project again.</summary>
    [Fact]
    public void AHashIsMadeAsBefore()
    {
        InTemp(root =>
        {
            string folder = SyntheticDump.Write(Path.Combine(root, "dump"));
            string files = Path.Combine(folder, "romfs", "Versions");
            Directory.CreateDirectory(files);
            File.WriteAllBytes(Path.Combine(files, "A.bin"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(files, "B.bin"), []);
            var dump = DumpFolder.Open(folder);
            string[] sources = ["Versions/B.bin", "Versions/A.bin#Inside", "", "Versions/None.bin"];
            Assert.Equal("godot-project-7", ProjectPlan.ImporterVersion);
            Assert.Equal("4208e10bdd877fe4e79583d1a12c6874157f76b1ce4d4d50cd45b8a47c7b8be3", SourceHash.Of(dump, sources));
            Assert.Equal("c23e1589db16216c7e1b62610c66381ac7f88a9e8502f5c726b894a121fbbee4", SourceHash.Of(dump, sources, "first-1|second-2"));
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

    /// <summary>The parts without their numbers.</summary>
    static string Names(string version) => Regex.Replace(version, @"-\d+(?=\||$)", "");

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
