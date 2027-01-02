using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>Something about a step of an own conversation (0: about all of it).</summary>
/// <param name="Stops">The conversation is not exported with it. Otherwise it is only good to know.</param>
public sealed record TalkProblem(int Step, string Text, bool Stops = true);

/// <summary>An item a conversation can give.</summary>
/// <param name="Bottled">It is what is in a bottle, which the game's way to give an item has no bottle for.</param>
/// <param name="Saves">The game saves by itself when Link gets it.</param>
public sealed record TalkItem(string Name, bool Bottled = false, bool Saves = false)
{
    /// <summary>What Link holds up as he gets it, or null where the game has nothing for that, so that nobody can hand it to him (<see cref="HandedItems"/>).</summary>
    public HandedItem? Held { get; init; } = new(Name);
}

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

    /// <summary>The flags that the mod's patches written by hand add, by the hash of their names.</summary>
    public IReadOnlyDictionary<uint, string> PatchFlags { get; init; } = new Dictionary<uint, string>();

    /// <summary>The same flags for what the first form of a conversation's changes is made by.</summary>
    internal FlagBook Book()
    {
        var mine = new Dictionary<uint, string>(PatchFlags);
        foreach (var (name, number) in Flags) mine.TryAdd(Murmur3.Hash32(name), number ? "int" : "bool");
        return new FlagBook(mine, GameFlags ?? new Dictionary<uint, string>());
    }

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
        Flags = OwnFlags(projectDir), PatchFlags = ConversationExport.PatchFlags(projectDir), Scenes = ScenesOf(projectDir), Quests = QuestsOf(projectDir),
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
        row => new TalkItem(row.Key, row.Value.GetValueOrDefault("BottleItem") is string { Length: > 0 }, row.Value.GetValueOrDefault("IsAutoSaveAfterGet") is true) { Held = HandedItems.Of(dump, row.Key) }, StringComparer.Ordinal);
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

    /// <summary>The most rupees a step gives, takes or asks for. Link's largest wallet holds fewer.</summary>
    public const int MostRupees = 999;

    public static List<TalkProblem> Problems(OwnTalk talk, TalkWorld world)
    {
        var found = new List<TalkProblem>();
        if (talk.Steps.Count == 0) { found.Add(new(0, "Nothing is said yet. Add a line.")); return found; }
        if (talk.Speaker is { Length: > LongestSpeaker }) found.Add(new(0, $"A name has at most {LongestSpeaker} characters."));
        found.AddRange(OfSteps(talk.Steps, world, inside: false));
        return found;
    }

    /// <summary>What is wrong with steps that belong together: a conversation's, or those at one place of a conversation of the game's.</summary>
    /// <param name="inside">They are in a conversation of the game's.</param>
    /// <param name="once">Something before them sees to it that they do not happen each time.</param>
    public static List<TalkProblem> OfSteps(List<TalkStep> all, TalkWorld world, bool inside, bool once = false)
    {
        var found = new List<TalkProblem>();
        var steps = OwnTalk.Every(all).ToList();
        var numbers = steps.Select(step => step.Id).ToHashSet();
        foreach (var step in steps) found.AddRange(OfStep(step, world, numbers, inside).Select(problem => problem with { Step = step.Id }));
        Purse(all, 0);
        if (inside) Gifts(all, once);

        var graph = new OwnTalkGraph(all, inside);
        // (said once for a row of steps, at its first)
        bool said = false;
        foreach (var step in steps)
        {
            bool lost = !graph.Reached.Contains(step.Id);
            if (lost && !said) found.Add(new(step.Id, "The conversation never comes here: what is before it ends it, or goes on elsewhere.", Stops: false));
            said = lost;
        }
        if (graph.Endless(all) is { } endless)
            found.Add(new(endless.Id, "From here the conversation comes back to here with nothing to read on the way, and the game would hang. Put a line on the way."));
        return found;

        // Rupees are taken as far as Link has them, which an author may not think of.
        void Purse(List<TalkStep> list, long has)
        {
            foreach (var step in list)
            {
                if (step is { Do: TalkDo.Rupees, Rupees: < 0 } && -(long)step.Rupees > has)
                    found.Add(new(step.Id, $"Link may have fewer. Put \"One way or another\" before it, by rupees, and take them where he has at least {-(long)step.Rupees}.", Stops: false));
                bool asks = step is { Do: TalkDo.If, By: TalkBy.Rupees };
                for (int i = 0; i < step.Lanes.Count; i++) Purse(step.Lanes[i].Steps, asks && i == 0 ? Math.Max(has, step.Rupees!.Value) : has);
                if (asks && !OwnTalkCards.GoesOn(step.Else!)) has = Math.Max(has, step.Rupees!.Value);
                if (step is { Do: TalkDo.Rupees, Rupees: { } count }) has = Math.Max(0, has + count);
            }
        }

        void Gifts(List<TalkStep> list, bool held)
        {
            foreach (var step in list)
            {
                if (!held && step.Do == TalkDo.Give) found.Add(new(step.Id, "Link gets it each time he comes here. Put it into \"The first time, and after that\" for once only.", Stops: false));
                bool parts = step.Do == TalkDo.Once || step is { Do: TalkDo.If, By: TalkBy.Flag or TalkBy.Quest or TalkBy.Number or TalkBy.Item };
                for (int i = 0; i < step.Lanes.Count; i++) Gifts(step.Lanes[i].Steps, held || parts && (step.Do == TalkDo.If || i == 0));
                if (parts && step.Lanes.Any(lane => !OwnTalkCards.GoesOn(lane.Steps))) held = true;
            }
        }
    }

    static IEnumerable<TalkProblem> OfStep(TalkStep step, TalkWorld world, HashSet<int> numbers, bool inside)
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
            case TalkDo.Balloon:
                if (!inside) yield return Stop("A text balloon is a step for the game's conversations only. Say it as a line.");
                else if (TextProblem(step.Text ?? "") is { } cannot) yield return Stop(cannot);
                else if (Boxes(step.Text!).Count > 1) yield return Note("A balloon is meant for one short line, and this is more than one box.");
                break;
            case TalkDo.Rupees:
                if (step.Rupees is not { } count || count == 0) yield return Stop("Write how many rupees Link gets, or has to give.");
                else if (Math.Abs((long)count) > MostRupees) yield return Stop($"{Math.Abs((long)count)} rupees are too many: at most {MostRupees}.");
                break;
            case TalkDo.If when step.By == TalkBy.Rupees:
                if (step.Rupees is not (> 0 and <= MostRupees)) yield return Stop($"Write how many rupees Link must have: 1 to {MostRupees}.");
                break;
            case TalkDo.If when step.By == TalkBy.Item:
                if (ItemProblem(step.Item!, world, "Choose what Link must have.") is { } lost) yield return Stop(lost);
                break;
            case TalkDo.If when step.By == TalkBy.Age: break;
            case TalkDo.If when step.Quest is not null:
                if (QuestProblem(step, world, step.When is not (QuestWhen.NotStarted or QuestWhen.Done)) is { } gone) yield return Stop(gone);
                break;
            case TalkDo.If when step.By == TalkBy.Hour:
                if (step.From is not (>= 0 and < 24) || step.Until is not (>= 0 and < 24)) yield return Stop("Choose both hours, each from 0:00 to 23:00.");
                else if (step.From == step.Until) yield return Stop("Both hours are the same. Choose a later one for the end, or an earlier one for the next morning.");
                break;
            case TalkDo.If or TalkDo.Set:
                if (FlagProblem(step, world, inside) is { } unknown) yield return Stop(unknown);
                else if (step is { Do: TalkDo.Set, Flag: { } set } && !world.Flags.ContainsKey(set) && world.GameFlags?.ContainsKey(Murmur3.Hash32(set)) == true)
                    yield return Note($"{set} is one of the game's own flags, which its story and saves may depend on.");
                break;
            case TalkDo.Give:
                string item = step.Item ?? "";
                if (ItemProblem(item, world, "Choose what Link gets.") is { } problem) yield return Stop(problem);
                else if (CannotHand(item, world) is { } never) yield return Stop(never);
                else if (world.Items?.GetValueOrDefault(item) is { } known)
                {
                    if (known.Held!.Count > 1) yield return Note($"Link gets {known.Held.Count} of them: the game hands over no single one.");
                    if (known.Saves) yield return Note($"The game saves by itself when Link gets {Blocks.ItemWords(item)}.");
                }
                break;
            case TalkDo.Cutscene when inside:
                yield return Stop("A cutscene can end a conversation of your own only.");
                break;
            case TalkDo.Cutscene:
                if (step.Cutscene is not { Length: > 0 } scene) yield return Stop("Choose the cutscene that plays when the conversation is over.");
                else if (!world.Scenes.TryGetValue(scene.Trim(), out var film)) yield return Stop($"The mod has no cutscene called {scene}.");
                else if (!film.Plays) yield return Stop($"The cutscene {scene} is not finished: the Cutscenes tab says what it lacks.");
                else if (film.Map.Length > 0) yield return Note($"It plays in the map {film.Map} only.");
                break;
            case TalkDo.Goto when step.At is { } at:
                if (!inside) yield return Stop("It goes on at a step of a conversation of the game's. Choose one of this conversation.");
                else if (at.Length == 0) yield return Stop("Choose the step of the game's it goes on at.");
                break;
            case TalkDo.Goto:
                if (step.To is not { } to) yield return Stop("Choose where the conversation goes on.");
                else if (!numbers.Contains(to)) yield return Stop(inside ? "The step it goes on at is not among these steps of yours. Choose another." : "The step it goes on at is gone. Choose another.");
                break;
        }
    }

    static string? ItemProblem(string item, TalkWorld world, string none) => item.Length == 0 ? none : item[0] == ':' ? world.ItemProblem(item)
        : world.Items is { } items && !items.ContainsKey(item) ? $"The game has no item {item} that Link can carry." : null;

    /// <summary>Why nobody can hand Link an item there is, the mod's or the game's, or null: what is in a bottle, and what he cannot hold up as he gets it.</summary>
    public static string? CannotHand(string item, TalkWorld world)
    {
        if (item.StartsWith(':'))
        {
            if (!world.OwnItems.TryGetValue(item[1..], out var own)) return null;
            return world.Items?.GetValueOrDefault(own.From) is { Bottled: true }
                ? $"{own.Id} is made from {Blocks.ItemWords(own.From)}, which is in a bottle, and nothing here says which bottle it goes into. Give an item that is not in a bottle."
                : HandedItems.Problem(own, world.Items);
        }
        return world.Items?.GetValueOrDefault(item) switch
        {
            { Bottled: true } => $"{Blocks.ItemWords(item)} is what is in a bottle, and nothing here says which bottle it goes into. Give an item that is not in a bottle.",
            { Held: null } => NeverHeld(item),
            _ => null,
        };
    }

    internal static string NeverHeld(string item) => $"Link never holds up {Blocks.ItemWords(item)} in the game, so nobody can hand it to him. Choose another item.";

    static string? QuestProblem(TalkStep step, TalkWorld world, bool needsStep)
    {
        if (step.Quest is not { Length: > 0 } id) return step.Do == TalkDo.Quest ? "Choose which of the mod's quests it moves on." : "Choose the quest to look at.";
        if (!world.Quests.TryGetValue(id, out var quest)) return $"The mod has no quest called {id}. Choose another.";
        if (!quest.Finished) return $"The quest {id} is not finished: select its file, and the Inspector says what it lacks.";
        if (!needsStep) return null;
        if (step.Step is not { Length: > 0 } at) return "Choose a step of the quest.";
        return quest.Steps.Contains(at) ? null : $"The quest {id} has no step {at} any more. Choose another.";
    }

    /// <param name="inside">A conversation of the game's may set flags of the game's, as it does by itself.</param>
    internal static string? FlagProblem(TalkStep step, TalkWorld world, bool inside)
    {
        bool sets = step.Do == TalkDo.Set, wanted = step.Number is not null;
        if (step.Flag is not { Length: > 0 } flag) return sets ? "Choose which of the mod's flags it changes." : "Choose the flag to look at.";
        if (sets && world.Quests.Values.Any(quest => flag.StartsWith(quest.Key + "_", StringComparison.Ordinal)))
            return $"{flag} says where a quest is. Move the quest on in place of it.";
        if (world.Flags.TryGetValue(flag, out bool number)) return Fits(number);
        if (inside && !wanted && FlagBook.OfScript(flag)) return null;
        if (ProjectFlags.NameProblem(flag) is { } bad) return bad;
        if (inside && world.PatchFlags.TryGetValue(Murmur3.Hash32(flag), out string? added)) return Fits(added == "int");
        if (world.GameFlags is not { } game) return sets && !inside ? $"The mod has no flag {flag}. Add it on the Flags tab." : null;
        if (!game.TryGetValue(Murmur3.Hash32(flag), out string? kind)) return $"Neither the game nor this mod has the flag {flag}. Add it on the Flags tab.";
        if (sets && !inside) return $"{flag} is one of the game's own flags, which its story and saves go by. Turn on a flag of the mod's.";
        bool whole = kind.Equals("int", StringComparison.OrdinalIgnoreCase);
        return whole || kind.Equals("bool", StringComparison.OrdinalIgnoreCase) ? Fits(whole) : $"{flag} is neither an on/off flag nor a whole number, and a conversation can only use those.";

        string? Fits(bool isNumber) => isNumber == wanted ? null
            : isNumber ? sets ? $"{flag} is a number. Choose what to set it to." : $"{flag} is a number. Have it go by a number flag."
            : sets ? $"{flag} is on or off, and no number." : $"{flag} is on or off. Have it go by a flag.";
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
