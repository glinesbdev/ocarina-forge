using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A value of a palette that an author can change.</summary>
/// <param name="Path">Where it is in the palette.</param>
/// <param name="Colour">It is a colour, and not a number.</param>
/// <param name="Most">Up to where a number usually goes. It may be more.</param>
/// <param name="Strength">For a colour, the number without which it shows nothing.</param>
public sealed record LightRow(string Section, string Path, string Label, string Tip, bool Colour = false, double Least = 0, double Most = 100, double Step = 0.01, string Strength = "")
{
    /// <summary>What <see cref="Strength"/> says is how thin it is: a layer of mist.</summary>
    public bool Thin => Strength.EndsWith("Density", StringComparison.Ordinal);
}

/// <summary>The values of a time of day that an author can change, in the order they are shown: each colour with its strength below it.</summary>
public static class LightRows
{
    const string Thin = "How thin this mist is: lower is thicker, and 7 is next to none.", Second = "Mist, second layer";

    public static readonly IReadOnlyList<LightRow> All =
    [
        new("Sun and moon", "BgDifColor", "Colour", "The light that comes from one side and gives the shadows.", Colour: true, Strength: "BgDifIntensity"),
        new("Sun and moon", "BgDifIntensity", "Strength", "Without a strength its colour changes nothing. In a brighter place it takes more to be seen.", Most: 100000),
        new("Light from the sky", "HemiLightColorTop", "From above", "The colour of the light on what faces up.", Colour: true, Strength: "HemiLightIntensity"),
        new("Light from the sky", "HemiLightColorBottom", "From below", "The colour of the light on what faces down.", Colour: true, Strength: "HemiLightIntensity"),
        new("Light from the sky", "HemiLightIntensity", "Strength", "Without a strength its colours change nothing."),
        new("Sky", "SkySunColor", "Colour", "What the air is lit with. The game makes the sky's own colours of it.", Colour: true, Strength: "SkySunColorIntensity"),
        new("Sky", "SkySunColorIntensity", "Strength", "Without a strength its colour changes nothing.", Most: 100000),
        new("Sky", "SkyLightAdhocScale", "Light on the place", "How much of the sky's light falls on the place.", Most: 20),
        .. Mist("Mist", 1), .. Mist(Second, 2),
        new("Glow", "BloomIntensity", "Strength", "How far what is bright shines beyond its edges.", Most: 2),
        new("Glow", "BloomThreshold", "From brightness", "How bright something has to be to glow: lower is more of the picture.", Least: -1, Most: 3),
        new("Brightness", "ExposureValue", "Darkness", "Of the whole picture. Higher is darker: one more has it half as bright.", Most: 18),
    ];

    static IEnumerable<LightRow> Mist(string section, int layer)
    {
        string at = $"VolumeFogParams{layer}/";
        return
        [
            new(section, at + "EmissionColor", "Colour", "Mist that shines by itself, by day and by night.", Colour: true, Strength: at + "EmissionDensity"),
            new(section, at + "EmissionDensity", "Thinness", Thin, Most: 7),
            new(section, at + "MieColor", "Colour in the light", "Mist that shows where the light falls through it.", Colour: true, Strength: at + "MieDensity"),
            new(section, at + "MieDensity", "Thinness in the light", Thin, Most: 7),
        ];
    }

    /// <summary>The rows for a time of day: the second layer of mist is there only where the game uses one.</summary>
    public static IEnumerable<LightRow> Of(LightValues before) => All.Where(row => row.Section != Second || before.Flag("VolumeFogEnableFog2"));

    /// <summary>What else has to be so for a value to be used.</summary>
    public static IEnumerable<(string Flag, bool On)> Needs(string path) => path switch
    {
        // (else its colour is the one of a temperature)
        "BgDifColor" => [("BgDifUseTemperature", false)],
        "SkySunColor" => [("SkySunColorNoUse", false)],
        _ when path.StartsWith("VolumeFogParams", StringComparison.Ordinal) => [("VolumeFogIsEnabled", true)],
        _ => [],
    };

    /// <summary>The number or the colour a palette has, as the picture shows it. White, or 0, for one it does not say; 7 for mist.</summary>
    public static object Value(LightValues values, LightRow row)
    {
        if (!row.Colour) return values.Number(row.Path, row.Path.EndsWith("Density", StringComparison.Ordinal) ? 7 : 0);
        var colour = values.Colour(row.Path) ?? LightColour.White;
        return row.Path == "BgDifColor" && values.Flag("BgDifUseTemperature") ? colour * LightColour.OfTemperature(values.Number("BgDifTemperature", 6500)) : colour;
    }

    /// <summary>Whether a colour shows nothing, as it has no strength.</summary>
    public static bool Unseen(LightValues values, LightRow row) => row.Colour && (row.Thin ? values.Number(row.Strength, 7) >= 7 : values.Number(row.Strength, 0) <= 0);
}
