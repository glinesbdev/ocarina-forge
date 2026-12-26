using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Dialog tab beside 2D, 3D and Script: a game conversation as cards. Game steps are locked and show the game's
/// own line. A "+" before a step adds a line of the project's own (see DialogWorkspace.Editing.cs).
/// </summary>
[Tool]
public partial class DialogWorkspace : HSplitContainer, IModFileUser
{
    const int CardWidth = 250, ListWidth = 210, DetailWidth = 230, MostFound = 200;

    readonly Godot.Button _character = ForgeUi.Button(ForgeButtonKind.Secondary, "Talks of the selected character", "Node", "", "TalksOfSelected");
    readonly Godot.Button _refresh = ForgeUi.Button(ForgeButtonKind.Secondary, "Look in the open map again", "Reload",
        "Lists the actors of the scene open in the editor that have a conversation.", "LookAgain");
    readonly ForgeFooter _footer = new();
    readonly CheckBox _result = new()
    {
        Name = "Result", Text = "Show with my changes",
        TooltipText = "The conversation as the exported mod leaves it, to read. Turn it off to go on changing it.",
    };
    readonly ItemList _actors = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, CustomMinimumSize = new Vector2(0, 120),
    };
    readonly LineEdit _search = new() { PlaceholderText = "Part of a flow's name" };
    readonly Godot.Button _mine = ForgeUi.Button(ForgeButtonKind.Secondary, "My changes", "Edit", "The conversations your project changes", "MyChanges");
    readonly ItemList _found = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly Label _title = new() { Text = "Choose a conversation on the left." };
    readonly Label _startsAt = new() { Text = "Starts at" };
    readonly OptionButton _entries = new() { FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(180, 0) };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly VBoxContainer _canvas = new() { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
    readonly RichTextLabel _detail = new()
    {
        BbcodeEnabled = true, FitContent = true, CustomMinimumSize = new Vector2(DetailWidth, 0),
    };

    /// <summary>The characters of the open map with conversations, and the conversations of each.</summary>
    List<(string Gyaml, List<CharacterTalk> Talks)> _characters = [];
    /// <summary>The scene the list was made for, so that it is made again only when another opens.</summary>
    string? _scanned;
    bool _scanning;

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    GameLines? _lines;
    List<EventScripts.Source> _sources = [];
    List<(string Flow, string Entry)> _listed = [];
    GameFlow? _flow;
    PanelContainer? _selected;
    readonly Dictionary<PanelContainer, DialogCard> _cards = [];
    /// <summary>The card drawn for each step, where a link to the step goes.</summary>
    readonly Dictionary<int, PanelContainer> _byStep = [];
    /// <summary>The folded steps of each fold, with the button that opens it.</summary>
    readonly Dictionary<Control, (Godot.Button Toggle, string Title)> _folds = [];
    readonly ScrollContainer _scroll = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(200, 200) };

    /// <summary>Game texts was pressed: the plugin shows the Texts page in this one's place.</summary>
    public event Action? ToTexts;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Dialog";
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        // The lists are cards of the design language (see DialogWorkspace.Look.cs).
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(ForgeUi.Px(ListWidth), 0) };
        left.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        // The Dialog tab's other page: the game's own texts (an area's name, a screen's text), TextsWorkspace.
        var texts = ForgeUi.Button(ForgeButtonKind.Secondary, "Game texts", "Translation",
            "Rename areas and write over the game's screen texts and other texts", "GameTexts");
        texts.Pressed += () => ToTexts?.Invoke();
        left.AddChild(texts);
        left.AddChild(BuildOwnList());
        var characters = new ForgeCard("Characters in the open map", editable: false) { Name = "Characters" };
        characters.Body.AddChild(_actors);
        characters.Body.AddChild(_refresh);
        characters.Fill();
        left.AddChild(characters);
        var conversations = new ForgeCard("Conversations", editable: false) { Name = "Conversations" };
        conversations.Body.AddChild(_character);
        conversations.Body.AddChild(_search);
        conversations.Body.AddChild(_mine);
        conversations.Body.AddChild(_found);
        conversations.Fill();
        left.AddChild(conversations);
        // (three lists are taller than a small window, and would push the panel at the bottom out of it)
        (left.SizeFlagsHorizontal, left.SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        AddChild(new ScrollContainer { Name = "Lists", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true }.WithChild(left));

        var rest = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(rest);
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        _title.AddThemeFontSizeOverride("font_size", Math.Max(12, ForgeUi.Px(16)));
        bar.AddChild(_title);
        bar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        bar.AddChild(_startsAt);
        bar.AddChild(_entries);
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
        rest.AddChild(middle);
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
        rest.AddChild(side);

        _character.Pressed += () => Try(FindCharacter);
        _refresh.Pressed += () => Try(() => ScanMap(force: true));
        _actors.ItemSelected += at => Try(() => ChooseCharacter((int)at));
        _search.TextSubmitted += _ => Try(Search);
        _mine.Pressed += () => Try(Mine);
        _found.ItemSelected += at => Try(() => Open((int)at));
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

    void FindCharacter()
    {
        var node = EditorInterface.Singleton.GetSelection().GetSelectedNodes().FirstOrDefault(node =>
            MapEditDock.IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta));
        if (node is null)
        {
            _status.Text = "Select a character in a map's Actors scene.";
            return;
        }
        var dump = Dump();
        var maps = ActorMaps.Open(_project);
        var placement = maps.PrefabSource(node) ?? maps.Placement(node);
        if (placement is null)
        {
            _status.Text = $"{node.Name}: its actor could not be told. Search for its flow by name.";
            return;
        }
        var talks = CharacterTalks.Find(dump, placement.Gyaml, _sources);
        Show(TalkItems(talks));
        _status.Text = talks.Count == 0
            ? $"The game names no conversation for {placement.Gyaml}. Search for a flow by name."
            : $"Conversations of {placement.Gyaml}. Choose one.";
    }

    static IEnumerable<(string Flow, string Entry, string Text, string Tip)> TalkItems(List<CharacterTalk> talks) =>
        talks.Select(talk =>
        {
            string name = talk.Entry.Length > 0 ? $"{talk.Flow} {talk.Entry}" : talk.Flow;
            // A character often starts one entry in many states of the story; the tooltip names them.
            string[] when = talk.When.Split("; ");
            string first = when.Length > 1 ? $"{when[0]} (and {when.Length - 1} more)" : when[0];
            return (talk.Flow, talk.Entry, $"{name}: {first}", $"{name}: {string.Join('\n', when)}");
        });

    /// <summary>Opens a conversation of the game: what the Character tab's links ask for.</summary>
    /// <param name="entry">The entry point to start at, or empty for the usual one.</param>
    public void OpenFlow(string flow, string entry) => Try(() =>
    {
        Dump();
        string name = entry.Length > 0 ? $"{flow} {entry}" : flow;
        Show([(flow, entry, name, name)]);
        _found.Select(0);
        Open(0);
    });

    /// <summary>Called as the tab is shown: the open map's characters are listed when another scene is open.</summary>
    public void Shown() => Try(() => ScanMap(force: false));

    /// <summary>
    /// Finds the actors of the open scene, which a map or its Actors scene, and lists those the game gives a
    /// conversation. Which actor a node stands for is told here; the schedules are read apart from the editor.
    /// </summary>
    void ScanMap(bool force)
    {
        var root = EditorInterface.Singleton.GetEditedSceneRoot();
        string key = root?.SceneFilePath ?? "";
        if (_scanning || (!force && key == _scanned)) return;
        _scanned = key;
        _actors.Clear();
        _characters = [];
        if (root is null)
        {
            _status.Text = "Open a map's scene to list its characters.";
            return;
        }
        var dump = Dump();
        var maps = ActorMaps.Open(_project);
        var named = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var pending = new Stack<Node>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (MapEditDock.IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta))
            {
                if ((maps.PrefabSource(node) ?? maps.Placement(node)) is { } placement)
                {
                    if (!named.TryGetValue(placement.Gyaml, out var nodes)) named.Add(placement.Gyaml, nodes = []);
                    nodes.Add(node.Name);
                }
                continue;
            }
            foreach (var child in node.GetChildren()) pending.Push(child);
        }
        if (named.Count == 0)
        {
            _status.Text = "No actor of the game is in the open scene.";
            return;
        }
        _scanning = true;
        _status.Text = $"Looking for the conversations of {named.Count} kinds of actor in {root.Name}...";
        var sources = _sources;
        var work = Task.Run(() =>
        {
            var rows = CharacterTalks.EventRows(dump);
            return named.Keys.Select(gyaml => (Gyaml: gyaml, Talks: CharacterTalks.Find(dump, gyaml, sources, rows)))
                .Where(item => item.Talks.Count > 0).ToList();
        });
        work.ContinueWith(done => Callable.From(() => Scanned(done, named, root.Name)).CallDeferred());
    }

    void Scanned(Task<List<(string Gyaml, List<CharacterTalk> Talks)>> done, SortedDictionary<string, List<string>> named,
        string map)
    {
        _scanning = false;
        if (done.IsFaulted)
        {
            _scanned = null;
            _status.Text = "The characters could not be listed. " + done.Exception?.GetBaseException().Message;
            return;
        }
        _characters = done.Result;
        foreach (var (gyaml, _) in _characters)
        {
            var nodes = named[gyaml];
            _actors.AddItem(nodes.Count > 1 ? $"{gyaml} (x{nodes.Count})" : gyaml);
            _actors.SetItemTooltip(_actors.ItemCount - 1,
                string.Join(", ", nodes.Take(8)) + (nodes.Count > 8 ? $" and {nodes.Count - 8} more" : ""));
        }
        _status.Text = _characters.Count == 0
            ? $"None of the {named.Count} kinds of actor in {map} has a conversation. Search for a flow by name."
            : $"{_characters.Count} of the {named.Count} kinds of actor in {map} have conversations. Choose one.";
    }

    /// <summary>Lists a character's conversations and opens the first, the one for talking to them.</summary>
    void ChooseCharacter(int at)
    {
        if (at < 0 || at >= _characters.Count) return;
        Show(TalkItems(_characters[at].Talks));
        if (_found.ItemCount == 0) return;
        _found.Select(0);
        Open(0);
    }

    void Search()
    {
        Dump();
        string part = _search.Text.Trim();
        if (part.Length == 0)
        {
            _status.Text = "Enter part of a flow's name. A character's flow usually has the character's name.";
            return;
        }
        var names = _sources.Select(source => source.Name)
            .Where(name => name.Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
        Show(names.Take(MostFound).Select(name => (name, "", name, name)));
        _status.Text = names.Count == 0 ? $"No flow has {part} in its name."
            : names.Count > MostFound ? $"The first {MostFound} of {names.Count} flows. Enter more of the name."
            : $"{names.Count} conversations.";
    }

    void Mine()
    {
        var names = Conversations.Changed(_project);
        Show(names.Select(name => (name, "", name, name)));
        _status.Text = names.Count == 0 ? "The project changes no conversation yet." : "The conversations you changed.";
    }

    void Show(IEnumerable<(string Flow, string Entry, string Text, string Tip)> items)
    {
        _found.Clear();
        _listed = [];
        foreach (var (flow, entry, text, tip) in items)
        {
            _listed.Add((flow, entry));
            _found.AddItem(text);
            _found.SetItemTooltip(_found.ItemCount - 1, tip);
        }
    }

    void Open(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
        LeaveOwn();
        var (name, entry) = _listed[at];
        _flow = GameFlow.Load(Dump(), name, _sources);
        _entries.Clear();
        _title.Text = name;
        if (_flow is null)
        {
            _status.Text = $"{name} holds no conversation.";
            ShowCards();
            return;
        }
        foreach (var point in _flow.Chart.EntryPoints) _entries.AddItem(point.Name);
        // The entry asked for, else the one to see the project's change from, else the one for talking.
        int chosen = EntryAt(entry);
        var start = chosen < 0 ? StartFor(Conversations.Read(_project, name).Edit, KeptStart(name)) : null;
        if (start is { } change) chosen = EntryAt(change.Entry);
        _entries.Selected = chosen >= 0 ? chosen : Math.Max(0, EntryAt("Talk"));
        ShowCards();
        if (start is not null) GoToChange(start.Value.Step);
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
        panel.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
            Select(panel);
            if (click.DoubleClick && card.Kind == CardKind.Goto) GoTo(card.Step);
        };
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
        // (in the middle, so that what is said before it shows too)
        _scroll.ScrollVertical = Math.Max(0, (int)(at.Y - _scroll.Size.Y / 2));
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
