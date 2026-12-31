namespace OcarinaForge.Import;

/// <summary>What a lamp does.</summary>
public enum LampKind
{
    /// <summary>Shines to all sides.</summary>
    Point,

    /// <summary>Shines in a cone.</summary>
    Spot,

    /// <summary>Is no lamp: it changes the light that is there, around a place.</summary>
    Amplifier,
}

/// <summary>One lamp of a map (<c>LocationalLightScenePlacement</c>).</summary>
/// <param name="Group">The group of the file it is in.</param>
/// <param name="Name">Its name there, which no other of the group has.</param>
/// <param name="X">Where it is, in metres of the map.</param>
/// <param name="Latitude">For a spot: how far it is turned up from straight down, in degrees.</param>
/// <param name="Longitude">For a spot: which way it is turned, in degrees around from +Z by +X.</param>
/// <param name="Setting">Its light, by the name of the file in the folder of its kind (<see cref="LampSetting"/>), or empty.</param>
public sealed record GameLamp(string Group, string Name, LampKind Kind, double X, double Y, double Z, double Latitude, double Longitude, string Setting)
{
    /// <summary>What it is called in all of the file.</summary>
    public string Key => $"{Group}/{Name}";

    /// <summary>
    /// The way a spot shines. Worked out from the lamps over the doors of the Market and of Kakariko, which all shine on their door
    /// so and no other way.
    /// </summary>
    public (double X, double Y, double Z) Direction => DirectionOf(Latitude, Longitude);

    public static (double X, double Y, double Z) DirectionOf(double latitude, double longitude)
    {
        double lat = latitude * Math.PI / 180, lon = longitude * Math.PI / 180;
        return (Math.Sin(lat) * Math.Sin(lon), -Math.Cos(lat), Math.Sin(lat) * Math.Cos(lon));
    }

    /// <summary>The other way round from <see cref="DirectionOf"/>, for a direction of length 1.</summary>
    public static (double Latitude, double Longitude) AnglesOf(double x, double y, double z)
    {
        double latitude = Math.Acos(Math.Clamp(-y, -1, 1)) * 180 / Math.PI;
        // (straight down or up it is turned no way)
        return (latitude, Math.Abs(x) + Math.Abs(z) < 1e-6 ? 0 : Math.Atan2(x, z) * 180 / Math.PI);
    }
}

/// <summary>The light a lamp gives (<c>LocationalLightPointSetting</c>, <c>LocationalLightSpotSetting</c>).</summary>
/// <param name="Name">The name of its file.</param>
/// <param name="Temperature">In kelvin, when the colour is that of a glowing body too.</param>
/// <param name="Strength">The game's <c>Intensity</c>.</param>
/// <param name="Steady">It is as strong by day as by night. Otherwise the brightness of the place goes for it too, so a lamp is lost in the sun.</param>
/// <param name="SourceRadius">How big what shines is, in metres.</param>
/// <param name="Flicker">How much of the strength comes and goes, or 0.</param>
/// <param name="FlickerSpeed">How fast.</param>
/// <param name="Inner">For a spot: the angle from its middle, in degrees, up to which it is at its full strength.</param>
/// <param name="Outer">For a spot: the angle from its middle, in degrees, at which it ends.</param>
/// <param name="Near">For a spot: how far from the lamp its light is whole. Nearer there is less of it, and none beside the lamp.</param>
public sealed record LampSetting(string Name, bool Spot, LightColour Colour, double? Temperature, double Strength, bool Steady, double SourceRadius,
    double Flicker, double FlickerSpeed, double Inner, double Outer, double Near)
{
    /// <summary>The colour with what the temperature does to it.</summary>
    public LightColour Shown => Temperature is { } kelvin ? Colour * LightColour.OfTemperature(kelvin) : Colour;
}

