using System.Buffers.Binary;
using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Young Link on ice. Only the grown-up walks on ice in the game, and only he has the clips for it: the child's command file asks for them
/// too, finds none, and he stands stiff and hops. A mod that puts ice under him gives those of its clip nodes his own plain steps instead.
/// Seen in the game (2027-01-01) in a copy of the Ice Cavern; <c>docs/formats/animations.md</c>, "Young Link on ice".
/// </summary>
public static class IceSteps
{
    public const string File = "AS/Player_Child.root.asb.zs";

    /// <summary>The collision materials of ice: what every block, icicle and frozen pool of the game is made of, and the trodden ice between.</summary>
    static readonly uint[] Ice = [0x0F, 0x2D];

    /// <summary>A clip node's kind, and where a command file says how many nodes it has, where they are and where its names are.</summary>
    const int Clip = 3, CountAt = 0x14, NodesAt = 0x18, NamesAt = 0x3C, NodeSize = 0x24;

    static readonly Dictionary<(string Dump, string File), int> Counted = [];

    /// <summary>The changed command file, when the mod puts ice where the child can come, or null.</summary>
    /// <param name="grown">The collision files the mod changes, by their path in it.</param>
    public static GameCopy? Take(DumpFolder dump, bool newMaps, IEnumerable<(string Path, byte[] Data)> grown, ICollection<string> warnings)
    {
        string? where = Where(dump, newMaps, grown);
        if (where is null) return null;
        try
        {
            var (data, changed) = Changed(dump);
            if (changed == 0) return null;
            warnings.Add($"{where} has ice to walk on, and young Link has no steps for ice: the mod gives him his plain ones there.");
            return new GameCopy("romfs/" + File, dump.Pack(File, data), "young Link's steps on ice");
        }
        catch (Exception ex) when (ex is ImportException or IOException or ArgumentException or IndexOutOfRangeException)
        {
            warnings.Add($"{where} has ice to walk on. Young Link has no steps for ice and slides along stiffly there, as Forge cannot change his command file ({ex.Message}).");
            return null;
        }
    }

    /// <summary>A map in which the mod puts ice under the child, or null. What only the grown-up can enter is left out.</summary>
    static string? Where(DumpFolder dump, bool newMaps, IEnumerable<(string Path, byte[] Data)> grown)
    {
        if (newMaps)
            foreach (var map in dump.NewMaps.Where(map => !map.Name.EndsWith("_Adult", StringComparison.Ordinal)))
                if (dump.NewMapBanks(map).SelectMany(bank => BakedCollision.Files(dump, bank)).Distinct(StringComparer.Ordinal).Any(file => Of(dump, file) > 0))
                    return map.Name;
        foreach (var (path, data) in grown.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            string inside = path["romfs/".Length..], name = Path.GetFileName(inside);
            if (name.Contains("_Adult", StringComparison.Ordinal)) continue;
            if (Count(ZstdFrames.Decompress(data, dump.Dictionaries)) > (dump.Exists(inside) ? Of(dump, inside) : 0)) return name.Split('.')[0];
        }
        return null;
    }

    static int Of(DumpFolder dump, string file)
    {
        // (a new map's file is one of the game's, whose count stands for both)
        string source = dump.NewMapSourceOf(file)?.Source ?? file;
        lock (Counted)
            if (Counted.TryGetValue((dump.Root, source), out int known)) return known;
        int count = Count(dump.Read(file));
        lock (Counted) return Counted[(dump.Root, source)] = count;
    }

    /// <summary>How many of a collision file's material entries are ice (<c>docs/formats/collision.md</c>, "Static compound bakes").</summary>
    public static int Count(byte[] data)
    {
        const int Counts = 0xC510, Materials = 0x20;
        if (data.Length < Counts + 0x20 || !data.AsSpan(0, 5).SequenceEqual("Phive"u8)) return 0;
        long at = U32(data, Materials), entries = U32(data, Counts + 6 * 4);
        if (at + entries * 0x10 > data.Length) return 0;
        int found = 0;
        for (long i = 0; i < entries; i++) if (Ice.Contains(U32(data, (int)(at + i * 0x10)))) found++;
        return found;
    }

    /// <summary>His command file with plain steps for those on ice, and how many nodes that changed.</summary>
    public static (byte[] Data, int Changed) Changed(DumpFolder dump)
    {
        var has = dump.Files("Model", "Player_Child_*_Animation.anim.bfres*").Select(path => Path.GetFileName(path).Split('.')[0])
            .SelectMany(file => ClipNames.Of(dump, file)).Select(clip => clip.Name).ToHashSet(StringComparer.Ordinal);
        if (has.Count == 0) throw new ImportException("the dump has none of his clips");
        return Changed(dump.Read(File), has);
    }

    /// <param name="has">The clips he has.</param>
    public static (byte[] Data, int Changed) Changed(byte[] file, IReadOnlySet<string> has)
    {
        if (file.Length < 0x40 || !file.AsSpan(0, 4).SequenceEqual("ASB "u8)) throw new ImportException("not an animation command file");
        int nodes = checked((int)U32(file, CountAt)), first = checked((int)U32(file, NodesAt)), names = checked((int)U32(file, NamesAt));
        var clips = new List<(int At, string Name)>();
        for (int i = 0; i < nodes; i++)
        {
            int node = first + i * NodeSize;
            if (BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(node)) != Clip) continue;
            int at = checked((int)U32(file, node + 8)) + 4, text = names + checked((int)U32(file, at));
            clips.Add((at, Encoding.UTF8.GetString(file, text, Array.IndexOf(file, (byte)0, text) - text)));
        }
        var offsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var (at, name) in clips) offsets.TryAdd(name, U32(file, at));
        byte[] result = [.. file];
        int changed = 0;
        foreach (var (at, name) in clips)
        {
            if (has.Contains(name) || Plain(name).FirstOrDefault(plain => has.Contains(plain) && offsets.ContainsKey(plain)) is not { } plain) continue;
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(at), offsets[plain]);
            changed++;
        }
        return (result, changed);
    }

    /// <summary>
    /// What his plain step for one on ice may be called, the likeliest first: the same without the ice, its foot said in full
    /// (<c>_L</c>, <c>_FootL</c>), and the bare walk or run.
    /// </summary>
    static IEnumerable<string> Plain(string name)
    {
        int ice = name.IndexOf("_Ice", StringComparison.Ordinal);
        if (ice < 0 || !name.StartsWith("Move_", StringComparison.Ordinal) || (name.Length > ice + 4 && name[ice + 4] != '_')) yield break;
        string rest = name[(ice + 4)..], step = name[..ice];
        if (step.EndsWith("_To", StringComparison.Ordinal)) step = step[..^3];
        yield return step + rest;
        rest = rest.Replace("_Ed_F_", "_Ed_", StringComparison.Ordinal);
        yield return step + rest;
        if (rest.EndsWith("_To_Caution", StringComparison.Ordinal)) rest = rest[..^"_To_Caution".Length] + "_L";
        if (rest.EndsWith("_L", StringComparison.Ordinal) || rest.EndsWith("_R", StringComparison.Ordinal)) yield return $"{step}{rest[..^1]}Foot{rest[^1]}";
        yield return step;
    }

    static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));
}
