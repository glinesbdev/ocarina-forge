using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>What an author said of one placed actor under "Switches and doors".</summary>
/// <param name="Path">Its node, for messages.</param>
/// <param name="Bank">The map's file it is in.</param>
/// <param name="Actor">Its kind, by the game's name.</param>
public sealed record SwitchTie(string Path, string Bank, ulong Hash, string Actor)
{
    /// <summary>The flag it turns on, or empty.</summary>
    public string TurnsOn { get; init; } = "";

    /// <summary>The flags that all have to be on for it to open or appear.</summary>
    public IReadOnlyList<string> Waits { get; init; } = [];

    /// <summary>A torch that burns from the start. It turns nothing on.</summary>
    public bool Lit { get; init; }

    /// <summary>For a counter: the placements it links to.</summary>
    public IReadOnlyList<ulong> Counted { get; init; } = [];
}

/// <summary>
/// The logic Forge writes for switches and doors: one small module (<c>Logic/ForgeTie_*.logic.module.ainb</c>) and one logic group for
/// each tied actor. A module holds its actor and flags, never a second actor, so the flag is the only wire between a switch and a door:
/// blocks, conversations and scripts can use it, and the two can stand in different maps.
/// </summary>
public static class SwitchTies
{
    /// <summary>The metadata of a node: the flag it turns on, the flags it waits for, and that it burns from the start.</summary>
    public const string TurnsOnMeta = "ocarina_turns_on", WaitsMeta = "ocarina_waits_for", LitMeta = "ocarina_lit";

    const string Word = "ForgeTie";

    /// <summary>The nodes of a tied actor's module: the flags it asks for, the actor, then what it sets.</summary>
    /// <param name="instance">The placement's <c>Id</c> in its logic group.</param>
    /// <param name="remembers">
    /// Its own flag shows it as done already when its map loads. Not for a flag that resets on load: as the map loads that one still has the
    /// value from before, and a switch that comes back pressed by it would turn it on again.
    /// </param>
    public static IReadOnlyList<LogicNode> Nodes(SwitchUse use, SwitchTie tie, string instance, bool remembers)
    {
        var nodes = new List<LogicNode>();
        var shape = use.Shape;
        string turns = use.Turns is null || (tie.Lit && use.Lights) ? "" : tie.TurnsOn;
        var fed = new Dictionary<string, (int From, int Output)>(StringComparer.Ordinal);
        if (turns.Length > 0 && remembers && use.Turns!.Remembers.Count > 0)
        {
            foreach (string input in use.Turns.Remembers) fed[input] = (nodes.Count, 0);
            nodes.Add(LogicModuleWriter.FlagIsOn(turns));
        }
        var waits = use.Reacts is null ? [] : tie.Waits.Distinct(StringComparer.Ordinal).ToList();
        if (waits.Count > 0)
        {
            var asked = waits.Select((_, i) => (nodes.Count + i, 0)).ToList();
            nodes.AddRange(waits.Select(LogicModuleWriter.FlagIsOn));
            var source = asked[0];
            if (asked.Count > 1)
            {
                source = (nodes.Count, 1); // (its outputs are False and True)
                nodes.Add(new LogicNode("OperateAND", [], [new LogicInput("BoolMulti", false) { Sources = asked }, new LogicInput("UpdateOnce", false)], ["False", "True"]));
            }
            foreach (string input in use.Reacts!.Inputs) fed[input] = source;
        }
        int actor = nodes.Count;
        nodes.Add(new LogicNode(shape.Class, [("InstanceName", instance)], [.. shape.Inputs.Select(Input)],
            [.. shape.Outputs.Select(output => output.Type == "bool" ? output.Name : $"{output.Type}:{output.Name}")]));
        if (turns.Length > 0)
        {
            nodes.Add(Set(turns, use.Turns!.On, true));
            if (use.Turns.Off is { } off) nodes.Add(Set(turns, off, false));
        }
        return nodes;

        LogicNode Set(string flag, string output, bool on) => new(on ? "TriggerGameDataSetBoolTrue" : "TriggerGameDataSetBoolFalse", [],
            [new("GameDataArrayIndex", -1), new("IsDrive", false, actor, shape.Output(output)), new("GameDataNameBool", flag)], []);

        LogicInput Input(LogicPin pin)
        {
            object own = pin.Default ?? pin.Name switch { "Logic_Create" => true, _ => pin.Type switch { "int" => 0, "float" => 0f, _ => (object)false } };
            if (fed.TryGetValue(pin.Name, out var source)) return new LogicInput(pin.Name, own, source.From, source.Output);
            if (use.Counts && pin.Name == "MaxNum") return new LogicInput(pin.Name, tie.Counted.Count) { Told = true };
            if (use.Lights && tie.Lit && use.Turns!.Remembers.Contains(pin.Name)) return new LogicInput(pin.Name, true) { Told = true };
            return new LogicInput(pin.Name, own) { Told = pin.Default is null };
        }
    }

