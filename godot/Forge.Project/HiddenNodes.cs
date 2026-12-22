using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Which of a map scene's own parts are hidden in the editor. A build that writes the scene again keeps what a person
/// hid or showed with the eye beside it.
/// </summary>
public static partial class HiddenNodes
{
    /// <summary>
    /// Hidden until a person shows them: the editor draws lines for these over the whole map. Neither is seen at play.
    /// </summary>
    static readonly string[] AtFirst = ["Navigation", "TerrainOccluder"];

    /// <summary>Hides in a newly written scene what the one before it had hidden.</summary>
    /// <param name="before">The scene file it replaces, or null for a new map.</param>
    public static string Keep(string? before, string written)
    {
        var known = before is null ? [] : Parts().Matches(before)
            .GroupBy(part => part.Groups["name"].Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Hidden().IsMatch(group.First().Groups["body"].Value), StringComparer.Ordinal);
        string line = written.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return Parts().Replace(written, part =>
        {
            string name = part.Groups["name"].Value, body = part.Groups["body"].Value;
            bool hide = known.TryGetValue(name, out bool hidden) ? hidden : AtFirst.Contains(name);
            return hide && !Hidden().IsMatch(body) ? $"{part.Groups["head"].Value}{line}visible = false{body}" : part.Value;
        });
    }

    /// <summary>A node under the scene's root, up to the next one.</summary>
    [GeneratedRegex("""^(?<head>\[node name="(?<name>[^"]+)"[^\r\n]* parent="\."[^\r\n]*\])(?<body>.*?)(?=^\[|\z)""",
        RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Parts();

    [GeneratedRegex(@"^visible = false\r?$", RegexOptions.Multiline)]
    private static partial Regex Hidden();
}
