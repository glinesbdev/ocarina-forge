using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>What an item of the author's own can have, where it can be named, and how the mod says it. Then the shops.</summary>
[Trait("Area", "Items")]
public sealed class OwnItemExportTests : IDisposable
{
    const string Mod = "local/test";

    readonly TempFolder _root = new("forge-own-item-export");
    readonly DumpFolder _dump;
    readonly List<string> _warnings = [];
    readonly List<(string Path, byte[] Data)> _files = [];

    static readonly float[] Zero = [0, 0, 0];

    string Project => Path.Combine(_root.Path, "project");

    public OwnItemExportTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Make(string id, string from, params (string Key, JsonNode? Value)[] values)
    {
        OwnItems.Set(Project, id, OwnItems.From, from);
        foreach (var (key, value) in values) OwnItems.Set(Project, id, key, value);
    }

    SortedDictionary<string, OwnItem> Usable() => OwnItemExport.Usable(_dump, Project, _warnings);
    string Module() => OwnItemExport.Module(_dump, Project, Mod, Usable(), _files, _warnings);
    ModBuild Export()
    {
        var mod = new ModBuild(_dump, Project, Mod, current: true, [], []);
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name is "OwnItemPart" or "ShopPart" && part.Any(Project))) part.Add(mod);
        return mod;
    }
    static string Named(string id, string from = Disc) => OwnItems.GameName(Mod, new OwnItem(id, from));

    [Fact]
    public void KnowsWhichItemsCanBeCopiedAndWhyOthersCannot()
    {
        var disc = OwnItemFacter.Read(_dump, Disc);
        Assert.Equal((null, "Flat thing", "It flies.", true, true, true), (disc.Problem, disc.Name, disc.Description, disc.OwnSquare, disc.GivesItself, disc.Seen));
        var seeds = OwnItemFacter.Read(_dump, Seeds);
        Assert.Equal((null, 7, 2, Bag, false, false), (seeds.Problem, seeds.BuyPrice, seeds.SellPrice, seeds.CarriedIn, seeds.GivesItself, seeds.Seen));
        Assert.Equal((20, false), (OwnItemFacter.Read(_dump, Bag).Carry, OwnItemFacter.Read(_dump, Bag).OwnSquare));
        // Only what Link uses can be used up: he has many stones too, and does nothing with them.
        Assert.Equal((false, true, false), (disc.UsedUp, seeds.UsedUp, OwnItemFacter.Read(_dump, Stone).UsedUp));
        Assert.Null(disc.CannotBeUsed);
        Assert.Contains("the game's own Seeds", seeds.CannotBeUsed);
        Assert.Contains("bottle", OwnItemFacter.Read(_dump, Bottle).Problem);
        Assert.Contains("a shield", OwnItemFacter.Read(_dump, Shield).Problem);
        Assert.Contains("no item Item_None", OwnItemFacter.Read(_dump, "Item_None").Problem);
        Assert.Equal([Disc, Seeds, Arrow, Light, Stone, Bag], OwnItemFacter.Donors(_dump));
        // An item goes in a square of its own page only, and not in the arrow's, which would never show it.
        Assert.Equal([Disc, Seeds, Light], OwnItemFacter.SquaresFor(_dump, Disc));
    }

    [Fact]
    public void KnowsWhenTheBagShowsAnItem()
    {
        (string Text, bool Hidden)? When(string from, string bag = "") => OwnItemFacter.WhenShown(_dump, from, bag);
        // The ages are those of the square it shares. One of its own is for both.
        Assert.Equal(($"Only young Link's bag shows it, as it does {Disc}.", false), When(Disc));
        Assert.Equal(($"Only grown-up Link's bag shows it, as it does {Stone}.", false), When(Stone));
        Assert.Null(When(Disc, Seeds));
        Assert.Null(When(Disc, OwnItemEdits.OwnSquare));
        Assert.Null(When(Seeds));
        // The game never looks for a mod's arrow in the arrow's square, and Quick Select asks for its own.
        Assert.True(When(Arrow) is ({ } nowhere, true) && nowhere.Contains("nowhere") && nowhere.Contains($"such as {Light}"));
        Assert.True(When(Arrow, OwnItemEdits.OwnSquare) is ({ } alone, true) && alone.Contains($"the game's own {Arrow} too"));
        Assert.True(When(Arrow, Light) is ({ } shown, false) && shown.Contains("page of the + menu"));
        // So a new one begins in a square that shows it, and not in that of the seeds, which Link has early.
        Assert.Equal((Light, "", ""), (OwnItemFacter.FirstBag(_dump, Arrow), OwnItemFacter.FirstBag(_dump, Disc), OwnItemFacter.FirstBag(_dump, Stone)));
        Assert.Equal((Light, Disc, null), (OwnItemFacter.SharedWith(_dump, Arrow, Light), OwnItemFacter.SharedWith(_dump, Disc, Arrow), OwnItemFacter.SharedWith(_dump, Disc, OwnItemEdits.OwnSquare)));
        Assert.Equal(Stone, OwnItemFacter.SharedWith(_dump, Stone, OwnItemEdits.OwnSquare));
    }

    [Fact]
    public void AnExportSaysWhatTheBagDoesNotShow()
    {
        Make("Shiny", Arrow);
        Make("Alone", Arrow, (OwnItemEdits.BagKey, OwnItemEdits.OwnSquare));
        Make("Shown", Arrow, (OwnItemEdits.BagKey, Light));
        Make("MoonDisc", Disc);
        Make("StarDisc", Disc);
        Make("SunDisc", Disc, (OwnItemEdits.BagKey, OwnItemEdits.OwnSquare));
        Make("Wrong", Seeds, (OwnItemEdits.BagKey, Arrow));
        var warnings = Export().Warnings;
        Assert.Single(warnings, warning => warning.StartsWith("Shiny: Link's bag shows it nowhere", StringComparison.Ordinal));
        Assert.Single(warnings, warning => warning.StartsWith("Alone: Link's bag shows it only while", StringComparison.Ordinal));
        Assert.DoesNotContain(warnings, warning => warning.StartsWith("Shown: ", StringComparison.Ordinal) || warning.StartsWith("SunDisc: ", StringComparison.Ordinal));
        Assert.Contains(warnings, warning => warning.Contains($"{Arrow} is not one of the game's items whose square it can be in"));
        // Two in one square: one at a time. What is shown nowhere is not counted.
        Assert.Equal($"MoonDisc, StarDisc are all in the square of {Disc}: Link's bag shows one of them at a time.", Assert.Single(warnings, warning => warning.Contains("at a time")));
    }

    [Fact]
    public void TheModSaysOnlyWhatIsDifferent()
    {
        Make("MoonDisc", Disc, (OwnItems.Name, "Moon \"M\" Disc"), (OwnItemEdits.DescriptionKey, "It {comes}\nback."));
        Make("Pebbles", Seeds, (OwnItemEdits.BuyPriceKey, 30), (OwnItemEdits.CarryKey, 9), (OwnItemEdits.BagKey, Disc));
        Make("StarDisc", Disc, (OwnItemEdits.BagKey, OwnItemEdits.OwnSquare));
        string[] lines = [.. Module().Split('\n').Where(line => line.StartsWith("ownItem(", StringComparison.Ordinal))];
        Assert.Equal(3, lines.Length);
        Assert.Equal($"ownItem({{ id: \"MoonDisc\", from: \"{Disc}\", name: \"Moon \\u0022M\\u0022 Disc\", description: \"It {{{{comes}}}}\\nback.\", slot: {{ with: \"{Disc}\" }}, "
            + $"components: {{ PouchContent: {{ \"PouchActor\": \"Work/Actor/{Named("MoonDisc")}.engine__actor__ActorParam.gyml\" }} }} }});", lines[0]);
        // Seeds are counted in a bag of Link's, which says how many he can carry.
        Assert.Equal($"ownItem({{ id: \"Pebbles\", from: \"{Seeds}\", name: \"Pebbles\", slot: {{ with: \"{Disc}\" }}, pouch: {{ BuyingPrice: 30 }} }});", lines[1]);
        Assert.Contains("how many Link can carry is left out", Assert.Single(_warnings));
        // (an older Longshot refuses a square of its own, and all of the module with it)
        Assert.Contains($"slot: ownItemHas(\"content.item.independentSlot\") ? {{ id: \"StarDisc\" }} : {{ with: \"{Disc}\" }}", lines[2]);
        // Its name is its id in words when it has none: an item without texts makes a chest wait for ever.
        Assert.Contains("name: \"Star Disc\"", lines[2]);
    }

    /// <summary>The game's card of how an item is used has the name and the words of the game's own, so a copy shows none.</summary>
    [Fact]
    public void ACopyIsNotExplainedAsTheGamesOwn()
    {
        Make("MoonDisc", Disc);
        Make("Glow", Light);
        Make("Spark", Light, ("whenUsed", "yours"), ("carry", 9));
        var lines = Module().Split('\n').Where(line => line.StartsWith("ownItem(", StringComparison.Ordinal)).ToDictionary(line => line.Split('"')[1]);
        Assert.DoesNotContain(OwnItemFacter.Card, lines["MoonDisc"]);
        Assert.Contains($"components: {{ PouchContent: {{ \"{OwnItemFacter.Card}\": false }} }}", lines["Glow"]);
        Assert.Contains($"{OwnItemFacter.Card}: false", lines["Spark"]);
        // What lies on the ground is a copy of an arrow the game explains.
        var drops = new OwnItemDrops(_dump, Project, Mod, Usable());
        Assert.Contains($"{OwnItemFacter.Card}: false", GroundPickups.Module([drops.Pickup(":MoonDisc")!]));
    }

    [Fact]
    public void TwoThingsOfOneNameAreNotBothInTheMod()
    {
        Make("Robin", Disc);
        OwnActors.Set(Project, "Robin", OwnActors.From, SyntheticActors.Wolf);
        Make("Flask", Bottle);
        Assert.Empty(Usable());
        Assert.Contains(_warnings, warning => warning.Contains("actors/Robin has the same name"));
        Assert.Contains(_warnings, warning => warning.Contains("Your item Flask is left out"));
        Assert.StartsWith("Robin", OwnItems.NewId(Project, "robin"));
        Assert.NotEqual("Robin", OwnItems.NewId(Project, "robin"));
    }

    [Fact]
    public void AChestHoldsItAndAPotDropsAPickupOfIt()
    {
        Make("MoonDisc", Disc);
        var additions = new Dictionary<string, List<PlacementAddition>>();
        var banks = new Dictionary<string, BankChanges> { [Bank] = new() };
        string at = $"{PlacementParameters.Key}/{DropContents.Actor}";
        banks[Bank].Values.Add(new ValueEdit(ChestHash, at, ValueChange.Set, ":MoonDisc"));
        banks[Bank].Values.Add(new ValueEdit(PotHash, at, ValueChange.Set, ":MoonDisc"));
        banks[Bank].Values.Add(new ValueEdit(KeeperHash, at, ValueChange.Set, ":Gone"));
        var drops = new OwnItemDrops(_dump, Project, Mod, Usable());
        var pickup = Assert.Single(GroundPickups.Replace(_dump, Mod, additions, banks, true, "", _warnings, own: drops));
        drops.Rename(additions, banks, null, _warnings);
        Assert.Equal([Named("MoonDisc"), OwnItemDrops.PickupName(Project, Mod, "MoonDisc")], banks[Bank].Values.Select(edit => (string)edit.Value!));
        Assert.Contains("has your item Gone, which is left out there: your project has no item Gone", Assert.Single(_warnings));
        Assert.Contains(Named("MoonDisc"), GroundPickups.Module([pickup]));
    }

    // ---- shops

    ShopPlan Plan() => ShopExport.Plan(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null), _warnings);
    string ShopModule() => ShopExport.Module(_dump, Plan(), Mod, (_, _) => false);

    [Fact]
    public void ReadsAShopAndItsShelves()
    {
        var shop = ShopFacter.Of(_dump, Keeper)!;
        Assert.Equal((Keeper, null, ""), (shop.Id, shop.Problem, shop.Parent));
        Assert.Equal([(Nuts, 10, -1), (Dear, 85, null), (Nuts, 10, 1)], shop.Goods.Select(good => (good.Offer, good.Price, good.Stock)));
        Assert.Equal((5, "Town_Open", "", true), (shop.Goods[1].Offset, shop.Goods[1].From, shop.Goods[1].Until, shop.Goods[1].Reduced));
        Assert.Equal([Keeper], ShopFacter.Variants(_dump, ShopFacter.Find(_dump, Early)!));
        Assert.Equal([Shelf, Shelf + 1, Shelf + 2], ShopFacter.Shelves(_dump).Where(shelf => shelf.Keeper == Keeper).Select(shelf => shelf.Hash));
        Assert.Null(ShopFacter.Of(_dump, SyntheticActors.Girl));
        Assert.Equal([ShopExport.Template, Dear, Nuts], ShopFacter.Offers(_dump));
    }

    [Fact]
    public void APriceAloneAndAStockAloneArePatchesOfTheList()
    {
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        Shops.Set(Project, Keeper, 1, Shops.Price, 90);
        Shops.Set(Project, Keeper, 1, Shops.Stock, 4);
        Shops.Set(Project, Keeper, 2, Shops.Stock, Shops.Always);
        string module = ShopModule();
        Assert.Empty(_warnings);
        Assert.Contains($"target: \"Component/ShopParam/{Keeper}.game__component__ShopParam.bgyml\"", module);
        // What the game's entry does not say is added: a set of it would be left out.
        Assert.Contains("{ op: \"add\", path: \"GoodsList/0/PriceOffset\", value: -7 }", module);
        Assert.Contains("{ op: \"set\", path: \"GoodsList/1/PriceOffset\", value: 10 }", module);
        Assert.Contains("{ op: \"set\", path: \"GoodsList/1/ConditionalPriceOffsetList\", value: [] }", module);
        Assert.Contains("{ op: \"add\", path: \"GoodsList/1/StockNum\", value: 4 }", module);
        Assert.Contains("{ op: \"set\", path: \"GoodsList/2/StockNum\", value: -1 }", module);
        Assert.DoesNotContain("/Actor", module);
        Assert.DoesNotContain("shopChange", module);
        Assert.Contains("import { patch as shopPatch } from \"longshot/content\";", module);
    }

    [Fact]
    public void OtherGoodsOfTheGameStandOnTheShelfInEveryMap()
    {
        Shops.Set(Project, Keeper, 1, Shops.Item, Nuts);
        string module = ShopModule();
        Assert.Contains($"path: \"GoodsList/1/Actor\", value: \"Work/Actor/{Nuts}.engine__actor__ActorParam.gyml\"", module);
        // The other goods' own price: what this shop added to the old ones' goes.
        Assert.Contains("path: \"GoodsList/1/PriceOffset\", value: 0 }", module);
        Assert.Contains($"shopChange({{ file: \"{Bank}\", placement: \"0x0000000000000101\", actor: \"{Nuts}\" }});", module);
        Assert.DoesNotContain("201\"", module);
        Assert.DoesNotContain("shopActor", module);
        // A shelf that is not in the map with the mod cannot be named: that would end all of the mod's content.
        Assert.DoesNotContain("shopChange", ShopExport.Module(_dump, Plan(), Mod, (_, hash) => hash == Shelf + 1));
    }

    [Fact]
    public void AnOwnItemIsSoldByGoodsOfItsOwn()
    {
        Make("StarDisc", Disc, (OwnItemEdits.DescriptionKey, "It {comes} back."), (OwnItemEdits.BuyPriceKey, 30));
        Shops.Set(Project, Keeper, 1, Shops.Item, ":StarDisc");
        Shops.Set(Project, Keeper, 2, Shops.Item, ":StarDisc");
        Shops.Set(Project, Keeper, 2, Shops.Price, 45);
        Shops.Copy(Project, Keeper, Early);
        var plan = Plan();
        var offer = Assert.Single(plan.Offers);
        Assert.Equal(4, plan.Shelves.Count);
        string module = ShopExport.Module(_dump, plan, Mod, (_, _) => false), name = Named(offer.Id, ShopExport.Template);
        Assert.Contains("\"Components/PriceParam/BuyingPrice\": 30", module);
        Assert.Contains($"rows: {{ ActorInfo: {{ ActorName: \"{Named("StarDisc")}\" }} }}", module);
        Assert.Contains($"set: {{ PouchActor: \"Work/Actor/{Named("StarDisc")}.engine__actor__ActorParam.gyml\" }}", module);
        Assert.Contains($"model: shopModel(\"{Disc}\")", module);
        // Its model has none of the template's bones to move.
        Assert.Contains("remove: [\"AnimationRef\"]", module);
        Assert.Contains($"op: \"add\", key: \"{name}\", from: \"{Disc}\", set: {{ BuyingPrice: 30 }}", module);
        Assert.Contains($"label: \"{Named("StarDisc")}_ShopCaption\", text: \"It {{{{comes}}}} back.\"", module);
        Assert.Contains("path: \"GoodsList/2/PriceOffset\", value: 15 }", module);
        Assert.Equal(1, module.Split("op: \"add\", key:").Length - 1);
        Assert.Equal(4, module.Split($"actor: \"{name}\"").Length - 1);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void WhatCannotBeSoldIsSaidAndTheShelfStaysTheGames()
    {
        Make("StarDisc", Disc);
        Shops.Set(Project, Keeper, 0, Shops.Item, ":StarDisc");
        Shops.Set(Project, Keeper, 1, Shops.Item, ":Gone");
        Shops.Set(Project, Keeper, 2, Shops.Item, Bottle);
        Shops.Set(Project, Keeper, 7, Shops.Price, 5);
        Shops.Set(Project, "Npc_Zz_None", 0, Shops.Price, 5);
        Assert.Equal("", ShopModule());
        Assert.Contains(_warnings, warning => warning.Contains("number 0 is as in the game: :StarDisc has no price"));
        Assert.Contains(_warnings, warning => warning.Contains("your project has no item Gone"));
        Assert.Null(ShopExport.PriceOf(_dump, Project, ":Gone", ShopChange.None, []));
        Assert.Contains(_warnings, warning => warning.Contains($"{Bottle} cannot be sold"));
        Assert.Contains(_warnings, warning => warning.Contains("number 7 is left out: the shop has 3 goods"));
        Assert.Contains(_warnings, warning => warning.Contains("Npc_Zz_None") && warning.Contains("no shop of that name"));
    }

    [Fact]
    public void ACopiedShopHasTheNewGoodsOnItsShelvesToo()
    {
        Shops.Set(Project, Keeper, 1, Shops.Item, Nuts);
        var links = new Dictionary<string, object?> { ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Name"] = "ForSale", ["Dst"] = new BymlU64(0x501) } } };
        var placed = new List<PlacementAddition>
        {
            new(0x500, Keeper, Zero, Zero, Zero, Extra: links),
            new(0x501, Dear, Zero, Zero, Zero, Parameters: new Dictionary<string, object?> { ["ShopItemIndex"] = 1 }),
            new(0x502, Dear, Zero, Zero, Zero, Parameters: new Dictionary<string, object?> { ["ShopItemIndex"] = 1 }),
        };
        ShopExport.Place(_dump, Plan(), Mod, new Dictionary<string, List<PlacementAddition>> { [Bank] = placed });
        Assert.Equal([Keeper, Nuts, Dear], placed.Select(added => added.Gyaml));
    }

    /// <summary>The parts of an export meet: the module, the manifest's permissions, and nothing at all without items and shops.</summary>
    [Fact]
    public void TheModAsksForWhatItemsAndShopsNeed()
    {
        var none = Export();
        Assert.Empty(none.Files);
        Assert.Empty(none.Warnings);
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        // A price alone keeps nothing new in the save.
        Assert.Equal([ShopExport.Permission], Export().Manifest.ForgePermissions);
        Make("MoonDisc", Disc);
        var both = Export();
        Assert.Equal(["content.patch", "items.read", "save.flags", "state.read", "state.write", "storage"], both.Manifest.ForgePermissions!.Order(StringComparer.Ordinal));
        Assert.Contains(both.Warnings, warning => warning.Contains("kept with the save"));
        Assert.DoesNotContain(both.Warnings, warning => warning.Contains("cannot use it"));
        Make("Pebbles", Seeds);
        Assert.Contains("Pebbles: Link cannot use it", Assert.Single(Export().Warnings, warning => warning.Contains("cannot use it")));
        Assert.Contains(both.Files, file => file.Path == ModOverlay.ContentModule);
    }

    /// <summary>Longshot's own check of both modules: its engine runs the declarations and refuses what it cannot make.</summary>
    [LongshotFact]
    public void LongshotTakesTheModules()
    {
        Make("MoonDisc", Disc, (OwnItems.Name, "Moon {Disc}"), (OwnItemEdits.DescriptionKey, "It comes\nback."));
        Make("StarDisc", Disc, (OwnItemEdits.BagKey, OwnItemEdits.OwnSquare), (OwnItemEdits.BuyPriceKey, 30));
        Make("Pouch", Bag, (OwnItemEdits.CarryKey, 40), (OwnItemEdits.LookKey, OwnActorEdits.LookNode(ActorLook.None with { Model = Stone })));
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        Shops.Set(Project, Keeper, 1, Shops.Item, ":StarDisc");
        Shops.Set(Project, Keeper, 2, Shops.Stock, 4);
        string source = ModScripts.Path(Project);
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "main.ts"), "import \"./content.ts\";\n");
        File.WriteAllBytes(Path.Combine(ModOverlay.Path(Project), LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, Mod, "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ["content.add", ShopExport.Permission, OwnItemExport.Permission])));
        File.WriteAllText(Path.Combine(source, "content.ts"), Module() + ShopModule());
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, Mod);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void AShopsFileHoldsOnlyWhatIsDifferent()
    {
        Shops.Set(Project, Keeper, 2, Shops.Item, ":StarDisc");
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        string file = Path.Combine(Project, Shops.Shown(Keeper));
        Assert.Equal(["0", "2"], JsonNode.Parse(File.ReadAllText(file))!["goods"]!.AsObject().Select(pair => pair.Key));
        Assert.Equal(Keeper, ModFiles.Of($"mod/shops/{Keeper}.json")!.Name);
        Assert.Null(Shops.IdOf("shops/My shop.json"));
        Assert.Equal(["mod/shops/" + Keeper + ".json"], OwnItemUsers.Of(Project, "StarDisc"));
        Shops.Set(Project, Keeper, 2, Shops.Item, null);
        Shops.Set(Project, Keeper, 0, Shops.Price, null);
        Assert.False(File.Exists(file));
        File.WriteAllText(file, "{ \"goods\": { \"x\": {}, \"1\": { \"price\": -4, \"stock\": 2 } } }");
        Assert.Equal(new ShopChange(null, null, 2, null), Assert.Single(Shops.Read(Project, Keeper, _warnings)).Value);
        Assert.Equal(2, _warnings.Count);
    }
}
