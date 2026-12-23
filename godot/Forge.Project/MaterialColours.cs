namespace OcarinaForge.Project;

/// <summary>
/// Corrects materials from before 2026-12-22. They asked Godot to turn their picture's colours to linear light, which
/// it does for every albedo picture anyway: done twice, the dark ones came out black.
/// </summary>
public static class MaterialColours
{
    const string Twice = "albedo_texture_force_srgb = true";

    /// <summary>
    /// Takes that setting out of the project's generated materials, and leaves the rest of each file as it is, with
    /// what a person changed in it. Done once for a project, which its manifest then says. Returns how many had it.
    /// </summary>
    public static int Correct(string projectDir, ManifestDocument manifest)
    {
        if (manifest.ColoursCorrected) return 0;
        // Thousands of small files, each its own.
        int corrected = manifest.Files.Where(pair => pair.Value.Kind == "material")
            .Select(pair => ProjectPaths.Disk(projectDir, pair.Key)).Distinct(StringComparer.OrdinalIgnoreCase)
            .AsParallel().Count(Correct);
        manifest.ColoursCorrected = true;
        return corrected;
    }

    static bool Correct(string disk)
    {
        if (!File.Exists(disk)) return false;
        string text = File.ReadAllText(disk);
        int at = text.IndexOf("\n" + Twice, StringComparison.Ordinal);
        if (at < 0) return false;
        int end = text.IndexOf('\n', at + 1);
        RunJournal.Writing(disk);
        File.WriteAllText(disk, end < 0 ? text[..(at + 1)] : text[..at] + text[end..]);
        return true;
    }
}
