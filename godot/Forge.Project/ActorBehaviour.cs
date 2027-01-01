using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A flag or other game data a behaviour tree reads or writes, by name where the tree gives one.</summary>
/// <param name="What">Setting (a node of a class that sets it) or reading (a query or selector).</param>
public sealed record BehaviourData(string Kind, string What, string Name);

/// <summary>One behaviour tree an actor uses, and a readable outline of it.</summary>
/// <param name="Role">What the actor uses it for: main action, brain, utility, special action, event, or one of its own.</param>
/// <param name="File">The tree's file, such as <c>AI/NpcKokiri.event.root.ainb</c>.</param>
/// <param name="Source">Where it was found: the actor's pack, the shared AI pack, or a loose file.</param>
/// <param name="Commands">The names of the places the tree can start at; for an event tree these are the actions flows ask for.</param>
/// <param name="Actions">What its nodes do, as readable names with how many nodes do it, most frequent first.</param>
/// <param name="Data">Game data the tree reads or writes by a name it holds as a constant.</param>
public sealed record BehaviourTree(string Role, string File, string Source, int Nodes, IReadOnlyList<string> Commands,
    IReadOnlyList<(string Action, int Count)> Actions, IReadOnlyList<BehaviourData> Data, string Problem = "");

/// <summary>What the dump says an actor does: the behaviour trees its components name and the ones its pack carries.</summary>
public sealed record ActorBehaviourReport(string Gyaml, IReadOnlyList<BehaviourTree> Trees, IReadOnlyList<string> Notes);

/// <summary>
/// Reads an actor's behaviour from the dump: the actor's component chain names the trees (the BSA component's slots)
/// and its pack carries some of its own; each is read as an AINB file and turned into an outline. Read only.
/// </summary>
public static class ActorBehaviour
{
    static readonly (string Key, string Role)[] Slots =
    [
        ("ActionSlotMainAin", "Main action"), ("ActionSlotSubAin", "Sub action"), ("ActionSlotSPAin", "Special action"),
        ("ActionSlotSP2Ain", "Special action 2"), ("ActionSlotSP3Ain", "Special action 3"), ("BrainAinPath", "Brain"),
        ("UtilityAinPath", "Utility"), ("PostSensorUtilityAinPath", "After sensing"),
        ("NoCalcSkipUtilityAin", "Utility that is never skipped"),
    ];

