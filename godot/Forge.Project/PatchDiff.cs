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
