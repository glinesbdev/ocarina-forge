using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The maps that sound like another one of the game's (<see cref="OwnMusic.Maps"/>). The game has the name of what is heard in
/// a map twice: in the map's row in the table of maps, and in its parameter file. With the row alone changed the map keeps its
/// own music (seen 2026-12-30), and with both it has the other's, so both take the other map's.
/// </summary>
public sealed class MapSounds : IModPart
{
    /// <summary>A mod's patches are made in the order of their names, and a new map's row has to be there first (<see cref="NewMapExport.TablePatch"/>).</summary>
    public const string Patch = "patches/forge-sounds-of-maps.json";

    /// <summary>The folder of the patches of the maps' parameter files, one a map.</summary>
    public const string Patches = "patches/forge-sounds-of-maps";

    const string Column = "SoundSceneryName";

    // (once the new maps' files are in the mod: one that is there whole is changed in place)
    public ModTurn Turn => ModTurn.AfterMaps;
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
        bool newMaps = mod.Files.Any(file => file.Path == NewMapExport.TablePatch);
        var names = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (map, like) in maps)
        {
            // (a new map's name is never given twice, so what is said of a deleted one harms nothing)
            if (map.StartsWith(NewMaps.Prefix, StringComparison.Ordinal) && !own.ContainsKey(map)) continue;
            string? why = own.ContainsKey(map) ? newMaps ? null : "it is a new map, and the mod has none of those"
                : sounds.ContainsKey(map) ? null : "there is no such map";
            if (why is null && sounds.GetValueOrDefault(like) is null) why = $"the game has no map {like}";
            if (why is not null) { mod.Warnings.Add($"{map} does not sound like {like} in your mod: {why}."); continue; }
            if (sounds[own.GetValueOrDefault(map, map)] != sounds[like]) names[map] = sounds[like]!;
        }
        if (names.Count == 0) return;
        var rows = new JsonArray([.. names.Select(pair => new JsonObject { ["op"] = "set", ["key"] = pair.Key, ["path"] = Column, ["value"] = pair.Value })]);
        mod.Files.Add((Patch, Written(new JsonObject { ["target"] = GameMapTable.Path(mod.Dump), ["rows"] = rows })));

        // The choice is for one map: those that have their name from its file, as an adult's from the child's, say their own from now on.
        foreach (string below in names.Keys.SelectMany(map => MapParams.Below(mod.Dump, map)).Distinct(StringComparer.Ordinal).ToList())
            if ((newMaps || !own.ContainsKey(below)) && MapParams.Read(mod.Dump, below)?.ContainsKey(Column) == false
                && MapParams.Value(mod.Dump, below, Column) is string had) names.TryAdd(below, had);
        foreach (var (map, name) in names) Say(mod, map, name);
    }

    /// <summary>Puts the name in a map's parameter file.</summary>
    static void Say(ModBuild mod, string map, string name)
    {
        string path = MapParams.FileOf(map);
        if (MapParams.Read(mod.Dump, map) is not { } had) return;
        // (Longshot passes over a patch of a file the mod has whole)
        if (mod.Files.FindIndex(file => file.Path == "romfs/" + path) is >= 0 and var whole)
        {
            byte[] data = mod.Files[whole].Data;
            if (Byml.Load(data) is not Dictionary<string, object?> values) return;
            values[Column] = name;
            mod.Files[whole] = ("romfs/" + path, BymlWriter.Dump(values, BymlWriter.Version(data), BymlWriter.IsBigEndian(data)));
            return;
        }
        var ops = PatchDiff.Ops(had, new Dictionary<string, object?>(had, StringComparer.Ordinal) { [Column] = name });
        if (ops.Count > 0) mod.Files.Add(($"{Patches}/{map}.json", Written(new JsonObject { ["target"] = path, ["ops"] = ops })));
    }

    static byte[] Written(JsonObject patch) => JsonSerializer.SerializeToUtf8Bytes(patch, new JsonSerializerOptions { WriteIndented = true });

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
