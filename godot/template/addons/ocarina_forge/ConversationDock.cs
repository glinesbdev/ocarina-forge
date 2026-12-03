using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Changes the game's conversations: a character's lines, and the project's flags a conversation checks and sets.
/// </summary>
[Tool]
public partial class ConversationDock : VBoxContainer
{
    const int MostFound = 200;

    readonly Godot.Button _character = new() { Name = "FromActor", Text = "Talks of the selected character" };
    readonly LineEdit _search = new() { Name = "Search", PlaceholderText = "Part of a flow's name, such as Kokiri_012" };
    readonly Godot.Button _find = new() { Name = "Find", Text = "Find" };
    readonly Godot.Button _mine = new() { Name = "Mine", Text = "My changes" };
    readonly ItemList _found = List("Found", 90);
    readonly OptionButton _entries = new() { Name = "Entries", FitToLongestItem = false, ClipText = true };
    readonly CheckBox _result = new()
    {
        Name = "Result", Text = "Show with my changes",
        TooltipText = "The conversation as the exported mod leaves it. Added steps start with +.",
    };
    readonly ItemList _steps = List("Steps", 220);
    readonly Label _detail = Note("Detail");
    readonly ItemList _changes = List("Changes", 70);
    readonly Godot.Button _up = new() { Name = "Up", Text = "Move up" };
    readonly Godot.Button _remove = new() { Name = "Remove", Text = "Remove change" };
    readonly OptionButton _when = new() { Name = "When" };
    readonly LineEdit _whenFlag = new() { Name = "WhenFlag", PlaceholderText = "On/off flag to check" };
    readonly OptionButton _whenPick = new() { Name = "WhenPick" };
    readonly TextEdit _say = new()
    {
        Name = "Say", CustomMinimumSize = new Vector2(0, 100), WrapMode = TextEdit.LineWrappingMode.None,
        PlaceholderText = "The character's line. Break lines yourself;\na blank line starts a new box.",
        TooltipText = "The game's boxes hold up to 3 lines. A brace is written twice: {{ or }}.",
    };
    readonly LineEdit _setFlag = new() { Name = "SetFlag", PlaceholderText = "Flag to set afterwards" };
    readonly OptionButton _setPick = new() { Name = "SetPick" };
    readonly CheckBox _setOn = new() { Name = "SetOn", Text = "On", ButtonPressed = true };
    readonly Godot.Button _setAdd = new() { Name = "SetAdd", Text = "Set this flag" };
    readonly ItemList _sets = List("Sets", 45);
    readonly Godot.Button _setRemove = new() { Name = "SetRemove", Text = "Do not set it" };
    readonly OptionButton _then = new() { Name = "Then" };
    readonly Godot.Button _add = ForgeUi.Button(ForgeButtonKind.Secondary, "Add change", "Add", "", "Add");
    readonly Godot.Button _update = new() { Name = "Update", Text = "Update selected" };
    readonly Label _status = Note("Status", width: 200);

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    GameLines? _lines;
    List<EventScripts.Source> _sources = [];
    List<(string Flow, string Entry)> _listed = [];
    GameFlow? _flow;
    List<int> _shown = [];
    /// <summary>The step of the game's flow that the changes below belong to, or empty.</summary>
    string _step = "";
    readonly List<FlagValue> _setting = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Talk";
        _project = ProjectSettings.GlobalizePath("res://");
        // The dock is taller than most screens leave it, so it scrolls, with what it last said kept in view below.
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 200),
        };
        AddChild(scroll);
        var page = new VBoxContainer { Name = "Page", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(page);

        page.AddChild(new Label { Text = "Conversations" });
        page.AddChild(_character);
        page.AddChild(Row(_search, _find));
        page.AddChild(_mine);
        page.AddChild(_found);
        page.AddChild(_entries);
        page.AddChild(_result);
        page.AddChild(_steps);
        page.AddChild(_detail);

        page.AddChild(new HSeparator());
        page.AddChild(new Label
        {
            Text = "Changes at this step (the first that fits happens)",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        page.AddChild(_changes);
        page.AddChild(Row(_up, _remove));

        page.AddChild(new HSeparator());
        _when.AddItem("Always");
        _when.AddItem("While a flag is on");
        _when.AddItem("While a flag is off");
        page.AddChild(_when);
        page.AddChild(Row(_whenFlag, _whenPick));
        page.AddChild(_say);
        page.AddChild(Row(_setFlag, _setPick));
        page.AddChild(Row(_setOn, _setAdd));
        page.AddChild(_sets);
        page.AddChild(_setRemove);
        _then.AddItem("In place of the game's step");
        _then.AddItem("Then the game's step runs");
        _then.AddItem("Then the conversation ends");
        page.AddChild(_then);
        page.AddChild(Row(_add, _update));
        AddChild(_status);

        _character.Pressed += () => Try(FindCharacter);
        _find.Pressed += () => Try(Search);
        _search.TextSubmitted += _ => Try(Search);
        _mine.Pressed += () => Try(Mine);
        _found.ItemSelected += at => Try(() => Open((int)at));
        _entries.ItemSelected += _ => Try(ShowSteps);
        _result.Toggled += _ => Try(ShowSteps);
        _steps.ItemSelected += at => Try(() => ChooseStep((int)at));
        _changes.ItemSelected += at => Try(() => ChooseChange((int)at));
        _up.Pressed += () => Try(MoveUp);
        _remove.Pressed += () => Try(RemoveChange);
        _when.ItemSelected += _ => ShowWhen();
        _whenPick.ItemSelected += at => Pick(_whenPick, _whenFlag, (int)at);
        _setPick.ItemSelected += at => Pick(_setPick, _setFlag, (int)at);
        _setAdd.Pressed += () => Try(AddSet);
        _setRemove.Pressed += RemoveSet;
        _add.Pressed += () => Try(() => Save(replace: false));
        _update.Pressed += () => Try(() => Save(replace: true));
        // Flags are declared in another tab, so each list is read again as it opens.
        foreach (var pick in new[] { _whenPick, _setPick }) pick.GetPopup().AboutToPopup += () => Try(ListFlags);
        ShowWhen();
        Try(ListFlags);
        Enable();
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
            _status.Text = $"{node.Name}: its actor could not be told. Find its flow by name.";
            return;
        }
        var talks = CharacterTalks.Find(dump, placement.Gyaml, _sources);
        Show(talks.Select(talk =>
        {
            string name = talk.Entry.Length > 0 ? $"{talk.Flow} {talk.Entry}" : talk.Flow;
            // A character often starts one entry in many states of the story; the tooltip names them.
            string[] when = talk.When.Split("; ");
            string first = when.Length > 1 ? $"{when[0]} (and {when.Length - 1} more)" : when[0];
            return (talk.Flow, talk.Entry, $"{name}: {first}", $"{name}: {string.Join('\n', when)}");
        }));
        _status.Text = talks.Count == 0
            ? $"The game names no conversation for {placement.Gyaml} in its schedule. Find a flow by name."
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
        Show(names.Take(MostFound).Select(name => (name, "", name, name)));
        _status.Text = names.Count == 0 ? $"No flow has {part} in its name."
            : names.Count > MostFound ? $"The first {MostFound} of {names.Count} flows. Enter more of the name."
            : $"{names.Count} flows.";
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
        var (name, entry) = _listed[at];
        var dump = Dump();
        _flow = GameFlow.Load(dump, name, _sources);
        _entries.Clear();
        _step = "";
        if (_flow is null)
        {
            _status.Text = $"{name} holds no conversation.";
            ShowSteps();
            return;
        }
        var changed = Conversations.Read(_project, name).Edit.Steps.Select(step => _flow.Find(step.Step)).ToList();
        foreach (var point in _flow.Chart.EntryPoints)
            _entries.AddItem(point.Name);
        // The entry the game starts, else one with a change, else one that talks.
        int chosen = IndexOfEntry(entry);
        if (chosen < 0)
            chosen = Enumerable.Range(0, _entries.ItemCount).FirstOrDefault(i =>
                GameFlow.Walk(_flow.Chart, _entries.GetItemText(i)).Any(changed.Contains), -1);
        if (chosen < 0) chosen = IndexOfEntry("Talk");
        _entries.Selected = Math.Max(chosen, 0);
        ShowSteps();
        _status.Text = _flow.CannotChange ?? _flow.CannotSet
            ?? $"{name}: choose a step to change. A step shared by several entries changes in all of them.";

        int IndexOfEntry(string wanted) => Enumerable.Range(0, _entries.ItemCount)
            .FirstOrDefault(i => _entries.GetItemText(i) == wanted, -1);
    }

    /// <summary>The flow as the game has it, or as the project's changes leave it, with the text of added lines.</summary>
    (Flowchart Chart, Func<string, string?> Text) Shown()
    {
        var flow = _flow!;
        var lines = Lines();
        if (!_result.ButtonPressed) return (flow.Chart, lines.Plain);
        var warnings = new List<string>();
        var compiled = Compile(warnings);
        if (compiled is null) return (flow.Chart, lines.Plain);
        string id = ModId();
        var added = compiled.Lines.ToDictionary(line => $"{line.File}:{line.Label}",
            line => Regex.Replace(line.Text.Replace("{tag:0.4}", " / "), @"\{/?tag:[^{}]*\}", ""),
            StringComparer.Ordinal);
        var patched = FlowPatching.Apply(flow.Chart, compiled.Ops, id);
        return (FlowPatching.Straighten(patched, ConversationExport.AlwaysFlag(id)),
            key => added.GetValueOrDefault(key) ?? lines.Plain(key));
    }

    CompiledConversation? Compile(List<string> warnings)
    {
        var (edit, problems) = Conversations.Read(_project, _flow!.Name);
        warnings.AddRange(problems);
        if (edit.Steps.Count == 0) return null;
        var dump = Dump();
        var book = new FlagBook(ConversationExport.ModFlags(dump, _project), ProjectFlags.Game(dump, out _));
        return ConversationExport.Compile(_flow, edit, ModId(), book, warnings);
    }

    /// <summary>
    /// A stand-in for the mod ID, which is typed into the export's dock: the ID only names the added steps and flags.
    /// </summary>
    string ModId() => LongshotPackage.DefaultId(_project);

    void ShowSteps()
    {
        _steps.Clear();
        _shown = [];
        _detail.Text = "";
        if (_flow is null || _entries.Selected < 0)
        {
            ShowChanges();
            return;
        }
        var (chart, text) = Shown();
        int own = _flow.Chart.Events.Count;
        var changed = Conversations.Read(_project, _flow.Name).Edit.Steps.Select(step => step.Step)
            .ToHashSet(StringComparer.Ordinal);
        string Name(int at) => at < 0 ? "end" : at >= own ? "+" + Short(chart.Events[at].Name) : chart.Events[at].Name;
        _shown = GameFlow.Walk(chart, _entries.GetItemText(_entries.Selected));
        foreach (int at in _shown)
        {
            string mark = at >= own ? "+ " : changed.Contains(chart.Events[at].Name) ? "* " : "";
            string line = $"{mark}{Name(at).TrimStart('+')}  {GameFlow.Describe(chart, at, text, Name)}";
            _steps.AddItem(line);
            _steps.SetItemTooltip(_steps.ItemCount - 1, line);
        }
        int held = _step.Length == 0 ? -1 : _shown.IndexOf(_flow.Find(_step));
        if (held >= 0)
        {
            _steps.Select(held);
            ChooseStep(held);
        }
        else
        {
            // A step the result no longer reaches keeps its changes in reach.
            if (_step.Length > 0 && !changed.Contains(_step)) _step = "";
            ShowChanges();
        }

        static string Short(string name) => name[(name.LastIndexOf('.') + 1)..];
    }

    void ChooseStep(int at)
    {
        if (_flow is null || at < 0 || at >= _shown.Count) return;
        int step = _shown[at];
        if (step >= _flow.Chart.Events.Count)
        {
            _step = "";
            _detail.Text = "A step your changes add. Choose the game's step it was made from to change it.";
            ShowChanges();
            return;
        }
        var item = _flow.Chart.Events[step];
        bool other = _step != item.Name;
        _step = item.Name;
        var said = new List<string>();
        if (GameFlow.MessageKey(item) is { } key) said.Add(Lines().Plain(key) ?? key);
        else said.Add(GameFlow.Describe(_flow.Chart, step, Lines().Plain));
        var entries = _flow.Entries(step);
        if (entries.Count > 1)
            said.Add($"Shared by {entries.Count} entries: {string.Join(", ", entries.Take(6))}"
                + (entries.Count > 6 ? ", ..." : ""));
        if (item is JoinEvent) said.Add("Nothing can be changed where paths meet again.");
        else if (_flow.Template(step) is { } template)
            said.Add($"A new line here is said as {template.Actor}.");
        else said.Add("No talk step of this flow can be copied, so a change here can only set flags.");
        _detail.Text = string.Join("\n", said);
        if (other) ClearEditor();
        ShowChanges();
    }

    IReadOnlyList<ConversationChange> Held() =>
        _flow is null || _step.Length == 0 ? [] : Conversations.Read(_project, _flow.Name).Edit.At(_step);

    void ShowChanges()
    {
        _changes.Clear();
        var changes = Held();
        for (int i = 0; i < changes.Count; i++)
        {
            string line = $"{i + 1}. {Summary(changes[i])}";
            _changes.AddItem(line);
            _changes.SetItemTooltip(i, line);
        }
        Enable();
    }

    static string Summary(ConversationChange change)
    {
        var parts = new List<string>();
        if (change.Say.Trim().Length > 0)
        {
            string line = Regex.Replace(change.Say, @"\s+", " ").Trim();
            parts.Add($"say \"{(line.Length > 40 ? line[..37] + "..." : line)}\"");
        }
        parts.AddRange(change.Set.Select(value => $"set {value.Flag} {(value.On ? "on" : "off")}"));
        parts.Add(change.Then switch
        {
            ConversationThen.Before => "then the game's step",
            ConversationThen.End => "then end",
            _ => "skip the game's step",
        });
        string when = change.When is { } flag ? $"{flag.Flag} {(flag.On ? "on" : "off")}" : "Always";
        return $"{when}: {string.Join(", ", parts)}";
    }

    void ChooseChange(int at)
    {
        var changes = Held();
        if (at < 0 || at >= changes.Count) return;
        var change = changes[at];
        _when.Selected = change.When is null ? 0 : change.When.On ? 1 : 2;
        _whenFlag.Text = change.When?.Flag ?? "";
        _say.Text = change.Say;
        _setting.Clear();
        _setting.AddRange(change.Set);
        _then.Selected = change.Then switch
        {
            ConversationThen.Before => 1,
            ConversationThen.End => 2,
            _ => 0,
        };
        ShowWhen();
        ShowSets();
        Enable();
    }

    void ClearEditor()
    {
        _when.Selected = 0;
        _whenFlag.Text = "";
        _say.Text = "";
        _setFlag.Text = "";
        _setting.Clear();
        _then.Selected = 0;
        ShowWhen();
        ShowSets();
    }

    void ShowWhen()
    {
        bool checks = _when.Selected > 0;
        _whenFlag.Editable = checks;
        _whenPick.Disabled = !checks;
    }

    void ShowSets()
    {
        _sets.Clear();
        foreach (var value in _setting) _sets.AddItem($"{value.Flag}: {(value.On ? "on" : "off")}");
    }

    void AddSet()
    {
        string flag = _setFlag.Text.Trim();
        if (ProjectFlags.NameProblem(flag) is { } why)
        {
            _status.Text = why;
            return;
        }
        var value = new FlagValue(flag, _setOn.ButtonPressed);
        int at = _setting.FindIndex(item => item.Flag == flag);
        if (at >= 0) _setting[at] = value;
        else _setting.Add(value);
        _setFlag.Text = "";
        ShowSets();
        _status.Text = "Press Add change or Update selected to keep it.";
    }

    void RemoveSet()
    {
        foreach (int at in _sets.GetSelectedItems().Reverse()) _setting.RemoveAt(at);
        ShowSets();
    }

    ConversationChange Edited()
    {
        FlagValue? when = null;
        if (_when.Selected > 0)
        {
            string flag = _whenFlag.Text.Trim();
            if (flag.Length == 0) throw new InvalidOperationException("Name the flag to check.");
            when = new FlagValue(flag, _when.Selected == 1);
        }
        // A flag typed and not yet added would be lost without a word.
        if (_setFlag.Text.Trim().Length > 0)
            throw new InvalidOperationException("Press \"Set this flag\" for the flag you typed, or clear it.");
        var then = _then.Selected switch
        {
            1 => ConversationThen.Before,
            2 => ConversationThen.End,
            _ => ConversationThen.Instead,
        };
        return new ConversationChange(_say.Text.TrimEnd(), when, _setting.ToArray(), then);
    }

    void Save(bool replace)
    {
        if (_flow is null || _step.Length == 0)
        {
            _status.Text = "Choose a step of a conversation first.";
            return;
        }
        var changes = Held().ToList();
        var change = Edited();
        int at = _changes.GetSelectedItems().FirstOrDefault(-1);
        if (replace)
        {
            if (at < 0 || at >= changes.Count)
            {
                _status.Text = "Choose the change to replace.";
                return;
            }
            changes[at] = change;
        }
        else
        {
            // After a change that always happens, another would never be reached.
            int always = changes.FindIndex(item => item.When is null);
            if (always >= 0 && change.When is null)
            {
                _status.Text = "This step has a change that always happens. Select it and use Update selected.";
                return;
            }
            at = always >= 0 ? always : changes.Count;
            changes.Insert(at, change);
        }
        // Checked before it is saved, so that a change the export would leave out is not kept unnoticed.
        var warnings = new List<string>();
        var dump = Dump();
        var book = new FlagBook(ConversationExport.ModFlags(dump, _project), ProjectFlags.Game(dump, out _));
        var alone = new ConversationEdit(_flow.Name, [new ConversationStep(_step, changes)]);
        if (ConversationExport.Compile(_flow, alone, ModId(), book, warnings) is null)
        {
            _status.Text = "Not saved.\n" + string.Join("\n", warnings.Select(Shorten));
            return;
        }
        Write(changes, at, warnings.Count == 0
            ? $"Saved in mod/{Conversations.Folder}/{_flow.Name}{Conversations.Suffix}. Export the mod to try it."
            : "Saved, with notes:\n" + string.Join("\n", warnings.Select(Shorten)));

        static string Shorten(string warning) => warning[(warning.IndexOf(": ", StringComparison.Ordinal) + 2)..];
    }

    void RemoveChange()
    {
        var changes = Held().ToList();
        int at = _changes.GetSelectedItems().FirstOrDefault(-1);
        if (at < 0 || at >= changes.Count)
        {
            _status.Text = "Choose the change to remove.";
            return;
        }
        changes.RemoveAt(at);
        ClearEditor();
        Write(changes, -1, "Removed.");
    }

    void MoveUp()
    {
        var changes = Held().ToList();
        int at = _changes.GetSelectedItems().FirstOrDefault(-1);
        if (at <= 0 || at >= changes.Count)
        {
            _status.Text = "Choose a change below the first.";
            return;
        }
        (changes[at - 1], changes[at]) = (changes[at], changes[at - 1]);
        Write(changes, at - 1, "Moved up.");
    }

    void Write(List<ConversationChange> changes, int chosen, string done)
    {
        Conversations.Put(_project, _flow!.Name, _step, changes);
        ShowSteps();
        // The result view may no longer reach the step, which keeps its changes all the same.
        ShowChanges();
        if (chosen >= 0 && chosen < _changes.ItemCount) _changes.Select(chosen);
        Enable();
        _status.Text = done;
    }

    void ListFlags()
    {
        var names = ProjectFlags.Read(_project).Flags.Where(flag => !flag.Number).Select(flag => flag.Name).ToList();
        foreach (var pick in new[] { _whenPick, _setPick })
        {
            pick.Clear();
            pick.AddItem("Project flags");
            foreach (string name in names) pick.AddItem(name);
        }
    }

    static void Pick(OptionButton pick, LineEdit into, int at)
    {
        if (at > 0) into.Text = pick.GetItemText(at);
        pick.Selected = 0;
    }

    void Enable()
    {
        bool step = _flow is { CannotChange: null } && _step.Length > 0;
        _add.Disabled = !step;
        _update.Disabled = _remove.Disabled = _up.Disabled = !step || _changes.ItemCount == 0;
    }

    static ItemList List(string name, int height) => new()
    {
        Name = name, CustomMinimumSize = new Vector2(0, height),
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
    };

    /// <summary>
    /// A wrapping label. Outside a scroll container it needs a least width: until the editor first lays the dock out, a
    /// label without one wraps almost every letter, and so asks for a very tall dock.
    /// </summary>
    static Label Note(string name, int width = 0) => new()
    {
        Name = name, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width, 0),
    };

    static HBoxContainer Row(Control first, Control second)
    {
        var row = new HBoxContainer();
        first.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (second is OptionButton pick)
        {
            pick.FitToLongestItem = false;
            pick.CustomMinimumSize = new Vector2(120, 0);
            pick.ClipText = true;
        }
        row.AddChild(first);
        row.AddChild(second);
        return row;
    }

    void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            // What the dock or the project's files refuse is said above; anything else is a fault.
            if (ex is not (InvalidOperationException or ImportException)) GD.PushError(ex.ToString());
        }
    }
}
