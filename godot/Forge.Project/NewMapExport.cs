using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>What an export puts in a mod for the project's new maps.</summary>
/// <param name="Files">Files of the mod, by their path in it: <c>romfs/...</c> and one patch of the map table.</param>
/// <param name="Left">Placement files of new maps that are not exported, whose changes the export leaves out.</param>
public sealed record NewMapFiles(IReadOnlyList<(string Path, byte[] Data)> Files, IReadOnlySet<string> Left)
{
    /// <summary>
    /// The game's files the mod serves under a new map's name, copied on the player's PC (Longshot's <c>alias</c>), when
    /// the new maps are exported to be shared.
    /// </summary>
    public IReadOnlyList<(string From, string To)> Aliases { get; init; } = [];

    /// <summary>
    /// The files among <see cref="Files"/> that are changed files of the game no typed patch can say, which
    /// <see cref="GameFileChanges"/> turns into patches of the file.
    /// </summary>
    public IReadOnlySet<string> Changed { get; init; } = new HashSet<string>();
}

/// <summary>
/// Exports the project's new maps, and the start points moved or added in any map. A new map is made of the game's files
/// under its own name. To be shared, the mod names them for Longshot to copy on the player's PC; otherwise it holds
/// copies of them in <c>romfs/</c>, works for its author and is never to be shared. The user's changes to a new map are
/// ordinary patches of its placement files, which Longshot applies to either.
/// </summary>
public static class NewMapExport
{
    /// <summary>The patch that adds the new maps' rows to the map table.</summary>
    public const string TablePatch = "patches/forge-new-maps.json";

    /// <summary>The patch that adds the dungeon entries of new maps that belong to a dungeon to the dungeon table.</summary>
    public const string DungeonTablePatch = "patches/forge-new-maps-dungeons.json";

    /// <summary>
    /// The folder of the patches that change the game's files a shared new map serves as its own. Longshot applies a
    /// mod's patch files in the order of their paths, folders first by name, and the user's edits of a new map are
    /// patches made against the file these give, so they must come first: a digit sorts before any letter.
    /// </summary>
    public const string Patches = "patches/00-new-maps";

    /// <summary>The most aliases an export writes: Longshot takes 1,024 declarations of one mod.</summary>
    public const int MostAliases = 1000;

    /// <summary>Longshot's limits on one patch file: its bytes and its ops.</summary>
    internal const int PatchBytes = 1 << 20, PatchOps = 10000;

    /// <summary>The game's tables with an entry for each map, which a new map needs too.</summary>
    const string PerMapTables = "Banc/BancBasedResource";

    /// <summary>The folder of the patches of those tables.</summary>
    internal const string TablePatches = $"{Patches}/{PerMapTables}/";

