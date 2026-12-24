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
    sealed class ActionView
    {
        /// <summary>The action (log, change, make appear), the value a change changes, a world state's choice, and how it changes.</summary>
        public OptionButton Kind = null!, Property = null!, ArgChoice = null!, Op = null!;
        /// <summary>The changes the Op choice offers, in its order (a flag's follow its kind: a switch true or false, a counter a number).</summary>
        public string[] Ops = [];
        public LineEdit Text = null!, Name = null!, Number = null!;
        /// <summary>A spawn's place: its kind, side of Link and metres, the picked point, and which way it faces; null otherwise.</summary>
        public OptionButton? Place, Side, Facing;
        /// <summary>An actor change's target (which actors it changes, in <see cref="Targets"/>' order) and its metres for "near"; null otherwise.</summary>
        public OptionButton? Which;
        public LineEdit? Within;
        public string[] Targets = [];
        public LineEdit? Distance;
        public ForgeButton Remove = null!;
        /// <summary>Under an action that runs a function: a row for each of its inputs, with the box of the value given.</summary>
        public VBoxContainer? Given;
        public List<(string Name, LineEdit Value)> Inputs = [];
        /// <summary>Whether another action follows, which the thin line goes on to.</summary>
        public bool More;
    }

    /// <summary>
    /// What a list of actions belongs to: a row, or a damage rule's other actions. Its trigger (for the log's holes), and how
    /// its card changes them (read from the boxes, changed, kept with an undo step and drawn again), keeps, previews and is selected.
    /// </summary>
    sealed class ActionHost
    {
        public string Kind = "";
        public Action<Func<List<BlockAction>, List<BlockAction>>> Change = null!;
        public Action Commit = null!, Preview = null!, Focus = null!;
        /// <summary>What a function's boxes can hold in place of a value: its inputs, as <c>{amount}</c>. None for a rule.</summary>
        public Func<IEnumerable<(string Name, string Note, bool Dim)>> Inputs = () => [];
    }

    sealed class ConditionView
    {
        /// <summary>Indexes from the top of the rule's conditions, then into groups.</summary>
        public int[] Path = [];
        /// <summary>A group's "any of" / "all of" choice; null for a test.</summary>
        public OptionButton? Group;
        public OptionButton Subject = null!, Op = null!;
        public LineEdit Arg = null!, Value = null!;
        public ForgeButton Remove = null!;
    }

    sealed class RowView
    {
        public ForgeCard Panel = null!;
        public OptionButton Trigger = null!, Op = null!;
        public LineEdit Arg = null!, Value = null!, Name = null!;
        public List<ConditionView> Ands = [];
        /// <summary>A function's inputs: the name, and what it is when a rule gives none.</summary>
        public List<(LineEdit Name, LineEdit Value)> Inputs = [];
        public Label? InputHint;
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
        public ForgeButton AddCondition = null!, AddGroup = null!, AddAction = null!;
        public bool HasIf;
    }

    sealed class RuleView
    {
        public ForgeCard Panel = null!;
        public OptionButton Side = null!;
        public LineEdit From = null!, Target = null!, With = null!, Scale = null!, Add = null!, Min = null!, Max = null!, Name = null!;
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!, AddAction = null!;
    }

    sealed class TuningView
    {
        public ForgeCard Panel = null!;
        public LineEdit Actor = null!, Value = null!, Name = null!;
        public OptionButton Property = null!, Weapon = null!, Op = null!;
        public Label Now = null!;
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
    readonly Label _empty = new()
    {
        Text = "No rows yet. Add a row, or press React with a block next to a flag in a character's Behaviour section on the Character tab.",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    /// <summary>The mod's files were written: a script made or taken away, or a permission added.</summary>
    public event Action? Written;

    readonly BlocksData _data = new();
    readonly BlocksPalette _palette = new();
    string _project = "";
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
        var left = new ForgePanel("Blocks of your mod") { Name = "Panel", CustomMinimumSize = new Vector2(ForgeUi.Px(760), 0) };
        left.Tools.AddChild(_undo);
        left.Tools.AddChild(_redo);
        left.Tools.AddChild(ForgeUi.Divider());
        left.Tools.AddChild(_addTuning);
        left.Tools.AddChild(_addRule);
        left.Tools.AddChild(_add);
        var functions = new HBoxContainer { Name = "Functions" };
        functions.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        functions.AddChild(ForgeUi.Hint("Functions: actions under a name, run by any rule", wrap: false));
        functions.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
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
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddChild(ForgeUi.Hint("The code these blocks make (src/blocks-main.generated.ts). What it calls is in src/blocks-helpers.generated.ts.", wrap: false));
        right.AddChild(_code);
        AddChild(right);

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
        _rows = file.Rows;
        _rules = file.AllRules;
        _tunings = file.AllTunings;
        _done.Clear();
        _undone.Clear();
        _selected = -1;
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules));
        _status.Text = Cards == 0 ? "" : "Edit a sentence where it is read. Every change is saved as you make it."
            + (refreshed ? "\nThe script was made by another version of Forge, so it was written again from these blocks. Export the mod to play it." : "");
    });

    /// <summary>Reads the blocks again when their file is not what is shown: a cutscene they play was given another name.</summary>
    public void Reload(string project) => Try(() =>
    {
        var file = Blocks.Read(project);
        if (Blocks.Serialize(file.Rows, file.AllRules, file.AllTunings) != Blocks.Serialize(_rows, _rules, _tunings)) Load(project);
        else Rewarn();
    });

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
        _rows = rows;
        _rules = rules;
        _selected = Math.Min(select, Cards - 1);
        Save();
        Rebuild();
    }

    /// <summary>Makes a change to the load-time changes (one added, taken away or moved), as <see cref="Change"/> does.</summary>
    void ChangeTunings(Action<List<ActorTuning>> make, int select)
    {
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        var tunings = new List<ActorTuning>(_tunings);
        make(tunings);
        _tunings = tunings;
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
        var sync = Blocks.Save(_project, _rows, _rules, _tunings);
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
        _status.Text = sync.Message + permission + (sync.Code.Warnings.Count > 0 ? "\n" + string.Join("\n", sync.Code.Warnings) : "");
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
        _rows = [];
        _rules = [];
        _tunings = [];
        _done.Clear();
        _undone.Clear();
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules));
        _status.Text = $"Made src/{name} from the blocks and took the blocks away. It is your script now: the Scripts tab edits it. "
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
        if (Cards == 0) _list.AddChild(_empty);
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
        var problems = Blocks.Compile(_rows, _rules).Problems;
        for (int i = 0; i < _views.Count; i++) ShowProblems(i, problems[i]);
        for (int j = 0; j < _ruleViews.Count; j++) ShowRuleProblems(j, problems[_rows.Count + j]);
        for (int i = 0; i < _views.Count; i++) Badge(i, _rows[i], problems[i]);
        for (int j = 0; j < _ruleViews.Count; j++) RuleBadge(j, _rules[j], problems[_rows.Count + j]);
        _building = false;
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        Highlight();
    }

    /// <summary>The words a field shows for a kind of action: its placeholder and tooltip.</summary>
    static (string Name, string NameTip, string Number, string NumberTip) Fields(string kind) => kind switch
    {
        "spawn" => ("actor type", "The game's name for the actor, such as Enemy_Octorok: pick one from the list (enemies, characters, animals, objects, chests, items, weapons).", "", ""),
        "cutscene" => ("cutscene's name", "One of this mod's cutscenes: pick one from the list, or make one in the Cutscenes tab.", "", ""),
        "run" => ("function's name", "One of this mod's functions: pick one from the list, or make one with Add a function.", "", ""),
        _ => ("", "", "", ""),
    };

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
            var value = new LineEdit
            {
                Text = inputs[k].Value, PlaceholderText = "none: each rule has to say", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = "What it is when a rule leaves it empty. With nothing here, a rule that runs the function has to give a value.",
            };
            var copy = CopyButton("Duplicate this input, under a name of its own", "CopyInput");
            copy.Disabled = inputs.Count >= Blocks.MostInputs;
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this input away", "RemoveInput");
            line.First.AddChild(name);
            line.Second.AddChild(new Label { Text = "or, if left empty," });
            line.Second.AddChild(value);
            line.Second.AddChild(copy);
            line.Second.AddChild(remove);
            view.Panel.Body.AddChild(line);
            view.Inputs.Add((name, value));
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
        $"Use {string.Join(", ", inputs.Select(input => "{" + input.Name.Trim() + "}"))} in the boxes below in place of a value, or in a log line.";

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

    /// <summary>
    /// The rows under an action that runs a function, one for each of its inputs. Drawn on their own, so that another function,
    /// or an input that has another name, changes them and not the whole card.
    /// </summary>
    void DrawGiven(ActionView item, BlockAction action, ActionHost host)
    {
        if (item.Given is not { } box) return;
        foreach (var child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
        item.Inputs.Clear();
        var function = Blocks.FunctionOf(_rows, action.Name);
        box.Visible = function?.AllInputs.Count > 0;
        foreach (var input in function?.AllInputs ?? [])
        {
            string name = input.Name.Trim();
            var line = new ForgeRow(ForgeRole.Then, "with") { JoinNext = true };
            line.First.AddChild(new Label { Text = name });
            var uses = Blocks.UsesOf(function!, name, _rows);
            var use = uses.FirstOrDefault();
            var value = new LineEdit
            {
                Text = action.Inputs?.GetValueOrDefault(input.Name) ?? "", Name = "Given", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                PlaceholderText = input.Value.Trim().Length > 0 ? $"{input.Value.Trim()}, if left empty" : use?.Number == true ? "a number" : "a value",
                TooltipText = $"What {name} is when this runs {function!.When.Arg.Trim()}: a value, or one read then, such as what the rule's event brought. "
                    + "Type {{ to see those that fit.",
            };
            line.Second.AddChild(value);
            box.AddChild(line);
            item.Inputs.Add((input.Name, value));
            line.JoinNext = item.More || item.Inputs.Count < function.AllInputs.Count;
            // (what the function uses it for says what to offer, after the inputs of the function this card is)
            Func<IEnumerable<(string, string, bool)>> names = use?.Kind switch
            {
                "flag" => () => _data.Catalog.Flags.Select(flag => (flag.Name, $"{flag.Kind} · {flag.Group}", !flag.Listenable)),
                "item" => () => _data.Items.Select(entry => (entry.Name, entry.Note, false)),
                "actor" => () => _data.Actors.Select(entry => (entry.Name, entry.Note, false)),
                "map" => () => _data.Maps.Select(entry => (entry.Name, entry.Note, false)),
                "age" => () => [("child", "young Link", false), ("adult", "Link seven years later", false)],
                "cutscene" => CutsceneNames,
                "worn" => () => BlockValues.WearableFor(use.Of).Select(entry => (entry.Name, entry.Note, false)),
                _ => () => [],
            };
            FlagSuggest.AttachNames(value, "GivenList", () => host.Inputs().Concat(Blocks.LiveFor(host.Kind, uses).Select(live => ("{" + live.Hole + "}", live.Words, false))).Concat(names()), () => Try(host.Commit));
            WireBox(value, host.Commit, host.Preview, host.Focus);
        }
    }

    /// <summary>
    /// Draws a rule's conditions: a row for each test, and for each group a row that says whether any or all of its
    /// conditions are needed, with the group's own conditions indented under it and its own add buttons.
    /// </summary>
    void BuildConditions(RowView view, int at, List<BlockCondition> items, int[] path, int depth)
    {
        for (int k = 0; k < items.Count; k++)
        {
            var item = items[k];
            int[] here = [.. path, k];
            string word = depth == 0 ? "And" : k == 0 ? "" : FindGroupWord(view, at, path);
            var line = new ForgeRow(ForgeRole.If, word) { JoinNext = true };
            var indent = new MarginContainer { Name = "Condition" + string.Join("_", here.Select(index => index + 1)) };
            indent.AddThemeConstantOverride("margin_left", ForgeUi.Px(28 * depth));
            indent.AddChild(line);
            view.Panel.Body.AddChild(indent);
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", item.IsGroup ? "Take this group and its conditions away" : "Take this condition away", "RemoveCondition");
            remove.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.ChangeAt(Read(at).And, here, _ => null) }));
            var copy = CopyButton(item.IsGroup ? "Duplicate this group with its conditions" : "Duplicate this condition", "CopyCondition");
            copy.Disabled = Blocks.Tests(_rows[at].And).Count() + Blocks.Tests([item]).Count() > Blocks.MostConditions;
            copy.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.CopyAt(Read(at).And, here) }));
            if (item.IsGroup)
            {
                var group = Choice(["any of these", "all of these"], item.Group == "all" ? 1 : 0,
                    "Any of these: one true is enough (or). All of these: every one must be true (and).");
                group.ItemSelected += _ => Try(() => ChangeRow(at, r => r with { And = Read(at).And }));
                group.FocusEntered += () => Select(at);
                line.First.AddChild(group);
                bool full = Blocks.Tests(_rows[at].And).Count() >= Blocks.MostConditions;
                var addTest = ForgeUi.Button(ForgeButtonKind.Secondary, "Add", "Add", "Add a condition to this group.", "AddToGroup");
                addTest.Disabled = full;
                addTest.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.AddAt(Read(at).And, here, Blocks.NewTest()) }));
                line.Second.AddChild(addTest);
                if (depth + 1 < Blocks.DeepestGroup)
                {
                    var addGroup = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a group", "Add", "Add a group inside this one: (A and B) or C.", "AddGroupToGroup");
                    addGroup.Disabled = full;
                    addGroup.Pressed += () => Try(() => ChangeRow(at, r => r with
                    {
                        And = Blocks.AddAt(Read(at).And, here, BlockCondition.Of(item.Group == "any" ? "all" : "any", Blocks.NewTest(), Blocks.NewTest())),
                    }));
                    line.Second.AddChild(addGroup);
                }
                line.Second.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
                line.Second.AddChild(copy);
                line.Second.AddChild(remove);
                view.Ands.Add(new ConditionView { Path = here, Group = group, Subject = group, Op = group, Arg = new LineEdit(), Value = new LineEdit(), Remove = remove });
                BuildConditions(view, at, item.Children, here, depth + 1);
                continue;
            }

            // What a condition tests: what this rule's event brings ("what hit", "the hit's size"), then every value.
            var subjects = Blocks.SubjectsFor(_rows[at].When.Kind);
            // (one another trigger brings is not in the list, and shows as a flag)
            int subjectAt = Array.FindIndex(subjects, entry => entry.Id == item.Subject);
            if (subjectAt < 0) subjectAt = Array.FindIndex(subjects, entry => entry.Id == "flag");
            var subject = subjects[subjectAt];
            var field = BlockEvents.Field(_rows[at].When.Kind, subject.Id) ?? BlockEvents.AnyField(subject.Id);
            string[] ops = Blocks.OpsFor(subject.Id);
            var condition = new ConditionView
            {
                Path = here,
                Subject = Choice(subjects.Select(entry => entry.Words), subjectAt, subject.Block.Api),
                Arg = new LineEdit
                {
                    Text = item.Arg, PlaceholderText = subject.Arg, SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = subject.Arg.Length > 0,
                    TooltipText = subject.Id == "item" ? "The game's name for the item, such as Item_Bomb." : "A flag to read when the rule runs. A flag the game does not have reads as 0.",
                },
                Op = Choice(ops.Select(op => Blocks.OpWords(subject.Id, op)), Math.Max(0, Array.IndexOf(ops, item.Op)), subject.Block.Api),
                Value = new LineEdit
                {
                    Text = item.Value, SizeFlagsHorizontal = subject.Arg.Length > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0),
                    PlaceholderText = field?.Hint ?? subject.Id switch { "map" => "map", "cutscene" => "cutscene, or none", "age" => "child or adult", "hearts" or "max-hearts" => "hearts", "sword" or "shield" or "tunic" or "mask" or "boots" => "name, or none", _ => "number" },
                    TooltipText = field?.Tip ?? subject.Id switch
                    {
                        "map" => "The game's name for a map, such as KokiriForest_Child: pick one from the list.",
                        "age" => "child or adult.",
                        "cutscene" => "One of this mod's cutscenes: pick one from the list. none is no cutscene of this mod playing.",
                        "hearts" or "max-hearts" => "In hearts, by quarters (2.5 is two and a half).",
                        "magic" => "In the game's magic points: a full meter read 480.",
                        "tunic" => "The game's name for his tunic, such as Armor_Adult_Goron: pick one from the list. none is his own, the Kokiri Tunic.",
                        "mask" or "boots" => $"The game's name for the {subject.Id} he has on, such as {BlockValues.EquipmentFor(subject.Id)![0].Name}: pick one from the list. none is none on.",
                        "sword" or "shield" => $"The game's name for his {subject.Id}, such as {BlockValues.EquipmentFor(subject.Id)![0].Name}: pick one from the list. none is no {subject.Id}.",
                        _ => "A number.",
                    },
                    Visible = Blocks.NeedsNumber(item.Op) || BlockValues.Named(subject.Id) || field is { Number: false },
                },
                Remove = remove,
            };
            line.First.AddChild(condition.Subject);
            line.Second.AddChild(condition.Arg);
            line.Second.AddChild(condition.Op);
            line.Second.AddChild(condition.Value);
            line.Second.AddChild(copy);
            line.Second.AddChild(condition.Remove);
            view.Ands.Add(condition);
            Func<IEnumerable<(string Name, string Note, bool Dim)>> inputs = () => InputNames(at);
            if (subject.Id == "flag") FlagSuggest.Attach(condition.Arg, () => _data.Catalog, () => Try(() => Commit(at)), inputs);
            else if (subject.Id == "item") AttachItems(condition.Arg, () => Commit(at), inputs);
            if (subject.Id == "map")
                FlagSuggest.AttachNames(condition.Value, "MapList", () => inputs().Concat(_data.Maps.Select(map => (map.Name, map.Note, false))), () => Try(() => Commit(at)));
            else if (subject.Id == "age")
                FlagSuggest.AttachNames(condition.Value, "AgeList", () => [.. inputs(), ("child", "young Link", false), ("adult", "Link seven years later", false)], () => Try(() => Commit(at)));
            else if (subject.Id == "cutscene")
                FlagSuggest.AttachNames(condition.Value, "CutsceneList", () => [.. inputs(), .. CutsceneNames(), (BlockValues.NoEquipment, "no cutscene of this mod", false)], () => Try(() => Commit(at)));
            else if (BlockValues.EquipmentFor(subject.Id) is not null) AttachEquipment(condition.Value, subject.Id, () => Commit(at), inputs);
            else if (field?.Choices is { } choices)
                FlagSuggest.AttachNames(condition.Value, "ChoiceList", () => choices.Select(choice => (choice.Name, choice.Note, false)), () => Try(() => Commit(at)));
            else if (subject.Id is "event.source" or "event.owner")
                FlagSuggest.AttachNames(condition.Value, "DealerList", () => inputs().Concat(Dealers(subject.Id == "event.source", _rows[at].When.Kind)), () => Try(() => Commit(at)));
            else if (subject.Id == "event.animation")
                FlagSuggest.AttachNames(condition.Value, "AnimationList", () => inputs().Concat(_data.AnimationsOf(_rows[at].When.Arg.Trim())
                    .Select(name => (name, PlayedAnimations.OfAHit([name]).Count > 0 ? "as it is hit" : "", false))), () => Try(() => Commit(at)));
            else if (subject.Id == "event.moment")
                FlagSuggest.AttachNames(condition.Value, "MomentList", () => inputs().Concat(Cutscenes.Moments(_project, _rows[at].When.Arg).Select(item => (item.Name, item.Note, false))), () => Try(() => Commit(at)));
            else if (inputs().Any()) FlagSuggest.AttachNames(condition.Value, "InputList", inputs, () => Try(() => Commit(at)));
            // A new subject takes other comparisons and values, and a comparison may or may not take a number: draw again.
            condition.Subject.ItemSelected += chosen => Try(() => ChangeRow(at, r => r with
            {
                And = Blocks.ChangeAt(Read(at).And, here, _ => Blocks.NewTest(subjects[(int)chosen].Id)),
            }));
            condition.Op.ItemSelected += _ => Try(() => ChangeRow(at, r => r with { And = Read(at).And }));
            condition.Subject.FocusEntered += () => Select(at);
            condition.Op.FocusEntered += () => Select(at);
            foreach (var edit in new[] { condition.Arg, condition.Value })
            {
                edit.TextSubmitted += _ => Try(() => Commit(at));
                edit.FocusExited += () => Try(() => Commit(at));
                edit.TextChanged += _ => Try(() => Preview(at));
                edit.FocusEntered += () => Select(at);
            }
        }
    }

    /// <summary>The word before the second and later conditions of a group: "or" for any of them, "and" for all.</summary>
    string FindGroupWord(RowView view, int at, int[] groupPath)
    {
        var items = _rows[at].And;
        BlockCondition? group = null;
        foreach (int index in groupPath)
        {
            if (index >= items.Count) return "";
            group = items[index];
            items = group.Children;
        }
        return group?.Group == "all" ? "and" : "or";
    }

    RowView Build(int at)
    {
        var row = _rows[at];
        var view = new RowView { Panel = new ForgeCard(row.Name ?? "", true, Blocks.NameOf(row with { Name = null })) { Name = $"Row{at + 1}" } };
        view.Name = view.Panel.NameEdit!;
        view.HasIf = row.When.Kind == "flag";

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
        view.Arg = new LineEdit
        {
            Text = row.When.Arg, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            PlaceholderText = trigger.ArgHint, TooltipText = trigger.ArgTip, Visible = trigger.Arg.Length > 0,
        };
        when.Second.AddChild(view.Arg);
        view.Panel.Body.AddChild(when);
        if (row.When.Kind == "function") BuildInputs(view, at);

        if (view.HasIf)
        {
            var iff = new ForgeRow(ForgeRole.If, "If") { JoinNext = true };
            // (the one thing a flag's rule compares: a word, not a choice of one)
            iff.First.AddChild(new Label { Text = "the new value", TooltipText = Blocks.NewValue.Api, Name = "NewValue" });
            view.Op = Choice(Blocks.Ops.Select(item => item.Words), Math.Max(0, Array.FindIndex(Blocks.Ops, item => item.Op == row.If.Op)), "");
            iff.Second.AddChild(view.Op);
            view.Value = new LineEdit { Text = row.If.Value, CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0), PlaceholderText = "number" };
            iff.Second.AddChild(view.Value);
            view.Panel.Body.AddChild(iff);
        }
        else
        {
            view.Op = new OptionButton { Visible = false };
            view.Value = new LineEdit { Visible = false };
        }

        BuildConditions(view, at, row.And, [], 0);
        BuildActions(view.Panel, view.Actions, row.Then, RowHost(at), "Then");

        var more = new HBoxContainer { Name = "More" };
        more.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        bool full = Blocks.Tests(row.And).Count() >= Blocks.MostConditions;
        view.AddCondition = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a condition", "Add",
            "Also needs something to be true when the rule runs: a flag, the map, Link's age, hearts, rupees, magic, what he wears, or an item he holds.", "AddCondition");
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
                "A value each rule gives when it runs this function, such as how many hearts. Use it in a box, or in a log line, as {amount}.", "AddInput");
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
            And = Blocks.AddAt(Read(at).And, [], BlockCondition.Of("any", Blocks.NewTest("map"), Blocks.NewTest("map"))),
        }));
        view.AddAction.Pressed += () => Try(() => ChangeRow(at, r => r with { Then = [.. r.Then, Blocks.NewAction("log")] }));
        // What the box offers follows the trigger: the game's flags, its maps, or its items.
        if (row.When.Kind == "flag") FlagSuggest.Attach(view.Arg, () => _data.Catalog, () => Try(() => Commit(at)));
        else if (row.When.Kind == "map")
            FlagSuggest.AttachNames(view.Arg, "MapList", () => _data.Maps.Select(map => (map.Name, map.Note, false)), () => Try(() => Commit(at)));
        else if (row.When.Kind == "item") AttachItems(view.Arg, () => Commit(at));
        else if (trigger.Arg == "cutscene") FlagSuggest.AttachNames(view.Arg, "CutsceneList", CutsceneNames, () => Try(() => Commit(at)));
        else if (trigger.Arg == "equipment") AttachEquipment(view.Arg, trigger.Arg, () => Commit(at));
        else if (trigger.Arg == "actor")
            FlagSuggest.AttachNames(view.Arg, "ActorList", () => _data.Actors.Select(actor => (actor.Name, actor.Note, false)), () => Try(() => Commit(at)));
        foreach (var edit in new[] { view.Arg, view.Value, view.Name })
        {
            edit.TextSubmitted += _ => Try(() => Commit(at));
            edit.FocusExited += () => Try(() => Commit(at));
            edit.TextChanged += _ => Try(() => Preview(at));
            edit.FocusEntered += () => Select(at);
        }
        view.Op.ItemSelected += _ => Try(() => Commit(at));
        view.Op.FocusEntered += () => Select(at);
        view.Panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true }) Select(at);
        };
        view.Value.Visible = view.HasIf && Blocks.NeedsNumber(row.If.Op);
        return view;
    }

    /// <summary>Draws a list of actions on a card (a row's, or a damage rule's other actions), each wired to what it belongs to.</summary>
    void BuildActions(ForgeCard card, List<ActionView> views, IReadOnlyList<BlockAction> then, ActionHost host, string first)
    {
        for (int k = 0; k < then.Count; k++)
        {
            var action = then[k];
            var line = new ForgeRow(ForgeRole.Then, k == 0 ? first : "Also") { JoinNext = k < then.Count - 1 };
            // A change of a value (Link's hearts, a flag, an item, an actor, a world state) is one action over the catalog.
            var value = BlockValues.ValueOf(action);
            bool change = value is not null, world = value?.Arg == ValueArg.WorldState;
            string arg = change ? BlockValues.ArgOf(action) : "", how = change ? BlockValues.OpOf(action) : "";
            var (nameHint, nameTip, numberHint, numberTip) = value is { } of
                ? (of.Arg is ValueArg.Flag or ValueArg.Item or ValueArg.Actor ? of.ArgHint : "", of.ArgTip, of.NumberHint, of.NumberTip)
                : Fields(action.Kind);
            string[] ops = value?.ChangeOps ?? [];
            if (value?.Arg == ValueArg.Flag)
            {
                // A switch is set true or false, a counter to a number, as the game's list says of the named flag.
                ops = BlockValues.FlagOps(_data.Catalog.Flags.FirstOrDefault(flag => flag.Name == arg)?.Kind);
                if (!ops.Contains(how)) how = ops[0] == "set" ? "set" : how == "set" ? ops[0] : how;
                if (how != "set") numberHint = "";
            }
            // Link's equipment: put on what is named, or take off, which names nothing.
            bool equips = value is not null && BlockValues.SlotOf(value.Id) is not null;
            if (equips) (nameHint, nameTip) = how == "off" ? ("", "") : (value!.ArgHint, value.ArgTip);
            string api = Blocks.ActionKinds.FirstOrDefault(entry => entry.Kind == action.Kind).Block?.Api ?? "";
            var offered = BlockProperties.OfferedWorldStates;
            var item = new ActionView
            {
                Kind = Choice(Blocks.ActionChoices.Select(entry => entry.Words), Blocks.ChoiceOf(action), api),
                Property = Choice(BlockValues.Changeable.Select(entry => entry.Words), Math.Max(0, Array.IndexOf(BlockValues.Changeable, value)),
                    Blocks.StatusOf(action)?.Note ?? "What to change."),
                // (a state that is not offered, kept by an older rule, shows none chosen and is kept as it is)
                ArgChoice = Choice(offered.Select(entry => entry.Listed), world ? Array.FindIndex(offered, entry => entry.Id == arg) : 0,
                    BlockProperties.World(arg)?.Note ?? Blocks.ChangeWorld.Note),
                Op = Choice(ops.Select(op => BlockValues.ChangeWords(value!, op)), Math.Max(0, Array.IndexOf(ops, how)),
                    equips ? "Put it on only if Link has it, give it to him first if he does not, or take off what he wears there."
                        : "Set it, or change it from what it is when the rule runs."),
                Text = new LineEdit
                {
                    Text = action.Text, PlaceholderText = "what the line says", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    TooltipText = "The holes are filled in: " + string.Join(", ", Blocks.AllHolesOf(host.Kind).Select(hole => "{" + hole + "}"))
                        + ". The trigger's own come from what happened; the others are read when the line is written.",
                    Visible = action.Kind == "log",
                },
                Name = new LineEdit
                {
                    Text = change ? arg : action.Name, PlaceholderText = nameHint, TooltipText = nameTip, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    Visible = nameHint.Length > 0,
                },
                Number = new LineEdit
                {
                    Text = action.Number, PlaceholderText = numberHint, TooltipText = numberTip,
                    CustomMinimumSize = new Vector2(ForgeUi.Px(110), 0), Visible = numberHint.Length > 0,
                },
                Remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this away", "RemoveAction"),
                Ops = ops,
            };
            item.Property.Visible = item.Op.Visible = change;
            if (action.Kind == "spawn")
            {
                // How many it makes: as many as asked, or at most a number at a time or in all (the number box then shows).
                var limits = Blocks.SpawnLimits;
                item.Op.Clear();
                foreach (var (_, words) in limits) item.Op.AddItem(words);
                item.Op.Selected = Math.Max(0, Array.FindIndex(limits, entry => entry.Op == action.Op));
                item.Op.TooltipText = "Each time the rule runs it makes one more. At a time: no more while that many this action made are "
                    + "still there (one defeated, or gone with its map, makes room). In all: no more after that many, until the mod starts again.";
                item.Op.Visible = true;
                item.Number.PlaceholderText = "how many";
                item.Number.TooltipText = $"A whole number from 1 to {Blocks.MostSpawned} (a mod has at most {Blocks.MostSpawned} actors it made at once).";
                item.Number.Visible = action.Op.Length > 0;
            }
            item.ArgChoice.Visible = world;
            if (value?.Arg == ValueArg.Actor)
            {
                // Which actors: every one of a file, the event's own, who dealt the hit, the nearest to Link, or those near him.
                // Only what this trigger has is offered (one a rule kept from another trigger is shown, and says why it is not complete).
                string target = action.Which is { Length: > 0 } which ? which : "every";
                item.Targets = [.. Blocks.TargetsFor(host.Kind).Union([target])];
                item.Which = Choice(item.Targets.Select(id => Blocks.ActorTargets.FirstOrDefault(entry => entry.Id == id).Words ?? id),
                    Math.Max(0, Array.IndexOf(item.Targets, target)),
                    "Which actors it changes: every one of the file that is there, the actor the event is about, who dealt the hit "
                    + "(never Link), the one of the file nearest Link, or each of the file within some metres of him.");
                item.Within = new LineEdit
                {
                    Text = action.Within ?? "10", PlaceholderText = "metres", CustomMinimumSize = new Vector2(ForgeUi.Px(80), 0),
                    TooltipText = $"How far from Link, in metres (0.5 to {Blocks.FarthestNear.ToString(System.Globalization.CultureInfo.InvariantCulture)}).",
                    Visible = target == "near",
                };
                if (target is "event" or "dealer")
                {
                    item.Name.PlaceholderText = "any actor's file";
                    item.Name.TooltipText = "Empty: whichever it is. A file, such as Enemy_Wolfos: only when it is one of those.";
                }
            }
            // "change [an actor's health] [of every] [Enemy_Octorok] [decrease by] [1]": the value, which, what it is of, how, how much.
            line.First.AddChild(item.Kind);
            // ("change [Link's shield] [put on, if he has it] [Weapon_Shield_Hylian]": how comes before what.)
            foreach (var control in equips ? new Control?[] { item.Property, item.ArgChoice, item.Op, item.Name, item.Text, item.Number }
                : [item.Property, item.ArgChoice, item.Which, item.Name, item.Within, item.Op, item.Text, item.Number])
                if (control is not null) line.Second.AddChild(control);
            // (with no wide box in the row, the bin still stands at its right edge)
            if (!item.Name.Visible && !item.Text.Visible) line.Second.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var copy = CopyButton("Duplicate this action", "CopyAction");
            copy.Disabled = then.Count >= Blocks.MostActions;
            line.Second.AddChild(copy);
            line.Second.AddChild(item.Remove);
            card.Body.AddChild(line);
            views.Add(item);
            int index = k;
            if (action.Kind == "run")
            {
                item.Given = new VBoxContainer { Name = $"Given{k + 1}" };
                card.Body.AddChild(item.Given);
                item.More = k < then.Count - 1;
                DrawGiven(item, action, host);
                if (item.Inputs.Count > 0) line.JoinNext = true;
            }
            if (action.Kind == "spawn") BuildPlace(card, item, host, index, action.At ?? new BlockPlace(), k < then.Count - 1);
            // The name box offers what the value is of: the game's flags, its items, or the actors that have what changes.
            switch (value?.Arg)
            {
                // (a flag picked may be a switch or a counter: the card is drawn again with its changes)
                case ValueArg.Flag: FlagSuggest.Attach(item.Name, () => _data.Catalog, () => Try(() => host.Change(list => list)), host.Inputs); break;
                case ValueArg.Item: AttachItems(item.Name, host.Commit, host.Inputs); break;
                case ValueArg.Actor:
                    string property = action.Text;
                    FlagSuggest.AttachNames(item.Name, "ActorList", () => host.Inputs().Concat(_data.ActorsWith(property).Select(entry => (entry.Name, entry.Note, false))), () => Try(host.Commit));
                    break;
                default:
                    if (equips) AttachWearable(item.Name, value!.Id, host.Commit, host.Inputs);
                    if (action.Kind == "spawn")
                        FlagSuggest.AttachNames(item.Name, "ActorList", () => host.Inputs().Concat(_data.Actors.Select(actor => (actor.Name, actor.Note, false))), () => Try(host.Commit));
                    if (action.Kind == "cutscene")
                        FlagSuggest.AttachNames(item.Name, "CutsceneList", () => host.Inputs().Concat(CutsceneNames()), () => Try(host.Commit));
                    if (action.Kind == "run")
                        FlagSuggest.AttachNames(item.Name, "FunctionList", () => Blocks.FunctionsOf(_rows)
                            .Select(row => (row.When.Arg.Trim(), string.Join(", then ", Blocks.PhrasesOf(row)), false)), () => Try(host.Commit));
                    break;
            }
            item.Kind.ItemSelected += chosen => Try(() => host.Change(list =>
                [.. list.Select((entry, idx) => idx == index ? Blocks.NewAction(Blocks.ActionChoices[(int)chosen].Kind) : entry)]));
            // Another value takes other names, changes and amounts: draw the card again. What it is of stays when it is the same kind of thing.
            item.Property.ItemSelected += chosen => Try(() => host.Change(list =>
                [.. list.Select((entry, idx) =>
                    {
                        if (idx != index) return entry;
                        var next = BlockValues.Changeable[(int)chosen];
                        var made = BlockValues.NewChange(next.Id);
                        string had = BlockValues.ArgOf(entry);
                        var kept = value is { } was && was.Arg == next.Arg && next.Arg != ValueArg.None && had.Length > 0
                            ? BlockValues.Change(next.Id, had, next.ChangeOps[0], made.Number)
                            : made;
                        return next.Arg == ValueArg.Actor && value?.Arg == ValueArg.Actor ? kept with { Which = entry.Which, Within = entry.Within } : kept;
                    })]));
            item.ArgChoice.ItemSelected += _ => Try(host.Commit);
            // (another target shows or hides the metres and makes the file optional: the card is drawn again)
            if (item.Which is { } whichChoice) { whichChoice.ItemSelected += _ => Try(() => host.Change(list => list)); whichChoice.FocusEntered += () => host.Focus(); }
            // A flag's number box shows only for "to the number", a spawn's only with a limit: draw the card again when that changes.
            if (value?.Arg == ValueArg.Flag || equips || action.Kind == "spawn") item.Op.ItemSelected += _ => Try(() => host.Change(list => list));
            else item.Op.ItemSelected += _ => Try(host.Commit);
            item.ArgChoice.FocusEntered += () => host.Focus();
            item.Op.FocusEntered += () => host.Focus();
            item.Property.FocusEntered += () => host.Focus();
            copy.Pressed += () => Try(() => host.Change(list => [.. list.Take(index + 1), .. list.Skip(index)]));
            item.Remove.Pressed += () => Try(() => host.Change(list => [.. list.Where((_, idx) => idx != index)]));
            foreach (var edit in new[] { item.Number, item.Within }.OfType<LineEdit>())
                if (host.Inputs().Any()) FlagSuggest.AttachNames(edit, "InputList", host.Inputs, () => Try(host.Commit));
            foreach (var edit in new[] { item.Text, item.Name, item.Number, item.Within }.OfType<LineEdit>())
            {
                edit.TextSubmitted += _ => Try(host.Commit);
                edit.FocusExited += () => Try(host.Commit);
                edit.TextChanged += _ => Try(host.Preview);
                edit.FocusEntered += () => host.Focus();
            }
        }
    }

    /// <summary>A row's actions: changed, kept and drawn as the row.</summary>
    ActionHost RowHost(int at) => new()
    {
        Kind = _rows[at].When.Kind,
        Change = make => ChangeRow(at, _ => { var now = Read(at); return now with { Then = make(now.Then) }; }),
        Commit = () => Commit(at), Preview = () => Preview(at), Focus = () => Select(at), Inputs = () => InputNames(at),
    };

    /// <summary>A damage rule's other actions: as a hit row's (Link is hit, or an actor is hit), kept with the rule.</summary>
    ActionHost RuleHost(int at) => new()
    {
        Kind = _rules[at].Side == "dealt" ? "hit" : "link-hit",
        Change = make => Change((_, rules) =>
        {
            var now = ReadRule(at);
            var then = make(now.AllThen);
            rules[at] = now with { Then = then.Count == 0 ? null : then };
        }, _rows.Count + at),
        Commit = () => CommitRule(at), Preview = () => PreviewRule(at), Focus = () => Select(_rows.Count + at),
    };

    RuleView BuildRule(int at)
    {
        var rule = _rules[at];
        int combined = _rows.Count + at;
        var view = new RuleView { Panel = new ForgeCard(rule.Name ?? "", true, Blocks.NameOf(rule with { Name = null })) { Name = $"Rule{at + 1}" } };
        view.Name = view.Panel.NameEdit!;
        view.Up = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveUp", "Move this rule up", "Up");
        view.Up.Disabled = at == 0;
        view.Down = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveDown", "Move this rule down", "Down");
        view.Down.Disabled = at == _rules.Count - 1;
        var delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Delete this rule", "Delete");
        var copy = CopyButton("Duplicate this rule", "Copy");
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
        view.Panel.AddAction(copy);
        view.Panel.AddAction(delete);

        var always = new ForgeRow(ForgeRole.When, "Always") { JoinNext = true };
        var side = rule.Side == "dealt" ? Blocks.DamageDealt : Blocks.DamageTaken;
        view.Side = Choice(["the damage Link takes", "the damage others take"], rule.Side == "dealt" ? 1 : 0, side.Api);
        always.First.AddChild(view.Side);
        view.From = new LineEdit
        {
            Text = rule.From, PlaceholderText = "from any type", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Only hits dealt by this type (the one that threw or shot it), such as Enemy_Octorok. Empty means every hit.",
        };
        view.Target = new LineEdit
        {
            Text = rule.Target, PlaceholderText = "to any actor", SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = rule.Side == "dealt",
            TooltipText = "Only hits to this type, such as Enemy_Keese. Empty means every actor but Link.",
        };
        view.With = new LineEdit
        {
            Text = rule.With, PlaceholderText = "with anything", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Only hits dealt with this: an item of Link's, such as Weapon_Sword_Master or Item_Bomb, or one of the game's kinds of "
                + "damage, such as smallWeapon for any one-handed sword or body for an enemy's blow (pick one from the list). Empty means every hit.",
        };
        always.Second.AddChild(view.From);
        always.Second.AddChild(view.Target);
        always.Second.AddChild(view.With);
        FlagSuggest.AttachNames(view.With, "WithList", () => BlockEvents.HitThings.Select(item => (item.Name, item.Note, false)), () => Try(() => CommitRule(at)));
        FlagSuggest.AttachNames(view.From, "DealerList", () => Dealers(false, ""), () => Try(() => CommitRule(at)));
        FlagSuggest.AttachNames(view.Target, "TargetList", () => _data.Actors.Where(actor => actor.Name.StartsWith("Enemy_", StringComparison.Ordinal)).Select(actor => (actor.Name, actor.Note, false)),
            () => Try(() => CommitRule(at)));
        view.Panel.Body.AddChild(always);

        var then = new ForgeRow(ForgeRole.Then, "Then");
        then.First.AddChild(ForgeUi.Hint("change the hit: (quarter hearts, 4 is one heart)", wrap: false));
        LineEdit Field(string text, string hint, string tip)
        {
            var edit = new LineEdit { Text = text, PlaceholderText = hint, TooltipText = tip, CustomMinimumSize = new Vector2(ForgeUi.Px(80), 0) };
            then.Second.AddChild(edit);
            return edit;
        }
        view.Scale = Field(rule.Scale, "multiply by", "Multiplies the hit: 0 to 1000 (0.5 halves it, 2 doubles it).");
        view.Add = Field(rule.Add, "add", "Added after the multiplying, in quarter hearts: -1000 to 1000 (a minus takes off).");
        view.Min = Field(rule.Min, "at least", "The hit is at least this, in quarter hearts.");
        view.Max = Field(rule.Max, "at most", "The hit is at most this, in quarter hearts.");
        view.Panel.Body.AddChild(then);

        // What else to do once such a hit lands, as a hit row's actions.
        then.JoinNext = rule.AllThen.Count > 0;
        BuildActions(view.Panel, view.Actions, rule.AllThen, RuleHost(at), "Also");
        view.AddAction = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an action", "Add",
            "Also do something once such a hit lands: write to the log, change Link's hearts, make an actor appear...", "AddAction");
        view.AddAction.Disabled = rule.AllThen.Count >= Blocks.MostActions;
        var more = new HBoxContainer { Name = "More" };
        more.AddChild(view.AddAction);
        view.Panel.Body.AddChild(more);
        view.AddAction.Pressed += () => Try(() => RuleHost(at).Change(list => [.. list, Blocks.NewAction("log")]));

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index = at;
        view.Up.Pressed += () => Try(() => Change((_, rules) => (rules[index - 1], rules[index]) = (rules[index], rules[index - 1]), combined - 1));
        view.Down.Pressed += () => Try(() => Change((_, rules) => (rules[index + 1], rules[index]) = (rules[index], rules[index + 1]), combined + 1));
        copy.Pressed += () => Try(() => Change((_, rules) => rules.Insert(index + 1, rules[index] with { Name = Blocks.CopyName(rules[index].Name) }), combined + 1));
        delete.Pressed += () => Try(() => Change((_, rules) => rules.RemoveAt(index), combined));
        foreach (var edit in new[] { view.From, view.Target, view.With, view.Scale, view.Add, view.Min, view.Max, view.Name })
        {
            edit.TextSubmitted += _ => Try(() => CommitRule(index));
            edit.FocusExited += () => Try(() => CommitRule(index));
            edit.TextChanged += _ => Try(() => PreviewRule(index));
            edit.FocusEntered += () => Select(combined);
        }
        view.Side.ItemSelected += _ => Try(() => CommitRule(index));
        view.Side.FocusEntered += () => Select(combined);
        view.Panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true }) Select(combined);
        };
        return view;
    }

    /// <summary>
    /// A load-time change's card: "From the game's start, [actor]'s [property] ([weapon]) [set to] [value]", with the
    /// value the game's data gives it now, and the reason when the actor has not got that property.
    /// </summary>
    TuningView BuildTuning(int at)
    {
        var tuning = _tunings[at];
        int combined = _rows.Count + _rules.Count + at;
        var property = BlockProperties.Property(tuning.Property) is { Live: false } found ? found : BlockProperties.LoadProperties[0];
        var view = new TuningView { Panel = new ForgeCard(tuning.Name ?? "", true, BlockProperties.Describe(tuning)) { Name = $"Tuning{at + 1}" } };
        view.Name = view.Panel.NameEdit!;
        view.Up = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveUp", "Move this change up", "Up");
        view.Up.Disabled = at == 0;
        view.Down = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveDown", "Move this change down", "Down");
        view.Down.Disabled = at == _tunings.Count - 1;
        var delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Delete this change", "Delete");
        var copy = CopyButton("Duplicate this change", "Copy");
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
        view.Panel.AddAction(copy);
        view.Panel.AddAction(delete);

        var from = new ForgeRow(ForgeRole.When, "From the game's start") { JoinNext = true };
        view.Actor = new LineEdit
        {
            Name = "TuningActor", Text = tuning.Actor, PlaceholderText = "actor's file", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "The actor's file, such as Enemy_Octorok. The list offers only the actors that have what is chosen, with the "
                + "value the game gives them. A file several actors share changes for all of them; the build output names them.",
        };
        from.Second.AddChild(view.Actor);
        view.Panel.Body.AddChild(from);

        var then = new ForgeRow(ForgeRole.Then, "Its");
        view.Property = Choice(BlockProperties.LoadProperties.Select(entry => entry.Words),
            Math.Max(0, Array.IndexOf(BlockProperties.LoadProperties, property)), property.Note);
        view.Property.Name = "TuningProperty";
        then.First.AddChild(view.Property);
        view.Weapon = Choice(ActorFacter.Weapons, Math.Max(0, Array.IndexOf(ActorFacter.Weapons, tuning.Arg)),
            "The weapon or attack whose damage to the actor changes (its rate: 1 is the game's usual, 0 none, 2 double).");
        for (int k = 0; k < ActorFacter.Weapons.Length; k++)
            view.Weapon.SetItemTooltip(k, BlockEvents.HitWithNote(char.ToLowerInvariant(ActorFacter.Weapons[k][0]) + ActorFacter.Weapons[k][1..]) ?? "");
        view.Weapon.Name = "TuningWeapon";
        view.Weapon.Visible = property.Arg.Length > 0;
        then.Second.AddChild(view.Weapon);
        view.Op = Choice(property.Ops.Select(BlockProperties.OpWords), Math.Max(0, Array.IndexOf(property.Ops, tuning.Op)),
            "Set it, or change it from what the game's data gives it.");
        view.Op.Name = "TuningOp";
        then.Second.AddChild(view.Op);
        view.Value = new LineEdit
        {
            Name = "TuningValue", Text = tuning.Value, PlaceholderText = "amount", CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0),
            TooltipText = property.Whole ? "A whole number (multiply by may have a fraction)." : "A number; metres for sight and hearing.",
        };
        then.Second.AddChild(view.Value);
        view.Now = new Label { Name = "TuningNow" };
        view.Now.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.6f));
        then.Second.AddChild(view.Now);
        view.Panel.Body.AddChild(then);
        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index = at;
        FlagSuggest.AttachNames(view.Actor, "ActorList", () => _data.ActorsWith(ReadTuning(index).Property, ReadTuning(index).Arg)
            .Select(entry => (entry.Name, entry.Note, false)), () => Try(() => CommitTuning(index)));
        view.Up.Pressed += () => Try(() => ChangeTunings(list => (list[index - 1], list[index]) = (list[index], list[index - 1]), combined - 1));
        view.Down.Pressed += () => Try(() => ChangeTunings(list => (list[index + 1], list[index]) = (list[index], list[index + 1]), combined + 1));
        copy.Pressed += () => Try(() => ChangeTunings(list => list.Insert(index + 1, list[index] with { Name = Blocks.CopyName(list[index].Name) }), combined + 1));
        delete.Pressed += () => Try(() => ChangeTunings(list => list.RemoveAt(index), combined));
        // Another property takes other changes and maybe a weapon: draw the card again.
        view.Property.ItemSelected += chosen => Try(() => ChangeTunings(list =>
            list[index] = ReadTuning(index) with { Property = BlockProperties.LoadProperties[(int)chosen].Id, Op = BlockProperties.LoadProperties[(int)chosen].Ops[0] }, combined));
        view.Weapon.ItemSelected += _ => Try(() => CommitTuning(index));
        view.Op.ItemSelected += _ => Try(() => CommitTuning(index));
        foreach (var edit in new[] { view.Actor, view.Value, view.Name })
        {
            edit.TextSubmitted += _ => Try(() => CommitTuning(index));
            edit.FocusExited += () => Try(() => CommitTuning(index));
            edit.TextChanged += _ => Try(() => { if (!_building && index < _tuningViews.Count) ShowTuning(index, ReadTuning(index)); });
            edit.FocusEntered += () => Select(combined);
        }
        view.Panel.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true }) Select(combined);
        };
        return view;
    }

    ActorTuning ReadTuning(int at)
    {
        var view = _tuningViews[at];
        var old = _tunings[at];
        var property = BlockProperties.Property(old.Property) is { Live: false } found ? found : BlockProperties.LoadProperties[0];
        string name = Blocks.CleanName(view.Name.Text);
        return new ActorTuning(view.Actor.Text.Trim(), property.Id, property.Ops[Math.Clamp(view.Op.Selected, 0, property.Ops.Length - 1)],
            view.Value.Text.Trim(), property.Arg.Length > 0 ? ActorFacter.Weapons[Math.Clamp(view.Weapon.Selected, 0, ActorFacter.Weapons.Length - 1)] : "",
            name.Length == 0 ? null : name);
    }

    void CommitTuning(int at)
    {
        if (_building || at >= _tuningViews.Count || at >= _tunings.Count) return;
        var now = ReadTuning(at);
        ShowTuning(at, now);
        if (now == _tunings[at]) return;
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        _tunings[at] = now;
        Save();
    }

    /// <summary>A load-time change's problems (the game's data checked when it is read), its value now, its title and badge.</summary>
    void ShowTuning(int at, ActorTuning tuning)
    {
        if (at >= _tuningViews.Count) return;
        var view = _tuningViews[at];
        var facts = tuning.Actor.Trim().Length > 0 ? _data.FactsOf(tuning.Actor.Trim()) : null;
        var problems = facts is null ? BlockProperties.ProblemsOf(tuning) : BlockProperties.ProblemsOf(tuning, facts);
        view.Error.Say(problems);
        double? now = facts is null ? null : BlockProperties.Now(facts, tuning.Property, tuning.Arg);
        view.Now.Text = now is { } value ? "now " + value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "";
        view.Name.PlaceholderText = BlockProperties.Describe(tuning);
        if (problems.Count > 0) view.Panel.Badge.Set(ForgeStatus.Error, "Not complete", "This change is left out of the mod until its problems are fixed.");
        else view.Panel.Badge.Set(ForgeStatus.Preview, "Preview", Blocks.TuneActor.Note);
    }

    /// <summary>The badge of a row: Proven, Preview (with what is not confirmed under its tooltip) or an error.</summary>
    void Badge(int at, BlockRow row, IReadOnlyList<string> problems)
    {
        if (at >= _views.Count) return;
        ShowBadge(_views[at].Panel.Badge, problems.Count > 0 ? RowBadge.Error : Blocks.BadgeOf(row), "Seen working in a game run: everything this rule uses was run by the owner.",
            "Not confirmed in a game yet, so it may not work as its words say:\n- " + string.Join("\n- ", Blocks.Unconfirmed(row)));
    }

    void RuleBadge(int at, DamageBlock rule, IReadOnlyList<string> problems)
    {
        if (at >= _ruleViews.Count) return;
        ShowBadge(_ruleViews[at].Panel.Badge, problems.Count > 0 ? RowBadge.Error : Blocks.BadgeOf(rule), "The scaled damage Link takes was run in a game by the owner: " + Blocks.DamageTaken.Note,
            "Not confirmed in a game yet: " + string.Join(", ", Blocks.Unconfirmed(rule)) + ". " + Blocks.DamageTaken.Note);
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
        var button = new OptionButton { TooltipText = tip };
        foreach (string item in items) button.AddItem(item);
        button.Selected = selected;
        return button;
    }

    BlockRow Read(int at)
    {
        var view = _views[at];
        var old = _rows[at];
        string kind = Blocks.TriggerKinds[Math.Clamp(view.Trigger.Selected, 0, Blocks.TriggerKinds.Length - 1)].Kind;
        string op = view.HasIf ? Blocks.Ops[Math.Clamp(view.Op.Selected, 0, Blocks.Ops.Length - 1)].Op : old.If.Op;
        string value = view.HasIf ? view.Value.Text.Trim() : old.If.Value;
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
        return new BlockRow(new BlockTrigger(kind, view.Arg.Text.Trim()), new ValueCondition(op, value), ands, then, name.Length == 0 ? null : name,
            view.Inputs.Count == 0 ? old.Inputs : [.. view.Inputs.Select(input => new BlockInput(input.Name.Text.Trim(), input.Value.Text.Trim()))]);
    }

    /// <summary>The actions as their boxes say now, against the ones kept (what kind each is).</summary>
    static List<BlockAction> ReadActions(List<ActionView> views, IReadOnlyList<BlockAction> old)
    {
        var then = new List<BlockAction>();
        for (int k = 0; k < views.Count && k < old.Count; k++)
        {
            var item = views[k];
            if (old[k].Kind == "spawn")
            {
                var was = old[k].At ?? new BlockPlace();
                string limit = Blocks.SpawnLimits[Math.Clamp(item.Op.Selected, 0, Blocks.SpawnLimits.Length - 1)].Op;
                string most = limit.Length == 0 ? "" : item.Number.Text.Trim() is { Length: > 0 } typed ? typed : "1";
                then.Add(new BlockAction("spawn", "", item.Name.Text.Trim(), most, limit, was with
                {
                    Side = item.Side is { } side ? Blocks.Sides[Math.Clamp(side.Selected, 0, Blocks.Sides.Length - 1)].Id : was.Side,
                    Distance = item.Distance?.Text.Trim() ?? was.Distance,
                    Facing = item.Facing is { } facing ? Blocks.Facings[Math.Clamp(facing.Selected, 0, Blocks.Facings.Length - 1)].Id : was.Facing,
                }));
                continue;
            }
            if (BlockValues.ValueOf(old[k]) is { } changed)
            {
                var offered = BlockProperties.OfferedWorldStates;
                string arg = changed.Arg != ValueArg.WorldState ? item.Name.Text.Trim()
                    : item.ArgChoice.Selected < 0 ? BlockValues.ArgOf(old[k]) // (a state not offered, kept as the rule had it)
                    : offered[Math.Clamp(item.ArgChoice.Selected, 0, offered.Length - 1)].Id;
                var made = BlockValues.Change(changed.Id, arg, item.Ops[Math.Clamp(item.Op.Selected, 0, item.Ops.Length - 1)],
                    item.Number.Text.Trim());
                if (changed.Arg == ValueArg.Actor)
                {
                    // (every actor of a file is kept as no target, so a rule that never chose one is the same file it was)
                    string target = item.Which is { } which && item.Targets.Length > 0
                        ? item.Targets[Math.Clamp(which.Selected, 0, item.Targets.Length - 1)] : old[k].Which ?? "every";
                    made = made with
                    {
                        Which = target == "every" ? null : target,
                        Within = target == "near" ? item.Within?.Text.Trim() ?? old[k].Within : null,
                    };
                }
                then.Add(made);
                continue;
            }
            if (old[k].Kind == "run")
            {
                // (a name that is no function's yet has no boxes: what the action gave is kept for when it is one again)
                var given = item.Inputs.Count == 0 ? old[k].Inputs
                    : item.Inputs.Where(input => input.Value.Text.Trim().Length > 0).GroupBy(input => input.Name).ToDictionary(group => group.Key, group => group.First().Value.Text.Trim());
                then.Add(new BlockAction("run", Name: item.Name.Text.Trim(), Inputs: given is { Count: 0 } ? null : given));
                continue;
            }
            then.Add(new BlockAction(old[k].Kind, item.Text.Text, item.Name.Text.Trim(), item.Number.Text.Trim()));
        }
        return then;
    }

    DamageBlock ReadRule(int at)
    {
        var view = _ruleViews[at];
        string name = Blocks.CleanName(view.Name.Text);
        return new DamageBlock(view.Side.Selected == 1 ? "dealt" : "taken", view.Target.Text.Trim(), view.From.Text.Trim(),
            view.Scale.Text.Trim(), view.Add.Text.Trim(), view.Min.Text.Trim(), view.Max.Text.Trim(), name.Length == 0 ? null : name,
            view.With.Text.Trim(), _rules[at].Then is null ? null : ReadActions(view.Actions, _rules[at].AllThen));
    }

    /// <summary>A field was finished: the row is kept (with an undo step) and saved.</summary>
    void Commit(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var now = Read(at);
        _views[at].Value.Visible = _views[at].HasIf && Blocks.NeedsNumber(now.If.Op);
        _views[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (Blocks.Serialize([now]) == Blocks.Serialize([_rows[at]])) return;
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        (_rows, _rules) = With(at, now);
        // (what runs a function that was given another name says the new one)
        ShowBoxes(_views[at], _rows[at]);
        ShowAllRuns();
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

    void ShowAllRuns()
    {
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowRuns(_views[i].Actions, _rows[i].Then, RowHost(i));
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowRuns(_ruleViews[j].Actions, _rules[j].AllThen, RuleHost(j));
    }

    /// <summary>The actions that run a function, as the function is now: its name, and a row for each of its inputs.</summary>
    void ShowRuns(List<ActionView> views, IReadOnlyList<BlockAction> then, ActionHost host)
    {
        for (int k = 0; k < views.Count && k < then.Count; k++)
        {
            if (then[k].Kind != "run") continue;
            Put(views[k].Name, then[k].Name);
            var inputs = Blocks.FunctionOf(_rows, then[k].Name)?.AllInputs ?? [];
            if (!inputs.Select(input => input.Name).SequenceEqual(views[k].Inputs.Select(input => input.Name))) DrawGiven(views[k], then[k], host);
        }
    }

    static void Put(LineEdit? box, string? text)
    {
        if (box is not null && text is not null && box.Text.Trim() != text.Trim()) box.Text = text;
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
            if (action.Kind == "log") Put(item.Text, action.Text);
            foreach (var (name, value) in item.Inputs) Put(value, action.Inputs?.GetValueOrDefault(name));
        }
        foreach (var condition in view.Ands.Where(condition => condition.Group is null))
        {
            IReadOnlyList<BlockCondition> items = row.And;
            foreach (int step in condition.Path.SkipLast(1)) items = items[step].Children;
            Put(condition.Arg, items[condition.Path[^1]].Arg);
            Put(condition.Value, items[condition.Path[^1]].Value);
        }
    }

    void CommitRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var now = ReadRule(at);
        _ruleViews[at].Target.Visible = now.Side == "dealt";
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (Blocks.Serialize([], [now]) == Blocks.Serialize([], [_rules[at]])) return;
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        _rules[at] = now;
        ShowAllRuns();
        Save();
    }

    /// <summary>The code and the row's problems while the row is typed in, before it is kept.</summary>
    void Preview(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var (rows, rules) = With(at, Read(at));
        var code = Blocks.Compile(rows, rules);
        ShowCode(code);
        ShowProblems(at, code.Problems[at]);
        _views[at].Name.PlaceholderText = Blocks.NameOf(rows[at] with { Name = null });
        Badge(at, rows[at], code.Problems[at]);
    }

    void PreviewRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var rules = new List<DamageBlock>(_rules) { [at] = ReadRule(at) };
        var code = Blocks.Compile(_rows, rules);
        ShowCode(code);
        ShowRuleProblems(at, code.Problems[_rows.Count + at]);
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(rules[at] with { Name = null });
        RuleBadge(at, rules[at], code.Problems[_rows.Count + at]);
    }

    void ShowProblems(int at, IReadOnlyList<string> problems)
    {
        if (at >= _views.Count) return;
        var lines = new List<string>(problems);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } flag && _rows.Count > at && _rows[at].When.Kind == "flag" && UnknownFlag(flag) is { } note) lines.Add(note);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } map && _rows.Count > at && _rows[at].When.Kind == "map" && UnknownMap(map) is { } mapNote) lines.Add(mapNote);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } got && _rows.Count > at && _rows[at].When.Kind == "item" && UnknownItem(got) is { } gotNote) lines.Add(gotNote);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } appears && _rows.Count > at && _rows[at].When.Kind is "actor" or "animation" && UnknownActor(appears) is { } appearsNote) lines.Add(appearsNote);
        if (_rows.Count > at)
        {
            if (_rows[at].When.Kind is "hit" or "died" && _views[at].Arg.Text.Trim() is { Length: > 0 } struck && _data.FactsOf(struck) is { } struckFacts
                && PlayedAnimations.NeverHurt(struckFacts, _rows[at].When.Kind, _data.AnimationsOf(struck)) is { } hurtNote) lines.Add(hurtNote);
            if (_rows[at].When.Kind == "animation" && !Blocks.Tests(_rows[at].And).Any(test => test.Subject == "event.animation"))
                lines.Add("Note: with no \"which animation\" condition, this runs at every animation it plays, its waiting too.");
            if (_rows[at].When.Kind is "cutscene" or "moment" && UnknownCutscene(_views[at].Arg.Text) is { } endsNote) lines.Add(endsNote);
            if (_rows[at].When.Kind == "moment")
            {
                var moments = Cutscenes.Moments(_project, _rows[at].When.Arg).Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
                lines.AddRange(Blocks.Tests(_rows[at].And).Where(test => test.Subject == "event.moment" && test.Op == "eq" && test.Value.Trim() is { Length: > 0 } value
                    && Blocks.InputOf(value) is null && !moments.Contains(value)).Select(test => $"Note: no moment {test.Value.Trim()} is on its timeline. Add it in the Cutscenes tab, or pick one from the list.").Distinct());
            }
            lines.AddRange(Blocks.Tests(_rows[at].And).Where(test => test.Subject == "cutscene" && test.Value.Trim() != BlockValues.NoEquipment)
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
        // A name this rule gives a function's input, checked as the box that uses it is.
        for (int k = 0; k < _views[at].Actions.Count && _rows.Count > at && k < _rows[at].Then.Count; k++)
            if (_rows[at].Then[k] is { Kind: "run", Inputs: { } given } run)
                lines.AddRange(Blocks.DoneThrough(run, _rows).Where(action => given.ContainsValue(action.Name)).Select(action => action.Kind switch
                {
                    "give-item" or "take-item" => UnknownItem(action.Name),
                    "equip" => UnknownEquipment(action.Name),
                    "spawn" or "actor" => UnknownActor(action.Name),
                    "cutscene" => UnknownCutscene(action.Name),
                    _ => null,
                }).OfType<string>().Distinct());
        _views[at].Error.Say(lines);
        _views[at].Error.AddThemeColorOverride("font_color", problems.Count > 0 ? ForgeUi.ErrorColor : new Color(1f, 0.85f, 0.45f));
    }

    void ShowRuleProblems(int at, IReadOnlyList<string> problems)
    {
        if (at >= _ruleViews.Count) return;
        _ruleViews[at].Error.Say(problems);
    }

    IEnumerable<(string Name, string Note, bool Dim)> CutsceneNames() => Cutscenes.Names(_project).Select(item => (item.Name, item.Note, false));

    /// <summary>A name none of the mod's cutscenes has: it may still be made, so this is a warning and not an error.</summary>
    string? UnknownCutscene(string name) => name.Trim().Length == 0 || Blocks.InputOf(name) is not null || Cutscenes.Names(_project).Any(item => item.Name == name.Trim()) ? null
        : $"Note: this mod has no cutscene called {name.Trim()}. Make it in the Cutscenes tab, or pick one from the list.";

    /// <summary>A name that is not among the flags found in the dump: typed freely, so this is a warning and not an error.</summary>
    string? UnknownFlag(string name)
    {
        if (!_data.CatalogReady || name.Length == 0 || !FlagHooks.ValidFlag(name)) return null;
        if (_data.Catalog.Flags.Any(flag => flag.Name == name)) return null;
        return $"Note: {name} is not among the flags Forge found names for ({_data.Catalog.Named} of the game's {_data.Catalog.TableTotal}, "
            + "and Longshot's documented ones). It may still be a game flag; a flag the game does not have is refused when the mod starts listening, and the log says so.";
    }

    /// <summary>
    /// A map name the dump has no map for: the game compares the name exactly, so such a rule never runs. A warning, not
    /// an error, since the list comes from the dump and the name is still saved.
    /// </summary>
    string? UnknownMap(string name)
    {
        if (Blocks.InputOf(name) is not null || !_data.MapsReady || _data.Maps.Any(map => map.Name == name)) return null;
        var like = Blocks.MapsLike(name, _data.Maps.Select(map => map.Name));
        return $"Note: the game has no map called {name}, so this rule would never run (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>An actor name the dump has no actor pack for: the game makes nothing of it.</summary>
    string? UnknownActor(string name)
    {
        if (Blocks.InputOf(name) is not null || !_data.MapsReady || _data.ActorNames.Count == 0 || _data.ActorNames.Contains(name)) return null;
        var like = Blocks.NamesLike(name, _data.Actors.Select(actor => actor.Name));
        return $"Note: the game has no actor called {name}, so nothing would appear (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>
    /// The "at" row under a spawn: where it appears (near Link, a point of a map, a placed actor), the side and metres or the
    /// picked point with its Use the selected button, and which way it faces.
    /// </summary>
    void BuildPlace(ForgeCard card, ActionView item, ActionHost host, int index, BlockPlace place, bool joinNext)
    {
        var line = new ForgeRow(ForgeRole.Then, "at") { JoinNext = joinNext, Name = $"Place{index + 1}" };
        int kindAt = Math.Max(0, Array.FindIndex(Blocks.PlaceKinds, entry => entry.Id == place.Kind));
        item.Place = Choice(Blocks.PlaceKinds.Select(entry => entry.Words), kindAt, Blocks.Spawn.Api);
        line.First.AddChild(item.Place);
        if (place.Kind == "link")
        {
            item.Distance = new LineEdit
            {
                Text = place.Distance, PlaceholderText = "metres", CustomMinimumSize = new Vector2(ForgeUi.Px(80), 0),
                TooltipText = "How many metres from Link.",
            };
            item.Side = Choice(Blocks.Sides.Select(entry => entry.Words), Math.Max(0, Array.FindIndex(Blocks.Sides, entry => entry.Id == place.Side)),
                "Which side of Link: the way he faces is his front.");
            line.Second.AddChild(item.Distance);
            line.Second.AddChild(new Label { Text = "metres" });
            line.Second.AddChild(item.Side);
            if (host.Inputs().Any()) FlagSuggest.AttachNames(item.Distance, "InputList", host.Inputs, () => Try(host.Commit));
            item.Distance.TextSubmitted += _ => Try(host.Commit);
            item.Distance.FocusExited += () => Try(host.Commit);
            item.Distance.TextChanged += _ => Try(host.Preview);
            item.Distance.FocusEntered += () => host.Focus();
            item.Side.ItemSelected += _ => Try(host.Commit);
        }
        else
        {
            var picked = new Label
            {
                Name = "Picked", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true,
                Text = place.Map.Trim().Length == 0 ? "nothing picked yet"
                    : (place.Kind == "placement" && place.Label.Length > 0 ? place.Label + " in " : "") + $"{place.Map} ({place.X}, {place.Y}, {place.Z})",
            };
            var use = ForgeUi.Button(ForgeButtonKind.Secondary, "Use the selected", "", place.Kind == "placement"
                ? "Select an actor in a map's Actors scene (the 3D view or the Scene tree), then press this: its point in the game is used."
                : "Select any node in a map's Actors scene (an actor, or a Marker3D you placed), then press this: its point is used.", "UseSelected");
            use.Pressed += () => Try(() => UseSelected(host, index, place.Kind));
            line.Second.AddChild(picked);
            line.Second.AddChild(use);
        }
        item.Facing = Choice(Blocks.Facings.Select(entry => entry.Words), Math.Max(0, Array.FindIndex(Blocks.Facings, entry => entry.Id == place.Facing)),
            "Which way it faces when it appears.");
        item.Facing.ItemSelected += _ => Try(host.Commit);
        line.Second.AddChild(item.Facing);
        card.Body.AddChild(line);
        item.Place.ItemSelected += chosen => Try(() => host.Change(list =>
            [.. list.Select((entry, idx) => idx == index ? entry with { At = (entry.At ?? new BlockPlace()) with { Kind = Blocks.PlaceKinds[(int)chosen].Id } } : entry)]));
        item.Place.FocusEntered += () => host.Focus();
    }

    /// <summary>
    /// Takes a spawn's point from the editor's selection in a map's Actors scene: a placed actor's own point in the game (from
    /// the dump's placement), or for a point any node's position in the scene (the scene's units are the game's metres).
    /// </summary>
    void UseSelected(ActionHost host, int index, string kind)
    {
        var root = EditorInterface.Singleton.GetEditedSceneRoot();
        string? banc = root is null ? null : ActorMaps.Banc(_project, root);
        var node = EditorInterface.Singleton.GetSelection().GetSelectedNodes().OfType<Node3D>().FirstOrDefault();
        if (root is not Node3D scene || banc is null || node is null)
            throw new InvalidOperationException(kind == "placement"
                ? "Open a map's Actors scene and select an actor in it, then press Use the selected."
                : "Open a map's Actors scene and select a node in it (an actor, or a Marker3D you placed), then press Use the selected.");
        string map = Blocks.GameMapName(banc);
        BlockPlace Picked(BlockPlace was)
        {
            if (kind == "placement")
            {
                if (!MapEditDock.IsActor(node) || ActorMaps.Open(_project).Placement(node) is not { } placed)
                    throw new InvalidOperationException($"{node.Name} is not one of the game's placed actors. Select one, or choose at a point of a map.");
                return was with { Map = map, X = Text(placed.X), Y = Text(placed.Y), Z = Text(placed.Z), Label = placed.Gyaml };
            }
            var point = scene.GlobalTransform.AffineInverse() * node.GlobalPosition;
            return was with { Map = map, X = Text(point.X), Y = Text(point.Y), Z = Text(point.Z), Label = node.Name };
        }
        host.Change(list => [.. list.Select((entry, idx) => idx == index ? entry with { At = Picked(entry.At ?? new BlockPlace()) } : entry)]);

        static string Text(double value) => Math.Round(value, 3).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Who can deal a hit, or (<paramref name="what"/>) what can hit: Link, his bombs, his sword at a block, and the enemies. Any
    /// other type can be typed: an enemy's shot has a name of its own.
    /// </summary>
    IEnumerable<(string Name, string Note, bool Dim)> Dealers(bool what, string trigger) =>
    [
        ("Player", what && trigger is not ("blocks" or "link-blocks") ? "Link: a blow or a seed" : "Link", false),
        .. !what ? [] : BlockEvents.HitItems.Where(item => item.Source.Length > 0 || (trigger is "blocks" && item.Name.StartsWith("Weapon_Sword_", StringComparison.Ordinal)))
            .Select(item => (item.Name, item.Note, false)),
        .. _data.Actors.Where(actor => actor.Name.StartsWith("Enemy_", StringComparison.Ordinal)).Select(actor => (actor.Name, actor.Note, false)),
    ];

    /// <summary>Makes a box a searchable list of the game's items.</summary>
    void AttachItems(LineEdit box, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        FlagSuggest.AttachNames(box, "ItemList", () => (first?.Invoke() ?? []).Concat(_data.Items.Select(item => (item.Name, item.Note, false))), () => Try(commit));

    /// <summary>
    /// An item name the dump has no item for: the game compares the name exactly, so such a rule never runs and such a
    /// gift is refused. A warning, not an error, as for maps.
    /// </summary>
    string? UnknownItem(string name)
    {
        if (Blocks.InputOf(name) is not null || !_data.MapsReady || _data.ItemNames.Count == 0 || Blocks.KnownItem(name, (IReadOnlyCollection<string>)_data.ItemNames)) return null;
        var like = Blocks.NamesLike(name, _data.ItemNames);
        return $"Note: the game has no item called {name} (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>Makes a box a searchable list of what Link can wear: a slot's, or every one for the equipment event.</summary>
    void AttachEquipment(LineEdit box, string subject, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        FlagSuggest.AttachNames(box, "EquipmentList", () => (first?.Invoke() ?? []).Concat(BlockValues.EquipmentFor(subject)!.Select(item => (item.Name, item.Note, false))), () => Try(commit));

    /// <summary>Makes a box a searchable list of what an action can put in one of Link's slots.</summary>
    void AttachWearable(LineEdit box, string value, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        FlagSuggest.AttachNames(box, "EquipmentList", () => (first?.Invoke() ?? []).Concat(BlockValues.WearableFor(value).Select(item => (item.Name, item.Note, false))), () => Try(commit));

    /// <summary>A name the game has no equipment for. A note only: a mod's own copy of an item is not in the dump.</summary>
    string? UnknownEquipment(string name)
    {
        if (name.Length == 0 || Blocks.InputOf(name) is not null || name is BlockValues.NoEquipment or BlockValues.NayrusLove || !_data.MapsReady || _data.ActorNames.Count == 0 || _data.ActorNames.Contains(name)) return null;
        var like = Blocks.NamesLike(name, BlockValues.Equipment.Select(item => item.Name));
        return $"Note: the game has nothing called {name} (the name must match exactly, case too; a mod's own copy is not known here)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>The flag names arrived: rows are checked again.</summary>
    void Rewarn()
    {
        var problems = Blocks.AllProblems(_rows, _rules);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowProblems(i, problems[i]);
        for (int t = 0; t < _tuningViews.Count && t < _tunings.Count; t++) ShowTuning(t, _tunings[t]);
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
