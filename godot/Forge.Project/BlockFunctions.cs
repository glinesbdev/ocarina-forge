using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Functions made of blocks: a row whose trigger is <c>function</c>, with conditions and actions like any other, that a
/// <c>run</c> action runs by its name. The mod keeps its own (they are rows of its file); <see cref="BlockLibrary"/> keeps the
/// ones the user takes from mod to mod.
/// </summary>
public static partial class Blocks
{
    public static readonly BlockKind FunctionRuns = new("function-runs", "a rule runs this function",
        "a function of the generated script", "state.read", BlockStatus.Proven,
        "Run in a game by the owner (2026-12-23): functions, without and with inputs, did what their cards say.");
    public static readonly BlockKind RunFunction = new("run-function", "run a function",
        "a call of a function of the generated script", "state.read", BlockStatus.Proven,
        "Runs the function's conditions and actions there, in the rule's order. Run in a game by the owner (2026-12-23), without and with inputs.");

    static readonly Regex FunctionName = new(@"^[A-Za-z][A-Za-z0-9_ ]{0,47}$", RegexOptions.Compiled);

    /// <summary>The functions the generated helpers export: what the rules' code can call.</summary>
    static readonly HashSet<string> HelperNames =
    [
        "when", "listen", "itself", "read", "stat", "magic", "worn", "putOnNow", "ready", "onlyWhile", "held", "mostOf", "setFlag", "giveItem", "takeItem", "putOn", "giveAndPutOn",
        "takeOff", "near", "at", "spawnAt", "actorsByKey", "actorsNear", "changeActors", "showActors", "setWorld", "giveRupees",
        "changeLink", "wait", "afterPlay", "everyPlay", "whenLoaded", "clock", "atTime", "reaches", "worldIs", "naviSays", "playSound", "stopSound", "showMessage",
        "goTo", "own", "startTalk", "defeated", "allDefeated", "doing", "goesTo", "clockText", "nameOf", "withNames",
        "hideHud", "showHud", "isHudHidden", "whenUsed", "addToFlag", "actorSound", "mark", "unmark", "spotOf", "areaSpots",
        "showPrompt", "hidePrompt", "promptPressed", "showGiven", "gameShows",
    ];

    /// <summary>What a script imports from Longshot: the name, how its use reads in the code, and the module (a default export has no braces).</summary>
    static readonly (string Name, string Use, string Module, bool Default)[] Imports =
    [
        ("flags", @"flags\.", "longshot/game", false), ("flagChanged", @"flagChanged\.", "longshot/game", false),
        ("mapLoaded", @"mapLoaded\.", "longshot/game", false), ("state", @"state\(\)", "longshot/game", false),
        ("update", @"update\.", "longshot/game", false), ("after", @"after\(", "longshot/game", false),
        ("layer as mapLayer", @"mapLayer\(", "longshot/map", false), ("pageAt", @"pageAt\(", "longshot/map", false),
        ("MapAnchor", @"MapAnchor\b", "longshot/ui", false), ("Box", @"\bjsx\(Box\b", "longshot/ui", false), ("Text", @"\bjsx\(Text\b", "longshot/ui", false), ("mount", @"\bmount\(", "longshot/ui", false), ("jsx", @"\bjsx\(", "longshot/ui/jsx-runtime", false),
        ("songPlayed", @"songPlayed\.", "longshot/game", false), ("saveWriting", @"saveWriting\.", "longshot/game", false), ("save", @"save\.", "longshot/storage", false),
        ("navi", @"navi\.", "longshot/navi", true), ("audio", @"audio\.", "longshot/audio", true), ("notify", @"notify\(", "longshot/ui", false),
        ("hideGameHud", @"hideGameHud\(", "longshot/ui", false), ("setHudVisibility", @"setHudVisibility\(", "longshot/ui", false), ("showActionPrompt", @"showActionPrompt\(", "longshot/ui", false), ("pad", @"\bpad\.", "longshot/input", false),
        ("NotAvailableError", @"NotAvailableError\b", "longshot", false),
        ("self", @"self\b", "longshot/mods", false),
        ("log", @"log\.", "longshot/log", true),
        ("items", @"items\.", "longshot/items", true), ("player", @"player\b", "longshot/player", true),
        ("actors", @"actors\.", "longshot/actors", true), ("world", @"world\.", "longshot/world", true),
        ("cutscenes", @"cutscenes\.", "./" + Cutscenes.Generated, false),
        ("talks", @"talks\.", "./" + OwnTalks.Generated, false), ("quests", @"quests\.", "./" + OwnQuests.Generated, false),
        ("screens", @"screens\.", "./" + OwnScreens.Generated, false),
        ("areas", @"areas\.", "./" + TriggerAreas.Generated, false), ("sounds", @"sounds\.", "./" + PlacedSounds.Generated, false),
        // (the helpers have items of Longshot's beside it)
        ("items as ownItems", @"ownItems\b", "./" + OwnItemEvents.Generated, false), ("kept", @"kept\.", "./" + KeptFlags.Generated, false),
        ("read as texts", @"texts\.", "longshot/content", false),
        ("damageDealt", @"damageDealt\.", "longshot/rules", false), ("damageTaken", @"damageTaken\.", "longshot/rules", false),
    ];

