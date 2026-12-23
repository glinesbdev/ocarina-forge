using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ZstdSharp;

namespace OcarinaForge.Project;

/// <summary>
/// Tells Godot's editor about the files a build wrote, so that its next start does not read them. The editor keeps a
/// line for each file of the project and reads a file again, four times over and one file at a time, when its line is
/// missing or has another time. After a build that is every file: minutes of "Scanning Files".
/// <para>
/// The format is Godot 4.7.2's (<c>EditorFileSystem::_scan_filesystem</c>), the version Forge asks for. Another version
/// has a file of another name and scans as it always did. A file this does not fully understand gets no line, and the
/// editor reads it itself.
/// </para>
/// </summary>
public static partial class EditorScanCache
{
    public const string Cache = ".godot/editor/filesystem_cache10";
    /// <summary>Which scenes add global groups. Without it the editor reads every scene to find out.</summary>
    public const string SceneGroups = ".godot/scene_groups_cache.cfg";

    /// <summary>
    /// <see cref="Fill"/> for everything the project's manifest lists. The editor opens without it too, only slower, so
    /// it never fails a build.
    /// </summary>
    public static void Note(string projectDir, Action<string> report)
    {
        try
        {
            int files = Fill(projectDir, ManifestStore.Load(projectDir)?.Files.Keys ?? Enumerable.Empty<string>());
            report($"{files} new files noted for the Godot editor");
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            report($"The Godot editor will read the new files itself, which takes longer: {exc.Message}");
        }
    }

    /// <summary>
    /// Adds a line for each generated file the editor would otherwise read. Lines that still hold, and those of other
    /// files, stay as they are.
    /// </summary>
    /// <returns>How many lines were added or replaced.</returns>
    public static int Fill(string projectDir, IEnumerable<string> resPaths)
    {
        string cache = ProjectPaths.Disk(projectDir, Cache);
        bool first = !File.Exists(cache);
        var (settings, folders) = first ? ("", []) : Read(cache);
        // Whether a binary scene adds groups is not looked into here, so those are left to the editor. There are few.
        var wanted = resPaths.Where(path => Path.GetExtension(path) is ".tscn" or ".tres" or ".res")
            .Distinct(StringComparer.Ordinal).ToList();
        var lines = new string?[wanted.Count];
        Parallel.For(0, wanted.Count, i =>
        {
            var file = new FileInfo(ProjectPaths.Disk(projectDir, wanted[i]));
            if (!file.Exists) return;
            long time = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds();
            var (folder, name) = Split(wanted[i]);
            if (folders.TryGetValue(folder, out var known) && known.TryGetValue(name, out string? line)
                && Time(line) == time) return;
            if (Describe(file.FullName) is not { } found) return;
            lines[i] = $"{name}::{found.Type}::{found.Uid}::{time}::0::1::::<><><>0<>0<><>::{string.Join("<>", found.Needs)}";
        });
        int added = 0;
        for (int i = 0; i < wanted.Count; i++)
        {
            if (lines[i] is not { } line) continue;
            var (folder, name) = Split(wanted[i]);
            if (!folders.TryGetValue(folder, out var files)) folders.Add(folder, files = new(StringComparer.Ordinal));
            files[name] = line;
            added++;
        }
        if (added == 0) return 0;

        var text = new StringBuilder(settings).Append('\n');
        foreach (var (folder, files) in folders)
        {
            // The editor does not read a folder's time back.
            text.Append("::").Append(folder).Append("::0\n");
            foreach (string line in files.Values) text.Append(line).Append('\n');
        }
        RunJournal.Writing(cache);
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        string staged = cache + ".forge";
        File.WriteAllText(staged, text.ToString());
        File.Move(staged, cache, overwrite: true);
        // The scenes described here add no groups, and the editor reads every scene that has no line. That covers them
        // all only when there were no lines before.
        string groups = ProjectPaths.Disk(projectDir, SceneGroups);
        if (first && !File.Exists(groups))
        {
            RunJournal.Writing(groups);
            File.WriteAllText(groups, "");
        }
        return added;
    }

    static (string Settings, Dictionary<string, Dictionary<string, string>> Folders) Read(string cache)
    {
        var folders = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        string? settings = null;
        Dictionary<string, string>? files = null;
        foreach (string line in File.ReadLines(cache))
        {
            if (settings is null) settings = line;
            else if (line.StartsWith("::", StringComparison.Ordinal))
            {
                string folder = line.Split("::")[1];
                if (!folders.TryGetValue(folder, out files)) folders.Add(folder, files = new(StringComparer.Ordinal));
            }
            else if (files is not null && line.IndexOf("::", StringComparison.Ordinal) is > 0 and int end)
                files[line[..end]] = line;
        }
        return (settings ?? "", folders);
    }

