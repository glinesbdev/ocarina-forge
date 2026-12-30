using System.Globalization;
using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The rows of a shop in the Inspector: what is on each shelf, what it costs and how many there are. The same on a shopkeeper
/// placed in a map, on what stands on its shelves, on an actor of the author's own that keeps a shop and on the shop's file
/// (<see cref="Shops"/>).
/// </summary>
internal static class ShopRows
{
    const string Shop = "Shop", Sale = "Goods of the game's shops", ItsOwn = "Its own";

    /// <param name="shop">The game's shop it is, or begins as.</param>
    /// <param name="id">The shop (<see cref="Shops"/>).</param>
    /// <param name="only">The number of the goods to show, or null for all.</param>
    /// <exception cref="InvalidDataException">The shop's file cannot be read.</exception>
    public static IEnumerable<InspectorField> Of(DumpFolder dump, string project, ShopFacts shop, string id, EditorUndoRedoManager? undo, int? only)
    {
        var fields = new List<InspectorField>();
        bool shared = false;
        if (Shops.Split(id).Owner is { Length: > 0 } map && Shops.ActorOf(id) is null)
        {
            string file = id;
            shared = Shops.Shared(project, file);
            void Share(bool with) => Step(undo, $"Change shop: {file}", [file], () => Shops.Share(project, file, with));
            fields.Add(new InspectorField(Shop, "whose", "Shop", $"{ItsOwn}: the shopkeepers you add to {map} have goods, prices and a stock of their own. "
                + $"{ShopExport.SharedChoice}: they sell what that sells, and what is sold out there is sold out here.")
            {
                Choices = [("", [ItsOwn, ShopExport.SharedChoice])],
                Get = () => shared ? ShopExport.SharedChoice : ItsOwn,
                Set = value => Share(value.AsString() == ShopExport.SharedChoice),
                Revert = () => Share(false),
                Changed = () => shared,
            });
            if (shared) id = shop.Id;
        }
        fields.Add(InspectorField.Fixed(Shop, "list", Shops.IsGames(id) ? "Goods of" : "Begins as", shop.Id, "The game's list of what this shop sells. Your changes are in " + Shops.Shown(id) + "."));
        if (shop.Problem is { } problem)
        {
            fields.Add(Note(Shop, "problem", $"It cannot be changed: {problem}."));
            return fields;
        }
        var unread = new List<string>();
        var changes = Shops.Read(project, id, unread);
        for (int at = 0; at < unread.Count; at++) fields.Add(Note(Shop, $"unread_{at}", unread[at], warning: true));
        string count = $"It has {shop.Goods.Count} goods, as many as shelves, numbered from 0 as the game does. The 3D view shows the game's.";
        if (Shops.IsGames(id))
        {
            fields.Add(Note(Shop, "shared", $"What is sold is the shop's, not this placement's: a change is in every map where the game has this shop. {count}"));
            fields.Add(Note(Shop, "save", "How many of each shelf Link bought stays in his save. What he bought there before can be sold out."));
        }
        else AddOwn(fields, project, shop, id, undo, count);
        // (an own actor is one keeper, at every point of the story)
        if (Shops.ActorOf(id) is null)
            foreach (string other in ShopFacter.Variants(dump, shop))
            {
                string to = Shops.IsGames(id) ? other : Shops.OfMap(Shops.Split(id).Owner, other);
                fields.Add(new InspectorField(Shop, "copy_" + other, $"Same changes in {other}", "The game has another list for this shop at another point of the story. "
                    + "This gives that one the changes made here, in place of its own.")
                {
                    Press = _ => Step(undo, $"Change goods: {to}", [to], () => Shops.Copy(project, id, to)),
                });
            }
        foreach (var good in shop.Goods.Where(good => only is null || good.Number == only))
            Add(fields, dump, project, id, good, changes, undo);
        foreach (int number in changes.Keys.Where(number => number >= shop.Goods.Count))
            fields.Add(Note(Shop, $"none_{number}", $"Number {number} of the file is left out: the shop has no such shelf.", warning: true));
        return fields;
    }

    /// <summary>What there is to say of a shop of the author's own, and the way to have the changes of the game's shop in it only.</summary>
    static void AddOwn(List<InspectorField> fields, string project, ShopFacts shop, string id, EditorUndoRedoManager? undo, string count)
    {
        string whose = Shops.ActorOf(id) is { } actor ? $"every {actor} you place" : $"the shopkeepers you add to {Shops.Split(id).Owner}";
        fields.Add(Note(Shop, "own", $"A shop of its own, for {whose}: a change here is not in the game's shops. {count}"));
        fields.Add(Note(Shop, "save", "How many of each shelf Link bought is counted for this shop alone, and stays in his save. Longshot keeps the saves of a mod with such a shop in a folder of their own."));
        int games = Shops.Read(project, shop.Id, []).Count;
        if (games == 0) return;
        bool apart = Shops.Source(project, id) == id;
        if (!apart) fields.Add(Note(Shop, "begins", $"It has what you changed in the game's shop {shop.Id}, until you change something here."));
        fields.Add(new InspectorField(Shop, "keep", apart ? "Undo your changes of the game's shop" : "Keep the changes here only",
            $"The game's shop {shop.Id} is as in the game again, in every map. This shop keeps what it sells now. Another shop of yours that still had the changes of the game's does not have them any more.")
        {
            Press = _ => Step(undo, $"Keep the changes only: {id}", [id, shop.Id], () => Shops.Keep(project, id)),
        });
    }

