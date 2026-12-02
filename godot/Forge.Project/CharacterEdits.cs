using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A constant of a behaviour tree's node that can be changed: a parameter, or an input no node feeds.</summary>
/// <param name="Kind"><c>param</c> or <c>input</c>, as Longshot's tree patch names them.</param>
/// <param name="Type">int, bool, float, string or vec3.</param>
public sealed record TreeConstant(int Node, string NodeTitle, string Kind, string Name, string Type, object? Value);

/// <summary>One change of a constant, as the user made it.</summary>
/// <param name="Value">The new value as text, in the form <see cref="CharacterEdits.Parse"/> reads: 3, 2.5, true, text, 0 1 0.</param>
public sealed record TreeChange(int Node, string Kind, string Name, string Value);

/// <summary>The changes to one tree of an actor's pack.</summary>
public sealed record TreeEdit(string Tree, IReadOnlyList<TreeChange> Changes);

/// <summary>
/// The changes a project makes to an actor's behaviour trees, in <c>mod/characters/&lt;actor&gt;.edit.json</c>: names
/// and the user's values, nothing of the game's. An export turns them into a content module that gives the game's actor
/// a changed copy of the tree (see <see cref="CharacterExport"/>).
/// </summary>
public static class CharacterEdits
{
    public const string Folder = "characters", Suffix = ".edit.json";

    public static string File(string projectDir, string actor) =>
        System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, actor + Suffix);

    public static bool ValidName(string actor) => Regex.IsMatch(actor, @"\A[A-Za-z0-9_\-]{1,120}\z");

    /// <summary>The actors the project changes.</summary>
    public static List<string> Changed(string projectDir)
    {
        string folder = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*" + Suffix)
            .Select(file => System.IO.Path.GetFileName(file)[..^Suffix.Length]).Where(ValidName)
            .Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The changes of an actor, with what could not be read of the file.</summary>
    public static (List<TreeEdit> Edits, List<string> Problems) Read(string projectDir, string actor)
    {
        var edits = new List<TreeEdit>();
        var problems = new List<string>();
        string file = File(projectDir, actor);
        if (!ValidName(actor) || !System.IO.File.Exists(file)) return (edits, problems);
        try
        {
            if (JsonNode.Parse(System.IO.File.ReadAllText(file)) is not JsonObject root || root["trees"] is not JsonArray trees)
                throw new JsonException("it has no list of trees");
            foreach (var item in trees.OfType<JsonObject>())
            {
                string tree = item["tree"]?.GetValue<string>() ?? "";
                var changes = new List<TreeChange>();
                foreach (var change in (item["changes"] as JsonArray ?? []).OfType<JsonObject>())
                {
                    string kind = change["kind"]?.GetValue<string>() ?? "";
                    if (change["node"] is not JsonValue node || !node.TryGetValue(out int index)
                        || change["name"]?.GetValue<string>() is not { Length: > 0 } name
                        || kind is not ("param" or "input")
                        || change["value"]?.GetValue<string>() is not { } value)
                    {
                        problems.Add($"{tree}: a change is left out because it cannot be read.");
                        continue;
                    }
                    changes.Add(new TreeChange(index, kind, name, value));
                }
                if (tree.Length > 0 && changes.Count > 0) edits.Add(new TreeEdit(tree, changes));
            }
        }
        catch (Exception exc) when (exc is JsonException or InvalidOperationException or FormatException)
        {
            problems.Add($"{Folder}/{actor}{Suffix} cannot be read: {exc.Message}");
        }
        return (edits, problems);
    }

    /// <summary>
    /// Sets the new value of a constant, or with <paramref name="remove"/> puts it back to the game's. A file that
    /// cannot be read is left as it is, and said so.
    /// </summary>
    public static void Put(string projectDir, string actor, string tree, TreeChange change, bool remove)
    {
        if (!ValidName(actor)) throw new InvalidOperationException($"{actor} is not a name Forge can keep changes under.");
        var (edits, problems) = Read(projectDir, actor);
        if (problems.Count > 0) throw new InvalidOperationException(problems[0] + " Fix or delete the file first.");
        var trees = edits.ToDictionary(edit => edit.Tree, edit => edit.Changes.ToList(), StringComparer.Ordinal);
        if (!trees.TryGetValue(tree, out var list)) trees[tree] = list = [];
        list.RemoveAll(item => item.Node == change.Node && item.Kind == change.Kind && item.Name == change.Name);
        if (!remove) list.Add(change);
        trees = trees.Where(pair => pair.Value.Count > 0).ToDictionary(pair => pair.Key, pair => pair.Value);

        string path = File(projectDir, actor);
        if (trees.Count == 0)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            return;
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var root = new JsonObject
        {
            ["trees"] = new JsonArray([.. trees.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (JsonNode)new JsonObject
            {
                ["tree"] = pair.Key,
                ["changes"] = new JsonArray([.. pair.Value.OrderBy(item => item.Node).ThenBy(item => item.Name, StringComparer.Ordinal)
                    .Select(item => (JsonNode)new JsonObject
                    {
                        ["node"] = item.Node, ["kind"] = item.Kind, ["name"] = item.Name, ["value"] = item.Value,
                    })]),
            })]),
        };
        RunJournal.Writing(path);
        System.IO.File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    // ---- the constants of a tree ----

    static readonly string[] Types = ["int", "bool", "float", "string", "vec3"];

    /// <summary>The constants a change can name: parameters, and inputs that no node, blackboard entry or expression feeds.</summary>
    public static List<TreeConstant> Constants(AinbFile tree)
    {
        var found = new List<TreeConstant>();
        foreach (var node in tree.Nodes)
        {
            foreach (var item in node.Params.Where(item => Types.Contains(item.Type) && item.Name.Length > 0
                && (item.Flags & 0x80000000) == 0))
                found.Add(new TreeConstant(node.Index, node.Title, "param", item.Name, item.Type, item.Value));
            foreach (var item in node.Inputs.Where(item => Types.Contains(item.Type) && item.Name.Length > 0
                && item.From < 0 && (item.Flags & 0x80000000) == 0))
                found.Add(new TreeConstant(node.Index, node.Title, "input", item.Name, item.Type, item.Value));
        }
        return found;
    }

    /// <summary>The text of a value as <see cref="Parse"/> reads it back.</summary>
    public static string Show(object? value) => value switch
    {
        bool flag => flag ? "true" : "false",
        float number => number.ToString("R", CultureInfo.InvariantCulture),
        float[] vector => string.Join(' ', vector.Select(part => part.ToString("R", CultureInfo.InvariantCulture))),
        null => "",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>A value of the type from the user's text; null and why when it is not one.</summary>
    public static (object? Value, string? Problem) Parse(string type, string text)
    {
        text = text.Trim();
        switch (type)
        {
            case "int":
                return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)
                    ? (whole, null) : (null, "A whole number is needed.");
            case "float":
                return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                    && float.IsFinite(number) ? (number, null) : (null, "A number is needed.");
            case "bool":
                return text.ToLowerInvariant() switch
                {
                    "true" or "yes" or "on" or "1" => (true, null),
                    "false" or "no" or "off" or "0" => (false, null),
                    _ => (null, "Write true or false."),
                };
            case "string":
                return text.Length > 120 || text.Any(char.IsControl) || text.Contains('"') || text.Contains('\\')
                    ? (null, "Text of up to 120 characters, with no quotes, backslashes or line breaks.") : (text, null);
            case "vec3":
                var parts = text.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
                var vector = new float[3];
                return parts.Length == 3 && parts.Select((part, i) =>
                        float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out vector[i])
                        && float.IsFinite(vector[i])).All(ok => ok)
                    ? (vector, null) : (null, "Three numbers are needed, such as 0 1 0.");
            default:
                return (null, $"A {type} cannot be changed.");
        }
    }
}

