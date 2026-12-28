using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>The shops of the author's own: one for each map with a shopkeeper they added, and one for each actor made from one.</summary>
[Trait("Area", "Items")]
public sealed class OwnShopTests : IDisposable
{
    const string Mod = "local/test", Map = "KokiriForest", List = "GameData/GameDataList.Product.110.byml";

    readonly TempFolder _root = new("forge-own-shops");
    readonly DumpFolder _dump;
    readonly List<string> _said = [];

    static readonly float[] Zero = [0, 0, 0];
    static readonly string Mine = Shops.OfMap(Map, Keeper);

    string Project => Path.Combine(_root.Path, "project");
    string Disk(string shop) => Path.Combine(Project, Shops.Shown(shop));

    public OwnShopTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        string list = Path.Combine(dump, "romfs", List);
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllBytes(list, BymlWriter.Dump(new Dictionary<string, object?>()));
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    /// <summary>A shopkeeper the author added to a map, with a shelf of each of the first two goods.</summary>
    static Dictionary<string, List<PlacementAddition>> Added(string keeper = Keeper, string bank = Bank)
    {
        object? Link(ulong to) => new Dictionary<string, object?> { ["Name"] = "ForSale", ["Dst"] = new BymlU64(to) };
        return new()
        {
            [bank] =
            [
                new(0x500, keeper, Zero, Zero, Zero, Extra: new Dictionary<string, object?> { ["Links"] = new List<object?> { Link(0x501), Link(0x502) } }),
                new(0x501, Nuts, Zero, Zero, Zero),
                new(0x502, Dear, Zero, Zero, Zero, Parameters: new Dictionary<string, object?> { ["ShopItemIndex"] = 1 }),
            ],
        };
    }

    List<OwnShop> Take(Dictionary<string, List<PlacementAddition>> additions, string? why = null, params OwnActor[] actors) =>
        OwnShops.Take(_dump, Project, Mod, actors, additions, why, _said);

