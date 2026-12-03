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
        public OptionButton Kind = null!, Property = null!, Op = null!;
        public LineEdit Text = null!, Name = null!, Number = null!;
        public Label Code = null!;
        public ForgeButton Remove = null!;
    }

    sealed class ConditionView
    {
        public LineEdit Flag = null!, Value = null!;
        public OptionButton Op = null!;
        public ForgeButton Remove = null!;
    }

    sealed class RowView
    {
        public ForgeCard Panel = null!;
        public OptionButton Trigger = null!, Op = null!;
        public LineEdit Arg = null!, Value = null!, Name = null!;
        public List<ConditionView> Ands = [];
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
        public ForgeButton AddCondition = null!, AddAction = null!;
        public bool HasIf;
    }

    sealed class RuleView
    {
        public ForgeCard Panel = null!;
        public OptionButton Side = null!;
        public LineEdit From = null!, Target = null!, Scale = null!, Add = null!, Min = null!, Max = null!, Name = null!;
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
    List<DamageBlock> _rules = [];
    readonly List<RowView> _views = [];
    readonly List<RuleView> _ruleViews = [];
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
        left.Tools.AddChild(_addRule);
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
        VisibilityChanged += () => { if (IsVisibleInTree()) Rewarn(); };
        AddChild(left);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddChild(ForgeUi.Hint("The code these blocks make (src/blocks-main.generated.ts)", wrap: false));
        right.AddChild(_code);
        AddChild(right);

        _add.Pressed += () => Try(() => Change((rows, _) => rows.Add(Blocks.NewRow()), _rows.Count));
        _addRule.Pressed += () => Try(() => Change((_, rules) => rules.Add(Blocks.NewRule()), _rows.Count + _rules.Count));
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
        var file = Blocks.Read(project);
        _rows = file.Rows;
        _rules = file.AllRules;
        _done.Clear();
        _undone.Clear();
        _selected = -1;
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules));
        _status.Text = _rows.Count + _rules.Count == 0 ? "" : "Edit a sentence where it is read. Every change is saved as you make it.";
    });

    /// <summary>Adds a row that listens to a flag, for the Character tab's "React with a block".</summary>
    public void AddFlag(string flag) => Try(() =>
    {
        var row = Blocks.NewRow(flag);
        Change((rows, _) => rows.Add(row), _rows.Count);
    });

    // ---- changing the rows ----

    /// <summary>Makes a change to the rows and rules, keeps it for undo, saves, and draws the list again.</summary>
    void Change(Action<List<BlockRow>, List<DamageBlock>> make, int select)
    {
        _done.Add(Blocks.Serialize(_rows, _rules));
        _undone.Clear();
        var rows = new List<BlockRow>(_rows);
        var rules = new List<DamageBlock>(_rules);
        make(rows, rules);
        _rows = rows;
        _rules = rules;
        _selected = Math.Min(select, _rows.Count + _rules.Count - 1);
        Save();
        Rebuild();
    }

    /// <summary>Changes one row (a structural change: its kind of trigger, an action added or taken away).</summary>
    void ChangeRow(int at, Func<BlockRow, BlockRow> make) => Change((rows, _) => rows[at] = make(rows[at]), at);

    void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;
        to.Add(Blocks.Serialize(_rows, _rules));
        (_rows, _rules) = Blocks.DeserializeAll(from[^1]);
        from.RemoveAt(from.Count - 1);
        _selected = Math.Min(_selected, _rows.Count + _rules.Count - 1);
        Save();
        Rebuild();
    }

    void Save()
    {
        var sync = Blocks.Save(_project, _rows, _rules);
        ShowCode(sync.Code);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowProblems(i, sync.Code.Problems[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowRuleProblems(j, sync.Code.Problems[_rows.Count + j]);
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) Badge(i, _rows[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) RuleBadge(j, _rules[j]);
        var needed = ModScripts.DetectAll(_project);
        string permission = needed.Count > 0 && ModScripts.Permissions(_project).Intersect(needed).Any() && _rows.Count + _rules.Count > 0
            ? "\nIt asks the player to allow: " + string.Join(", ", needed.Where(item => !item.EndsWith(".read", StringComparison.Ordinal) || item == "state.read"))
              + " (the game asks once)." : "";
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
        _rules = [];
        _done.Clear();
        _undone.Clear();
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules));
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
        _ruleViews.Clear();
        _list.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        if (_rows.Count + _rules.Count == 0) _list.AddChild(_empty);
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
        var problems = Blocks.Compile(_rows, _rules).Problems;
        for (int i = 0; i < _views.Count; i++) ShowProblems(i, problems[i]);
        for (int j = 0; j < _ruleViews.Count; j++) ShowRuleProblems(j, problems[_rows.Count + j]);
        for (int i = 0; i < _views.Count; i++) Badge(i, _rows[i]);
        for (int j = 0; j < _ruleViews.Count; j++) RuleBadge(j, _rules[j]);
        _building = false;
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        Highlight();
    }

    /// <summary>The words a field shows for a kind of action: its placeholder and tooltip.</summary>
    static (string Name, string NameTip, string Number, string NumberTip) Fields(string kind) => kind switch
    {
        "set-flag" => ("flag to set", "The game's name for the flag, or one of your mod's own. Only a switch or a counter can be written.", "value", "1 turns a switch on, 0 off; a counter takes any whole number."),
        "give-item" => ("item", "The game's own name for the item, such as Item_Bomb.", "how many", "1 to 999."),
        "take-item" => ("item", "The game's own name for the item, such as Item_Bomb.", "how many", "1 to 999."),
        "spawn" => ("actor type", "The game's name for the actor, such as Enemy_Octorok.", "metres away", "How far from Link, along the map's x axis (a minus goes the other way)."),
        _ => ("", "", "", ""),
    };

    /// <summary>The number box's words for a change of Link: hearts go by quarters, rupees are whole.</summary>
    static (string Hint, string Tip) LinkFields(string property) => property switch
    {
        "rupees" => ("rupees", "A whole number. Rupees stay from 0 to what Link's wallet holds."),
        "magic" => ("magic", "A whole number, in the game's own magic points. Magic stays from 0 to his most (PlayerStatus.MPMax, 0 before "
            + "he has magic). Not run in a game yet: the game's PlayerStatus.MP flag is written."),
        _ => ("hearts", "In hearts, by quarters (0.5 is half a heart). Link keeps at least a quarter heart and never goes above his most."),
    };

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
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
        view.Panel.AddAction(delete);

        var when = new ForgeRow(ForgeRole.When, "When") { JoinNext = true };
        int kindAt = Math.Max(0, Array.FindIndex(Blocks.TriggerKinds, item => item.Kind == row.When.Kind));
        view.Trigger = Choice(Blocks.TriggerKinds.Select(item => item.Words), kindAt, Blocks.TriggerKinds[kindAt].Block.Api);
        when.First.AddChild(view.Trigger);
        view.Arg = new LineEdit
        {
            Text = row.When.Arg, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            PlaceholderText = row.When.Kind switch { "map" => "any map", "item" => "any item", _ => "flag name" },
            TooltipText = row.When.Kind switch
            {
                "map" => "The game's name for a map, with its age, such as KokiriForest_Child: pick one from the list. Empty means every map.",
                "item" => "The game's own name for an item, such as Item_Bomb. Empty means every item.",
                _ => "The game's name for the flag, such as Shop_SelectItemIndex or PlayerStatus.Life.",
            },
        };
        when.Second.AddChild(view.Arg);
        view.Panel.Body.AddChild(when);

        if (view.HasIf)
        {
            var iff = new ForgeRow(ForgeRole.If, "If") { JoinNext = true };
            var subject = Choice(Blocks.Conditions.Select(item => "the new value"), 0, Blocks.NewValue.Api);
            iff.First.AddChild(subject);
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

        for (int k = 0; k < row.And.Count; k++)
        {
            var and = row.And[k];
            var line = new ForgeRow(ForgeRole.If, "And") { JoinNext = true };
            line.First.AddChild(Choice(Blocks.Conditions.Select(item => "a flag"), 0, Blocks.FlagIs.Api));
            var condition = new ConditionView
            {
                Flag = new LineEdit
                {
                    Text = and.Flag, PlaceholderText = "flag", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    TooltipText = "A flag to read when the rule runs. A flag the game does not have reads as 0.",
                },
                Op = Choice(Blocks.Ops.Skip(1).Select(item => item.Words), Math.Max(0, Array.FindIndex(Blocks.Ops.Skip(1).ToArray(), item => item.Op == and.Op)), Blocks.FlagIs.Api),
                Value = new LineEdit { Text = and.Value, CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0), PlaceholderText = "number" },
                Remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this condition away", "RemoveCondition"),
            };
            line.Second.AddChild(condition.Flag);
            line.Second.AddChild(condition.Op);
            line.Second.AddChild(condition.Value);
            line.Second.AddChild(condition.Remove);
            view.Panel.Body.AddChild(line);
            view.Ands.Add(condition);
            int condAt = k;
            FlagSuggest.Attach(condition.Flag, () => _data.Catalog, () => Try(() => Commit(at)));
            condition.Remove.Pressed += () => Try(() => ChangeRow(at, r => r with { And = [.. r.And.Where((_, idx) => idx != condAt)] }));
            foreach (var edit in new[] { condition.Flag, condition.Value })
            {
                edit.TextSubmitted += _ => Try(() => Commit(at));
                edit.FocusExited += () => Try(() => Commit(at));
                edit.TextChanged += _ => Try(() => Preview(at));
                edit.FocusEntered += () => Select(at);
            }
            condition.Value.Visible = Blocks.NeedsNumber(and.Op);
            condition.Op.ItemSelected += _ => Try(() => Commit(at));
            condition.Op.FocusEntered += () => Select(at);
        }

        for (int k = 0; k < row.Then.Count; k++)
        {
            var action = row.Then[k];
            var line = new ForgeRow(ForgeRole.Then, k == 0 ? "Then" : "Also") { JoinNext = k < row.Then.Count - 1 };
            int actionAt = Math.Max(0, Array.FindIndex(Blocks.ActionKinds, item => item.Kind == action.Kind));
            var (nameHint, nameTip, numberHint, numberTip) = Fields(action.Kind);
            bool link = action.Kind == "link";
            if (link) (numberHint, numberTip) = LinkFields(action.Name);
            var item = new ActionView
            {
                Kind = Choice(Blocks.ActionKinds.Select(entry => entry.Words), actionAt, Blocks.ActionKinds[actionAt].Block.Api),
                Property = Choice(Blocks.LinkProperties.Select(entry => entry.Words),
                    Math.Max(0, Array.FindIndex(Blocks.LinkProperties, entry => entry.Id == action.Name)), "What of Link to change."),
                Op = Choice(Blocks.ChangeOps.Select(entry => entry.Words),
                    Math.Max(0, Array.FindIndex(Blocks.ChangeOps, entry => entry.Op == action.Op)), "Set it, or change it from what it is when the rule runs."),
                Code = new Label
                {
                    Text = Blocks.CodeLine(action), Visible = link, Name = "Code",
                    TooltipText = "The action as a line of code.",
                },
                Text = new LineEdit
                {
                    Text = action.Text, PlaceholderText = "what the line says", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    TooltipText = "The holes are filled in: " + string.Join(", ", Blocks.HolesOf(row.When.Kind).Select(hole => "{" + hole + "}")) + ".",
                    Visible = action.Kind == "log",
                },
                Name = new LineEdit
                {
                    Text = action.Name, PlaceholderText = nameHint, TooltipText = nameTip, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    Visible = nameHint.Length > 0,
                },
                Number = new LineEdit
                {
                    Text = action.Number, PlaceholderText = numberHint, TooltipText = numberTip,
                    CustomMinimumSize = new Vector2(ForgeUi.Px(110), 0), Visible = numberHint.Length > 0,
                },
                Remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this away", "RemoveAction"),
            };
            item.Property.Visible = item.Op.Visible = link;
            line.First.AddChild(item.Kind);
            line.Second.AddChild(item.Property);
            line.Second.AddChild(item.Op);
            line.Second.AddChild(item.Text);
            line.Second.AddChild(item.Name);
            line.Second.AddChild(item.Number);
            line.Second.AddChild(item.Code);
            line.Second.AddChild(item.Remove);
            view.Panel.Body.AddChild(line);
            view.Actions.Add(item);
            int index = k;
            // The name box offers what the action takes: the game's flags to set, or its items to give or take.
            if (action.Kind == "set-flag") FlagSuggest.Attach(item.Name, () => _data.Catalog, () => Try(() => Commit(at)));
            else if (action.Kind is "give-item" or "take-item") AttachItems(item.Name, at);
            item.Kind.ItemSelected += chosen => Try(() => ChangeRow(at, r =>
                r with { Then = [.. r.Then.Select((entry, idx) => idx == index ? Blocks.NewAction(Blocks.ActionKinds[(int)chosen].Kind) : entry)] }));
            // Hearts and rupees take different numbers, so the box's words change with the property: draw the card again.
            item.Property.ItemSelected += chosen => Try(() => ChangeRow(at, r =>
                r with { Then = [.. Read(at).Then.Select((entry, idx) => idx == index ? entry with { Name = Blocks.LinkProperties[(int)chosen].Id } : entry)] }));
            item.Op.ItemSelected += _ => Try(() => Commit(at));
            item.Op.FocusEntered += () => Select(at);
            item.Property.FocusEntered += () => Select(at);
            item.Remove.Pressed += () => Try(() => ChangeRow(at, r => r with { Then = [.. r.Then.Where((_, idx) => idx != index)] }));
            foreach (var edit in new[] { item.Text, item.Name, item.Number })
            {
                edit.TextSubmitted += _ => Try(() => Commit(at));
                edit.FocusExited += () => Try(() => Commit(at));
                edit.TextChanged += _ => Try(() => Preview(at));
                edit.FocusEntered += () => Select(at);
            }
        }

        var more = new HBoxContainer { Name = "More" };
        more.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        view.AddCondition = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a condition", "Add", "Also needs a flag to be more than, less than or equal to a number.", "AddCondition");
        view.AddCondition.Disabled = row.And.Count >= Blocks.MostConditions;
        view.AddAction = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an action", "Add", "Do one more thing when the rule runs.", "AddAction");
        view.AddAction.Disabled = row.Then.Count >= Blocks.MostActions;
        more.AddChild(view.AddCondition);
        more.AddChild(view.AddAction);
        view.Panel.Body.AddChild(more);

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index2 = at;
        view.Up.Pressed += () => Try(() => Change((rows, _) => (rows[index2 - 1], rows[index2]) = (rows[index2], rows[index2 - 1]), index2 - 1));
        view.Down.Pressed += () => Try(() => Change((rows, _) => (rows[index2 + 1], rows[index2]) = (rows[index2], rows[index2 + 1]), index2 + 1));
        delete.Pressed += () => Try(() => Change((rows, _) => rows.RemoveAt(index2), index2));
        view.Trigger.ItemSelected += chosen => Try(() => ChangeRow(at, r => Blocks.WithTrigger(r with { When = r.When with { Arg = "" } }, Blocks.TriggerKinds[(int)chosen].Kind)));
        view.AddCondition.Pressed += () => Try(() => ChangeRow(at, r => r with { And = [.. r.And, new FlagCondition("", "eq", "1")] }));
        view.AddAction.Pressed += () => Try(() => ChangeRow(at, r => r with { Then = [.. r.Then, Blocks.NewAction("log")] }));
        // What the box offers follows the trigger: the game's flags, its maps, or its items.
        if (row.When.Kind == "flag") FlagSuggest.Attach(view.Arg, () => _data.Catalog, () => Try(() => Commit(at)));
        else if (row.When.Kind == "map")
            FlagSuggest.AttachNames(view.Arg, "MapList", () => _data.Maps.Select(map => (map.Name, map.Note, false)), () => Try(() => Commit(at)));
        else if (row.When.Kind == "item") AttachItems(view.Arg, at);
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
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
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
        always.Second.AddChild(view.From);
        always.Second.AddChild(view.Target);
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

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index = at;
        view.Up.Pressed += () => Try(() => Change((_, rules) => (rules[index - 1], rules[index]) = (rules[index], rules[index - 1]), combined - 1));
        view.Down.Pressed += () => Try(() => Change((_, rules) => (rules[index + 1], rules[index]) = (rules[index], rules[index + 1]), combined + 1));
        delete.Pressed += () => Try(() => Change((_, rules) => rules.RemoveAt(index), combined));
        foreach (var edit in new[] { view.From, view.Target, view.Scale, view.Add, view.Min, view.Max, view.Name })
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

    /// <summary>The badge of a row: Proven, Documented, Preview or an error, with the words of the API under its tooltip.</summary>
    void Badge(int at, BlockRow row)
    {
        if (at >= _views.Count) return;
        ShowBadge(_views[at].Panel.Badge, Blocks.BadgeOf(row), "Seen working in a game run: the blocks of this rule were run by the owner.",
            "In Longshot's docs, not run by us yet: at least one block of this rule is only documented.");
    }

    void RuleBadge(int at, DamageBlock rule)
    {
        if (at >= _ruleViews.Count) return;
        ShowBadge(_ruleViews[at].Panel.Badge, Blocks.BadgeOf(rule), "The scaled damage Link takes was run in a game by the owner: " + Blocks.DamageTaken.Note,
            "In Longshot's docs, not run by us yet: " + Blocks.DamageTaken.Note);
    }

    static void ShowBadge(ForgeBadge badge, RowBadge kind, string proven, string documented)
    {
        switch (kind)
        {
            case RowBadge.Proven: badge.Set(ForgeStatus.Proven, "Proven", proven); break;
            case RowBadge.Documented: badge.Set(ForgeStatus.Documented, "Documented", documented); break;
            case RowBadge.Preview: badge.Set(ForgeStatus.Preview, "Preview", "Longshot marks a block of this rule Preview, so it may change."); break;
            default: badge.Set(ForgeStatus.Error, "Not complete", "This rule is left out of the code until its problems are fixed."); break;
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
        var old = _rows[at];
        string kind = Blocks.TriggerKinds[Math.Clamp(view.Trigger.Selected, 0, Blocks.TriggerKinds.Length - 1)].Kind;
        string op = view.HasIf ? Blocks.Ops[Math.Clamp(view.Op.Selected, 0, Blocks.Ops.Length - 1)].Op : old.If.Op;
        string value = view.HasIf ? view.Value.Text.Trim() : old.If.Value;
        var ands = new List<FlagCondition>();
        for (int k = 0; k < view.Ands.Count; k++)
        {
            var and = view.Ands[k];
            ands.Add(new FlagCondition(and.Flag.Text.Trim(), Blocks.Ops[1 + Math.Clamp(and.Op.Selected, 0, Blocks.Ops.Length - 2)].Op, and.Value.Text.Trim()));
        }
        var then = new List<BlockAction>();
        for (int k = 0; k < view.Actions.Count && k < old.Then.Count; k++)
        {
            var item = view.Actions[k];
            then.Add(old.Then[k].Kind == "link"
                ? new BlockAction("link", "", Blocks.LinkProperties[Math.Clamp(item.Property.Selected, 0, Blocks.LinkProperties.Length - 1)].Id,
                    item.Number.Text.Trim(), Blocks.ChangeOps[Math.Clamp(item.Op.Selected, 0, Blocks.ChangeOps.Length - 1)].Op)
                : new BlockAction(old.Then[k].Kind, item.Text.Text, item.Name.Text.Trim(), item.Number.Text.Trim()));
        }
        string name = Blocks.CleanName(view.Name.Text);
        return new BlockRow(new BlockTrigger(kind, view.Arg.Text.Trim()), new ValueCondition(op, value), ands, then, name.Length == 0 ? null : name);
    }

    DamageBlock ReadRule(int at)
    {
        var view = _ruleViews[at];
        string name = Blocks.CleanName(view.Name.Text);
        return new DamageBlock(view.Side.Selected == 1 ? "dealt" : "taken", view.Target.Text.Trim(), view.From.Text.Trim(),
            view.Scale.Text.Trim(), view.Add.Text.Trim(), view.Min.Text.Trim(), view.Max.Text.Trim(), name.Length == 0 ? null : name);
    }

    /// <summary>A field was finished: the row is kept (with an undo step) and saved.</summary>
    void Commit(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var now = Read(at);
        _views[at].Value.Visible = _views[at].HasIf && Blocks.NeedsNumber(now.If.Op);
        for (int k = 0; k < _views[at].Ands.Count && k < now.And.Count; k++) _views[at].Ands[k].Value.Visible = Blocks.NeedsNumber(now.And[k].Op);
        _views[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        ShowCodeLines(at, now);
        if (Blocks.Serialize([now]) == Blocks.Serialize([_rows[at]])) return;
        _done.Add(Blocks.Serialize(_rows, _rules));
        _undone.Clear();
        _rows[at] = now;
        Save();
    }

    void CommitRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var now = ReadRule(at);
        _ruleViews[at].Target.Visible = now.Side == "dealt";
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (now == _rules[at]) return;
        _done.Add(Blocks.Serialize(_rows, _rules));
        _undone.Clear();
        _rules[at] = now;
        Save();
    }

    /// <summary>The code and the row's problems while the row is typed in, before it is kept.</summary>
    void Preview(int at)
    {
        if (_building || at >= _views.Count || at >= _rows.Count) return;
        var rows = new List<BlockRow>(_rows) { [at] = Read(at) };
        var code = Blocks.Compile(rows, _rules);
        ShowCode(code);
        ShowProblems(at, code.Problems[at]);
        _views[at].Name.PlaceholderText = Blocks.NameOf(rows[at] with { Name = null });
        ShowCodeLines(at, rows[at]);
        Badge(at, rows[at]);
    }

    /// <summary>The line of code each property change shows, such as <c>Link.hearts -= 0.5</c>.</summary>
    void ShowCodeLines(int at, BlockRow row)
    {
        for (int k = 0; k < _views[at].Actions.Count && k < row.Then.Count; k++)
            _views[at].Actions[k].Code.Text = Blocks.CodeLine(row.Then[k]);
    }

    void PreviewRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var rules = new List<DamageBlock>(_rules) { [at] = ReadRule(at) };
        var code = Blocks.Compile(_rows, rules);
        ShowCode(code);
        ShowRuleProblems(at, code.Problems[_rows.Count + at]);
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(rules[at] with { Name = null });
        RuleBadge(at, rules[at]);
    }

    void ShowProblems(int at, IReadOnlyList<string> problems)
    {
        if (at >= _views.Count) return;
        var lines = new List<string>(problems);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } flag && _rows.Count > at && _rows[at].When.Kind == "flag" && UnknownFlag(flag) is { } note) lines.Add(note);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } map && _rows.Count > at && _rows[at].When.Kind == "map" && UnknownMap(map) is { } mapNote) lines.Add(mapNote);
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } got && _rows.Count > at && _rows[at].When.Kind == "item" && UnknownItem(got) is { } gotNote) lines.Add(gotNote);
        for (int k = 0; k < _views[at].Actions.Count && _rows.Count > at && k < _rows[at].Then.Count; k++)
            if (_rows[at].Then[k].Kind is "give-item" or "take-item" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } item
                && UnknownItem(item) is { } itemNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + itemNote);
        _views[at].Error.Say(lines);
        _views[at].Error.AddThemeColorOverride("font_color", problems.Count > 0 ? ForgeUi.ErrorColor : new Color(1f, 0.85f, 0.45f));
    }

    void ShowRuleProblems(int at, IReadOnlyList<string> problems)
    {
        if (at >= _ruleViews.Count) return;
        _ruleViews[at].Error.Say(problems);
    }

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
        if (!_data.MapsReady || _data.Maps.Any(map => map.Name == name)) return null;
        var like = Blocks.MapsLike(name, _data.Maps.Select(map => map.Name));
        return $"Note: the game has no map called {name}, so this rule would never run (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>Makes a box a searchable list of the game's items.</summary>
    void AttachItems(LineEdit box, int at) =>
        FlagSuggest.AttachNames(box, "ItemList", () => _data.Items.Select(item => (item.Name, item.Note, false)), () => Try(() => Commit(at)));

    /// <summary>
    /// An item name the dump has no item for: the game compares the name exactly, so such a rule never runs and such a
    /// gift is refused. A warning, not an error, as for maps.
    /// </summary>
    string? UnknownItem(string name)
    {
        if (!_data.MapsReady || _data.ItemNames.Count == 0 || Blocks.KnownItem(name, (IReadOnlyCollection<string>)_data.ItemNames)) return null;
        var like = Blocks.NamesLike(name, _data.ItemNames);
        return $"Note: the game has no item called {name} (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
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
    }
}
