namespace OcarinaForge.Import;

/// <summary>The game data a flag expression reads, each by the hash of its name. A missing one is null.</summary>
public interface IFlagValues
{
    bool? Bool(uint flag);
    int? Int(uint flag);

    /// <summary>An enum flag's value, and every value it can take in the order the list has them. All are hashes.</summary>
    (uint Value, IReadOnlyList<uint> Order)? Enum(uint flag);

    /// <summary>A <c>BoolExp</c>'s tokens, each an operator followed by its operands.</summary>
    IReadOnlyList<long[]>? Expression(uint name);
}

/// <summary>
/// Evaluates a <c>BoolExp</c> of the game data list: a postfix list of tokens. The operators and what they rest on
/// are recorded in <c>docs/formats/flags.md</c>.
/// </summary>
public static class FlagExpression
{
    // An expression can use another. This stops one that uses itself.
    const int Depth = 16;

    /// <summary>The expression's value, or null when it uses something missing or an operator not worked out.</summary>
    public static bool? Evaluate(uint name, IFlagValues values) => Evaluate(name, values, 0);

    static bool? Evaluate(uint name, IFlagValues values, int depth)
    {
        if (depth >= Depth || values.Expression(name) is not { } tokens) return null;
        var stack = new Stack<bool>();
        for (int at = 0; at < tokens.Count; at++)
        {
            var token = tokens[at];
            if (token.Length == 0) return null;
            long op = token[0];
            bool? pushed;
            if (op is 3 or 4)
            {
                if (stack.Count < 2) return null;
                bool right = stack.Pop(), left = stack.Pop();
                pushed = op == 3 ? left && right : left || right;
            }
            else if (op == 5)
            {
                if (stack.Count < 1) return null;
                pushed = !stack.Pop();
            }
            else
            {
                if (token.Length < 2) return null;
                uint key = unchecked((uint)token[1]);
                if (op == 0) pushed = values.Bool(key);
                else if (op == 10) pushed = Evaluate(key, values, depth + 1);
                // A comparison names its flag; the next token holds what to compare with.
                else if (op is 1 or 12) pushed = CompareEnum(op, values.Enum(key), Constant(tokens, ++at, 2));
                else if (op is 15 or 18 or 19) pushed = CompareInt(op, values.Int(key), Constant(tokens, ++at, 16));
                else return null;
            }
            if (pushed is not { } value) return null;
            stack.Push(value);
        }
        return stack.Count == 1 ? stack.Pop() : null;
    }

    static long? Constant(IReadOnlyList<long[]> tokens, int at, long op) =>
        at < tokens.Count && tokens[at] is [var held, var value] && held == op ? value : null;

    static bool? CompareEnum(long op, (uint Value, IReadOnlyList<uint> Order)? flag, long? constant)
    {
        if (flag is not { } held || constant is not { } number) return null;
        uint wanted = unchecked((uint)number);
        if (op == 1) return held.Value == wanted;
        int current = IndexOf(held.Order, held.Value), target = IndexOf(held.Order, wanted);
        // After the value, not at it.
        return current < 0 || target < 0 ? null : current > target;
    }

    static bool? CompareInt(long op, int? flag, long? constant) =>
        flag is not { } held || constant is not { } wanted ? null
        : op == 15 ? held == wanted : op == 18 ? held < wanted : held > wanted;

    static int IndexOf(IReadOnlyList<uint> order, uint value)
    {
        for (int i = 0; i < order.Count; i++)
            if (order[i] == value) return i;
        return -1;
    }
}
