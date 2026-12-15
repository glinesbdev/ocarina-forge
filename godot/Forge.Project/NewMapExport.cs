using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>What an export puts in a mod for the project's new maps.</summary>
/// <param name="Files">Files of the mod, by their path in it: <c>romfs/...</c> and one patch of the map table.</param>
/// <param name="Left">Placement files of new maps that are not exported, whose changes the export leaves out.</param>
public sealed record NewMapFiles(IReadOnlyList<(string Path, byte[] Data)> Files, IReadOnlySet<string> Left);

/// <summary>
/// Exports the project's new maps. A new map is made of the game's files under its own name, so it goes in the mod
/// as copies of them in <c>romfs/</c>: such a mod works for its author and is never to be shared. The user's changes
/// to a new map are ordinary patches of its placement files, which Longshot applies to the mod's own copies.
/// </summary>
public static class NewMapExport
{
    /// <summary>The patch that adds the new maps' rows to the map table.</summary>
    public const string TablePatch = "patches/forge-new-maps.json";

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
    public static NewMapFiles Collect(DumpFolder dump, ProjectRequest request, bool allowed, IEnumerable<string> taken,
        List<string> warnings, StartTable? starts = null, IReadOnlyList<PrefabWater>? waters = null)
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
        var rows = new JsonArray();
        string? table = GameMapTable.Path(dump);
        var tableRows = table is null ? [] : (dump.ReadByml(table) as List<object?> ?? [])
            .OfType<Dictionary<string, object?>>().ToList();
        foreach (var entry in entries)
        {
            var map = entry.Source();
            int count = 0;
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
            }
            foreach (string path in dump.NewMapFiles(map))
            {
                count++;
                if (!own.Add("romfs/" + path)) continue;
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
            warnings.Add($"{Describe(entry)}: written as {count} copies of the game's files in romfs/, made from your "
                + "game files, so this mod works only on your PC: do not share it."
                + (entry.Blank ? $" Its navigation mesh is still {entry.From}'s, so enemies may not find their way." : ""));
        }
        if (table is not null && entries.Count > 0)
        {
            var patch = new JsonObject { ["target"] = table, ["rows"] = rows };
            files.Add((TablePatch, JsonSerializer.SerializeToUtf8Bytes(patch,
                new JsonSerializerOptions { WriteIndented = true })));
        }
        int before = files.Count;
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

    static object? Copy(object? value) => value switch
    {
        Dictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal),
        List<object?> list => list.Select(Copy).ToList(),
        _ => value,
    };

    static string Describe(NewMapEntry entry) =>
        $"{entry.Name} (\"{entry.Label}\", {(entry.Blank ? "a blank map" : "a copy")} of {entry.From})";
}
