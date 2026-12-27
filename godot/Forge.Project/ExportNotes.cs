using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>What an export has to say first: of all its notes, those by which something of the author's is not in the game.</summary>
public static partial class ExportNotes
{
    /// <summary>The most that are said beside the export button; the Output panel has every one.</summary>
    const int Most = 6;

    /// <summary>The notes that say that something was left out or cannot work, in their order.</summary>
    public static IReadOnlyList<string> Missing(IEnumerable<string> notes) => [.. notes.Where(note => Words().IsMatch(note))];

    /// <summary>The lines for the export dialog. Empty when nothing was left out.</summary>
    public static string Shown(IEnumerable<string> notes)
    {
        var missing = Missing(notes);
        if (missing.Count == 0) return "";
        string more = missing.Count > Most ? $"\n- and {missing.Count - Most} more, in the Output panel." : "";
        return "Not in the mod, or not working in it:\n" + string.Join('\n', missing.Take(Most).Select(note => $"- {note}")) + more;
    }

    [GeneratedRegex(@"\b(?:not|cannot be|none of its changes[^.]*are) exported\b|\bleft out\b|\bcould not be read\b|\bcannot be read\b|\bhas no start point named\b"
        + @"|\bis no map named\b|\bNo start point is chosen\b|\bleads nowhere\b|\bnothing is built there\b|\bso it does not start\b")]
    private static partial Regex Words();
}
