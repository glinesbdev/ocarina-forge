using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>What a function does with one of its inputs: the kind of thing it is, and for what Link wears the value it is of (<c>shield</c>).</summary>
public sealed record InputUse(string Kind, string Of = "")
{
    public bool Number => Kind == "number";
}

/// <summary>
/// A function's inputs: names on its card that its boxes use as <c>{amount}</c>, whole in a box or anywhere in a log line, and
/// that each <c>run</c> action gives a value. A fixed value (or, in a function, one of its own inputs passed on) is checked here,
/// at every place the function uses it, as if it had been typed there. A live one, what the rule's event brought or a value of
/// the game read then (<c>{amount}</c>, <c>{hearts}</c>: a log line's holes), is checked for what it is, a number or the name
/// of what the function needs, and the generated helpers keep its size in bounds when they run.
/// </summary>
public static partial class Blocks
{
    public const int MostInputs = 6;
    static readonly Regex InputName = new(@"^[A-Za-z][A-Za-z0-9_]{0,23}$", RegexOptions.Compiled);
    static readonly Regex InputHole = new(@"^\{(\w+)\}$", RegexOptions.Compiled);

    /// <summary>The name in a box that holds an input and nothing else (<c>{amount}</c>); null for any other text.</summary>
    public static string? InputOf(string? text) => InputHole.Match((text ?? "").Trim()) is { Success: true } found ? found.Groups[1].Value : null;

    /// <summary>An input's name as the code has it; two that differ only in the first letter's capital are one.</summary>
    static string InputId(string name)
    {
        string text = name.Trim();
        if (text.Length == 0) return "";
        string id = char.ToLowerInvariant(text[0]) + text[1..];
        return Taken.Contains(id) ? "my" + char.ToUpperInvariant(text[0]) + text[1..] : id;
    }

    static BlockInput? FindInput(BlockRow function, string name) => function.AllInputs.FirstOrDefault(input => InputId(input.Name) == InputId(name));

