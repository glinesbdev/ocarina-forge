using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticLink;

namespace OcarinaForge.Project.Tests;

/// <summary>Tunics of the author's own: what they do, the square they are in, the colour of their cloth, and what goes in the mod where Link does not wear them.</summary>
[Trait("Area", "Items")]
public sealed class OwnTunicTests : IDisposable
{
    const string Mod = "local/test", Goron = GearTunic.Goron, Zora = GearTunic.Zora, Red = "#a02040";

    readonly TempFolder _root = new("forge-own-tunic");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");

    public OwnTunicTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticGear.Write(dump);
        SyntheticLink.Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Make(string id, string from, params (string Key, JsonNode? Value)[] values)
    {
        OwnItems.Set(Project, id, OwnItems.From, from);
        foreach (var (key, value) in values) OwnItems.Set(Project, id, key, value);
    }

    ModBuild Export(params string[] heldUp)
    {
        var mod = new ModBuild(_dump, Project, Mod, current: true, [], []) { HeldUp = [.. heldUp] };
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name is "OwnItemPart" or "ShopPart" && part.Any(Project))) part.Add(mod);
        return mod;
    }

    static string Content(ModBuild mod) => Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == ModOverlay.ContentModule).Data);
    static string Line(ModBuild mod, string id, string word = "ownGear") => Content(mod).Split('\n').Single(line => line.StartsWith($"{word}({{ id: \"{id}\"", StringComparison.Ordinal));
    static string Named(string id, string from = Goron) => OwnItems.GameName(Mod, new OwnItem(id, from));
    static JsonObject Look(string key, JsonNode value) => new() { [key] = value };
    static (string, JsonNode?) Colour(string texture, string colour) => (GearEdits.ColoursKey, new JsonObject { [texture] = colour });
    static uint Word(string word) => Murmur3.Hash32(word);

    /// <summary>A conversation hands over the folded one that Link holds up, by a name the game's scene reads to its end.</summary>
    [Fact]
    public void AConversationHandsOverWhatLinkHoldsUp()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump2"));
        SyntheticActors.Write(dump);
        SyntheticTalks.Add(dump);
        SyntheticGear.Write(dump);
        SyntheticLink.Write(dump);
        string[] ids = ["Ember", "TwentyFourLettersInAWord"];
        foreach (string id in ids) Make(id, Goron);
        OwnTalks.Save(Project, "Gift", new OwnTalk { Steps = [.. ids.Select((id, i) => new TalkStep { Id = i + 1, Do = TalkDo.Give, Item = ":" + id })] });
        var mod = new ModBuild(DumpFolder.Open(dump), Project, Mod, current: true, [], []);
        new OwnTalkExport().Add(mod);
        Assert.Equal(ids, mod.HeldUp);
        string all = string.Join("\n", mod.Files.Where(file => file.Path.Contains("/EventFlow/", StringComparison.Ordinal))
            .Select(file => Encoding.Latin1.GetString(file.Path.EndsWith(".zs", StringComparison.Ordinal) ? ZstdFrames.Decompress(file.Data, null) : file.Data)));
        foreach (string id in ids)
        {
            string held = GearHeld.Name(mod.Dump, Project, Mod, new OwnItem(id, Goron))!;
            Assert.True(held.Length <= HandedItems.LongestName, held);
            Assert.Contains(held, all);
            Assert.DoesNotContain(Named(id), all);
        }
    }

    [Fact]
    public void TheGamesTwoSayWhatOneMadeFromThemDoes()
    {
        Assert.Equal(GearFacter.All, GearFacter.Donors(_dump));
        var (goron, zora) = (GearFacter.Read(_dump, Goron)!, GearFacter.Read(_dump, Zora)!);
        Assert.Equal((GearKind.Tunic, true, false, 2), (goron.Kind, goron.Grown, goron.Young, goron.Places));
        Assert.Equal("It keeps out the heat. A Like Like can take it.", goron.Does);
        Assert.Equal("Link can breathe under water in it. A Like Like can take it.", zora.Does);
        // (what the real files have for the words)
        Assert.Equal((1581780603u, 4201471685u, 4203889317u), (Word("HeatResistant"), Word("UnderwaterBreathing"), Word("CanEat")));
        Assert.Equal((null, GearKind.Tunic), (OwnItemFacter.Read(_dump, Goron).Problem, OwnItemFacter.Read(_dump, Goron).Gear));
        Assert.Contains("a tunic from the Goron Tunic or the Zora Tunic", OwnItemFacter.Read(_dump, SyntheticItems.Shield).Problem);
    }

    [Fact]
    public void OneLikeTheGamesSaysNothingElse()
    {
        Make("Ember", Goron);
        var mod = Export();
        Assert.Equal($"ownGear({{ id: \"Ember\", from: \"{Goron}\", name: \"Ember\" }});", Line(mod, "Ember"));
        Assert.Contains($"{{ op: \"add\", path: \"EquipmentArray/{GoronAt}/Actor/-\", value: {{ ActorShort: \"{Named("Ember")}\", IsUsableAdult: true }} }}", Content(mod));
        Assert.Contains(mod.Warnings, warning => warning.StartsWith("Ember: Grown-up Link has it in the square of the", StringComparison.Ordinal) && warning.EndsWith("this one is not shown.", StringComparison.Ordinal));
        Assert.DoesNotContain(mod.Warnings, warning => warning.StartsWith("Preview", StringComparison.Ordinal));
    }

    /// <summary>The list in the game's file keeps the length it has: an entry put in would be another kind of number than the game reads.</summary>
    [Theory]
    [InlineData(Goron, true, false, true, null, null, null)]
    [InlineData(Zora, true, true, false, "HeatResistant,UnderwaterBreathing", "HeatResistant", "a tunic that a Like Like leaves to him")]
    [InlineData(Goron, false, true, null, "UnderwaterBreathing,CanEat", "UnderwaterBreathing", null)]
    [InlineData(Goron, null, null, false, "HeatResistant,HeatResistant", "HeatResistant", "a tunic that a Like Like leaves to him")]
    [InlineData(Goron, false, null, null, "CanEat,CanEat", "None", "a tunic that only dresses him")]
    [InlineData(Zora, true, null, null, "HeatResistant,UnderwaterBreathing", "HeatResistant", "a tunic that a Like Like leaves to him")]
    public void TheThreeBoxesAreWhatTheTunicDoes(string from, bool? heat, bool? water, bool? eaten, string? list, string? row, string? unseen)
    {
        Make("Ember", from);
        foreach (var (effect, value) in GearTunic.Effects.Zip(new[] { heat, water, eaten }))
            if (value is { } so) OwnItems.Set(Project, "Ember", effect.Key, so);
        var mod = Export();
        string line = Line(mod, "Ember");
        if (list is null) Assert.DoesNotContain("ArmorRef", line);
        else
        {
            string[] words = list.Split(',');
            Assert.Contains($"ArmorRef: {{ \"ArmorEffect/0\": {Word(words[0])}, \"ArmorEffect/1\": {Word(words[1])} }}", line);
            Assert.Contains($"pouch: {{ ArmorEffectType: \"{row}\" }}", line);
        }
        Assert.Equal(unseen is null ? [] : [$"Preview: Ember: {unseen} was not seen in the game yet."], mod.Warnings.Where(warning => warning.StartsWith("Preview", StringComparison.Ordinal)));
        bool all = (heat, water, eaten) is (true, null, null);
        Assert.Equal(all, mod.Warnings.Any(warning => warning.Contains("a Like Like leaves this one to him", StringComparison.Ordinal)));
    }

    [Fact]
    public void OneThatDoesNothingHasAnEmptyList()
    {
        Make("Ember", Goron, ("keepsOutHeat", false), ("likeLikeTakesIt", false));
        string line = Line(Export(), "Ember");
        Assert.Contains("ArmorRef: { \"ArmorEffect\": [] }", line);
        Assert.Contains("ArmorEffectType: \"None\"", line);
    }

    /// <summary>A square shows the first thing in it that he has: each of the two ways hides one of them from him.</summary>
    [Fact]
    public void OneIsBeforeTheGamesOrAfterIt()
    {
        Make("Ash", Goron, (GearEdits.BeforeKey, true));
        Make("Ember", Goron, (GearEdits.BeforeKey, true));
        Make("Smoke", Goron, (GearEdits.SquareKey, Zora));
        // (a sword as well, where the game has something of his)
        Make("Leaf", SyntheticGear.Kokiri, (GearEdits.BeforeKey, true), (GearEdits.SquareKey, SyntheticGear.Kokiri));
        Make("Oak", SyntheticGear.Kokiri, (GearEdits.BeforeKey, true));
        var mod = Export();
        string content = Content(mod);
        string Entry(string id, int at, string where, string from = Goron, string who = "IsUsableAdult") => $"{{ op: \"add\", path: \"EquipmentArray/{at}/Actor/{where}\", value: {{ ActorShort: \"{Named(id, from)}\", {who}: true }} }}";
        Assert.Contains(Entry("Ash", GoronAt, "0"), content);
        Assert.Contains(Entry("Smoke", ZoraAt, "-"), content);
        Assert.Contains(Entry("Leaf", SyntheticGear.KokiriAt, "0", SyntheticGear.Kokiri, "IsUsableChild"), content);
        Assert.Contains(Entry("Oak", SyntheticGear.MasterAt, "-", SyntheticGear.Kokiri, "IsUsableChild"), content);
        // The last one put in front is the first of them.
        Assert.True(content.IndexOf(Entry("Ember", GoronAt, "0"), StringComparison.Ordinal) < content.IndexOf(Entry("Ash", GoronAt, "0"), StringComparison.Ordinal));
        Assert.Contains(mod.Warnings, warning => warning.StartsWith("Ash, Ember are in one square", StringComparison.Ordinal));
        Assert.Contains(mod.Warnings, warning => warning.StartsWith("Ash: Grown-up Link has it in the square of the", StringComparison.Ordinal) && warning.EndsWith("is not shown there.", StringComparison.Ordinal));
        Assert.DoesNotContain(mod.Warnings, warning => warning.StartsWith("Preview", StringComparison.Ordinal));
    }

    [Fact]
    public void ItsClothHasTheColourWhereverItIsSeen()
    {
        Make("Ember", Goron, Colour(GoronCloth, Red), (OwnItemEdits.BuyPriceKey, 50));
        Shops.Set(Project, SyntheticItems.Keeper, 0, Shops.Item, ":Ember");
        var mod = Export("Ember");
        string skin = $"skin: {{ \"{GoronCloth}\": \"skins/Ember/{GoronCloth}.png\" }}";
        Assert.Contains(skin, Line(mod, "Ember"));
        Assert.Equal(ClothPicture.Png(ClothPicture.Parse(Red)!.Value, ClothPicture.OfTunic), mod.Files.Single(file => file.Path == $"skins/Ember/{GoronCloth}.png").Data);
        // What he holds up and what stands in the shop is the folded one, painted.
        string held = Line(mod, "HeldEmber", "heldGear");
        Assert.Contains("from: \"Obj_Armor_Goron\", " + skin, held);
        Assert.Contains($"gameParams: {{ PlayerEquipmentActor: {{ set: {{ Adult: \"Work/Actor/{Named("Ember")}.engine__actor__ActorParam.gyml\" }} }} }}", held);
        Assert.DoesNotContain("ChildEquipment", held);
        string content = Content(mod);
        Assert.Contains("model: shopModel(\"Obj_Armor_Goron\")", content);
        Assert.Contains(skin, content[content.IndexOf("shopActor({", StringComparison.Ordinal)..]);

        var drops = new OwnItemDrops(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null));
        var pickup = drops.Pickup(":Ember")!;
        string ground = GroundPickups.Module([pickup]);
        Assert.Contains($"item({{ id: \"PickupBaseEmber\", from: \"{GroundPickups.Template}\", model: modelOf(\"Obj_Armor_Goron\") }});", ground);
        Assert.Contains($"from: \"Obj_{GroundPickups.Word(Mod)}_PickupBaseEmber\",\n  {skin}", ground);
        var files = new List<(string Path, byte[] Data)>();
        GearCloth.With(files, 0, [pickup.Painted?.Cloth, pickup.Painted?.Cloth]);
        Assert.Equal([$"skins/Ember/{GoronCloth}.png"], files.Select(file => file.Path));
    }

    /// <summary>The one that lies has not all the pictures of the one he wears, and is the game's own where nothing of its look is the author's.</summary>
    [Fact]
    public void OnlyWhatTheFoldedOneHasIsPaintedOnIt()
    {
        string png = Path.Combine(_root.Path, "mine.png");
        File.WriteAllBytes(png, PngImage.Plain(4, 5, 6));
        Make("Ember", Goron);
        Directory.CreateDirectory(OwnItemEdits.Pictures(Project, "Ember"));
        File.Copy(png, Path.Combine(OwnItemEdits.Pictures(Project, "Ember"), "a.png"));
        OwnItems.Set(Project, "Ember", OwnItemEdits.LookKey, Look("skin", new JsonObject { [Inner] = "a.png" }));
        Make("Plain", Goron);
        var mod = Export("Ember", "Plain");
        Assert.Contains($"skin: {{ \"{Inner}\": ", Line(mod, "Ember"));
        Assert.DoesNotContain("skin", Line(mod, "HeldEmber", "heldGear"));
        Assert.Contains("from: \"Obj_Armor_Goron\", components", Line(mod, "HeldPlain", "heldGear"));
        var pickup = new OwnItemDrops(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null)).Pickup(":Plain")!;
        Assert.Null(pickup.Painted);
        Assert.Contains("model: modelOf(\"Obj_Armor_Goron\")", GroundPickups.Module([pickup]));
    }

    /// <summary>A model of the game's or the author's pictures: Longshot takes one of them for an item.</summary>
    [Fact]
    public void WithTheOtherOnesLookItHidesWhatThatOneHides()
    {
        Make("Ember", Goron, Colour(GoronCloth, Red), (OwnItemEdits.LookKey, Look("model", Zora)));
        Make("Odd", Goron, (OwnItemEdits.LookKey, Look("model", SyntheticGear.Deku)));
        var mod = Export("Ember");
        string line = Line(mod, "Ember");
        Assert.Contains($"model: ownGearModelOf(\"{Zora}\")", line);
        Assert.Contains("ArmorRef: { \"HiddenMaterialGroupList/0/GroupName\": \"G_Zora_Glove\", \"HiddenMaterialGroupList/1/GroupName\": \"G_Zora_Boots\" }", line);
        Assert.DoesNotContain(mod.Files, file => file.Path.StartsWith("skins/", StringComparison.Ordinal));
        Assert.Contains("from: \"Obj_Armor_Zora\", components", Line(mod, "HeldEmber", "heldGear"));
        Assert.Contains(mod.Warnings, warning => warning.Contains($"{SyntheticGear.Deku} is no tunic", StringComparison.Ordinal));
        // (the colour stays in the file for when the look is its own again)
        Assert.Equal(Red, GearEdits.Read(Project, "Ember").Colours[GoronCloth]);
    }

    [Fact]
    public void AColourAndAPictureTakeEachOthersPlace()
    {
        Make("Ember", Goron);
        string png = Path.Combine(_root.Path, "mine.png");
        File.WriteAllBytes(png, PngImage.Plain(4, 5, 6));
        GearTunic.SetColour(Project, "Ember", GoronCloth, Red);
        GearTunic.SetPicture(Project, "Ember", GoronCloth, png, fromGame: false);
        Assert.Empty(GearEdits.Read(Project, "Ember").Colours);
        Assert.Equal([GoronCloth], OwnItemEdits.Read(Project, "Ember").Look.Skin.Keys);
        GearTunic.SetColour(Project, "Ember", GoronCloth, "#102030");
        Assert.Empty(OwnItemEdits.Read(Project, "Ember").Look.Skin);
        Assert.Equal("#102030", GearEdits.Read(Project, "Ember").Colours[GoronCloth]);
        GearTunic.SetColour(Project, "Ember", GoronCloth, null);
        Assert.DoesNotContain(GearEdits.ColoursKey, File.ReadAllText(OwnItems.Disk(Project, "Ember", OwnItems.File)));
    }

    [Fact]
    public void WhatIsWrongInAFileIsSaidAndLeftOut()
    {
        Make("Ember", Goron, (GearEdits.ColoursKey, new JsonObject { [GoronCloth] = "red", ["Mt_None_Alb"] = Red }), ("keepsOutHeat", "yes"), (GearEdits.BeforeKey, 3));
        var mod = Export();
        foreach (string what in new[] { $"the colour of {GoronCloth} is none such as", "the colour of Mt_None_Alb is left out", "\"keepsOutHeat\"", "\"before\"" })
            Assert.Contains(mod.Warnings, warning => warning.Contains(what, StringComparison.Ordinal));
        Assert.Equal($"ownGear({{ id: \"Ember\", from: \"{Goron}\", name: \"Ember\" }});", Line(mod, "Ember"));
    }

    /// <summary>The game's shops have its two under names of their own.</summary>
    [Fact]
    public void TheGamesOwnIsSoldAsTheGameSellsIt()
    {
        string problem = ShopExport.Problem(_dump, Project, Goron, new ShopChange(Goron, 5, null, null), [])!;
        Assert.Contains("the game's shops sell it as Shop_Armor_Goron", problem);
        Assert.Null(ShopExport.Problem(_dump, Project, "Shop_Armor_Goron", new ShopChange("Shop_Armor_Goron", 5, null, null), []));
    }

    [Fact]
    public void AMakersIconHasTheColourOfItsCloth()
    {
        byte[] one = TunicIcon.Rgba(ClothPicture.Parse(Red)!.Value), two = TunicIcon.Rgba(ClothPicture.Parse("#2040a0")!.Value);
        Assert.Equal(TunicIcon.Side * TunicIcon.Side * 4, one.Length);
        Assert.Equal(one, TunicIcon.Rgba(ClothPicture.Parse(Red)!.Value));
        // Its corners are clear, and its middle is the cloth.
        int middle = (TunicIcon.Side / 2 * TunicIcon.Side + TunicIcon.Side / 2 + TunicIcon.Side / 16) * 4;
        Assert.Equal((0, 255), (one[3], one[middle + 3]));
        Assert.True(one[middle] > one[middle + 2] && two[middle + 2] > two[middle]);
    }

    /// <summary>A rule asks for one, gives it, and takes it off. Putting it on is left to the player, as Longshot puts on only the game's.</summary>
    [LongshotFact]
    public void ARuleAsksForOneAndTakesItOff()
    {
        ManifestStore.SaveRequest(Project, new ProjectRequest { Dump = _dump.Root });
        Make("Ember", Goron);
        Make("Leaf", SyntheticGear.Kokiri);
        var gear = BlockProject.GearIn(Project);
        Assert.Equal([(":Ember", "your own tunic")], Blocks.OwnGear("link:tunic", gear).Select(item => (item.Name, item.Note)));
        Assert.Contains(":Ember", Blocks.OwnGear("equipment:now", gear).Select(item => item.Name));
        static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
        static BlockAction Tunic(string item, string op) => new("equip", "tunic", item, "", op);
        string Only(BlockRow row) => Assert.Single(Blocks.Save(Project, [row]).Code.Problems[0]);
        Assert.Contains("Ember is a tunic of yours, and this names a sword", Only(When("saved", "", Blocks.Log("x")) with { And = [new("link:sword", "", "eq", ":Ember")] }));
        Assert.Contains("Ember is your own, and a rule puts on only the game's own", Only(When("saved", "", Tunic(":Ember", "wear"))));
        var sync = Blocks.Save(Project,
        [
            When("equipment", ":Ember", Blocks.Log("in Ember")), When("flag", "Ask", Blocks.Log("has {link:tunic:name}")) with { And = [new("link:tunic", "", "eq", ":Ember")] },
            When("flag", "Give", Tunic(":Ember", "give")), When("flag", "Off", Tunic("", "off")), When("flag", "Zora", Tunic(Zora, "give")),
        ]);
        Assert.Empty(sync.Code.Problems.SelectMany(said => said));
        Assert.Contains("while Link has the Goron or the Zora Tunic too", Assert.Single(Blocks.TunicNotes(When("saved", "", Tunic("", "off")), gear)));
        Assert.DoesNotContain("clearTunic", Blocks.Compile([When("saved", "", Tunic("", "off"))], [], BlockProject.None).Helpers);
        string ember = OwnItems.GameName("local/test", OwnItems.Read(Project, "Ember"));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            import * as items from "longshot/items";
            export default {
              "a tunic of the mod's own": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field", { age: "adult" }).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                for (const flag of ["Ask", "Give", "Off", "Zora"]) game.setFlag(flag, 0, { kind: "int" });
                await game.frames(5);
                const said = async (what) => {
                  const from = game.logs.length;
                  await what();
                  await game.frames(200);
                  return game.logs.slice(from).map((l) => l.text).join("; ");
                };
                const ask = (flag) => () => game.setFlag(flag, 1, { kind: "int" });
                assert.equal(await said(ask("Give")), "{{ember}} is a mod's own, which Link puts on himself in the + menu.");
                assert.equal(items.held("{{ember}}"), 1);
                assert.equal(await said(() => game.setEquipment("tunic", "{{ember}}")), "in Ember");
                // (the fake game knows no name of it: what its file is called)
                assert.equal(await said(ask("Ask")), "has {{ember}}");
                // Longshot clears the slot only of the game's own, so one of those goes on first.
                assert.equal(await said(ask("Off")), "Link's tunic was not taken off.");
                assert.equal(game.flag("PlayerStatus.EquipArmor"), "{{ember}}");
                await said(ask("Zora"));
                assert.equal(game.flag("PlayerStatus.EquipArmor"), "{{Zora}}");
                game.setEquipment("tunic", "{{ember}}");
                await said(() => game.setFlag("Off", 0, { kind: "int" }));
                assert.equal(await said(ask("Off")), "");
                assert.equal(game.flag("PlayerStatus.EquipArmor") || "Armor_Adult_Normal", "Armor_Adult_Normal");
              } },
            };
            """, $$"""
            import { item } from "longshot/content";
            item({ id: "Ember", from: "{{Goron}}", name: "Ember", slot: { with: "{{Goron}}" } });

            """);
    }

    [LongshotFact]
    public void LongshotTakesTheModule()
    {
        Make("Ash", Goron, Colour(GoronCloth, Red), (GearEdits.BeforeKey, true));
        Make("Ember", Zora, Colour(ZoraCloth, "#f0d020"), ("keepsOutHeat", true));
        Make("Smoke", Goron, ("keepsOutHeat", false), ("likeLikeTakesIt", false), (GearEdits.SquareKey, Zora), (OwnItemEdits.LookKey, Look("model", Zora)));
        Shops.Set(Project, SyntheticItems.Keeper, 0, Shops.Item, ":Ash");
        var mod = Export("Ash", "Ember", "Smoke");
        string folder = Path.Combine(_root.Path, "mod");
        mod.Files.Add((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", mod.Manifest)));
        foreach (var (path, data) in mod.Files)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        FakeGame.Test(LongshotFactAttribute.Program(), folder, Path.Combine(_root.Path, "cache"), "check");
    }
}
