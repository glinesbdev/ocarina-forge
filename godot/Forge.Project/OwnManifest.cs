using System.Globalization;
using System.Text;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own <c>mod/mod.toml</c>, read as far as Forge has to know it, and the mod's copy of it with what Forge's
/// parts need put in. All the author wrote stays, to the byte: Forge adds lines and items, and replaces one value,
/// <c>content</c>, as a mod has one content module (Forge's then imports theirs). A file Forge does not understand all of is
/// not changed at all.
/// </summary>
public sealed class OwnManifest
{
    /// <summary>How the export calls the file.</summary>
    public const string Shown = $"{ModOverlay.Folder}/{LongshotManifest.Toml}";

    /// <summary>The most save flags of a mod whose <c>saveFlagsMax</c> says no other number.</summary>
    const int MostFlags = 256;

    /// <summary>
    /// The permissions Longshot refuses in a mod that is <c>multiplayer = "local"</c>, as it also takes one that does not
    /// say: they change the world everyone in a room shares.
    /// </summary>
    public static readonly IReadOnlyList<string> Shared = ["actors.remove", "actors.spawn", "content.add", "items.grant", "state.write"];

    static readonly string[] Words = ["api", "content", "entry", "id", "multiplayer", "name", "runtime"], Lists = [Dependencies, "optionalPermissions", "permissions", Requires];
    const string Flags = "saveFlags", FlagsMax = "saveFlagsMax", Dependencies = "dependencies", Requires = "requires", Nightly = "minNightly", Bom = "\uFEFF";

    readonly byte[] _data;
    readonly string _text = "";
    readonly Dictionary<string, TomlValue> _values = new(StringComparer.Ordinal);
    readonly List<string> _flags = [];
    bool _flagTables;

    /// <summary>What Forge does not understand of the file, with its line, or null. Then nothing else is known of it.</summary>
    public string? Problem { get; }

    /// <summary>The mod's id. Longshot names what the mod adds to the game with it, whatever id an export is made under.</summary>
    public string? Id => Word("id");

    /// <summary>What the player reads as the mod's name.</summary>
    public string? Name => Word("name");
    public string? Content => Word("content");
    public string? Entry => Word("entry");
    public IReadOnlyList<string> Permissions => List("permissions");
    public IReadOnlyList<string> OptionalPermissions => List("optionalPermissions");

    /// <summary>The ids of the author's switches and counters kept with the save.</summary>
    public IReadOnlyList<string> SaveFlags => _flags;

    /// <summary>How many save flags the mod can have.</summary>
    public int MostSaveFlags => Number(FlagsMax) ?? MostFlags;

    /// <summary>The author says that the mod is each player's own, which one with new content cannot be.</summary>
    public bool Local => Word("multiplayer") == "local";

