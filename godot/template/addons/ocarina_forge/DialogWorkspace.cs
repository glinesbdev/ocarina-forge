using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Dialog tab beside 2D, 3D and Script: a game conversation as cards. Game steps are locked and show the game's
/// own line. A "+" before a step adds a line of the project's own, which is kept in the same file as the Talk dock's
/// changes (see DialogWorkspace.Editing.cs).
/// </summary>
[Tool]
public partial class DialogWorkspace : HSplitContainer
{
    const int CardWidth = 250, ListWidth = 210, DetailWidth = 230, MostFound = 200;

    readonly Godot.Button _character = new() { Text = "Talks of the selected character" };
    readonly Godot.Button _refresh = new()
    {
        Text = "Look in the open map again",
        TooltipText = "Lists the actors of the scene open in the editor that have a conversation.",
    };
    readonly ItemList _actors = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, CustomMinimumSize = new Vector2(0, 120),
    };
    readonly LineEdit _search = new() { PlaceholderText = "Part of a flow's name" };
    readonly Godot.Button _mine = new() { Text = "My changes" };
    readonly ItemList _found = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly Label _title = new() { Text = "Choose a conversation on the left." };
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

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Dialog";
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(ListWidth, 0) };
        left.AddChild(new Label { Text = "Characters in the open map" });
        left.AddChild(_actors);
        left.AddChild(_refresh);
        left.AddChild(new HSeparator());
        left.AddChild(new Label { Text = "Conversations" });
        left.AddChild(_character);
        left.AddChild(_search);
        left.AddChild(_mine);
        left.AddChild(_found);
        AddChild(left);

        var rest = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(rest);
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var bar = new HBoxContainer();
        bar.AddChild(_title);
        bar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        bar.AddChild(new Label { Text = "Starts at" });
        bar.AddChild(_entries);
        middle.AddChild(bar);
        middle.AddChild(_status);
        _canvas.AddThemeConstantOverride("separation", 0);
        _scroll.AddChild(new MarginContainer { Name = "Pad" }.WithChild(_canvas));
        middle.AddChild(_scroll);
        rest.AddChild(middle);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddChild(new Label { Text = "Selected card" });
        right.AddChild(_detail);
        BuildEditing(bar, right);
        BuildTexts(right);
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
        _entries.ItemSelected += _ => Try(ShowCards);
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

    static IEnumerable<(string Flow, string Entry, string Text)> TalkItems(List<CharacterTalk> talks) =>
        talks.Select(talk =>
        {
            string[] when = talk.When.Split("; ");
            string first = when.Length > 1 ? $"{when[0]} (and {when.Length - 1} more)" : when[0];
            return (talk.Flow, talk.Entry, talk.Entry.Length > 0 ? $"{talk.Flow} {talk.Entry}: {first}" : talk.Flow);
        });

    /// <summary>Opens a conversation of the game: what the Character tab's links ask for.</summary>
    /// <param name="entry">The entry point to start at, or empty for the usual one.</param>
    public void OpenFlow(string flow, string entry) => Try(() =>
    {
        Dump();
        Show([(flow, entry, entry.Length > 0 ? $"{flow} {entry}" : flow)]);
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
        Show(names.Take(MostFound).Select(name => (name, "", name)));
        _status.Text = names.Count == 0 ? $"No flow has {part} in its name."
            : names.Count > MostFound ? $"The first {MostFound} of {names.Count} flows. Enter more of the name."
            : $"{names.Count} conversations.";
    }

    void Mine()
    {
        var names = Conversations.Changed(_project);
        Show(names.Select(name => (name, "", name)));
        _status.Text = names.Count == 0 ? "The project changes no conversation yet." : "The conversations you changed.";
    }

    void Show(IEnumerable<(string Flow, string Entry, string Text)> items)
    {
        _found.Clear();
        _listed = [];
        foreach (var (flow, entry, text) in items)
        {
            _listed.Add((flow, entry));
            _found.AddItem(text);
            _found.SetItemTooltip(_found.ItemCount - 1, text);
        }
    }

    void Open(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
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
        int chosen = Enumerable.Range(0, _entries.ItemCount).FirstOrDefault(i => _entries.GetItemText(i) == entry, -1);
        if (chosen < 0)
            chosen = Enumerable.Range(0, _entries.ItemCount).FirstOrDefault(i => _entries.GetItemText(i) == "Talk", 0);
        _entries.Selected = chosen;
        ShowCards();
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
        var edit = _edit = Conversations.Read(_project, _flow.Name).Edit;
        var cards = DialogCards.Build(_flow, entry, Lines().Plain, edit);
        _canvas.AddChild(Chain(cards));
        _status.Text = (_flow.CannotChange ?? "Click a + to add a line before a step, or a blue card to change it.")
            + $" {DialogCards.Count(cards)} steps from {entry}.";
    }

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
        AddEditing(box, card);
        box.AddChild(Panel(card));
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
        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(CardWidth, 0), MouseFilter = MouseFilterEnum.Stop,
            TooltipText = card.Kind == CardKind.Goto ? "Double-click to go to " + card.Target : card.Name,
        };
        panel.AddThemeStyleboxOverride("panel", Style(card, selected: false));
        var inside = new VBoxContainer();
        inside.AddThemeConstantOverride("separation", 2);
        inside.AddChild(new Label { Text = card.Title, Modulate = Accent(card.Kind) });
        if (card.Text.Length > 0)
            inside.AddChild(new Label
            {
                Text = card.Text, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(CardWidth - 24, 0),
            });
        string note = card.Kind is CardKind.End ? ""
            : card.Kind is CardKind.Goto ? "double-click to go there"
            : card.Changes > 0 ? $"{card.Changes} of your changes here" : "game · locked";
        if (note.Length > 0)
            inside.AddChild(new Label
            {
                Text = note, Modulate = card.Changes > 0 ? ForgeUi.Accent : ForgeUi.Muted,
                ThemeTypeVariation = "HeaderSmall",
            });
        panel.AddChild(inside);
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
    async void GoTo(int step)
    {
        if (!_byStep.TryGetValue(step, out var panel) || !IsInstanceValid(panel))
        {
            _status.Text = "That step is not shown.";
            return;
        }
        for (Node? above = panel.GetParent(); above is not null && above != _canvas; above = above.GetParent())
            if (above is Control control && _folds.TryGetValue(control, out var fold))
                SetFold(control, fold.Toggle, fold.Title, true);
        Select(panel);
        // The folds just opened have no place, and the scroll area no new size, until a frame or two later.
        for (int frame = 0; frame < 2; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(panel)) return;
        var at = panel.GlobalPosition - _canvas.GlobalPosition;
        _scroll.ScrollVertical = Math.Max(0, (int)(at.Y - _scroll.Size.Y / 3));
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
            _selected.AddThemeStyleboxOverride("panel", Style(before, selected: false));
        _selected = panel;
        var card = _cards[panel];
        panel.AddThemeStyleboxOverride("panel", Style(card, selected: true));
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
        }
        _detail.Text = string.Join('\n', lines);
        ShowText(card);
        ShowGameFlag(card);
    }

    static Color Accent(CardKind kind) => kind switch
    {
        CardKind.Say or CardKind.Ask => ForgeUi.ThemeColor("font_color", Colors.White) with { A = 1f },
        CardKind.SetFlag or CardKind.CheckFlag => ForgeUi.Role(ForgeRole.Then),
        CardKind.Goto or CardKind.End => ForgeUi.Muted,
        _ => ForgeUi.ThemeColor("font_color", Colors.White) with { A = 0.85f },
    };

    static StyleBoxFlat Style(DialogCard card, bool selected)
    {
        var fill = card.Kind switch
        {
            CardKind.Say or CardKind.Ask => ForgeUi.CardFill.Lerp(ForgeUi.Accent, 0.12f),
            CardKind.SetFlag or CardKind.CheckFlag => ForgeUi.CardFill.Lerp(ForgeUi.Role(ForgeRole.Then), 0.12f),
            CardKind.Goto or CardKind.End => ForgeUi.CardFill,
            _ => ForgeUi.CardFill.Lerp(ForgeUi.HeaderFill, 0.5f),
        };
        var style = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = selected ? ForgeUi.Accent
                : card.Changes > 0 ? ForgeUi.Accent with { A = 0.7f } : ForgeUi.Line,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6,
        };
        style.SetBorderWidthAll(selected ? 2 : 1);
        style.SetCornerRadiusAll(8);
        return style;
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
