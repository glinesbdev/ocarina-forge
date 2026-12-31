using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A sound of the author's in the place of one of the game's.</summary>
/// <param name="Stream">The game's, by its file: <c>BGM_House</c>.</param>
/// <param name="Source">The author's, as it is said to them: <c>res://music/mine.ogg</c>, or <c>mod/music/BGM_House.ogg</c>.</param>
/// <param name="File">Its file.</param>
/// <param name="Chosen">It was chosen in the editor, and Godot imports it. Else it is a file of <c>mod/music</c>, which Godot does not see.</param>
public sealed record OwnPiece(string Stream, string Source, string File, bool Chosen);

/// <summary>
/// The sounds of the author's in place of the game's music and other long sounds. Which goes where is the whole project's
/// choice, not one map's, as the game plays one piece in several places. It is kept in <c>mod/.music/main.json</c>, with
/// the maps (<see cref="MapSounds"/>) and the game's actors (<see cref="ActorSounds"/>) that sound like another one.
/// <para>
/// The game's kind of sound takes a while to make, so it is kept in <c>.ocarina/music</c>, which git leaves out, by what it
/// is made from: a second export makes nothing. Only the add-on can make one (<c>MusicMaker</c>), since Godot reads the
/// author's file.
/// </para>
/// </summary>
public static class OwnMusic
{
    public const string Folder = ".music", FileName = "main.json", Shown = ModOverlay.Folder + "/" + Folder + "/" + FileName;
    public const int Format = 1;

    /// <summary>Goes up when a sound would be made otherwise than before.</summary>
    const int Maker = 1;

    /// <summary>What Godot imports as a sound.</summary>
    public static readonly string[] Kinds = [".ogg", ".wav", ".mp3"];

    static readonly JsonSerializerOptions Json = new()
        { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="Music">The author's sounds (<c>res://</c>), each by the game's it is played in place of.</param>
    /// <param name="Maps">The game's map that each of these sounds like.</param>
    /// <param name="Actors">What each of these actors of the game's sounds like.</param>
    sealed record Kept(int Format, SortedDictionary<string, string>? Music, SortedDictionary<string, string>? Maps, SortedDictionary<string, ActorSound>? Actors = null);

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);

    public static bool IsSound(string path) => Kinds.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>What was chosen in the editor: the author's sound (<c>res://</c>) by the game's.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static SortedDictionary<string, string> Choices(string projectDir) => Read(projectDir).Music;

    /// <summary>The maps that sound like another one of the game's, and which.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static SortedDictionary<string, string> Maps(string projectDir) => Read(projectDir).Maps;

    /// <summary>The game's actors that sound like another one.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static SortedDictionary<string, ActorSound> Actors(string projectDir) => Read(projectDir).Actors;

