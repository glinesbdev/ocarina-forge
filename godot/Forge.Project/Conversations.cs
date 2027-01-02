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

    /// <summary>What <see cref="Steps"/> cannot hold: steps of every kind, and at more places. The first at a place whose flag fits is the one that happens.</summary>
    public IReadOnlyList<PlacedSteps> Talks { get; init; } = [];

    /// <summary>Texts of the game's steps that are another there alone.</summary>
    public IReadOnlyList<OwnWords> Here { get; init; } = [];

    /// <summary>What the game's steps do with other values.</summary>
    public IReadOnlyList<ChangedValues> Values { get; init; } = [];

    public bool IsEmpty => Steps.Count + Texts.Count + Talks.Count + Here.Count + Values.Count == 0;

    /// <summary>It has nothing that came after the first form of the file.</summary>
    public bool IsPlain => Talks.Count + Here.Count + Values.Count == 0;

    public IReadOnlyList<ConversationChange> At(string step) =>
        Steps.FirstOrDefault(item => item.Step == step)?.Changes ?? [];

    public TextChange? TextAt(string step) => Texts.FirstOrDefault(item => item.Step == step);

    /// <summary>The names of the steps with a change of any kind.</summary>
    public IEnumerable<string> Changed => Steps.Select(item => item.Step).Concat(Texts.Select(item => item.Step))
        .Concat(Talks.Where(item => item.At.Kind != TalkAt.Entry).Select(item => item.At.Name)).Concat(Here.Select(item => item.Step)).Concat(Values.Select(item => item.Step)).Distinct();
}

/// <summary>The kinds of places in a conversation of the game's where steps can be put.</summary>
public enum TalkAt
{
    /// <summary>Before a step, however Link comes there.</summary>
    Step,
    /// <summary>At the head of one way of a question or a check, for that way alone.</summary>
    Way,
    /// <summary>At the start of an entry point.</summary>
    Entry,
}

/// <param name="Name">The step, the question whose way it is, or the entry point.</param>
/// <param name="Answer">For a way: the answer it is for, from 0.</param>
public sealed record TalkSpot(TalkAt Kind, string Name, int Answer = 0);

/// <summary>Steps of the author's own at one place.</summary>
/// <param name="When">They happen only while the flag has this value.</param>
public sealed record PlacedSteps(TalkSpot At, FlagValue? When, ConversationThen After, List<TalkStep> Steps);

/// <summary>What a step of the game's says and asks in place of its own text. Null is what is left as the game has it.</summary>
public sealed record OwnWords(string Step, string? Text, IReadOnlyList<string?> Answers);

/// <summary>New values for what a step of the game's has, each a bool, int, float or string.</summary>
public sealed record ChangedValues(string Step, IReadOnlyList<FlowParameter> Values);

public static class Conversations
{
    public const string Folder = "flows", Suffix = ".edit.json";

    public static string File(string projectDir, string flow) =>
        Path.Combine(ModOverlay.Path(projectDir), Folder, flow + Suffix);

    /// <summary>The file as a message names it.</summary>
    public static string Shown(string flow) => $"{ModOverlay.Folder}/{Folder}/{flow}{Suffix}";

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
        var none = new ConversationEdit(flow, []);
        if (!ValidName(flow)) return (none, [$"{flow} is not a flow's name."]);
        string path = File(projectDir, flow);
        if (!System.IO.File.Exists(path)) return (none, []);
        try { return Read(flow, System.IO.File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (none, [$"{ModOverlay.Folder}/{Folder}/{flow}{Suffix}: it could not be read. {ex.Message}"]);
        }
    }

