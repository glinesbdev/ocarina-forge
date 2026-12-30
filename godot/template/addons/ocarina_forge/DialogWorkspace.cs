using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Forge tab's page for a conversation (<see cref="ForgeWorkspace"/>): a game conversation as cards. Game steps are locked
/// and show the game's own line. A "+" before a step adds a line of the project's own (see DialogWorkspace.Editing.cs).
/// What finds a conversation of the game is in DialogWorkspace.Finder.cs.
/// </summary>
[Tool]
public partial class DialogWorkspace : HSplitContainer, IModFileUser
{
    const int CardWidth = 250, DetailWidth = 230;

    readonly ForgeFooter _footer = new();
    readonly CheckBox _result = new()
    {
        Name = "Result", Text = "Show with my changes",
        TooltipText = "The conversation as the exported mod leaves it, to read. Turn it off to go on changing it.",
    };
    readonly Label _title = new() { Text = NoneShown };
    readonly Label _startsAt = new() { Text = "Starts at" };
    readonly OptionButton _entries = new() { FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(180, 0) };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly VBoxContainer _canvas = new() { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
    readonly RichTextLabel _detail = new()
    {
        BbcodeEnabled = true, FitContent = true, CustomMinimumSize = new Vector2(DetailWidth, 0),
    };

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    GameLines? _lines;
    List<EventScripts.Source> _sources = [];
    GameFlow? _flow;
    PanelContainer? _selected;
    readonly Dictionary<PanelContainer, DialogCard> _cards = [];
    /// <summary>The card drawn for each step, where a link to the step goes.</summary>
    readonly Dictionary<int, PanelContainer> _byStep = [];
    /// <summary>The folded steps of each fold, with the button that opens it.</summary>
    readonly Dictionary<Control, (Godot.Button Toggle, string Title)> _folds = [];
    /// <summary>The cards. What they ask for in height is little: with more, the bottom panel would be out of a low window.</summary>
    readonly ScrollContainer _scroll = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth + 40), 120) };

    const string NoneShown = "Choose a conversation on the left.";

    /// <summary>The conversation shown, or null.</summary>
    internal ForgeDocument? Document => _own is not null ? new(DocumentKind.Talk, _own) : _flow is not null ? new(DocumentKind.Flow, _flow.Name) : null;

    /// <summary>Another conversation was opened from here: found on the left, or a copy of the one shown.</summary>
    internal event Action<ForgeDocument>? Turned;

    /// <summary>An own conversation's file is gone, and it is shown no more.</summary>
    internal event Action<ForgeDocument>? Gone;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Dialog";
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        BuildFinder();
        AddChild(_stepMenu);
        _stepMenu.IdPressed += id => Try(() => StepAction((int)id));
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        // (what has no room beside the name goes below it)
        var bar = new HFlowContainer();
        foreach (string gap in new[] { "h_separation", "v_separation" }) bar.AddThemeConstantOverride(gap, ForgeUi.Px(ForgeUi.Gap));
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.AddThemeFontSizeOverride("font_size", Math.Max(12, ForgeUi.Px(16)));
        bar.AddChild(_title);
        bar.AddChild(new HBoxContainer { Name = "Start" }.WithChild(_startsAt).WithChild(_entries));
        var top = new PanelContainer { Name = "TopBar" };
        top.AddThemeStyleboxOverride("panel", ForgeUi.Box(ForgeUi.PanelFill, ForgeUi.Line, pad: ForgeUi.Gap));
        top.AddChild(bar);
        middle.AddChild(top);
        _canvas.AddThemeConstantOverride("separation", 0);
        _scroll.AddChild(new MarginContainer { Name = "Pad" }.WithChild(_canvas));
        middle.AddChild(_scroll);
        // The status line and the save state are the shared footer.
        middle.AddChild(_status);
        middle.AddChild(_footer);
        _footer.Controls.AddChild(_result);
        AddChild(middle);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        var selectedCard = new ForgeCard("Selected card", editable: false) { Name = "SelectedCard" };
        selectedCard.Body.AddChild(_detail);
        right.AddChild(selectedCard);
        BuildEditing(bar, right);
        BuildTexts(right);
        BuildOwnFields(right);
        Carded(right, _editor, "Your change");
        Carded(right, _gameFlagGroup, "Change this flag");
        Carded(right, _textGroup, "Change this text");
        // What is shown for a change is taller than the tab may be.
        var side = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(DetailWidth, 0),
        };
        side.AddChild(right);
        AddChild(side);

        _entries.ItemSelected += _ => Try(() => { ShowCards(); KeepStart(); });
        _result.Toggled += _ => Try(() => { CommitEditor(); CommitText(); ShowCards(); });
        _detail.Text = "Click a card to read it.";
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException)
        {
            _status.Text = ex.Message;
        }
    }

    DumpFolder Dump()
    {
        string path = ManifestStore.LoadRequest(_project).Dump;
        if (_dump is not null && path == _dumpPath) return _dump;
        _dump = DumpFolder.Open(path);
        _dumpPath = path;
        _sources = EventScripts.Discover(_dump);
        _lines = null;
        _flow = null;
        return _dump;
    }

    GameLines Lines() => _lines ??= new GameLines(Dump());

    /// <summary>Opens a conversation of the game: what the Character tab's links and the list on the left ask for.</summary>
    /// <param name="entry">The entry point to start at, or empty for the usual one.</param>
    public void OpenFlow(string flow, string entry)
    {
        try { OpenGame(flow, entry); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { Cannot(flow, ex.Message); }
    }

    /// <summary>Shows a conversation again as it was left: at the same entry point or step, scrolled to the same place.</summary>
    internal void Return(ForgeDocument document)
    {
        if (Document == document) return;
        _places.TryGetValue(document, out var place);
        if (document.Kind == DocumentKind.Talk) OpenTalk(document.Name);
        else OpenFlow(document.Name, place?.Entry ?? "");
        if (place is null || Document != document) return;
        if (_own is not null && _talk?.Find(place.Step) is not null) ChooseOwn(place.Step);
        ScrollTo(place);
    }

    /// <summary>Where a conversation was when another was opened.</summary>
    sealed record Place(string Entry, int Step, int Down, int Across);
    readonly Dictionary<ForgeDocument, Place> _places = [];

    void RememberPlace()
    {
        if (Document is { } document)
            _places[document] = new(_flow is not null && _entries.Selected >= 0 ? _entries.GetItemText(_entries.Selected) : "", _ownStep, _scroll.ScrollVertical, _scroll.ScrollHorizontal);
    }

    async void ScrollTo(Place place)
    {
        // (the cards have their places two frames after they are drawn, and those of an own one are drawn at the end of this)
        for (int frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this)) return;
        (_scroll.ScrollVertical, _scroll.ScrollHorizontal) = (place.Down, place.Across);
    }

    /// <summary>Puts the conversation shown away. What is typed is written first.</summary>
    internal void CloseConversation()
    {
        ModFileWatch.Leave(this);
        Try(PutAway);
        _title.Text = NoneShown;
        _status.Text = "";
    }

    void PutAway()
    {
        CommitEditor();
        CommitText();
        LeaveOwn();
        _flow = null;
        _edit = null;
        _entries.Clear();
        ShowCards();
        MarkFound();
    }

    /// <summary>Says in the place of a conversation why it cannot be shown.</summary>
    void Cannot(string name, string why)
    {
        Try(PutAway);
        _title.Text = name;
        _status.Text = why;
    }

    void OpenGame(string name, string entry)
    {
        var flow = GameFlow.Load(Dump(), name, _sources) ?? throw new InvalidOperationException($"{name} holds no conversation.");
        RememberPlace();
        CommitEditor();
        CommitText();
        LeaveOwn();
        _flow = flow;
        _entries.Clear();
        _title.Text = name;
        foreach (var point in _flow.Chart.EntryPoints) _entries.AddItem(point.Name);
        // The entry asked for, else the one to see the project's change from, else the one for talking.
        int chosen = EntryAt(entry);
        var start = chosen < 0 ? StartFor(Conversations.Read(_project, name).Edit, KeptStart(name)) : null;
        if (start is { } change) chosen = EntryAt(change.Entry);
        _entries.Selected = chosen >= 0 ? chosen : Math.Max(0, EntryAt("Talk"));
        ShowCards();
        MarkFound();
        if (start is not null) GoToChange(start.Value.Step);
        Turned?.Invoke(Document!);
    }

    int EntryAt(string name) =>
        Enumerable.Range(0, _entries.ItemCount).FirstOrDefault(i => _entries.GetItemText(i) == name, -1);

    (string Entry, int Step)? StartFor(ConversationEdit edit, string kept) => _flow is null ? null
        : GameFlow.StartFor(_flow.Chart, edit.Changed.Select(_flow.Find).ToHashSet(), kept);

    // Several entries can lead to one change, so the editor keeps the one the author reads it from.
    const string Settings = "ocarina_forge", StartSetting = "conversation_start ";

    static string KeptStart(string flow) => EditorInterface.Singleton.GetEditorSettings()
        .GetProjectMetadata(Settings, StartSetting + flow, "").AsString();

    /// <summary>
    /// Keeps the entry shown as the one the conversation opens at. One that leads to no change is not kept: a look at
    /// another part of the conversation does not lose the place.
    /// </summary>
    void KeepStart()
    {
        if (_flow is null || _edit is null || _entries.Selected < 0) return;
        string entry = _entries.GetItemText(_entries.Selected);
        if (StartFor(_edit, entry)?.Entry == entry && KeptStart(_flow.Name) != entry)
            EditorInterface.Singleton.GetEditorSettings().SetProjectMetadata(Settings, StartSetting + _flow.Name, entry);
    }

    void ShowCards()
    {
        // Taken out at once, not only queued for freeing: a queued card stays in the tree and drawn until the end of the
        // frame (and the editor may not run one for a while), so the graph showed twice after a change.
        foreach (var child in _canvas.GetChildren())
        {
            _canvas.RemoveChild(child);
            child.QueueFree();
        }
        ClearChosen();
        _cards.Clear();
        _byStep.Clear();
        _folds.Clear();
        _selected = null;
        _detail.Text = "Click a card to read it.";
        if (_flow is null || _entries.ItemCount == 0) return;
        string entry = _entries.GetItemText(_entries.Selected);
        FileOf(_flow.Name).Took();
        var edit = _edit = Conversations.Read(_project, _flow.Name).Edit;
        var lines = Lines();
        // With the project's changes in it, the flow has steps of theirs, after the game's.
        var after = _result.ButtonPressed ? DialogEditing.Exported(Dump(), _project, _flow, edit) : null;
        var cards = _result.ButtonPressed
            ? DialogCards.Build(after?.Flow ?? _flow, entry, key => after?.Lines.GetValueOrDefault(key) ?? lines.Plain(key),
                edit with { Steps = [] })
            : DialogCards.Build(_flow, entry, lines.Plain, edit);
        _canvas.AddChild(Chain(cards));
        _status.Text = (_result.ButtonPressed ? "This is the conversation with your changes. Turn that off below to go on changing it."
                : _flow.CannotChange ?? _flow.CannotSet ?? "Click a + to add a line before a step, or a blue card to change it.")
            + $" {DialogCards.Count(cards)} steps from {entry}.";
    }

    /// <summary>Whether a card of the shown result is a step the project's changes add.</summary>
    bool Added(DialogCard card) => _flow is not null && card.Step >= _flow.Chart.Events.Count;

    Control Chain(List<DialogCard> cards)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        column.AddThemeConstantOverride("separation", 0);
        for (int i = 0; i < cards.Count; i++)
        {
            if (i > 0) column.AddChild(Wire());
            column.AddChild(DrawCard(cards[i]));
        }
        return column;
    }

    static Control Wire() => new ColorRect
    {
        CustomMinimumSize = new Vector2(2, 12), Color = ForgeUi.Line,
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
    };

    Control DrawCard(DialogCard card)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        box.AddThemeConstantOverride("separation", 0);
        if (card.Kind == CardKind.Folded)
        {
            var hidden = Chain(card.Hidden);
            hidden.Visible = false;
            var toggle = new Godot.Button { Text = $"▸ {card.Title}", Flat = true, CustomMinimumSize = new Vector2(CardWidth, 0) };
            toggle.Pressed += () => SetFold(hidden, toggle, card.Title, !hidden.Visible);
            _folds[hidden] = (toggle, card.Title);
            box.AddChild(toggle);
            box.AddChild(hidden);
            return box;
        }
        if (_own is null) AddEditing(box, card);
        else AddOwnInsert(box, card);
        StyleInserts(box);
        box.AddChild(_own is null ? Panel(card) : OwnPanel(card));
        if (card.Lanes.Count > 0)
        {
            box.AddChild(Wire());
            var lanes = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
            lanes.AddThemeConstantOverride("separation", 12);
            foreach (var lane in card.Lanes)
            {
                var one = new VBoxContainer();
                one.AddThemeConstantOverride("separation", 0);
                one.AddChild(new Label
                {
                    Text = lane.Label, HorizontalAlignment = HorizontalAlignment.Center,
                    Modulate = ForgeUi.Muted,
                });
                one.AddChild(Chain(lane.Cards));
                lanes.AddChild(one);
            }
            box.AddChild(lanes);
        }
        return box;
    }

    PanelContainer Panel(DialogCard card)
    {
        // A shared card (DialogWorkspace.Look.cs): the kind icon and title in its header, a badge for who owns the step.
        var panel = GameCard(card);
        if (Added(card) && card.Kind != CardKind.Goto)
            panel.Badge.Set(ForgeStatus.Documented, "Yours", "A step your changes add.", "Edit");
        panel.TooltipText = card.Kind == CardKind.Goto ? "Double-click to go to " + card.Target : card.Name;
        _cards[panel] = card;
        panel.SetMeta(StepMeta, card.Kind == CardKind.Goto ? -1 : card.Step);
        if (card.Kind != CardKind.Goto && card.Step >= 0) _byStep.TryAdd(card.Step, panel);
        panel.GuiInput += new NotKept<InputEvent>(input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
            Select(panel);
            if (click.DoubleClick && card.Kind == CardKind.Goto) GoTo(card.Step);
        }).Do;
        return panel;
    }

    static void SetFold(Control hidden, Godot.Button toggle, string title, bool open)
    {
        hidden.Visible = open;
        toggle.Text = (open ? "▾ " : "▸ ") + title;
    }

    /// <summary>Selects the card of a step and scrolls it into view, opening any fold it is in.</summary>
    void GoTo(int step)
    {
        if (_byStep.TryGetValue(step, out var panel) && IsInstanceValid(panel)) GoTo(panel, Select);
        else _status.Text = "That step is not shown.";
    }

    /// <summary>The same for the first of the project's changes at a step, or for the step when only its text is changed.</summary>
    void GoToChange(int step)
    {
        if (_flow is null) return;
        string name = _flow.Chart.Events[step].Name;
        if (_changePanels.FirstOrDefault(pair => pair.Value == (name, 0)).Key is { } change) GoTo(change, ChooseChange);
        else if (_byStep.ContainsKey(step)) GoTo(step);
    }

    async void GoTo(PanelContainer panel, Action<PanelContainer> select)
    {
        for (Node? above = panel.GetParent(); above is not null && above != _canvas; above = above.GetParent())
            if (above is Control control && _folds.TryGetValue(control, out var fold))
                SetFold(control, fold.Toggle, fold.Title, true);
        select(panel);
        // The folds just opened have no place, and the scroll area no new size, until a frame or two later.
        for (int frame = 0; frame < 2; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(panel)) return;
        var at = panel.GlobalPosition - _canvas.GlobalPosition;
        // (in the middle, so that what is said before it shows too, or higher where the end of it would not)
        float room = _scroll.Size.Y - (_scroll.GetHScrollBar() is { Visible: true } bar ? bar.Size.Y : 0);
        _scroll.ScrollVertical = Math.Max(0, (int)Math.Ceiling(at.Y - Math.Max(0, Math.Min(room / 2, room - panel.Size.Y))));
        _scroll.ScrollHorizontal = Math.Max(0, (int)(at.X + panel.Size.X / 2 - _scroll.Size.X / 2));
    }

    const string StepMeta = "ocarina_step";

    void Select(PanelContainer panel)
    {
        // A text box that still has the keyboard saves as the click lands, before this runs, and that draws every card
        // again: the panel that was clicked is then an old one, though it still answers. Its step is kept on it so the
        // same step's new card can be selected instead (a click on an old card must not be lost, or the selection stays
        // where it was until something else redraws).
        if (!_cards.ContainsKey(panel))
        {
            int old = panel.HasMeta(StepMeta) ? panel.GetMeta(StepMeta).AsInt32() : -1;
            if (old < 0 || !_byStep.TryGetValue(old, out var current)) return;
            panel = current;
        }
        var wanted = _cards[panel];
        Try(CommitEditor);
        Try(CommitText);
        // Saving a typed text here draws every card again too: go on with the same step's new card.
        if (!IsInstanceValid(panel) || !_cards.ContainsKey(panel))
        {
            if (wanted.Kind == CardKind.Goto || wanted.Step < 0 || !_byStep.TryGetValue(wanted.Step, out var again)) return;
            panel = again;
        }
        if (_chosenPanel is not null && IsInstanceValid(_chosenPanel))
            _chosenPanel.AddThemeStyleboxOverride("panel", ChangeStyle(selected: false));
        _chosenPanel = null;
        _chosen = null;
        _editor.Visible = false;
        if (_selected is not null && IsInstanceValid(_selected) && _cards.TryGetValue(_selected, out var before))
            Mark(_selected, false);
        _selected = panel;
        var card = _cards[panel];
        Mark(panel, true);
        var lines = new List<string> { $"[b]{card.Title}[/b]" };
        if (card.Text.Length > 0) lines.Add(card.Text.Replace("[", "[lb]"));
        if (card.Step >= 0 && _flow is not null)
        {
            lines.Add($"\n[b]Step[/b] {card.Name}");
            var entries = _flow.Entries(card.Step);
            if (entries.Count > 0)
                lines.Add($"[b]Reached from[/b] {string.Join(", ", entries.Take(6))}"
                    + (entries.Count > 6 ? $" and {entries.Count - 6} more" : "")
                    + (entries.Count > 1 ? "\nA change here shows in all of them." : ""));
            if (CanChange(card))
                lines.Add(_flow.Template(card.Step) is { } template ? $"A new line here is said as {template.Actor}."
                    : "No line of this conversation can be copied, so a change here can only set flags.");
        }
        _detail.Text = string.Join('\n', lines);
        ShowText(card);
        ShowGameFlag(card);
    }
}

static class DialogWorkspaceExtensions
{
    public static T WithChild<T>(this T parent, Node child) where T : Node
    {
        parent.AddChild(child);
        return parent;
    }
}
