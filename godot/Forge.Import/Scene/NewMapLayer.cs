using System.IO.Enumeration;

namespace OcarinaForge.Import;

/// <summary>A map of the user's, made from one of the game's and known by a name of its own.</summary>
/// <param name="Name">
/// The map's name in the game's map table, such as <c>Zz01_ForgeWoods_Adult</c>. Every file of it is named for it.
/// </param>
/// <param name="From">The game's map it is made from, such as <c>LostWood_Adult</c>.</param>
/// <param name="Blank">
/// The map keeps none of its source's pieces: only its start points and the actors that run the whole map, and none
/// of its baked collision.
/// </param>
/// <param name="Dungeon">
/// The dungeon whose small keys, map, compass and boss key the map's count toward, by its row in the game's dungeon
/// table (see <see cref="DungeonTable"/>), such as <c>BottomOfTheWell</c>. The map gets a dungeon entry of its own, as
/// Gerudo Fortress has: that dungeon's <c>TargetGameData</c>, marked as a field map's, with one room and none of the
/// dungeon's rooms, so nothing in it waits for the player to enter a room. Null keeps its source's, or none.
/// </param>
/// <param name="Place">
/// The map is a place of its own (<see cref="PlaceName"/>), not its source's: its parameter file's <c>BaseLocation</c>
/// and the area zones that named its source's place name its own, whose row in the game's place table and whose name
/// in <c>LocationMsg/Location</c> the export adds. False keeps its source's place.
/// </param>
public sealed record NewMapSource(string Name, string From, bool Blank, string? Dungeon = null, bool Place = false)
{
    /// <summary>
    /// The new map's own place: its name without the age, such as <c>Zz01_ForgeTownTest</c>, so that both ages of a
    /// place share it as the game's maps do. It is the place's row key in <c>RSDB/Location</c> and its label in
    /// <c>LocationMsg/Location</c>.
    /// </summary>
    public string PlaceName => PlaceOfName(Name);

    /// <summary>A map name without its age (<c>_Child</c> or <c>_Adult</c>).</summary>
    public static string PlaceOfName(string map) =>
        map.EndsWith("_Child", StringComparison.Ordinal) || map.EndsWith("_Adult", StringComparison.Ordinal)
            ? map[..^6] : map;

    /// <summary>How the game names a place: its row in the place table, and a map's <c>BaseLocation</c>.</summary>
    public static string LocationPath(string place) => $"Work/Location/{place}.game__location__Location.gyml";

    /// <summary>The place a path such as <see cref="LocationPath"/> names, or null.</summary>
    public static string? PlaceOfPath(string? path) =>
        path is not null && path.StartsWith("Work/Location/", StringComparison.Ordinal)
            ? path["Work/Location/".Length..].Split('.')[0] : null;

