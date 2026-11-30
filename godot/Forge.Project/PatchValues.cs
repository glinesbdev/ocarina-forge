using System.Globalization;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's data values as Longshot patches write them. Longshot gives a new JSON number the type it looks like: a
/// whole number an int (or int64), any other a float. A number of another type needs the type named by a <c>set</c>.
/// </summary>
public static class PatchValues
{
    /// <summary>A value as JSON. Floats always have a decimal point or an exponent.</summary>
    public static JsonNode? Json(object? value) => value switch
    {
        null => null,
        bool flag => JsonValue.Create(flag),
        string text => JsonValue.Create(text),
        int number => JsonValue.Create(number),
        long number => JsonValue.Create(number),
        uint number => JsonValue.Create(number),
        ulong number => JsonValue.Create(number),
        float number => Number(number.ToString("R", CultureInfo.InvariantCulture), float.IsFinite(number)),
        double number => Number(number.ToString("R", CultureInfo.InvariantCulture), double.IsFinite(number)),
        BymlU32 number => JsonValue.Create(number.Value),
        BymlU64 number => JsonValue.Create(number.Value),
        BymlS64 number => JsonValue.Create(number.Value),
        BymlF64 number => Json(number.Value),
        IReadOnlyDictionary<string, object?> map => new JsonObject(
            map.Select(pair => KeyValuePair.Create(pair.Key, Json(pair.Value)))),
        IEnumerable<object?> list => new JsonArray(list.Select(Json).ToArray()),
        float[] numbers => new JsonArray(numbers.Select(number => Json(number)).ToArray()),
        _ => throw new InvalidOperationException($"A {value.GetType().Name} value cannot be written to a patch."),
    };

    static JsonNode Number(string text, bool finite)
    {
        if (!finite) throw new InvalidOperationException("A patch cannot hold an infinite or undefined number.");
        if (text.AsSpan().IndexOfAny('.', 'E') < 0) text += ".0";
        return JsonNode.Parse(text)!;
    }

    /// <summary>
    /// The type a <c>set</c> must name for a value to get it, or null when Longshot gives it that type by itself or the
    /// value is a list or dictionary.
    /// </summary>
    public static string? NamedType(object? value) => value switch
    {
        uint or BymlU32 => "uint",
        ulong or BymlU64 => "uint64",
        long or BymlS64 => "int64",
        double or BymlF64 => "double",
        _ => null,
    };

    /// <summary>
    /// Whether adding the whole of <paramref name="value"/> gives each value inside it the type it has here, so that
    /// nothing needs retyping: a patch that appends to a list cannot say where its item will be.
    /// </summary>
    public static bool Inferred(object? value) => value switch
    {
        null or bool or string or int or float => true,
        long number => number is < int.MinValue or > int.MaxValue,
        BymlS64 number => number.Value is < int.MinValue or > int.MaxValue,
        ulong number => number > long.MaxValue,
        BymlU64 number => number.Value > long.MaxValue,
        IReadOnlyDictionary<string, object?> map => map.Values.All(Inferred),
        IList<object?> list => list.All(Inferred),
        _ => false,
    };