    /// <summary>Changes shops as one step to undo.</summary>
    static void Step(EditorUndoRedoManager? undo, string action, string[] shops, Action change) => ModFileWatch.Step(undo, action,
        [.. shops.Where(shop => Shops.ActorOf(shop) is null).Select(Shops.Shown)], change,
        shops.Select(Shops.ActorOf).FirstOrDefault(actor => actor is not null) is { } actor ? (actor, Shops.Goods) : null);

    static void Add(List<InspectorField> fields, DumpFolder dump, string project, string id, ShopGoods was, SortedDictionary<int, ShopChange> changes, EditorUndoRedoManager? undo)
    {
        string section = $"Goods {was.Number}", usual = $"As in the game ({was.Offer})";
        var now = changes.GetValueOrDefault(was.Number, ShopChange.None);
        string item = now.Item ?? was.Offer;
        var all = changes.Values;
        var offers = ShopFacter.Offers(dump);
        fields.Add(new InspectorField(section, "item", "Sells", "What stands on this shelf and is bought: goods of any of the game's shops, one of your items, or an item no shop of the game sells.")
        {
            Choices = [("", [usual]), (ItemChoices.Yours, ItemChoices.Own(project)), (Sale, offers), (ItemChoices.Games, ItemChoices.Game(dump))],
            Get = () => now.Item ?? usual,
            Set = value =>
            {
                string? chosen = value.AsString() == usual || value.AsString() == was.Offer ? null : value.AsString();
                // (one without a price can be chosen: the price is given next)
                if (chosen is not null && ShopExport.Problem(dump, project, chosen, now with { Item = chosen, Price = now.Price ?? 1 }, all) is { } why)
                    throw new InvalidOperationException($"{char.ToUpperInvariant(why[0])}{why[1..]}.");
                Set("Change goods", Shops.Item, chosen);
            },
            Revert = () => Set("Change goods", Shops.Item, null),
            Changed = () => now.Item is not null,
        });
        if (now.Item is { } given && ShopExport.Problem(dump, project, given, now, all) is { } problem)
            fields.Add(Note(section, "problem", $"An export leaves this out: {problem}.", warning: true));
        int price = now.Item is { } other ? ShopExport.PriceOf(dump, project, other, now with { Price = null }, all) ?? 0 : was.Price;
        fields.Add(new InspectorField(section, "price", "Price", "What it costs here, in rupees.")
        {
            Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"1,{Shops.MostPrice}",
            Get = () => now.Price ?? price,
            Set = value => Set("Change price", Shops.Price, value.AsInt32() is var asked && asked != price ? asked : null),
            Revert = () => Set("Change price", Shops.Price, null),
            Changed = () => now.Price is not null,
        });
        int? stock = now.Stock ?? was.Stock;
        fields.Add(new InspectorField(section, "always", "Never sold out", "There are always more of it.")
        {
            Type = Variant.Type.Bool,
            Get = () => stock == Shops.Always,
            Set = value => Stock(value.AsBool() ? Shops.Always : was.Stock is { } theirs and not Shops.Always ? theirs : 1),
            Revert = () => Set("Change stock", Shops.Stock, null),
            Changed = () => now.Stock is not null && (now.Stock == Shops.Always) != (was.Stock == Shops.Always),
        });
        if (was.Stock is null && stock != Shops.Always)
        {
            // (a number box would say 0, which reads as sold out)
            fields.Add(new InspectorField(section, "stock", "Stock", "How many Link can buy before it is sold out. The game's list does not say it here. Empty leaves it so.")
            {
                Hint = PropertyHint.PlaceholderText, HintText = "Not said",
                Get = () => now.Stock?.ToString(CultureInfo.InvariantCulture) ?? "",
                Set = value => Set("Change stock", Shops.Stock, value.AsString().Trim() is not { Length: > 0 } text ? null
                    : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count <= Shops.MostStock ? count
                    : throw new InvalidOperationException($"A stock is a number from 0 to {Shops.MostStock}.")),
                Revert = () => Set("Change stock", Shops.Stock, null),
                Changed = () => now.Stock is not null,
            });
        }
        else if (stock != Shops.Always)
        {
            fields.Add(new InspectorField(section, "stock", "Stock", "How many Link can buy before it is sold out.")
            {
                Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"0,{Shops.MostStock}",
                Get = () => stock ?? 0,
                Set = value => Stock(value.AsInt32()),
                Revert = () => Set("Change stock", Shops.Stock, null),
                Changed = () => now.Stock is not null,
            });
        }
        // (what a shop of the game sells has its text already)
        if (now.Item is not null && ShopExport.Existing(dump, item) is null)
            fields.Add(new InspectorField(section, "text", "The shop says", "What is read of it as it is looked at on the shelf. Empty: its name and description. It is the same in every shop that sells it.")
            {
                Hint = PropertyHint.MultilineText,
                Get = () => now.Text ?? "",
                Set = value => Set("Change text", Shops.Text, value.AsString().Trim() is { Length: > 0 } text ? text : null),
                Revert = () => Set("Change text", Shops.Text, null),
                Changed = () => now.Text is not null,
            });
        if (was.From.Length > 0) fields.Add(Note(section, "from", $"On sale once the game's flag {was.From} is on, whatever stands there."));
        if (was.Until.Length > 0) fields.Add(Note(section, "until", $"Sold out once the game's flag {was.Until} is on, whatever stands there."));
        if (was.Reduced) fields.Add(Note(section, "reduced", now.Item is null && now.Price is null ? "The story takes something off the price later." : "With your price, the story takes nothing off it later."));

        void Stock(int count) => Set("Change stock", Shops.Stock, count == was.Stock ? null : count);

        void Set(string action, string key, JsonNode? value) =>
            Step(undo, $"{action}: {id} {was.Number}", [id], () => Shops.Set(project, id, was.Number, key, value));
    }