    static (string Folder, string Name) Split(string resPath)
    {
        int cut = resPath.LastIndexOf('/') + 1;
        return (resPath[..cut], resPath[cut..]);
    }

    static long? Time(string line) =>
        line.Split("::", 5) is { Length: 5 } parts && long.TryParse(parts[3], CultureInfo.InvariantCulture, out long time)
            ? time : null;

    internal sealed record Description(string Type, long Uid, IReadOnlyList<string> Needs);

    /// <summary>What the editor would find in a scene or resource, or null when that is not certain.</summary>
    internal static Description? Describe(string file)
    {
        try
        {
            return Path.GetExtension(file) is ".tscn" or ".tres" ? DescribeText(File.ReadAllText(file)) : DescribeBinary(file);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or ZstdException
            or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    static Description? DescribeText(string text)
    {
        if (Header().Match(text) is not { Success: true } header) return null;
        string type = header.Groups["type"].Success ? header.Groups["type"].Value : "PackedScene";
        if (text.Contains(" groups=[", StringComparison.Ordinal)) return null;
        var needs = new List<string>();
        int at = header.Length;
        while (true)
        {
            while (at < text.Length && text[at] is '\n' or '\r') at++;
            if (string.CompareOrdinal(text, at, "[ext_resource ", 0, 14) != 0) break;
            var need = Need().Match(text, at);
            if (!need.Success) return null;
            needs.Add(need.Groups["path"].Value);
            at += need.Length;
        }
        return new Description(type, -1, needs);
    }

    // As Forge writes them. A file the editor has saved has a uid, or more fields, and does not match.
    [GeneratedRegex("""\A\[(?:gd_scene|gd_resource type="(?<type>\w+)")(?: load_steps=\d+)? format=[34]\]\r?\n""")]
    private static partial Regex Header();

    [GeneratedRegex("""\G\[ext_resource type="\w+" path="(?<path>res://[^"\\:<>]+)" id="[^"\\]+"\]\r?(?:\n|\z)""")]
    private static partial Regex Need();

    static Description? DescribeBinary(string file)
    {
        using var stream = File.OpenRead(file);
        if (Start(stream) is not { } data) return null;
        int at = 0;
        uint Word()
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));
            at += 4;
            return value;
        }
        string Text()
        {
            int length = checked((int)Word());
            string value = Encoding.UTF8.GetString(data, at, length).TrimEnd('\0');
            at += length;
            return value;
        }
        // Big endian, double precision.
        if (Word() != 0 || Word() != 0) return null;
        at += 8;
        if (Word() is < 5 or > 6) return null;
        string type = Text();
        // Where the import settings are, in files from an older Godot.
        at += 8;
        const uint named = 1, uids = 2;
        uint flags = Word();
        if ((flags & ~(named | uids)) != 0 || type.Length == 0) return null;
        long uid = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(at));
        at += 8 + 11 * 4;
        for (uint names = Word(); names > 0; names--) Text();
        // One that needs other files is left to the editor.
        return Word() == 0 ? new Description(type, (flags & uids) != 0 ? uid : -1, []) : null;
    }

    static uint Magic(string text) => BinaryPrimitives.ReadUInt32LittleEndian(Encoding.ASCII.GetBytes(text));

    /// <summary>
    /// The first few KB of a binary resource after its marker, unpacked when it is compressed. Null when it is neither.
    /// </summary>
    static byte[]? Start(Stream stream)
    {
        const int enough = 4096;
        var head = new byte[16];
        if (stream.ReadAtLeast(head, 16, throwOnEndOfStream: false) < 16) return null;
        uint Word(int at) => BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(at));
        if (Word(0) == Magic("RSRC"))
        {
            var plain = new byte[enough];
            stream.Position = 4;
            return plain[..stream.ReadAtLeast(plain, enough, throwOnEndOfStream: false)];
        }
        if (Word(0) != Magic("RSCC")) return null;
        const uint zstd = 2;
        uint block = Word(8), total = Word(12);
        if (Word(4) != zstd || block is < 1024 or > 1 << 20) return null;
        // A size for each block comes before them.
        var size = new byte[4];
        stream.ReadExactly(size);
        long blocks = total / block + 1;
        stream.Seek(16 + blocks * 4, SeekOrigin.Begin);
        var packed = new byte[Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(size), 2 * block + 1024)];
        stream.ReadExactly(packed);
        using var unpack = new Decompressor();
        return unpack.Unwrap(packed, (int)Math.Min(block, total)).ToArray();
    }
}
