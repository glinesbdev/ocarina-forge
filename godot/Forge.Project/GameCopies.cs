using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// A changed copy of one of the game's files, which a mod holds for a change no patch can say. It is made from the
/// user's dump, so a mod that holds one is not to be shared.
/// </summary>
/// <param name="Path">Its place in the mod, under <c>romfs/</c>.</param>
/// <param name="Why">What the file holds that a patch cannot say.</param>
public sealed record GameCopy(string Path, byte[] Data, string Why);

/// <summary>
/// The changes to maps that the Longshot reading a mod has no patch for, written into copies of the maps' files: links
/// and rails for builds from before profiles, and a rail too long for a patch file (<see cref="LongRails"/>) for any
/// build. Longshot applies the mod's own patches of a file to the mod's copy of it, so everything a patch can say stays
/// a patch.
/// </summary>
public static class MapCopies
{
    /// <summary>
    /// Takes what no patch can say out of <paramref name="changes"/> (and, for a new actor that is linked, out of
    /// <paramref name="additions"/>) and returns the copies of the files that hold it.
    /// </summary>
    /// <param name="format">The manifest the target build reads, which says which build it is.</param>
    public static List<GameCopy> Take(DumpFolder dump, string format,
        IReadOnlyDictionary<string, BankChanges> changes,
        IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, List<PlacementEdit>> edits)
    {
        bool before = format == LongshotManifest.Json;
        var copies = new List<GameCopy>();
        foreach (var (bank, change) in changes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var rails = change.Rails.Where(rail => before || Points(rail.Rail) > MapRails.MaxPoints)
                .OrderBy(rail => rail.Hash).ToList();
            // An actor the mod takes out keeps no other change.
            var gone = change.Removals.Concat(change.Hidden.Select(item => item.Hash)).ToHashSet();
            var links = before ? change.Links.Where(link => !gone.Contains(link.Hash))
                .OrderBy(link => link.Hash).ThenBy(link => link.To).ToList() : [];
            if (rails.Count == 0 && links.Count == 0) continue;

            byte[] data = dump.Read(bank);
            if (Byml.Load(data) is not Dictionary<string, object?> root)
                throw new ImportException($"{bank} is not a map's file");
            foreach (var edit in rails) Put(root, edit);

            // A link needs both its ends in the file it is written in.
            var added = additions.GetValueOrDefault(bank);
            if (added is not null)
            {
                var ends = links.SelectMany(link => link.Rail ? new[] { link.Hash } : [link.Hash, link.To]).ToHashSet();
                var actors = List(root, "Actors");
                foreach (var placement in added.Where(item => ends.Contains(item.Hash)).OrderBy(item => item.Hash)
                    .ToList())
                {
                    actors.Add(Placement(placement));
                    added.Remove(placement);
                }
            }

            // The mod's patches move actors after this copy is made, so reach is measured from where they end up.
            var moved = new Dictionary<ulong, double[]>();
            foreach (var edit in edits.GetValueOrDefault(bank) ?? [])
                if (edit.Field == "Translate") moved[edit.Hash] = [edit.Value[0], edit.Value[1], edit.Value[2]];
            foreach (var link in links)
                if (link.Rail) Follow(root, link.Hash, link.To, moved);
                else Link(root, link.Hash, link.To, moved);

            string why = Described(rails.Count, links.Count);
            copies.Add(new GameCopy("romfs/" + bank, dump.Pack(bank,
                BymlWriter.Dump(root, BymlWriter.Version(data), BymlWriter.IsBigEndian(data))), why));
            foreach (var rail in rails) change.Rails.Remove(rail);
            if (before) change.Links.Clear();
        }
        return copies;

        static string Described(int rails, int links) => string.Join(" and ", new[]
        {
            rails == 0 ? null : $"{rails} rail{(rails == 1 ? "" : "s")}",
            links == 0 ? null : $"{links} actor link{(links == 1 ? "" : "s")}",
        }.Where(part => part is not null));
    }

    internal static int Points(IReadOnlyDictionary<string, object?> rail) =>
        rail.GetValueOrDefault("Points") is IList<object?> points ? points.Count : 0;

    /// <summary>Adds a rail in the game's types, or puts it in place of the one of its hash.</summary>
    static void Put(Dictionary<string, object?> root, RailEdit edit)
    {
        var rail = (Dictionary<string, object?>)Copy(edit.Rail)!;
        foreach (var point in ((List<object?>)rail["Points"]!).Cast<Dictionary<string, object?>>())
        {
            // A new point's hash is written as text, which the game's file holds as a number.
            if (point.GetValueOrDefault("Hash") is string text)
                point["Hash"] = new BymlU64(Convert.ToUInt64(text, 16));
            if (point.GetValueOrDefault("Dynamic") is Dictionary<string, object?> dynamic
                && dynamic.GetValueOrDefault("WaitFrame") is int frames) dynamic["WaitFrame"] = (float)frames;
        }
        rail["Hash"] = new BymlU64(edit.Hash);
        var rails = List(root, "Rails");
        int at = rails.FindIndex(item => Hash(item) == edit.Hash);
        if (at < 0) rails.Add(rail);
        else rails[at] = rail;
    }

