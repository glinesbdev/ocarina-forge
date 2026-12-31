using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Forge tab beside 2D, 3D and Script, built as Godot's own Script editor: the open documents on the left, the editor of
/// the one that is chosen on the right. A document is a conversation (<see cref="DialogWorkspace"/>), a script or a text file
/// (<see cref="ScriptsWorkspace"/>), the mod's blocks (<see cref="BlocksPanel"/>) or the game's texts
/// (<see cref="TextsWorkspace"/>). Each editor keeps its file itself; this keeps which are open (<see cref="OpenDocuments"/>).
/// Under the documents stands what belongs to the chosen one: the search for a conversation of the game, or what the
/// scripts ask the player for.
/// </summary>
[Tool]
public partial class ForgeWorkspace : HSplitContainer, IModFileUser
{
    const int ListWidth = 210, FilterFrom = 10;

    internal const int NewTalkId = 0, NewScriptId = 1, BlocksId = 2, TextsId = 3, FindId = 4, CloseId = 5, CloseOthersId = 6, CloseAllId = 7, ShowFileId = 8, DuplicateId = 9;

    readonly MenuButton _file = new() { Name = "FileMenu", Text = "File", SwitchOnHover = true };
    readonly LineEdit _filter = new() { Name = "FilterDocuments", PlaceholderText = "Filter documents", ClearButtonEnabled = true, Visible = false };
    readonly ItemList _list = new()
    {
        Name = "DocumentList", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, AllowRmbSelect = true, CustomMinimumSize = new Vector2(0, 60),
        TextureFilter = TextureFilterEnum.Linear,
    };
    readonly PopupMenu _menu = new() { Name = "DocumentMenu" };
    readonly FoldableContainer _finder = new() { Name = "FinderPanel", Title = "Game conversations" };
    readonly FoldableContainer _permissions = new() { Name = "PermissionsPanel", Title = "Asks the player to allow" };

    readonly ForgeStartPage _start;
    readonly DialogWorkspace _dialog = new();
    readonly TextsWorkspace _texts = new() { Name = "TextsWorkspace" };
    readonly ScriptsWorkspace _scripts = new();
    readonly BlocksPanel _blocks = new();
    /// <summary>Blocks is wider than a small window has room for, and would push Godot's docks out of it.</summary>
    readonly ScrollContainer _blocksPage = new() { Name = "BlocksPage", VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };

    OpenDocuments _open = new();
    /// <summary>The document of each row of the list.</summary>
    readonly List<ForgeDocument> _rows = [];
    string _project = "";
    /// <summary>Whether the chosen document was given to its editor. Not before the tab is first looked at.</summary>
    bool _loaded;

    public ForgeWorkspace() => _start = new() { Icons = FileIcon };

    IEnumerable<Control> Pages => [_start, _dialog, _texts, _scripts, _blocksPage];

    readonly Dictionary<string, Texture2D> _icons = [];

    /// <summary>FileSystem's icon for a kind of file. Read here: the first time a project is opened, the tab is there before Godot imports a picture.</summary>
    Texture2D FileIcon(string name)
    {
        if (_icons.TryGetValue(name, out var icon)) return icon;
        var picture = new Image();
        picture.LoadSvgFromString(Godot.FileAccess.GetFileAsString($"res://addons/ocarina_forge/files/{name}.svg"), EditorInterface.Singleton.GetEditorScale());
        return _icons[name] = ImageTexture.CreateFromImage(picture);
    }

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Forge";
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        _project = ProjectSettings.GlobalizePath("res://");
        _open = OpenDocuments.Read(_project, Setting(DocumentsKey, new string[0]).AsStringArray(), Setting(CurrentKey, "").AsString());

