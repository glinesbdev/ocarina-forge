using System.Globalization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

public enum DayDoes { Walks, Goes, Sleeps, GoesHome }

/// <summary>A place of a day: a marker in the map.</summary>
/// <param name="Face">Which way the character faces there, in degrees about the vertical, as an actor is turned.</param>
public sealed record DaySpot(string Name, float[] Position, float Face);

/// <summary>A rail of the map a character walks along, in map coordinates.</summary>
public sealed record DayRail(string Name, IReadOnlyList<RailPoint> Points, bool Closed);

/// <summary>What a character does from one hour to the next.</summary>
/// <param name="From">In minutes since midnight, or null for the one part of a day that has only that.</param>
/// <param name="Spot">Where it goes, sleeps or is at home. Null while none is chosen.</param>
/// <param name="Rail">What it walks along. Null while none is chosen.</param>
/// <param name="Animation">What it does at the place, by the game's name, or empty to stand.</param>
/// <param name="AtOnce">It is put at the place without walking there. Where Link is near, or would see it appear, the game waits until he is away.</param>
/// <param name="InBed">It lies on the bed at the place, one of the game's own. The game uses it for Talon in Kakariko Village alone.</param>
public sealed record DayPart(int? From, DayDoes Does, DaySpot? Spot = null, DayRail? Rail = null, string Animation = "",
    bool Runs = false, bool AtOnce = false, bool InBed = false);

/// <summary>A day in place of the usual one, while a flag of the project is on or off.</summary>
public sealed record OtherDay(string Flag, bool WhileOff, IReadOnlyList<DayPart> Parts);

/// <summary>What stops a day from being exported.</summary>
/// <param name="Other">The other day it is in, counted from 0, or -1 for the usual one or the whole.</param>
/// <param name="Part">The part, counted from 0 as the author has them, or -1.</param>
public sealed record DayProblem(string Text, int Other = -1, int Part = -1);

/// <summary>A character's day: what it does by the hour, and the other days it has while a flag says so.</summary>
/// <param name="Parts">Empty when the game's own day stays, and only the others are the author's.</param>
public sealed partial record CharacterDay(IReadOnlyList<DayPart> Parts, IReadOnlyList<OtherDay> Others)
{
    /// <summary>What Longshot's <c>schedule()</c> takes.</summary>
    public const int MostParts = 10, MostPlaces = 9, MostOthers = 8;

    /// <summary>How far apart two markers may be and still be one place, in metres and degrees.</summary>
    const float SamePlace = 0.05f, SameTurn = 1;

    public bool Empty => Parts.Count == 0 && Others.Count == 0;

    /// <summary>Every part with the day it is in.</summary>
    public IEnumerable<(int Other, int Index, DayPart Part)> All =>
        Parts.Select((part, index) => (-1, index, part)).Concat(Others.SelectMany((other, at) => other.Parts.Select((part, index) => (at, index, part))));

    /// <summary>The parts in the order of their hours, each with its place in the author's list.</summary>
    public static IReadOnlyList<(int Index, DayPart Part)> InOrder(IReadOnlyList<DayPart> parts) =>
        [.. parts.Select((part, index) => (index, part)).OrderBy(item => item.part.From ?? -1)];

    /// <summary>What a day does at an hour. Before the first hour the last part of the evening before still holds.</summary>
    /// <returns>Its place in <paramref name="parts"/>, or -1 when there are none.</returns>
    public static int At(IReadOnlyList<DayPart> parts, int minutes)
    {
        var order = InOrder(parts);
        if (order.Count == 0) return -1;
        return (order.LastOrDefault(item => (item.Part.From ?? 0) <= minutes) is { Part: not null } now ? now : order[^1]).Index;
    }