    /// <summary>A new actor as Longshot adds one.</summary>
    static Dictionary<string, object?> Placement(PlacementAddition addition)
    {
        var actor = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Gyaml"] = addition.Gyaml,
            ["Translate"] = Floats(addition.Translate),
            ["Rotate"] = Floats(addition.Rotate),
            ["Scale"] = Floats(addition.Scale),
            ["Hash"] = new BymlU64(addition.Hash),
            ["Phive"] = new Dictionary<string, object?>
            {
                ["Placement"] = new Dictionary<string, object?> { ["ID"] = new BymlU64(addition.Hash) },
            },
        };
        if (addition.SrtHash is { } srt) actor["SRTHash"] = new BymlU32(srt);
        if (addition.Parameters is { Count: > 0 } own) actor["Dynamic"] = Copy(own);
        foreach (var (key, value) in addition.Extra ?? new Dictionary<string, object?>()) actor[key] = Copy(value);
        return actor;

        static List<object?> Floats(float[] values) => values.Select(value => (object?)value).ToList();
    }

    /// <summary>
    /// Makes a placement follow a rail as Longshot does: in place of the rail of the same kind it named, or beside
    /// the others, with a <c>MoveRadius</c> that reaches all of it.
    /// </summary>
    static void Follow(Dictionary<string, object?> root, ulong actor, ulong rail,
        Dictionary<ulong, double[]> moved)
    {
        var rails = List(root, "Rails");
        var target = Find(rails, rail, "rail");
        var same = rails.Where(item => Kind(item) == Kind(target)).Select(Hash).ToHashSet();
        var placement = Find(List(root, "Actors"), actor, "placement");
        Name(List(placement, "Rails"), same, rail, null);
        if (Position(placement, actor, moved) is { } home)
            Widen(placement, MapRails.Reach(target, home));
    }

    /// <summary>Links one placement to another as Longshot does.</summary>
    static void Link(Dictionary<string, object?> root, ulong actor, ulong to, Dictionary<ulong, double[]> moved)
    {
        var actors = List(root, "Actors");
        var target = Find(actors, to, "placement");
        var same = actors.Where(item => Kind(item) == Kind(target)).Select(Hash).ToHashSet();
        var placement = Find(actors, actor, "placement");
        Name(List(placement, "Links"), same, to, actor);
        if (Position(placement, actor, moved) is { } home && Position(target, to, moved) is { } there)
            Widen(placement, Math.Sqrt(home.Zip(there).Sum(pair => (pair.First - pair.Second) * (pair.First - pair.Second))));
    }

    static void Name(List<object?> references, HashSet<ulong?> same, ulong to, ulong? source)
    {
        var had = references.OfType<Dictionary<string, object?>>()
            .FirstOrDefault(item => item.GetValueOrDefault("Dst") is BymlU64 dst && same.Contains(dst.Value));
        if (had is not null)
        {
            had["Dst"] = new BymlU64(to);
            return;
        }
        var reference = new Dictionary<string, object?>
        {
            ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference",
        };
        if (source is { } from) reference["Src"] = new BymlU64(from);
        references.Add(reference);
    }

    static void Widen(Dictionary<string, object?> placement, double reach)
    {
        double had = placement.GetValueOrDefault("MoveRadius") is float radius ? radius : 0;
        placement["MoveRadius"] = (float)Math.Max(reach, had);
    }

    static double[]? Position(Dictionary<string, object?> placement, ulong hash, Dictionary<ulong, double[]> moved) =>
        moved.TryGetValue(hash, out var at) ? at
            : placement.GetValueOrDefault("Translate") is List<object?> { Count: 3 } list
                && list.All(item => item is float or int) ? list.Select(Convert.ToDouble).ToArray() : null;

    static Dictionary<string, object?> Find(List<object?> list, ulong hash, string what) =>
        list.OfType<Dictionary<string, object?>>().FirstOrDefault(item => Hash(item) == hash)
            ?? throw new ImportException($"the map's file has no {what} 0x{hash:x16}");

    static ulong? Hash(object? item) =>
        (item as Dictionary<string, object?>)?.GetValueOrDefault("Hash") is BymlU64 hash ? hash.Value : null;

    static string? Kind(object? item) =>
        (item as Dictionary<string, object?>)?.GetValueOrDefault("Gyaml") as string;

    static List<object?> List(Dictionary<string, object?> of, string key)
    {
        if (of.GetValueOrDefault(key) is List<object?> list) return list;
        if (of.ContainsKey(key)) throw new ImportException($"the map's {key} is not a list");
        of[key] = list = [];
        return list;
    }

    /// <summary>A value as the writer takes it, apart from the one it was made from.</summary>
    static object? Copy(object? value) => value switch
    {
        BymlHash32 or BymlHash64 => value,
        IReadOnlyDictionary<string, object?> map =>
            map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal),
        IList<object?> list => list.Select(Copy).ToList(),
        _ => value,
    };
}
