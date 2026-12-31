using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What the game's light settings are called in the Inspector. Their files are named by a date, so those that the maps use are
/// named here by where they are, and any other by its colour and strength.
/// </summary>
public static class LampWords
{
    /// <summary>The light a new lamp has.</summary>
    public const string Flame = "26052210_RDFKV4RH";

    static readonly Dictionary<string, string> Points = new(StringComparer.Ordinal)
    {
        ["24071018_CNEPDFMY"] = "Glow of the volcano",
        ["24111115_QVR2Q0AG"] = "Great fire",
        ["25031219_CUFSFSYZ"] = "Torch, only seen in the dark",
        ["25071410_O1LZLW13"] = "Door, warm",
        ["25110417_T24MPBE5"] = "Door, white",
        ["25110515_DTTAS5HW"] = "Door, bluish",
        ["25110515_NLQZ1S44"] = "Door, orange",
        ["25110712_DWAFFUV1"] = "Lantern, orange",
        ["26030215_MWXLWEDB"] = "Torch of Zora's Domain",
        ["26052210_3GXI2P0V"] = "Small flame",
        [Flame] = "Flame",
        ["26061117_TZDQYJYC"] = "Entrance of Goron City, bright",
        ["26061119_HAW5XJIC"] = "Entrance of Goron City, soft",
        ["SageRoom_WaterColumn"] = "Blue column of water",
    };

    static readonly Dictionary<string, string> Spots = new(StringComparer.Ordinal)
    {
        ["25052321_CI4HJICK"] = "Sunbeam of the Deku Tree",
        ["25060216_10KR4125"] = "Torch of Zora's Domain, strong",
        ["25060411_JLEVLQEW"] = "Glow of the volcano",
        ["25110814_VESA2QQH"] = "Torch of Zora's Domain",
        ["26030722_BDPB4CHN"] = "Ice of Zora's Domain",
        ["26031714_NU1TDB2A"] = "Entrance of Goron City, orange",
        ["26032513_5YY1UQEA"] = "Lamp over a door, warm",
        ["26032513_INJKYF1W"] = "Lamp over a door, white",
        ["26043020_RGHHPPN1"] = "Violet light of the ruined market",
        ["26051414_5445XO3A"] = "Lamp over a door, faint",
        ["26061117_C4KROZLE"] = "Entrance of Goron City, wide",
        ["26061117_QONQEP03"] = "Entrance of Goron City, bright",
        ["26061119_CMASIQ20"] = "Lamp of Kakariko, white",
        ["26061214_IXC3DTIK"] = "Lamp of Kakariko, warm",
        ["NPC_BombBowling"] = "Violet light of the bowling alley",
    };

    /// <summary>The game's settings of a kind and what each is called, those with a name of their own first.</summary>
    public static List<(string Setting, string Word, bool Named)> All(LightFiles files, bool spot)
    {
        var named = spot ? Spots : Points;
        var all = new List<(string, string, bool)>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        // (an empty file is a light the game's makers never set)
        var there = LampFiles.Settings(files, spot).Where(name => files.Read(LampFiles.SettingFile(name, spot)) is { Count: > 0 }).ToList();
        foreach (string name in there.OrderBy(name => named.ContainsKey(name) ? 0 : 1).ThenBy(name => named.GetValueOrDefault(name, ""), StringComparer.Ordinal))
        {
            string word = named.GetValueOrDefault(name) ?? Of(LampFiles.Setting(files, name, spot)!), one = word;
            for (int number = 2; !taken.Add(one); number++) one = $"{word} ({number})";
            all.Add((name, one, named.ContainsKey(name)));
        }
        return all;
    }

    /// <summary>A light by what it is like: <c>Warm white, strong, flickering</c>.</summary>
    public static string Of(LampSetting setting) =>
        $"{Colour(setting.Shown)}, {Strength(setting)}{(setting.Flicker > 0 ? ", flickering" : "")}{(setting.Steady ? "" : ", only seen in the dark")}";

    // (a lamp that goes with the brightness of the place has a much larger number for the same light)
    static string Strength(LampSetting setting) => (setting.Steady ? setting.Strength : setting.Strength / 20) switch { < 1.5 => "faint", < 8 => "soft", < 40 => "bright", _ => "very bright" };

    public static string Colour(LightColour light)
    {
        double most = Math.Max(light.R, Math.Max(light.G, light.B)), least = Math.Min(light.R, Math.Min(light.G, light.B));
        if (most <= 0) return "No light";
        if (least / most > 0.75) return "White";
        if (least / most > 0.35) return light.R >= light.B ? "Warm white" : "Cold white";
        double hue = most == light.R ? 60 * (light.G - light.B) / (most - least) : most == light.G ? 120 + 60 * (light.B - light.R) / (most - least) : 240 + 60 * (light.R - light.G) / (most - least);
        return ((hue + 360) % 360) switch { < 12 => "Red", < 42 => "Orange", < 68 => "Yellow", < 165 => "Green", < 255 => "Blue", < 300 => "Violet", < 345 => "Pink", _ => "Red" };
    }

    /// <summary>The game's own numbers of a light, in one line.</summary>
    public static string Numbers(LampSetting setting)
    {
        var parts = new List<string> { $"strength {Number(setting.Strength)}" };
        if (setting.Temperature is { } kelvin) parts.Add($"{Number(kelvin)} K");
        if (setting.Spot) parts.Add($"{Number(setting.Outer)}°");
        parts.Add($"source {Number(setting.SourceRadius)} m");
        if (setting.Spot && setting.Near > 0) parts.Add($"fades in over {Number(setting.Near)} m");
        return string.Join(", ", parts);
    }

    static string Number(double value) => Math.Round(value, 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
