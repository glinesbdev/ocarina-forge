using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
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

    /// <summary>A one-pixel RGBA PNG.</summary>
    string Png(string name)
    {
        var raw = new byte[] { 0, 200, 100, 50, 255 };
        var packed = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string kind, byte[] body)
        {
            png.Write([(byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length]);
            png.Write(System.Text.Encoding.ASCII.GetBytes(kind));
            png.Write(body);
            png.Write(new byte[4]);
        }
        Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]);
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        string file = Path.Combine(_root, name);
        File.WriteAllBytes(file, png.ToArray());
        return file;
    }

    [Fact]
    public void AMeshKeepsItsPictureThroughANewMeshAndGivesItBack()
    {
        ActorMeshes.Set(_project, "Npc_Zz", Obj());
        Assert.Throws<ImportException>(() => ActorMeshes.SetTexture(_project, "Npc_Zz", Obj()));
        Assert.Equal((1, 1), ActorMeshes.SetTexture(_project, "Npc_Zz", Png("paint.png")));
        Assert.Equal(ActorMeshes.TextureName, ActorLooks.Read(_project, "Npc_Zz").Mesh!.Texture);
        Assert.True(File.Exists(Path.Combine(ActorLooks.Images(_project, "Npc_Zz"), ActorMeshes.TextureName)));

        // (a new mesh keeps the picture; a glTF's picture takes its place; none gives the part's own textures back)
        ActorMeshes.Set(_project, "Npc_Zz", Obj());
        Assert.Equal(ActorMeshes.TextureName, ActorLooks.Read(_project, "Npc_Zz").Mesh!.Texture);
        ActorMeshes.Set(_project, "Npc_Zz", Obj(), Png("from-gltf.png"));
        Assert.Equal(ActorMeshes.TextureName, ActorLooks.Read(_project, "Npc_Zz").Mesh!.Texture);
        ActorMeshes.SetTexture(_project, "Npc_Zz", null);
        Assert.Null(ActorLooks.Read(_project, "Npc_Zz").Mesh!.Texture);
        Assert.Throws<InvalidOperationException>(() => ActorMeshes.SetTexture(_project, "Npc_Nobody", Png("x.png")));
    }

    [Fact]
    public void AMeshsTextureNamesAreTheGamesLengthAndTheModsOwn()
    {
        string name = ActorMeshes.NewName("Mt_Skin_Npc_Kokiri_WC_Fado_Alb", "new-maps-test/Npc_Kokiri_Fado_Child")!;
        Assert.Equal("Mt_Skin_Npc_Kokiri_WC_Fado_Alb".Length, name.Length);
        Assert.StartsWith("Forge_", name);
        Assert.Equal(name, ActorMeshes.NewName("Mt_Skin_Npc_Kokiri_WC_Fado_Alb", "new-maps-test/Npc_Kokiri_Fado_Child"));
        Assert.NotEqual(name, ActorMeshes.NewName("Mt_Skin_Npc_Kokiri_WC_Fado_Alb", "another/Npc_Kokiri_Fado_Child"));
        Assert.NotEqual(name, ActorMeshes.NewName("Mt_Skin_Npc_Kokiri_WC_Fado_Nrm", "new-maps-test/Npc_Kokiri_Fado_Child"));
        Assert.Null(ActorMeshes.NewName("Bark_Alb", "x"));
        Assert.Equal(200, ActorMeshes.NewName(new string('a', 200), "x")!.Length);
    }

    [Fact]
    public void APropKeepsItsChoiceOfCollisionThroughANewMesh()
    {
        ActorMeshes.Set(_project, "Obj_Zz", Obj());
        Assert.False(ActorLooks.Read(_project, "Obj_Zz").Mesh!.GameCollision);
        ActorMeshes.SetCollision(_project, "Obj_Zz", game: true);
        ActorMeshes.Set(_project, "Obj_Zz", Obj());
        Assert.True(ActorLooks.Read(_project, "Obj_Zz").Mesh!.GameCollision);
        ActorMeshes.SetCollision(_project, "Obj_Zz", game: false);
        Assert.False(ActorLooks.Read(_project, "Obj_Zz").Mesh!.GameCollision);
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
    public void ASkinnedMeshPassesOverAChosenPartThatCannotBend()
    {
        // (Fado's beads ride on the waist, one bone a vertex; his body's skin moves with 71 bones, four a vertex)
        MeshAnchor beads = new("Beads__Mt_Cloth", 0, "Waist", 2, 0, 40, 40, 1, 1);
        MeshAnchor body = new("Body__Mt_Skin", 1, "Spine_1", 3, 0, 10, 900, 4, 71);
        MeshAnchor hands = new("Hand__Mt_Skin", 2, "Wrist_L", 6, 0, 10, 300, 4, 20);
        var anchors = new[] { beads, hands, body };

        var notes = new List<string>();
        Assert.Equal(body, ActorMeshes.ChooseFor(anchors, new ActorMesh("mesh.obj", "Beads__Mt_Cloth", "Waist"), true, notes));
        Assert.Contains(notes, note => note.StartsWith("Beads__Mt_Cloth cannot bend") && note.EndsWith("Body__Mt_Skin"));

        // (a part that bends, chosen, is kept; with none chosen, the one with the most bones; a rigid mesh keeps its choice)
        notes.Clear();
        Assert.Equal(hands, ActorMeshes.ChooseFor(anchors, new ActorMesh("mesh.obj", "Hand__Mt_Skin", "Wrist_L"), true, notes));
        Assert.Equal(body, ActorMeshes.ChooseFor(anchors, new ActorMesh("mesh.obj", null, null), true, notes));
        Assert.Empty(notes);
        Assert.Equal(beads, ActorMeshes.ChooseFor(anchors, new ActorMesh("mesh.obj", "Beads__Mt_Cloth", "Waist"), false, notes));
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
    public void TheModelBoxOnlyGrowsToHoldTheMesh()
    {
        // (Fado's row, and a stick figure's bounds: the talk check found nothing with the stick figure's own box)
        var row = new Dictionary<string, object?>
        {
            ["ModelAabbMin"] = new Dictionary<string, object?> { ["X"] = -0.1733f, ["Y"] = -0.0045f, ["Z"] = -0.2561f },
            ["ModelAabbMax"] = new Dictionary<string, object?> { ["X"] = 0.2171f, ["Y"] = 1.1798f, ["Z"] = 0.2071f },
        };
        var stick = new MeshGeometry([], [], new Vec3(-0.5481, 0.209, -0.0846), new Vec3(0.5481, 0.8467, 0.0629));
        var fields = ActorMeshes.Bounds(row, stick);
        Assert.Equal(new Dictionary<string, object> { ["ModelAabbMin/X"] = -0.5481, ["ModelAabbMax/X"] = 0.5481 }, fields);

        // (a mesh wholly inside the game's box changes nothing; one past it moves only that side)
        var small = new MeshGeometry([], [], new Vec3(-0.1, 0, -0.1), new Vec3(0.1, 1, 0.1));
        Assert.Empty(ActorMeshes.Bounds(row, small));
        var tall = new MeshGeometry([], [], new Vec3(-0.1, -0.5, -0.1), new Vec3(0.1, 2.25, 0.1));
        Assert.Equal(new Dictionary<string, object> { ["ModelAabbMin/Y"] = -0.5, ["ModelAabbMax/Y"] = 2.25 }, ActorMeshes.Bounds(row, tall));

        // (a row with no box gets none; an axis the row lacks is not added)
        Assert.Empty(ActorMeshes.Bounds(new Dictionary<string, object?> { ["ModelProjectName"] = "Zz" }, tall));
        var partial = new Dictionary<string, object?> { ["ModelAabbMax"] = new Dictionary<string, object?> { ["Y"] = 1.0f } };
        Assert.Equal(new Dictionary<string, object> { ["ModelAabbMax/Y"] = 2.25 }, ActorMeshes.Bounds(partial, tall));
    }

    [Fact]
    public void TheModelsOwnAnimationFileIsCopiedToo()
    {
        string romfs = Path.Combine(_root, "companions", "romfs", "Model");
        Directory.CreateDirectory(romfs);
        File.WriteAllBytes(Path.Combine(romfs, "Zz_Model.Zz_Model.bfres.zs"), [0]);
        var dump = DumpFolder.Open(Path.Combine(_root, "companions"));
        Assert.Empty(ActorMeshes.Companions(dump, "Model/Zz_Model.Zz_Model.bfres.zs", "Zz_Model", "Forge_Npc_Zz"));
        File.WriteAllBytes(Path.Combine(romfs, "Zz_Model.anim.bfres.zs"), [0]);
        // (the project's _Animation file is named by the actor's AnimationParam and stays the game's)
        File.WriteAllBytes(Path.Combine(romfs, "Zz_Model_Animation.anim.bfres.zs"), [0]);
        Assert.Equal([("Model/Zz_Model.anim.bfres.zs", "Model/Forge_Npc_Zz.anim.bfres.zs")],
            ActorMeshes.Companions(dump, "Model/Zz_Model.Zz_Model.bfres.zs", "Zz_Model", "Forge_Npc_Zz"));
    }

    [Fact]
    public void EveryAliasOfAnActorIsWritten()
    {
        string module = ActorChanges.Module([new ActorChange("Npc_Zz",
            Components: new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_Npc_Zz" } },
            Aliases: [("Model/Zz.Zz.bfres.zs", "Model/Forge_Npc_Zz.Zz.bfres.zs"), ("Model/Zz.anim.bfres.zs", "Model/Forge_Npc_Zz.anim.bfres.zs")])]);
        Assert.Contains("modelCopy({ from: \"Model/Zz.Zz.bfres.zs\", to: \"Model/Forge_Npc_Zz.Zz.bfres.zs\" });", module);
        Assert.Contains("modelCopy({ from: \"Model/Zz.anim.bfres.zs\", to: \"Model/Forge_Npc_Zz.anim.bfres.zs\" });", module);
    }

    [Fact]
    public void AMeshsChangesAreMadeInFilesOfItsOwn()
    {
        // (a file of the actor's own name may be in other actors' packs too, and the game loads it once, from any of them)
        string module = ActorChanges.Module([
            new ActorChange("Obj_Zz", Copied: new Dictionary<string, IReadOnlyDictionary<string, object>>
            {
                ["Physics"] = new Dictionary<string, object> { ["ControllerSetPath/A"] = 1.5 },
                ["ModelInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_Obj_Zz" },
            }),
            new ActorChange("Obj_Zz", Components: new Dictionary<string, IReadOnlyDictionary<string, object>>
                { ["AttentionSender"] = new Dictionary<string, object> { ["ClientList/0"] = "Zz" } })]);
        Assert.Contains("changeActor({ actor: \"Obj_Zz\", components: { AttentionSender: { \"ClientList/0\": \"Zz\" } }, "
            + "add: [{ ref: \"ModelInfoRef\", from: \"Obj_Zz\", set: { \"ModelProjectName\": \"Forge_Obj_Zz\" } }, "
            + "{ ref: \"PhysicsRef\", from: \"Obj_Zz\", set: { \"ControllerSetPath/A\": 1.5 } }] });", module);
    }

    [Fact]
    public void TheModuleCopiesTheModelThenChangesTheActor()
    {
        string module = ActorChanges.Module([new ActorChange("Npc_Zz",
            Components: new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_Npc_Zz" } },
            Aliases: [("Model/Zz.Zz.bfres.zs", "Model/Forge_Npc_Zz.Zz.bfres.zs")])]);
        Assert.Contains("import { changeActor, alias as modelCopy } from \"longshot/content\";", module);
        int copy = module.IndexOf("modelCopy({ from: \"Model/Zz.Zz.bfres.zs\", to: \"Model/Forge_Npc_Zz.Zz.bfres.zs\" });", StringComparison.Ordinal);
        int change = module.IndexOf("changeActor({ actor: \"Npc_Zz\", components: { ModelInfo: { \"ModelProjectName\": \"Forge_Npc_Zz\" } } });", StringComparison.Ordinal);
        Assert.True(copy >= 0 && change > copy, module);
    }
}