    /// <summary>
    /// The values inside <paramref name="value"/> that Longshot would give another type when the whole of it is added,
    /// by their path below <paramref name="path"/>.
    /// </summary>
    public static IEnumerable<(string Path, object Value, string Type)> Retypes(string path, object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> map)
        {
            foreach (var (key, item) in map)
                foreach (var found in Retypes($"{path}/{Part(key)}", item)) yield return found;
        }
        else if (value is IList<object?> list)
        {
            for (int index = 0; index < list.Count; index++)
                foreach (var found in Retypes($"{path}/{index}", list[index])) yield return found;
        }
        else if (value is not null && NamedType(value) is { } type) yield return (path, value, type);
    }

    /// <summary>One part of a patch path: Longshot reads <c>~1</c> as a slash and <c>~0</c> as a tilde.</summary>
    public static string Part(string key) => key.Replace("~", "~0").Replace("/", "~1");

    /// <summary>
    /// Whether two values are the same to the game. Numbers are compared by value, a float within float precision, so an
    /// editor that holds every number as 64 bits changes nothing by itself.
    /// </summary>
    public static bool Same(object? original, object? edited)
    {
        if (original is IReadOnlyDictionary<string, object?> map)
        {
            return edited is IReadOnlyDictionary<string, object?> other && map.Count == other.Count
                && map.All(pair => other.TryGetValue(pair.Key, out var value) && Same(pair.Value, value));
        }
        if (original is IList<object?> list)
        {
            return edited is IList<object?> values && list.Count == values.Count
                && list.Zip(values).All(pair => Same(pair.First, pair.Second));
        }
        if (Whole(original) is { } whole) return Whole(edited) == whole || Real(edited) == (double)whole;
        if (original is float single)
            return Real(edited) is { } real && (float)real == single;
        if (original is double or BymlF64)
            return Real(edited) == Real(original);
        return Equals(original, edited);
    }

    /// <summary>
    /// An edited value in the type the original has, or null when it does not fit that type, such as a fraction where
    /// the game has a whole number.
    /// </summary>
    public static object? As(object? original, object? edited)
    {
        switch (original)
        {
            case int: return Fit(int.MinValue, int.MaxValue, number => (int)number);
            case uint: return Fit(0, uint.MaxValue, number => (uint)number);
            case long: return Fit(long.MinValue, long.MaxValue, number => (long)number);
            case ulong: return Fit(0, ulong.MaxValue, number => (ulong)number);
            case BymlU32: return Fit(0, uint.MaxValue, number => new BymlU32((uint)number));
            case BymlS64: return Fit(long.MinValue, long.MaxValue, number => new BymlS64((long)number));
            case BymlU64: return Fit(0, ulong.MaxValue, number => new BymlU64((ulong)number));
            case float:
                return Real(edited) is { } single && Math.Abs(single) <= float.MaxValue ? (float)single : null;
            case double: return Real(edited) is { } wide ? wide : null;
            case BymlF64: return Real(edited) is { } boxed ? new BymlF64(boxed) : null;
            case bool: return edited is bool ? edited : null;
            case string: return edited is string ? edited : null;
            case IList<object?> list:
                if (edited is not IList<object?> values) return null;
                var result = new List<object?>(values.Count);
                for (int index = 0; index < values.Count; index++)
                {
                    // A longer list takes the type of its last original item.
                    object? model = list.Count == 0 ? New(values[index]) : list[Math.Min(index, list.Count - 1)];
                    object? item = As(model, values[index]);
                    if (item is null && values[index] is not null) return null;
                    result.Add(item);
                }
                return result;
            case IReadOnlyDictionary<string, object?> map:
                if (edited is not IReadOnlyDictionary<string, object?> entries) return null;
                var written = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var (key, value) in entries)
                {
                    object? item = map.TryGetValue(key, out var had) ? As(had, value) : New(value);
                    if (item is null && value is not null) return null;
                    written.Add(key, item);
                }
                return written;
            default: return edited;
        }

        object? Fit(decimal low, decimal high, Func<decimal, object> make)
        {
            decimal? number = Whole(edited);
            if (number is null && Real(edited) is { } real && Math.Abs(real) < 1e18 && Math.Floor(real) == real)
                number = (decimal)real;
            return number >= low && number <= high ? make(number.Value) : null;
        }
    }

    /// <summary>
    /// A value the game does not have yet, in the types it mostly uses: an editor holds numbers as 64 bits, and the
    /// game's are 32 bits unless they need more.
    /// </summary>
    public static object? New(object? value) => value switch
    {
        long number and >= int.MinValue and <= int.MaxValue => (int)number,
        double number when Math.Abs(number) <= float.MaxValue => (float)number,
        IList<object?> list => list.Select(New).ToList(),
        IReadOnlyDictionary<string, object?> map =>
            map.ToDictionary(pair => pair.Key, pair => New(pair.Value), StringComparer.Ordinal),
        _ => value,
    };

    static decimal? Whole(object? value) => value switch
    {
        int number => number,
        uint number => number,
        long number => number,
        ulong number => number,
        BymlU32 number => number.Value,
        BymlS64 number => number.Value,
        BymlU64 number => number.Value,
        _ => null,
    };

    static double? Real(object? value) => value switch
    {
        float number => number,
        double number => number,
        BymlF64 number => number.Value,
        _ => Whole(value) is { } whole ? (double)whole : null,
    };
}
