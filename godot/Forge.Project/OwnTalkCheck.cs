using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>Something about a step of an own conversation (0: about all of it).</summary>
/// <param name="Stops">The conversation is not exported with it. Otherwise it is only good to know.</param>
public sealed record TalkProblem(int Step, string Text, bool Stops = true);

/// <summary>An item a conversation can give.</summary>
/// <param name="Bottled">It is what is in a bottle, which the game's way to give an item has no bottle for.</param>
/// <param name="Saves">The game saves by itself when Link gets it.</param>
public sealed record TalkItem(string Name, bool Bottled = false, bool Saves = false);

/// <summary>A quest of the mod's a conversation can move on or look at.</summary>
/// <param name="Finished">It has nothing wrong, so an export has it.</param>
public sealed record TalkQuest(string Key, string Title, IReadOnlyList<string> Steps, bool Finished);

/// <summary>What the steps of a conversation can name: the mod's flags and cutscenes, and the game's flags and items.</summary>
/// <param name="Flags">The mod's own flags, and whether each is a number.</param>
/// <param name="GameFlags">The game's, by the hash of their names. Null without a dump, and then nothing is said of them.</param>
/// <param name="Items">The game's items. Null without a dump.</param>
/// <param name="Scenes">The mod's cutscenes: the map each plays in, and whether it can play.</param>
public sealed record TalkWorld(IReadOnlyDictionary<string, bool> Flags, IReadOnlyDictionary<uint, string>? GameFlags,
    IReadOnlyDictionary<string, TalkItem>? Items, IReadOnlyDictionary<string, (string Map, bool Plays)> Scenes)
{
    /// <summary>The mod's quests, by their ids. Their on/off flags are among <see cref="Flags"/>, to look at only.</summary>
    public IReadOnlyDictionary<string, TalkQuest> Quests { get; init; } = new Dictionary<string, TalkQuest>();

    /// <summary>The mod's own items, by their ids: the game's item each is made from.</summary>
    public IReadOnlyDictionary<string, OwnItem> OwnItems { get; init; } = new Dictionary<string, OwnItem>();

    /// <summary>What is wrong with an own item (<c>:MoonDisc</c>), or null.</summary>
    public Func<string, string?> ItemProblem { get; init; } = _ => null;

    DumpFolder? Dump { get; init; }

    public static TalkWorld Of(string projectDir, DumpFolder? dump) => new TalkWorld(new Dictionary<string, bool>(), dump is null ? null : GameFlagsOf(dump),
        dump is null ? null : ItemsOf(dump), new Dictionary<string, (string, bool)>()) { Dump = dump }.Again(projectDir);

    /// <summary>The same with what the project's own files say now. The game's do not change.</summary>
    public TalkWorld Again(string projectDir) => this with
    {
        Flags = OwnFlags(projectDir), Scenes = ScenesOf(projectDir), Quests = QuestsOf(projectDir),
        OwnItems = Project.OwnItems.All(projectDir).ToDictionary(item => item.Id, StringComparer.Ordinal),
        ItemProblem = ItemChoices.Problems(new(Dump), projectDir),
    };

    /// <summary>The project's quests by their ids, for whatever names one.</summary>
    public static IReadOnlyDictionary<string, TalkQuest> QuestsOf(string projectDir)
    {
        var all = OwnQuests.All(projectDir);
        return all.ToDictionary(item => item.Id, item => new TalkQuest(OwnQuests.Key(projectDir, item.Id, item.Quest), item.Quest.Title, item.Quest.StepIds,
            !OwnQuestCheck.Problems(projectDir, item.Id, item.Quest, all).Any(problem => problem.Stops)), StringComparer.Ordinal);
    }

    static Dictionary<uint, string>? GameFlagsOf(DumpFolder dump)
    {
        var flags = ProjectFlags.Game(dump, out string? list);
        return list is null ? null : flags;
    }

    static Dictionary<string, bool> OwnFlags(string projectDir)
    {
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var flag in ProjectFlags.Read(projectDir).Flags) flags.TryAdd(flag.Name, flag.Number);
        foreach (var (flag, _) in OwnQuests.Conditions(projectDir)) flags.TryAdd(flag, false);
        return flags;
    }

    static Dictionary<string, (string, bool)> ScenesOf(string projectDir)
    {
        var scenes = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var all = Cutscenes.Read(projectDir).Scenes;
            foreach (var scene in all) scenes.TryAdd(scene.Name.Trim(), (scene.Map.Trim(), Cutscenes.ProblemsOf(scene, all).Count == 0));
        }
        catch (InvalidOperationException) { } // (said with the cutscenes)
        return scenes;
    }

    /// <summary>The items the game's own talks could give: those Link's bag has a row for.</summary>
    static Dictionary<string, TalkItem> ItemsOf(DumpFolder dump) => GroundPickups.PouchRows(dump).ToDictionary(row => row.Key,
        row => new TalkItem(row.Key, row.Value.GetValueOrDefault("BottleItem") is string { Length: > 0 }, row.Value.GetValueOrDefault("IsAutoSaveAfterGet") is true), StringComparer.Ordinal);
}

