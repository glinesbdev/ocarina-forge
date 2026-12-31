using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Boxes that hold several names: the actors a rule waits for, those a condition asks about, and the list a rule gives a
/// function. The file keeps them as one text with commas (<c>:Bubble1, :Bubble2</c>), so one name reads as it always has, and the
/// editor shows a box for each. A function's input is a list when its card says what of (<see cref="BlockInput.List"/>): a box
/// that takes one thing then does what it does for each of the list, and one that takes several takes the list whole.
/// </summary>
public static partial class Blocks
{
    /// <summary>The most names one list has.</summary>
    public const int MostNames = 32;

    /// <summary>What a function's input can be a list of: the kind of box its names fit, the words for them, and for one.</summary>
    public static readonly (string Kind, string Words, string One)[] ListKinds =
    [
        ("actor", "actors or objects", "an actor"), ("item", "items", "an item"), ("flag", "flags", "a flag"), ("quest", "quests", "a quest"),
        ("map", "maps", "a map"), ("area", "trigger areas", "a trigger area"), ("sound", "sounds", "a sound"), ("screen", "screens", "a screen"),
        ("hud", "parts of the game's HUD", "a part of the game's HUD"), ("map-sound", "sounds placed in maps", "a sound placed in a map"),
    ];

    /// <summary>The names in a box that takes several, without the empty ones.</summary>
    public static List<string> NamesOf(string? text) => [.. (text ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0)];

    /// <summary>Several names as one box keeps them.</summary>
    public static string Joined(IEnumerable<string> names) => string.Join(", ", names.Select(name => name.Trim()).Where(name => name.Length > 0));

