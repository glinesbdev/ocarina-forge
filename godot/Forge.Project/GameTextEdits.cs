using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OcarinaForge.Project;

/// <summary>
/// The lines changed in a project's <c>.po</c> files, as Longshot <c>texts</c> patches. A patch holds only those lines.
/// </summary>
public static class GameTextEdits
{
    // Longshot's limits: a label, a text, and the operations and bytes of one patch file.
    const int LabelBytes = 255, TextBytes = 16384, OpsPerFile = 5000, FileBytes = 900_000;

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// <paramref name="Files"/> are the patches, by their path in the mod. <paramref name="Tagged"/> counts the lines
    /// that hold a control tag or a brace.
    /// </summary>
    public sealed record Result(List<(string Path, byte[] Data)> Files, int Lines, int Languages, int Tagged,
        List<string> Warnings)
    {
        /// <summary>Copies of message files, for the lines no patch can say.</summary>
        public List<GameCopy> Copies { get; init; } = [];
    }

    sealed record Operation(string op, string label, string text);

    sealed record Patch(string target, string file, bool? create, Operation[] texts);

    /// <summary>A changed line, and what a patch would hold of it: null when Longshot takes no patch of it.</summary>
    sealed record Line(string Key, string Label, string Text, bool Known, string? Patched, string Problem);

