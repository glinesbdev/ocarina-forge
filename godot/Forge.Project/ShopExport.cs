using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>Goods that the game has none of: a copy of one of its own (<see cref="ShopExport.Template"/>) that gives an item when it is bought.</summary>
/// <param name="Id">Its id in the mod.</param>
/// <param name="Base">The id of the first copy, which it is a copy of.</param>
/// <param name="Donor">The game's item its files are from.</param>
/// <param name="Gives">The item's name in the game.</param>
/// <param name="Model">The actor whose model stands on the shelf.</param>
/// <param name="Animation">The actor whose animations it plays, or null for none.</param>
/// <param name="Own">It is an item of the author's.</param>
public sealed record ShopOffer(string Id, string Base, string Donor, string Gives, string Model, string? Animation, int Price, int SellPrice, bool Own,
    string Name, string Description, string GetMessage, string? Text)
{
    /// <summary>The model of a sword or a shield with a shape of the author's own (<see cref="GroundPickup.Shape"/>).</summary>
    public GearBody? Shape { get; init; }

    /// <summary>The author's colours and pictures on a tunic of their own.</summary>
    public GearCloth? Cloth { get; init; }
}

/// <summary>What changes of one of a shop's goods, once it is known what each thing for sale is called in the game.</summary>
/// <param name="Offer">The actor that stands on the shelf, or null for the game's.</param>
/// <param name="Offset">What the shop adds to its price, or null for what the game has.</param>
/// <param name="Reduced">The story takes off the price what it does in the game, though the offset is said.</param>
public sealed record ShopGoodsChange(ShopGoods Was, string? Offer, int? Offset, int? Stock, bool Reduced = false)
{
    /// <summary>What the list says of it with the mod, by the keys of the game's file.</summary>
    public IEnumerable<(string Key, object Value)> Values
    {
        get
        {
            if (Offer is not null) yield return ("Actor", OwnItemExport.Work(Offer));
            if (Offset is { } offset) yield return ("PriceOffset", offset);
            // (the story takes something off the game's own price)
            if (Was.Reduced && Offset is not null)
                yield return ("ConditionalPriceOffsetList", !Reduced ? Array.Empty<object>()
                    : Was.Reductions.Select(off => new Dictionary<string, object> { ["GameDataFlag"] = off.Flag, ["PriceOffset"] = off.Offset }).ToArray());
            if (Stock is { } stock) yield return ("StockNum", stock);
        }
    }

    /// <summary>The place in the game's file of one of its keys.</summary>
    public string At(string key) => $"GoodsList/{Was.Number}/{key}";
}

/// <summary>Everything the mod changes of the game's shops, and the shops of its own.</summary>
public sealed record ShopPlan(IReadOnlyList<ShopOffer> Offers, IReadOnlyList<(string Shop, IReadOnlyList<ShopGoodsChange> Goods)> Shops, IReadOnlyList<ShopShelf> Shelves,
    IReadOnlyList<(OwnShop Shop, IReadOnlyList<ShopGoodsChange> Goods)> Own)
{
    public static readonly ShopPlan None = new([], [], [], []);
    public bool Any => Shops.Count > 0 || Own.Count > 0;

    /// <summary>The goods of a shopkeeper of the mod's own, as Longshot's <c>actor()</c> takes them: values of its <c>Shop</c> component. Null for another actor.</summary>
    /// <param name="actor">The id of the copy.</param>
    public IReadOnlyDictionary<string, object>? GoodsOf(string actor) => Own.Where(own => own.Shop.Actor.Id == actor)
        .Select(own => own.Goods.SelectMany(good => good.Values.Select(value => (At: good.At(value.Key), value.Value))).ToDictionary(value => value.At, value => value.Value)).FirstOrDefault();
}

/// <summary>
/// The author's shops (<see cref="Shops"/>) in a mod. A price or a stock is a patch of the game's list of goods. Other goods also
/// need their actor on the shelf, in every map where the shop is; an item no shop of the game sells gets an actor of its own.
/// The goods of a shop of the mod's own (<see cref="OwnShops"/>) are said with its shopkeeper (<see cref="OwnActorExport"/>).
/// </summary>
public static class ShopExport
{
    /// <summary>The game's goods that a new one is a copy of.</summary>
    public const string Template = "Shop_DekuNutBundle_01";

