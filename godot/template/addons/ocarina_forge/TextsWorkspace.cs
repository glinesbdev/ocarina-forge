using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Dialog tab's Game texts page: the game's own texts (the areas' names on the card shown on entering one, the screens' fixed texts,
/// any other text), each with a box for the project's words. A text written here goes to every language, unless a
/// language is given its own. Kept in <c>mod/texts.json</c> (<see cref="TextEdits"/>) and exported as texts patches.
/// It sits beside the Dialog page in the main screen, not in a tab of its own: another tab button would make the editor
/// too wide for a 1280-pixel window.
/// </summary>
[Tool]
public partial class TextsWorkspace : HSplitContainer, IModFileUser
{
    const string AreaFile = "LocationMsg/Location", ScreenFolder = "LayoutMsg";
    const int MostShown = 1000;

    enum View { Areas, Screens, All, Changed }

    static readonly Dictionary<string, string> LanguageNames = new(StringComparer.Ordinal)
    {
        ["de_DE"] = "German", ["en_GB"] = "English (UK)", ["en_US"] = "English (US)", ["es_ES"] = "Spanish (Spain)",
        ["es_MX"] = "Spanish (Latin America)", ["fr_CA"] = "French (Canada)", ["fr_FR"] = "French (France)",
        ["it_IT"] = "Italian", ["ja_JP"] = "Japanese", ["ko_KR"] = "Korean", ["nl_NL"] = "Dutch", ["pl_PL"] = "Polish",
        ["pt_BR"] = "Portuguese (Brazil)", ["ru_RU"] = "Russian", ["zh_CN"] = "Chinese (Simplified)",
        ["zh_TW"] = "Chinese (Traditional)",
    };

    readonly OptionButton _view = new() { Name = "View", TooltipText = "Which of the game's texts to list" };
    readonly OptionButton _screen = new() { Name = "Screen", Visible = false, FitToLongestItem = false, ClipText = true,
        TooltipText = "The screen whose fixed texts to list (the game's LayoutMsg files)" };
    readonly LineEdit _search = new() { Name = "Search", PlaceholderText = "Search the texts or their labels", ClearButtonEnabled = true };
    readonly OptionButton _shownIn = new() { Name = "ShownIn", TooltipText = "The language the game's texts are shown in" };
    readonly ItemList _list = new() { Name = "Texts", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true,
        CustomMinimumSize = new Vector2(0, 200) };
    readonly Label _count = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };

    readonly Label _key = new() { Text = "Pick a text", AutowrapMode = TextServer.AutowrapMode.Arbitrary };
    /// <summary>The game's text with its colours drawn (MessageMarkup's colours, as the Dialog tab's cards).</summary>
    readonly RichTextLabel _game = new() { Name = "GameText", BbcodeEnabled = true, FitContent = true,
        CustomMinimumSize = new Vector2(200, 0) };
    readonly Godot.Button _fromGame = ForgeUi.Button(ForgeButtonKind.Secondary, "Start from the game's text", "Duplicate",
        "Puts the game's text, with its colours and other tags, in the box you last typed in, to change its words", "FromGame");
    readonly Godot.Button _highlight = ForgeUi.Button(ForgeButtonKind.Secondary, "Key word colour", "ColorPick",
        "Puts the selected words in the colour the game gives places and items, as {color:highlight}...{/color}", "Highlight");
    /// <summary>Your text for the shown language as the game would colour it.</summary>
    readonly RichTextLabel _preview = new() { Name = "Preview", BbcodeEnabled = true, FitContent = true,
        CustomMinimumSize = new Vector2(200, 0) };
    readonly TextEdit _every = new()
    {
        Name = "Every", CustomMinimumSize = new Vector2(0, 90), WrapMode = TextEdit.LineWrappingMode.Boundary,
        PlaceholderText = "Empty: the game's own text.",
    };
    readonly OptionButton _oneLanguage = new() { Name = "OneLanguage", TooltipText = "A language to give a text of its own" };
    readonly TextEdit _one = new()
    {
        Name = "One", CustomMinimumSize = new Vector2(0, 70), WrapMode = TextEdit.LineWrappingMode.Boundary,
        PlaceholderText = "Empty: the text for every language.",
    };
    readonly Label _languagesSet = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly Label _note = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0),
        Modulate = ForgeUi.Role(ForgeRole.If) };
    readonly Godot.Button _restore = ForgeUi.Button(ForgeButtonKind.Secondary, "Use the game's text again", "Reload",
        "Takes out your text for this label in every language", "Restore");
    readonly VBoxContainer _editor = new() { Visible = false };
    readonly ForgeFooter _footer = new();
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly Godot.Timer _later = new() { OneShot = true, WaitTime = 0.6 };

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    readonly Dictionary<string, GameLines> _lines = new(StringComparer.Ordinal);
    List<string> _locales = [];
    /// <summary>The texts of the project as shown here: those of the file, with what is typed.</summary>
    Dictionary<string, OwnText> _edits = new(StringComparer.Ordinal);
    /// <summary>The texts as the file had them when it was last read or written.</summary>
    Dictionary<string, OwnText> _read = new(StringComparer.Ordinal);
    /// <summary>What was changed here and is not written yet, by its key: null for a text taken out.</summary>
    readonly Dictionary<string, OwnText?> _typed = new(StringComparer.Ordinal);
    readonly OpenCopy _file = new();
    List<(string Key, string Text)> _all = [];
    string? _allLocale;
    string? _open;
    bool _loading;
    /// <summary>The project's new maps' places, each with the game's place its maps are made from.</summary>
    Dictionary<string, string?> _places = new(StringComparer.Ordinal);
    TextEdit? _typing;

    /// <summary>Conversations was pressed: the plugin shows the Dialog page in this one's place.</summary>
    public event Action? Back;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(ForgeUi.Px(250), 0) };
        left.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        var back = ForgeUi.Button(ForgeButtonKind.Secondary, "Conversations", "RichTextLabel",
            "Back to the game's conversations", "Conversations");
        back.Pressed += () => { Try(Flush); Back?.Invoke(); };
        left.AddChild(back);
        left.AddChild(ForgeUi.Title("The game's texts"));
        foreach (string name in new[] { "Area names", "Screen texts", "All texts", "Changed" }) _view.AddItem(name);
        left.AddChild(_view);
        left.AddChild(_screen);
        left.AddChild(_search);
        var shown = new HBoxContainer();
        shown.AddChild(new Label { Text = "Shown in" });
        _shownIn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        shown.AddChild(_shownIn);
        left.AddChild(shown);
        left.AddChild(_list);
        left.AddChild(_count);
        AddChild(left);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        _key.AddThemeFontSizeOverride("font_size", ForgeUi.Px(16));
        right.AddChild(_key);
        var game = new ForgeCard("The game's text", editable: false);
        game.Body.AddChild(_game);
        _editor.AddChild(game);
        var every = new ForgeCard("Your text, in every language", editable: false);
        every.Body.AddChild(_every);
        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        tools.AddChild(_fromGame);
        tools.AddChild(_highlight);
        every.Body.AddChild(tools);
        every.Body.AddChild(_preview);
        _editor.AddChild(every);
        var one = new ForgeCard("A language's own text", editable: false);
        one.Body.AddChild(_oneLanguage);
        one.Body.AddChild(_one);
        one.Body.AddChild(_languagesSet);
        _editor.AddChild(one);
        _editor.AddChild(_note);
        _editor.AddChild(_restore);
        right.AddChild(_editor);
        right.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        right.AddChild(new Label
        {
            Name = "RestartNote", Text = TextEdits.RestartNote, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(200, 0), Modulate = ForgeUi.Role(ForgeRole.If),
        });
        right.AddChild(_status);
        right.AddChild(_footer);
        AddChild(right);
        AddChild(_later);
        AddToGroup(ModFileWatch.Group);
        _footer.Idle("Your texts are kept in mod/texts.json and exported as texts patches.");

        _view.ItemSelected += _ => Try(() => { Flush(); Fill(); });
        _screen.ItemSelected += _ => Try(Fill);
        _search.TextChanged += _ => Try(Fill);
        _shownIn.ItemSelected += _ => Try(() => { Fill(); ShowOpen(); });
        _list.ItemSelected += index => Try(() => Open(_list.GetItemMetadata((int)index).AsString()));
        _every.TextChanged += Changed;
        _one.TextChanged += Changed;
        // The colour and the game's text go into the box last typed in (the button takes the focus from it).
        _every.FocusEntered += () => _typing = _every;
        _one.FocusEntered += () => _typing = _one;
        _fromGame.Pressed += () => Try(FromGame);
        _highlight.Pressed += () => Try(HighlightSelection);
        _oneLanguage.ItemSelected += _ => Try(ShowOne);
        _restore.Pressed += () => Try(Restore);
        _later.Timeout += () => Try(Flush);
    }

    /// <summary>The page came to the front: the project's texts are read again, as a file may have changed.</summary>
    public void Shown() => Try(Refresh);

    void Refresh()
    {
        var dump = Dump();
        _places = NewMaps.Places(dump, ManifestStore.LoadRequest(_project))
            .ToDictionary(place => place.Place, place => place.From, StringComparer.Ordinal);
        _file.Took(TextEdits.File(_project));
        var (edits, problems) = TextEdits.Read(_project);
        // (a file that cannot be read at all, such as one git left half merged, leaves what is shown)
        Take(edits.Count == 0 && problems.Count > 0 ? _read : edits.ToDictionary(edit => edit.Key, StringComparer.Ordinal));
        _status.Text = string.Join("\n", problems);
        if (_shownIn.ItemCount == 0)
        {
            _loading = true;
            foreach (string locale in _locales)
            {
                _shownIn.AddItem(Language(locale));
                _oneLanguage.AddItem(Language(locale));
            }
            int english = Math.Max(0, _locales.IndexOf("en_US"));
            _shownIn.Select(english);
            _oneLanguage.Select(english);
            _loading = false;
        }
        if (_screen.ItemCount == 0)
            foreach (string file in Lines().Files(ScreenFolder)) _screen.AddItem(file[(ScreenFolder.Length + 1)..]);
        Fill();
        ShowOpen();
    }

    /// <summary>Shows the file's texts, with what is typed and not written yet over them.</summary>
    void Take(Dictionary<string, OwnText> read)
    {
        _read = read;
        _edits = new(read, StringComparer.Ordinal);
        foreach (var (key, edit) in _typed)
            if (edit is null) _edits.Remove(key);
            else _edits[key] = edit;
    }

    /// <summary>The texts' file was changed by something else than this page: it is read again, once what is typed is written among it.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (path != $"res://{ModOverlay.Folder}/{TextEdits.FileName}" || _project.Length == 0 || !_file.Changed) return;
        Try(() =>
        {
            Flush();
            if (!IsVisibleInTree()) return;
            Refresh();
            if (_status.Text.Length == 0) _status.Text = $"{ModOverlay.Folder}/{TextEdits.FileName} was changed outside this page, so it was read again.";
        });
    }

    DumpFolder Dump()
    {
        string path = ManifestStore.LoadRequest(_project).Dump;
        if (_dump is not null && path == _dumpPath) return _dump;
        _dump = DumpFolder.Open(path);
        _dumpPath = path;
        _lines.Clear();
        _all = [];
        _allLocale = null;
        _locales = GameText.Discover(_dump).Select(archive => archive.Locale).ToList();
        return _dump;
    }

    string ShownLocale => _shownIn.Selected >= 0 && _shownIn.Selected < _locales.Count ? _locales[_shownIn.Selected] : "en_US";

    GameLines Lines(string? locale = null)
    {
        locale ??= ShownLocale;
        if (!_lines.TryGetValue(locale, out var lines)) _lines[locale] = lines = new GameLines(Dump(), locale);
        return lines;
    }

    static string Language(string locale) => LanguageNames.GetValueOrDefault(locale, locale);

    // ---- the list ----

    /// <summary>Lists the texts of the chosen view that match the search, the selected one kept selected.</summary>
    void Fill()
    {
        var view = (View)Math.Max(0, _view.Selected);
        _screen.Visible = view == View.Screens;
        var lines = Lines();
        IEnumerable<(string Key, string Text)> texts = view switch
        {
            View.Areas => Of(lines, AreaFile).Concat(Places(lines)),
            View.Screens when _screen.Selected >= 0 => Of(lines, $"{ScreenFolder}/{_screen.GetItemText(_screen.Selected)}"),
            View.All => All(lines),
            View.Changed => _edits.Keys.Order(StringComparer.Ordinal).Select(key => (key, lines.Plain(key) ?? "")),
            _ => [],
        };
        string search = _search.Text.Trim();
        if (search.Length > 0)
            texts = texts.Where(text => text.Key.Contains(search, StringComparison.OrdinalIgnoreCase)
                || text.Text.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (_edits.TryGetValue(text.Key, out var edit) && (edit.For(ShownLocale) ?? "").Contains(search,
                    StringComparison.OrdinalIgnoreCase)));
        var matched = texts.ToList();
        _list.Clear();
        foreach (var (key, text) in matched.Take(MostShown))
        {
            string label = key[(key.IndexOf(':') + 1)..];
            string shown = view is View.All or View.Changed ? key : label;
            string line = $"{shown}: {OneLine(text)}";
            if (_edits.TryGetValue(key, out var edit) && edit.For(ShownLocale) is { } yours) line += $"  →  {OneLine(yours)}";
            int index = _list.AddItem(line);
            _list.SetItemMetadata(index, key);
            _list.SetItemTooltip(index, key);
            if (key == _open) _list.Select(index);
        }
        _count.Text = matched.Count > MostShown ? $"{MostShown} of {matched.Count} shown: search to narrow them."
            : matched.Count == 1 ? "1 text" : $"{matched.Count} texts";
    }

    static IEnumerable<(string Key, string Text)> Of(GameLines lines, string file) =>
        lines.Labels(file).Select(item => ($"{file}:{item.Label}", item.Text));

    /// <summary>
    /// The new maps' places, after the game's: each shows the name of the place it is made from until it is given its
    /// own. Naming one makes its maps a place of their own (<see cref="NewMaps.SetPlace"/>).
    /// </summary>
    IEnumerable<(string Key, string Text)> Places(GameLines lines) =>
        _places.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (TextEdits.PlaceKey(pair.Key),
            $"(new map) {SourceName(lines, pair.Value)}"));

    static string SourceName(GameLines lines, string? from) =>
        from is not null && lines.Text(TextEdits.PlaceKey(from)) is { } name ? $"as {name}" : "no place of its own";

    bool IsNewPlace(string key) => TextEdits.IsPlace(key) && _places.ContainsKey(key[(key.IndexOf(':') + 1)..]);

    /// <summary>Every text of the shown language, read once a language.</summary>
    List<(string Key, string Text)> All(GameLines lines)
    {
        if (_allLocale == lines.Locale) return _all;
        _all = lines.Files().SelectMany(file => Of(lines, file)).ToList();
        _allLocale = lines.Locale;
        return _all;
    }

    static string OneLine(string text)
    {
        string line = text.Replace("\r", "").Replace('\n', ' ').Trim();
        return line.Length > 80 ? line[..80] + "…" : line;
    }

    // ---- the open text ----

    void Open(string key)
    {
        Flush();
        _open = key;
        ShowOpen();
    }

    void ShowOpen()
    {
        _editor.Visible = _open is not null;
        if (_open is null)
        {
            _key.Text = "Pick a text";
            return;
        }
        _loading = true;
        _key.Text = _open;
        if (IsNewPlace(_open))
        {
            string place = _open[(_open.IndexOf(':') + 1)..];
            string? from = _places[place];
            string source = from is not null && Lines().Text(TextEdits.PlaceKey(from)) is { } name
                ? $"{Drawn(name)} ({from}), the place it is made from" : "no name: its source map is no place";
            _game.Text = $"A new map's place. Until you name it here, the map is {source}. Your name makes it a place "
                + "of its own: its name shows on the save list and on the small card of its areas. "
                + "\"Use the game's text again\" makes it its source's place again.";
        }
        else
            _game.Text = Lines().Text(_open) is { } text ? $"{Drawn(text)}\n({Language(ShownLocale)})"
                : $"{Language(ShownLocale)} has no text with this label.";
        var edit = _edits.GetValueOrDefault(_open);
        Fill(_every, edit?.Text ?? "");
        _loading = false;
        ShowOne();
    }

    /// <summary>Puts a text in a box. One that has it already keeps its caret.</summary>
    static void Fill(TextEdit box, string text)
    {
        if (box.Text != text) box.Text = text;
    }

    string OneLocale => _oneLanguage.Selected >= 0 && _oneLanguage.Selected < _locales.Count
        ? _locales[_oneLanguage.Selected] : "en_US";

    void ShowOne()
    {
        if (_open is null) return;
        _loading = true;
        var edit = _edits.GetValueOrDefault(_open);
        Fill(_one, edit?.Languages?.GetValueOrDefault(OneLocale) ?? "");
        _loading = false;
        Describe();
    }

    /// <summary>A text (the game's, or one in the boxes) as BBCode with its colours drawn, its boxes a blank line apart.</summary>
    static string Drawn(string text) => string.Join("\n\n", MessageMarkup.Pages(TextEdits.Markers(text.Replace("\r\n", "\n"))));

    /// <summary>The words a text shows, without its tags.</summary>
    static string VisibleWords(string text) =>
        System.Text.RegularExpressions.Regex.Replace(Drawn(text), @"\[/?color[^\]]*\]", "").Replace("[lb]", "[");

    /// <summary>The game's text, with its colours and other tags, in the box last typed in, to change its words.</summary>
    void FromGame()
    {
        if (_open is null || Lines().Text(_open) is not { } text) return;
        var box = _typing ?? _every;
        box.Text = TextEdits.Readable(text);
        box.GrabFocus();
        Changed();
    }

    /// <summary>The selected words of the box last typed in, in the game's key-word colour.</summary>
    void HighlightSelection()
    {
        if (_open is null) return;
        var box = _typing ?? _every;
        if (box.HasSelection())
        {
            string words = box.GetSelectedText();
            box.DeleteSelection();
            box.InsertTextAtCaret(TextEdits.Highlight + words + TextEdits.ColourEnd);
        }
        else
        {
            box.InsertTextAtCaret(TextEdits.Highlight + TextEdits.ColourEnd);
            _status.Text = "Type the coloured words between {color:highlight} and {/color}, or select words first.";
        }
        box.GrabFocus();
        Changed();
    }

    /// <summary>Which languages have their own text, and what Longshot would not take or may not fit.</summary>
    void Describe()
    {
        if (_open is null) return;
        var edit = Current();
        var own = edit.Languages?.Where(pair => pair.Value.Length > 0).Select(pair => Language(pair.Key)).ToList() ?? [];
        _languagesSet.Text = own.Count == 0 ? "No language has its own text." : "Own text: " + string.Join(", ", own) + ".";
        var notes = new List<string>();
        foreach (string text in new[] { edit.Text }.Concat(edit.Languages?.Values ?? []).Where(text => text.Length > 0).Distinct())
            if (GameTextEdits.ToPatchText(TextEdits.Markers(text.Replace("\r\n", "\n")), out string problem) is null)
                notes.Add($"Not exported: \"{OneLine(text)}\" has {problem}.");
        var yours = edit.For(ShownLocale);
        _preview.Text = yours is null ? "" : $"As the game shows it: {Drawn(yours)}";
        _preview.Visible = yours is not null && yours.Contains('{');
        string file = _open[.._open.IndexOf(':')];
        int longest = Lines().Labels(file).Select(item => item.Text.Length).DefaultIfEmpty(0).Max();
        if (yours is { } shown && longest > 0 && VisibleWords(shown).Length > longest)
            notes.Add($"Longer than any of the game's own texts in this file ({longest} characters in "
                + $"{Language(ShownLocale)}): it may not fit where the game shows it.");
        _note.Text = string.Join("\n", notes);
        _note.Visible = notes.Count > 0;
    }

    /// <summary>The open text as the boxes hold it.</summary>
    OwnText Current()
    {
        var held = _edits.GetValueOrDefault(_open!);
        var languages = new SortedDictionary<string, string>(
            held?.Languages?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? [], StringComparer.Ordinal);
        if (_one.Text.Length > 0) languages[OneLocale] = _one.Text;
        else languages.Remove(OneLocale);
        int colon = _open!.IndexOf(':');
        return new OwnText(_open[..colon], _open[(colon + 1)..], _every.Text, languages.Count > 0 ? languages : null);
    }

    void Changed()
    {
        if (_loading || _open is null) return;
        var edit = Current();
        if (edit.Empty) _edits.Remove(edit.Key);
        else _edits[edit.Key] = edit;
        _typed[edit.Key] = edit.Empty ? null : edit;
        _later.Start();
        Describe();
    }

    void Restore()
    {
        if (_open is null) return;
        _edits.Remove(_open);
        _typed[_open] = null;
        Flush();
        ShowOpen();
        Fill();
    }

    /// <summary>Writes what is typed and not yet written, among the texts the file has now.</summary>
    public void Flush()
    {
        if (_typed.Count == 0) return;
        _later.Stop();
        try
        {
            var (edits, said) = TextEdits.Merge(_project, _typed, _read);
            _file.Took(TextEdits.File(_project));
            Take(edits);
            ModFileWatch.Tell(said);
            // A new map's place is its own while it has a name here.
            foreach (string place in _places.Keys)
                NewMaps.SetPlace(_project, place, _edits.TryGetValue(TextEdits.PlaceKey(place), out var named) && !named.Empty);
            _typed.Clear();
            _footer.Saved(tip: "Written to mod/texts.json");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _footer.NotSaved(ex.Message);
            return;
        }
        if (IsInsideTree()) Fill();
    }

    /// <summary>The page closes: what is typed is written, or kept in the backups when the file cannot take it.</summary>
    public void Close()
    {
        Flush();
        if (_typed.Count == 0) return;
        try
        {
            string typed = string.Concat(_typed.Select(pair => $"{pair.Key}\n{System.Text.Json.JsonSerializer.Serialize(pair.Value)}\n"));
            GD.PushWarning($"mod/texts.json could not take what you typed last. It is in "
                + $"{OpenCopy.Keep(_project, TextEdits.File(_project), System.Text.Encoding.UTF8.GetBytes(typed))}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GD.PushError(ex.Message); }
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException
            or ImportException)
        {
            _status.Text = ex.Message;
        }
    }
}
