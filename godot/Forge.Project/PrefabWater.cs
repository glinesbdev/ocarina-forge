namespace OcarinaForge.Project;

/// <summary>
/// The water of a prefab placed in a new map: the water boxes of its source map's collision that are its own, moved by
/// as much as the prefab was.
/// </summary>
/// <param name="Map">The new map it is placed in.</param>
/// <param name="Prefab">The prefab's node, to speak of it by.</param>
/// <param name="Source">The map it comes from, such as <c>BottomOfTheWell</c>.</param>
/// <param name="Offset">How far it was moved from where it stands in its source, in metres.</param>
/// <param name="Min">The corner of the space its parts fill in its source, lowest on each axis.</param>
/// <param name="Max">The opposite corner.</param>
/// <param name="Hashes">The new placement of each of its parts, by the hash of the placement it was made from.</param>
/// <param name="Planes">
/// Its water planes where they stand in its source: the water it brings is theirs. Null when not known, and then all
/// the water in its space is taken.
/// </param>
public sealed record PrefabWater(string Map, string Prefab, string Source, double[] Offset, double[] Min, double[] Max,
    IReadOnlyDictionary<ulong, ulong>? Hashes = null, IReadOnlyList<WaterPlaneArea>? Planes = null);

/// <summary>A water plane of a prefab: its placement's hash in the source, and the corners of its model box there.</summary>
public sealed record WaterPlaneArea(ulong Hash, double[] Min, double[] Max);

/// <summary>
/// Gives prefabs placed in a blank map the water of the map they come from. Water planes only draw a surface: where
/// the player swims is the list of water boxes in the map's collision file (<c>docs/formats/water-and-volumes.md</c>, "Water boxes"),
/// which a blank map loses with its source's bodies. Each prefab's boxes are moved exactly as far as the prefab. A
/// prefab that is turned keeps no water: a turned box is not written.
/// <para>
/// A blank map has no volume stats, and Forge writes it none. Once a map has them, the game takes every place without
/// a block of them for outside the world, and a player who walks there falls as if into the void; with blocks copied
/// from a prefab's source, a piece placed where its source's rock was holds the player for stuck. Both were seen in
/// the game on 2026-12-17 (the Forest Temple's boss room beside a Well room), and without volume stats the player
/// walked everywhere and swam in the Well's pools.
/// </para>
/// <para>
/// A prefab brings only the water of its own water planes, as a room's box may reach over its neighbours' pools (the
/// Well's big room takes in most of the Well): a water box that names a plane comes with that plane, and one that names
/// none with the plane it lies under. A prefab without water planes brings no water.
/// </para>
/// </summary>
public static class PrefabWaters
{
    const string Folder = "Phive/VolumeStats";
    const string Presence = "_presence_";

    /// <summary>One for each prefab placed in a new map, from where its parts stand and where they come from.</summary>
    public static List<PrefabWater> Of(DumpFolder dump, IEnumerable<StampedPart> placed, List<string> warnings)
    {
        var found = new List<PrefabWater>();
        Dictionary<string, ModelBox>? boxes = null;
        foreach (var prefab in placed.Where(part => part.Scope.Length > 0)
                     .GroupBy(part => (part.Map, part.Scope, part.Target)))
        {
            if (dump.NewMapOf(prefab.Key.Target) is not { } map) continue;
            var parts = prefab.ToList();
            // The parts were all moved by the same amount, unless the prefab was turned or one of them moved alone.
            var offsets = parts.Select(part => new[]
            {
                part.Position[0] - part.Source.X, part.Position[1] - part.Source.Y, part.Position[2] - part.Source.Z,
            }).ToList();
            var common = offsets.GroupBy(offset => (Math.Round(offset[0], 2), Math.Round(offset[1], 2),
                Math.Round(offset[2], 2))).OrderByDescending(group => group.Count()).First();
            string sourceMap = MapOf(parts[0].Bank);
            if (common.Count() * 2 <= parts.Count && parts.Count > 1)
            {
                if (parts.Any(part => IsWaterPlane(part.Source.Gyaml)) && HasWater(dump, sourceMap))
                    warnings.Add($"{prefab.Key.Scope}: its water from {sourceMap} is not swimmable in {map.Name}: "
                        + "the prefab is turned, and only a prefab moved without turning keeps its water.");
                continue;
            }
            boxes ??= Boxes(dump);
            var (min, max) = Space(parts.Select(part => part.Source), boxes);
            var hashes = new Dictionary<ulong, ulong>();
            foreach (var part in parts) hashes.TryAdd(part.Source.Hash, part.Hash);
            var planes = parts.Where(part => IsWaterPlane(part.Source.Gyaml)).Select(part =>
            {
                var (low, high) = Space([part.Source], boxes);
                return new WaterPlaneArea(part.Source.Hash, low, high);
            }).ToList();
            found.Add(new PrefabWater(map.Name, prefab.Key.Scope, sourceMap, common.First(), min, max, hashes, planes));
        }
        return found;
    }

