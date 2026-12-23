using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>What a function does with one of its inputs: the kind of thing it is, and for what Link wears the value it is of (<c>shield</c>).</summary>
public sealed record InputUse(string Kind, string Of = "")
{
    public bool Number => Kind == "number";
}

/// <summary>
/// A function's inputs: names on its card that its boxes use as <c>{amount}</c>, whole in a box or anywhere in a log line, and
/// that each <c>run</c> action gives a value. The values are fixed ones (or, in a function, one of its own inputs passed on), so
/// what a rule gives is checked here, at every place the function uses it, as if it had been typed there.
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
    /// </summary>
    static BlockRow MapBoxes(BlockRow row, Func<string, InputUse, string> change)
    {
        var number = new InputUse("number");
        return row with { And = [.. row.And.Select(Test)], Then = [.. row.Then.Select(Action)] };

        BlockCondition Test(BlockCondition item)
        {
            if (item.IsGroup) return item with { Items = [.. item.Children.Select(Test)] };
            string arg = item.Subject is "flag" or "item" ? change(item.Arg, new InputUse(item.Subject)) : item.Arg;
            if (item.Subject is "map" or "age") return item with { Value = change(item.Value, new InputUse(item.Subject)) };
            if (BlockValues.SlotOf(item.Subject) is not null) return item with { Value = change(item.Value, new InputUse("worn", item.Subject)) };
            return item with { Arg = arg, Value = NeedsNumber(item.Op) ? change(item.Value, number) : item.Value };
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
            "link" => action with { Number = change(action.Number, number) },
            "run" => action with { Inputs = action.Inputs?.ToDictionary(entry => entry.Key, entry => change(entry.Value, new InputUse("passed", action.Name + "\n" + entry.Key))) },
            _ => action,
        };
    }

    /// <summary>What a function uses one of its inputs for, each once: in its own boxes, and in those of the functions it passes it on to.</summary>
    public static List<InputUse> UsesOf(BlockRow function, string input, IReadOnlyList<BlockRow> rows)
    {
        var uses = new List<InputUse>();
        var seen = new HashSet<(string, string)>();
        void Look(BlockRow row, string name)
        {
            if (!seen.Add((FunctionId(row.When.Arg), InputId(name)))) return;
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

    /// <summary>A function with values in place of its inputs, as if they had been typed in its boxes.</summary>
    static BlockRow Filled(BlockRow function, IReadOnlyDictionary<string, string> values) =>
        MapBoxes(function, (text, _) => InputOf(text) is { } name && values.TryGetValue(InputId(name), out string? value) ? value : text);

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
                var filled = Filled(function, values);
                ran?.Invoke(action, filled);
                Go(filled.Then);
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
                if (row.Then.Any(action => action.Kind == "run" && FunctionId(action.Name) == InputId(name) && name.Length > 0))
                    problems.Add($"The input {name} has the name of a function this one runs: give it another.");
            }
        }
        var unknown = new List<string>();
        MapBoxes(row, (text, _) =>
        {
            if (InputOf(text) is { } name && !(function && FindInput(row, name) is not null) && !unknown.Contains(name)) unknown.Add(name);
            return text;
        });
        foreach (string name in unknown)
            problems.Add(function ? $"{{{name}}} is no input of this function: add it with Add an input."
                : $"{{{name}}} in a box is for a function's inputs: a rule has none, so write the value itself.");
        return problems;
    }

    /// <summary>
    /// A row with something that fits in place of each input, so that its own card is checked as any other: the value it has for
    /// when none is given, else a plain one. What each rule gives is checked on that rule (<see cref="RunProblems"/>).
    /// </summary>
    static BlockRow WithSamples(BlockRow row) => MapBoxes(row, (text, use) =>
    {
        if (InputOf(text) is not { } name || use.Kind == "passed") return text;
        if (row.When.Kind == "function" && FindInput(row, name)?.Value.Trim() is { Length: > 0 } value && InputOf(value) is null) return value;
        return use.Kind switch { "number" => "1", "age" => "child", _ => "Some_Name" };
    });

    /// <summary>What is wrong with the values a row's actions give the functions they run.</summary>
    static List<string> RunProblems(BlockRow row, IReadOnlyList<BlockRow> rows, Func<BlockRow, bool> broken)
    {
        var problems = new List<string>();
        foreach (var action in row.Then.Where(action => action.Kind == "run"))
        {
            if (FunctionOf(rows, action.Name) is not { } function || broken(function)) continue;
            var values = ValuesOf(action, function);
            bool sound = true;
            foreach (var input in function.AllInputs)
            {
                string value = values[InputId(input.Name)];
                if (value.Length == 0) { problems.Add($"Say what {input.Name.Trim()} is for {function.When.Arg.Trim()}."); sound = false; }
                else if (InputOf(value) is null && (value.Contains('{') || value.Contains('}')))
                {
                    problems.Add($"{input.Name.Trim()} for {function.When.Arg.Trim()}: write one value, or one input of this function alone, such as {{amount}}.");
                    sound = false;
                }
                else if (InputOf(value) is null && IsNumber(function, input.Name, rows) && !ValidNumber(value, out _))
                {
                    problems.Add($"{input.Name.Trim()} for {function.When.Arg.Trim()} is a number, not {value}.");
                    sound = false;
                }
            }
            // (an input passed on has its value only where a rule runs this one: it is checked there)
            if (!sound || values.Values.Any(value => InputOf(value) is not null)) continue;
            Unfold([action], rows, (run, filled) =>
            {
                if (FunctionOf(rows, run.Name) is { } there && broken(there)) return;
                string with = string.Join(", ", ValuesOf(run, filled).Select(entry => $"{entry.Key} {entry.Value}"));
                if (with.Length > 0) problems.AddRange(CheckRow(filled).Select(text => $"{filled.When.Arg.Trim()} with {with}: {text}"));
            });
        }
        return [.. problems.Distinct()];
    }

    /// <summary>What is wrong with what a function uses its inputs for, which only the functions it passes them on to show.</summary>
    static List<string> UseProblems(BlockRow function, IReadOnlyList<BlockRow> rows)
    {
        var problems = new List<string>();
        foreach (var input in function.AllInputs.Where(input => InputName.IsMatch(input.Name.Trim())))
        {
            var uses = UsesOf(function, input.Name, rows);
            if (uses.Any(use => use.Number) && uses.Any(use => !use.Number)) problems.Add($"{input.Name.Trim()} is used both as a number and as a name: make it two inputs.");
            else if (uses.Any(use => use.Number) && input.Value.Trim().Length > 0 && !ValidNumber(input.Value, out _)) problems.Add($"{input.Name.Trim()} is a number, not {input.Value.Trim()}.");
        }
        return problems;
    }

    // ---- the code ----

    /// <summary>A number as the code has it: itself, or the input the box holds.</summary>
    static string Number(string text) => InputOf(text) is { } name ? InputId(name)
        : double.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Hearts as the game counts them, in quarters.</summary>
    static string Quarters(string hearts) => InputOf(hearts) is { } name ? InputId(name) + " * 4"
        : (double.Parse(hearts.Trim(), System.Globalization.CultureInfo.InvariantCulture) * 4).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A name as the code has it: a text, or the input the box holds.</summary>
    static string NameCode(string text) => InputOf(text) is { } name ? InputId(name) : Quote(text.Trim());

    /// <summary>Words for the game's log, with the inputs in them filled in.</summary>
    static string WordsCode(string text) => Regex.IsMatch(text, @"\{\w+\}")
        ? "`" + Regex.Replace(text, @"\{(\w+)\}", hole => "${" + InputId(hole.Groups[1].Value) + "}") + "`" : Quote(text);

    /// <summary>The first line of a function: its name, and its inputs with what they are.</summary>
    static string FunctionCode(BlockRow function, IReadOnlyList<BlockRow> rows) =>
        $"function {FunctionId(function.When.Arg)}({string.Join(", ", function.AllInputs.Select(input => $"{InputId(input.Name)}: {(IsNumber(function, input.Name, rows) ? "number" : UsesOf(function, input.Name, rows).Count > 0 ? "string" : "string | number")}"))}) {{";

    /// <summary>The call of a function, its values in the order of its inputs.</summary>
    static string RunCode(BlockAction run, IReadOnlyList<BlockRow> rows)
    {
        if (FunctionOf(rows, run.Name) is not { } function) return $"{FunctionId(run.Name)}();";
        var values = ValuesOf(run, function);
        return $"{FunctionId(run.Name)}({string.Join(", ", function.AllInputs.Select(input => IsNumber(function, input.Name, rows) ? Number(values[InputId(input.Name)]) : NameCode(values[InputId(input.Name)])))});";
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
                Then = [.. boxes.Then.Select(action => action.Kind != "log" ? action
                    : action with { Text = Regex.Replace(action.Text, @"\{(\w+)\}", hole => InputId(hole.Groups[1].Value) == id ? "{" + to + "}" : hole.Value) })],
            };
        }
        return ([.. rows.Select((row, i) => i == at ? Own(row) : row).Select(row => row with { Then = [.. row.Then.Select(Given)] })],
            [.. rules.Select(rule => rule.Then is null ? rule : rule with { Then = [.. rule.Then.Select(Given)] })]);
    }
}
