using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class MapAddingTests : IDisposable
{
    static readonly string Child = FieldLoader.DefaultBanc[..^3];
    static readonly string Adult = Child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);
    const string Kokiri = "Banc/KokiriForest/KokiriForest_Adult_Dynamic.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-addmaps-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    DumpFolder Dump()
    {
        string dumpPath = SyntheticDump.Write(Path.Combine(_root, "dump"));
        foreach (string path in new[] { Adult, Kokiri })
        {
            string target = Path.Combine(dumpPath, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(dumpPath, "romfs", Child), target);
        }
        return DumpFolder.Open(dumpPath);
    }

    string Project(DumpFolder dump, params string[] banks)
    {
        string project = Path.Combine(_root, "project");
        ManifestStore.SaveRequest(project, new ProjectRequest
        {
            Dump = dump.Root, Banc = banks[0], SelectedBancs = banks.ToList(),
        });
        var manifest = new ManifestDocument { Dump = dump.Root };
        foreach (string bank in banks)
            manifest.Files[MapPaths.ForBanc(bank).Scene] = new ManifestEntry { Kind = "map" };
        ManifestStore.Save(project, manifest);
        return project;
    }

    [Fact]
    public void OffersTheMapsTheProjectLacks()
    {
        var dump = Dump();
        string project = Project(dump, Child);

        var offer = MapAdding.Read(project, out var found);

        Assert.Equal(dump.Root, found.Root);
        Assert.Equal(new[] { Child }, offer.Held);
        Assert.DoesNotContain(offer.Available, choice => choice.Banc == Child);
        Assert.Contains(offer.Available, choice => choice.Banc == Kokiri);
        Assert.Contains(offer.Available, choice => choice.Banc == Adult);
    }

    [Fact]
    public void ApplyingMapsPutsThemInTheRequestAndKeepsWhatWasThere()
    {
        var dump = Dump();
        string project = Project(dump, Child);

        var plan = MapAdding.Apply(project, dump, [Kokiri], replaceExisting: false);

        Assert.Equal(BuildKind.AddMaps, plan.Kind);
        Assert.Equal(new[] { Kokiri }, plan.Added);
        Assert.Equal(new[] { Child, Kokiri }.Order(StringComparer.Ordinal),
            ManifestStore.LoadRequest(project).SelectedBancs.Order(StringComparer.Ordinal));
        // Held now, so no longer offered.
        Assert.DoesNotContain(MapAdding.Read(project, out _).Available, choice => choice.Banc == Kokiri);
    }

    [Fact]
    public void TheOtherAgeOfAHeldMapNeedsTheReplaceChoice()
    {
        var dump = Dump();
        string project = Project(dump, Child);

        var plan = MapAdding.Plan(project, dump, [Adult]);
        Assert.Equal(new[] { Child }, plan.Replaced);

        var refused = Assert.Throws<InvalidOperationException>(() =>
            MapAdding.Apply(project, dump, [Adult], replaceExisting: false));
        Assert.Contains("Replace existing scenes", refused.Message);
        Assert.Equal(new[] { Child }, ManifestStore.LoadRequest(project).SelectedBancs);

        MapAdding.Apply(project, dump, [Adult], replaceExisting: true);
        Assert.Contains(Adult, ManifestStore.LoadRequest(project).SelectedBancs);
    }

    [Fact]
    public void RefusesWhatTheBuilderRefuses()
    {
        var dump = Dump();
        string project = Project(dump, Child);

        Assert.Throws<InvalidOperationException>(() => MapAdding.Apply(project, dump, [], replaceExisting: false));
        // Already held.
        Assert.Throws<InvalidOperationException>(() => MapAdding.Apply(project, dump, [Child], replaceExisting: false));
        // Not a project at all, and a project whose dump has gone.
        Assert.Throws<InvalidOperationException>(() => MapAdding.Read(Path.Combine(_root, "nothing"), out _));
        Directory.Delete(dump.Root, true);
        Assert.Contains("not there", Assert.Throws<InvalidOperationException>(() => MapAdding.Read(project, out _)).Message);
    }

    [Fact]
    public void ARollbackInTheEditorLeavesGodotsCacheAlone()
    {
        var dump = Dump();
        string project = Project(dump, Child);
        string cache = Path.Combine(project, ".godot", "editor", "layout.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        File.WriteAllText(cache, "before");
        string request = Path.Combine(project, ".ocarina", "project.json");
        string before = File.ReadAllText(request);

        var journal = RunJournal.Start(project, inEditor: true);
        using var step = RunJournal.Step(project);
        MapAdding.Apply(project, dump, [Kokiri], replaceExisting: false);
        // What the editor wrote on its own while the maps were being added.
        string imported = Path.Combine(project, ".godot", "editor", "added-by-editor.cfg");
        File.WriteAllText(imported, "kept");
        string scene = Path.Combine(project, "maps", "new.tscn");
        Directory.CreateDirectory(Path.GetDirectoryName(scene)!);
        RunJournal.Writing(scene);
        File.WriteAllText(scene, "a map");

        Assert.Empty(journal.Rollback());

        Assert.Equal(before, File.ReadAllText(request));
        Assert.False(File.Exists(scene));
        Assert.True(File.Exists(imported));
        Assert.Equal("before", File.ReadAllText(cache));
    }

    /// <summary>
    /// The editor stays usable between two maps, and a script saves itself as it is typed. Cancelling takes back what
    /// the build did, not that.
    /// </summary>
    [Fact]
    public void ARollbackInTheEditorKeepsWhatTheAuthorSavedMeanwhile()
    {
        var dump = Dump();
        string project = Project(dump, Child);
        ProjectFlags.Put(project, new ProjectFlag("Mine_Before"));

        string half = Path.Combine(project, "maps", "half.tscn");
        var journal = RunJournal.Start(project, inEditor: true);
        using (RunJournal.Step(project)) MapAdding.Apply(project, dump, [Kokiri], replaceExisting: false);
        ProjectFlags.Put(project, new ProjectFlag("Mine_Meanwhile"));
        // A box of the export's, which is kept in the same file as the list of maps.
        var request = ManifestStore.LoadRequest(project);
        request.RemoveActors = true;
        ManifestStore.SaveRequest(project, request);
        using (RunJournal.Step(project))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(half)!);
            RunJournal.Writing(half);
            File.WriteAllText(half, "a map");
        }

        Assert.Empty(MapAdding.Undo(project, journal));

        Assert.Equal(["Mine_Before", "Mine_Meanwhile"], ProjectFlags.Read(project).Flags.Select(flag => flag.Name));
        Assert.Equal(new[] { Child }, ManifestStore.LoadRequest(project).SelectedBancs);
        Assert.True(ManifestStore.LoadRequest(project).RemoveActors);
        Assert.False(File.Exists(half));
    }

    [Fact]
    public void TheNextEditorUndoesWhatACrashCutShort()
    {
        var dump = Dump();
        string project = Project(dump, Child);
        Assert.Null(RunJournal.Unfinished(project));
        RunJournal.Start(project, inEditor: true);
        using (RunJournal.Step(project)) MapAdding.Apply(project, dump, [Kokiri], replaceExisting: false);
        string mark = Path.Combine(project, ".ocarina", "run", "editor");
        string own = File.ReadAllText(mark);

        // The editor that began it is this program, which is still there.
        Assert.Null(RunJournal.Unfinished(project));
        // An earlier Forge did not say which editor it was.
        File.WriteAllText(mark, "");
        Assert.Null(RunJournal.Unfinished(project));
        // Another program got the ID since.
        File.WriteAllText(mark, own + "0");

        Assert.Empty(MapAdding.Undo(project, RunJournal.Unfinished(project)!));

        Assert.Equal(new[] { Child }, ManifestStore.LoadRequest(project).SelectedBancs);
        Assert.Null(RunJournal.Unfinished(project));
        // A build by the builder is not the editor's to undo.
        RunJournal.Start(project);
        Assert.Null(RunJournal.Unfinished(project));
    }
}