    /// <summary>
    /// The place a game map is: its parameter file's <c>BaseLocation</c>, looked up through its parents as the game
    /// does (<c>Market_Adult</c> has its parent's, <c>Market</c>), or null when it names none (boss rooms).
    /// </summary>
    public static string? PlaceOf(DumpFolder dump, string map)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? current = map;
        while (current is not null && seen.Add(current))
        {
            string path = $"Banc/GameBancParam/{current}.game__banc__GameBancParam.bgyml";
            if (!dump.Exists(path) || dump.ReadByml(path) is not Dictionary<string, object?> param) return null;
            if (PlaceOfPath(param.GetValueOrDefault("BaseLocation") as string) is { } place) return place;
            current = param.GetValueOrDefault("$parent") is string parent
                ? parent[(parent.LastIndexOf('/') + 1)..].Split('.')[0] : null;
        }
        return null;
    }

    /// <summary>
    /// Keys a new map's parameter file does not keep, whatever it is made from: <c>IsRaffleRichardAppearPos</c> makes
    /// the game draw where Richard, the Market's dog, shows up (seen 2026-12-17: a copy of the Market set
    /// <c>SubEvent_FindRichard_RandomAppear_03</c> on arrival).
    /// </summary>
    public static readonly string[] ParamLeavesOut = ["IsRaffleRichardAppearPos"];

    /// <summary>
    /// Points the area zones (<c>LocationArea</c>) that name the place <paramref name="from"/> at
    /// <paramref name="to"/>, and returns how many it changed. Zones of other places, such as the Temple of Time's door
    /// in the Market, stay. A moved zone loses the story condition its source gave it (<c>Presence</c>: the Market's
    /// shows only once <c>Dm_HrlCastle_0005</c> has played), which is about the source's place, not the new one.
    /// </summary>
    public static int MovePlace(IEnumerable<Dictionary<string, object?>> actors, string from, string to)
    {
        int moved = 0;
        foreach (var actor in actors)
        {
            if (actor.GetValueOrDefault("Gyaml") as string != "LocationArea"
                || actor.GetValueOrDefault("Dynamic") is not Dictionary<string, object?> settings
                || settings.GetValueOrDefault("Location") as string != from) continue;
            settings["Location"] = to;
            actor.Remove("Presence");
            moved++;
        }
        return moved;
    }

    /// <summary>How far below its map, in metres, a blank map's collision goes, where nothing can reach it.</summary>
    public const float Depth = 10000;

    /// <summary>The folder of the game's dungeon files, one a dungeon.</summary>
    public const string DungeonFolder = "Scene/Component/DungeonParam";

    /// <summary>
    /// The path by which a map's parameter file names a dungeon's file, its <c>DungeonParam</c>, as the game's maps do.
    /// </summary>
    public static string DungeonParamPath(string dungeon) =>
        $"Work/{DungeonFolder}/{dungeon}.game__scene__DungeonParam.gyml";

    /// <summary>A dungeon's file in the RomFS.</summary>
    public static string DungeonFile(string dungeon) => $"{DungeonFolder}/{dungeon}.game__scene__DungeonParam.bgyml";

    /// <summary>
    /// The setting by which a placement names its dungeon room. In a dungeon the game makes a placement only while the
    /// player is in its room or one next to it, which the dungeon's room areas tell; a new map has none of them.
    /// </summary>
    public const string RoomKey = "DefaultDungeonRoomIndex";

    /// <summary>
    /// The one room a new map's dungeon entry has, as Gerudo Fortress's: no hints, no lighting of its own, not a boss's.
    /// </summary>
    public static Dictionary<string, object?> FieldRoom() => new(StringComparer.Ordinal)
    {
        ["EnvConditionParam"] = "", ["EnvParamFile"] = "", ["IsBossRoom"] = false, ["IsHintEmpty"] = true,
        ["Label"] = "", ["LoopEvent"] = "", ["RoomStep"] = new List<object?>(),
    };

    /// <summary>Takes the room numbers out of placements' settings, and returns how many it took out.</summary>
    public static int DropRooms(IEnumerable<Dictionary<string, object?>> actors)
    {
        int dropped = 0;
        foreach (var actor in actors)
        {
            if (actor.GetValueOrDefault("Dynamic") is not Dictionary<string, object?> settings
                || !settings.Remove(RoomKey)) continue;
            dropped++;
            if (settings.Count == 0) actor.Remove("Dynamic");
        }
        return dropped;
    }
}

/// <summary>
/// Serves the files of new maps from the dump: each of the source map's own files, under the new map's name, with
/// the placement files and the parameter file naming the new map as their own. A blank map's placement files are
/// served with only what it keeps, its collision files with every body moved far below the map, and its parameter
/// file without its source's ground height; it has none of its source's volume stats or plant placements.
/// <c>docs/formats/new-maps.md</c>, "New maps", says which files a map is made of.
/// </summary>
internal sealed class NewMapLayer
{
    /// <summary>
    /// Actors a blank map keeps: its start points, which exits name, and those that run the whole map. Its exits stay
    /// too, with what fires them (see ExitParts). Everything else, pieces, objects, characters, areas, anchors and
    /// rails, is taken out.
    /// </summary>
    internal static readonly string[] Kept =
    [
        "StartPos", "SoundSettingActor", "AutoPlaceLayerSoundSettingActor", "LocationArea", "GroundControlActor",
        "SupplyItemResetSystemActor", "LocationalLight", "AreaOverwriteEnvParam",
    ];

