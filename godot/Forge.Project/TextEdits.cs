using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// One of the game's texts the project writes over (an area's name, a screen's text): its message file and label, the
/// text for every language, and texts of single languages that win over it. Languages are Godot locales (<c>en_US</c>).
/// </summary>
public sealed record OwnText(string File, string Label, string Text = "", IReadOnlyDictionary<string, string>? Languages = null)
{
    public string Key => $"{File}:{Label}";

    /// <summary>The text for a locale: its own, else the one for every language, else null (the game's).</summary>
    public string? For(string locale) =>
        Languages?.GetValueOrDefault(locale) is { Length: > 0 } own ? own : Text.Length > 0 ? Text : null;

    /// <summary>Nothing is written over.</summary>
    public bool Empty => Text.Length == 0 && (Languages is null || Languages.Values.All(text => text.Length == 0));
}

/// <summary>
/// The Dialog tab's Game texts page: its changes to the game's own texts, in <c>mod/texts.json</c>: the project's words only, by message file
/// and label. They are exported as Longshot <c>texts</c> patches that set each existing label in every language that has
/// it. They do not depend on the imported <c>.po</c> files, so they survive importing the game text again.
/// </summary>
public static class TextEdits
{
    public const string FileName = "texts.json", PatchFolder = "patches/forge-texts";

    /// <summary>
    /// A running game keeps the texts it has read: Longshot's hot reload serves a changed message file only from its next
    /// load, and the game reads its screens' texts once, at its start (seen 2026-12-09: a prompt changed only after a
    /// restart).
    /// </summary>
    public const string RestartNote = "Changed texts show after the game is started again: a running game keeps the "
        + "texts it has already read, even when Longshot reloads the mod.";

    /// <summary>The game's key-word colour (places, items: the red of "Ganondorf's Castle"), and the end of a colour.</summary>
    public const string Highlight = "{color:highlight}", ColourEnd = "{/color}";

    // Forge's markers of the same tags: colour 0 of the game's colour tag (group 0, type 3), and 0xFFFF, which goes back
    // to the text's own colour (Longshot's content/text/tags.rs names them so).
    const string HighlightMarker = "{0:3:0000}", EndMarker = "{0:3:ffff}";

    /// <summary>
    /// A game text as the page's boxes show it: the key-word colour and its end by Longshot's names, the other tags as
    /// Forge's markers (<c>{group:type:hex}</c>), braces doubled.
    /// </summary>
    public static string Readable(string text) => text.Replace(HighlightMarker, Highlight, StringComparison.Ordinal)
        .Replace(EndMarker, ColourEnd, StringComparison.Ordinal);

    /// <summary>
    /// The colour names back to Forge's markers, so the export writes the game's numbered tag, which every Longshot
    /// build with text tags takes (the names are Preview there). A doubled brace is the brace itself and is left alone.
    /// </summary>
    public static string Markers(string text) => Regex.Replace(text, @"\{\{|\}\}|\{color:highlight\}|\{/color\}",
        found => found.Value switch
        {
            Highlight => HighlightMarker,
            ColourEnd => EndMarker,
            _ => found.Value,
        });

    public static string File(string projectDir) => Path.Combine(ModOverlay.Path(projectDir), FileName);

    /// <summary>A message file inside a language archive, without <c>.msbt</c>: <c>LocationMsg/Location</c>.</summary>
    public static bool ValidFile(string file) => Regex.IsMatch(file, @"\A[A-Za-z0-9_\-]{1,120}(?:/[A-Za-z0-9_\-]{1,120}){0,4}\z");

    public static bool ValidLabel(string label) =>
        label.Length > 0 && Encoding.UTF8.GetByteCount(label) <= 255 && !label.Any(char.IsControl);

    static string Shown => $"{ModOverlay.Folder}/{FileName}";

