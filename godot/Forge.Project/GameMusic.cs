using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of the sounds a piece of the game's music is made of.</summary>
/// <param name="Stream">Its file: <c>BGM_Kokiri_Night_01</c>.</param>
/// <param name="Words">What it is in the piece: <c>Night 1</c>. Empty for a piece that is one sound.</param>
/// <param name="Until">When the game goes on to another part, in seconds, where it does not wait for the sound's end.</param>
public sealed record MusicSound(string Stream, string Words, double? Until);

/// <summary>A piece of the game's music. One that is silence has no parts.</summary>
public sealed record MusicPiece(string Name, IReadOnlyList<MusicSound> Parts)
{
    public string Words => MusicWords.Of(Name);
}

/// <summary>One of the game's actors that play a piece in an area of a map.</summary>
/// <param name="Maps">The maps that have such an area.</param>
/// <param name="Alone">
/// Whether the game itself has it with nothing but areas. The others are tied to a door that opens by day, or to a path along
/// which they grow louder, so what they do in an area alone is not known.
/// </param>
public sealed record MusicZone(string Actor, MusicPiece Piece, IReadOnlyList<string> Maps, bool Alone = false);

/// <summary>Where the game plays a sound.</summary>
/// <param name="Maps">The maps whose own music it is of.</param>
/// <param name="Zones">The maps with an area it is heard in.</param>
/// <param name="Events">The game's events that play it, by name.</param>
public sealed record MusicPlaces(IReadOnlyList<string> Maps, IReadOnlyList<string> Zones, IReadOnlyList<string> Events)
{
    /// <summary>The places in words, or an empty text when none is known.</summary>
    /// <param name="besides">A map that is not said.</param>
    public string Say(string? besides = null)
    {
        var said = new List<string>();
        if (Listed(Maps.Where(map => map != besides).Select(Named).ToList()) is { } maps) said.Add(maps);
        if (Listed(Zones.Where(map => map != besides).Select(Named).ToList()) is { } zones) said.Add($"areas of {zones}");
        // (a conversation's event has numbers for a name)
        var named = Events.Where(name => !char.IsDigit(name[0])).ToList();
        if (named.Count == 0 && Events.Count > 0) said.Add(Events.Count == 1 ? "a conversation" : $"{Events.Count} conversations");
        else if (Listed(named, Events.Count - named.Count) is { } events) said.Add($"the event{(Events.Count == 1 ? "" : "s")} {events}");
        return string.Join("; ", said);
    }

    /// <summary>A map as a person names it: Kakariko Village (child) for <c>KakarikoVillage_Child</c>.</summary>
    static string Named(string map)
    {
        foreach (string age in new[] { "Child", "Adult" })
            if (map.EndsWith("_" + age, StringComparison.Ordinal)) return $"{MapSelection.DisplayName(map[..^(age.Length + 1)])} ({age.ToLowerInvariant()})";
        return MapSelection.DisplayName(map);
    }

    const int Most = 3;

    static string? Listed(List<string> names, int more = 0)
    {
        if (names.Count == 0) return null;
        more += Math.Max(0, names.Count - Most);
        var first = names.Take(Most).ToList();
        if (more > 0) return $"{string.Join(", ", first)} and {more} more";
        return first.Count == 1 ? first[0] : $"{string.Join(", ", first[..^1])} and {first[^1]}";
    }
}

/// <summary>
/// The game's music: its pieces, the sounds each is made of, and where each is heard
/// (<c>docs/formats/sounds.md</c>, "What is heard in a map"). Read once a session, as every map is looked through for the
/// areas with a piece of their own.
/// </summary>
public sealed class GameMusic
{
    static readonly ConcurrentDictionary<string, Lazy<GameMusic>> s_known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The music of a dump. It takes a moment the first time, so the editor asks for it in the background.</summary>
    /// <exception cref="ImportException">A file of the dump cannot be read.</exception>
    public static GameMusic Of(DumpFolder dump) => s_known.GetOrAdd(dump.Romfs, _ => new(() => new GameMusic(dump))).Value;

    /// <summary>What was read of a dump already, or null.</summary>
    public static GameMusic? Known(string romfs) => s_known.TryGetValue(romfs, out var found) && found.IsValueCreated ? found.Value : null;

    readonly Dictionary<string, string?> _maps = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _sceneries = new(StringComparer.Ordinal);
    readonly Dictionary<string, MusicPlaces> _places = new(StringComparer.Ordinal);

    /// <summary>The pieces, by name.</summary>
    public IReadOnlyDictionary<string, MusicPiece> Pieces { get; }

