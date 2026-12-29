using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What a screen takes from the game as it plays, by the names Blocks has for them: in braces in a text (<c>{rupees}</c>), and
/// without them for what a bar shows and what a node waits for. A flag is <c>flag:Name</c>, how many Link has of an item
/// <c>item:Item_Bomb</c>, or <c>item:Name</c> for one of the project's own. A node can wait for what the game is doing too
/// (<see cref="GameDoing"/>), <c>state:menu</c>, which is no value to show.
/// </summary>
public static class ScreenValues
{
    public const string FlagStart = "flag:", ItemStart = "item:", StateStart = "state:";

    /// <param name="Most">The value it is at most, for a bar, or null when only the author knows.</param>
    /// <param name="Label">Only a label over someone has it.</param>
    public sealed record Value(string Name, string Words, string? Most = null, bool Label = false);

    public static readonly IReadOnlyList<Value> All =
    [
        new("hearts", "Link's hearts", "maxHearts"), new("maxHearts", "Link's most hearts"), new("rupees", "Link's rupees"),
        new("magic", "Link's magic", "maxMagic"), new("maxMagic", "Link's most magic"),
        new("timeOfDay", "The hour of the day, such as 13.5"), new("clock", "The time of day, such as 13:30"),
        new("actorHearts", "Its hearts, for who the label is over", "actorMaxHearts", true), new("actorMaxHearts", "Its most hearts, for who the label is over", null, true),
    ];

    static readonly Regex Hole = new(@"\{((?:flag|item|state):[^{}\r\n]+|\w+)\}", RegexOptions.Compiled);

    public static Value? Find(string name) => All.FirstOrDefault(value => value.Name == name);

    /// <summary>What the game is doing by its name here (<c>state:menu</c>), or null for any other name.</summary>
    public static GameDoing.Doing? State(string name) => name.StartsWith(StateStart, StringComparison.Ordinal) ? GameDoing.Of(name[StateStart.Length..]) : null;

    /// <summary>Whether a name is a value a screen of a kind can have.</summary>
    /// <param name="waits">It is what a node waits for, and not what a text or a bar shows.</param>
    public static bool Known(string name, bool label = true, bool waits = false) => waits && State(name) is not null || name.StartsWith(FlagStart, StringComparison.Ordinal) && name.Length > FlagStart.Length
        || name.StartsWith(ItemStart, StringComparison.Ordinal) && name.Length > ItemStart.Length || Find(name) is { } value && (label || !value.Label);

    /// <summary>A name of what a node waits for: a flag needs no <c>flag:</c> before it.</summary>
    public static string Whole(string name) => name.Contains(':') || Find(name) is not null ? name : FlagStart + name;

    /// <summary>The pieces of a text: what is written, and the values between.</summary>
    /// <param name="label">The screen is a label, so it has the values of who it is over too.</param>
    public static List<(string Text, bool Value)> Pieces(string text, bool label)
    {
        var pieces = new List<(string, bool)>();
        int at = 0;
        foreach (Match found in Hole.Matches(text))
        {
            string name = found.Groups[1].Value;
            if (!Known(name, label)) continue;
            if (found.Index > at) pieces.Add((text[at..found.Index], false));
            pieces.Add((name, true));
            at = found.Index + found.Length;
        }
        if (at < text.Length) pieces.Add((text[at..], false));
        return pieces;
    }

    /// <summary>How many Link has of one of the project's own items, in a text's braces or as all of a setting, as a scene and the list of screens keep it too.</summary>
    static Regex OfItem(string id) => new($@"(?<=^|[{{""]){ItemStart}{Regex.Escape(id)}(?=$|[}}""])", RegexOptions.CultureInvariant);

    /// <summary>Whether a text, a setting or a whole scene has a value of an own item.</summary>
    public static bool NamesItem(string kept, string id) => OfItem(id).IsMatch(kept);

    /// <summary>The same with the item's new id.</summary>
    public static string WithItem(string kept, string from, string to) => OfItem(from).Replace(kept, ItemStart + to);

    /// <summary>What stands in braces and is no value, so that the game shows it as it is written.</summary>
    public static List<string> UnknownIn(string text, bool label) =>
        [.. Hole.Matches(text).Select(found => found.Groups[1].Value).Where(name => !Known(name, label)).Distinct(StringComparer.Ordinal)];
}