    /// <summary>
    /// Folders of files a blank map does not have, since they describe its source's pieces where they stood:
    /// <c>Phive/VolumeStats</c> holds the source's solid volume, so the game takes the player standing where one of
    /// its buildings was for stuck in it and keeps sending him back to where he came in (seen on 2026-12-14), and
    /// <c>Foliage/Placement</c> puts its plants where its planters and gardens were, so they float in the air. Nor
    /// <c>Game/VolumeStatsAABB</c>, the box the volume stats fill: with it the game takes the player outside it for
    /// fallen out of the world, though the map has no volume stats, and sends him back a heart short (seen on
    /// 2026-12-17, the Market's box ending at z 85 beside the owner's Forest Temple room).
    /// </summary>
    internal static readonly string[] BlankLeavesOut = ["Phive/VolumeStats/", "Foliage/Placement/", "Game/VolumeStatsAABB/"];

    /// <summary>
    /// Keys a blank map's parameter file does not keep: <c>HeightMapParam</c> is the source's ground height, which
    /// brings its haze and its ground where the new map has none, and <c>VolumeStatsMode</c> makes the game look for
    /// volume stats in tiles, which a blank map never has.
    /// </summary>
    internal static readonly string[] BlankParamLeavesOut = ["HeightMapParam", "VolumeStatsMode"];

    /// <summary>
    /// Where a map's files are in a folder named for its area, which may hold several maps (<c>Banc/Market/</c> has
    /// <c>Market_Child</c> and <c>Market_Adult</c>). The area is the one of the map's <c>Banc.Main</c> path, which a new
    /// map keeps, so the folder keeps its name even where the source map is called the same, as 15 dungeons are: with
    /// <c>Banc/Zz01_Cave/</c> for <c>Banc/IceCavern/</c> the game found no placements and no floor (seen on 2027-01-01).
    /// Any other folder with a map's name (<c>PreComputedCulling/</c>, <c>Bake/Probe/Scene/</c>) is the map's own.
    /// </summary>
    internal static readonly string[] AreaFolders = ["Banc/", "Phive/StaticCompoundBody/", "Phive/VolumeStats/", "Foliage/Placement/Scene/"];

    /// <summary>
    /// Folders a map's parameter file names by path, and a new map's still names its source's: the ground's tiles are not
    /// copied with it. Logic modules are named so too, from inside the placements.
    /// </summary>
    static readonly string[] NamedByPath = ["TerrainArc/", "Logic/", NewMapSource.DungeonFolder + "/"];

    /// <summary>What stands before the map's name in the names of its files: nothing, its baked light's, its small map picture's.</summary>
    static readonly string[] Leads = ["", "RBake_Scene_", "Mini_"];

    readonly DumpFolder _game;
    readonly List<(NewMapSource Map, string[] Longer)> _maps = [];
    readonly Dictionary<string, byte[]?> _served = new(StringComparer.Ordinal);
    string[]? _all;

    /// <summary><see cref="DumpFolder.KeepReads"/> of the game's files the new maps are made from.</summary>
    public IDisposable KeepReads() => _game.KeepReads();

    public NewMapLayer(DumpFolder game, IEnumerable<NewMapSource> maps)
    {
        _game = game;
        var names = GameMapTable.Names(game);
        foreach (var map in maps)
        {
            // A map whose name begins with the source's, such as KakarikoVillage_Adult_Alternative for
            // KakarikoVillage_Adult, is another map: its files are not this one's.
            string[] longer = [.. names.Where(name => name.Length > map.From.Length
                && name.StartsWith(map.From + "_", StringComparison.Ordinal))];
            _maps.Add((map, longer));
        }
    }

