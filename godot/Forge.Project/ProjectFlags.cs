using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// A flag the project's mod adds to the game's list. The game keeps it from its start until it quits, and in no save. One that is
/// <paramref name="Kept"/> is kept in the save by a script Forge writes (<see cref="KeptFlags"/>), and one that <paramref name="Resets"/>
/// is put back to its start by the same script at each load. No flag is both.
/// </summary>
/// <param name="Number">It holds a whole number. Otherwise it is on or off.</param>
/// <param name="Default">The value it starts with: 0 or 1 for an on/off flag.</param>
/// <param name="Note">What the flag is for, for the user. The mod does not hold it.</param>
/// <param name="Kept">Each save slot keeps its value.</param>
/// <param name="Resets">Each load of a save, and a new game, gives it the value it starts with.</param>
public sealed record ProjectFlag(string Name, bool Number = false, int Default = 0, string Note = "", bool Kept = false, bool Resets = false);

/// <summary>The flags a project declares, in <c>mod/flags.json</c>, and the patch an export writes for them.</summary>
public static class ProjectFlags
{
    public const string FileName = "flags.json";
    public const string PatchPath = "patches/forge-flags.json";

    /// <summary>The most bytes Longshot takes for a flag's name.</summary>
    const int NameBytes = 255;
    const int MostFlags = 10000;

    /// <param name="Problems">Why entries, or the whole file, were left out.</param>
    public sealed record Content(List<ProjectFlag> Flags, List<string> Problems);

