namespace OcarinaForge.Import;

/// <summary>The light of one time of day (<c>ResEnvPalette</c>), with what its parents have.</summary>
/// <param name="Name">As the table of the hours calls it: <c>Noon</c>, <c>Common</c>.</param>
/// <param name="Hour">When it comes, in hours from midnight.</param>
/// <param name="Blend">How many minutes the one before takes to go over to it.</param>
/// <param name="Palette">The palette's file.</param>
public sealed record LightTime(string Name, double Hour, double Blend, string Palette);

/// <summary>Which palette comes when (<c>ResEnvPaletteTimeTable</c>).</summary>
/// <param name="Direction">Where the light comes from at each hour, when the table says that and not the map.</param>
public sealed record LightTable(string Path, IReadOnlyList<LightTime> Times, (double Azimuth, double Elevation)? Direction)
{
    /// <summary>The time of day it is at an hour, the one before it, and how far that one has gone over to it: 0 to 1.</summary>
    public (LightTime From, LightTime To, double Part) At(double hour)
    {
        hour = ((hour % 24) + 24) % 24;
        int at = -1;
        for (int index = 0; index < Times.Count; index++)
            if (Times[index].Hour <= hour) at = index;
        // (before the first of the day it is still the last of the day before)
        if (at < 0) at = Times.Count - 1;
        var now = Times[at];
        double since = ((hour - now.Hour + 24) % 24) * 60;
        return (Times[(at - 1 + Times.Count) % Times.Count], now, now.Blend <= 0 || Times.Count == 1 ? 1 : Math.Min(1, since / now.Blend));
    }
}

/// <summary>Other tables a place has once something in the story is so.</summary>
/// <param name="When">The game's flag.</param>
public sealed record LightCondition(string When, string Clear, string Cloudy);

/// <summary>
/// How a place is lit (<c>WorldParam</c>): the palettes of its day by a clear and by a cloudy sky, or the one a place under a
/// roof has, and where its light comes from.
/// </summary>
public sealed class LightWorld
{
    readonly LightFiles _files;
    readonly LightValues _values;

    LightWorld(LightFiles files, string path, LightValues values)
    {
        (_files, Path, _values) = (files, path, values);
        Clear = Table(values.Text("BasePalette_Bluesky"));
        Cloudy = Table(values.Text("BasePalette_Cloudy"));
        One = LightFiles.FileOf(values.Text("DefaultEnvPalette"));
        if (values.Value("ConditionEnvTimePalette") is IEnumerable<object?> list)
            Conditions = [.. list.OfType<Dictionary<string, object?>>().Select(item => new LightValues(item)).Select(item => new LightCondition(item.Text("GameDataCondition"),
                LightFiles.FileOf(item.Text("BasePalette_Bluesky")), LightFiles.FileOf(item.Text("BasePalette_Cloudy"))))];
    }

    /// <summary>The folder and the ending of these files.</summary>
    public const string Folder = "WorldMgr/WorldParam", Ending = ".game__wm__WorldParam.bgyml";

    public static string FileOf(string name) => $"{Folder}/{name}{Ending}";

    public string Path { get; }
    public string Name => LightFiles.NameOf(Path);

    /// <summary>The hours of a clear and of a cloudy day, or null for a place with one light all day.</summary>
    public LightTable? Clear { get; }
    public LightTable? Cloudy { get; }

    /// <summary>The one palette of a place that has no hours, or empty.</summary>
    public string One { get; }

    public IReadOnlyList<LightCondition> Conditions { get; } = [];

    /// <summary>Whether a cloudy day is another than a clear one.</summary>
    public bool HasCloudy => Clear is not null && Cloudy is not null && Clear.Path != Cloudy.Path;

    /// <summary>Whether the sun goes over the sky with the hours. Only the open field's does: elsewhere the light stays where it is.</summary>
    public bool SunMoves => _values.Flag("IsSolarMotion");

    /// <summary>The light inside the place's houses and caves: what it says is in place of the palette's.</summary>
    public string Indoors => LightFiles.FileOf(_values.Text("IndoorFixedEnvPalette"));

    /// <summary>What the weather changes.</summary>
    public string Weather => LightFiles.FileOf(_values.Text("WeatherData/WeatherFileName"));

    /// <summary>What is added to the palette in this place only.</summary>
    public string Unique => LightFiles.FileOf(_values.Text("AreaUniquePalette"));

    public double Sunrise => _values.Number("SunriseHoure", 6) + _values.Number("SunriseMin", 0) / 60;
    public double Sunset => _values.Number("SunsetHoure", 19) + _values.Number("SunsetMin", 0) / 60;

    public LightTable? Day(bool cloudy) => (cloudy ? Cloudy : null) ?? Clear;

    /// <summary>The place's light by the path of its file, or null when the game has none of that name.</summary>
    public static LightWorld? Read(LightFiles files, string path) =>
        files.Read(path) is { } values ? new LightWorld(files, path, new LightValues(values)) : null;

