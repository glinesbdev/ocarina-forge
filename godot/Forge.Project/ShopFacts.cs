using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of the goods of a shop, as the game has it.</summary>
/// <param name="Offer">The actor that stands on the shelf (<c>Shop_DekuStick</c>).</param>
/// <param name="Price">What it costs, in rupees.</param>
/// <param name="Offset">What the shop adds to the price the goods have everywhere.</param>
/// <param name="Stock">How many there are, <see cref="Shops.Always"/> for what is never sold out, or null when the game's file does not say.</param>
/// <param name="From">The flag that puts it on sale, or empty.</param>
/// <param name="Until">The flag that ends the sale, or empty.</param>
/// <param name="Keys">What the game's entry says, which a patch sets; what it does not say is added.</param>
/// <param name="Reductions">What the story takes off the price, with the flag of each.</param>
public sealed record ShopGoods(int Number, string Offer, int Price, int Offset, int? Stock, string From, string Until, IReadOnlySet<string> Keys,
    IReadOnlyList<(string Flag, int Offset)> Reductions)
{
    /// <summary>The price goes down with a flag of the story.</summary>
    public bool Reduced => Reductions.Count > 0;
}

/// <summary>Where one of a shop's goods stands: a placement of its offer.</summary>
public sealed record ShopShelf(string Bank, ulong Hash, string Offer, int Number, string Keeper);

/// <summary>One of the game's shops: a list of goods (<c>Component/ShopParam</c>) that one or more shopkeepers sell.</summary>
/// <param name="Id">The list's name in the game.</param>
/// <param name="Problem">Why it cannot be changed, or null.</param>
/// <param name="Parent">The shop it is a variant of, or empty.</param>
public sealed record ShopFacts(string Id, string? Problem, IReadOnlyList<ShopGoods> Goods, string Parent);

/// <summary>Reads the game's shops, each once a session.</summary>
public static class ShopFacter
{
    const string Component = "ShopRef", Link = "ForSale", IndexKey = "ShopItemIndex", Files = "Component/ShopParam/", Ending = ".game__component__ShopParam.bgyml";

    static readonly Dictionary<(string Dump, string Actor), ShopFacts?> Known = [];
    static readonly Dictionary<string, IReadOnlyList<ShopShelf>> KnownShelves = [];
    static readonly Dictionary<string, IReadOnlyList<string>> KnownOffers = [];

    /// <summary>The game's file of a shop, as a patch names it.</summary>
    public static string File(string shop) => Files + shop + Ending;

    /// <summary>The shop of a shopkeeper, or null for an actor that keeps none.</summary>
    public static ShopFacts? Of(DumpFolder dump, string keeper)
    {
        if (!keeper.StartsWith("Npc_", StringComparison.Ordinal)) return null;
        lock (Known)
            if (Known.TryGetValue((dump.Root, keeper), out var known)) return known;
        ShopFacts? facts = null;
        try { facts = Read(dump, keeper); }
        catch (ImportException) { }
        lock (Known) Known[(dump.Root, keeper)] = facts;
        return facts;
    }

    static ShopFacts? Read(DumpFolder dump, string keeper)
    {
        if (!ActorLooks.ValidName(keeper) || GroundPickups.Pack(dump, keeper) is not { } pack || ActorBehaviour.Components(pack, keeper).GetValueOrDefault(Component) is not { } reference) return null;
        string member = ActorBehaviour.Member(reference), id = Name(member);
        if (!pack.TryRead(member, out var bytes) || Byml.Load(bytes) is not Dictionary<string, object?> root || ActorFacter.Load(pack, dump, reference) is not { } shop) return null;
        string parent = root.GetValueOrDefault("$parent") is string named ? Name(ActorBehaviour.Member(named)) : "";
        if (shop.GetValueOrDefault("IsBottleShop") is true)
            return new ShopFacts(id, "it fills Link's empty bottles from a list of its own, and has no goods on a shelf", [], parent);
        var goods = new List<ShopGoods>();
        // (a variant says its whole list again: the lists are not put together)
        foreach (var entry in (shop.GetValueOrDefault("GoodsList") as List<object?> ?? []).Select(entry => entry as Dictionary<string, object?> ?? []))
        {
            string offer = entry.GetValueOrDefault("Actor") is string work ? Path.GetFileName(work).Split('.')[0] : "";
            var release = entry.GetValueOrDefault("Release") as Dictionary<string, object?> ?? [];
            string Flag(string check, string flag) => release.GetValueOrDefault(check) is true && release.GetValueOrDefault(flag) is string name ? name : "";
            int offset = OwnItemFacter.Whole(entry.GetValueOrDefault("PriceOffset"));
            goods.Add(new ShopGoods(goods.Count, offer, PriceOf(dump, offer) + offset, offset,
                entry.ContainsKey("StockNum") ? OwnItemFacter.Whole(entry["StockNum"]) : null,
                Flag("IsCheckReleaseGameData", "ReleaseGameData"), Flag("IsCheckSoldOutGameData", "SoldOutGameData"), entry.Keys.ToHashSet(StringComparer.Ordinal),
                [.. (entry.GetValueOrDefault("ConditionalPriceOffsetList") as List<object?> ?? []).OfType<Dictionary<string, object?>>()
                    .Select(off => (off.GetValueOrDefault("GameDataFlag") as string ?? "", OwnItemFacter.Whole(off.GetValueOrDefault("PriceOffset"))))]));
        }
        string? problem = goods.Count == 0 ? "it has no goods"
            : goods.All(good => good.Offer.StartsWith("Shop_Mask_", StringComparison.Ordinal)) ? "its masks are lent for the story, which counts them" : null;
        return new ShopFacts(id, problem, goods, parent);
    }

