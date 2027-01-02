using System.Globalization;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Checks a hand-written patch file against Longshot's rules and the dump, so a mistake shows at export and not only
/// in Longshot's log. Longshot reads and checks the file again.
/// </summary>
public static class PatchCheck
{
    const int FileBytes = 1 << 20, MaxOps = 10000;
    static readonly string[] Kinds = ["ops", "rows", "placements", "texts", "flags", "rails", "flow"];

    /// <summary>Longshot drops a file with a <c>Refused</c> reason whole. A <c>Warnings</c> op alone is left out.</summary>
    public sealed record Result(string? Kind, string? Target, List<string> Refused, List<string> Warnings);

    public static Result Check(DumpFolder dump, byte[] data)
    {
        var refused = new List<string>();
        var warnings = new List<string>();
        if (data.Length >= FileBytes) return Fail("the file is 1 MiB or more.");
        JsonDocument document;
        try
        {
            ReadOnlyMemory<byte> text = data;
            if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) text = text[3..];
            document = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            return Fail($"it is not valid JSON. {ex.Message}");
        }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Fail("it is not one JSON object.");
            foreach (var property in root.EnumerateObject())
                if (!property.Name.StartsWith('$') && !Kinds.Contains(property.Name)
                    && property.Name is not ("target" or "column" or "file" or "create" or "description"))
                    return Fail($"the key \"{property.Name}\" is not one a patch file has.");
            var present = Kinds.Where(kind => root.TryGetProperty(kind, out _)).ToArray();
            if (present.Length != 1) return Fail($"it needs exactly one of {string.Join(", ", Kinds)}.");
            string kind = present[0];
            string target = Text(root, "target") ?? "";
            if (target.Length == 0 || target.Split('/').Any(part => part.Length == 0 || part is "." or ".."
                    || part.Any(c => c < 0x20 || c is '\\' or ':')))
                return Fail("\"target\" is not a path inside the game's files.");
            var ops = root.GetProperty(kind);
            if (ops.ValueKind != JsonValueKind.Array || ops.GetArrayLength() is 0 or > MaxOps)
                return Fail($"\"{kind}\" is a list of 1 to {MaxOps} ops.");
            var list = ops.EnumerateArray().ToList();
            for (int i = 0; i < list.Count; i++)
                if (Shape(kind, list[i]) is { } why) refused.Add($"op {i + 1}: {why}");
            if (kind == "texts" && Text(root, "file") is null) refused.Add("a texts patch names its \"file\".");
            if (refused.Count == 0)
            {
                try
                {
                    Against(dump, kind, target, root, list, warnings);
                }
                catch (ImportException ex)
                {
                    warnings.Add($"{target} could not be read, so the patch is not checked against it. {ex.Message}");
                }
            }
            return new Result(kind, target, refused, warnings);
        }

        Result Fail(string why)
        {
            refused.Add(why);
            return new Result(null, null, refused, warnings);
        }
    }

    /// <summary>
    /// The flags a patch file adds, by the hash of their names, with their kind. None when it is not a flags patch
    /// <see cref="Check"/> accepts.
    /// </summary>
    public static IEnumerable<(uint Hash, string Kind)> AddedFlags(byte[] data)
    {
        ReadOnlyMemory<byte> text = data;
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) text = text[3..];
        var added = new List<(uint, string)>();
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("flags", out var ops)
                || ops.ValueKind != JsonValueKind.Array) return added;
            foreach (var op in ops.EnumerateArray())
                // A bool64 flag is named by a placement's key, not by a name.
                if (Text(op, "name") is { } name && Text(op, "kind") is { } kind && kind != "bool64")
                    added.Add((Murmur3.Hash32(name), kind));
        }
        catch (JsonException)
        {
        }
        return added;
    }

    static string? Text(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static bool Has(JsonElement item, string key) => item.TryGetProperty(key, out _);

    static ulong? Hash(string? text) => text is { Length: > 2 and <= 18 }
        && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        && ulong.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash)
            ? hash : null;

    /// <summary>The ops of a flow patch, with the keys each takes and those it needs.</summary>
    static readonly Dictionary<string, (string[] Keys, string[] Needs)> s_steps = new(StringComparer.Ordinal)
    {
        ["action"] = (["op", "id", "actor", "action", "params", "next", "create", "instance"], ["actor", "action"]),
        ["branch"] = (["op", "id", "before", "flag", "then"], ["before", "flag", "then"]),
        ["params"] = (["op", "event", "set"], ["event", "set"]),
        ["switch"] = (["op", "id", "actor", "query", "params", "cases", "create", "instance"], ["actor", "query", "cases"]),
        ["subflow"] = (["op", "id", "flowchart", "entry", "params", "next"], ["flowchart", "entry"]),
        ["entry"] = (["op", "id", "entry", "to"], ["entry", "to"]),
        ["case"] = (["op", "id", "switch", "answer", "like", "to"], ["switch", "answer"]),
        ["actor"] = (["op", "id", "actor", "actions", "queries", "create", "instance"], ["actor"]),
    };

    /// <summary>Why Longshot would refuse the file for this op, or null.</summary>
    static string? Shape(string kind, JsonElement op)
    {
        if (op.ValueKind != JsonValueKind.Object) return "it is not an object.";
        string[] keys = kind switch
        {
            "ops" => ["op", "path", "value", "from", "set", "type"],
            "rows" => ["op", "key", "path", "value", "from", "set", "type"],
            "placements" => ["op", "hash", "path", "value", "type", "rail", "link"],
            "rails" => ["op", "hash", "path", "value", "type"],
            "texts" => ["op", "label", "text"],
            "flags" => ["op", "name", "kind", "default", "values", "reset", "saved"],
            _ => s_steps.TryGetValue(Text(op, "op") ?? "", out var known) ? known.Keys : [.. s_steps.Values.SelectMany(step => step.Keys).Distinct()],
        };
        foreach (var property in op.EnumerateObject())
            if (!keys.Contains(property.Name) && !(kind == "ops" && (property.Name.StartsWith('$')
                    || property.Name == "description")))
                return $"the key \"{property.Name}\" is not one of {string.Join(", ", keys)}.";
        string name = Text(op, "op") ?? "";
        if (kind == "flow")
        {
            if (!s_steps.TryGetValue(name, out var step)) return $"\"op\" is {string.Join(", ", s_steps.Keys)}.";
            string id = Text(op, "id") ?? "";
            if (step.Keys.Contains("id") && !(name == "actor" && id.Length == 0) && (id.Length is 0 or > 24 || !char.IsAsciiLetter(id[0]) || !id.All(char.IsAsciiLetterOrDigit)))
                return "\"id\" is a letter, then letters and digits, at most 24.";
            if (step.Needs.FirstOrDefault(key => key is "set" or "cases" or "answer" ? !Has(op, key) : Text(op, key) is null) is { } missing) return $"it needs \"{missing}\".";
            return name == "case" && Has(op, "like") == Has(op, "to") ? "a case op has \"to\" or \"like\", one of them." : null;
        }
        if (kind == "flags")
        {
            if (name != "add") return "a flag is only added.";
            if (Text(op, "name") is null) return "it needs a \"name\".";
            string flag = Text(op, "kind") ?? "";
            if (flag is not ("bool" or "int" or "float" or "uint" or "enum" or "string" or "bool64"))
                return "\"kind\" is bool, int, float, uint, enum, string, or bool64.";
            if (Has(op, "saved") != (flag == "bool64")) return "\"saved\" goes with bool64 flags, and only them.";
            return Has(op, "values") != (flag == "enum") ? "\"values\" goes with enum flags, and only them." : null;
        }
        if (name is not ("add" or "set" or "remove") || (kind == "texts" && name == "add"))
            return kind == "texts" ? "\"op\" is set or remove." : "\"op\" is add, set, or remove.";
        if (name == "remove" && (Has(op, "value") || Has(op, "type") || Has(op, "text")))
            return "a remove op has no value.";
        switch (kind)
        {
            case "ops":
                if (Text(op, "path") is null) return "it needs a \"path\".";
                return name == "add" && Has(op, "from") ? Has(op, "value") ? "an add op has \"value\" or \"from\", one of them." : null
                    : name != "remove" && !Has(op, "value") ? "it needs a \"value\"." : null;
            case "rows":
                if (Text(op, "key") is null) return "it needs the row's \"key\".";
                if (name == "set") return Text(op, "path") is null || !Has(op, "value")
                    ? "a set op has \"path\" and \"value\"." : null;
                return name == "add" && Has(op, "value") == Has(op, "from")
                    ? "an add op has \"value\" or \"from\", one of them." : null;
            case "texts":
                if (Text(op, "label") is null) return "it needs a \"label\".";
                return name == "set" && Text(op, "text") is null ? "a set op has \"text\"." : null;
            default:
                if (Hash(Text(op, "hash")) is null) return "\"hash\" is \"0x\" and up to 16 hex digits.";
                if (Has(op, "rail") || Has(op, "link"))
                    return name != "set" || Has(op, "path") || Has(op, "value") || (Has(op, "rail") && Has(op, "link"))
                        ? "\"rail\" or \"link\" goes alone with a set op." : null;
                if (name == "set") return Text(op, "path") is null || !Has(op, "value")
                    ? "a set op has \"path\" and \"value\"." : null;
                return name == "add" && !Has(op, "value") ? "an add op has a \"value\"." : null;
        }
    }

    static void Against(DumpFolder dump, string kind, string target, JsonElement root, List<JsonElement> ops,
        List<string> warnings)
    {
        if (!dump.Exists(target))
        {
            warnings.Add($"{target} is not a file of the game, so Forge did not check the ops. Longshot looks for it "
                + "inside the game's packs.");
            return;
        }
        if (kind == "texts") return;
        if (kind == "flow")
        {
            Flow(EventFlowReader.Read(dump.Read(target)), ops, warnings);
            return;
        }
        var document = dump.ReadByml(target);
        switch (kind)
        {
            case "ops":
                for (int i = 0; i < ops.Count; i++)
                {
                    string op = Text(ops[i], "op")!, path = Text(ops[i], "path")!;
                    // A later op can go into what this one puts in.
                    object? value = ops[i].TryGetProperty("value", out var given) ? Plain(given) : null;
                    if (Text(ops[i], "from") is { } copied && !At(document, copied, out value))
                    {
                        warnings.Add($"op {i + 1}: the file has nothing at {copied} to copy.");
                        continue;
                    }
                    if (Apply(document, op, path, value) is { } why) warnings.Add($"op {i + 1} ({path}): {why}");
                }
                break;
            case "rows":
                string column = Text(root, "column") ?? "__RowId";
                if (document is not List<object?> table)
                {
                    warnings.Add($"{target} is not a table.");
                    return;
                }
                var keys = table.OfType<Dictionary<string, object?>>()
                    .Select(row => row.GetValueOrDefault(column) as string).OfType<string>().ToHashSet();
                Entries(ops, keys, op => Text(op, "key")!, "row", warnings);
                for (int i = 0; i < ops.Count; i++)
                    if (Text(ops[i], "from") is { } from && !keys.Contains(from))
                        warnings.Add($"op {i + 1}: the table has no row {from} to copy.");
                break;
            case "placements":
            case "rails":
                string listed = kind == "placements" ? "Actors" : "Rails";
                var hashes = ((document as Dictionary<string, object?>)?.GetValueOrDefault(listed) as List<object?>
                        ?? [])
                    .OfType<Dictionary<string, object?>>().Select(item => item.GetValueOrDefault("Hash"))
                    .OfType<BymlU64>().Select(hash => $"0x{hash.Value:x16}").ToHashSet();
                Entries(ops, hashes, op => $"0x{Hash(Text(op, "hash"))!.Value:x16}",
                    kind == "placements" ? "placement" : "rail", warnings);
                break;
            case "flags":
                var taken = new HashSet<uint>();
                Collect(document, taken);
                for (int i = 0; i < ops.Count; i++)
                {
                    string name = Text(ops[i], "name")!;
                    if (Text(ops[i], "kind") != "bool64" && taken.Contains(Murmur3.Hash32(name)))
                        warnings.Add($"op {i + 1}: the game has a flag named {name} already, so it is not added.");
                }
                break;
        }
    }

    static void Collect(object? value, HashSet<uint> hashes)
    {
        if (value is Dictionary<string, object?> map)
        {
            if (map.GetValueOrDefault("Hash") is BymlU32 hash) hashes.Add(hash.Value);
            foreach (var item in map.Values) Collect(item, hashes);
        }
        else if (value is List<object?> list)
            foreach (var item in list) Collect(item, hashes);
    }

    /// <summary>Checks ops on named entries, following the entries the ops before them add and remove.</summary>
    static void Entries(List<JsonElement> ops, HashSet<string> present, Func<JsonElement, string> key, string noun,
        List<string> warnings)
    {
        var now = present.ToHashSet();
        for (int i = 0; i < ops.Count; i++)
        {
            string op = Text(ops[i], "op")!, name = key(ops[i]);
            // (with a path, it adds something within the entry)
            if (op == "add" && Text(ops[i], "path") is null)
            {
                if (!now.Add(name)) warnings.Add($"op {i + 1}: the file has the {noun} {name} already.");
            }
            else if (!now.Contains(name)) warnings.Add($"op {i + 1}: the file has no {noun} {name}.");
            else if (op == "remove") now.Remove(name);
        }
    }

    /// <summary>Applies a keys op's shape to the document, or says why Longshot would leave it out.</summary>
    static string? Apply(object? root, string op, string path, object? value)
    {
        var parts = path.Split('/').Select(part => part.Replace("~1", "/").Replace("~0", "~")).ToArray();
        object? parent = root;
        foreach (string part in parts[..^1])
        {
            if (!Child(parent, part, out parent)) return "its path is not in the file.";
        }
        string last = parts[^1];
        bool there = Child(parent, last, out _);
        if (op != "add")
        {
            if (!there) return "its path is not in the file.";
            if (op == "remove") Remove(parent, last);
            else Put(parent, last, value);
            return null;
        }
        switch (parent)
        {
            case List<object?> list:
                if (last == "-") list.Add(value);
                else if (int.TryParse(last, out int at) && at >= 0 && at <= list.Count) list.Insert(at, value);
                else return "its index is not one of the list's, nor \"-\".";
                return null;
            case Dictionary<string, object?> map:
                return map.TryAdd(last, value) ? null : "its key is in the file already.";
            case BymlHash32 or BymlHash64:
                return there ? "its key is in the file already." : null;
            default: return "its parent is not a list or a dictionary.";
        }
    }

    static bool Child(object? parent, string part, out object? child)
    {
        child = null;
        switch (parent)
        {
            case Dictionary<string, object?> map: return map.TryGetValue(part, out child);
            case List<object?> list:
                if (!int.TryParse(part, out int at) || at < 0 || at >= list.Count) return false;
                child = list[at];
                return true;
            case BymlHash32 narrow:
                return Number(part) is { } small && small <= uint.MaxValue && narrow.TryGetValue((uint)small, out child);
            case BymlHash64 wide: return Number(part) is { } large && wide.TryGetValue(large, out child);
            default: return false;
        }

        static ulong? Number(string text) => Hash(text)
            ?? (ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null);
    }

    static void Put(object? parent, string part, object? value)
    {
        if (parent is Dictionary<string, object?> map) map[part] = value;
        else if (parent is List<object?> list) list[int.Parse(part, CultureInfo.InvariantCulture)] = value;
    }

    /// <summary>An op's value as the containers the paths go through.</summary>
    static object? Plain(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject()
            .ToDictionary(item => item.Name, item => Plain(item.Value), StringComparer.Ordinal),
        JsonValueKind.Array => value.EnumerateArray().Select(Plain).ToList(),
        JsonValueKind.Null => null,
        _ => value.ToString(),
    };

    static bool At(object? root, string path, out object? value)
    {
        value = root;
        foreach (string part in path.Split('/').Select(part => part.Replace("~1", "/").Replace("~0", "~")))
            if (!Child(value, part, out value)) return false;
        return true;
    }

    static void Remove(object? parent, string part)
    {
        if (parent is Dictionary<string, object?> map) map.Remove(part);
        else if (parent is List<object?> list) list.RemoveAt(int.Parse(part, CultureInfo.InvariantCulture));
    }

    static void Flow(EventFile file, List<JsonElement> ops, List<string> warnings)
    {
        if (file.Flowcharts.Count == 0)
        {
            warnings.Add("the file has no flowchart.");
            return;
        }
        var chart = file.Flowcharts[0];
        var events = chart.Events.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        var added = new HashSet<string>(StringComparer.Ordinal);
        var applied = new List<FlowOp>();
        bool whole = true;
        for (int i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            string id = Text(op, "id") ?? "";
            var problems = new List<string>();
            if (id.Length > 0 && added.Contains(id)) problems.Add($"the id {id} is used already");
            if (Text(op, "op") == "action")
            {
                if (Text(op, "next") is { } next) Event(next, "next");
                // Longshot adds an actor or action the flow lacks. Whether the game has one of that name is not known here.
                string who = Text(op, "actor")!, what = Text(op, "action")!;
                int at = FlowPatching.Actor(chart, who);
                if (problems.Count == 0 && at < 0)
                {
                    if (who is not (FlowPatching.FlagActor or "GameSystemActor" or "EventSystemActor"))
                        warnings.Add($"op {i + 1}: the flow has no actor {who}, so Longshot adds it. It has "
                            + string.Join(", ", chart.Actors.Select(found => found.Name).Distinct()) + ".");
                    chart = chart with { Actors = [.. chart.Actors, new FlowActor(who, "", "", [what], [], [])] };
                }
                else if (problems.Count == 0 && !chart.Actors[at].Actions.Contains(what))
                    chart = chart with { Actors = [.. chart.Actors.Select((actor, k) => k == at ? actor with { Actions = [.. actor.Actions, what] } : actor)] };
            }
            else if (Text(op, "op") != "branch")
            {
                // Of the other ops only what they name is looked at, and then nothing is said of loops.
                whole = false;
                foreach (string key in new[] { "event", "switch", "next", "to" })
                    if (Text(op, key) is { } named) Event(named, key);
            }
            else
            {
                Event(Text(op, "before")!, "before");
                Event(Text(op, "then")!, "then");
                // Longshot adds the game's flag check to a flow without one.
                int at = FlowPatching.Actor(chart, FlowPatching.FlagActor);
                if (at < 0) chart = chart with { Actors = [.. chart.Actors, new FlowActor(FlowPatching.FlagActor, "", "", [], [FlowPatching.FlagQuery], [])] };
                else if (!chart.Actors[at].Queries.Contains(FlowPatching.FlagQuery))
                    chart = chart with { Actors = [.. chart.Actors.Select((actor, k) => k == at ? actor with { Queries = [.. actor.Queries, FlowPatching.FlagQuery] } : actor)] };
            }
            if (problems.Count == 0)
            {
                if (id.Length > 0) added.Add(id);
                if (Text(op, "op") is "action" or "branch") applied.Add(Text(op, "op") == "action"
                    ? new AddAction(id, Text(op, "actor")!, Text(op, "action")!, [], Text(op, "next"))
                    : new AddCheck(id, Text(op, "before")!, Text(op, "flag")!, Text(op, "then")!));
            }
            else warnings.Add($"op {i + 1}: {string.Join("; ", problems)}.");

            void Event(string name, string key)
            {
                // (an at sign names where an entry point starts)
                if (name.StartsWith('@') ? chart.EntryPoints.All(entry => entry.Name != name[1..]) : !added.Contains(name) && !events.Contains(name))
                    problems.Add($"the flow has no event {name} ({key})");
            }
        }
        if (!whole) return;
        const string mod = "patch";
        var looping = FlowPatching.Loops(FlowPatching.Apply(chart, applied, mod, rounds: true), chart.Events.Count)
            .Select(name => name[(mod.Length + 1)..]).ToList();
        if (looping.Count > 0)
            warnings.Add($"the added steps {string.Join(", ", looping)} lead round to themselves, so the conversation "
                + "repeats while the flags stay as they are. A branch also moves the actions added before it that lead "
                + "to its \"before\" step.");
    }
}
