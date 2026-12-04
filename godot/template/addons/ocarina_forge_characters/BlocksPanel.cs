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
        /// <summary>A spawn's place: its kind, side of Link and metres, the picked point, and which way it faces; null otherwise.</summary>
        public OptionButton? Place, Side, Facing;
        public LineEdit? Distance;
        public Label Code = null!;
        public ForgeButton Remove = null!;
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
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
        public ForgeButton AddCondition = null!, AddGroup = null!, AddAction = null!;
        public Label ConditionCode = null!;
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
        _addTuning.Pressed += () => Try(() => ChangeTunings(tunings => tunings.Add(Blocks.NewTuning()), Cards));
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
        _tunings = file.AllTunings;
        _done.Clear();
        _undone.Clear();
        _selected = -1;
        Rebuild();
        ShowCode(Blocks.Compile(_rows, _rules));
        _status.Text = Cards == 0 ? "" : "Edit a sentence where it is read. Every change is saved as you make it.";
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
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) Badge(i, _rows[i]);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) RuleBadge(j, _rules[j]);
        var needed = ModScripts.DetectAll(_project);
        string permission = needed.Count > 0 && ModScripts.Permissions(_project).Intersect(needed).Any() && Cards > 0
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
        _tunings = [];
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
        "spawn" => ("actor type", "The game's name for the actor, such as Enemy_Octorok: pick one from the list (enemies, characters, animals, objects, chests, items, weapons).", "", ""),
        "actor" => ("actor's file", "The actor's file, such as Enemy_Octorok: every one of them that is there when the rule runs changes. "
            + "The list offers only the actors that have what is chosen (a town character has no health), with the value they start with.",
            "amount", "A whole number, in the game's own health points (an Octorok has 1, a Stalfos 18), kept up to the actor's most. "
            + "Set to 0 defeats it (a hit from Link through the game's own damage, so its death and drops play: a trap); an increase or decrease stops at 1."),
        _ => ("", "", "", ""),
    };

    /// <summary>The number box's words for a change of Link: hearts go by quarters, rupees are whole.</summary>
    static (string Hint, string Tip) LinkFields(string property) => property switch
    {
        "rupees" => ("rupees", "A whole number. Rupees stay from 0 to what Link's wallet holds."),
        "magic" => ("magic", "A whole number, in the game's own magic points: a full meter read 480. Magic stays from 0 to his most "
            + "(PlayerStatus.MPMax, 0 before he has magic). It holds only with a Longshot that writes Link's own magic record "
            + "(pull request MagicBeanDev/Longshot#3123): without it the game puts its own magic back on the next frame."),
        _ => ("hearts", "In hearts, by quarters (0.5 is half a heart), never above his most. Set to 0 defeats him with the game's own deadly hit "
            + "(player.kill: his death plays, then a fairy or the game over) on a Longshot that has it; on one without it he is left at a quarter heart. "
            + "An increase or decrease keeps at least a quarter heart, so a block that takes hearts never kills him by surprise."),
    };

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
                line.Second.AddChild(remove);
                view.Ands.Add(new ConditionView { Path = here, Group = group, Subject = group, Op = group, Arg = new LineEdit(), Value = new LineEdit(), Remove = remove });
                BuildConditions(view, at, item.Children, here, depth + 1);
                continue;
            }

            int subjectAt = Math.Max(0, Array.FindIndex(Blocks.Subjects, entry => entry.Id == item.Subject));
            var subject = Blocks.Subjects[subjectAt];
            string[] ops = Blocks.OpsFor(subject.Id);
            var condition = new ConditionView
            {
                Path = here,
                Subject = Choice(Blocks.Subjects.Select(entry => entry.Words), subjectAt, subject.Block.Api),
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
                    PlaceholderText = subject.Id switch { "map" => "map", "age" => "child or adult", "hearts" or "max-hearts" => "hearts", _ => "number" },
                    TooltipText = subject.Id switch
                    {
                        "map" => "The game's name for a map, such as KokiriForest_Child: pick one from the list.",
                        "age" => "child or adult.",
                        "hearts" or "max-hearts" => "In hearts, by quarters (2.5 is two and a half).",
                        "magic" => "In the game's magic points: a full meter read 480.",
                        _ => "A number.",
                    },
                    Visible = Blocks.NeedsNumber(item.Op) || subject.Id is "map" or "age",
                },
                Remove = remove,
            };
            line.First.AddChild(condition.Subject);
            line.Second.AddChild(condition.Arg);
            line.Second.AddChild(condition.Op);
            line.Second.AddChild(condition.Value);
            line.Second.AddChild(condition.Remove);
            view.Ands.Add(condition);
            if (subject.Id == "flag") FlagSuggest.Attach(condition.Arg, () => _data.Catalog, () => Try(() => Commit(at)));
            else if (subject.Id == "item") AttachItems(condition.Arg, at);
            if (subject.Id == "map")
                FlagSuggest.AttachNames(condition.Value, "MapList", () => _data.Maps.Select(map => (map.Name, map.Note, false)), () => Try(() => Commit(at)));
            else if (subject.Id == "age")
                FlagSuggest.AttachNames(condition.Value, "AgeList", () => [("child", "young Link", false), ("adult", "Link seven years later", false)], () => Try(() => Commit(at)));
            // A new subject takes other comparisons and values, and a comparison may or may not take a number: draw again.
            condition.Subject.ItemSelected += chosen => Try(() => ChangeRow(at, r => r with
            {
                And = Blocks.ChangeAt(Read(at).And, here, _ => Blocks.NewTest(Blocks.Subjects[(int)chosen].Id)),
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
            PlaceholderText = row.When.Kind switch { "map" => "any map", "item" => "any item", "actor" => "actor's file", _ => "flag name" },
            TooltipText = row.When.Kind switch
            {
                "map" => "The game's name for a map, with its age, such as KokiriForest_Child: pick one from the list. Empty means every map.",
                "item" => "The game's own name for an item, such as Item_Bomb. Empty means every item.",
                "actor" => "The actor's file, such as Enemy_Octorok: the rule runs as each one appears (the game makes actors away from "
                    + "Link only as he comes near, so a map-loaded rule misses them). Pick one from the list.",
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

        BuildConditions(view, at, row.And, [], 0);
        view.ConditionCode = new Label
        {
            Name = "ConditionCode", Text = Blocks.ConditionLine(row.And), Visible = row.And.Count > 0,
            TooltipText = "The conditions as a line of code: || is or, && is and.", AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        view.ConditionCode.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.6f));
        view.Panel.Body.AddChild(view.ConditionCode);

        for (int k = 0; k < row.Then.Count; k++)
        {
            var action = row.Then[k];
            var line = new ForgeRow(ForgeRole.Then, k == 0 ? "Then" : "Also") { JoinNext = k < row.Then.Count - 1 };
            int actionAt = Math.Max(0, Array.FindIndex(Blocks.ActionKinds, item => item.Kind == action.Kind));
            var (nameHint, nameTip, numberHint, numberTip) = Fields(action.Kind);
            bool link = action.Kind == "link", actor = action.Kind == "actor", world = action.Kind == "world";
            if (link) (numberHint, numberTip) = LinkFields(action.Name);
            var live = BlockProperties.LiveProperties.FirstOrDefault(entry => entry.Id == action.Text) ?? BlockProperties.LiveProperties[0];
            if (actor && live.Id != "health") numberHint = "";
            string[] ops = actor ? live.Ops : world ? ["on", "off"] : Blocks.ChangeOps.Select(entry => entry.Op).ToArray();
            var item = new ActionView
            {
                Kind = Choice(Blocks.ActionKinds.Select(entry => entry.Words), actionAt, Blocks.ActionKinds[actionAt].Block.Api),
                Property = actor
                    ? Choice(BlockProperties.LiveProperties.Select(entry => entry.Words), Math.Max(0, Array.IndexOf(BlockProperties.LiveProperties, live)), live.Note)
                    : world
                        ? Choice(BlockProperties.OfferedWorldStates.Select(entry => entry.Listed),
                            Math.Max(0, Array.FindIndex(BlockProperties.OfferedWorldStates, entry => entry.Id == action.Name)),
                            BlockProperties.World(action.Name)?.Note ?? Blocks.ChangeWorld.Note)
                        : Choice(Blocks.LinkProperties.Select(entry => entry.Words),
                            Math.Max(0, Array.FindIndex(Blocks.LinkProperties, entry => entry.Id == action.Name)), "What of Link to change."),
                Op = Choice(ops.Select(op => actor && live.Id == "shown" ? (op == "on" ? "to shown" : "to hidden") : BlockProperties.OpWords(op)),
                    Math.Max(0, Array.IndexOf(ops, action.Op)), "Set it, or change it from what it is when the rule runs."),
                Code = new Label
                {
                    Text = Blocks.CodeLine(action), Visible = link || actor || world || action.Kind == "spawn", Name = "Code",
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
            item.Property.Visible = item.Op.Visible = link || actor || world;
            line.First.AddChild(item.Kind);
            // "change an actor's [health] of [Enemy_Octorok] [decrease by] [1]": the property, then whose, then how.
            if (actor) line.Second.AddChild(item.Property);
            else
            {
                line.Second.AddChild(item.Property);
                line.Second.AddChild(item.Op);
            }
            line.Second.AddChild(item.Text);
            line.Second.AddChild(item.Name);
            if (actor) line.Second.AddChild(item.Op);
            line.Second.AddChild(item.Number);
            line.Second.AddChild(item.Code);
            line.Second.AddChild(item.Remove);
            view.Panel.Body.AddChild(line);
            view.Actions.Add(item);
            int index = k;
            if (action.Kind == "spawn") BuildPlace(view, item, at, index, action.At ?? new BlockPlace(), k < row.Then.Count - 1);
            // The name box offers what the action takes: the game's flags to set, or its items to give or take.
            if (action.Kind == "set-flag") FlagSuggest.Attach(item.Name, () => _data.Catalog, () => Try(() => Commit(at)));
            else if (action.Kind is "give-item" or "take-item") AttachItems(item.Name, at);
            else if (action.Kind == "spawn")
                FlagSuggest.AttachNames(item.Name, "ActorList", () => _data.Actors.Select(actor => (actor.Name, actor.Note, false)), () => Try(() => Commit(at)));
            else if (actor)
                FlagSuggest.AttachNames(item.Name, "ActorList", () => _data.ActorsWith(live.Id).Select(entry => (entry.Name, entry.Note, false)), () => Try(() => Commit(at)));
            item.Kind.ItemSelected += chosen => Try(() => ChangeRow(at, r =>
                r with { Then = [.. r.Then.Select((entry, idx) => idx == index ? Blocks.NewAction(Blocks.ActionKinds[(int)chosen].Kind) : entry)] }));
            // Hearts and rupees take different numbers, so the box's words change with the property: draw the card again.
            item.Property.ItemSelected += chosen => Try(() => ChangeRow(at, r =>
                r with
                {
                    Then = [.. Read(at).Then.Select((entry, idx) => idx != index ? entry : entry.Kind switch
                    {
                        // Another property takes other changes: its first one, and the amount box only for health.
                        "actor" => entry with { Text = BlockProperties.LiveProperties[(int)chosen].Id, Op = BlockProperties.LiveProperties[(int)chosen].Ops[0] },
                        "world" => entry with { Name = BlockProperties.OfferedWorldStates[(int)chosen].Id },
                        _ => entry with { Name = Blocks.LinkProperties[(int)chosen].Id },
                    })],
                }));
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
        bool full = Blocks.Tests(row.And).Count() >= Blocks.MostConditions;
        view.AddCondition = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a condition", "Add",
            "Also needs something to be true when the rule runs: a flag, the map, Link's age, hearts, rupees, magic, or an item he holds.", "AddCondition");
        view.AddCondition.Disabled = full;
        view.AddGroup = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an either / or", "Add",
            "A group that is true when any one of its conditions is (or, if you choose, when all of them are): (A or B).", "AddGroup");
        view.AddGroup.Disabled = full;
        view.AddAction = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an action", "Add", "Do one more thing when the rule runs.", "AddAction");
        view.AddAction.Disabled = row.Then.Count >= Blocks.MostActions;
        more.AddChild(view.AddCondition);
        more.AddChild(view.AddGroup);
        more.AddChild(view.AddAction);
        view.Panel.Body.AddChild(more);

        view.Error = new ForgeError();
        view.Panel.Body.AddChild(view.Error);

        int index2 = at;
        view.Up.Pressed += () => Try(() => Change((rows, _) => (rows[index2 - 1], rows[index2]) = (rows[index2], rows[index2 - 1]), index2 - 1));
        view.Down.Pressed += () => Try(() => Change((rows, _) => (rows[index2 + 1], rows[index2]) = (rows[index2], rows[index2 + 1]), index2 + 1));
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
        else if (row.When.Kind == "item") AttachItems(view.Arg, at);
        else if (row.When.Kind == "actor")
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
        view.Panel.AddAction(view.Up);
        view.Panel.AddAction(view.Down);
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
    void Badge(int at, BlockRow row)
    {
        if (at >= _views.Count) return;
        ShowBadge(_views[at].Panel.Badge, Blocks.BadgeOf(row), "Seen working in a game run: everything this rule uses was run by the owner.",
            "Not confirmed in a game yet, so it may not work as its words say:\n- " + string.Join("\n- ", Blocks.Unconfirmed(row)));
    }

    void RuleBadge(int at, DamageBlock rule)
    {
        if (at >= _ruleViews.Count) return;
        ShowBadge(_ruleViews[at].Panel.Badge, Blocks.BadgeOf(rule), "The scaled damage Link takes was run in a game by the owner: " + Blocks.DamageTaken.Note,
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
        var then = new List<BlockAction>();
        for (int k = 0; k < view.Actions.Count && k < old.Then.Count; k++)
        {
            var item = view.Actions[k];
            if (old.Then[k].Kind == "spawn")
            {
                var was = old.Then[k].At ?? new BlockPlace();
                then.Add(new BlockAction("spawn", "", item.Name.Text.Trim(), "", "", was with
                {
                    Side = item.Side is { } side ? Blocks.Sides[Math.Clamp(side.Selected, 0, Blocks.Sides.Length - 1)].Id : was.Side,
                    Distance = item.Distance?.Text.Trim() ?? was.Distance,
                    Facing = item.Facing is { } facing ? Blocks.Facings[Math.Clamp(facing.Selected, 0, Blocks.Facings.Length - 1)].Id : was.Facing,
                }));
                continue;
            }
            if (old.Then[k].Kind == "actor")
            {
                var property = BlockProperties.LiveProperties.FirstOrDefault(entry => entry.Id == old.Then[k].Text) ?? BlockProperties.LiveProperties[0];
                then.Add(new BlockAction("actor", property.Id, item.Name.Text.Trim(), item.Number.Text.Trim(),
                    property.Ops[Math.Clamp(item.Op.Selected, 0, property.Ops.Length - 1)]));
                continue;
            }
            if (old.Then[k].Kind == "world")
            {
                then.Add(new BlockAction("world", "", BlockProperties.OfferedWorldStates[Math.Clamp(item.Property.Selected, 0, BlockProperties.OfferedWorldStates.Length - 1)].Id,
                    "", item.Op.Selected == 1 ? "off" : "on"));
                continue;
            }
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
        _views[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        ShowCodeLines(at, now);
        if (Blocks.Serialize([now]) == Blocks.Serialize([_rows[at]])) return;
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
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
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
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
        _views[at].ConditionCode.Text = Blocks.ConditionLine(row.And);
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
        if (_views[at].Arg.Text.Trim() is { Length: > 0 } appears && _rows.Count > at && _rows[at].When.Kind == "actor" && UnknownActor(appears) is { } appearsNote) lines.Add(appearsNote);
        for (int k = 0; k < _views[at].Actions.Count && _rows.Count > at && k < _rows[at].Then.Count; k++)
            if (_rows[at].Then[k].Kind is "give-item" or "take-item" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } item
                && UnknownItem(item) is { } itemNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + itemNote);
            else if (_rows[at].Then[k].Kind == "spawn" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } actor
                && UnknownActor(actor) is { } actorNote)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + actorNote);
            else if (_rows[at].Then[k].Kind == "actor" && _views[at].Actions[k].Name.Text.Trim() is { Length: > 0 } changed
                && _data.FactsOf(changed) is { } facts && BlockProperties.Missing(facts, _rows[at].Then[k].Text) is { } missing)
                lines.Add((_views[at].Actions.Count > 1 ? $"Action {k + 1}: " : "") + "Note: " + missing + " This action changes nothing.");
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

    /// <summary>An actor name the dump has no actor pack for: the game makes nothing of it.</summary>
    string? UnknownActor(string name)
    {
        if (!_data.MapsReady || _data.ActorNames.Count == 0 || _data.ActorNames.Contains(name)) return null;
        var like = Blocks.NamesLike(name, _data.Actors.Select(actor => actor.Name));
        return $"Note: the game has no actor called {name}, so nothing would appear (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>
    /// The "at" row under a spawn: where it appears (near Link, a point of a map, a placed actor), the side and metres or the
    /// picked point with its Use the selected button, and which way it faces.
    /// </summary>
    void BuildPlace(RowView view, ActionView item, int at, int index, BlockPlace place, bool joinNext)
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
            item.Distance.TextSubmitted += _ => Try(() => Commit(at));
            item.Distance.FocusExited += () => Try(() => Commit(at));
            item.Distance.TextChanged += _ => Try(() => Preview(at));
            item.Distance.FocusEntered += () => Select(at);
            item.Side.ItemSelected += _ => Try(() => Commit(at));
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
            use.Pressed += () => Try(() => UseSelected(at, index, place.Kind));
            line.Second.AddChild(picked);
            line.Second.AddChild(use);
        }
        item.Facing = Choice(Blocks.Facings.Select(entry => entry.Words), Math.Max(0, Array.FindIndex(Blocks.Facings, entry => entry.Id == place.Facing)),
            "Which way it faces when it appears.");
        item.Facing.ItemSelected += _ => Try(() => Commit(at));
        line.Second.AddChild(item.Facing);
        view.Panel.Body.AddChild(line);
        item.Place.ItemSelected += chosen => Try(() => ChangeRow(at, r => r with
        {
            Then = [.. Read(at).Then.Select((entry, idx) => idx == index ? entry with { At = (entry.At ?? new BlockPlace()) with { Kind = Blocks.PlaceKinds[(int)chosen].Id } } : entry)],
        }));
        item.Place.FocusEntered += () => Select(at);
    }

    /// <summary>
    /// Takes a spawn's point from the editor's selection in a map's Actors scene: a placed actor's own point in the game (from
    /// the dump's placement), or for a point any node's position in the scene (the scene's units are the game's metres).
    /// </summary>
    void UseSelected(int at, int index, string kind)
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
        ChangeRow(at, r => r with { Then = [.. Read(at).Then.Select((entry, idx) => idx == index ? entry with { At = Picked(entry.At ?? new BlockPlace()) } : entry)] });

        static string Text(double value) => Math.Round(value, 3).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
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