    const string Table = "Components/PriceParam";

    /// <summary>What a shopkeeper the author added can be instead of a shop of its own, as the Inspector says it.</summary>
    public const string SharedChoice = "The game's shop";

    /// <summary>What the player allows for a change of the game's lists.</summary>
    public const string Permission = "content.patch";

    static string PriceFile(string actor, string start, string ending) => $"{start}GameParameter/PriceParam/{actor}.game__pouchcontent__PriceParam.{ending}";

    /// <summary>What the mod changes of the shops. What cannot be is said, and is then as in the game.</summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="items">The items the mod has (<see cref="OwnItemExport.Usable"/>).</param>
    /// <param name="own">The shops of the mod's own (<see cref="OwnShops.Take"/>).</param>
    public static ShopPlan Plan(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items, ICollection<string>? warnings, IReadOnlyList<OwnShop>? own = null)
    {
        own ??= [];
        // (the changes of the game's shop are those of the author's own too until one is changed there: what is wrong with them is said once)
        void Say(string text) => OwnShops.Say(warnings, text);
        var changed = new List<(string Id, ShopFacts Shop, SortedDictionary<int, ShopChange> Changes)>();
        foreach (string shop in Shops.All(projectDir))
            if (Shops.IsGames(shop)) Changes(shop, null);
            else if (own.All(kept => kept.Shop != shop) && Shops.Split(shop) is var (map, list)) Unused(shop, map, list);
        foreach (var kept in own.DistinctBy(kept => kept.Shop)) Changes(kept.Shop, kept.Facts);

        void Changes(string shop, ShopFacts? facts)
        {
            try
            {
                var problems = new List<string>();
                var changes = Shops.Read(projectDir, shop, problems);
                foreach (string problem in problems) Say(problem);
                if (changes.Count == 0) return;
                facts ??= ShopFacter.Find(dump, shop);
                if (facts is null || facts.Problem is not null)
                    Say($"{Shops.Shown(shop)} is left out: {facts?.Problem ?? "the game has no shop of that name"}.");
                else changed.Add((shop, facts, changes));
            }
            catch (InvalidDataException ex) { Say($"{ex.Message.TrimEnd('.')}. The shop is as in the game."); }
        }

        void Unused(string shop, string map, string list)
        {
            try
            {
                if (!Shops.Shared(projectDir, shop)) Say($"{Shops.Shown(shop)} is left out: no shopkeeper with the goods of {list} was added to {map}.");
            }
            catch (InvalidDataException ex) { Say($"{ex.Message.TrimEnd('.')}. The shop is the game's."); }
        }

        // Each thing no shop of the game sells gets one actor, whichever shops have it: with the price the item has, else the first a shop gives it.
        var offers = new SortedDictionary<string, ShopOffer>(StringComparer.Ordinal);
        foreach (var change in changed.SelectMany(shop => shop.Changes.Values))
            if (change.Item is { } item && !offers.ContainsKey(item) && Existing(dump, item) is null
                && Offer(dump, projectDir, modId, items, item, change, changed.SelectMany(shop => shop.Changes.Values)) is { } offer) offers[item] = offer;

        var shops = new List<(string Shop, IReadOnlyList<ShopGoodsChange> Goods)>();
        var shelves = new List<ShopShelf>();
        foreach (var (id, shop, changes) in changed)
        {
            string shown = Shops.Shown(Shops.Source(projectDir, id));
            var goods = new List<ShopGoodsChange>();
            foreach (var (number, change) in changes)
            {
                if (number >= shop.Goods.Count)
                {
                    Say($"{shown}: number {number} is left out: the shop has {shop.Goods.Count} goods, from 0 to {shop.Goods.Count - 1}.");
                    continue;
                }
                var was = shop.Goods[number];
                string? offer = null;
                int price = was.Price - was.Offset;
                if (change.Item is { } item && item != was.Offer)
                {
                    if (Problem(dump, projectDir, item, change, changed.SelectMany(other => other.Changes.Values)) is { } problem)
                    {
                        Say($"{shown}: number {number} is as in the game: {problem}.");
                        continue;
                    }
                    if (Existing(dump, item) is { } theirs) (offer, price) = (theirs, ShopFacter.PriceOf(dump, theirs));
                    else if (offers.GetValueOrDefault(item) is { } mine) (offer, price) = (OwnFolders.GameName(modId, Template, mine.Id), mine.Price);
                    else continue;
                    if (id == shop.Id)
                        foreach (var shelf in ShopFacter.Shelves(dump).Where(shelf => shelf.Number == number && ShopFacter.Of(dump, shelf.Keeper)?.Id == shop.Id))
                            shelves.Add(shelf with { Offer = offer });
                }
                int? offset = change.Price is { } wanted ? wanted - price : offer is null ? null : 0;
                if (offset == was.Offset && !(was.Reduced && (offer is not null || change.Price is not null))) offset = null;
                goods.Add(new ShopGoodsChange(was, offer, offset, change.Stock == was.Stock ? null : change.Stock));
            }
            goods.RemoveAll(good => good is { Offer: null, Offset: null, Stock: null });
            if (goods.Count > 0) shops.Add((id, goods));
        }
        IReadOnlyList<ShopGoodsChange> Of(string shop) => shops.FirstOrDefault(change => change.Shop == shop).Goods ?? [];
        var apart = own.Select(kept => (kept, Apart(Of(kept.Shop), Of(kept.Facts.Id)))).ToList();
        shops.RemoveAll(shop => !Shops.IsGames(shop.Shop));
        // (only what is for sale after all)
        var sold = shops.Select(shop => shop.Goods).Concat(apart.Select(shop => shop.Item2)).SelectMany(goods => goods).Select(good => good.Offer).ToHashSet();
        return new ShopPlan([.. offers.Values.Where(offer => sold.Contains(OwnFolders.GameName(modId, Template, offer.Id)))], shops, shelves, apart);
    }