    /// <summary>
    /// The locale files last found to say what the game says, by the archive's hash: an export compares some hundred
    /// thousand lines, and those of a file that is still the same need no comparing again.
    /// </summary>
    static readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Archive)> Unchanged = new(StringComparer.Ordinal);

    /// <summary>Compares each imported locale file with the dump it came from.</summary>
    /// <param name="gameFiles">Whether a line no patch can say goes into a copy of its message file.</param>
    /// <param name="tags">Whether the target build writes the control tags and braces of a patched text.</param>
    public static Result Collect(DumpFolder dump, ManifestDocument manifest, string projectDir, bool gameFiles = false,
        bool tags = true)
    {
        var files = new List<(string Path, byte[] Data)>();
        var copies = new List<GameCopy>();
        var warnings = new List<string>();
        int lines = 0, languages = 0, tagged = 0;
        foreach (var archive in GameText.Discover(dump))
        {
            if (!manifest.Files.TryGetValue(archive.ResPath, out var entry)) continue;
            string path = ProjectPaths.Disk(projectDir, archive.ResPath);
            if (!File.Exists(path)) continue;
            // Against another version of the archive, every line the game changed would look like an edit.
            if (entry.Hash != GameText.Hash(dump, archive.Source))
            {
                warnings.Add($"{archive.ResPath}: not exported. It was imported from another version of {archive.Source} "
                    + "or by another version of Forge. Back up your edits, then import the game text again.");
                continue;
            }
            var info = new FileInfo(path);
            var state = (info.Length, info.LastWriteTimeUtc, $"{dump.Root}|{entry.Hash}");
            if (Unchanged.TryGetValue(path, out var known) && known == state) continue;
            int warned = warnings.Count;
            var found = new List<string>();
            Dictionary<string, string> edited;
            try
            {
                edited = PoFile.Read(File.ReadAllText(path), found);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"{archive.ResPath}: {ex.Message}");
            }
            warnings.AddRange(found.Select(warning => $"{archive.ResPath}: {warning}"));

            var original = GameText.Read(dump, archive.Source, []);
            var pack = new SarcArchive(dump.Read(archive.Source));
            var members = pack.Names.ToHashSet(StringComparer.Ordinal);
            var changes = new SortedDictionary<string, List<Line>>(StringComparer.Ordinal);
            foreach (var (key, text) in edited.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                bool inGame = original.TryGetValue(key, out var before);
                if (inGame && before == text) continue;
                // An empty msgstr means untranslated to gettext, and Godot shows the key for it.
                if (text.Length == 0)
                {
                    if (inGame && before!.Length > 0) warnings.Add($"{archive.ResPath}: {key} is empty and is not exported");
                    continue;
                }
                int colon = key.IndexOf(':');
                string label = colon < 0 ? "" : key[(colon + 1)..];
                string member = colon < 0 ? "" : key[..colon] + ".msbt";
                if (label.Length == 0 || Encoding.UTF8.GetByteCount(label) > LabelBytes || !SafeMember(member))
                {
                    warnings.Add($"{archive.ResPath}: {key} is not a <message file>:<label> key");
                    continue;
                }
                string? patched = ToPatchText(text, out string problem);
                if (!changes.TryGetValue(member, out var list)) changes.Add(member, list = []);
                list.Add(new Line(key, label, text, inGame, patched, problem));
            }
            int removed = original.Keys.Count(key => !edited.ContainsKey(key));
            if (removed > 0)
                warnings.Add($"{archive.ResPath}: {removed} lines are missing from the file and stay as the game has them");
            if (changes.Count == 0 && warnings.Count == warned) Unchanged[path] = state;
            else Unchanged.TryRemove(path, out _);
            int linesBefore = lines;
            string code = Path.GetFileName(archive.Source).Split('.')[0];
            foreach (var (member, changed) in changes)
            {
                var inFile = gameFiles ? InFile(pack, member, changed, tags) : null;
                if (inFile is { } copy)
                {
                    lines += copy.Labels.Count;
                    copies.Add(new GameCopy($"romfs/{archive.Source}/{member}", copy.Data,
                        $"{copy.Labels.Count} line{(copy.Labels.Count == 1 ? "" : "s")} of text"));
                }
                var operations = new List<Operation>();
                foreach (var line in changed.Where(line => inFile?.Labels.Contains(line.Label) != true))
                {
                    if (line.Patched is null)
                    {
                        warnings.Add($"{archive.ResPath}: {line.Key} is not exported: {line.Problem}");
                        continue;
                    }
                    operations.Add(new Operation("set", line.Label, line.Patched));
                    if (line.Patched.Contains('{') || line.Patched.Contains('}')) tagged++;
                }
                lines += operations.Count;
                string name = member[..^5].Replace('/', '.');
                int part = 0;
                foreach (var batch in Batches(operations))
                {
                    string suffix = part == 0 ? "" : $".{part}";
                    part++;
                    files.Add(($"patches/text/{code}/{name}{suffix}.json", JsonSerializer.SerializeToUtf8Bytes(
                        new Patch(archive.Source, member, members.Contains(member) ? null : true, batch), Json)));
                }
            }
            if (lines > linesBefore) languages++;
        }
        return new Result(files, lines, languages, tagged, warnings) { Copies = copies };
    }

    /// <summary>
    /// A copy of a message file with the changed lines in it, when one of them cannot be a patch: Longshot refuses it,
    /// or the target build would show its tags as written. Null when every line can be a patch, or none can be written
    /// into the file. A label the file lacks stays a patch, which Longshot applies to the copy.
    /// </summary>
    static (byte[] Data, HashSet<string> Labels)? InFile(SarcArchive pack, string member, List<Line> changed, bool tags)
    {
        if (!pack.TryRead(member, out var data)) return null;
        int unit = MsbtReader.Unit(data);
        var texts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        bool needed = false;
        foreach (var line in changed.Where(line => line.Known))
        {
            if (MsbtWriter.Encode(line.Text, unit) is not { } bytes) continue;
            texts[line.Label] = bytes;
            needed |= line.Patched is null
                || (!tags && (line.Patched.Contains('{') || line.Patched.Contains('}')));
        }
        // With one copy of the file in the mod, its other lines go in the same way.
        return needed ? (MsbtWriter.Replace(data, texts), texts.Keys.ToHashSet(StringComparer.Ordinal)) : null;
    }

    static bool SafeMember(string member) => member.Split('/').All(part => part.Length > 0 && part is not ("." or "..")
        && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));

    static IEnumerable<Operation[]> Batches(List<Operation> operations)
    {
        var batch = new List<Operation>();
        int size = 0;
        foreach (var operation in operations)
        {
            // JSON can take six bytes for one byte of text.
            int bytes = 6 * Encoding.UTF8.GetByteCount(operation.label + operation.text) + 80;
            if (batch.Count > 0 && (batch.Count == OpsPerFile || size + bytes > FileBytes))
            {
                yield return batch.ToArray();
                batch.Clear();
                size = 0;
            }
            batch.Add(operation);
            size += bytes;
        }
        if (batch.Count > 0) yield return batch.ToArray();
    }

    /// <summary>
    /// A text with Forge's markers as Longshot writes it: <c>{g:t:hex}</c> becomes <c>{tag:g.t:hex}</c> and
    /// <c>{/g:t}</c> becomes <c>{/tag:g.t}</c>. Longshot's own forms pass through. Null with a reason when Longshot
    /// would refuse the text.
    /// </summary>
    public static string? ToPatchText(string text, out string problem)
    {
        text = text.Replace("\r\n", "\n");
        var output = new StringBuilder();
        problem = "";
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '{' or '}' && i + 1 < text.Length && text[i + 1] == c)
            {
                output.Append(c).Append(c);
                i++;
            }
            else if (c == '}')
            {
                problem = "a } that ends no tag (write }} for a brace)";
                return null;
            }
            else if (c == '{')
            {
                int end = text.IndexOfAny(['{', '}'], i + 1);
                if (end < 0 || text[end] != '}' || end == i + 1)
                {
                    problem = "a { that starts no tag (write {{ for a brace)";
                    return null;
                }
                string tag = text[(i + 1)..end];
                string? converted = Tag(tag);
                if (converted is null)
                {
                    string shown = tag.Length > 40 ? tag[..40] + "..." : tag;
                    // 510 hex digits are the 255 parameter bytes Longshot takes in one tag.
                    problem = tag.Length - tag.LastIndexOf(':') - 1 > 510
                        ? $"the tag {{{shown}}} has more than 255 bytes of parameters, which Longshot cannot write"
                        : $"the tag {{{shown}}} is not one Forge knows";
                    return null;
                }
                output.Append('{').Append(converted).Append('}');
                i = end;
            }
            else if ((c < ' ' && c != '\n') || c == (char)0x7F)
            {
                problem = $"the control character U+{(int)c:X4} (only line breaks are allowed)";
                return null;
            }
            else output.Append(c);
        }
        string result = output.ToString();
        if (Encoding.UTF8.GetByteCount(result) <= TextBytes) return result;
        problem = $"it is longer than {TextBytes} bytes";
        return null;
    }

    static string? Tag(string tag)
    {
        if (tag is "page" or "/color" || new[] { "tag:", "/tag:", "color:", "icon:" }
                .Any(prefix => tag.StartsWith(prefix, StringComparison.Ordinal)))
            return tag;
        bool closes = tag.StartsWith('/');
        var parts = (closes ? tag[1..] : tag).Split(':');
        if (parts.Length != (closes ? 2 : 3) || !Number(parts[0]) || !Number(parts[1])) return null;
        if (closes) return $"/tag:{parts[0]}.{parts[1]}";
        string hex = parts[2];
        if (hex.Length > 510 || hex.Length % 2 != 0 || !hex.All(char.IsAsciiHexDigit)) return null;
        return hex.Length == 0 ? $"tag:{parts[0]}.{parts[1]}" : $"tag:{parts[0]}.{parts[1]}:{hex}";

        static bool Number(string value) =>
            ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }
}
