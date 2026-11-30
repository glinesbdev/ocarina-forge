using System.Globalization;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Cli;

/// <summary>
/// Prints what Forge takes to be part of a building, and keeps it as a recipe. Without an actor, lists the meshes of
/// a map that could be buildings.
/// </summary>
public static class PrefabCommand
{
    const int Listed = 40;

    public const string Usage = "ocarina-forge-godot prefab <dump> <map> [<actor>] [--placement <hash>] "
        + "[--save <projectDir>] [--name <name>]";

    /// <param name="placement">Which placement of the actor, as hex digits, when the map has several.</param>
    /// <param name="save">The project to write the recipe into.</param>
    public static int Run(IReadOnlyList<string> positionals, string? placement, string? save, string? name,
        TextWriter output, TextWriter error)
    {
        if (positionals.Count is < 2 or > 3 || (positionals.Count < 3 && (placement ?? save ?? name) is not null))
        {
            error.WriteLine($"usage: {Usage}");
            return 2;
        }
        var dump = DumpFolder.Open(positionals[0]);
        if (!PlacementMap.Exists(dump, positionals[1]))
            throw new ImportException($"the dump has no map {positionals[1]}. list-maps shows them.");
        var map = PlacementMap.Load(dump, positionals[1]);
        var boxes = ModelBoxes.Read(dump);
        if (positionals.Count == 2)
        {
            List(map, boxes, output);
            return 0;
        }

        string actor = positionals[2];
        var matches = map.Placements.Where(item => item.Actor.Gyaml == actor).ToList();
        if (placement is not null)
        {
            string digits = placement.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? placement[2..] : placement;
            if (!ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hash))
                throw new InvalidOperationException($"{placement} is not a placement hash.");
            matches = matches.Where(item => item.Actor.Hash == hash).ToList();
        }
        if (matches.Count != 1)
        {
            if (matches.Count == 0) throw new ImportException($"{map.Name} has no such placement of {actor}.");
            error.WriteLine($"{map.Name} places {actor} {matches.Count} times. Choose one with --placement:");
            foreach (var item in matches)
                error.WriteLine($"  {PrefabRecipes.Text(item.Actor.Hash)}  at {At(item.Actor)}");
            return 2;
        }

        var other = map.OtherAge is { } twin && PlacementMap.Exists(dump, twin) ? PlacementMap.Load(dump, twin) : null;
        var building = BuildingFinder.Find(map, matches[0], boxes, other);
        Print(building, other, output);
        if (save is null) return 0;

        string project = Path.GetFullPath(save);
        if (!File.Exists(Path.Combine(project, "project.godot")))
            throw new InvalidOperationException($"{project} is not a Godot project.");
        var buildings = new List<Building> { building };
        // The same building as the other age has it is the recipe's other variant.
        if (other is not null && BuildingFinder.Counterpart(other, matches[0].Actor) is { } same
            && boxes.ContainsKey(same.Gyaml))
            buildings.Add(BuildingFinder.Find(other, other.Placements.First(item => item.Actor == same), boxes, map));
        var recipe = PrefabRecipes.From(name ?? actor, buildings);
        string written = PrefabRecipes.Save(project, recipe);
        output.WriteLine();
        output.WriteLine($"saved {written} ({string.Join(" and ", recipe.Variants.Select(variant =>
            variant.Age.Length > 0 ? variant.Age : "one"))} variant{(recipe.Variants.Count == 1 ? "" : "s")})");
        return 0;
    }

    static void List(PlacementMap map, IReadOnlyDictionary<string, ModelBox> boxes, TextWriter output)
    {
        var candidates = BuildingFinder.Candidates(map, boxes);
        output.WriteLine($"{map.Name}: {candidates.Count} meshes large enough to be a building, "
            + $"{candidates.Count(item => item.Named)} with a building's word in the name");
        foreach (var item in candidates.Take(Listed))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {item.Placement.Actor.Gyaml}  {PrefabRecipes.Text(item.Placement.Actor.Hash)}  ")
                + string.Create(CultureInfo.InvariantCulture,
                    $"{item.Width:0} x {item.Height:0} x {item.Depth:0} m")
                + (item.Shells > 1 ? $", {item.Shells} meshes at its origin" : ""));
        }
        if (candidates.Count > Listed) output.WriteLine($"  and {candidates.Count - Listed} more");
    }

    static void Print(Building building, PlacementMap? other, TextWriter output)
    {
        var origin = building.Origin.Actor;
        output.WriteLine($"{origin.Gyaml} {PrefabRecipes.Text(origin.Hash)} in {building.Map.Name}");
        output.WriteLine($"{building.Parts.Count} placements, {building.Parts.Count(part => part.On)} chosen. "
            + "This is a guess from the model boxes: check it.");
        foreach (var layer in building.Parts.GroupBy(part => part.Layer))
        {
            output.WriteLine();
            output.WriteLine($"{layer.Key} ({layer.Count()})");
            foreach (var same in layer.GroupBy(part => (part.Actor.Gyaml, part.On, part.Inside))
                .OrderByDescending(group => group.Key.On).ThenBy(group => group.Key.Gyaml, StringComparer.Ordinal))
            {
                var notes = new List<string>();
                Count(same.Count(part => part.Baked), "baked collision");
                Count(same.Count(part => part.HasSettings), "with settings");
                Count(same.Count(part => part.Rails.Count > 0), "on a rail");
                Count(same.Count(part => part.InOtherAge == false), "not in the other age");
                foreach (string flag in same.Select(part => part.Flag).Where(flag => flag.Length > 0).Distinct())
                    notes.Add($"depends on flag {flag}");
                if (!same.Key.Inside && layer.Key is not (PrefabLayer.Nearby or PrefabLayer.Surroundings))
                    notes.Add("linked from outside the box");
                output.WriteLine($"  [{(same.Key.On ? 'x' : ' ')}] {same.Count(),3} {same.Key.Gyaml}"
                    + (notes.Count > 0 ? $"  ({string.Join(", ", notes)})" : ""));

                void Count(int count, string note)
                {
                    if (count > 0) notes.Add(count == same.Count() ? note : $"{count} {note}");
                }
            }
        }
        var on = building.Parts.Where(part => part.On).Select(part => part.Actor.Hash).ToHashSet();
        var from = building.Links.Where(link => on.Contains(link.From)).ToList();
        output.WriteLine();
        output.WriteLine($"Links from chosen parts: {from.Count(link => on.Contains(link.To))} to chosen parts, "
            + $"{from.Count(link => !on.Contains(link.To))} to placements left out. "
            + $"{building.Incoming} placements outside the prefab's list link into it.");
        foreach (var group in building.Groups)
        {
            int chosen = group.Group.Members.Count(on.Contains);
            output.WriteLine($"Group {group.Module}: {chosen} of {group.Group.Members.Count} members chosen"
                + (group.On ? ", comes along" : chosen < group.Group.Members.Count || group.Shared ? ", left out"
                    : ", left out: it may belong to its map"));
        }
        if (other is null) return;
        var compared = building.Parts.Where(part => part.InOtherAge is not null && part.Layer != PrefabLayer.Structure)
            .ToList();
        output.WriteLine(compared.Count == 0
            ? $"{other.Name} does not have this building where this one stands."
            : $"Beside the meshes, {compared.Count(part => part.InOtherAge == true)} of {compared.Count} placements "
                + $"are at the same place in {other.Name}.");
    }

    static string At(ActorPlacement actor) => string.Create(CultureInfo.InvariantCulture,
        $"{actor.X:0.0}, {actor.Y:0.0}, {actor.Z:0.0}");
}
