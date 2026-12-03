using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Blocks: the mod's behaviour as a list of sentences, each read and edited where it is: "When [a game flag changes]
/// [flag]. If [the new value] [is more than] [0]. Then [write to the log] [text]." The code they make is shown beside the
/// list, read only, so a sentence can be learnt from. The rows are kept in <c>mod/.blocks/main.json</c> and the code is
/// <c>mod/src/blocks-main.generated.ts</c> (see <see cref="Blocks"/>).
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class RowView
    {
        public ForgeCard Panel = null!;
        public OptionButton Trigger = null!, Subject = null!, Op = null!, Action = null!;
        public LineEdit Flag = null!, Value = null!, Text = null!, Name = null!;
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
    }

    readonly VBoxContainer _list = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly CodeEdit _code = new()
    {
        Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(380, 0), GuttersDrawLineNumbers = true, TooltipText = "The code the blocks make. Read only.",
    };
    readonly ForgeButton _add = ForgeUi.Button(ForgeButtonKind.Primary, "Add a row", "Add", "Add a rule: when, if, then.", "AddRow");
    readonly ForgeButton _undo = ForgeUi.Button(ForgeButtonKind.Icon, "", "UndoRedo", "Undo the last change", "Undo");
    readonly ForgeButton _redo = ForgeUi.Button(ForgeButtonKind.Icon, "", "Redo", "Redo the change that was undone", "Redo");
    readonly ForgeButton _convert = ForgeUi.Button(ForgeButtonKind.Secondary, "Convert to script", "Save",
        "Makes a script of your own from this code and takes the blocks away. It cannot be turned back into blocks.", "Convert");
    readonly LineEdit _convertName = new()
    {
        Name = "ConvertName", Text = "my-blocks.ts", CustomMinimumSize = new Vector2(ForgeUi.Px(150), 0),
        TooltipText = "The name of the script Convert to script makes, in mod/src.",
    };
    readonly ForgeFooter _footer = new();
    readonly Label _status = ForgeUi.Hint("");
    readonly Label _empty = new()
    {
        Text = "No rows yet. Add a row, or press React with a block next to a flag in a character's Behaviour section.",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    readonly BlocksData _data = new();
    readonly BlocksPalette _palette = new();
    string _project = "";
    List<BlockRow> _rows = [];
    readonly List<RowView> _views = [];
    readonly List<string> _undone = [], _done = [];
    int _selected = -1;
    bool _building;
    int[] _marked = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Blocks";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = new ForgePanel("Blocks of your mod") { Name = "Panel", CustomMinimumSize = new Vector2(ForgeUi.Px(760), 0) };
        left.Tools.AddChild(_undo);
        left.Tools.AddChild(_redo);
        left.Tools.AddChild(ForgeUi.Divider());
        left.Tools.AddChild(_add);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        scroll.AddChild(_list);
        left.Content.AddChild(scroll);
        left.Content.AddChild(_status);
        left.Content.AddChild(_palette);
        _footer.Controls.AddChild(_convertName);
        _footer.Controls.AddChild(_convert);
        left.SetFooter(_footer);
        AddChild(_data);
        _palette.Use(_data);
        _data.Changed += Rewarn;
        AddChild(left);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddChild(ForgeUi.Hint("The code these blocks make (src/blocks-main.generated.ts)", wrap: false));
        right.AddChild(_code);
        AddChild(right);

        _add.Pressed += () => Try(() => Change(rows => rows.Add(Blocks.NewRow()), _rows.Count));
        _undo.Pressed += () => Try(() => Step(_done, _undone));
        _redo.Pressed += () => Try(() => Step(_undone, _done));
        _convert.Pressed += () => Try(ConvertToScript);
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _status.Text = ex.Message;
            _footer.NotSaved(ex.Message);
        }
    }

    /// <summary>Reads the mod's blocks and draws them.</summary>
    public void Load(string project) => Try(() =>
    {
        _project = project;
        _data.Load(project);
        _rows = Blocks.Read(project).Rows;
        _done.Clear();
        _undone.Clear();
        _selected = -1;
        Rebuild();
        ShowCode(Blocks.Compile(_rows));
        _status.Text = _rows.Count == 0 ? "" : "Edit a sentence where it is read. Every change is saved as you make it.";
    });

    /// <summary>Adds a row that listens to a flag, for the Character tab's "React with a block".</summary>
    public void AddFlag(string flag) => Try(() =>
    {
        var row = Blocks.NewRow(flag);
        Change(rows => rows.Add(row), _rows.Count);
    });

    // ---- changing the rows ----

    /// <summary>Makes a change to the rows, keeps it for undo, saves, and draws the list again.</summary>
    void Change(Action<List<BlockRow>> make, int select)
    {
        _done.Add(Blocks.Serialize(_rows));
        _undone.Clear();
        var rows = new List<BlockRow>(_rows);
        make(rows);
        _rows = rows;
        _selected = Math.Min(select, _rows.Count - 1);
        Save();
        Rebuild();
    }

    void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;
        to.Add(Blocks.Serialize(_rows));
        _rows = Blocks.Deserialize(from[^1]);
        from.RemoveAt(from.Count - 1);
        _selected = Math.Min(_selected, _rows.Count - 1);
        Save();
        Rebuild();
    }

    void Save()
    {
        var sync = Blocks.Save(_project, _rows);
        ShowCode(sync.Code);
        for (int i = 0; i < _views.Count && i < sync.Code.Problems.Count; i++) ShowProblems(i, sync.Code.Problems[i]);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) Badge(i, _rows[i]);
        string permission = ModScripts.Permissions(_project).Contains(Blocks.FlagChanges.Permission) && _rows.Count > 0
            ? "\nIt asks the player to allow state.read: the game asks once." : "";
        _status.Text = sync.Message + permission + (sync.Code.Warnings.Count > 0 ? "\n" + string.Join("\n", sync.Code.Warnings) : "");
        // The rows are always kept; "Autosaved" is only said when the generated script was written too.
        if (sync.Written) _footer.Saved(); else _footer.NotSaved(sync.Message);
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
    }

    void ConvertToScript()
    {
        string name = _convertName.Text.Trim();
        Blocks.Convert(_project, name);
        _rows = [];
        _done.Clear();
        _undone.Clear();
        Rebuild();
        ShowCode(Blocks.Compile(_rows));
        _status.Text = $"Made src/{name} from the blocks and took the blocks away. It is your script now: the Scripts tab edits it. "
            + $"The blocks are kept in mod/.blocks/main.json.bak.";
        _undo.Disabled = _redo.Disabled = true;
    }

    // ---- drawing ----

    void Rebuild()
    {
        _building = true;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }
        _views.Clear();
        _list.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        if (_rows.Count == 0) _list.AddChild(_empty);
        for (int i = 0; i < _rows.Count; i++)
        {
            var view = Build(i);
            _views.Add(view);
            _list.AddChild(view.Panel);
        }
        var problems = Blocks.Compile(_rows).Problems;
        for (int i = 0; i < _views.Count; i++) ShowProblems(i, problems[i]);
        for (int i = 0; i < _views.Count; i++) Badge(i, _rows[i]);
        _building = false;
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        Highlight();
    }

    RowView Build(int at)
    {
        var row = _rows[at];
        var view = new RowView { Panel = new ForgeCard(row.Name ?? "", true, Blocks.NameOf(row with { Name = null })) { Name = $"Row{at + 1}" } };
        view.Name = view.Panel.NameEdit!;

        view.Up = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveUp", "Move this rule up", "Up");
        view.Up.Disabled = at == 0;
        view.Down = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveDown", "Move this rule down", "Down");
        view.Down.Disabled = at == _rows.Count - 1;
        var delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Delete this rule", "Delete");
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
        view.Panel.AddAction(delete);

        var when = new ForgeRow(ForgeRole.When, "When") { JoinNext = true };
        view.Trigger = Choice(Blocks.Triggers.Select(item => item.Title), 0, Blocks.FlagChanges.Api);
        when.First.AddChild(view.Trigger);
        view.Flag = new LineEdit
        {
            Text = row.When.Flag, PlaceholderText = "flag name", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "The game's name for the flag, such as Shop_SelectItemIndex or PlayerStatus.Life.",
        };
        when.Second.AddChild(view.Flag);
        view.Panel.Body.AddChild(when);

        var iff = new ForgeRow(ForgeRole.If, "If") { JoinNext = true };
        view.Subject = Choice(Blocks.Conditions.Select(item => "the new value"), 0, Blocks.NewValue.Api);
        iff.First.AddChild(view.Subject);
        view.Op = Choice(Blocks.Ops.Select(item => item.Words), Math.Max(0, Array.FindIndex(Blocks.Ops, item => item.Op == row.If.Op)), "");
        iff.Second.AddChild(view.Op);
        view.Value = new LineEdit { Text = row.If.Value, CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0), PlaceholderText = "number" };
        iff.Second.AddChild(view.Value);
        view.Panel.Body.AddChild(iff);

        var then = new ForgeRow(ForgeRole.Then, "Then");
        view.Action = Choice(Blocks.Actions.Select(item => item.Title), 0, Blocks.WriteLog.Api);
        then.First.AddChild(view.Action);
        view.Text = new LineEdit
        {
            Text = row.Then.Text, PlaceholderText = "what the line says", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "{value} is the flag's new value, {previous} the one before, {flag} its name.",
        };
        then.Second.AddChild(view.Text);
        view.Panel.Body.AddChild(then);

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index = at;
        view.Up.Pressed += () => Try(() => Change(rows => (rows[index - 1], rows[index]) = (rows[index], rows[index - 1]), index - 1));
        view.Down.Pressed += () => Try(() => Change(rows => (rows[index + 1], rows[index]) = (rows[index], rows[index + 1]), index + 1));
        delete.Pressed += () => Try(() => Change(rows => rows.RemoveAt(index), index));
        FlagSuggest.Attach(view.Flag, () => _data.Catalog, () => Try(() => Commit(index)));
        foreach (LineEdit edit in new[] { view.Flag, view.Value, view.Text, view.Name })
        {
            edit.TextSubmitted += _ => Try(() => Commit(index));
            edit.FocusExited += () => Try(() => Commit(index));
            edit.TextChanged += _ => Try(() => Preview(index));
            edit.FocusEntered += () => Select(index);
        }
        view.Op.ItemSelected += _ => Try(() => Commit(index));
        view.Op.FocusEntered += () => Select(index);
        view.Panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true }) Select(index);
        };
        view.Value.Visible = row.If.Op != "any";
        return view;
    }

    /// <summary>The badge of a row: Proven, Preview or an error, with the words of the API under its tooltip.</summary>
    void Badge(int at, BlockRow row)
    {
        if (at >= _views.Count) return;
        var badge = _views[at].Panel.Badge;
        string api = " Needs the permission " + Blocks.FlagChanges.Permission + ".";
        switch (Blocks.BadgeOf(row))
        {
            case RowBadge.Proven:
                badge.Set(ForgeStatus.Proven, "Proven", "Seen working in a game run: " + Blocks.FlagChanges.Note + api);
                break;
            case RowBadge.Documented:
                badge.Set(ForgeStatus.Documented, "Documented", "In Longshot's docs, not run by us yet." + api);
                break;
            case RowBadge.Preview:
                badge.Set(ForgeStatus.Preview, "Preview", "Longshot marks a block of this rule Preview, so it may change." + api);
                break;
            default:
                badge.Set(ForgeStatus.Error, "Not complete", "This rule is left out of the code until its problems are fixed.");
                break;
        }
    }

    static OptionButton Choice(IEnumerable<string> items, int selected, string tip)
    {
        var button = new OptionButton { TooltipText = tip };
        foreach (string item in items) button.AddItem(item);
        button.Selected = selected;
        return button;
    }

    BlockRow Read(int at)
    {
        var view = _views[at];
        string op = Blocks.Ops[Math.Clamp(view.Op.Selected, 0, Blocks.Ops.Length - 1)].Op;
        string name = Blocks.CleanName(view.Name.Text);
        return new BlockRow(new FlagTrigger(view.Flag.Text.Trim()), new ValueCondition(op, view.Value.Text.Trim()),
            new LogAction(view.Text.Text), name.Length == 0 ? null : name);
    }

    /// <summary>A field was finished: the row is kept (with an undo step) and saved.</summary>
    void Commit(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var now = Read(at);
        _views[at].Value.Visible = now.If.Op != "any";
        _views[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (now == _rows[at]) return;
        _done.Add(Blocks.Serialize(_rows));
        _undone.Clear();
        _rows[at] = now;
        Save();
    }

    /// <summary>The code and the row's problems while the row is typed in, before it is kept.</summary>
    void Preview(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var rows = new List<BlockRow>(_rows) { [at] = Read(at) };
        var code = Blocks.Compile(rows);
        ShowCode(code);
        ShowProblems(at, code.Problems[at]);
        _views[at].Name.PlaceholderText = Blocks.NameOf(rows[at] with { Name = null });
        Badge(at, rows[at]);
    }

    void ShowProblems(int at, IReadOnlyList<string> problems)
    {
        if (at >= _views.Count) return;
        var lines = new List<string>(problems);
        if (UnknownFlag(_views[at].Flag.Text.Trim()) is { } note) lines.Add(note);
        _views[at].Error.Say(lines);
        _views[at].Error.AddThemeColorOverride("font_color", problems.Count > 0 ? ForgeUi.ErrorColor : new Color(1f, 0.85f, 0.45f));
    }

    /// <summary>A name that is not among the flags found in the dump: typed freely, so this is a warning and not an error.</summary>
    string? UnknownFlag(string name)
    {
        if (!_data.CatalogReady || name.Length == 0 || !FlagHooks.ValidFlag(name)) return null;
        if (_data.Catalog.Flags.Any(flag => flag.Name == name)) return null;
        return $"Note: {name} is not among the flags Forge found names for ({_data.Catalog.Named} of the game's {_data.Catalog.TableTotal}, "
            + "and Longshot's documented ones). It may still be a game flag; a flag the game does not have is refused when the mod starts listening, and the log says so.";
    }

    /// <summary>The flag names arrived: rows are checked again.</summary>
    void Rewarn()
    {
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowProblems(i, Blocks.ProblemsOf(_rows[i]));
    }

    void Select(int at)
    {
        if (_building || _selected == at) return;
        _selected = at;
        Highlight();
    }

    void ShowCode(BlocksCode code)
    {
        _code.Text = code.Text;
        _lines = code.Lines;
        Highlight();
    }

    IReadOnlyList<(int From, int To)?> _lines = [];

    /// <summary>Marks the lines of the selected row in the code.</summary>
    void Highlight()
    {
        foreach (int line in _marked)
            if (line < _code.GetLineCount()) _code.SetLineBackgroundColor(line, Colors.Transparent);
        var marked = new List<int>();
        if (_selected >= 0 && _selected < _lines.Count && _lines[_selected] is { } span)
            for (int line = span.From - 1; line < span.To && line < _code.GetLineCount(); line++)
            {
                _code.SetLineBackgroundColor(line, new Color(0.3f, 0.6f, 1f, 0.2f));
                marked.Add(line);
            }
        _marked = [.. marked];
        for (int i = 0; i < _views.Count; i++) _views[i].Panel.Selected = i == _selected;
    }
}