    static InspectorField Note(string section, string name, string text, bool warning = false) => new(section, name, "", "") { Note = text, Warning = warning };
}

/// <summary>A shop's file, when it is selected or opened.</summary>
[Tool]
public partial class ShopSettings : FileSettings
{
    private protected override IEnumerable<InspectorField> Rows()
    {
        if (Dump is null) return [Note("Shop", "dump", "The game dump cannot be read, so its goods are not shown.", warning: true)];
        string list = Shops.Split(File.Name).List;
        if (ShopFacter.Find(Dump, list) is not { } shop) return [Note("Shop", "problem", $"The game has no shop called {list}, so an export leaves it out.", warning: true)];
        var fields = ShopRows.Of(Dump, Project, shop, File.Name, UndoRedo, null).ToList();
        foreach (string section in fields.Select(field => field.Section).Distinct().ToList()) AddRefused(fields, section);
        return fields;
    }
}

/// <summary>An actor's rows show files of the mod too: what its shop sells, and the author's own items.</summary>
internal partial class ActorInspectorPanel : IModFileUser
{
    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        base._EnterTree();
    }

    public void ModFileChanged(string path) => Later();
}

public partial class ActorSettings
{
    /// <summary>What the shop sells whose shopkeeper is placed here, or on whose shelf this stands.</summary>
    void AddShop(List<InspectorField> fields)
    {
        if (_maps is null || _actors.Count != 1) return;
        var dump = _maps.Dump;
        if (First.Gyaml.StartsWith("Shop_", StringComparison.Ordinal))
        {
            if (First.Placement(First.Ages[0]) is not { } placement || ShopFacter.Shelves(dump).FirstOrDefault(shelf => shelf.Hash == placement.Hash && shelf.Bank == placement.Source) is not { } on) return;
            if (ShopFacter.Of(dump, on.Keeper) is not { } shelved) return;
            // (which shopkeeper has the shelf is told by the links, and those of a building are not in the scene)
            if (First.New) fields.Add(Note("Shop", "shelf", $"Number {on.Number} of a shop you added. What it sells is on its shopkeeper: select that one."));
            else AddShop(fields, shelved, shelved.Id, on.Number);
        }
        else if (ShopOf(First) is { } kept)
        {
            if (kept.Shop is { } shop) AddShop(fields, kept.Facts, shop, null);
            else fields.Add(Note("Shop", "nowhere", "Where you place this in a map, the shopkeeper has a shop of its own there. Select it in the map to change what it sells."));
        }
    }

    /// <summary>
    /// The shop a placed shopkeeper has, or null for an actor that keeps none: the game's, or for one the author added, one of its
    /// own (<see cref="OwnShops"/>). It has no name in a scene that is of no map.
    /// </summary>
    (ShopFacts Facts, string? Shop)? ShopOf(PlacedActor placed)
    {
        if (_maps is null || ShopFacter.Of(_maps.Dump, placed.Gyaml) is not { } facts) return null;
        if (OwnShops.Like(_maps.Dump, placed.Gyaml) is null || placed is { Own: null, New: false }) return (facts, facts.Id);
        return (facts, placed.Own is { } own ? Shops.OfActor(own.Id, facts.Id)
            : ActorMaps.Name(Project, EditorInterface.Singleton.GetEditedSceneRoot()) is { } map ? Shops.OfMap(map, facts.Id) : null);
    }

    void AddShop(List<InspectorField> fields, ShopFacts shop, string id, int? only)
    {
        var rows = new List<InspectorField>();
        try { rows.AddRange(ShopRows.Of(_maps!.Dump, Project, shop, id, UndoRedo, only)); }
        catch (InvalidDataException ex) { rows.Add(Note("Shop", "problem", $"{ex.Message.TrimEnd('.')}. The shop is as in the game.", warning: true)); }
        foreach (string section in rows.Select(field => field.Section).Distinct().ToList()) AddRefused(rows, section);
        fields.AddRange(rows);
    }
}