/// <summary>Reads the game's lamps.</summary>
public static class LampFiles
{
    const string Graphics = "System/GameGraphics";
    public const string Folder = Graphics + "/LocationalLightScenePlacement", Ending = ".game__gfx__LocationalLightScenePlacement.bgyml";
    public const string PointFolder = Graphics + "/LocationalLightPointSetting", SpotFolder = Graphics + "/LocationalLightSpotSetting";
    const string PointEnding = ".game__gfx__LocationalLightPointSetting.bgyml", SpotEnding = ".game__gfx__LocationalLightSpotSetting.bgyml";

    public const string Groups = "GroupSetting", Placed = "PlacementSetting", KindKey = "LightType", PointKey = "PointLightSetting", SpotKey = "SpotLightSetting";
    public const string NearKey = "SourceAttenuationDistance";

    /// <summary>The game's numbers for the kinds, the hashes of their names.</summary>
    public const uint PointType = 3165067330, SpotType = 1420666488, AmplifierType = 399553389;

    // (what a setting that says nothing has is not in the files; these are only for showing one that is not whole)
    const double PlainStrength = 1, PlainRadius = 0.1, PlainOuter = 45;

    public static string FileOf(string map) => $"{Folder}/{map}{Ending}";
    public static string SettingFile(string name, bool spot) => spot ? $"{SpotFolder}/{name}{SpotEnding}" : $"{PointFolder}/{name}{PointEnding}";

    /// <summary>The names of the settings there are of a kind.</summary>
    public static List<string> Settings(LightFiles files, bool spot) =>
        [.. files.All(spot ? SpotFolder : PointFolder, spot ? SpotEnding : PointEnding).Select(LightFiles.NameOf)];

    /// <summary>A setting, or null when there is no such file: some lamps of the game's name one it does not have.</summary>
    public static LampSetting? Setting(LightFiles files, string name, bool spot) =>
        name.Length > 0 && files.Read(SettingFile(name, spot)) is { } values ? Setting(name, spot, new LightValues(values)) : null;

    public static LampSetting Setting(string name, bool spot, LightValues values) => new(name, spot, values.Colour("Color") ?? LightColour.White,
        values.Flag("IsUseColorTemperature") ? values.Number("ColorTemperature", 6500) : null, values.Number("Intensity", PlainStrength), !values.Flag("IsEnableExposure", true),
        values.Number("SourceRadius", PlainRadius), values.Flag("IsEnableFlickering") ? values.Number("FlickeringIntensityRate", 0) : 0, values.Number("FlickeringSpeed", 0),
        values.Number("InnerAngle", 0), values.Number("OuterAngle", PlainOuter), values.Number(NearKey, 0));

    /// <summary>The lamps of a file, in its order. None for a file there is not.</summary>
    public static List<GameLamp> Lamps(LightFiles files, string path)
    {
        var lamps = new List<GameLamp>();
        if (path.Length == 0 || files.Read(path)?.GetValueOrDefault(Groups) is not Dictionary<string, object?> groups) return lamps;
        foreach (var (group, held) in groups)
        {
            if ((held as Dictionary<string, object?>)?.GetValueOrDefault(Placed) is not Dictionary<string, object?> placed) continue;
            foreach (var (name, item) in placed)
            {
                if (item is not Dictionary<string, object?> map) continue;
                var values = new LightValues(map);
                // (a lamp that says no kind is a point; a spot may still name a point's setting it does not use)
                var kind = values.Number(KindKey) switch { SpotType => LampKind.Spot, AmplifierType => LampKind.Amplifier, _ => LampKind.Point };
                lamps.Add(new GameLamp(group, name, kind, values.Number("Position/X", 0), values.Number("Position/Y", 0), values.Number("Position/Z", 0),
                    values.Number("Latitude", 0), values.Number("Longitude", 0),
                    kind == LampKind.Amplifier ? "" : LightFiles.NameOf(values.Text(kind == LampKind.Spot ? SpotKey : PointKey))));
            }
        }
        return lamps;
    }
}
