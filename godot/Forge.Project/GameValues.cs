using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// One value of the game, by the name it has everywhere: what it is of, a colon, and what of it (<c>link:hearts</c>,
/// <c>actor:name</c>). In braces it stands in a text, and without them where only a value goes.
/// </summary>
/// <param name="Words">What it is, for a list.</param>
/// <param name="Number">A number, which can be compared and fill a bar, and not words.</param>
/// <param name="Most">The value that is the most this one can be, or null when only the author knows.</param>
/// <param name="Shows">It is the name the game shows the player, in their language, of one of these: <c>actor</c>, <c>item</c> or <c>map</c>. Else null.</param>
/// <param name="Of">For such a name, the value with the game's own name of the same thing.</param>
public sealed record GameValue(string Name, string Words, bool Number = true, string? Most = null, string? Shows = null, string? Of = null)
{
    /// <summary>Whether it is written in digits, as a number and the time are.</summary>
    public bool Digits => Number || Name == GameValues.Clock;
}

/// <summary>
/// The names of the game's values, which a screen, a rule of Blocks and a line of a cutscene share. A value is written
/// <c>{thing:property}</c>, and one of a thing that has to be named <c>{thing:which:property}</c>: <c>{item:Item_Bomb:count}</c>. A
/// flag is nothing but its value, so it is <c>{flag:Name}</c>. A word alone in braces, <c>{amount}</c>, is an input of a function.
/// </summary>
public static class GameValues
{
    public const string Clock = "time:clock", FlagStart = "flag:", ItemStart = "item:";

    /// <summary>What can be read at any time, in the order of the lists. (What only a trigger brings is in <see cref="BlockEvents"/>, and what only some screens have in <see cref="ScreenValues"/>.)</summary>
    public static readonly IReadOnlyList<GameValue> All =
    [
        new("link:hearts", "Link's hearts", Most: "link:maxHearts"), new("link:maxHearts", "Link's most hearts"),
        new("link:health", "Link's health, 4 to a heart", Most: "link:maxHealth"), new("link:maxHealth", "Link's most health, 4 to a heart"),
        new("link:rupees", "Link's rupees", Most: "link:maxRupees"), new("link:maxRupees", "how many rupees Link's wallet holds"),
        new("link:magic", "Link's magic", Most: "link:maxMagic"), new("link:maxMagic", "Link's most magic"),
        new("link:age", "Link's age, child or adult", false),
        .. Worn("sword"), .. Worn("shield"), .. Worn("tunic"), .. Worn("mask"), .. Worn("boots"),
        new("map:name", "the map, as the game shows its name", false, Shows: "map", Of: "map:file"), new("map:file", "the map, by the game's own name", false),
        new("time:hour", "the hour of the day, such as 13.5"), new(Clock, "the time of day, such as 13:30", false),
        new("game:doing", "what the game is doing", false), new("cutscene:playing", "the cutscene playing", false), new("talk:open", "the conversation open", false),
    ];

    static GameValue[] Worn(string slot) =>
    [
        new($"link:{slot}:name", $"Link's {slot}, as the game shows its name", false, Shows: "item", Of: $"link:{slot}"), new($"link:{slot}", $"Link's {slot}, by the game's own name", false),
    ];

    /// <summary>A value in braces, or a function's input, in a text.</summary>
    public static readonly Regex InBraces = new(@"\{(\w+(?::[^:{}\r\n]+){0,2})\}", RegexOptions.Compiled);

    /// <summary>What stands in braces in a text, each once.</summary>
    public static IEnumerable<string> NamesIn(string text) => InBraces.Matches(text).Select(found => found.Groups[1].Value).Distinct(StringComparer.Ordinal);

    static readonly Regex ItemName = new(@"^\w+$", RegexOptions.Compiled);

    /// <summary>What a flag trigger brings of its flag, so that no flag is asked for by these.</summary>
    static readonly string[] OfFlag = ["value", "previous", "name"];

    /// <summary>The flag a value is of (<c>flag:Name</c>), or null for any other.</summary>
    public static string? FlagOf(string name) => name.StartsWith(FlagStart, StringComparison.Ordinal) && name[FlagStart.Length..] is var flag && FlagHooks.ValidFlag(flag) && !OfFlag.Contains(flag) ? flag : null;