    /// <summary>The same from the text of a file. No text is no changes.</summary>
    public static (ConversationEdit Edit, List<string> Problems) Read(string flow, ReadOnlyMemory<byte> data)
    {
        var steps = new List<ConversationStep>();
        var problems = new List<string>();
        var edit = new ConversationEdit(flow, steps);
        if (data.Length == 0) return (edit, problems);
        string shown = $"{ModOverlay.Folder}/{Folder}/{flow}{Suffix}";
        try
        {
            using var document = JsonDocument.Parse(data,
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            if (!Keys(root, "steps", "texts", "talks", "here", "values") || !root.TryGetProperty("steps", out var list)
                || list.ValueKind != JsonValueKind.Array)
                return (edit, [$"{shown}: it is not an object with a list of \"steps\" and, if any, lists of \"texts\", \"talks\", \"here\" and \"values\"."]);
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
            edit = edit with { Talks = Talks(), Here = Here(), Values = Values() };
            OwnTalk.Number([.. OwnTalk.Every(edit.Talks.SelectMany(item => item.Steps))]);

            List<JsonElement> Rows(string key)
            {
                if (!root.TryGetProperty(key, out var rows)) return [];
                if (rows.ValueKind == JsonValueKind.Array) return [.. rows.EnumerateArray()];
                problems.Add($"{shown}: \"{key}\" is a list.");
                return [];
            }

            List<PlacedSteps> Talks()
            {
                var read = new List<PlacedSteps>();
                var bad = new HashSet<TalkSpot>();
                foreach (var item in Rows("talks"))
                {
                    if (Keys(item, "step", "answer", "entry", "when", "after", "steps") && Spot(item) is { } at)
                    {
                        FlagValue? when = null;
                        ConversationThen? after = Text(item, "after") switch { "before" => ConversationThen.Before, "instead" => ConversationThen.Instead, "end" => ConversationThen.End, _ => null };
                        if (after is not null && (!item.TryGetProperty("when", out var given) || (when = Flag(given, unset: true)) is not null)
                            && item.TryGetProperty("steps", out var its) && OwnTalk.StepsOf(its) is { } own)
                        {
                            read.Add(new PlacedSteps(at, when, after.Value, own));
                            continue;
                        }
                        bad.Add(at);
                    }
                    problems.Add($"{shown}: one of the \"talks\" is left out. It has a \"step\" (and an \"answer\" for one way of it) or an \"entry\", an \"after\" (before, instead or end), "
                        + "\"steps\" as a conversation of your own has them, and, if any, a \"when\" (a \"flag\" and \"on\").");
                }
                // (with one of them missing, the others at its place would happen at other times than meant)
                return [.. read.Where(item => !bad.Contains(item.At))];
            }

            List<OwnWords> Here()
            {
                var read = new List<OwnWords>();
                foreach (var item in Rows("here"))
                {
                    var answers = new List<string?>();
                    bool fine = Keys(item, "step", "text", "answers");
                    if (fine && item.TryGetProperty("answers", out var all))
                    {
                        fine = all.ValueKind == JsonValueKind.Array && all.EnumerateArray().All(answer => answer.ValueKind is JsonValueKind.String or JsonValueKind.Null);
                        if (fine) answers.AddRange(all.EnumerateArray().Select(answer => answer.GetString()));
                    }
                    if (!fine || Text(item, "step") is not { Length: > 0 } at || item.TryGetProperty("text", out _) && Text(item, "text") is null)
                        problems.Add($"{shown}: one of \"here\" is left out. It has a \"step\" and a \"text\", or a list of \"answers\" with null for each that is the game's.");
                    else if (read.Any(held => held.Step == at)) problems.Add($"{shown}: {at} is twice in \"here\", and the second is left out.");
                    else read.Add(new OwnWords(at, Text(item, "text"), answers));
                }
                return read;
            }

            List<ChangedValues> Values()
            {
                var read = new List<ChangedValues>();
                foreach (var item in Rows("values"))
                {
                    if (!Keys(item, "step", "set") || Text(item, "step") is not { Length: > 0 } at || !item.TryGetProperty("set", out var set) || set.ValueKind != JsonValueKind.Object
                        || set.EnumerateObject().Select(one => (one.Name, Value: Plain(one.Value))).ToList() is not { Count: > 0 } list || list.Any(one => one.Value is null))
                        problems.Add($"{shown}: one of the \"values\" is left out. It has a \"step\" and a \"set\" with the values by their names, each true or false, a number or a text.");
                    else if (read.Any(held => held.Step == at)) problems.Add($"{shown}: {at} is twice in \"values\", and the second is left out.");
                    else read.Add(new ChangedValues(at, [.. list.Select(one => new FlowParameter(one.Name, one.Value!))]));
                }
                return read;
            }
        }
        catch (JsonException ex)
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
        return Write(projectDir, edit with { Steps = steps });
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
        return Write(projectDir, edit with { Texts = texts });
    }

    /// <summary>Writes all changes of a flow as a text, and the script that keeps their first times in the save.</summary>
    public static void Save(string projectDir, string flow, string text)
    {
        // Writing the file would lose what could not be read.
        if (Read(projectDir, flow).Problems is { Count: > 0 } problems) throw new InvalidOperationException($"Correct the file first. {string.Join(" ", problems)}");
        Put(projectDir, flow, text);
        OwnTalkScript.Refresh(projectDir);
    }

    static ConversationEdit Write(string projectDir, ConversationEdit edit)
    {
        Put(projectDir, edit.Flow, Json(edit));
        return edit;
    }

    /// <summary>Writes the file of a flow's changes as a text, or with an empty one takes it away.</summary>
    public static void Put(string projectDir, string flow, string text)
    {
        string path = File(projectDir, flow);
        if (text.Length == 0)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            return;
        }
        ModOverlay.Create(projectDir);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        RunJournal.Writing(path);
        System.IO.File.WriteAllText(path, text);
    }

