namespace OcarinaForge.Project;

/// <summary>
/// The blocks of the mod's own items that Link uses (<see cref="OwnItemUse"/>). They are a class of their own because the
/// catalogs (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class OwnItemBlocks
{
    public static readonly BlockKind Uses = new("own-item-used", "Link uses an item of yours",
        $"items.<name>.used.on(fn) of the mod's {OwnItemEvents.Generated}", "input.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. For your own items, not the game's: as Link uses one from Quick Select, before one of it is used up. After a load the item "
        + "has to be selected again, and ZL and ZR are the mod's while it is selected.");

    public const string Hint = "any item of yours";

    /// <summary>Where the use of an item is chosen, for a project that has no such item.</summary>
    public const string WhereMade = "None of your items does anything yet when Link uses it. To make one: right click in FileSystem, Create New, Item..., then choose \"When Link uses it\" in the Inspector.";
}

public static partial class BlockEvents
{
    /// <summary>One of the mod's own items is used: Forge's own script says it, not an event of the game.</summary>
    static BlockEvent OwnItemUsed() => new("item-used", "Link uses an item of yours", OwnItemBlocks.Uses, "item", false, "whenUsed({0}, (e) => {", "", "", "",
        "When Link uses {0}", "When Link uses an item of yours", OwnItemBlocks.Hint,
        "One of your own items that does something when Link uses it (\"When Link uses it\" in its Inspector): pick one from the list, or drag its file here. Empty means any of them.",
        "used {item:file}", [new("item:name", "e.item", Module: "", Shows: "item"), new("item:file", "e.item", Module: "")]);
}

public sealed partial record BlockProject
{
    /// <summary>The mod's own items that do something when Link uses them. Null when the project is not known, and then nothing is said of them.</summary>
    public Lazy<IReadOnlyCollection<string>>? Used { get; init; }

    /// <summary>How many Link can have of the own items that have a number of their own, which a bag of the game's does not set.</summary>
    public Lazy<IReadOnlyDictionary<string, int>>? OwnMost { get; init; }
}

public static partial class Blocks
{
    /// <summary>A box names an own item with a colon before it (<c>:StarBomb</c>) and a text without: said, or the game would show the braces.</summary>
    static string? OwnItemHoleProblem(string text) => text.IndexOf("{item::", StringComparison.Ordinal) is var at && at < 0 ? null
        : $"in a text an item of yours has no colon before its name: write {{item:{text[(at + 7)..].Split('}')[0]}}}.";

    /// <summary>
    /// The function that gives an item of the mod's own that has a number of its own: no more than Link has room for, since Longshot
    /// says only of the game's ammunition what becomes of the rest. Empty when no rule gives one.
    /// </summary>
    /// <param name="given">The items the rules give, as their boxes have them.</param>
    /// <param name="takes">Whether rules take items too: the game counts a take a frame later, and it makes room at once.</param>
    static List<string> CountedGiftHelper(IReadOnlyCollection<string> given, bool takes, BlockProject project)
    {
        bool any = given.Any(name => InputOf(name) is not null);
        var counted = (project.OwnMost?.Value ?? new Dictionary<string, int>()).Where(item => any || given.Any(name => IsOwn(name, out string id) && id == item.Key))
            .OrderBy(item => item.Key, StringComparer.Ordinal).ToList();
        return counted.Count == 0 ? [] :
        [
            "// The items of this mod's that have a number of their own, with how many Link can carry. What he has no room for is not given.",
            "function countedMost(item: string): number {",
            .. counted.Select(item => $"  if (item === own({Quote(item.Key)})) return {item.Value};"),
            "  return 0;",
            "}",
            "const countedComing: Record<string, number> = {};",
            "function giveCounted(item: string, count: number) {",
            "  try {",
            "    const most = countedMost(item), coming = countedComing[item] ?? 0;",
            .. takes ? new[]
            {
                "    // (what a rule took in this frame is still counted by the game)",
                "    const took = leftOf[item], has = took && took[0] === (player.state()?.frame ?? 0) ? took[1] : items.held(item) ?? 0;",
            } : ["    const has = items.held(item) ?? 0;"],
            "    const fits = Math.min(count, most - has - coming);",
            "    if (fits < count) log.info(`${count - Math.max(fits, 0)} of ${item} not given: Link can carry ${most}.`);",
            "    if (fits < 1) return;",
            "    const given = items.grant(item, { count: fits, show: true });",
            "    countedComing[item] = coming + fits;",
            "    given.catch((err) => log.warn(`Cannot give ${item}: ${err}`)).then(() => { countedComing[item] -= fits; });",
            "  } catch (err) {",
            "    log.warn(`Cannot give ${item}: ${err}`);",
            "  }",
            "}",
            "",
        ];
    }

    /// <summary>What is wrong with an item a rule waits for the use of, as the project has it now; null when nothing is.</summary>
    static string? UsedItemProblem(string item, BlockProject project)
    {
        if (!IsOwn(item, out string id)) return $"{item} is an item of the game's. Only for your own items a rule can tell that Link uses them.";
        return project.Used is null || project.Used.Value.Contains(id) || project.ItemProblem?.Invoke(item.Trim()) is not null ? null
            : $"nothing is chosen for when Link uses {id}, so no rule hears of it. Select its file, and choose \"When Link uses it\" in the Inspector.";
    }

    /// <summary>
    /// The function that has a rule run as Link uses an item. The script of the mod's items knows them by their ids, and the rules
    /// and what they do by their names in the game.
    /// </summary>
    static List<string> UsedHelper(IReadOnlyList<BlockRow> done, BlockProject project)
    {
        var ids = project.Used is { } used ? used.Value
            : done.Where(row => row.When.Kind == "item-used").SelectMany(row => WaitsFor(row.When)).Select(name => IsOwn(name, out string id) ? id : "").Where(id => id.Length > 0).Distinct().ToList();
        return
        [
            "// Link uses an item of this mod's: the one of that name, or any of them. A rule only hears of it: it never keeps him from it.",
            "function whenUsed(item: string, run: (e: { item: string }) => void) {",
            "  const all: Record<string, { used: { on(fn: () => void): unknown } } | undefined> = ownItems;",
            $"  for (const [id, name] of [{string.Join(", ", ids.Order(StringComparer.Ordinal).Select(id => $"[{Quote(id)}, own({Quote(id)})]"))}])",
            "    if (item === \"\" || item === name) all[id]?.used.on(() => { run({ item: name }); });",
            "}",
            "",
        ];
    }
}
