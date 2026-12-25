using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// Characters whose talk and Navi's targeting wait on a game flag their own map's logic switches. Fado
/// (<c>Npc_Kokiri_Fado_Child</c>) is one: each of his attention clients (<c>Attention/ClientParam/
/// Npc_Kokiri_Fado_Child_Talk</c>, <c>_LockOn</c>, <c>_LockOn_NoAction</c>) is the shared <c>NpcStandard_*</c> one (in
/// <c>ResidentCommon.pack</c>) with one more check, a <c>CheckGameData</c> on
/// <c>KokiriForest_Npc_Kokiri_Fado_Child_AttentionFlag</c>, a flag of the game's list that only Kokiri Forest's logic
/// module <c>KokiriForest_Child_Level_All_02_6834</c> sets: true while the player is in <c>Area_0133</c>, a 2 m area
/// about Fado's place, false when not. Placed in a new map, he was drawn and animated, and could neither be talked to
/// nor targeted by Navi, while other characters placed beside him could (owner, 2026-12-21).
/// </summary>
public static class AttentionFlags
{
    /// <summary>The <c>CheckType</c> of a check list entry that is a <c>CheckGameData</c>: the one entry Fado's
    /// clients have that their <c>NpcStandard_*</c> parents do not, and the type of Malon's reversed flag check.</summary>
    public const uint GameDataCheck = 4204288117;

    /// <summary>
    /// For each actor placed by the mod in a new map, or in a game map where the game never places it, the
    /// <c>changeActor</c> that points each of its attention clients that waits on a flag (a <c>CheckGameData</c> that
    /// needs it set) at the client's parent, when the parent waits on none. Every one of the actor changes so, in its
    /// own map too, where the area its map's logic watches then no longer limits where it can be talked to.
    /// </summary>
    /// <param name="additions">The new placements, by the map file they are added to.</param>
    public static List<ActorChange> Collect(DumpFolder dump, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        ICollection<string> warnings)
    {
        var found = Find(dump, additions);
        Say(found, null, warnings);
        return [.. found.Select(item => item.Change)];
    }

    /// <summary>What the user is told of these actors: that their checks are changed, or why not.</summary>
    /// <param name="noContent">Why Forge cannot write a content module into the mod, or null when it can.</param>
    public static void Say(IReadOnlyList<(ActorChange Change, string Named)> found, string? noContent, ICollection<string> warnings)
    {
        if (found.Count == 0) return;
        const string wait = "Talk and Navi's targeting of these characters wait on a flag only their own map's logic sets, "
            + "so placed elsewhere they ";
        string named = string.Join(", ", found.Select(item => item.Named));
        warnings.Add(noContent is null
            ? $"{wait}could never be talked to: they are given the game's standard checks instead, everywhere, their own map too: {named}."
            : $"{wait}cannot be talked to: {named}. The game's standard checks Forge would give them are left out: {noContent}.");
    }