    /// <summary>The words a function of the generated script cannot have as its name: the language's, and what the script uses itself.</summary>
    static readonly HashSet<string> Taken =
    [
        .. HelperNames, .. Imports.Select(item => item.Name), "abstract", "any", "arguments", "as", "async", "await", "boolean", "break",
        "case", "catch", "class", "const", "continue", "debugger", "declare", "default", "delete", "do", "else", "enum", "eval", "export",
        "extends", "false", "finally", "for", "from", "function", "get", "if", "implements", "import", "in", "instanceof", "interface",
        "is", "let", "module", "namespace", "never", "new", "null", "number", "object", "of", "package", "private", "protected", "public",
        "require", "return", "set", "static", "string", "super", "switch", "symbol", "this", "throw", "true", "try", "type", "typeof",
        "undefined", "unknown", "var", "void", "while", "with", "yield", "console", "globalThis",
    ];

    /// <summary>A function's name as the code has it: "heal Link a bit" is <c>healLinkABit</c>, and a word the code uses itself has <c>my</c> before it.</summary>
    public static string FunctionId(string name)
    {
        string joined = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        if (joined.Length == 0) return "";
        string id = char.ToLowerInvariant(joined[0]) + joined[1..];
        return Taken.Contains(id) ? "my" + joined : id;
    }

    /// <summary>A new function: a row that a rule runs by its name.</summary>
    public static BlockRow NewFunction(string name) => NewRow("function", name, null);

