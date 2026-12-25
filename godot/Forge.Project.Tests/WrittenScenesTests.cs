using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class WrittenScenesTests : IDisposable
{
    static readonly MapPaths Child = new("Home", "child"), Adult = new("Home", "adult"), Field = new("Field", "child");

    readonly TempFolder _project = new("forge-written");

    public void Dispose() => _project.Dispose();

    string Project => _project.Path;

    /// <summary>Writes a scene as Forge does: announced, saved, then the manifest.</summary>
    void Forge(string resPath, string text)
    {
        RunJournal.Writing(ProjectPaths.Disk(Project, resPath));
        Put(resPath, text);
    }

    /// <summary>Writes a scene as the editor does.</summary>
    void Put(string resPath, string text)
    {
        string disk = ProjectPaths.Disk(Project, resPath);
        Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
        File.WriteAllText(disk, text);
    }

    void SaveManifest()
    {
        var manifest = new ManifestDocument();
        foreach (var map in new[] { Child, Field })
            manifest.Files[map.Scene] = new ManifestEntry { Kind = "map" };
        ManifestStore.Save(Project, manifest);
    }

    void Write(params MapPaths[] maps)
    {
        foreach (var map in maps)
        {
            Forge(map.Scene, "map");
            Forge(map.Actors, "actors");
        }
        SaveManifest();
    }

    [GodotFact]
    public async Task ABuildNamesTheMapTheAuthorChangedBeforeItWritesItAgain()
    {
        string child = FieldLoader.DefaultBanc[..^3];
        string adult = child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);
        string dump = SyntheticDump.Write(Path.Combine(Project, "dump"));
        string target = Path.Combine(dump, "romfs", adult);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Path.Combine(dump, "romfs", child), target);
        string project = Path.Combine(Project, "project");
        var paths = MapPaths.ForBanc(child);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        string Log() => string.Join(Environment.NewLine, log);

        Assert.True(GodotRun.Build(dump, project, [child], log.Enqueue) == 0, Log());
        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(project, paths));

        // An actor moved and the scene saved, as in the editor.
        File.WriteAllText(Path.Combine(project, "move.gd"), $$"""
            extends SceneTree

            func _init():
            	var path = "{{paths.Actors}}"
            	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
            	var moved = root.find_children("*", "Node3D", true, false).filter(func(node): return node.has_meta("ocarina_hash"))
            	moved[0].position += Vector3(0, 7, 0)
            	var scene = PackedScene.new()
            	scene.pack(root)
            	ResourceSaver.save(scene, path)
            	quit()
            """);
        await GodotRun.Passes(project, "--script", "res://move.gd");
        byte[] moved = File.ReadAllBytes(ProjectPaths.Disk(project, paths.Actors));
        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(project, paths));

        log.Clear();
        Assert.True(GodotRun.Build(dump, project, [child, adult], log.Enqueue) == 0, Log());

        var lines = log.ToList();
        int said = lines.FindIndex(line => line.StartsWith(
            $"You have changed 1 of these maps since Forge wrote it: {paths.Name} (child). ", StringComparison.Ordinal));
        int written = lines.FindIndex(line => line.Contains($"generate map written {paths.Scene}", StringComparison.Ordinal));
        Assert.True(said >= 0 && said < written, Log());
        Assert.Contains(Directory.GetFiles(Path.Combine(project, Backups.Folder), "Actors.scn", SearchOption.AllDirectories),
            file => File.ReadAllBytes(file).SequenceEqual(moved));
        // What the build wrote is Forge's again, the other age and the actors they share with it.
        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(project, paths));
        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(project, MapPaths.ForBanc(adult)));
    }

    [Fact]
    public void WhatForgeWroteIsUnchangedUntilSomethingElseWritesIt()
    {
        Write(Child, Field);

        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Child));
        Assert.Equal("", WrittenScenes.Warning(Project, [Child, Field]));

        Put(Child.Actors, "moved");

        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Child));
        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Field));
        // A build that leaves the map alone does not make the change Forge's.
        SaveManifest();
        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Child));
    }

    [Fact]
    public void AProjectWithoutARecordMayHaveChanges()
    {
        Put(Child.Actors, "actors");
        SaveManifest();

        Assert.Equal(MapSceneState.Unknown, WrittenScenes.State(Project, Child));
        Assert.False(File.Exists(ProjectPaths.Disk(Project, WrittenScenes.Record)));
        Assert.Equal("1 of these maps may have your changes: Home (child). Forge has no record of how it wrote it. "
            + "Moved, added and changed actors are not carried over, only placed prefabs. Copies go to .ocarina/backups/.",
            WrittenScenes.Warning(Project, [Child]));
    }

    [Fact]
    public void NamesTheChangedMapsFirst()
    {
        Write(Child, Field);
        Put(Adult.Actors, "from before there was a record");
        Put(Child.Actors, "moved");
        Put(Field.Scene, "moved too");

        string warning = WrittenScenes.Warning(Project, [Adult, Child, Field]);

        Assert.StartsWith("You have changed 2 of these maps since Forge wrote them: Home (child), Field (child). "
            + "1 more may have your changes: Home (adult).", warning);
        Assert.Contains("If this build writes a map again, moved", WrittenScenes.Warning(Project, [Child], certain: false));
    }

    [Fact]
    public void AnActorSceneTheAgesShareCountsForBoth()
    {
        Write(Child);
        Forge(Child.SharedActors("Home"), "shared");
        Forge(Adult.Actors, "actors");
        SaveManifest();
        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Adult));

        Put(Child.SharedActors("Home"), "moved");

        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Child));
        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Adult));
    }

    [Fact]
    public void APrefabPutBackIsNotTheAuthorsChange()
    {
        // The build writes the scene, then writes it again with the prefab in it.
        Forge(Child.Actors, "actors");
        Forge(Child.Actors, "actors and prefab");
        SaveManifest();

        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Child));
    }

    [Fact]
    public void WhatTheEditorHasNotSavedCounts()
    {
        Write(Child);

        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Child, [Child.Actors]));
    }

    [Fact]
    public void AWriteThatNeverReachedTheManifestIsNotRecordedLater()
    {
        Write(Child);
        Forge(Child.Actors, "half");
        Put(Child.Actors, "the author's, later");

        // The next thing Forge does starts by reading the manifest.
        ManifestStore.Load(Project);
        SaveManifest();

        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Child));
    }

    /// <summary>The editor stays usable while the dock adds maps, and selecting an actor there reads the manifest.</summary>
    [Fact]
    public void AReadDuringABuildDoesNotMakeForgesWriteTheAuthors()
    {
        Write(Child);
        var journal = RunJournal.Start(Project, inEditor: true);
        Forge(Child.Actors, "written again");
        ManifestStore.Load(Project);
        SaveManifest();
        journal.Commit();

        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Child));
    }

    [Fact]
    public void AnUndoneBuildLeavesTheRecordAsItWas()
    {
        Write(Child, Field);
        Put(Field.Actors, "moved");
        var journal = RunJournal.Start(Project);
        Forge(Child.Actors, "written again");
        Forge(Field.Actors, "written again");
        SaveManifest();
        Forge(Child.Scene, "half");

        Assert.Empty(journal.Rollback());

        Assert.Equal(MapSceneState.Unchanged, WrittenScenes.State(Project, Child));
        Assert.Equal(MapSceneState.Changed, WrittenScenes.State(Project, Field));
    }

    /// <summary>A reimport writes an older Forge's maps for certain, and the others only if their game files differ.</summary>
    [Fact]
    public void AReimportIsWarnedOfInBothWays()
    {
        Write(Child, Field);
        Assert.Empty(WrittenScenes.Warnings(Project, [Child]));

        Put(Child.Actors, "moved");
        var warnings = WrittenScenes.Warnings(Project, [Child], [Field.Scene]);

        Assert.Equal(2, warnings.Count);
        Assert.Contains($"{Child.Name} ({Child.Age}). Moved", warnings[0]);
        Assert.Contains($"{Field.Name} ({Field.Age}). If this build writes a map again", warnings[1]);
    }

    [Theory]
    [InlineData(true, MapSceneState.Unchanged)]
    [InlineData(false, MapSceneState.Changed)]
    public void ASkyAddedToASceneLeavesWhoseItIs(bool asWritten, MapSceneState expected)
    {
        string scene = """
            [sub_resource type="Environment" id="1"]
            background_mode = 1
            background_color = Color(0.078, 0.106, 0.086, 1)
            ambient_light_source = 2
            ambient_light_color = Color(0.557, 0.627, 0.565, 1)
            ambient_light_energy = 0.55
            tonemap_mode = 3
            tonemap_exposure = 1.05

            """;
        Forge(Child.Scene, scene);
        SaveManifest();
        if (!asWritten) Put(Child.Scene, scene + "[node name=\"Mine\" type=\"Node3D\"]\n");
        var manifest = ManifestStore.Load(Project)!;

        Assert.Equal(1, MapSky.Add(Project, manifest));
        ManifestStore.Save(Project, manifest);

        Assert.Equal(expected, WrittenScenes.State(Project, Child));
    }
}