    /// <summary>The project's texts, with why parts of the file, or all of it, could not be read.</summary>
    public static (List<OwnText> Edits, List<string> Problems) Read(string projectDir)
    {
        var edits = new List<OwnText>();
        var problems = new List<string>();
        string path = File(projectDir);
        if (!System.IO.File.Exists(path)) return (edits, problems);
        try
        {
            using var document = JsonDocument.Parse(System.IO.File.ReadAllBytes(path),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("texts", out var list) || list.ValueKind != JsonValueKind.Array)
                return (edits, [$"{Shown}: it is not an object with a list of \"texts\"."]);
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || Text(item, "file") is not { } file || !ValidFile(file)
                    || Text(item, "label") is not { } label || !ValidLabel(label))
                {
                    problems.Add($"{Shown}: a text is left out. It has a \"file\" (a message file such as "
                        + "LocationMsg/Location), a \"label\", a \"text\" and, if any, \"languages\".");
                    continue;
                }
                var languages = new SortedDictionary<string, string>(StringComparer.Ordinal);
                if (item.TryGetProperty("languages", out var own))
                {
                    if (own.ValueKind != JsonValueKind.Object)
                        problems.Add($"{Shown}: {file}:{label}: \"languages\" is an object of texts by locale (en_US).");
                    else
                        foreach (var language in own.EnumerateObject())
                        {
                            if (!GameText.Locales.Values.Contains(language.Name) || language.Value.ValueKind != JsonValueKind.String)
                                problems.Add($"{Shown}: {file}:{label}: {language.Name} is left out. A language is a "
                                    + "locale such as en_US with a text.");
                            else if (language.Value.GetString() is { Length: > 0 } text) languages[language.Name] = text;
                        }
                }
                var edit = new OwnText(file, label, Text(item, "text") ?? "", languages.Count > 0 ? languages : null);
                if (edits.Any(held => held.Key == edit.Key))
                    problems.Add($"{Shown}: {edit.Key} is listed twice, and the second is left out.");
                else if (!edit.Empty) edits.Add(edit);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            problems.Add($"{Shown}: it could not be read. {ex.Message}");
        }
        return (edits, problems);
    }

    /// <summary>Writes the list, sorted; with nothing left the file goes.</summary>
    public static void Write(string projectDir, IEnumerable<OwnText> edits)
    {
        var kept = edits.Where(edit => !edit.Empty).OrderBy(edit => edit.File, StringComparer.Ordinal)
            .ThenBy(edit => edit.Label, StringComparer.Ordinal).ToList();
        string path = File(projectDir);
        if (kept.Count == 0)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            return;
        }
        var list = new JsonArray();
        foreach (var edit in kept)
        {
            var item = new JsonObject { ["file"] = edit.File, ["label"] = edit.Label, ["text"] = edit.Text };
            var languages = edit.Languages?.Where(pair => pair.Value.Length > 0)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
            if (languages is { Count: > 0 })
            {
                var own = new JsonObject();
                foreach (var (locale, text) in languages) own[locale] = text;
                item["languages"] = own;
            }
            list.Add(item);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json = new JsonObject { ["texts"] = list }.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        System.IO.File.WriteAllText(path, json + "\n", new UTF8Encoding(false));
    }

    /// <summary>Puts one text in place of the one with its key, or takes it out when it is empty.</summary>
    public static void Put(string projectDir, OwnText edit)
    {
        var (edits, _) = Read(projectDir);
        edits.RemoveAll(held => held.Key == edit.Key);
        edits.Add(edit);
        Write(projectDir, edits);
    }

    /// <summary>
    /// Writes the texts that were changed among those the file has now: git, another program or another copy of the project
    /// may have changed it since it was read. When it has another text for one of these too, a copy of the file goes to the
    /// backups first (<see cref="OpenCopy.Keep"/>).
    /// </summary>
    /// <param name="typed">The changed texts by their keys: null for one that was taken out.</param>
    /// <param name="read">The texts as the file had them when it was last read or written.</param>
    /// <returns>All texts now, by their keys, and what to tell the author when one of theirs went over another.</returns>
    /// <exception cref="InvalidOperationException">The file has something that could not be read, which writing would lose.</exception>
    public static (Dictionary<string, OwnText> Edits, string? Said) Merge(string projectDir, IReadOnlyDictionary<string, OwnText?> typed,
        IReadOnlyDictionary<string, OwnText> read)
    {
        var (held, problems) = Read(projectDir);
        if (problems.Count > 0)
            throw new InvalidOperationException($"What you typed is not written yet. Correct the file first. {string.Join(" ", problems)}");
        var edits = held.ToDictionary(edit => edit.Key, StringComparer.Ordinal);
        var over = typed.Where(pair => edits.GetValueOrDefault(pair.Key) is var now && !Same(now, read.GetValueOrDefault(pair.Key)) && !Same(now, pair.Value))
            .Select(pair => pair.Key).ToList();
        string path = File(projectDir);
        string? said = over.Count == 0 ? null
            : !System.IO.File.Exists(path) ? $"{Shown} was deleted outside this tab while you typed, so it was written again with what you typed."
            : $"{string.Join(", ", over.Take(3))}{(over.Count > 3 ? $" and {over.Count - 3} more" : "")} of {Shown} "
                + $"{(over.Count == 1 ? "was" : "were")} changed outside this tab while you typed. What you typed was kept, and the other text is in "
                + $"{OpenCopy.Keep(projectDir, path, System.IO.File.ReadAllBytes(path))}.";
        foreach (var (key, edit) in typed)
            if (edit is null || edit.Empty) edits.Remove(key);
            else edits[key] = edit;
        Write(projectDir, edits.Values);
        return (edits, said);
    }

    static bool Same(OwnText? one, OwnText? other) => one is null || one.Empty ? other is null || other.Empty
        : other is not null && one.Text == other.Text && Own(one).SequenceEqual(Own(other));

    static IEnumerable<KeyValuePair<string, string>> Own(OwnText edit) =>
        (edit.Languages ?? new Dictionary<string, string>()).Where(pair => pair.Value.Length > 0).OrderBy(pair => pair.Key, StringComparer.Ordinal);

    /// <summary>
    /// The texts patches: one a language and message file, setting each label the language's file has. A text that
    /// cannot be written is left out of every language with the reason.
    /// </summary>
    /// <param name="tags">Whether the target build writes control tags and braces in a patched text.</param>
    public static List<(string Path, byte[] Data)> Collect(DumpFolder dump, string projectDir, bool tags,
        List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        var (edits, problems) = Read(projectDir);
        warnings.AddRange(problems);
        if (edits.Count == 0) return files;
        var archives = GameText.Discover(dump);
        var found = new HashSet<string>(StringComparer.Ordinal);
        var refused = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in archives)
        {
            string code = System.IO.Path.GetFileName(archive.Source).Split('.')[0];
            var pack = new SarcArchive(dump.Read(archive.Source));
            foreach (var group in edits.GroupBy(edit => edit.File, StringComparer.Ordinal))
            {
                string member = group.Key + ".msbt";
                if (!pack.TryRead(member, out var data)) continue;
                HashSet<string> labels;
                try
                {
                    labels = MsbtReader.Read(data).Select(message => message.Label).ToHashSet(StringComparer.Ordinal);
                }
                catch (ImportException ex)
                {
                    warnings.Add($"{archive.Source}#{member}: {ex.Message}");
                    continue;
                }
                var ops = new JsonArray();
                foreach (var edit in group)
                {
                    if (!labels.Contains(edit.Label) || edit.For(archive.Locale) is not { } text) continue;
                    found.Add(edit.Key);
                    if (Patched(edit, archive.Locale, text, tags, refused, warnings) is not { } patched) continue;
                    ops.Add(new JsonObject { ["op"] = "set", ["label"] = edit.Label, ["text"] = patched });
                }
                if (ops.Count == 0) continue;
                var patch = new JsonObject { ["target"] = archive.Source, ["file"] = member, ["texts"] = ops };
                files.Add(($"{PatchFolder}/{code}/{group.Key.Replace('/', '.')}.json",
                    JsonSerializer.SerializeToUtf8Bytes(patch, new JsonSerializerOptions
                    {
                        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                    })));
            }
        }
        // A new map's place is not the game's: its name goes with the map (PlaceTexts).
        foreach (var edit in edits.Where(edit => !found.Contains(edit.Key) && !IsPlace(edit.Key)))
            warnings.Add($"{Shown}: {edit.Key} is not exported. No language of the game has that text.");
        if (files.Count > 0) warnings.Add(RestartNote);
        return files;
    }

    /// <summary>The message file of the places' names, the card shown on entering an area and a save's caption.</summary>
    public const string PlaceFile = "LocationMsg/Location";

    /// <summary>The key of a place's name: <c>LocationMsg/Location:&lt;place&gt;</c>.</summary>
    public static string PlaceKey(string place) => $"{PlaceFile}:{place}";

    /// <summary>Whether a key is a new map's place's name, which no language of the game has.</summary>
    public static bool IsPlace(string key) =>
        key.StartsWith(PlaceFile + ":" + NewMaps.Prefix, StringComparison.Ordinal);

    /// <summary>
    /// The names of new maps' own places, added to <see cref="PlaceFile"/> in every language that has it: the text the
    /// Game texts page gives it, else the name of the place the map is made from, so the place is never nameless.
    /// </summary>
    /// <param name="places">Each place, with the game's place its maps are made from (null when they have none).</param>
    public static List<(string Path, byte[] Data)> PlaceTexts(DumpFolder dump, string? projectDir,
        IReadOnlyDictionary<string, string?> places, List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        if (places.Count == 0) return files;
        List<OwnText> edits = projectDir is null ? [] : Read(projectDir).Edits;
        var refused = new HashSet<string>(StringComparer.Ordinal);
        var nameless = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var archive in GameText.Discover(dump))
        {
            var pack = new SarcArchive(dump.Read(archive.Source));
            string member = PlaceFile + ".msbt";
            if (!pack.TryRead(member, out var data)) continue;
            Dictionary<string, string> game;
            try
            {
                game = MsbtReader.Read(data).GroupBy(message => message.Label, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First().Text, StringComparer.Ordinal);
            }
            catch (ImportException ex)
            {
                warnings.Add($"{archive.Source}#{member}: {ex.Message}");
                continue;
            }
            var ops = new JsonArray();
            foreach (var (place, from) in places.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                var own = edits.FirstOrDefault(edit => edit.Key == PlaceKey(place));
                string? text = own?.For(archive.Locale)
                    ?? (from is not null && game.TryGetValue(from, out var source) ? source : null);
                if (text is null)
                {
                    nameless.Add(place);
                    continue;
                }
                var edit = new OwnText(PlaceFile, place, text);
                if (Patched(edit, archive.Locale, text, tags: true, refused, warnings) is not { } patched) continue;
                ops.Add(new JsonObject { ["op"] = "set", ["label"] = place, ["text"] = patched });
            }
            if (ops.Count == 0) continue;
            string code = System.IO.Path.GetFileName(archive.Source).Split('.')[0];
            var patch = new JsonObject { ["target"] = archive.Source, ["file"] = member, ["texts"] = ops };
            files.Add(($"{PatchFolder}/{code}/{PlaceFile.Replace('/', '.')}.places.json",
                JsonSerializer.SerializeToUtf8Bytes(patch, new JsonSerializerOptions
                {
                    WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                })));
        }
        foreach (string place in nameless)
            warnings.Add($"{place}: the new map's place has no name. Give it one on the Dialog tab's Game texts page "
                + "(Area names).");
        if (files.Count > 0) warnings.Add(RestartNote);
        return files;
    }

    /// <summary>A text as the patch writes it, or null with a warning (once a text) when it cannot be.</summary>
    static string? Patched(OwnText edit, string locale, string text, bool tags, HashSet<string> refused,
        List<string> warnings)
    {
        string normal = Markers(text.Replace("\r\n", "\n").Replace('\r', '\n'));
        string? patched = GameTextEdits.ToPatchText(normal, out string problem);
        if (patched is not null && !tags && patched.Contains('{'))
        {
            patched = null;
            problem = "a tag or brace, which the Longshot that reads this mods folder shows as written";
        }
        if (patched is not null && Encoding.UTF8.GetByteCount(patched) > 16384)
        {
            patched = null;
            problem = "more than 16,384 bytes, Longshot's most for a text";
        }
        if (patched is null && refused.Add($"{edit.Key}|{text}"))
            warnings.Add($"{Shown}: {edit.Key} ({locale}) is not exported, because of {problem}.");
        return patched;
    }

    static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