    /// <summary>
    /// The goods of a shop of the mod's own. It begins as a copy of the game's list, and whether that has the mod's own changes of
    /// it by then is Longshot's to say: so what the mod changes there is said here too, as the game has it.
    /// </summary>
    static IReadOnlyList<ShopGoodsChange> Apart(IReadOnlyList<ShopGoodsChange> mine, IReadOnlyList<ShopGoodsChange> games) =>
    [
        .. mine.Select(good => good.Was).Concat(games.Select(good => good.Was)).DistinctBy(was => was.Number).OrderBy(was => was.Number).Select(was =>
        {
            var good = mine.FirstOrDefault(good => good.Was.Number == was.Number);
            var theirs = games.FirstOrDefault(good => good.Was.Number == was.Number);
            return new ShopGoodsChange(was, good?.Offer ?? (theirs?.Offer is null ? null : was.Offer), good?.Offset ?? (theirs?.Offset is null ? null : was.Offset),
                // (goods whose stock the game's list does not say are never sold out)
                good?.Stock ?? (theirs?.Stock is null ? null : was.Stock ?? Shops.Always), Reduced: good?.Offset is null);
        }),
    ];

    /// <summary>Why a thing cannot be for sale, or null.</summary>
    /// <param name="all">Every change of the shops, one of which may give it a price.</param>
    public static string? Problem(DumpFolder dump, string projectDir, string item, ShopChange change, IEnumerable<ShopChange> all)
    {
        if (OwnItems.IdOf(item) is { } id)
        {
            if (OwnItemExport.Problem(dump, projectDir, id) is { } problem) return $"your item {id} is not in the mod, as {problem}";
        }
        else if (Existing(dump, item) is not null) return null;
        else if (item.StartsWith(':') || item.StartsWith("Shop_", StringComparison.Ordinal)) return $"there is nothing called {item} to sell";
        else if (OwnItemFacter.Read(dump, item).Problem is { } why) return $"{item} cannot be sold: {why}";
        else if (GearFacter.KindOf(item) is not null) return $"{item} cannot be sold: {(Goods(dump, item) is { } goods ? $"the game's shops sell it as {goods}. Choose that, or make" : "no shop of the game sells it. Make")} an item of your own from it, and sell that";
        return PriceOf(dump, projectDir, item, change, all) is null ? $"{item} has no price. Give it one here{(item.StartsWith(':') ? ", or in the item's own settings" : "")}" : null;
    }

