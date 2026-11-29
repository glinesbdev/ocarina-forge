using System.Text;

namespace OcarinaForge.Project;

/// <summary>Reads the keys and texts of a gettext file, as written by Forge or saved again by a <c>.po</c> editor.</summary>
public static class PoFile
{
    /// <summary>
    /// <c>msgid</c> to <c>msgstr</c>. The header, fuzzy entries (Godot does not load them), plurals, and entries with
    /// a context are left out.
    /// </summary>
    public static Dictionary<string, string> Read(string text, List<string> warnings)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        StringBuilder? id = null, value = null, open = null;
        bool fuzzy = false, unsupported = false;
        int fuzzyCount = 0, unsupportedCount = 0, line = 0;
        foreach (string raw in text.TrimStart('\uFEFF').Split('\n'))
        {
            line++;
            string row = raw.Trim();
            if (row.Length == 0) continue;
            if (row[0] == '#')
            {
                Finish();
                if (row.StartsWith("#,", StringComparison.Ordinal) && row.Contains("fuzzy", StringComparison.Ordinal))
                    fuzzy = true;
                continue;
            }
            if (row[0] == '"')
            {
                if (open is null) throw Bad("a string with no keyword before it");
                Append(open, row);
                continue;
            }
            int space = row.IndexOf(' ');
            if (space < 0) throw Bad("a keyword with no string");
            string keyword = row[..space];
            string rest = row[space..].Trim();
            switch (keyword)
            {
                case "msgctxt":
                    Finish();
                    unsupported = true;
                    open = new StringBuilder();
                    break;
                case "msgid":
                    if (value is not null) Finish();
                    open = id = new StringBuilder();
                    break;
                case "msgstr":
                    if (id is null) throw Bad("msgstr with no msgid");
                    open = value = new StringBuilder();
                    break;
                default:
                    if (keyword != "msgid_plural" && !keyword.StartsWith("msgstr[", StringComparison.Ordinal))
                        throw Bad($"unknown keyword {keyword}");
                    unsupported = true;
                    open = new StringBuilder();
                    break;
            }
            Append(open, rest);
        }
        Finish();
        if (fuzzyCount > 0) warnings.Add($"{fuzzyCount} fuzzy entries are not exported");
        if (unsupportedCount > 0) warnings.Add($"{unsupportedCount} entries with a plural or a context are not exported");
        return texts;

        // Ends the entry being read, when there is one.
        void Finish()
        {
            if (id is null) return;
            if (unsupported) unsupportedCount++;
            else if (id.Length > 0 && value is not null)
            {
                if (fuzzy) fuzzyCount++;
                else if (!texts.TryAdd(id.ToString(), value.ToString()))
                    warnings.Add($"the key {id} appears twice; the first is used");
            }
            id = value = open = null;
            fuzzy = unsupported = false;
        }

        void Append(StringBuilder target, string quoted)
        {
            if (quoted.Length < 2 || quoted[0] != '"' || quoted[^1] != '"') throw Bad("a string that is not quoted");
            for (int i = 1; i < quoted.Length - 1; i++)
            {
                char c = quoted[i];
                if (c != '\\')
                {
                    target.Append(c);
                    continue;
                }
                if (++i >= quoted.Length - 1) throw Bad("a string that ends in a backslash");
                target.Append(quoted[i] switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    '"' => '"',
                    '\\' => '\\',
                    var other => throw Bad($"unknown escape \\{other}"),
                });
            }
        }

        InvalidOperationException Bad(string reason) => new($"line {line}: {reason}");
    }
}
