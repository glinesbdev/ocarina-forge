using System.Buffers.Binary;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class ActorLooksTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-looks-" + Guid.NewGuid().ToString("N"));
    readonly string _project;
    readonly DumpFolder _dump;

    public ActorLooksTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(_root, "dump")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A PNG's signature and header, enough for Longshot's checks and Forge's.</summary>
    string Png(string name, uint width = 64, uint height = 32, byte interlace = 0, byte paint = 0)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        bytes[28] = interlace;
        bytes[32] = paint;
        string file = Path.Combine(_root, name);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    string Texture() => ActorLooks.Textures(ModelLocator.Find(_dump, "Obj_Tree", [])!.Model)[0];

    [Theory]
    [InlineData("Mt_Body_Alb", "colour")]
    [InlineData("Mt_Face_Alb.3", "colour")]
    [InlineData("Skin_Detail_A_Nrm", "bumps")]
    [InlineData("Mt_Face_Thc", "skin thickness")]
    [InlineData("Skin_LUT_A_Slt", null)]
    [InlineData("Mt_Body_Alb.x", null)]
    [InlineData("Alb.", null)]
    public void ATextureSaysWhatItHolds(string texture, string? kind) => Assert.Equal(kind, ActorLooks.Kind(texture));

    [Fact]
    public void TheColoursComeFirst()
    {
        static ImportedPart Part(string texture) => new() { Name = texture, Texture = texture };
        var model = new ImportedModel { Name = "M" };
        foreach (string name in new[] { "A_Nrm", "Z_Alb", "B_Slt", "M_Alb.3" }) model.Parts.Add(Part(name));
        Assert.Equal(["M_Alb.3", "Z_Alb", "A_Nrm", "B_Slt"], ActorLooks.Textures(model));
    }

    [Fact]
    public void AModelOrPicturesNotBoth()
    {
        // Longshot's changeActor refuses an actor with both a model and a skin, so each clears the other.
        ActorLooks.SetModel(_project, "Npc_Zz", "Enemy_Octorok");
        Assert.Equal("Enemy_Octorok", ActorLooks.Read(_project, "Npc_Zz").Model);
        ActorLooks.SetSkin(_project, "Npc_Zz", "Mt_Body_Alb", Png("body.png"));
        var look = ActorLooks.Read(_project, "Npc_Zz");
        Assert.Null(look.Model);
        Assert.Equal("Mt_Body_Alb.png", look.Skin["Mt_Body_Alb"]);
        Assert.True(File.Exists(Path.Combine(ActorLooks.Images(_project, "Npc_Zz"), "Mt_Body_Alb.png")));
        ActorLooks.SetModel(_project, "Npc_Zz", "Enemy_Octorok");
        Assert.Empty(ActorLooks.Read(_project, "Npc_Zz").Skin);
        // (back to the game's look: no file, and the actor is not listed; the pictures' files stay)
        ActorLooks.SetModel(_project, "Npc_Zz", null);
        Assert.True(ActorLooks.Read(_project, "Npc_Zz").IsEmpty);
        Assert.Empty(ActorLooks.Actors(_project));
        Assert.True(File.Exists(Path.Combine(ActorLooks.Images(_project, "Npc_Zz"), "Mt_Body_Alb.png")));
    }

    [Fact]
    public void APictureLongshotCannotReadIsRefused()
    {
        Assert.Null(ActorLooks.PngProblem(Png("ok.png")));
        Assert.Contains("interlaced", ActorLooks.PngProblem(Png("laced.png", interlace: 1)));
        Assert.Contains("4096", ActorLooks.PngProblem(Png("big.png", width: 4097)));
        File.WriteAllText(Path.Combine(_root, "photo.png"), "\xFF\xD8 a JPEG named .png");
        Assert.Contains("not a PNG", ActorLooks.PngProblem(Path.Combine(_root, "photo.png")));
        Assert.Throws<InvalidOperationException>(() => ActorLooks.SetSkin(_project, "Npc_Zz", "Mt_Body_Alb", Png("x.png", interlace: 1)));
        Assert.True(ActorLooks.Read(_project, "Npc_Zz").IsEmpty);
    }

    [Fact]
    public void TheExportGivesEachPictureItsTextureAndLeavesOutWhatTheGameWouldNot()
    {
        string texture = Texture();
        ActorLooks.SetSkin(_project, "Obj_Tree", texture, Png("bark.png"));
        ActorLooks.SetSkin(_project, "Obj_Tree", "Mt_NotOnTheTree_Alb", Png("leaf.png"));
        var warnings = new List<string>();
        var (files, changes) = ActorLooks.Collect(_dump, _project, warnings);
        string path = ActorLooks.ModFile("Obj_Tree", texture);
        Assert.Equal([path], files.Select(file => file.Path));
        var change = Assert.Single(changes);
        Assert.Equal([(texture, path)], change.Skin!);
        Assert.Contains(warnings, warning => warning.Contains("Mt_NotOnTheTree_Alb is left out", StringComparison.Ordinal));
    }

    [Fact]
    public void TheGamesPictureUnchangedIsLeftOutAndPaintedOverIsNotToShare()
    {
        string texture = Texture();
        ActorLooks.SetSkin(_project, "Obj_Tree", texture, Png("saved.png"), fromGame: true);
        var warnings = new List<string>();
        Assert.Empty(ActorLooks.Collect(_dump, _project, warnings).Files);
        Assert.Contains(warnings, warning => warning.Contains("unchanged", StringComparison.Ordinal));

        // (painted over: in the export, with the warning; the mark stays)
        File.Copy(Png("painted.png", paint: 7), Path.Combine(ActorLooks.Images(_project, "Obj_Tree"),
            ActorLooks.Read(_project, "Obj_Tree").Skin[texture]), overwrite: true);
        warnings.Clear();
        Assert.Single(ActorLooks.Collect(_dump, _project, warnings).Files);
        Assert.Contains(warnings, warning => warning.Contains("do not share", StringComparison.Ordinal));

        // (a PNG of the user's own in its place: no longer marked)
        ActorLooks.SetSkin(_project, "Obj_Tree", texture, Png("own.png", paint: 9));
        Assert.Empty(ActorLooks.Read(_project, "Obj_Tree").FromGame);
    }

    [Fact]
    public void AModelTheDumpHasNotIsLeftOut()
    {
        Assert.True(ActorLooks.Fit(_dump, "Obj_Tree", "Obj_Tree").Fits);
        var missing = ActorLooks.Fit(_dump, "Obj_Tree", "Enemy_Missing");
        Assert.False(missing.Found);
        Assert.StartsWith("The dump has no model", missing.Why("Obj_Tree"));
        ActorLooks.SetModel(_project, "Obj_Tree", "Enemy_Missing");
        var warnings = new List<string>();
        Assert.Empty(ActorLooks.Collect(_dump, _project, warnings).Changes);
        Assert.Contains(warnings, warning => warning.Contains("the model is left out of the export", StringComparison.Ordinal));
        ActorLooks.SetModel(_project, "Npc_Tree", "Obj_Tree");
        Assert.Equal("Obj_Tree", Assert.Single(ActorLooks.Collect(_dump, _project, []).Changes).Model);
    }

    [Fact]
    public void AModelThatLacksABoneTheActorUsesDoesNotFit()
    {
        // Longshot refused Talon's model on Malon for the hair and skirt bones her clips move and her components name, and
        // with it the whole changeActor, her clips too (a game run, 2026-12-19).
        var fit = new ModelFit("Npc_Hylia_Talon_Child", true, ["Ph_HairBack_1", "Ph_Pred_Ankle_L"], ["Ph_Skirt"]);
        Assert.False(fit.Fits);
        string why = fit.Why("Npc_Hylia_Malon_Child");
        Assert.Contains("2 that Npc_Hylia_Malon_Child's animations move (Ph_HairBack_1, Ph_Pred_Ankle_L)", why);
        Assert.Contains("1 that its components name (Ph_Skirt)", why);
        Assert.True(new ModelFit("Npc_Hylia_Malon_Adult", true, [], []).Fits);
        // (the tree has no skeleton: nothing to check, as Longshot lets a model through when the actor's own is not known)
        Assert.Null(ActorLooks.UsedBones(_dump, "Obj_Tree"));
        Assert.Equal(["Obj_Tree"], ActorLooks.Fitting(_dump, "Npc_Tree", ["Obj_Tree", "Enemy_Missing", "Npc_Tree"]));
        // (two names of one model file, as Kokiri 007's and 008's: only a colour can differ)
        Assert.True(ActorLooks.SameModel(_dump, "Obj_Tree", "Obj_Tree"));
        Assert.False(ActorLooks.SameModel(_dump, "Obj_Tree", "Enemy_Missing"));
    }

    [Fact]
    public void AModelComesWithItsColourVariation()
    {
        // Npc_Kokiri_007_Child and _008 share one model and differ by a variation frame: modelOf alone changed nothing in
        // a game run (2026-12-19), so the frame goes with it, in the component and the row.
        var frame = new Dictionary<string, object> { ["ModelVariationAnims/0/Frame"] = 1.0 };
        string module = ActorChanges.Module([new ActorChange("Npc_Kokiri_008_Child", Model: "Npc_Kokiri_007_Child",
            Components: new Dictionary<string, IReadOnlyDictionary<string, object>> { ["ModelInfo"] = frame },
            Rows: new Dictionary<string, IReadOnlyDictionary<string, object>> { ["GameActorInfo"] = frame })]);
        Assert.Contains("changeActor({ actor: \"Npc_Kokiri_008_Child\", model: gameModel(\"Npc_Kokiri_007_Child\"), "
            + "components: { ModelInfo: { \"ModelVariationAnims/0/Frame\": 1 } }, "
            + "rows: { GameActorInfo: { \"ModelVariationAnims/0/Frame\": 1 } } });", module);
        // (an actor without a pack in the dump, as the synthetic tree: nothing to carry)
        var (components, rows, notes) = ActorLooks.Variation(_dump, "Npc_Tree", "Obj_Tree");
        Assert.Empty(components);
        Assert.Empty(rows);
        Assert.Empty(notes);
    }

    [Fact]
    public void OneChangeActorAnActorHoldsItsLookAndItsClips()
    {
        // Longshot takes one changeActor an actor a mod, so the Look section's and the clips' go into one call.
        string module = ActorChanges.Module([
            new ActorChange("Npc_Zz", Clips: ["anims/Npc_Zz.anim.bfres"]),
            new ActorChange("Npc_Zz", Model: "Enemy_Octorok"),
            new ActorChange("Animal_Cucco", Skin: [("Mt_Body_Alb", "skins/Animal_Cucco/Mt_Body_Alb.png")]),
        ]);
        Assert.Contains("import { changeActor, modelOf as gameModel } from \"longshot/content\";", module);
        Assert.Contains("changeActor({ actor: \"Npc_Zz\", model: gameModel(\"Enemy_Octorok\"), animations: [{ file: "
            + "\"anims/Npc_Zz.anim.bfres\", order: \"last\" }] });", module);
        Assert.Contains("changeActor({ actor: \"Animal_Cucco\", skin: { \"Mt_Body_Alb\": \"skins/Animal_Cucco/Mt_Body_Alb.png\" } });",
            module);
        Assert.Equal(2, module.Split("changeActor({").Length - 1);
        // (without a model, modelOf is not imported: the pickups' lines may import it under its own name)
        Assert.DoesNotContain("modelOf", ActorChanges.Module([new ActorChange("Npc_Zz", Clips: ["a.anim.bfres"])]));
        Assert.Equal("", ActorChanges.Module([new ActorChange("Npc_Zz")]));
    }
}
