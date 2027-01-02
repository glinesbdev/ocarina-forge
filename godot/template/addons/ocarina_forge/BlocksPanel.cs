using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Blocks: the mod's behaviour as a list of sentences, each read and edited where it is: "When [a game flag changes]
/// [flag]. If [the new value] [is more than] [0]. And [a flag] [is equal to] [1]. Then [write to the log] [text]. Then [give
/// Link an item]...", and "Always" rules for the damage of a hit. The code they make is shown beside the list, read only, so
/// a sentence can be learnt from. The rows are kept in <c>mod/.blocks/main.json</c> and the code is
/// <c>mod/src/blocks-main.generated.ts</c> (see <see cref="Blocks"/>).
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class RowView
    {
        public ForgeCard Panel = null!;
        public OptionButton Trigger = null!;
        public LineEdit Arg = null!, Name = null!;
        /// <summary>The step a quest's rule waits for; null for a rule of another kind.</summary>
        public LineEdit? Step;
        /// <summary>Whether a rule on defeated actors waits for any of them or for all; null for a rule of another kind.</summary>
        public OptionButton? Which;
        /// <summary>What a flag's rule compares the new value with; null for a rule of another kind.</summary>
        public OptionButton? Op;
        public LineEdit? Value;
        public List<ConditionView> Ands = [];
        /// <summary>A function's inputs: the name, what it is when a rule gives none, and what it is a list of (null for one value).</summary>
        public List<(LineEdit Name, LineEdit Value, string? List)> Inputs = [];
        public Label? InputHint;
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
        public ForgeButton AddCondition = null!, AddGroup = null!, AddAction = null!;
    }

    readonly VBoxContainer _list = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly CodeEdit _code = new()
    {
        Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(CodeWidth, 0), GuttersDrawLineNumbers = true, TooltipText = "The code the blocks make. Read only.",
    };
    /// <summary>The code beside the cards, and the button that shows it or hides it. Without the author's word it shows where there is room.</summary>
    readonly VBoxContainer _codeSide = new() { Name = "CodeSide", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly ForgeButton _showCode = ForgeUi.Button(ForgeButtonKind.Secondary, "Code", "Script", "Show the code these blocks make beside them, or hide it", "ShowCode");
    readonly ForgePanel _cards = new("Blocks of your mod") { Name = "Panel" };
    /// <summary>What the cards and the code take side by side.</summary>
    const int CardsWidth = 680, CodeWidth = 380;
    bool _codeChosen;
    readonly ForgeButton _add = ForgeUi.Button(ForgeButtonKind.Primary, "Add a row", "Add", "Add a rule: when, if, then.", "AddRow");
    readonly ForgeButton _addRule = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a damage rule", "Add",
        "Add an always rule that changes the damage of a hit: more, less, or kept between two numbers.", "AddRule");
    readonly ForgeButton _addTuning = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a load-time change", "Add",
        "Change an actor's data from the game's start: its most health, attack power, sight, hearing, or the damage a weapon "
        + "does to it. Written as a patch of the game's data file, and only offered for what the actor has.", "AddTuning");
    readonly ForgeButton _addFunction = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a function", "Add",
        "Add a function of your own: conditions and actions under a name, which any rule runs with the action \"run a function\".", "AddFunction");
    readonly MenuButton _library = new()
    {
        Name = "Library", Text = "My library", Flat = false,
        TooltipText = "The functions you keep for every mod. The star on a function's card puts it here.",
    };
    readonly PopupMenu _libraryRemove = new() { Name = "Remove" };
    /// <summary>The library's functions, in the menu's order.</summary>
    List<string> _kept = [];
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

    /// <summary>The mod's files were written: a script made or taken away, or a permission added.</summary>
    public event Action? Written;

    readonly BlocksData _data = new();
    readonly BlocksPalette _palette = new();
    string _project = "";
    readonly OpenCopy _copy = new();
    List<BlockRow> _rows = [];
    List<DamageBlock> _rules = [];
    List<ActorTuning> _tunings = [];
    readonly List<RowView> _views = [];
    readonly List<RuleView> _ruleViews = [];
    readonly List<TuningView> _tuningViews = [];

    /// <summary>Every card: the rows, then the damage rules, then the load-time changes.</summary>
    int Cards => _rows.Count + _rules.Count + _tunings.Count;
    readonly List<string> _undone = [], _done = [];
    /// <summary>The selected card: a row's index, or the rows' count plus a damage rule's index.</summary>
    int _selected = -1;
    bool _building;
    int[] _marked = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Blocks";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = _cards;
        left.Tools.AddChild(_undo);
        left.Tools.AddChild(_redo);
        left.Tools.AddChild(ForgeUi.Divider());
        left.Tools.AddChild(_showCode);
        left.Tools.AddChild(_addTuning);
        left.Tools.AddChild(_addRule);
        left.Tools.AddChild(_add);
        var functions = ForgeUi.Flow("Functions");
        var about = ForgeUi.Hint("Functions: actions under a name, run by any rule", wrap: false);
        about.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        functions.AddChild(about);
        functions.AddChild(_addFunction);
        functions.AddChild(_library);
        left.Content.AddChild(functions);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            // (the bar has its place before it shows, so a list that grows past the panel does not widen it)
            VerticalScrollMode = ScrollContainer.ScrollMode.Reserve,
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
        VisibilityChanged += () => { if (IsVisibleInTree()) Rewarn(); };
        AddChild(left);
        _codeSide.AddChild(ForgeUi.Hint("The code these blocks make (src/blocks-main.generated.ts). What it calls is in src/blocks-helpers.generated.ts."));
        _codeSide.AddChild(_code);
        AddChild(_codeSide);
        _showCode.Pressed += () =>
        {
            _codeChosen = true;
            ShowCodeSide(!_codeSide.Visible);
        };

        _add.Pressed += () => Try(() => Change((rows, _) => rows.Add(Blocks.NewRow()), _rows.Count));
        _addRule.Pressed += () => Try(() => Change((_, rules) => rules.Add(Blocks.NewRule()), _rows.Count + _rules.Count));
        _addTuning.Pressed += () => Try(() => ChangeTunings(tunings => tunings.Add(Blocks.NewTuning()), Cards));
        _addFunction.Pressed += () => Try(() => Change((rows, _) => rows.Add(Blocks.NewFunction(Blocks.FreeFunctionName(rows))), _rows.Count));
        var menu = _library.GetPopup();
        menu.AddChild(_libraryRemove);
        _library.AboutToPopup += () => Try(FillLibrary);
        menu.IdPressed += id => Try(() => AddFromLibrary(_kept[(int)id]));
        _libraryRemove.IdPressed += id => Try(() =>
        {
            string name = _kept[(int)id];
            BlockLibrary.Remove(name);
            _status.Text = $"Took {name} out of your library. The mods that have it keep it.";
        });
        _undo.Pressed += () => Try(() => Step(_done, _undone));
        _redo.Pressed += () => Try(() => Step(_undone, _done));
        _convert.Pressed += () => Try(ConvertToScript);
    }

    /// <summary>How wide the tab is without being scrolled: the code goes where there is no room for it, until the author asks for it.</summary>
    public void Fit(float width)
    {
        if (!_codeChosen) ShowCodeSide(width >= ForgeUi.Px(CardsWidth) + CodeWidth);
    }

    void ShowCodeSide(bool shown)
    {
        _codeSide.Visible = shown;
        // (alone, the cards take the width there is)
        _cards.CustomMinimumSize = new Vector2(shown && !_codeChosen ? ForgeUi.Px(CardsWidth) : 0, 0);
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
        // (another version of Forge may have written the script: it is brought up to date with the blocks shown)
        bool refreshed = Blocks.Refresh(project);
        var file = Blocks.Read(project);
        _copy.Took(Blocks.Path(project));
        _rows = file.Rows;
        _rules = file.AllRules;
        _tunings = file.AllTunings;
        _done.Clear();
        _undone.Clear();
        _selected = -1;
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules, BlockProject.Of(_project)));
        _status.Text = Cards == 0 ? "" : "Edit a sentence where it is read. Every change is saved as you make it."
            + (refreshed ? "\nThe script was made by another version of Forge, so it was written again from these blocks. Export the mod to play it." : "");
    });

    /// <summary>Whether they were read.</summary>
    public bool Loaded => _project.Length > 0;

    /// <summary>Reads the blocks again when their file is not what is shown: a cutscene they play was given another name.</summary>
    public void Reload(string project) => Try(() =>
    {
        var file = Blocks.Read(project);
        if (Blocks.Serialize(file.Rows, file.AllRules, file.AllTunings) != Blocks.Serialize(_rows, _rules, _tunings)) Load(project);
        else
        {
            _data.Load(project);
            Rewarn();
        }
    });

    /// <summary>
    /// The blocks' file was changed. By something else than this list, it is read again, once a word typed in a box is kept.
    /// </summary>
    public void FileChanged()
    {
        if (!_copy.Changed) return;
        ModFileWatch.Leave(this);
        if (!_copy.Changed) return;
        Load(_project);
        if (!_copy.Changed) _status.Text = "The blocks were changed outside this tab, so they were read again.";
    }

    /// <summary>Adds a row that listens to a flag, for the Character tab's "React with a block".</summary>
    public void AddFlag(string flag) => Try(() =>
    {
        var row = Blocks.NewRow(flag);
        Change((rows, _) => rows.Add(row), _rows.Count);
    });

    // ---- the user's library of functions ----

    void FillLibrary()
    {
        var menu = _library.GetPopup();
        menu.Clear();
        _libraryRemove.Clear();
        var functions = BlockLibrary.Read();
        _kept = [.. functions.Select(row => row.When.Arg.Trim())];
        if (functions.Count == 0)
        {
            menu.AddItem("Nothing kept yet: press the star on a function's card", 0);
            menu.SetItemDisabled(0, true);
            return;
        }
        for (int i = 0; i < functions.Count; i++)
        {
            menu.AddItem($"Add {_kept[i]}", i);
            menu.SetItemTooltip(i, Blocks.Describe(functions[i]));
            _libraryRemove.AddItem(_kept[i], i);
        }
        menu.AddSeparator();
        menu.AddSubmenuNodeItem("Take out of my library", _libraryRemove);
    }

    void AddFromLibrary(string name)
    {
        var add = BlockLibrary.ToAdd(_rows, name);
        Change((rows, _) => rows.AddRange(add), _rows.Count);
        _status.Text = $"Added {string.Join(", ", add.Select(row => row.When.Arg.Trim()))} from your library. This copy is the mod's own.\n" + _status.Text;
    }

    void KeepInLibrary(int at)
    {
        var kept = BlockLibrary.Keep(_rows, _rows[at].When.Arg);
        _status.Text = $"Kept {string.Join(", ", kept)} in your library: My library adds it to another mod.";
    }

    // ---- changing the rows ----

    /// <summary>Makes a change to the rows and rules, keeps it for undo, saves, and draws the list again.</summary>
    void Change(Action<List<BlockRow>, List<DamageBlock>> make, int select)
    {
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        var rows = new List<BlockRow>(_rows);
        var rules = new List<DamageBlock>(_rules);
        make(rows, rules);
        ShowNewGifts(_rows.SelectMany(row => row.Then).Concat(_rules.SelectMany(rule => rule.AllThen)), rows.SelectMany(row => row.Then).Concat(rules.SelectMany(rule => rule.AllThen)));
        _rows = rows;
        _rules = rules;
        _selected = Math.Min(select, Cards - 1);
        Save();
        Rebuild();
    }

    /// <summary>Changes one row (a structural change: its kind of trigger, an action added or taken away).</summary>
    void ChangeRow(int at, Func<BlockRow, BlockRow> make) => Change((rows, _) => rows[at] = make(rows[at]), at);

    void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;
        to.Add(Blocks.Serialize(_rows, _rules, _tunings));
        (_rows, _rules) = Blocks.DeserializeAll(from[^1]);
        _tunings = Blocks.DeserializeTunings(from[^1]);
        from.RemoveAt(from.Count - 1);
        _selected = Math.Min(_selected, Cards - 1);
        Save();
        Rebuild();
    }

    void Save()
    {
        BlocksSync sync = null!;
        ModFileWatch.Tell(_copy.Write(_project, () => sync = Blocks.Save(_project, _rows, _rules, _tunings)));
        for (int t = 0; t < _tuningViews.Count && t < _tunings.Count; t++) ShowTuning(t, _tunings[t]);
        ShowCode(sync.Code);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowProblems(i, sync.Code.Problems[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowRuleProblems(j, sync.Code.Problems[_rows.Count + j]);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) Badge(i, _rows[i], sync.Code.Problems[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) RuleBadge(j, _rules[j], sync.Code.Problems[_rows.Count + j]);
        var needed = ModScripts.DetectAll(_project);
        string permission = needed.Count > 0 && ModScripts.Permissions(_project).Intersect(needed).Any() && Cards > 0
            ? "\nIt asks the player to allow: " + string.Join(", ", needed.Where(item => !item.EndsWith(".read", StringComparison.Ordinal) || item == "state.read"))
              + " (the game asks once)." : "";
        _status.Text = sync.Message + permission + TakeGiftSaid() + (sync.Code.Warnings.Count > 0 ? "\n" + string.Join("\n", sync.Code.Warnings) : "");
        // The rows are always kept; "Autosaved" is only said when the generated script was written too.
        if (sync.Written) _footer.Saved(); else _footer.NotSaved(sync.Message);
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        Written?.Invoke();
    }

    void ConvertToScript()
    {
        string name = _convertName.Text.Trim();
        Blocks.Convert(_project, name);
        _copy.Took();
        _rows = [];
        _rules = [];
        _tunings = [];
        _done.Clear();
        _undone.Clear();
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules, BlockProject.Of(_project)));
        _status.Text = $"Made src/{name} from the blocks and took the blocks away. It is your script now: open it in FileSystem. "
            + $"The blocks are kept in mod/.blocks/main.json.bak.";
        _undo.Disabled = _redo.Disabled = true;
        Written?.Invoke();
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
        _ruleViews.Clear();
        _tuningViews.Clear();
        _list.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        // (made anew each time, as the rows are: the loop above frees it)
        if (Cards == 0)
            _list.AddChild(new Label
            {
                Text = "No rows yet. Add a row, or press React with a block next to a flag in a character's Behaviour section on the Character tab.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            });
        for (int i = 0; i < _rows.Count; i++)
        {
            var view = Build(i);
            _views.Add(view);
            _list.AddChild(view.Panel);
        }
        for (int j = 0; j < _rules.Count; j++)
        {
            var view = BuildRule(j);
            _ruleViews.Add(view);
            _list.AddChild(view.Panel);
        }
        for (int t = 0; t < _tunings.Count; t++)
        {
            var view = BuildTuning(t);
            _tuningViews.Add(view);
            _list.AddChild(view.Panel);
        }
        for (int t = 0; t < _tuningViews.Count; t++) ShowTuning(t, _tunings[t]);
        ShowGiftTicks();
        var problems = Blocks.Compile(_rows, _rules, BlockProject.Of(_project)).Problems;
        for (int i = 0; i < _views.Count; i++) ShowProblems(i, problems[i]);
        for (int j = 0; j < _ruleViews.Count; j++) ShowRuleProblems(j, problems[_rows.Count + j]);
        for (int i = 0; i < _views.Count; i++) Badge(i, _rows[i], problems[i]);
        for (int j = 0; j < _ruleViews.Count; j++) RuleBadge(j, _rules[j], problems[_rows.Count + j]);
        _building = false;
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        Highlight();
    }

    /// <summary>A function's inputs, a row each: its name, what it is when a rule leaves it empty, duplicate and take away.</summary>
    void BuildInputs(RowView view, int at)
    {
        var inputs = _rows[at].AllInputs;
        for (int k = 0; k < inputs.Count; k++)
        {
            int index = k;
            var line = new ForgeRow(ForgeRole.When, "with") { JoinNext = true, Name = $"Input{k + 1}" };
            var name = new LineEdit
            {
                Text = inputs[k].Name, PlaceholderText = "input's name", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = "A name of your own, such as amount. Write it as {amount} in a box of this card (a number, a name) or in a log line.",
            };
            string? list = inputs[k].List;
            const string none = "none: each rule has to say", emptyTip = "What it is when a rule leaves it empty. With nothing here, a rule that runs the function has to give a value.";
            var several = list is null ? null : new NameList(inputs[k].Value, "none", emptyTip, (box, chosen) => SuggestNames(box, list, () => [], chosen));
            var value = several?.Store ?? new LineEdit { Text = inputs[k].Value, PlaceholderText = none, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = emptyTip };
            // (one value, or a list of a kind of thing; a kind this Forge does not know shows none chosen)
            var kind = Choice(["one value", .. Blocks.ListKinds.Select(item => "a list of " + item.Words)], list is null ? 0 : Array.FindIndex(Blocks.ListKinds, item => item.Kind == list) + 1,
                "One value, such as a number or a name; or a list, such as the enemies of an encounter. An action whose box takes one thing does it for each of a list.");
            kind.Name = "InputKind";
            kind.ItemSelected += chosen => Try(() => ChangeRow(at, _ => Blocks.InputAs(Read(at), index, chosen == 0 ? null : Blocks.ListKinds[(int)chosen - 1].Kind, _rows, _rules)));
            kind.FocusEntered += () => Select(at);
            var copy = CopyButton("Duplicate this input, under a name of its own", "CopyInput");
            copy.Disabled = inputs.Count >= Blocks.MostInputs;
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this input away", "RemoveInput");
            line.First.AddChild(name);
            line.Second.AddChild(kind);
            line.Second.AddChild(new Label { Text = "or, if left empty," });
            line.Second.AddChild(several ?? (Control)value);
            line.Tools.AddChild(copy);
            line.Tools.AddChild(remove);
            view.Panel.Body.AddChild(line);
            if (several is not null) line.KeepAtTop(kind);
            view.Inputs.Add((name, value, list));
            copy.Pressed += () => Try(() => ChangeRow(at, _ =>
            {
                var now = Read(at);
                var list = now.AllInputs.ToList();
                list.Insert(index + 1, list[index] with { Name = Blocks.FreeInputName(list, list[index].Name) });
                return now with { Inputs = list };
            }));
            remove.Pressed += () => Try(() => Change((rows, rules) =>
            {
                var now = Read(at);
                rows[at] = now with { Inputs = now.AllInputs.Count == 1 ? null : [.. now.AllInputs.Where((_, i) => i != index)] };
                // (the rules that gave it a value give it no more)
                for (int i = 0; i < rows.Count; i++) rows[i] = rows[i] with { Then = Blocks.WithoutInput(rows[i].Then, now, now.AllInputs[index].Name) };
                for (int j = 0; j < rules.Count; j++)
                    if (rules[j].Then is { } then) rules[j] = rules[j] with { Then = Blocks.WithoutInput(then, now, now.AllInputs[index].Name) };
            }, at));
            WireBox(name, () => Commit(at), () => Preview(at), () => Select(at));
            WireBox(value, () => Commit(at), () => Preview(at), () => Select(at));
        }
        if (inputs.Count > 0) view.Panel.Body.AddChild(view.InputHint = ForgeUi.Hint(InputWords(inputs)));
    }

    static string InputWords(IEnumerable<BlockInput> inputs) =>
        $"Use {string.Join(", ", inputs.Select(input => "{" + input.Name.Trim() + "}"))} in the boxes below in place of a value, or in a log line."
        + (inputs.Any(input => input.List is not null) ? " An action given a list does it for each of the list." : "");

    void WireBox(LineEdit edit, Action commit, Action preview, Action focus)
    {
        edit.TextSubmitted += _ => Try(commit);
        edit.FocusExited += () => Try(commit);
        edit.TextChanged += _ => Try(preview);
        edit.FocusEntered += focus;
    }

    /// <summary>The inputs a card's boxes can hold, for the start of their lists: <c>{amount}</c>.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> InputNames(int at) => at >= _rows.Count ? []
        : _rows[at].AllInputs.Where(input => input.Name.Trim().Length > 0).Select(input => ("{" + input.Name.Trim() + "}", "this function's input", false));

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
        var copy = CopyButton(row.When.Kind == "function" ? "Duplicate this function, under a name of its own" : "Duplicate this rule", "Copy");
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
        if (row.When.Kind == "function")
        {
            var keep = ForgeUi.Button(ForgeButtonKind.Icon, "", "Favorites", "Keep this function in my library, to add it to other mods", "Keep");
            keep.Pressed += () => Try(() => KeepInLibrary(at));
            view.Panel.AddAction(keep);
        }
        view.Panel.AddAction(copy);
        view.Panel.AddAction(delete);

        var when = new ForgeRow(ForgeRole.When, "When") { JoinNext = true };
        int kindAt = Math.Max(0, Array.FindIndex(Blocks.TriggerKinds, item => item.Kind == row.When.Kind));
        view.Trigger = Choice(Blocks.TriggerKinds.Select(item => item.Words), kindAt, Blocks.TriggerKinds[kindAt].Block.Api);
        when.First.AddChild(view.Trigger);
        var trigger = BlockEvents.For(row.When.Kind);
        if (row.When.Kind == "died")
        {
            view.Which = Choice(["any of these", "all of these"], row.When.Which == "all" ? 1 : 0,
                "Any of these: the rule runs each time one of them is defeated. All of these: it runs once, as the last of them falls and none is left standing here.");
            view.Which.Name = "AnyOrAll";
            view.Which.ItemSelected += _ => Try(() => Commit(at));
            view.Which.FocusEntered += () => Select(at);
            when.Second.AddChild(view.Which);
        }
        // (a trigger that takes several names has a box for each, and keeps them in the one box the others have)
        var names = !trigger.TakesList ? null : new NameList(row.When.Arg, trigger.ArgHint, trigger.Kind == "died" ? trigger.ArgTip : trigger.ArgTip + " Add more with the +: the rule then runs for any of them.", (box, chosen) => SuggestNames(box, trigger.Kind == "item-used" ? UsedItems : trigger.Arg, () => [], chosen));
        view.Arg = names?.Store ?? new LineEdit
        {
            Text = row.When.Arg, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            PlaceholderText = trigger.ArgHint, TooltipText = trigger.ArgTip, Visible = trigger.Arg.Length > 0,
        };
        when.Second.AddChild(names ?? (Control)view.Arg);
        if (names is not null) when.KeepAtTop(view.Trigger);
        if (trigger.Arg == "quest")
        {
            when.Second.AddChild(view.Step = new LineEdit { Text = row.When.Step ?? "" });
            PickQuest(view.Arg, view.Step, StepChoice.Any, () => [], () => Commit(at), () => Select(at));
        }
        view.Panel.Body.AddChild(when);
        if (row.When.Kind == "function") BuildInputs(view, at);

        if (row.When.Kind == "flag")
        {
            var iff = new ForgeRow(ForgeRole.If, "If") { JoinNext = true };
            // (the one thing a flag's rule compares: a word, not a choice of one)
            iff.First.AddChild(new Label { Text = "the new value", TooltipText = Blocks.NewValue.Api, Name = "NewValue" });
            view.Op = Choice(Blocks.Ops.Select(item => item.Words), Math.Max(0, Array.FindIndex(Blocks.Ops, item => item.Op == row.If.Op)), "");
            iff.Second.AddChild(view.Op);
            view.Value = new LineEdit
            {
                Text = row.If.Value, CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0), PlaceholderText = "number", Visible = Blocks.NeedsNumber(row.If.Op),
            };
            iff.Second.AddChild(view.Value);
            view.Panel.Body.AddChild(iff);
        }

        BuildConditions(view, at, row.And, [], 0);
        BuildActions(view.Panel, view.Actions, row.Then, RowHost(at), "Then");

        var more = ForgeUi.Flow("More");
        bool full = Blocks.Tests(row.And).Count() >= Blocks.MostConditions;
        view.AddCondition = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a condition", "Add",
            "Also needs something to be true when the rule runs: a flag, the map, Link's age, hearts, rupees, magic, what he wears, an item he holds, where a quest of yours is, whether a screen of yours is shown or a sound of a map is playing, the trigger area he is in, the time of day, or a state of the world.", "AddCondition");
        view.AddCondition.Disabled = full;
        view.AddGroup = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an either / or", "Add",
            "A group that is true when any one of its conditions is (or, if you choose, when all of them are): (A or B).", "AddGroup");
        view.AddGroup.Disabled = full;
        view.AddAction = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an action", "Add", "Do one more thing when the rule runs.", "AddAction");
        view.AddAction.Disabled = row.Then.Count >= Blocks.MostActions;
        more.AddChild(view.AddCondition);
        more.AddChild(view.AddGroup);
        more.AddChild(view.AddAction);
        if (row.When.Kind == "function")
        {
            var addInput = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an input", "Add",
                "A value each rule gives when it runs this function, such as how many hearts, or a list, such as the enemies of an encounter. Use it in a box, or in a log line, as {amount}.", "AddInput");
            addInput.Disabled = row.AllInputs.Count >= Blocks.MostInputs;
            addInput.Pressed += () => Try(() => ChangeRow(at, _ => { var now = Read(at); return now with { Inputs = [.. now.AllInputs, new BlockInput(Blocks.FreeInputName(now.AllInputs), "1")] }; }));
            more.AddChild(addInput);
        }
        view.Panel.Body.AddChild(more);

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index2 = at;
        view.Up.Pressed += () => Try(() => Change((rows, _) => (rows[index2 - 1], rows[index2]) = (rows[index2], rows[index2 - 1]), index2 - 1));
        view.Down.Pressed += () => Try(() => Change((rows, _) => (rows[index2 + 1], rows[index2]) = (rows[index2], rows[index2 + 1]), index2 + 1));
        copy.Pressed += () => Try(() => Change((rows, _) => rows.Insert(index2 + 1, Blocks.CopyOf(rows[index2], rows)), index2 + 1));
        delete.Pressed += () => Try(() => Change((rows, _) => rows.RemoveAt(index2), index2));
        view.Trigger.ItemSelected += chosen => Try(() => ChangeRow(at, r => Blocks.WithTrigger(r with { When = r.When with { Arg = "" } }, Blocks.TriggerKinds[(int)chosen].Kind)));
        view.AddCondition.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.AddAt(Read(at).And, [], Blocks.NewTest()) }));
        view.AddGroup.Pressed += () => Try(() => ChangeRow(at, r => r with
        {
            And = Blocks.AddAt(Read(at).And, [], BlockCondition.Of("any", Blocks.NewTest("map:file"), Blocks.NewTest("map:file"))),
        }));
        view.AddAction.Pressed += () => Try(() => ChangeRow(at, r => r with { Then = [.. r.Then, Blocks.NewAction("log", r.When.Kind)] }));
        // What the box offers follows the trigger: the game's flags, its maps, or its items.
        if (row.When.Kind == "flag") FlagSuggest.Attach(view.Arg, () => _data.Catalog, () => Try(() => Commit(at)));
        else if (trigger.Arg == "cutscene") FlagSuggest.AttachNames(view.Arg, "CutsceneList", CutsceneNames, () => Try(() => Commit(at)));
        else if (trigger.Arg == "equipment") AttachEquipment(view.Arg, trigger.Arg, () => Commit(at));
        else if (!trigger.TakesList) AttachMore(view.Arg, trigger.Arg, () => Commit(at));
        foreach (var edit in new[] { view.Arg, view.Value, view.Name }.OfType<LineEdit>())
        {
            edit.TextSubmitted += _ => Try(() => Commit(at));
            edit.FocusExited += () => Try(() => Commit(at));
            edit.TextChanged += _ => Try(() => Preview(at));
            edit.FocusEntered += () => Select(at);
        }
        if (view.Op is { } compare)
        {
            compare.ItemSelected += _ => Try(() => Commit(at));
            compare.FocusEntered += () => Select(at);
        }
        view.Panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true }) Select(at);
        };
        return view;
    }

    /// <summary>The badge of a row: Proven, Preview (with what is not confirmed under its tooltip) or an error.</summary>
    void Badge(int at, BlockRow row, IReadOnlyList<string> problems)
    {
        if (at >= _views.Count) return;
        ShowBadge(_views[at].Panel.Badge, problems.Count > 0 ? RowBadge.Error : Blocks.BadgeOf(row), "Seen working in a game run: everything this rule uses was run by the owner.",
            "Not confirmed in a game yet, so it may not work as its words say:\n- " + string.Join("\n- ", Blocks.Unconfirmed(row)));
    }

    static void ShowBadge(ForgeBadge badge, RowBadge kind, string proven, string preview)
    {
        switch (kind)
        {
            case RowBadge.Proven: badge.Set(ForgeStatus.Proven, "Proven", proven); break;
            case RowBadge.Preview: badge.Set(ForgeStatus.Preview, "Preview", preview); break;
            default: badge.Set(ForgeStatus.Error, "Not complete", "This rule is left out of the code until its problems are fixed."); break;
        }
    }

    static ForgeButton CopyButton(string tip, string name) => ForgeUi.Button(ForgeButtonKind.Icon, "", "Duplicate", tip, name);

    static OptionButton Choice(IEnumerable<string> items, int selected, string tip)
    {
        // (as wide as what is chosen: one of the longest would make every card wider than a small window has room for)
        var button = new OptionButton { TooltipText = tip, FitToLongestItem = false };
        foreach (string item in items) button.AddItem(item);
        button.Selected = selected;
        return button;
    }

    BlockRow Read(int at)
    {
        var view = _views[at];
        var old = _rows[at];
        string kind = Blocks.TriggerKinds[Math.Clamp(view.Trigger.Selected, 0, Blocks.TriggerKinds.Length - 1)].Kind;
        string op = view.Op is not null ? Blocks.Ops[Math.Clamp(view.Op.Selected, 0, Blocks.Ops.Length - 1)].Op : old.If.Op;
        string value = view.Value?.Text.Trim() ?? old.If.Value;
        var ands = old.And;
        foreach (var condition in view.Ands)
            ands = Blocks.ChangeAt(ands, condition.Path, item => condition.Group is { } group
                ? item with { Group = group.Selected == 1 ? "all" : "any" }
                : item with
                {
                    Arg = condition.Arg.Text.Trim(),
                    Op = Blocks.OpsFor(item.Subject)[Math.Clamp(condition.Op.Selected, 0, Blocks.OpsFor(item.Subject).Length - 1)],
                    Value = condition.Value.Text.Trim(),
                });
        var then = ReadActions(view.Actions, old.Then);
        string name = Blocks.CleanName(view.Name.Text);
        return new BlockRow(new BlockTrigger(kind, view.Arg.Text.Trim(), view.Step?.Text.Trim() is { Length: > 0 } step ? step : null, view.Which?.Selected == 1 ? "all" : null), new ValueCondition(op, value), ands, then, name.Length == 0 ? null : name,
            view.Inputs.Count == 0 ? old.Inputs : [.. view.Inputs.Select(input => new BlockInput(input.Name.Text.Trim(), input.Value.Text.Trim(), input.List))]);
    }

    /// <summary>A field was finished: the row is kept (with an undo step) and saved.</summary>
    void Commit(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var now = Read(at);
        if (_views[at].Value is { } number) number.Visible = Blocks.NeedsNumber(now.If.Op);
        _views[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (Blocks.Serialize([now]) == Blocks.Serialize([_rows[at]])) return;
        ShowNewGifts(_rows[at].Then, now.Then);
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        (_rows, _rules) = With(at, now);
        // (what runs a function that was given another name says the new one)
        ShowBoxes(_views[at], _rows[at]);
        ShowAllRuns();
        ShowGiftTicks();
        Save();
    }

    /// <summary>The rows and rules with one row changed: a function, or an input of one, given another name has it everywhere.</summary>
    (List<BlockRow> Rows, List<DamageBlock> Rules) With(int at, BlockRow now)
    {
        var rows = new List<BlockRow>(_rows) { [at] = now };
        var rules = _rules;
        // (one input with another name: it is called that in the card's boxes and where it is given a value)
        var (had, has) = (_rows[at].AllInputs, now.AllInputs);
        var named = had.Count == has.Count ? Enumerable.Range(0, had.Count).Where(i => had[i].Name != has[i].Name).ToList() : [];
        if (named is [var one] && had[one].Name.Length > 0 && has[one].Name.Length > 0 && had.Count(input => input.Name == had[one].Name) == 1)
        {
            // (the runs still have the function's old name here, so both are looked for by it)
            rows[at] = now with { When = _rows[at].When };
            (rows, rules) = Blocks.RenameInput(rows, rules, at, had[one].Name, has[one].Name);
            rows[at] = rows[at] with { When = now.When };
        }
        string from = _rows[at].When.Arg, to = now.When.Arg;
        if (_rows[at].When.Kind != "function" || now.When.Kind != "function" || from == to || to.Length == 0
            || Blocks.FunctionOf(rows.Where((_, i) => i != at), from) is not null) return (rows, rules);
        return ([.. rows.Select(row => row with { Then = Blocks.Renamed(row.Then, from, to) })],
            [.. rules.Select(rule => rule.Then is null ? rule : rule with { Then = Blocks.Renamed(rule.Then, from, to) })]);
    }

    /// <summary>A function's boxes as its row has them: an input given another name has it in each of them.</summary>
    static void ShowBoxes(RowView view, BlockRow row)
    {
        if (view.Inputs.Count == 0) return;
        if (view.InputHint is { } hint) hint.Text = InputWords(row.AllInputs);
        for (int k = 0; k < view.Actions.Count && k < row.Then.Count; k++)
        {
            var (item, action) = (view.Actions[k], row.Then[k]);
            Put(item.Name, BlockValues.ValueOf(action) is null ? action.Name : BlockValues.ArgOf(action));
            Put(item.Number, item.Number.Visible ? action.Number : null);
            Put(item.Distance, action.At?.Distance);
            Put(item.Within, action.Within);
            if (Blocks.HasText(action) || Blocks.FromActor(action)) Put(item.Text, action.Text);
            foreach (var (name, value, _) in item.Inputs) Put(value, action.Inputs?.GetValueOrDefault(name));
            item.ShowQuest?.Invoke();
        }
        foreach (var condition in view.Ands.Where(condition => condition.Group is null))
        {
            IReadOnlyList<BlockCondition> items = row.And;
            foreach (int step in condition.Path.SkipLast(1)) items = items[step].Children;
            Put(condition.Arg, items[condition.Path[^1]].Arg);
            Put(condition.Value, items[condition.Path[^1]].Value);
            condition.ShowQuest?.Invoke();
        }
    }

    /// <summary>The code and the row's problems while the row is typed in, before it is kept.</summary>
    void Preview(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var (rows, rules) = With(at, Read(at));
        var code = Blocks.Compile(rows, rules, BlockProject.Of(_project));
        ShowCode(code);
        ShowProblems(at, code.Problems[at], rows[at]);
        _views[at].Name.PlaceholderText = Blocks.NameOf(rows[at] with { Name = null });
        Badge(at, rows[at], code.Problems[at]);
    }

    /// <param name="typed">The row as its boxes are while they are typed in, before it is kept.</param>
    void ShowProblems(int at, IReadOnlyList<string> problems, BlockRow? typed = null)
    {
        if (at >= _views.Count) return;
        var lines = new List<string>(problems);
        if (_rows.Count > at)
        {
            string kind = _rows[at].When.Kind;
            // (each name of a box that has several)
            var waits = Blocks.WaitsFor(_rows[at].When with { Arg = _views[at].Arg.Text });
            lines.AddRange(waits.Select(name => kind switch
            {
                "flag" => UnknownFlag(name), "map" => UnknownMap(name), "item" => UnknownItem(name), "actor" or "animation" => UnknownActor(name), "died" => NeverFalls(name), _ => null,
            }).OfType<string>());
            foreach (string name in waits.DefaultIfEmpty("")) lines.AddRange(MoreNotes(_rows[at], name).Where(note => !lines.Contains(note)).Distinct());
            foreach (string struck in kind is "hit" or "died" ? waits : [])
                if (_data.FactsOf(struck) is { } struckFacts && PlayedAnimations.NeverHurt(struckFacts, kind, _data.AnimationsOf(struck)) is { } hurtNote) lines.Add(hurtNote);
            if (_rows[at].When.Kind == "animation" && !Blocks.Tests(_rows[at].And).Any(test => test.Subject == "actor:animation"))
                lines.Add("Note: with no \"which animation\" condition, this runs at every animation it plays, its waiting too.");
            if (_rows[at].When.Kind is "cutscene" or "moment" && UnknownCutscene(_views[at].Arg.Text) is { } endsNote) lines.Add(endsNote);
            lines.AddRange(TalkNotes(typed ?? _rows[at]));
            lines.AddRange(ScreenNotes(typed ?? _rows[at]));
            lines.AddRange(Blocks.HudNotes(typed ?? _rows[at]).Concat(Blocks.GearNotes(typed ?? _rows[at])).Concat(Blocks.TunicNotes(typed ?? _rows[at], BlockProject.GearIn(_project))).Select(note => "Note: " + note));
            lines.AddRange(Blocks.OrderNotes(typed is null ? _rows : [.. _rows.Take(at), typed, .. _rows.Skip(at + 1)], at).Select(note => "Note: " + note));
            if (_rows[at].When.Kind == "moment")
            {
                var moments = Cutscenes.Moments(_project, _rows[at].When.Arg).Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
                lines.AddRange(Blocks.Tests(_rows[at].And).Where(test => test.Subject == "cutscene:moment" && test.Op == "eq" && test.Value.Trim() is { Length: > 0 } value
                    && Blocks.InputOf(value) is null && !moments.Contains(value)).Select(test => $"Note: no moment {test.Value.Trim()} is on its timeline. Add it in the Cutscenes tab, or pick one from the list.").Distinct());
            }
            lines.AddRange(Blocks.Tests(_rows[at].And).Where(test => test.Subject == "cutscene:playing" && test.Value.Trim() != BlockValues.NoEquipment)
                .Select(test => UnknownCutscene(test.Value)).OfType<string>().Distinct());
            if (_rows[at].When.Kind == "equipment" && UnknownEquipment(_views[at].Arg.Text.Trim()) is { } wornNote) lines.Add(wornNote);
            lines.AddRange(Blocks.Tests(_rows[at].And).Where(test => BlockValues.EquipmentFor(test.Subject) is not null)
                .Select(test => UnknownEquipment(test.Value.Trim())).OfType<string>().Distinct());
        }
        for (int k = 0; k < _views[at].Actions.Count && _rows.Count > at && k < _rows[at].Then.Count; k++)
            if (_rows[at].Then[k].Kind is "give-item" or "take-item" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } item
                && UnknownItem(item) is { } itemNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + itemNote);
            else if (_rows[at].Then[k] is { Kind: "equip", Op: not "off" } && UnknownEquipment(_views[at].Actions[k].Name.Text.Trim()) is { } equipNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + equipNote);
            else if (_rows[at].Then[k].Kind == "cutscene" && UnknownCutscene(_views[at].Actions[k].Name.Text) is { } cutsceneNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + cutsceneNote);
            else if (_rows[at].Then[k].Kind == "spawn" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } actor
                && UnknownActor(actor) is { } actorNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + actorNote);
            else if (_rows[at].Then[k].Kind == "actor" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } changed
                && _data.FactsOf(changed) is { } facts && BlockProperties.Missing(facts, _rows[at].Then[k].Text) is { } missing)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + "Note: " + missing + " This action changes nothing.");
            else if (MoreNote(_rows[at].Then[k], _views[at].Actions[k].Name.Text.Trim(), _rows[at].When) is { } moreNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + moreNote);
        // A name this rule gives a function's input, checked as the box that uses it is.
        for (int k = 0; k < _views[at].Actions.Count && _rows.Count > at && k < _rows[at].Then.Count; k++)
            if (_rows[at].Then[k] is { Kind: "run", Inputs: { } given } run)
                lines.AddRange(Blocks.DoneThrough(run, _rows).Where(action => given.Values.Any(value => Blocks.NamesOf(value).Contains(action.Name))).Select(action => action.Kind switch
                {
                    "give-item" or "take-item" => UnknownItem(action.Name),
                    "equip" => UnknownEquipment(action.Name),
                    "spawn" or "actor" => UnknownActor(action.Name),
                    "cutscene" => UnknownCutscene(action.Name),
                    "sound" or "map-sound" or "travel" => MoreNote(action, action.Name),
                    _ => null,
                }).OfType<string>().Distinct());
        _views[at].Error.Say(lines);
        _views[at].Error.AddThemeColorOverride("font_color", problems.Count > 0 ? ForgeUi.ErrorColor : new Color(1f, 0.85f, 0.45f));
    }

    /// <summary>The flag names arrived: rows are checked again.</summary>
    void Rewarn()
    {
        // (the project can be closed before they do)
        if (!IsInstanceValid(_list)) return;
        ShowGiftTicks();
        var problems = Blocks.AllProblems(_rows, _rules, BlockProject.Of(_project));
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowProblems(i, problems[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowRuleProblems(j, problems[_rows.Count + j]);
        for (int t = 0; t < _tuningViews.Count && t < _tunings.Count; t++) ShowTuning(t, _tunings[t]);
        foreach (var action in _views.SelectMany(view => view.Actions).Concat(_ruleViews.SelectMany(view => view.Actions))) action.ShowHeard?.Invoke();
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

    /// <summary>Marks the lines of the selected card in the code.</summary>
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
        for (int j = 0; j < _ruleViews.Count; j++) _ruleViews[j].Panel.Selected = _rows.Count + j == _selected;
        for (int t = 0; t < _tuningViews.Count; t++) _tuningViews[t].Panel.Selected = _rows.Count + _rules.Count + t == _selected;
    }
}
