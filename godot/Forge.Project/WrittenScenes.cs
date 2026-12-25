using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>Whether a map's scene files are as Forge wrote them.</summary>
public enum MapSceneState
{
    Unchanged,
    /// <summary>A scene file differs from what Forge last wrote.</summary>
    Changed,
    /// <summary>Forge has no record of a scene file, as in a project made by an earlier Forge.</summary>
    Unknown,
}

/// <summary>
/// What each map scene Forge wrote was, kept beside the manifest in <c>.ocarina/map-scenes.json</c>, so that a build
/// can say which maps the author has changed before it writes them again. Every write of Forge's is announced to
/// <see cref="RunJournal.Writing"/>, which notes the scenes among them here; their hashes are taken when the manifest
/// is saved, by when they are complete. A scene saved by anything else, such as the editor, is never noted.
/// </summary>
public static class WrittenScenes
{
    public const string Record = ".ocarina/map-scenes.json";

    /// <summary>Scenes under a <c>maps</c> folder announced and not yet recorded, as full paths.</summary>
    static readonly HashSet<string> Pending = new(StringComparer.Ordinal);

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Notes that Forge is about to write a file. Only map scenes are kept.</summary>
    internal static void Writing(string full)
    {
        if (Path.GetExtension(full) is not (".scn" or ".tscn")) return;
        if (!full.Contains($"{Path.DirectorySeparatorChar}maps{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            return;
        lock (Pending) Pending.Add(full);
    }

    /// <summary>
    /// Takes back a note, for a file Forge changed that was not as it had written it: it stays the author's.
    /// </summary>
    internal static void NotForges(string path)
    {
        lock (Pending) Pending.Remove(Path.GetFullPath(path));
    }

    /// <summary>
    /// Drops the notes of a project, as a run starts or is undone: a note left by a write that failed must not record
    /// a file as it is by now.
    /// </summary>
    internal static void Forget(string projectDir) => Take(projectDir);

    /// <summary>Records the noted scenes of a project as they are now.</summary>
    internal static void Keep(string projectDir)
    {
        var written = Take(projectDir).Where(File.Exists).ToList();
        if (written.Count == 0) return;
        var record = Read(projectDir);
        foreach (string file in written)
            record["res://" + Path.GetRelativePath(Path.GetFullPath(projectDir), file).Replace('\\', '/')] = Hash(file);
        string path = ProjectPaths.Disk(projectDir, Record);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        RunJournal.Writing(path);
        File.WriteAllText(path, JsonSerializer.Serialize(record, Json) + "\n");
    }

    static List<string> Take(string projectDir)
    {
        string maps = Path.Combine(Path.GetFullPath(projectDir), "maps") + Path.DirectorySeparatorChar;
        lock (Pending)
        {
            var taken = Pending.Where(file => file.StartsWith(maps, StringComparison.Ordinal)).ToList();
            Pending.ExceptWith(taken);
            return taken;
        }
    }

    static SortedDictionary<string, string> Read(string projectDir)
    {
        var record = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string path = ProjectPaths.Disk(projectDir, Record);
        if (!File.Exists(path)) return record;
        try
        {
            foreach (var (scene, hash) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [])
                record[scene] = hash;
        }
        // A record that cannot be read is no record: every map then may have changes.
        catch (JsonException) { }
        return record;
    }

    static readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Hash)> Hashes = new(StringComparer.Ordinal);

    /// <summary>A file's hash, kept while the file stays as it is: the dock asks again at each click.</summary>
    static string KnownHash(string file)
    {
        var info = new FileInfo(file);
        if (Hashes.TryGetValue(file, out var known) && known.Length == info.Length && known.Written == info.LastWriteTimeUtc)
            return known.Hash;
        string hash = Hash(file);
        Hashes[file] = (info.Length, info.LastWriteTimeUtc, hash);
        return hash;
    }

    static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>Whether this file is byte for byte what Forge last wrote there.</summary>
    internal static bool AsWritten(string projectDir, string resPath)
    {
        string disk = ProjectPaths.Disk(projectDir, resPath);
        return File.Exists(disk) && Read(projectDir).TryGetValue(resPath, out var hash) && hash == Hash(disk);
    }

    /// <summary>The maps the project's manifest holds.</summary>
    public static IReadOnlyList<MapPaths> Maps(string projectDir) =>
        (Manifest(projectDir)?.Files ?? [])
            .Where(pair => pair.Value.Kind == "map" && pair.Key.EndsWith(".tscn", StringComparison.Ordinal))
            .Select(pair => pair.Key.Split('/'))
            .Select(parts => new MapPaths(Path.GetFileNameWithoutExtension(parts[^1]), parts[^2]))
            .OrderBy(map => map.Name, StringComparer.Ordinal).ThenBy(map => map.Age, StringComparer.Ordinal)
            .ToList();

    /// <summary>The project's maps that an older Forge wrote, which the next build or reimport writes again.</summary>
    public static IReadOnlyList<MapPaths> Outdated(string projectDir) => Manifest(projectDir) is { } manifest
        ? [.. Maps(projectDir).Where(map => ProjectUpdate.Outdated(manifest, map))] : [];

    static ManifestDocument? Manifest(string projectDir)
    {
        try { return ManifestStore.Load(projectDir); }
        // The build itself says what is wrong with it.
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// The state of a map's scenes: its own, and the actor scenes its ages share. One changed file makes the map
    /// changed; otherwise one without a record makes it unknown.
    /// </summary>
    /// <param name="unsaved">Scenes with changes the editor has not saved yet.</param>
    public static MapSceneState State(string projectDir, MapPaths map, IReadOnlyCollection<string>? unsaved = null)
    {
        var record = Read(projectDir);
        var scenes = new List<string> { map.Scene, map.Actors, map.Navigation, map.Foliage };
        string shared = map.SharedActors("_")[..^"/_.scn".Length];
        string folder = ProjectPaths.Disk(projectDir, shared);
        if (Directory.Exists(folder))
            scenes.AddRange(Directory.EnumerateFiles(folder, "*.scn").Select(file => $"{shared}/{Path.GetFileName(file)}"));
        var state = MapSceneState.Unchanged;
        foreach (string scene in scenes)
        {
            if (unsaved?.Contains(scene) == true) return MapSceneState.Changed;
            string disk = ProjectPaths.Disk(projectDir, scene);
            if (!File.Exists(disk)) continue;
            if (!record.TryGetValue(scene, out var hash)) state = MapSceneState.Unknown;
            else
            {
                try { if (hash != KnownHash(disk)) return MapSceneState.Changed; }
                // A file held by another program: nothing says it is as Forge wrote it.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { state = MapSceneState.Unknown; }
            }
        }
        return state;
    }

    /// <summary>
    /// What to tell the author before a run that writes <paramref name="certain"/> again, and any other map of the
    /// project whose game files differ, which only the run finds out. No lines when every map is as Forge wrote it.
    /// </summary>
    public static IReadOnlyList<string> Warnings(string projectDir, IReadOnlyList<MapPaths> certain,
        IReadOnlyCollection<string>? unsaved = null) =>
        new[]
        {
            Warning(projectDir, certain, unsaved: unsaved),
            Warning(projectDir, Maps(projectDir).Except(certain), certain: false, unsaved: unsaved),
        }.Where(line => line.Length > 0).ToList();

    /// <summary>
    /// What to tell the author before these maps are written again: those with their changes, by name, and what
    /// happens to the changes. Empty when every map is as Forge wrote it.
    /// </summary>
    /// <param name="certain">Whether the maps will be written again, or only may be.</param>
    public static string Warning(string projectDir, IEnumerable<MapPaths> maps, bool certain = true,
        Func<MapPaths, string>? name = null, IReadOnlyCollection<string>? unsaved = null)
    {
        name ??= map => $"{map.Name} ({map.Age})";
        var states = maps.Select(map => (Map: map, State: State(projectDir, map, unsaved))).ToList();
        var changed = states.Where(item => item.State == MapSceneState.Changed).Select(item => name(item.Map)).ToList();
        var unknown = states.Where(item => item.State == MapSceneState.Unknown).Select(item => name(item.Map)).ToList();
        if (changed.Count + unknown.Count == 0) return "";
        var said = new List<string>();
        if (changed.Count > 0)
            said.Add($"You have changed {changed.Count} of these maps since Forge wrote {Them(changed)}: "
                + $"{string.Join(", ", changed)}.");
        if (unknown.Count > 0)
            said.Add($"{unknown.Count} {(changed.Count > 0 ? "more" : "of these maps")} may have your changes: "
                + $"{string.Join(", ", unknown)}. Forge has no record of how it wrote {Them(unknown)}.");
        const string lost = "oved, added and changed actors are not carried over, only placed prefabs.";
        said.Add(certain ? "M" + lost : "If this build writes a map again, m" + lost);
        said.Add($"Copies go to {Backups.Folder}/.");
        return string.Join(" ", said);

        static string Them(List<string> names) => names.Count == 1 ? "it" : "them";
    }
}
