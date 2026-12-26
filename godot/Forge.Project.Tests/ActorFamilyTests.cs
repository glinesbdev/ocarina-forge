using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>An actor's own file is in the packs of the actors made from it, and the game loads it once: every copy agrees.</summary>
[Trait("Area", "Actors")]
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
        // (a family with clips, checks and a colour: Npc_B is made from Npc_A and shares its files; Npc_C's checks are made from theirs;
        // Npc_Lone is of no family, but its own Animation file is in Npc_Lone_B's pack)
        var cast = Actor(null, ("ModelInfoRef", Info("Npc_A")), ("AnimationRef", Anim("Npc_A")), ("AttentionSenderRef", Checks("Npc_A")));
        (string, byte[])[] theirs = [(Member(Info("Npc_A")), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["ModelProjectName"] = "A", ["FmdbName"] = "A", ["ModelVariationAnims"] = new List<object?> { new Dictionary<string, object?> { ["Fmab"] = "Col", ["Frame"] = 1f } },
        })), (Member(Anim("Npc_A")), Played("A_Animation")), (Member(Checks("Npc_A")), BymlWriter.Dump(new Dictionary<string, object?> { ["ClientList"] = new List<object?> { "Talk", "Aim" } }))];
        var made = (Member(Checks("Npc_C")), BymlWriter.Dump(new Dictionary<string, object?> { ["$parent"] = "Work/" + Checks("Npc_A")[1..^".bgyml".Length] + ".gyml" }));
        Pack(dump, "Npc_A", [("Npc_A", cast)], theirs);
        Pack(dump, "Npc_B", [("Npc_B", Actor("Npc_A")), ("Npc_A", cast)], theirs);
        Pack(dump, "Npc_C", [("Npc_C", Actor("Npc_A", ("AttentionSenderRef", Checks("Npc_C")))), ("Npc_A", cast)], [.. theirs, made]);
        Pack(dump, "Npc_Lone", [("Npc_Lone", Actor(null, ("AnimationRef", Anim("Npc_Lone"))))], [(Member(Anim("Npc_Lone")), Played("Lone_Animation"))]);
        Pack(dump, "Npc_Lone_B", [("Npc_Lone_B", Actor(null, ("AnimationRef", Anim("Npc_Lone"))))], [(Member(Anim("Npc_Lone")), Played("Lone_Animation"))]);
        Pack(dump, "Npc_Free", [("Npc_Free", Actor(null, ("AnimationRef", Anim("Npc_Free"))))], [(Member(Anim("Npc_Free")), Played("Free_Animation"))]);
        string table = Path.Combine(dump, "romfs", "RSDB", "ActorInfo.Product.111.rstbl.byml.zs");
        Directory.CreateDirectory(Path.GetDirectoryName(table)!);
        File.WriteAllBytes(table, ZstdFrames.Compress(BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "Obj_Zz_NoBake", ["ModelProjectName"] = "Zz" },
            new Dictionary<string, object?> { ["__RowId"] = "Npc_A", ["ModelProjectName"] = "A", ["FmdbName"] = "A", ["AnimationResources"] = Entries("A_Animation") },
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

    static string Anim(string name) => $"?Component/AnimationParam/{name}.engine__component__AnimationParam.bgyml";

    static string Checks(string name) => $"?Component/AttentionSenderParam/{name}.game__component__AttentionSenderParam.bgyml";

    static List<object?> Entries(string name) => [new Dictionary<string, object?> { ["ModelProjectName"] = name, ["IsRetarget"] = false }];

    static byte[] Played(string name) => BymlWriter.Dump(new Dictionary<string, object?> { ["AnimationResources"] = Entries(name) });

    static List<(string Path, byte[] Data)> Clip(string actor) => [($"anims/{actor}.anim.bfres", [1, 2, 3])];

    static ActorChange Clips(string actor) => new(actor, Clips: [$"anims/{actor}.anim.bfres"]);

    static ActorChange Flag(string actor) => new(actor, Components: new Dictionary<string, IReadOnlyDictionary<string, object>>
        { ["AttentionSender"] = new Dictionary<string, object> { ["ClientList/0"] = "Standard" } });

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
    (List<string> Patches, string Module, List<string> Warnings) Settle(params ActorChange[] changes) => Settle([], changes);

    (List<string> Patches, string Module, List<string> Warnings) Settle(List<(string Path, byte[] Data)> mod, params ActorChange[] changes)
    {
        var warnings = new List<string>();
        var (settled, files) = ActorFamily.Settle(_dump, changes, warnings, mod, "me/mod");
        var lines = new List<string>();
        foreach (var (path, data) in files)
        {
            using var patch = JsonDocument.Parse(data);
            if (!patch.RootElement.TryGetProperty("ops", out _)) continue;
            foreach (var op in patch.RootElement.GetProperty("ops").EnumerateArray())
                lines.Add($"{Path.GetFileNameWithoutExtension(path)}: {op.GetProperty("op").GetString()} {op.GetProperty("path").GetString()} {JsonText(op.GetProperty("value"))}");
        }
        return (lines, ActorChanges.Module(settled), warnings);
    }

    static string JsonText(JsonElement value) => value.ValueKind is JsonValueKind.Array ? JsonSerializer.Serialize(value) : value.ToString();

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

    /// <summary>The changes and files left of a mod whose author's own module changes some actors, and what is said.</summary>
    (List<string> Left, List<string> Files, List<string> Warnings) GiveWay(string theirs, params ActorChange[] changes)
    {
        string line = string.Concat(theirs.Split(' ').Select(actor => $"changeActor({{ actor: \"{actor}\" }});\n"));
        List<(string Path, byte[] Data)> mod = [("src/mine.ts", System.Text.Encoding.UTF8.GetBytes(line)), .. changes.SelectMany(change => change.Clips ?? []).Distinct().Select(file => (file, new byte[] { 1 })),
            .. changes.SelectMany(change => change.Files ?? []).Select(file => (file, new byte[] { 2 }))];
        var (all, warnings) = (changes.ToList(), new List<string>());
        var gone = ActorFamily.GiveWay(_dump, all, mod, OwnContent.Of(mod, new ModManifest(Theirs: "src/mine.ts")), warnings);
        Assert.Equal(warnings.Count, gone.Count);
        Assert.DoesNotContain(all, change => gone.Contains(change.Actor));
        return ([.. all.Select(change => change.Actor)], [.. mod.Skip(1).Select(file => file.Path)], warnings);
    }

    [Fact]
    public void AnActorTheAuthorsOwnModuleChangesIsTheirsWithAllItsFiles()
    {
        // Its look and its clips are two changes of one actor: neither stays.
        var (left, files, warnings) = GiveWay("Npc_Free", Mesh("Npc_Free") with { Files = ["romfs/Model/Forge.lspatch"] }, Clips("Npc_Free"), Clips("Npc_Lone"));
        Assert.Equal(["Npc_Lone"], left);
        Assert.Equal(["anims/Npc_Lone.anim.bfres"], files);
        Assert.Equal("Npc_Free: what Forge changes of it is left out, its files too: your own src/mine.ts changes this actor, "
            + "and Longshot takes one changeActor of an actor from a mod.", Assert.Single(warnings));
        Assert.Equal(["Npc_Free"], GiveWay("Obj_Other", Clips("Npc_Free")).Left);
    }

    [Theory]
    [InlineData("Obj_Zz_Big", "Obj_Zz", true)] // (made from it: the patches name the game's collision in Big's own file)
    [InlineData("Obj_Zz", "Obj_Zz_Alone", false)]
    [InlineData("Obj_Zz_Small", "Obj_Zz_NoBake", true)]
    [InlineData("Obj_Zz_NoBake", "Obj_Zz_Small", true)] // (Small has no model file of its own but Obj_Zz's, which NoBake uses too)
    [InlineData("Obj_Sole_B", "Obj_Sole", true)] // (its ModelInfo is made from Sole's)
    public void SoIsOneWhosePatchesWouldReachTheirs(string theirs, string forges, bool goes)
    {
        var (left, _, warnings) = GiveWay(theirs, Mesh(forges));
        Assert.Equal(goes ? 0 : 1, left.Count);
        if (goes) Assert.Contains($"{forges}: what Forge changes of it is left out, its files too: your own src/mine.ts changes {theirs}, which shares files with it", Assert.Single(warnings));
        // No patch of Forge's is of a file of theirs when both are kept.
        else Assert.DoesNotContain(Settle(Mesh(forges)).Patches, line => line.StartsWith(theirs, StringComparison.Ordinal));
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
    public void AnActorWithClipsLeftToChangeActorKeepsThemAndSharesItsModel()
    {
        var (patches, module, warnings) = Settle(Mesh("Obj_Zz"), new ActorChange("Obj_Zz", Clips: ["Model/x.anim.bfres"]));
        // (its clips' file is not among the mod's, so they are left as they are: a patch of its own file would undo their change of it)
        Assert.Equal(["Obj_Zz.model: set ModelProjectName Forge_Obj_Zz"], patches);
        Assert.Contains("animations:", module);
        Assert.DoesNotContain("add:", module);
        Assert.StartsWith("Obj_Zz_NoBake, Obj_Zz_Small get Obj_Zz's look too", Assert.Single(warnings));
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
        Assert.Contains(warnings, line => line.StartsWith("Obj_Zz_NoBake's own look is left out", StringComparison.Ordinal));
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

    [Fact]
    public void ClipsAndAFlagHoldInEveryPackAndTheirRelativesKeepTheGames()
    {
        var mod = Clip("Npc_A");
        var (patches, module, warnings) = Settle(mod, Clips("Npc_A"), Flag("Npc_A"));
        Assert.Empty(warnings);
        Assert.Contains($"Npc_A: set Components/AnimationRef {Anim("Npc_A_Animation")}", patches);
        Assert.Contains($"Npc_A: set Components/AttentionSenderRef {Checks("Npc_A_AttentionSender")}", patches);
        string kin = Assert.Single(patches, line => line.StartsWith("Npc_B: add Components {", StringComparison.Ordinal));
        Assert.Contains(Anim("Npc_A"), kin);
        Assert.Contains(Checks("Npc_A"), kin);
        // (its own checks are named in its own file already)
        Assert.Equal($"Npc_C: add Components/AnimationRef {Anim("Npc_A")}", Assert.Single(patches, line => line.StartsWith("Npc_C", StringComparison.Ordinal)));
        // (the game's clips, then the mod's: the game plays the last of a name)
        Assert.Contains("{ ref: \"AnimationRef\", from: \"Npc_B\", set: { \"AnimationResources\": [{\"IsRetarget\":false,\"ModelProjectName\":\"A_Animation\"},"
            + "{\"ModelProjectName\":\"Forge_Npc_A_Clips0\"}] } }", module);
        Assert.Contains("{ ref: \"AttentionSenderRef\", from: \"Npc_B\", set: { \"ClientList/0\": \"Standard\" } }", module);
        Assert.DoesNotContain("animations:", module);
        Assert.DoesNotContain("components:", module);
        Assert.Contains("rows: { ActorInfo: { \"AnimationResources\": [", module);
        Assert.Equal("romfs/Model/Forge_Npc_A_Clips0.anim.bfres.zs", Assert.Single(mod).Path);
    }

    [Fact]
    public void AGameModelHoldsInEveryPackWithItsColour()
    {
        var colour = new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = new Dictionary<string, object> { ["ModelVariationAnims/0/Frame"] = 2.0 } };
        var (patches, module, warnings) = Settle(new ActorChange("Obj_Zz_NoBake", Model: "Npc_A"), new ActorChange("Npc_A", Model: "Npc_A", Components: colour));
        Assert.Empty(warnings);
        Assert.Contains($"Npc_A: set Components/ModelInfoRef {Info("Npc_A_ModelInfo")}", patches);
        Assert.Contains("add: [{ ref: \"ModelInfoRef\", from: \"Npc_B\", set: { \"FmdbName\": \"A\", \"ModelProjectName\": \"A\", \"ModelVariationAnims/0/Frame\": 2 } }]", module);
        Assert.DoesNotContain("model:", module);
        Assert.DoesNotContain("modelOf", module);
    }

    [Fact]
    public void TheSharedFileChangedItselfLeavesTheFilesMadeFromItTheGames()
    {
        // (both actors with Npc_A's checks are changed, so none is left to copy the game's from; Npc_B, in no other pack, has a copy)
        var (patches, module, warnings) = Settle(Flag("Npc_A"), Flag("Npc_B"));
        Assert.Empty(warnings);
        Assert.Equal(["Npc_A.attention: set ClientList/0 Standard", "Npc_C.attention: add ClientList [\"Talk\",\"Aim\"]"], patches);
        Assert.Contains("changeActor({ actor: \"Npc_B\", add: [{ ref: \"AttentionSenderRef\", from: \"Npc_B\"", module);
        Assert.DoesNotContain("actor: \"Npc_A\"", module);
    }

    [Fact]
    public void AFlagOnAFileThatInheritsItsListKeepsTheRestOfIt()
    {
        // (Npc_C's own file is in no other pack, but Npc_A's clips patch it to keep the game's, so its flag is settled with them)
        var (patches, _, _) = Settle(Clip("Npc_A"), Flag("Npc_C"), Clips("Npc_A"));
        Assert.Contains("Npc_C.attention: add ClientList [\"Standard\",\"Aim\"]", patches);
    }

    [Fact]
    public void ARelativeNoOtherPackHoldsHasACopyWhereItsParentsChangeIsInTheFile()
    {
        // (all three wear one file, so none is left to copy the game's from: Npc_A's clips go in it, and the others copy it)
        var mod = Clip("Npc_A").Concat(Clip("Npc_B")).Concat(Clip("Npc_C")).ToList();
        var (patches, module, warnings) = Settle(mod, Clips("Npc_A"), Clips("Npc_B"), Clips("Npc_C"));
        Assert.Empty(warnings);
        Assert.StartsWith("Npc_A.clips: set AnimationResources", Assert.Single(patches));
        foreach (string actor in new[] { "Npc_B", "Npc_C" })
        {
            string line = module.Split('\n').Single(text => text.StartsWith($"changeActor({{ actor: \"{actor}\"", StringComparison.Ordinal));
            Assert.Contains($"from: \"{actor}\"", line);
            Assert.Contains("A_Animation", line);
            Assert.Contains($"Forge_{actor}_Clips0", line);
            Assert.DoesNotContain("Forge_Npc_A", line);
        }
    }

    [Fact]
    public void ACopyOfAFileAnotherChangedKeepsTheGamesOfWhatItDoesNotChange()
    {
        ActorChange colour(string actor, string path, object value) => new(actor, Components: new Dictionary<string, IReadOnlyDictionary<string, object>>
            { ["ModelInfo"] = new Dictionary<string, object> { [path] = value } });
        var (patches, module, _) = Settle(colour("Npc_A", "ModelVariationAnims/0/Frame", 2.0), colour("Npc_B", "ModelVariationAnims/0/Fmab", "Own"),
            colour("Npc_C", "FmdbName", "C"));
        Assert.Equal(["Npc_A.model: set ModelVariationAnims/0/Frame 2"], patches);
        // (a whole number written with its point: a new value without one is read as an integer)
        Assert.Contains("\"ModelVariationAnims\": [{\"Fmab\":\"Own\",\"Frame\":1.0}]", module);
        Assert.Contains("\"ModelVariationAnims\": [{\"Fmab\":\"Col\",\"Frame\":1.0}]", module);
    }

    [Fact]
    public void AComponentFileOfItsNameInAnotherPackIsCopiedNotChangedWhereItIs()
    {
        var (patches, module, warnings) = Settle(Clip("Npc_Lone"), Clips("Npc_Lone"));
        Assert.Empty(patches);
        Assert.Empty(warnings);
        Assert.Contains("add: [{ ref: \"AnimationRef\", from: \"Npc_Lone\"", module);
    }

    [Fact]
    public void AnActorNoOtherPackHasAnythingOfIsChangedAsBefore()
    {
        var mod = Clip("Npc_Free");
        var (patches, module, _) = Settle(mod, Clips("Npc_Free"));
        Assert.Empty(patches);
        Assert.Equal("anims/Npc_Free.anim.bfres", Assert.Single(mod).Path);
        Assert.Contains("animations: [{ file: \"anims/Npc_Free.anim.bfres\", order: \"last\" }]", module);
    }
}
