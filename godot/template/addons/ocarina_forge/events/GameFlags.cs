#nullable enable
using Godot;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OcarinaForge.Import;

namespace OcarinaForge.Events;

/// <summary>
/// The bool, int, and enum flags of a play session, and the game's flag expressions. A flag starts at the value in
/// <c>res://events/gamedata.json</c>. Nothing is saved between runs.
/// </summary>
public sealed class GameFlags : IFlagValues
{
    public const string Defaults = "res://events/gamedata.json";

    readonly Dictionary<uint, Variant> _values = new();
    readonly Godot.Collections.Dictionary _bools;
    readonly Godot.Collections.Dictionary _ints;
    readonly Godot.Collections.Dictionary _enums;
    readonly Godot.Collections.Dictionary _expressions;

    public GameFlags()
    {
        var data = Godot.FileAccess.FileExists(Defaults)
            ? Json.ParseString(Godot.FileAccess.GetFileAsString(Defaults)).AsGodotDictionary()
            : new Godot.Collections.Dictionary();
        _bools = data.TryGetValue("bool", out var bools) ? bools.AsGodotDictionary() : new();
        _ints = data.TryGetValue("int", out var ints) ? ints.AsGodotDictionary() : new();
        _enums = data.TryGetValue("enum", out var enums) ? enums.AsGodotDictionary() : new();
        _expressions = data.TryGetValue("expression", out var expressions) ? expressions.AsGodotDictionary() : new();
    }

    /// <summary>The flag's value, or null when the game data list has no bool of that name.</summary>
    public bool? Bool(string name) => Bool(Murmur3.Hash32(name));

    /// <summary>The flag's value, or null when the game data list has no int of that name.</summary>
    public int? Int(string name) => Int(Murmur3.Hash32(name));

    /// <summary>
    /// Whether an enum flag holds the named value, or null when the game data list has no enum of that name.
    /// </summary>
    public bool? Is(string name, string value) =>
        Enum(Murmur3.Hash32(name)) is { } flag ? flag.Value == Murmur3.Hash32(value) : null;

    /// <summary>A flag expression's value, or null when it cannot be worked out.</summary>
    public bool? Holds(string expression) => FlagExpression.Evaluate(Murmur3.Hash32(expression), this);

    public bool Set(string name, bool value) => Store(_bools, name, value);

    public bool Set(string name, int value) => Store(_ints, name, value);

    /// <summary>Sets an enum flag to one of its values. False when there is no such flag or value.</summary>
    public bool SetEnum(string name, string value)
    {
        uint flag = Murmur3.Hash32(name), wanted = Murmur3.Hash32(value);
        if (Enum(flag) is not { } held || !held.Order.Contains(wanted)) return false;
        _values[flag] = wanted;
        return true;
    }

    public bool? Bool(uint flag) => Find(_bools, flag)?.AsBool();

    public int? Int(uint flag) => Find(_ints, flag)?.AsInt32();

    public (uint Value, IReadOnlyList<uint> Order)? Enum(uint flag)
    {
        string key = flag.ToString(CultureInfo.InvariantCulture);
        if (!_enums.ContainsKey(key)) return null;
        var row = _enums[key].AsGodotDictionary();
        uint value = _values.TryGetValue(flag, out var set) ? set.AsUInt32() : (uint)row["value"].AsInt64();
        return (value, row["order"].AsGodotArray().Select(item => (uint)item.AsInt64()).ToArray());
    }

    public IReadOnlyList<long[]>? Expression(uint name)
    {
        string key = name.ToString(CultureInfo.InvariantCulture);
        return _expressions.ContainsKey(key)
            ? _expressions[key].AsGodotArray()
                .Select(token => token.AsGodotArray().Select(item => item.AsInt64()).ToArray()).ToArray()
            : null;
    }

    Variant? Find(Godot.Collections.Dictionary defaults, uint flag)
    {
        string key = flag.ToString(CultureInfo.InvariantCulture);
        if (!defaults.ContainsKey(key)) return null;
        return _values.TryGetValue(flag, out var value) ? value : defaults[key];
    }

    bool Store(Godot.Collections.Dictionary defaults, string name, Variant value)
    {
        uint flag = Murmur3.Hash32(name);
        if (Find(defaults, flag) is null) return false;
        _values[flag] = value;
        return true;
    }
}