    /// <summary>A name for a new input that the function's others do not have: "amount", "amount2"...</summary>
    public static string FreeInputName(IReadOnlyList<BlockInput> inputs, string like = "amount")
    {
        string stem = Regex.Replace(like.Trim(), @"\d+$", "") is { Length: > 0 } text ? text[..Math.Min(text.Length, 21)] : "amount";
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? stem : stem + n;
            if (!inputs.Any(input => InputId(input.Name) == InputId(name))) return name;
        }
    }

    /// <summary>
    /// The row with every box that can hold an input put through <paramref name="change"/>, told what the box is of. A log
    /// line's text is no such box (its input stands among words), and a <c>run</c> action's values have the kind <c>passed</c>.
    /// A box of several names is gone through one name at a time.
    /// </summary>
    static BlockRow MapBoxes(BlockRow row, Func<string, InputUse, string> change)
    {
        InputUse number = new("number"), hearts = new("number", "hearts");
        return row with { And = [.. row.And.Select(Test)], Then = [.. row.Then.Select(Action)] };

        BlockCondition Test(BlockCondition item)
        {
            if (item.IsGroup) return item with { Items = [.. item.Children.Select(Test)] };
            string arg = item.Subject is "flag" or "item" or "world" or "quest" or "screen" ? change(item.Arg, new InputUse(item.Subject))
                : item.Subject == "item-most" ? change(item.Arg, new InputUse("item")) : item.Arg;
            if (item.Subject == "defeated") return item with { Arg = EachName(item.Arg, name => change(name, new InputUse("actor", Several))) };
            if (item.Subject is "map" or "age" or "doing" or "cutscene" or "area") return item with { Value = change(item.Value, new InputUse(item.Subject)) };
            if (item.Subject is "event.source" or "event.owner") return item with { Value = change(item.Value, new InputUse("actor")) };
            if (item.Subject is "talk" or "event.talk") return item with { Value = change(item.Value, new InputUse("talk", item.Subject == "talk" ? "open" : "")) };
            if (item.Subject == "event.screen") return item with { Value = change(item.Value, new InputUse("screen")) };
            if (BlockValues.SlotOf(item.Subject) is not null) return item with { Value = change(item.Value, new InputUse("worn", item.Subject)) };
            return item with { Arg = arg, Value = NeedsNumber(item.Op) ? change(item.Value, item.Subject is "hearts" or "max-hearts" ? hearts : number) : item.Value };
        }

        BlockAction Action(BlockAction action) => action.Kind switch
        {
            "set-flag" => action with { Name = change(action.Name, new InputUse("flag")), Number = change(action.Number, number) },
            "give-item" or "take-item" => action with { Name = change(action.Name, new InputUse("item")), Number = change(action.Number, number) },
            "equip" when action.Op != "off" => action with { Name = change(action.Name, new InputUse("worn", action.Text)) },
            "spawn" => action with
            {
                Name = change(action.Name, new InputUse("actor")),
                Number = action.Op.Length > 0 ? change(action.Number, number) : action.Number,
                At = action.At is { Kind: "link" } at ? at with { Distance = change(at.Distance, number) } : action.At,
            },
            "actor" => action with
            {
                Name = change(action.Name, new InputUse("actor")),
                Number = action.Text == "shown" ? action.Number : change(action.Number, number),
                Within = action is { Which: "near", Within: { } within } ? change(within, number) : action.Within,
            },
            "link" => action with { Number = change(action.Number, action.Name == "hearts" ? hearts : number) },
            "cutscene" or "talk" or "quest" => action with { Name = change(action.Name, new InputUse(action.Kind)) },
            "travel" => action with { Name = change(action.Name, new InputUse("map", OnlyOne)) },
            "navi" => action with { Name = change(action.Name, new InputUse("navi")) },
            "sound" or "screen" => action with { Name = change(action.Name, new InputUse(action.Kind)), Number = change(action.Number, number) },
            "wait" or "message" => action with { Number = change(action.Number, number) },
            "run" => action with { Inputs = action.Inputs?.ToDictionary(entry => entry.Key, entry => EachName(entry.Value, name => change(name, new InputUse("passed", action.Name + "\n" + entry.Key)))) },
            _ => action,
        };
    }

    /// <summary>
    /// The blocks with the new names of cutscenes, conversations, quests, screens, items or actors wherever their old ones are: what waits for one, tests
    /// it or does something with it, and what a function that does is given.
    /// </summary>
    /// <param name="kind">The kind of box that holds one (<see cref="InputUse.Kind"/>, and of a trigger <see cref="BlockEvent.Arg"/>).</param>
    /// <param name="names">The new name of each, by its old one.</param>
    static BlockFile WithNames(BlockFile kept, string kind, IReadOnlyDictionary<string, string> names)
    {
        var rows = kept.Rows;
        bool actors = kind == "actor";
        string New(string text) => names.GetValueOrDefault(text.Trim(), text);
        bool IsOne(string function, string input) => FunctionOf(rows, function) is { } found && UsesOf(found, input, rows).Any(use => use.Kind == kind);
        BlockRow Row(BlockRow row)
        {
            // ("the conversation open is none" is that none is open, whatever a conversation is called)
            var made = MapBoxes(row, (text, use) => use.Kind == kind && !(use.Of == "open" && text.Trim() == BlockValues.NoEquipment)
                || (use.Kind == "passed" && IsOne(use.Of.Split('\n')[0], use.Of.Split('\n')[1])) ? New(text) : text);
            if (BlockEvents.Of(row.When.Kind) is { } when && when.Arg == kind) made = made with { When = row.When with { Arg = when.TakesList ? EachName(row.When.Arg, New) : New(row.When.Arg) } };
            if (row.When.Kind == "function" && row.Inputs is { } inputs)
                made = made with { Inputs = [.. inputs.Select(input => !IsOne(row.When.Arg, input.Name) ? input : input with { Value = IsList(input) ? EachName(input.Value, New) : New(input.Value) })] };
            return made;
        }
        DamageBlock Rule(DamageBlock rule)
        {
            if (ActionsOf(rule) is { } then) rule = rule with { Then = Row(then).Then };
            return actors ? rule with { From = New(rule.From), Target = New(rule.Target) } : rule;
        }
        return kept with
        {
            Rows = [.. rows.Select(Row)], Rules = [.. kept.AllRules.Select(Rule)],
            Tunings = actors ? [.. kept.AllTunings.Select(item => item with { Actor = New(item.Actor) })] : kept.Tunings,
        };
    }

    /// <summary>Whether the mod's blocks name one of these (<see cref="WithNames"/>).</summary>
    /// <exception cref="InvalidOperationException">The blocks cannot be read.</exception>
    static bool NamesOne(string projectDir, string kind, string name) => File.Exists(Path(projectDir)) && Read(projectDir) is var kept
        && !Same(kept, WithNames(kept, kind, new Dictionary<string, string> { [name] = name + "?" }));

    /// <summary>Whether the mod's blocks name one of the game's actors. Blocks that cannot be read name none: their own editor says so.</summary>
    internal static bool NamesActor(string projectDir, string actor)
    {
        try { return NamesOne(projectDir, "actor", actor); }
        catch (InvalidOperationException) { return false; }
    }

    static bool Same(BlockFile one, BlockFile other) =>
        Serialize(one.Rows, one.AllRules, one.AllTunings) == Serialize(other.Rows, other.AllRules, other.AllTunings);

    /// <summary>Has the mod's blocks say a cutscene's new name. True when any of them named it.</summary>
    public static bool RenameCutscene(string projectDir, string from, string to) => from.Trim().Length > 0
        && RenameIn(projectDir, "cutscene", new Dictionary<string, string> { [from.Trim()] = to.Trim() }) is not null;

    /// <summary>Has the mod's blocks say new names (<see cref="WithNames"/>). Null when none of them had an old one.</summary>
    static BlocksSync? RenameIn(string projectDir, string kind, IReadOnlyDictionary<string, string> names) => RenameIn(projectDir, [kind], names);

    /// <param name="kinds">The kinds of box looked in.</param>
    static BlocksSync? RenameIn(string projectDir, IReadOnlyList<string> kinds, IReadOnlyDictionary<string, string> names)
    {
        if (!File.Exists(Path(projectDir))) return null;
        var kept = Read(projectDir);
        var named = kinds.Aggregate(kept, (blocks, kind) => WithNames(blocks, kind, names));
        return Same(kept, named) ? null : Save(projectDir, named.Rows, named.AllRules, named.AllTunings);
    }

    /// <summary>
    /// What a function uses one of its inputs for, each once: what it is a list of, in its own boxes, and in those of the
    /// functions it passes it on to.
    /// </summary>
    public static List<InputUse> UsesOf(BlockRow function, string input, IReadOnlyList<BlockRow> rows)
    {
        var uses = new List<InputUse>();
        var seen = new HashSet<(string, string)>();
        void Look(BlockRow row, string name)
        {
            if (!seen.Add((FunctionId(row.When.Arg), InputId(name)))) return;
            if (FindInput(row, name) is { List: { Length: > 0 } kind } && !uses.Any(use => use == new InputUse(kind))) uses.Add(new InputUse(kind));
            MapBoxes(row, (text, use) =>
            {
                if (InputOf(text) is not { } held || InputId(held) != InputId(name)) return text;
                if (use.Kind != "passed") { if (!uses.Contains(use)) uses.Add(use); return text; }
                string[] to = use.Of.Split('\n');
                if (FunctionOf(rows, to[0]) is { } next && FindInput(next, to[1]) is { } taken) Look(next, taken.Name);
                return text;
            });
        }
        Look(function, input);
        return uses;
    }

    static bool IsNumber(BlockRow function, string input, IReadOnlyList<BlockRow> rows) => UsesOf(function, input, rows).Any(use => use.Number);

    /// <summary>The value an action gives each input of the function it runs: its own, or the one the function has for when none is given.</summary>
    static Dictionary<string, string> ValuesOf(BlockAction run, BlockRow function)
    {
        var values = new Dictionary<string, string>();
        foreach (var input in function.AllInputs)
        {
            string given = (run.Inputs ?? []).FirstOrDefault(entry => InputId(entry.Key) == InputId(input.Name)).Value?.Trim() ?? "";
            values.TryAdd(InputId(input.Name), given.Length > 0 ? given : input.Value.Trim());
        }
        return values;
    }

    /// <summary>Some actions with those of every function they run, with the values it is run with.</summary>
    static List<BlockAction> Unfold(IEnumerable<BlockAction> actions, IReadOnlyList<BlockRow> rows, Action<BlockAction, BlockRow>? ran = null)
    {
        var found = new List<BlockAction>();
        // (each function once for each set of values: they are passed on and never worked out, so there is an end to them)
        var seen = new HashSet<string>();
        void Go(IEnumerable<BlockAction> list)
        {
            foreach (var action in list)
            {
                found.Add(action);
                if (action.Kind != "run" || FunctionOf(rows, action.Name) is not { } function) continue;
                var values = ValuesOf(action, function);
                if (!seen.Add(FunctionId(action.Name) + "\n" + string.Join("\n", values.Select(entry => entry.Key + "=" + entry.Value)))) continue;
                foreach (var filled in Fillings(function, values, rows))
                {
                    ran?.Invoke(action, filled);
                    Go(filled.Then);
                }
            }
        }
        Go(actions);
        return found;
    }

    /// <summary>What a rule's actions do through the functions they run, with the values this rule gives: for the notes on names the game does not have.</summary>
    public static IEnumerable<BlockAction> DoneThrough(BlockAction run, IReadOnlyList<BlockRow> rows) => Unfold([run], rows).Skip(1);

    /// <summary>What is wrong with a row's inputs themselves, and with the boxes that name one the row does not have.</summary>
    static List<string> InputProblems(BlockRow row)
    {
        var problems = new List<string>();
        bool function = row.When.Kind == "function";
        var seen = new HashSet<string>();
        if (function)
        {
            if (row.AllInputs.Count > MostInputs) problems.Add($"At most {MostInputs} inputs.");
            foreach (var input in row.AllInputs)
            {
                string name = input.Name.Trim();
                if (name.Length == 0) problems.Add("Name the input, or take it away.");
                else if (!InputName.IsMatch(name)) problems.Add($"An input's name starts with a letter and has letters, digits and _ only, not {name}.");
                else if (BlockValues.Holes.Contains(name)) problems.Add($"{{{name}}} is read from the game already: give the input another name, such as new{char.ToUpperInvariant(name[0])}{name[1..]}.");
                else if (!seen.Add(InputId(name))) problems.Add($"Two inputs are called {name}.");
                if (input.Value.Contains('{') || input.Value.Contains('}')) problems.Add($"What {name} is when a rule leaves it empty is a value itself, with no {{ }}.");
                else if (ListProblem(input) is { } unlike) problems.Add(unlike);
                if (row.Then.Any(action => action.Kind == "run" && FunctionId(action.Name) == InputId(name) && name.Length > 0))
                    problems.Add($"The input {name} has the name of a function this one runs: give it another.");
            }
        }
        var unknown = new List<string>();
        var given = new List<string>();
        MapBoxes(row, (text, use) =>
        {
            if (InputOf(text) is not { } name || (function && FindInput(row, name) is not null)) return text;
            // (what a function is given can be what the event brought, or what the game has then)
            if (use.Kind != "passed") { if (!unknown.Contains(name)) unknown.Add(name); }
            else if (!AllHolesOf(row.When.Kind).Contains(name) && !given.Contains(name)) given.Add(name);
            return text;
        });
        foreach (string name in given)
            problems.Add($"{{{name}}} is not known here: give {string.Join(", ", row.AllInputs.Select(input => input.Name.Trim()).Concat(AllHolesOf(row.When.Kind)).Select(item => "{" + item + "}"))}, or a value itself.");
        foreach (string name in unknown)
            problems.Add(function ? $"{{{name}}} is no input of this function: add it with Add an input."
                : $"{{{name}}} in a box is for a function's inputs: a rule has none, so write the value itself, or give it to a function that takes it.");
        return problems;
    }

    /// <summary>
    /// A row with something that fits in place of each input, so that its own card is checked as any other: the value it has for
    /// when none is given, else a plain one. What each rule gives is checked on that rule (<see cref="RunProblems"/>).
    /// </summary>
    static BlockRow WithSamples(BlockRow row) => MapBoxes(row, (text, use) =>
    {
        // (a quest's box is looked at as it is: an input there has no steps to choose from)
        if (InputOf(text) is not { } name || use.Kind is "passed" or "quest") return text;
        if (row.When.Kind == "function" && FindInput(row, name)?.Value.Trim() is { Length: > 0 } value && InputOf(value) is null)
            return IsList(FindInput(row, name)) && use.Of != Several ? NamesOf(value).FirstOrDefault() ?? "" : value;
        return use.Kind switch
        {
            "number" => "1", "age" => "child", "doing" => GameDoing.Menu, "world" => "openForest", "sound" => "some.ogg", "navi" => GameBlocks.NaviLines[0].Name, "talk" => "SomeTalk", _ => "Some_Name",
        };
    });

    /// <summary>What is wrong with the values a row's actions give the functions they run.</summary>
    static List<string> RunProblems(BlockRow row, IReadOnlyList<BlockRow> rows, Func<BlockRow, bool> broken)
    {
        var problems = new List<string>();
        foreach (var action in row.Then.Where(action => action.Kind == "run"))
        {
            if (FunctionOf(rows, action.Name) is not { } function || broken(function)) continue;
            var values = ValuesOf(action, function);
            var wrong = function.AllInputs.Select(input => GivenProblem(row, function, input, values[InputId(input.Name)], rows)).OfType<string>().ToList();
            problems.AddRange(wrong);
            // (an input passed on has its value only where a rule runs this one: it is checked there)
            if (wrong.Count > 0 || values.Values.SelectMany(NamesOf).Any(value => InputOf(value) is not null && !IsLive(value, row))) continue;
            Unfold([action], rows, (run, filled) =>
            {
                if (FunctionOf(rows, run.Name) is { } there && broken(there)) return;
                string with = string.Join(", ", ValuesOf(run, filled).Select(entry => $"{entry.Key} {entry.Value}"));
                if (with.Length > 0) problems.AddRange(CheckRow(WithSamples(filled)).Select(text => $"{filled.When.Arg.Trim()} with {with}: {text}"));
            });
        }
        return [.. problems.Distinct()];
    }

    /// <summary>What is wrong with the value a row gives one input of a function, or with one name of the list it gives; null when nothing is.</summary>
    static string? GivenProblem(BlockRow row, BlockRow function, BlockInput input, string value, IReadOnlyList<BlockRow> rows)
    {
        string name = input.Name.Trim(), to = function.When.Arg.Trim();
        bool list = IsList(input);
        var uses = UsesOf(function, input.Name, rows);
        var parts = list ? NamesOf(value) : [value];
        if (parts.Count == 0) return $"Add {ListWordsOf(input.List)} to {name} for {to}.";
        return parts.Count > MostNames ? $"{name} for {to}: {char.ToLowerInvariant(TooMany[0])}{TooMany[1..]}" : parts.Select(Problem).OfType<string>().FirstOrDefault();

        string? Problem(string one) =>
            IsLive(one, row) ? LiveProblem(row.When.Kind, InputOf(one)!, uses, name) is { } wrong ? $"{name} for {to}: {wrong}" : null
            : one.Length == 0 ? $"Say what {name} is for {to}."
            : InputOf(one) is not null ? null
            : one.Contains('{') || one.Contains('}') ? $"{name} for {to}: write one {(list ? "name in each box" : "value")}, or one input of this function alone, such as {{{(list ? "actors" : "amount")}}}."
            : !list && uses.Any(use => use.Number) && !ValidNumber(one, out _) ? $"{name} for {to} is a number, not {one}."
            : list && !FitsList(input.List!, one) ? $"{name} for {to}: {one} cannot be the name of {ListKinds.First(item => item.Kind == input.List).One}." : null;
    }

    /// <summary>What is wrong with what a function uses its inputs for, which only the functions it passes them on to show.</summary>
    static List<string> UseProblems(BlockRow function, IReadOnlyList<BlockRow> rows)
    {
        var problems = new List<string>();
        foreach (var input in function.AllInputs.Where(input => InputName.IsMatch(input.Name.Trim())))
        {
            var uses = UsesOf(function, input.Name, rows);
            if (IsList(input))
            {
                string list = $"{input.Name.Trim()} is a list of {ListWordsOf(input.List)}";
                if (uses.FirstOrDefault(use => use.Kind != input.List) is { } other) problems.Add($"{list}, and is used as {UseWords(other)}.");
                else if (uses.Any(use => use.Of == OnlyOne)) problems.Add($"{list}, and Link can be taken to only one: make it one value.");
            }
            else if (uses.Any(use => use.Number) && uses.Any(use => !use.Number)) problems.Add($"{input.Name.Trim()} is used both as a number and as a name: make it two inputs.");
            else if (uses.Any(use => use.Number) && input.Value.Trim().Length > 0 && !ValidNumber(input.Value, out _)) problems.Add($"{input.Name.Trim()} is a number, not {input.Value.Trim()}.");
        }
        return problems;
    }

    // ---- live values: what the event brought, and what the game has then ----

    /// <summary>Whether a value given to an input is a hole read when the rule runs, and not an input of the function that gives it.</summary>
    static bool IsLive(string value, BlockRow row) =>
        InputOf(value) is { } name && FindInput(row, name) is null && AllHolesOf(row.When.Kind).Contains(name);

    /// <summary>The live values a row gives the functions it runs, each once.</summary>
    static List<string> LiveIn(BlockRow row) =>
        [.. row.Then.Where(action => action.Kind == "run").SelectMany(action => action.Inputs?.Values ?? Enumerable.Empty<string>())
            .SelectMany(NamesOf).Where(value => IsLive(value, row)).Select(value => InputOf(value)!).Distinct()];

    static EventField? EventHole(string kind, string hole) => BlockEvents.For(kind).Fields.FirstOrDefault(field => field.Hole == hole);

    static bool LiveNumber(string kind, string hole) => EventHole(kind, hole)?.Number ?? hole is "hearts" or "maxHearts" or "rupees" or "maxRupees" or "magic" or "maxMagic" or "timeOfDay";

    /// <summary>Whether a live number counts life points, 4 to one of Link's hearts.</summary>
    static bool LifePoints(string kind, string hole) => EventHole(kind, hole) is not null && hole is "amount" or "life";

    /// <summary>What a live name can be used as. The rest (whose hit, what it was hit with, an actor's key) are words for a log line only.</summary>
    static bool Names(string hole, InputUse use) => hole switch
    {
        "item" or "now" or "was" or "blocker" => use.Kind is "item" or "worn",
        "sword" or "shield" or "tunic" or "mask" or "boots" => use.Kind == "item" || use == new InputUse("worn", hole),
        "file" or "source" or "owner" => use.Kind == "actor",
        "map" or "from" => use.Kind == "map",
        "area" => use.Kind == "area",
        "flag" or "age" or "cutscene" or "talk" or "quest" or "screen" => use.Kind == hole,
        "doing" or "doingBefore" => use.Kind == "doing",
        "playing" => use.Kind == "cutscene",
        "talking" => use.Kind == "talk",
        _ => false,
    };

    /// <summary>Why a live value cannot be what a function uses an input for; null when it can.</summary>
    static string? LiveProblem(string kind, string hole, IReadOnlyList<InputUse> uses, string input)
    {
        bool number = LiveNumber(kind, hole);
        if (uses.FirstOrDefault(use => use.Number != number) is { } other)
            return number ? $"{{{hole}}} is a number, and {input} is used as {UseWords(other)}." : $"{{{hole}}} is a name, and {input} is a number.";
        if (!number && uses.FirstOrDefault(use => !Names(hole, use)) is { } unlike) return $"{{{hole}}} is not {UseWords(unlike)}.";
        if (LifePoints(kind, hole) && uses.Any(use => use.Of == "hearts") && uses.Any(use => use.Of != "hearts"))
            return $"{{{hole}}} counts life points, 4 to a heart, and {input} is used both for hearts and for another number: make it two inputs.";
        return null;
    }

    static string UseWords(InputUse use) => use.Kind switch
    {
        "item" => "an item", "actor" => "an actor's file", "flag" => "a flag", "map" => "a map", "age" => "Link's age", "doing" => "what the game is doing", "cutscene" => "a cutscene", "talk" => "a conversation", "quest" => "a quest", "screen" => "a screen",
        "area" => "a trigger area", "world" => "a world state", "navi" => "one of Navi's lines", "sound" => "a sound",
        "worn" => $"Link's {use.Of}", _ => "a number",
    };

    /// <summary>The live values that a rule with this trigger can give an input used so, each with what it is.</summary>
    public static List<(string Hole, string Words)> LiveFor(string kind, IReadOnlyList<InputUse> uses) =>
        [.. AllHolesOf(kind).Where(hole => LiveProblem(kind, hole, uses, "") is null).Select(hole => (hole, LiveWords(kind, hole, uses)))];

    static string LiveWords(string kind, string hole, IReadOnlyList<InputUse> uses)
    {
        if (EventHole(kind, hole) is not { } field) return (BlockValues.All.First(value => value.Hole == hole).Words) + " then";
        string words = field.Words.Length > 0 ? field.Words : hole switch
        {
            "value" => "the flag's new value", "previous" => "the flag's value before", "flag" => "the flag", "map" => "the map",
            "from" => "the map Link came from", "item" => "the item", "count" => "how many", "file" => "the actor's file", "key" => "the actor's key", "cutscene" => kind switch { "cutscene" => "the cutscene that ended", "talk-ends" => "the cutscene that follows", _ => "the cutscene" }, "area" => "the area",
            "quest" => "the quest", "seconds" => "the seconds played", "time" => "the time of day", "save" => "the save's number", _ => hole,
        };
        return !LifePoints(kind, hole) ? words : words + (uses.Any(use => use.Of == "hearts") ? ", in hearts" : ", in life points");
    }

    /// <summary>
    /// The code that reads a live value where the rule runs. Life points given for hearts are made hearts, and a name the event
    /// lacks (a fall has no attacker) is <c>none</c>, which nothing of the game is called.
    /// </summary>
    static string LiveCode(string kind, string hole, IReadOnlyList<InputUse> uses, string flag)
    {
        if (EventHole(kind, hole) is not { } field) return BlockValues.HoleCode(hole);
        if (kind == "flag" && hole == "flag") return Quote(flag);
        if (LifePoints(kind, hole) && uses.Any(use => use.Of == "hearts")) return field.Code + " / 4";
        return hole is "from" or "source" or "owner" or "kind" or "with" ? $"{field.Code} ?? \"none\"" : field.Code;
    }

    // ---- the code ----

    /// <summary>A number as the code has it: itself, or the input the box holds.</summary>
    static string Number(string text) => InputOf(text) is { } name ? InputId(name)
        : double.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Hearts as the game counts them, in quarters.</summary>
    static string Quarters(string hearts) => InputOf(hearts) is { } name ? InputId(name) + " * 4"
        : (double.Parse(hearts.Trim(), System.Globalization.CultureInfo.InvariantCulture) * 4).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A name as the code has it: a text, or the input the box holds.</summary>
    static string NameCode(string text) => InputOf(text) is { } name ? InputId(name) : OwnCode(text.Trim());

    /// <summary>Words for the game's log, with the inputs in them filled in.</summary>
    static string WordsCode(string text) => Regex.IsMatch(text, @"\{\w+\}")
        ? "`" + Regex.Replace(text, @"\{(\w+)\}", hole => "${" + InputId(hole.Groups[1].Value) + "}") + "`" : Quote(text);

    /// <summary>The first line of a function: its name, and its inputs with what they are.</summary>
    static string FunctionCode(BlockRow function, IReadOnlyList<BlockRow> rows) =>
        $"function {FunctionId(function.When.Arg)}({string.Join(", ", function.AllInputs.Select(input => $"{InputId(input.Name)}: {(IsList(input) ? "string[]" : IsNumber(function, input.Name, rows) ? "number" : UsesOf(function, input.Name, rows).Count > 0 ? "string" : "string | number")}"))}) {{";

    /// <summary>The call of a function, its values in the order of its inputs.</summary>
    static string RunCode(BlockAction run, BlockRow row, IReadOnlyList<BlockRow> rows, string flag)
    {
        if (FunctionOf(rows, run.Name) is not { } function) return $"{FunctionId(run.Name)}();";
        var values = ValuesOf(run, function);
        return $"{FunctionId(run.Name)}({string.Join(", ", function.AllInputs.Select(Value))});";

        string Value(BlockInput input)
        {
            string value = values[InputId(input.Name)];
            string Live(string one) => LiveCode(row.When.Kind, InputOf(one)!, UsesOf(function, input.Name, rows), flag);
            if (IsList(input)) return ListCode(value, row, one => IsLive(one, row) ? Live(one) : null);
            if (IsLive(value, row)) return Live(value);
            return IsNumber(function, input.Name, rows) ? Number(value) : NameCode(value);
        }
    }

    // ---- changes ----

    /// <summary>Some actions, giving a function's input no value any more.</summary>
    public static List<BlockAction> WithoutInput(IReadOnlyList<BlockAction> actions, BlockRow function, string input) =>
        [.. actions.Select(action => action.Kind != "run" || action.Inputs is null || FunctionId(action.Name) != FunctionId(function.When.Arg) ? action
            : action with { Inputs = action.Inputs.Where(entry => InputId(entry.Key) != InputId(input)).ToDictionary() is { Count: > 0 } left ? left : null })];

    /// <summary>The rows and rules with an input of one function called something else: in its own boxes and log lines, and where it is given a value.</summary>
    public static (List<BlockRow> Rows, List<DamageBlock> Rules) RenameInput(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock> rules, int at, string from, string to)
    {
        string function = FunctionId(rows[at].When.Arg), id = InputId(from);
        BlockAction Given(BlockAction action) => action.Kind != "run" || action.Inputs is null || FunctionId(action.Name) != function ? action
            : action with { Inputs = action.Inputs.GroupBy(entry => InputId(entry.Key) == id ? to : entry.Key).ToDictionary(group => group.Key, group => group.First().Value) };
        BlockRow Own(BlockRow row)
        {
            var boxes = MapBoxes(row, (text, _) => InputOf(text) is { } name && InputId(name) == id ? "{" + to + "}" : text);
            return boxes with
            {
                Then = [.. boxes.Then.Select(action => !HasText(action) ? action
                    : action with { Text = Regex.Replace(action.Text, @"\{(\w+)\}", hole => InputId(hole.Groups[1].Value) == id ? "{" + to + "}" : hole.Value) })],
            };
        }
        return ([.. rows.Select((row, i) => i == at ? Own(row) : row).Select(row => row with { Then = [.. row.Then.Select(Given)] })],
            [.. rules.Select(rule => rule.Then is null ? rule : rule with { Then = [.. rule.Then.Select(Given)] })]);
    }
}