    static (SortedDictionary<string, string> Music, SortedDictionary<string, string> Maps, SortedDictionary<string, ActorSound> Actors) Read(string projectDir)
    {
        string file = Path(projectDir);
        if (!System.IO.File.Exists(file)) return (new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        Kept? kept;
        try { kept = JsonSerializer.Deserialize<Kept>(System.IO.File.ReadAllText(file), Json); }
        catch (Exception ex) when (ex is JsonException or IOException) { throw new InvalidOperationException($"{Shown} could not be read: {ex.Message}"); }
        if (kept is null or { Music: null, Maps: null, Actors: null } || kept.Music?.Values.Any(source => source?.StartsWith("res://", StringComparison.Ordinal) != true) == true || kept.Maps?.Values.Any(map => map is null) == true
            || kept.Actors?.Values.Any(sound => sound?.Like is null) == true)
            throw new InvalidOperationException($"{Shown} is not a list of music.");
        if (kept.Format > Format) throw new InvalidOperationException($"{Shown} was written by a newer Forge (format {kept.Format}).");
        return (new(kept.Music ?? [], StringComparer.Ordinal), new(kept.Maps ?? [], StringComparer.Ordinal), new(kept.Actors ?? [], StringComparer.Ordinal));
    }

    /// <summary>Puts a sound in the place of one of the game's, or gives the game's back.</summary>
    /// <param name="source">The author's, as <c>res://</c>, or null.</param>
    public static void Put(string projectDir, string stream, string? source)
    {
        var (music, maps, actors) = Read(projectDir);
        if (Set(music, stream, source)) Write(projectDir, music, maps, actors);
    }

    /// <summary>Has a map sound like another one of the game's, or as it does in the game.</summary>
    /// <param name="like">The other map, or null.</param>
    public static void SoundLike(string projectDir, string map, string? like)
    {
        var (music, maps, actors) = Read(projectDir);
        if (Set(maps, map, like)) Write(projectDir, music, maps, actors);
    }

    /// <summary>Has an actor of the game's sound like another one, or as it does in the game.</summary>
    /// <param name="not">Actors that have nothing said of them any more: those with the same sounds as this one, which one choice is for.</param>
    public static void SoundLike(string projectDir, string actor, ActorSound? sound, IEnumerable<string> not)
    {
        var (music, maps, actors) = Read(projectDir);
        bool changed = not.Where(other => other != actor).ToList().Select(other => Set(actors, other, null)).ToList().Contains(true);
        if (Set(actors, actor, sound) || changed) Write(projectDir, music, maps, actors);
    }

    static bool Set<T>(SortedDictionary<string, T> list, string name, T? value) where T : class
    {
        if (value is null) return list.Remove(name);
        if (value.Equals(list.GetValueOrDefault(name))) return false;
        list[name] = value;
        return true;
    }

    static void Write(string projectDir, SortedDictionary<string, string> music, SortedDictionary<string, string> maps, SortedDictionary<string, ActorSound> actors)
    {
        string file = Path(projectDir);
        RunJournal.Writing(file);
        if (music.Count + maps.Count + actors.Count == 0) { System.IO.File.Delete(file); return; }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllText(file, JsonSerializer.Serialize(new Kept(Format, music, maps.Count == 0 ? null : maps, actors.Count == 0 ? null : actors), Json).ReplaceLineEndings("\n") + "\n");
    }

    /// <summary>What was chosen, and the files of <c>mod/music</c>, which are each named for the game's. One of the game's has one of the author's.</summary>
    /// <param name="warnings">Is told what of it is not used.</param>
    public static List<OwnPiece> All(string projectDir, ICollection<string>? warnings = null)
    {
        SortedDictionary<string, string> chosen;
        try { chosen = Choices(projectDir); }
        catch (InvalidOperationException ex)
        {
            warnings?.Add(ex.Message + " The game's music is not replaced by what was chosen there.");
            chosen = [];
        }
        var pieces = chosen.Select(pair => new OwnPiece(pair.Key, pair.Value, Disk(projectDir, pair.Value), true)).ToList();
        foreach (string file in Files(projectDir))
        {
            var piece = new OwnPiece(System.IO.Path.GetFileNameWithoutExtension(file), $"{ModOverlay.Folder}/{MusicPart.Folder}/{System.IO.Path.GetFileName(file)}", file, false);
            if (!IsSound(file)) continue;
            if (pieces.Find(other => other.Stream == piece.Stream) is { } other)
                warnings?.Add($"{piece.Source}: not used, because {other.Source} is played in place of {piece.Stream}.");
            else pieces.Add(piece);
        }
        return pieces;
    }

    public static string Disk(string projectDir, string source) =>
        System.IO.Path.Combine(projectDir, source.StartsWith("res://", StringComparison.Ordinal) ? source["res://".Length..] : source);

    /// <summary>The files directly in <c>mod/music</c>, in the order of their names.</summary>
    internal static IEnumerable<string> Files(string projectDir)
    {
        // (by its exact name, as ModOverlay goes by: Windows would take Music for it)
        var root = new DirectoryInfo(ModOverlay.Path(projectDir));
        var folder = root.Exists ? root.EnumerateDirectories().FirstOrDefault(found => found.Name == MusicPart.Folder) : null;
        return folder is null ? [] : folder.EnumerateFiles().Select(file => file.FullName)
            .Where(file => !ModFiles.IsSideFile(System.IO.Path.GetFileName(file))).Order(StringComparer.Ordinal);
    }

    // ---- what is made of them ----

    static string Cache(string projectDir) => System.IO.Path.Combine(projectDir, ".ocarina", "music");

    /// <summary>
    /// Where the game's kind of sound made of one is kept. The name says what it is made from: what Godot imported of the
    /// author's file, which has the loop of the Import tab in it, and how many channels it gets. Null when there is none.
    /// </summary>
    /// <param name="round">Whether the game's goes round: a file of <c>mod/music</c>, which has no Import tab, then does too.</param>
    public static string? Made(string projectDir, OwnPiece piece, int channels, bool round = false)
    {
        string? from = piece.Chosen ? Imported(projectDir, piece.File) : piece.File;
        if (from is null || !System.IO.File.Exists(from)) return null;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var file = System.IO.File.OpenRead(from)) hash.AppendData(SHA256.HashData(file));
            hash.AppendData(Encoding.UTF8.GetBytes($"{System.IO.Path.GetExtension(from).ToLowerInvariant()}\n{channels}\n{Maker}{(round && !piece.Chosen ? "\nround" : "")}"));
            return System.IO.Path.Combine(Cache(projectDir), Convert.ToHexString(hash.GetHashAndReset())[..32].ToLowerInvariant() + ".bwav");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>What Godot made of a file when it imported it, or null when it did not.</summary>
    static string? Imported(string projectDir, string file)
    {
        string import = file + ".import";
        if (!System.IO.File.Exists(file) || !System.IO.File.Exists(import)) return null;
        var found = Regex.Match(System.IO.File.ReadAllText(import), @"^path=""res://([^""\r\n]+)""", RegexOptions.Multiline);
        return found.Success ? System.IO.Path.Combine(projectDir, found.Groups[1].Value) : null;
    }

    /// <summary>Makes one and keeps it (<see cref="Made"/>).</summary>
    public static void Make(string path, OwnSound sound, int channels, CancellationToken stop = default)
    {
        var (samples, loop) = sound.Fit(channels, stop);
        Keep(path, StreamFile.Make(samples, loop, stop));
    }

    /// <summary>Keeps what was made of one.</summary>
    public static void Keep(string path, byte[] data)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        // Whole or not at all, also when the editor and an export make the same one at once.
        string half = $"{path}.{Guid.NewGuid():N}.half";
        System.IO.File.WriteAllBytes(half, data);
        System.IO.File.Move(half, path, overwrite: true);
        System.IO.File.Delete(Why(path));
    }

