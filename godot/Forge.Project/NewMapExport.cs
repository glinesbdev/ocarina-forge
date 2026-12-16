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
}

/// <summary>
/// Exports the project's new maps. A new map is made of the game's files under its own name, so it goes in the mod
/// as copies of them in <c>romfs/</c>: such a mod works for its author and is never to be shared. The user's changes
/// to a new map are ordinary patches of its placement files, which Longshot applies to the mod's own copies.
/// </summary>
public static class NewMapExport
{
    /// <summary>The patch that adds the new maps' rows to the map table.</summary>
    public const string TablePatch = "patches/forge-new-maps.json";

    /// <summary>
    /// The folder of the patches that change the game's files a shared new map serves as its own. Longshot applies a
    /// mod's patch files in the order of their paths, folders first by name, and the user's edits of a new map are
    /// patches made against the file these give, so they must come first: a digit sorts before any letter.
    /// </summary>
    public const string Patches = "patches/00-new-maps";

    /// <summary>The most aliases an export writes: Longshot takes 1,024 declarations of one mod.</summary>
    public const int MostAliases = 1000;

    /// <summary>Longshot's limits on one patch file: its bytes and its ops.</summary>
    const int PatchBytes = 1 << 20, PatchOps = 10000;

    /// <summary>The game's tables with an entry for each map, which a new map needs too.</summary>
    const string PerMapTables = "Banc/BancBasedResource";