    /// <summary>
    /// Adds the groups of the tied actors to their maps' files and gives the modules. What cannot be done is said, by node, and left out.
    /// </summary>
    /// <param name="flags">The project's own flags.</param>
    /// <param name="added">Every flag the mod adds, by the hash of its name, with its kind.</param>
    /// <param name="named">Whether the mod's scripts, blocks or conversations name a flag.</param>
    /// <param name="changes">Gives the changes of a file, made when it has none.</param>
    public static List<(string Path, byte[] Data)> Add(DumpFolder dump, string modId, IReadOnlyList<SwitchTie> ties, IReadOnlyList<ProjectFlag> flags,
        IReadOnlyDictionary<uint, string> added, Func<string, bool> named, Func<string, BankChanges> changes, List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        if (ties.Count == 0) return files;
        var game = ProjectFlags.Game(dump, out _);
        var known = flags.ToDictionary(flag => flag.Name, StringComparer.Ordinal);
        var used = new HashSet<ulong>(ties.Select(tie => tie.Hash));
        var done = new List<SwitchTie>();
        foreach (var file in ties.GroupBy(tie => tie.Bank, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var root = dump.ReadByml(file.Key) as Dictionary<string, object?>;
            var held = PlacementMap.ReadGroups(root, file.Key).SelectMany(group => group.Members).ToHashSet();
            var change = changes(file.Key);
            var brought = change.Groups.SelectMany(group => Members(group.Group)).ToHashSet();
            foreach (var tie in file.OrderBy(tie => tie.Path, StringComparer.Ordinal))
            {
                var use = SwitchUses.Of(dump, tie.Actor, out string why);
                string? not = use is null ? why
                    : file.Key.Contains("_Dynamic.", StringComparison.Ordinal) ? Dynamic
                    : held.Contains(tie.Hash) || brought.Contains(tie.Hash) ? Grouped
                    : tie.TurnsOn.Length > 0 && use.Turns is null ? "This kind of actor turns nothing on."
                    : tie.Waits.Count > 0 && use.Reacts is null ? "This kind of actor waits for nothing."
                    : tie.Waits.Contains(tie.TurnsOn, StringComparer.Ordinal) ? "It waits for the flag it turns on itself."
                    : (tie.TurnsOn.Length > 0 ? Problem(tie.TurnsOn, set: true) : null) ?? tie.Waits.Select(flag => Problem(flag, set: false)).FirstOrDefault(found => found is not null);
                if (not is not null)
                {
                    warnings.Add($"{tie.Path}: what it has under Switches and doors is not exported. {not}");
                    continue;
                }
                if (use!.Counts && tie.Counted.Count == 0)
                {
                    warnings.Add($"{tie.Path}: a counter counts the enemies it links to, and this one links to none. Add them under Connections.");
                    continue;
                }
                // (by the node and not by its number: a second export writes the same names)
                string name = $"{Word}_{Murmur3.Hash32($"{modId}\n{tie.Bank}\n{tie.Path}\n{tie.Hash:x16}"):x8}", instance = $"{tie.Actor}_{tie.Hash & 0xFFFF:x4}";
                files.Add(($"romfs/Logic/{name}.logic.module.ainb", LogicModuleWriter.Write(name + ".logic.module",
                    Nodes(use, tie, instance, !(known.GetValueOrDefault(tie.TurnsOn)?.Resets ?? false)))));
                ulong hash = NewPlacements.NewHash($"{modId}\n{tie.Bank}\n{tie.Path}\ntie", used);
                change.Groups.Add(new GroupAddition(hash, name, new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Hash"] = new BymlU64(hash),
                    ["Logic"] = $"Logic/Module/{Word}/{name}.logic.module.ain",
                    ["References"] = new List<object?>
                    {
                        new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = instance, ["Path"] = instance, ["Reference"] = new BymlU64(tie.Hash) },
                    },
                }, root?.ContainsKey("AiGroups") != true && change.Groups.Count == 0));
                if (use.Counts) Together([tie.Hash, .. tie.Counted], root, change);
                done.Add(tie);
            }
        }
        var turned = done.Where(tie => !tie.Lit).Select(tie => tie.TurnsOn).ToHashSet(StringComparer.Ordinal);
        foreach (var flag in done.SelectMany(tie => tie.Waits.Distinct().Select(flag => (flag, tie.Path))).GroupBy(item => item.flag, item => item.Path, StringComparer.Ordinal))
            if (known.ContainsKey(flag.Key) && !turned.Contains(flag.Key) && !named(flag.Key))
                warnings.Add($"{string.Join(", ", flag.Take(3))}: waits for {flag.Key}, and nothing in this mod turns that flag on.");
        return files;

