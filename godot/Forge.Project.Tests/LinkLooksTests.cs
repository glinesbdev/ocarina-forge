using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticLink;

namespace OcarinaForge.Project.Tests;

/// <summary>How Link looks: the file the author keeps it in, the pictures made of colours, and which of his figures get what.</summary>
[Trait("Area", "Actors")]
public sealed class LinkLooksTests : IDisposable
{
    const string Red = "#a02040", Blue = "#2040a0";

    readonly TempFolder _root = new("forge-link-look");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");
    string Kept => File.ReadAllText(LinkLooks.Disk(Project));

    public LinkLooksTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticGear.Write(dump);
        SyntheticLink.Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    string Png(byte r = 4)
    {
        string png = Path.Combine(_root.Path, $"mine{r}.png");
        File.WriteAllBytes(png, PngImage.Plain(r, 5, 6));
        return png;
    }

    void Put(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LinkLooks.Disk(Project))!);
        File.WriteAllText(LinkLooks.Disk(Project), text);
    }

    (List<(string Path, byte[] Data)> Files, List<ActorChange> Changes, List<string> Warnings) Export()
    {
        var warnings = new List<string>();
        var (files, changes) = LinkLooks.Collect(_dump, Project, warnings);
        return (files, changes, warnings);
    }

    static string Said(IEnumerable<ActorChange> changes) => string.Join("; ", changes.Select(change => $"{change.Actor}: {change.Model ?? string.Join(", ", change.Skin!.Select(picture => $"{picture.Texture}={picture.File}"))}"));

    [Theory]
    [InlineData(Red, ClothPicture.OfLink)]
    [InlineData("#fff8f0", ClothPicture.OfTunic)]
    [InlineData("#000000", ClothPicture.OfTunic)]
    public void AColourIsAPictureOfClothWithThatColourForItsMean(string colour, byte alpha)
    {
        var (r, g, b) = ClothPicture.Parse(colour)!.Value;
        byte[] rgba = ClothPicture.Rgba((r, g, b), alpha);
        Assert.Equal(512 * 512 * 4, rgba.Length);
        foreach (var (channel, at) in new[] { (r, 0), (g, 1), (b, 2) })
            Assert.InRange(rgba.Where((_, index) => index % 4 == at).Average(value => value), channel - 0.6, channel + 0.6);
        Assert.All(rgba.Where((_, index) => index % 4 == 3), value => Assert.Equal(alpha, value));
        // (the same file each time, and no plain sheet where the colour has room for a weave)
        Assert.Equal(ClothPicture.Png((r, g, b), alpha), ClothPicture.Png((r, g, b), alpha));
        if (colour == Red) Assert.True(rgba.Where((_, index) => index % 4 == 0).Distinct().Count() > 10);
    }

    [Theory]
    [InlineData("#a02040", true)]
    [InlineData("a02040", false)]
    [InlineData("#a0204", false)]
    [InlineData("#a02g40", false)]
    [InlineData("#-02040", false)]
    [InlineData(null, false)]
    public void AColourIsSixDigits(string? text, bool good) => Assert.Equal(good, ClothPicture.Parse(text) is not null);

    [Fact]
    public void AFileIsMadeOnceAndSaysNothingAtFirst()
    {
        Assert.False(LinkLooks.Any(Project));
        Assert.True(LinkLooks.Create(Project));
        Assert.Equal("{}\n", Kept);
        Assert.False(LinkLooks.Any(Project));
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        Assert.False(LinkLooks.Create(Project));
        Assert.Contains(Red, Kept);
        Assert.Empty(ActorLooks.Actors(Project));
        // (back as in the game, the file is still the author's)
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, null);
        Assert.Equal("{}\n", Kept);
    }

    [Fact]
    public void AColourAndAPictureTakeEachOthersPlace()
    {
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        LinkLooks.SetPicture(Project, LinkLooks.Young, Cloth, Png(), fromGame: true);
        var look = LinkLooks.Of(Project, LinkLooks.Young);
        Assert.Empty(look.Colours);
        Assert.Equal((1, 1), (look.Skin.Count, look.FromGame.Count));
        Assert.True(File.Exists(Path.Combine(Project, "looks", "Link", "young", $"{Cloth}.png")));
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Blue);
        look = LinkLooks.Of(Project, LinkLooks.Young);
        Assert.Equal((Blue, 0, 0), (look.Colours[Cloth], look.Skin.Count, look.FromGame.Count));
        LinkLooks.SetPicture(Project, LinkLooks.Young, Cloth, Png(9), fromGame: false);
        LinkLooks.DropPicture(Project, LinkLooks.Young, Cloth);
        Assert.Equal("{}\n", Kept);
    }

    [Fact]
    public void EachOfHisFiguresGetsWhatItsModelHas()
    {
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        LinkLooks.SetColour(Project, LinkLooks.Young, Dark, Blue);
        LinkLooks.SetColour(Project, LinkLooks.Grown, Cloth, Blue);
        LinkLooks.SetPicture(Project, LinkLooks.Grown, Hair, Png(), fromGame: false);
        LinkLooks.SetColour(Project, LinkLooks.Goron, GoronCloth, Red);
        LinkLooks.SetPicture(Project, LinkLooks.Goron, Inner, Png(), fromGame: false);
        var (files, changes, warnings) = Export();
        string young = $"{Cloth}=skins/Link/young/{Cloth}.png, {Dark}=skins/Link/young/{Dark}.png", grown = $"{Cloth}=skins/Link/grownUp/{Cloth}.png, {Hair}=skins/Link/grownUp/{Hair}.png";
        Assert.Equal($"Dm_Obj_ChildHat_A_01: {Dark}=skins/Link/young/{Dark}.png; Dm_Player_Child_Op: {young}; Player_Child: {young}; PouchPlayer_Child: {young}; "
            + $"Player_Adult: {grown}; Player_Base: {grown}; PouchPlayer_Adult: {grown}; "
            + $"Armor_Adult_Goron: {GoronCloth}=skins/Link/goronTunic/{GoronCloth}.png, {Inner}=skins/Link/goronTunic/{Inner}.png; "
            + $"Obj_Armor_Goron: {GoronCloth}=skins/Link/goronTunic/{GoronCloth}.png; Shop_Armor_Goron: {GoronCloth}=skins/Link/goronTunic/{GoronCloth}.png", Said(changes));
        Assert.Equal(6, files.Count);
        Assert.Equal(files.Count, files.Select(file => file.Path).Distinct().Count());
        byte[] Data(string path) => files.Single(file => file.Path == path).Data;
        Assert.Equal(ClothPicture.Png(ClothPicture.Parse(Red)!.Value, 224), Data($"skins/Link/young/{Cloth}.png"));
        Assert.Equal(ClothPicture.Png(ClothPicture.Parse(Red)!.Value, 255), Data($"skins/Link/goronTunic/{GoronCloth}.png"));
        Assert.Equal(File.ReadAllBytes(Png()), Data($"skins/Link/grownUp/{Hair}.png"));
        Assert.DoesNotContain(warnings, warning => warning.Contains("left out", StringComparison.Ordinal));
    }

    /// <summary>Longshot takes one change an actor a mod, so a clip of the same figure is in the same call.</summary>
    [Fact]
    public void HisLookAndHisClipsAreOneChange()
    {
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        string module = ActorChanges.Module(Export().Changes.Append(new ActorChange("Player_Child", Clips: ["anims/Player_Child.anim.bfres"])));
        string line = Assert.Single(module.Split('\n'), line => line.Contains("actor: \"Player_Child\"", StringComparison.Ordinal));
        Assert.Contains($"skin: {{ \"{Cloth}\": \"skins/Link/young/{Cloth}.png\" }}", line);
        Assert.Contains("anims/Player_Child.anim.bfres", line);
    }

    /// <summary>The figures that are played are made from another of his, which is changed too: each keeps the change that was seen in the game.</summary>
    [Fact]
    public void HisFiguresAreLeftToLongshotThoughOneIsMadeFromAnother()
    {
        LinkLooks.SetColour(Project, LinkLooks.Grown, Cloth, Red);
        var (files, changes, warnings) = Export();
        Assert.Contains("Player_Adult", ActorFamily.Holders(_dump)["Player_Base"]);
        var (settled, more) = ActorFamily.Settle(_dump, changes, warnings, files, "me/mod", LinkLooks.Changed(_dump, Project));
        Assert.Equal(Said(changes.OrderBy(change => change.Actor, StringComparer.Ordinal)), Said(settled.OrderBy(change => change.Actor, StringComparer.Ordinal)));
        Assert.Empty(more);
        Assert.Equal($"skins/Link/grownUp/{Cloth}.png", Assert.Single(files).Path);
        // (so is another model, which any other actor whose files others hold gets in copies)
        LinkLooks.SetModel(Project, LinkLooks.Grown, "Player_Adult_Dark");
        (files, changes, warnings) = Export();
        string? Model(IReadOnlySet<string>? alone) => ActorFamily.Settle(_dump, changes, warnings, files, "me/mod", alone).Changes.SingleOrDefault(change => change.Actor == "Player_Base")?.Model;
        Assert.Equal(("Player_Adult_Dark", null), (Model(LinkLooks.Changed(_dump, Project)), Model(null)));
    }

    [Fact]
    public void AnotherModelHidesHisColoursAndKeepsThem()
    {
        LinkLooks.SetColour(Project, LinkLooks.Grown, Cloth, Red);
        LinkLooks.SetModel(Project, LinkLooks.Grown, "Player_Adult_Dark");
        var (files, changes, warnings) = Export();
        Assert.Empty(files);
        Assert.Equal("Player_Adult: Player_Adult_Dark; Player_Base: Player_Adult_Dark; PouchPlayer_Adult: Player_Adult_Dark", Said(changes));
        Assert.Contains(warnings, warning => warning.EndsWith("so his colours and pictures are left out. They stay in the file.", StringComparison.Ordinal));
        Assert.Equal(Red, LinkLooks.Of(Project, LinkLooks.Grown).Colours[Cloth]);
        Assert.Throws<InvalidOperationException>(() => LinkLooks.SetModel(Project, LinkLooks.Young, "Player_Adult_Dark"));
        // (a model without his bones takes nothing else with it)
        LinkLooks.SetModel(Project, LinkLooks.Grown, "Nobody_Zz");
        (_, changes, warnings) = Export();
        Assert.Empty(changes);
        Assert.Contains(warnings, warning => warning.Contains("Player_Adult keeps its look", StringComparison.Ordinal));
    }

    [Fact]
    public void TheModelsHeCanHaveAreFoundOnceAndKept()
    {
        var found = Assert.Single(LinkLooks.Wearable(_dump, LinkLooks.Grown, Project));
        Assert.Equal(("Player_Adult_Dark", "Player_Adult_Dark"), (found.Model, found.Actor));
        Assert.Contains("Player_Adult_Dark", File.ReadAllText(Path.Combine(Project, ".ocarina", "link-models.json")));
        Assert.Empty(LinkLooks.Wearable(_dump, LinkLooks.Young, Project));
    }

    [Fact]
    public void WhatIsWrongInTheFileIsSaidAndLeftOut()
    {
        Put($$"""
            { "old": {}, "young": { "model": "Player_Adult_Dark", "colours": { "{{Cloth}}": "red", "Mt_None_Alb": "{{Red}}", "{{Dark}}": "{{Blue}}" },
              "skin": { "{{Cloth}}": "../{{Cloth}}.png", "{{Dark}}": "gone.png", "Mt_Zz_Alb": "a.png" } }, "grownUp": 3, }
            """);
        var (files, changes, warnings) = Export();
        Assert.Empty(changes);
        Assert.Empty(files);
        foreach (string what in new[] { "nothing of Link's is called old", "Young Link cannot have another model", $"the colour of {Cloth} is none such as", "the colour of Mt_None_Alb is left out", $"the picture of {Cloth} names no file",
            "gone.png: the file is not there", "Mt_Zz_Alb is left out: Young Link's model has no texture of that name", $"{Dark} has a picture and a colour", "grownUp says nothing" })
            Assert.Contains(warnings, warning => warning.Contains(what, StringComparison.Ordinal));
        Put("{ no");
        Assert.True(LinkLooks.Any(Project));
        Assert.Contains("could not be read", Assert.Single(Export().Warnings));
        Assert.Throws<InvalidDataException>(() => LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red));
        Assert.Equal("{ no", Kept);
    }

    [Fact]
    public void TheGamesPictureAsItWasSavedIsLeftOut()
    {
        LinkLooks.SetPicture(Project, LinkLooks.Young, Cloth, Png(), fromGame: true);
        var (files, changes, warnings) = Export();
        Assert.Empty(files);
        Assert.Empty(changes);
        Assert.Contains(warnings, warning => warning.Contains("unchanged", StringComparison.Ordinal));
        File.Copy(Png(9), Path.Combine(Project, "looks", "Link", "young", $"{Cloth}.png"), overwrite: true);
        (files, _, warnings) = Export();
        Assert.Single(files);
        Assert.Contains(warnings, warning => warning.EndsWith("do not share this mod.", StringComparison.Ordinal));
    }

    /// <summary>A look from the Character tab for one of his figures gives way to this file, and only for what this file changes.</summary>
    [Fact]
    public void ThisFileWinsOverALookOfOneOfHisFigures()
    {
        ActorLooks.SetSkin(Project, "Player_Child", Cloth, Png());
        ActorLooks.SetSkin(Project, "Player_Adult", Cloth, Png());
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        var mod = new ModBuild(_dump, Project, "local/test", current: true, [], []);
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name is "LooksPart" or "LinkLookPart" && part.Any(Project))) part.Add(mod);
        Assert.Equal(["Player_Adult", "Dm_Player_Child_Op", "Player_Child", "PouchPlayer_Child"], mod.Actors.Select(change => change.Actor));
        Assert.Contains("looks/Player_Child.json is left out: looks/Link.json says how Player_Child looks.", mod.Warnings);
        Assert.DoesNotContain(mod.Files, file => file.Path.StartsWith("skins/Player_Child/", StringComparison.Ordinal));
    }

    [Fact]
    public void ItsFileIsReadOnlyUnderItsOwnName()
    {
        Assert.Equal(ModFileKind.LinkLook, ModFiles.Of("res://looks/Link.json")!.Kind);
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        Assert.Equal("How Link looks: Young Link not as in the game.", Assert.Single(ModFileSummary.Of(Project, ModFiles.Of(LinkLooks.Shown)!, _dump).Lines));
        File.Move(LinkLooks.Disk(Project), ActorLooks.File(Project, "Hero"));
        var outcome = ModFileChanges.Moved(Project, [(LinkLooks.Shown, "looks/Hero.json")], _dump);
        Assert.Contains("Forge reads how Link looks only from looks/Link.json", outcome.Said);
        Assert.Equal(LinkLooks.Shown, outcome.Back["looks/Hero.json"]);
    }

    [Theory]
    [InlineData("Mt_Hairs_Player_Adult_Alb", "Hair (Mt_Hairs_Player_Adult_Alb)")]
    [InlineData("Player_Child_Skin_Alb", "Skin (Player_Child_Skin_Alb)")]
    [InlineData("Mt_Cloth_Parts_Player_Child_Alb", "Trim (Mt_Cloth_Parts_Player_Child_Alb)")]
    [InlineData(Dark, $"Cloth of the shorts ({Dark})")]
    [InlineData("Mt_PantsParts_Player_Child_Alb", "Trim of the shorts (Mt_PantsParts_Player_Child_Alb)")]
    [InlineData("Zz_Alb", "Zz_Alb")]
    public void APicturesNameSaysWhatItIsOf(string texture, string row) => Assert.Equal(row, PictureWords.Row(texture));

    [LongshotFact]
    public void LongshotTakesTheModule()
    {
        LinkLooks.SetColour(Project, LinkLooks.Young, Cloth, Red);
        LinkLooks.SetColour(Project, LinkLooks.Zora, ZoraCloth, Red);
        LinkLooks.SetModel(Project, LinkLooks.Grown, "Player_Adult_Dark");
        var (files, changes, _) = Export();
        string folder = Path.Combine(_root.Path, "mod");
        var manifest = new ModManifest(Content: ModOverlay.ContentModule);
        files.Add((ModOverlay.ContentModule, System.Text.Encoding.UTF8.GetBytes(ActorChanges.Module(changes))));
        files.Add((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test", manifest)));
        foreach (var (path, data) in files)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        FakeGame.Test(LongshotFactAttribute.Program(), folder, Path.Combine(_root.Path, "cache"), "check");
    }
}
