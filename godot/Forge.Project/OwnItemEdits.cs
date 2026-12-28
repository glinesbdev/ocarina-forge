using System.Text;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// What is different of an item of the author's own beside its name (<see cref="OwnItem"/>). A value that is null, or empty, is
/// as the game's item has it.
/// </summary>
/// <param name="Description">What the bag and the box around it when Link gets it say of it.</param>
/// <param name="GetMessage">What is said when Link gets it.</param>
/// <param name="Icon">The PNG in the item's folder that is its icon.</param>
/// <param name="Bag">Where the bag shows it: <see cref="OwnPage"/>, <see cref="OwnSquare"/>, or the game's item whose square it is
/// in too. Empty: that of the item it is made from.</param>
/// <param name="Carry">How many Link can carry with it, for an item that is a bag.</param>
/// <param name="Look">Another game model, or the author's pictures, which lie in the item's folder.</param>
public sealed record OwnItemEdits(string Description, string GetMessage, string Icon, string Bag, int? BuyPrice, int? SellPrice, int? Carry, ActorLook Look)
{
    /// <summary>The keys of <see cref="OwnItems.File"/>.</summary>
    public const string DescriptionKey = "description", GetMessageKey = "getMessage", IconKey = "icon", BagKey = "bag", BuyPriceKey = "buyPrice",
        SellPriceKey = "sellPrice", CarryKey = "carry", LookKey = "look";

    /// <summary>What <see cref="Bag"/> says of an item with a square to itself.</summary>
    public const string OwnSquare = "own";

    /// <summary>What <see cref="Bag"/> says of an item on the mod's own page of the + menu (<see cref="OwnItemPage"/>). A new item is there.</summary>
    public const string OwnPage = "page";

    public const int MostPrice = 999, MostCarry = 999;

    /// <summary>What the file of an item says. A value that cannot be is as if it were not there, and is said.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static OwnItemEdits Read(string projectDir, string id, ICollection<string>? warnings = null)
    {
        var root = OwnItems.Root(projectDir, id);
        int? Whole(string key, int least, int most)
        {
            if (root[key] is not { } node) return null;
            if (node is JsonValue value && value.TryGetValue<double>(out var number) && number == Math.Floor(number) && number >= least && number <= most)
                return (int)number;
            warnings?.Add($"{OwnItems.Shown(id)}: \"{key}\" is no whole number from {least} to {most}, so it is left out.");
            return null;
        }
        string icon = OwnFolders.Text(root, IconKey);
        if (icon.Length > 0 && Path.GetFileName(icon) != icon)
        {
            warnings?.Add($"{OwnItems.Shown(id)}: \"{IconKey}\" is no picture beside it, so it is left out.");
            icon = "";
        }
        return new OwnItemEdits(OwnFolders.Text(root, DescriptionKey), OwnFolders.Text(root, GetMessageKey), icon, OwnFolders.Text(root, BagKey),
            Whole(BuyPriceKey, 0, MostPrice), Whole(SellPriceKey, 0, MostPrice), Whole(CarryKey, 1, MostCarry),
            root[LookKey] is JsonObject look ? ActorLooks.Parse(look) with { Mesh = null } : ActorLook.None);
    }

    /// <summary>The folder of an item's pictures: its own.</summary>
    public static string Pictures(string projectDir, string id) => Path.Combine(projectDir, OwnItems.Folder, id);

    /// <summary>What <see cref="LookKey"/> says of a look, or null for the game's.</summary>
    public static JsonNode? LookNode(ActorLook look) => look.IsEmpty ? null : ActorLooks.Json(look);

    /// <summary>The look with a PNG in place of a texture, copied into the item's folder.</summary>
    /// <param name="fromGame">The PNG is one Forge saved from the game: left out until it is painted over, and the mod is then not to share.</param>
    /// <exception cref="InvalidOperationException">Longshot does not take the picture.</exception>
    public static ActorLook Painted(string projectDir, string id, string texture, string png, bool fromGame) =>
        ActorLooks.Painted(Read(projectDir, id).Look, Pictures(projectDir, id), texture, png, fromGame, out _);

    /// <summary>
    /// Copies a PNG into the item's folder for its icon, unless it is there. Returns the name <see cref="IconKey"/> gets.
    /// </summary>
    /// <exception cref="InvalidOperationException">It cannot be an icon.</exception>
    public static string TakeIcon(string projectDir, string id, string png)
    {
        if (IconProblem(png) is { } problem) throw new InvalidOperationException($"{Path.GetFileName(png)}: {problem}.");
        string folder = Pictures(projectDir, id), name = Path.GetFileName(png), target = Path.Combine(folder, name);
        if (string.Equals(Path.GetFullPath(png), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return name;
        // (another picture of that name may be one of its look)
        byte[] data = File.ReadAllBytes(png);
        for (int n = 2; File.Exists(target) && !File.ReadAllBytes(target).AsSpan().SequenceEqual(data); n++)
            target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)}{n}.png");
        RunJournal.Writing(target);
        File.WriteAllBytes(target, data);
        return Path.GetFileName(target);
    }

    /// <summary>Why a picture cannot be an icon, or null.</summary>
    public static string? IconProblem(string png)
    {
        if (!File.Exists(png)) return "the picture is not there";
        if (ActorLooks.PngProblem(png) is { } problem) return problem;
        Span<byte> head = stackalloc byte[24];
        using var stream = File.OpenRead(png);
        stream.ReadExactly(head);
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[16..]), height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[20..]);
        return width == height ? null : $"an icon is as wide as it is high, and this one is {width} x {height}";
    }

    /// <summary>What the player reads for an item that was given no name: its id in words, <c>Moon Disc</c> for <c>MoonDisc</c>.</summary>
    public static string Words(string id)
    {
        var words = new StringBuilder();
        for (int at = 0; at < id.Length; at++)
        {
            if (at > 0 && (char.IsAsciiLetterUpper(id[at]) && (!char.IsAsciiLetterUpper(id[at - 1]) || at + 1 < id.Length && char.IsAsciiLetterLower(id[at + 1]))
                || char.IsAsciiDigit(id[at]) && !char.IsAsciiDigit(id[at - 1]))) words.Append(' ');
            words.Append(id[at]);
        }
        return words.ToString();
    }

    /// <summary>The name an item has in the game.</summary>
    public static string NameOf(OwnItem item) => item.Name.Length > 0 ? item.Name : Words(item.Id);
}
