using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A map of the user's in <c>.ocarina/project.json</c>, made from one of the game's.</summary>
public sealed class NewMapEntry
{
    /// <summary>Its name in the game's map table, which every file of it carries, such as <c>Zz01_ForgeWoods_Adult</c>.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>What the user called it.</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    /// <summary>The game's map it is made from.</summary>
    [JsonPropertyName("from")]
    public string From { get; set; } = "";

    /// <summary><c>copy</c> for a copy of the map, or <c>blank</c> for a map with only what the user places.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = NewMaps.Copy;

    [JsonIgnore]
    public bool Blank => Kind == NewMaps.BlankKind;

    public NewMapSource Source() => new(Name, From, Blank);
}

/// <summary>A game map with no terrain, which a blank map can be made from.</summary>
/// <param name="Look">What it looks like, for the user to choose by: its sky, light, fog and sound stay.</param>
public sealed record MapShell(string From, string Look);

/// <summary>
/// New maps: a copy of one of the game's maps, or a blank map made from a map that has no terrain. The game knows a
/// map by a row of its map table, and a save records its map by the row's place in that table, which is sorted. A new
/// map's name therefore sorts after every map the game has and every new map made before it, so that no save made
/// earlier finds another map in its place. <c>docs/godot-project.md</c>, "New maps", has the rest.
/// </summary>
public static class NewMaps
{
    public const string Copy = "copy", BlankKind = "blank";

    /// <summary>Every new map's name starts with this, which sorts after every map of the game's.</summary>
    public const string Prefix = "Zz";

    /// <summary>
    /// The maps a blank map can be made from: their parameter files, with their parents, name no terrain (checked on
    /// the dump, 2026-12-09). Not the Dream World stages, which are entered by sleeping in a bed.
    /// </summary>
    public static readonly IReadOnlyList<MapShell> Shells =
    [
        new("Market_Child", "Town, outdoors, by day (the Market as a child)"),
        new("Market_Adult", "Ruined town, outdoors, dark (the Market as an adult)"),
        new("ForestTemple", "Forest Temple, indoors"),
        new("WaterTemple", "Water Temple, indoors"),
        new("ShadowTemple", "Shadow Temple, indoors"),
        new("InsideTheDekuTree", "Inside the Deku Tree"),
        new("InsideJabuJabuBelly", "Inside Jabu-Jabu's Belly"),
        new("GanonCastle", "Ganon's Castle, indoors"),
        new("InsideGanonCastle", "Inside Ganon's Castle"),
    ];

    /// <summary>
    /// Whether a copy can be made of the map: not a Dream World stage (a boss or enemy stage, its hub or its rooms),
    /// which is entered by sleeping in a bed and is black through a door, and not a cutscene's.
    /// </summary>
    public static bool Copyable(string map) => !map.EndsWith("Stage", StringComparison.Ordinal)
        && map is not ("EnemyMuseum" or "BossRushIntervalRoom") && !map.StartsWith("Demo_", StringComparison.Ordinal)
        && !map.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The project's dump, serving the project's new maps too.</summary>
    public static DumpFolder Open(ProjectRequest request) =>
        DumpFolder.Open(request.Dump).WithNewMaps(request.NewMaps.Select(entry => entry.Source()));

    /// <summary>The shells the dump has.</summary>
    public static IReadOnlyList<MapShell> ShellsIn(DumpFolder dump)
    {
        var maps = GameMapTable.Names(dump).ToHashSet(StringComparer.Ordinal);
        return [.. Shells.Where(shell => maps.Contains(shell.From))];
    }

    /// <summary>
    /// The name a new map gets: <c>Zz</c>, a number one more than the project's last new map's, the label in letters
    /// and digits, and the source's age (<c>_Child</c> or <c>_Adult</c>) when it has one, as map names do.
    /// </summary>
    public static string NameFor(string label, string from, IEnumerable<NewMapEntry> existing)
    {
        int number = existing.Select(entry => Regex.Match(entry.Name, @"\AZz(\d+)_"))
            .Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0).Max() + 1;
        // Child and Adult are left out of the label: the age is the map name's last part alone.
        var words = Regex.Matches(label, "[A-Za-z0-9]+").Select(match => match.Value)
            .Where(word => word is not ("Child" or "Adult" or "child" or "adult"))
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]);
        string stem = string.Concat(words);
        if (stem.Length == 0) throw new InvalidOperationException("Give the map a name with a letter or a digit in it.");
        if (stem.Length > 40) stem = stem[..40];
        string? age = from.Split('_').LastOrDefault(token => token is "Child" or "Adult");
        return $"{Prefix}{number:00}_{stem}" + (age is null ? "" : "_" + age);
    }

    /// <summary>
    /// Adds a new map to the project's request and returns it with its static placement file, which the import reads
    /// next. Throws when the map cannot be made.
    /// </summary>
    /// <param name="blank">A blank map, from one of <see cref="Shells"/>; otherwise a copy of the map.</param>
    public static (NewMapEntry Entry, string Bank) Add(string projectDir, string label, string from, bool blank)
    {
        var request = ManifestStore.LoadRequest(projectDir);
        var game = DumpFolder.Open(request.Dump);
        var maps = GameMapTable.Names(game).ToHashSet(StringComparer.Ordinal);
        if (!maps.Contains(from)) throw new InvalidOperationException($"The game has no map named {from}.");
        if (blank && !Shells.Any(shell => shell.From == from))
            throw new InvalidOperationException($"{from} has terrain, so a blank map cannot be made from it.");
        if (!blank && !Copyable(from))
            throw new InvalidOperationException($"{from} cannot be copied: it is a Dream World stage, a cutscene's "
                + "map, or a new map, none of which can be entered through an exit.");

        var entry = new NewMapEntry
        {
            Name = NameFor(label, from, request.NewMaps), Label = label.Trim(), From = from,
            Kind = blank ? BlankKind : Copy,
        };
        // The table is sorted and saves count its rows: a new map's row has to be the last.
        string? after = maps.Concat(request.NewMaps.Select(item => item.Name))
            .FirstOrDefault(name => string.CompareOrdinal(name, entry.Name) >= 0);
        if (after is not null)
            throw new InvalidOperationException($"{entry.Name} would sort before {after} in the game's map table, "
                + "which would make saves made in the maps after it load as another map.");

        var dump = game.WithNewMaps([.. request.NewMaps.Select(item => item.Source()), entry.Source()]);
        string bank = dump.NewMapBanks(entry.Source()).OrderByDescending(path => path.Contains("_Static.", StringComparison.Ordinal))
            .FirstOrDefault() ?? throw new InvalidOperationException($"{from} has no placement file to make a map from.");
        request.NewMaps.Add(entry);
        ManifestStore.SaveRequest(projectDir, request);
        return (entry, bank);
    }
}