    public IReadOnlyList<NewMapSource> Maps => [.. _maps.Select(item => item.Map)];

    /// <summary>
    /// The path of a map's file under another map's name, or null when it is no file of the map. A file is a map's when its
    /// name begins with the map's (and no longer map's), or when it is in a folder of the map's own. Only that name
    /// changes: what follows in a plant file's (<c>IceCavern.IceCavern.Moss.flnt</c>) is the plant scene its parameter file
    /// names, and a piece called for the dungeon it was made for (<c>Obj_IceCavern_Door_A_01</c>) is found by its own name.
    /// </summary>
    static string? Renamed(string path, string from, string to, string[] longer)
    {
        if (NamedByPath.Any(folder => path.StartsWith(folder, StringComparison.Ordinal))) return null;
        bool area = AreaFolders.Any(folder => path.StartsWith(folder, StringComparison.Ordinal)), its = false;
        string[] parts = path.Split('/');
        for (int at = 0; at < parts.Length - 1 && !area; at++)
        {
            if (parts[at] != from) continue;
            parts[at] = to;
            its = true;
        }
        string file = parts[^1];
        foreach (string lead in Leads)
        {
            if (!Begins(file, lead + from) || longer.Any(name => Begins(file, lead + name))) continue;
            parts[^1] = lead + to + file[(lead.Length + from.Length)..];
            its = true;
            break;
        }
        return its ? string.Join('/', parts) : null;
    }

    /// <summary>Whether a file's name begins with a whole name: <c>Market_Child_Static</c> with Market_Child, not with Market_Ch.</summary>
    static bool Begins(string file, string name) => file.StartsWith(name, StringComparison.Ordinal)
        && (file.Length == name.Length || file[name.Length] is '.' or '_');

    /// <summary>The new map a path is a file of, and the game's file it is made from, or null.</summary>
    public (NewMapSource Map, string Source)? Source(string relative)
    {
        relative = relative.Replace('\\', '/');
        foreach (var (map, longer) in _maps)
        {
            if (!relative.Contains(map.Name, StringComparison.Ordinal)) continue;
            // Its dungeon entry is made from its dungeon's.
            if (relative.StartsWith(NewMapSource.DungeonFolder + "/", StringComparison.Ordinal))
                return map.Dungeon is { Length: > 0 } dungeon && relative == NewMapSource.DungeonFile(map.Name)
                    && _game.Exists(NewMapSource.DungeonFile(dungeon))
                    ? (map, NewMapSource.DungeonFile(dungeon)) : null;
            if (map.Blank && BlankLeavesOut.Any(folder => relative.StartsWith(folder, StringComparison.Ordinal)))
                return null;
            return Renamed(relative, map.Name, map.From, []) is { } source
                && Renamed(source, map.From, map.Name, longer) == relative && _game.Exists(source) ? (map, source) : null;
        }
        return null;
    }

    /// <summary>The file as the new map has it, decompressed.</summary>
    public byte[] Read(string relative, string source, NewMapSource map)
    {
        byte[]? changed = Changed(relative, source, map);
        return changed ?? _game.Read(source);
    }

    /// <summary>The file as it would be stored: compressed as the game's file it is made from.</summary>
    public byte[] Stored(string relative, string source, NewMapSource map)
    {
        byte[]? changed = Changed(relative, source, map);
        return changed is null ? _game.Stored(source) : _game.Pack(source, changed);
    }

    /// <summary>Whether the new map changes the file it is made from, rather than serving its bytes as they are.</summary>
    public bool Changes(string relative, string source, NewMapSource map) => Changed(relative, source, map) is not null;