/// <summary>The actors whose packs carry a tree file, and the ones whose copy is not the same bytes as the rest.</summary>
public sealed record TreeCarriers(IReadOnlyList<string> Actors, IReadOnlyList<string> Different)
{
    public bool Identical => Different.Count == 0;
}

/// <summary>
/// Writes the project's changes to behaviour trees into the mod as files of the actors' packs. A mod's file at
/// <c>romfs/Pack/Actor/&lt;actor&gt;.pack.zs/AI/&lt;tree&gt;.ainb</c> goes, in Longshot, into every pack of the game that has
/// a member of that path ("Pack members by their path", Longshot's files.md). The file is the game's tree with only the
/// changed constants' bytes different: the same name, the same place, the same length, so no reference, component or
/// size table entry changes. A change that cannot be made is left out, with the reason as a warning.
/// </summary>
public static class CharacterExport
{
    static readonly Dictionary<(string Dump, string Member), TreeCarriers> Known = [];

    /// <summary>
    /// The actors whose packs have <paramref name="member"/> (such as <c>AI/NpcKokiri.event.root.ainb</c>), which a change
    /// of it reaches. Reads every actor pack once; the answer is kept for the session.
    /// </summary>
    public static TreeCarriers Carriers(DumpFolder dump, string member)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, member), out var known)) return known;
        var actors = new List<string>();
        var hashes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string path in dump.Files("Pack/Actor", "*.pack*").Order(StringComparer.Ordinal))
        {
            SarcArchive archive;
            try { archive = new SarcArchive(dump.Read(path)); }
            catch (ImportException) { continue; }
            if (!archive.TryRead(member, out var data)) continue;
            string actor = System.IO.Path.GetFileName(path).Split('.')[0];
            actors.Add(actor);
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
            if (!hashes.TryGetValue(hash, out var list)) hashes[hash] = list = [];
            list.Add(actor);
        }
        // The most common copy is taken as the game's; the actors with another are the different ones.
        var different = hashes.Count <= 1 ? []
            : hashes.OrderByDescending(pair => pair.Value.Count).Skip(1).SelectMany(pair => pair.Value).ToList();
        var carriers = new TreeCarriers(actors, different);
        lock (Known) Known[(dump.Root, member)] = carriers;
        return carriers;
    }

    static string? PackOf(DumpFolder dump, string actor)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!CharacterEdits.ValidName(actor)) return null;
        return dump.Exists(pack) ? pack : dump.Exists(pack[..^3]) ? pack[..^3] : null;
    }

    /// <summary>The changed tree files for the mod, by their path in it, one for each tree the project changes.</summary>
    public static List<GameCopy> Collect(DumpFolder dump, string projectDir, List<string> warnings)
    {
        // The same tree changed through several actors: their changes are one, as the file is.
        var trees = new SortedDictionary<string, (string Actor, SortedDictionary<(int, string, string), (TreeChange Change, string From)> Changes)>(StringComparer.Ordinal);
        foreach (string actor in CharacterEdits.Changed(projectDir))
        {
            var (edits, problems) = CharacterEdits.Read(projectDir, actor);
            warnings.AddRange(problems);
            if (PackOf(dump, actor) is null)
            {
                if (edits.Count > 0)
                    warnings.Add($"{CharacterEdits.Folder}/{actor}: the dump has no pack for {actor}, so its changes are left out.");
                continue;
            }
            foreach (var edit in edits)
            {
                if (!trees.TryGetValue(edit.Tree, out var held)) trees[edit.Tree] = held = (actor, []);
                foreach (var change in edit.Changes)
                {
                    var key = (change.Node, change.Kind, change.Name);
                    if (held.Changes.TryGetValue(key, out var other) && other.Change.Value != change.Value)
                        warnings.Add($"{CharacterEdits.Folder}/{actor}: {change.Name} of node {change.Node} of {edit.Tree} is "
                            + $"{change.Value} here and {other.Change.Value} in {other.From}'s changes. They are one file, so "
                            + $"{other.From}'s value is used.");
                    else held.Changes.TryAdd(key, (change, actor));
                }
            }
        }

        var copies = new List<GameCopy>();
        foreach (var (tree, (actor, changes)) in trees)
        {
            string shown = $"{CharacterEdits.Folder}/{actor}: {tree}";
            string pack = PackOf(dump, actor)!;
            if (!tree.StartsWith("AI/", StringComparison.Ordinal)
                || !new SarcArchive(dump.Read(pack)).TryRead(tree, out var bytes))
            {
                warnings.Add($"{shown} is not in the actor's own pack, so the change is left out.");
                continue;
            }
            var carriers = Carriers(dump, tree);
            if (!carriers.Identical)
            {
                warnings.Add($"{shown}: not every actor has the same {tree} ({string.Join(", ", carriers.Different.Take(6))} "
                    + "differ). Longshot would put this file into all of them, so the change is left out.");
                continue;
            }
            AinbFile file;
            try { file = AinbFile.Read(bytes); }
            catch (ImportException exc)
            {
                warnings.Add($"{shown} cannot be read: {exc.Message}");
                continue;
            }
            var constants = CharacterEdits.Constants(file).GroupBy(item => (item.Node, item.Kind, item.Name))
                .ToDictionary(group => group.Key, group => group.First());
            byte[] now = bytes;
            int made = 0;
            foreach (var (_, (change, _)) in changes)
            {
                if (!constants.TryGetValue((change.Node, change.Kind, change.Name), out var constant))
                {
                    warnings.Add($"{shown}: node {change.Node} has no constant {change.Name}, so the change is left out.");
                    continue;
                }
                var (value, problem) = CharacterEdits.Parse(constant.Type, change.Value);
                if (problem is not null)
                {
                    warnings.Add($"{shown}: {change.Name} of node {change.Node}: {problem}");
                    continue;
                }
                try
                {
                    now = AinbFile.Read(now).WithConstant(change.Node, change.Kind, change.Name, value!);
                    made++;
                }
                catch (ImportException exc)
                {
                    warnings.Add($"{shown}: {change.Name} of node {change.Node}: {exc.Message}");
                }
            }
            if (made == 0 || now.AsSpan().SequenceEqual(bytes)) continue;
            copies.Add(new GameCopy($"romfs/{pack}/{tree}", now,
                $"{made} changed constant{(made == 1 ? "" : "s")} of the behaviour tree {tree}, which "
                + $"{carriers.Actors.Count} actors have ({string.Join(", ", carriers.Actors.Take(4))}{(carriers.Actors.Count > 4 ? ", ..." : "")})"));
        }
        return copies;
    }
}
