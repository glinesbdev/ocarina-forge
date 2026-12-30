namespace OcarinaForge.Project;

/// <summary>What the order of the rules has to do with what they do: rules that wait for the same thing run one after the other, the topmost first.</summary>
public static partial class Blocks
{
    /// <summary>
    /// What a rule has to be told about the rules above it: one that waits for the same thing and changes a flag this rule asks for
    /// has done so already as this one asks. Seen in the game (the owner, 2026-12-27): of two rules for a defeat, "if the first flag
    /// is on, turn on the second" ran at the same defeat as the one that turns on the first.
    /// </summary>
    public static List<string> OrderNotes(IReadOnlyList<BlockRow> rows, int at)
    {
        var row = rows[at];
        if (row.When.Kind == "function") return [];
        var asked = Ran(row, rows).SelectMany(run => Tests(run.And)).Where(test => test.Subject == "flag" && InputOf(test.Arg) is null)
            .Select(test => test.Arg.Trim()).Where(flag => flag.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return [];
        var notes = new List<string>();
        foreach (var above in rows.Take(at).Where(above => Meet(above.When, above.If, row.When, row.If)))
        {
            var sets = Ran(above, rows).SelectMany(AtOnce).Where(action => action.Kind == "set-flag").Select(action => action.Name.Trim()).ToHashSet(StringComparer.Ordinal);
            var both = asked.Where(sets.Contains).ToList();
            if (both.Count > 0 && !Apart(above.And, row.And, sets))
                notes.Add($"\"{NameOf(above)}\" is above this rule, waits for the same thing and sets {ListWords(string.Join(", ", both), "and")} first, so this rule sees what it was set to. "
                    + $"To ask what {(both.Count > 1 ? "they were" : "it was")} before, move this rule above that one.");
        }
        return notes;
    }

    static IEnumerable<string> OrderWarnings(IReadOnlyList<BlockRow> rows, IEnumerable<int> complete) =>
        complete.SelectMany(at => OrderNotes(rows, at).Select(note => $"{NameOf(rows[at])}: {note}"));

    /// <summary>Whether two rules can run at one and the same event.</summary>
    static bool Meet(BlockTrigger one, ValueCondition oneIf, BlockTrigger other, ValueCondition otherIf)
    {
        if (one.Kind != other.Kind) return false;
        var (first, second) = (WaitsFor(one), WaitsFor(other));
        if (first.Count > 0 && second.Count > 0 && !first.Intersect(second, StringComparer.Ordinal).Any()) return false;
        string step = (one.Step ?? "").Trim(), otherStep = (other.Step ?? "").Trim();
        if (step.Length > 0 && otherStep.Length > 0 && step != otherStep) return false;
        return one.Kind != "flag" || !Excludes(oneIf.Op, oneIf.Value, otherIf.Op, otherIf.Value);
    }

    /// <summary>Whether what two rules ask for is never so at once, such as two buttons of one window. What the first changes is not looked at.</summary>
    static bool Apart(IEnumerable<BlockCondition> one, IEnumerable<BlockCondition> other, IReadOnlySet<string> changed)
    {
        var (first, second) = (Needed(one).ToList(), Needed(other).ToList());
        return first.Any(a => second.Any(b => a.Subject == b.Subject && a.Arg.Trim() == b.Arg.Trim() && !(a.Subject == "flag" && changed.Contains(a.Arg.Trim()))
            && Excludes(a.Op, a.Value, b.Op, b.Value)));

        // (the tests that all have to be true: none of a group that needs any)
        static IEnumerable<BlockCondition> Needed(IEnumerable<BlockCondition> items) =>
            items.SelectMany(item => !item.IsGroup ? [item] : item.Group == "all" ? Needed(item.Children) : []);
    }

    /// <summary>Whether a value cannot be both: this and that, on and off, or this and not this.</summary>
    static bool Excludes(string op, string value, string otherOp, string otherValue)
    {
        (value, otherValue) = (value.Trim(), otherValue.Trim());
        if (InputOf(value) is not null || InputOf(otherValue) is not null) return false;
        bool same = value == otherValue || ValidNumber(value, out double number) && ValidNumber(otherValue, out double otherNumber) && number == otherNumber;
        return (op, otherOp) switch
        {
            ("true", "false") or ("false", "true") => true,
            ("eq", "eq") => !same,
            ("eq", "ne") or ("ne", "eq") => same,
            _ => false,
        };
    }

    /// <summary>A rule and the functions it runs in the moment of its event, each with the values it is given.</summary>
    static IEnumerable<BlockRow> Ran(BlockRow row, IReadOnlyList<BlockRow> rows, int deep = 0)
    {
        yield return row;
        // (a function that runs itself is a fault of its own)
        if (deep > 8) yield break;
        foreach (var action in AtOnce(row).Where(action => action.Kind == "run"))
            if (FunctionOf(rows, action.Name) is { } function)
                foreach (var filled in Fillings(function, ValuesOf(action, function), rows))
                    foreach (var run in Ran(filled, rows, deep + 1)) yield return run;
    }

    /// <summary>What a rule does before anything it has to wait for.</summary>
    static IEnumerable<BlockAction> AtOnce(BlockRow row)
    {
        foreach (var action in row.Then)
        {
            yield return action;
            if (BeforeRest(action) is not null) yield break;
        }
    }
}
