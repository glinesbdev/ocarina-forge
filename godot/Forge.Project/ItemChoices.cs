using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Every item that can be given to Link, the author's own and the game's, in one list for whatever names one: what a chest
/// holds, what an enemy drops, what a shop sells, what a conversation or a block gives. An own one is chosen and kept as
/// <c>:MoonDisc</c> (<see cref="OwnItems"/>); an export puts its name in the game there (<see cref="InGame"/>).
/// </summary>
public static class ItemChoices
{
    /// <summary>The headings of the lists, as a menu shows them.</summary>
    public const string Yours = "Your items", Games = "The game's items";

    static readonly Dictionary<string, IReadOnlyList<string>> KnownGames = [];

    /// <summary>The author's items first, then the game's, each under its heading. A list without any is left out.</summary>
    /// <param name="dump">Null when the project has none: only the author's are listed then.</param>
    public static IReadOnlyList<(string Heading, IReadOnlyList<string> Values)> All(DumpFolder? dump, string projectDir)
    {
        var lists = new List<(string, IReadOnlyList<string>)>();
        if (Own(projectDir) is { Count: > 0 } own) lists.Add((Yours, own));
        if (dump is not null && Game(dump) is { Count: > 0 } game) lists.Add((Games, game));
        return lists;
    }

    /// <summary>The author's own items as they are named among the game's: <c>:MoonDisc</c>.</summary>
    public static IReadOnlyList<string> Own(string projectDir) => [.. OwnItems.Ids(projectDir).Select(OwnItems.Named)];

    /// <summary>The game's items that go in Link's bag: those a chest names, with a file and a row in the bag's table.</summary>
    public static IReadOnlyList<string> Game(DumpFolder dump)
    {
        lock (KnownGames)
            if (KnownGames.TryGetValue(dump.Root, out var known)) return known;
        var rows = GroundPickups.PouchRows(dump);
        IReadOnlyList<string> found = [.. dump.Files("Pack/Actor", "Item_*.pack*").Select(file => Path.GetFileName(file).Split('.')[0]).Distinct()
            .Where(rows.ContainsKey).Order(StringComparer.Ordinal)];
        lock (KnownGames) KnownGames[dump.Root] = found;
        return found;
    }

    /// <summary>
    /// What is wrong with an own item that is named somewhere, as a sentence, or null. The game's own names are not looked at.
    /// </summary>
    public static string? Problem(DumpFolder? dump, string projectDir, string? named)
    {
        if (named is not [':', .. var said]) return null;
        return OwnItemExport.Problem(dump, projectDir, said) is { } problem ? $"An export leaves this out: {problem}." : null;
    }

    /// <summary>The same for a list or a card that asks again and again: each item is looked at once.</summary>
    /// <param name="dump">Opened when the first own item is asked about.</param>
    public static Func<string, string?> Problems(Lazy<DumpFolder?> dump, string projectDir)
    {
        var known = new Dictionary<string, string?>(StringComparer.Ordinal);
        return named => known.TryGetValue(named, out string? said) ? said : known[named] = Problem(dump.Value, projectDir, named);
    }

    /// <summary>What an item is called on the screen: the name the player reads where there is one, else its own.</summary>
    public static string Shown(DumpFolder? dump, string projectDir, string named)
    {
        if (OwnItems.IdOf(named) is { } id)
            try { return OwnItemEdits.NameOf(OwnItems.Read(projectDir, id)); }
            catch (InvalidDataException) { return id; }
        return dump is not null && OwnItemFacter.NameOf(dump, named) is { Length: > 0 } name ? name : named;
    }

    /// <summary>
    /// The name an item has in the game, for an export: the game's own as it is, an own one by its name there. Null for an own
    /// one that is not in the mod, which the caller says and leaves out.
    /// </summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="usable">The items the mod has (<see cref="OwnItemExport.Usable"/>).</param>
    public static string? InGame(string modId, IReadOnlyDictionary<string, OwnItem> usable, string named) => OwnItems.InGame(modId, usable.Values, named);
}
