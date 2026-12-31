using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>An item of the author's own, made from one of the game's (<see cref="OwnItems"/>).</summary>
/// <param name="Id">Its id: its folder's name, and its id in the mod.</param>
/// <param name="From">The game's item it is a copy of, which it is used like.</param>
/// <param name="Name">What the player reads as its name, or empty for its id in words (<see cref="OwnItemEdits.NameOf"/>).</param>
public sealed record OwnItem(string Id, string From, string Name = "");

/// <summary>
/// The author's own items, new to the game. Each is a folder <c>res://items/&lt;id&gt;/</c> with <c>item.json</c>, which says
/// what it is made from and what is different, and its pictures. An export declares each with Longshot's <c>item()</c>.
/// <para>
/// Wherever an item of the game can be named (what a chest holds, what a conversation gives, a block), one of the author's own
/// is named by its id with a colon: <c>:MoonDisc</c>. Its name in the game holds a word made of the mod's id, so only the
/// export puts that there (<see cref="InGame"/>).
/// </para>
/// </summary>
public static class OwnItems
{
    public const string Folder = "items", File = "item.json";

    /// <summary>The keys of <see cref="File"/> that <see cref="Read"/> knows. A feature may keep more of its own beside them.</summary>
    public const string From = "from", Name = "name";

    public static readonly OwnFolders Files = new(Folder, File, "Item", "an item's");

    public static string GameName(string modId, OwnItem item) => OwnFolders.GameName(modId, item.From, item.Id);

    public static string Disk(string projectDir, string id, string file) => Files.Disk(projectDir, id, file);

    /// <summary>The file as a message names it.</summary>
    public static string Shown(string id) => Files.Shown(id);

    /// <summary>The project's own items, by their ids: the folders with an <c>item.json</c>.</summary>
    public static List<string> Ids(string projectDir) => Files.Ids(projectDir);

    /// <summary>An id made of a name (<c>moon disc</c>: <c>MoonDisc</c>) that no item, actor or object of the author's has: a mod has one list of them.</summary>
    public static string NewId(string projectDir, string name)
    {
        var others = OwnActors.Ids(projectDir).Concat(OwnProps.Ids(projectDir)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return OwnIds.New(name, "Item", id => others.Contains(id) || Directory.Exists(Path.Combine(projectDir, Folder, id)));
    }

    /// <exception cref="InvalidDataException">Its file could not be read, or does not say what it is made from.</exception>
    public static OwnItem Read(string projectDir, string id)
    {
        var root = Root(projectDir, id);
        string from = OwnFolders.Text(root, From);
        if (from.Length == 0) throw new InvalidDataException($"{Shown(id)} does not say which of the game's items it is made from (\"{From}\").");
        return new OwnItem(id, from, OwnFolders.Text(root, Name));
    }

    /// <summary>Every own item of the project that can be read. What is wrong with another is said in <paramref name="warnings"/>.</summary>
    public static List<OwnItem> All(string projectDir, ICollection<string>? warnings = null)
    {
        var all = new List<OwnItem>();
        foreach (string id in Ids(projectDir))
            try { all.Add(Read(projectDir, id)); }
            catch (InvalidDataException ex) { warnings?.Add(ex.Message); }
        return all;
    }

    /// <summary>Everything an item's file says, also what <see cref="Read"/> does not know. Empty for a file that is not there.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static JsonObject Root(string projectDir, string id) => Files.Root(projectDir, id);

    /// <summary>Writes one key of an item's file and leaves the others as they are. Null, or an empty text, takes it out.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Set(string projectDir, string id, string key, JsonNode? value) => Files.Set(projectDir, id, key, value);

    // ---- naming one where the game's items are named ----

    /// <summary>How an own item is named among the game's: <c>:MoonDisc</c>.</summary>
    public static string Named(string id) => ":" + id;

    /// <summary>
    /// Whether the item a value names (<see cref="GameValues.ItemOf"/>) is one of the mod's own: the game's own names have a _, which
    /// an id cannot have, but for this one.
    /// </summary>
    public static bool IsOwnId(string item) => OwnIds.Valid(item) && item != "NormalArrow";

    /// <summary>The id of an own item by how it is named among the game's, or null for a name of the game.</summary>
    public static string? IdOf(string? named) => named is [':', .. var id] && OwnIds.Valid(id) ? id : null;

    /// <summary>
    /// The name an item has in the game: one of the game's own is given back as it is. Null for an own one the project has
    /// not got, or whose file cannot be read.
    /// </summary>
    /// <param name="own">The project's own items (<see cref="All"/>).</param>
    public static string? InGame(string modId, IEnumerable<OwnItem> own, string named) => named is not [':', ..] ? named
        : IdOf(named) is { } id && own.FirstOrDefault(item => item.Id == id) is { } found ? GameName(modId, found) : null;
}
