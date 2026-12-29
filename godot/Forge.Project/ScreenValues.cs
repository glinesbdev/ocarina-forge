using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What a screen takes from the game as it plays, by the names Blocks has for them: in braces in a text (<c>{rupees}</c>), and
/// without them for what a bar shows and what a node waits for. A flag is <c>flag:Name</c>, how many Link has of an item
/// <c>item:Item_Bomb</c>, or <c>item:Name</c> for one of the project's own, and how many of it he can carry <c>total:Item_Bomb</c>.
/// A node can wait for what the game is doing too (<see cref="GameDoing"/>), <c>state:menu</c>, which is no value to show.
/// </summary>
public static class ScreenValues
{
    /// <summary>What a screen has values of that others have not: who a label is over, and what a rule took from Link.</summary>
    [Flags]
    public enum Has { None = 0, Actor = 1, Taken = 2, All = Actor | Taken }

    public const string FlagStart = "flag:", ItemStart = "item:", TotalStart = "total:", StateStart = "state:";

    /// <param name="Most">The value it is at most, for a bar, or null when only the author knows.</param>
    /// <param name="Of">Only a screen that has this has it.</param>
    public sealed record Value(string Name, string Words, string? Most = null, Has Of = Has.None)
    {
        /// <summary>Whether a screen with what <paramref name="has"/> says has it.</summary>
        public bool In(Has has) => (Of & ~has) == 0;
    }

    public static readonly IReadOnlyList<Value> All =
    [
        new("hearts", "Link's hearts", "maxHearts"), new("maxHearts", "Link's most hearts"),
        new("rupees", "Link's rupees", "maxRupees"), new("maxRupees", "How many rupees Link's wallet holds"),
        new("magic", "Link's magic", "maxMagic"), new("maxMagic", "Link's most magic"),
        new("timeOfDay", "The hour of the day, such as 13.5"), new("clock", "The time of day, such as 13:30"),
        new("actorHearts", "Its hearts, for who the label is over", "actorMaxHearts", Has.Actor), new("actorMaxHearts", "Its most hearts, for who the label is over", null, Has.Actor),
        new("taken", "How many a rule took", null, Has.Taken), new("left", "How many Link has left of what a rule took", "total", Has.Taken),
        new("total", "How many Link can carry of what a rule took, or 0 when nothing limits it", null, Has.Taken),
    ];

    static readonly Regex Comparison = new(@"^(.+?)\s*(>=|<=|!=|==|=|>|<)\s*(-?\d+(?:\.\d+)?)$", RegexOptions.Compiled);

    static readonly Regex Hole = new(@"\{((?:flag|item|total|state):[^{}\r\n]+|\w+)\}", RegexOptions.Compiled);

    public static Value? Find(string name) => All.FirstOrDefault(value => value.Name == name);

    /// <summary>What the game is doing by its name here (<c>state:menu</c>), or null for any other name.</summary>
    public static GameDoing.Doing? State(string name) => name.StartsWith(StateStart, StringComparison.Ordinal) ? GameDoing.Of(name[StateStart.Length..]) : null;

    /// <summary>Whether a name is a value a screen can have.</summary>
    /// <param name="waits">It is what a node waits for, and not what a text or a bar shows.</param>
    public static bool Known(string name, Has has = Has.All, bool waits = false) => waits && State(name) is not null || name.StartsWith(FlagStart, StringComparison.Ordinal) && name.Length > FlagStart.Length
        || ItemOf(name) is not null || Find(name) is { } value && value.In(has);

    /// <summary>The item that a value counts, how many Link has or can carry, or null for any other value.</summary>
    public static string? ItemOf(string name) => new[] { ItemStart, TotalStart }.FirstOrDefault(start => name.StartsWith(start, StringComparison.Ordinal) && name.Length > start.Length) is { } start
        ? name[start.Length..] : null;

    /// <summary>The value that one is at most, for a bar, or null when only the author knows.</summary>
    /// <param name="limited">Whether something limits how many of an item Link can carry.</param>
    public static string? MostOf(string name, Func<string, bool> limited) =>
        name.StartsWith(ItemStart, StringComparison.Ordinal) && ItemOf(name) is { } item ? limited(item) ? TotalStart + item : null : Find(name)?.Most;

    /// <summary>
    /// What a node waits for, taken apart: a value, and what it is compared with, as in <c>rupees >= 100</c>. A value alone is
    /// one that is not 0. What the game is doing is compared with nothing.
    /// </summary>
    /// <param name="Op">As a script has it.</param>
    public static (string Name, string Op, string Number) Test(string wait) => Comparison.Match(wait.Trim()) is { Success: true } found
        ? (Whole(found.Groups[1].Value), found.Groups[2].Value switch { "=" or "==" => "===", "!=" => "!==", var op => op }, found.Groups[3].Value) : (Whole(wait.Trim()), "!==", "0");

    /// <summary>Whether this is something a node can wait for.</summary>
    public static bool Waits(string wait, Has has = Has.All) => Test(wait) is var test && Known(test.Name, has, waits: !Comparison.IsMatch(wait.Trim())) && test.Name != "clock";

    /// <summary>A name of what a node waits for: a flag needs no <c>flag:</c> before it.</summary>
    public static string Whole(string name) => name.Contains(':') || Find(name) is not null ? name : FlagStart + name;

    /// <summary>The pieces of a text: what is written, and the values between.</summary>
    public static List<(string Text, bool Value)> Pieces(string text, Has has)
    {
        var pieces = new List<(string, bool)>();
        int at = 0;
        foreach (Match found in Hole.Matches(text))
        {
            string name = found.Groups[1].Value;
            if (!Known(name, has)) continue;
            if (found.Index > at) pieces.Add((text[at..found.Index], false));
            pieces.Add((name, true));
            at = found.Index + found.Length;
        }
        if (at < text.Length) pieces.Add((text[at..], false));
        return pieces;
    }

    /// <summary>How many Link has or can carry of one of the project's own items, in a text's braces or as all of a setting, as a scene and the list of screens keep it too.</summary>
    static Regex OfItem(string id) => new($@"(?<=^|[{{""])({ItemStart}|{TotalStart}){Regex.Escape(id)}(?=$|[}}""]|\s*[<>=!])", RegexOptions.CultureInvariant);

    /// <summary>Whether a text, a setting or a whole scene has a value of an own item.</summary>
    public static bool NamesItem(string kept, string id) => OfItem(id).IsMatch(kept);

    /// <summary>The same with the item's new id.</summary>
    public static string WithItem(string kept, string from, string to) => OfItem(from).Replace(kept, "${1}" + to);

    /// <summary>What stands in braces and is no value, so that the game shows it as it is written.</summary>
    public static List<string> UnknownIn(string text, Has has) =>
        [.. Hole.Matches(text).Select(found => found.Groups[1].Value).Where(name => !Known(name, has)).Distinct(StringComparer.Ordinal)];
}
