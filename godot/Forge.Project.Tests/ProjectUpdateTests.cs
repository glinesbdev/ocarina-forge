using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class ProjectUpdateTests : IDisposable
{
    static readonly string Child = FieldLoader.DefaultBanc[..^3];
    static readonly string Adult = Child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);
    const string Kokiri = "Banc/KokiriForest/KokiriForest_Adult_Dynamic.bcett.byml";

    static string Dump(string root)
    {
        string dumpPath = SyntheticDump.Write(root);
        foreach (string path in new[] { Adult, Kokiri })
        {
            string target = Path.Combine(dumpPath, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(dumpPath, "romfs", Child), target);
        }
        return dumpPath;
    }

    readonly TempFolder _root = new("forge-update");

    public void Dispose() => _root.Dispose();

    /// <summary>A project as a build leaves it: its request, and a manifest listing each map's scene.</summary>
    static void Built(string project, DumpFolder dump, params string[] banks)
    {
        ManifestStore.SaveRequest(project, new ProjectRequest
        {
            Dump = dump.Root,
            Banc = banks[0],
            SelectedBancs = banks.ToList(),
        });
        var manifest = new ManifestDocument { Dump = dump.Root };
        foreach (string bank in banks)
            manifest.Files[MapPaths.ForBanc(bank).Scene] = new ManifestEntry { Kind = "map" };
        ManifestStore.Save(project, manifest);
    }

    [Fact]
    public void TellsANewBuildFromAddingMapsToAProject()
    {
        string root = _root.Path;
        var dump = DumpFolder.Open(Dump(Path.Combine(root, "dump")));
        string project = Path.Combine(root, "project");

        Assert.Equal(BuildKind.Create, ProjectUpdate.Plan(dump, project, [Child]).Kind);
        Directory.CreateDirectory(project);
        Assert.Null(ProjectUpdate.Detect(project));
        Assert.Equal(BuildKind.Create, ProjectUpdate.Plan(dump, project, [Child]).Kind);

        Built(project, dump, Child);
        Assert.Equal(new[] { Child }, ProjectUpdate.Detect(project)!.Banks);
        var same = ProjectUpdate.Plan(dump, project, [Child]);
        Assert.Equal(BuildKind.Rebuild, same.Kind);
        Assert.Empty(same.Replaced);

        var other = ProjectUpdate.Plan(dump, project, [Child, Kokiri]);
        Assert.Equal(BuildKind.AddMaps, other.Kind);
        Assert.Equal(new[] { Kokiri }, other.Added);
        Assert.Empty(other.Replaced);

        var pair = ProjectUpdate.Plan(dump, project, [Child, Adult]);
        Assert.Equal(new[] { Adult }, pair.Added);
        Assert.Equal(new[] { Child }, pair.Replaced);
        Assert.False(pair.Outdated);

        var older = ManifestStore.Load(project)!;
        older.Importer = "godot-project-1";
        ManifestStore.Save(project, older);
        var outdated = ProjectUpdate.Plan(dump, project, [Child, Kokiri]);
        Assert.True(outdated.Outdated);
        Assert.Equal(new[] { Child }, outdated.Replaced);
    }

    /// <summary>A newer writer of maps writes a map again as a newer importer does, so the plan says so too.</summary>
    [Fact]
    public void AMapOfAnOlderWriterIsReplaced()
    {
        string root = _root.Path;
        var dump = DumpFolder.Open(Dump(Path.Combine(root, "dump")));
        string project = Path.Combine(root, "project");
        Built(project, dump, Child, Kokiri);
        var manifest = ManifestStore.Load(project)!;
        manifest.Files[MapPaths.ForBanc(Child).Scene].Version = ProjectPlan.MapVersions[1];
        manifest.Files[MapPaths.ForBanc(Kokiri).Scene].Version = "area-placements-1";
        ManifestStore.Save(project, manifest);

        var plan = ProjectUpdate.Plan(dump, project, [Child, Kokiri]);

        Assert.Equal(BuildKind.Rebuild, plan.Kind);
        Assert.True(plan.Outdated);
        Assert.Equal(new[] { Kokiri }, plan.Replaced);
        Assert.Equal(new[] { MapPaths.ForBanc(Kokiri) }, WrittenScenes.Outdated(project));
    }

    [Fact]
    public void RefusesBuildsAFolderCannotTake()
    {
        string root = _root.Path;
        var dump = DumpFolder.Open(Dump(Path.Combine(root, "dump")));
        string project = Path.Combine(root, "project");
        Built(project, dump, Child, Kokiri);

        var removed = ProjectUpdate.Plan(dump, project, [Child]);
        Assert.Equal(BuildKind.Blocked, removed.Kind);
        Assert.Contains("Kokiri Forest (adult)", removed.Problem);

        var otherDump = DumpFolder.Open(Dump(Path.Combine(root, "other-dump")));
        var moved = ProjectUpdate.Plan(otherDump, project, [Child, Kokiri]);
        Assert.Equal(BuildKind.Blocked, moved.Kind);
        Assert.Contains(dump.Root, moved.Problem);

        string folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "mine");
        Assert.Equal(BuildKind.Blocked, ProjectUpdate.Plan(dump, folder, [Child]).Kind);

        File.WriteAllText(ProjectPaths.Disk(project, ProjectPaths.Request), "not json");
        Assert.Equal(BuildKind.Blocked, ProjectUpdate.Plan(dump, project, [Child, Kokiri]).Kind);

        var catalog = new ProjectRequest { Dump = dump.Root, ModelsOnly = true };
        ManifestStore.SaveRequest(project, catalog);
        Assert.Equal(BuildKind.Blocked, ProjectUpdate.Plan(dump, project, [Child]).Kind);
    }

    [GodotFact]
    public void ImportsOnlyWhatChangedOrIsGone()
    {
        string root = _root.Path;
        string dumpPath = Dump(Path.Combine(root, "dump"));
        string project = Path.Combine(root, "project");
        string template = ProjectScaffold.FindTemplate(null);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Build(params string[] banks)
        {
            log.Clear();
            Assert.True(GodotRun.Build(dumpPath, project, banks, log.Enqueue) == 0,
                string.Join(Environment.NewLine, log));
        }
        string Unchanged(string bank) => "generate map unchanged " + MapPaths.ForBanc(bank).Scene;
        string tree = ProjectPaths.ModelScene("Obj_Tree");

        Build(Kokiri);
        // Only the first build imports the tree: the map added next uses the project's copy of it.
        Assert.Contains("generate model Obj_Tree written", log);
        Build(Child, Kokiri);
        Assert.Contains(Unchanged(Kokiri), log);
        Assert.DoesNotContain("Importing " + MapPaths.ForBanc(Kokiri).Scene, log);
        Assert.Contains("generate model Obj_Tree skipped", log);
        var added = ManifestStore.Load(project)!.Files;
        Assert.Contains(tree, added.Keys);
        Assert.Contains(ProjectPaths.Texture("Bark_Alb"), added.Keys);

        // A manifest from before writer versions were recorded still tells that its maps are unchanged.
        var older = ManifestStore.Load(project)!;
        foreach (var entry in older.Files.Values) entry.Version = null;
        ManifestStore.Save(project, older);
        Build(Child, Kokiri);
        Assert.Contains(Unchanged(Kokiri), log);
        Assert.Contains(Unchanged(Child), log);
        Assert.Equal(older.Files.Keys.Order(), ManifestStore.Load(project)!.Files.Keys.Order());

        // A map written by an older map writer is written again, though its game files are the same.
        var outdated = ManifestStore.Load(project)!;
        outdated.Files[MapPaths.ForBanc(Kokiri).Scene].Version = "area-placements-1";
        ManifestStore.Save(project, outdated);
        Build(Child, Kokiri);
        Assert.DoesNotContain(Unchanged(Kokiri), log);
        Assert.Contains(Unchanged(Child), log);
        Assert.Equal(ProjectPlan.MapVersions[0], ManifestStore.Load(project)!.Files[MapPaths.ForBanc(Kokiri).Scene].Version);

        // A deleted output is written again by importing one map that uses it; the other then has all it needs.
        File.Delete(ProjectPaths.Disk(project, tree));
        Build(Child, Kokiri);
        Assert.Contains("generate model Obj_Tree written", log);
        Assert.True(File.Exists(ProjectPaths.Disk(project, tree)));
        Assert.Contains("generate map skipped " + MapPaths.ForBanc(Child).Scene, log);
        Assert.Contains(Unchanged(Kokiri), log);

        // A changed file in the dump imports the maps made from it.
        File.WriteAllBytes(Path.Combine(dumpPath, "romfs", "Tex", "Bark_Alb.bntx"),
            BntxReader.WriteLinear("Bark_Alb", 8, 8, 0x2006, new byte[64]));
        Build(Child, Kokiri);
        Assert.DoesNotContain(Unchanged(Kokiri), log);
        Assert.Contains("generate texture Bark_Alb written", log);
        Assert.Contains("generate map written " + MapPaths.ForBanc(Kokiri).Scene, log);

        // Reimport compares everything, and finds that maps made with kept models are the same as imported ones.
        Build(Child, Kokiri);
        Assert.Contains(Unchanged(Child), log);
        string[] before = Listed(project);
        string backups = Path.Combine(project, Backups.Folder);
        int kept = Directory.GetFiles(backups, "*", SearchOption.AllDirectories).Length;
        Assert.Equal(0, GodotRun.Forge("reimport", project, "--template", template));
        Assert.Equal(before, Listed(project));
        Assert.Equal(kept, Directory.GetFiles(backups, "*", SearchOption.AllDirectories).Length);

        static string[] Listed(string project) => ManifestStore.Load(project)!.Files
            .Select(pair => $"{pair.Key} {pair.Value.Kind} {pair.Value.Hash} {string.Join(",", pair.Value.Sources)}")
            .Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void CopiesScenesOnceBeforeTheyAreWrittenAgain()
    {
        string project = _root.Path;
        const string scene = "res://maps/child/HyruleField.tscn";
        const string texture = "res://textures/Bark_Alb.res";
        foreach (string path in new[] { scene, texture })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProjectPaths.Disk(project, path))!);
            File.WriteAllText(ProjectPaths.Disk(project, path), "edited");
        }
        PlannedOutput[] outputs =
        [
            new() { ResPath = scene, Kind = "map" },
            new() { ResPath = texture, Kind = "texture" },
            new() { ResPath = "res://maps/child/HyruleField/Actors.scn", Kind = "map-actors" },
        ];

        Assert.Equal(1, Backups.Save(project, "run", outputs));
        File.WriteAllText(ProjectPaths.Disk(project, scene), "written again");
        Assert.Equal(0, Backups.Save(project, "run", outputs));

        string copy = Path.Combine(project, Backups.Folder, "run", "maps", "child", "HyruleField.tscn");
        Assert.Equal("edited", File.ReadAllText(copy));
        Assert.False(Directory.Exists(Path.Combine(project, Backups.Folder, "run", "textures")));
    }

    [GodotFact]
    public void AddsMapsToABuiltProjectWithoutLosingEdits()
    {
        string root = _root.Path;
        string dumpPath = Dump(Path.Combine(root, "dump"));
        string project = Path.Combine(root, "project");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Build(params string[] banks)
        {
            log.Clear();
            Assert.True(GodotRun.Build(dumpPath, project, banks, log.Enqueue) == 0,
                string.Join(Environment.NewLine, log));
        }
        const string marker = "; FORGE-TEST-EDIT";
        string Scene(string bank) => ProjectPaths.Disk(project, MapPaths.ForBanc(bank).Scene);
        string[] Kept() => Directory.Exists(Path.Combine(project, Backups.Folder))
            ? Directory.GetFiles(Path.Combine(project, Backups.Folder), "*", SearchOption.AllDirectories) : [];

        Build(Kokiri);
        File.AppendAllText(Scene(Kokiri), $"\n{marker}\n");
        string texture = ProjectPaths.Texture("Bark_Alb");
        var textures = ManifestStore.Load(project)!.Files.Keys.Where(key => key.StartsWith("res://textures/")).ToArray();
        Assert.Contains(texture, textures);

        // A different map leaves the one already there alone.
        Build(Child, Kokiri);
        Assert.Contains("Adding " + Child, log);
        Assert.Contains("generate map unchanged " + MapPaths.ForBanc(Kokiri).Scene, log);
        Assert.Contains(marker, File.ReadAllText(Scene(Kokiri)));
        Assert.Empty(Kept());
        Assert.Equal(new[] { Child, Kokiri }, ManifestStore.LoadRequest(project).SelectedBancs);
        var manifest = ManifestStore.Load(project)!;
        Assert.Contains(MapPaths.ForBanc(Child).Scene, manifest.Files.Keys);
        Assert.Contains(MapPaths.ForBanc(Kokiri).Scene, manifest.Files.Keys);
        Assert.Equal(textures, manifest.Files.Keys.Where(key => key.StartsWith("res://textures/")));

        // The other age of a map writes that map again, and keeps a copy of what was there.
        File.AppendAllText(Scene(Child), $"\n{marker}\n");
        Build(Child, Adult, Kokiri);
        Assert.True(File.Exists(Scene(Adult)));
        Assert.DoesNotContain(marker, File.ReadAllText(Scene(Child)));
        Assert.Contains(marker, File.ReadAllText(Scene(Kokiri)));
        string copy = Assert.Single(Kept(), path => path.EndsWith("HyruleField.tscn", StringComparison.Ordinal));
        Assert.Contains(marker, File.ReadAllText(copy));
        Assert.Contains(Kept(), path => path.EndsWith("Actors.scn", StringComparison.Ordinal));
        Assert.DoesNotContain(Kept(), path => path.Contains("KokiriForest", StringComparison.Ordinal));

        // Building the same maps again changes nothing.
        int copies = Kept().Length;
        Build(Child, Adult, Kokiri);
        Assert.Contains("generate map unchanged " + MapPaths.ForBanc(Child).Scene, log);
        Assert.Equal(copies, Kept().Length);
    }

    /// <summary>The bar of Add maps goes one way, and counts a map that is written again for its new other age.</summary>
    [GodotFact]
    public async Task AnImportTellsHowFarItIs()
    {
        string root = _root.Path;
        string dumpPath = Dump(Path.Combine(root, "dump"));
        string project = Path.Combine(root, "project");
        Assert.Equal(0, GodotRun.Build(dumpPath, project, [Child, Kokiri], _ => { }));
        Assert.Equal(new[] { Child }, MapAdding.Apply(project, DumpFolder.Open(dumpPath), [Adult], replaceExisting: true).Replaced);

        string output = await GodotRun.Passes(project, [.. ImportRun.Arguments(project).SkipWhile(argument => argument != "--")]);

        var steps = output.Split('\n').Select(ImportStep.Read).OfType<ImportStep>().ToList();
        Assert.All(steps.Where(step => step.Message.StartsWith("Hyrule Field", StringComparison.Ordinal)), step => Assert.Equal(2, step.Total));
        Assert.Equal(steps.Select(step => step.Progress).Order(), steps.Select(step => step.Progress));
        Assert.All(steps.Where(step => step.Message.Contains("writing", StringComparison.Ordinal)), step => Assert.True(step.Progress < 1));
        Assert.Contains(steps, step => step is { Done: 1, Message: "Hyrule Field (adult): writing its scenes." });
    }
}
