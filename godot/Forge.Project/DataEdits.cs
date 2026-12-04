using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's data files (parameter files and tables) edited as JSON in a project, and exported as Longshot typed
/// patches that hold only what changed.
/// </summary>
public static class DataEdits
{
    /// <summary>The folder of the project's mod folder that holds the copies to edit.</summary>
    public const string Folder = "data";

    const string RowKey = "__RowId";
    const int OpsPerFile = 5000, FileBytes = 900_000;

    /// <summary>A changed value no patch can hold, by its row in a table and its path.</summary>
    public sealed record FileValue(string? Row, string Path, object Value);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// A file of the game by its path in the RomFS, or a file inside a pack by the pack's path and then its path there.
    /// <c>Target</c> is what a patch of it names. Null when the game has no such file.
    /// </summary>
    public static (byte[] Data, string Target)? Find(DumpFolder dump, string path)
    {
        path = path.Trim().Replace('\\', '/').Trim('/');
        if (path.Length == 0 || path.Split('/').Any(part => part is "." or ".." || part.Contains(':'))) return null;
        if (dump.Exists(path)) return (dump.Read(path), path);
        int inside = path.IndexOf(".zs/", StringComparison.Ordinal);
        if (inside < 0) return null;
        string pack = path[..(inside + 3)], member = path[(inside + 4)..];
        if (!dump.Exists(pack)) return null;
        return new SarcArchive(dump.Read(pack)).TryRead(member, out var data) ? (data, member) : null;
    }

    /// <summary>The data files inside an actor's pack, by the path to give <see cref="Create"/>.</summary>
    public static List<string> ActorFiles(DumpFolder dump, string actor)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (actor.Contains('/') || actor.Contains('\\') || !dump.Exists(pack)) return [];
        return new SarcArchive(dump.Read(pack)).Names
            .Where(name => name.EndsWith(".bgyml", StringComparison.Ordinal)
                || name.EndsWith(".byml", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(name => $"{pack}/{name}").ToList();
    }

    /// <summary>
    /// Writes a file of the game as JSON into the project, to edit. Returns the JSON file's path. One that is there
    /// already is left as it is.
    /// </summary>
    public static string Create(DumpFolder dump, string modFolder, string path)
    {
        path = path.Trim().Replace('\\', '/').Trim('/');
        var found = Find(dump, path) ?? throw new InvalidOperationException($"The game has no file {path}.");
        object? root;
        try
        {
            root = Byml.Load(found.Data);
        }
        catch (ImportException ex)
        {
            throw new InvalidOperationException($"{path} is not a data file Forge can edit: {ex.Message}");
        }
        string file = Path.Combine([modFolder, Folder, .. (path + ".json").Split('/')]);
        if (File.Exists(file)) return file;
        var document = new JsonObject { ["source"] = Hash(found.Data), ["data"] = Write(root) };
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, document.ToJsonString(Json) + "\n");
        return file;
    }

