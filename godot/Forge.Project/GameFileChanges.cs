using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's files an export changed as whole files (baked collision, a prefab's water, data no typed patch can say):
/// each becomes a patch of the game's file (<c>romfs/&lt;file&gt;.lspatch</c>, <see cref="LsPatch"/>), from which Longshot
/// makes the same file on the player's PC, so that the mod can be shared. What Longshot has no patch for stays whole,
/// and the export says why (<c>docs/features/export.md</c>, "Whole game files in a mod").
/// </summary>
/// <param name="patches">The build that reads the mod takes patches of files: any that reads <c>mod.toml</c>.</param>
/// <param name="folder">The mod's folder, or null for a package.</param>
public sealed class GameFileChanges(DumpFolder dump, bool patches, string? folder, List<string> warnings)
{
    const string Suffix = ".lspatch";

    /// <summary>What the changed collision files are named for.</summary>
    public const string Collision = "baked collision";

    /// <summary>
    /// How much of a file a patch may hold itself before it is called what it is: a data file Forge writes anew comes out
    /// in another order than the game's, and its patch then holds much of what is in it.
    /// </summary>
    const double Mostly = 0.25;

    readonly Dictionary<string, string> _made = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The files of the mod that Forge made from the game's, by their path in it.</summary>
    public IReadOnlyCollection<string> Made => _made.Keys;

    /// <summary>
    /// The files a mod has, where a patch of a file counts as the file: Forge writes neither beside one of the user's own.
    /// </summary>
    public static HashSet<string> Taken(IEnumerable<string> paths) => paths.SelectMany(path =>
        path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? new[] { path, path[..^Suffix.Length] } : [path])
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Takes note of files made from the game's, which <see cref="Finish"/> turns into patches.</summary>
    /// <param name="why">What they hold that a typed patch cannot say.</param>
    public void Add(IEnumerable<string> paths, string why)
    {
        foreach (string path in paths) _made.TryAdd(path, why);
    }

    /// <summary>The changed copies that go in the mod. One of the user's own files wins over Forge's.</summary>
    /// <param name="taken">The mod's other files.</param>
    public List<(string Path, byte[] Data)> Take(IEnumerable<GameCopy> copies, IEnumerable<string> taken)
    {
        var own = Taken(taken);
        var files = new List<(string Path, byte[] Data)>();
        foreach (var copy in copies.OrderBy(copy => copy.Path, StringComparer.Ordinal))
        {
            if (!own.Add(copy.Path))
            {
                warnings.Add($"{copy.Path}: your mod folder has this file, so {copy.Why} it would hold "
                    + "are not exported.");
                continue;
            }
            files.Add((copy.Path, copy.Data));
            _made.TryAdd(copy.Path, copy.Why);
        }
        return files;
    }

    /// <summary>
    /// Puts a patch in the place of each file Forge made from one of the game's, once nothing changes them any more, and
    /// says which there are and which are still whole.
    /// </summary>
    /// <param name="files">The mod's files, changed in place.</param>
    /// <param name="maps">The new maps' files: the ones an alias serves are patched over it.</param>
    public void Finish(List<(string Path, byte[] Data)> files, NewMapFiles maps)
    {
        var sources = maps.Aliases.ToDictionary(alias => "romfs/" + alias.To, alias => alias.From, StringComparer.Ordinal);
        var previous = Written();
        var patched = new List<string>();
        var whole = new List<string>();
        var full = new List<string>();
        for (int i = 0; i < files.Count; i++)
        {
            var (path, data) = files[i];
            bool told = _made.TryGetValue(path, out string? why);
            if (!told && !maps.Changed.Contains(path)) continue;
            string inside = path["romfs/".Length..];
            string? source = sources.TryGetValue(path, out string? from) ? from
                : dump.NewMapOf(inside) is null && dump.Exists(inside) ? inside : null;
            if (!patches || source is null)
            {
                // (collision says it itself, and a new map that is not to be shared is whole files all of it)
                if (told && why != Collision && dump.NewMapOf(inside) is null) whole.Add($"{path} ({why})");
                Others(path);
                continue;
            }
            if (folder is not null && !previous.Contains(path) && File.Exists(Path.Combine(folder, path)))
            {
                // Longshot reads the whole file of the two.
                warnings.Add($"{Path.Combine(folder, path)} is not a file Forge wrote, so it was left as it is, and the "
                    + "changes Forge has for it are not exported.");
                files.RemoveAt(i--);
                continue;
            }
            byte[] original = path.EndsWith(".zs", StringComparison.Ordinal) ? dump.Read(source) : dump.Stored(source);
            byte[] result = path.EndsWith(".zs", StringComparison.Ordinal)
                ? ZstdFrames.Decompress(data, dump.Dictionaries) : data;
            byte[] patch = LsPatch.Make(original, result);
            files[i] = (path + Suffix, patch);
            if (told) patched.Add($"{path + Suffix} ({why})");
            if (path.Contains("yml", StringComparison.Ordinal) && LsPatch.Added(patch) > result.Length * Mostly) full.Add(path + Suffix);
            Others(path);
        }
        if (patched.Count > 0)
            warnings.Add($"Changed files of the game are in the mod as patches, not as whole files: {string.Join("; ", patched)}. "
                + "Longshot v4.2.0 or later makes each file on the player's PC from their own copy of the game. A patch "
                + "fits only the game version your files are from, and Longshot uses one mod's version of such a file.");
        if (full.Count > 0)
            warnings.Add($"{string.Join(", ", full)}: a large part of the game's file is in this patch, because Forge writes "
                + "it in another order than the game, so do not share this mod.");
        if (whole.Count > 0)
            warnings.Add($"The mod holds changed copies of the game's files for what patches cannot say: "
                + $"{string.Join("; ", whole)}. They are made from your game files, so do not share this mod. Longshot "
                + "uses one mod's copy of a file, and a whole file also replaces the patches of it from mods higher in "
                + "Longshot's list.");
        foreach (var (path, _) in maps.Files.Where(file => file.Path.StartsWith(NewMapExport.TablePatches, StringComparison.Ordinal)))
            Replaced("romfs/" + path[(NewMapExport.Patches.Length + 1)..^".json".Length]);
    }

    /// <summary>What the last export wrote in the mod's folder.</summary>
    HashSet<string> Written()
    {
        string? marker = folder is null ? null : Path.Combine(folder, LongshotPackage.Marker);
        return marker is null || !File.Exists(marker) ? []
            : (JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(marker)) ?? []).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Warns about another mod beside this one that has the same file, or a patch of it.</summary>
    void Others(string path)
    {
        foreach (string other in With(path))
            warnings.Add($"{other} also changes {path}. Only one of the two is used: the one lower in Longshot's list.");
    }

    /// <summary>Warns about another mod that has a file whole which this one only patches.</summary>
    void Replaced(string path)
    {
        foreach (string other in With(path))
            warnings.Add($"{other} has its own {path}, which this mod patches. Put this mod lower in Longshot's list, or "
                + "that file takes the place of the patches.");
    }

    IEnumerable<string> With(string path)
    {
        string? mods = folder is null ? null : Path.GetDirectoryName(folder);
        if (mods is null || !Directory.Exists(mods)) return [];
        return Directory.EnumerateDirectories(mods).Where(other => !other.Equals(folder, StringComparison.OrdinalIgnoreCase)
            && (File.Exists(Path.Combine(other, path)) || File.Exists(Path.Combine(other, path + Suffix))))
            .Select(other => Path.GetFileName(other));
    }
}