    /// <summary>The item a value is of, and what of it: how many Link has (<c>count</c>), how many he can carry (<c>total</c>), or its name (<c>name</c>). Null for any other.</summary>
    public static (string Item, string What)? ItemOf(string name) => name.Split(':') is ["item", var item, ("count" or "total" or "name") and var what] && ItemName.IsMatch(item) ? (item, what) : null;

    /// <summary>A value that can be read at any time, one of a flag or an item among them; null for a name that is none.</summary>
    public static GameValue? Find(string name)
    {
        if (All.FirstOrDefault(value => value.Name == name) is { } found) return found;
        if (FlagOf(name) is { } flag) return new(name, $"the flag {flag}");
        return ItemOf(name) switch
        {
            (var item, "count") => new(name, $"how many {item} Link has", Most: Total(item)),
            (var item, "total") => new(name, $"how many {item} Link can carry"),
            (var item, _) => new(name, $"{item}, as the game shows its name", false, Shows: "item"),
            _ => null,
        };
    }

    public static string Count(string item) => $"{ItemStart}{item}:count";
    public static string Total(string item) => $"{ItemStart}{item}:total";
    public static string NameOf(string item) => $"{ItemStart}{item}:name";

    // ---- an item of the project's own by another name ----

    /// <summary>One of the project's own items in a value, in a text's braces or as all of a setting, as a scene and Forge's own files keep it too.</summary>
    static Regex OfItem(string id) => new($@"(?<=^|[{{""]){ItemStart}{Regex.Escape(id)}(?=:(?:count|total|name)\b)", RegexOptions.CultureInvariant);

    /// <summary>Whether a text, a setting or a whole file has a value of an own item.</summary>
    public static bool NamesItem(string kept, string id) => OfItem(id).IsMatch(kept);

    /// <summary>The same with the item's new id.</summary>
    public static string WithItem(string kept, string from, string to) => OfItem(from).Replace(kept, ItemStart + to);

    // ---- the names the game shows the player ----

    /// <summary>The import a script with <see cref="NamesCode"/> needs. (Blocks has a function of its own called <c>read</c>.)</summary>
    public const string NamesImport = "import { read as texts } from \"longshot/content\";";

    /// <summary>
    /// The script's functions that give a name as the game shows it: <c>nameOf(kind, file)</c>, empty until the game has
    /// answered, and <c>withNames(names, then)</c>, which waits for that. What the game has no name for is called what its file is.
    /// </summary>
    /// <param name="waits">With <c>withNames</c>.</param>
    public static List<string> NamesCode(bool waits) =>
    [
        "// The names the game shows the player, in their language. It reads a name once, and answers a moment later. What it has no name",
        "// for is called what the game's own files call it.",
        "type Kind = \"actor\" | \"item\" | \"map\";",
        "const shownNames = new Map<string, string>();",
        "const askedNames = new Map<string, Promise<void>>();",
        "async function askName(kind: Kind, file: string): Promise<void> {",
        "  let name: string | null = null;",
        "  try {",
        "    if (kind === \"map\") name = await texts.mapName(file);",
        "    // (a mod's copy of an item has a name of its own, and its files still name what it is a copy of)",
        "    else if (/^:|_M[0-9a-f]{8}_/.test(file)) name = await texts.actorName(file) ?? (await texts.item(file))?.name ?? null;",
        "    else name = (kind === \"item\" ? (await texts.item(file))?.name : null) ?? await texts.actorName(file);",
        "  } catch { /* (its own name, then) */ }",
        "  shownNames.set(`${kind} ${file}`, name || (file === \"Player\" ? \"Link\" : file));",
        "}",
        "function nameOf(kind: Kind, file: string | null | undefined): string {",
        "  if (!file || file === \"none\") return file === \"\" ? \"\" : \"none\";",
        "  const key = `${kind} ${file}`;",
        "  if (!askedNames.has(key)) askedNames.set(key, askName(kind, file));",
        "  return shownNames.get(key) ?? \"\";",
        "}",
        .. waits ? new[]
        {
            "// Does something once the game has given some names: at once when it has before.",
            "function withNames(names: Array<[Kind, string | null | undefined]>, then: () => void) {",
            "  const left = names.filter(([kind, file]) => nameOf(kind, file) === \"\").map(([kind, file]) => askedNames.get(`${kind} ${file}`));",
            "  if (left.length === 0) then();",
            "  else Promise.all(left).then(then).catch((err) => log.warn(`A rule stopped: ${err}`));",
            "}",
        } : [],
        "",
    ];
}
