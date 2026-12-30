using System.Collections.Concurrent;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's long sounds: what each is like, and the archives the game reads that from
/// (<c>docs/formats/sounds.md</c>, "The archives"). The archives are gone through once a session, on all processors.
/// </summary>
public static class GameStreams
{
    static readonly ConcurrentDictionary<string, Lazy<IReadOnlyDictionary<string, List<(string Archive, SoundArchive.Entry Entry)>>>> s_archives = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The archives with a copy of a sound's header, by the sound's name. An archive that cannot be read has none.</summary>
    public static IReadOnlyDictionary<string, List<(string Archive, SoundArchive.Entry Entry)>> Archives(DumpFolder dump) =>
        s_archives.GetOrAdd(dump.Romfs, _ => new(() => Read(dump))).Value;

    static IReadOnlyDictionary<string, List<(string Archive, SoundArchive.Entry Entry)>> Read(DumpFolder dump)
    {
        var found = new ConcurrentBag<(string Archive, SoundArchive.Entry Entry)>();
        Parallel.ForEach(dump.Files("Sound/Resource", "*.bars*"), path =>
        {
            // (not through a dump that keeps what it reads: together they are large)
            try { foreach (var entry in new SoundArchive(ZstdFrames.Decompress(dump.Stored(path), dump.Dictionaries)).Entries) found.Add((path, entry)); }
            catch (Exception ex) when (ex is ImportException or IOException) { }
        });
        return found.GroupBy(item => item.Entry.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.Archive, StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
    }

    /// <summary>What one is like, from its first bytes. Null when the game has none of that name, or it cannot be read.</summary>
    public static StreamFile.Header? Header(DumpFolder dump, string stream)
    {
        // (a name, not a way out of the folder; and by its exact name, as Longshot goes by)
        if (stream.Length == 0 || stream.AsSpan().IndexOfAny('/', '\\', '.') >= 0) return null;
        try
        {
            using var file = File.OpenRead(Path.Combine(dump.Romfs, "Sound", "Resource", "Stream", stream + ".bwav"));
            var start = new byte[Math.Min(StreamFile.HeaderBytes, file.Length)];
            file.ReadExactly(start);
            return StreamFile.Read(start);
        }
        catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Why a sound of the author's cannot be put in the place of one, or null when it can.</summary>
    public static string? NotReplaced(DumpFolder dump, string stream)
    {
        if (Header(dump, stream) is not { } header)
            return dump.Exists(StreamFile.PathOf(stream)) ? "Forge cannot read the game's file of it" : "the game has no long sound of that name";
        if (header.NotReplaced is { } why) return why;
        if (!Archives(dump).TryGetValue(stream, out var copies)) return "Forge does not find where the game keeps what it knows of it";
        // An archive that holds another sound under this name plays that one, whatever is in the file.
        return copies.Any(copy => copy.Entry.Crc != header.Crc) ? "the game plays it from another file, together with its short sounds" : null;
    }
}
