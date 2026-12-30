namespace OcarinaForge.Project;

/// <summary>
/// How many of an item Link can have at most. What his bags hold, the game itself keeps as a number each
/// (<c>PouchContentMaxNum.Bomb</c>, 0 while he has no bag for it), so a bag of the author's own counts too. The game's files
/// name these flags by their hash alone; the names here give those hashes, and saves the game wrote have the bags' sizes there.
/// </summary>
public static class CarryLimits
{
    /// <summary>What the flags' names begin with.</summary>
    public const string Flag = "PouchContentMaxNum.";

    /// <summary>What a rupee's name begins with, whichever it is: the wallet says how many fit.</summary>
    public const string Rupee = "Obj_Rupee_";

    /// <summary>The items a bag holds, each with its number of the game's (<c>MaxNumGameData</c> of the game's <c>PouchActorInfo</c>).</summary>
    public static readonly IReadOnlyList<(string Item, string Number)> Bags =
    [
        ("Item_Arrow_Normal", "Arrow"), ("Item_Bomb", "Bomb"), ("Item_Bombchu", "Bomb"), ("Item_DekuNut", "DekuNut"), ("Item_DekuSeed", "DekuSeed"), ("Item_DekuStick", "DekuStick"),
        ("Obj_Bomb", "Bomb"), ("Obj_DekuNut", "DekuNut"), ("Obj_DekuStick", "DekuStick"),
    ];

    /// <summary>The items of which Link can always have the same number (<c>FixedMaxNum</c> of an item's own file).</summary>
    public static readonly IReadOnlyList<(string Item, int Most)> Fixed = [("Item_MagicBean", 10), ("Item_ScrubBusinessSeed", 30), ("Item_Token_Gold", 100)];

    /// <summary>Whether there is a most of one of the game's items. For one of the author's own, ask of what it is made from.</summary>
    public static bool Has(string item) => item.StartsWith(Rupee, StringComparison.Ordinal) || CodeOf(item) is not null;

    static string? CodeOf(string item) => Bags.FirstOrDefault(entry => entry.Item == item) is { Number: { } number } ? $"\"{number}\""
        : Fixed.FirstOrDefault(entry => entry.Item == item) is { Item: not null, Most: var most } ? $"{most}" : null;

    /// <summary>The script's function that says how many of an item Link can have: <c>mostOf(item)</c>. It reads <c>flags</c>.</summary>
    /// <param name="own">The author's own items by their ids, with what each is made from.</param>
    /// <param name="counted">Those of them that have a number of their own (<see cref="OwnItemUse"/>), whatever they are made from.</param>
    public static IEnumerable<string> Code(IEnumerable<KeyValuePair<string, string>> own, IReadOnlyDictionary<string, int>? counted = null) =>
    [
        "/** What limits how many Link can carry: one of the game's own numbers, which his bag sets, or always the same. */",
        "const limits: Record<string, string | number> = {",
        .. Bags.Select(entry => entry.Item).Concat(Fixed.Select(entry => entry.Item)).Select(item => $"  {item}: {CodeOf(item)},"),
        .. own.Select(item => (item.Key, Code: counted?.TryGetValue(item.Key, out int most) == true ? $"{most}" : CodeOf(item.Value))).Where(item => item.Code is not null)
            .OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => $"  {item.Key}: {item.Code},"),
        "};",
        "",
        "/** How many of an item Link can carry: 0 while he has no bag for it, and for what nothing limits. */",
        "function mostOf(item: string): number {",
        // (one of the mod's own has a word, the mod's and its own as its name in the game)
        $"  const limit = item.startsWith(\"{Rupee}\") ? \"Rupee\" : limits[/_M[0-9a-f]{{8}}_(\\w+)$/.exec(item)?.[1] ?? item] ?? 0;",
        "  if (typeof limit === \"number\") return limit;",
        $"  const flag = `{Flag}${{limit}}`;",
        "  return flags.has(flag) ? flags.get(flag) : 0;",
        "}",
        "",
    ];
}
