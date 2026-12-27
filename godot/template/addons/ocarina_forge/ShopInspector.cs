using System.Globalization;
using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The rows of one of the game's shops in the Inspector: what is on each shelf, what it costs and how many there are. The same
/// on a shopkeeper placed in a map, on what stands on its shelves and on the shop's file (<see cref="Shops"/>).
/// </summary>
internal static class ShopRows
{
    const string Shop = "Shop", Sale = "Goods of the game's shops";

    /// <param name="only">The number of the goods to show, or null for all.</param>
    /// <exception cref="InvalidDataException">The shop's file cannot be read.</exception>
    public static IEnumerable<InspectorField> Of(DumpFolder dump, string project, ShopFacts shop, EditorUndoRedoManager? undo, int? only)
    {
        var fields = new List<InspectorField>
        {
            InspectorField.Fixed(Shop, "list", "Goods of", shop.Id, "The game's list of what this shop sells. Your changes are in " + Shops.Shown(shop.Id) + "."),
        };
        if (shop.Problem is { } problem)
        {
            fields.Add(Note(Shop, "problem", $"It cannot be changed: {problem}."));
            return fields;
        }
        var unread = new List<string>();
        var changes = Shops.Read(project, shop.Id, unread);
        for (int at = 0; at < unread.Count; at++) fields.Add(Note(Shop, $"unread_{at}", unread[at], warning: true));
        fields.Add(Note(Shop, "shared", $"What is sold is the shop's, not this placement's: a change is in every map where the shop is. It has {shop.Goods.Count} goods, "
            + "as many as shelves, numbered from 0 as the game does. The 3D view shows the game's."));
        fields.Add(Note(Shop, "save", "How many of each shelf Link bought stays in his save. What he bought there before can be sold out."));
        foreach (string other in ShopFacter.Variants(dump, shop))
            fields.Add(new InspectorField(Shop, "copy_" + other, $"Same changes in {other}", "The game has another list for this shop at another point of the story. "
                + "This gives that one the changes made here, in place of its own.")
            {
                Press = _ => ModFileWatch.Step(undo, $"Change goods: {other}", Path(other), () => Shops.Copy(project, shop.Id, other)),
            });
        foreach (var good in shop.Goods.Where(good => only is null || good.Number == only))
            Add(fields, dump, project, shop, good, changes, undo);
        foreach (int number in changes.Keys.Where(number => number >= shop.Goods.Count))
            fields.Add(Note(Shop, $"none_{number}", $"Number {number} of the file is left out: the shop has no such shelf.", warning: true));
        return fields;
    }

    static string Path(string shop) => $"{ModOverlay.Folder}/{Shops.Folder}/{shop}.json";

    static void Add(List<InspectorField> fields, DumpFolder dump, string project, ShopFacts shop, ShopGoods was, SortedDictionary<int, ShopChange> changes, EditorUndoRedoManager? undo)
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
            ModFileWatch.Step(undo, $"{action}: {shop.Id} {was.Number}", Path(shop.Id), () => Shops.Set(project, shop.Id, was.Number, key, value));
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
        if (ShopFacter.Find(Dump, File.Name) is not { } shop) return [Note("Shop", "problem", $"The game has no shop called {File.Name}, so an export leaves it out.", warning: true)];
        var fields = ShopRows.Of(Dump, Project, shop, UndoRedo, null).ToList();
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
        string keeper = First.Gyaml;
        int? only = null;
        if (keeper.StartsWith("Shop_", StringComparison.Ordinal))
        {
            if (First.Placement(First.Ages[0]) is not { } placement || ShopFacter.Shelves(dump).FirstOrDefault(shelf => shelf.Hash == placement.Hash && shelf.Bank == placement.Source) is not { } on) return;
            (keeper, only) = (on.Keeper, on.Number);
        }
        if (ShopFacter.Of(dump, keeper) is not { } shop) return;
        var rows = new List<InspectorField>();
        try { rows.AddRange(ShopRows.Of(dump, Project, shop, UndoRedo, only)); }
        catch (InvalidDataException ex) { rows.Add(Note("Shop", "problem", $"{ex.Message.TrimEnd('.')}. The shop is as in the game.", warning: true)); }
        foreach (string section in rows.Select(field => field.Section).Distinct().ToList()) AddRefused(rows, section);
        fields.AddRange(rows);
    }
}
