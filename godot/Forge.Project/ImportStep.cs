using System.Globalization;

namespace OcarinaForge.Project;

/// <summary>
/// Where an import is, said by the Godot that runs it on a line of its output (<c>--steps=</c>) and read by the program
/// that started it.
/// </summary>
/// <param name="Message">What it is doing.</param>
/// <param name="Done">How many of its maps are finished.</param>
/// <param name="Total">How many maps it goes through.</param>
/// <param name="Percent">How much of the current map is done, from 0 to 100.</param>
public sealed record ImportStep(string Message, int Done, int Total, int Percent = 0)
{
    /// <summary>What such a line begins with.</summary>
    const string Mark = "import step ";

    /// <summary>From 0 to 1 over the whole import.</summary>
    public float Progress => Total <= 0 ? 0 : Math.Clamp((Done + Percent / 100f) / Total, 0, 1);

    public string Line => string.Create(CultureInfo.InvariantCulture, $"{Mark}{Done} {Total} {Percent} {Message}");

    /// <summary>The step a line tells, or null for any other line.</summary>
    public static ImportStep? Read(string line)
    {
        if (!line.StartsWith(Mark, StringComparison.Ordinal)) return null;
        var words = line[Mark.Length..].TrimEnd().Split(' ', 4);
        if (words.Length < 4) return null;
        var counts = new int[3];
        for (int i = 0; i < counts.Length; i++)
            if (!int.TryParse(words[i], NumberStyles.None, CultureInfo.InvariantCulture, out counts[i])) return null;
        return new ImportStep(words[3], counts[0], counts[1], counts[2]);
    }
}
