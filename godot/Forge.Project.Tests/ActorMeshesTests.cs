using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class ActorMeshesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-meshes-" + Guid.NewGuid().ToString("N"));
    readonly string _project;
    readonly DumpFolder _dump;

    public ActorMeshesTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(_root, "dump")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    string Obj()
    {
        string file = Path.Combine(_root, "box.obj");
        File.WriteAllText(file, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        return file;
    }

    [Fact]
    public void AMeshIsOneOfTheThreeLooks()
    {
        var (saved, geometry) = ActorMeshes.Set(_project, "Npc_Zz", Obj());
        Assert.Equal(1, geometry.Triangles);
        Assert.Equal(Path.Combine(ActorLooks.Images(_project, "Npc_Zz"), ActorMeshes.FileName), saved);
        ActorMeshes.SetAnchor(_project, "Npc_Zz", "Body__Mt_Body", "Waist");
        Assert.Equal(new ActorMesh(ActorMeshes.FileName, "Body__Mt_Body", "Waist"), ActorLooks.Read(_project, "Npc_Zz").Mesh);
        // (another model, or pictures, clear it; the file stays)
        ActorLooks.SetModel(_project, "Npc_Zz", "Enemy_Octorok");
        Assert.Null(ActorLooks.Read(_project, "Npc_Zz").Mesh);
        Assert.True(File.Exists(saved));
        // (a mesh chosen again keeps nothing of the model)
        ActorMeshes.Set(_project, "Npc_Zz", Obj());
        Assert.Null(ActorLooks.Read(_project, "Npc_Zz").Model);
        // (a file that is not a mesh is refused, and the look stays)
        string bad = Path.Combine(_root, "bad.obj");
        File.WriteAllText(bad, "not a mesh\n");
        Assert.Throws<ImportException>(() => ActorMeshes.Set(_project, "Npc_Zz", bad));
        Assert.NotNull(ActorLooks.Read(_project, "Npc_Zz").Mesh);
    }

    [Fact]
    public void AMeshWithBoneWeightsIsSkinned()
    {
        ActorMeshes.Set(_project, "Npc_Zz", Obj());
        Assert.False(ActorMeshes.Skinned(_project, "Npc_Zz", ActorLooks.Read(_project, "Npc_Zz").Mesh!));
        string rigged = Path.Combine(_root, "rigged.obj");
        File.WriteAllText(rigged, "v 0 0 0\nvw Waist 1\nv 1 0 0\nvw Waist 1\nv 0 1 0\nvw Spine_1 1\nf 1 2 3\n");
        var (_, geometry) = ActorMeshes.Set(_project, "Npc_Zz", rigged);
        Assert.NotNull(geometry.Bones);
        Assert.True(ActorMeshes.Skinned(_project, "Npc_Zz", ActorLooks.Read(_project, "Npc_Zz").Mesh!));
    }

    [Fact]
    public void AMeshNeedsAPartOnASingleBoneAndIsLeftOutWithoutOne()
    {
        // (the synthetic tree's one part has one bone index a vertex and no weights, which is not offered)
        var found = ActorMeshes.Anchors(_dump, "Obj_Tree");
        Assert.NotNull(found);
        Assert.Empty(found!.Value.Anchors);
        Assert.Null(ActorMeshes.Choose(found.Value.Anchors, null, null));
        Assert.Null(ActorMeshes.Anchors(_dump, "Npc_Nobody"));

        ActorMeshes.Set(_project, "Obj_Tree", Obj());
        var warnings = new List<string>();
        var (files, changes) = ActorLooks.Collect(_dump, _project, warnings);
        Assert.Empty(files);
        Assert.Empty(changes);
        Assert.Contains(warnings, warning => warning.StartsWith("looks/Obj_Tree.json: your mesh is left out: ")
            && warning.Contains("single bone"));
    }

    [Fact]
    public void TheModuleCopiesTheModelThenChangesTheActor()
    {
        string module = ActorChanges.Module([new ActorChange("Npc_Zz",
            Components: new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_Npc_Zz" } },
            Alias: ("Model/Zz.Zz.bfres.zs", "Model/Forge_Npc_Zz.Zz.bfres.zs"))]);
        Assert.Contains("import { changeActor, alias as modelCopy } from \"longshot/content\";", module);
        int copy = module.IndexOf("modelCopy({ from: \"Model/Zz.Zz.bfres.zs\", to: \"Model/Forge_Npc_Zz.Zz.bfres.zs\" });", StringComparison.Ordinal);
        int change = module.IndexOf("changeActor({ actor: \"Npc_Zz\", components: { ModelInfo: { \"ModelProjectName\": \"Forge_Npc_Zz\" } } });", StringComparison.Ordinal);
        Assert.True(copy >= 0 && change > copy, module);
    }
}
