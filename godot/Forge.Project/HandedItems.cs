using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What Link holds up as somebody gives him one of the game's items.</summary>
/// <param name="Name">The actor that the game's scene is given, which puts the item in his bag.</param>
/// <param name="Count">How many of the item that gives him.</param>
public sealed record HandedItem(string Name, int Count = 1);

/// <summary>
/// The things that the game's scene "Link holds up what he got" can show (<see cref="OwnTalkFlow.GiveFlow"/>). It takes an actor by its
/// name, puts it over Link's head and turns it there. What he wears or has in his hand is made to hang on him, and has a second actor for
/// this: <c>Obj_Shield_Deku</c> gives <c>Weapon_Shield_Deku</c>. Given the shield itself, the scene has nothing over his head, looks for it
/// all the same, and the game closes (the owner's run, 2027-01-01).
/// </summary>
public static class HandedItems
{
    /// <summary>The animations of everything the scene shows in the game: one of them is the turning.</summary>
    const string Turning = "Item_Common_Animation";

    /// <summary>So many letters of the name the scene reads. A longer one is cut off, and names nothing.</summary>
    public const int LongestName = 31;

    // The ways an actor says that it stands for another: what it puts on Link, and what it is a handful of.
    static readonly string[] Puts = ["ChildEquipment", "AdultEquipment", "BundleActor"];

    // Which goes first where several give the same. The game's conversations name the first two kinds, and a merchant's comes last.
    static readonly string[] Kinds = ["Obj_", "Item_", "TBox_", Goods];

    const string Goods = "Shop_";

    static readonly Dictionary<string, IReadOnlyDictionary<string, HandedItem?>> Known = [];

    /// <summary>For each thing the bag knows what Link holds up as he gets it, or null where the game has nothing for that. Empty when the dump does not say.</summary>
    public static IReadOnlyDictionary<string, HandedItem?> All(DumpFolder dump)
    {
        lock (Known)
            if (Known.TryGetValue(dump.Root, out var known)) return known;
        var found = Find(GroundPickups.PouchRows(dump), ActorLooks.Rows(dump, "ActorInfo"));
        lock (Known) Known[dump.Root] = found;
        return found;
    }

    /// <summary>What Link holds up for one of the game's items: the item itself where the dump does not say, and null where the game has nothing for that.</summary>
    public static HandedItem? Of(DumpFolder dump, string item) => All(dump).TryGetValue(item, out var held) ? held : new HandedItem(item);

    /// <summary>The same from the tables: the bag's (<c>PouchActorInfo</c>) and the actors' (<c>ActorInfo</c>).</summary>
    public static Dictionary<string, HandedItem?> Find(IReadOnlyDictionary<string, Dictionary<string, object?>> bag, IReadOnlyDictionary<string, Dictionary<string, object?>> actors)
    {
        var all = new Dictionary<string, HandedItem?>(StringComparer.Ordinal);
        var shown = bag.Keys.Where(Turns).ToList();
        if (shown.Count == 0) return all;
        var others = new Dictionary<string, List<HandedItem>>(StringComparer.Ordinal);
        foreach (string name in shown.Where(name => Kind(name) >= 0))
        {
            int count = bag[name].GetValueOrDefault("BundleActorNum") is int several and > 1 ? several : 1;
            foreach (string gives in Puts.Select(key => Named(bag[name].GetValueOrDefault(key))).Append(actors[name].GetValueOrDefault("ActorName") as string ?? "").Distinct())
            {
                if (gives.Length == 0 || gives == name) continue;
                if (!others.TryGetValue(gives, out var those)) others[gives] = those = [];
                those.Add(new HandedItem(name, count));
            }
        }
        foreach (string item in bag.Keys)
            all[item] = Kind(item) >= 0 && Turns(item) ? new HandedItem(item)
                : others.GetValueOrDefault(item)?.OrderBy(one => one.Name.StartsWith(Goods, StringComparison.Ordinal)).ThenBy(one => one.Count).ThenBy(one => Kind(one.Name)).ThenBy(one => one.Name, StringComparer.Ordinal).First();
        return all;

        bool Turns(string name) => actors.GetValueOrDefault(name)?.GetValueOrDefault("AnimationResources") is List<object?> sets
            && sets.OfType<Dictionary<string, object?>>().Any(set => set.GetValueOrDefault("ModelProjectName") as string == Turning);

        // (one of the chests' begins with "Tbox_")
        static int Kind(string name) => Array.FindIndex(Kinds, kind => name.StartsWith(kind, StringComparison.OrdinalIgnoreCase));
    }

    // "Work/Actor/Weapon_Shield_Deku.engine__actor__ActorParam.gyml" names Weapon_Shield_Deku.
    static string Named(object? file) => file is string { Length: > 0 } path ? path[(path.LastIndexOf('/') + 1)..].Split('.')[0] : "";

    /// <summary>An id for a thing of Forge's that the scene is given, short enough for its whole name to be read: the same for the same id.</summary>
    /// <param name="like">What the thing is a copy of, whose first word its name begins with.</param>
    internal static string Short(string id, string like)
    {
        int room = LongestName - OwnFolders.GameName("", like, "").Length;
        return id.Length <= room ? id : id[..(room - 8)] + GroundPickups.Word(id)[1..];
    }

    /// <summary>Why nobody can hand Link one of the mod's own items, or null. A sword, a shield or a tunic has a thing of its own for that (<see cref="GearHeld"/>).</summary>
    /// <param name="items">The game's items, or null without a dump.</param>
    public static string? Problem(OwnItem own, IReadOnlyDictionary<string, TalkItem>? items)
    {
        if (GearFacter.KindOf(own.From) is not null) return null;
        if (items?.GetValueOrDefault(own.From) is { } from && from.Held?.Name != own.From)
            return $"{own.Id} is made from {Blocks.ItemWords(own.From)}, which Link never holds up in the game, so nobody can hand it to him. Lay it on the ground, or give it with a block.";
        int over = OwnFolders.GameName("", own.From, own.Id).Length - LongestName;
        return over <= 0 ? null
            : $"The name of {own.Id} is too long for the game to find it where somebody hands it over: {own.Id.Length - over} letters at most, and it has {own.Id.Length}. Rename its file, or give it with a block.";
    }
}
