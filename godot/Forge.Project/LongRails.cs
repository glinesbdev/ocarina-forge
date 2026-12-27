using System.Text.Json;
using System.Text.Json.Nodes;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// Rails with more points than Longshot takes in one <c>add</c> (<see cref="MapRails.MaxPoints"/>), as patches all the
/// same: the rail is added with as many points as it takes, then its whole list of points is set, which has no such
/// limit (<c>docs/formats/longshot-patches-and-manifest.md</c>, "A rail of more than 256 points").
/// </summary>
public static class LongRails
{
    /// <summary>
    /// The folder of these patches. Longshot applies a mod's patch files in the order of their paths, so these come after
    /// the ones that make a new map's files (<see cref="NewMapExport.Patches"/>) and before those that make an actor
    /// follow the rail.
    /// </summary>
    public const string Patches = "patches/01-long-rails";

    /// <summary>
    /// Takes the long rails out of <paramref name="changes"/> and returns the patches that hold them. One that does not
    /// fit in a patch file stays, for a changed copy of its map's file (<see cref="MapCopies"/>).
    /// </summary>
    /// <param name="copies">The mod may hold such a copy. Without one, a rail that does not fit is left out.</param>
    public static List<(string Path, byte[] Data)> Take(IReadOnlyDictionary<string, BankChanges> changes, bool copies,
        List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        foreach (var (bank, change) in changes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            foreach (var edit in change.Rails.Where(rail => MapCopies.Points(rail.Rail) > MapRails.MaxPoints)
                .OrderBy(rail => rail.Hash).ToList())
            {
                var ops = Ops(edit);
                byte[] data = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["target"] = bank, ["rails"] = ops });
                if (ops.Count > NewMapExport.PatchOps || data.Length >= NewMapExport.PatchBytes)
                {
                    if (copies) continue;
                    warnings.Add($"{bank}: a rail of {MapCopies.Points(edit.Rail)} points is too long for a patch, so it is "
                        + "not exported. Turn on \"Use game files where patches cannot\" for it.");
                    change.Rails.Remove(edit);
                    continue;
                }
                files.Add(($"{Patches}/{bank}.{edit.Hash:x16}.json", data));
                change.Rails.Remove(edit);
            }
        return files;
    }

    static JsonArray Ops(RailEdit edit)
    {
        var points = (IList<object?>)edit.Rail["Points"]!;
        var start = edit.Rail.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        start["Points"] = points.Take(MapRails.MaxPoints).ToList();
        var ops = new JsonArray();
        if (edit.Replaces) ops.Add(Op("remove"));
        ops.Add(Op("add", value: PatchValues.Json(start)));
        ops.Add(Op("set", "Points", PatchValues.Json(points)));
        // Longshot types a rail's points itself after each op. Other large numbers in it need their type named.
        foreach (var (path, value, type) in PatchValues.Retypes("", edit.Rail))
            ops.Add(Op("set", path[1..], PatchValues.Json(value), type));
        return ops;

        JsonObject Op(string op, string? path = null, JsonNode? value = null, string? type = null)
        {
            var made = new JsonObject { ["op"] = op, ["hash"] = $"0x{edit.Hash:x16}" };
            if (path is not null) made["path"] = path;
            if (value is not null) made["value"] = value;
            if (type is not null) made["type"] = type;
            return made;
        }
    }
}
