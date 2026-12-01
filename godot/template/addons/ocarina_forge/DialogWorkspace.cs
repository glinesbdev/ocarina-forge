using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Dialog tab beside 2D, 3D and Script: a game conversation as cards. Game steps are locked and show the game's
/// own line. This first version only reads; changes are still made in the Talk dock.
/// </summary>
[Tool]
public partial class DialogWorkspace : HSplitContainer
{
    const int CardWidth = 250, ListWidth = 210, DetailWidth = 230, MostFound = 200;

    readonly Godot.Button _character = new() { Text = "Talks of the selected character" };
    readonly LineEdit _search = new() { PlaceholderText = "Part of a flow's name" };
    readonly Godot.Button _mine = new() { Text = "My changes" };
    readonly ItemList _found = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly Label _title = new() { Text = "Choose a conversation on the left." };
    readonly OptionButton _entries = new() { FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(180, 0) };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly VBoxContainer _canvas = new() { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
    readonly RichTextLabel _detail = new()
    {
        BbcodeEnabled = true, FitContent = false, SizeFlagsVertical = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(DetailWidth, 0),
    };

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    GameLines? _lines;
    List<EventScripts.Source> _sources = [];
    List<(string Flow, string Entry)> _listed = [];
    GameFlow? _flow;
    PanelContainer? _selected;
    readonly Dictionary<PanelContainer, DialogCard> _cards = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Dialog";
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(ListWidth, 0) };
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
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(200, 200) };
        _canvas.AddThemeConstantOverride("separation", 0);
        scroll.AddChild(new MarginContainer { Name = "Pad" }.WithChild(_canvas));
        middle.AddChild(scroll);
        rest.AddChild(middle);
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(DetailWidth, 0) };
        right.AddChild(new Label { Text = "Selected card" });
        right.AddChild(_detail);
        rest.AddChild(right);

        _character.Pressed += () => Try(FindCharacter);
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
        Show(talks.Select(talk =>
        {
            string[] when = talk.When.Split("; ");
            string first = when.Length > 1 ? $"{when[0]} (and {when.Length - 1} more)" : when[0];
            return (talk.Flow, talk.Entry, talk.Entry.Length > 0 ? $"{talk.Flow} {talk.Entry}: {first}" : talk.Flow);
        }));
        _status.Text = talks.Count == 0
            ? $"The game names no conversation for {placement.Gyaml}. Search for a flow by name."
            : $"Conversations of {placement.Gyaml}. Choose one.";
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
        foreach (var child in _canvas.GetChildren()) child.QueueFree();
        _cards.Clear();
        _selected = null;
        _detail.Text = "Click a card to read it.";
        if (_flow is null || _entries.ItemCount == 0) return;
        string entry = _entries.GetItemText(_entries.Selected);
        var edit = Conversations.Read(_project, _flow.Name).Edit;
        var cards = DialogCards.Build(_flow, entry, Lines().Plain, edit);
        _canvas.AddChild(Chain(cards));
        _status.Text = (_flow.CannotChange ?? "You can change this conversation in the Talk dock. Editing here is coming.")
            + $" {DialogCards.Count(cards)} steps from {entry}.";
    }

    Control Chain(List<DialogCard> cards)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        column.AddThemeConstantOverride("separation", 0);
        for (int i = 0; i < cards.Count; i++)
        {
            if (i > 0) column.AddChild(Wire());
            column.AddChild(Draw(cards[i]));
        }
        return column;
    }

    static Control Wire() => new ColorRect
    {
        CustomMinimumSize = new Vector2(2, 12), Color = new Color(0.5f, 0.5f, 0.55f),
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
    };

    Control Draw(DialogCard card)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        box.AddThemeConstantOverride("separation", 0);
        if (card.Kind == CardKind.Folded)
        {
            var hidden = Chain(card.Hidden);
            hidden.Visible = false;
            var toggle = new Godot.Button { Text = $"▸ {card.Title}", Flat = true, CustomMinimumSize = new Vector2(CardWidth, 0) };
            toggle.Pressed += () =>
            {
                hidden.Visible = !hidden.Visible;
                toggle.Text = (hidden.Visible ? "▾ " : "▸ ") + card.Title;
            };
            box.AddChild(toggle);
            box.AddChild(hidden);
            return box;
        }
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
                    Modulate = new Color(0.75f, 0.8f, 0.9f),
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
            TooltipText = card.Name,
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
        string note = card.Kind is CardKind.Goto or CardKind.End ? ""
            : card.Changes > 0 ? $"{card.Changes} of your changes here" : "game · locked";
        if (note.Length > 0)
            inside.AddChild(new Label
            {
                Text = note, Modulate = card.Changes > 0 ? new Color(0.45f, 0.75f, 1f) : new Color(1, 1, 1, 0.45f),
                ThemeTypeVariation = "HeaderSmall",
            });
        panel.AddChild(inside);
        _cards[panel] = card;
        panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Select(panel);
        };
        return panel;
    }

    void Select(PanelContainer panel)
    {
        if (_selected is not null && _cards.TryGetValue(_selected, out var before))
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
    }

    static Color Accent(CardKind kind) => kind switch
    {
        CardKind.Say or CardKind.Ask => new Color(1f, 1f, 1f),
        CardKind.SetFlag or CardKind.CheckFlag => new Color(0.55f, 0.9f, 0.7f),
        CardKind.Goto or CardKind.End => new Color(0.7f, 0.7f, 0.72f),
        _ => new Color(0.8f, 0.8f, 0.85f),
    };

    static StyleBoxFlat Style(DialogCard card, bool selected)
    {
        var fill = card.Kind switch
        {
            CardKind.Say or CardKind.Ask => new Color(0.2f, 0.22f, 0.27f),
            CardKind.SetFlag or CardKind.CheckFlag => new Color(0.16f, 0.25f, 0.22f),
            CardKind.Goto or CardKind.End => new Color(0.17f, 0.17f, 0.18f),
            _ => new Color(0.19f, 0.19f, 0.21f),
        };
        var style = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = selected ? new Color(0.22f, 0.54f, 0.87f)
                : card.Changes > 0 ? new Color(0.22f, 0.54f, 0.87f, 0.7f) : new Color(1, 1, 1, 0.12f),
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
