using System.Collections.Concurrent;

namespace OcarinaForge.Import;

/// <summary>A dump root: the folder that contains <c>romfs/</c>, or <c>romfs</c> itself.</summary>
public sealed class DumpFolder
{
    public string Root { get; }
    public string Romfs { get; }
    public ZstdDictionaries? Dictionaries { get; }

    /// <summary>The user's new maps, served from the game's maps they are made from, or null.</summary>
    readonly NewMapLayer? _newMaps;

    /// <summary>The unpacked files read since <see cref="KeepReads"/>, or null while none are kept.</summary>
    ConcurrentDictionary<string, byte[]>? _kept;

    DumpFolder(string root, string romfs, ZstdDictionaries? dictionaries, IEnumerable<NewMapSource>? newMaps = null)
    {
        Root = root;
        Romfs = romfs;
        Dictionaries = dictionaries;
        if (newMaps?.Any() == true) _newMaps = new NewMapLayer(new DumpFolder(root, romfs, dictionaries), newMaps);
    }

    /// <summary>
    /// The same dump, also serving the files of the user's new maps under their own names (see
    /// <see cref="NewMapSource"/>).
    /// </summary>
    public DumpFolder WithNewMaps(IEnumerable<NewMapSource> maps) => new(Root, Romfs, Dictionaries, maps);

    /// <summary>The new maps this dump serves.</summary>
    public IReadOnlyList<NewMapSource> NewMaps => _newMaps?.Maps ?? [];

    /// <summary>Every file of a new map this dump serves, by its path in the RomFS.</summary>
    public IEnumerable<string> NewMapFiles(NewMapSource map) => _newMaps?.All(map) ?? [];

    /// <summary>A new map's placement files, its static and dynamic ones, by their path in the RomFS.</summary>
    public IEnumerable<string> NewMapBanks(NewMapSource map) => _newMaps?.Banks(map) ?? [];

    /// <summary>The new map a path is a file of, or null for the game's own files.</summary>
    public NewMapSource? NewMapOf(string relative) =>
        !OnDisk(relative) && _newMaps?.Source(relative) is { } found ? found.Map : null;

    /// <summary>
    /// The game's file a new map's file is made from, and whether the new map changes it (a file it does not change is
    /// the game's own bytes under another name). Null for the game's own files.
    /// </summary>
    public (string Source, bool Changed)? NewMapSourceOf(string relative) =>
        !OnDisk(relative) && _newMaps?.Source(relative) is { } found
            ? (found.Source, _newMaps.Changes(relative, found.Source, found.Map)) : null;

    public static DumpFolder Open(string path)
    {
        string full = Path.GetFullPath(path);
        if (!Directory.Exists(full))
            throw new ImportException($"dump folder does not exist: {full}");
        string romfs = Directory.Exists(Path.Combine(full, "romfs")) ? Path.Combine(full, "romfs")
            : string.Equals(Path.GetFileName(full), "romfs", StringComparison.OrdinalIgnoreCase) ? full
            : "";
        if (romfs.Length == 0)
            throw new ImportException($"{full} is not a dump root. Pass the folder that contains romfs/, or the romfs folder itself.");
        string dict = Path.Combine(romfs, "Pack", "ZsDic.pack.zs");
        ZstdDictionaries? dictionaries = File.Exists(dict) ? ZstdDictionaries.Load(dict) : null;
        return new DumpFolder(full, romfs, dictionaries);
    }

    public bool Exists(string relative) => OnDisk(relative) || _newMaps?.Source(relative) is not null;

