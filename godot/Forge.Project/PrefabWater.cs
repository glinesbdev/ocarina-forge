namespace OcarinaForge.Project;

/// <summary>
/// The water of a prefab placed in a new map: the blocks of its source map's volume stats around it, moved by as much
/// as the prefab was.
/// </summary>
/// <param name="Map">The new map it is placed in.</param>
/// <param name="Prefab">The prefab's node, to speak of it by.</param>
/// <param name="Source">The map it comes from, such as <c>BottomOfTheWell</c>.</param>
/// <param name="Offset">How far it was moved from where it stands in its source, in metres.</param>
/// <param name="Min">The corner of the space its parts fill in its source, lowest on each axis.</param>
/// <param name="Max">The opposite corner.</param>
/// <param name="Hashes">The new placement of each of its parts, by the hash of the placement it was made from.</param>
public sealed record PrefabWater(string Map, string Prefab, string Source, double[] Offset, double[] Min, double[] Max,
    IReadOnlyDictionary<ulong, ulong>? Hashes = null);

/// <summary>
/// Gives prefabs placed in a blank map the water of the map they come from. Water planes only draw a surface: where
/// the player swims is in the map's volume stats (<c>docs/formats.md</c>, "Volume stats"), which a blank map does not
/// have. The volume stats are made of 3.9 m blocks that each hold everything inside them, so the blocks around a
/// prefab in its source are copied whole into the new map's own file, moved by the prefab's offset rounded to whole
/// blocks. A prefab that is turned keeps no water: a turned block is not known.
/// </summary>
public static class PrefabWaters
{
    const string Folder = "Phive/VolumeStats";
    const string Presence = "_presence_";

