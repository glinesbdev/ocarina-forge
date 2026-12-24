using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The animations an actor's own behaviour asks for by name, read from the behaviour trees in its pack (the <c>ASCommand</c>
/// of its play nodes). Longshot's <c>actors.animated</c> tells a play by this name, so a rule can wait for one: a thing that
/// cannot be hurt, whose hits Longshot never tells, still plays its hit animation.
/// </summary>
public static class PlayedAnimations
{
    static readonly Dictionary<(string Dump, string Actor), IReadOnlyList<string>> Known = [];

    /// <summary>The names, in alphabetical order; empty for an actor with no behaviour to read. Kept for the session.</summary>
    public static IReadOnlyList<string> Of(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        var names = ReadNow(dump, actor);
        lock (Known) Known[(dump.Root, actor)] = names;
        return names;
    }

    static IReadOnlyList<string> ReadNow(DumpFolder dump, string actor)
    {
        if (!CharacterEdits.ValidName(actor)) return [];
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return [];
        var names = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            var files = new SarcArchive(dump.Read(pack));
            foreach (string path in files.Names.Where(name => name.EndsWith(".ainb", StringComparison.Ordinal)))
            {
                AinbFile tree;
                try { tree = AinbFile.Read(files.Read(path)); }
                catch (ImportException) { continue; }
                foreach (var node in tree.Nodes)
                {
                    names.UnionWith(node.Params.Where(item => item.Name == "ASCommand").Select(item => item.Value).OfType<string>());
                    names.UnionWith(node.Inputs.Where(item => item is { Name: "ASCommand", From: < 0, OnBlackboard: false }).Select(item => item.Value).OfType<string>());
                }
            }
        }
        catch (ImportException) { return []; }
        names.Remove("");
        return [.. names];
    }

    /// <summary>The ones among <paramref name="names"/> an actor plays as it is hit, by their names (<c>Damage</c>), the plainest first.</summary>
    public static IReadOnlyList<string> OfAHit(IEnumerable<string> names) =>
        [.. names.Where(name => name.Contains("Damage", StringComparison.OrdinalIgnoreCase)).OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal)];

    /// <summary>
    /// What a rule for a hit on (or a defeat of) an actor that cannot be hurt says: Longshot tells a hit as it lowers a life,
    /// so the rule would never run. With the animation to wait for in its place, when the actor has one. Null when it can be hurt.
    /// </summary>
    public static string? NeverHurt(ActorFacts facts, string trigger, IEnumerable<string> names)
    {
        if (trigger is not ("hit" or "died") || !facts.Exists || (facts.HasLife && !facts.StartsInvincible)) return null;
        string why = $"Note: {facts.Actor} {(facts.HasLife ? "starts out unable to be hurt" : "has no life to lose")}, and only a hit that takes life is told, so this rule may never run.";
        return trigger == "hit" && OfAHit(names) is [var first, ..]
            ? $"{why} It plays an animation when it is hit: use \"an actor plays an animation\", with the condition \"which animation\" is {first}." : why;
    }
}
