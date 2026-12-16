using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>The export's warnings about baked collision it could not give, one for each reason.</summary>
public static class CollisionWarnings
{
    /// <summary>
    /// One warning for each reason new actors get no baked collision, naming the actors, how many of each, and the
    /// prefab nodes or folders they are under. A reason only one actor has names its node, as the export always did.
    /// One export of a Well room gave 45 such lines, one per candlestick, chest and shutter (2026-12-16).
    /// </summary>
    /// <param name="failed">Each actor's node, its actor, and why its collision could not be copied.</param>
    public static List<string> CopyFailed(IEnumerable<(string Path, string Actor, string Why)> failed)
    {
        var result = new List<string>();
        // The reason names the actor; with "it" in its place, actors failing for one reason read alike.
        foreach (var reason in failed.GroupBy(item => item.Why.Replace(item.Actor, "it", StringComparison.Ordinal),
            StringComparer.Ordinal))
        {
            var items = reason.ToList();
            if (items.Count == 1)
            {
                result.Add($"{items[0].Path}: it gets no baked collision, because Forge cannot copy it "
                    + $"({items[0].Why}).");
                continue;
            }
            string actors = string.Join(", ", items.GroupBy(item => item.Actor, StringComparer.Ordinal)
                .OrderBy(same => same.Key, StringComparer.Ordinal)
                .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}"));
            string under = string.Join(", ", items.Select(item => Holder(item.Path)).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal));
            result.Add($"{items.Count} new actors get no baked collision, because Forge cannot copy them ({reason.Key}): "
                + $"{actors}, under {under}.");
        }
        return result;
    }

    /// <summary>The node an actor's node is under, past a prefab's layer folder (Furnishing, Fixtures and so on).</summary>
    static string Holder(string path)
    {
        int cut = path.LastIndexOf('/');
        if (cut <= 0) return path;
        string parent = path[..cut];
        int folder = parent.LastIndexOf('/');
        return folder > 0 && Enum.TryParse<PrefabLayer>(parent[(folder + 1)..], out _) ? parent[..folder] : parent;
    }
}
