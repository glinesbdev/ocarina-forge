namespace OcarinaForge.Import;

/// <summary>
/// Which placements have a body in their map's baked static collision, the <c>.bphsc</c> files under
/// <c>Phive/StaticCompoundBody</c> (<c>docs/formats/collision.md</c>, "Static compound bakes"). Only each file's actor table is
/// read.
/// </summary>
public static class BakedCollision
{
    const int Row = 0x20;
    const uint NoBody = uint.MaxValue;

    /// <param name="bank">A placement file, such as <c>Banc/Market/Market_Child_Dynamic.bcett.byml.zs</c>.</param>
    public static HashSet<ulong> Placements(DumpFolder dump, string bank)
    {
        var found = new HashSet<ulong>();
        foreach (string path in Files(dump, bank)) found.UnionWith(Solid(dump.Read(path)));
        return found;
    }

    /// <summary>The collision files of a placement file's map and age.</summary>
    public static IEnumerable<string> Files(DumpFolder dump, string bank)
    {
        var parts = bank.Split('/');
        int end = parts[^1].IndexOf(".bcett", StringComparison.Ordinal);
        if (parts.Length < 3 || end < 0) yield break;
        string name = parts[^1][..end];
        // The static and dynamic files of a map and age share its baked collision.
        string stem = name.EndsWith("_Static", StringComparison.Ordinal)
            || name.EndsWith("_Dynamic", StringComparison.Ordinal) ? name[..name.LastIndexOf('_')] : name;
        foreach (string folder in new[] { name, stem, parts[^2] }.Distinct())
        {
            foreach (string path in dump.Files($"Phive/StaticCompoundBody/{folder}", "*.bphsc*"))
            {
                string file = path[(path.LastIndexOf('/') + 1)..];
                // The map's own file, or one of its tiles; not another age's.
                if (!file.StartsWith(stem + ".", StringComparison.Ordinal)
                    && !file.StartsWith(stem + "_X", StringComparison.Ordinal)) continue;
                yield return path;
            }
        }
    }

    /// <summary>The placements a collision file has a body for.</summary>
    public static HashSet<ulong> Solid(byte[] data)
    {
        var found = new HashSet<ulong>();
        if (data.Length < 0x24 || !data.AsSpan(0, 5).SequenceEqual("Phive"u8)) return found;
        long start = Bin.U32(data, 0x10), end = Bin.U32(data, 0x14);
        for (long at = start; at >= 0x24 && at + Row <= end && at + Row <= data.Length; at += Row)
            if (Bin.U32(data, (int)at) != NoBody) found.Add(Bin.U64(data, (int)at + 8));
        return found;
    }
}
