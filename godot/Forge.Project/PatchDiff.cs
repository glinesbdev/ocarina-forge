using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The <c>ops</c> of a Longshot typed patch that turn one BYML document into another: what a mod ships in place of a
/// changed copy of a file it serves itself (an alias of a game file, under a name of its own). The ops apply in order,
/// each on what the ops before it left.
/// </summary>
public static class PatchDiff
{
    /// <summary>The ops that change <paramref name="before"/> into <paramref name="after"/>; none when they are the same.</summary>
    public static JsonArray Ops(object? before, object? after)
    {
        var ops = new JsonArray();
        Diff("", before, after, ops);
        return ops;
    }

    static void Diff(string path, object? before, object? after, JsonArray ops)
    {
        if (PatchValues.Same(before, after)) return;
        switch (before, after)
        {
            case (IReadOnlyDictionary<string, object?> old, IReadOnlyDictionary<string, object?> now):
                if (Unnamed(old, now))
                {
                    Replace(path, old, now, ops);
                    return;
                }
                foreach (string key in old.Keys.Where(key => !now.ContainsKey(key)).Order(StringComparer.Ordinal))
                    ops.Add(Op("remove", Join(path, key)));
                foreach (var (key, value) in now.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                {
                    if (old.TryGetValue(key, out var had)) Diff(Join(path, key), had, value, ops);
                    else Add(Join(path, key), value, ops);
                }
                return;
            case (IList<object?> old, IList<object?> now) when old.Count == now.Count:
                for (int index = 0; index < old.Count; index++) Diff($"{path}/{index}", old[index], now[index], ops);
                return;
            case (IList<object?> old, IList<object?> now) when Kept(old, now) is { } kept:
                // Placements (or anything else named by a Hash) of which some were taken out: each removed by its index,
                // the last first so that the others keep theirs, then what is left changed where it differs.
                for (int index = old.Count - 1; index >= 0; index--)
                    if (!kept.Contains(index)) ops.Add(Op("remove", $"{path}/{index}"));
                int at = 0;
                for (int index = 0; index < old.Count; index++)
                    if (kept.Contains(index)) Diff($"{path}/{at}", old[index], now[at++], ops);
                return;
            default:
                Set(path, after, ops);
                return;
        }
    }

    /// <summary>
    /// Whether the entry with no name is changed, added or taken out, as a map's default start point is one: Longshot
    /// refuses a whole patch file for one path with an empty part in it.
    /// </summary>
    static bool Unnamed(IReadOnlyDictionary<string, object?> old, IReadOnlyDictionary<string, object?> now)
    {
        bool had = old.TryGetValue("", out var before), has = now.TryGetValue("", out var after);
        return had != has || (had && !PatchValues.Same(before, after));
    }

    /// <summary>
    /// Changes a dictionary whose entry with no name changes: it is put aside, a new one takes its place with that entry
    /// and the others that change, and those that do not are copied back from the one put aside, so the patch holds none
    /// of their values. An <c>add</c> takes <c>from</c> since Longshot v4.3.0.
    /// </summary>
    static void Replace(string path, IReadOnlyDictionary<string, object?> old, IReadOnlyDictionary<string, object?> now,
        JsonArray ops)
    {
        if (path.Length == 0 || (now.TryGetValue("", out var unnamed) && !PatchValues.Inferred(unnamed)))
            throw new InvalidOperationException($"A patch cannot say the entry with no name of {(path.Length == 0 ? "a file" : path)}.");
        var same = now.Where(pair => pair.Key.Length > 0 && old.TryGetValue(pair.Key, out var had)
            && PatchValues.Same(had, pair.Value)).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();
        var changed = now.Where(pair => !same.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        // (one in a list has no name to put a second one beside it by, so it is written whole)
        bool listed = path[(path.LastIndexOf('/') + 1)..].All(char.IsAsciiDigit);
        if (listed || same.Count == 0)
        {
            Set(path, now, ops);
            return;
        }
        string aside = path + Aside;
        ops.Add(Copy(aside, path));
        Set(path, changed, ops);
        foreach (string key in same) ops.Add(Copy(Join(path, key), Join(aside, key)));
        ops.Add(Op("remove", aside));

        static JsonObject Copy(string to, string from)
        {
            var op = Op("add", to);
            op["from"] = from;
            return op;
        }
    }

    /// <summary>What a dictionary is called while it is put aside.</summary>
    const string Aside = ".forge";

    /// <summary>
    /// The indices of <paramref name="old"/> that <paramref name="now"/> keeps, in order, when every item of both is
    /// named by a <c>Hash</c> and <paramref name="now"/> only takes some out; otherwise null.
    /// </summary>
    static HashSet<int>? Kept(IList<object?> old, IList<object?> now)
    {
        if (now.Count >= old.Count) return null;
        var kept = new HashSet<int>();
        int at = 0;
        for (int index = 0; index < old.Count && at < now.Count; index++)
        {
            if (HashOf(old[index]) is not { } hash || HashOf(now[at]) is not { } next) return null;
            if (hash != next) continue;
            kept.Add(index);
            at++;
        }
        return at == now.Count && old.All(item => HashOf(item) is not null) ? kept : null;
    }

    static ulong? HashOf(object? item) => item is IReadOnlyDictionary<string, object?> map
        ? map.GetValueOrDefault("Hash") switch
        {
            BymlU64 hash => hash.Value,
            ulong hash => hash,
            long hash => unchecked((ulong)hash),
            _ => null,
        }
        : null;

    /// <summary>A new value at a new key, then each value inside it that Longshot would read as another type, set again.</summary>
    static void Add(string path, object? value, JsonArray ops)
    {
        var op = Op("add", path);
        op["value"] = PatchValues.Json(value);
        if (value is not IReadOnlyDictionary<string, object?> and not IList<object?> && PatchValues.NamedType(value) is { } type)
            op["type"] = type;
        ops.Add(op);
        if (value is IReadOnlyDictionary<string, object?> or IList<object?>) Retype(path, value, ops);
    }

    static void Set(string path, object? value, JsonArray ops)
    {
        var op = Op("set", path);
        op["value"] = PatchValues.Json(value);
        if (PatchValues.NamedType(value) is { } type) op["type"] = type;
        ops.Add(op);
        if (value is IReadOnlyDictionary<string, object?> or IList<object?>) Retype(path, value, ops);
    }

    static void Retype(string path, object? value, JsonArray ops)
    {
        foreach (var (inside, item, type) in PatchValues.Retypes(path, value))
        {
            var op = Op("set", inside);
            op["value"] = PatchValues.Json(item);
            op["type"] = type;
            ops.Add(op);
        }
    }

    static JsonObject Op(string kind, string path) => new() { ["op"] = kind, ["path"] = path };

    static string Join(string path, string key) => $"{path}/{PatchValues.Part(key)}";
}
