#nullable enable
using Godot;
using System.Collections.Generic;
using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Events;

/// <summary>
/// The bool and int flags of a play session. A flag starts at the value in <c>res://events/gamedata.json</c>.
/// Nothing is saved between runs.
/// </summary>
public sealed class GameFlags
{
    public const string Defaults = "res://events/gamedata.json";

    readonly Dictionary<uint, Variant> _values = new();
    readonly Godot.Collections.Dictionary _bools;
    readonly Godot.Collections.Dictionary _ints;

    public GameFlags()
    {
        var data = Godot.FileAccess.FileExists(Defaults)
            ? Json.ParseString(Godot.FileAccess.GetFileAsString(Defaults)).AsGodotDictionary()
            : new Godot.Collections.Dictionary();
        _bools = data.TryGetValue("bool", out var bools) ? bools.AsGodotDictionary() : new();
        _ints = data.TryGetValue("int", out var ints) ? ints.AsGodotDictionary() : new();
    }

    /// <summary>The flag's value, or null when the game data list has no bool of that name.</summary>
    public bool? Bool(string name) => Find(_bools, name)?.AsBool();

    /// <summary>The flag's value, or null when the game data list has no int of that name.</summary>
    public int? Int(string name) => Find(_ints, name)?.AsInt32();

    public bool Set(string name, bool value) => Store(_bools, name, value);

    public bool Set(string name, int value) => Store(_ints, name, value);

    Variant? Find(Godot.Collections.Dictionary defaults, string name)
    {
        uint hash = Murmur3.Hash32(name);
        string key = hash.ToString(CultureInfo.InvariantCulture);
        if (!defaults.ContainsKey(key)) return null;
        return _values.TryGetValue(hash, out var value) ? value : defaults[key];
    }

    bool Store(Godot.Collections.Dictionary defaults, string name, Variant value)
    {
        if (Find(defaults, name) is null) return false;
        _values[Murmur3.Hash32(name)] = value;
        return true;
    }
}
