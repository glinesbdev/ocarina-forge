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
                + "room's logic group, or turn the value off among its parameters in the Inspector.");
        if (bare.Count == 0) return;
        var always = AlwaysLinked(dump, bare.ToHashSet(StringComparer.Ordinal));
        bare.RemoveAll(actor => !always.Contains(actor));
        if (bare.Count > 0)
            warnings.Add("Added with no link, though every placement of theirs in the game has one, so they may not "
                + $"work as the game's do, or at all: {Counted(bare)}. Link them in the Inspector, or place them "
                + "from a prefab with what they link to.");
    }

    /// <summary>
    /// Moves the new placements a map's static file would get without a row in its baked collision (no
    /// <c>SRTHash</c>) to the map's dynamic file, which takes anything. A map author's notes (KeroJester's, §86) say
    /// the game draws a static piece only through its row and that one static placement without <c>SRTHash</c> hides
    /// the whole static layer. The second was not seen in the game: a blank Market drew its static Well room, solid,
    /// beside 186 such placements (2026-12-16). Of the game's own actors in static files, 1272 have a row wherever they
    /// stand, 1419 never have one, and 2 have both (counted 2026-12-30); a shop's goods never have one, and
    /// show in a new map (the owner's run of the adventure, 2026-12). So only what always has one is warned of. A
    /// placement linked or grouped with the static file's placements stays, since both ends of a link are in one
    /// file. That holds for a link either way: one a placement holds
    /// keeps it, and so does one that another new placement of the file holds to it (an anchor a shopkeeper or a door
    /// links to). A link from the static file to the dynamic one finds nothing, and the game crashed when an event
    /// followed one (the Market shop's talk and door, 2026-12-16).
    /// </summary>
    /// <param name="additions">The new placements, by file, after baked collision gave some of them rows.</param>
    /// <param name="days">The new characters with a day, which Longshot gives only to what is in a static file.</param>
    public static void ToDynamicLayer(DumpFolder dump, Dictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, BankChanges> changes, ICollection<string> warnings, IReadOnlySet<ulong>? days = null)
    {
        var baked = new BakedActors(dump);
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
                .Concat(days ?? new HashSet<ulong>())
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
            var staying = bare.Except(moving).Select(placed => placed.Gyaml).Where(actor => baked.Has(actor, bank) && !SwitchUses.WorksBare(actor)).ToList();
            if (staying.Count > 0)
                warnings.Add($"{bank}: {Counted(staying)} may not show or be solid. The game's own have a row in their map's "
                    + "baked collision, and what is new here has none. "
                    + (dump.Exists(dynamic) ? "It is linked or grouped with the map's static layer, so it cannot go in the dynamic one, where it needs none."
                        : "The map has no dynamic layer, where it would need none."));
        }
    }

    /// <summary>
    /// Adds beside each new placement with no link the named anchors (<c>DestinationAnchor</c> and the like, with a
    /// <c>Name</c>) that every one of its actor's placements in the game links to, linked to it as there, and keeps
    /// their places and turns to the actor as they were. An event flow finds such an anchor by its name: Fado's
    /// (<c>Npc_Kokiri_Fado_Child</c>) talk turns the camera to ten <c>Fado_CameraPan_*</c> anchors, and a bare Fado in a
    /// new map was never offered for a talk, while in Kokiri Forest, with his links, he talked, and other characters
    /// placed bare beside him talked too (owner, 2026-12-21). An anchor without a name, such as the
    /// <c>AnchorAction1</c> every character stands at, is left out: those characters talked without theirs.
    /// </summary>
    /// <param name="additions">The new placements, by file, once each is in the file it goes to.</param>
    /// <param name="changes">The links added to those files.</param>
    /// <param name="exits">The new exits' parts: an exit has its own anchors, and one that only receives Link has none.</param>
    /// <param name="days">The new characters with a day, which cannot have them.</param>
    /// <returns>How many anchors were added.</returns>
    public static int NamedAnchors(DumpFolder dump, Dictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, BankChanges> changes, ICollection<string> warnings, IReadOnlySet<ulong>? exits = null,
        IReadOnlySet<ulong>? days = null)
    {
        var bare = new List<(string Bank, PlacementAddition Placed)>();
        foreach (var (bank, added) in additions)
        {
            var linking = (changes.GetValueOrDefault(bank)?.Links ?? []).Where(link => !link.Rail).Select(link => link.Hash)
                .ToHashSet();
            bare.AddRange(added.Where(placed => exits?.Contains(placed.Hash) != true && !linking.Contains(placed.Hash)
                && !Entries(placed.Extra?.GetValueOrDefault("Links")).Any()).Select(placed => (bank, placed)));
        }
        if (bare.Count == 0) return 0;
        var found = Anchored(dump, bare.Select(item => item.Placed.Gyaml).ToHashSet(StringComparer.Ordinal));
        var used = additions.Values.SelectMany(list => list).Select(placed => placed.Hash).ToHashSet();
        int count = 0;
        var given = new List<string>();
        foreach (var (bank, placed) in bare)
        {
            if (!found.TryGetValue(placed.Gyaml, out var game)) continue;
            if (days?.Contains(placed.Hash) == true)
            {
                warnings.Add($"{placed.Gyaml}: with a day of yours it goes without the named places its events find in the game (as a talk's camera points), "
                    + "so its talk may not start. Longshot places it itself, and gives it one link of a kind.");
                continue;
            }
            var list = additions[bank];
            var links = new List<object?>();
            double turn = Turn(placed.Rotate) - Turn(game.Placement.GetValueOrDefault("Rotate"));
            var from = Floats(game.Placement.GetValueOrDefault("Translate"), 0);
            foreach (var (link, anchor) in game.Anchors)
            {
                ulong hash = NewHash($"{bank}\n{placed.Hash:x16}\n{PlacementMap.Hash(anchor.GetValueOrDefault("Hash")):x16}", used);
                var at = Floats(anchor.GetValueOrDefault("Translate"), 0);
                double dx = at[0] - from[0], dz = at[2] - from[2];
                float[] translate =
                [
                    (float)(placed.Translate[0] + dx * Math.Cos(turn) + dz * Math.Sin(turn)),
                    placed.Translate[1] + (at[1] - from[1]),
                    (float)(placed.Translate[2] - dx * Math.Sin(turn) + dz * Math.Cos(turn)),
                ];
                var extra = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = anchor["Name"] };
                list.Add(new PlacementAddition(hash, (string)anchor["Gyaml"]!, translate, Turned(Floats(anchor.GetValueOrDefault("Rotate"), 0), turn),
                    Floats(anchor.GetValueOrDefault("Scale"), 1),
                    anchor.GetValueOrDefault("Dynamic") as IReadOnlyDictionary<string, object?>, Extra: extra));
                var copy = new Dictionary<string, object?>(link, StringComparer.Ordinal) { ["Dst"] = new BymlU64(hash) };
                if (copy.ContainsKey("Src")) copy["Src"] = new BymlU64(placed.Hash);
                links.Add(copy);
                count++;
            }
            var own = new Dictionary<string, object?>(placed.Extra ?? new Dictionary<string, object?>(), StringComparer.Ordinal)
            {
                ["Links"] = links,
            };
            list[list.IndexOf(placed)] = placed with { Extra = own };
            given.Add($"{placed.Gyaml} ({links.Count})");
        }
        if (given.Count > 0)
            warnings.Add("Given the named anchors their placements in the game link to, which their events find by name "
                + $"(as a talk's camera points), placed around them as in the game: {Counted(given)}.");
        return count;
    }

    /// <summary>
    /// For each of <paramref name="actors"/> whose every placement in the game links to named anchors in its own file,
    /// the first such placement (by file name) with those links and anchors.
    /// </summary>
    static Dictionary<string, (Dictionary<string, object?> Placement, List<(Dictionary<string, object?> Link,
        Dictionary<string, object?> Anchor)> Anchors)> Anchored(DumpFolder dump, HashSet<string> actors)
    {
        var result = new Dictionary<string, (Dictionary<string, object?>, List<(Dictionary<string, object?>,
            Dictionary<string, object?>)>)>(StringComparer.Ordinal);
        var without = new HashSet<string>(StringComparer.Ordinal);
        string root = Path.Combine(dump.Romfs, "Banc");
        if (!Directory.Exists(root)) return result;
        foreach (string file in Directory.EnumerateFiles(root, "*.bcett.byml*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            object? document;
            try
            {
                document = dump.ReadByml(Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/'));
            }
            catch (ImportException)
            {
                continue;
            }
            var placements = Entries((document as Dictionary<string, object?>)?.GetValueOrDefault("Actors")).ToList();
            Dictionary<ulong, Dictionary<string, object?>>? byHash = null;
            foreach (var placement in placements)
            {
                if (placement.GetValueOrDefault("Gyaml") is not string actor || !actors.Contains(actor)) continue;
                byHash ??= placements.GroupBy(item => PlacementMap.Hash(item.GetValueOrDefault("Hash")))
                    .ToDictionary(group => group.Key, group => group.First());
                var anchors = new List<(Dictionary<string, object?>, Dictionary<string, object?>)>();
                foreach (var link in Entries(placement.GetValueOrDefault("Links")))
                    if (byHash.GetValueOrDefault(PlacementMap.Hash(link.GetValueOrDefault("Dst"))) is { } target
                        && target.GetValueOrDefault("Name") is string { Length: > 0 }
                        && target.GetValueOrDefault("Gyaml") is string kind && kind.EndsWith("Anchor", StringComparison.Ordinal))
                        anchors.Add((link, target));
                if (anchors.Count == 0) without.Add(actor);
                else result.TryAdd(actor, (placement, anchors));
            }
        }
        foreach (string actor in without) result.Remove(actor);
        return result;
    }

    /// <summary>The turn about the up axis of a rotation in radians, read as the game writes one turned upside down
    /// (X and Z a half turn each) for the same as a turn of a half turn less Y.</summary>
    static double Turn(object? rotate) => Turn(Floats(rotate, 0));

    static double Turn(float[] rotate) => Flipped(rotate) ? Math.PI - rotate[1] : rotate[1];

    static float[] Turned(float[] rotate, double turn) => Flipped(rotate)
        ? [rotate[0], (float)(rotate[1] - turn), rotate[2]]
        : [rotate[0], (float)(rotate[1] + turn), rotate[2]];

    static bool Flipped(float[] rotate) => Math.Abs(Math.Abs(rotate[0]) - Math.PI) < 0.01 && Math.Abs(Math.Abs(rotate[2]) - Math.PI) < 0.01;

    static float[] Floats(object? list, float fallback)
    {
        var values = (list as List<object?>)?.Select(value => value is IConvertible number
            ? number.ToSingle(System.Globalization.CultureInfo.InvariantCulture) : fallback).ToList() ?? [];
        return [.. Enumerable.Range(0, 3).Select(i => i < values.Count ? values[i] : fallback)];
    }

    /// <summary>A hash for a new placement, the same at every export.</summary>
    internal static ulong NewHash(string of, HashSet<ulong> used)
    {
        for (int retry = 0; ; retry++)
        {
            byte[] digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{of}\n{retry}"));
            ulong hash = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(digest) | PrefabStamps.HighBits;
            if (used.Add(hash)) return hash;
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