    /// <summary>A name for a new function that no other has: "my function", "my function 2"...</summary>
    public static string FreeFunctionName(IReadOnlyList<BlockRow> rows)
    {
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? "my function" : $"my function {n}";
            if (FunctionOf(rows, name) is null) return name;
        }
    }

    /// <summary>What a row does, each action in words.</summary>
    public static IEnumerable<string> PhrasesOf(BlockRow row) => row.Then.Select(Phrase);

    // ---- copies ----

    /// <summary>The name of a copied card; none when it had none.</summary>
    public static string? CopyName(string? name) => CleanName(name) is { Length: > 0 } had ? CleanName(had) + " (copy)" is { Length: <= MaxName } copy ? copy : had : null;

    /// <summary>A copy of a row. A function's has a name of its own: "heal Link 2", then "heal Link 3".</summary>
    public static BlockRow CopyOf(BlockRow row, IReadOnlyList<BlockRow> rows)
    {
        var copy = row with { Name = CopyName(row.Name) };
        if (row.When.Kind != "function" || row.When.Arg.Trim().Length == 0) return copy;
        string stem = Regex.Replace(row.When.Arg.Trim(), @" \d+$", "");
        for (int n = 2; ; n++)
        {
            string end = $" {n}", name = stem[..Math.Min(stem.Length, 48 - end.Length)].TrimEnd() + end;
            if (FunctionOf(rows, name) is null) return copy with { When = row.When with { Arg = name } };
        }
    }

    /// <summary>The conditions with the one at <paramref name="path"/> (a group with all it holds) there twice, the copy after it.</summary>
    public static List<BlockCondition> CopyAt(IReadOnlyList<BlockCondition> items, IReadOnlyList<int> path)
    {
        var list = items.ToList();
        if (path.Count == 0 || path[0] < 0 || path[0] >= list.Count) return list;
        if (path.Count == 1) list.Insert(path[0] + 1, list[path[0]]);
        else list[path[0]] = list[path[0]] with { Items = CopyAt(list[path[0]].Children, [.. path.Skip(1)]) };
        return list;
    }

    public static IEnumerable<BlockRow> FunctionsOf(IEnumerable<BlockRow> rows) => rows.Where(row => row.When.Kind == "function");

    /// <summary>The function a name runs; null when there is none.</summary>
    public static BlockRow? FunctionOf(IEnumerable<BlockRow> rows, string name) =>
        FunctionId(name) is { Length: > 0 } id ? FunctionsOf(rows).FirstOrDefault(row => FunctionId(row.When.Arg) == id) : null;

    /// <summary>The functions some actions run, and those they run in turn, each once.</summary>
    public static List<BlockRow> FunctionsRun(IEnumerable<BlockAction> actions, IReadOnlyList<BlockRow> rows)
    {
        var found = new List<BlockRow>();
        void Add(IEnumerable<BlockAction> list)
        {
            foreach (var action in list.Where(action => action.Kind == "run"))
                if (FunctionOf(rows, action.Name) is { } function && !found.Contains(function))
                {
                    found.Add(function);
                    Add(function.Then);
                }
        }
        Add(actions);
        return found;
    }

    /// <summary>Every action that ran a function under its old name, running it under the new one.</summary>
    public static List<BlockAction> Renamed(IReadOnlyList<BlockAction> actions, string from, string to)
    {
        string id = FunctionId(from);
        return [.. actions.Select(action => action.Kind == "run" && id.Length > 0 && FunctionId(action.Name) == id ? action with { Name = to } : action)];
    }

    /// <summary>
    /// What is wrong with each row and rule, the rows first: its own problems, then what only the others show (a function that
    /// is not there, is not complete, has another's name, or runs itself), then what the project has not got.
    /// </summary>
    /// <param name="project">The project they are of. Null when it is not known, and then only the rules themselves are looked at.</param>
    public static List<IReadOnlyList<string>> AllProblems(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null, BlockProject? project = null)
    {
        rules ??= [];
        var all = rows.Select(ProblemsOf).Concat(rules.Select(ProblemsOf)).ToList();
        List<IReadOnlyList<BlockAction>> actions = [.. rows.Select(row => row.Then), .. rules.Select(rule => rule.AllThen)];
        var seen = new HashSet<string>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].When.Kind != "function" || FunctionId(rows[i].When.Arg) is not { Length: > 0 } id) continue;
            if (!seen.Add(id)) all[i].Add($"Another function is called {rows[i].When.Arg.Trim()} already (capitals and spaces do not tell them apart).");
            if (FunctionsRun(rows[i].Then, rows).Any(function => FunctionId(function.When.Arg) == id))
                all[i].Add("The function runs itself, by its own actions or through another function, and would never end.");
        }
        for (int i = 0; i < all.Count; i++)
            foreach (string name in actions[i].Where(action => action.Kind == "run").Select(action => action.Name.Trim()).Where(name => name.Length > 0).Distinct())
                if (FunctionOf(rows, name) is null) all[i].Add($"There is no function called {name}: add it, or pick one from the list.");
        foreach (var (row, i) in rows.Select((row, i) => (row, i)).Where(entry => entry.row.When.Kind == "function")) all[i].AddRange(UseProblems(row, rows));
        // What a rule gives a function's inputs is checked where the function uses it (one that has problems of its own is not looked into).
        var sick = rows.Where((_, i) => all[i].Count > 0).ToHashSet(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < all.Count; i++)
            if ((i < rows.Count ? rows[i] : ActionsOf(rules[i - rows.Count])) is { } from)
                all[i].AddRange(RunProblems(from, rows, sick.Contains));
        if (project is not null)
            for (int i = 0; i < all.Count; i++)
                all[i].AddRange(i < rows.Count ? ProjectProblems(rows[i], rows, project) : ProjectProblems(rules[i - rows.Count], rows, project));
        // What runs a function that is left out is left out too, and so on until nothing changes.
        var broken = new HashSet<(int, string)>();
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < all.Count; i++)
                foreach (var function in FunctionsRun(actions[i], rows))
                {
                    int at = rows.ToList().FindIndex(row => ReferenceEquals(row, function));
                    if (at == i || all[at].Count == 0 || !broken.Add((i, FunctionId(function.When.Arg)))) continue;
                    all[i].Add($"The function {function.When.Arg.Trim()} is not complete.");
                    again = true;
                }
        }
        return [.. all];
    }

    /// <summary>The code with its comments and the words of its texts taken out, so that only what runs is left.</summary>
    static string Bare(IEnumerable<string> code)
    {
        string text = string.Join('\n', code.Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        text = Regex.Replace(text, @"`(?:\\.|[^`\\])*`", found => string.Join(' ', Regex.Matches(found.Value, @"(?<!\\)\$\{([^}]*)\}").Select(hole => hole.Groups[1].Value)));
        return Regex.Replace(text, "\"(?:\\\\.|[^\"\\\\])*\"", "\"\"");
    }

    /// <summary>The import lines for what a script's code uses of Longshot (each import asks for its module's permission, so none is there for nothing).</summary>
    static List<string> ImportsOf(IEnumerable<string> code)
    {
        string bare = Bare(code);
        return [.. Imports.Where(item => Regex.IsMatch(bare, @"(?<![\w.])" + item.Use)).GroupBy(item => item.Module)
            .Select(group => $"import {(group.First().Default ? group.First().Name : $"{{ {string.Join(", ", group.Select(item => item.Name))} }}")} from \"{group.Key}\";")];
    }

    /// <summary>The line that imports the helpers the rules' code calls; none when it calls none.</summary>
    static List<string> HelperImport(IEnumerable<string> code, IEnumerable<string> helpers)
    {
        string bare = Bare(code);
        var made = helpers.Select(line => Regex.Match(line, @"^export function (\w+)\(")).Where(found => found.Success).Select(found => found.Groups[1].Value);
        var used = made.Where(name => Regex.IsMatch(bare, $@"(?<![\w.]){name}\(")).Order(StringComparer.Ordinal).ToList();
        return used.Count == 0 ? [] : [$"import {{ {string.Join(", ", used)} }} from \"./{GeneratedHelpers}\";"];
    }
}