/// <summary>What is wrong with an own conversation, in words, each with the step it is about.</summary>
public static class OwnTalkCheck
{
    /// <summary>What the game's question can hold: it has steps for two, three and four answers.</summary>
    public const int LeastAnswers = 2, MostAnswers = 4;

    /// <summary>The longest of the game's own answers beside two to four others, and the longest one Forge lets through.</summary>
    public const int LongestOfGame = 26, LongestAnswer = 33;

    /// <summary>The longest name over a box, as in a cutscene.</summary>
    public const int LongestSpeaker = 40;

    public static List<TalkProblem> Problems(OwnTalk talk, TalkWorld world)
    {
        var found = new List<TalkProblem>();
        if (talk.Steps.Count == 0) { found.Add(new(0, "Nothing is said yet. Add a line.")); return found; }
        if (talk.Speaker is { Length: > LongestSpeaker }) found.Add(new(0, $"A name has at most {LongestSpeaker} characters."));
        var steps = talk.All().ToList();
        var numbers = steps.Select(step => step.Id).ToHashSet();
        foreach (var step in steps) found.AddRange(OfStep(step, world, numbers).Select(problem => problem with { Step = step.Id }));

        var graph = new OwnTalkGraph(talk);
        // (said once for a row of steps, at its first)
        bool said = false;
        foreach (var step in steps)
        {
            bool lost = !graph.Reached.Contains(step.Id);
            if (lost && !said) found.Add(new(step.Id, "The conversation never comes here: what is before it ends it, or goes on elsewhere.", Stops: false));
            said = lost;
        }
        if (graph.Endless(talk) is { } endless)
            found.Add(new(endless.Id, "From here the conversation comes back to here with nothing to read on the way, and the game would hang. Put a line on the way."));
        return found;
    }