    int? Number(string key) => _values.TryGetValue(key, out var said) && int.TryParse(said.Text.Replace("_", ""),
        NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : null;
    string? Word(string key) => _values.GetValueOrDefault(key)?.Text;
    IReadOnlyList<string> List(string key) => [.. (_values.GetValueOrDefault(key)?.Items ?? []).Select(item => item.Text)];

    public OwnManifest(byte[] data)
    {
        _data = data;
        try
        {
            _text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(data);
            Read();
        }
        catch (DecoderFallbackException) { Problem = "it is not UTF-8 text"; }
        catch (TomlException problem) { Problem = problem.Message; }
        if (Problem is not null) _values.Clear();
    }

    /// <summary>The project's own manifest, or null when it has none.</summary>
    public static OwnManifest? Of(string projectDir)
    {
        string file = Path.Combine(ModOverlay.Path(projectDir), LongshotManifest.Toml);
        return File.Exists(file) ? new OwnManifest(File.ReadAllBytes(file)) : null;
    }

    /// <summary>Why a mod with this manifest cannot have Forge's content module, or null when it can.</summary>
    public string? WhyNoContent => Problem is { } problem ? $"Forge cannot read your own {Shown} ({problem})"
        : Local ? $"your own {Shown} says multiplayer = \"local\", which a mod that adds content cannot be (write \"all\" or \"host\")"
        : OptionalPermissions.Contains("content.add")
            ? $"your own {Shown} has content.add in optionalPermissions, and it has to be in permissions" : null;

    /// <summary>
    /// The mod's copy: the author's text with what <paramref name="needs"/> has and it has not. The same bytes when that is
    /// nothing, or when the file cannot be read.
    /// </summary>
    /// <param name="added">Gets what was put in, in words for the author.</param>
    public byte[] With(ModManifest needs, List<string>? added = null)
    {
        if (Problem is not null) return _data;
        string line = _text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var edits = new List<(int At, int Length, string Text)>();
        var top = new List<string>();
        void Say(string what) => added?.Add(what);

        if (needs.Content is { } content && content != Content)
        {
            if (_values.TryGetValue("content", out var theirs))
            {
                edits.Add((theirs.Key, 0, $"# Ocarina Forge's module{(needs.Theirs is null ? "" : ", which imports yours: " + needs.Theirs)}{line}"));
                edits.Add((theirs.Start, theirs.End - theirs.Start, Quoted(content)));
            }
            else top.Add($"content = {Quoted(content)}");
            Say($"content = \"{content}\"{(needs.Theirs is null ? "" : $", which runs your {needs.Theirs} first")}");
        }
        if (needs.Entry is { } entry && Entry is null)
        {
            top.Add($"entry = {Quoted(entry)}");
            Say($"entry = \"{entry}\"");
        }
        if ((needs.Content ?? needs.Entry) is not null)
            foreach (var (key, value) in new[] { ("api", LongshotManifest.Api), ("runtime", LongshotManifest.Runtime) })
                if (Word(key) is null)
                {
                    top.Add($"{key} = {Quoted(value)}");
                    Say($"{key} = \"{value}\"");
                }

        var permissions = (needs.Content is null ? [] : new[] { "content.add" }).Concat(needs.ForgePermissions ?? [])
            .Distinct().Except(Permissions).Except(OptionalPermissions).Order(StringComparer.Ordinal).ToList();
        if (permissions.Count > 0)
        {
            Put("permissions", permissions.Select(Quoted).ToList());
            Say($"the permission{(permissions.Count == 1 ? "" : "s")} {string.Join(", ", permissions)}");
        }
        if (Word("multiplayer") is null && permissions.Any(Shared.Contains))
        {
            top.Add("multiplayer = \"all\"");
            Say("multiplayer = \"all\"");
        }
        var flags = (needs.SaveFlags ?? []).Except(SaveFlags).ToList();
        if (flags.Count > 0)
        {
            if (_flagTables)
                edits.Add((_text.Length, 0, (_text.EndsWith('\n') ? "" : line) + $"{line}# Added by Ocarina Forge.{line}"
                    + string.Concat(flags.Select(flag => $"[[{Flags}]]{line}id = {Quoted(flag)}{line}kind = \"switch\"{line}"))));
            else Put(Flags, flags.Select(flag => $"{{ id = {Quoted(flag)}, kind = \"switch\" }}").ToList());
            Say($"{flags.Count} save flag{(flags.Count == 1 ? "" : "s")}");
        }
        if (needs.Longshot is { } longshot)
        {
            if (longshot.Features.Except(List(Requires)).ToList() is { Count: > 0 } features)
            {
                Put(Requires, features.Select(Quoted).ToList());
                Say($"{Requires} with {string.Join(", ", features)}");
            }
            // (Longshot refuses a second entry about itself: the author's stays, and Older says so)
            if (longshot.Depends is { } release && !List(Dependencies).Any(LongshotNeeds.OfLongshot))
            {
                Put(Dependencies, [Quoted(release)]);
                Say($"{release} in {Dependencies}");
            }
            if (longshot.Nightly > 0 && !_values.ContainsKey(Nightly))
            {
                string first = longshot.Nightly.ToString(CultureInfo.InvariantCulture);
                top.Add($"{Nightly} = {first}");
                Say($"{Nightly} = {first}");
            }
        }
        if (top.Count > 0)
        {
            // (before any table, whose keys they would be, and after the schema's line, which has to be the first)
            int at = _text.StartsWith(Bom, StringComparison.Ordinal) ? 1 : 0;
            string before = "";
            if (_text.AsSpan(at).StartsWith("#:schema"))
            {
                int end = _text.IndexOf('\n', at);
                at = end < 0 ? _text.Length : end + 1;
                before = end < 0 ? line : "";
            }
            // (first of what goes in at one place)
            edits.Insert(0, (at, 0, $"{before}# Added by Ocarina Forge.{line}{string.Join(line, top)}{line}{line}"));
        }
        if (edits.Count == 0) return _data;

        var text = new StringBuilder(_text);
        // (from the end, so that a place stays where it was read; of two at one place the first comes out first)
        foreach (var edit in edits.Select((edit, order) => (edit, order)).OrderByDescending(item => item.edit.At)
            .ThenByDescending(item => item.order).Select(item => item.edit))
            text.Remove(edit.At, edit.Length).Insert(edit.At, edit.Text);
        return new UTF8Encoding(false).GetBytes(text.ToString());

        // Items at the start of a list: at its end a comma can be missing, or stand after a comment.
        void Put(string key, List<string> items)
        {
            string list = string.Join(", ", items);
            if (!_values.TryGetValue(key, out var had)) top.Add($"{key} = [{list}]");
            else
                edits.Add((had.Start + 1, 0, list + (had.Items.Count == 0 ? "" : _text[had.Start + 1] is '\r' or '\n' ? "," : ", ")));
        }
    }

    /// <summary>
    /// What the author's file says of the Longshot the mod runs on that lets in one too old for it, in words, or null. Forge
    /// does not change what is there.
    /// </summary>
    public string? Older(LongshotNeeds needs)
    {
        var said = new List<string>();
        if (List(Dependencies).FirstOrDefault(LongshotNeeds.OfLongshot) is { } release && !needs.KeptBy(release)) said.Add($"{release} in {Dependencies}");
        if (Number(Nightly) is { } nightly && nightly < needs.Nightly) said.Add($"{Nightly} = {nightly.ToString(CultureInfo.InvariantCulture)}");
        return said.Count == 0 ? null : $"{string.Join(" and ", said)}, and the mod needs {needs.Words}";
    }

    static string Quoted(string value) => LongshotManifest.Quoted(value);

    void Read()
    {
        var reader = new TomlReader(_text);
        foreach (var entry in reader.Entries())
        {
            string first = entry.Key[0];
            bool needed = Words.Contains(first) || Lists.Contains(first) || first is Flags or FlagsMax or Nightly;
            if (entry.Table is not null)
            {
                // [[saveFlags]], one table a flag: the ids are read with its keys below. A table of another needed name is no value of it.
                if (first == Flags && entry.Table.Many && entry.Key.Count == 1)
                {
                    if (_values.ContainsKey(Flags)) throw reader.Wrong(entry.At, $"{Flags} is there twice");
                    _flagTables = true;
                }
                else if (needed && !(first == Flags && _flagTables)) throw reader.Wrong(entry.At, $"{first} is a table");
                continue;
            }
            if (entry.In is { } table)
            {
                if (table is [Flags] && entry.Key is ["id"])
                {
                    if (entry.Value!.Kind != TomlKind.Text) throw reader.Wrong(entry.At, $"the id of one of the {Flags} is not a text");
                    _flags.Add(entry.Value.Text);
                }
                continue;
            }
            if (!needed) continue;
            var value = entry.Value!;
            if (entry.Key.Count > 1 || !(Words.Contains(first) ? value.Kind == TomlKind.Text
                    : first is FlagsMax or Nightly ? value.Kind == TomlKind.Other && value.Text.All(c => char.IsAsciiDigit(c) || c is '_' or '+')
                    : value.Kind == TomlKind.List))
                throw reader.Wrong(entry.At, $"{first} is not {(Words.Contains(first) ? "a text" : first is FlagsMax or Nightly ? "a number" : "a list")}");
            if (Lists.Contains(first) && value.Items.Any(item => item.Kind != TomlKind.Text))
                throw reader.Wrong(entry.At, $"{first} has something that is not a text");
            if (first == Flags)
                foreach (var flag in value.Items)
                    _flags.Add(flag.Fields?.GetValueOrDefault("id") is { Kind: TomlKind.Text } id ? id.Text
                        : throw reader.Wrong(entry.At, $"one of the {Flags} has no id"));
            _values[first] = value;
        }
    }
}

enum TomlKind { Text, List, Table, Other }

/// <summary>A value and its place in the text.</summary>
/// <param name="Key">Where the key it was given to starts.</param>
/// <param name="Text">A string's own text, or how a number, a date or a truth value is written.</param>
sealed record TomlValue(TomlKind Kind, int Start, int End, string Text, IReadOnlyList<TomlValue> Items,
    IReadOnlyDictionary<string, TomlValue>? Fields = null, int Key = 0);

/// <summary>A <c>[table]</c>'s head, or with <paramref name="Many"/> a <c>[[table]]</c>'s.</summary>
sealed record TomlHead(bool Many);

/// <summary>A key with its value, or a table's head.</summary>
/// <param name="In">The table the key is in, or null at the top of the file.</param>
sealed record TomlEntry(int At, IReadOnlyList<string> Key, TomlValue? Value, TomlHead? Table, IReadOnlyList<string>? In);

sealed class TomlException(string message) : Exception(message);

/// <summary>
/// Reads TOML for the places of its keys and values, which is what a change of a file that keeps the rest of it needs. It
/// stops at the first thing it does not know, so a file it reads to the end is one whose places it has right.
/// </summary>
sealed class TomlReader(string text)
{
    int _at = text.StartsWith('\uFEFF') ? 1 : 0;

