using System.Security.Cryptography;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <param name="Local">Its transform beside the node that holds the prefab: a row-major 4 by 4 matrix.</param>
public sealed record StampPart(PrefabPart Part, ActorPlacement Actor, double[] Local)
{
    /// <summary>The story condition the game gives the placement (<c>Presence</c>), or null.</summary>
    public IReadOnlyDictionary<string, object?>? Presence =>
        Actor.SourceRecord?.GetValueOrDefault("Presence") as IReadOnlyDictionary<string, object?>;
}

/// <param name="Age">The age of the variant used: <c>child</c>, <c>adult</c>, or empty.</param>
/// <param name="Groups">The logic groups the recipe brings, as <see cref="PrefabStamps.Source"/> writes them.</param>
/// <param name="Radius">How far the parts reach sideways from the middle, in metres.</param>
/// <param name="Problems">The parts the dump does not have as the recipe names them.</param>
public sealed record PrefabStamp(string Age, IReadOnlyList<StampPart> Parts, IReadOnlyList<string> Groups,
    double Radius, IReadOnlyList<string> Problems);

/// <summary>What placing a recipe in a map takes, apart from the editor's nodes.</summary>
public static class PrefabStamps
{
    /// <summary>The volumes that mark a room as indoors, which a recipe leaves off.</summary>
    public static bool IsIndoorArea(string actor) => actor.StartsWith("IndoorArea", StringComparison.Ordinal)
        || actor.StartsWith("SoundOcclusion", StringComparison.Ordinal);

    /// <summary>The variant for a map of an age: that age's, else the recipe's first.</summary>
    public static PrefabVariant Variant(PrefabRecipe recipe, string age) =>
        recipe.Variants.FirstOrDefault(variant => variant.Age == age) ?? recipe.Variants.FirstOrDefault()
            ?? throw new InvalidOperationException($"The prefab {recipe.Name} has no variant.");

    /// <summary>How an instance names the placement it was made from.</summary>
    public static string Source(string bank, string hash) => $"{bank}#{hash}";

    public static bool TryParseSource(string text, out string bank, out ulong hash)
    {
        int at = text.LastIndexOf('#');
        bank = at < 0 ? "" : text[..at];
        hash = 0;
        return at > 0 && ulong.TryParse(text.AsSpan(at + 1), System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture, out hash);
    }

    /// <summary>
    /// A new placement hash for a prefab's part. Bits 62 and 63 are set: Longshot gives a number that large the
    /// unsigned type the game's logic groups name their members with.
    /// </summary>
    public static ulong NewHash() => BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)) | HighBits;

    public const ulong HighBits = 3UL << 62;

    /// <summary>
    /// Reads a variant's chosen parts from the dump and sets them about the middle of the building: sideways, the
    /// middle of its meshes' boxes, and in height, the prefab's origin.
    /// </summary>
    /// <param name="indoorAreas">Also bring the volumes that mark its rooms as indoors.</param>
    public static PrefabStamp Plan(DumpFolder dump, PrefabVariant variant,
        IReadOnlyDictionary<string, ModelBox> boxes, bool indoorAreas = false)
    {
        var resolved = PrefabRecipes.Resolve(dump, variant,
            also: indoorAreas ? part => IsIndoorArea(part.Actor) : null);
        var parts = resolved.Parts.DistinctBy(part => (part.Part.Bank, part.Actor.Hash)).ToList();
        if (parts.Count == 0)
            throw new InvalidOperationException("No part of the prefab is chosen, or the dump has none of them.");

        var measured = parts.Where(part => part.Part.Layer == "structure" && boxes.ContainsKey(part.Actor.Gyaml))
            .ToList();
        if (measured.Count == 0) measured = parts.Where(part => boxes.ContainsKey(part.Actor.Gyaml)).ToList();
        var points = measured.SelectMany(part => Corners(part.Local, boxes[part.Actor.Gyaml])).ToList();
        if (points.Count == 0) points = parts.Select(part => (X: part.Local[3], Z: part.Local[11])).ToList();
        double x = (points.Min(point => point.X) + points.Max(point => point.X)) / 2;
        double z = (points.Min(point => point.Z) + points.Max(point => point.Z)) / 2;

        var placed = parts.Select(part =>
        {
            var local = (double[])part.Local.Clone();
            local[3] -= x;
            local[11] -= z;
            return new StampPart(part.Part, part.Actor, local);
        }).ToList();
        double radius = points.Max(point => Math.Sqrt((point.X - x) * (point.X - x) + (point.Z - z) * (point.Z - z)));
        var groups = variant.Groups.Where(group => group.On).Select(group => Source(group.Bank, group.Hash)).ToList();
        return new PrefabStamp(variant.Age, placed, groups, radius, resolved.Problems);
    }

    /// <summary>Where the corners of a model's box are, seen from above.</summary>
    static IEnumerable<(double X, double Z)> Corners(double[] m, ModelBox box)
    {
        foreach (double x in new[] { box.MinX, box.MaxX })
            foreach (double y in new[] { box.MinY, box.MaxY })
                foreach (double z in new[] { box.MinZ, box.MaxZ })
                    yield return (m[0] * x + m[1] * y + m[2] * z + m[3], m[8] * x + m[9] * y + m[10] * z + m[11]);
    }
}
