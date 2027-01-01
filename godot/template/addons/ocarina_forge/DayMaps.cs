using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

/// <summary>
/// The days of the characters in the project's maps (<see cref="KeptDay"/>), as an export reads them. Longshot gives a day to a
/// placement of a map's static file only, and to a new one only when its own <c>place()</c> put it there: so a new character
/// with a day is given the id that call gives it before its links and conditions are worked out, and is taken out of the map's
/// patch at the end.
/// </summary>
/// <param name="modId">The mod's id as its content module has it, from which Longshot makes the ids.</param>
/// <param name="own">The author's own actors, by their ids.</param>
internal sealed class DayMaps(DumpFolder dump, string modId, IReadOnlyDictionary<string, OwnActor> own, List<string> warnings)
{
    /// <param name="Rails">The nodes of the rails it walks, as <see cref="MapEdits.Key"/> names them.</param>
    sealed record Found(string Key, string Path, string Scene, CharacterDay Day, IReadOnlyList<string> Rails);

    sealed record Settled(Found Found, string From, string Bank, ulong Hash, bool New);

    readonly Dictionary<string, Found> _found = new(StringComparer.Ordinal);
    readonly Dictionary<string, ulong> _asked = new(StringComparer.Ordinal);
    readonly List<Settled> _settled = [];

    void Refuse(string path, string why) => warnings.Add($"{path}: its day is not exported. {why}");

    /// <summary>Reads the day of an actor's node, if it has one.</summary>
    public void Read(Node map, Node node, string path)
    {
        var kept = KeptDay.Read(node);
        if (kept.Empty) return;
        if (WhyNot(node) is { } why) { Refuse(path, why); return; }
        foreach (var part in Enumerable.Range(-1, kept.Others.Count + 1).SelectMany(kept.Of))
            if (part.At.Length > 0 && (part.Does == DayDoes.Walks ? node.GetNodeOrNull(part.At) is not Path3D : node.GetNodeOrNull(part.At) is not Marker3D))
            {
                Refuse(path, $"The {(part.Does == DayDoes.Walks ? "rail" : "place")} {part.At} is not there. Choose another in the Inspector, under Day.");
                return;
            }
        string key = MapEdits.Key(map, node);
        _found[key] = new Found(key, path, node.SceneFilePath, kept.InMap(node, map, Rail),
            [.. Enumerable.Range(-1, kept.Others.Count + 1).SelectMany(kept.Of).Where(part => part is { Does: DayDoes.Walks, Rail.Length: > 0 })
                .Select(part => MapEdits.Key(map, node.GetNode(part.Rail))).Distinct()]);
    }

    /// <summary>What stops any day of a node, whatever is in it, or null.</summary>
    internal static string? WhyNot(Node node) =>
        node.HasMeta(PrefabPlacer.SourceMeta) ? "It is a part of a building of the game's. Put the character in the map by itself, from the asset library."
        : OwnProps.IdOf(node.SceneFilePath) is not null || OwnItemGround.IdOf(node.SceneFilePath) is not null ? "Only a character has a day."
        : node.HasMeta("ocarina_child_hash") && node.HasMeta("ocarina_adult_hash") ? "It stands in the child's map and the adult's, and a day is for one of them. "
            + "Make an actor of your own from it, and put that in one of the two maps."
        : node.HasMeta(MapEdits.RailMeta) ? "It follows a rail under Connections too. Take that out: a day walks its rail by itself."
        : null;

    readonly Dictionary<string, Dictionary<ulong, IReadOnlyDictionary<string, object?>>> _rails = new(StringComparer.Ordinal);

    IReadOnlyDictionary<string, object?>? Rail(string bank, ulong hash)
    {
        if (!_rails.TryGetValue(bank, out var rails))
        {
            _rails.Add(bank, rails = []);
            if (dump.Exists(bank)) foreach (var (id, rail) in MapRails.Read(dump.ReadByml(bank))) rails.TryAdd(id, rail);
        }
        return rails.GetValueOrDefault(hash);
    }

    /// <summary>Where a new actor goes, and as what: one with a day into the static file, with the id its day names.</summary>
    public (string Bank, ulong Hash) Place(string key, string target, ulong chosen, bool waits)
    {
        if (!_found.TryGetValue(key, out var found)) return (target, chosen);
        string bank = target.Replace("_Dynamic.bcett", "_Static.bcett", StringComparison.Ordinal);
        string? why = waits ? NoCondition : DayContent.MapOf(bank) is null || !dump.Exists(bank) ? NoAge : null;
        if (why is null) return (bank, _asked[key] = DayContent.PlaceHash(modId, bank, DayContent.PlaceId(key)));
        Refuse(found.Path, why);
        _found.Remove(key);
        return (target, chosen);
    }

    internal const string NoCondition = "A new character with a day cannot be there only while a flag is on or off: Longshot places it itself, and takes no condition. "
        + "Give it another day for that flag instead, or use one the game places.";

    internal const string NoAge = "Longshot takes days only in maps that are the child's or the adult's by their file's name, and this one is neither.";

    /// <summary>Whether a rail is only there for days to walk: Longshot makes that one itself, so it is no rail of the map's.</summary>
    public bool Walked(string rail) => _found.Values.Any(found => found.Rails.Contains(rail));