    public TomlException Wrong(int at, string what) => new($"line {text.AsSpan(0, Math.Min(at, text.Length)).Count('\n') + 1}: {what}");

    char Next => _at < text.Length ? text[_at] : '\0';
    bool Is(string what) => text.AsSpan(_at).StartsWith(what, StringComparison.Ordinal);

    public IEnumerable<TomlEntry> Entries()
    {
        IReadOnlyList<string>? table = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            Space(lines: true);
            if (_at >= text.Length) yield break;
            int start = _at;
            if (Next == '[')
            {
                bool many = Is("[[");
                _at += many ? 2 : 1;
                var name = Key();
                Take(many ? "]]" : "]", "a table's name does not end");
                LineEnd();
                // (what is in the next [[table]] of a name is not the last one's again)
                string path = Path(name);
                if (many) seen.RemoveWhere(key => key.TrimStart('[') is var had && (had.StartsWith(path + "\n", StringComparison.Ordinal)
                    || had.StartsWith(path + "\u0001", StringComparison.Ordinal)));
                else if (!seen.Add("[" + path)) throw Wrong(start, $"the table {string.Join('.', name)} is there twice");
                table = name;
                yield return new TomlEntry(start, name, null, new TomlHead(many), null);
                continue;
            }
            var (key, value) = Pair();
            LineEnd();
            if (!seen.Add((table is null ? "" : Path(table) + "\n") + Path(key))) throw Wrong(start, $"{string.Join('.', key)} is there twice");
            yield return new TomlEntry(start, key, value with { Key = start }, null, table);
        }
        static string Path(IReadOnlyList<string> name) => string.Join('\u0001', name);
    }

