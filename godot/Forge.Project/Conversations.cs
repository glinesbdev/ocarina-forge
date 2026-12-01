using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>Where a conversation goes after a change's own line and flags.</summary>
public enum ConversationThen
{
    /// <summary>It goes on without the game's step.</summary>
    Instead,
    /// <summary>The game's step runs next.</summary>
    Before,
    /// <summary>It ends.</summary>
    End,
}

/// <summary>An on/off flag and the value a conversation checks it for, or sets it to.</summary>
public sealed record FlagValue(string Flag, bool On = true);

/// <summary>Something a conversation does when it reaches a step of the game's.</summary>
/// <param name="Say">A line to say, as the user wrote it, or empty. A blank line starts a new box.</param>
/// <param name="When">The change happens only while the flag has this value. Null: it always happens.</param>
/// <param name="Set">Flags to set, after the line.</param>
public sealed record ConversationChange(string Say = "", FlagValue? When = null, IReadOnlyList<FlagValue>? Set = null,
    ConversationThen Then = ConversationThen.Instead)
{
    public IReadOnlyList<FlagValue> Set { get; init; } = Set ?? [];
}

/// <summary>The changes at one step. The first whose flag fits is the one that happens.</summary>
public sealed record ConversationStep(string Step, IReadOnlyList<ConversationChange> Changes);

/// <summary>
/// The changes to one of the game's conversations, in <c>mod/flows/&lt;flow&gt;.edit.json</c>. The file names the flow's
/// steps and holds the user's own lines, nothing of the game's.
/// </summary>
public sealed record ConversationEdit(string Flow, IReadOnlyList<ConversationStep> Steps)
{
    public IReadOnlyList<ConversationChange> At(string step) =>
        Steps.FirstOrDefault(item => item.Step == step)?.Changes ?? [];
}

public static class Conversations
{
    public const string Folder = "flows", Suffix = ".edit.json";

    public static string File(string projectDir, string flow) =>
        Path.Combine(ModOverlay.Path(projectDir), Folder, flow + Suffix);

    /// <summary>The flows the project changes.</summary>
    public static List<string> Changed(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*" + Suffix)
            .Select(file => Path.GetFileName(file)[..^Suffix.Length])
            .Where(ValidName).Order(StringComparer.Ordinal).ToList();
    }

    public static bool ValidName(string flow) => Regex.IsMatch(flow, @"\A[A-Za-z0-9_\-]{1,120}\z");

