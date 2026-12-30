using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Values a cutscene takes from the game as it plays, written in braces as everywhere (<see cref="GameValues"/>): where someone is
/// and faces (<c>{link:position}</c>, <c>{link:direction}</c>, and the same of any performer by its name), which the game's event
/// follows, and Link's numbers (<c>{link:rupees}</c>), which the mod's script puts into flags of the mod's own as it begins.
/// </summary>
public static class CutLive
{
    public const string LinkPosition = "{link:position}", LinkDirection = "{link:direction}";
    const string Position = ":position", Direction = ":direction";

    /// <summary>The numbers, by their names in <see cref="GameValues"/>, with their words and the script's code that reads each.</summary>
    public static readonly (string Name, string Words, string Code)[] Numbers =
    [
        ("link:rupees", "Link's rupees", "now?.rupees ?? 0"), ("link:hearts", "Link's hearts, whole ones", "(now?.life ?? 0) / 4"),
        ("link:maxHearts", "Link's most hearts", "(now?.maxLife ?? 0) / 4"),
        ("link:health", "Link's health, 4 to a heart", "now?.life ?? 0"), ("link:maxHealth", "Link's most health, 4 to a heart", "now?.maxLife ?? 0"),
        ("link:maxRupees", "How many rupees Link's wallet holds", "now?.maxRupees ?? 0"),
        ("link:magic", "Link's magic points", "flags.has(\"PlayerStatus.MP\") ? flags.get(\"PlayerStatus.MP\") : 0"),
        ("link:maxMagic", "Link's most magic points", "flags.has(\"PlayerStatus.MPMax\") ? flags.get(\"PlayerStatus.MPMax\") : 0"),
    ];

    /// <summary>Whether a number is read from the game's flags, and not from Link.</summary>
    public static bool OfFlags(string number) => number is "link:magic" or "link:maxMagic";

    public static bool Is(string text) => text.StartsWith('{') && text.EndsWith('}');
    public static string Braced(string name) => "{" + name + "}";
    static bool IsNumber(string name) => Numbers.Any(item => item.Name == name);

    /// <summary>The name in a text that is one number's hole, or null.</summary>
    public static string? NumberOf(string text) => GameValues.InBraces.Match(text) is { Success: true } found && found.Length == text.Length && IsNumber(found.Groups[1].Value) ? found.Groups[1].Value : null;

    /// <summary>The numbers a text shows.</summary>
    public static IEnumerable<string> NumbersIn(string text) => GameValues.NamesIn(text).Where(IsNumber);

    /// <summary>What stands in braces in a text and is no number's name.</summary>
    public static IEnumerable<string> UnknownIn(string text) => GameValues.NamesIn(text).Where(name => !IsNumber(name));

    /// <summary>What a performer's place or direction is called.</summary>
    public static string PositionOf(string performer) => $"{{{Named(performer)}{Position}}}";
    public static string DirectionOf(string performer) => $"{{{Named(performer)}{Direction}}}";
    static string Named(string performer) => performer == CutsceneCues.Link ? "link" : Regex.Replace(performer, @"\W", "_");

    /// <summary>
    /// Whose place or direction a text asks for, or null when it is nobody's of the cutscene. Link need not be a performer.
    /// </summary>
    public static (CutPerformer Who, bool Direction)? Of(string text, IReadOnlyList<CutPerformer> performers)
    {
        if (!Is(text)) return null;
        string name = text[1..^1];
        bool direction = name.EndsWith(Direction, StringComparison.OrdinalIgnoreCase);
        if (!direction && !name.EndsWith(Position, StringComparison.OrdinalIgnoreCase)) return null;
        name = name[..^(direction ? Direction : Position).Length];
        if (name.Equals("link", StringComparison.OrdinalIgnoreCase)) return (new CutPerformer(CutsceneCues.Link, CutsceneCues.Link), direction);
        return performers.FirstOrDefault(who => Named(who.Id).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } found ? (found, direction) : null;
    }

    /// <summary>The flag of the mod's own that has a number while a cutscene plays.</summary>
    public static string Flag(string key, string number) => $"{key}_{BlockValues.ShortOf(number)}";

    /// <summary>
    /// The tag with which the game's texts show a number flag, as its own have it (<c>docs/formats/texts-and-ui.md</c>): group 2, type 1, the
    /// flag's name with its length, no index, and a last byte that is 0 in every line someone says.
    /// </summary>
    public static string Tag(string flag)
    {
        byte[] name = Encoding.ASCII.GetBytes(flag);
        return "{2:1:" + Convert.ToHexString([(byte)name.Length, (byte)(name.Length >> 8), .. name, 0xFF, 0xFF, 0]).ToLowerInvariant() + "}";
    }

    /// <summary>A point as someone who stands at another and faces a way has it: to the side (x), up (y) and ahead (z).</summary>
    public static CutPoint Seen(CutPoint point, CutPoint from, double turn)
    {
        double a = turn * Math.PI / 180, x = point.X - from.X, z = point.Z - from.Z;
        return new(Math.Round(x * Math.Cos(a) - z * Math.Sin(a), 3), Math.Round(point.Y - from.Y, 3), Math.Round(x * Math.Sin(a) + z * Math.Cos(a), 3));
    }
}
