using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Forge tab's page for a conversation (<see cref="ForgeWorkspace"/>), as cards: one of the game's or one of the author's own.
/// What an author puts into one of the game's is in DialogWorkspace.Editing.cs, what is changed in the game's own steps in
/// DialogWorkspace.Texts.cs, and how both kinds are changed, written and undone in DialogWorkspace.Own.cs. What finds a conversation
/// of the game is in DialogWorkspace.Finder.cs.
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
    readonly Dictionary<Control, (Godot.Button Toggle, DialogCard Card)> _folds = [];
    /// <summary>The steps in folds that were opened, which stay open as the cards are drawn again.</summary>
    readonly HashSet<int> _unfolded = [];
    /// <summary>How often the cards were drawn, and how often a card was scrolled to: both wait for a frame, and may come between one another.</summary>
    int _drawn, _went;
    int _shownSteps;
    /// <summary>The cards. What they ask for in height is little: with more, the bottom panel would be out of a low window.</summary>
    readonly ScrollContainer _scroll = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth + 40), 120) };

    const string NoneShown = "Choose a conversation on the left.", ClickOne = "Click a card to read it and to change it.";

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
        AddToGroup(ModFileWatch.Group);
        bar.AddChild(_undo);
        bar.AddChild(_redo);
        _undo.Disabled = _redo.Disabled = true;
        _undo.Pressed += () => Try(() => StepOwn(undo: true));
        _redo.Pressed += () => Try(() => StepOwn(undo: false));
        BuildGameFields(right);
        BuildOwnFields(right);
        // What is shown for a change is taller than the tab may be.
        var side = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(DetailWidth, 0),
        };
        side.AddChild(right);
        AddChild(side);

        _entries.ItemSelected += _ => Try(() => { CommitOwn(); DrawNow(); _status.Text = Standing(); KeepStart(); });
        _result.Toggled += _ => Try(() => { CommitOwn(); _ownStep = 0; DrawNow(); FillOwn(); _status.Text = Standing(); });
        _detail.Text = ClickOne;
        SetProcessInput(false);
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
        _export = null;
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
        if (place.Step >= 0 && _talk?.All().ElementAtOrDefault(place.Step) is { } step) ChooseOwn(step.Id);
        else if (_flow is not null && _byStep.TryGetValue(place.Game, out var panel)) Select(panel);
        ScrollTo(place);
    }

    /// <summary>Where a conversation was when another was opened.</summary>
    /// <param name="Step">The chosen step of the author's, by its place among them, or -1.</param>
    /// <param name="Game">The chosen step of the game's, or -1.</param>
    sealed record Place(string Entry, int Step, int Game, int Down, int Across);
    readonly Dictionary<ForgeDocument, Place> _places = [];

    void RememberPlace()
    {
        if (Document is { } document)
            _places[document] = new(_flow is not null && _entries.Selected >= 0 ? _entries.GetItemText(_entries.Selected) : "",
                _talk?.All().ToList().FindIndex(step => step.Id == _ownStep) ?? -1, _gameStep, _scroll.ScrollVertical, _scroll.ScrollHorizontal);
    }

    async void ScrollTo(Place place)
    {
        // (the cards have their places two frames after they are drawn, and those of an own one are drawn at the end of this)
        for (int frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this)) return;
        _went++;
        (_scroll.ScrollVertical, _scroll.ScrollHorizontal) = (place.Down, place.Across);
    }

    /// <summary>Puts the conversation shown away. What is typed is written first.</summary>
    internal void CloseConversation()
    {
        ModFileWatch.Leave(this);
        Try(() => PutAway());
        _status.Text = "";
    }

    /// <param name="keep">What is typed is written first. Not when the file is gone, or cannot be read.</param>
    void PutAway(bool keep = true)
    {
        if (keep) CommitOwn();
        Forget();
        DrawNow();
        FillOwn();
        EnableUndo();
        MarkFound();
        _title.Text = NoneShown;
    }

    /// <summary>Nothing of the conversation that was shown is left. The fields still hold what it says, and none of it is the next one's.</summary>
    void Forget()
    {
        StopPicking();
        _ownTake = null;
        (_own, _flow, _talk, _ownStep, _gameStep, _ownProblems, _valueProblems) = (null, null, null, 0, -1, [], []);
        _entries.Clear();
        _unfolded.Clear();
        _ownFile.Close();
    }

    /// <summary>Says in the place of a conversation why it cannot be shown.</summary>
    void Cannot(string name, string why)
    {
        Try(() => PutAway());
        _title.Text = name;
        _status.Text = why;
    }

    void OpenGame(string name, string entry)
    {
        var flow = GameFlow.Load(Dump(), name, _sources) ?? throw new InvalidOperationException($"{name} holds no conversation.");
        RememberPlace();
        CommitOwn();
        Forget();
        _flow = flow;
        var (edit, unread) = Conversations.Read(_project, name);
        _talk = Held(new GameTalkEdit(edit, step => GameTalkExport.Plain(flow, step)));
        _ownFile.Took(Conversations.File(_project, name));
        _title.Text = name;
        OwnShown(false);
        LoadNames();
        foreach (var point in _flow.Chart.EntryPoints) _entries.AddItem(point.Name);
        // The entry asked for, else the one to see the project's change from, else the one for talking.
        int chosen = EntryAt(entry);
        var start = chosen < 0 ? StartFor(edit, KeptStart(name)) : null;
        // (a change at the start of an entry point is at no step)
        var first = chosen < 0 && start is null ? Game!.Steps.FirstOrDefault(part => part.Part!.At.Kind == TalkAt.Entry && EntryAt(part.Part.At.Name) >= 0) : null;
        if (start is { } change) chosen = EntryAt(change.Entry);
        else if (first is not null) chosen = EntryAt(first.Part!.At.Name);
        if (_entries.ItemCount > 0) _entries.Selected = chosen >= 0 ? chosen : Math.Max(0, EntryAt("Talk"));
        Look();
        DrawNow();
        FillOwn();
        EnableUndo();
        MarkFound();
        _status.Text = unread.Count > 0 ? string.Join("\n", unread) : Standing();
        if (start is not null) GoToChange(start.Value.Step);
        else if (first is not null) GoToOwn(First(first));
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
        if (_flow is null || _entries.Selected < 0) return;
        string entry = _entries.GetItemText(_entries.Selected);
        if (StartFor(Game!.Edit(), entry)?.Entry == entry && KeptStart(_flow.Name) != entry)
            EditorInterface.Singleton.GetEditorSettings().SetProjectMetadata(Settings, StartSetting + _flow.Name, entry);
    }

    /// <summary>Draws the cards of the conversation shown, and marks the one that is chosen.</summary>
    void DrawNow()
    {
        _drawn++;
        // Taken out at once, not only queued for freeing: a queued card stays in the tree and drawn until the end of the
        // frame (and the editor may not run one for a while), so the graph showed twice after a change.
        foreach (var child in _canvas.GetChildren())
        {
            _canvas.RemoveChild(child);
            child.QueueFree();
        }
        _cards.Clear();
        _byStep.Clear();
        _folds.Clear();
        _slots.Clear();
        _endings.Clear();
        _ownPanels.Clear();
        _selected = null;
        if (_talk is null) { _detail.Text = ClickOne; return; }
        if (_own is not null) _canvas.AddChild(Chain(Yours(new OwnTalkCards(_talk))));
        else if (_entries.Selected >= 0) DrawGame(_entries.GetItemText(_entries.Selected));
        if (_ownPanels.TryGetValue(_ownStep, out var chosen)) chosen.Selected = true;
        if (_byStep.TryGetValue(_gameStep, out var game)) Mark(_selected = game, true);
        SayDetail();
    }

    /// <summary>Cards of the author's, each with the place a step put before it goes to.</summary>
    List<DialogCard> Yours(OwnTalkCards own)
    {
        foreach (var (card, slot) in own.Slots) _slots[card] = slot;
        return own.Cards;
    }

    /// <summary>Whether a card of the shown result is a step the project's changes add.</summary>
    bool Added(DialogCard card) => _flow is not null && card.Step >= _flow.Chart.Events.Count;

    /// <param name="head">The way or the entry point of the game's the cards come after.</param>
    /// <param name="bare">The first card has its "+" elsewhere.</param>
    Control Chain(List<DialogCard> cards, TalkSpot? head = null, bool bare = false)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        column.AddThemeConstantOverride("separation", 0);
        if (head is not null) AddPlace(column, head, () => GameTalkPlaces.Head(_flow!, head, cards.FirstOrDefault()?.Kind != CardKind.Goto));
        for (int i = 0; i < cards.Count; i++)
        {
            if (i > 0) column.AddChild(Wire());
            column.AddChild(DrawCard(cards[i], bare && i == 0));
        }
        return column;
    }

    static Control Wire() => new ColorRect
    {
        CustomMinimumSize = new Vector2(2, 12), Color = ForgeUi.Line,
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
    };

    Control DrawCard(DialogCard card, bool bare)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        box.AddThemeConstantOverride("separation", 0);
        if (card.Kind == CardKind.Folded)
        {
            if (!bare) AddPlace(box, card.Hidden[0]);
            var hidden = Chain(card.Hidden, bare: true);
            var toggle = new Godot.Button { Flat = true, CustomMinimumSize = new Vector2(CardWidth, 0) };
            _folds[hidden] = (toggle, card);
            SetFold(hidden, card.Hidden.Any(step => _unfolded.Contains(step.Step)));
            toggle.Pressed += () => SetFold(hidden, !hidden.Visible);
            box.AddChild(toggle);
            box.AddChild(hidden);
            return box;
        }
        bool mine = _slots.TryGetValue(card, out var slot);
        if (mine) box.AddChild(Insert("Add a step here, or drop one here to move it", _ => slot!));
        else if (!bare) AddPlace(box, card);
        box.AddChild(mine ? OwnPanel(card, slot!) : Panel(card));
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
                one.AddChild(Chain(lane.Cards, !mine && lane.Answer >= 0 && !_result.ButtonPressed ? new TalkSpot(TalkAt.Way, card.Name, lane.Answer) : null));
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

    void SetFold(Control hidden, bool open)
    {
        var (toggle, card) = _folds[hidden];
        hidden.Visible = open;
        toggle.Text = (open ? "▾ " : "▸ ") + card.Title;
        foreach (var step in card.Hidden) { if (open) _unfolded.Add(step.Step); else _unfolded.Remove(step.Step); }
    }

    /// <summary>Selects the card of a step and scrolls it into view, opening any fold it is in.</summary>
    void GoTo(int step)
    {
        if (_byStep.TryGetValue(step, out var panel) && IsInstanceValid(panel)) GoTo(panel, Select);
        else _status.Text = "That step is not shown from where this starts. Choose another start above.";
    }

    /// <summary>The same for the first of what the author put in at a step, or for the step when only the step itself is changed.</summary>
    void GoToChange(int step)
    {
        string name = _flow!.Chart.Events[step].Name;
        if (Game!.Steps.FirstOrDefault(part => part.Part!.At.Kind != TalkAt.Entry && part.Part.At.Name == name && _ownPanels.ContainsKey(part.Id)) is { } part) GoToOwn(First(part));
        else if (_byStep.ContainsKey(step)) GoTo(step);
    }

    async void GoTo(PanelContainer panel, Action<PanelContainer> select)
    {
        for (Node? above = panel.GetParent(); above is not null && above != _canvas; above = above.GetParent())
            if (above is Control control && _folds.ContainsKey(control)) SetFold(control, true);
        select(panel);
        // The folds just opened have no place, and the scroll area no new size, until a frame or two later. When the cards
        // are drawn again meanwhile (the names of the game's were read), the new card of what is chosen is the one to show.
        int drawn;
        do
        {
            drawn = _drawn;
            for (int frame = 0; frame < 2; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(this)) return;
        } while (drawn != _drawn);
        if (!IsInstanceValid(panel) && (_ownPanels.TryGetValue(_ownStep, out var card) ? card : _byStep.GetValueOrDefault(_gameStep)) is { } again) panel = again;
        if (!IsInstanceValid(panel)) return;
        _went++;
        var at = panel.GlobalPosition - _canvas.GlobalPosition;
        // (in the middle, so that what is said before it shows too, or higher where the end of it would not)
        float room = _scroll.Size.Y - (_scroll.GetHScrollBar() is { Visible: true } bar ? bar.Size.Y : 0);
        _scroll.ScrollVertical = Math.Max(0, (int)Math.Ceiling(at.Y - Math.Max(0, Math.Min(room / 2, room - panel.Size.Y))));
        _scroll.ScrollHorizontal = Math.Max(0, (int)(at.X + panel.Size.X / 2 - _scroll.Size.X / 2));
    }

    const string StepMeta = "ocarina_step";

    void Select(PanelContainer panel)
    {
        // A card of a drawing that is gone still answers a click. Its step is kept on it, so that the same step's new card is taken.
        if (!_cards.ContainsKey(panel))
        {
            int old = panel.HasMeta(StepMeta) ? panel.GetMeta(StepMeta).AsInt32() : -1;
            if (old < 0 || !_byStep.TryGetValue(old, out var current)) return;
            panel = current;
        }
        var card = _cards[panel];
        if (_picking != 0) { Try(() => PickGame(card)); return; }
        Try(CommitOwn);
        if (_ownPanels.TryGetValue(_ownStep, out var own) && IsInstanceValid(own)) own.Selected = false;
        if (_selected is not null && IsInstanceValid(_selected)) Mark(_selected, false);
        _ownStep = 0;
        // (a step that is only in the result is none of the game's)
        _gameStep = card.Kind is CardKind.Goto or CardKind.End || Added(card) ? -1 : card.Step;
        Mark(_selected = panel, true);
        SayDetail();
        FillOwn();
    }

    /// <summary>What the chosen card is, in words.</summary>
    void SayDetail()
    {
        if (_talk?.Find(_ownStep) is { } own && Game?.PlaceOf(own.Id) is { } part)
        {
            string where = GameTalkEdit.Words(part.Part!.At);
            int next = _flow is null ? -1 : GameTalkCheck.Target(_flow, part.Part.At);
            _detail.Text = $"[b]Yours[/b]\n{char.ToUpperInvariant(where[0])}{where[1..]}.{(next < 0 ? "" : $"\nThe game's next step: {GameWords(next).Replace("[", "[lb]")}")}";
            return;
        }
        if (_selected is null || !_cards.TryGetValue(_selected, out var card)) { _detail.Text = ClickOne; return; }
        var lines = new List<string> { $"[b]{card.Title}[/b]" };
        if (card.Text.Length > 0) lines.Add(card.Text.Replace("[", "[lb]"));
        if (card.Step >= 0 && _flow is not null && !Added(card))
        {
            lines.Add($"\n[b]Step[/b] {card.Name}");
            var entries = _flow.Entries(card.Step);
            if (entries.Count > 0)
                lines.Add($"[b]Reached from[/b] {string.Join(", ", entries.Take(6))}"
                    + (entries.Count > 6 ? $" and {entries.Count - 6} more" : "")
                    + (entries.Count > 1 ? "\nA change here shows in all of them." : ""));
            if (card.Kind != CardKind.Goto && _flow.CannotChange is null && !_result.ButtonPressed)
                lines.Add(_flow.Template(card.Step) is { } template ? $"A new line here is said by {(template.Actor == OwnTalkFlow.Partner ? "whoever Link is talking to" : template.Actor)}, or by whom you choose."
                    : $"Nobody speaks in this conversation, so a new line here is said by Navi, or under a name you give.");
        }
        else if (!_result.ButtonPressed && card.Kind == CardKind.End)
            lines.Add("Nothing can be put here. Add it before the step above, or choose \"The conversation ends\" after yours.");
        if (card.Kind == CardKind.Goto && !_result.ButtonPressed && _own is null)
            lines.Add("This only leads on. Double-click it to go to that step, and add something before it there.");
        _detail.Text = string.Join('\n', lines);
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