    /// <summary>The flow's changes, with why parts of the file, or all of it, could not be read.</summary>
    public static (ConversationEdit Edit, List<string> Problems) Read(string projectDir, string flow)
    {
        var steps = new List<ConversationStep>();
        var problems = new List<string>();
        var edit = new ConversationEdit(flow, steps);
        if (!ValidName(flow)) return (edit, [$"{flow} is not a flow's name."]);
        string path = File(projectDir, flow);
        if (!System.IO.File.Exists(path)) return (edit, problems);
        string shown = $"{ModOverlay.Folder}/{Folder}/{flow}{Suffix}";
        try
        {
            using var document = JsonDocument.Parse(System.IO.File.ReadAllBytes(path),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            if (!Keys(root, "steps") || !root.TryGetProperty("steps", out var list)
                || list.ValueKind != JsonValueKind.Array)
                return (edit, [$"{shown}: it is not an object with one list, \"steps\"."]);
            foreach (var item in list.EnumerateArray())
            {
                string? step = Keys(item, "step", "changes") ? Text(item, "step") : null;
                if (step is null || !item.TryGetProperty("changes", out var changes)
                    || changes.ValueKind != JsonValueKind.Array)
                {
                    problems.Add($"{shown}: a step is left out. It has a \"step\" and a list of \"changes\".");
                    continue;
                }
                if (steps.Any(held => held.Step == step))
                {
                    problems.Add($"{shown}: {step} is listed twice, and the second list is left out.");
                    continue;
                }
                var read = changes.EnumerateArray().Select(Change).ToList();
                // With one of them missing, the others would happen at other times than meant.
                if (read.Any(change => change is null))
                    problems.Add($"{shown}: {step} is left out. A change has \"say\", \"when\" (a \"flag\" and "
                        + "\"on\"), \"set\" (a list of those), and \"then\" (instead, before, or end).");
                else if (read.Count > 0) steps.Add(new ConversationStep(step, read.OfType<ConversationChange>().ToList()));
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            problems.Add($"{shown}: it could not be read. {ex.Message}");
        }
        return (edit, problems);
    }

    /// <summary>
    /// Sets the changes at a step, in the order they are tried. With none, the step is the game's again, and a file
    /// left with no step is deleted.
    /// </summary>
    public static ConversationEdit Put(string projectDir, string flow, string step,
        IReadOnlyList<ConversationChange> changes)
    {
        var (edit, problems) = Read(projectDir, flow);
        // Writing the file back would lose what could not be read.
        if (problems.Count > 0)
            throw new InvalidOperationException($"Correct the file first. {string.Join(" ", problems)}");
        var steps = edit.Steps.ToList();
        int at = steps.FindIndex(item => item.Step == step);
        if (changes.Count == 0)
        {
            if (at >= 0) steps.RemoveAt(at);
        }
        else if (at >= 0) steps[at] = new ConversationStep(step, changes);
        else steps.Add(new ConversationStep(step, changes));

        string path = File(projectDir, flow);
        if (steps.Count == 0)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            return new ConversationEdit(flow, steps);
        }
        ModOverlay.Create(projectDir);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var list = new JsonArray();
        foreach (var held in steps)
        {
            var written = new JsonArray();
            foreach (var change in held.Changes) written.Add(Json(change));
            list.Add(new JsonObject { ["step"] = held.Step, ["changes"] = written });
        }
        RunJournal.Writing(path);
        System.IO.File.WriteAllText(path, new JsonObject { ["steps"] = list }.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n");
        return new ConversationEdit(flow, steps);
    }

    static JsonObject Json(ConversationChange change)
    {
        var item = new JsonObject();
        if (change.When is { } when) item["when"] = Json(when);
        if (change.Say.Length > 0) item["say"] = change.Say;
        if (change.Set.Count > 0) item["set"] = new JsonArray(change.Set.Select(value => (JsonNode?)Json(value)).ToArray());
        item["then"] = change.Then.ToString().ToLowerInvariant();
        return item;
    }

    static JsonObject Json(FlagValue value) => new() { ["flag"] = value.Flag, ["on"] = value.On };

    static ConversationChange? Change(JsonElement item)
    {
        if (!Keys(item, "say", "when", "set", "then")) return null;
        string say = "";
        if (item.TryGetProperty("say", out _))
        {
            if (Text(item, "say") is not { } line) return null;
            say = line;
        }
        FlagValue? when = null;
        if (item.TryGetProperty("when", out var given) && (when = Flag(given)) is null) return null;
        var set = new List<FlagValue>();
        if (item.TryGetProperty("set", out var list))
        {
            if (list.ValueKind != JsonValueKind.Array) return null;
            foreach (var entry in list.EnumerateArray())
            {
                if (Flag(entry) is not { } value) return null;
                set.Add(value);
            }
        }
        var then = ConversationThen.Instead;
        if (item.TryGetProperty("then", out _))
        {
            switch (Text(item, "then"))
            {
                case "instead": break;
                case "before": then = ConversationThen.Before; break;
                case "end": then = ConversationThen.End; break;
                default: return null;
            }
        }
        return new ConversationChange(say, when, set, then);
    }

    static FlagValue? Flag(JsonElement item)
    {
        if (!Keys(item, "flag", "on") || Text(item, "flag") is not { Length: > 0 } name) return null;
        if (!item.TryGetProperty("on", out var on)) return new FlagValue(name);
        return on.ValueKind is JsonValueKind.True or JsonValueKind.False ? new FlagValue(name, on.GetBoolean()) : null;
    }

    static bool Keys(JsonElement item, params string[] keys) => item.ValueKind == JsonValueKind.Object
        && item.EnumerateObject().All(property => keys.Contains(property.Name));

    static string? Text(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