    ShopPlan Plan(IReadOnlyList<OwnShop> own) => ShopExport.Plan(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null), _said, own);

    (ModBuild Mod, string Module) Export(IReadOnlyList<OwnShop> own)
    {
        var mod = new ModBuild(_dump, Project, Mod, current: true, [], []) { OwnShops = own };
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name is "ShopPart" or "OwnActorPart" && part.Any(mod))) part.Add(mod);
        return (mod, mod.Files.Count == 0 ? "" : Encoding.UTF8.GetString(Assert.Single(mod.Files, file => file.Path == ModOverlay.ContentModule).Data));
    }

    // ---- Its file

    [Fact]
    public void AShopHasTheChangesOfTheGamesUntilOneIsMadeInIt()
    {
        Assert.Equal((Map, Keeper), Shops.Split(Mine));
        Assert.Equal(Mine, ModFiles.Of($"mod/shops/{Mine}.json")!.Name);
        Assert.Null(Shops.IdOf("shops/My map.Npc_Zz_Shop.json"));
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        Assert.Equal(Keeper, Shops.Source(Project, Mine));
        Assert.Equal(3, Shops.Read(Project, Mine, _said)[0].Price);
        // The first change keeps what it had, and the two are apart from then on.
        Shops.Set(Project, Mine, 1, Shops.Stock, 4);
        Shops.Set(Project, Keeper, 0, Shops.Price, 9);
        Assert.Equal([(0, 3, null), (1, null, 4)], Shops.Read(Project, Mine, _said).Select(good => (good.Key, good.Value.Price, good.Value.Stock)));
        // With nothing changed it is as in the game, not as the game's shop is changed.
        Shops.Set(Project, Mine, 1, Shops.Stock, null);
        Shops.Set(Project, Mine, 0, Shops.Price, null);
        Assert.True(File.Exists(Disk(Mine)));
        Assert.Empty(Shops.Read(Project, Mine, _said));
        Assert.Equal([Mine, Keeper], Shops.All(Project));
        Assert.Empty(_said);
    }

    [Fact]
    public void ItsChangesCanBeKeptThereOnly()
    {
        Shops.Set(Project, Keeper, 0, Shops.Price, 3);
        Shops.Keep(Project, Mine);
        Assert.False(File.Exists(Disk(Keeper)));
        Assert.Equal(3, Shops.Read(Project, Mine, _said)[0].Price);
        // What it has already is not lost to the game's.
        Shops.Set(Project, Keeper, 0, Shops.Price, 9);
        Shops.Keep(Project, Mine);
        Assert.False(File.Exists(Disk(Keeper)));
        Assert.Equal(3, Shops.Read(Project, Mine, _said)[0].Price);
    }

    [Fact]
    public void ItCanBeTheGamesShopAndItsOwnAgain()
    {
        Shops.Set(Project, Mine, 0, Shops.Price, 3);
        Shops.Share(Project, Mine, true);
        Assert.True(Shops.Shared(Project, Mine));
        var additions = Added();
        Assert.Empty(Take(additions));
        Assert.Equal(Keeper, additions[Bank][0].Gyaml);
        Assert.False(Plan([]).Any);
        Shops.Share(Project, Mine, false);
        Assert.Equal(3, Shops.Read(Project, Mine, _said)[0].Price);
        Shops.Set(Project, Mine, 0, Shops.Price, null);
        // One that was never changed has no file when it is not shared.
        string other = Shops.OfMap("Lake", Keeper);
        Shops.Share(Project, other, true);
        Shops.Share(Project, other, false);
        Assert.False(File.Exists(Disk(other)));
        Assert.Empty(_said);
    }

    [Fact]
    public void AnActorsShopIsInTheActorsFile()
    {
        OwnActors.Set(Project, "Robin", OwnActors.From, Keeper);
        string shop = Shops.OfActor("Robin", Keeper);
        Assert.Equal("actors/Robin/actor.json", Shops.Shown(shop));
        Shops.Copy(Project, Keeper, shop);
        Shops.Set(Project, Keeper, 0, Shops.Price, 9);
        Assert.Empty(Shops.Read(Project, shop, _said));
        Shops.Set(Project, shop, 1, Shops.Item, ":StarDisc");
        Assert.Equal(":StarDisc", Shops.Read(Project, shop, _said)[1].Item);
        Assert.Equal(Keeper, OwnActors.Read(Project, "Robin").From);
        Assert.Equal(["actors/Robin/actor.json"], OwnItemUsers.Of(Project, "StarDisc"));
        Assert.Equal([Keeper], Shops.All(Project));
    }

    // ---- In the mod

    [Fact]
    public void AShopkeeperAddedToAMapIsACopyWithACountOfItsOwn()
    {
        var additions = Added();
        var shop = Assert.Single(Take(additions));
        string name = OwnActors.GameName(Mod, shop.Actor);
        Assert.Equal((Mine, Map, Keeper), (shop.Shop, shop.Map, shop.Actor.From));
        Assert.Equal([name, Nuts, Dear], additions[Bank].Select(added => added.Gyaml));
        // The same shop at the next export: what Link bought is counted by the name.
        Assert.Equal(shop.Actor, Assert.Single(Take(Added())).Actor);
        var (mod, module) = Export([shop]);
        Assert.Contains($"ownActor({{ id: \"{shop.Actor.Id}\", from: \"{Keeper}\"", module);
        Assert.Contains($"[\"{name}\", \"{Keeper}\"]", module);
        Assert.Contains("for (const [name, from] of shopHas(\"content.patch.flagItem\") ? ownShops : [])", module);
        Assert.Contains($"target: \"{List}\"", module);
        // It is as in the game, so that is all.
        Assert.DoesNotContain("GoodsList", module);
        Assert.Superset(new HashSet<string> { "content.patch", "save.flags" }, mod.Manifest.ForgePermissions!.ToHashSet());
        string said = Assert.Single(mod.Warnings, warning => warning.Contains("shops of their own"));
        Assert.Contains($"the shopkeepers you added to {Map}", said);
        Assert.Contains("in a folder of their own", said);
        Assert.DoesNotContain(mod.Warnings, warning => warning.StartsWith("Your shops:"));
    }

    [Fact]
    public void ItSellsWhatIsChangedThereAndTheGamesShopStays()
    {
        Shops.Set(Project, Mine, 1, Shops.Item, Nuts);
        Shops.Set(Project, Mine, 1, Shops.Stock, 2);
        var additions = Added();
        var own = Take(additions);
        var plan = Plan(own);
        Assert.Empty(plan.Shops);
        Assert.Empty(plan.Shelves);
        ShopExport.Place(_dump, plan, Mod, additions);
        Assert.Equal([Nuts, Nuts], additions[Bank].Skip(1).Select(added => added.Gyaml));
        string module = Export(own).Module;
        Assert.Contains($"\"GoodsList/1/Actor\": \"Work/Actor/{Nuts}.engine__actor__ActorParam.gyml\"", module);
        Assert.Contains("\"GoodsList/1/StockNum\": 2", module);
        // The story takes something off the price of the goods that were there.
        Assert.Contains("\"GoodsList/1/ConditionalPriceOffsetList\": []", module);
        Assert.DoesNotContain("Component/ShopParam", module);
        Assert.DoesNotContain("shopChange", module);
    }

    [Fact]
    public void WhatIsChangedInTheGamesShopOnlyIsNotInIt()
    {
        Shops.Set(Project, Keeper, 1, Shops.Item, Nuts);
        Shops.Set(Project, Keeper, 1, Shops.Stock, 2);
        Shops.Copy(Project, Keeper, Mine);
        Shops.Set(Project, Mine, 1, Shops.Item, null);
        Shops.Set(Project, Mine, 1, Shops.Stock, null);
        var additions = Added();
        var own = Take(additions);
        ShopExport.Place(_dump, Plan(own), Mod, additions);
        Assert.Equal(Dear, additions[Bank][2].Gyaml);
        string module = Export(own).Module;
        // The copy is of the list, which the mod changes: it says what the game has there.
        Assert.Contains($"\"GoodsList/1/Actor\": \"Work/Actor/{Dear}.engine__actor__ActorParam.gyml\"", module);
        Assert.Contains("\"GoodsList/1/PriceOffset\": 5", module);
        Assert.Contains("\"GoodsList/1/ConditionalPriceOffsetList\": [{\"GameDataFlag\":\"Town_Open\",\"PriceOffset\":-20}]", module);
        // (its list does not say how many)
        Assert.Contains("\"GoodsList/1/StockNum\": -1", module);
        Assert.Contains($"target: \"Component/ShopParam/{Keeper}.game__component__ShopParam.bgyml\"", module);
    }

    [Fact]
    public void UntilItIsChangedItSellsWhatTheGamesShopDoesWithTheMod()
    {
        Shops.Set(Project, Keeper, 1, Shops.Item, Nuts);
        var additions = Added();
        var plan = Plan(Take(additions));
        Assert.Equal(Nuts, Assert.Single(Assert.Single(plan.Own).Goods).Offer);
        ShopExport.Place(_dump, plan, Mod, additions);
        Assert.Equal(Nuts, additions[Bank][2].Gyaml);
        // What is wrong with a change is said once, not of each shop that has it.
        Shops.Set(Project, Keeper, 7, Shops.Price, 3);
        Plan(Take(Added()));
        Assert.Single(_said, warning => warning.Contains("number 7 is left out"));
    }

    [Fact]
    public void AnActorOfTheAuthorsOwnKeepsAShopToo()
    {
        OwnActors.Set(Project, "Robin", OwnActors.From, Keeper);
        OwnActors.Set(Project, "Dog", OwnActors.From, SyntheticActors.Wolf);
        var actors = OwnActorExport.Usable(_dump, Project, null);
        Shops.Set(Project, Shops.OfActor("Robin", Keeper), 0, Shops.Price, 3);
        var own = Take([], null, [.. actors.Values]);
        Assert.Equal(("Robin", ""), (Assert.Single(own).Actor.Id, own[0].Map));
        var (mod, module) = Export(own);
        Assert.Contains("\"GoodsList/0/PriceOffset\": -7", module);
        Assert.Contains($"[\"{OwnActors.GameName(Mod, own[0].Actor)}\", \"{Keeper}\"]", module);
        Assert.Equal(2, module.Split("ownActor({").Length - 1);
        Assert.Contains(mod.Warnings, warning => warning.StartsWith("The shops of Robin are shops of their own"));
    }

    [Fact]
    public void TwoMapsHaveAShopEach()
    {
        var additions = Added();
        additions["Banc/Lake/Lake_Adult_Dynamic.bcett.byml.zs"] = Added().Values.Single();
        additions["Banc/Lake/Lake_Child_Static.bcett.byml.zs"] = Added().Values.Single();
        // (a map is one, at both ages)
        Assert.Equal([Mine, Shops.OfMap("Lake", Keeper)], Take(additions).Select(shop => shop.Shop).Order());
        Assert.Equal(2, additions.Values.Select(placed => placed[0].Gyaml).Distinct().Count());
    }

    [Fact]
    public void WhereTheModCannotHaveOneItSaysWhyAndTheShopIsTheGames()
    {
        byte[] text = Encoding.UTF8.GetBytes("id = \"a/b\"\noptionalPermissions = [\"save.flags\"]\n");
        string why = OwnShops.WhyNot(_dump, new OwnManifest(text), null)!;
        Assert.Contains("save.flags in optionalPermissions", why);
        Assert.Null(OwnShops.WhyNot(_dump, null, null));
        Assert.Equal("it is a texture pack", OwnShops.WhyNot(_dump, null, "it is a texture pack"));
        var additions = Added();
        Assert.Empty(Take(additions, why));
        Assert.Equal(Keeper, additions[Bank][0].Gyaml);
        Assert.Contains($"The shopkeepers you added to {Map} have the goods and the stock of the game's shops: ", Assert.Single(_said));
        // Nothing is said where nobody keeps a shop.
        _said.Clear();
        Take(new() { [Bank] = [new(0x1, Chest, Zero, Zero, Zero)] }, why);
        Assert.Empty(_said);
    }

    [Fact]
    public void AFileOfAMapWithoutItsShopkeeperIsNamed()
    {
        Shops.Set(Project, Mine, 0, Shops.Price, 3);
        Assert.False(Plan([]).Any);
        Assert.Equal($"mod/shops/{Mine}.json is left out: no shopkeeper with the goods of {Keeper} was added to {Map}.", Assert.Single(_said));
    }

    /// <summary>Longshot's own check: its engine runs the declarations, and takes a copy with goods and a count of its own.</summary>
    [LongshotFact]
    public void LongshotTakesThem()
    {
        OwnItems.Set(Project, "StarDisc", OwnItems.From, Disc);
        OwnItems.Set(Project, "StarDisc", OwnItemEdits.BuyPriceKey, 30);
        Shops.Set(Project, Keeper, 1, Shops.Item, Nuts);
        Shops.Copy(Project, Keeper, Mine);
        Shops.Set(Project, Mine, 1, Shops.Item, null);
        Shops.Set(Project, Mine, 0, Shops.Item, ":StarDisc");
        var (mod, module) = Export(Take(Added()));
        string folder = Path.Combine(_root.Path, "mod");
        foreach (var (path, data) in mod.Files.Where(file => file.Path != ModOverlay.ContentModule)) Put(path, data);
        // A line that Longshot refuses ends the module before its last one.
        Put(ModOverlay.ContentModule, Encoding.UTF8.GetBytes($"import log from \"longshot/log\";\n{module}\nlog.info(`all taken ${{shopHas(\"{OwnShops.Feature}\")}}`);\n"));
        Put(LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", mod.Manifest));
        Put("test/shops.test.ts", """
            export default {
              "its shops are taken": { fake: true, run: async (game, assert) => {
                await game.frames(5);
                assert.ok(game.logs.some((l) => l.text === "all taken true"), JSON.stringify(game.logs));
              }},
            };
            """u8.ToArray());
        FakeGame.Test(LongshotFactAttribute.Program(), folder, Path.Combine(_root.Path, "cache"));

        void Put(string path, byte[] data)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
    }
}
