using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Items of a made-up game, and a shop that sells some: one Link uses (<see cref="Disc"/>, whose file says its own name), one he uses
/// up that is counted in a bag (<see cref="Seeds"/>), one for the bow (<see cref="Arrow"/>), one he uses at either age (<see cref="Light"/>), one he
/// only has (<see cref="Stone"/>), a bag, a bottle and a shield. The shop has a list
/// for before a point of the story too (<see cref="Early"/>), and its shelves stand in <see cref="Bank"/>.
/// </summary>
static class SyntheticItems
{
    public const string Disc = "Item_Boomerang", Seeds = "Item_Zz_Seeds", Stone = "Item_Zz_Stone", Bag = "Item_Zz_Bag", Bottle = "Item_Bottle_Zz", Shield = "Weapon_Shield_Zz",
        Arrow = "Item_Zz_Arrow", Light = "Item_Zz_Light";
    public const string Keeper = "Npc_Zz_Shop", Early = "Npc_Zz_Shop_Early", Masks = "Npc_Zz_Masks", Chest = "Obj_TBox_Zz";
    public const string Nuts = "Shop_Zz_Nuts", Dear = "Shop_Zz_Dear";
    public const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs";

    /// <summary>The shelves of the keeper and of the early one, by the number of the goods.</summary>
    public const ulong Shelf = 0x100, EarlyShelf = 0x200, ChestHash = 0x31, KeeperHash = 0x32, EarlyHash = 0x33, PotHash = 0x34;