    /// <summary>
    /// The mod's files for the project's new maps. Says once for each map what it holds, never for each of its files.
    /// </summary>
    /// <param name="dump">The project's dump, serving its new maps (<see cref="NewMaps.Open"/>).</param>
    /// <param name="allowed">The mod can hold game files: a folder for a current Longshot, with game files allowed.</param>
    /// <param name="taken">The mod's other files. One already there wins, such as a collision file the export grew.</param>
    /// <param name="starts">Start points moved or added, which change the start point table: they need no game files.</param>
    /// <param name="share">
    /// Write each new map so that it can be shared: the game's files it serves unchanged as aliases, copied on the
    /// player's PC, and its changed files as aliases with patches.
    /// </param>
    /// <param name="projectDir">
    /// The project, whose Game texts page names the new maps that are places of their own; null leaves their names out.
    /// </param>
    /// <param name="patches">The mod is for a build that takes patches of the per-map tables: any that reads mod.toml.</param>
    /// <param name="made">The files among <paramref name="taken"/> that Forge made, not the user.</param>
    public static NewMapFiles Collect(DumpFolder dump, ProjectRequest request, bool allowed, IEnumerable<string> taken,
        List<string> warnings, StartTable? starts = null, bool share = false, string? projectDir = null,
        string module = ModOverlay.ContentModule, bool patches = true, IReadOnlyCollection<string>? made = null)
    {
        var entries = request.NewMaps;
        bool moved = starts?.Any == true;
        if (entries.Count == 0 && !moved) return new([], new HashSet<string>());
        var left = new HashSet<string>(StringComparer.Ordinal);
        if (!allowed)
        {
            foreach (var entry in entries) left.UnionWith(dump.NewMapBanks(entry.Source()));
            if (entries.Count > 0)
                warnings.Add($"New maps ({string.Join(", ", entries.Select(Describe))}) are not exported: a new map is "
                    + "made of copies of the game's files, so it needs \"Use game files where patches cannot\" on and a "
                    + "mod folder for a current Longshot build, not a package. The rest of the mod is exported.");
            if (moved && !patches)
                warnings.Add("Start points moved or added are exported only as placements: where the player arrives is "
                    + "in the game's start point table, and the Longshot that reads this mods folder takes no patch of "
                    + "it. They need a current Longshot build.");
            if (!moved || !patches) return new([], left);
            var alone = new List<(string Path, byte[] Data)>();
            var over = Tables(dump, [], starts, entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal), alone, warnings);
            return new(alone, left) { Changed = over };
        }

        var own = GameFileChanges.Taken(taken);
        var forges = (made ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var files = new List<(string Path, byte[] Data)>();
        var aliases = new List<(string From, string To)>();
        var rows = new JsonArray();
        string? table = GameMapTable.Path(dump);
        var tableRows = table is null ? [] : (dump.ReadByml(table) as List<object?> ?? [])
            .OfType<Dictionary<string, object?>>().ToList();
        foreach (var entry in entries)
        {
            var map = entry.Source();
            int count = 0;
            var held = new List<string>();
            int aliased = 0, patched = 0;
            foreach (string path in dump.NewMapFiles(map))
            {
                count++;
                bool mine = forges.Contains("romfs/" + path);
                if (!own.Add("romfs/" + path) && !mine)
                {
                    // One of the user's own, in mod/romfs.
                    held.Add(path);
                    continue;
                }
                if (share && dump.NewMapSourceOf(path) is { } found)
                {
                    if (!mine && !found.Changed)
                    {
                        aliases.Add((found.Source, path));
                        aliased++;
                        continue;
                    }
                    aliases.Add((found.Source, path));
                    aliased++;
                    patched++;
                    // Collision the export has grown for new pieces is among the mod's files already.
                    if (mine) continue;
                    if (Patch(dump, found.Source, path) is { } patch)
                    {
                        if (patch.Length > 0) files.Add(($"{Patches}/{path}.json", patch));
                        continue;
                    }
                    changed.Add("romfs/" + path);
                }
                else if (mine) continue;
                files.Add(("romfs/" + path, dump.Stored(path)));
            }
            var source = tableRows.FirstOrDefault(row => row.GetValueOrDefault("__RowId") as string == entry.From);
            string main = source?.GetValueOrDefault("BancMain") as string ?? "";
            string suffix = $"/{entry.From}.bcett.json";
            rows.Add(new JsonObject
            {
                ["op"] = "add",
                ["key"] = entry.Name,
                ["from"] = entry.From,
                ["set"] = new JsonObject
                {
                    ["BancMain"] = main.EndsWith(suffix, StringComparison.Ordinal)
                        ? main[..^suffix.Length] + $"/{entry.Name}.bcett.json" : main,
                },
            });
            string navigation = entry.Blank ? $" Its navigation mesh is still {entry.From}'s, so enemies may not find their way." : "";
            if (!share)
                warnings.Add($"{Describe(entry)}: written as {count} copies of the game's files in romfs/, made from your "
                    + "game files, so this mod works only on your PC: do not share it." + navigation);
            else
                warnings.Add($"{Describe(entry)}: {aliased} of its files are the game's, made on the player's PC from their "
                    + $"own game (named in {module}; {SinceBuild}){(patched > 0 ? $", {patched} of them changed by patches" : "")}. "
                    + (held.Count == 0 ? "It holds none of the game's files."
                        : $"{held.Count} {(held.Count == 1 ? "is" : "are")} your own, from {ModOverlay.Folder}/romfs: "
                            + $"{string.Join(", ", held)}.")
                    + navigation);
        }
        if (table is not null && entries.Count > 0)
        {
            var patch = new JsonObject { ["target"] = table, ["rows"] = rows };
            files.Add((TablePatch, JsonSerializer.SerializeToUtf8Bytes(patch,
                new JsonSerializerOptions { WriteIndented = true })));
        }
        if (DungeonRows(dump, entries) is { } dungeons) files.Add((DungeonTablePatch, dungeons));
        files.AddRange(Places(dump, entries, projectDir, warnings));
        int before = files.Count;
        changed.UnionWith(Tables(dump, entries, starts, null, files, warnings));
        if (share)
        {
            if (files.Count > before && entries.Count > 0)
                warnings.Add($"The new maps' entries in the game's per-map tables ({PerMapTables}) are patches in {Patches}/, "
                    + "copied from the maps they are made from: they hold those maps' settings (start points, map screen, "
                    + "areas), the only game data left in them.");
            if (aliases.Count > MostAliases)
                warnings.Add($"The new maps need {aliases.Count} game files, more than the {MostAliases} one mod can name: "
                    + "export fewer new maps in one mod.");
            if (aliases.Count > 0)
                warnings.Add(RestartNote);
        }
        return new(files, left) { Aliases = aliases, Changed = changed };
    }

