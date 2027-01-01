using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The blocks of the mod's own quests (<see cref="OwnQuests"/>). They are a class of their own because the catalogs
/// (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class QuestBlocks
{
    static BlockKind Kind(string id, string title, string api, string permission, string note) => new(id, title,
        $"{api} of the mod's {OwnQuests.Generated}", permission, BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. " + note);

    const string Own = "For this mod's own quests, not the game's.";

    public static readonly BlockKind GetsTo = Kind("quest-step", "a quest gets to a step", "quests.onStep(quest, step, fn)", "state.read",
        Own + " Whatever moved it: a conversation, a script or a rule. Steps it only passes on its way are not told, and neither is a save that loads.");
    public static readonly BlockKind Is = Kind("quest-is", "where a quest is", "quests.is(quest, when, step)", "state.read", Own + " Read when the rule runs.");
    public static readonly BlockKind MovesOn = Kind("move-quest", "move a quest on", "quests.advance(quest, step)", "state.write",
        Own + " It begins one that has not begun, and passes the steps between. A quest never goes back: one that is there or further stays.");

    /// <summary>The questions a condition asks of a quest, with the words a conversation has for them.</summary>
    public static readonly (string Op, string Words)[] Asks =
        [("notStarted", "is not begun yet"), ("before", "is before"), ("at", "is at"), ("after", "is after"), ("done", "is done")];

    /// <summary>Whether a question is about one of the quest's steps.</summary>
    public static bool NeedsStep(string op) => op is "before" or "at" or "after";
}

/// <summary>What a project's quests and items are to the blocks that name them.</summary>
public sealed partial record BlockProject
{
    /// <summary>The mod's own quests by their ids, looked at only when a rule names one. Null when the project is not known, and then nothing is said of them.</summary>
    public Lazy<IReadOnlyDictionary<string, TalkQuest>>? Quests { get; init; }

    /// <summary>What is wrong with one of the mod's own items (<c>:MoonDisc</c>), or null (<see cref="ItemChoices.Problem"/>).</summary>
    public Func<string, string?>? ItemProblem { get; init; }

    /// <summary>The ids that are the mod's own items' alone, not an actor's or an object's too.</summary>
    public IReadOnlySet<string> Items { get; init; } = new HashSet<string>();

    static (string Path, DumpFolder Dump)? s_dump;

    /// <summary>The project's dump, for what an item is made from. Null when it has none or it cannot be opened.</summary>
    static DumpFolder? DumpOf(string projectDir)
    {
        try
        {
            string path = ManifestStore.LoadRequest(projectDir).Dump;
            if (path.Length == 0) return null;
            if (s_dump is { } kept && kept.Path == path) return kept.Dump;
            var dump = DumpFolder.Open(path);
            s_dump = (path, dump);
            return dump;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ImportException or UnauthorizedAccessException) { return null; }
    }

    static Func<string, string?> ItemProblems(string projectDir) => ItemChoices.Problems(new(() => DumpOf(projectDir)), projectDir);
}

/// <summary>The mod's own quests in blocks (waiting for a step, asking where one is, moving one on), and what the project has of the quests and items its rules name.</summary>
public static partial class Blocks
{
    // ---- words ----

    static string QuestTitle(BlockTrigger when)
    {
        string quest = when.Arg.Trim() is { Length: > 0 } named ? named : "a quest", step = (when.Step ?? "").Trim();
        return step switch { "" => $"When {quest} gets to a step", OwnQuests.Done => $"When {quest} is done", _ => $"When {quest} gets to {step}" };
    }

    static string QuestWords(BlockCondition test) => $"the quest {test.Arg.Trim()} {OpWords("quest", test.Op)}"
        + (QuestBlocks.NeedsStep(test.Op) ? " " + test.Value.Trim() : "");

    static string QuestPhrase(BlockAction action) => action.Text.Trim() == OwnQuests.Done
        ? $"end the quest {action.Name.Trim()}" : $"move the quest {action.Name.Trim()} on to {action.Text.Trim()}";

    // ---- checking ----

    const string NoSteps = "an input can be any quest, so it has no steps to choose from: ";

    /// <summary>What is wrong with the quest a box names and its step, looking at nothing but the rule; null when nothing is.</summary>
    /// <param name="needsStep">The box is of a step, which has to be chosen.</param>
    /// <param name="instead">What can be done with a function's input in place of a step.</param>
    static string? QuestBoxProblem(string quest, string step, bool needsStep, string instead)
    {
        if (quest.Length == 0) return "choose the quest.";
        if (InputOf(quest) is not null) return needsStep && step != OwnQuests.Done ? NoSteps + instead : null;
        if (!OwnIds.Valid(quest)) return $"a quest's name is letters and digits, a letter first, not {quest}.";
        return needsStep && step.Length == 0 ? "choose a step of the quest." : null;
    }

    static string? QuestProblem(BlockTrigger when) => when.Arg.Trim() is not { Length: > 0 } quest
        ? (when.Step ?? "").Trim() is "" or OwnQuests.Done ? null : "choose the quest the step is of."
        : QuestBoxProblem(quest, "", needsStep: false, "");

    static string? QuestProblem(BlockCondition test) =>
        QuestBoxProblem(test.Arg.Trim(), test.Value.Trim(), QuestBlocks.NeedsStep(test.Op), "ask whether it is not begun yet, or done.");

    static string? QuestProblem(BlockAction action) => QuestBoxProblem(action.Name.Trim(), action.Text.Trim(), needsStep: true, "it can only be ended here.");

    /// <summary>
    /// What is wrong with each quest and item of the mod's own that a rule names, as the project has them now: one that is gone,
    /// not finished, or cannot be made. Such a rule is left out of the script.
    /// </summary>
    static List<string> ProjectProblems(BlockRow row, IReadOnlyList<BlockRow> rows, BlockProject project)
    {
        var problems = new List<string>();
        if (row.When.Kind == "quest") Quest(row.When.Arg, (row.When.Step ?? "").Trim());
        else foreach (string name in WaitsFor(row.When)) Box(name, new InputUse(BlockEvents.For(row.When.Kind).Arg));
        MapBoxes(row, (text, use) =>
        {
            // (what a function is given is of what the function uses it for)
            if (use.Kind == "passed")
            {
                string[] to = use.Of.Split('\n');
                if (FunctionOf(rows, to[0]) is { } function)
                    foreach (var used in UsesOf(function, to[1], rows)) Box(text, used);
            }
            else Box(text, use);
            return text;
        });
        foreach (var test in Tests(row.And).Where(test => test.Subject == "quest" && QuestBlocks.NeedsStep(test.Op))) Quest(test.Arg, test.Value.Trim());
        foreach (string item in Tests(row.And).Where(test => test.Subject == "item:total" && InputOf(test.Arg) is null).Select(test => test.Arg.Trim())
            .Concat(ValuesIn(row).Select(GameValues.ItemOf).OfType<(string Item, string What)>().Where(of => of.What == "total").Select(of => ItemIn(of.Item))).Distinct())
            if (IsOwn(item, out string own) ? project.ItemFaces?.Value.TryGetValue(own, out var face) == true && !CarryLimits.Has(face.From) && project.OwnMost?.Value.ContainsKey(own) != true : ActorName.IsMatch(item) && !CarryLimits.Has(item))
                problems.Add($"nothing limits how many {(own.Length > 0 ? own : item)} Link can carry: it is always 0.");
        // (an item of the mod's own in a text is in no box)
        foreach (string item in row.Then.Where(HasText).SelectMany(action => ValuesIn(action, row)).Select(GameValues.ItemOf).OfType<(string Item, string What)>().Select(of => ItemIn(of.Item)))
            Box(item, new InputUse("item"));
        problems.AddRange(GearProblems(row, project));
        if (row.When.Kind == "item-used") problems.AddRange(WaitsFor(row.When).Where(name => ActorName.IsMatch(name)).Select(name => UsedItemProblem(name, project)).OfType<string>());
        foreach (var action in row.Then.Where(action => action.Kind == "quest")) Quest(action.Name, action.Text.Trim());
        foreach (var input in row.AllInputs)
            foreach (var use in UsesOf(row, input.Name, rows))
                foreach (string name in IsList(input) ? NamesOf(input.Value) : [input.Value]) Box(name, use);
        return [.. problems.Distinct()];

        void Box(string text, InputUse use)
        {
            if (InputOf(text) is not null) return;
            if (use.Kind == "quest") Quest(text, "");
            else if (use.Kind == "item" && IsOwn(text, out _) && project.ItemProblem?.Invoke(text.Trim()) is { } wrong) problems.Add(wrong);
            else if (use.Kind == "worn" && GearProblem(text, "link:" + use.Of, project) is { } other) problems.Add(other);
            else if (use.Kind == "actor" && IsOwn(text, out string id) && project.Items.Contains(id) && !IsBlockedSword(row, id, project))
                problems.Add($"{id} is an item of yours, and this names an actor. A rule can give the item to Link.");
        }

        void Quest(string text, string step)
        {
            string id = text.Trim();
            if (project.Quests is null || !OwnIds.Valid(id)) return;
            if (!project.Quests.Value.TryGetValue(id, out var quest)) problems.Add($"The mod has no quest called {id}. Choose another.");
            else if (!quest.Finished) problems.Add($"The quest {id} is not finished: select its file, and the Inspector says what it lacks.");
            else if (step.Length > 0 && step != OwnQuests.Done && !quest.Steps.Contains(step)) problems.Add($"The quest {id} has no step {step} any more. Choose another.");
        }
    }

    /// <summary>The same for a damage rule, with who deals and takes the hit.</summary>
    static List<string> ProjectProblems(DamageBlock rule, IReadOnlyList<BlockRow> rows, BlockProject project) =>
    [
        .. new[] { rule.From, rule.Target }.SelectMany(actor => ProjectProblems(NewRow("actor", actor, null), rows, project)).Distinct(),
        .. GearProblem(rule.With, "hit:with", project) is { } with ? new[] { with } : [],
        .. ActionsOf(rule) is { } then ? ProjectProblems(then, rows, project) : [],
    ];

    /// <summary>The rules an export leaves out for what the project has not got, each with why.</summary>
    static IEnumerable<string> LeftOut(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock> rules, BlockProject project) =>
        rows.Select(row => (Name: NameOf(row), Problems: ProjectProblems(row, rows, project)))
            .Concat(rules.Select(rule => (Name: NameOf(rule), Problems: ProjectProblems(rule, rows, project))))
            .Where(item => item.Problems.Count > 0).Select(item => $"\"{item.Name}\" is left out. {string.Join(" ", item.Problems)}");

    // ---- the code ----

    static string QuestCode(BlockAction action) => action.Text.Trim() == OwnQuests.Done
        ? $"quests.complete({NameCode(action.Name)});" : $"quests.advance({NameCode(action.Name)}, {Quote(action.Text.Trim())});";

    static string QuestCode(BlockCondition test) =>
        $"quests.is({NameCode(test.Arg)}, {Quote(test.Op)}{(QuestBlocks.NeedsStep(test.Op) ? ", " + Quote(test.Value.Trim()) : "")})";

    // ---- a quest with another name ----

    /// <summary>Whether a rule or a damage rule of the mod names a quest.</summary>
    /// <exception cref="InvalidOperationException">The blocks cannot be read.</exception>
    public static bool NamesQuest(string projectDir, string id) => NamesOne(projectDir, "quest", id);

    /// <summary>Has the mod's blocks say the new names of quests, all at once, so that two can swap theirs. Null when none was named.</summary>
    /// <param name="names">The new name of each, by its old one.</param>
    /// <exception cref="InvalidOperationException">The blocks cannot be read, and are left as they are.</exception>
    public static BlocksSync? RenameQuests(string projectDir, IReadOnlyDictionary<string, string> names) => RenameIn(projectDir, "quest", names);
}
