namespace OcarinaForge.Project;

/// <summary>
/// The blocks of the mod's own conversations (<see cref="OwnTalks"/>). They are a class of their own because the catalogs
/// (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class TalkBlocks
{
    static BlockKind Kind(string id, string title, string api, string permission, string note) => new(id, title,
        $"{api} of the mod's {OwnTalks.Generated}", permission, BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. " + note);

    const string Own = "For this mod's own conversations, not the game's.";

    public static readonly BlockKind Start = Kind("start-talk", "start a conversation", "talks.start(name)", "state.write",
        "Where Link is, with nobody to talk to, in one of the maps chosen for it in the Dialog tab. What comes after it in the rule is done when it is over; "
        + "when it cannot start, the rule ends there, and the log says why.");
    public static readonly BlockKind Begins = Kind("talk-begins", "a conversation begins", "talks.onStart(name, fn)", "state.read", Own + " Whoever says it, and also one that starts by itself.");
    public static readonly BlockKind Ends = Kind("talk-ends", "a conversation ends", "talks.onEnd(name, fn)", "state.read", Own + " Whoever says it. One that a new map cuts short does not say that it ended.");
    public static readonly BlockKind IsOpen = Kind("talk-is", "the conversation open is", "talks.running()", "state.read", Own + " Read when the rule runs; none when none is open.");
}

/// <summary>What a rule has to know of one of the mod's own conversations.</summary>
/// <param name="Unfinished">Why it is not in the game, or null.</param>
/// <param name="Maps">The maps it can start by itself in.</param>
public sealed record BlockTalk(string? Unfinished, IReadOnlyList<string> Maps)
{
    /// <summary>The project's conversations by their names, also those that cannot be read.</summary>
    public static IReadOnlyDictionary<string, BlockTalk> Of(string projectDir)
    {
        var talks = new Dictionary<string, BlockTalk>(StringComparer.Ordinal);
        TalkWorld? world = null;
        foreach (string id in OwnTalks.Ids(projectDir))
            try
            {
                var talk = OwnTalks.Read(projectDir, id);
                world ??= TalkWorld.Of(projectDir, dump: null);
                string? why = OwnTalkCheck.Problems(talk, world).Where(problem => problem.Stops)
                    .Select(problem => (problem.Step > 0 ? $"step {problem.Step}: " : "") + problem.Text).FirstOrDefault();
                talks[id] = new BlockTalk(why, [.. (talk.Maps ?? []).Select(map => map.Trim()).Where(map => map.Length > 0).Distinct(StringComparer.Ordinal)]);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException) { talks[id] = new BlockTalk(ex.Message, []); }
        return talks;
    }
}

/// <summary>The mod's own conversations in blocks: starting one, hearing one begin and end, and the one that is open.</summary>
public static partial class Blocks
{
    /// <summary>What is wrong with a conversation's name in a box, or null.</summary>
    static string? TalkNameProblem(string name) => name.Length == 0 ? "name the conversation: pick one from the list, or make one in the Dialog tab."
        : OwnIds.Valid(name) ? null : $"a conversation's name is letters and digits, a letter first, not {name}.";

    /// <summary>
    /// What a rule has to be told about the conversations it names: one the mod has not got or that is not finished, and one it
    /// starts that cannot start by itself where the rule runs. The rule is made all the same, since it may do more than that.
    /// </summary>
    /// <param name="talks">The project's, looked at only for a rule that names one.</param>
    public static List<string> TalkNotes(BlockRow row, IReadOnlyList<BlockRow> rows, Func<IReadOnlyDictionary<string, BlockTalk>> talks)
    {
        IReadOnlyDictionary<string, BlockTalk>? known = null;
        var notes = new List<string>();

        if (row.When.Kind is "talk-begins" or "talk-ends") Named(row.When.Arg, "so this rule never runs");
        foreach (var test in Tests(row.And).Where(test => test.Subject is "talk" or "event.talk"))
            if (test.Subject == "event.talk" || test.Value.Trim() != BlockValues.NoEquipment) Named(test.Value, "so it is never open");
        bool here = true;
        foreach (var action in row.Then)
        {
            if (action.Kind == "talk") Starts(action.Name, here);
            // (what this rule gives a function to start; what the function names itself is said on its own card)
            if (action is { Kind: "run", Inputs: { } given })
                foreach (var done in DoneThrough(action, rows).Where(done => done.Kind == "talk" && given.ContainsValue(done.Name))) Starts(done.Name, here);
            // (after these Link may be in another map than the one the rule began in)
            if (action.Kind is "wait" or "talk" or "travel") here = false;
        }
        return [.. notes.Distinct()];

        BlockTalk? Named(string text, string so)
        {
            string name = text.Trim();
            if (InputOf(name) is not null || TalkNameProblem(name) is not null) return null;
            known ??= talks();
            if (known.GetValueOrDefault(name) is not { } talk) notes.Add($"this mod has no conversation called {name}, {so}. Make it in the Dialog tab, or pick one from the list.");
            else if (talk.Unfinished is { } why) notes.Add($"the conversation {name} is not finished, {so}. In the Dialog tab: {why}");
            else return talk;
            return null;
        }

        void Starts(string name, bool here)
        {
            if (Named(name, "so it does not start, and nothing after it in the rule is done") is not { } talk) return;
            if (talk.Maps.Count == 0) notes.Add($"the conversation {name.Trim()} cannot start by itself, so the game script refuses it. Add a map under \"Can start by itself in\" in the Dialog tab.");
            else if (here && !talk.Maps.Any(map => MayRunIn(row, map)))
                notes.Add($"the conversation {name.Trim()} can start by itself in {string.Join(", ", talk.Maps)}, and this rule never runs there. Add this rule's map under \"Can start by itself in\" in the Dialog tab.");
        }
    }

    /// <summary>What a damage rule does besides, as a rule of its own; null for one that only changes the damage.</summary>
    public static BlockRow? OtherActions(DamageBlock rule) => ActionsOf(rule);

    /// <summary>Whether a rule's trigger and conditions leave it a chance to run in a map.</summary>
    static bool MayRunIn(BlockRow row, string map)
    {
        return (row.When.Kind != "map" || row.When.Arg.Trim() is not { Length: > 0 } arg || InputOf(arg) is not null || arg == map) && row.And.All(May);

        bool May(BlockCondition item) => item.IsGroup ? (item.Group == "any" ? item.Children.Count == 0 || item.Children.Any(May) : item.Children.All(May))
            : item.Subject != "map" || InputOf(item.Value) is not null || (item.Value.Trim() == map) == (item.Op != "ne");
    }

    /// <summary>The notes of every rule, function and damage rule that is complete, each with the name of its card.</summary>
    static IEnumerable<string> TalkWarnings(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock> rules, IEnumerable<int> complete,
        IEnumerable<int> completeRules, BlockProject project)
    {
        if (project.Talks is not { } talks) return [];
        return
        [
            .. complete.SelectMany(i => TalkNotes(rows[i], rows, () => talks.Value).Select(note => $"{NameOf(rows[i])}: {note}")),
            .. completeRules.SelectMany(j => ActionsOf(rules[j]) is { } then ? TalkNotes(then, rows, () => talks.Value).Select(note => $"{NameOf(rules[j])}: {note}") : []),
        ];
    }

    // ---- the code ----

    /// <summary>The first line of an action that what comes after it waits for, up to the function that holds the rest; null for any other.</summary>
    static string? BeforeRest(BlockAction action) => action.Kind switch
    {
        "wait" => $"wait({Number(action.Number)}, () => {{",
        "talk" => $"startTalk({NameCode(action.Name)}, () => {{",
        _ => null,
    };

    static readonly string[] TalkHelper =
    [
        "// Starts one of this mod's conversations. What the rule does after it is done when it is over, but not when it was refused",
        "// (the log says why), and not after the title screen.",
        "let titles = 0, onTitle = false;",
        "update.on(() => {",
        "  const now = state().mode === \"title\";",
        "  if (now && !onTitle) titles++;",
        "  onTitle = now;",
        "});",
        "function startTalk(name: string, then?: () => void) {",
        "  const before = titles;",
        "  let frames = 0;",
        "  // (one that is just over makes room for the next within two frames)",
        "  const soon = update.on(() => {",
        "    if (++frames < 2) return;",
        "    soon.off();",
        "    talks.start(name).then((how) => { if (how === \"ended\" && titles === before) then?.(); })",
        "      .catch((err) => log.error(`After the conversation ${name}: ${err}`));",
        "  });",
        "}",
        "",
    ];

    // ---- a conversation with another name ----

    /// <summary>Whether a rule or a damage rule of the mod names a conversation.</summary>
    /// <exception cref="InvalidOperationException">The blocks cannot be read.</exception>
    public static bool NamesTalk(string projectDir, string id)
    {
        if (!File.Exists(Path(projectDir))) return false;
        var kept = Read(projectDir);
        var (rows, rules) = WithNames(kept.Rows, kept.AllRules, "talk", TalkTriggers, new Dictionary<string, string> { [id] = id + "?" });
        return Serialize(rows, rules) != Serialize(kept.Rows, kept.AllRules);
    }

    static readonly string[] TalkTriggers = ["talk-begins", "talk-ends"];

    /// <summary>Has the mod's blocks say the new names of conversations, all at once, so that two can swap theirs. Null when none was named.</summary>
    /// <param name="names">The new name of each, by its old one.</param>
    /// <exception cref="InvalidOperationException">The blocks cannot be read, and are left as they are.</exception>
    public static BlocksSync? RenameTalks(string projectDir, IReadOnlyDictionary<string, string> names) => RenameIn(projectDir, "talk", TalkTriggers, names);
}