    /// <summary>
    /// What the player meets the first time: a start that waits for the permission makes none of the files, so the map
    /// is missing its placements and its loading never ends (seen 2026-12-15).
    /// </summary>
    public const string RestartNote = "Shared new maps: the mod asks for the permission content.add. Longshot copies the "
        + "maps' game files only at a start where it is granted, so after allowing it, start the game again before "
        + "entering a new map, or its loading never ends.";

    /// <summary>How a shared new map's game files reach the player, for the export's notes.</summary>
    const string SinceBuild = "Longshot v4.2.0 or later";

    /// <summary>
    /// The patch that turns the game's file into the new map's, as a mod's patch file; empty when they are the same, and
    /// null when no patch can say it (not a data file, or beyond Longshot's limits on one patch).
    /// </summary>
    static byte[]? Patch(DumpFolder dump, string source, string path)
    {
        if (!path.Contains(".byml", StringComparison.Ordinal) && !path.Contains(".bgyml", StringComparison.Ordinal)) return null;
        JsonArray ops;
        try
        {
            ops = PatchDiff.Ops(Byml.Load(dump.Read(source)), Byml.Load(dump.Read(path)));
        }
        catch (Exception ex) when (ex is ImportException or InvalidOperationException)
        {
            return null;
        }
        return ops.Count == 0 ? [] : Write(path, "A new map's file, made from " + source, ops);
    }