    /// <summary>The text of the file, or none when nothing is changed.</summary>
    public static string Json(ConversationEdit edit)
    {
        if (edit.IsEmpty) return "";
        var list = new JsonArray();
        foreach (var held in edit.Steps)
        {
            var written = new JsonArray();
            foreach (var change in held.Changes) written.Add(Json(change));
            list.Add(new JsonObject { ["step"] = held.Step, ["changes"] = written });
        }
        var root = new JsonObject { ["steps"] = list };
        Rows("texts", edit.Texts, item => new JsonObject { ["step"] = item.Step, ["file"] = item.File, ["label"] = item.Label, ["text"] = item.Text });
        Rows("talks", edit.Talks, item =>
        {
            var row = new JsonObject { [item.At.Kind == TalkAt.Entry ? "entry" : "step"] = item.At.Name };
            if (item.At.Kind == TalkAt.Way) row["answer"] = item.At.Answer;
            if (item.When is { } when) row["when"] = Json(when);
            row["after"] = item.After.ToString().ToLowerInvariant();
            row["steps"] = OwnTalk.NodeOf(item.Steps);
            return row;
        });
        Rows("here", edit.Here, item =>
        {
            var row = new JsonObject { ["step"] = item.Step };
            if (item.Text is not null) row["text"] = item.Text;
            if (item.Answers.Any(answer => answer is not null)) row["answers"] = new JsonArray([.. item.Answers.Select(answer => (JsonNode?)answer)]);
            return row;
        });
        Rows("values", edit.Values, item => new JsonObject
        {
            ["step"] = item.Step, ["set"] = new JsonObject(item.Values.Select(one => KeyValuePair.Create(one.Name, FlowPatching.Value(one.Value)))),
        });
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";

        void Rows<T>(string key, IReadOnlyList<T> items, Func<T, JsonObject> row)
        {
            if (items.Count > 0) root[key] = new JsonArray([.. items.Select(item => (JsonNode?)row(item))]);
        }
    }

    static TalkSpot? Spot(JsonElement item)
    {
        bool way = item.TryGetProperty("answer", out var answer);
        if (Text(item, "entry") is { Length: > 0 } entry) return way || item.TryGetProperty("step", out _) ? null : new TalkSpot(TalkAt.Entry, entry);
        if (Text(item, "step") is not { Length: > 0 } step || item.TryGetProperty("entry", out _)) return null;
        return !way ? new TalkSpot(TalkAt.Step, step) : answer.ValueKind == JsonValueKind.Number && answer.TryGetInt32(out int at) && at >= 0 ? new TalkSpot(TalkAt.Way, step, at) : null;
    }

    /// <summary>A value as a step has one. A number with a fraction, even of 0, is no whole one, as Longshot reads them.</summary>
    static object? Plain(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.GetRawText().IndexOfAny(['.', 'e', 'E']) < 0 => value.TryGetInt32(out int whole) ? whole : null,
        JsonValueKind.Number => value.TryGetSingle(out float number) && float.IsFinite(number) ? number : null,
        _ => null,
    };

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

    /// <param name="unset">The author may not have chosen it yet.</param>
    static FlagValue? Flag(JsonElement item, bool unset = false)
    {
        if (!Keys(item, "flag", "on") || Text(item, "flag") is not { } name || name.Length == 0 && !unset) return null;
        if (!item.TryGetProperty("on", out var on)) return new FlagValue(name);
        return on.ValueKind is JsonValueKind.True or JsonValueKind.False ? new FlagValue(name, on.GetBoolean()) : null;
    }

    static bool Keys(JsonElement item, params string[] keys) => item.ValueKind == JsonValueKind.Object
        && item.EnumerateObject().All(property => keys.Contains(property.Name));

    static string? Text(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
