using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OcarinaForge.Project;

/// <summary>Which of the game's two kinds of quest one is. The words are those of its file.</summary>
public enum QuestKind { Side, Main }

/// <summary>One step of a quest, as Threads of Time shows it while the quest is at it.</summary>
public sealed class QuestStep
{
    /// <summary>What conversations, scripts and the save know it by. Made of its text once, and then it stays. Empty until the text is written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string Id { get; set; } = "";
    /// <summary>What has happened so far.</summary>
    public string Text { get; set; } = "";
    /// <summary>What Link is to do now.</summary>
    public string Next { get; set; } = "";
}

/// <summary>
/// A quest of the author's own: a title, steps in their order, and what the log says at the end. This is the file
/// <c>mod/quests/&lt;id&gt;.json</c>; <see cref="OwnQuests"/> reads and writes it.
/// </summary>
public sealed class OwnQuest
{
    public const int Newest = 1;

    public int Format { get; set; } = Newest;

    /// <summary>
    /// Its name in the game (<see cref="OwnQuests.Key"/>), given once: saves and maps go by it, and the file may be renamed.
    /// </summary>
    public string? Key { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public QuestKind Kind { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string Title { get; set; } = "";
    /// <summary>It is at its first step as soon as Link can play, in a new game and in one that was begun without it.</summary>
    public bool FromStart { get; set; }
    /// <summary>Threads of Time opens to the player with the quest, where the story has not opened it yet.</summary>
    public bool OpensLog { get; set; }
    public List<QuestStep> Steps { get; set; } = [];
    /// <summary>What the log says once it is done.</summary>
    public string End { get; set; } = "";

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>What a new quest begins as: one step, so that it can be tried at once.</summary>
    public static OwnQuest New(string title) => new()
    {
        Title = title, End = "It is done.",
        Steps = [new QuestStep { Id = "Begin", Text = "Somebody asked you for help.", Next = "Find out what is wrong." }],
    };

    public string Write() => JsonSerializer.Serialize(this, Json).Replace("\r\n", "\n") + "\n";

    /// <param name="shown">The file as its reader knows it, for the words of an error.</param>
    /// <exception cref="InvalidOperationException">It is not a quest this Forge can read.</exception>
    public static OwnQuest Read(string text, string shown)
    {
        OwnQuest? quest;
        text = GodotJson.Whole(text);
        try
        {
            using (var document = JsonDocument.Parse(text))
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("format", out var format)
                    && format.TryGetInt32(out int number) && number > Newest)
                    throw new InvalidOperationException($"{shown} was written by a newer Forge (format {number}).");
            quest = JsonSerializer.Deserialize<OwnQuest>(text, Json);
        }
        catch (JsonException ex) { throw new InvalidOperationException($"{shown} could not be read: {ex.Message}"); }
        if (quest?.Steps is null) throw new InvalidOperationException($"{shown} is not a quest.");
        if (quest.Steps.Any(step => step is null)) throw new InvalidOperationException($"{shown} has an empty step.");
        // (a file made by hand may have null for a text)
        quest.Title ??= "";
        quest.End ??= "";
        foreach (var step in quest.Steps) { step.Id ??= ""; step.Text ??= ""; step.Next ??= ""; }
        return quest;
    }

    /// <summary>The ids of its steps, in their order, without those that have none yet.</summary>
    [JsonIgnore]
    public List<string> StepIds => [.. Steps.Select(step => step.Id).Where(id => id.Length > 0)];

    /// <summary>Puts a new step behind another, or at the start for -1. It has no id until its text is written (<see cref="SetText"/>).</summary>
    public QuestStep Add(int after)
    {
        var step = new QuestStep();
        Steps.Insert(Math.Clamp(after + 1, 0, Steps.Count), step);
        return step;
    }

    /// <summary>Moves a step up or down. False where it is at the end already.</summary>
    public bool Move(int at, int by)
    {
        int to = at + by;
        if (at < 0 || at >= Steps.Count || to < 0 || to >= Steps.Count) return false;
        (Steps[at], Steps[to]) = (Steps[to], Steps[at]);
        return true;
    }

    /// <summary>Writes what a step says. The first text it gets names it.</summary>
    public void SetText(int at, string text)
    {
        Steps[at].Text = text;
        if (Steps[at].Id.Length == 0 && text.Trim().Length > 0) Steps[at].Id = NewId(text);
    }

    /// <summary>An id made of the first words of a text, as many as go into one, that no step of the quest has.</summary>
    string NewId(string text)
    {
        string name = "";
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(5))
        {
            string more = OwnIds.New(name + " " + word, "Step", _ => false);
            if (name.Length > 0 && (name + word).Count(char.IsAsciiLetterOrDigit) > OwnIds.Longest) break;
            name = more;
        }
        return OwnIds.New(name, "Step", id => OwnQuests.Reserved.Contains(id) || Steps.Any(step => step.Id == id));
    }
}
