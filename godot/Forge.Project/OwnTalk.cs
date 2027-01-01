using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a step of an own conversation does. The words are those of its file.</summary>
public enum TalkDo
{
    /// <summary>Somebody says something.</summary>
    Say,
    /// <summary>Somebody asks Link something, and each answer has steps of its own.</summary>
    Ask,
    /// <summary>One way when a flag is on, another when it is off. Or by something else that is so or not (<see cref="TalkStep.By"/>).</summary>
    If,
    /// <summary>One way the first time Link comes here, another every time after that. Forge keeps the flag for it.</summary>
    Once,
    /// <summary>Turns one of the mod's flags on or off, or sets a number flag.</summary>
    Set,
    /// <summary>Gives Link an item, as the game's characters do.</summary>
    Give,
    /// <summary>Ends the conversation and plays one of the mod's cutscenes.</summary>
    Cutscene,
    /// <summary>Goes on at another step.</summary>
    Goto,
    End,
    /// <summary>Moves one of the mod's quests on to a step, or ends it.</summary>
    Quest,
    /// <summary>Gives Link rupees, or takes some.</summary>
    Rupees,
    /// <summary>A short line over the character's head. Only in a conversation of the game's.</summary>
    Balloon,
    /// <summary>What was put into a conversation of the game's at one place (<see cref="GameTalkEdit"/>). No file has it as a step.</summary>
    Yours,
}

/// <summary>What <see cref="TalkDo.If"/> goes by.</summary>
public enum TalkBy { Flag, Quest, Hour, Number, Rupees, Item, Age }

/// <summary>How a number flag is to another number. The words are those of the file.</summary>
public enum TalkThan { Equal, Less, More }

/// <summary>Where a quest is, as a conversation asks for it. The words are those of its file.</summary>
public enum QuestWhen { At, Before, After, NotStarted, Done }

/// <summary>An answer Link can give, and what comes of it. After that the conversation goes on behind the question.</summary>
public sealed class TalkAnswer
{
    public string Text { get; set; } = "";
    public List<TalkStep> Steps { get; set; } = [];
}

