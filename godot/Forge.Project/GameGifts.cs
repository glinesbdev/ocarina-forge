using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Which items the game shows over Link as he gets one that a mod gives. Its pickup window is for what has a number: it looks the
/// item up in the bag's table (<c>RSDB/PouchActorInfo</c>), a bundle as what is in it, and does nothing for one that is not
/// <c>PouchStockable</c>, nor for one the game counts in a way of its own. So a sword, a tunic or a key item is never shown.
/// </summary>
/// <param name="dump">The author's game.</param>
/// <param name="projectDir">The project, for its own items. Without one they are not known.</param>
public sealed class GameGifts(DumpFolder dump, string projectDir = "")
{
    const string Table = "PouchActorInfo", DungeonItem = "Item_Dungeon_";

    /// <summary>What the game counts elsewhere, and has no picture of in this window.</summary>
    static readonly HashSet<string> CountedElsewhere = ["SmallKey", "HeartContainer", "HeartPiece", "TokenGold"];

    /// <summary>Whether the game shows an item, by its name in a rule's box. Null for one that is not known: a function's input, or a name the game has not got.</summary>
    public bool? Shows(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || Blocks.InputOf(name) is not null) return null;
        return Blocks.IsOwn(name, out string id) ? ShowsOwn(id) : Row(name) is { } row ? Shows(row) : null;
    }

    /// <summary>All the items the game shows, by their names in a rule's box: the game's, then the project's own.</summary>
    public IReadOnlyList<string> All() =>
    [
        .. ActorLooks.Rows(dump, Table).Where(entry => Shows(entry.Value)).Select(entry => entry.Key).Order(StringComparer.Ordinal),
        .. projectDir.Length == 0 ? [] : OwnItems.Ids(projectDir).Where(id => ShowsOwn(id) == true).Order(StringComparer.Ordinal).Select(OwnItems.Named),
    ];

    /// <summary>What the bag's table says of an item. (A dungeon's is named with its dungeon after it, and is in the table without.)</summary>
    Dictionary<string, object?>? Row(string item) => ActorLooks.Row(dump, Table, item)
        ?? (item.StartsWith(DungeonItem, StringComparison.Ordinal) && item.IndexOf('_', DungeonItem.Length) is var at and > 0 ? ActorLooks.Row(dump, Table, item[..at]) : null);

    bool Shows(Dictionary<string, object?> row)
    {
        if (row.GetValueOrDefault("BundleActor") is string { Length: > 0 } inside && Row(Path.GetFileName(inside).Split('.')[0]) is { } one) row = one;
        return row.GetValueOrDefault("PouchStockable") is true && !CountedElsewhere.Contains(row.GetValueOrDefault("PouchSpecialDeal") as string ?? "");
    }

    /// <summary>One of the project's own, by the row the export makes: that of the game's item it is made from, with what its use has it say.</summary>
    bool? ShowsOwn(string id)
    {
        if (projectDir.Length == 0) return null;
        try
        {
            if (!OwnItems.Ids(projectDir).Contains(id) || Row(OwnItems.Read(projectDir, id).From) is not { } from) return null;
            var row = new Dictionary<string, object?>(from, StringComparer.Ordinal);
            foreach (var (key, value) in OwnItemUse.Read(projectDir, id).Row(OwnItemFacter.Read(dump, OwnItems.Read(projectDir, id).From)) ?? new()) row[key] = value;
            return Shows(row);
        }
        // (its own page says what is wrong with it)
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or ImportException) { return null; }
    }
}

public sealed partial record BlockProject
{
    /// <summary>Which items the game shows as Link gets them, looked at only for a rule that shows what it gives. Null inside when the project has no game, and then nothing is said of them.</summary>
    public Lazy<GameGifts?>? Gifts { get; init; }

    /// <summary>Whether a script of the project's shows what was given on a screen, so that the function for it has to be there.</summary>
    public Lazy<bool>? AsksGave { get; init; }
}
