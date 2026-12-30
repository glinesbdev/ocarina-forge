using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The maps that sound like another one of the game's (<see cref="OwnMusic.Maps"/>): a patch of the map's row in the game's
/// table of maps, which says by a name of its own what is heard there. The row takes the other map's.
/// </summary>
public sealed class MapSounds : IModPart
{
    /// <summary>A mod's patches are made in the order of their names, and a new map's row has to be there first (<see cref="NewMapExport.TablePatch"/>).</summary>
    public const string Patch = "patches/forge-sounds-of-maps.json";

    const string Column = "SoundSceneryName";

    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => File.Exists(OwnMusic.Path(projectDir));

    public void Add(ModBuild mod)
    {
        if (!mod.Current) return;
        SortedDictionary<string, string> maps;
        try { maps = OwnMusic.Maps(mod.ProjectDir); }
        catch (InvalidOperationException) { return; } // (the music's part says it)
        if (maps.Count == 0) return;
        var sounds = Table(mod.Dump);
        var own = ManifestStore.LoadRequest(mod.ProjectDir).NewMaps.ToDictionary(entry => entry.Name, entry => entry.From, StringComparer.Ordinal);
        var rows = new JsonArray();
        foreach (var (map, like) in maps)
        {
            // (a new map's name is never given twice, so what is said of a deleted one harms nothing)
            if (map.StartsWith(NewMaps.Prefix, StringComparison.Ordinal) && !own.ContainsKey(map)) continue;
            string? why = own.ContainsKey(map)
                // (a new map is not exported then either, which its own part says)
                ? mod.Copies is null ? "it is a new map, and Use game files where patches cannot is off" : null
                : sounds.ContainsKey(map) ? null : "there is no such map";
            if (why is null && sounds.GetValueOrDefault(like) is null) why = $"the game has no map {like}";
            if (why is not null) { mod.Warnings.Add($"{map} does not sound like {like} in your mod: {why}."); continue; }
            if (sounds[own.GetValueOrDefault(map, map)] == sounds[like]) continue;
            rows.Add(new JsonObject { ["op"] = "set", ["key"] = map, ["path"] = Column, ["value"] = sounds[like] });
        }
        if (rows.Count == 0) return;
        var patch = new JsonObject { ["target"] = GameMapTable.Path(mod.Dump), ["rows"] = rows };
        mod.Files.Add((Patch, JsonSerializer.SerializeToUtf8Bytes(patch, new JsonSerializerOptions { WriteIndented = true })));
    }

    /// <summary>What each of the game's maps sounds like, by its name for it.</summary>
    static Dictionary<string, string?> Table(DumpFolder dump)
    {
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (GameMapTable.Path(dump) is not { } table) return found;
        foreach (var row in (dump.ReadByml(table) as List<object?> ?? []).OfType<Dictionary<string, object?>>())
            if (row.GetValueOrDefault("__RowId") is string map) found[map] = row.GetValueOrDefault(Column) as string;
        return found;
    }
}
