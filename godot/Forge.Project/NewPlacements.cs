using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>Looks over the placements a mod adds for ones that lack what the game's own have to work.</summary>
public static class NewPlacements
{
    /// <summary>The setting of an actor that is not there until an event brings it in, as the bosses are.</summary>
    const string Waits = "IsIntendedForEventAppear";

    /// <summary>
    /// Names in <paramref name="warnings"/> the new placements that wait for an event with no added logic group that
    /// holds them, and those with no link whose actor the game never places without one. Neither is known to fail.
    /// </summary>
    /// <param name="additions">The new placements, by the file they are added to.</param>
    /// <param name="changes">The links and logic groups added to those files.</param>
    public static void Check(DumpFolder dump, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, BankChanges> changes, ICollection<string> warnings)
    {
        var waiting = new List<string>();
        var bare = new List<string>();
        foreach (var (bank, added) in additions)
        {
            var change = changes.GetValueOrDefault(bank);
            var grouped = (change?.Groups ?? [])
                .SelectMany(group => Entries(group.Group.GetValueOrDefault("References")))
                .Where(reference => !PlacementMap.IsModule(reference))
                .Select(reference => PlacementMap.Hash(reference.GetValueOrDefault("Reference"))).ToHashSet();
            var linking = (change?.Links ?? []).Where(link => !link.Rail).Select(link => link.Hash).ToHashSet();
            foreach (var placed in added)
            {
                if (placed.Parameters?.GetValueOrDefault(Waits) is true && !grouped.Contains(placed.Hash))
                    waiting.Add(placed.Gyaml);
                if (!linking.Contains(placed.Hash) && !Entries(placed.Extra?.GetValueOrDefault("Links")).Any())
                    bare.Add(placed.Gyaml);
            }
        }
        if (waiting.Count > 0)
            warnings.Add($"Set to wait for an event to bring them in (Dynamic {Waits}), and in no logic group the mod "
                + $"adds, so they may never appear: {Counted(waiting)}. Place such an actor from a prefab with its "
                + "room's logic group, or set the value to false in its ocarina_params.");
        if (bare.Count == 0) return;
        var always = AlwaysLinked(dump, bare.ToHashSet(StringComparer.Ordinal));
        bare.RemoveAll(actor => !always.Contains(actor));
        if (bare.Count > 0)
            warnings.Add("Added with no link, though every placement of theirs in the game has one, so they may not "
                + $"work as the game's do, or at all: {Counted(bare)}. Link them with ocarina_link, or place them "
                + "from a prefab with what they link to.");
    }

    /// <summary>
    /// Moves the new placements a map's static file would get without a row in its baked collision (no
    /// <c>SRTHash</c>) to the map's dynamic file, which takes anything. A map author's notes (KeroJester's, §86) say
    /// the game draws a static piece only through its row and that one static placement without <c>SRTHash</c> hides
    /// the whole static layer. The second was not seen in the game: a blank Market drew its static Well room, solid,
    /// beside 186 such placements (2026-12-16). Whether a piece with a model and no row shows was not checked. A
    /// placement linked or grouped with the static file's placements stays, since both ends of a link are in one
    /// file, and the warning names how many. That holds for a link either way: one a placement holds
    /// keeps it, and so does one that another new placement of the file holds to it (an anchor a shopkeeper or a door
    /// links to). A link from the static file to the dynamic one finds nothing, and the game crashed when an event
    /// followed one (the Market shop's talk and door, 2026-12-16).
    /// </summary>
    /// <param name="additions">The new placements, by file, after baked collision gave some of them rows.</param>
    public static void ToDynamicLayer(DumpFolder dump, Dictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, BankChanges> changes, ICollection<string> warnings)
    {
        foreach (string bank in additions.Keys.Where(bank => bank.Contains("_Static.bcett", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).ToList())
        {
            var list = additions[bank];
            var bare = list.Where(placed => placed.SrtHash is null).ToList();
            if (bare.Count == 0) continue;
            string dynamic = bank.Replace("_Static.bcett", "_Dynamic.bcett", StringComparison.Ordinal);
            var change = changes.GetValueOrDefault(bank);
            var tied = (change?.Links ?? []).SelectMany(link => new[] { link.Hash, link.To })
                .Concat((change?.Groups ?? []).SelectMany(group => Entries(group.Group.GetValueOrDefault("References")))
                    .Select(reference => PlacementMap.Hash(reference.GetValueOrDefault("Reference"))))
                .Concat((change?.Lists ?? []).SelectMany(item => item.Members))
                // (a placement group's members, named by the file's own header)
                .Concat((change?.PlacementGroups ?? []).SelectMany(item => item.Members))
                // (what the file's new placements link to themselves)
                .Concat(list.SelectMany(placed => Entries(placed.Extra?.GetValueOrDefault("Links")))
                    .Select(link => PlacementMap.Hash(link.GetValueOrDefault("Dst"))))
                .ToHashSet();
            var moving = dump.Exists(dynamic)
                ? bare.Where(placed => !tied.Contains(placed.Hash) && !Entries(placed.Extra?.GetValueOrDefault("Links")).Any()
                    && placed.Extra?.ContainsKey("Rails") != true).ToList()
                : [];
            if (moving.Count > 0)
            {
                list.RemoveAll(moving.Contains);
                if (list.Count == 0) additions.Remove(bank);
                if (!additions.TryGetValue(dynamic, out var target)) additions.Add(dynamic, target = []);
                target.AddRange(moving);
            }
            int staying = bare.Count - moving.Count;
            if (staying > 0)
                warnings.Add($"{bank}: {staying} new placement{(staying == 1 ? " stays" : "s stay")} in the map's static "
                    + "layer with no row in its baked collision, because "
                    + (dump.Exists(dynamic) ? "they are linked or grouped with its placements" : "the map has no dynamic file")
                    + ". The rest of the layer is not affected, but a piece with a model may not show or be solid "
                    + "there without a row: if one does not, turn on \"Copy baked collision\".");
        }
    }

    /// <summary>
    /// Which of the actors the game places more than once, and never without a link. One placement says too little.
    /// </summary>
    static HashSet<string> AlwaysLinked(DumpFolder dump, HashSet<string> actors)
    {
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        var unlinked = new HashSet<string>(StringComparer.Ordinal);
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return [];
        foreach (string file in Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories))
        {
            // Nothing is left to find out.
            if (unlinked.Count == actors.Count) break;
            object? document;
            try
            {
                document = dump.ReadByml(Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/'));
            }
            catch (ImportException)
            {
                continue;
            }
            foreach (var placement in Entries((document as Dictionary<string, object?>)?.GetValueOrDefault("Actors")))
            {
                if (placement.GetValueOrDefault("Gyaml") is not string actor || !actors.Contains(actor)) continue;
                count[actor] = count.GetValueOrDefault(actor) + 1;
                if (!Entries(placement.GetValueOrDefault("Links")).Any()) unlinked.Add(actor);
            }
        }
        return count.Where(pair => pair.Value > 1 && !unlinked.Contains(pair.Key)).Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    static string Counted(IEnumerable<string> names) => string.Join(", ", names.GroupBy(name => name)
        .OrderBy(same => same.Key, StringComparer.Ordinal)
        .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}"));

    static IEnumerable<Dictionary<string, object?>> Entries(object? list) =>
        (list as List<object?>)?.OfType<Dictionary<string, object?>>() ?? [];
}