        var left = new VBoxContainer { Name = "Documents", CustomMinimumSize = new Vector2(ForgeUi.Px(ListWidth), 0) };
        left.AddChild(new HBoxContainer().WithChild(_file));
        left.AddChild(_filter);
        left.AddChild(_list);
        _list.AddChild(_menu);
        AddChild(left);
        var pages = new VBoxContainer { Name = "Pages", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _blocksPage.AddChild(_blocks);
        foreach (var page in Pages)
        {
            page.Visible = page == _start;
            (page.SizeFlagsHorizontal, page.SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
            pages.AddChild(page);
        }
        // (a page that is wider than the tab is scrolled: it does not push Godot's docks out of the window)
        var view = new ScrollContainer
        {
            Name = "View", VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        }.WithChild(pages);
        AddChild(view);
        view.Resized += () => _blocks.Fit(view.Size.X);
        // (the pages have made theirs by now)
        left.AddChild(Panel(_finder, _dialog.Finder));
        left.AddChild(Panel(_permissions, _scripts.Permissions));

        SetUpMenus();
        _filter.TextChanged += _ => List();
        _list.ItemSelected += row => { if (row < _rows.Count) Choose(_rows[(int)row]); };
        _list.ItemClicked += Clicked;
        _start.Chosen += Do;
        _dialog.Turned += Follow;
        _dialog.Gone += Drop;
        _scripts.Turned += Follow;
        _scripts.Gone += Drop;
        _scripts.Marked += List;
        _texts.Marked += List;
        // (later: a word of a block is saved as its box loses the keyboard, to whatever was clicked)
        _blocks.Written += () => Callable.From(() => { if (IsInstanceValid(this)) _scripts.BlocksWritten(); }).CallDeferred();
        AddToGroup(ModFileWatch.Group);
        List();
        ShowPage();
    }

    // ---- kept from one start of the editor to the next ----

    const string Section = "ocarina_forge", DocumentsKey = "documents", CurrentKey = "document";

    static Variant Setting(string key, Variant usual) => EditorInterface.Singleton.GetEditorSettings().GetProjectMetadata(Section, key, usual);

    static void Set(string key, Variant value) => EditorInterface.Singleton.GetEditorSettings().SetProjectMetadata(Section, key, value);

    void Keep()
    {
        string[] open = _open.Write();
        if (!Setting(DocumentsKey, new string[0]).AsStringArray().SequenceEqual(open)) Set(DocumentsKey, open);
        string current = _open.Current?.Write() ?? "";
        if (Setting(CurrentKey, "").AsString() != current) Set(CurrentKey, current);
    }

    // ---- the panels under the list ----

    /// <summary>A panel takes its share of the column while it is open, and one line of it while it is folded.</summary>
    FoldableContainer Panel(FoldableContainer panel, Control content)
    {
        panel.AddChild(new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true }.WithChild(content));
        panel.FoldingChanged += new NotKept<bool>(folded =>
        {
            Fit(panel);
            Set(FoldKey(panel), folded);
            if (!folded && IsVisibleInTree()) _dialog.Shown();
        }).Do;
        return panel;
    }

    static void Fit(FoldableContainer panel)
    {
        panel.SizeFlagsVertical = panel.Folded ? SizeFlags.Fill : SizeFlags.ExpandFill;
        panel.SizeFlagsStretchRatio = 1.6f;
    }

    bool OnConversations => _open.Current?.Kind is null or DocumentKind.Flow or DocumentKind.Talk;

    /// <summary>The search for a conversation is folded beside a script, unless the author opened it there.</summary>
    string FoldKey(FoldableContainer panel) => $"folded {panel.Name}{(OnConversations ? "" : " elsewhere")}";

    void ShowPanels()
    {
        _permissions.Visible = _open.Current?.Kind == DocumentKind.File;
        foreach (var panel in new[] { _finder, _permissions })
        {
            bool folded = Setting(FoldKey(panel), panel == _finder && !OnConversations).AsBool();
            if (panel.Folded != folded) panel.Folded = folded;
            Fit(panel);
        }
    }

    // ---- the list ----

    void List()
    {
        _filter.Visible = _open.All.Count >= FilterFrom || _filter.Text.Length > 0;
        string part = _filter.Text.Trim();
        _rows.Clear();
        _rows.AddRange(_open.All.Where(document => part.Length == 0 || _open.TitleOf(document).Contains(part, StringComparison.OrdinalIgnoreCase)));
        // (only what is different: a list that is made anew forgets where it is scrolled to)
        while (_list.ItemCount > _rows.Count) _list.RemoveItem(_list.ItemCount - 1);
        while (_list.ItemCount < _rows.Count) _list.AddItem("");
        for (int row = 0; row < _rows.Count; row++)
        {
            var document = _rows[row];
            string problem = Problem(document);
            _list.SetItemText(row, _open.TitleOf(document) + (Unsaved(document) ? "(*)" : ""));
            _list.SetItemIcon(row, problem.Length > 0 ? ForgeUi.Icon("StatusError") : FileIcon(IconOf(document)));
            _list.SetItemTooltip(row, problem.Length > 0 ? problem : TipOf(document));
        }
        int at = _open.Current is { } current ? _rows.IndexOf(current) : -1;
        if (at < 0) _list.DeselectAll();
        else if (!_list.IsSelected(at))
        {
            _list.Select(at);
            _list.EnsureCurrentIsVisible();
        }
    }

