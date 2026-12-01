using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>A placement's <c>Presence</c>: the game places the actor only while a flag is on, or off.</summary>
/// <param name="WhileOff">The actor is there while the flag is off.</param>
/// <param name="Lazy">The game's <c>IsCheckLazy</c>. What it changes is not known.</param>
public sealed record PlacementCondition(string Flag, bool WhileOff = false, bool Lazy = false)
{
    public const string Key = "Presence";

    /// <summary>The condition as a placement holds it.</summary>
    public Dictionary<string, object?> Value => new(StringComparer.Ordinal)
    {
        ["FlagName"] = Flag, ["IsCheckLazy"] = Lazy, ["IsNegation"] = WhileOff,
    };

    /// <summary>
    /// Reads what a node says its condition is: a dictionary naming a flag, or an empty one for none at all. False
    /// when it says neither.
    /// </summary>
    public static bool TryRead(object? held, out PlacementCondition? condition)
    {
        condition = null;
        if (held is not IReadOnlyDictionary<string, object?> map) return false;
        if (map.Count == 0) return true;
        if (map.GetValueOrDefault("FlagName") is not string { Length: > 0 } flag) return false;
        condition = new PlacementCondition(flag, map.GetValueOrDefault("IsNegation") is true,
            map.GetValueOrDefault("IsCheckLazy") is true);
        return true;
    }

    /// <summary>What a mod changes to give one of the game's placements this condition, or none.</summary>
    public static List<ValueEdit> Changes(ActorPlacement actor, PlacementCondition? wanted)
    {
        var changes = new List<ValueEdit>();
        bool has = actor.SourceRecord?.ContainsKey(Key) == true;
        if (wanted is null)
        {
            if (has) changes.Add(new ValueEdit(actor.Hash, Key, ValueChange.Remove, Index: actor.Index));
            return changes;
        }
        if (!has || actor.SourceRecord![Key] is not IReadOnlyDictionary<string, object?> game)
        {
            changes.Add(new ValueEdit(actor.Hash, Key, has ? ValueChange.Set : ValueChange.Add, wanted.Value,
                actor.Index));
            return changes;
        }
        foreach (var (key, value) in wanted.Value)
        {
            if (game.TryGetValue(key, out var held))
            {
                if (!Equals(held, value))
                    changes.Add(new ValueEdit(actor.Hash, $"{Key}/{key}", ValueChange.Set, value, actor.Index));
            }
            // A switch the game's condition leaves out is off.
            else if (value is not false)
                changes.Add(new ValueEdit(actor.Hash, $"{Key}/{key}", ValueChange.Add, value, actor.Index));
        }
        return changes;
    }
}