/// <summary>One step. What its kind (<see cref="Do"/>) has no use for is empty, and not in the file.</summary>
public sealed class TalkStep
{
    /// <summary>Its number, which stays with it: another step goes to it by this, and a first time is remembered by it.</summary>
    public int Id { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public TalkDo Do { get; set; }

    /// <summary>What is said or asked. An empty line begins a new text box.</summary>
    public string? Text { get; set; }
    /// <summary>Who says it: a name, or one of the game's actors. Null for whoever Link talks to.</summary>
    public string? Speaker { get; set; }
    public List<TalkAnswer>? Answers { get; set; }

    /// <summary>The flag that is looked at, or turned on or off.</summary>
    public string? Flag { get; set; }
    /// <summary>For <see cref="TalkDo.Set"/>, whether it turns the flag off. For <see cref="TalkDo.If"/>, whether "then" is for a flag that is off.</summary>
    public bool Off { get; set; }
    /// <summary>The steps when the flag is as asked, or for the first time.</summary>
    public List<TalkStep>? Then { get; set; }
    /// <summary>The steps when it is not, or for every time after the first.</summary>
    public List<TalkStep>? Else { get; set; }

    /// <summary>The quest that is moved on, or looked at in place of a flag, by its id (<see cref="OwnQuests"/>).</summary>
    public string? Quest { get; set; }
    /// <summary>The step of the quest. For <see cref="TalkDo.Quest"/>, null is its end.</summary>
    public string? Step { get; set; }
    /// <summary>For <see cref="TalkDo.If"/> with a quest: where that is.</summary>
    public QuestWhen When { get; set; }

    /// <summary>For <see cref="TalkDo.If"/>, in place of a flag: from this full hour of the game's day, 0 to 23, until <see cref="Until"/>, which can be the next morning.</summary>
    public int? From { get; set; }
    public int? Until { get; set; }

    /// <summary>The number a number flag is compared with (<see cref="Than"/>), or set to.</summary>
    public int? Number { get; set; }
    public TalkThan Than { get; set; }
    /// <summary>For <see cref="TalkDo.Set"/>: the number is added to the flag's.</summary>
    public bool Add { get; set; }
    /// <summary>For <see cref="TalkDo.Rupees"/> how many he gets, below 0 to take them. For <see cref="TalkDo.If"/>, whether he has as many.</summary>
    public int? Rupees { get; set; }
    /// <summary>For <see cref="TalkDo.If"/>: "then" is for Link as a child, "else" for the grown-up.</summary>
    public bool Young { get; set; }

    /// <summary>What is given, or looked for in Link's bag: one of the game's items, or one of the mod's own (<see cref="OwnItems.Named"/>).</summary>
    public string? Item { get; set; }
    public string? Cutscene { get; set; }
    /// <summary>The step to go on at.</summary>
    public int? To { get; set; }
    /// <summary>In a conversation of the game's: the step of the game's to go on at, by its name.</summary>
    public string? At { get; set; }

    /// <summary>For <see cref="TalkDo.Yours"/>: where it is, when it happens and what comes after it.</summary>
    [JsonIgnore]
    public TalkPart? Part { get; set; }

    [JsonIgnore]
    public TalkBy By => Quest is not null ? TalkBy.Quest : From is not null || Until is not null ? TalkBy.Hour : Rupees is not null ? TalkBy.Rupees
        : Item is not null ? TalkBy.Item : Young ? TalkBy.Age : Number is not null ? TalkBy.Number : TalkBy.Flag;

    /// <summary>The ways on from here, each with steps of its own, by what the editor calls it. Empty for a step with one way on.</summary>
    [JsonIgnore]
    public List<(string Label, List<TalkStep> Steps)> Lanes => Do switch
    {
        TalkDo.Ask => [.. (Answers ??= []).Select(answer => (answer.Text, answer.Steps))],
        TalkDo.If when By is TalkBy.Quest or TalkBy.Hour or TalkBy.Number => [("It is", Then ??= []), ("It is not", Else ??= [])],
        TalkDo.If when By is TalkBy.Rupees or TalkBy.Item => [("He has", Then ??= []), ("He has not", Else ??= [])],
        TalkDo.If when By is TalkBy.Age => [("As a child", Then ??= []), ("As a grown-up", Else ??= [])],
        TalkDo.If => [(Off ? "It is off" : "It is on", Then ??= []), (Off ? "It is on" : "It is off", Else ??= [])],
        TalkDo.Once => [("The first time", Then ??= []), ("After that", Else ??= [])],
        TalkDo.Yours => [("Yours", Then ??= [])],
        _ => [],
    };

    /// <summary>Nothing comes after it in its own list.</summary>
    [JsonIgnore]
    public bool Leaves => Do is TalkDo.End or TalkDo.Goto or TalkDo.Cutscene;
}

/// <summary>
/// A conversation of the author's own: a list of steps, some of which split into ways with lists of their own. This is the
/// file <c>mod/talks/&lt;id&gt;.json</c>; <see cref="OwnTalks"/> reads and writes it.
/// </summary>
public class OwnTalk
{
    public const int Newest = 1;

    public int Format { get; set; } = Newest;
    /// <summary>Who says the lines that name nobody, when nobody was talked to: when it starts by itself.</summary>
    public string? Speaker { get; set; }
    /// <summary>The maps it can start in by itself, as the game names them.</summary>
    public List<string>? Maps { get; set; }
    /// <summary>The game's characters who say it in place of their own.</summary>
    public List<string>? Characters { get; set; }
    public List<TalkStep> Steps { get; set; } = [];

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>What a new conversation begins as.</summary>
    public static OwnTalk New() => new() { Steps = [new TalkStep { Id = 1, Do = TalkDo.Say, Text = "Hello there!" }] };

    /// <summary>The text of its file.</summary>
    public virtual string Write() => JsonSerializer.Serialize(this, Json).Replace("\r\n", "\n") + "\n";

    /// <summary>The same conversation apart from this one, to change.</summary>
    public virtual OwnTalk Copy() => Read(Write(), "");

    /// <summary>What a change left that means nothing is taken out.</summary>
    public virtual void Tidy() { }