    /// <summary>What a thing costs where a shop says no price: the price of its own, else the first one a shop gives it. Null for none.</summary>
    public static int? PriceOf(DumpFolder dump, string projectDir, string item, ShopChange change, IEnumerable<ShopChange> all)
    {
        int own;
        if (OwnItems.IdOf(item) is { } id)
            try { own = OwnItemEdits.Read(projectDir, id).BuyPrice ?? OwnItemFacter.Read(dump, OwnItems.Read(projectDir, id).From).BuyPrice; }
            // (one that was deleted: Problem says so, and the shop's rows are still shown to choose another)
            catch (InvalidDataException) { own = 0; }
        else own = OwnItemFacter.Read(dump, item).BuyPrice;
        return own > 0 ? own : change.Price ?? all.FirstOrDefault(other => other.Item == item && other.Price is not null)?.Price;
    }

    /// <summary>The game's goods that are a thing already: themselves, or those that sell one of the item. Null when no shop of the game sells it.</summary>
    public static string? Existing(DumpFolder dump, string item)
    {
        if (item.StartsWith(':')) return null;
        var offers = ShopFacter.Offers(dump);
        return offers.Contains(item) ? item : item.StartsWith("Item_", StringComparison.Ordinal)
            ? offers.FirstOrDefault(offer => ActorLooks.Row(dump, "ActorInfo", offer)?.GetValueOrDefault("ActorName") as string == item) : null;
    }

    /// <summary>The game's goods that put one of its tunics on him, or null.</summary>
    static string? Goods(DumpFolder dump, string worn) => ShopFacter.Offers(dump).FirstOrDefault(offer => ActorLooks.Row(dump, "ActorInfo", offer)?.GetValueOrDefault("ActorName") as string == worn);

    static ShopOffer? Offer(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items, string item, ShopChange change, IEnumerable<ShopChange> all)
    {
        if (Problem(dump, projectDir, item, change, all) is not null) return null;
        string donor = item, gives = item, name, description = "", message = "", model = item;
        int sell;
        if (OwnItems.IdOf(item) is { } id)
        {
            if (!items.TryGetValue(id, out var own)) return null;
            var edits = OwnItemEdits.Read(projectDir, id);
            (donor, gives, name, description, message) = (own.From, OwnItems.GameName(modId, own), OwnItemEdits.NameOf(own), edits.Description, edits.GetMessage);
            model = edits.Look.Model is { } other && ActorLooks.Fit(dump, donor, other).Fits ? other : donor;
            sell = edits.SellPrice ?? OwnItemFacter.Read(dump, donor).SellPrice;
        }
        else
        {
            // (its name in the game is the game's text, which is not Forge's to put in a mod: the shop shows that by itself)
            name = OwnItemEdits.Words(item[(item.IndexOf('_') + 1)..].Replace("_", ""));
            sell = OwnItemFacter.Read(dump, item).SellPrice;
        }
        if (GroundPickups.Pack(dump, donor) is not { } pack) return null;
        // (Link holds the goods up as he buys them. What turns a sword or a shield then, the weapon itself does not have)
        string key = item.TrimStart(':'), moves = GearFacter.KindOf(donor) is null ? donor : OwnGearExport.Moving(OwnItems.IdOf(item) is { } worn ? GearHeld.LookOf(dump, projectDir, items[worn]) : donor);
        if (GroundPickups.Pack(dump, moves) is not { } moving) (moves, moving) = (donor, pack);
        // (a tunic on him bends with his body. One in a shop is another model, folded)
        else if (GearFacter.KindOf(donor) == GearKind.Tunic) model = moves;
        return new ShopOffer(OwnItemDrops.CopyId(projectDir, "Offer", key), OwnItemDrops.CopyId(projectDir, "OfferBase", key), donor, gives, model,
            GroundPickups.Donor(dump, GroundPickups.Pack(dump, Template), moves, moving, GroundPickups.AnimationRef),
            PriceOf(dump, projectDir, item, change, all) ?? 0, sell, item.StartsWith(':'), name, description, message, change.Text ?? all.FirstOrDefault(other => other.Item == item && other.Text is not null)?.Text)
        {
            Shape = OwnItems.IdOf(item) is { } shaped ? OwnGearExport.Body(dump, projectDir, items[shaped], "Shelf") : null,
            Cloth = GearCloth.Of(dump, projectDir, OwnItems.IdOf(item) is { } sewn ? items[sewn] : null),
        };
    }

