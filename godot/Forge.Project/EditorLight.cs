using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's light as Godot's own nodes can show it: close to the game, and not equal. The game measures its light in what a camera
/// would, and sets the camera (<c>ExposureValue</c>) for each time of day; here that is taken into each strength, so a strength of
/// 1 is a white wall at its brightest. <c>docs/formats/lighting.md</c> says how each value is taken over, and which are Forge's guess.
/// </summary>
/// <param name="Toward">The way to the sun or the moon.</param>
/// <param name="SkyTop">The sky's colours have their brightness in them.</param>
/// <param name="FogDensity">For each metre, as Godot's mist has it. 0 for none.</param>
/// <param name="Glow">How strongly what is bright shines beyond its edges, or 0.</param>
/// <param name="FromModels">The place has next to no light of its own here: in the game it is lit by what is kept in its models.</param>
public sealed record EditorLight(LightColour Sun, double SunStrength, (double X, double Y, double Z) Toward, bool Moon, LightColour Ambient, double AmbientStrength,
    LightColour SkyTop, LightColour SkyHorizon, LightColour Ground, LightColour Fog, double FogStrength, double FogDensity, double Glow, double GlowFrom, bool FromModels)
{
    /// <summary>Up to here a strength is as it is, and what is above it counts less: it would only be white on a screen.</summary>
    const double Bright = 2, Above = 0.3, Brightest = 3;

    /// <summary>The least light there is, so that a dark place can still be worked in.</summary>
    const double Least = 0.12;

    /// <summary>A layer of mist as thin as this is none: most palettes have the number for a layer they do not use.</summary>
    const double NoMist = 7;

    /// <summary>Mist as thick as the game's would leave nothing to see of a map that is looked at from above.</summary>
    const double Thickest = 0.02;

    // (how the air colours what comes through it; the game works it out, and only its colour and its strength are in the files)
    static readonly LightColour s_air = new(0.16, 0.36, 0.85), s_haze = new(0.62, 0.78, 0.95);

    /// <summary>What the brightness of a place (<c>ExposureValue</c>, as a camera has it) leaves of a strength in the files.</summary>
    public static double Camera(double exposureValue) => 1 / (1.2 * Math.Pow(2, exposureValue));

    public static EditorLight Of(LightValues values, (double Azimuth, double Elevation, bool Moon) sun)
    {
        double camera = Camera(values.Number("ExposureValue", 10));
        var sunColour = values.Colour("BgDifColor") ?? LightColour.White;
        if (values.Flag("BgDifUseTemperature")) sunColour *= LightColour.OfTemperature(values.Number("BgDifTemperature", 6500));
        double strength = Math.Max(values.Number("BgDifIntensity", 0) * camera / Math.PI, 0);
        if (strength > Bright) strength = Math.Min(Bright + (strength - Bright) * Above, Brightest);

        var air = values.Colour("SkySunColor") ?? LightColour.White;
        double sky = Math.Min(values.Number("SkySunColorIntensity", 0) * camera, 6);
        var top = air * s_air * (sky * 0.18);
        var horizon = air * s_haze * (sky * 0.18);
        LightColour above = values.Colour("HemiLightColorTop") ?? LightColour.White, below = values.Colour("HemiLightColorBottom") ?? above;
        double hemisphere = values.Number("HemiLightIntensity", 0) * camera, scattered = sky * 0.1 * Math.Min(values.Number("SkyLightAdhocScale", 1), 3);
        double all = hemisphere + scattered;
        var ambient = all <= 0 ? LightColour.White : ((above + below) * 0.5 * hemisphere + air * (s_haze + LightColour.White) * 0.5 * scattered) * (1 / all);

        var (fog, fogStrength, density) = Mist(values, sunColour * Math.Max(strength, 0.1) + air * (sky * 0.1));
        double threshold = values.Number("BloomThreshold", 1);
        return new EditorLight(sunColour, strength, Toward(sun.Azimuth, sun.Elevation), sun.Moon, ambient, Math.Clamp(all, Least, 0.8), top, horizon, horizon * 0.5, fog, fogStrength, density,
            Math.Clamp(values.Number("BloomIntensity", 0) * 2, 0, 1), Math.Max(1, threshold), FromModels: strength < 0.02 && all < Least);

        static (double, double, double) Toward(double azimuth, double elevation)
        {
            double around = azimuth * Math.PI / 180, up = elevation * Math.PI / 180;
            return (Math.Sin(around) * Math.Cos(up), Math.Sin(up), -Math.Cos(around) * Math.Cos(up));
        }
    }

    /// <summary>
    /// The mist of both layers as one. The files have how thin it is and not how thick: at 7 there is next to none, and each step
    /// down makes it ten times as thick here, which is Forge's own measure.
    /// </summary>
    static (LightColour Colour, double Strength, double Density) Mist(LightValues values, LightColour light)
    {
        if (!values.Flag("VolumeFogIsEnabled", true)) return (LightColour.White, 0, 0);
        double all = 0;
        var colour = new LightColour(0, 0, 0);
        foreach (int layer in new[] { 1, 2 })
        {
            if (!values.Flag($"VolumeFogEnableFog{layer}", layer == 1)) continue;
            string at = $"VolumeFogParams{layer}/";
            Add(values.Number(at + "EmissionDensity", NoMist), values.Colour(at + "EmissionColor") ?? LightColour.White);
            Add(values.Number(at + "MieDensity", NoMist), (values.Colour(at + "MieColor") ?? LightColour.White) * light * 0.35);
        }
        if (all <= 0) return (LightColour.White, 0, 0);
        colour *= 1 / all;
        double strength = Math.Max(colour.R, Math.Max(colour.G, colour.B));
        return strength <= 0 ? (LightColour.White, 0, all) : (colour * (1 / strength), Math.Min(strength, 1), Math.Min(all, Thickest));

        void Add(double thin, LightColour of)
        {
            if (thin >= NoMist) return;
            double density = Math.Pow(10, -thin - 1.2);
            all += density;
            colour += of * density;
        }
    }
}

/// <summary>Words for what the game's light files call by a name of their own.</summary>
public static class LightWords
{
    /// <summary>A time of day (<see cref="LightTime.Name"/>) in words.</summary>
    /// <param name="table">The table it is in: with only two in it, they are day and night.</param>
    public static string Time(LightTime time, LightTable table) => table.Times.Count == 1 ? "All day" : time.Name switch
    {
        "BeforeSunrise" or "BoforeSunrise" => "Before sunrise",
        "Sunrise" => "Sunrise",
        "Morning" or "Morning1" => "Early morning",
        "Morning2" => "Morning",
        "Noon" or "Common" => "Day",
        "Evening" or "Evening1" => "Afternoon",
        "Evening2" => "Late afternoon",
        "Sunset" => "Sunset",
        "AfterSunset" => "After sunset",
        "Night" => "Night",
        "MidNight" => "Midnight",
        var other => OwnItemEdits.Words(other),
    };

    /// <summary>An hour as a clock has it: <c>5:30</c>.</summary>
    public static string Clock(double hour)
    {
        int minutes = (int)Math.Round((((hour % 24) + 24) % 24) * 60) % (24 * 60);
        return $"{minutes / 60}:{minutes % 60:D2}";
    }
}
