using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>What the author changed of one of a shop's goods. Null for what is as in the game.</summary>
/// <param name="Item">What is for sale: an item of the author's (<c>:MoonDisc</c>), one of the game's, or one of the game's goods (<c>Shop_Heart</c>).</param>
/// <param name="Price">What it costs, in rupees.</param>
/// <param name="Stock">How many there are, or <see cref="Shops.Always"/>.</param>
/// <param name="Text">What the shop says of it.</param>
public sealed record ShopChange(string? Item, int? Price, int? Stock, string? Text)
{
    public static readonly ShopChange None = new(null, null, null, null);
    public bool Any => this != None;
}

/// <summary>
/// The author's changes to the game's shops, a file each: <c>mod/shops/&lt;shop&gt;.json</c>, by the name of the game's list of
/// goods (<see cref="ShopFacter"/>). It holds only what is different. A shop without changes has no file.
/// </summary>
public static class Shops
{
    public const string Folder = "shops", Goods = "goods";
    public const string Item = "item", Price = "price", Stock = "stock", Text = "text";

    /// <summary>The stock of what is never sold out.</summary>
    public const int Always = -1;
    public const int MostStock = 99, MostPrice = OwnItemEdits.MostPrice;

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The file as a message names it.</summary>
    public static string Shown(string shop) => $"{ModOverlay.Folder}/{Folder}/{shop}.json";

    static string Disk(string projectDir, string shop) => Path.Combine(ModOverlay.Path(projectDir), Folder, shop + ".json");

    /// <summary>The shop a file of <c>mod/</c> is the changes of, by its path below that, or null.</summary>
    public static string? IdOf(string path) => path.Split('/') is [Folder, var file] && file.EndsWith(".json", StringComparison.Ordinal)
        && Valid(file[..^".json".Length]) ? file[..^".json".Length] : null;

    /// <summary>Whether a name can be one of the game's lists of goods, which are named for their shopkeepers (<c>Npc_Kokiri_001_Shop_Child</c>).</summary>
    static bool Valid(string shop) => shop.Length <= 120 && shop.StartsWith("Npc_", StringComparison.Ordinal) && shop.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>The shops with changes.</summary>
    public static List<string> All(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.json")
            .Select(file => IdOf($"{Folder}/{Path.GetFileName(file)}")).OfType<string>().Order(StringComparer.Ordinal)];
    }

    /// <summary>The changes of a shop by the number of the goods, from 0. Empty for a shop as in the game.</summary>
    /// <param name="problems">Told what cannot be read, which is then as in the game.</param>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static SortedDictionary<int, ShopChange> Read(string projectDir, string shop, ICollection<string>? problems = null)
    {
        var changes = new SortedDictionary<int, ShopChange>();
        var root = Root(projectDir, shop);
        if (root[Goods] is not { } all) return changes;
        if (all is not JsonObject goods) throw new InvalidDataException($"{Shown(shop)}: \"{Goods}\" is a list by the numbers of the goods, from \"0\".");
        foreach (var (number, value) in goods)
        {
            if (!int.TryParse(number, out int at) || at < 0 || value is not JsonObject good)
            {
                problems?.Add($"{Shown(shop)}: {number} is none of the goods. It is left out.");
                continue;
            }
            string item = OwnFolders.Text(good, Item), text = OwnFolders.Text(good, Text);
            var change = new ShopChange(item.Length > 0 ? item : null, Whole(Price, 1, MostPrice), Whole(Stock, Always, MostStock), text.Length > 0 ? text : null);
            if (change.Any) changes[at] = change;

            int? Whole(string key, int least, int most)
            {
                if (good[key] is not { } given) return null;
                if (given is JsonValue single && single.TryGetValue(out int whole) && whole >= least && whole <= most) return whole;
                problems?.Add($"{Shown(shop)}: the {key} of number {number} is no whole number from {least} to {most}. It is as in the game.");
                return null;
            }
        }
        return changes;
    }

    /// <summary>Changes one of the goods: one key of it, or with null as the value, the key taken out.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Set(string projectDir, string shop, int number, string key, JsonNode? value)
    {
        var root = Root(projectDir, shop);
        string at = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (root[Goods] is not JsonObject goods) root[Goods] = goods = [];
        if (goods[at] is not JsonObject good) goods[at] = good = [];
        if (value is null) good.Remove(key);
        else good[key] = value;
        if (good.Count == 0) goods.Remove(at);
        Write(projectDir, shop, root);
    }

    /// <summary>Gives a shop the changes of another, in place of its own.</summary>
    public static void Copy(string projectDir, string from, string to)
    {
        var root = Root(projectDir, to);
        root[Goods] = Root(projectDir, from)[Goods]?.DeepClone();
        Write(projectDir, to, root);
    }

    /// <summary>Changes the names of items in a shop: <paramref name="change"/> gets each and gives what it is called now.</summary>
    /// <returns>Whether the shop names one that changed.</returns>
    internal static bool Rename(string projectDir, string shop, Func<string, string> change)
    {
        var root = Root(projectDir, shop);
        bool any = false;
        foreach (var good in (root[Goods] as JsonObject ?? []).Select(pair => pair.Value).OfType<JsonObject>().ToList())
            if (OwnFolders.Text(good, Item) is { Length: > 0 } was && change(was) is var now && now != was)
            {
                good[Item] = now;
                any = true;
            }
        if (any) Write(projectDir, shop, root);
        return any;
    }

    static JsonObject Root(string projectDir, string shop)
    {
        string file = Disk(projectDir, shop);
        if (!File.Exists(file)) return [];
        try { return JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new InvalidDataException($"{Shown(shop)} is not a shop's file."); }
        catch (JsonException ex) { throw new InvalidDataException($"{Shown(shop)} could not be read: {ex.Message}"); }
    }

    /// <summary>What of a file is different in a shop, as its text: the goods in the order of their numbers. Empty for nothing.</summary>
    static void Write(string projectDir, string shop, JsonObject root)
    {
        if (root[Goods] is JsonObject goods)
        {
            root.Remove(Goods);
            if (goods.Count > 0)
                root[Goods] = new JsonObject(goods.OrderBy(pair => int.TryParse(pair.Key, out int at) ? at : int.MaxValue).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new KeyValuePair<string, JsonNode?>(pair.Key, pair.Value?.DeepClone())));
        }
        else root.Remove(Goods);
        string file = Disk(projectDir, shop);
        bool there = File.Exists(file);
        if (root.Count == 0)
        {
            if (!there) return;
            RunJournal.Writing(file);
            File.Delete(file);
            return;
        }
        string text = root.ToJsonString(Indented) + "\n";
        if (there && File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }
}