    /// <summary>How far off the block grid a prefab may stand before its water is said to be out of place, in metres.</summary>
    public const double Tolerance = 0.05;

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
                if (HasWater(dump, sourceMap))
                    warnings.Add($"{prefab.Key.Scope}: its water from {sourceMap} is not swimmable in {map.Name}: "
                        + "the prefab is turned, and only a prefab moved without turning keeps its water.");
                continue;
            }
            boxes ??= Boxes(dump);
            double[] min = [double.MaxValue, double.MaxValue, double.MaxValue];
            double[] max = [double.MinValue, double.MinValue, double.MinValue];
            foreach (var part in parts)
                foreach (var corner in Corners(part.Source, boxes.GetValueOrDefault(part.Source.Gyaml)))
                    for (int axis = 0; axis < 3; axis++)
                    {
                        min[axis] = Math.Min(min[axis], corner[axis]);
                        max[axis] = Math.Max(max[axis], corner[axis]);
                    }
            var hashes = new Dictionary<ulong, ulong>();
            foreach (var part in parts) hashes.TryAdd(part.Source.Hash, part.Hash);
            found.Add(new PrefabWater(map.Name, prefab.Key.Scope, sourceMap, common.First(), min, max, hashes));
        }
        return found;
    }

    /// <summary>
    /// The new map's volume stats files with its prefabs' water: the stats, their source settings, and their box. An
    /// empty list when none of its prefabs brings water.
    /// </summary>
    public static List<(string Path, byte[] Data)> Files(DumpFolder dump, NewMapSource map,
        IEnumerable<PrefabWater> waters, List<string> warnings)
    {
        var mine = waters.Where(water => water.Map == map.Name).ToList();
        if (mine.Count == 0) return [];
        if (!map.Blank)
        {
            foreach (var water in mine.Where(water => HasWater(dump, water.Source)))
                warnings.Add($"{water.Prefab}: its water from {water.Source} is not swimmable in {map.Name}: only a "
                    + "blank map takes a prefab's water, a copy keeps its source's.");
            return [];
        }
        VolumeStatsFile? output = null;
        string? firstSource = null;
        var sources = new Dictionary<string, VolumeStatsFile?>(StringComparer.Ordinal);
        var told = new List<string>();
        foreach (var water in mine)
        {
            if (!sources.TryGetValue(water.Source, out var source))
                sources[water.Source] = source = Load(dump, water.Source);
            if (source is null) continue;
            var blocks = Around(source, water.Min, water.Max);
            if (!blocks.Any(pair => (VolumeStatsFile.Flags(pair.Value.Record, source.Widths.Block)
                                     & VolumeStatsFile.Water) != 0))
                continue;
            if (output is null)
            {
                output = VolumeStatsFile.Like(source);
                firstSource = water.Source;
            }
            else if (output.Widths != source.Widths)
            {
                warnings.Add($"{water.Prefab}: its water from {water.Source} is not swimmable in {map.Name}: "
                    + $"{firstSource}'s water is there already, and the two maps keep it in different layouts.");
                continue;
            }
            int[] step = water.Offset.Select(value => (int)Math.Round(value / VolumeStatsFile.BlockSize)).ToArray();
            double[] off = water.Offset.Select((value, axis) => value - step[axis] * VolumeStatsFile.BlockSize).ToArray();
            int overlaps = 0;
            foreach (var ((x, y, z), block) in blocks)
                if (!output.Blocks.TryAdd((x + step[0], y + step[1], z + step[2]), block))
                    overlaps++;
            if (off.Any(value => Math.Abs(value) > Tolerance))
                warnings.Add($"{water.Prefab}: its water is {Metres(off)} away from its drawn water, because water "
                    + $"moves in steps of {VolumeStatsFile.BlockSize} m from where the prefab stands in "
                    + $"{water.Source}. Move the prefab by {Metres(off.Select(value => 0.0 - value))} to line them up.");
            if (overlaps > 0)
                warnings.Add($"{water.Prefab}: {overlaps} blocks of its water overlap another prefab's, which keeps "
                    + "them.");
            told.Add($"{water.Prefab} (from {water.Source})");
        }
        if (output is null) return [];

        // A grid of whole cells around the blocks.
        var keys = output.Blocks.Keys.ToList();
        int Low(Func<(int X, int Y, int Z), int> axis) =>
            (int)Math.Floor(keys.Min(axis) / (double)VolumeStatsFile.BlocksPerCell);
        int High(Func<(int X, int Y, int Z), int> axis) =>
            (int)Math.Floor(keys.Max(axis) / (double)VolumeStatsFile.BlocksPerCell);
        var low = (X: Low(key => key.X), Y: Low(key => key.Y), Z: Low(key => key.Z));
        var high = (X: High(key => key.X), Y: High(key => key.Y), Z: High(key => key.Z));
        output.Origin = (low.X * VolumeStatsFile.CellSize, low.Y * VolumeStatsFile.CellSize,
            low.Z * VolumeStatsFile.CellSize);
        output.Cells = (high.X - low.X + 1, high.Y - low.Y + 1, high.Z - low.Z + 1);

        string folder = FolderOf(dump, map.From) ?? FolderOf(dump, firstSource!) ?? Folder + "/" + map.Name;
        string stats = $"{folder}/{map.Name}.bpvsts.zs";
        var files = new List<(string Path, byte[] Data)>
        {
            (stats, ZstdFrames.Compress(output.Write(), Dictionary(dump, firstSource!))),
            ($"{folder}/{map.Name}.phive__VolumeStatsSourceParam.bgyml", SourceParam(dump, firstSource!)),
        };
        if (Box(dump, map, keys) is { } box) files.Add(box);
        if (Parameters(dump, map) is { } parameters) files.Add(parameters);
        warnings.Add($"{map.Name}: the volume stats around {string.Join(", ", told)} are copied from the game's into "
            + $"romfs/{stats}.");
        return files;
    }

    /// <summary>
    /// Puts the water boxes of each prefab's source around it into its blank map's collision file, which is in
    /// <paramref name="files"/> already: the boxes are where the player swims. Each is moved exactly as far as its
    /// prefab, and loses the water body it belonged to in its source (whose level the source could change), so it
    /// stays at the level it had there. A box that names its water plane names the plane's copy.
    /// </summary>
    public static void AddBoxes(DumpFolder dump, IEnumerable<PrefabWater> waters,
        List<(string Path, byte[] Data)> files, List<string> warnings)
    {
        foreach (var map in waters.GroupBy(water => water.Map))
        {
            if (dump.NewMaps.FirstOrDefault(item => item.Name == map.Key) is not { Blank: true } newMap) continue;
            var sources = new Dictionary<string, List<WaterBox>>(StringComparer.Ordinal);
            var added = new List<WaterBox>();
            var told = new List<string>();
            foreach (var water in map)
            {
                if (!sources.TryGetValue(water.Source, out var boxes))
                    sources[water.Source] = boxes = SourceBoxes(dump, water.Source);
                int before = added.Count;
                foreach (var box in boxes.Where(box => Inside(box, water.Min, water.Max)))
                {
                    ulong hash = box.Hash != 0 && water.Hashes?.TryGetValue(box.Hash, out ulong copy) == true ? copy : 0;
                    added.Add(box with
                    {
                        Group = 0, Index = 0, GroupHash = 0, Hash = hash,
                        Position = [.. box.Position.Select((value, axis) => (float)(value + water.Offset[axis]))],
                    });
                }
                if (added.Count > before) told.Add($"{water.Prefab} ({added.Count - before})");
            }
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
            byte[]? changed = own is null ? null : CompoundWater.Replace(plain, own.Concat(added));
            if (changed is null)
            {
                warnings.Add($"{map.Key}: the water of {string.Join(", ", told)} is not swimmable: romfs/{path} has "
                    + "no place for water that Forge knows.");
                continue;
            }
            files[at] = (files[at].Path, dump.Pack(path, changed));
            warnings.Add($"{map.Key}: the water boxes of {string.Join(", ", told)} are copied from the game's into "
                + $"romfs/{path}, so the player swims in them, at the level their source has before any story change. "
                + "Whether it all works in the new map is not checked.");
        }
    }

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

    /// <summary>The blocks of a map's volume stats whose space meets a box, by their place.</summary>
    public static List<KeyValuePair<(int X, int Y, int Z), VolumeStatsFile.Block>> Around(VolumeStatsFile source,
        double[] min, double[] max)
    {
        // One block more on each side, for water that reaches a little past the models' boxes.
        var low = VolumeStatsFile.BlockAt(min[0], min[1], min[2]);
        var high = VolumeStatsFile.BlockAt(max[0], max[1], max[2]);
        low = (low.X - 1, low.Y - 1, low.Z - 1);
        high = (high.X + 1, high.Y + 1, high.Z + 1);
        return source.Blocks.Where(pair => pair.Key.X >= low.X && pair.Key.X <= high.X && pair.Key.Y >= low.Y
            && pair.Key.Y <= high.Y && pair.Key.Z >= low.Z && pair.Key.Z <= high.Z).ToList();
    }

    /// <summary>
    /// A map's volume stats as the game first has them: every tile, or its one file, each as it is before any of its
    /// story flags is set (a variant whose flags all read false, else the plain file).
    /// </summary>
    public static VolumeStatsFile? Load(DumpFolder dump, string map)
    {
        var chosen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in StatsFiles(dump, map))
        {
            string name = Path.GetFileName(path)[..^".bpvsts.zs".Length];
            int at = name.IndexOf(Presence, StringComparison.Ordinal);
            string key = at < 0 ? name : name[..at];
            bool unset = at >= 0 && !name[(at + Presence.Length)..].Split('_').Contains("True");
            if (at >= 0 && !unset) continue;
            // A variant with its flags unset wins over the plain file, and the first such variant over the others.
            if (!chosen.TryGetValue(key, out string? had) || (unset && !had.Contains(Presence, StringComparison.Ordinal)))
                chosen[key] = path;
        }
        VolumeStatsFile? all = null;
        foreach (string path in chosen.Values.Order(StringComparer.Ordinal))
        {
            var file = VolumeStatsFile.Read(dump.Read(path));
            if (all is null) all = file;
            else if (file.Widths == all.Widths)
                foreach (var (place, block) in file.Blocks) all.Blocks.TryAdd(place, block);
        }
        return all;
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

    /// <summary>The dictionary the source's volume stats are compressed with.</summary>
    static byte[]? Dictionary(DumpFolder dump, string source)
    {
        string? first = StatsFiles(dump, source).FirstOrDefault();
        if (first is null) return null;
        uint id = ZstdFrames.FrameDictionaryId(dump.Stored(first));
        return id == 0 || dump.Dictionaries is null ? null : dump.Dictionaries.Require(id);
    }

    /// <summary>The source settings of one file with no variants, made from the source map's own.</summary>
    static byte[] SourceParam(DumpFolder dump, string source)
    {
        string folder = FolderOf(dump, source)!;
        string path = dump.Files(folder, "*.phive__VolumeStatsSourceParam.bgyml").Order(StringComparer.Ordinal).First();
        byte[] plain = dump.Read(path);
        var root = Byml.Load(plain) as Dictionary<string, object?> ?? new Dictionary<string, object?>();
        root["IsUseMutableLayer"] = true;
        root["PresenceSetting"] = new List<object?>();
        return BymlWriter.Dump(Sorted(root), BymlWriter.Version(plain), BymlWriter.IsBigEndian(plain));
    }

    /// <summary>The new map's volume stats box, around the blocks: the one it has from its source, made to fit.</summary>
    static (string Path, byte[] Data)? Box(DumpFolder dump, NewMapSource map, List<(int X, int Y, int Z)> keys)
    {
        string path = $"Game/VolumeStatsAABB/{map.Name}.game__VolumeStatsAABB.bgyml";
        string from = $"Game/VolumeStatsAABB/{map.From}.game__VolumeStatsAABB.bgyml";
        string template = dump.Exists(path) ? path : from;
        if (!dump.Exists(template)) return null;
        byte[] plain = dump.Read(template);
        if (Byml.Load(plain) is not Dictionary<string, object?> root) return null;
        double size = VolumeStatsFile.BlockSize;
        root["Min"] = Corner(root.GetValueOrDefault("Min"), Math.Floor(keys.Min(key => key.X) * size),
            Math.Floor(keys.Min(key => key.Y) * size), Math.Floor(keys.Min(key => key.Z) * size));
        root["Max"] = Corner(root.GetValueOrDefault("Max"), Math.Ceiling((keys.Max(key => key.X) + 1) * size),
            Math.Ceiling((keys.Max(key => key.Y) + 1) * size), Math.Ceiling((keys.Max(key => key.Z) + 1) * size));
        return (path, dump.Pack(template, BymlWriter.Dump(Sorted(root), BymlWriter.Version(plain),
            BymlWriter.IsBigEndian(plain))));
    }

    /// <summary>The new map's parameters without the setting that makes the game read volume stats as tiles.</summary>
    static (string Path, byte[] Data)? Parameters(DumpFolder dump, NewMapSource map)
    {
        string path = $"Banc/GameBancParam/{map.Name}.game__banc__GameBancParam.bgyml";
        if (!dump.Exists(path)) return null;
        byte[] plain = dump.Read(path);
        if (Byml.Load(plain) is not Dictionary<string, object?> root || !root.Remove("VolumeStatsMode")) return null;
        return (path, dump.Pack(path, BymlWriter.Dump(Sorted(root), BymlWriter.Version(plain),
            BymlWriter.IsBigEndian(plain))));
    }

    static Dictionary<string, object?> Corner(object? old, double x, double y, double z)
    {
        // The game's boxes hold 32-bit floats; whole metres may have been read as integers.
        bool wide = old is Dictionary<string, object?> had && had.Values.Any(value => value is BymlF64);
        object Number(double value) => wide ? new BymlF64(value) : (float)value;
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["X"] = Number(x), ["Y"] = Number(y), ["Z"] = Number(z),
        };
    }

    static Dictionary<string, object?> Sorted(Dictionary<string, object?> root) =>
        root.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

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

    static string Metres(IEnumerable<double> values) =>
        "(" + string.Join(", ", values.Select(value => value.ToString("0.##",
            System.Globalization.CultureInfo.InvariantCulture))) + ") m";
}