    /// <summary>The content module's declarations, for <see cref="ModOverlay.AddContent"/>.</summary>
    /// <param name="removed">The placements of the game's maps that are not in them with the mod, which no change can name.</param>
    public static string Module(DumpFolder dump, ShopPlan plan, string modId, Func<string, ulong, bool> removed)
    {
        if (!plan.Any) return "";
        // (named with the version of the game)
        string pouch = dump.Files("RSDB", "PouchActorInfo.Product.*").Order(StringComparer.Ordinal).FirstOrDefault() ?? "";
        var lines = new List<string>();
        foreach (var offer in plan.Offers)
        {
            string first = OwnFolders.GameName(modId, Template, offer.Base), name = OwnFolders.GameName(modId, Template, offer.Id);
            string sell = offer.SellPrice > 0 ? $", SellingPrice: {offer.SellPrice}" : "";
            // The goods' price is in a file their table names as "?....bgyml", which a component's path does not go through. A first
            // copy says that name as "Work/....gyml" and goes through it. The goods, a copy of that, name the file made there as the game does.
            // (Longshot paints only the model a thing has already)
            string shelf = offer.Cloth is null ? "" : $" model: shopModel({Q(offer.Model)}),", body = offer.Cloth is { } cloth ? $"skin: {cloth.Skin}" : $"model: {offer.Shape?.Model ?? $"shopModel({Q(offer.Model)})"}";
            lines.Add($"shopActor({{\n  id: {Q(offer.Base)}, from: {Q(Template)},{shelf}\n  components: {{ GameParameterTable: {{ {Q(Table)}: {Q(PriceFile(Template, "Work/", "gyml"))}, "
                + $"{Q(Table + "/BuyingPrice")}: {offer.Price} }} }},\n}});");
            string add = $"{{ ref: \"PouchContentRef\", from: {Q(offer.Donor)}, set: {{ PouchActor: {Q(OwnItemExport.Work(offer.Gives))} }} }}"
                + (offer.Animation is { } moves ? $", {{ ref: \"{GroundPickups.AnimationRef}\", from: {Q(moves)} }}" : "");
            lines.Add($"shopActor({{\n  id: {Q(offer.Id)}, from: {Q(first)}, {body},\n  add: [{add}],\n"
                // (the template's animations move bones of its own model)
                + (offer.Animation is null ? $"  remove: [\"{GroundPickups.AnimationRef}\"],\n" : "")
                + $"  components: {{ GameParameterTable: {{ {Q(Table)}: {Q(PriceFile(first, "?", "bgyml"))} }} }},\n"
                // (by a name of its own the shop took the rupees and gave nothing: the first run of 2026-12-25)
                + $"  rows: {{ ActorInfo: {{ ActorName: {Q(offer.Gives)} }} }},\n}});");
            lines.Add($"shopPatch({{ target: {Q(pouch)}, rows: [{{ op: \"add\", key: {Q(name)}, from: {Q(offer.Donor)}, set: {{ BuyingPrice: {offer.Price}{sell} }} }}] }});");
            string described = offer.Description.Length > 0 ? offer.Description : offer.Name, shown = offer.Text ?? described;
            foreach (var (label, text) in new[] { ("Name", offer.Name), ("Caption", described), ("GetMessage", offer.GetMessage.Length > 0 ? offer.GetMessage : offer.Name), ("GetCaption", described) })
                lines.Add(Say(name, label, text));
            // (the shop asks by the item's name. One of the game's that no shop sells has all its texts but this)
            foreach (string sold in new[] { offer.Gives, name }) lines.Add(Say(sold, "ShopCaption", shown));
        }
        foreach (var (shop, goods) in plan.Shops)
        {
            // (a set of what an entry does not say is left out by Longshot)
            var ops = goods.SelectMany(good => good.Values.Select(value =>
                $"    {{ op: \"{(good.Was.Keys.Contains(value.Key) ? "set" : "add")}\", path: \"{good.At(value.Key)}\", value: {JsonSerializer.Serialize(value.Value)} }}"));
            lines.Add($"shopPatch({{\n  target: {Q(ShopFacter.File(shop))},\n  ops: [\n{string.Join(",\n", ops)},\n  ],\n}});");
        }
        foreach (var shelf in plan.Shelves.Where(shelf => !removed(shelf.Bank, shelf.Hash)))
            // (all 16 digits: Longshot refuses fewer, and with that all that comes after it in the module)
            lines.Add($"shopChange({{ file: {Q(shelf.Bank)}, placement: \"0x{shelf.Hash:x16}\", actor: {Q(shelf.Offer)} }});");
        if (plan.Own.Count > 0)
            lines.Add("\n// The shopkeepers of the mod's own count what Link bought of each of their goods apart from the game's.\n// (a Longshot that does not know \"item\" refuses the whole patch)\n"
                + $"const ownShops: [string, string][] = [\n{string.Concat(plan.Own.Select(own => $"  [{Q(OwnActors.GameName(modId, own.Shop.Actor))}, {Q(own.Shop.Actor.From)}],\n"))}];\n"
                + $"for (const [name, from] of shopHas(\"{OwnShops.Feature}\") ? ownShops : []) shopPatch({{\n  target: {Q(GameDataDefaults.Newest(dump) ?? "")},\n"
                + "  flags: [{ op: \"item\", name, from, saved: true }],\n});");
        var uses = new[] { ("actor", "shopActor"), ("change", "shopChange"), ("modelOf", "shopModel"), ("model", GearBody.Word), ("patch", "shopPatch"), ("text", "shopText") }
            .Where(name => lines.Any(line => line.Contains(name.Item2 + "(", StringComparison.Ordinal)));
        return new StringBuilder("\n// The shops of the game with the author's goods, prices and stock.\n")
            .Append($"import {{ {string.Join(", ", uses.Select(name => $"{name.Item1} as {name.Item2}"))} }} from \"longshot/content\";\n")
            .Append(plan.Own.Count > 0 ? "import { has as shopHas } from \"longshot\";\n\n" : "\n")
            .AppendJoin('\n', lines).Append('\n').ToString();

        static string Say(string actor, string label, string text) => $"shopText({{ file: \"{OwnItemFacter.TextFile}\", label: {Q($"{actor}_{label}")}, text: {OwnItemExport.Said(text)} }});";
    }