    /// <summary>A mod's patch file, or null when Longshot takes none so large.</summary>
    static byte[]? Write(string target, string description, JsonArray ops)
    {
        if (ops.Count > PatchOps) return null;
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
        {
            ["target"] = target,
            ["description"] = description,
            ["ops"] = ops,
        }, new JsonSerializerOptions { WriteIndented = true });
        return data.Length < PatchBytes ? data : null;
    }

    /// <summary>
    /// Adds the game's per-map tables as patches: each new map's entry added as a copy of its source's, and the start
    /// points moved or added. Patches of these files add up with other mods' rather than replace them.
    /// </summary>
    /// <param name="without">Maps the mod does not have, whose start points are left out.</param>
    /// <returns>The files added whole, for changes no typed patch can say.</returns>
    static HashSet<string> Tables(DumpFolder dump, List<NewMapEntry> entries, StartTable? starts, IReadOnlySet<string>? without,
        List<(string Path, byte[] Data)> files, List<string> warnings)
    {
        var whole = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in dump.Files(PerMapTables, "*.byml*").Order(StringComparer.Ordinal))
        {
            if (dump.NewMapOf(path) is not null) continue;
            byte[] plain = dump.Read(path);
            object? original = Byml.Load(plain);
            if (Byml.Load(plain) is not Dictionary<string, object?> root) continue;
            foreach (var entry in entries)
                if (root.TryGetValue(entry.From, out var value) && !root.ContainsKey(entry.Name))
                    root[entry.Name] = OwnPlace(dump, path, entry, Copy(value));
            if (starts is not null && path == StartTable.File(dump)) starts.Apply(root, without);
            JsonArray? ops = null;
            try { ops = PatchDiff.Ops(original, root); }
            catch (InvalidOperationException) { }
            if (ops?.Count == 0) continue;
            if (ops is not null && Write(path, "The new maps' entries, and start points moved or added", ops) is { } patch)
            {
                files.Add(($"{Patches}/{path}.json", patch));
                // (a map's default start point has no name to patch it by, so the map's whole entry is set: PatchDiff)
                var anew = ops.OfType<JsonObject>().Where(op => (string?)op["op"] == "set").Select(op => ((string)op["path"]!)[1..])
                    .Where(at => !at.Contains('/')).ToList();
                if (anew.Count > 0)
                    warnings.Add($"The start point the player arrives at by default is moved in {string.Join(", ", anew)}, so the "
                        + "mod's patch writes that map's list of start points anew. One that a mod higher in Longshot's list "
                        + "adds to the same map is lost: put this mod above it."
                        + (ops.OfType<JsonObject>().Any(op => op.ContainsKey("from")) ? " The patch needs Longshot v4.3.0 or later." : ""));
                continue;
            }
            files.Add(("romfs/" + path, dump.Pack(path, BymlWriter.Dump(root.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), BymlWriter.Version(plain),
                BymlWriter.IsBigEndian(plain)))));
            whole.Add("romfs/" + path);
        }
        return whole;
    }

    /// <summary>
    /// The patch that adds to the game's dungeon table a row for each new map that belongs to a dungeon: a copy of the
    /// dungeon's row, so its <c>TargetGameData</c> keeps its type, as a field map's entry with one room (see
    /// <see cref="NewMapSource.Dungeon"/>). The same entry is in the map's own file, which its parameter file names.
    /// Null when no new map belongs to a dungeon.
    /// </summary>
    static byte[]? DungeonRows(DumpFolder dump, List<NewMapEntry> entries)
    {
        if (DungeonTable.Path(dump) is not { } table) return null;
        var rows = new JsonArray();
        foreach (var entry in entries.Where(entry => entry.Dungeon is { Length: > 0 }))
            rows.Add(new JsonObject
            {
                ["op"] = "add",
                ["key"] = entry.Name,
                ["from"] = entry.Dungeon,
                ["set"] = new JsonObject
                {
                    ["IsFieldData"] = true,
                    ["RoomParam"] = new JsonArray(PatchValues.Json(NewMapSource.FieldRoom())),
                },
            });
        if (rows.Count == 0) return null;
        return JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["target"] = table, ["rows"] = rows },
            new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Takes the dungeon room numbers out of what is added to a new map that belongs to a dungeon, such as a dungeon
    /// room's prefab: the map has no rooms, and the game would make none of them (seen 2026-12-17, the Well's chest and
    /// enemies gone from a map set to the Well). Says once for each map how many it took out.
    /// </summary>
    public static void DropRooms(DumpFolder dump, Dictionary<string, List<LongshotPackage.PlacementAddition>> additions,
        List<string> warnings)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (target, list) in additions)
        {
            if (dump.NewMapOf(target) is not { Dungeon.Length: > 0 } map) continue;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Parameters is not { } own || !own.ContainsKey(NewMapSource.RoomKey)) continue;
                list[i] = list[i] with
                {
                    Parameters = own.Where(pair => pair.Key != NewMapSource.RoomKey)
                        .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                };
                counts[map.Name] = counts.GetValueOrDefault(map.Name) + 1;
            }
        }
        foreach (var (name, count) in counts)
            warnings.Add($"{name}: {count} added pieces lose their dungeon room numbers ({NewMapSource.RoomKey}), since "
                + "the map belongs to a dungeon and has no rooms: they show wherever the player is.");
    }

    /// <summary>The patch that adds the rows of new maps' own places to the game's place table.</summary>
    public const string PlaceTablePatch = "patches/forge-new-maps-places.json";

    /// <summary>The game's place table, <c>RSDB/Location.Product.&lt;version&gt;.rstbl.byml.zs</c>, or null.</summary>
    public static string? PlaceTable(DumpFolder dump) =>
        dump.Files("RSDB", "Location.Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();

    /// <summary>
    /// A new map's entry of a per-map table as its own place has it: in the area zones' table
    /// (<c>LocationArea</c>), the zones that named its source's place name its own, as its placements do.
    /// </summary>
    static object? OwnPlace(DumpFolder dump, string path, NewMapEntry entry, object? value)
    {
        if (!entry.Place || !path.Contains("/LocationArea.", StringComparison.Ordinal)
            || NewMapSource.PlaceOf(dump, entry.From) is not { } from || value is not Dictionary<string, object?> zones)
            return value;
        string was = NewMapSource.LocationPath(from), now = NewMapSource.LocationPath(entry.PlaceName);
        foreach (var list in zones.Values.OfType<List<object?>>())
            foreach (var zone in list.OfType<Dictionary<string, object?>>())
                if (zone.GetValueOrDefault("LocationName") as string == was) zone["LocationName"] = now;
        return value;
    }

    /// <summary>
    /// What a new map that is a place of its own needs beside its files (docs/formats/new-maps.md, "A new map's place"): a row
    /// in the game's place table, with no settings, so its area zones show its name on the small card when the player
    /// walks into them (a row with <c>IsShowLocationUIFirstTimeInDemo</c>, as the Market's, waits for a first-visit
    /// cutscene a new place does not have); and its name in every language, from the Game texts page, else its source's.
    /// </summary>
    static IEnumerable<(string Path, byte[] Data)> Places(DumpFolder dump, List<NewMapEntry> entries, string? projectDir,
        List<string> warnings)
    {
        var places = entries.Where(entry => entry.Place).GroupBy(entry => entry.PlaceName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => NewMapSource.PlaceOf(dump, group.First().From),
                StringComparer.Ordinal);
        if (places.Count == 0) yield break;
        if (PlaceTable(dump) is { } table)
        {
            var rows = new JsonArray();
            foreach (string place in places.Keys.Order(StringComparer.Ordinal))
            {
                string key = NewMapSource.LocationPath(place);
                rows.Add(new JsonObject
                {
                    ["op"] = "add", ["key"] = key, ["value"] = new JsonObject { ["__RowId"] = key },
                });
            }
            yield return (PlaceTablePatch, JsonSerializer.SerializeToUtf8Bytes(
                new JsonObject { ["target"] = table, ["rows"] = rows }, new JsonSerializerOptions { WriteIndented = true }));
        }
        else warnings.Add("New maps' own places are left out: the game files have no place table (RSDB/Location).");
        foreach (var file in TextEdits.PlaceTexts(dump, projectDir, places, warnings)) yield return file;
    }

    static object? Copy(object? value) => value switch
    {
        Dictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal),
        List<object?> list => list.Select(Copy).ToList(),
        _ => value,
    };

    static string Describe(NewMapEntry entry) =>
        $"{entry.Name} (\"{entry.Label}\", {(entry.Blank ? "a blank map" : "a copy")} of {entry.From})";
}