    /// <summary>The palettes the place's day is made of, by a clear and by a cloudy sky, each once.</summary>
    public IEnumerable<string> Palettes => new[] { Clear, Cloudy }.OfType<LightTable>().SelectMany(table => table.Times).Select(time => time.Palette)
        .Concat(Clear is null && One.Length > 0 ? [One] : []).Distinct(StringComparer.Ordinal);

    /// <summary>The light at an hour, between two palettes while one goes over to the next.</summary>
    /// <param name="palette">Reads a palette, or null to read the game's.</param>
    public LightValues At(double hour, bool cloudy, Func<string, LightValues>? palette = null)
    {
        palette ??= path => _files.Read(path) is { } values ? new LightValues(values) : LightValues.None;
        if (Day(cloudy) is not { } table) return One.Length > 0 ? palette(One) : LightValues.None;
        var (from, to, part) = table.At(hour);
        return part >= 1 ? palette(to.Palette) : LightValues.Between(palette(from.Palette), palette(to.Palette), part);
    }

    /// <summary>
    /// Where the light comes from at an hour, in degrees: around, from north by the east, and up. By day it is the sun and by night
    /// the moon. For a sun that moves, the way between its rise and its set is Forge's own guess at the game's.
    /// </summary>
    public (double Azimuth, double Elevation, bool Moon) Sun(double hour, bool cloudy)
    {
        hour = ((hour % 24) + 24) % 24;
        bool night = Clear is not null && (hour < Sunrise || hour >= Sunset);
        if (Day(cloudy)?.Direction is { } forced) return (forced.Azimuth, forced.Elevation, night);
        if (!SunMoves) return (_values.Number("MainLightAzimuth", 0), _values.Number("MainLightElevation", 90), night);
        double length = night ? 24 - (Sunset - Sunrise) : Sunset - Sunrise, since = (hour - (night ? Sunset : Sunrise) + 24) % 24, part = length <= 0 ? 0 : since / length;
        double highest = _values.Number(night ? "MoonElevation" : "SunElevation", 45);
        return (_values.Number("SunRiseAzimuth", 90) + 180 * part, Math.Max(_values.Number("MainLightMinElevation", 0), highest * Math.Sin(Math.PI * part)), night);
    }

    LightTable? Table(string reference)
    {
        string path = LightFiles.FileOf(reference);
        if (path.Length == 0 || _files.Read(path) is not { } read) return null;
        var values = new LightValues(read);
        if (values.Value("TimeTableArray") is not IEnumerable<object?> list) return null;
        // (an entry that says no hour or minute is at 0)
        var times = list.OfType<Dictionary<string, object?>>().Select(item => new LightValues(item))
            .Select(item => new LightTime(item.Text("Name"), item.Number("Hour", 0) + item.Number("Min", 0) / 60, item.Number("BlendTime", 0), LightFiles.FileOf(item.Text("EnvPalette"))))
            .Where(time => time.Palette.Length > 0).OrderBy(time => time.Hour).ToList();
        return times.Count == 0 ? null : new LightTable(path, times,
            values.Flag("IsForceMainLight") ? (values.Number("MainLight_Azimuth", 0), values.Number("MainLight_Elevation", 0)) : null);
    }
}

/// <summary>Which light files a map has, by its parameter file (<c>GameBancParam</c>) and that one's parents.</summary>
/// <param name="World">Its <see cref="LightWorld"/>'s file, or empty.</param>
/// <param name="EnvSet">The name of its set of effects of the air, or empty.</param>
/// <param name="Lamps">Its lamps' file, or empty. More than one map may have the same.</param>
public sealed record MapLightFiles(string Map, string World, string EnvSet, string Lamps)
{
    public const string WorldKey = "WorldMgrName", EnvSetKey = "EnvSetName", LampsKey = "LocationalLightScenePlacement";
    public const string Folder = "Banc/GameBancParam", Ending = ".game__banc__GameBancParam.bgyml";

    /// <summary>A map's parameter file.</summary>
    public static string FileOf(string map) => $"{Folder}/{map}{Ending}";

    public static MapLightFiles? Of(LightFiles files, string map)
    {
        if (files.Read(FileOf(map)) is not { } read) return null;
        var values = new LightValues(read);
        return new MapLightFiles(map, LightFiles.FileOf(values.Text(WorldKey)), values.Text(EnvSetKey), LightFiles.FileOf(values.Text(LampsKey)));
    }

    /// <summary>The maps that have a map's parameter file as their parent, near or far: what is changed for it reaches them where they say nothing else.</summary>
    public static List<string> Below(LightFiles files, string map)
    {
        var all = files.All(Folder, Ending).Select(LightFiles.NameOf).ToList();
        var parents = all.ToDictionary(name => name, name => LightFiles.NameOf(files.Raw(FileOf(name))?.GetValueOrDefault(LightFiles.Parent) as string), StringComparer.Ordinal);
        return [.. all.Where(name => name != map && Chain(name).Contains(map))];

        IEnumerable<string> Chain(string name)
        {
            for (int step = 0; step < 8 && parents.TryGetValue(name, out var parent) && parent.Length > 0; step++) yield return name = parent;
        }
    }
}
