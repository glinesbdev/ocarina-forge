using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The damage rules' cards in the Blocks panel.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class RuleView
    {
        public ForgeCard Panel = null!;
        public OptionButton Side = null!;
        public LineEdit From = null!, Target = null!, With = null!, Scale = null!, Add = null!, Min = null!, Max = null!, Name = null!;
        public List<ActionView> Actions = [];
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!, AddAction = null!;
    }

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
        FlagSuggest.AttachNames(view.With, "WithList", () => GearNames("hit:with").Concat(BlockEvents.HitThings.Select(item => (item.Name, item.Note, false))), () => Try(() => CommitRule(at)));
        FlagSuggest.AttachNames(view.From, "DealerList", () => Dealers(false, ""), () => Try(() => CommitRule(at)));
        FlagSuggest.AttachNames(view.Target, "TargetList", Fighters,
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
        var more = ForgeUi.Flow("More");
        more.AddChild(view.AddAction);
        view.Panel.Body.AddChild(more);
        view.AddAction.Pressed += () => Try(() => RuleHost(at).Change(list => [.. list, Blocks.NewAction("log", RuleHost(at).Kind)]));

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

    void RuleBadge(int at, DamageBlock rule, IReadOnlyList<string> problems)
    {
        if (at >= _ruleViews.Count) return;
        ShowBadge(_ruleViews[at].Panel.Badge, problems.Count > 0 ? RowBadge.Error : Blocks.BadgeOf(rule), "The scaled damage Link takes was run in a game by the owner: " + Blocks.DamageTaken.Note,
            "Not confirmed in a game yet: " + string.Join(", ", Blocks.Unconfirmed(rule)) + ". " + Blocks.DamageTaken.Note);
    }

    DamageBlock ReadRule(int at)
    {
        var view = _ruleViews[at];
        string name = Blocks.CleanName(view.Name.Text);
        return new DamageBlock(view.Side.Selected == 1 ? "dealt" : "taken", view.Target.Text.Trim(), view.From.Text.Trim(),
            view.Scale.Text.Trim(), view.Add.Text.Trim(), view.Min.Text.Trim(), view.Max.Text.Trim(), name.Length == 0 ? null : name,
            view.With.Text.Trim(), _rules[at].Then is null ? null : ReadActions(view.Actions, _rules[at].AllThen));
    }

    void CommitRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var now = ReadRule(at);
        _ruleViews[at].Target.Visible = now.Side == "dealt";
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(now with { Name = null });
        if (Blocks.Serialize([], [now]) == Blocks.Serialize([], [_rules[at]])) return;
        ShowNewGifts(_rules[at].AllThen, now.AllThen);
        _done.Add(Blocks.Serialize(_rows, _rules, _tunings));
        _undone.Clear();
        _rules[at] = now;
        ShowAllRuns();
        ShowGiftTicks();
        Save();
    }

    void PreviewRule(int at)
    {
        if (_building || at >= _ruleViews.Count || at >= _rules.Count) return;
        var rules = new List<DamageBlock>(_rules) { [at] = ReadRule(at) };
        var code = Blocks.Compile(_rows, rules, BlockProject.Of(_project));
        ShowCode(code);
        ShowRuleProblems(at, code.Problems[_rows.Count + at], rules[at]);
        _ruleViews[at].Name.PlaceholderText = Blocks.NameOf(rules[at] with { Name = null });
        RuleBadge(at, rules[at], code.Problems[_rows.Count + at]);
    }

    void ShowRuleProblems(int at, IReadOnlyList<string> problems, DamageBlock? typed = null)
    {
        if (at >= _ruleViews.Count || at >= _rules.Count) return;
        _ruleViews[at].Error.Say([.. problems, .. new[] { _ruleViews[at].From.Text, _ruleViews[at].Side.Selected == 1 ? _ruleViews[at].Target.Text : "" }
            .Select(UnknownOwn).OfType<string>().Distinct(), .. Blocks.OtherActions(typed ?? _rules[at]) is { } then ? TalkNotes(then).Concat(ScreenNotes(then)).Concat(Blocks.HudNotes(then).Concat(Blocks.GearNotes(then)).Select(note => "Note: " + note)) : []]);
    }
}