    static string IconOf(ForgeDocument document) => document.Kind switch
    {
        DocumentKind.Flow => "conversation",
        DocumentKind.Talk => "talk",
        DocumentKind.Texts => "texts",
        DocumentKind.Blocks => "blocks",
        _ => ModFiles.Of(document.Path)?.Kind == ModFileKind.TextFile ? "text_file" : "script",
    };

    static string TipOf(ForgeDocument document) => document.Kind switch
    {
        DocumentKind.Flow => $"A conversation of the game. Your changes to it are in {document.Path}.",
        DocumentKind.Texts => $"The game's texts. Yours are in {document.Path}.",
        DocumentKind.Blocks => "The rules your mod is made of, as sentences.",
        _ => document.Path,
    };

    /// <summary>Why a conversation of the author's own cannot be read, or empty.</summary>
    string Problem(ForgeDocument document)
    {
        if (document.Kind != DocumentKind.Talk) return "";
        try { OwnTalks.Read(_project, document.Name); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { return $"{ex.Message}\nIt is not in the mod until it can be read."; }
        return "";
    }

    bool Unsaved(ForgeDocument document) => document.Kind == DocumentKind.Texts ? _texts.Unsaved : _scripts.Unsaved && _scripts.Document == document;

    void Clicked(long row, Vector2 at, long button)
    {
        if (row >= _rows.Count) return;
        if (button == (long)MouseButton.Middle) Close([_rows[(int)row]]);
        if (button != (long)MouseButton.Right) return;
        // (the click has chosen it by now)
        FillMenu(_menu);
        _menu.Position = DisplayServer.MouseGetPosition();
        _menu.Popup();
    }

    // ---- the menus ----

    void SetUpMenus()
    {
        var file = _file.GetPopup();
        foreach (var (id, text, icon) in new[] { (NewTalkId, "New conversation...", "talk"), (NewScriptId, "New script...", "script"), (-1, "", ""),
            (FindId, "Find a conversation of the game", "conversation"), (TextsId, "Game texts", "texts"), (BlocksId, "Blocks", "blocks"), (-1, "", "") })
            if (id < 0) file.AddSeparator();
            else file.AddIconItem(FileIcon(icon), text, id);
        foreach (var menu in new[] { file, _menu })
        {
            menu.AddItem("Close", CloseId, (Key)((long)KeyModifierMask.MaskCmdOrCtrl | (long)Key.W));
            menu.AddItem("Close others", CloseOthersId);
            menu.AddItem("Close all", CloseAllId);
            menu.AddSeparator();
            menu.AddItem("Show in FileSystem", ShowFileId);
            menu.AddItem("Duplicate", DuplicateId);
            menu.IdPressed += id => Do((int)id);
        }
        // (its keys work without it being open, so it is kept as it should be)
        _file.AboutToPopup += () => FillMenu(file);
    }

    void FillMenu(PopupMenu menu)
    {
        var current = _open.Current;
        void Can(int id, bool can) => menu.SetItemDisabled(menu.GetItemIndex(id), !can);
        Can(CloseId, current is not null);
        Can(CloseOthersId, _open.All.Count > 1);
        Can(CloseAllId, current is not null);
        Can(ShowFileId, current is not null && File.Exists(Path.Combine(_project, current.Path)));
        Can(DuplicateId, current?.Kind == DocumentKind.Talk);
    }

    void Do(int id)
    {
        switch (id)
        {
            case NewTalkId:
                NewTalkDialog.Ask();
                break;
            case NewScriptId:
                // (a new script is imported by main.ts, which may be typed in)
                Write();
                NewScriptDialog.Ask();
                break;
            case BlocksId:
                Choose(new(DocumentKind.Blocks));
                break;
            case TextsId:
                Choose(new(DocumentKind.Texts));
                break;
            case FindId:
                _finder.Folded = false;
                _dialog.FocusSearch();
                break;
            case CloseId when _open.Current is { } current:
                Close([current]);
                break;
            case CloseOthersId when _open.Current is { } current:
                Close([.. _open.All.Where(document => document != current)]);
                break;
            case CloseAllId:
                Close([.. _open.All]);
                break;
            case ShowFileId when _open.Current is { } current:
                EditorInterface.Singleton.SelectFile("res://" + current.Path);
                break;
            case DuplicateId when _open.Current?.Kind == DocumentKind.Talk:
                _dialog.DuplicateTalk();
                break;
        }
    }

    // ---- opening ----

    /// <summary>Opens a file of the mod from the FileSystem dock.</summary>
    internal void OpenModFile(ModFile file)
    {
        // (the boxes under the list are that file)
        if (file.Name == ModScripts.SettingsFile && file.Kind == ModFileKind.TextFile)
        {
            if (_open.Current?.Kind != DocumentKind.File)
            {
                if (ModScripts.Files(_project).FirstOrDefault() is not { } script) { ModFileWatch.Tell("The mod has no scripts, so it asks the player for nothing."); return; }
                Choose(new(DocumentKind.File, $"{ModScripts.Folder}/{script}"));
            }
            _permissions.Folded = false;
        }
        else if (file.Kind == ModFileKind.Script || file.Kind == ModFileKind.TextFile) OpenScript(ScriptsWorkspace.Beside(file.Name), 0);
        else if (file.Kind == ModFileKind.Talk) OpenTalk(file.Name);
        else if (file.Kind == ModFileKind.Conversation) OpenFlow(file.Name, "");
        else if (ForgeDocument.Of(file) is { } document) Choose(document);
    }

    /// <summary>Opens a conversation of the game, for the Character tab.</summary>
    public void OpenFlow(string flow, string entry) => Show(new(DocumentKind.Flow, flow), () => _dialog.OpenFlow(flow, entry));

    /// <summary>Opens a conversation of the author's own.</summary>
    public void OpenTalk(string id) => Show(new(DocumentKind.Talk, id), () => _dialog.OpenTalk(id));

    /// <summary>Opens a script at a line, for the Character tab. A name the mod lacks is ignored.</summary>
    /// <param name="name">Its path below the scripts' folder.</param>
    public void OpenScript(string name, int line)
    {
        string below = Path.GetRelativePath(ModOverlay.Path(_project), Path.Combine(ModScripts.Path(_project), name)).Replace('\\', '/');
        if (File.Exists(Path.Combine(ModOverlay.Path(_project), below))) Show(new(DocumentKind.File, below), () => _scripts.OpenScript(name, line));
    }

    /// <summary>Adds a block for a flag and shows the blocks, for the Character tab's "React with a block".</summary>
    public void AddBlock(string flag)
    {
        Choose(new(DocumentKind.Blocks));
        _blocks.AddFlag(flag);
    }

    /// <summary>Shows a document as it was left.</summary>
    void Choose(ForgeDocument document) => Show(document, () => Give(document));

    /// <summary>Has the document's editor show it.</summary>
    void Give(ForgeDocument document)
    {
        switch (document.Kind)
        {
            case DocumentKind.Flow or DocumentKind.Talk:
                _dialog.Return(document);
                break;
            case DocumentKind.File:
                _scripts.Return(document);
                break;
        }
    }

    void Show(ForgeDocument document, Action open)
    {
        Write();
        bool another = _open.Current != document || !_loaded;
        _loaded = true;
        bool opened = _open.Show(document);
        if (another) ShowPage();
        open();
        // What was typed in another script could not be written: that one stays, and says why.
        if (document.Kind == DocumentKind.File && _scripts.Document is { } held && held != document)
        {
            if (opened) _open.Close(document);
            _open.Show(held);
        }
        List();
        Keep();
    }

    /// <summary>One of the editors opened another document itself.</summary>
    void Follow(ForgeDocument document)
    {
        if (_open.Current == document && _loaded) return;
        // (what is typed in the one before is of another editor, or was written by this one)
        Write();
        _loaded = true;
        _open.Show(document);
        ShowPage();
        List();
        Keep();
    }

    /// <summary>Brings up the page of the chosen document, or the start page.</summary>
    void ShowPage()
    {
        Control shown = _open.Current?.Kind switch
        {
            DocumentKind.Flow or DocumentKind.Talk => _dialog,
            DocumentKind.Texts => _texts,
            DocumentKind.Blocks => _blocksPage,
            DocumentKind.File => _scripts,
            _ => _start,
        };
        foreach (var page in Pages) if (page != shown) page.Visible = false;
        shown.Visible = true;
        ShowPanels();
        if (IsVisibleInTree()) Refresh();
    }

    /// <summary>What is on the page may be older than the files.</summary>
    void Refresh()
    {
        switch (_open.Current?.Kind)
        {
            case DocumentKind.Texts:
                _texts.Shown();
                break;
            case DocumentKind.File:
                _scripts.Shown();
                break;
            case DocumentKind.Blocks:
                if (_blocks.Loaded) _blocks.Reload(_project);
                else _blocks.Load(_project);
                _scripts.BlocksWritten();
                break;
        }
        _dialog.Shown();
    }

    /// <summary>Called as the tab is shown.</summary>
    public void Shown()
    {
        if (!_loaded && _open.Current is { } current) Choose(current);
        else Refresh();
        List();
    }

    // ---- writing and closing ----

    /// <summary>Writes what is typed and not yet written. Safe to call at any time.</summary>
    public void Write()
    {
        ModFileWatch.Leave(this);
        _scripts.Save();
        _texts.Flush();
    }

    /// <summary>What could not be written, for the editor to ask before it closes. Empty when all is.</summary>
    public string NotWritten()
    {
        Write();
        return string.Join(", ", _open.All.Where(Unsaved).Select(document => document.Path));
    }

    /// <summary>The tab goes away, with the editor or for a rebuild of its scripts.</summary>
    public void Close()
    {
        Write();
        _texts.Close();
    }

    void Close(List<ForgeDocument> documents)
    {
        Write();
        var before = _open.Current;
        foreach (var document in documents)
        {
            if (Unsaved(document))
            {
                ModFileWatch.Tell($"{document.Path} could not be written, so it stays open.");
                continue;
            }
            if (_scripts.Document == document) _scripts.Close();
            if (_dialog.Document == document) _dialog.CloseConversation();
            _open.Close(document);
        }
        Closed(before);
    }

    /// <summary>A document whose file is gone.</summary>
    void Drop(ForgeDocument document)
    {
        var before = _open.Current;
        if (_open.Close(document)) Closed(before);
    }

    void Closed(ForgeDocument? before)
    {
        if (_open.Current != before)
        {
            ShowPage();
            // (one that is not looked at is read when it is)
            if (_open.Current is { } next) if (IsVisibleInTree()) Give(next); else _loaded = false;
        }
        List();
        Keep();
    }

    // ---- what happens to the files ----

    // The editors are told of the same after this, and first let go of a file that is gone: what is typed in it must not
    // make it again. So the list follows once they have.
    void Later(Action follow) => Callable.From(() => { if (IsInstanceValid(this)) follow(); }).CallDeferred();

    void IModFileUser.ModFileChanged(string path)
    {
        if (path == $"res://{ModOverlay.Folder}/{Blocks.Folder}/{Blocks.FileName}") { _blocks.FileChanged(); return; }
        if (!path.StartsWith($"res://{ModOverlay.Folder}/", StringComparison.Ordinal)) return;
        // (deleted in the editor, it is not listed any more by now)
        if (_open.All.FirstOrDefault(document => document.IsItsFile && "res://" + document.Path == path) is { } gone
            && !Unsaved(gone) && !File.Exists(Path.Combine(_project, gone.Path))) ModFileWatch.Tell($"{gone.Path} was deleted, so it is closed.");
        Later(() =>
        {
            foreach (var document in _open.All.Where(document => document.IsItsFile && "res://" + document.Path == path).ToList())
            {
                bool there = File.Exists(Path.Combine(_project, document.Path));
                // (the one that is typed in is written again by its editor)
                if (!there && !Unsaved(document)) Drop(document);
                // A conversation that could not be read may be whole again.
                else if (there && _loaded && document == _open.Current && document.Kind == DocumentKind.Talk && _dialog.Document != document) _dialog.OpenTalk(document.Name);
            }
            List();
        });
    }

    void IModFileUser.ModFileMoved(string from, string to) => Later(() =>
    {
        if (ForgeDocument.Of(ModFiles.Of(from)) is not { } was || !_open.All.Contains(was)) return;
        var now = ForgeDocument.Of(ModFiles.Of(to));
        // (without the file that has the changes, a conversation of the game is still one)
        if (was.Kind == DocumentKind.Flow) { List(); return; }
        if (now?.Kind != was.Kind) { Drop(was); return; }
        _open.Rename(was, now);
        List();
        Keep();
    });

    void IModFileUser.ModFileRemoved(string path) => Later(() =>
    {
        foreach (var document in _open.All.Where(document => document.IsItsFile
            && ("res://" + document.Path is var file) && (file == path || path.EndsWith('/') && file.StartsWith(path, StringComparison.Ordinal))).ToList()) Drop(document);
    });
}
