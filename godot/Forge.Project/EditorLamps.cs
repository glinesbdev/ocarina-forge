using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What Godot's light node shows of a lamp.</summary>
/// <param name="Colour">As a screen has it (sRGB), 1 at most.</param>
/// <param name="Range">In metres. The game's files have none for a lamp.</param>
/// <param name="Angle">For a spot: from its middle to its edge, in degrees.</param>
public readonly record struct ShownLamp(LightColour Colour, double Energy, double Range, double Angle)
{
    /// <summary>Whether another is the same but for what is lost as a scene is saved.</summary>
    public bool Same(ShownLamp other) => SameColour(other) && Near(Energy, other.Energy) && Near(Range, other.Range) && Near(Angle, other.Angle);

    public bool SameColour(ShownLamp other) => Close(Colour.R, other.Colour.R) && Close(Colour.G, other.Colour.G) && Close(Colour.B, other.Colour.B);

    static bool Close(double a, double b) => Math.Abs(a - b) < 0.002;
    public static bool Near(double a, double b) => Math.Abs(a - b) <= 0.001 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
}

/// <summary>
/// The game's lamps in the measures of Godot's lights, and back. A lamp of the game lessens with the square of the distance, as
/// Godot's does with an attenuation of 2, so only the strength has to be taken over: it is divided by pi, and by the brightness of
/// the place for a lamp that goes with it. <c>docs/formats/lighting.md</c> has this.
/// </summary>
public static class EditorLamps
{
    /// <summary>Godot's light ends somewhere: here, where it is down to this.</summary>
    const double End = 0.01;

    const double Shortest = 1, Longest = 60;

    /// <summary>How Godot's light has to lessen to do it as the game's: with the square of the distance.</summary>
    public const double Attenuation = 2;

    /// <summary>What a strength of 1 in the game's files is as Godot's energy.</summary>
    /// <param name="exposure">The place's <c>ExposureValue</c>, which counts for lamps that are not <see cref="LampSetting.Steady"/>.</param>
    public static double Unit(bool steady, double exposure) => (steady ? 1 : EditorLight.Camera(exposure)) / Math.PI;

    /// <summary>How a lamp with a setting looks in Godot.</summary>
    public static ShownLamp Of(LampSetting setting, double unit)
    {
        var colour = setting.Shown;
        double brightest = Math.Max(colour.R, Math.Max(colour.G, colour.B));
        // (Godot's colour box ends at 1, so what is above it goes into the energy)
        if (brightest > 0) colour *= 1 / brightest;
        double energy = setting.Strength * unit * brightest;
        return new ShownLamp((colour with { A = 1 }).Screen(), energy, RangeOf(energy), setting.Spot ? Math.Clamp(setting.Outer, 1, 89) : 0);
    }

    public static double RangeOf(double energy) => Math.Clamp(Math.Sqrt(Math.Max(energy, 0) / End), Shortest, Longest);

    /// <summary>The energy of a lamp whose light goes as far as this.</summary>
    public static double EnergyOf(double range) => range * range * End;

    /// <summary>How much of a spot's light there is at a distance: all of it from <see cref="LampSetting.Near"/> on, and nearer less.</summary>
    public static double Share(double distance, double near)
    {
        double part = near > 0 ? Math.Clamp(distance / near, 0, 1) : 1;
        return 7 * Math.Pow(part, 6) - 6 * Math.Pow(part, 7);
    }

    /// <summary>
    /// Between which distances a lamp lights well, in metres: there it gives at least as much light as the game's lamps over doors
    /// do three metres below them. Both are where it is brightest when it nowhere gives as much.
    /// </summary>
    public static (double From, double To) LightsWell(double energy, double near = 0)
    {
        double strength = Math.Max(energy, 0) * Math.PI, far = Math.Sqrt(strength);
        if (near <= 0) return (0, far);
        // (where the share of the light over the square of the distance is the greatest)
        double brightest = near * 14 / 15;
        if (At(brightest) < 1) return (brightest, brightest);
        return (Between(0, brightest), far >= near ? far : Between(near, brightest));

        double At(double distance) => distance > 0 ? strength / (distance * distance) * Share(distance, near) : 0;

        double Between(double darker, double brighter)
        {
            for (int step = 0; step < 50; step++)
            {
                double middle = (darker + brighter) / 2;
                if (At(middle) < 1) darker = middle;
                else brighter = middle;
            }
            return brighter;
        }
    }

    /// <summary>
    /// The place's <c>ExposureValue</c> when it is darkest there, which is when lamps are seen. A node has one energy for all
    /// hours.
    /// </summary>
    public static double Exposure(LightFiles files, string world)
    {
        if (world.Length == 0 || LightWorld.Read(files, world) is not { } place) return 0;
        return place.Palettes.Select(path => files.Read(path)).OfType<Dictionary<string, object?>>().Select(values => new LightValues(values).Number("ExposureValue", 0)).DefaultIfEmpty(0).Min();
    }
}
