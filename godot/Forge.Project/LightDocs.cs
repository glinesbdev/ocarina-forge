using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The light files a mod changes or adds. All of Forge that changes one changes the same copy here, so each file is one patch
/// in the end, of what differs only.
/// </summary>
public sealed class LightDocs(LightFiles game)
{
    /// <summary>The folder of the patches in the mod.</summary>
    public const string Folder = "patches/light";

    readonly SortedDictionary<string, Dictionary<string, object?>> _changed = new(StringComparer.Ordinal), _new = new(StringComparer.Ordinal);

    /// <summary>The game's files, without what the project changes.</summary>
    public LightFiles Game => game;

    /// <summary>The files of the mod's own, by their paths in the game.</summary>
    public IReadOnlyDictionary<string, Dictionary<string, object?>> Own => _new;

    /// <summary>One of the game's files, to change.</summary>
    /// <exception cref="InvalidOperationException">The game has no such file.</exception>
    public Dictionary<string, object?> Change(string path)
    {
        if (_changed.TryGetValue(path, out var known)) return known;
        var had = game.Raw(path) ?? throw new InvalidOperationException($"The game has no file {path}.");
        return _changed[path] = (Dictionary<string, object?>)Copy(had)!;
    }

    /// <summary>A file of the mod's own.</summary>
    public void Add(string path, Dictionary<string, object?> values) => _new[path] = values;

    /// <summary>What the mod has in place of a file of the game's, or in addition to them, or null.</summary>
    public Dictionary<string, object?>? Over(string path) => _changed.GetValueOrDefault(path) ?? _new.GetValueOrDefault(path);

    /// <summary>The game's files with these over them, as a map has them.</summary>
    /// <param name="edited">What the author's own files say of one, by its path as an edit of a data file names it. Theirs is meant where both say something.</param>
    public LightFiles Files(Func<string, Dictionary<string, object?>?>? edited = null) => new(game.Dump, where =>
    {
        const string pack = ".pack.zs/";
        string path = where.IndexOf(pack, StringComparison.Ordinal) is >= 0 and var at ? where[(at + pack.Length)..] : where;
        var had = game.Raw(path);
        var ours = Over(path);
        if (edited?.Invoke(where) is not { } theirs) return ours ?? had;
        if (ours is null) return theirs;
        var all = new Dictionary<string, object?>(ours, StringComparer.Ordinal);
        foreach (var (key, value) in theirs)
            if (had is null || !Same(had.GetValueOrDefault(key), value)) all[key] = value;
        return all;
    });

    static bool Same(object? a, object? b) => PatchDiff.Ops(new Dictionary<string, object?> { ["it"] = a }, new Dictionary<string, object?> { ["it"] = b }).Count == 0;

    static object? Copy(object? value) => value switch
    {
        Dictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal),
        List<object?> list => list.Select(Copy).ToList(),
        _ => value,
    };

    /// <summary>A group of values in a file, made when it is not there.</summary>
    public static Dictionary<string, object?> Group(Dictionary<string, object?> values, string key)
    {
        if (values.GetValueOrDefault(key) is Dictionary<string, object?> there) return there;
        var made = new Dictionary<string, object?>(StringComparer.Ordinal);
        values[key] = made;
        return made;
    }

    /// <summary>Puts them into a mod.</summary>
    public void Into(ModBuild mod)
    {
        foreach (var (path, values) in _new)
        {
            string file = "romfs/" + (path.StartsWith("WorldMgr/", StringComparison.Ordinal) && !path.StartsWith(LightWorld.Folder + "/", StringComparison.Ordinal) ? LightFiles.PalettePack + "/" : "") + path;
            if (mod.Files.Any(had => had.Path == file)) mod.Warnings.Add($"{file}: your own file in {ModOverlay.Folder}/ is the mod's, and not what Forge made of the light you chose.");
            else mod.Files.Add((file, BymlWriter.Dump(values)));
        }
        foreach (var (path, values) in _changed)
        {
            var ops = PatchDiff.Ops(game.Raw(path), values);
            if (ops.Count == 0) continue;
            // (a new map that is not to be shared has its files whole in the mod, where the change is made at once)
            if (mod.Dump.NewMapOf(path) is not null && mod.Files.FindIndex(file => file.Path == "romfs/" + path) is >= 0 and var whole)
            {
                byte[] data = mod.Files[whole].Data;
                // (another part may have changed the file before, as the one for what is heard in the map: only the light is written into it)
                if (Byml.Load(data) is not Dictionary<string, object?> all) continue;
                var had = game.Raw(path)!;
                foreach (string key in had.Keys.Union(values.Keys).Where(key => !Same(had.GetValueOrDefault(key), values.GetValueOrDefault(key))).ToList())
                {
                    if (values.TryGetValue(key, out var value)) all[key] = value;
                    else all.Remove(key);
                }
                mod.Files[whole] = (mod.Files[whole].Path, BymlWriter.Dump(all, BymlWriter.Version(data), BymlWriter.IsBigEndian(data)));
                continue;
            }
            ops = Beside(mod, path, ops);
            if (ops.Count == 0) continue;
            mod.Files.Add(($"{Folder}/{path[(path.LastIndexOf('/') + 1)..]}.json",
                JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["target"] = path, ["ops"] = ops }, new JsonSerializerOptions { WriteIndented = true })));
        }
    }

    /// <summary>Leaves out what a patch of the author's own says of the same value: Longshot takes one of two, and theirs is meant.</summary>
    static JsonArray Beside(ModBuild mod, string target, JsonArray ops)
    {
        var said = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, data) in mod.Files.Where(file => file.Path.StartsWith("patches/", StringComparison.Ordinal) && file.Path.EndsWith(".json", StringComparison.Ordinal)))
        {
            JsonNode? root;
            try { root = JsonNode.Parse(data); }
            catch (JsonException) { continue; }
            foreach (var patch in root is JsonArray list ? list.OfType<JsonObject>() : root is JsonObject one ? [one] : Enumerable.Empty<JsonObject>())
                if (patch["target"] is JsonValue named && named.TryGetValue(out string? of) && Plain(of) == Plain(target) && patch["ops"] is JsonArray theirs)
                    foreach (var op in theirs.OfType<JsonObject>())
                        if (op["path"] is JsonValue at && at.TryGetValue(out string? path) && !Empty(op)) said.TryAdd(path.TrimStart('/'), file);
        }
        if (said.Count == 0) return ops;
        var kept = new JsonArray();
        var both = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var op in ops.OfType<JsonObject>())
        {
            string path = op["path"]!.GetValue<string>().TrimStart('/');
            string? file = said.FirstOrDefault(pair => pair.Key == path || Within(pair.Key, path) || (Within(path, pair.Key) && !Empty(op))).Value;
            if (file is null) kept.Add(op.DeepClone());
            else both.Add(file);
        }
        foreach (string file in both) mod.Warnings.Add($"{file} changes the same values of {target} as the light you chose in the editor. Your own patch is the mod's.");
        return kept;

        static string Plain(string path) => path.EndsWith(".zs", StringComparison.Ordinal) ? path[..^3] : path;
        static bool Within(string outer, string inner) => inner.StartsWith(outer + "/", StringComparison.Ordinal);
        // (an empty group that is added is only the place for what comes next)
        static bool Empty(JsonObject op) => op["value"] is JsonObject { Count: 0 };
    }
}