    bool OnDisk(string relative) => File.Exists(Path.Combine(Romfs, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// Keeps each file this dump unpacks until the result is disposed: an export reads some of them a hundred times.
    /// Each reader still gets bytes of its own, so none sees what another did to them.
    /// </summary>
    public IDisposable KeepReads()
    {
        var kept = _kept = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
        var below = _newMaps?.KeepReads();
        return new Kept(() =>
        {
            Interlocked.CompareExchange(ref _kept, null, kept);
            below?.Dispose();
        });
    }

    sealed class Kept(Action end) : IDisposable
    {
        public void Dispose() => end();
    }

    public byte[] Read(string relative)
    {
        if (_kept is not { } kept) return Unpack(relative);
        if (!kept.TryGetValue(relative, out var data)) kept[relative] = data = Unpack(relative);
        return (byte[])data.Clone();
    }

    byte[] Unpack(string relative)
    {
        string path = Path.Combine(Romfs, relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            if (_newMaps?.Source(relative) is { } found) return _newMaps.Read(relative, found.Source, found.Map);
            throw new ImportException($"missing {relative}");
        }
        return ZstdFrames.Decompress(File.ReadAllBytes(path), Dictionaries);
    }

    public object? ReadByml(string relative) => Byml.Load(Read(relative));

    /// <summary>The file's bytes as the dump stores them, compressed or not; a new map's as it would store them.</summary>
    public byte[] Stored(string relative)
    {
        string path = Path.Combine(Romfs, relative.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(path)) return File.ReadAllBytes(path);
        if (_newMaps?.Source(relative) is { } found) return _newMaps.Stored(relative, found.Source, found.Map);
        throw new ImportException($"missing {relative}");
    }

    /// <summary>
    /// A changed copy of a file as the game stores it: compressed, with the dictionary the original used, when the
    /// original is compressed.
    /// </summary>
    public byte[] Pack(string relative, byte[] data)
    {
        string path = Path.Combine(Romfs, relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path) && _newMaps?.Source(relative) is { } found) return Pack(found.Source, data);
        byte[] original = File.ReadAllBytes(path);
        if (!ZstdFrames.IsZstd(original)) return data;
        uint id = ZstdFrames.FrameDictionaryId(original);
        if (id != 0 && Dictionaries is null) throw new ImportException($"{relative} needs a dictionary this dump lacks");
        return ZstdFrames.Compress(data, id == 0 ? null : Dictionaries!.Require(id));
    }

    public IEnumerable<string> Files(string relativeDirectory, string search)
    {
        string dir = Path.Combine(Romfs, relativeDirectory.Replace('/', Path.DirectorySeparatorChar));
        if (Directory.Exists(dir))
        {
            foreach (string path in Directory.EnumerateFiles(dir, search))
                yield return relativeDirectory.TrimEnd('/') + "/" + Path.GetFileName(path);
        }
        if (_newMaps is null) yield break;
        foreach (string path in _newMaps.Files(relativeDirectory, search)) yield return path;
    }
}

public sealed class ActorPlacement
{
    public string Gyaml { get; init; } = "";
    public ulong Hash { get; init; }
    public string Name { get; init; } = "";
    public string Source { get; init; } = "";
    /// <summary>Its place in its file's <c>Actors</c> list, or -1 for an actor that was not read from one.</summary>
    public int Index { get; init; } = -1;
    public IReadOnlyDictionary<string, object?>? SourceRecord { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double Rx { get; init; }
    public double Ry { get; init; }
    public double Rz { get; init; }
    public double Sx { get; init; } = 1;
    public double Sy { get; init; } = 1;
    public double Sz { get; init; } = 1;
    public bool Draw { get; init; }
    public string SkipReason { get; init; } = "";

    public double[] Matrix() => BindPose.Matrix(X, Y, Z, Rx, Ry, Rz, Sx, Sy, Sz);
}

public static class ActorList
{
    public static List<ActorPlacement> Read(object? document, string source)
    {
        var found = new List<ActorPlacement>();
        if (document is not Dictionary<string, object?> root) return found;
        if (root.GetValueOrDefault("Actors") is not List<object?> actors) return found;
        for (int index = 0; index < actors.Count; index++)
        {
            if (actors[index] is not Dictionary<string, object?> actor) continue;
            string gyaml = Text(actor, "Gyaml");
            var (x, y, z) = Vec(actor, "Translate");
            var (rx, ry, rz) = Vec(actor, "Rotate");
            var scale = Vec(actor, "Scale");
            string skip = SkipReason(gyaml);
            found.Add(new ActorPlacement
            {
                Gyaml = gyaml,
                Hash = Hash(actor),
                Name = Text(actor, "Name"),
                Source = source,
                Index = index,
                SourceRecord = actor,
                X = x, Y = y, Z = z,
                Rx = rx, Ry = ry, Rz = rz,
                Sx = scale == default ? 1 : scale.X,
                Sy = scale == default ? 1 : scale.Y,
                Sz = scale == default ? 1 : scale.Z,
                Draw = skip.Length == 0 && gyaml.Length > 0,
                SkipReason = skip,
            });
        }
        return found;
    }

    public static string Category(string gyaml)
    {
        if (gyaml.Contains("AirWall", StringComparison.Ordinal) || gyaml.StartsWith("BGM", StringComparison.Ordinal) || gyaml.StartsWith("Bgm", StringComparison.Ordinal))
            return "system";
        if (gyaml.StartsWith("Npc_", StringComparison.Ordinal) || gyaml.StartsWith("Shop_", StringComparison.Ordinal)) return "npc";
        if (gyaml.StartsWith("Enemy_", StringComparison.Ordinal)) return "enemy";
        if (gyaml.StartsWith("Animal_", StringComparison.Ordinal)) return "animal";
        if (gyaml.StartsWith("Eft", StringComparison.Ordinal)) return "effect";
        if (gyaml.StartsWith("Land_", StringComparison.Ordinal)) return "land";
        if (gyaml.StartsWith("Area_", StringComparison.Ordinal) || gyaml.StartsWith("Area", StringComparison.Ordinal)) return "area";
        if (gyaml.StartsWith("Obj_", StringComparison.Ordinal) || gyaml.StartsWith("FldObj_", StringComparison.Ordinal)
            || gyaml.StartsWith("Item_", StringComparison.Ordinal) || gyaml.StartsWith("Weapon_", StringComparison.Ordinal)
            || gyaml.StartsWith("Dm_", StringComparison.Ordinal)) return "object";
        if (gyaml.StartsWith("StartPos", StringComparison.Ordinal) || gyaml.StartsWith("Player", StringComparison.Ordinal)
            || gyaml.StartsWith("Sound", StringComparison.Ordinal) || gyaml.StartsWith("AirWall", StringComparison.Ordinal)
            || gyaml.StartsWith("Ground", StringComparison.Ordinal)) return "system";
        if (gyaml.Contains("Anchor", StringComparison.Ordinal) || gyaml.EndsWith("Actor", StringComparison.Ordinal)) return "system";
        return "other";
    }