    static string Q(string text) => OwnItemExport.Quote(text);

    /// <summary>
    /// Puts the author's goods on the shelves of the shops they made of copies of the game's: a shopkeeper of theirs has the
    /// goods of the game's or of a shop of its own, so the shelves linked to them have to show the same.
    /// </summary>
    public static void Place(DumpFolder dump, ShopPlan plan, string modId, IReadOnlyDictionary<string, List<PlacementAddition>> additions)
    {
        var shops = plan.Own.ToDictionary(own => OwnActors.GameName(modId, own.Shop.Actor), own => own.Goods);
        if (plan.Shelves.Count == 0 && shops.Count == 0) return;
        IReadOnlyList<ShopGoodsChange>? Goods(string keeper) => shops.TryGetValue(keeper, out var own) ? own
            : ShopFacter.Of(dump, keeper)?.Id is { } shop ? plan.Shops.FirstOrDefault(change => change.Shop == shop).Goods : null;
        foreach (var placed in additions.Values)
            foreach (var shelf in ShopFacter.Linked(placed.Select(added => (added.Hash, added.Gyaml, added.Parameters, added.Extra))).ToList())
                if (Goods(shelf.Keeper)?.FirstOrDefault(good => good.Was.Number == shelf.Number)?.Offer is { } offer
                    && placed.FindIndex(added => added.Hash == shelf.Hash) is >= 0 and var at) placed[at] = placed[at] with { Gyaml = offer };
    }
}