    (IReadOnlyList<string> Key, TomlValue Value) Pair()
    {
        var key = Key();
        Take("=", "this is neither a key with a value nor a table");
        Space();
        return (key, Value());
    }

    /// <summary>Passes over blanks, and with <paramref name="lines"/> over line ends and comments too.</summary>
    void Space(bool lines = false)
    {
        while (_at < text.Length)
            if (Next is ' ' or '\t') _at++;
            else if (lines && Next == '\n') _at++;
            else if (lines && Is("\r\n")) _at += 2;
            else if (lines && Next == '#') Comment();
            else return;
    }

    void Comment()
    {
        while (_at < text.Length && Next != '\n' && !Is("\r\n"))
        {
            if (char.IsControl(Next) && Next != '\t') throw Wrong(_at, "a comment has a control character");
            _at++;
        }
    }

    void LineEnd()
    {
        Space();
        if (Next == '#') Comment();
        if (_at < text.Length && Next != '\n' && !Is("\r\n")) throw Wrong(_at, "something stands after the end of a value or name");
    }

    void Take(string what, string otherwise)
    {
        Space();
        if (!Is(what)) throw Wrong(_at, otherwise);
        _at += what.Length;
    }

    /// <summary><c>content</c>, <c>"content"</c>, <c>game.builds</c>.</summary>
    IReadOnlyList<string> Key()
    {
        var parts = new List<string>();
        while (true)
        {
            Space();
            int start = _at;
            if (Next is '"' or '\'')
            {
                if (Is("\"\"\"") || Is("'''")) throw Wrong(_at, "a key is not a text of several lines");
                parts.Add(String().Text);
            }
            else
            {
                while (char.IsAsciiLetterOrDigit(Next) || Next is '_' or '-') _at++;
                if (_at == start) throw Wrong(_at, "this is neither a key with a value nor a table");
                parts.Add(text[start.._at]);
            }
            Space();
            if (Next != '.') return parts;
            _at++;
        }
    }