    public static ActorBehaviourReport Read(DumpFolder dump, string gyaml)
    {
        var notes = new List<string>();
        var trees = new List<BehaviourTree>();
        string pack = $"Pack/Actor/{gyaml}.pack.zs";
        if (gyaml.Contains('/') || gyaml.Contains('\\') || !(dump.Exists(pack) || dump.Exists(pack[..^3])))
            return new ActorBehaviourReport(gyaml, trees, ["The dump has no pack for this actor."]);
        var files = new SarcArchive(dump.Read(dump.Exists(pack) ? pack : pack[..^3]));
        var shared = new Lazy<SarcArchive?>(() => OpenShared(dump));
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (key, path) in BsaTrees(files, gyaml, notes))
        {
            string role = Slots.First(slot => slot.Key == key).Role;
            string file = "AI/" + Name(path) + ".ainb";
            if (seen.Add(file)) trees.Add(Outline(role, file, files, shared.Value, dump));
        }
        // What the actor's own pack carries beyond those: its event tree, the modules and sequences it adds.
        foreach (string name in files.Names.Where(name => name.StartsWith("AI/", StringComparison.Ordinal)
            && name.EndsWith(".ainb", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            if (seen.Add(name)) trees.Add(Outline(Kind(name), name, files, shared.Value, dump));
        return new ActorBehaviourReport(gyaml, trees, notes);
    }

    /// <summary>
    /// The components an actor has by their reference (<c>EventPerformerRef</c>) and the reference's file, through its
    /// <c>$parent</c> chain with the child's value in place of the parent's.
    /// </summary>
    public static Dictionary<string, string> Components(SarcArchive files, string gyaml)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        string member = $"Actor/{gyaml}.engine__actor__ActorParam.bgyml";
        for (int depth = 0; depth < 16 && files.TryRead(member, out var bytes); depth++)
        {
            if (Byml.Load(bytes) is not Dictionary<string, object?> parameters) break;
            foreach (var (key, value) in parameters.GetValueOrDefault("Components") as Dictionary<string, object?> ?? [])
                if (value is string { Length: > 0 } file) found.TryAdd(key, file);
            if (parameters.GetValueOrDefault("$parent") is not string parent) break;
            member = Member(parent);
        }
        return found;
    }

    /// <summary>The brain most characters of the game have, which keeps to a schedule.</summary>
    public const string UsualBrain = "NpcCommon.brain.root";

    /// <summary>The tree that decides what an actor does next, such as <c>NpcCommon.brain.root</c>, or empty for one without.</summary>
    public static string Brain(DumpFolder dump, string gyaml)
    {
        string pack = $"Pack/Actor/{gyaml}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return "";
        var files = new SarcArchive(dump.Read(pack));
        string? next = Components(files, gyaml).GetValueOrDefault("BSARef") is { } reference ? Member(reference) : null;
        for (int depth = 0; depth < 16 && next is not null && files.TryRead(next, out var bytes); depth++)
        {
            if (Byml.Load(bytes) is not Dictionary<string, object?> parameters) break;
            if (parameters.GetValueOrDefault("BrainAinPath") is string { Length: > 0 } path) return Name(path);
            next = parameters.GetValueOrDefault("$parent") is string parent ? Member(parent) : null;
        }
        return "";
    }

    /// <summary>The BSA component's tree slots, through the actor's component chain, the child's value first.</summary>
    static IEnumerable<(string Key, string Path)> BsaTrees(SarcArchive files, string gyaml, List<string> notes)
    {
        string? reference = null;
        string member = $"Actor/{gyaml}.engine__actor__ActorParam.bgyml";
        for (int depth = 0; depth < 16 && reference is null && files.TryRead(member, out var bytes); depth++)
        {
            if (Byml.Load(bytes) is not Dictionary<string, object?> parameters) break;
            if ((parameters.GetValueOrDefault("Components") as Dictionary<string, object?>)
                ?.GetValueOrDefault("BSARef") is string found) reference = found;
            if (parameters.GetValueOrDefault("$parent") is not string parent) break;
            member = Member(parent);
        }
        if (reference is null) yield break;
        if (!files.TryRead(Member(reference), out var param) || Byml.Load(param) is not Dictionary<string, object?> bsa)
        {
            notes.Add("The BSA component's file is not in the actor's pack.");
            yield break;
        }
        foreach (var (key, _) in Slots)
            if (bsa.GetValueOrDefault(key) is string { Length: > 0 } path) yield return (key, path);
    }

    /// <summary>A component reference as the member of the actor's pack that holds it.</summary>
    public static string Member(string reference)
    {
        string path = reference.TrimStart('?');
        if (path.StartsWith("Work/", StringComparison.Ordinal)) path = path["Work/".Length..];
        return path.EndsWith(".gyml", StringComparison.Ordinal) ? path[..^".gyml".Length] + ".bgyml" : path;
    }

    /// <summary><c>Work/AI/Root/NpcCommon.action.root.ain</c> names the tree <c>NpcCommon.action.root</c>.</summary>
    static string Name(string path)
    {
        string name = path[(path.LastIndexOf('/') + 1)..];
        return name.EndsWith(".ain", StringComparison.Ordinal) ? name[..^".ain".Length] : name;
    }

    static string Kind(string file)
    {
        string name = file[(file.LastIndexOf('/') + 1)..];
        if (name.Contains(".event.", StringComparison.Ordinal)) return "Event actions";
        if (name.Contains(".module.", StringComparison.Ordinal)) return "Module";
        if (name.Contains(".actionseq.", StringComparison.Ordinal)) return "Action sequence";
        return "Tree of its own";
    }

    static SarcArchive? OpenShared(DumpFolder dump)
    {
        string? pack = dump.Files("Pack", "AI.Global.*.pack*").OrderBy(path => path, StringComparer.Ordinal).LastOrDefault();
        return pack is null ? null : new SarcArchive(dump.Read(pack));
    }

    static BehaviourTree Outline(string role, string file, SarcArchive own, SarcArchive? shared, DumpFolder dump)
    {
        byte[]? bytes = null;
        string source = "";
        if (own.TryRead(file, out var inOwn)) (bytes, source) = (inOwn, "the actor's pack");
        else if (shared is not null && shared.TryRead(file, out var inShared)) (bytes, source) = (inShared, "the shared AI pack");
        else if (new[] { file, file + ".zs" }.FirstOrDefault(dump.Exists) is { } loose) (bytes, source) = (dump.Read(loose), "a loose file");
        if (bytes is null) return new BehaviourTree(role, file, "", 0, [], [], [], "The tree is not in the dump.");
        try
        {
            return Summarize(role, file, source, AinbFile.Read(bytes));
        }
        catch (ImportException exc)
        {
            return new BehaviourTree(role, file, source, 0, [], [], [], exc.Message);
        }
    }

    /// <summary>Counts the actions a tree's nodes do and collects the game data names it holds.</summary>
    public static BehaviourTree Summarize(string role, string file, string source, AinbFile tree)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var data = new List<BehaviourData>();
        foreach (var node in tree.Nodes)
        {
            string title = node.Kind == 0 ? Humanize(node.Name) : node.Title;
            counts[title] = counts.GetValueOrDefault(title) + 1;
            if (node.Kind != 0) continue;
            foreach (var parameter in node.Params.Where(item => item.Type == "string" && item.Value is string { Length: > 0 }
                && Regex.IsMatch(item.Name, "GameData|Flag", RegexOptions.CultureInvariant)))
                data.Add(new BehaviourData(DataKind(node.Name), Access(node.Name), (string)parameter.Value!));
            // A constant the node is given as an input, not bound to another node, the blackboard or an expression.
            foreach (var input in node.Inputs.Where(item => item.Type == "string" && item.From < 0
                && !item.OnBlackboard && !item.FromExpression && item.Value is string { Length: > 0 }
                && Regex.IsMatch(item.Name, "GameData|Flag", RegexOptions.CultureInvariant)))
                data.Add(new BehaviourData(DataKind(node.Name), Access(node.Name), (string)input.Value!));
        }
        return new BehaviourTree(role, file, source, tree.Nodes.Count, [.. tree.Commands.Select(command => command.Name)],
            [.. counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => (pair.Key, pair.Value))],
            [.. data.Distinct().OrderBy(item => item.Name, StringComparer.Ordinal)]);
    }

    static string DataKind(string cls) => cls.Contains("Bool", StringComparison.Ordinal) ? "flag"
        : cls.Contains("Int", StringComparison.Ordinal) ? "number" : "data";

    static string Access(string cls) =>
        Regex.IsMatch(cls, "^(OneShot|Execute)(Set|Add|Sub)|Set") ? "sets"
        : Regex.IsMatch(cls, "Query|Selector|Check|Is|Get") ? "reads" : "uses";

    /// <summary><c>OneShotSetNonStructGameDataBool</c> as <c>One shot: set non struct game data bool</c>.</summary>
    public static string Humanize(string cls)
    {
        string words = Regex.Replace(cls, "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ").ToLowerInvariant();
        foreach (var (prefix, label) in new[] { ("one shot ", "one shot: "), ("oneshot ", "one shot: "), ("execute ", "runs: "),
            ("selector ", "choose: "), ("query ", "asks: "), ("event ", "event: ") })
            if (words.StartsWith(prefix, StringComparison.Ordinal)) return label + words[prefix.Length..];
        return words;
    }

    /// <summary>The trees of the shared AI pack that name an event, for a link from a conversation: not read yet.</summary>
    public static string Describe(BehaviourTree tree) =>
        $"{tree.Role}: {tree.File} ({tree.Nodes} nodes, {tree.Commands.Count} commands)";
}