    /// <summary>Where it says why one could not be made.</summary>
    internal static string Why(string path) => System.IO.Path.ChangeExtension(path, ".txt");

    /// <summary>Keeps why one could not be made, for the export to say.</summary>
    public static void Failed(string path, string why)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(Why(path), why);
    }

    public static string WhyNotMade(string path) => System.IO.File.Exists(Why(path)) ? System.IO.File.ReadAllText(Why(path)).Trim() : "it was not read";

    /// <summary>Forgets what was made of sounds the project no longer uses.</summary>
    /// <param name="used">What is still used (<see cref="Made"/>).</param>
    public static void Tidy(string projectDir, IEnumerable<string> used)
    {
        string folder = Cache(projectDir);
        if (!Directory.Exists(folder)) return;
        var keep = used.SelectMany(path => new[] { path, Why(path) }).Select(System.IO.Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder).Where(file => !keep.Contains(System.IO.Path.GetFileName(file))).ToList())
            try { System.IO.File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ---- when its files are renamed or deleted in the FileSystem dock ----

    /// <param name="files">Where each file was and is now, below the project's folder.</param>
    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        if (!System.IO.File.Exists(Path(projectDir))) return;
        SortedDictionary<string, string> music, maps;
        SortedDictionary<string, ActorSound> actors;
        try { (music, maps, actors) = Read(projectDir); }
        catch (InvalidOperationException) { return; }
        var to = files.ToDictionary(file => "res://" + file.From, file => "res://" + file.To, StringComparer.Ordinal);
        var moved = music.Where(pair => to.ContainsKey(pair.Value)).ToList();
        if (moved.Count == 0) return;
        foreach (var (stream, source) in moved) music[stream] = to[source];
        Write(projectDir, music, maps, actors);
        outcome.Done.Add($"What is played in place of {string.Join(", ", moved.Select(pair => pair.Key))} follows the new name.");
    }

    /// <summary>Whether a sound in a folder (<c>res://</c>, with a <c>/</c> at its end) is played in place of one of the game's.</summary>
    public static bool Uses(string projectDir, string folder)
    {
        try { return System.IO.File.Exists(Path(projectDir)) && Choices(projectDir).Values.Any(source => source.StartsWith(folder, StringComparison.Ordinal)); }
        catch (InvalidOperationException) { return false; }
    }

    /// <param name="gone">The files, and the folders with a <c>/</c> at their end, below the project's folder.</param>
    internal static void Deleted(string projectDir, IReadOnlyList<string> gone, ModFileOutcome outcome)
    {
        if (!System.IO.File.Exists(Path(projectDir))) return;
        try
        {
            foreach (var (stream, source) in Choices(projectDir))
            {
                string path = source["res://".Length..];
                if (gone.Contains(path) || gone.Any(folder => folder.EndsWith('/') && path.StartsWith(folder, StringComparison.Ordinal)))
                    outcome.Add($"It was played in place of the game's {stream}. The game's own is played there now, until you choose another.", path);
            }
        }
        catch (InvalidOperationException) { }
    }
}