    TomlValue Value()
    {
        int start = _at;
        switch (Next)
        {
            case '"' or '\'': return String();
            case '[':
                _at++;
                var items = new List<TomlValue>();
                while (true)
                {
                    Space(lines: true);
                    if (Next == ']') break;
                    if (_at >= text.Length) throw Wrong(start, "a list has no end");
                    items.Add(Value());
                    Space(lines: true);
                    if (Next == ',') { _at++; continue; }
                    if (Next != ']') throw Wrong(_at < text.Length ? _at : start, "a list has no end, or no comma between two items");
                }
                return new TomlValue(TomlKind.List, start, ++_at, "", items);
            case '{':
                _at++;
                var fields = new Dictionary<string, TomlValue>(StringComparer.Ordinal);
                while (true)
                {
                    // (since TOML 1.1, which Longshot reads, an inline table can be of several lines and end in a comma)
                    Space(lines: true);
                    if (Next == '}') break;
                    if (_at >= text.Length) throw Wrong(start, "a table in { } has no end");
                    int at = _at;
                    var (key, value) = Pair();
                    if (!fields.TryAdd(string.Join('.', key), value)) throw Wrong(at, $"{string.Join('.', key)} is there twice");
                    Space(lines: true);
                    if (Next == ',') { _at++; continue; }
                    if (Next != '}') throw Wrong(_at < text.Length ? _at : start, "a table in { } has no end, or no comma between two keys");
                }
                return new TomlValue(TomlKind.Table, start, ++_at, "", [], fields);
        }
        // A number, a truth value, or a date, which can have a blank before its time.
        while (char.IsAsciiLetterOrDigit(Next) || Next is '+' or '-' or '_' or '.' or ':'
            || Next == ' ' && _at - start == 10 && text[start + 4] == '-' && _at + 1 < text.Length && char.IsAsciiDigit(text[_at + 1])) _at++;
        string word = text[start.._at];
        if (word is not ("true" or "false" or "inf" or "nan" or "+inf" or "-inf" or "+nan" or "-nan")
            && !(word.Length > 0 && (char.IsAsciiDigit(word[0]) || word.Length > 1 && word[0] is '+' or '-' && char.IsAsciiDigit(word[1]))))
            throw Wrong(start, "a value is missing, or is not one Forge knows");
        return new TomlValue(TomlKind.Other, start, _at, word, []);
    }

    /// <summary>A string of any of the four kinds: <c>"</c> and <c>"""</c> with escapes, <c>'</c> and <c>'''</c> without.</summary>
    TomlValue String()
    {
        int start = _at;
        char quote = Next;
        string three = new(quote, 3);
        bool many = Is(three);
        _at += many ? 3 : 1;
        // (a line end right after the opening is not the text's)
        if (many) _at += Is("\r\n") ? 2 : Next == '\n' ? 1 : 0;
        var value = new StringBuilder();
        while (true)
        {
            if (_at >= text.Length) throw Wrong(start, "a text has no end");
            char c = Next;
            if (c == quote && (!many || Is(three)))
            {
                _at += many ? 3 : 1;
                // (up to two more quotes before the closing three are the text's)
                for (int more = 0; many && more < 2 && Next == quote; more++, _at++) value.Append(quote);
                return new TomlValue(TomlKind.Text, start, _at, value.ToString(), []);
            }
            if (c == '\\' && quote == '"') { Escape(value, many); continue; }
            if (many && Is("\r\n")) { value.Append("\r\n"); _at += 2; continue; }
            if (char.IsControl(c) && c != '\t' && !(many && c == '\n'))
                throw Wrong(start, c is '\n' or '\r' ? "a text has no end on its line" : "a text has a control character");
            value.Append(c);
            _at++;
        }
    }

    void Escape(StringBuilder value, bool many)
    {
        int start = _at++;
        char c = Next;
        _at++;
        int digits = c switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
        if (digits > 0)
        {
            if (_at + digits > text.Length || !uint.TryParse(text.AsSpan(_at, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint code)
                || !Rune.IsValid(code)) throw Wrong(start, "a text has an unknown \\ in it");
            value.Append(new Rune(code).ToString());
            _at += digits;
            return;
        }
        if ("\"\\bfnrte".IndexOf(c) is >= 0 and var known)
        {
            value.Append("\"\\\b\f\n\r\t\u001b"[known]);
            return;
        }
        // A \ at a line's end joins the next line to it.
        _at = start + 1;
        Space();
        if (!many || Next != '\n' && !Is("\r\n")) throw Wrong(start, "a text has an unknown \\ in it");
        while (Next is ' ' or '\t' or '\n' or '\r') _at++;
    }
}