/// <summary>The part of an export the changed shops are. The items they sell are in the module before them (<see cref="OwnItemPart"/>).</summary>
sealed class ShopPart : IModPart
{
    /// <summary>The items a copy of was seen to be sold in the game.</summary>
    static readonly string[] SeenSold = ["Item_Boomerang", "Item_Arrow_Light"];

    public string NeedsContentAs => $"Your shops ({ModOverlay.Folder}/{Shops.Folder})";
    public bool Any(string projectDir) => Shops.All(projectDir).Count > 0;
    public bool Any(ModBuild mod) => mod.OwnShops.Count > 0 || Any(mod.ProjectDir);

    public void Add(ModBuild mod)
    {
        string id = mod.Manifest.IdOr(mod.Id);
        var plan = ShopExport.Plan(mod.Dump, mod.ProjectDir, id, OwnItemExport.Usable(mod.Dump, mod.ProjectDir, null), mod.Warnings, mod.OwnShops);
        if (!plan.Any) return;
        if (mod.Manifest.OwnRead?.OptionalPermissions.Contains(ShopExport.Permission) == true)
        {
            mod.Warnings.Add($"Your shops are left out: your own {OwnManifest.Shown} has {ShopExport.Permission} in optionalPermissions, and they need it in permissions.");
            return;
        }
        mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest,
            ShopExport.Module(mod.Dump, GearCloth.With(mod.Files, GearBody.With(mod.Files, plan, plan.Offers.Select(offer => offer.Shape)), plan.Offers.Select(offer => offer.Cloth)), id, (bank, hash) => mod.Banks.TryGetValue(bank, out var changes) && changes.Removals.Contains(hash)));
        mod.Shops = plan;
        mod.Manifest = mod.Manifest with { ForgePermissions = [.. (mod.Manifest.ForgePermissions ?? []).Concat(plan.Own.Count > 0 ? OwnShops.Permissions : [ShopExport.Permission]).Distinct()] };
        if (plan.Own.Count > 0)
        {
            var maps = plan.Own.Select(own => own.Shop.Map).Where(map => map.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();
            var actors = plan.Own.Where(own => own.Shop.Map.Length == 0).Select(own => own.Shop.Actor.Id).ToList();
            string whose = string.Join(" and ", new[] { maps.Count > 0 ? $"the shopkeepers you added to {string.Join(", ", maps)}" : "", string.Join(", ", actors) }.Where(text => text.Length > 0));
            mod.Warnings.Add($"The shops of {whose} are shops of their own: their goods, their prices and how many Link bought are apart from the game's shops. For this the mod changes what the game "
                + "saves, so Longshot keeps the saves made with this mod in a folder of their own: the game starts without the saves made before, and has them again without the mod."
                + (maps.Count > 0 ? $" Choose \"{ShopExport.SharedChoice}\" under Shop in the Inspector for a shopkeeper you added if you do not want that." : "")
                + $" It needs a Longshot that has {OwnShops.Feature}: with an older one nothing counts what Link bought there.");
        }
        if (plan.Shops.Count > 0) mod.Warnings.Add("Your shops: how many of each of the goods Link bought is in the player's save, by its place on the shelf. With a stock you give, "
            + "goods he bought before can be sold out in an old save.");
        if (plan.Offers.Where(offer => !SeenSold.Contains(offer.Donor) || !offer.Own).Select(offer => offer.Name).ToList() is { Count: > 0 } unseen)
            mod.Warnings.Add($"Preview: {string.Join(", ", unseen)} for sale: only items of your own made from {string.Join(" and ", SeenSold)} were seen to be sold in the game so far.");
        var changed = plan.Shelves.Select(shelf => shelf.Bank).ToHashSet(StringComparer.Ordinal);
        foreach (var map in mod.Dump.NewMaps.Where(map => mod.Dump.NewMapBanks(map).Any(bank => mod.Dump.NewMapSourceOf(bank) is { } from && changed.Contains(from.Source))))
            mod.Warnings.Add($"Your new map {map.Name} has a shop with other goods now, but its shelves still show the game's.");
    }
}