    /// <summary>The game's actors that play a piece in an area, in the order of their names.</summary>
    public IReadOnlyList<MusicZone> Zones { get; }

    /// <summary>The game's maps, in the order of its table.</summary>
    public IReadOnlyCollection<string> Maps => _sceneries.Keys;

    /// <summary>The piece a map of the game's has as its own, or null when it has none.</summary>
    public MusicPiece? Own(string map) => _maps.GetValueOrDefault(map) is { } name ? Pieces.GetValueOrDefault(name) : null;

    /// <summary>What the game's table says a map sounds like (<c>SoundSceneryName</c>), or null for one that is not in it.</summary>
    public string? Scenery(string map) => _sceneries.GetValueOrDefault(map);

    /// <summary>The areas of a map that have a piece of their own.</summary>
    public IEnumerable<MusicZone> In(string map) => Zones.Where(zone => zone.Maps.Contains(map));

    public MusicPlaces Where(string stream) => _places.GetValueOrDefault(stream) ?? new([], [], []);

    GameMusic(DumpFolder dump)
    {
        var links = Links(dump);
        Pieces = ReadPieces(dump, links);
        ReadMaps(dump);
        Zones = ReadZones(dump, links);
        var events = ReadEvents(dump);
        foreach (string stream in Pieces.Values.Concat(Zones.Select(zone => zone.Piece)).SelectMany(piece => piece.Parts).Select(part => part.Stream).Distinct())
        {
            bool Has(MusicPiece? piece) => piece?.Parts.Any(part => part.Stream == stream) == true;
            _places[stream] = new([.. Maps.Where(map => Has(Own(map)))],
                [.. Zones.Where(zone => Has(zone.Piece)).SelectMany(zone => zone.Maps).Distinct().Order(StringComparer.Ordinal)],
                [.. events.Where(item => Has(Pieces.GetValueOrDefault(item.Key))).SelectMany(item => item.Value).Distinct().Order(StringComparer.Ordinal)]);
        }
    }

    internal static SoundBanks? Links(DumpFolder dump) => Last(dump, "SLink2", "slink2.Product.*.bslnk*") is { } path ? new SoundBanks(dump.Read(path)) : null;

    internal static string? Last(DumpFolder dump, string folder, string search) => dump.Files(folder, search).Order(StringComparer.Ordinal).LastOrDefault();

    /// <summary>The long sound one of a user's names plays, or null when it plays none itself.</summary>
    static string? Stream(DumpFolder dump, Dictionary<string, List<string>>? sounds, string key) =>
        sounds?.GetValueOrDefault(key)?.FirstOrDefault(text => dump.Exists(StreamFile.PathOf(text)));

    static Dictionary<string, MusicPiece> ReadPieces(DumpFolder dump, SoundBanks? links)
    {
        var found = new Dictionary<string, MusicPiece>(StringComparer.Ordinal);
        if (links is null || Last(dump, "Sound/Bgm", "bgm.Product.*.byml*") is not { } path
            || (dump.ReadByml(path) as Dictionary<string, object?>)?.GetValueOrDefault("BGM") is not Dictionary<string, object?> all) return found;
        foreach (var (name, value) in all)
        {
            if (value is not Dictionary<string, object?> music) continue;
            var sounds = music.GetValueOrDefault("SLinkUserName") is string user ? links.Of(user) : null;
            var until = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (var node in (music.GetValueOrDefault("Node") as List<object?> ?? []).OfType<Dictionary<string, object?>>())
            {
                if (node.GetValueOrDefault("Key") is not string key || Stream(dump, sounds, key) is not { } stream) continue;
                double? end = node.GetValueOrDefault("IsDurationAuto") is false && node.GetValueOrDefault("Duration") is Dictionary<string, object?> lasts
                    && lasts.GetValueOrDefault("Type") is "Second" && lasts.GetValueOrDefault("Value") is float seconds and > 0 ? seconds : null;
                // (one played in two places of a piece is cut only when it is in both)
                until[stream] = until.TryGetValue(stream, out var other) ? other is null || end is null ? null : Math.Max(other.Value, end.Value) : end;
            }
            found[name] = Piece(name, until);
        }
        return found;
    }

    static MusicPiece Piece(string name, Dictionary<string, double?> streams) =>
        new(name, [.. MusicWords.Parts(streams.Keys).Select(part => new MusicSound(part.Stream, part.Words, streams[part.Stream]))]);

