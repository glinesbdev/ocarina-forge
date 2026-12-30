using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>How hard a thing is to lift, as the game grades it: anyone can, or it takes one of the gauntlets.</summary>
public enum LiftGrade { Anyone, Low, Middle, High }

/// <summary>What the game says of a thing Link can lift.</summary>
/// <param name="Grade">Who can lift it.</param>
/// <param name="Kind">The heading it is under in a list, such as <c>Pots</c>.</param>
/// <param name="CanSetDown">Link can set it down again. A pot or a rock he can only throw.</param>
/// <param name="Fuse">It is a bomb: lifting it lights it, and it goes off by itself.</param>
/// <param name="Half">Half of how deep its model is, in metres.</param>
public sealed record LiftFacts(LiftGrade Grade, string Kind, bool CanSetDown, bool Fuse, double Half)
{
    /// <summary>How far ahead of Link its middle is when it is put before him: the game lets him grab what is close in front of him.</summary>
    public double Ahead => Math.Round(Math.Max(0.5, Half + 0.26), 2);
}

/// <summary>
/// The things of the game that Link lifts over his head, from what each actor's pack says of it (<c>LiftableParam</c>). No table of
/// the game lists them, so all are found by reading every pack that can hold one: once a session, off the main thread.
/// </summary>
public static class LiftableThings
{
    /// <summary>The words the game's files have as hashes.</summary>
    static readonly uint PutOnly = Murmur3.Hash32("PutOnly"), ThrowOnly = Murmur3.Hash32("ThrowOnly"), Bomb = Murmur3.Hash32("Bomb");

    /// <summary>What Link has over his head, and is no thing to take out: what he picks up from the ground, a fish, a lure.</summary>
    static readonly HashSet<uint> Never = [1594151047, 2298413722, Murmur3.Hash32("Fish")];

    static readonly Dictionary<uint, string> Kinds = new()
    {
        [Murmur3.Hash32("Bomb")] = "Bombs", [Murmur3.Hash32("Kokko")] = "Cuccos", [2668462369] = "Pots", [4283098762] = "Grass",
        [3796744504] = "Rocks", [4193911890] = "Rocks", [1250937147] = "Rocks",
    };

    /// <summary>The first letters of the actors that can be one.</summary>
    static readonly string[] Starts = ["Obj_", "Item_", "Animal_", "Npc_", "Pot"];

    static readonly Dictionary<(string Dump, string Actor), LiftFacts?> Known = [];
    static readonly Dictionary<string, Task<IReadOnlyList<(string Actor, LiftFacts Facts)>>> Lists = [];

    /// <summary>The number a grade has in the game's files.</summary>
    public static uint Hash(LiftGrade grade) => Murmur3.Hash32(grade == LiftGrade.Anyone ? "None" : grade.ToString());

    /// <summary>The items that let Link lift what is of a grade, the weakest first.</summary>
    public static readonly IReadOnlyList<string> Gauntlets = ["Item_Gauntlet_Goron", "Item_Gauntlet_Silver", "Item_Gauntlet_Gold"];

    /// <summary>Who can lift what is of a grade, for the author.</summary>
    public static string Who(LiftGrade grade) => grade switch
    {
        LiftGrade.Low => "Link with the Goron Bracelet",
        LiftGrade.Middle => "Link with the Silver Gauntlets",
        LiftGrade.High => "Link with the Golden Gauntlets",
        _ => "Anyone",
    };

    /// <summary>What the game says of one of its actors, or null when Link cannot lift it.</summary>
    public static LiftFacts? Of(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        LiftFacts? facts = null;
        try { facts = Read(dump, actor); }
        catch (ImportException) { }
        lock (Known) Known[(dump.Root, actor)] = facts;
        return facts;
    }

    static LiftFacts? Read(DumpFolder dump, string actor)
    {
        if (!ActorLooks.ValidName(actor) || GroundPickups.Pack(dump, actor) is not { } files
            || ActorBehaviour.Components(files, actor).GetValueOrDefault("LiftableRef") is not { } reference
            || ActorFacter.Load(files, dump, reference) is not { } said) return null;
        if (Enum.GetValues<LiftGrade>().Where(grade => Hash(grade) == Number(said, "LiftGrade")).ToList() is not [var grade]) return null;
        uint kind = Number(said, "LiftableType"), how = Number(said, "PutThrowPossibility");
        if (Never.Contains(kind) || how == PutOnly) return null;
        var row = ActorLooks.Row(dump, "ActorInfo", actor);
        double Depth(string key) => (row?.GetValueOrDefault(key) as Dictionary<string, object?>)?.GetValueOrDefault("Z") is float z ? z : 0;
        return new LiftFacts(grade, Kinds.GetValueOrDefault(kind, "Other things"), how != ThrowOnly, kind == Bomb, Math.Max(Depth("ModelAabbMax"), -Depth("ModelAabbMin")));
    }

    static uint Number(Dictionary<string, object?> said, string key) => said.GetValueOrDefault(key) switch
    {
        uint number => number,
        BymlU32 number => number.Value,
        int number => unchecked((uint)number),
        _ => 0,
    };

    /// <summary>The game's things Link can lift, by their names. The first call of a session starts to look for them; <paramref name="ready"/> says when they are found.</summary>
    /// <returns>Null while they are looked for.</returns>
    public static IReadOnlyList<(string Actor, LiftFacts Facts)>? List(DumpFolder dump, out Task ready)
    {
        Task<IReadOnlyList<(string, LiftFacts)>>? list;
        lock (Lists)
            if (!Lists.TryGetValue(dump.Root, out list)) Lists[dump.Root] = list = Task.Run(() => Find(dump));
        ready = list;
        return list.IsCompletedSuccessfully ? list.Result : null;
    }

    static IReadOnlyList<(string, LiftFacts)> Find(DumpFolder dump)
    {
        // (what has no model is what others are made from, and would not be seen)
        var actors = dump.Files("Pack/Actor", "*.pack*").Select(file => Path.GetFileName(file).Split('.')[0]).Distinct()
            .Where(actor => Starts.Any(start => actor.StartsWith(start, StringComparison.Ordinal))
                && ActorLooks.Row(dump, "ActorInfo", actor)?.GetValueOrDefault("ModelProjectName") is string { Length: > 0 }).ToList();
        return [.. actors.AsParallel().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2))
            .Select(actor => (Actor: actor, Facts: Of(dump, actor))).Where(found => found.Facts is not null)
            .Select(found => (found.Actor, found.Facts!)).OrderBy(found => found.Actor, StringComparer.Ordinal)];
    }
}
