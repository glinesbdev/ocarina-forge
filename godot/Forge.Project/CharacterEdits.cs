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

/// <summary>Where a component of the actor names a tree: its reference (<c>EventPerformer</c>) and the path in its file.</summary>
public sealed record TreeSlot(string Component, string Path);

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

    // ---- which component names a tree ----

    /// <summary>
    /// The component of the actor whose file names the tree (<c>Work/AI/Root/Event/NpcKokiri.event.root.ain</c> names
    /// <c>AI/NpcKokiri.event.root.ainb</c>), through the actor's parents, or null when none does. Only a tree named
    /// there can be given the game's actor as a changed copy.
    /// </summary>
    public static TreeSlot? FindSlot(SarcArchive files, string actor, string tree)
    {
        string name = tree[(tree.LastIndexOf('/') + 1)..];
        if (name.EndsWith(".ainb", StringComparison.Ordinal)) name = name[..^"b".Length];
        foreach (var (reference, file) in ActorBehaviour.Components(files, actor))
        {
            if (!files.TryRead(ActorBehaviour.Member(file), out var bytes) || Byml.Load(bytes) is not { } document) continue;
            string? found = Find(document, "", name);
            if (found is not null)
                return new TreeSlot(reference.EndsWith("Ref", StringComparison.Ordinal) ? reference[..^"Ref".Length] : reference, found);
        }
        return null;
    }

    static string? Find(object? node, string path, string name)
    {
        switch (node)
        {
            case string text when text.EndsWith("/" + name, StringComparison.Ordinal) || text == name:
                return path;
            case Dictionary<string, object?> map:
                foreach (var (key, value) in map)
                    if (Find(value, path.Length == 0 ? key : path + "/" + key, name) is { } hit) return hit;
                return null;
            case List<object?> list:
                for (int i = 0; i < list.Count; i++)
                    if (Find(list[i], path.Length == 0 ? i.ToString(CultureInfo.InvariantCulture) : $"{path}/{i}", name) is { } hit) return hit;
                return null;
            default:
                return null;
        }
    }
}

/// <summary>
/// Turns the project's tree changes into a content module: for each actor, <c>changeActor</c> naming the component that
/// holds each changed tree, with a <c>tree</c> that copies the game's tree and changes its constants (Longshot's
/// <c>content.tree</c>). A change that cannot be exported is left out, with the reason as a warning.
/// </summary>
public static class CharacterExport
{
    /// <summary>The module's source, or null when the project changes no tree.</summary>
    public static string? Compile(DumpFolder dump, string projectDir, List<string> warnings)
    {
        var body = new StringBuilder();
        int number = 0;
        foreach (string actor in CharacterEdits.Changed(projectDir))
        {
            var (edits, problems) = CharacterEdits.Read(projectDir, actor);
            warnings.AddRange(problems);
            var slots = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
            string pack = $"Pack/Actor/{actor}.pack.zs";
            if (!(dump.Exists(pack) || dump.Exists(pack[..^3])))
            {
                warnings.Add($"{CharacterEdits.Folder}/{actor}: the dump has no such actor, so its changes are left out.");
                continue;
            }
            var files = new SarcArchive(dump.Read(dump.Exists(pack) ? pack : pack[..^3]));
            foreach (var edit in edits)
            {
                string shown = $"{CharacterEdits.Folder}/{actor}: {edit.Tree}";
                if (!files.TryRead(edit.Tree, out var bytes))
                {
                    warnings.Add($"{shown} is not in the actor's own pack (a shared tree is not changed), so it is left out.");
                    continue;
                }
                if (CharacterEdits.FindSlot(files, actor, edit.Tree) is not { } slot)
                {
                    warnings.Add($"{shown} is not named by any component of the actor, so no changed copy can be given to it.");
                    continue;
                }
                AinbFile tree;
                try { tree = AinbFile.Read(bytes); }
                catch (ImportException exc)
                {
                    warnings.Add($"{shown} cannot be read: {exc.Message}");
                    continue;
                }
                var constants = CharacterEdits.Constants(tree).GroupBy(item => (item.Node, item.Kind, item.Name))
                    .ToDictionary(group => group.Key, group => group.First());
                var ops = new List<string>();
                foreach (var change in edit.Changes)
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
                    ops.Add($"{{ op: \"{change.Kind}\", node: {change.Node}, name: {Quote(change.Name)}, value: {Literal(value)} }}");
                }
                if (ops.Count == 0) continue;
                string id = "Forge" + Regex.Replace(tree.Name, "[^A-Za-z0-9]", "");
                body.Append($"const tree{number} = tree({{\n  id: {Quote(id + number)},\n  from: {Quote(edit.Tree)},\n  patch: [\n    ")
                    .Append(string.Join(",\n    ", ops)).Append(",\n  ],\n});\n");
                if (!slots.TryGetValue(slot.Component, out var paths)) slots[slot.Component] = paths = new(StringComparer.Ordinal);
                paths[slot.Path] = $"tree{number}";
                number++;
            }
            if (slots.Count == 0) continue;
            body.Append($"changeActor({{\n  actor: {Quote(actor)},\n  components: {{\n");
            foreach (var (component, paths) in slots)
                body.Append($"    {component}: {{ {string.Join(", ", paths.Select(pair => $"{Quote(pair.Key)}: {pair.Value}"))} }},\n");
            body.Append("  },\n});\n\n");
        }
        return body.Length == 0 ? null
            : "// Written by Ocarina Forge from the files of mod/characters.\nimport { changeActor, tree } from \"longshot/content\";\n\n"
                + body;
    }

    static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    static string Literal(object? value) => value switch
    {
        bool flag => flag ? "true" : "false",
        float[] vector => "[" + string.Join(", ", vector.Select(part => part.ToString("R", CultureInfo.InvariantCulture))) + "]",
        float number => number.ToString("R", CultureInfo.InvariantCulture),
        string text => Quote(text),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null",
    };
}