    /// <summary>Leaves out the days that cannot be exported, once it is known what each node is in the game.</summary>
    /// <param name="placed">What a node's placement is, or null: the file, the id, and the game's own unless it is new.</param>
    /// <param name="conditions">Gets the flags of the other days.</param>
    public void Settle(Func<string, (string Bank, ulong Hash, ActorPlacement? Original)?> placed, List<(string Node, string Flag)> conditions)
    {
        var had = new Dictionary<string, Found>(StringComparer.Ordinal);
        foreach (var found in _found.Values.OrderBy(item => item.Path, StringComparer.Ordinal).ThenBy(item => item.Key, StringComparer.Ordinal).ToList())
        {
            if (placed(found.Key) is not { } at) { Refuse(found.Path, "The character itself is not exported."); continue; }
            string from = at.Original?.Gyaml ?? (OwnActors.IdOf(found.Scene) is { } id ? own.GetValueOrDefault(id)?.From : null)
                ?? found.Scene.GetFile().GetBaseName();
            if (Problem(found, at, from) is { } why) { Refuse(found.Path, why); continue; }
            // Two maps can each have a node of the same path.
            if (!had.TryAdd(found.Scene, found)) { Refuse(found.Path, Twice(had[found.Scene].Path)); continue; }
            conditions.AddRange(found.Day.Others.Select(other => (found.Path, other.Flag)));
            _settled.Add(new Settled(found, from, at.Bank, at.Hash, at.Original is null));
        }
    }

    internal static string Twice(string other) => $"{other} is the same character and has a day too, and all of one kind share one day. "
        + "Make an actor of your own from one of them.";

    string? Problem(Found found, (string Bank, ulong Hash, ActorPlacement? Original) at, string from)
    {
        if (at.Original is null && _asked.GetValueOrDefault(found.Key) != at.Hash) return "Another placement has the id it would get. Give its node another name.";
        if (at.Original is not null && WhyNotHere(dump, at.Bank) is { } file) return file;
        if (ActorDay.Read(dump, from) is null) return $"{from} has no schedule, so Longshot cannot give it one.";
        if (OwnShops.Like(dump, from) is not null) return Keeper;
        if (found.Day.Problems(WalkingBody.Of(dump, from)) is { Count: > 0 } problems) return string.Join(" ", problems.Select(item => item.Text).Distinct());
        return at.Original is { } game ? found.Day.Beside(Linked(ActorList.Read(dump.ReadByml(at.Bank), "static"), game), Follows(game)) : null;
    }

    internal const string Keeper = "It keeps a shop, and its goods stay where they are.";

    /// <summary>Why Longshot gives no day to a placement of a file of the game's, or null.</summary>
    internal static string? WhyNotHere(DumpFolder dump, string bank) =>
        dump.NewMapOf(bank) is not null ? "It came with your new map from the map that was copied, and Longshot finds it only there. Put a new one in its place, from the asset library."
        : bank.Contains("_Dynamic.", StringComparison.Ordinal) ? "The game keeps it in the map's dynamic file, and Longshot gives a day only to what is in the static one. "
            + "Make an actor of your own from it, which goes in the static file."
        : DayContent.MapOf(bank) is null ? NoAge : null;

    /// <summary>The kinds of actors a placement of the game's is linked to.</summary>
    internal static IReadOnlySet<string> Linked(IEnumerable<ActorPlacement> file, ActorPlacement placement)
    {
        var to = Entries(placement, "Links").ToHashSet();
        return to.Count == 0 ? new HashSet<string>() : file.Where(other => to.Contains(other.Hash)).Select(other => other.Gyaml).ToHashSet(StringComparer.Ordinal);
    }

    internal static bool Follows(ActorPlacement placement) => Entries(placement, "Rails").Any();

    static IEnumerable<ulong> Entries(ActorPlacement placement, string list) =>
        (placement.SourceRecord?.GetValueOrDefault(list) as List<object?> ?? []).OfType<Dictionary<string, object?>>()
            .Select(item => item.GetValueOrDefault("Dst")).OfType<BymlU64>().Select(hash => hash.Value);

    /// <summary>The new characters with a day: they stay in the static file, and get no anchors of the game's.</summary>
    public IReadOnlySet<ulong> New => _settled.Where(item => item.New).Select(item => item.Hash).ToHashSet();

    /// <summary>
    /// The days for the mod, with their new characters taken out of what Forge's own patches place. (Once their actors have the
    /// names they get in the game.)
    /// </summary>
    /// <param name="content">The mod can have a content module. Without one the new characters stay, and the days are left out by their part.</param>
    public List<PlacedDay> Take(Dictionary<string, List<PlacementAddition>> additions, bool content)
    {
        var days = new List<PlacedDay>();
        foreach (var (found, from, bank, hash, added) in _settled)
        {
            var place = added ? additions.GetValueOrDefault(bank)?.Find(item => item.Hash == hash) : null;
            // (a new map that is left out of the mod takes along what is in it)
            if (added && place is null) continue;
            days.Add(new PlacedDay(found.Path, place?.Gyaml ?? from, from, bank, hash, found.Day, place, added ? DayContent.PlaceId(found.Key) : ""));
            if (place is null || !content) continue;
            additions[bank].Remove(place);
            if (additions[bank].Count == 0) additions.Remove(bank);
        }
        return days;
    }

    /// <summary>All new placements, also those the days have taken.</summary>
    public static IReadOnlyDictionary<string, List<PlacementAddition>> Whole(IReadOnlyDictionary<string, List<PlacementAddition>> additions, IReadOnlyList<PlacedDay> days)
    {
        var all = additions.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal);
        foreach (var day in days.Where(day => day.New is not null))
        {
            if (!all.TryGetValue(day.Bank, out var list)) all.Add(day.Bank, list = []);
            if (list.All(item => item.Hash != day.Placement)) list.Add(day.New!);
        }
        return all;
    }
}