    /// <summary>All that stops this day, in the order an author reads it. Empty when it can be exported.</summary>
    /// <param name="body">What the character's body can do, or null while that is not known: then nothing is said of it.</param>
    public IReadOnlyList<DayProblem> Problems(WalkingBody? body = null)
    {
        var found = new List<DayProblem>();
        if (Parts.Count == 0 && Others.Count == 0) found.Add(new("This day has no part yet."));
        Day(-1, Parts);
        for (int at = 0; at < Others.Count; at++)
        {
            if (Others[at].Parts.Count == 0) found.Add(new("This other day has no part yet.", at));
            if (Others[at].Flag.Length == 0) found.Add(new("Choose the flag that says when this day is.", at));
            Day(at, Others[at].Parts);
        }
        if (Others.Count > MostOthers) found.Add(new($"A character has at most {MostOthers} other days, and this one has {Others.Count}."));
        int places = All.Count(item => item.Part.Does == DayDoes.Goes);
        if (places > MostPlaces)
            found.Add(new($"A character goes to at most {MostPlaces} places in all its days together, and this one to {places}. A place it goes to twice counts twice."));
        if (All.Select(item => item.Part.Rail?.Name).OfType<string>().Distinct(StringComparer.Ordinal).ToList() is { Count: > 1 } rails)
            found.Add(new($"A character walks one rail in all its days together, and this one walks {string.Join(" and ", rails)}."));
        One(DayDoes.GoesHome, "home", "A second one can be a place it goes to.");
        One(DayDoes.Sleeps, "bed", "For a second one choose \"goes to a place\" with an animation that sleeps.");
        return found;

        void Day(int other, IReadOnlyList<DayPart> parts)
        {
            if (parts.Count > MostParts) found.Add(new($"A day has at most {MostParts} parts, and this one has {parts.Count}.", other));
            for (int index = 0; index < parts.Count; index++)
            {
                var part = parts[index];
                void Say(string text) => found.Add(new(text, other, index));
                if (parts.Count > 1 && part.From is null) Say("Give it an hour: a day of several parts needs one for each.");
                if (part.From is { } from && parts.Take(index).Any(earlier => earlier.From == from))
                    Say($"Two parts begin at {Clock(from)}. Give one of them another hour.");
                if (part.Does == DayDoes.Walks && part.Rail is null) Say("Choose the rail it walks along.");
                if (part.Does != DayDoes.Walks && part.Spot is null) Say("Choose the place, or press New place.");
                if (part.Rail is { } rail && part.Does == DayDoes.Walks && DayPaths.Of(rail.Points, rail.Closed).Refused is { Length: > 0 } refused)
                    Say($"{rail.Name} cannot be walked by the hour: {refused}.");
                if (body is { Walks: false }) if (part.Does == DayDoes.Walks) Say("This character has no animation of walking, so it cannot walk along a rail.");
                    else if (!part.AtOnce) Say("This character has no animation of walking, so it cannot go there. Turn on Skips the walk.");
                if (body is { Runs: false, Walks: true } && part.Runs) Say(WhyNoRun);
            }
        }

        void One(DayDoes does, string what, string instead)
        {
            var spots = All.Where(item => item.Part.Does == does && item.Part.Spot is not null).ToList();
            var other = spots.FirstOrDefault(item => !Same(item.Part.Spot!, spots[0].Part.Spot!));
            if (other.Part is not null)
                found.Add(new($"A character has one {what}, and this one has two: {spots[0].Part.Spot!.Name} and {other.Part.Spot!.Name}. {instead}", other.Other, other.Index));
        }
    }

    /// <summary>What an author should know of a character whose brain is not the villagers' usual one, or null for those who have that.</summary>
    /// <param name="brain">As <see cref="ActorBehaviour.Brain"/> gives it.</param>
    public static string? WaysOfItsOwn(string brain)
    {
        if (brain == ActorBehaviour.UsualBrain) return null;
        if (brain.Length == 0) return "Nothing in the game decides what this character does next, so it may stay where it stands. Whether it keeps to a day was not seen in the game yet.";
        // (seen with Npc_Kokiri_007_Child, 2026-12-31)
        if (brain.StartsWith("Npc_Blocker.", StringComparison.Ordinal))
            return "This character stands in Link's way by nature. In the game it walked to a place though it was to skip the walk, and went back to stand in his way. Choose another one for a day.";
        string does = brain.Split('.')[0] switch
        {
            "NpcSecurityGuard" => "keeps watch for Link",
            "NpcMusician" => "plays music",
            "Npc_WeaponSwinger" => "swings a weapon",
            var name when name.StartsWith("NpcChase", StringComparison.Ordinal) => "runs after others",
            _ => "has ways of its own",
        };
        return $"This character {does}, and what decides that is not what sends the other villagers about their day. Whether it keeps to a day was not seen in the game yet.";
    }

