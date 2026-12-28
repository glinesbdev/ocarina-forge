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
/// The author's changes to shops, a file each: <c>mod/shops/&lt;shop&gt;.json</c>. It holds only what is different of the game's list
/// of goods (<see cref="ShopFacter"/>). There are three kinds of shop:
/// <list type="bullet">
/// <item>One of the game's, by the name of its list: <c>Npc_Kokiri_001_Shop_Child</c>. Without changes it has no file.</item>
/// <item>The shop of a shopkeeper the author added to a map, by the map's name before the list's: <c>Zz01_Village.Npc_Kokiri_001_Shop_Child</c>.</item>
/// <item>The shop of an actor of the author's own that is made from a shopkeeper: <c>:Robin.Npc_Kokiri_001_Shop_Child</c>. It is in the actor's file.</item>
/// </list>
/// The last two have what the author changed of the game's shop until something is changed there. From then on the two are apart.
/// </summary>
public static class Shops
{
    public const string Folder = "shops", Goods = "goods", SharedKey = "shared";
    public const string Item = "item", Price = "price", Stock = "stock", Text = "text";

    /// <summary>The stock of what is never sold out.</summary>
    public const int Always = -1;
    public const int MostStock = 99, MostPrice = OwnItemEdits.MostPrice;

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The shop of a shopkeeper the author added to a map.</summary>
    /// <param name="map">The map's name without an age (<see cref="MapPaths"/>).</param>
    /// <param name="list">The game's list of goods.</param>
    public static string OfMap(string map, string list) => $"{map}.{list}";

    /// <summary>The shop of an actor of the author's own.</summary>
    public static string OfActor(string actor, string list) => $":{actor}.{list}";

    /// <summary>The game's list a shop begins as, and whose it is: a map's name, an own actor's with a colon, or empty for the game's.</summary>
    public static (string Owner, string List) Split(string shop) =>
        shop.LastIndexOf(".Npc_", StringComparison.Ordinal) is > 0 and var at ? (shop[..at], shop[(at + 1)..]) : ("", shop);

    /// <summary>Whether it is one of the game's.</summary>
    public static bool IsGames(string shop) => Split(shop).Owner.Length == 0;

    /// <summary>The actor of the author's own whose shop it is, or null.</summary>
    public static string? ActorOf(string shop) => Split(shop).Owner is [':', .. var actor] ? actor : null;

    /// <summary>The file below the project's folder, as a message names it too.</summary>
    public static string Shown(string shop) => ActorOf(shop) is { } actor ? $"{OwnActors.Folder}/{actor}/{OwnActors.File}" : $"{ModOverlay.Folder}/{Folder}/{shop}.json";

    static string Disk(string projectDir, string shop) => Path.Combine(ModOverlay.Path(projectDir), Folder, shop + ".json");

    /// <summary>The shop a file of <c>mod/</c> is the changes of, by its path below that, or null.</summary>
    public static string? IdOf(string path) => path.Split('/') is [Folder, var file] && file.EndsWith(".json", StringComparison.Ordinal)
        && Valid(file[..^".json".Length]) ? file[..^".json".Length] : null;

    /// <summary>Whether a name can be one of the game's lists of goods, which are named for their shopkeepers (<c>Npc_Kokiri_001_Shop_Child</c>), or a map's shop.</summary>
    static bool Valid(string shop) => shop.Length <= 200 && Split(shop) is var (map, list) && list.StartsWith("Npc_", StringComparison.Ordinal)
        && list.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && (map.Length == 0 || map == ProjectPaths.Safe(map));

    /// <summary>The shops with a file of their own in <c>mod/shops</c>: the game's, and those of maps.</summary>
    public static List<string> All(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.json")
            .Select(file => IdOf($"{Folder}/{Path.GetFileName(file)}")).OfType<string>().Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The shop whose changes a shop has: itself, or the game's as long as nothing was changed in one of the author's.
    /// </summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static string Source(string projectDir, string shop) => IsGames(shop) || Root(projectDir, shop)[Goods] is not null ? shop : Split(shop).List;

    /// <summary>Whether the shopkeepers the author added to a map keep the game's shop, with its goods and its stock, and not one of the map's own.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static bool Shared(string projectDir, string shop) => Root(projectDir, shop)[SharedKey] is JsonValue value && value.TryGetValue(out bool shared) && shared;

    /// <summary>Has a map's shop be the game's, or one of its own again, with what was changed in it before.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Share(string projectDir, string shop, bool shared)
    {
        var root = Root(projectDir, shop);
        root.Remove(SharedKey);
        if (shared) root[SharedKey] = true;
        Write(projectDir, shop, root);
    }

    /// <summary>
    /// Keeps the changes of the game's shop in one of the author's only: this one has them as its own, if it has none yet, and
    /// the game's has none any more.
    /// </summary>
    /// <exception cref="InvalidDataException">A file could not be read, and both are left as they are.</exception>
    public static void Keep(string projectDir, string shop)
    {
        string list = Split(shop).List;
        var root = Root(projectDir, shop);
        var games = Root(projectDir, list);
        root[Goods] ??= games[Goods]?.DeepClone() ?? new JsonObject();
        Write(projectDir, shop, root);
        games.Remove(Goods);
        Write(projectDir, list, games);
    }

    /// <summary>The changes of a shop by the number of the goods, from 0. Empty for a shop as in the game.</summary>
    /// <param name="problems">Told what cannot be read, which is then as in the game.</param>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static SortedDictionary<int, ShopChange> Read(string projectDir, string shop, ICollection<string>? problems = null)
    {
        var changes = new SortedDictionary<int, ShopChange>();
        shop = Source(projectDir, shop);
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

    /// <summary>
    /// Changes one of the goods: one key of it, or with null as the value, the key taken out. The first change in a shop of the
    /// author's own gives it what the game's shop has now, so that all else in it stays.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Set(string projectDir, string shop, int number, string key, JsonNode? value)
    {
        var root = Root(projectDir, shop);
        if (Source(projectDir, shop) is var source && source != shop) root[Goods] = Root(projectDir, source)[Goods]?.DeepClone();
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
        root[Goods] = Root(projectDir, Source(projectDir, from))[Goods]?.DeepClone() ?? new JsonObject();
        Write(projectDir, to, root);
    }

    static JsonObject Root(string projectDir, string shop)
    {
        if (ActorOf(shop) is { } actor) return OwnActors.Root(projectDir, actor);
        string file = Disk(projectDir, shop);
        if (!File.Exists(file)) return [];
        try { return JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new InvalidDataException($"{Shown(shop)} is not a shop's file."); }
        catch (JsonException ex) { throw new InvalidDataException($"{Shown(shop)} could not be read: {ex.Message}"); }
    }

    /// <summary>
    /// Writes what is different in a shop, the goods in the order of their numbers. One of the game's with nothing left has no
    /// file. One of the author's own that has goods as in the game says so, or it would have those of the game's shop.
    /// </summary>
    static void Write(string projectDir, string shop, JsonObject root)
    {
        if (root[Goods] is JsonObject goods)
        {
            root.Remove(Goods);
            if (goods.Count > 0 || !IsGames(shop))
                root[Goods] = new JsonObject(goods.OrderBy(pair => int.TryParse(pair.Key, out int at) ? at : int.MaxValue).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new KeyValuePair<string, JsonNode?>(pair.Key, pair.Value?.DeepClone())));
        }
        else root.Remove(Goods);
        if (ActorOf(shop) is { } actor)
        {
            OwnActors.Set(projectDir, actor, Goods, root[Goods]?.DeepClone());
            return;
        }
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
