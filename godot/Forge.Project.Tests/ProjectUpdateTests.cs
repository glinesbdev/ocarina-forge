using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class ProjectUpdateTests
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

    static string Temp() => Path.Combine(Path.GetTempPath(), "forge-update-" + Guid.NewGuid().ToString("N"));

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
        string root = Temp();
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

    [Fact]
    public void RefusesBuildsAFolderCannotTake()
    {
        string root = Temp();
        var dump = DumpFolder.Open(Dump(Path.Combine(root, "dump")));
        string project = Path.Combine(root, "project");
        Built(project, dump, Child, Kokiri);

        var removed = ProjectUpdate.Plan(dump, project, [Child]);
        Assert.Equal(BuildKind.Blocked, removed.Kind);
        Assert.Contains("KokiriForest (adult)", removed.Problem);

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

    [Fact]
    public void CopiesScenesOnceBeforeTheyAreWrittenAgain()
    {
        string project = Temp();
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

    [Fact]
    public void AddsMapsToABuiltProjectWithoutLosingEdits()
    {
        string root = Temp();
        string dumpPath = Dump(Path.Combine(root, "dump"));
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string project = Path.Combine(root, "project");
        string template = ProjectScaffold.FindTemplate(null);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Build(params string[] banks)
        {
            log.Clear();
            Assert.True(Generator.BuildSelected(dumpPath, project, banks, godot, template, log.Enqueue) == 0,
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
        Assert.Contains("generate map skipped " + MapPaths.ForBanc(Kokiri).Scene, log);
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
        Assert.Contains("generate map skipped " + MapPaths.ForBanc(Child).Scene, log);
        Assert.Equal(copies, Kept().Length);
    }
}