    public const string WhyNoRun = "This character's body has no animation of slowing down from a run, so it would stop short of the place. Let it walk.";

    static bool Same(DaySpot a, DaySpot b) => a.Position.Zip(b.Position).All(pair => Math.Abs(pair.First - pair.Second) <= SamePlace)
        && Math.Abs(Math.IEEERemainder(a.Face - b.Face, 360)) <= SameTurn;

    /// <summary>
    /// Why other days alone cannot stand beside the game's own day at a placement, or null when they can. The anchors and the
    /// rail a day goes to are links of the placement, one of a kind: the ones of another day would take the place of the game's
    /// while the game's own day is.
    /// </summary>
    /// <param name="linked">The actors the game's placement is linked to.</param>
    /// <param name="follows">It follows a rail.</param>
    public string? Beside(IReadOnlySet<string> linked, bool follows)
    {
        if (Parts.Count > 0 || Others.Count == 0) return null;
        int places = All.Count(item => item.Part.Does == DayDoes.Goes);
        string? taken = Enumerable.Range(1, places).Any(number => linked.Contains($"AnchorAction{number}")) ? "go to places"
            : linked.Contains("AnchorGoBackHome") && All.Any(item => item.Part.Does == DayDoes.GoesHome) ? "go home"
            : linked.Contains("AnchorSleep") && All.Any(item => item.Part.Does == DayDoes.Sleeps) ? "go to bed"
            : follows && All.Any(item => item.Part.Does == DayDoes.Walks) ? "walk a rail" : null;
        if (taken is null) return null;
        // (home and bed are links of their own, so a place can be told as one of them)
        string[] free = [.. new[] { ("AnchorGoBackHome", DayDoes.GoesHome, "\"goes home\""), ("AnchorSleep", DayDoes.Sleeps, "\"sleeps\"") }
            .Where(kind => taken == "go to places" && places == 1 && !linked.Contains(kind.Item1) && !All.Any(item => item.Part.Does == kind.Item2)).Select(kind => kind.Item3)];
        return $"The game's own days of this character, those of the story too, {taken} as well, and Longshot has one set of places and rails for all days of a character. "
            + $"Give it a usual day of yours too{(free.Length > 0 ? $", or choose {string.Join(" or ", free)} for the place" : "")}.";
    }

    /// <summary>An hour as the game shows it, such as <c>6:30</c>.</summary>
    public static string Clock(int minutes) => string.Create(CultureInfo.InvariantCulture, $"{minutes / 60 % 24}:{minutes % 60:00}");

    /// <summary>A part in a few words, for one line: "12:00 at Well, sits on the ground".</summary>
    public static string Words(DayPart part)
    {
        string does = part.Does switch
        {
            DayDoes.Walks => $"{(part.Runs ? "runs" : "walks")} {part.Rail?.Name ?? "(no rail yet)"}",
            DayDoes.Sleeps => $"sleeps at {part.Spot?.Name ?? "(no place yet)"}",
            DayDoes.GoesHome => $"goes home, {part.Spot?.Name ?? "(no place yet)"}",
            _ => $"at {part.Spot?.Name ?? "(no place yet)"}" + (part.Animation.Length == 0 ? "" : $", {Animation(part.Animation)}"),
        };
        return part.From is { } from ? $"{Clock(from)} {does}" : $"All day {does}";
    }

    /// <summary>An animation's name in words: what it looks like where that is known, else the game's name without its frame.</summary>
    public static string Animation(string name) => new HeldAnimation(name, "").Looks is { Length: > 0 } looks ? looks
        : Words().Replace(string.Join(' ', name.Split('_').Where(word => word is not ("Act" or "Wait"))), " ").ToLowerInvariant();

    /// <summary>Where a name such as <c>LookAround</c> goes on with a new word.</summary>
    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex Words();
}
