using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The sky of a map in the editor. It is Forge's own and not the game's: something behind the map, and something for
/// metal to reflect. The light on everything else stays that of <see cref="Import.EditorRig"/>.
/// </summary>
public static partial class MapSky
{
    /// <summary>
    /// Gives the maps from before 2026-12-22 the sky a new one has, where their environment is still as Forge wrote
    /// it, and leaves the rest of each scene as it is. Done once for a project, which its manifest then says, so a
    /// sky taken out by hand stays out. Returns how many got one.
    /// </summary>
    public static int Add(string projectDir, ManifestDocument manifest)
    {
        if (manifest.SkiesAdded) return 0;
        int added = manifest.Files.Where(pair => pair.Value.Kind == "map" && pair.Key.EndsWith(".tscn", StringComparison.Ordinal))
            .Count(pair => Add(projectDir, pair.Key));
        manifest.SkiesAdded = true;
        return added;
    }

    static bool Add(string projectDir, string scene)
    {
        string disk = ProjectPaths.Disk(projectDir, scene);
        if (!File.Exists(disk)) return false;
        string text = File.ReadAllText(disk);
        if (WithSky(text) is not { } changed) return false;
        bool ours = WrittenScenes.AsWritten(projectDir, scene);
        RunJournal.Writing(disk);
        File.WriteAllText(disk, changed);
        // A sky added to a scene the author changed does not make it Forge's.
        if (!ours) WrittenScenes.NotForges(disk);
        return true;
    }

    /// <summary>A scene file's text with the sky in it, or null when its environment is not as Forge wrote it.</summary>
    public static string? WithSky(string scene)
    {
        var old = Plain().Match(scene);
        if (!old.Success) return null;
        string line = old.Groups["line"].Value;
        string sky = $"""
            [sub_resource type="ProceduralSkyMaterial" id="ForgeSkyMaterial"]
            sky_top_color = Color({Top}, 1)
            sky_horizon_color = Color({Horizon}, 1)
            ground_bottom_color = Color({Ground}, 1)
            ground_horizon_color = Color({Horizon}, 1)
            sun_angle_max = 0.0

            [sub_resource type="Sky" id="ForgeSky"]
            sky_material = SubResource("ForgeSkyMaterial")
            radiance_size = 2


            """.ReplaceLineEndings(line);
        string environment = old.Value.Replace("background_mode = 1" + line,
            $"background_mode = 2{line}sky = SubResource(\"ForgeSky\"){line}", StringComparison.Ordinal);
        return scene[..old.Index] + sky + environment + scene[(old.Index + old.Length)..];
    }

    /// <summary>Colours as a scene file has them. The writer of new maps reads them from here too.</summary>
    public const string Top = "0.3, 0.46, 0.68", Horizon = "0.72, 0.8, 0.86", Ground = "0.42, 0.46, 0.46";

    /// <summary>The environment every map was written with before it had a sky, and nothing more in it.</summary>
    [GeneratedRegex("""
        \[sub_resource\ type="Environment"\ id="[^"]+"\](?<line>\r?\n)
        background_mode\ =\ 1\k<line>
        background_color\ =\ Color\(0\.078,\ 0\.106,\ 0\.086,\ 1\)\k<line>
        ambient_light_source\ =\ 2\k<line>
        ambient_light_color\ =\ Color\(0\.557,\ 0\.627,\ 0\.565,\ 1\)\k<line>
        ambient_light_energy\ =\ 0\.55\k<line>
        tonemap_mode\ =\ 3\k<line>
        tonemap_exposure\ =\ 1\.05\k<line>
        (?=\r?\n|\[|\z)
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex Plain();
}