    public static string SkipReason(string gyaml)
    {
        string category = Category(gyaml);
        if (category is "system" or "area" or "effect") return $"{category} actor is not drawn";
        if (IsCubemapModel(gyaml)) return "cubemap model is not drawn";
        if (IsWheatCard(gyaml)) return "wheat backing card is not drawn";
        if (IsMarker(gyaml)) return "marker is not drawn";
        if (IsVolume(gyaml)) return "volume is not drawn";
        return "";
    }

    /// <summary>
    /// A map's stand-in for its reflection pictures: one crude mesh of the whole map, trees and all, over the real one.
    /// </summary>
    static bool IsCubemapModel(string gyaml) => gyaml.Contains("_CubemapModel_", StringComparison.Ordinal);

    /// <summary>
    /// A dark one-sided card among the wheat, which is foliage (<see cref="FoliageLeaves"/>). By its name it is for the
    /// far view: from near, it is a brown streak on the grass that is gone from its other side.
    /// </summary>
    static bool IsWheatCard(string gyaml) => gyaml == "Land_HrlField_FarWheat";

    /// <summary>Scenery the game places and Forge leaves out of a map, which older maps may still hold.</summary>
    public static bool IsHiddenScenery(string gyaml) => IsCubemapModel(gyaml) || IsWheatCard(gyaml);

    static bool IsMarker(string gyaml)
    {
        if (gyaml.Contains("LookAttention", StringComparison.Ordinal)) return true;
        if (gyaml.StartsWith("ShowToCamera", StringComparison.Ordinal)) return true;
        if (gyaml.Contains("HorseJumpForbid", StringComparison.Ordinal)) return true;
        if (gyaml.Contains("AppearPoint", StringComparison.Ordinal)) return true;
        if (gyaml.Contains("MiniGame_Supporter", StringComparison.Ordinal)) return true;
        if (gyaml.Contains("_Note_", StringComparison.Ordinal)) return true;
        if (gyaml.Contains("airwall", StringComparison.OrdinalIgnoreCase)) return true;
        if (gyaml.Contains("Anchor", StringComparison.OrdinalIgnoreCase)) return true;
        if (gyaml.EndsWith("Actor", StringComparison.Ordinal)) return true;
        if (gyaml.StartsWith("EftLoc_", StringComparison.Ordinal) || gyaml.StartsWith("Loc_", StringComparison.Ordinal)
            || gyaml.StartsWith("Tag_", StringComparison.Ordinal) || gyaml.Contains("Locator", StringComparison.Ordinal))
            return true;
        return false;
    }

    /// <summary>
    /// Areas, fog, and the other region actors. A <c>Land_</c> mesh is not one of these
    /// unless its name is an air wall, which <see cref="IsMarker"/> already caught.
    /// </summary>
    static bool IsVolume(string gyaml)
    {
        if (gyaml.StartsWith("Land_", StringComparison.OrdinalIgnoreCase)) return false;
        string lower = gyaml.ToLowerInvariant();
        foreach (string word in new[] { "area", "volume", "fog", "trigger", "sensor", "collision", "collider" })
            if (lower.Contains(word, StringComparison.Ordinal)) return true;
        return false;
    }

    static string Text(Dictionary<string, object?> actor, string key) =>
        actor.GetValueOrDefault(key) as string ?? "";

    static ulong Hash(Dictionary<string, object?> actor) => actor.GetValueOrDefault("Hash") switch
    {
        BymlU64 value => value.Value,
        long value => unchecked((ulong)value),
        int value => unchecked((uint)value),
        _ => 0,
    };

    static (double X, double Y, double Z) Vec(Dictionary<string, object?> actor, string key)
    {
        if (!actor.TryGetValue(key, out var value) || value is null) return default;
        if (value is List<object?> list && list.Count >= 3)
            return (Num(list[0]), Num(list[1]), Num(list[2]));
        if (value is Dictionary<string, object?> dict)
            return (Num(dict.GetValueOrDefault("X")), Num(dict.GetValueOrDefault("Y")), Num(dict.GetValueOrDefault("Z")));
        return default;
    }

    static double Num(object? value) => value switch
    {
        double number => number,
        float number => number,
        int number => number,
        long number => number,
        BymlF64 number => number.Value,
        _ => 0,
    };
}