    /// <summary>As <see cref="Collect"/>, with each actor's name and flags for <see cref="Say"/>, and nothing said yet.</summary>
    public static List<(ActorChange Change, string Named)> Find(DumpFolder dump, IReadOnlyDictionary<string, List<PlacementAddition>> additions)
    {
        var placedAt = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (bank, list) in additions)
            foreach (var placed in list)
            {
                if (!placedAt.TryGetValue(placed.Gyaml, out var banks)) placedAt.Add(placed.Gyaml, banks = []);
                banks.Add(bank);
            }
        var gated = new Dictionary<string, (Dictionary<string, object> Paths, List<string> Flags)>(StringComparer.Ordinal);
        foreach (string actor in placedAt.Keys.Order(StringComparer.Ordinal))
            if (Gated(dump, actor) is { Paths.Count: > 0 } found) gated[actor] = found;
        if (gated.Count == 0) return [];
        var homes = Homes(dump, gated.Keys.ToHashSet(StringComparer.Ordinal));
        var changes = new List<(ActorChange Change, string Named)>();
        foreach (var (actor, found) in gated)
        {
            var home = homes.GetValueOrDefault(actor) ?? [];
            if (!placedAt[actor].Any(bank => dump.NewMapOf(bank) is not null || !home.Contains(Folder(bank)))) continue;
            changes.Add((new ActorChange(actor, Components: new Dictionary<string, IReadOnlyDictionary<string, object>>
            {
                ["AttentionSender"] = found.Paths,
            }), $"{actor} ({string.Join(", ", found.Flags.Distinct())})"));
        }
        return changes;
    }

    /// <summary>
    /// The actor's <c>AttentionSender</c> paths (<c>ClientList/1</c>) to point at a client's parent, and the flags
    /// those clients wait on; null when it has no such component.
    /// </summary>
    public static (Dictionary<string, object> Paths, List<string> Flags)? Gated(DumpFolder dump, string actor)
    {
        if (actor.Contains('/') || actor.Contains('\\')) return null;
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return null;
        try
        {
            var files = new SarcArchive(dump.Read(pack));
            if (!ActorBehaviour.Components(files, actor).TryGetValue("AttentionSenderRef", out var reference)
                || ActorFacter.Load(files, dump, reference)?.GetValueOrDefault("ClientList") is not List<object?> clients)
                return null;
            var paths = new Dictionary<string, object>(StringComparer.Ordinal);
            var flags = new List<string>();
            for (int i = 0; i < clients.Count; i++)
            {
                if (clients[i] is not string client
                    || !files.TryRead(ActorBehaviour.Member(client), out var bytes)
                    || Byml.Load(bytes) is not Dictionary<string, object?> own
                    || own.GetValueOrDefault("$parent") is not string { Length: > 0 } parent
                    || Flag(own) is not { } flag
                    || ActorFacter.Load(files, dump, parent) is not { } standard || Flag(standard) is not null)
                    continue;
                paths[$"ClientList/{i}"] = parent;
                flags.Add(flag);
            }
            return (paths, flags);
        }
        catch (ImportException)
        {
            return null;
        }
    }

    /// <summary>The flag a client's check list needs set, or null.</summary>
    static string? Flag(Dictionary<string, object?> client)
    {
        foreach (var check in (client.GetValueOrDefault("CheckList") as List<object?>)?.OfType<Dictionary<string, object?>>() ?? [])
            if (check.GetValueOrDefault("CheckType") switch
                {
                    BymlU32 hash => hash.Value,
                    IConvertible number => number.ToUInt32(System.Globalization.CultureInfo.InvariantCulture),
                    _ => 0u,
                } == GameDataCheck
                && check.GetValueOrDefault("CheckGameData") is Dictionary<string, object?> data
                && data.GetValueOrDefault("GameDataPath") is string { Length: > 0 } path
                && data.GetValueOrDefault("IsReverseCondition") is not true)
                return path;
        return null;
    }

    /// <summary>The map folders (<c>KokiriForest</c>) the game places each of <paramref name="actors"/> in.</summary>
    static Dictionary<string, HashSet<string>> Homes(DumpFolder dump, HashSet<string> actors)
    {
        var homes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return homes;
        foreach (string file in Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/');
            object? document;
            try
            {
                document = dump.ReadByml(relative);
            }
            catch (ImportException)
            {
                continue;
            }
            foreach (var placement in ((document as Dictionary<string, object?>)?.GetValueOrDefault("Actors") as List<object?>)
                     ?.OfType<Dictionary<string, object?>>() ?? [])
                if (placement.GetValueOrDefault("Gyaml") is string actor && actors.Contains(actor))
                {
                    if (!homes.TryGetValue(actor, out var folders)) homes.Add(actor, folders = new(StringComparer.Ordinal));
                    folders.Add(Folder(relative));
                }
        }
        return homes;
    }

    /// <summary><c>Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml</c>: <c>KokiriForest</c>.</summary>
    static string Folder(string bank)
    {
        var parts = bank.Split('/');
        return parts.Length > 2 ? parts[1] : "";
    }
}