    static IEnumerable<TalkProblem> OfStep(TalkStep step, TalkWorld world, HashSet<int> numbers)
    {
        static TalkProblem Stop(string text) => new(0, text);
        static TalkProblem Note(string text) => new(0, text, Stops: false);
        switch (step.Do)
        {
            case TalkDo.Say or TalkDo.Ask:
                if (TextProblem(step.Text ?? "", step.Do == TalkDo.Ask) is { } wrong) yield return Stop(wrong);
                else if (Boxes(step.Text!).FirstOrDefault(box => box.Any(row => Seen(row) > ConversationExport.LineLength)) is not null)
                    yield return Note($"A word is longer than {ConversationExport.LineLength} characters, more than a row of the game's box holds.");
                if (step.Speaker is { Length: > LongestSpeaker }) yield return Stop($"A name has at most {LongestSpeaker} characters.");
                if (step.Do == TalkDo.Say) break;
                if (step.Id > OwnTalkFlow.MostSteps) yield return Stop("The conversation has had too many steps for another question. Begin a new conversation.");
                var answers = step.Answers ?? [];
                if (answers.Count is < LeastAnswers or > MostAnswers)
                    yield return Stop($"A question has {LeastAnswers} to {MostAnswers} answers, as many as the game's text box takes. This one has {answers.Count}.");
                for (int i = 0; i < answers.Count; i++)
                    if (AnswerProblem(answers[i].Text) is { } bad) yield return Stop($"Answer {i + 1}: {bad}");
                    else if (Seen(answers[i].Text) > LongestOfGame)
                        yield return Note($"Answer {i + 1} has {Seen(answers[i].Text)} characters, and the game's own have at most {LongestOfGame}: see in the game whether it fits.");
                break;
            case TalkDo.Quest:
                if (QuestProblem(step, world, step.Step is not null) is { } lacks) yield return Stop(lacks);
                break;
            case TalkDo.If when step.Quest is not null:
                if (QuestProblem(step, world, step.When is not (QuestWhen.NotStarted or QuestWhen.Done)) is { } gone) yield return Stop(gone);
                break;
            case TalkDo.If when step.ByHour:
                if (step.From is not (>= 0 and < 24) || step.Until is not (>= 0 and < 24)) yield return Stop("Choose both hours, each from 0:00 to 23:00.");
                else if (step.From == step.Until) yield return Stop("Both hours are the same. Choose a later one for the end, or an earlier one for the next morning.");
                break;
            case TalkDo.If or TalkDo.Set:
                if (FlagProblem(step, world) is { } unknown) yield return Stop(unknown);
                break;
            case TalkDo.Give:
                if (step.Item is not { Length: > 0 } item) yield return Stop("Choose what Link gets.");
                else if (item[0] == ':')
                {
                    if (world.ItemProblem(item) is { } problem) yield return Stop(problem);
                    else if (world.OwnItems.TryGetValue(item[1..], out var own) && world.Items?.GetValueOrDefault(own.From) is { Bottled: true })
                        yield return Stop($"{own.Id} is made from {Blocks.ItemWords(own.From)}, which is in a bottle, and nothing here says which bottle it goes into. Give an item that is not in a bottle.");
                }
                else if (world.Items is { } items)
                {
                    if (!items.TryGetValue(item, out var known)) yield return Stop($"The game has no item {item} that Link can carry.");
                    else if (known.Bottled) yield return Stop($"{Blocks.ItemWords(item)} is what is in a bottle, and nothing here says which bottle it goes into. Give an item that is not in a bottle.");
                    else if (known.Saves) yield return Note($"The game saves by itself when Link gets {Blocks.ItemWords(item)}.");
                }
                break;
            case TalkDo.Cutscene:
                if (step.Cutscene is not { Length: > 0 } scene) yield return Stop("Choose the cutscene that plays when the conversation is over.");
                else if (!world.Scenes.TryGetValue(scene.Trim(), out var film)) yield return Stop($"The mod has no cutscene called {scene}.");
                else if (!film.Plays) yield return Stop($"The cutscene {scene} is not finished: the Cutscenes tab says what it lacks.");
                else if (film.Map.Length > 0) yield return Note($"It plays in the map {film.Map} only.");
                break;
            case TalkDo.Goto:
                if (step.To is not { } to) yield return Stop("Choose where the conversation goes on.");
                else if (!numbers.Contains(to)) yield return Stop("The step it goes on at is gone. Choose another.");
                break;
        }
    }

    static string? QuestProblem(TalkStep step, TalkWorld world, bool needsStep)
    {
        if (step.Quest is not { Length: > 0 } id) return step.Do == TalkDo.Quest ? "Choose which of the mod's quests it moves on." : "Choose the quest to look at.";
        if (!world.Quests.TryGetValue(id, out var quest)) return $"The mod has no quest called {id}. Choose another.";
        if (!quest.Finished) return $"The quest {id} is not finished: select its file, and the Inspector says what it lacks.";
        if (!needsStep) return null;
        if (step.Step is not { Length: > 0 } at) return "Choose a step of the quest.";
        return quest.Steps.Contains(at) ? null : $"The quest {id} has no step {at} any more. Choose another.";
    }