    /// <summary>
    /// Whether an actor draws a water surface (<c>Obj_WaterPlane_A_01</c>, <c>Obj_Well_WaterPlane_A_02</c>,
    /// <c>Obj_WaterPlaneDirty_A_04</c>, <c>Obj_WaterPlaneDynamic_A_01</c>).
    /// </summary>
    public static bool IsWaterPlane(string gyaml) => gyaml.Contains("WaterPlane", StringComparison.Ordinal);

    /// <summary>The corners of the space placements fill, lowest and highest on each axis.</summary>
    static (double[] Min, double[] Max) Space(IEnumerable<ActorPlacement> placements,
        IReadOnlyDictionary<string, ModelBox> boxes)
    {
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue];
        double[] max = [double.MinValue, double.MinValue, double.MinValue];
        foreach (var placement in placements)
            foreach (var corner in Corners(placement, boxes.GetValueOrDefault(placement.Gyaml)))
                for (int axis = 0; axis < 3; axis++)
                {
                    min[axis] = Math.Min(min[axis], corner[axis]);
                    max[axis] = Math.Max(max[axis], corner[axis]);
                }
        return (min, max);
    }

    /// <summary>
    /// Whether a water box of a prefab's source is the prefab's: the box names one of its water planes, or names none
    /// and lies under one. Without the prefab's planes known, any box in its space.
    /// </summary>
    static bool Owns(PrefabWater water, WaterBox box)
    {
        if (water.Planes is null) return Inside(box, water.Min, water.Max);
        if (box.Hash != 0) return water.Planes.Any(plane => plane.Hash == box.Hash);
        return water.Planes.Any(plane => Inside(box, plane.Min, plane.Max));
    }

    /// <summary>
    /// Puts each prefab's own water boxes of its source (<see cref="Owns"/>) into its blank map's collision file, which is in
    /// <paramref name="files"/> already: the boxes are where the player swims. Each is moved exactly as far as its
    /// prefab. One of a water body whose level its source changes (a placement group that moves it, such as the Well's
    /// water that the ocarina lowers) stays in it when that group was carried into the map by as much
    /// (<paramref name="moving"/>): the body is added under the group's new number and hash, and moves with it. Any
    /// other loses its body, so it stays at the level it had in its source. A box that names its water plane names the
    /// plane's copy. A box two prefabs bring at the same place goes once.
    /// </summary>
    /// <param name="moving">The placement groups added to the new maps' files.</param>
    public static void AddBoxes(DumpFolder dump, IEnumerable<PrefabWater> waters,
        List<(string Path, byte[] Data)> files, List<string> warnings,
        IEnumerable<(string Bank, LongshotPackage.PlacementGroupAddition Group)>? moving = null)
    {
        var carried = (moving ?? []).Where(item => item.Group.Offset is not null && item.Group.SourceGuid != 0).ToList();
        foreach (var map in waters.GroupBy(water => water.Map))
        {
            if (dump.NewMaps.FirstOrDefault(item => item.Name == map.Key) is not { Blank: true } newMap)
            {
                foreach (var water in map.Where(water => water.Planes is not { Count: 0 } && HasWater(dump, water.Source)))
                    warnings.Add($"{water.Prefab}: its water from {water.Source} is not swimmable in {map.Key}: only a "
                        + "blank map takes a prefab's water, a copy keeps its source's.");
                continue;
            }
            var sources = new Dictionary<string, List<WaterBox>>(StringComparer.Ordinal);
            var added = new List<WaterBox>();
            var bodies = new List<WaterBody>();
            var counts = new List<(string Prefab, int Count)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var water in map)
            {
                if (!sources.TryGetValue(water.Source, out var boxes))
                    sources[water.Source] = boxes = SourceBoxes(dump, water.Source);
                int before = added.Count;
                foreach (var box in boxes.Where(box => Owns(water, box)))
                {
                    ulong hash = box.Hash != 0 && water.Hashes?.TryGetValue(box.Hash, out ulong copy) == true ? copy : 0;
                    float[] position = [.. box.Position.Select((value, axis) => (float)(value + water.Offset[axis]))];
                    // The group that moves its water, carried into this map by as much as the prefab.
                    var group = box.GroupHash == 0 ? null : carried.Where(item => MapOf(item.Bank) == map.Key
                            && item.Group.Source == water.Source && item.Group.SourceGuid == box.GroupHash
                            && item.Group.Offset!.Select((value, axis) => Math.Abs(value - water.Offset[axis]))
                                .All(gap => gap < 0.01))
                        .Select(item => item.Group).FirstOrDefault();
                    var placed = group is null
                        ? box with { Group = 0, Index = 0, GroupHash = 0, Hash = hash, Position = position }
                        : box with
                        {
                            Group = GroupNumber(group.Group.GetValueOrDefault("GroupID")),
                            GroupHash = group.Guid, Hash = hash, Position = position,
                        };
                    // Two prefabs that bring the same water at the same place.
                    if (!seen.Add(Convert.ToHexString(placed.Write()))) continue;
                    added.Add(placed);
                    if (group is not null && !bodies.Any(body => body.Hash == group.Guid))
                        bodies.Add(new WaterBody(placed.Group, group.Guid, Floats(group.Group.GetValueOrDefault("Trans")),
                            Floats(group.Group.GetValueOrDefault("Rot"))));
                }
                // A prefab may bring water from more than one of its parts' files: named once, its boxes added up.
                if (added.Count == before) continue;
                int had = counts.FindIndex(item => item.Prefab == water.Prefab);
                if (had < 0) counts.Add((water.Prefab, added.Count - before));
                else counts[had] = (water.Prefab, counts[had].Count + added.Count - before);
            }
            var told = counts.Select(item => $"{item.Prefab} ({item.Count})").ToList();
            if (added.Count == 0) continue;
            var compounds = dump.NewMapFiles(newMap)
                .Where(path => path.StartsWith("Phive/StaticCompoundBody/", StringComparison.Ordinal)).ToList();
            if (compounds.Count != 1)
            {
                warnings.Add($"{map.Key}: the water of {string.Join(", ", told)} is not swimmable: its collision is in "
                    + $"{compounds.Count} tiles, and Forge puts water only in a map with one collision file.");
                continue;
            }
            string path = compounds[0];
            int at = files.FindIndex(file => file.Path == "romfs/" + path);
            if (at < 0)
            {
                warnings.Add($"{map.Key}: the water of {string.Join(", ", told)} is not swimmable: romfs/{path} is not "
                    + "exported.");
                continue;
            }
            byte[] plain = ZstdFrames.Decompress(files[at].Data, dump.Dictionaries);
            var own = CompoundWater.Read(plain);
            byte[]? changed = own is null ? null : CompoundWater.Replace(plain, own.Concat(added), bodies);
            if (changed is null)
            {
                warnings.Add($"{map.Key}: the water of {string.Join(", ", told)} is not swimmable: romfs/{path} has "
                    + "no place for water that Forge knows.");
                continue;
            }
            files[at] = (files[at].Path, dump.Pack(path, changed));
            warnings.Add($"{map.Key}: the water boxes of {string.Join(", ", told)} are copied from the game's into "
                + "the map's collision, so the player swims in them, at the level their source has before any story change"
                + (bodies.Count == 0 ? ". " : $"; {bodies.Count} of their water bodies move with the placement groups "
                    + "carried with them. ")
                + "Whether it all works in the new map is not checked.");
        }
    }

    static ushort GroupNumber(object? value) => value switch
    {
        BymlU32 number => (ushort)number.Value,
        BymlS64 number => (ushort)number.Value,
        _ => Convert.ToUInt16(value),
    };

    static float[] Floats(object? list) => (list as List<object?> ?? []).Select(value => Convert.ToSingle(value))
        .Concat(Enumerable.Repeat(0f, 3)).Take(3).ToArray();

    /// <summary>Every water box of a map's collision files.</summary>
    static List<WaterBox> SourceBoxes(DumpFolder dump, string map)
    {
        var found = new List<WaterBox>();
        string root = Path.Combine(dump.Romfs, "Phive", "StaticCompoundBody");
        if (!Directory.Exists(root)) return found;
        foreach (string dir in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            string folder = $"Phive/StaticCompoundBody/{Path.GetFileName(dir)}";
            foreach (string path in dump.Files(folder, $"{map}*.bphsc*").Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                int dot = name.IndexOf('.');
                string rest = name[map.Length..(dot < 0 ? name.Length : dot)];
                if (rest.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(rest, @"^_X\d+_Z\d+$")) continue;
                if (CompoundWater.Read(dump.Read(path)) is { } boxes) found.AddRange(boxes);
            }
        }
        return found;
    }

    /// <summary>Whether a box's middle is within the prefab's space across, and its depth meets it.</summary>
    static bool Inside(WaterBox box, double[] min, double[] max)
    {
        float[] at = box.Position;
        return at[0] >= min[0] - 1 && at[0] <= max[0] + 1 && at[2] >= min[2] - 1 && at[2] <= max[2] + 1
            && at[1] >= min[1] - 1 && at[1] - Math.Abs(box.Size[1]) <= max[1] + 1;
    }

    /// <summary>The map a placement file is of: <c>Banc/BottomOfTheWell/BottomOfTheWell_Static.bcett.byml.zs</c> is
    /// <c>BottomOfTheWell</c>.</summary>
    public static string MapOf(string bank)
    {
        string name = bank[(bank.LastIndexOf('/') + 1)..];
        int dot = name.IndexOf('.');
        if (dot >= 0) name = name[..dot];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (name.EndsWith(suffix, StringComparison.Ordinal)) return name[..^suffix.Length];
        return name;
    }

    /// <summary>The actors' model boxes, or none in a dump without the actor table: each part is then its place.</summary>
    static Dictionary<string, ModelBox> Boxes(DumpFolder dump)
    {
        try
        {
            return ModelBoxes.Read(dump);
        }
        catch (ImportException)
        {
            return [];
        }
    }

    static bool HasWater(DumpFolder dump, string map) => StatsFiles(dump, map).Any();

    /// <summary>The volume stats files named for a map: its one file, or its tiles, and their variants.</summary>
    static IEnumerable<string> StatsFiles(DumpFolder dump, string map)
    {
        string? folder = FolderOf(dump, map);
        if (folder is null) return [];
        return dump.Files(folder, $"{map}*.bpvsts.zs").Where(path =>
        {
            string rest = Path.GetFileName(path)[map.Length..^".bpvsts.zs".Length];
            if (rest.StartsWith(Presence, StringComparison.Ordinal)) rest = "";
            int at = rest.IndexOf(Presence, StringComparison.Ordinal);
            if (at >= 0) rest = rest[..at];
            return rest.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(rest, @"^_X\d+_Z\d+$");
        }).Order(StringComparer.Ordinal);
    }

    /// <summary>The folder of the game's volume stats that holds a map's, or null if it has none.</summary>
    static string? FolderOf(DumpFolder dump, string map)
    {
        string root = Path.Combine(dump.Romfs, "Phive", "VolumeStats");
        if (!Directory.Exists(root)) return null;
        foreach (string dir in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            string folder = $"{Folder}/{Path.GetFileName(dir)}";
            if (File.Exists(Path.Combine(dir, $"{map}.bpvsts.zs"))
                || Directory.EnumerateFiles(dir, $"{map}_*.bpvsts.zs").Any())
                return folder;
        }
        return null;
    }

    /// <summary>The corners of a placement's model box where it stands, or its place alone without a box.</summary>
    static IEnumerable<double[]> Corners(ActorPlacement placement, ModelBox? box)
    {
        if (box is null)
        {
            yield return [placement.X, placement.Y, placement.Z];
            yield break;
        }
        double[] m = placement.Matrix();
        foreach (double x in new[] { box.MinX, box.MaxX })
            foreach (double y in new[] { box.MinY, box.MaxY })
                foreach (double z in new[] { box.MinZ, box.MaxZ })
                    yield return Transform(m, x, y, z);
    }

    static double[] Transform(double[] m, double x, double y, double z) =>
    [
        m[0] * x + m[1] * y + m[2] * z + m[3],
        m[4] * x + m[5] * y + m[6] * z + m[7],
        m[8] * x + m[9] * y + m[10] * z + m[11],
    ];
}