    /// <summary>
    /// A file as the project's copy of it under <paramref name="modFolder"/> has it, with whole numbers as
    /// <see cref="long"/>. Null when there is no copy, or an export would not take it.
    /// </summary>
    public static object? Edited(DumpFolder dump, string modFolder, string path)
    {
        string file = Path.Combine([modFolder, Folder, .. (path + ".json").Split('/')]);
        if (!File.Exists(file) || Find(dump, path) is not { } found) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var top = document.RootElement;
            return top.ValueKind == JsonValueKind.Object && top.TryGetProperty("data", out var data)
                && top.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String
                && source.GetString() == Hash(found.Data) ? Read(data) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The patches for the edited files under <paramref name="modFolder"/>, by their path in the mod.</summary>
    /// <param name="copies">
    /// Gets a copy of each file with a change no patch can say. Null: those changes are named in the warnings instead.
    /// </param>
    public static List<(string Path, byte[] Data)> Collect(DumpFolder dump, string modFolder,
        ICollection<string> warnings, ICollection<GameCopy>? copies = null)
    {
        var files = new List<(string Path, byte[] Data)>();
        string folder = Path.Combine(modFolder, Folder);
        if (!Directory.Exists(folder)) return files;
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            string path = Path.GetRelativePath(folder, file).Replace('\\', '/')[..^".json".Length];
            string shown = $"{Folder}/{path}.json";
            if (Find(dump, path) is not { } found)
            {
                warnings.Add($"{shown}: the game has no file {path}, so it is not exported.");
                continue;
            }
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(File.ReadAllText(file));
            }
            catch (JsonException ex)
            {
                warnings.Add($"{shown}: not exported, because it is not valid JSON. {ex.Message}");
                continue;
            }
            using (document)
            {
                var top = document.RootElement;
                if (top.ValueKind != JsonValueKind.Object || !top.TryGetProperty("data", out var data)
                    || !top.TryGetProperty("source", out var source))
                {
                    warnings.Add($"{shown}: not exported, because it lacks the \"source\" or \"data\" Forge wrote.");
                    continue;
                }
                // Against another version of the file, everything the game changed would look like an edit.
                if (source.GetString() != Hash(found.Data))
                {
                    warnings.Add($"{shown}: not exported. It was copied from another version of {path}. Move it away, "
                        + "copy the file again, and redo your changes.");
                    continue;
                }
                if (!targets.Add(found.Target))
                {
                    warnings.Add($"{shown}: not exported, because another file here edits {found.Target} too.");
                    continue;
                }
                var found2 = new List<string>();
                var inFile = copies is null ? null : new List<FileValue>();
                var patches = Patches(found.Target, Byml.Load(found.Data), Read(data), found2, inFile);
                warnings.AddRangeTo(found2.Select(warning => $"{shown}: {warning}"));
                if (inFile is { Count: > 0 })
                    copies!.Add(Copy(dump, path, found.Data, inFile));
                for (int part = 0; part < patches.Count; part++)
                    files.Add(($"patches/data/{found.Target}{(part == 0 ? "" : $".{part:D3}")}.json", patches[part]));
            }
        }
        return files;
    }

    static void AddRangeTo(this ICollection<string> list, IEnumerable<string> items)
    {
        foreach (string item in items) list.Add(item);
    }

    /// <summary>
    /// The patch files that turn <paramref name="original"/> into <paramref name="edited"/>, in the order to apply
    /// them. A table's changes name its rows by their keys.
    /// </summary>
    /// <param name="inFile">Gets the changes no patch can say, which the patches then leave to a copy of the file.</param>
    public static List<byte[]> Patches(string target, object? original, object? edited, ICollection<string> warnings,
        List<FileValue>? inFile = null)
    {
        var ops = new List<JsonObject>();
        bool table = Rows(original) is not null && Rows(edited) is not null;
        if (table) Table(Rows(original)!, Rows(edited)!, ops, warnings, inFile);
        else if (original is List<object?> or Dictionary<string, object?> or BymlHash32 or BymlHash64)
            Compare("", original, edited, ops, null, warnings, inFile);
        // One op a file part keeps the order: Longshot applies the parts by name.
        var files = new List<byte[]>();
        var batch = new JsonArray();
        int bytes = 0;
        foreach (var op in ops)
        {
            int size = JsonSerializer.SerializeToUtf8Bytes(op, Json).Length * 2;
            if (batch.Count > 0 && (batch.Count >= OpsPerFile || bytes + size > FileBytes)) Flush();
            batch.Add(op);
            bytes += size;
        }
        if (batch.Count > 0) Flush();
        if (files.Count > 1000) throw new InvalidOperationException($"{target} has more changes than a mod can hold.");
        return files;

        void Flush()
        {
            var file = new JsonObject { ["target"] = target, [table ? "rows" : "ops"] = batch };
            files.Add(JsonSerializer.SerializeToUtf8Bytes(file, Json));
            batch = [];
            bytes = 0;
        }
    }

    /// <summary>A table's rows by their key, or null when the file is not a table.</summary>
    static List<(string Key, Dictionary<string, object?> Row)>? Rows(object? root)
    {
        if (root is not List<object?> { Count: > 0 } list) return null;
        var rows = new List<(string, Dictionary<string, object?>)>(list.Count);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in list)
        {
            if (item is not Dictionary<string, object?> row || row.GetValueOrDefault(RowKey) is not string key
                || !keys.Add(key)) return null;
            rows.Add((key, row));
        }
        return rows;
    }

    static void Table(List<(string Key, Dictionary<string, object?> Row)> original,
        List<(string Key, Dictionary<string, object?> Row)> edited, List<JsonObject> ops,
        ICollection<string> warnings, List<FileValue>? inFile)
    {
        var had = original.ToDictionary(row => row.Key, row => row.Row, StringComparer.Ordinal);
        var kept = edited.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, _) in original.Where(row => !kept.Contains(row.Key)))
            ops.Add(new JsonObject { ["op"] = "remove", ["key"] = key });
        // A new row's values take the types the table's rows use.
        var model = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (_, row) in original)
            foreach (var (column, value) in row) model.TryAdd(column, value);
        foreach (var (key, row) in edited)
        {
            if (!had.TryGetValue(key, out var old))
            {
                Add(key, model, row);
                continue;
            }
            var inside = new List<JsonObject>();
            var problems = new List<string>();
            var values = inFile is null ? null : new List<FileValue>();
            Compare("", old, row, inside, key, problems, values);
            // A row op can only set what is there. A row that gains or loses something is written again whole.
            bool again = inside.Any(op => op["op"]!.GetValue<string>() != "set");
            // A row written again by a patch would undo what its copy in the file holds.
            if (again && values is { Count: > 0 })
                problems.Add($"row {key}: it gains or loses values, so its other changes that only a copy of the file "
                    + "could hold are not exported.");
            else if (values is not null) inFile!.AddRange(values);
            if (again)
            {
                ops.Add(new JsonObject { ["op"] = "remove", ["key"] = key });
                Add(key, old, row);
            }
            else ops.AddRange(inside);
            foreach (string problem in problems) warnings.Add(problem);
        }

        void Add(string key, Dictionary<string, object?> like, Dictionary<string, object?> row)
        {
            var typed = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (column, value) in row)
            {
                object? old = like.GetValueOrDefault(column) ?? model.GetValueOrDefault(column);
                object? written = old is null ? PatchValues.New(value) : PatchValues.As(old, value);
                if (written is null && value is not null)
                {
                    warnings.Add($"row {key}: {column} does not fit the type the game has, so the row is not changed.");
                    if (had.ContainsKey(key)) ops.RemoveAt(ops.Count - 1);
                    return;
                }
                typed.Add(column, written);
            }
            ops.Add(new JsonObject { ["op"] = "add", ["key"] = key, ["value"] = PatchValues.Json(typed) });
            foreach (var (path, value, type) in PatchValues.Retypes("", typed))
                ops.Add(new JsonObject
                {
                    ["op"] = "set", ["key"] = key, ["path"] = path[1..],
                    ["value"] = PatchValues.Json(value), ["type"] = type,
                });
        }
    }

    /// <summary>
    /// Adds the ops that turn one value into another. With <paramref name="row"/> they are a table's ops for that row,
    /// whose paths start inside it.
    /// </summary>
    static void Compare(string path, object? original, object? edited, List<JsonObject> ops, string? row,
        ICollection<string> warnings, List<FileValue>? inFile)
    {
        switch (original)
        {
            case Dictionary<string, object?> map when edited is Dictionary<string, object?> now:
                Keys(map.Keys, now.Keys, key => PatchValues.Part(key), key => map[key], key => now[key]);
                return;
            case BymlHash32 or BymlHash64 when edited is Dictionary<string, object?> now:
                var old = original is BymlHash32 narrow
                    ? narrow.ToDictionary(pair => $"0x{pair.Key:x8}", pair => pair.Value, StringComparer.Ordinal)
                    : ((BymlHash64)original).ToDictionary(pair => $"0x{pair.Key:x16}", pair => pair.Value,
                        StringComparer.Ordinal);
                // A key added to a hash map is a number of its width.
                var unusable = now.Keys.Where(key => !old.ContainsKey(key)
                    && !HashKey(key, original is BymlHash32 ? uint.MaxValue : ulong.MaxValue)).ToArray();
                foreach (string key in unusable)
                    warnings.Add($"{path.TrimStart('/')}: {key} is not a hash, so it is not exported. A key here is "
                        + "\"0x\" and hex digits.");
                Keys(old.Keys, now.Keys.Except(unusable), key => key, key => old[key], key => now[key]);
                return;
            case List<object?> list when edited is List<object?> values:
                Items(list, values);
                return;
        }
        // Raw bytes, and numbers JSON cannot hold, are shown as text.
        if (original is byte[] blob && edited as string == Convert.ToBase64String(blob)) return;
        if (original is float single && !float.IsFinite(single) && edited as string == Shown(single)) return;
        if (original is BymlF64 wide && !double.IsFinite(wide.Value) && edited as string == Shown(wide.Value)) return;
        if (PatchValues.Same(original, edited)) return;
        if (inFile is not null && OnlyInFile(original, edited) is { } value)
        {
            inFile.Add(new FileValue(row, path.TrimStart('/'), value));
            return;
        }
        object? written = original is null ? PatchValues.New(edited) : PatchValues.As(original, edited);
        if (original is List<object?> or Dictionary<string, object?> or BymlHash32 or BymlHash64 or byte[]
            || (written is null && edited is not null))
        {
            warnings.Add($"{(row is null ? "" : $"row {row}: ")}{path.TrimStart('/')} has another kind of value in "
                + "the game, so that change is not exported.");
            return;
        }
        Operation("set", path, written);

        void Keys(IEnumerable<string> before, IEnumerable<string> after, Func<string, string> part,
            Func<string, object?> was, Func<string, object?> now)
        {
            var had = before.ToHashSet(StringComparer.Ordinal);
            var has = after.ToHashSet(StringComparer.Ordinal);
            foreach (string key in before.Where(key => !has.Contains(key)))
                Operation("remove", $"{path}/{part(key)}", null);
            foreach (string key in after)
                if (had.Contains(key)) Compare($"{path}/{part(key)}", was(key), now(key), ops, row, warnings, inFile);
                else Operation("add", $"{path}/{part(key)}", PatchValues.New(now(key)));
        }

        void Items(List<object?> before, List<object?> after)
        {
            // The same ends of both lists stay; what is between them is changed, removed, or put in.
            int start = 0, end = 0;
            while (start < before.Count && start < after.Count && PatchValues.Same(before[start], after[start]))
                start++;
            while (end < before.Count - start && end < after.Count - start
                && PatchValues.Same(before[^(end + 1)], after[^(end + 1)])) end++;
            int old = before.Count - start - end, now = after.Count - start - end;
            for (int i = 0; i < Math.Min(old, now); i++)
                Compare($"{path}/{start + i}", before[start + i], after[start + i], ops, row, warnings, inFile);
            for (int i = now; i < old; i++) Operation("remove", $"{path}/{start + now}", null);
            for (int i = old; i < now; i++)
            {
                object? value = after[start + i];
                object? like = before.Count == 0 ? null : before[Math.Min(start + i, before.Count - 1)];
                object? typed = like is null ? PatchValues.New(value) : PatchValues.As(like, value);
                if (typed is null && value is not null)
                    warnings.Add($"{path.TrimStart('/')}: a new item does not fit the list's type and is left out.");
                else Operation("add", $"{path}/{start + i}", typed);
            }
        }

        void Operation(string op, string at, object? value)
        {
            var written = new JsonObject { ["op"] = op };
            if (row is not null) written["key"] = row;
            written["path"] = at.TrimStart('/');
            if (op != "remove")
            {
                written["value"] = PatchValues.Json(value);
                if (PatchValues.NamedType(value) is { } type) written["type"] = type;
                else if (value is null) written["type"] = "null";
            }
            ops.Add(written);
            // Only a set can name a type, so values inside a new list or dictionary are set again with theirs.
            if (op == "remove" || PatchValues.NamedType(value) is not null) return;
            foreach (var (inner, item, type) in PatchValues.Retypes(at, value))
            {
                var set = new JsonObject { ["op"] = "set" };
                if (row is not null) set["key"] = row;
                set["path"] = inner.TrimStart('/');
                set["value"] = PatchValues.Json(item);
                set["type"] = type;
                ops.Add(set);
            }
        }
    }

    static string Shown(double number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// An edited value in the original's type when only the file itself can hold it: other bytes for raw bytes, or a
    /// number that is not finite. Null for anything else.
    /// </summary>
    static object? OnlyInFile(object? original, object? edited)
    {
        if (edited is not string text) return null;
        if (original is byte[])
        {
            var bytes = new byte[text.Length];
            return Convert.TryFromBase64String(text, bytes, out int length) ? bytes[..length] : null;
        }
        double? number = text switch
        {
            "NaN" => double.NaN, "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity,
            _ => null,
        };
        if (number is not { } found) return null;
        return original switch
        {
            float => (float)found,
            BymlF64 => new BymlF64(found),
            _ => null,
        };
    }

    /// <summary>A copy of a file with the values only it can hold. The mod's patches change the rest of it.</summary>
    /// <summary>
    /// A file's values as an edit of them is written (hash keys as <c>0x</c> text, whole numbers as <see cref="long"/>),
    /// to change and give <see cref="Patches"/> beside the file as read.
    /// </summary>
    public static object? Editable(object? root)
    {
        using var document = JsonDocument.Parse(Write(root)?.ToJsonString() ?? "null");
        return Read(document.RootElement);
    }

    /// <summary>
    /// A copy of the game's file at <paramref name="path"/> (a RomFS path, or a pack's path and a file in it) with the
    /// values no patch can say, for a mod to hold.
    /// </summary>
    public static GameCopy CopyWith(DumpFolder dump, string path, byte[] original, List<FileValue> values) =>
        Copy(dump, path, original, values);

    static GameCopy Copy(DumpFolder dump, string path, byte[] original, List<FileValue> values)
    {
        object? root = Byml.Load(original);
        foreach (var value in values)
        {
            object? at = value.Row is null ? root : ((List<object?>)root!).OfType<Dictionary<string, object?>>()
                .First(row => row.GetValueOrDefault(RowKey) as string == value.Row);
            string[] parts = value.Path.Split('/').Select(part => part.Replace("~1", "/").Replace("~0", "~")).ToArray();
            for (int i = 0; i < parts.Length; i++)
            {
                bool last = i == parts.Length - 1;
                switch (at)
                {
                    case Dictionary<string, object?> map:
                        if (last) map[parts[i]] = value.Value;
                        else at = map[parts[i]];
                        break;
                    case List<object?> list:
                        int index = int.Parse(parts[i], CultureInfo.InvariantCulture);
                        if (last) list[index] = value.Value;
                        else at = list[index];
                        break;
                    case BymlHash32 narrow:
                        uint small = (uint)HashNumber(parts[i]);
                        if (last) narrow[small] = value.Value;
                        else at = narrow[small];
                        break;
                    case BymlHash64 wide:
                        ulong large = HashNumber(parts[i]);
                        if (last) wide[large] = value.Value;
                        else at = wide[large];
                        break;
                    default:
                        throw new ImportException($"{path} has nothing at {value.Path}");
                }
            }
        }
        byte[] data = BymlWriter.Dump(root, BymlWriter.Version(original), BymlWriter.IsBigEndian(original));
        // A file inside a pack is held on its own, as it is in the pack: Longshot puts it into every pack that has it.
        return new GameCopy("romfs/" + path, dump.Exists(path) ? dump.Pack(path, data) : data,
            $"{values.Count} changed value{(values.Count == 1 ? "" : "s")} of a data file");
    }

    static ulong HashNumber(string key) => key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? ulong.Parse(key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
        : ulong.Parse(key, CultureInfo.InvariantCulture);

    static bool HashKey(string key, ulong most)
    {
        bool hex = key.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return ulong.TryParse(hex ? key.AsSpan(2) : key,
            hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture,
            out ulong value) && value <= most;
    }

    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    static JsonNode? Write(object? value) => value switch
    {
        BymlHash32 map => new JsonObject(map.Select(pair =>
            KeyValuePair.Create($"0x{pair.Key:x8}", Write(pair.Value)))),
        BymlHash64 map => new JsonObject(map.Select(pair =>
            KeyValuePair.Create($"0x{pair.Key:x16}", Write(pair.Value)))),
        Dictionary<string, object?> map => new JsonObject(map.Select(pair =>
            KeyValuePair.Create(pair.Key, Write(pair.Value)))),
        List<object?> list => new JsonArray(list.Select(Write).ToArray()),
        byte[] blob => JsonValue.Create(Convert.ToBase64String(blob)),
        float number when !float.IsFinite(number) => JsonValue.Create(Shown(number)),
        double number when !double.IsFinite(number) => JsonValue.Create(Shown(number)),
        _ => PatchValues.Json(value),
    };

    /// <summary>JSON as plain values. A number written with a fraction or an exponent is a real number.</summary>
    static object? Read(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var map = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject()) map[property.Name] = Read(property.Value);
                return map;
            case JsonValueKind.Array: return value.EnumerateArray().Select(Read).ToList();
            case JsonValueKind.String: return value.GetString();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.Number:
                if (value.GetRawText().AsSpan().IndexOfAny('.', 'e', 'E') < 0)
                {
                    if (value.TryGetInt64(out long whole)) return whole;
                    if (value.TryGetUInt64(out ulong large)) return large;
                }
                return value.GetDouble();
            default: return null;
        }
    }
}
