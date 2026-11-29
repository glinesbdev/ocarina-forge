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
        List<string> Warnings);

    sealed record Operation(string op, string label, string text);

    sealed record Patch(string target, string file, bool? create, Operation[] texts);

    /// <summary>Compares each imported locale file with the dump it came from.</summary>
    public static Result Collect(DumpFolder dump, ManifestDocument manifest, string projectDir)
    {
        var files = new List<(string Path, byte[] Data)>();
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
            var members = new SarcArchive(dump.Read(archive.Source)).Names.ToHashSet(StringComparer.Ordinal);
            var changes = new SortedDictionary<string, List<Operation>>(StringComparer.Ordinal);
            foreach (var (key, text) in edited.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                bool known = original.TryGetValue(key, out var before);
                if (known && before == text) continue;
                // An empty msgstr means untranslated to gettext, and Godot shows the key for it.
                if (text.Length == 0)
                {
                    if (known && before!.Length > 0) warnings.Add($"{archive.ResPath}: {key} is empty and is not exported");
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
                if (patched is null)
                {
                    warnings.Add($"{archive.ResPath}: {key} is not exported: {problem}");
                    continue;
                }
                if (!changes.TryGetValue(member, out var list)) changes.Add(member, list = []);
                list.Add(new Operation("set", label, patched));
                if (patched.Contains('{') || patched.Contains('}')) tagged++;
            }
            int removed = original.Keys.Count(key => !edited.ContainsKey(key));
            if (removed > 0)
                warnings.Add($"{archive.ResPath}: {removed} lines are missing from the file and stay as the game has them");
            if (changes.Count == 0) continue;
            languages++;
            string code = Path.GetFileName(archive.Source).Split('.')[0];
            foreach (var (member, operations) in changes)
            {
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
        }
        return new Result(files, lines, languages, tagged, warnings);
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
