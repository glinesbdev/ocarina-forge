using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What a screen takes from the game as it plays: every value of <see cref="GameValues"/>, and what only a label or a screen that a
/// rule shows for what it took has besides. In braces it stands in a text (<c>{link:rupees}</c>), and without them it is what a bar
/// shows and what a node waits for. A node can wait for what the game is doing too (<see cref="GameDoing"/>), <c>state:menu</c>,
/// which is no value to show.
/// </summary>
public static class ScreenValues
{
    /// <summary>What a screen has values of that others have not: who a label is over, and what a rule took from Link or gave to him.</summary>
    [Flags]
    public enum Has { None = 0, Actor = 1, Taken = 2, Given = 4, All = Actor | Taken | Given }

    public const string StateStart = "state:";

    /// <summary>Who a label is over.</summary>
    static readonly GameValue[] OfActor =
    [
        new("actor:name", "its name, as the game shows it", false, Shows: "actor", Of: "actor:file"),
        new("actor:health", "its health", Most: "actor:maxHealth"), new("actor:maxHealth", "its most health"),
        new("actor:file", "its file, the game's own name for it", false),
    ];

    /// <summary>What a rule took from Link.</summary>
    static readonly GameValue[] OfTaken =
    [
        new("item:name", "what a rule took, as the game shows its name", false, Shows: "item", Of: "item:file"),
        new("item:taken", "how many a rule took"), new("item:left", "how many Link has left of what a rule took", Most: "item:total"),
        new("item:total", "how many Link can carry of what a rule took, or 0 when nothing limits it"),
        new("item:file", "what a rule took, by the game's own name", false),
    ];

    /// <summary>What a rule gave to Link. (The names it shares with what was taken are read in the same way.)</summary>
    static readonly GameValue[] OfGiven =
    [
        new("item:name", "what a rule gave, as the game shows its name", false, Shows: "item", Of: "item:file"),
        new("item:given", "how many a rule gave"), new("item:has", "how many Link has now of what a rule gave", Most: "item:total"),
        new("item:total", "how many Link can carry of what a rule gave, or 0 when nothing limits it"),
        new("item:file", "what a rule gave, by the game's own name", false),
    ];

    /// <summary>The values with nothing to name that a screen with what <paramref name="has"/> says can show: its own first.</summary>
    public static IEnumerable<GameValue> In(Has has) => [.. has.HasFlag(Has.Actor) ? OfActor : [], .. has.HasFlag(Has.Taken) ? OfTaken : [], .. has.HasFlag(Has.Given) ? OfGiven.Where(value => !has.HasFlag(Has.Taken) || OfTaken.All(taken => taken.Name != value.Name)) : [], .. GameValues.All];

    /// <summary>Whether it is one only a label or a screen for what was taken or given has, which is given to it as it is drawn.</summary>
    public static bool Given(string name) => OfActor.Concat(OfTaken).Concat(OfGiven).Any(value => value.Name == name);

    static readonly Regex Comparison = new(@"^(.+?)\s*(>=|<=|!=|==|=|>|<)\s*(-?\d+(?:\.\d+)?)$", RegexOptions.Compiled);

    /// <summary>A value a screen can show; null for a name that is none.</summary>
    public static GameValue? Find(string name, Has has = Has.All) => In(has).FirstOrDefault(value => value.Name == name) ?? GameValues.Find(name);

    /// <summary>What the game is doing by its name here (<c>state:menu</c>), or null for any other name.</summary>
    public static GameDoing.Doing? State(string name) => name.StartsWith(StateStart, StringComparison.Ordinal) ? GameDoing.Of(name[StateStart.Length..]) : null;

    /// <summary>The value that one is at most, for a bar, or null when only the author knows.</summary>
    /// <param name="limited">Whether something limits how many of an item Link can carry.</param>
    public static string? MostOf(string name, Func<string, bool> limited) => GameValues.ItemOf(name) is { } of && !limited(of.Item) ? null : Find(name)?.Most;

    /// <summary>
    /// What a node waits for, taken apart: a value, and what it is compared with, as in <c>link:rupees >= 100</c>. A value alone is
    /// one that is not 0. What the game is doing is compared with nothing.
    /// </summary>
    /// <param name="Op">As a script has it.</param>
    public static (string Name, string Op, string Number) Test(string wait) => Comparison.Match(wait.Trim()) is { Success: true } found
        ? (found.Groups[1].Value, found.Groups[2].Value switch { "=" or "==" => "===", "!=" => "!==", var op => op }, found.Groups[3].Value) : (wait.Trim(), "!==", "0");

    /// <summary>Whether this is something a node can wait for: a number, or what the game is doing.</summary>
    public static bool Waits(string wait, Has has = Has.All) => Counts(Test(wait).Name, has) || State(Test(wait).Name) is not null && !Comparison.IsMatch(wait.Trim());

    /// <summary>Whether this is a value that is a number, as a bar shows one.</summary>
    public static bool Counts(string name, Has has = Has.All) => Find(name, has) is { Number: true };

    /// <summary>The pieces of a text: what is written, and the values between.</summary>
    public static List<(string Text, GameValue? Value)> Pieces(string text, Has has)
    {
        var pieces = new List<(string, GameValue?)>();
        int at = 0;
        foreach (Match found in GameValues.InBraces.Matches(text))
        {
            if (Find(found.Groups[1].Value, has) is not { } value) continue;
            if (found.Index > at) pieces.Add((text[at..found.Index], null));
            pieces.Add((value.Name, value));
            at = found.Index + found.Length;
        }
        if (at < text.Length) pieces.Add((text[at..], null));
        return pieces;
    }

    /// <summary>What stands in braces and is no value, so that the game shows it as it is written.</summary>
    public static List<string> UnknownIn(string text, Has has) => [.. GameValues.NamesIn(text).Where(name => Find(name, has) is null)];
}
