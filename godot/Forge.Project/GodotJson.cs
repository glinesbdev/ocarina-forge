using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Reads a JSON file of the author's mod that Godot may have written. Godot has one kind of number, so it writes each whole
/// one as <c>1.0</c>, which a reader that expects a whole number refuses.
/// </summary>
public static partial class GodotJson
{
    public static string Read(string file) => Whole(File.ReadAllText(file));

    /// <summary>The same JSON with its whole numbers as whole numbers. What stands in quotes stays as it is.</summary>
    public static string Whole(string json) =>
        Token().Replace(json, found => found.Groups["whole"] is { Success: true } whole ? whole.Value : found.Value);

    [GeneratedRegex("""
        "(?:[^"\\]|\\.)*"|(?<whole>-?\d+)\.0+(?![\d.eE])
        """, RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Token();
}
