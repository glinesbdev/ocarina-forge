using System.Collections.Concurrent;
using System.Globalization;

namespace OcarinaForge.Import;

/// <summary>A part of the day the game gives a character.</summary>
/// <param name="From">In minutes since midnight, or null where the game names no hour.</param>
/// <param name="Words">What the character does, in a few words, with the hour.</param>
public sealed record GameDayPart(int? From, string Words);

/// <summary>What the game has a character do by itself: its usual day, and how many others the story has for it.</summary>
public sealed record ActorDay(IReadOnlyList<GameDayPart> Parts, int Others)
{
    /// <summary>So many parts are named one by one; more would not fit where this is shown.</summary>
    const int Named = 4;

    static readonly uint Walk = Murmur3.Hash32("Wander1"), Home = Murmur3.Hash32("GoBackHome"), Bed = Murmur3.Hash32("Sleep1"),
        Timed = Murmur3.Hash32("Free"), Noon = Murmur3.Hash32("Noon"), Night = Murmur3.Hash32("Night");
    static readonly HashSet<uint> Places = [.. Enumerable.Range(1, 10).Select(number => Murmur3.Hash32($"Action{number}"))];

    /// <summary>The day of an actor, or null when it has no schedule and so cannot be given one.</summary>
    public static ActorDay? Read(DumpFolder dump, string actor, Func<string, object?>? edited = null)
    {
        if (ActorSchedule.Lists(dump, actor, edited) is not { } lists) return null;
        var parts = (lists.Usual ?? []).OfType<Dictionary<string, object?>>().Select(Part).OrderBy(part => part.From ?? -1).ToList();
        return new(parts, lists.Conditional?.OfType<Dictionary<string, object?>>().Count() ?? 0);
    }

    static GameDayPart Part(Dictionary<string, object?> action)
    {
        uint type = ActorSchedule.Type(action), when = ActorSchedule.Type(action, "ActionTimeDivision");
        string does = type == Walk ? "walks its rail" : type == Home ? "goes home" : type == Bed ? "goes to bed"
            : Places.Contains(type) ? "goes to a place" : "stays where it stands";
        if (when != Timed) return new(null, when == Noon ? $"by day {does}" : when == Night ? $"by night {does}" : does);
        int from = Whole(action, "StartTime") * 60 + Whole(action, "StartTime_Minutes");
        return new(from, string.Create(CultureInfo.InvariantCulture, $"{from / 60}:{from % 60:00} {does}"));
    }

    static int Whole(Dictionary<string, object?> action, string field) => action.GetValueOrDefault(field) switch
    {
        int value => value,
        long value => (int)value,
        BymlU32 value => (int)value.Value,
        float value => (int)value,
        double value => (int)value,
        _ => 0,
    };

    /// <summary>The day in one line, such as "6:00 walks its rail, 18:00 goes home; 4 other days in the story".</summary>
    public string Words
    {
        get
        {
            string day = Parts.Count == 0 ? "stays where it stands" : string.Join(", ", Parts.Take(Parts.Count > Named + 1 ? Named : Parts.Count).Select(part => part.Words));
            if (Parts.Count > Named + 1) day += $" and {Parts.Count - Named} more";
            return Others == 0 ? day : $"{day}; {Others} other {(Others == 1 ? "day" : "days")} in the story";
        }
    }
}

/// <summary>The characters that steps of the game's story give a schedule of the step's own, whatever their day is.</summary>
public static class StoryDays
{
    static readonly ConcurrentDictionary<string, IReadOnlySet<string>> Known = new(StringComparer.Ordinal);

    /// <summary>Their actors. Reads the game's table of quests the first time, so call it in the background.</summary>
    public static IReadOnlySet<string> Of(DumpFolder dump) => Known.GetOrAdd(dump.Root, _ => Read(dump));

    static HashSet<string> Read(DumpFolder dump)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        string? table = dump.Files("RSDB", "Challenge.Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();
        if (table is null || dump.ReadByml(table) is not List<object?> rows) return found;
        foreach (var participant in Dictionaries(rows).SelectMany(row => Dictionaries(row.GetValueOrDefault("Steps")))
            .SelectMany(step => Dictionaries(step.GetValueOrDefault("Participants"))))
            if (participant.GetValueOrDefault("Schedule") is string { Length: > 0 } && participant.GetValueOrDefault("ActorName") is string { Length: > 0 } name)
                found.Add(name[(name.LastIndexOf('/') + 1)..].Split('.')[0]);
        return found;
    }

    static IEnumerable<Dictionary<string, object?>> Dictionaries(object? list) => (list as List<object?>)?.OfType<Dictionary<string, object?>>() ?? [];
}