    /// <summary>The files of a folder that new maps add to it, matching a file name pattern.</summary>
    public IEnumerable<string> Files(string relativeDirectory, string search)
    {
        string dir = relativeDirectory.Replace('\\', '/').TrimEnd('/');
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (map, longer) in _maps)
        {
            if (dir == NewMapSource.DungeonFolder)
            {
                string own = NewMapSource.DungeonFile(map.Name);
                if (Source(own) is not null && !_game.Exists(own) && seen.Add(own)
                    && FileSystemName.MatchesSimpleExpression(search, own.AsSpan(own.LastIndexOf('/') + 1), ignoreCase: true))
                    yield return own;
                continue;
            }
            // A folder named for the new map lists its source's folder; any other folder, its files named for the source.
            string from = string.Join('/', dir.Split('/').Select(part => part == map.Name ? map.From : part));
            foreach (string file in _game.Files(from, "*"))
            {
                if (Renamed(file, map.From, map.Name, longer) is not { } path
                    || !path.StartsWith(dir + "/", StringComparison.Ordinal)) continue;
                if (!FileSystemName.MatchesSimpleExpression(search, path.AsSpan(path.LastIndexOf('/') + 1), ignoreCase: true)) continue;
                if (Source(path) is null || _game.Exists(path) || !seen.Add(path)) continue;
                yield return path;
            }
        }
    }

    /// <summary>A new map's placement files, by their path in the RomFS.</summary>
    public IEnumerable<string> Banks(NewMapSource map)
    {
        string[] longer = _maps.Find(item => item.Map == map).Longer ?? [];
        string banc = Path.Combine(_game.Romfs, "Banc");
        if (!Directory.Exists(banc)) yield break;
        foreach (string folder in Directory.EnumerateDirectories(banc).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(folder);
            foreach (string file in _game.Files($"Banc/{name}", map.From + "_*.bcett.byml*"))
            {
                if (Renamed(file, map.From, map.Name, longer) is { } served && Source(served) is { } found && found.Map == map)
                    yield return served;
            }
        }
    }

    /// <summary>Every file of a new map, by its path in the RomFS.</summary>
    public IEnumerable<string> All(NewMapSource map)
    {
        _all ??= [.. Directory.EnumerateFiles(_game.Romfs, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_game.Romfs, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];
        string[] longer = _maps.Find(item => item.Map == map).Longer ?? [];
        foreach (string path in _all)
            if (path.Contains(map.From, StringComparison.Ordinal) && Renamed(path, map.From, map.Name, longer) is { } served
                && Source(served) is { } found && found.Map == map && found.Source == path) yield return served;
        string dungeon = NewMapSource.DungeonFile(map.Name);
        if (Source(dungeon) is { } own && own.Map == map) yield return dungeon;
    }

    /// <summary>A file the new map changes from its source's, or null when it is served as the game has it.</summary>
    byte[]? Changed(string relative, string source, NewMapSource map)
    {
        if (_served.TryGetValue(relative, out var cached)) return cached;
        byte[]? changed = null;
        string name = relative[(relative.LastIndexOf('/') + 1)..];
        if (name.Contains(".bcett.byml", StringComparison.Ordinal) || relative.StartsWith("Banc/GameBancParam/",
                StringComparison.Ordinal))
        {
            byte[] plain = _game.Read(source);
            object? root = Rename(Byml.Load(plain), map);
            if (map.Blank && name.Contains(".bcett.byml", StringComparison.Ordinal)
                && root is Dictionary<string, object?> placements)
                Clear(placements);
            if (map.Dungeon is { Length: > 0 } && name.Contains(".bcett.byml", StringComparison.Ordinal)
                && root is Dictionary<string, object?> rooms && rooms.GetValueOrDefault("Actors") is List<object?> all)
                NewMapSource.DropRooms(all.OfType<Dictionary<string, object?>>());
            // A place of its own: the zones that named its source's place name its own (docs/formats/new-maps.md, "A new map's
            // place").
            if (map.Place && name.Contains(".bcett.byml", StringComparison.Ordinal)
                && root is Dictionary<string, object?> zones && zones.GetValueOrDefault("Actors") is List<object?> listed
                && SourcePlace(map) is { } from)
                NewMapSource.MovePlace(listed.OfType<Dictionary<string, object?>>(), from, map.PlaceName);
            if (!name.Contains(".bcett.byml", StringComparison.Ordinal) && root is Dictionary<string, object?> param)
            {
                if (map.Blank)
                    foreach (string key in BlankParamLeavesOut) param.Remove(key);
                foreach (string key in NewMapSource.ParamLeavesOut) param.Remove(key);
                if (map.Place) param["BaseLocation"] = NewMapSource.LocationPath(map.PlaceName);
                // The dungeon the map's keys and items count toward: DungeonParam names the map's own dungeon entry,
                // whose TargetGameData is its dungeon's (docs/formats/new-maps.md, "New maps", "A map's dungeon").
                if (map.Dungeon is { Length: > 0 }) param["DungeonParam"] = NewMapSource.DungeonParamPath(map.Name);
            }
            changed = BymlWriter.Dump(root, BymlWriter.Version(plain), BymlWriter.IsBigEndian(plain));
        }
        else if (relative.StartsWith(NewMapSource.DungeonFolder + "/", StringComparison.Ordinal))
        {
            byte[] plain = _game.Read(source);
            if (Byml.Load(plain) is Dictionary<string, object?> entry)
            {
                // A field map's entry, as Gerudo Fortress's: its keys count, and it has no rooms to enter.
                entry["IsFieldData"] = true;
                entry["RoomParam"] = new List<object?> { NewMapSource.FieldRoom() };
                changed = BymlWriter.Dump(entry, BymlWriter.Version(plain), BymlWriter.IsBigEndian(plain));
            }
        }
        else if (map.Blank && relative.StartsWith("Phive/StaticCompoundBody/", StringComparison.Ordinal))
        {
            var file = CompoundFile.Parse(_game.Read(source));
            // What the map keeps keeps its collision: an area such as an exit takes its trigger from it.
            file.Sink(NewMapSource.Depth, KeptHashes(map));
            // Its water is the source's, where the source's pieces were: a prefab's export brings its own.
            file.ReplaceWater([]);
            changed = file.Write();
        }
        _served[relative] = changed;
        return changed;
    }

    readonly Dictionary<string, string?> _places = new(StringComparer.Ordinal);

    /// <summary>The source map's place, read once.</summary>
    string? SourcePlace(NewMapSource map)
    {
        if (!_places.TryGetValue(map.From, out var place)) _places[map.From] = place = NewMapSource.PlaceOf(_game, map.From);
        return place;
    }

    /// <summary>The placements a blank map keeps, from its placement files as they are served.</summary>
    HashSet<ulong> KeptHashes(NewMapSource map)
    {
        var kept = new HashSet<ulong>();
        foreach (string bank in Banks(map))
        {
            if (Source(bank) is not { } found
                || Byml.Load(Read(bank, found.Source, map)) is not Dictionary<string, object?> root
                || root.GetValueOrDefault("Actors") is not List<object?> actors) continue;
            foreach (var actor in actors.OfType<Dictionary<string, object?>>())
                if (Hash(actor.GetValueOrDefault("Hash")) is { } hash) kept.Add(hash);
        }
        return kept;
    }

    /// <summary>The paths by which a map's files name themselves, set to the new map's.</summary>
    static object? Rename(object? value, NewMapSource map)
    {
        string from = $"/{map.From}.bcett.json", to = $"/{map.Name}.bcett.json";
        return value switch
        {
            string text when text.StartsWith("Work/Banc/Scene/", StringComparison.Ordinal)
                && text.EndsWith(from, StringComparison.Ordinal) => text[..^from.Length] + to,
            Dictionary<string, object?> dictionary => dictionary.ToDictionary(pair => pair.Key,
                pair => Rename(pair.Value, map), StringComparer.Ordinal),
            List<object?> list => list.Select(item => Rename(item, map)).ToList(),
            _ => value,
        };
    }

    /// <summary>
    /// A blank map's placement file: the actors it keeps (see <see cref="Kept"/>), with their links to what is gone
    /// taken out, no rails, no logic groups but its exits' triggers, and the lists of placements holding only kept ones.
    /// </summary>
    internal static void Clear(Dictionary<string, object?> root)
    {
        var kept = new HashSet<ulong>();
        var exitGroups = new List<object?>();
        if (root.GetValueOrDefault("Actors") is List<object?> actors)
        {
            // Exits stay too, so there is a way out: they lead where the shell's led until the user points them on.
            // An exit fires through what it comes with, so that stays as well: its trigger (see ExitParts).
            var parts = ExitParts(root, actors, exitGroups);
            actors.RemoveAll(item => item is not Dictionary<string, object?> actor
                || actor.GetValueOrDefault("Gyaml") is not string gyaml
                || !(Keeps(gyaml) || IsExit(actor)
                    || Hash(actor.GetValueOrDefault("Hash")) is { } hash && parts.Contains(hash)));
            foreach (var actor in actors.OfType<Dictionary<string, object?>>())
                if (Hash(actor.GetValueOrDefault("Hash")) is { } hash) kept.Add(hash);
            foreach (var actor in actors.OfType<Dictionary<string, object?>>())
            {
                actor.Remove("Rails");
                if (actor.GetValueOrDefault("Links") is List<object?> links)
                {
                    links.RemoveAll(link => link is not Dictionary<string, object?> named
                        || Hash(named.GetValueOrDefault("Dst")) is not { } to || !kept.Contains(to));
                    if (links.Count == 0) actor.Remove("Links");
                }
            }
        }
        root.Remove("Rails");
        if (exitGroups.Count > 0) root["AiGroups"] = exitGroups;
        else root.Remove("AiGroups");
        foreach (string key in new[] { "SimultaneousGroups", "FarDeleteGroups" })
        {
            if (root.GetValueOrDefault(key) is not List<object?> groups) continue;
            foreach (var group in groups.OfType<List<object?>>())
                group.RemoveAll(member => Hash(member) is not { } hash || !kept.Contains(hash));
            groups.RemoveAll(group => group is not List<object?> { Count: > 0 });
            if (groups.Count == 0) root.Remove(key);
        }
    }

    internal static bool Keeps(string gyaml) => Kept.Contains(gyaml, StringComparer.Ordinal)
        || gyaml.StartsWith("BGM", StringComparison.Ordinal);

    /// <summary>Whether a placement leads to another map, as an exit does.</summary>
    static bool IsExit(Dictionary<string, object?> actor) =>
        actor.GetValueOrDefault("Dynamic") is Dictionary<string, object?> settings
        && (settings.ContainsKey("NextBancParamNameChild") || settings.ContainsKey("NextBancParamNameAdult"));

    /// <summary>
    /// What a file's exits need to work, which a blank map keeps with them: the anchors an exit links to (where the
    /// player walks on leaving, where the horse waits), the anchor linking to it that loads the next map beforehand,
    /// and the logic group that fires it (<c>Common_FieldDungeonEntranceSet</c>: an exit and its trigger, an
    /// <c>Area</c> the player walks into; without it the exit never fires, seen on 2026-12-15). A group is kept only
    /// when it holds nothing else, so nothing it names is gone; the kept groups are added to <paramref name="groups"/>.
    /// </summary>
    static HashSet<ulong> ExitParts(Dictionary<string, object?> root, List<object?> actors, List<object?> groups)
    {
        var byHash = new Dictionary<ulong, Dictionary<string, object?>>();
        foreach (var actor in actors.OfType<Dictionary<string, object?>>())
            if (Hash(actor.GetValueOrDefault("Hash")) is { } hash) byHash.TryAdd(hash, actor);
        var exits = byHash.Where(pair => IsExit(pair.Value)).Select(pair => pair.Key).ToHashSet();
        string GyamlOf(ulong hash) =>
            byHash.TryGetValue(hash, out var actor) ? actor.GetValueOrDefault("Gyaml") as string ?? "" : "";
        var parts = new HashSet<ulong>();
        foreach (var (hash, actor) in byHash)
            foreach (ulong to in LinksOf(actor))
            {
                if (exits.Contains(hash) && GyamlOf(to) == "DestinationAnchor") parts.Add(to);
                if (exits.Contains(to) && GyamlOf(hash) == "ChangeBancBeforehandAnchor") parts.Add(hash);
            }
        if (root.GetValueOrDefault("AiGroups") is List<object?> all)
            foreach (var group in all.OfType<Dictionary<string, object?>>())
            {
                var references = (group.GetValueOrDefault("References") as List<object?> ?? [])
                    .OfType<Dictionary<string, object?>>().ToList();
                var members = references.Select(reference => Hash(reference.GetValueOrDefault("Reference")))
                    .ToList();
                if (references.Count == 0 || references.Any(PlacementMap.IsModule)
                    || members.Any(member => member is null) || !members.Any(member => exits.Contains(member!.Value))
                    || !members.All(member => exits.Contains(member!.Value) || IsTrigger(GyamlOf(member.Value))))
                    continue;
                groups.Add(group);
                foreach (var member in members) parts.Add(member!.Value);
            }
        return parts;
    }

    /// <summary>Whether an actor is an area the player walks into, such as an exit's trigger.</summary>
    internal static bool IsTrigger(string gyaml) => gyaml == "Area";

    static IEnumerable<ulong> LinksOf(Dictionary<string, object?> actor)
    {
        if (actor.GetValueOrDefault("Links") is not List<object?> links) yield break;
        foreach (var link in links.OfType<Dictionary<string, object?>>())
            if (Hash(link.GetValueOrDefault("Dst")) is { } to) yield return to;
    }

    static ulong? Hash(object? value) => value switch
    {
        BymlU64 hash => hash.Value,
        ulong hash => hash,
        long hash => unchecked((ulong)hash),
        _ => null,
    };
}