    /// <summary>Several names as a sentence shows them: "A, B or C".</summary>
    public static string ListWords(string text, string last)
    {
        var names = NamesOf(text).Select(Shown).ToList();
        return names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} {last} {names[^1]}";
    }

    /// <summary>A name, or each of several, as a sentence shows it (<see cref="Shown"/>).</summary>
    static string ShownAll(string text) => text.Contains(',') ? string.Join(", ", NamesOf(text).Select(Shown)) : Shown(text);

    /// <summary>A box of several names with each put through <paramref name="change"/>; the text as it is when none changes.</summary>
    static string EachName(string text, Func<string, string> change)
    {
        if (!text.Contains(',')) return change(text);
        var names = NamesOf(text);
        var made = names.Select(change).ToList();
        return names.SequenceEqual(made) ? text : Joined(made);
    }

    static readonly string TooMany = $"At most {MostNames} names in one list.";

    /// <summary>What is wrong with a box of several names: too many, or <paramref name="wrong"/> for one that is none; null when nothing is.</summary>
    static string? ListProblem(string text, Func<string, bool> valid, string wrong)
    {
        var names = NamesOf(text);
        return names.Count > MostNames ? TooMany : names.All(valid) ? null : wrong;
    }

    // ---- a function's inputs that are lists ----

    static bool IsList(BlockInput? input) => input?.List is { Length: > 0 };

    /// <summary>Whether a box takes a list whole: a condition on several actors, or a list a function it runs has.</summary>
    static bool TakesAll(InputUse use, IReadOnlyList<BlockRow> rows) => use.Of == Several
        || (use.Kind == "passed" && use.Of.Split('\n') is [var name, var input] && FunctionOf(rows, name) is { } function && IsList(FindInput(function, input)));

    /// <summary>An <see cref="InputUse.Of"/> of a box that takes several names, and of one that can only ever take one.</summary>
    const string Several = "several", OnlyOne = "one";

    static string ListWordsOf(string? kind) => ListKinds.FirstOrDefault(item => item.Kind == kind).Words ?? "names";

    /// <summary>
    /// A function with one of its inputs made a list of a kind of thing, or (null) one value again. What it is when a rule leaves it
    /// empty stays where it still fits, and an input nobody has named or used yet gets a name that says what it holds.
    /// </summary>
    public static BlockRow InputAs(BlockRow function, int index, string? kind, IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null)
    {
        var inputs = function.AllInputs.ToList();
        if (index < 0 || index >= inputs.Count) return function;
        var input = inputs[index];
        string value = kind is null ? NamesOf(input.Value).FirstOrDefault() ?? "" : ValidNumber(input.Value, out _) ? "" : input.Value;
        string name = input.Name;
        bool given = rows.Select(row => row.Then).Concat((rules ?? []).Select(rule => rule.AllThen)).SelectMany(then => then)
            .Any(action => action.Kind == "run" && FunctionId(action.Name) == FunctionId(function.When.Arg) && (action.Inputs?.Keys.Any(key => InputId(key) == InputId(name)) ?? false));
        bool used = Holds(function, name);
        if (!given && !used && Regex.IsMatch(name, @"^(amount|actors|items|flags|quests|maps|areas|sounds|screens|parts|mapSounds)\d*$"))
            name = FreeInputName([.. inputs.Where((_, i) => i != index)], kind switch { null => "amount", "hud" => "parts", "map-sound" => "mapSounds", _ => kind + "s" });
        inputs[index] = new BlockInput(name, value, kind);
        return function with { Inputs = inputs };
    }

    /// <summary>Whether a function's own boxes or log lines have an input in them.</summary>
    static bool Holds(BlockRow function, string input)
    {
        bool found = function.Then.Where(HasText).SelectMany(action => GameValues.NamesIn(action.Text)).Any(hole => InputId(hole) == InputId(input));
        MapBoxes(function, (text, _) => { found |= InputOf(text) is { } name && InputId(name) == InputId(input); return text; });
        return found;
    }

    /// <summary>
    /// A function with values in place of its inputs, as if they had been typed in its boxes. A list given to a box that takes one
    /// thing is there one name at a time: there are as many of these as the longest list has names, and each name is in one of them.
    /// </summary>
    static IEnumerable<BlockRow> Fillings(BlockRow function, IReadOnlyDictionary<string, string> values, IReadOnlyList<BlockRow> rows)
    {
        var lists = function.AllInputs.Where(IsList).Select(input => InputId(input.Name)).Distinct().ToDictionary(id => id, id => NamesOf(values.GetValueOrDefault(id)));
        int most = Math.Max(1, lists.Values.Select(names => names.Count).DefaultIfEmpty(0).Max());
        for (int k = 0; k < most; k++)
        {
            int at = k;
            yield return MapBoxes(function, (text, use) => InputOf(text) is not { } name || !values.TryGetValue(InputId(name), out string? value) ? text
                : lists.TryGetValue(InputId(name), out var names) && names.Count > 0 && !TakesAll(use, rows) ? names[at % names.Count] : value);
        }
    }

    /// <summary>Whether a name can be one of a list's kind.</summary>
    static bool FitsList(string kind, string name) => kind switch
    {
        "flag" => FlagHooks.ValidFlag(name), "quest" => OwnIds.Valid(name), "map" => MapName.IsMatch(name), "area" => TriggerAreas.IsName(name),
        "sound" => SoundFileProblem(name) is null, "map-sound" => MapSoundProblem(name) is null, "screen" => OwnScreens.IsName(name), "hud" => GameHud.Is(name), _ => ActorName.IsMatch(name),
    };

    /// <summary>What is wrong with an input that is a list: what of, or what it is when a rule leaves it empty; null when nothing is.</summary>
    static string? ListProblem(BlockInput input) => !IsList(input) ? null
        : ListKinds.FirstOrDefault(item => item.Kind == input.List) is not { Kind: not null } kind ? $"Choose what {input.Name.Trim()} is a list of."
        : NamesOf(input.Value) is { Count: > MostNames } ? TooMany
        : NamesOf(input.Value).FirstOrDefault(name => !FitsList(kind.Kind, name)) is { } unlike ? $"{input.Name.Trim()}: {unlike} cannot be the name of {kind.One}." : null;

    // ---- the code ----

    /// <summary>
    /// An action of a function with each list its one-thing boxes hold gone through: the loops that go before its code, and the
    /// action with one of the list there (<c>for (const one of flags) setFlag(one, 1)</c>).
    /// </summary>
    static (List<(string One, string List)> Loops, BlockAction Action) ForEach(BlockAction action, BlockRow row, IReadOnlyList<BlockRow> rows)
    {
        var loops = new List<(string One, string List)>();
        if (!row.AllInputs.Any(IsList)) return (loops, action);
        var made = MapBoxes(row with { And = [], Then = [action] }, (text, use) =>
        {
            if (InputOf(text) is not { } name || FindInput(row, name) is not { } input || !IsList(input) || TakesAll(use, rows)) return text;
            string list = InputId(input.Name);
            int at = loops.FindIndex(loop => loop.List == list);
            if (at < 0) { at = loops.Count; loops.Add((LoopName(row, rows, at), list)); }
            return "{" + loops[at].One + "}";
        });
        return (loops, made.Then[0]);
    }

    /// <summary>The text that tells a spawn with a limit from the others: one for each of a list, so "at most 2" is of each.</summary>
    static string SlotCode(string slot, List<(string One, string List)> loops) =>
        loops.Count == 0 ? Quote(slot) : "`" + slot + string.Concat(loops.Select(loop => " ${" + loop.One + "}")) + "`";

    /// <summary>The name of the thing a loop is at: "one", then "one2", and none that an input or a function has.</summary>
    static string LoopName(BlockRow row, IReadOnlyList<BlockRow> rows, int number)
    {
        var free = Enumerable.Range(1, int.MaxValue - 1).Select(n => n == 1 ? "one" : "one" + n)
            .Where(name => !row.AllInputs.Any(input => InputId(input.Name) == name) && FunctionOf(rows, name) is null);
        return free.Skip(number).First();
    }

    /// <summary>
    /// Several names as the code has them: <c>["Enemy_A", own("PaleWolf")]</c>. One of them can be an input of the function (a list
    /// is put in whole) and, where a rule gives them, what its event brought.
    /// </summary>
    static string ListCode(string text, BlockRow row, Func<string, string?>? live = null)
    {
        var names = NamesOf(text);
        if (names is [var only] && InputOf(only) is { } whole && IsList(FindInput(row, whole))) return InputId(whole);
        return "[" + string.Join(", ", names.Select(name => InputOf(name) is not { } input ? OwnCode(name)
            : FindInput(row, input) is { } own ? (IsList(own) ? "..." : "") + InputId(input) : live?.Invoke(name) ?? InputId(input))) + "]";
    }

    /// <summary>The code that tests a trigger's names: the one, or any of several.</summary>
    static string NamesTest(BlockEvent when, List<string> names)
    {
        string test = when.Test.Length > 0 ? when.Test : "e.file === {0}";
        if (names.Count == 1) return test.Replace("{0}", NameCode(names[0]), StringComparison.Ordinal);
        if (Regex.Match(test, @"^(.+) === \{0\}$") is { Success: true } plain && !test.Contains("||"))
            return $"[{string.Join(", ", names.Select(NameCode))}].includes({plain.Groups[1].Value})";
        return "(" + string.Join(" || ", names.Select(name => test.Replace("{0}", NameCode(name), StringComparison.Ordinal))) + ")";
    }

    /// <summary>
    /// The code of a condition of a function whose one-thing box holds a list: each of the list has it (a flag, an item, a quest),
    /// or the game is at one of them (a map, an area). Null for any other condition.
    /// </summary>
    static string? ListTest(BlockCondition item, BlockRow row)
    {
        bool named = item.Subject is "map:file" or "area";
        if (item.Subject == "defeated" || InputOf(named ? item.Value : item.Arg) is not { } name || !IsList(FindInput(row, name))) return null;
        string one = LoopName(row, [], 0), list = InputId(name);
        return named ? $"{(item.Op == "ne" ? "!" : "")}{list}.some(({one}) => {Expression(item with { Value = "{" + one + "}", Op = "eq" }, false, row)})"
            : $"{list}.every(({one}) => {Expression(item with { Arg = "{" + one + "}" }, false, row)})";
    }

    /// <summary>The helpers' functions that say which actors have fallen, for the condition on them and the rules for all of some.</summary>
    static List<string> DefeatedHelpers(bool all) =>
    [
        "// Whether some actors are defeated, by their files: one of the file has fallen since the map loaded, and none of it is still",
        "// standing here. (The game makes actors far from Link only as he comes near, and one not made yet does not count.)",
        "const fallen = { files: new Set<string>(), keys: new Set<string>() };",
        "actors.died.on((e) => { fallen.files.add(e.file); fallen.keys.add(e.key); });",
        "mapLoaded.on(() => { fallen.files.clear(); fallen.keys.clear(); });",
        "function down(file: string): boolean {",
        "  if (!fallen.files.has(file)) return false;",
        "  try { return !actors.list({ file, limit: 1024 }).some((a) => !fallen.keys.has(a.key) || (a.life ?? 0) > 0); } catch { return false; }",
        "}",
        "function defeated(which: \"all\" | \"any\" | \"notAll\" | \"none\", files: string[]): boolean {",
        "  return which === \"all\" ? files.every(down) : which === \"any\" ? files.some(down) : which === \"none\" ? !files.some(down) : !files.every(down);",
        "}",
        "",
        .. all ? new[]
        {
            "// All of some actors are defeated: it runs as the last of them falls. Then all have to fall again, and so they do when a map loads.",
            "function allDefeated(files: string[], run: (e: { file: string; type: string; key: string }) => void) {",
            "  const gone = new Set<string>();",
            "  mapLoaded.on(() => gone.clear());",
            "  actors.died.on((e) => {",
            "    if (!files.includes(e.file)) return;",
            "    gone.add(e.file);",
            "    if (!files.every((file) => gone.has(file)) || !defeated(\"all\", files)) return;",
            "    gone.clear();",
            "    run(e);",
            "  });",
            "}",
            "",
        } : [],
    ];
}