    public static string File(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), FileName);

    /// <summary>Why a flag cannot have this name, or null.</summary>
    public static string? NameProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "A flag needs a name.";
        if (name != name.Trim()) return "A flag's name does not start or end with a space.";
        if (Encoding.UTF8.GetByteCount(name) > NameBytes) return $"A flag's name is at most {NameBytes} bytes.";
        if (name.Any(char.IsControl)) return "A flag's name holds no control characters.";
        // A script takes a name with a colon for a flag declared by a content module.
        return name.Contains(':') ? "A flag's name holds no colon." : null;
    }

    public static Content Read(string projectDir)
    {
        var content = new Content([], []);
        string path = File(projectDir);
        if (!System.IO.File.Exists(path)) return content;
        string shown = $"{ModOverlay.Folder}/{FileName}";
        try
        {
            using var document = JsonDocument.Parse(GodotJson.Read(path),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("flags", out var list)
                || list.ValueKind != JsonValueKind.Array || root.EnumerateObject().Any(item => item.Name != "flags"))
            {
                content.Problems.Add($"{shown}: it is not an object with one list, \"flags\".");
                return content;
            }
            var names = new HashSet<uint>();
            int at = 0;
            foreach (var item in list.EnumerateArray())
            {
                at++;
                if (Entry(item, out string? why) is not { } flag)
                    content.Problems.Add($"{shown}: flag {at} is left out. {why}");
                else if (!names.Add(Murmur3.Hash32(flag.Name)))
                    content.Problems.Add($"{shown}: flag {at} is left out. {flag.Name} is declared already.");
                else content.Flags.Add(flag);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            content.Problems.Add($"{shown}: it could not be read. {ex.Message}");
        }
        return content;
    }

    /// <summary>Declares a flag, in place of one of the same name.</summary>
    public static void Put(string projectDir, ProjectFlag flag)
    {
        if (NameProblem(flag.Name) is { } why) throw new InvalidOperationException(why);
        if (!flag.Number && flag.Default is not (0 or 1))
            throw new InvalidOperationException("An on/off flag starts on or off.");
        var flags = Editable(projectDir);
        int at = flags.FindIndex(item => item.Name == flag.Name);
        if (at >= 0) flags[at] = flag;
        else flags.Add(flag);
        Save(projectDir, flags);
    }

    /// <summary>Takes a flag out. False when the project declares none of that name.</summary>
    public static bool Remove(string projectDir, string name)
    {
        var flags = Editable(projectDir);
        if (flags.RemoveAll(item => item.Name == name) == 0) return false;
        Save(projectDir, flags);
        return true;
    }

    /// <summary>The declared flags, when writing them back would lose nothing the file holds.</summary>
    static List<ProjectFlag> Editable(string projectDir)
    {
        var content = Read(projectDir);
        return content.Problems.Count == 0 ? content.Flags
            : throw new InvalidOperationException($"Correct the file first. {string.Join(" ", content.Problems)}");
    }

    static void Save(string projectDir, List<ProjectFlag> flags)
    {
        ModOverlay.Create(projectDir);
        var list = new JsonArray();
        foreach (var flag in flags)
        {
            var item = new JsonObject
            {
                ["name"] = flag.Name,
                ["kind"] = flag.Number ? "int" : "bool",
                ["default"] = flag.Number ? JsonValue.Create(flag.Default) : JsonValue.Create(flag.Default != 0),
            };
            if (flag.Note.Length > 0) item["note"] = flag.Note;
            if (flag.Kept) item["kept"] = true;
            else if (flag.Resets) item["resets"] = true;
            list.Add(item);
        }
        string path = File(projectDir);
        RunJournal.Writing(path);
        System.IO.File.WriteAllText(path, new JsonObject { ["flags"] = list }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        KeptFlags.Refresh(projectDir);
        // (the rules go to a kept flag another way)
        try { Blocks.Refresh(projectDir); }
        catch (InvalidOperationException) { } // (blocks this Forge cannot read: their script stays as it is)
    }

    static ProjectFlag? Entry(JsonElement item, out string? why)
    {
        why = null;
        if (item.ValueKind != JsonValueKind.Object)
        {
            why = "It is not an object.";
            return null;
        }
        if (item.EnumerateObject().Select(property => property.Name)
                .FirstOrDefault(key => key is not ("name" or "kind" or "default" or "note" or "kept" or "resets")) is { } unknown)
        {
            why = $"The key \"{unknown}\" is not name, kind, default, note, kept, or resets. For another kind of flag, write a "
                + "patch in mod/patches.";
            return null;
        }
        string? name = Text("name"), kind = item.TryGetProperty("kind", out _) ? Text("kind") : "bool";
        if (name is null) why = "It needs a \"name\".";
        else if (NameProblem(name) is { } problem) why = problem;
        else if (kind is not ("bool" or "int")) why = "\"kind\" is bool or int.";
        if (why is not null) return null;
        int start = 0;
        if (item.TryGetProperty("default", out var given))
        {
            if (kind == "bool" && given.ValueKind is JsonValueKind.True or JsonValueKind.False)
                start = given.GetBoolean() ? 1 : 0;
            else if (kind != "int" || given.ValueKind != JsonValueKind.Number || !given.TryGetInt32(out start))
            {
                why = kind == "bool" ? "\"default\" is true or false." : "\"default\" is a whole number.";
                return null;
            }
        }
        bool kept = Ticked("kept");
        return new ProjectFlag(name!, kind == "int", start, Text("note") ?? "", kept, !kept && Ticked("resets"));

        bool Ticked(string key) => item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

        string? Text(string key) => item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    }

    /// <summary>
    /// Every flag of the game's newest list by the hash of its name, with the part of the list it is in, such as
    /// <c>Bool</c>. Empty when the dump has no list.
    /// </summary>
    public static Dictionary<uint, string> Game(DumpFolder dump, out string? list)
    {
        var flags = new Dictionary<uint, string>();
        list = GameDataDefaults.Newest(dump);
        if (list is null || (dump.ReadByml(list) as Dictionary<string, object?>)?.GetValueOrDefault("Data")
            is not Dictionary<string, object?> data) return flags;
        foreach (var (part, rows) in data)
            foreach (var row in (rows as List<object?> ?? []).OfType<Dictionary<string, object?>>())
                if (row.GetValueOrDefault("Hash") is BymlU32 hash)
                    flags.TryAdd(hash.Value, part);
        return flags;
    }

    /// <summary>The patch that adds the declared flags, or null when there is none to add.</summary>
    /// <param name="patched">The flags the project's own patches add, by the hash of their names.</param>
    public static (string Path, byte[] Data)? Patch(DumpFolder dump, IReadOnlyList<ProjectFlag> flags,
        IReadOnlyDictionary<uint, string> patched, List<string> warnings)
    {
        if (flags.Count == 0) return null;
        string shown = $"{ModOverlay.Folder}/{FileName}";
        var game = Game(dump, out string? list);
        if (list is null)
        {
            warnings.Add($"{shown}: not exported. The dump has no GameData/GameDataList to add flags to.");
            return null;
        }
        var ops = new JsonArray();
        foreach (var flag in flags)
        {
            uint hash = Murmur3.Hash32(flag.Name);
            if (game.ContainsKey(hash))
                warnings.Add($"{shown}: {flag.Name} is not added. The game has a flag of that name already.");
            else if (patched.ContainsKey(hash))
                warnings.Add($"{shown}: {flag.Name} is not added. A patch in {ModOverlay.Folder}/patches adds it.");
            else
                ops.Add(new JsonObject
                {
                    ["op"] = "add", ["name"] = flag.Name, ["kind"] = flag.Number ? "int" : "bool",
                    ["default"] = flag.Number ? JsonValue.Create(flag.Default) : JsonValue.Create(flag.Default != 0),
                });
        }
        if (ops.Count == 0) return null;
        if (ops.Count > MostFlags)
        {
            warnings.Add($"{shown}: not exported. A patch holds at most {MostFlags} flags.");
            return null;
        }
        var patch = new JsonObject { ["target"] = list, ["flags"] = ops };
        return (PatchPath, JsonSerializer.SerializeToUtf8Bytes(patch,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Warns about a condition on a flag that neither the game nor the mod has, or on one that is not on or off.
    /// </summary>
    /// <param name="added">The flags the mod adds, by the hash of their names, with their kind.</param>
    /// <param name="used">Each condition's flag, and the node that has it.</param>
    public static void CheckConditions(DumpFolder dump, IReadOnlyDictionary<uint, string> added,
        IEnumerable<(string Node, string Flag)> used, List<string> warnings)
    {
        var uses = used.GroupBy(item => item.Flag, item => item.Node, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal).ToArray();
        if (uses.Length == 0) return;
        var game = Game(dump, out string? list);
        if (list is null) return;
        foreach (var flag in uses)
        {
            uint hash = Murmur3.Hash32(flag.Key);
            string[] nodes = flag.Distinct().Order(StringComparer.Ordinal).ToArray();
            string who = string.Join(", ", nodes.Take(3))
                + (nodes.Length > 3 ? $" and {nodes.Length - 3} more" : "");
            string? kind = added.GetValueOrDefault(hash) ?? game.GetValueOrDefault(hash);
            // A content module's flag is declared in a script, under a name Longshot makes: M, eight digits, a dot.
            if (kind is null && Regex.IsMatch(flag.Key, @"\AM[0-9a-f]{8}\.")) continue;
            if (kind is null)
                warnings.Add($"{who}: shown by the flag {flag.Key}, which neither the game nor this mod has. Declare "
                    + "it under Project flags, unless another mod adds it.");
            else if (!kind.Equals("bool", StringComparison.OrdinalIgnoreCase) && kind != "BoolExp")
                warnings.Add($"{who}: shown by the flag {flag.Key}, which is not an on/off flag, so what the game "
                    + "makes of it is not known.");
        }
    }
}