    /// <summary>
    /// The mod's files for the project's new maps. Says once for each map what it holds, never for each of its files.
    /// </summary>
    /// <param name="dump">The project's dump, serving its new maps (<see cref="NewMaps.Open"/>).</param>
    /// <param name="allowed">The mod can hold game files: a folder for a current Longshot, with game files allowed.</param>
    /// <param name="taken">The mod's other files. One already there wins, such as a collision file the export grew.</param>
    /// <param name="starts">Start points moved or added, which change the start point table.</param>
    /// <param name="waters">The prefabs placed in new maps, whose water a blank map takes (<see cref="PrefabWaters"/>).</param>
    /// <param name="share">
    /// Write each new map so that it can be shared: the game's files it serves unchanged as aliases, copied on the
    /// player's PC, and its changed data files as aliases with patches. Only what neither can say stays a copy.
    /// </param>
    public static NewMapFiles Collect(DumpFolder dump, ProjectRequest request, bool allowed, IEnumerable<string> taken,
        List<string> warnings, StartTable? starts = null, IReadOnlyList<PrefabWater>? waters = null, bool share = false)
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
            if (moved)
                warnings.Add("Start points moved or added are exported only as placements: where the player arrives is "
                    + "in the game's start point table, a whole file, which needs \"Use game files where patches "
                    + "cannot\" on and a mod folder for a current Longshot build.");
            return new([], left);
        }

        var own = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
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
            // First, so that they replace the plain copies of the box and the parameters they change.
            foreach (var (path, data) in PrefabWaters.Files(dump, map, waters ?? [], warnings))
            {
                if (!own.Add("romfs/" + path))
                {
                    warnings.Add($"romfs/{path}: your mod folder has this file, so the water of {entry.Name}'s "
                        + "prefabs is not exported.");
                    continue;
                }
                files.Add(("romfs/" + path, data));
                held.Add(path);
            }
            int aliased = 0, patched = 0;
            foreach (string path in dump.NewMapFiles(map))
            {
                count++;
                if (!own.Add("romfs/" + path))
                {
                    // A file the export has already written, such as collision grown for new pieces, or the water's.
                    if (!held.Contains(path)) held.Add(path);
                    continue;
                }
                if (share && dump.NewMapSourceOf(path) is { } found)
                {
                    if (!found.Changed)
                    {
                        aliases.Add((found.Source, path));
                        aliased++;
                        continue;
                    }
                    if (Patch(dump, found.Source, path) is { } patch)
                    {
                        aliases.Add((found.Source, path));
                        if (patch.Length > 0) files.Add(($"{Patches}/{path}.json", patch));
                        aliased++;
                        patched++;
                        continue;
                    }
                }
                files.Add(("romfs/" + path, dump.Stored(path)));
                held.Add(path);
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
                    + $"own game ({ContentNote}){(patched > 0 ? $", {patched} of them changed by patches in {Patches}/" : "")}. "
                    + (held.Count == 0 ? "It holds none of the game's files."
                        : $"{held.Count} {(held.Count == 1 ? "is" : "are")} still a changed copy of a game file in romfs/, "
                            + $"which Longshot cannot patch yet, so do not share it: {string.Join(", ", held)}.")
                    + navigation);
        }
        if (table is not null && entries.Count > 0)
        {
            var patch = new JsonObject { ["target"] = table, ["rows"] = rows };
            files.Add((TablePatch, JsonSerializer.SerializeToUtf8Bytes(patch,
                new JsonSerializerOptions { WriteIndented = true })));
        }
        int before = files.Count;
        if (share)
        {
            var tables = TablePatches(dump, entries, starts).ToList();
            files.AddRange(tables);
            if (tables.Count > 0 && entries.Count > 0)
                warnings.Add($"The new maps' entries in the game's per-map tables ({PerMapTables}) are patches in {Patches}/, "
                    + "copied from the maps they are made from: they hold those maps' settings (start points, map screen, "
                    + "areas), the only game data left in them.");
            if (aliases.Count > MostAliases)
                warnings.Add($"The new maps need {aliases.Count} game files, more than the {MostAliases} one mod can name: "
                    + "export fewer new maps in one mod.");
            if (aliases.Count > 0)
                warnings.Add(RestartNote);
            return new(files, left) { Aliases = aliases };
        }
        files.AddRange(Tables(dump, entries, own, starts));
        if (moved && files.Count > before)
            warnings.Add($"Start points moved or added: where the player arrives is in romfs/{StartTable.File(dump)}, a copy of "
                + "the game's file in romfs/, so do not share this mod. Another mod with the same file replaces it or is "
                + "replaced.");
        return new(files, left);
    }

    /// <summary>
    /// The game's per-map tables, each with the source's entry under every new map's name. They are whole files, as
    /// Longshot has no patch for them, so another mod with one of them replaces this one's or is replaced.
    /// </summary>
    static IEnumerable<(string Path, byte[] Data)> Tables(DumpFolder dump, List<NewMapEntry> entries, HashSet<string> own,
        StartTable? starts)
    {
        foreach (string path in dump.Files(PerMapTables, "*.byml*").Order(StringComparer.Ordinal))
        {
            if (dump.NewMapOf(path) is not null) continue;
            byte[] plain = dump.Read(path);
            if (Byml.Load(plain) is not Dictionary<string, object?> root) continue;
            bool changed = false;
            foreach (var entry in entries)
            {
                if (!root.TryGetValue(entry.From, out var value) || root.ContainsKey(entry.Name)) continue;
                // A copy of its own: a start point moved in the new map stays where it was in the source.
                root[entry.Name] = Copy(value);
                changed = true;
            }
            if (starts is not null && path == StartTable.File(dump) && starts.Apply(root)) changed = true;
            if (!changed || !own.Add("romfs/" + path)) continue;
            var sorted = root.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            yield return ("romfs/" + path, dump.Pack(path, BymlWriter.Dump(sorted, BymlWriter.Version(plain),
                BymlWriter.IsBigEndian(plain))));
        }
    }

    /// <summary>
    /// What the player meets the first time: a start that waits for the permission makes none of the files, so the map
    /// is missing its placements and its loading never ends (seen 2026-12-15).
    /// </summary>
    public const string RestartNote = "Shared new maps: the mod asks for the permission content.add. Longshot copies the "
        + "maps' game files only at a start where it is granted, so after allowing it, start the game again before "
        + "entering a new map, or its loading never ends.";

    /// <summary>How a shared new map's game files reach the player, for the export's notes.</summary>
    const string ContentNote = "named in " + ModOverlay.ContentModule + "; Longshot nightly-1427 (2026-12-10) or later";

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
        if (ops.Count == 0) return [];
        if (ops.Count > PatchOps) return null;
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
        {
            ["target"] = path,
            ["description"] = "A new map's file, made from " + source,
            ["ops"] = ops,
        }, new JsonSerializerOptions { WriteIndented = true });
        return data.Length < PatchBytes ? data : null;
    }

    /// <summary>
    /// The game's per-map tables as patches: each new map's entry added as a copy of its source's, and the start points
    /// moved or added. Patches of these files merge with other mods' rather than replace them.
    /// </summary>
    static IEnumerable<(string Path, byte[] Data)> TablePatches(DumpFolder dump, List<NewMapEntry> entries, StartTable? starts)
    {
        foreach (string path in dump.Files(PerMapTables, "*.byml*").Order(StringComparer.Ordinal))
        {
            if (dump.NewMapOf(path) is not null) continue;
            object? original = dump.ReadByml(path);
            if (Byml.Load(dump.Read(path)) is not Dictionary<string, object?> root) continue;
            foreach (var entry in entries)
                if (root.TryGetValue(entry.From, out var value) && !root.ContainsKey(entry.Name))
                    root[entry.Name] = Copy(value);
            if (starts is not null && path == StartTable.File(dump)) starts.Apply(root);
            var ops = PatchDiff.Ops(original, root);
            if (ops.Count == 0) continue;
            string name = path[(path.LastIndexOf('/') + 1)..];
            yield return ($"{Patches}/{PerMapTables}/{name}.json", JsonSerializer.SerializeToUtf8Bytes(new JsonObject
            {
                ["target"] = path,
                ["description"] = "The new maps' entries, and start points moved or added",
                ["ops"] = ops,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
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