    /// <summary>Adds them to a dump, after <see cref="SyntheticActors"/> if that is there too.</summary>
    public static void Write(string dump, byte[]? model = null)
    {
        string romfs = Path.Combine(dump, "romfs");
        Put("Model/Thing.Thing.bfres", model ?? SyntheticDump.TreeBytes());

        Item(Disc, new() { ["PouchActor"] = Work(Disc) });
        Item(Seeds, new() { ["SmallBagActor"] = Work(Bag) });
        foreach (string item in new[] { Stone, Bag, Bottle, Shield, Arrow }) Item(item, []);
        // (the game tells how these are used)
        foreach (string item in new[] { Light, GroundPickups.Template }) Item(item, new() { [OwnItemFacter.Card] = true });
        foreach (string actor in new[] { Chest, "Obj_Pot_Zz", Masks }) Pack(actor, [], []);
        foreach (string offer in new[] { ShopExport.Template, Nuts, Dear })
            Pack(offer, new()
            {
                ["GameParameterTableRef"] = $"GameParameter/GameParameterTable/{offer}.engine__actor__GameParameterTable",
                [GroundPickups.AnimationRef] = $"Component/AnimationParam/{offer}.engine__component__AnimationParam",
            }, new()
            {
                [$"GameParameter/GameParameterTable/{offer}.engine__actor__GameParameterTable"] = new() { ["Components"] = new Dictionary<string, object?> { ["PriceParam"] = $"?GameParameter/PriceParam/{offer}.game__pouchcontent__PriceParam.bgyml" } },
                [$"GameParameter/PriceParam/{offer}.game__pouchcontent__PriceParam"] = new() { ["BuyingPrice"] = 10 },
                [$"Component/AnimationParam/{offer}.engine__component__AnimationParam"] = [],
            });
        var goods = new List<object?>
        {
            Good(Nuts, ("StockNum", -1)),
            // (a list need not say how many, and the story can take something off the price)
            Good(Dear, ("PriceOffset", 5), ("ConditionalPriceOffsetList", new List<object?> { new Dictionary<string, object?> { ["GameDataFlag"] = "Town_Open", ["PriceOffset"] = -20 } }),
                ("Release", new Dictionary<string, object?> { ["IsCheckReleaseGameData"] = true, ["ReleaseGameData"] = "Town_Open" })),
            Good(Nuts, ("StockNum", 1)),
        };
        Shop(Keeper, new() { ["GoodsList"] = goods });
        Shop(Early, new() { ["$parent"] = $"Work/Component/ShopParam/{Keeper}.game__component__ShopParam.gyml", ["GoodsList"] = goods });

        Rows("ActorInfo", [.. new[] { Disc, Seeds, Stone, Bag, Bottle, Shield, Arrow, Light, GroundPickups.Template, Chest, "Obj_Pot_Zz", ShopExport.Template, Nuts, Dear, Keeper, Early, Masks }
            .Select(actor => (actor, new Dictionary<string, object?> { ["ActorName"] = actor == Nuts ? "Item_Zz_Nuts" : actor, ["ModelProjectName"] = "Thing", ["FmdbName"] = "Thing" }))]);
        Rows("PouchActorInfo", (Disc, new() { ["PouchTabCategory"] = "Item", ["AssignableItem"] = "Boomerang" }), (Seeds, new() { ["PouchTabCategory"] = "Item", ["BuyingPrice"] = 7, ["SellingPrice"] = 2, ["PouchStockable"] = true }), (Stone, new() { ["PouchStockable"] = true }),
            (Bag, new() { ["AfterExpansionMaxNum"] = 20 }), (Bottle, new() { ["AssignableItem"] = "BottleZz" }), (Shield, []), (Arrow, new() { ["AssignableItem"] = "ZzArrow" }), (Light, new() { ["AssignableItem"] = "ZzLight" }), (GroundPickups.Template, []),
            (ShopExport.Template, new() { ["BuyingPrice"] = 15 }), (Nuts, new() { ["BuyingPrice"] = 10 }), (Dear, new() { ["BuyingPrice"] = 80 }));
        Put(OwnItemFacter.Squares, BymlWriter.Dump(new Dictionary<string, object?>
        {
            // (as the game has them: an age that is not said is none, and the arrow's square is what is on the bow)
            ["ItemArray"] = new List<object?> { Square(Disc, grown: false), Square(Seeds), Square(Bottle), Square(Arrow, young: false, bow: true), Square(Light) },
            ["CollectArray"] = new List<object?> { Square(Stone, young: false), Square(Bag) },
        }));
        string texts = Path.Combine(romfs, "Mals", "USen.Product.110.sarc");
        var held = File.Exists(texts) ? new SarcArchive(File.ReadAllBytes(texts)) : null;
        var files = held?.Names.ToDictionary(name => name, name => held.Read(name)) ?? [];
        // (some of the game's names begin with a mark for its text box, which no one is to read)
        files[OwnItemFacter.TextFile] = SyntheticMsbt.Write([(Disc + "_Name", [0x0E, 201, 0, 13, 0, 0, 0, .. Text("Flat thing")]), (Disc + "_Caption", Text("It flies.")), (Seeds + "_Name", Text("Seeds")), (Stone + "_Name", Text("Stone"))]);
        Put("Mals/USen.Product.110.sarc", SarcArchive.Pack(files));

        Put(Bank, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placed(Chest, ChestHash, ("Dynamic", new Dictionary<string, object?> { [DropContents.Actor] = Stone })),
                Placed("Obj_Pot_Zz", PotHash, ("Dynamic", new Dictionary<string, object?> { [DropContents.Actor] = GroundPickups.Template })),
                Placed(Keeper, KeeperHash, Shelves(Shelf)), Placed(Early, EarlyHash, Shelves(EarlyShelf)),
                On(Shelf, 0, Nuts), On(Shelf, 1, Dear), On(Shelf, 2, Nuts), On(EarlyShelf, 0, Nuts), On(EarlyShelf, 1, Dear), On(EarlyShelf, 2, Nuts),
            },
            ["Rails"] = new List<object?>(),
        })));

        static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

        static string Work(string actor) => $"Work/Actor/{actor}.engine__actor__ActorParam.gyml";

        static Dictionary<string, object?> Square(string actor, bool grown = true, bool young = true, bool bow = false)
        {
            var entry = new Dictionary<string, object?> { ["ActorShort"] = actor };
            if (grown) entry["IsUsableAdult"] = true;
            if (young) entry["IsUsableChild"] = true;
            var square = new Dictionary<string, object?> { ["Actor"] = new List<object?> { entry } };
            if (bow) square["IsChangeActorEquipState"] = true;
            return square;
        }

        static Dictionary<string, object?> Good(string offer, params (string Key, object? Value)[] more) =>
            more.Prepend(("Actor", Work(offer))).ToDictionary(pair => pair.Item1, pair => pair.Item2);

        static (string, object?) Shelves(ulong first) => ("Links", Enumerable.Range(0, 3).Select(at => (object?)new Dictionary<string, object?>
        {
            ["Name"] = "ForSale", ["Src"] = new BymlU64(first == Shelf ? KeeperHash : EarlyHash), ["Dst"] = new BymlU64(first + (ulong)at),
        }).ToList());

        // (the game leaves out the number of the first)
        static Dictionary<string, object?> On(ulong first, int number, string offer) =>
            number == 0 ? Placed(offer, first) : Placed(offer, first + (ulong)number, ("Dynamic", new Dictionary<string, object?> { ["ShopItemIndex"] = number }));

        static Dictionary<string, object?> Placed(string gyaml, ulong hash, params (string Key, object? Value)[] more)
        {
            var placed = new Dictionary<string, object?> { ["Gyaml"] = gyaml, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { (float)(hash & 0xf), 0f, (float)(hash >> 4) } };
            foreach (var (key, value) in more) placed[key] = value;
            return placed;
        }

        void Shop(string keeper, Dictionary<string, object?> list) => Pack(keeper, new() { ["ShopRef"] = $"Component/ShopParam/{keeper}.game__component__ShopParam" },
            keeper == Keeper ? new() { [$"Component/ShopParam/{keeper}.game__component__ShopParam"] = list }
                : new() { [$"Component/ShopParam/{keeper}.game__component__ShopParam"] = list, [$"Component/ShopParam/{Keeper}.game__component__ShopParam"] = new() { ["GoodsList"] = goods } });

        void Item(string item, Dictionary<string, object?> content) => Pack(item, new() { ["PouchContentRef"] = $"Component/PouchContent/{item}.game__component__PouchContent" },
            new() { [$"Component/PouchContent/{item}.game__component__PouchContent"] = content });

        void Pack(string actor, Dictionary<string, string> components, Dictionary<string, Dictionary<string, object?>> parts)
        {
            string info = $"Component/ModelInfo/{actor}.engine__component__ModelInfo";
            parts[info] = new() { ["ModelProjectName"] = "Thing", ["FmdbName"] = "Thing" };
            parts[$"Actor/{actor}.engine__actor__ActorParam"] = new() { ["Components"] = components.Append(new("ModelInfoRef", info)).ToDictionary(pair => pair.Key, pair => (object?)$"?{pair.Value}.bgyml") };
            Put($"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(parts.ToDictionary(file => file.Key + ".bgyml", file => BymlWriter.Dump(file.Value)))));
        }

        // (a table that is there keeps its rows)
        void Rows(string name, params (string Actor, Dictionary<string, object?> Row)[] rows)
        {
            string path = $"RSDB/{name}.Product.110.rstbl.byml";
            bool plain = File.Exists(Path.Combine(romfs, path));
            string file = Path.Combine(romfs, path += plain ? "" : ".zs");
            var all = File.Exists(file) ? (List<object?>)DumpFolder.Open(dump).ReadByml(path)! : [];
            all.AddRange(rows.Select(row => (object?)new Dictionary<string, object?>(row.Row) { ["__RowId"] = row.Actor }));
            Put(path, plain ? BymlWriter.Dump(all) : ZstdFrames.Compress(BymlWriter.Dump(all)));
        }

        void Put(string path, byte[] data)
        {
            string file = Path.Combine(romfs, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
    }
}