        string? Problem(string flag, bool set) => SwitchTies.Problem(flag, set, known, added, game);
    }

    /// <summary>Why a flag cannot be used for a switch or a door, or null.</summary>
    /// <param name="set">It is to be turned on, not only asked for.</param>
    /// <param name="added">Every flag the mod adds, by the hash of its name, with its kind.</param>
    internal static string? Problem(string flag, bool set, IReadOnlyDictionary<string, ProjectFlag> known, IReadOnlyDictionary<uint, string> added, IReadOnlyDictionary<uint, string> game)
    {
        uint hash = Murmur3.Hash32(flag);
        string? kind = known.TryGetValue(flag, out var own) ? own.Number ? "int" : "bool" : added.GetValueOrDefault(hash) ?? game.GetValueOrDefault(hash);
        return kind is null ? $"The project has no flag {flag}. Make it in the Flags dock, or choose another."
            : !kind.Equals("bool", StringComparison.OrdinalIgnoreCase) ? $"{flag} is no on/off flag."
            : set && game.ContainsKey(hash) ? $"{flag} is a flag of the game's own, which would change the game's story. Use one of your own."
            : null;
    }

    /// <summary>Why an actor of the map's dynamic file cannot be tied: none of the game's has a logic group.</summary>
    public const string Dynamic = "The game keeps this one in the map's dynamic file, where no actor has logic. Duplicate it (Ctrl+D), set this on the copy, and delete the first.";

    /// <summary>Why an actor of one of the game's logic groups cannot be tied: none of the game's is in two.</summary>
    public const string Grouped = "The game's own logic runs this one already, and an actor cannot have two. Duplicate it (Ctrl+D), set this on the copy, and delete the first.";

    /// <summary>
    /// The game has each of its counters come and go together with the enemies it counts (70 of 71). So has a new one, unless one of them
    /// is in such a list already.
    /// </summary>
    internal static void Together(ulong[] all, Dictionary<string, object?>? root, BankChanges change)
    {
        foreach (string key in new[] { "SimultaneousGroups", "FarDeleteGroups" })
        {
            var listed = (root?.GetValueOrDefault(key) as List<object?> ?? []).OfType<List<object?>>().SelectMany(list => list.Select(PlacementMap.Hash))
                .Concat(change.Lists.Where(list => list.Key == key).SelectMany(list => list.Members)).ToHashSet();
            if (all.Any(listed.Contains)) continue;
            change.Lists.Add(new ListAddition(key, all, root?.ContainsKey(key) != true && !change.Lists.Any(list => list.Key == key)));
        }
    }

    /// <summary>Whether something of the project's besides its maps names a flag: a script, a block, a conversation. The files are read at the first question.</summary>
    public static Func<string, bool> NamedIn(string projectDir)
    {
        string root = Path.Combine(projectDir, ModOverlay.Folder);
        var texts = new Lazy<List<string>>(() => !Directory.Exists(root) ? [] :
        [
            .. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(file => Path.GetExtension(file) is ".ts" or ".js" or ".json" && !file.EndsWith(".d.ts", StringComparison.Ordinal)
                    // (what lists every flag says nothing of who turns one on)
                    && Path.GetFileName(file) is not (ProjectFlags.FileName or KeptFlags.Generated))
                .Select(File.ReadAllText),
        ]);
        return flag => texts.Value.Any(text => text.Contains(flag, StringComparison.Ordinal));
    }

    internal static IEnumerable<ulong> Members(IReadOnlyDictionary<string, object?> group) =>
        (group.GetValueOrDefault("References") as List<object?> ?? []).OfType<Dictionary<string, object?>>().Select(member => PlacementMap.Hash(member.GetValueOrDefault("Reference")));

    /// <summary>
    /// A name for the flag of a switch: the mod's, then the node's without the number the game's placements have at the end. No other flag of
    /// the project or the game has it.
    /// </summary>
    public static string NewName(string modId, string node, Func<string, bool> taken)
    {
        string mod = Words(modId.Split('/')[^1]), at = Words(System.Text.RegularExpressions.Regex.Replace(node, "_[0-9a-f]{8,16}(?=_?[0-9]*$)", ""));
        string name = mod.Length == 0 ? at : $"{mod}_{at}";
        if (!taken(name)) return name;
        for (int i = 2; ; i++) if (!taken($"{name}_{i}")) return $"{name}_{i}";

        // ("my-mod" is MyMod; a node's own underscores stay)
        static string Words(string text) => string.Concat(System.Text.RegularExpressions.Regex.Split(text, "[^A-Za-z0-9_]+").Where(word => word.Length > 0)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }
}