    /// <summary>Each map's scenery, and the piece that has, its own or the one of the scenery it is made from.</summary>
    void ReadMaps(DumpFolder dump)
    {
        var pieces = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (string pack in dump.Files("Pack", "Bootup.*pack*").Order(StringComparer.Ordinal))
        {
            var files = new SarcArchive(dump.Read(pack));
            foreach (string file in files.Names.Where(name => name.StartsWith("Sound/Scenery/", StringComparison.Ordinal)))
                if (files.TryRead(file, out var data) && Byml.Load(data) is Dictionary<string, object?> own && own.GetValueOrDefault("Label") is string label)
                    pieces[label] = ActorFacter.Load(files, dump, file)?.GetValueOrDefault("BgmName") as string;
        }
        if (GameMapTable.Path(dump) is not { } table) return;
        foreach (var row in (dump.ReadByml(table) as List<object?> ?? []).OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("__RowId") is not string map || row.GetValueOrDefault("SoundSceneryName") is not string scenery) continue;
            _sceneries[map] = scenery;
            _maps[map] = pieces.GetValueOrDefault(scenery);
        }
    }

    List<MusicZone> ReadZones(DumpFolder dump, SoundBanks? links)
    {
        var maps = new ConcurrentDictionary<string, ConcurrentDictionary<string, bool>>(StringComparer.Ordinal);
        var alone = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        var packs = dump.Files("Pack/Actor", Prefix + "*.pack*").ToDictionary(path => path[(path.LastIndexOf('/') + 1)..].Split('.')[0], path => path, StringComparer.Ordinal);
        Parallel.ForEach(Banks(dump), path =>
        {
            try
            {
                byte[] data = dump.Read(path);
                // (a file without the letters has none, and most have not)
                if (data.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(Prefix)) < 0) return;
                var placed = ActorList.Read(Byml.Load(data), "").ToList();
                var areas = placed.Where(actor => actor.Gyaml == MapGroups.TriggerActor).Select(actor => actor.Hash).ToHashSet();
                foreach (var actor in placed.Where(actor => packs.ContainsKey(actor.Gyaml)))
                {
                    maps.GetOrAdd(actor.Gyaml, _ => new(StringComparer.Ordinal))[Blocks.GameMapName(path)] = true;
                    var links = (actor.SourceRecord?.GetValueOrDefault("Links") as List<object?> ?? []).OfType<Dictionary<string, object?>>().ToList();
                    if (links.Count > 0 && actor.SourceRecord?.ContainsKey("Rails") != true && links.All(link => areas.Contains(PlacementMap.Hash(link.GetValueOrDefault("Dst")))))
                        alone[actor.Gyaml] = true;
                }
            }
            catch (Exception ex) when (ex is ImportException or IOException) { }
        });
        return [.. packs.OrderBy(pack => pack.Key, StringComparer.Ordinal).Select(pack =>
        {
            var files = new SarcArchive(dump.Read(pack.Value));
            var components = ActorBehaviour.Components(files, pack.Key);
            var table = components.TryGetValue("GameParameterTableRef", out var tableRef) ? ActorFacter.Load(files, dump, tableRef) : null;
            var area = (table?.GetValueOrDefault("Components") as Dictionary<string, object?>)?.GetValueOrDefault("AreaBgmParam") is string param ? ActorFacter.Load(files, dump, param) : null;
            // Some name a piece of the table, some a sound of the actor's own.
            var names = new[] { "BgmName", "AreaBgmName" }.Select(key => area?.GetValueOrDefault(key) as string).OfType<string>().Where(name => name.Length > 0).ToList();
            var piece = names.Select(name => Pieces.GetValueOrDefault(name)).FirstOrDefault(found => found is not null);
            if (piece is null)
            {
                var user = components.TryGetValue("SLinkRef", out var link) ? ActorFacter.Load(files, dump, link)?.GetValueOrDefault("UserName") as string : null;
                var sounds = user is null ? null : links?.Of(user);
                var streams = names.Select(name => Stream(dump, sounds, name)).OfType<string>().Distinct().ToDictionary(stream => stream, _ => (double?)null);
                piece = Piece(names.FirstOrDefault() ?? pack.Key, streams);
            }
            return new MusicZone(pack.Key, piece, maps.TryGetValue(pack.Key, out var held) ? [.. held.Keys.Order(StringComparer.Ordinal)] : [], alone.ContainsKey(pack.Key));
        })];
    }

    /// <summary>What the game's actors with a piece of their own begin with.</summary>
    public const string Prefix = "BGM_";

    /// <summary>Every placement file of the game's maps.</summary>
    static List<string> Banks(DumpFolder dump)
    {
        string banc = Path.Combine(dump.Romfs, "Banc");
        return !Directory.Exists(banc) ? [] : [.. Directory.EnumerateFiles(banc, "*.bcett.byml*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/'))];
    }

    /// <summary>The game's events that start each piece, as its own table of what they do says.</summary>
    static Dictionary<string, List<string>> ReadEvents(DumpFolder dump)
    {
        var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (Last(dump, "RSDB", "GameAnalyzedEventInfo.Product.*.rstbl.byml*") is not { } table) return found;
        foreach (var row in (dump.ReadByml(table) as List<object?> ?? []).OfType<Dictionary<string, object?>>())
            foreach (string piece in (row.GetValueOrDefault("BgmNameList") as List<object?> ?? []).OfType<string>())
                if (row.GetValueOrDefault("__RowId") is string { Length: > 0 } name)
                    (found.TryGetValue(piece, out var names) ? names : found[piece] = []).Add(name);
        return found;
    }
}

/// <summary>The game's names of its music in words. It has no other names for it that a person could read.</summary>
public static partial class MusicWords
{
    static readonly (string Name, string Words)[] Known =
        [("Daytime", "day"), ("DayTime", "day"), ("Intro", "beginning"), ("Outro", "end"), ("Loop", "goes round"), ("MainLoop", "main part"), ("Main", "main part"), ("Dm", "Cutscene"), ("HrlField", "Hyrule Field"),
            ("HrlCastle", "Hyrule Castle"), ("DeathMtTrail", "Death Mountain Trail")];

    static readonly string[] Times = ["EarlyMorning", "Morning", "Daytime", "DayTime", "Afternoon", "Evening", "Night"];

    /// <summary>A piece, a sound or an actor with one: <c>BGM_Shop_KokiriForest</c> is <c>Shop Kokiri Forest</c>.</summary>
    public static string Of(string name) => Say(Tokens(name));

    static List<string> Tokens(string name) => [.. name.Split('_', StringSplitOptions.RemoveEmptyEntries).SkipWhile(token => token is "BGM" or "SEQ" or "SE")];

    /// <summary>What each sound of a piece is in it, from what its name has that the others' have not, by the time of day and then in order.</summary>
    public static List<(string Stream, string Words)> Parts(IEnumerable<string> streams)
    {
        var all = streams.Select(stream => (Stream: stream, Tokens: Tokens(stream))).ToList();
        if (all.Count == 1) return [(all[0].Stream, "")];
        if (all.Count == 0) return [];
        int least = all.Min(item => item.Tokens.Count);
        int start = 0, end = 0;
        while (start < least - 1 && all.All(item => item.Tokens[start] == all[0].Tokens[start])) start++;
        while (end < least - start - 1 && all.All(item => item.Tokens[^(end + 1)] == all[0].Tokens[^(end + 1)])) end++;
        var sorted = all.Select(item => (item.Stream, Tokens: Own(item.Tokens, item.Tokens[start..^end]))).OrderBy(item => Time(item.Tokens)).ThenBy(item => Place(item.Stream), StringComparer.Ordinal).ToList();
        int part = 0;
        // (a part whose name has nothing but letters and a number says nothing to anybody)
        return [.. sorted.Select(item => (item.Stream, item.Tokens.All(token => Code().IsMatch(token)) ? $"Part {++part}" : Say(item.Tokens)))];

        // From the time of day on, where the name has one.
        static List<string> Own(List<string> whole, List<string> own) => whole.FindIndex(token => Times.Contains(token)) is >= 0 and var at ? whole[at..] : own;
        static int Time(List<string> tokens) => tokens.Count > 0 && Array.IndexOf(Times, tokens[0]) is >= 0 and var at ? at == 3 ? 2 : at : -1;
    }

    /// <summary>A name with its numbers filled up, so that 2 comes before 10, and a beginning before what it is the beginning of.</summary>
    static string Place(string name) => Number().Replace(name.Replace("_Intro", "_ ", StringComparison.Ordinal).Replace("_Outro", "_~", StringComparison.Ordinal),
        match => match.Value.PadLeft(6, '0'));

    static string Say(List<string> tokens)
    {
        var words = tokens.Select(token => Number().Replace(token, "").Length == 0 ? int.Parse(token, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
            : Known.FirstOrDefault(known => known.Name == token).Words ?? (Times.Contains(token) ? Split(token).ToLowerInvariant() : Split(token)));
        string said = string.Join(' ', words);
        return said.Length == 0 ? "" : char.ToUpperInvariant(said[0]) + said[1..];
    }

    static string Split(string token) => Humps().Replace(token, " ");

    [GeneratedRegex("^[A-Z]*[0-9]*$")]
    private static partial Regex Code();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Number();

    [GeneratedRegex("(?<=[a-z])(?=[A-Z0-9])")]
    private static partial Regex Humps();
}
