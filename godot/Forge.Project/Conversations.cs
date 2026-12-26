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
/// <param name="Balloon">The line is a text balloon over the character's head, not spoken dialog.</param>
public sealed record ConversationChange(string Say = "", FlagValue? When = null, IReadOnlyList<FlagValue>? Set = null,
    ConversationThen Then = ConversationThen.Instead, bool Balloon = false)
{
    public IReadOnlyList<FlagValue> Set { get; init; } = Set ?? [];
}

/// <summary>The changes at one step. The first whose flag fits is the one that happens.</summary>
public sealed record ConversationStep(string Step, IReadOnlyList<ConversationChange> Changes);

/// <summary>
/// The game's own text at a step, written over: the line a character says there, or the line Navi's balloon plays. The
/// message file and label are the game's, the text the user's.
/// </summary>
/// <param name="File">The message file without its extension, as in <c>EventFlowMsg/NaviChat</c>.</param>
public sealed record TextChange(string Step, string File, string Label, string Text);

/// <summary>
/// The changes to one of the game's conversations, in <c>mod/flows/&lt;flow&gt;.edit.json</c>. The file names the flow's
/// steps and holds the user's own lines, nothing of the game's.
/// </summary>
/// <param name="Texts">Game texts the user wrote over, one for each step at most.</param>
public sealed record ConversationEdit(string Flow, IReadOnlyList<ConversationStep> Steps,
    IReadOnlyList<TextChange>? Texts = null)
{
    public IReadOnlyList<TextChange> Texts { get; init; } = Texts ?? [];

    public IReadOnlyList<ConversationChange> At(string step) =>
        Steps.FirstOrDefault(item => item.Step == step)?.Changes ?? [];

    public TextChange? TextAt(string step) => Texts.FirstOrDefault(item => item.Step == step);

    /// <summary>The names of the steps with a change of any kind.</summary>
    public IEnumerable<string> Changed => Steps.Select(item => item.Step).Concat(Texts.Select(item => item.Step)).Distinct();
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
            if (!Keys(root, "steps", "texts") || !root.TryGetProperty("steps", out var list)
                || list.ValueKind != JsonValueKind.Array)
                return (edit, [$"{shown}: it is not an object with a list of \"steps\" and, if any, a list of \"texts\"."]);
            var texts = new List<TextChange>();
            edit = edit with { Texts = texts };
            if (root.TryGetProperty("texts", out var written))
            {
                if (written.ValueKind != JsonValueKind.Array)
                    problems.Add($"{shown}: \"texts\" is a list.");
                else
                    foreach (var item in written.EnumerateArray())
                    {
                        if (!Keys(item, "step", "file", "label", "text") || Text(item, "step") is not { Length: > 0 } at
                            || Text(item, "file") is not { Length: > 0 } file
                            || Text(item, "label") is not { Length: > 0 } label || Text(item, "text") is not { } text)
                            problems.Add($"{shown}: a text is left out. It has a \"step\", a \"file\", a \"label\", and a \"text\".");
                        else if (texts.Any(held => held.Step == at))
                            problems.Add($"{shown}: {at} has two texts, and the second is left out.");
                        else texts.Add(new TextChange(at, file, label, text));
                    }
            }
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
                    problems.Add($"{shown}: {step} is left out. A change has \"say\", \"balloon\", \"when\" (a \"flag\" and "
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
        return Write(projectDir, flow, steps, edit.Texts);
    }

    /// <summary>
    /// Writes the game's text at a step over, or with null takes it back. The message file and label are the game's; a
    /// file left with nothing in it is deleted.
    /// </summary>
    public static ConversationEdit PutText(string projectDir, string flow, string step, TextChange? change)
    {
        var (edit, problems) = Read(projectDir, flow);
        if (problems.Count > 0)
            throw new InvalidOperationException($"Correct the file first. {string.Join(" ", problems)}");
        var texts = edit.Texts.Where(item => item.Step != step).ToList();
        if (change is not null) texts.Add(change with { Step = step });
        return Write(projectDir, flow, edit.Steps, texts);
    }

    static ConversationEdit Write(string projectDir, string flow, IReadOnlyList<ConversationStep> steps,
        IReadOnlyList<TextChange> texts)
    {
        string path = File(projectDir, flow);
        if (steps.Count == 0 && texts.Count == 0)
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
        var root = new JsonObject { ["steps"] = list };
        if (texts.Count > 0)
            root["texts"] = new JsonArray(texts.Select(item => (JsonNode?)new JsonObject
            {
                ["step"] = item.Step, ["file"] = item.File, ["label"] = item.Label, ["text"] = item.Text,
            }).ToArray());
        RunJournal.Writing(path);
        System.IO.File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n");
        return new ConversationEdit(flow, steps, texts);
    }

    static JsonObject Json(ConversationChange change)
    {
        var item = new JsonObject();
        if (change.When is { } when) item["when"] = Json(when);
        if (change.Say.Length > 0) item["say"] = change.Say;
        if (change.Balloon) item["balloon"] = true;
        if (change.Set.Count > 0) item["set"] = new JsonArray(change.Set.Select(value => (JsonNode?)Json(value)).ToArray());
        item["then"] = change.Then.ToString().ToLowerInvariant();
        return item;
    }

    static JsonObject Json(FlagValue value) => new() { ["flag"] = value.Flag, ["on"] = value.On };

    static ConversationChange? Change(JsonElement item)
    {
        if (!Keys(item, "say", "balloon", "when", "set", "then")) return null;
        bool balloon = false;
        if (item.TryGetProperty("balloon", out var shown))
        {
            if (shown.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            balloon = shown.GetBoolean();
        }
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
        return new ConversationChange(say, when, set, then, balloon);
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
