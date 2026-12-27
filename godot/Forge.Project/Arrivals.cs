using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// The exits that receive Link where he arrives. As a map opens, the game looks in it for an exit with the start point's
/// name, and starts the arrival event from that one: only then does it lift the loading screen. Every one of its own
/// arrivals has such an exit, most often the one Link would leave by again. Where none is meant to be left by, it places
/// the exit bare, 5 m above the start point: no box, no links, no destination
/// (<c>FinalBattleField_Entrance</c>). So does Forge, for the start points it makes arrivals at
/// (<c>docs/formats/new-maps.md</c>, "Arriving").
/// </summary>
public static class Arrivals
{
    /// <summary>How far above its start point one stands, in metres.</summary>
    const float Above = 5;

    /// <summary>The furthest one of the game's stands from its start point, in metres.</summary>
    const double Furthest = 25;

    sealed record Placed(string Name, double[] At, bool Added, bool Moved)
    {
        public bool Changed => Added || Moved;
    }

    /// <summary>Adds an exit to receive Link to each start point that the project makes an arrival and that has none.</summary>
    /// <param name="leads">Where the project's exits lead, and what else it makes an arrival: the map, and the start point in it.</param>
    /// <param name="touched">Maps where a start point or an exit was moved.</param>
    /// <param name="boxes">The boxes of the project's new exits, by the file each is in and the exit's node.</param>
    /// <param name="edits">The placements that are moved, by file.</param>
    /// <param name="additions">The new placements, by file: the new start points are among them, and these are added.</param>
    /// <param name="changes">What else changes in the files, with the placements that are taken out.</param>
    /// <param name="used">The hashes that are taken.</param>
    /// <returns>The hashes of those added.</returns>
    public static IReadOnlySet<ulong> Add(DumpFolder dump, string modId, IEnumerable<(string Map, string Start)> leads,
        IEnumerable<string> touched, IReadOnlyList<(string Bank, string Path, ExitPose Box)> boxes,
        IReadOnlyDictionary<string, List<PlacementEdit>> edits,
        Dictionary<string, List<PlacementAddition>> additions, IReadOnlyDictionary<string, BankChanges> changes,
        HashSet<ulong> used, ICollection<string> warnings)
    {
        var made = new HashSet<ulong>();
        var wanted = leads.Where(lead => lead.Map.Length > 0 && lead.Start.Length > 0).ToHashSet();
        var maps = wanted.Select(lead => lead.Map).Concat(touched).Concat(boxes.Select(box => StartTable.MapOf(box.Bank)))
            .Concat(additions.Where(pair => pair.Value.Any(IsStart)).Select(pair => StartTable.MapOf(pair.Key)))
            .Concat(changes.Where(pair => pair.Value.Removals.Count + pair.Value.Hidden.Count > 0)
                .Select(pair => StartTable.MapOf(pair.Key)))
            .Distinct().Order(StringComparer.Ordinal);
        foreach (string map in maps)
        {
            var banks = OwnEvents.Banks(dump, map);
            if (banks.Count == 0) continue;
            var starts = new List<Placed>();
            var exits = new List<Placed>();
            var gone = new HashSet<string>(StringComparer.Ordinal);
            foreach (string bank in banks)
            {
                var change = changes.GetValueOrDefault(bank);
                var removed = (change?.Removals ?? []).Concat((change?.Hidden ?? []).Select(hidden => hidden.Hash)).ToHashSet();
                var moved = (edits.GetValueOrDefault(bank) ?? []).Where(edit => edit.Field == "Translate")
                    .GroupBy(edit => edit.Hash).ToDictionary(group => group.Key, group => group.Last().Value);
                foreach (var actor in ActorList.Read(dump.ReadByml(bank), ""))
                {
                    if (actor.Name.Length == 0 || !(MapGroups.IsStart(actor) || actor.Gyaml == NewExits.Actor)) continue;
                    bool exit = actor.Gyaml == NewExits.Actor;
                    if (removed.Contains(actor.Hash))
                    {
                        if (exit) gone.Add(actor.Name);
                        continue;
                    }
                    var to = moved.GetValueOrDefault(actor.Hash);
                    (exit ? exits : starts).Add(new Placed(actor.Name,
                        to is null ? [actor.X, actor.Y, actor.Z] : [to[0], to[1], to[2]], false, to is not null));
                }
                foreach (var added in additions.GetValueOrDefault(bank) ?? [])
                    if (added.Extra?.GetValueOrDefault("Name") is string { Length: > 0 } name && (IsStart(added) || added.Gyaml == NewExits.Actor))
                        (IsStart(added) ? starts : exits).Add(new Placed(name,
                            [added.Translate[0], added.Translate[1], added.Translate[2]], true, false));
            }
            // The game has them in the dynamic file, which takes a placement that nothing ties to another.
            string target = banks.FirstOrDefault(bank => bank.Contains("_Dynamic.", StringComparison.Ordinal)) ?? banks[0];
            foreach (var start in starts.DistinctBy(start => start.Name).OrderBy(start => start.Name, StringComparer.Ordinal))
            {
                foreach (var (_, path, _) in boxes.Where(box => banks.Contains(box.Bank) && Holds(box.Box, start.At)))
                    warnings.Add($"{map}: the start point {start.Name} stands in the box of {path}, so Link may leave again as "
                        + "soon as he arrives there. Move it out of the box, to where he has walked away from it.");
                var same = exits.Where(exit => exit.Name == start.Name).ToList();
                if (same.Count > 0)
                {
                    double away = same.Min(exit => Math.Sqrt(exit.At.Zip(start.At, (a, b) => (a - b) * (a - b)).Sum()));
                    if (away > Furthest && (start.Changed || same.Any(exit => exit.Changed)))
                        warnings.Add($"{map}: the start point {start.Name} is {away:0} m from the exit of the same name. The game "
                            + "looks for that exit as Link arrives there, and its own are at most "
                            + $"{Furthest:0} m away, so the screen may stay black. Move the exit to the start point too.");
                    continue;
                }
                if (!start.Added && !gone.Contains(start.Name) && !wanted.Contains((map, start.Name))) continue;
                ulong hash = NewPlacements.NewHash($"{modId}\n{target}\n{start.Name}\narrival", used);
                if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
                list.Add(new PlacementAddition(hash, NewExits.Actor,
                    [(float)start.At[0], (float)start.At[1] + Above, (float)start.At[2]], [0, 0, 0], [1, 1, 1],
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["IsNoDisplayMapIcon"] = true },
                    Extra: new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = start.Name }));
                made.Add(hash);
            }
        }
        return made;

        static bool IsStart(PlacementAddition added) => added.Gyaml == "StartPos";
    }

    /// <summary>Whether a point is in an exit's box, whose scale is half its size.</summary>
    static bool Holds(ExitPose box, double[] at)
    {
        var axes = BindPose.Matrix(0, 0, 0, box.Rotate[0], box.Rotate[1], box.Rotate[2], 1, 1, 1);
        double[] away = [at[0] - box.Translate[0], at[1] - box.Translate[1], at[2] - box.Translate[2]];
        return Enumerable.Range(0, 3).All(axis =>
            Math.Abs(Enumerable.Range(0, 3).Sum(i => away[i] * axes[i * 4 + axis])) <= Math.Abs(box.Scale[axis]));
    }
}
