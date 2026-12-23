using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public class ProjectPlanTests
{
    [Fact]
    public void AChangedGroundArrayChangesTheHashOfItsPictures()
    {
        string root = SyntheticDump.Write(Temp("ground-hash")), array = Path.Combine(root, "romfs", "Tex", "MaterialAlb.bntx");
        File.WriteAllBytes(array, [1, 2, 3]);
        var dump = DumpFolder.Open(root);
        string first = SourceHash.Of(dump, ["Tex/MaterialAlb.bntx#1"]);
        Assert.Equal(first, SourceHash.Of(dump, ["Tex/MaterialAlb.bntx#1"]));
        Assert.NotEqual(first, SourceHash.Of(dump, ["Tex/MaterialAlb.bntx#2"]));
        File.WriteAllBytes(array, [1, 2, 4]);
        File.SetLastWriteTimeUtc(array, DateTime.UtcNow.AddMinutes(1));
        Assert.NotEqual(first, SourceHash.Of(dump, ["Tex/MaterialAlb.bntx#1"]));
    }

    [Fact]
    public void MatchingPlacementsShareAnAreaButDifferentLinksStayAgeSpecific()
    {
        string root = SyntheticDump.Write(Temp("age-map"));
        string child = FieldLoader.DefaultBanc[..^3];
        string adult = child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);
        string adultDynamic = adult.Replace("_Static", "_Dynamic", StringComparison.Ordinal);
        WriteBanc(child,
        [
            Placement("Land_LakeHrl_Tree_A_01", 1, 0), Placement("Enemy_Tektite_Blue", 2, 10, 1),
            Placement("Obj_LonLon_Fence_A_02", 3, 300), Placement("Obj_Tree", 4, 1000),
        ]);
        WriteBanc(adult, [Placement("Land_LakeHrl_Tree_A_01", 11, 0), Placement("Enemy_Tektite_Blue", 12, 10, 2)]);
        WriteBanc(adultDynamic, [Placement("Obj_Tree", 13, 1200)]);
        var dump = DumpFolder.Open(root);
        var areas = MapAreas.Read(dump, adult);
        Assert.Equal(new[] { child, adult }, areas.Bancs);
        var actors = FieldLoader.ReadPlacements(dump, child);
        Assert.Equal("LakeHrl", areas.Area(child, actors[1]));
        Assert.Equal("LonLon", areas.Area(child, actors[2]));
        Assert.Equal("HyruleField", areas.Area(child, actors[3]));
        Assert.Equal(11UL, areas.Shared(child, actors[0])?.Adult.Hash);
        Assert.Null(areas.Shared(child, actors[1]));
        Assert.Equal(3, FieldLoader.ReadPlacements(dump, adultDynamic).Count);

        void WriteBanc(string path, List<object?> placements) => File.WriteAllBytes(
            Path.Combine(root, "romfs", path), BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = placements }));

        static Dictionary<string, object?> Placement(string name, int hash, int x, int link = 0) => new()
        {
            ["Gyaml"] = name, ["Hash"] = hash, ["Translate"] = new List<object?> { x, 0, 0 },
            ["Links"] = new List<object?> { link },
        };
    }

    [Fact]
    public void UntexturedWaterSurfaceSurvivesProxyFiltering()
    {
        var positions = new List<Vec3> { new(0, 0, 0), new(20, 0, 0), new(0, 0, 20) };
        ImportedPart Part(string name, string material, string texture = "") => new()
        {
            Name = name, Material = material, Texture = texture, Positions = positions, Indices = [0, 1, 2],
            Water = ShapeFilter.IsWater(name, material), OmitReason = ShapeFilter.OmitReason(name, material),
        };
        var front = Part("pPlane_front", "Mt_Water_Front");
        var back = Part("pPlane_back", "Mt_Water_Back");
        var volume = Part("WaterVolume", "Mt_Water");
        var ground = Part("Plane", "Mt_Dirt");
        ShapeFilter.Hide([front, back, volume, ground]);
        Assert.True(ProjectPaths.Drawn(front));
        Assert.True(ProjectPlan.UsesSharedWater(front, new Dictionary<string, string>()));
        Assert.False(ProjectPaths.Drawn(back));
        Assert.False(ProjectPaths.Drawn(volume));
        Assert.False(ProjectPaths.Drawn(ground));
        Assert.False(Part("Rock", "Mt_Rock_HrlField_ZoraWaterfall_A").Water);
        var texturedWater = Part("Water", "Mt_Water", "Water_Alb");
        Assert.False(ProjectPlan.UsesSharedWater(texturedWater, new Dictionary<string, string> { ["Water_Alb"] = "water.res" }));
    }

    [Fact]
    public void SyntheticFieldPlansAStableLayout()
    {
        string root = SyntheticDump.Write(Temp("plan"));
        var dump = DumpFolder.Open(root);
        var field = FieldLoader.Load(dump);
        var job = ProjectPlan.Build(dump, field, null, Temp("empty-project"));
        var model = Assert.Single(job.Models);
        Assert.Equal("Obj_Tree", model.Gyaml);
        Assert.Contains(model.Outputs, output => output.ResPath == "res://models/Obj_Tree/Obj_Tree.tscn" && output.Kind == "model");
        Assert.Contains(model.Sources, source => source.Replace('\\', '/').EndsWith("Model/Obj_Tree.Obj_Tree.bfres", StringComparison.Ordinal));
        Assert.False(model.Current);
        Assert.Equal(MapPaths.ForBanc(FieldLoader.DefaultBanc).Scene, job.Map.Outputs[0].ResPath);
        Assert.Contains(job.Map.Outputs, output => output.ResPath == MapPaths.ForBanc(FieldLoader.DefaultBanc).Actors);
        Assert.False(job.Map.Current);
        Assert.Contains(job.Map.Sources, source => source.Contains("HyruleField_Child_Static", StringComparison.Ordinal));
        Assert.Contains(job.Map.Sources, source => source.Contains("Field.tscb", StringComparison.Ordinal));
        Assert.Equal("godot-project-7", ProjectPlan.ImporterVersion);
        if (model.Model.Skeleton.Count > 0)
            Assert.All(model.Model.Skeleton, bone => Assert.False(string.IsNullOrWhiteSpace(bone.Name)));
    }

    [Fact]
    public void UnchangedSourcesAreCurrentAndAByteChangeIsNot()
    {
        string root = SyntheticDump.Write(Temp("hash"));
        string project = Temp("hash-project");
        var dump = DumpFolder.Open(root);
        var field = FieldLoader.Load(dump);
        var first = ProjectPlan.Build(dump, field, null, project);
        var manifest = ProjectPlan.ToManifest(first);
        foreach (var output in first.Models.SelectMany(model => model.Outputs).Concat(first.Map.Outputs).Concat(first.Textures.Select(texture => new PlannedOutput { ResPath = texture.ResPath })))
        {
            string disk = ProjectPaths.Disk(project, output.ResPath);
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllBytes(disk, new byte[] { 1 });
        }
        ManifestStore.Save(project, manifest);
        var second = ProjectPlan.Build(dump, field, ManifestStore.Load(project), project);
        Assert.All(second.Models, model => Assert.True(model.Current));
        Assert.All(second.Textures, texture => Assert.True(texture.Current));
        Assert.True(second.Map.Current);

        string modelFile = Path.Combine(dump.Romfs, "Model", "Obj_Tree.Obj_Tree.bfres");
        File.AppendAllText(modelFile, "x");
        var third = ProjectPlan.Build(dump, field, ManifestStore.Load(project), project);
        Assert.False(third.Models[0].Current);
        Assert.NotEqual(first.Models[0].Hash, third.Models[0].Hash);
        Assert.False(third.Map.Current);
    }

    [Fact]
    public void SafeNamesDropPathCharacters()
    {
        Assert.Equal("Land_kokiri_Plant_A", ProjectPaths.Safe("Land/kokiri Plant:A"));
        Assert.Equal("unnamed", ProjectPaths.Safe("***"));
    }

    [Fact]
    public void AnimationResourceHasTheStandaloneClipAsAManifestSource()
    {
        string root = SyntheticDump.Write(Temp("animations"));
        var dump = DumpFolder.Open(root);
        var field = FieldLoader.Load(dump);
        var model = field.Actors.First(actor => actor.Model is not null).Model!;
        const string source = "Model/TreeAnimation.anim.bfres";
        File.WriteAllBytes(Path.Combine(dump.Romfs, source), new byte[] { 1 });
        model.AnimationSources.Add(source);
        model.Clips.Add(new ImportedClip { Name = "Test" });
        var first = ProjectPlan.Build(dump, field, null, root);
        string path = ProjectPaths.Animations("Obj_Tree");
        var entry = ProjectPlan.ToManifest(first).Files[path];
        Assert.Equal("animations", entry.Kind);
        Assert.Contains(source, entry.Sources);

        File.WriteAllBytes(Path.Combine(dump.Romfs, source), new byte[] { 2 });
        var second = ProjectPlan.Build(dump, field, null, root);
        Assert.NotEqual(entry.Hash, ProjectPlan.ToManifest(second).Files[path].Hash);
    }

    [Fact]
    public void HeadlessCatalogWritesLooseAndPackedModelsWithoutPlacements()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1")
                Assert.Fail("GODOT must point at the Godot 4.7 .NET binary");
            return;
        }
        string dump = SyntheticDump.Write(Temp("catalog-dump"));
        string romfs = DumpFolder.Open(dump).Romfs;
        File.Delete(Path.Combine(romfs, FieldLoader.DefaultBanc[..^3]));
        string model = Path.Combine(romfs, "Model", "Obj_Tree.Obj_Tree.bfres");
        File.Copy(model, Path.Combine(romfs, "Model", "Unplaced.bfres"));
        string packs = Path.Combine(romfs, "Pack", "Actor");
        Directory.CreateDirectory(packs);
        File.WriteAllBytes(Path.Combine(packs, "PackedActor.pack"), SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Model/Embedded.bfres"] = File.ReadAllBytes(model),
        }));
        string project = Temp("catalog-project");
        Assert.Equal(0, Generator.Run(["models", dump, project, "--godot", godot]));
        Assert.True(ManifestStore.LoadRequest(project).ModelsOnly);
        Assert.False(File.Exists(ProjectPaths.Disk(project, MapPaths.ForBanc(FieldLoader.DefaultBanc).Scene)));
        var manifest = ManifestStore.Load(project)!;
        var scenes = manifest.Files.Where(pair => pair.Value.Kind == "model").ToArray();
        Assert.Equal(3, scenes.Length);
        Assert.Contains(scenes, pair => pair.Value.Sources.Contains("Model/Unplaced.bfres"));
        Assert.Contains(scenes, pair => pair.Value.Sources.Contains("Pack/Actor/PackedActor.pack#Model/Embedded.bfres"));
        Assert.Equal(0, Generator.Run(["check", project, "--godot", godot]));
        string scene = ProjectPaths.Disk(project, ProjectPaths.ModelScene("PackedActor"));
        string sceneText = File.ReadAllText(scene);
        Assert.Contains("[ext_resource type=\"ArrayMesh\"", sceneText);
        Assert.Contains("res://models/PackedActor/materials/Mt_Bark.tres", sceneText);
        Assert.Contains(Directory.GetFiles(Path.Combine(project, "models", "PackedActor", "materials"), "*.tres"),
            path => File.ReadAllText(path).Contains("res://textures/Bark_Alb.res", StringComparison.Ordinal));
        var written = File.GetLastWriteTimeUtc(scene);
        Assert.Equal(0, Generator.Run(["reimport", project, "--godot", godot]));
        Assert.Equal(written, File.GetLastWriteTimeUtc(scene));
        Assert.True(ManifestStore.LoadRequest(project).ModelsOnly);
    }

    [Fact]
    public void HeadlessGenerateWritesScenesAndSkipsTheSecondRun()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1")
                Assert.Fail("GODOT must point at the Godot 4.7 .NET binary");
            return;
        }
        string dump = SyntheticDump.Write(Temp("gen-dump"));
        string project = Temp("gen-project");
        Assert.Equal(0, Generator.Run(new[] { "new", dump, project, "--godot", godot }));
        // Loading the deliberately broken Texture2DArray can hang Godot 4.7.2 headless on Windows.
        if (!OperatingSystem.IsWindows())
        {
            string saved = Godot(godot, project, "--probe-save");
            Assert.Contains("probe saved", saved);
            string loaded = Godot(godot, project, "--probe-load");
            Assert.Contains("image null", loaded.Split('\n').First(line => line.Contains("probe array")));
            Assert.Contains("image ok", loaded.Split('\n').First(line => line.Contains("probe png")));
            Assert.Contains("probe bind ok", loaded);
        }
        string scene = Path.Combine(project, "models", "Obj_Tree", "Obj_Tree.tscn");
        string map = ProjectPaths.Disk(project, MapPaths.ForBanc(FieldLoader.DefaultBanc).Scene);
        string actors = ProjectPaths.Disk(project, MapPaths.ForBanc(FieldLoader.DefaultBanc).Actors);
        string manifest = Path.Combine(project, ".ocarina", "manifest.json");
        Assert.True(File.Exists(scene));
        Assert.True(File.Exists(map));
        Assert.True(File.Exists(actors));
        Assert.Contains(MapPaths.ForBanc(FieldLoader.DefaultBanc).Actors, File.ReadAllText(map));
        Assert.True(File.Exists(manifest));
        string locale = ProjectPaths.Disk(project, "res://locale/en_US.po");
        Assert.Contains("msgid \"ActorMsg/Tree:Name\"", File.ReadAllText(locale));
        Assert.Contains("res://locale/en_US.po", File.ReadAllText(Path.Combine(project, "project.godot")));
        Assert.Equal("locale", ManifestStore.Load(project)!.Files["res://locale/en_US.po"].Kind);
        Assert.True(File.Exists(ProjectPaths.Disk(project, "res://events/Sample_Talk.cs")));
        Assert.Equal("event-script", ManifestStore.Load(project)!.Files["res://events/Sample_Demo.cs"].Kind);
        string modelText = File.ReadAllText(scene);
        Assert.Contains("Skeleton3D", modelText);
        Assert.Contains("AnimationPlayer", modelText);
        Assert.Contains("res://models/Obj_Tree/Obj_Tree.tscn", File.ReadAllText(manifest));
        Assert.True(Directory.EnumerateFiles(project, "*.res", SearchOption.AllDirectories).Any());
        Assert.Equal(0, Generator.Run(new[] { "check", project, "--godot", godot }));
        string mesh = Path.Combine(project, "models", "Obj_Tree", "meshes", "Trunk_lod0.res");
        DateTime written = File.GetLastWriteTimeUtc(mesh);
        DateTime actorsWritten = File.GetLastWriteTimeUtc(actors);
        Assert.Equal(0, Generator.Run(new[] { "reimport", project, "--godot", godot }));
        Assert.Equal(written, File.GetLastWriteTimeUtc(mesh));
        Assert.Equal(actorsWritten, File.GetLastWriteTimeUtc(actors));
        Assert.Contains("Skeleton3D", File.ReadAllText(scene));
        Assert.Contains("instance=", File.ReadAllText(map));
    }

    static string Temp(string name) => Path.Combine(Path.GetTempPath(), "of-project-" + name + "-" + Guid.NewGuid().ToString("N"));

    static string Godot(string godot, string project, string argument)
    {
        var start = new System.Diagnostics.ProcessStartInfo(godot)
        {
            WorkingDirectory = project,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string item in new[] { "--headless", "--path", project, "--", argument })
            start.ArgumentList.Add(item);
        using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException(godot);
        string output = process.StandardOutput.ReadToEnd() + "\n" + process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output);
        return output;
    }
}
