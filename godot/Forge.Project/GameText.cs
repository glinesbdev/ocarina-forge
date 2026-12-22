using System.Text;

namespace OcarinaForge.Project;

/// <summary>Writes the dump's message archives as gettext files, one per language, that Godot loads as translations.</summary>
public static class GameText
{
    const string OutputVersion = "game-text-1";

    /// <summary>The <c>Mals</c> archive prefix (region then language) and the Godot locale it becomes.</summary>
    public static readonly IReadOnlyDictionary<string, string> Locales = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CNzh"] = "zh_CN", ["EUde"] = "de_DE", ["EUen"] = "en_GB", ["EUes"] = "es_ES", ["EUfr"] = "fr_FR",
        ["EUit"] = "it_IT", ["EUnl"] = "nl_NL", ["EUpl"] = "pl_PL", ["EUru"] = "ru_RU", ["JPja"] = "ja_JP",
        ["KRko"] = "ko_KR", ["TWzh"] = "zh_TW", ["USen"] = "en_US", ["USes"] = "es_MX", ["USfr"] = "fr_CA",
        ["USpt"] = "pt_BR",
    };

    public sealed record Archive(string Source, string Locale)
    {
        public string ResPath => $"res://locale/{Locale}.po";
    }

    public sealed record Result(Dictionary<string, ManifestEntry> Files, int Written, int Skipped, int Messages,
        List<string> Warnings);

    /// <summary>The key a script passes to <c>Tr</c>: the message file without its extension, then the label.</summary>
    public static string Key(string member, string label) =>
        $"{(member.EndsWith(".msbt", StringComparison.Ordinal) ? member[..^5] : member)}:{label}";

    /// <summary>One archive per language. The highest product version wins.</summary>
    public static List<Archive> Discover(DumpFolder dump, List<string>? warnings = null)
    {
        var newest = new Dictionary<string, (int Version, string Source)>(StringComparer.Ordinal);
        foreach (string source in dump.Files("Mals", "*.sarc*").Order(StringComparer.Ordinal))
        {
            // USen.Product.110.sarc.zs
            var parts = Path.GetFileName(source).Split('.');
            if (parts.Length < 4 || !int.TryParse(parts[2], out int version)) continue;
            if (!Locales.ContainsKey(parts[0]))
            {
                warnings?.Add($"{source}: no Godot locale is known for {parts[0]}");
                continue;
            }
            if (!newest.TryGetValue(parts[0], out var held) || version > held.Version) newest[parts[0]] = (version, source);
        }
        return newest.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new Archive(pair.Value.Source, Locales[pair.Key])).ToList();
    }

    /// <summary>The setting that says a project was changed to list one language: see <see cref="Listed"/>.</summary>
    public const string OneLanguageSetting = "ocarina_forge/text/one_language_at_start";

    /// <summary>
    /// The translations a project's settings should list. Godot reads each one at every start, the hidden starts of a
    /// build too, so only one of the game's languages is listed: English when there is one. Projects made before
    /// (<paramref name="before"/>) listed them all; one that lists only some was set up by its user and stays as it is.
    /// </summary>
    public static string[] Listed(IReadOnlyCollection<string> listed, IEnumerable<string> written, bool before)
    {
        string[] texts = written.Order(StringComparer.Ordinal).ToArray();
        if (texts.Length == 0) return listed.ToArray();
        var kept = before && texts.All(listed.Contains) ? listed.Except(texts).ToArray() : listed.ToArray();
        const string english = "res://locale/en_US.po";
        return kept.Any(texts.Contains) ? kept : [.. kept, texts.Contains(english) ? english : texts[0]];
    }

    /// <summary>What a locale file's manifest entry holds: it changes with the archive and with the converter.</summary>
    public static string Hash(DumpFolder dump, string source) => SourceHash.Of(dump, [source], OutputVersion);

    public static Result Export(DumpFolder dump, ManifestDocument? existing, string projectDir)
    {
        var warnings = new List<string>();
        var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        int written = 0, skipped = 0, messages = 0;
        foreach (var archive in Discover(dump, warnings))
        {
            string hash = Hash(dump, archive.Source);
            var entry = new ManifestEntry { Kind = "locale", Sources = [archive.Source], Hash = hash };
            if (ManifestStore.Current(existing, archive.ResPath, hash, projectDir))
            {
                files[archive.ResPath] = entry;
                skipped++;
                continue;
            }
            var texts = Read(dump, archive.Source, warnings);
            string path = ProjectPaths.Disk(projectDir, archive.ResPath);
            string folder = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder);
            // These files hold the game's text. Keep them out of git, also in projects with an older root .gitignore.
            string ignore = Path.Combine(folder, ".gitignore");
            if (!File.Exists(ignore))
            {
                RunJournal.Writing(ignore);
                File.WriteAllText(ignore, "*\n");
            }
            RunJournal.Writing(path);
            File.WriteAllText(path, Po(archive.Locale, texts), new UTF8Encoding(false));
            files[archive.ResPath] = entry;
            messages += texts.Count;
            written++;
        }
        return new Result(files, written, skipped, messages, warnings);
    }

    public static SortedDictionary<string, string> Read(DumpFolder dump, string source, List<string> warnings)
    {
        var archive = new SarcArchive(dump.Read(source));
        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string member in archive.Names.Where(name => name.EndsWith(".msbt", StringComparison.Ordinal)))
        {
            try
            {
                foreach (var message in MsbtReader.Read(archive.Read(member)))
                    if (!texts.TryAdd(Key(member, message.Label), message.Text))
                        warnings.Add($"{source}#{member}: the label {message.Label} appears twice");
            }
            catch (ImportException ex)
            {
                warnings.Add($"{source}#{member}: {ex.Message}");
            }
        }
        return texts;
    }

    public static string Po(string locale, IEnumerable<KeyValuePair<string, string>> texts)
    {
        var output = new StringBuilder();
        output.Append("msgid \"\"\nmsgstr \"\"\n")
            .Append("\"Content-Type: text/plain; charset=UTF-8\\n\"\n")
            .Append("\"Language: ").Append(locale).Append("\\n\"\n");
        foreach (var (key, text) in texts)
        {
            output.Append("\nmsgid ");
            Quote(output, key);
            output.Append("\nmsgstr ");
            Quote(output, text);
            output.Append('\n');
        }
        return output.ToString();
    }

    static void Quote(StringBuilder output, string text)
    {
        output.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '\\': output.Append("\\\\"); break;
                case '"': output.Append("\\\""); break;
                case '\n': output.Append("\\n"); break;
                case '\r': output.Append("\\r"); break;
                case '\t': output.Append("\\t"); break;
                default: output.Append(c); break;
            }
        }
        output.Append('"');
    }
}
