using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>An actor's own file is in the packs of the actors made from it, and the game loads it once: every copy agrees.</summary>
public sealed class ActorFamilyTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-family-" + Guid.NewGuid().ToString("N"));
    readonly DumpFolder _dump;

    public ActorFamilyTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // (NoBake takes both from Obj_Zz; Big has its own model; Small is made from NoBake; Alone is of no family; Sole's one
        // relative, Sole_B, has its own of both, so nothing else uses Sole's files)
        var parent = Actor(null, ("ModelInfoRef", Info("Obj_Zz")), ("PhysicsRef", Body("Zz")));
        var plain = Actor("Obj_Zz");
        var sole = Actor(null, ("ModelInfoRef", Info("Obj_Sole")), ("PhysicsRef", Body("Obj_Sole")));
        (string, byte[])[] files = [(Member(Info("Obj_Zz")), Named("Zz")), (Member(Body("Zz")), Named("Body"))];
        Pack(dump, "Obj_Zz", [("Obj_Zz", parent)], files);
        Pack(dump, "Obj_Zz_NoBake", [("Obj_Zz_NoBake", plain), ("Obj_Zz", parent)], files);
        Pack(dump, "Obj_Zz_Big", [("Obj_Zz_Big", Actor("Obj_Zz", ("ModelInfoRef", Info("Obj_Zz_Big")))), ("Obj_Zz", parent)],
            [(Member(Info("Obj_Zz_Big")), Named("Big")), files[1]]);
        Pack(dump, "Obj_Zz_Small", [("Obj_Zz_Small", Actor("Obj_Zz_NoBake")), ("Obj_Zz_NoBake", plain), ("Obj_Zz", parent)], files);
        Pack(dump, "Obj_Zz_Alone", [("Obj_Zz_Alone", Actor(null, ("ModelInfoRef", Info("Obj_Zz_Alone"))))], [(Member(Info("Obj_Zz_Alone")), Named("Alone"))]);
        Pack(dump, "Obj_Sole", [("Obj_Sole", sole)], [(Member(Info("Obj_Sole")), Named("Sole")), (Member(Body("Obj_Sole")), Named("Body"))]);
        // (its ModelInfo is made from Sole's, and names no model of its own)
        Pack(dump, "Obj_Sole_B", [("Obj_Sole_B", Actor("Obj_Sole", ("ModelInfoRef", Info("Obj_Sole_B")), ("PhysicsRef", Body("Zz")))), ("Obj_Sole", sole)],
            [(Member(Info("Obj_Sole")), Named("Sole")), (Member(Info("Obj_Sole_B")), BymlWriter.Dump(new Dictionary<string, object?> { ["$parent"] = "Work/" + Info("Obj_Sole")[1..^".bgyml".Length] + ".gyml" })), files[1]]);
        string table = Path.Combine(dump, "romfs", "RSDB", "ActorInfo.Product.111.rstbl.byml.zs");
        Directory.CreateDirectory(Path.GetDirectoryName(table)!);
        File.WriteAllBytes(table, ZstdFrames.Compress(BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "Obj_Zz_NoBake", ["ModelProjectName"] = "Zz" },
        })));
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string Info(string name) => $"?Component/ModelInfo/{name}.engine__component__ModelInfo.bgyml";

    static string Body(string name) => $"?Component/Physics/{name}.engine__component__PhysicsParam.bgyml";

    static string Member(string reference) => ActorBehaviour.Member(reference);

    static byte[] Named(string model) => BymlWriter.Dump(new Dictionary<string, object?> { ["ModelProjectName"] = model });

    static byte[] Actor(string? parent, params (string Key, string Value)[] components)
    {
        var actor = new Dictionary<string, object?>();
        if (parent is not null) actor["$parent"] = $"Work/Actor/{parent}.engine__actor__ActorParam.gyml";
        if (components.Length > 0) actor["Components"] = components.ToDictionary(item => item.Key, item => (object?)item.Value);
        return BymlWriter.Dump(actor);
    }

    static void Pack(string dump, string actor, (string Name, byte[] Data)[] actors, (string Path, byte[] Data)[] files)
    {
        string file = Path.Combine(dump, "romfs", "Pack", "Actor", actor + ".pack.zs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, ZstdFrames.Compress(SarcArchive.Pack(actors.Select(item => (Path: ActorFamily.Member(item.Name), item.Data))
            .Concat(files).ToDictionary(item => item.Path, item => item.Data))));
    }

    static ActorChange Mesh(string actor, bool collision = false)
    {
        var copied = new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_" + actor } };
        if (collision) copied["Physics"] = new Dictionary<string, object> { ["A"] = 1.5 };
        return new ActorChange(actor, Copied: copied);
    }

    /// <summary>The patches as <c>file: op path value</c> lines, the module, and the warnings.</summary>
    (List<string> Patches, string Module, List<string> Warnings) Settle(params ActorChange[] changes)
    {
        var warnings = new List<string>();
        var (settled, files) = ActorFamily.Settle(_dump, changes, warnings);
        var lines = new List<string>();
        foreach (var (path, data) in files)
        {
            using var patch = JsonDocument.Parse(data);
            if (!patch.RootElement.TryGetProperty("ops", out _)) continue;
            foreach (var op in patch.RootElement.GetProperty("ops").EnumerateArray())
                lines.Add($"{Path.GetFileNameWithoutExtension(path)}: {op.GetProperty("op").GetString()} {op.GetProperty("path").GetString()} {op.GetProperty("value")}");
        }
        return (lines, ActorChanges.Module(settled), warnings);
    }

    [Fact]
    public void EveryCopyOfTheChangedActorsFileIsPatchedAndItsRelativesKeepTheGames()
    {
        Assert.Equal(["Obj_Zz_Big", "Obj_Zz_NoBake", "Obj_Zz_Small"], ActorFamily.Holders(_dump)["Obj_Zz"]);
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz", collision: true));
        Assert.Empty(warnings);
        Assert.Contains($"Obj_Zz: set Components/ModelInfoRef {Info("Obj_Zz_ModelInfo")}", patches);
        Assert.Contains($"Obj_Zz: set Components/PhysicsRef {Body("Obj_Zz_Physics")}", patches);
        // (each has no component of its own in the game's file; Big has its own model, so only its collision is named)
        Assert.All(new[] { "Obj_Zz_NoBake", "Obj_Zz_Small" }, actor =>
        {
            string line = Assert.Single(patches, item => item.StartsWith(actor + ": add Components {", StringComparison.Ordinal));
            Assert.Contains(Info("Obj_Zz"), line);
            Assert.Contains(Body("Zz"), line);
        });
        Assert.Equal($"Obj_Zz_Big: add Components/PhysicsRef {Body("Zz")}", Assert.Single(patches, line => line.StartsWith("Obj_Zz_Big", StringComparison.Ordinal)));
        // (the actor's own reference names the copy once patched, so the copy is made of one that still names the game's)
        Assert.Contains("{ ref: \"ModelInfoRef\", from: \"Obj_Zz_NoBake\", set:", module);
        Assert.DoesNotContain("from: \"Obj_Zz\"", module);
    }

    [Fact]
    public void ARelativeGivenAMeshTooKeepsIt()
    {
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz"), Mesh("Obj_Zz_NoBake"));
        Assert.Empty(warnings);
        Assert.Contains(patches, line => line.StartsWith("Obj_Zz_NoBake: add Components {", StringComparison.Ordinal) && line.Contains(Info("Obj_Zz_NoBake_ModelInfo"), StringComparison.Ordinal));
        Assert.Contains(patches, line => line.StartsWith("Obj_Zz_Small: ", StringComparison.Ordinal) && line.Contains(Info("Obj_Zz"), StringComparison.Ordinal));
        Assert.Equal(2, module.Split("from: \"Obj_Zz_Small\"").Length - 1);
    }

    [Fact]
    public void AnActorWithClipsTooKeepsThemAndSharesItsModel()
    {
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz"), new ActorChange("Obj_Zz", Clips: ["Model/x.anim.bfres"]));
        // (a patch of its own file would undo the clips' change of it)
        Assert.Equal(["Obj_Zz.model: set ModelProjectName Forge_Obj_Zz"], patches);
        Assert.Contains("animations:", module);
        Assert.DoesNotContain("add:", module);
        Assert.StartsWith("Obj_Zz_NoBake, Obj_Zz_Small wear Obj_Zz's mesh too", Assert.Single(warnings));
    }

    [Fact]
    public void ASharersRowIsATablePatchNotAChangeOfItsOwn()
    {
        var rows = new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ActorInfo"] = new Dictionary<string, object> { ["ModelProjectName"] = "Forge_Obj_Zz", ["ModelAabbMax/X"] = 1.5 } };
        var (settled, files) = ActorFamily.Settle(_dump, [Mesh("Obj_Zz") with { Rows = rows }, new ActorChange("Obj_Zz", Clips: ["Model/x.anim.bfres"])], []);
        Assert.All(settled, change => Assert.Equal("Obj_Zz", change.Actor));
        using var patch = JsonDocument.Parse(files.Single(file => file.Path.EndsWith("/rows-ActorInfo.json", StringComparison.Ordinal)).Data);
        Assert.Equal("RSDB/ActorInfo.Product.111.rstbl.byml.zs", patch.RootElement.GetProperty("target").GetString());
        var row = Assert.Single(patch.RootElement.GetProperty("rows").EnumerateArray());
        Assert.Equal("Obj_Zz_NoBake ModelProjectName Forge_Obj_Zz", $"{row.GetProperty("key")} {row.GetProperty("path")} {row.GetProperty("value")}");
    }

    [Fact]
    public void OneModelFileTakesOneMesh()
    {
        ActorChange clips(string actor) => new(actor, Clips: ["Model/x.anim.bfres"]);
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz", collision: true), clips("Obj_Zz"), Mesh("Obj_Zz_NoBake", collision: true), clips("Obj_Zz_NoBake"));
        Assert.Equal(["Obj_Zz.model: set ModelProjectName Forge_Obj_Zz"], patches);
        Assert.Contains(warnings, line => line.StartsWith("Obj_Zz_NoBake's own mesh is left out", StringComparison.Ordinal));
        Assert.Contains("changeActor({ actor: \"Obj_Zz_NoBake\", animations:", module);
    }

    [Fact]
    public void AFileNoOtherActorUsesIsChangedItself()
    {
        var (patches, module, warnings) = Settle(Mesh("Obj_Sole", collision: true));
        Assert.Empty(warnings);
        Assert.Equal(["Obj_Sole.model: set ModelProjectName Forge_Obj_Sole", "Obj_Sole_B.model: add ModelProjectName Sole"], patches);
        Assert.Contains("components: { Physics: { \"A\": 1.5 } }", module);
    }

    [Fact]
    public void AnActorNoOtherPackHoldsIsCopiedFromItself()
    {
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz_Alone"));
        Assert.Empty(patches);
        Assert.Empty(warnings);
        Assert.Contains("from: \"Obj_Zz_Alone\"", module);
    }
}