    /// <summary>A step on its own as text, for the clipboard; its steps are in it.</summary>
    public static string Write(TalkStep step) => JsonSerializer.Serialize(step, Json);

    /// <summary>The step a text holds, or null for any other text.</summary>
    public static TalkStep? StepOf(string text)
    {
        if (!text.TrimStart().StartsWith('{')) return null;
        try { return JsonSerializer.Deserialize<TalkStep>(text, Json) is { Id: > 0 } step && Whole([step]) ? step : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>Steps apart from the given ones, with the same numbers.</summary>
    internal static List<TalkStep> Copied(List<TalkStep> steps) => JsonSerializer.Deserialize<List<TalkStep>>(JsonSerializer.Serialize(steps, Json), Json)!;

    /// <summary>The steps a file of another kind has, or null when it has none that can be used.</summary>
    internal static List<TalkStep>? StepsOf(JsonElement list)
    {
        try { return list.Deserialize<List<TalkStep>>(Json) is { } steps && Whole(steps) ? steps : null; }
        catch (JsonException) { return null; }
    }

    internal static JsonNode? NodeOf(List<TalkStep> steps) => JsonSerializer.SerializeToNode(steps, Json);

    /// <param name="shown">The file as its reader knows it, for the words of an error.</param>
    /// <exception cref="InvalidOperationException">It is not a conversation this Forge can read.</exception>
    public static OwnTalk Read(string text, string shown)
    {
        OwnTalk? talk;
        text = GodotJson.Whole(text);
        try
        {
            using (var document = JsonDocument.Parse(text))
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("format", out var format)
                    && format.TryGetInt32(out int number) && number > Newest)
                    throw new InvalidOperationException($"{shown} was written by a newer Forge (format {number}).");
            talk = JsonSerializer.Deserialize<OwnTalk>(text, Json);
        }
        catch (JsonException ex) { throw new InvalidOperationException($"{shown} could not be read: {ex.Message}"); }
        if (talk?.Steps is null) throw new InvalidOperationException($"{shown} is not a conversation.");
        if (!Whole(talk.Steps)) throw new InvalidOperationException($"{shown} has an empty step.");
        Number([.. talk.All()]);
        return talk;
    }

    /// <summary>Whether every step is there, and is one a file can have.</summary>
    static bool Whole(List<TalkStep> steps) => !AllOf(steps).Any(step => step is null or { Do: TalkDo.Yours } || step.Answers?.Any(answer => answer?.Steps is null) == true);

    /// <summary>A file made by hand may have no numbers, or one twice.</summary>
    internal static void Number(List<TalkStep> all)
    {
        var seen = new HashSet<int>();
        int next = all.Count == 0 ? 1 : Math.Max(0, all.Max(step => step.Id)) + 1;
        foreach (var step in all)
            if (step.Id <= 0 || !seen.Add(step.Id)) step.Id = next++;
    }

    /// <summary>Every step in the order they are read in, those of a step's ways right after it.</summary>
    public IEnumerable<TalkStep> All() => AllOf(Steps);

    /// <summary>The same for the steps of a list.</summary>
    public static IEnumerable<TalkStep> Every(IEnumerable<TalkStep> steps) => AllOf(steps);

    static IEnumerable<TalkStep> AllOf(IEnumerable<TalkStep> steps)
    {
        foreach (var step in steps)
        {
            yield return step;
            // (an answer that is not there is said by whoever reads the file)
            if (step is null || step.Answers?.Contains(null!) == true) continue;
            foreach (var (_, lane) in step.Lanes)
                foreach (var inner in AllOf(lane ?? [])) yield return inner;
        }
    }

    public TalkStep? Find(int id) => All().FirstOrDefault(step => step.Id == id);

    /// <summary>The list a step is in, and its place there.</summary>
    public (List<TalkStep> Steps, int At)? Where(int id) => WhereIn(Steps, id);

    static (List<TalkStep> Steps, int At)? WhereIn(List<TalkStep> steps, int id)
    {
        int at = steps.FindIndex(step => step.Id == id);
        if (at >= 0) return (steps, at);
        foreach (var step in steps)
            foreach (var (_, lane) in step.Lanes)
                if (WhereIn(lane, id) is { } found) return found;
        return null;
    }

    int NextId() => Math.Max(0, All().Select(step => step.Id).DefaultIfEmpty(0).Max()) + 1;

    /// <summary>A new step of a kind, as it begins: with something in it that works, where there is such a thing.</summary>
    public TalkStep Make(TalkDo kind)
    {
        int id = NextId();
        TalkStep Line(string text) => new() { Id = ++id, Do = TalkDo.Say, Text = text };
        var step = new TalkStep { Id = id, Do = kind };
        switch (kind)
        {
            case TalkDo.Say: step.Text = DialogEditing.NewLine; break;
            case TalkDo.Ask:
                step.Text = "What do you say?";
                step.Answers = [new TalkAnswer { Text = "Yes", Steps = [Line("Good!")] }, new TalkAnswer { Text = "No", Steps = [Line("Too bad.")] }];
                break;
            case TalkDo.Once:
                step.Then = [Line("We have not met before.")];
                step.Else = [Line("You again?")];
                break;
            case TalkDo.If: step.Flag = ""; step.Then = []; step.Else = []; break;
            case TalkDo.Set: step.Flag = ""; break;
            case TalkDo.Give: step.Item = ""; break;
            case TalkDo.Quest: step.Quest = ""; break;
            case TalkDo.Rupees: step.Rupees = 10; break;
            case TalkDo.Balloon: step.Text = DialogEditing.NewBalloon; break;
            case TalkDo.Cutscene: step.Cutscene = ""; break;
        }
        return step;
    }

    /// <summary>
    /// Puts a step into the conversation: behind another one, or at the start of a way of it, or of the whole conversation
    /// for <paramref name="after"/> 0. Behind a step that nothing comes after, it goes in front of that one.
    /// </summary>
    /// <param name="lane">Which way of the step, or -1 for behind it.</param>
    public void Insert(TalkStep step, int after, int lane = -1)
    {
        Renumber(step);
        if (after == 0) { Steps.Insert(0, step); return; }
        if (lane >= 0) { (Find(after) ?? throw Gone()).Lanes[lane].Steps.Insert(0, step); return; }
        var (steps, at) = Where(after) ?? throw Gone();
        steps.Insert(steps[at].Leaves ? at : at + 1, step);
    }

    /// <summary>A step that comes from elsewhere has numbers of its own, which may be taken here.</summary>
    void Renumber(TalkStep step)
    {
        var taken = All().Select(item => item.Id).ToHashSet();
        var steps = AllOf([step]).ToList();
        if (steps.All(item => !taken.Contains(item.Id)) && steps.Select(item => item.Id).Distinct().Count() == steps.Count) return;
        int next = Math.Max(taken.DefaultIfEmpty(0).Max(), steps.Max(item => item.Id)) + 1;
        var numbers = new Dictionary<int, int>();
        foreach (var item in steps) { numbers[item.Id] = next; item.Id = next++; }
        foreach (var item in steps) if (item.To is { } to && numbers.TryGetValue(to, out int now)) item.To = now;
    }

    /// <summary>Takes a step out with all that is in it.</summary>
    public void Remove(int id)
    {
        var (steps, at) = Where(id) ?? throw Gone();
        steps.RemoveAt(at);
    }

    /// <summary>Moves a step up or down in its own list. False where it is at the end of it already.</summary>
    public virtual bool Move(int id, int by)
    {
        var (steps, at) = Where(id) ?? throw Gone();
        int to = at + by;
        if (to < 0 || to >= steps.Count) return false;
        var step = steps[at];
        steps.RemoveAt(at);
        steps.Insert(to, step);
        return true;
    }

    /// <summary>Moves a step behind another, or to the start of a way of it. False when that is inside the step itself.</summary>
    public bool MoveTo(int id, int after, int lane = -1)
    {
        if (id == after) return false;
        var step = Find(id) ?? throw Gone();
        if (AllOf([step]).Any(inner => inner.Id == after)) return false;
        Remove(id);
        Insert(step, after, lane);
        return true;
    }

    static InvalidOperationException Gone() => new("The conversation has no such step any more.");
}