    static string Name(string member) => Path.GetFileName(member) is var file && file.EndsWith(Ending, StringComparison.Ordinal) ? file[..^Ending.Length] : file;

    /// <summary>What one of the game's goods costs before a shop changes it.</summary>
    public static int PriceOf(DumpFolder dump, string offer) => OwnItemFacter.Whole(ActorLooks.Row(dump, "PouchActorInfo", offer)?.GetValueOrDefault("BuyingPrice"));

    /// <summary>A shop by its name, from any of its shopkeepers, or null.</summary>
    public static ShopFacts? Find(DumpFolder dump, string shop) =>
        // (a list has the name of a shopkeeper who has it, or that without its end)
        Of(dump, shop) is { } own && own.Id == shop ? own
            : Shelves(dump).Select(shelf => shelf.Keeper).Distinct().Select(keeper => Of(dump, keeper)).FirstOrDefault(found => found?.Id == shop);

    /// <summary>The shopkeepers in the game's maps that have a shop.</summary>
    public static IReadOnlyList<string> Keepers(DumpFolder dump, string shop) =>
        [.. Shelves(dump).Select(shelf => shelf.Keeper).Distinct().Where(keeper => Of(dump, keeper)?.Id == shop).Order(StringComparer.Ordinal)];

    /// <summary>The other shops of the same shopkeeper: the game has a list for before a point of the story and one for after it.</summary>
    public static IReadOnlyList<string> Variants(DumpFolder dump, ShopFacts shop) =>
        [.. Shelves(dump).Select(shelf => shelf.Keeper).Distinct().Select(keeper => Of(dump, keeper)).OfType<ShopFacts>()
            .Where(other => other.Id != shop.Id && other.Goods.Count == shop.Goods.Count && (other.Id == shop.Parent || other.Parent == shop.Id))
            .Select(other => other.Id).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>
    /// The placements in the game's maps on the shelves of its shops: a shopkeeper is linked to each of its goods, which has the
    /// number of it in the list.
    /// </summary>
    public static IReadOnlyList<ShopShelf> Shelves(DumpFolder dump)
    {
        lock (KnownShelves)
            if (KnownShelves.TryGetValue(dump.Root, out var known)) return known;
        var found = new List<ShopShelf>();
        string maps = Path.Combine(dump.Romfs, "Banc");
        if (Directory.Exists(maps))
            // (the game's own only: a new map of the author's is a file of the mod's)
            foreach (string bank in Directory.EnumerateFiles(maps, "*_Static.bcett.byml*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/')).Order(StringComparer.Ordinal))
                try
                {
                    // (most maps have no shop, and to read them all takes seconds)
                    byte[] data = dump.Read(bank);
                    if (data.AsSpan().IndexOf("ForSale"u8) < 0) continue;
                    found.AddRange(Linked(ActorList.Read(Byml.Load(data), bank).Select(actor => (actor.Hash, actor.Gyaml, PlacementParameters.Of(actor), actor.SourceRecord)))
                        .Select(shelf => new ShopShelf(bank, shelf.Hash, shelf.Offer, shelf.Number, shelf.Keeper)));
                }
                catch (ImportException) { }
        lock (KnownShelves) KnownShelves[dump.Root] = found;
        return found;
    }

    /// <summary>Which placements of a map are goods on a shelf, with the shopkeeper linked to each.</summary>
    internal static IEnumerable<(ulong Hash, string Offer, int Number, string Keeper)> Linked(
        IEnumerable<(ulong Hash, string Gyaml, IReadOnlyDictionary<string, object?>? Settings, IReadOnlyDictionary<string, object?>? Record)> placed)
    {
        var all = placed.ToList();
        var goods = all.Where(actor => actor.Gyaml.StartsWith("Shop_", StringComparison.Ordinal)).GroupBy(actor => actor.Hash).ToDictionary(group => group.Key, group => group.First());
        if (goods.Count == 0) yield break;
        foreach (var keeper in all)
            foreach (var link in (keeper.Record?.GetValueOrDefault("Links") as List<object?> ?? []).OfType<Dictionary<string, object?>>())
                if (link.GetValueOrDefault("Name") as string == Link && goods.TryGetValue(Hash(link.GetValueOrDefault("Dst")), out var good))
                    yield return (good.Hash, good.Gyaml, OwnItemFacter.Whole(good.Settings?.GetValueOrDefault(IndexKey)), keeper.Gyaml);

        static ulong Hash(object? value) => value switch { BymlU64 id => id.Value, ulong id => id, long id => unchecked((ulong)id), uint id => id, BymlU32 id => id.Value, int id => unchecked((uint)id), _ => 0 };
    }

    /// <summary>The game's goods any shop can have: the actors made to stand on a shelf, with a price.</summary>
    public static IReadOnlyList<string> Offers(DumpFolder dump)
    {
        lock (KnownOffers)
            if (KnownOffers.TryGetValue(dump.Root, out var known)) return known;
        var rows = GroundPickups.PouchRows(dump);
        IReadOnlyList<string> found = [.. dump.Files("Pack/Actor", "Shop_*.pack*").Select(file => Path.GetFileName(file).Split('.')[0]).Distinct()
            .Where(offer => rows.TryGetValue(offer, out var row) && OwnItemFacter.Whole(row.GetValueOrDefault("BuyingPrice")) > 0).Order(StringComparer.Ordinal)];
        lock (KnownOffers) KnownOffers[dump.Root] = found;
        return found;
    }
}