/// <summary>
/// The game's dungeon table, <c>RSDB/DungeonParam</c>: one row a dungeon entry, named as its file in
/// <c>Scene/Component/DungeonParam</c>, with the same values.
/// </summary>
public static class DungeonTable
{
    /// <summary>The table's file in the dump, or null.</summary>
    public static string? Path(DumpFolder dump) => dump.Files("RSDB", "DungeonParam.Product.*.rstbl.byml*")
        .OrderBy(path => path, StringComparer.Ordinal).LastOrDefault();

    /// <summary>The entries whose keys count toward a dungeon: those with a <c>TargetGameData</c>, by name.</summary>
    public static IReadOnlyList<string> WithKeys(DumpFolder dump)
    {
        if (Path(dump) is not { } table || dump.ReadByml(table) is not List<object?> rows) return [];
        return [.. rows.OfType<Dictionary<string, object?>>().Where(row => row.ContainsKey("TargetGameData"))
            .Select(row => row.GetValueOrDefault("__RowId")).OfType<string>().Order(StringComparer.Ordinal)];
    }
}

/// <summary>The game's map table, <c>RSDB/GameBancInfo</c>: one row a map, sorted by the map's name.</summary>
public static class GameMapTable
{
    /// <summary>The table's file in the dump, or null.</summary>
    public static string? Path(DumpFolder dump) => dump.Files("RSDB", "GameBancInfo.Product.*.rstbl.byml*")
        .OrderBy(path => path, StringComparer.Ordinal).LastOrDefault();

    /// <summary>The names of the maps in the table, in its order.</summary>
    public static IReadOnlyList<string> Names(DumpFolder dump)
    {
        if (Path(dump) is not { } table || dump.ReadByml(table) is not List<object?> rows) return [];
        return [.. rows.OfType<Dictionary<string, object?>>().Select(row => row.GetValueOrDefault("__RowId"))
            .OfType<string>()];
    }
}
