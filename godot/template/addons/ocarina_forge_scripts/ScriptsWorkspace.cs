using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Scripts tab: the TypeScript files of the project's mod (<c>mod/src</c>), an editor for them, the permissions they
/// ask the player for, and Longshot's own check of them. The game compiles the files itself when it loads them, so
/// nothing is built here. The Blocks button shows the mod's Blocks (<see cref="BlocksPanel"/>) in place of the editor.
/// </summary>
public partial class ScriptsWorkspace : HSplitContainer, IModFileUser
{
    readonly BlocksPanel _blocks = new() { Visible = false };
    readonly Button _blocksButton = new()
    {
        Text = "Blocks", ToggleMode = true,
        TooltipText = "Make behaviour of your own from sentences: when a flag changes, if the value is..., then write to the log. The code they make is shown beside them.",
    };
    /// <summary>What Blocks takes the place of: the script editor, and the builder its check uses.</summary>
    Control[] _editor = [];
    readonly ItemList _files = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, CustomMinimumSize = new Vector2(0, 120) };
    readonly MenuButton _new = new() { Text = "New script", Flat = false, TooltipText = "A script from a starting point" };
    readonly Godot.Button _delete = ForgeUi.Button(ForgeButtonKind.Danger, "Delete", "Remove", "Delete the open script", "DeleteScript");
    readonly VBoxContainer _permissions = new();
    readonly Godot.Button _detect = ForgeUi.Button(ForgeButtonKind.Secondary, "Add what the code needs", "Reload",
        "Ticks the permissions the scripts' imports and calls point to. A guess: the check is the judge.", "DetectPermissions");
    readonly LineEdit _program = new()
    {
        PlaceholderText = "longshot-builder.exe",
        TooltipText = "Longshot's builder, which checks the scripts the way the game will read them. Left empty, Forge looks where Longshot's docs install it. Not the game: longshot.exe and longshot-game.exe are refused.",
    };
    readonly Label _note = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly Godot.Button _undo = ForgeUi.Button(ForgeButtonKind.Secondary, "Undo", "UndoRedo",
        "Unticks what was added by itself. It is not added again until you press Add what the code needs.", "UndoPermissions");
    readonly ForgeFooter _footer = new();
    readonly Label _grant = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0),
        TooltipText = "Forge only lists what the mod asks for. Whether the mod may have it is the player's choice in the game.",
    };
    readonly Label _name = new() { Text = "No script open", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly Godot.Button _save = ForgeUi.Button(ForgeButtonKind.Secondary, "Save", "Save", "Write the open script now (Ctrl+S)", "SaveScript");
    readonly Godot.Button _check = ForgeUi.Button(ForgeButtonKind.Secondary, "Check", "Play", "Longshot's check of the scripts", "CheckScripts");
    readonly CodeEdit _code = new() { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, Editable = false };
    readonly ItemList _problems = new() { CustomMinimumSize = new Vector2(0, 130), AllowReselect = true };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly Godot.Timer _later = new() { OneShot = true, WaitTime = 0.8 };
    readonly Dictionary<string, CheckBox> _boxes = [];
    readonly ConfirmationDialog _confirm = new() { Title = "Delete this script?" };

    string _project = "";
    /// <summary>The colours of a script's words. Another text file has none.</summary>
    CodeHighlighter? _colours;
    /// <summary>The open file, by its path beside the scripts.</summary>
    string? _open;
    readonly OpenCopy _copy = new();
    bool _dirty, _loading, _checking, _recheck;
    int[] _marked = [];

    public override void _Ready()
    {
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _delete.Disabled = true;
        _undo.Visible = false;
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(ForgeUi.Px(250), 0) };
        left.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        left.AddChild(_blocksButton);
        left.AddChild(ForgeUi.Title("Scripts of your mod"));
        left.AddChild(_files);
        var row = new HBoxContainer();
        _new.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(_new);
        row.AddChild(_delete);
        left.AddChild(row);
        // The permissions and the builder are cards of the design language (see docs/research/editor-design-language.md).
        var allow = new ForgeCard("Asks the player to allow", editable: false);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 170), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        foreach (var permission in ModScripts.Catalog)
        {
            var box = new CheckBox { Text = permission.Name, TooltipText = permission.Told };
            string name = permission.Name;
            box.Toggled += on => Try(() => SavePermission(name, on));
            _boxes[permission.Name] = box;
            _permissions.AddChild(box);
        }
        scroll.AddChild(_permissions);
        allow.Body.AddChild(scroll);
        allow.Body.AddChild(_detect);
        allow.Body.AddChild(_note);
        allow.Body.AddChild(_undo);
        allow.Body.AddChild(_grant);
        left.AddChild(allow);
        var builder = new ForgeCard("Longshot builder", editable: false);
        builder.Body.AddChild(_program);
        left.AddChild(builder);
        AddChild(left);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.AddThemeFontSizeOverride("font_size", ForgeUi.Px(16));
        right.AddChild(_name);
        SetUpCode();
        right.AddChild(_code);
        right.AddChild(_problems);
        right.AddChild(_status);
        _footer.Controls.AddChild(_save);
        _footer.Controls.AddChild(_check);
        right.AddChild(_footer);
        AddChild(right);
        AddChild(_blocks);
        _editor = [right, builder];

        AddChild(_later);
        AddChild(_confirm);
        AddToGroup(ModFileWatch.Group);
        _confirm.Confirmed += () => Try(DeleteOpen);

        var menu = _new.GetPopup();
        for (int i = 0; i < ModScripts.Templates.Count; i++)
            menu.AddItem(ModScripts.Templates[i].Title, i);
        menu.IdPressed += id => Try(() => NewScript(ModScripts.Templates[(int)id]));
        _blocksButton.Toggled += on => Try(() =>
        {
            if (on) ShowBlocks();
            else
            {
                HideBlocks();
                Refresh();
            }
        });
        // Deferred: a word of a block is saved as its box loses the focus, which a click on the file list makes happen.
        _blocks.Written += () => Callable.From(BlocksWritten).CallDeferred();
        _files.ItemSelected += index => Try(() =>
        {
            string name = _files.GetItemText((int)index);
            HideBlocks();
            OpenFile(name);
        });
        _delete.Pressed += () =>
        {
            if (_open is null) return;
            _confirm.DialogText = $"{_open} is deleted from the mod's folder. This cannot be undone.";
            _confirm.PopupCentered();
        };
        _save.Pressed += () => Try(Flush);
        _check.Pressed += () => Try(CheckNow);
        _detect.Pressed += () => Try(DetectPermissions);
        _undo.Pressed += () => Try(() =>
        {
            ModScripts.UndoAdded(_project);
            ShowPermissions();
            _status.Text = "Took back what was added by itself. It is not added again until you press Add what the code needs.";
        });
        _program.TextSubmitted += _ => Try(SaveProgram);
        _program.FocusExited += () => Try(SaveProgram);
        _problems.ItemActivated += index => Try(() => GoToProblem((int)index));
        _later.Timeout += () => Try(AfterTyping);
        _code.TextChanged += () =>
        {
            if (_loading || _open is null) return;
            _dirty = true;
            _footer.State.Set(ForgeStatus.Muted, "Unsaved changes", "Saved by itself a moment after you stop typing.");
            _later.Start();
        };
        _code.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.S, CtrlPressed: true })
            {
                _code.AcceptEvent();
                Try(Flush);
            }
        };
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _status.Text = ex.Message;
        }
    }

    // ---- the code field ----

    static Color Setting(string key, Color fallback) =>
        EditorInterface.Singleton.GetEditorSettings().GetSetting(key).VariantType == Variant.Type.Color
            ? EditorInterface.Singleton.GetEditorSettings().GetSetting(key).AsColor() : fallback;

    static readonly string[] Keywords =
    [
        "const", "let", "var", "function", "class", "extends", "implements", "interface", "type", "enum", "namespace",
        "import", "export", "from", "as", "default", "new", "delete", "typeof", "instanceof", "in", "of", "void",
        "async", "static", "public", "private", "protected", "readonly", "abstract", "declare", "satisfies", "keyof",
        "null", "undefined", "true", "false", "this", "super", "get", "set",
    ];

    static readonly string[] ControlFlow =
        ["if", "else", "for", "while", "do", "switch", "case", "break", "continue", "return", "throw", "try", "catch", "finally", "await", "yield"];

    void SetUpCode()
    {
        _code.GuttersDrawLineNumbers = true;
        _code.IndentUseSpaces = true;
        _code.IndentSize = 2;
        _code.IndentAutomatic = true;
        _code.AutoBraceCompletionEnabled = true;
        _code.AutoBraceCompletionHighlightMatching = true;
        _code.HighlightCurrentLine = true;
        _code.MinimapDraw = true;
        _code.DrawTabs = true;
        _code.PlaceholderText = "Make a script with New script.";
        var theme = EditorInterface.Singleton.GetBaseControl();
        if (theme.GetThemeFont("source", "EditorFonts") is { } font)
        {
            _code.AddThemeFontOverride("font", font);
            _code.AddThemeFontSizeOverride("font_size", theme.GetThemeFontSize("source_size", "EditorFonts"));
        }
        _code.SyntaxHighlighter = _colours = Highlighter();
    }

    static CodeHighlighter Highlighter()
    {
        var keyword = Setting("text_editor/theme/highlighting/keyword_color", new Color(1f, 0.44f, 0.52f));
        var flow = Setting("text_editor/theme/highlighting/control_flow_keyword_color", new Color(1f, 0.55f, 0.8f));
        var comment = Setting("text_editor/theme/highlighting/comment_color", new Color(0.8f, 0.81f, 0.82f, 0.5f));
        var text = Setting("text_editor/theme/highlighting/text_color", new Color(0.8f, 0.81f, 0.82f));
        var highlighter = new CodeHighlighter
        {
            NumberColor = Setting("text_editor/theme/highlighting/number_color", new Color(0.63f, 1f, 0.88f)),
            SymbolColor = Setting("text_editor/theme/highlighting/symbol_color", new Color(0.67f, 0.79f, 1f)),
            FunctionColor = Setting("text_editor/theme/highlighting/function_color", new Color(0.34f, 0.69f, 1f)),
            MemberVariableColor = text,
        };
        foreach (string word in Keywords) highlighter.AddKeywordColor(word, keyword);
        foreach (string word in ControlFlow) highlighter.AddKeywordColor(word, flow);
        var strings = Setting("text_editor/theme/highlighting/string_color", new Color(1f, 0.93f, 0.63f));
        highlighter.AddColorRegion("//", "", comment, lineOnly: true);
        highlighter.AddColorRegion("/*", "*/", comment);
        highlighter.AddColorRegion("\"", "\"", strings, lineOnly: true);
        highlighter.AddColorRegion("'", "'", strings, lineOnly: true);
        highlighter.AddColorRegion("`", "`", strings);
        return highlighter;
    }

    // ---- Blocks ----

    /// <summary>Shows the Blocks list in place of the script editor. What is typed is written first, since Blocks changes main.ts.</summary>
    void ShowBlocks()
    {
        Flush();
        ShowEditor(false);
        _blocks.Load(_project);
        BlocksWritten();
    }

    /// <summary>Shows the script editor again. The caller reads the open script anew: Blocks may have changed it.</summary>
    void HideBlocks() => ShowEditor(true);

    void ShowEditor(bool on)
    {
        foreach (var part in _editor) part.Visible = on;
        _blocks.Visible = !on;
        _blocksButton.SetPressedNoSignal(!on);
    }

    /// <summary>The file list and the permission boxes follow what Blocks wrote.</summary>
    void BlocksWritten() => Try(() =>
    {
        FillFiles();
        AutoPermissions();
    });

    /// <summary>Adds a block for a flag and shows the Blocks list, for the Character tab's "React with a block".</summary>
    public void AddBlock(string flag) => Try(() =>
    {
        ShowBlocks();
        _blocks.AddFlag(flag);
    });

    // ---- the files ----

    public void Shown() => Try(Refresh);

    /// <summary>Back from another program: a script may have been changed there, so the permissions follow it.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn && !string.IsNullOrEmpty(_project) && IsVisibleInTree())
            Try(() => { Flush(); Refresh(); });
    }

    void Refresh()
    {
        if (_blocks.Visible) _blocks.Reload(_project);
        string? keep = _open;
        FillFiles();
        _program.Text = ModScripts.Program(_project);
        ShowBuilder();
        // Scripts may have been made by the Character tab or changed outside Godot: the permissions follow the code.
        ModScripts.AddNeeded(_project);
        ShowPermissions();
        if (keep is not null && File.Exists(PathOf(keep)))
        {
            if (!_dirty && Stale) ReadAgain();
        }
        else if (keep is null && ModScripts.Files(_project) is { Count: > 0 } files) OpenFile(files[0]);
        else if (keep is not null) CloseFile();
        _status.Text = ModScripts.Files(_project).Count == 0
            ? "The mod has no scripts. New script offers starting points; the first one is src/main.ts, which the game starts."
            : "Scripts run in the game as they are: no build step. Longshot's check reads them the way the game will.";
    }

    void FillFiles()
    {
        _files.Clear();
        foreach (string name in ModScripts.Files(_project))
            _files.AddItem(name);
        // (with Blocks shown no script is, so none is marked and none can be deleted)
        if (_open is not null && !_blocks.Visible)
            for (int i = 0; i < _files.ItemCount; i++)
                if (_files.GetItemText(i) == _open) _files.Select(i);
        _delete.Disabled = _open is null || _blocks.Visible || !ModScripts.Files(_project).Contains(_open);
    }

    /// <summary>A file by its path beside the scripts: <c>door.ts</c>, or <c>../mod.toml</c> for one elsewhere in the mod.</summary>
    string PathOf(string name) => System.IO.Path.GetFullPath(System.IO.Path.Combine(ModScripts.Path(_project), name));

    /// <summary>The name of a file of the mod, given by its path below <c>mod/</c>, beside the scripts.</summary>
    static string Beside(string path) => path.StartsWith(ModScripts.Folder + "/", StringComparison.Ordinal) ? path[(ModScripts.Folder.Length + 1)..] : "../" + path;

    /// <summary>Opens a file of the mod from the FileSystem dock: Blocks for the script made from them, else the editor.</summary>
    internal void OpenModFile(ModFile file)
    {
        if (file.Kind == ModFileKind.Blocks) Try(ShowBlocks);
        // (the boxes on the left are that file)
        else if (file.Name == ModScripts.SettingsFile) Try(() => { HideBlocks(); Refresh(); });
        else OpenScript(Beside(file.Name), 0);
    }

    void OpenFile(string name, bool reload = true)
    {
        if (_open == name && !reload) return;
        Flush();
        _loading = true;
        _open = name;
        _code.Editable = true;
        _code.Text = _copy.Read(PathOf(name));
        _code.ClearUndoHistory();
        _loading = false;
        _dirty = false;
        ShowName();
    }

    /// <summary>The open file's name, its colours and its place in the list.</summary>
    void ShowName()
    {
        string name = _open!;
        _name.Text = name == System.IO.Path.GetFileName(ModScripts.Entry) ? $"{name}  (the game starts here)"
            : name.StartsWith("../", StringComparison.Ordinal) ? $"{ModOverlay.Folder}/{name[3..]}" : name;
        _code.SyntaxHighlighter = ModFiles.Of(Shown(name))?.Kind == ModFileKind.TextFile ? null : _colours ??= Highlighter();
        FillFiles();
        MarkProblems();
    }

    /// <summary>Whether the open file may be another than what is shown.</summary>
    bool Stale => !_copy.Known || _copy.Changed;

    /// <summary>Reads the open file again where something else changed it, the place in it kept.</summary>
    void ReadAgain()
    {
        var (line, column, down) = (_code.GetCaretLine(), _code.GetCaretColumn(), _code.ScrollVertical);
        OpenFile(_open!);
        _code.SetCaretLine(Math.Min(line, _code.GetLineCount() - 1));
        _code.SetCaretColumn(column);
        _code.ScrollVertical = down;
    }

    /// <summary>What is typed wins over a change from outside as it is written (<see cref="Flush"/>). Else the disk does.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (path == $"res://{ModOverlay.Folder}/{Blocks.Folder}/{Blocks.FileName}")
        {
            if (_blocks.Visible) _blocks.FileChanged();
            return;
        }
        if (path == $"res://{ModOverlay.Folder}/{ModScripts.SettingsFile}" && IsVisibleInTree()) Try(ShowPermissions);
        if (path.StartsWith($"res://{ModOverlay.Folder}/{ModScripts.Folder}/", StringComparison.Ordinal)) FillFiles();
        if (_open is null || path != Shown(_open) || _dirty || !Stale) return;
        Try(() =>
        {
            if (File.Exists(PathOf(_open)))
            {
                ReadAgain();
                _status.Text = $"{path["res://".Length..]} was changed outside this tab, so it was read again.";
                return;
            }
            CloseFile();
            _status.Text = $"{path["res://".Length..]} is no longer there.";
        });
    }

    /// <summary>A file by its path beside the scripts, as <c>res://</c>.</summary>
    static string Shown(string name) => name.StartsWith("../", StringComparison.Ordinal) ? $"res://{ModOverlay.Folder}/{name[3..]}"
        : $"res://{ModOverlay.Folder}/{ModScripts.Folder}/{name}";

    /// <summary>The open file goes on under its new name. What is typed is written before the imports in it follow.</summary>
    void IModFileUser.ModFileMoved(string from, string to) => Try(() =>
    {
        if (_open is not null && from == Shown(_open))
        {
            if (ModFiles.Of(to) is not { Kind: ModFileKind.Script or ModFileKind.TextFile } file)
            {
                Leave($"{from["res://".Length..]} is now {to["res://".Length..]}, which this tab does not open.");
                return;
            }
            _open = Beside(file.Name);
            _copy.Took(PathOf(_open));
            ShowName();
        }
        Flush();
    });

    void IModFileUser.ModFileRemoved(string path) => Try(() =>
    {
        if (_open is null) return;
        string shown = Shown(_open);
        if (shown == path || path.EndsWith('/') && shown.StartsWith(path, StringComparison.Ordinal)) Leave($"{shown["res://".Length..]} was deleted.");
        else Flush();
    });

    /// <summary>Closes the open file, which is no longer this tab's. What was typed and not yet written is kept in the backups.</summary>
    void Leave(string why)
    {
        if (_dirty) ModFileWatch.Tell($"{why} What you had just typed in it is in {OpenCopy.Keep(_project, PathOf(_open!), System.Text.Encoding.UTF8.GetBytes(_code.Text))}.");
        _later.Stop();
        CloseFile();
        _status.Text = why;
    }

    void CloseFile()
    {
        _copy.Close();
        _open = null;
        _loading = true;
        _code.Text = "";
        _code.Editable = false;
        _loading = false;
        _dirty = false;
        _name.Text = "No script open";
        FillFiles();
    }

    /// <summary>Writes what is typed. Safe to call at any time.</summary>
    public void Flush()
    {
        _later.Stop();
        if (!_dirty || _open is null) return;
        string file = PathOf(_open);
        ModFileWatch.Tell(_copy.Write(_project, () =>
        {
            RunJournal.Writing(file);
            File.WriteAllText(file, _code.Text);
        }));
        _dirty = false;
        _footer.Saved();
    }

    void NewScript(ScriptTemplate template)
    {
        Flush();
        HideBlocks();
        // A second script of the same sort gets a number rather than overwriting the first.
        string name = ModScripts.FreeName(_project, !ModScripts.HasEntry(_project) ? System.IO.Path.GetFileName(ModScripts.Entry) : template.File);
        ModScripts.Create(_project, template, name);
        Refresh();
        OpenFile(name);
        // A new script is imported by the entry, which may be open: show what is on disk.
        _status.Text = name == System.IO.Path.GetFileName(ModScripts.Entry)
            ? $"Made {name}. The game starts here."
            : $"Made {name}, and src/main.ts imports it, since the game runs only what the entry module imports.";
        RunCheckSoon();
    }

    void DeleteOpen()
    {
        if (_open is null) return;
        string name = _open;
        _dirty = false;
        ModScripts.Delete(_project, name);
        CloseFile();
        Refresh();
        _status.Text = $"Deleted {name}.";
    }

    // ---- permissions and the program ----

    void SavePermission(string name, bool on)
    {
        // (the others as the file has them: these boxes may be older)
        var ticked = ModScripts.Permissions(_project).Where(item => item != name);
        ModScripts.SetTicked(_project, on ? ticked.Append(name) : ticked);
        ShowPermissions();
        _status.Text = "The next export asks for these.";
    }

    /// <summary>Follows the code: ticks what a script needs and says so, with an Undo. Nothing is unticked by itself.</summary>
    void AutoPermissions()
    {
        ModScripts.AddNeeded(_project);
        ShowPermissions();
    }

    /// <summary>The boxes, the note about what was added, the unused ones, and what the game will ask.</summary>
    void ShowPermissions()
    {
        var ticked = ModScripts.Permissions(_project);
        foreach (var (name, box) in _boxes) box.SetPressedNoSignal(ticked.Contains(name));
        var added = ModScripts.Added(_project);
        _note.Text = added.Count == 0 ? "" : "Added " + string.Join("; ", added.Select(item => $"{item.Permission} for {ModScripts.Folder}/{item.File}"))
            + ". The permissions follow what the scripts use.";
        _undo.Visible = added.Count > 0;
        foreach (var (name, box) in _boxes)
            box.Text = ModScripts.Unused(_project).Contains(name) ? $"{name}  (no script uses it)" : name;
        string own = System.IO.Path.Combine(ModOverlay.Path(_project), LongshotManifest.Toml);
        _grant.Text = (File.Exists(own) ? "This mod has a mod.toml of its own: its permissions line is what the export uses, not these boxes. The mod's copy also gets what Forge's own scripts need.\n" : "")
            + (ticked.Count == 0 ? "No permission is asked for."
                : $"In the game you will be asked to allow: {string.Join(", ", ticked)}. Forge only lists them: the mod does not start until they are granted there (the profile's profile.json holds them in the mod's \"granted\" list).");
    }

    void DetectPermissions()
    {
        Flush();
        ModScripts.ForgetDeclined(_project);
        var added = ModScripts.AddNeeded(_project);
        ShowPermissions();
        _status.Text = added.Count == 0 ? "Nothing to add: the permissions already cover the imports and calls."
            : $"Added {string.Join(", ", added.Select(item => item.Permission))}.";
    }

    void SaveProgram()
    {
        string path = _program.Text.Trim().Trim('"');
        if (path == ModScripts.Program(_project)) return;
        ModScripts.SetProgram(_project, path);
        _program.Text = path;
        // The program is only started if it is a builder: the game must never be started by a check.
        if (path.Length > 0 && ScriptCheck.Refusal(path) is { } why) _status.Text = why;
        else RunCheckSoon();
    }

    // ---- the check ----

    void AfterTyping()
    {
        Try(Flush);
        Try(AutoPermissions);
        RunCheckSoon();
    }

    /// <summary>The builder the checks use: the one entered, else the one Longshot's docs put where Forge looks.</summary>
    string Builder()
    {
        string set = ModScripts.Program(_project);
        return set.Length > 0 ? set : LongshotBuilder.Find(accept: found => LongshotBuilder.Has(found, "mod check"))?.Program ?? "";
    }

    /// <summary>Says which builder is used, or that none is found and where Forge looked.</summary>
    void ShowBuilder()
    {
        if (ModScripts.Program(_project).Length > 0) return;
        var found = LongshotBuilder.Find(accept: item => LongshotBuilder.Has(item, "mod check"));
        _program.PlaceholderText = found is null ? "longshot-builder.exe (not found)" : $"{found.Program}  (found)";
        if (found is null)
            _status.Text = "The Longshot builder with the mod tools was not found. Looked in:\n  "
                + string.Join("\n  ", LongshotBuilder.Places()) + "\nEnter its path in the box on the left.";
    }

    void RunCheckSoon()
    {
        if (Builder().Length > 0) CheckNow();
    }

    void CheckNow()
    {
        Flush();
        string program = Builder();
        if (program.Length == 0)
        {
            _status.Text = "The Longshot builder with the mod tools was not found. Looked in:\n  "
                + string.Join("\n  ", LongshotBuilder.Places()) + "\nEnter its path in the box on the left.";
            return;
        }
        // One check at a time; a change made while it runs gets another when it ends.
        if (_checking)
        {
            _recheck = true;
            return;
        }
        _checking = true;
        _status.Text = "Checking...";
        string project = _project, id = LongshotPackage.DefaultId(_project);
        Task.Run(() => ScriptCheck.Run(program, project, id))
            .ContinueWith(task => Callable.From(() => Checked(task.Result)).CallDeferred());
    }

    void Checked(ScriptCheckResult result)
    {
        _checking = false;
        ShowProblems(result);
        if (!_recheck) return;
        _recheck = false;
        CheckNow();
    }

    List<ScriptProblem> _shown = [];

    void ShowProblems(ScriptCheckResult result)
    {
        _shown = [.. result.Problems];
        _problems.Clear();
        foreach (var problem in _shown)
        {
            string place = problem.File.Length == 0 ? "" : problem.Line > 0 ? $"{problem.File}:{problem.Line}:{problem.Column}  " : $"{problem.File}  ";
            int at = _problems.AddItem($"{problem.Severity}  {place}{problem.Text}");
            _problems.SetItemCustomFgColor(at, problem.Severity switch
            {
                "error" => ForgeUi.ErrorColor,
                "warning" => ForgeUi.Role(ForgeRole.If),
                _ => ForgeUi.Muted,
            });
        }
        int errors = _shown.Count(item => item.Severity == "error");
        _status.Text = !result.Ran ? "The check could not run. The list says why."
            : errors > 0 ? $"{errors} error{(errors == 1 ? "" : "s")}. Double-click one to go there."
            : _shown.Count > 0 ? "No errors; the list has notes." : "No problems.";
        MarkProblems();
    }

    /// <summary>Colours the lines of the open script that have an error.</summary>
    void MarkProblems()
    {
        foreach (int line in _marked)
            if (line < _code.GetLineCount()) _code.SetLineBackgroundColor(line, Colors.Transparent);
        var lines = new List<int>();
        if (_open is not null)
            foreach (var problem in _shown.Where(item => item.File == $"{ModScripts.Folder}/{_open}" && item.Line > 0 && item.Severity == "error"))
                if (problem.Line - 1 < _code.GetLineCount())
                {
                    _code.SetLineBackgroundColor(problem.Line - 1, new Color(1f, 0.3f, 0.3f, 0.18f));
                    lines.Add(problem.Line - 1);
                }
        _marked = [.. lines];
    }

    /// <summary>Opens a script at a line, for the links of the Character tab. A name the mod lacks is ignored.</summary>
    public void OpenScript(string name, int line) => Try(() =>
    {
        _project = ProjectSettings.GlobalizePath("res://");
        if (!File.Exists(PathOf(name))) return;
        bool blocks = _blocks.Visible;
        HideBlocks();
        if (blocks || _open != name) OpenFile(name);
        if (line <= 0) return;
        _code.SetCaretLine(line - 1);
        _code.CenterViewportToCaret();
        _code.GrabFocus();
    });

    void GoToProblem(int index)
    {
        if (index < 0 || index >= _shown.Count) return;
        var problem = _shown[index];
        if (!problem.File.StartsWith(ModScripts.Folder + "/", StringComparison.Ordinal)) return;
        string name = problem.File[(ModScripts.Folder.Length + 1)..];
        if (!ModScripts.Files(_project).Contains(name)) return;
        if (_open != name) OpenFile(name, reload: false);
        if (problem.Line <= 0) return;
        _code.SetCaretLine(problem.Line - 1);
        _code.SetCaretColumn(Math.Max(problem.Column - 1, 0));
        _code.CenterViewportToCaret();
        _code.GrabFocus();
    }
}