    static string? FlagProblem(TalkStep step, TalkWorld world)
    {
        if (step.Flag is not { Length: > 0 } flag) return step.Do == TalkDo.Set ? "Choose which of the mod's flags it turns on or off." : "Choose the flag to look at.";
        if (step.Do == TalkDo.Set && world.Quests.Values.Any(quest => flag.StartsWith(quest.Key + "_", StringComparison.Ordinal)))
            return $"{flag} says where a quest is. Move the quest on in place of it.";
        if (world.Flags.TryGetValue(flag, out bool number)) return number ? $"{flag} is a number, and a conversation can only look at or change what is on or off." : null;
        if (ProjectFlags.NameProblem(flag) is { } bad) return bad;
        if (world.GameFlags is not { } game) return step.Do == TalkDo.Set ? $"The mod has no flag {flag}. Add it on the Flags tab." : null;
        if (!game.TryGetValue(Murmur3.Hash32(flag), out string? kind)) return $"Neither the game nor this mod has the flag {flag}. Add it on the Flags tab.";
        if (step.Do == TalkDo.Set) return $"{flag} is one of the game's own flags, which its story and saves go by. Turn on a flag of the mod's.";
        return kind.Equals("bool", StringComparison.OrdinalIgnoreCase) ? null : $"{flag} is not an on/off flag, and a conversation can only look at those.";
    }

    /// <summary>Why the text box cannot show a text, or null.</summary>
    public static string? TextProblem(string text, bool question = false)
    {
        if (text.Trim().Length == 0) return question ? "Write what is asked." : "Write what is said.";
        return ConversationExport.Line(text, out string problem, out _) is null ? $"It cannot be written, because of {problem}." : null;
    }

    public static string? AnswerProblem(string text)
    {
        if (text.Trim().Length == 0) return "write what Link says.";
        if (text.Trim().Contains('\n')) return "an answer is one line.";
        if (Seen(text.Trim()) > LongestAnswer) return $"{Seen(text.Trim())} characters are too many: at most {LongestAnswer}.";
        return ConversationExport.Line(text, out string problem, out _) is null ? $"it cannot be written, because of {problem}." : null;
    }

    /// <summary>How many characters of a text the player sees: a tag in braces is none, and two braces are one.</summary>
    public static int Seen(string text) => Regex.Replace(text, @"\{\{|\}\}|\{[^{}]*\}", found => found.Length == 2 ? "{" : "").Length;

    /// <summary>
    /// The text boxes a text fills, each with its rows: an empty line begins a new box, a row that is too wide goes on in
    /// the next one, and what is more than a box holds in the next box.
    /// </summary>
    public static List<string[]> Boxes(string text)
    {
        var boxes = new List<string[]>();
        foreach (string box in Regex.Split(text.Replace("\r\n", "\n").Trim(), @"\n[ \t]*(?:\n[ \t]*)+"))
        {
            var rows = new List<string>();
            foreach (string row in box.Split('\n').Select(row => row.Trim()).Where(row => row.Length > 0))
            {
                string made = "";
                foreach (string word in row.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (made.Length > 0 && Seen(made) + 1 + Seen(word) > OwnEvents.RowWidth) { rows.Add(made); made = ""; }
                    made += (made.Length > 0 ? " " : "") + word;
                }
                rows.Add(made);
            }
            boxes.AddRange(rows.Chunk(ConversationExport.BoxLines));
        }
        return boxes;
    }

    /// <summary>A text broken as <see cref="Boxes"/> breaks it.</summary>
    public static string Wrapped(string text) => string.Join("\n\n", Boxes(text).Select(box => string.Join('\n', box)));
}
