using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The load-time changes' cards in the Blocks panel.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class TuningView
    {
        public ForgeCard Panel = null!;
        public LineEdit Actor = null!, Value = null!, Name = null!;
        public OptionButton Property = null!, Weapon = null!, Op = null!;
        public Label Now = null!;
        public ForgeError Error = null!;
        public ForgeButton Up = null!, Down = null!;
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
}
