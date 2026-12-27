using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Changing a conversation in the Forge tab: a "+" before each step of the game's adds a line, and the changes at a
/// step show above it as blue cards. They are saved in <c>mod/flows/&lt;flow&gt;.edit.json</c> as they are made.
/// </summary>
public partial class DialogWorkspace
{
    static Color Blue => ForgeUi.Accent;

    readonly Godot.Button _undo = ForgeUi.Button(ForgeButtonKind.Secondary, "Undo", "UndoRedo", "", "Undo");
    readonly Godot.Button _redo = ForgeUi.Button(ForgeButtonKind.Secondary, "Redo", "Redo", "", "Redo");
    readonly VBoxContainer _editor = new() { Visible = false };
    readonly OptionButton _when = new();
    readonly OptionButton _flagPick = new() { Visible = false, FitToLongestItem = false, ClipText = true };
    readonly TextEdit _say = new()
    {
        CustomMinimumSize = new Vector2(0, 130), WrapMode = TextEdit.LineWrappingMode.None,
        PlaceholderText = "What the character says.\nBreak lines yourself; a blank line starts a new box.",
        TooltipText = "The game's boxes hold up to 3 lines. A brace is written twice: {{ or }}.",
    };
    readonly Godot.Button _alsoSet = new()
    {
        Name = "AlsoSet", Text = "Also set a flag", TooltipText = "Switches a flag on or off after this line.",
    };
    /// <summary>The change of a line whose flags the fields were opened for.</summary>
    (string Step, int Index)? _setsFor;
    readonly Label _lineLabel = new() { Text = "Line" };
    readonly Label _size = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0) };
    readonly OptionButton _then = new();
    readonly VBoxContainer _lineGroup = new(), _setGroup = new();
    readonly ItemList _setList = new() { CustomMinimumSize = new Vector2(0, 70), SelectMode = ItemList.SelectModeEnum.Single };
    readonly OptionButton _setPick = new() { FitToLongestItem = false, ClipText = true };
    readonly LineEdit _setName = new() { PlaceholderText = "Search your flags and the game's" };
    readonly LineEdit _whenName = new() { Visible = false, PlaceholderText = "Or search every on/off flag of the game" };
    readonly OptionButton _setValue = new();
    readonly Godot.Button _setAdd = new() { Text = "Set this flag" };
    readonly Godot.Button _setRemove = new() { Text = "Remove selected" };
    readonly Godot.Button _up = new() { Text = "Move up" };
    readonly Godot.Button _down = new() { Text = "Move down" };
    readonly Godot.Button _remove = new() { Text = "Remove" };

    readonly VBoxContainer _gameFlagGroup = new() { Visible = false };
    readonly Label _gameFlagNote = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0) };
    readonly Godot.Button _gameFlagChange = new() { Text = "Change what it sets" };

    /// <summary>The changes the project has at each step of the open conversation.</summary>
    ConversationEdit? _edit;
    /// <summary>The blue card drawn for each change, with the step it is at and its place among that step's.</summary>
    readonly Dictionary<PanelContainer, (string Step, int Index)> _changePanels = [];
    /// <summary>The cards of changes that only set a flag.</summary>
    readonly HashSet<PanelContainer> _greens = [];
    (string Step, int Index)? _chosen;
    PanelContainer? _chosenPanel;
    /// <summary>True while the fields are filled in, so that filling them is not taken for a change.</summary>
    bool _loading;
    readonly List<Edited> _done = [], _undone = [];
    /// <summary>The files of the conversations shown here, as each was last read or written.</summary>
    readonly Dictionary<string, OpenCopy> _files = new(StringComparer.Ordinal);

    sealed record Edited(string Flow, string Step, string Before, string After);

    void BuildEditing(HFlowContainer bar, VBoxContainer right)
    {
        AddToGroup(ModFileWatch.Group);
        _undo.Disabled = _redo.Disabled = true;
        bar.AddChild(_undo);
        bar.AddChild(_redo);
        _undo.Pressed += () => Try(() => Step(_done, _undone, undo: true));
        _redo.Pressed += () => Try(() => Step(_undone, _done, undo: false));

        _editor.AddChild(new HSeparator());
        _editor.AddChild(new Label { Text = "Your change" });
        _editor.AddChild(new Label { Text = "When" });
        _when.AddItem("Always");
        _when.AddItem("While a flag is on");
        _when.AddItem("While a flag is off");
        _editor.AddChild(_when);
        _editor.AddChild(_flagPick);
        _editor.AddChild(_whenName);
        _lineGroup.AddChild(_lineLabel);
        _lineGroup.AddChild(_say);
        _lineGroup.AddChild(_size);
        _lineGroup.AddChild(_alsoSet);
        _editor.AddChild(_lineGroup);
        _setGroup.AddChild(new Label { Text = "Sets these flags" });
        _setGroup.AddChild(_setList);
        _setGroup.AddChild(_setRemove);
        _setGroup.AddChild(_setPick);
        _setGroup.AddChild(_setName);
        _setValue.AddItem("on");
        _setValue.AddItem("off");
        _setGroup.AddChild(_setValue);
        _setGroup.AddChild(_setAdd);
        _editor.AddChild(_setGroup);
        _editor.AddChild(new Label { Text = "After it" });
        _then.AddItem("The game's step runs");
        _then.AddItem("The conversation ends");
        _then.AddItem("In place of the game's step");
        _editor.AddChild(_then);
        var row = new HBoxContainer();
        row.AddChild(_up);
        row.AddChild(_down);
        _editor.AddChild(row);
        _editor.AddChild(_remove);
        right.AddChild(_editor);

        _gameFlagGroup.AddChild(new HSeparator());
        _gameFlagGroup.AddChild(new Label { Text = "Change this flag" });
        _gameFlagGroup.AddChild(_gameFlagNote);
        _gameFlagGroup.AddChild(_gameFlagChange);
        right.AddChild(_gameFlagGroup);
        _gameFlagChange.Pressed += () => Try(ChangeGameFlag);

        _when.ItemSelected += _ => Try(CommitEditor);
        _flagPick.ItemSelected += _ => Try(CommitEditor);
        FlagSuggest.Attach(_setName, () => GameFlagNames.Bools(_project, quests: false), () => { });
        FlagSuggest.Attach(_whenName, () => GameFlagNames.Bools(_project), () => Try(PickWhenFlag));
        _whenName.TextSubmitted += _ => Try(PickWhenFlag);
        _then.ItemSelected += _ => Try(CommitEditor);
        _say.TextChanged += ShowSize;
        // A line is kept when the cursor leaves it, which is also what happens when another card is clicked.
        _say.FocusExited += () => Try(CommitEditor);
        _setPick.ItemSelected += index => _setName.Text = _setPick.GetItemText((int)index);
        _alsoSet.Pressed += () =>
        {
            _setsFor = _chosen;
            _setGroup.Visible = true;
            _alsoSet.Visible = false;
        };
        _setAdd.Pressed += () => Try(AddSet);
        _setRemove.Pressed += () => Try(RemoveSet);
        _up.Pressed += () => Try(() => Reorder(-1));
        _down.Pressed += () => Try(() => Reorder(1));
        _remove.Pressed += () => Try(Delete);
    }

    bool CanChange(DialogCard card) => _flow is { CannotChange: null } && !_result.ButtonPressed
        && card.Step >= 0 && card.Kind is not (CardKind.Goto or CardKind.Folded or CardKind.End or CardKind.Join);

    /// <summary>The "+" and the changes above a game step.</summary>
    void AddEditing(VBoxContainer box, DialogCard card)
    {
        if (!CanChange(card)) return;
        var held = _edit?.At(card.Name) ?? [];
        if (held.Count > 0)
        {
            var slot = new PanelContainer { CustomMinimumSize = new Vector2(CardWidth, 0) };
            var frame = new StyleBoxFlat
            {
                BgColor = new Color(Blue, 0.08f), BorderColor = new Color(Blue, 0.6f),
                ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 6,
            };
            frame.SetBorderWidthAll(1);
            frame.SetCornerRadiusAll(ForgeUi.Px(ForgeUi.Radius + 2));
            slot.AddThemeStyleboxOverride("panel", frame);
            var inside = new VBoxContainer();
            inside.AddThemeConstantOverride("separation", 4);
            inside.AddChild(new Label
            {
                Text = held.Count > 1 ? "Yours, the first that fits" : "Yours", Modulate = new Color(Blue.Lerp(Colors.White, 0.4f)),
            });
            for (int i = 0; i < held.Count; i++) inside.AddChild(Dress(ChangePanel(card.Name, i, held[i]), held[i]));
            slot.AddChild(inside);
            box.AddChild(slot);
        }
        var add = new MenuButton
        {
            Text = "+", Flat = true, TooltipText = "Add a line, a text balloon, or a flag before this step",
            CustomMinimumSize = new Vector2(24, 20), SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        var menu = add.GetPopup();
        menu.AddItem("A line of text", 0);
        menu.AddItem("A flag to set", 1);
        menu.AddItem("A text balloon", 2);
        menu.IdPressed += id => Try(() => AddChange(card.Name, flag: id == 1, balloon: id == 2));
        box.AddChild(add);
    }

    PanelContainer ChangePanel(string step, int index, ConversationChange change)
    {
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = "Click to change" };
        // A change that only sets a flag is green, like the game's own set-flag cards.
        bool flagOnly = DialogEditing.SetsOnly(change);
        panel.AddThemeStyleboxOverride("panel", ChangeStyle(selected: false, flagOnly));
        var inside = new VBoxContainer();
        inside.AddThemeConstantOverride("separation", 2);
        string when = change.When is null ? "Always" : $"While {change.When.Flag} is {(change.When.On ? "on" : "off")}";
        inside.AddChild(new Label
        {
            Text = flagOnly ? "Yours: sets a flag. " + when : change.Balloon ? "Yours: a text balloon. " + when : when,
            Modulate = flagOnly ? new Color(0.55f, 0.9f, 0.7f) : new Color(Blue.Lerp(Colors.White, 0.5f)),
        });
        if (flagOnly)
            foreach (var set in change.Set)
                inside.AddChild(new Label { Text = $"{set.Flag} → {(set.On ? "on" : "off")}" });
        else
            inside.AddChild(new Label
            {
                Text = change.Say.Length > 0 ? change.Say : "(no line)", AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(CardWidth - 36, 0),
            });
        string after = change.Then switch
        {
            ConversationThen.End => "then the conversation ends",
            ConversationThen.Instead => "in place of the game's step",
            _ => "then the game's step",
        };
        if (change.Set.Count > 0 && !flagOnly)
            after = "sets " + string.Join(", ", change.Set.Select(set => $"{set.Flag} {(set.On ? "on" : "off")}")) + "; " + after;
        inside.AddChild(new Label { Text = after, Modulate = ForgeUi.Muted, ThemeTypeVariation = "HeaderSmall" });
        panel.AddChild(inside);
        _changePanels[panel] = (step, index);
        if (flagOnly) _greens.Add(panel);
        panel.GuiInput += new NotKept<InputEvent>(input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Try(() => ChooseChange(panel));
        }).Do;
        return panel;
    }

    static StyleBoxFlat ChangeStyle(bool selected, bool green = false)
    {
        var style = new StyleBoxFlat
        {
            BgColor = ForgeUi.CardFill.Lerp(green ? ForgeUi.Role(ForgeRole.Then) : Blue, 0.18f),
            BorderColor = selected ? Blue.Lightened(0.5f) : green ? ForgeUi.Role(ForgeRole.Then) : Blue,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 5, ContentMarginBottom = 5,
        };
        style.SetBorderWidthAll(selected ? 2 : 1);
        style.SetCornerRadiusAll(8);
        return style;
    }

    /// <summary>The changes at a step as the cards show them, also when something else changed the file since.</summary>
    List<ConversationChange> Held(string step)
    {
        var (edit, problems) = Conversations.Read(_project, _flow!.Name);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));
        return [.. (FileOf(_flow.Name).Changed && _edit is not null ? _edit : edit).At(step)];
    }

    OpenCopy FileOf(string flow)
    {
        if (_files.TryGetValue(flow, out var file)) return file;
        _files[flow] = file = new OpenCopy();
        file.Took(Conversations.File(_project, flow));
        return file;
    }

    /// <summary>
    /// Writes a change to a conversation's file. Where something else changed the file since it was read, only the step of the
    /// change goes over it, and the undo ends there: its steps were of the other text.
    /// </summary>
    void Keep(string flow, Action write)
    {
        string? said = FileOf(flow).Write(_project, write);
        if (said is not null) ForgetUndo(flow);
        ModFileWatch.Tell(said);
    }

    void ForgetUndo(string flow)
    {
        _done.RemoveAll(item => item.Flow == flow);
        _undone.RemoveAll(item => item.Flow == flow);
        EnableUndo();
    }

    /// <summary>A conversation's file was changed by something else than this tab: the open one is read again, once what is typed is kept.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (OwnFileChanged(path)) return;
        if (ModFiles.Of(path) is not { Kind: ModFileKind.Conversation } changed || !_files.TryGetValue(changed.Name, out var file) || !file.Changed) return;
        if (_flow?.Name == changed.Name) ModFileWatch.Leave(this);
        if (!file.Changed) return;
        Try(() => ReadAgain(changed.Name));
    }

    void ReadAgain(string flow)
    {
        FileOf(flow).Took();
        ForgetUndo(flow);
        if (_flow?.Name != flow) return;
        string shown = $"mod/{Conversations.Folder}/{flow}{Conversations.Suffix}";
        // (what cannot be read is not drawn as if the project changed nothing, and nothing is written over it)
        if (Conversations.Read(_project, flow).Problems is { Count: > 0 } problems)
        {
            _status.Text = $"{shown} was changed outside this tab. {string.Join(" ", problems)}";
            return;
        }
        Redraw("", -1);
        _status.Text = $"{shown} was changed outside this tab, so it was read again.";
    }


    /// <summary>The flags a picker offers: the project's, then those the open conversation's own steps set or check.</summary>
    List<string> PickableFlags()
    {
        var names = ProjectFlagNames();
        if (_flow is not null) names.AddRange(_flow.FlagsUsed().Where(name => !names.Contains(name)));
        return names;
    }

    List<string> ProjectFlagNames() =>
        [.. ProjectFlags.Read(_project).Flags.Where(flag => !flag.Number).Select(flag => flag.Name)];

    /// <summary>A change starts as a line of text or a flag to set. A line can be given flags to set too.</summary>
    void AddChange(string step, bool flag, bool balloon = false)
    {
        var held = Held(step);
        var made = flag ? DialogEditing.StartingFlag(held, PickableFlags())
            : balloon ? DialogEditing.StartingBalloon(held, ProjectFlagNames())
            : DialogEditing.Starting(held, ProjectFlagNames());
        Apply(step, current => DialogEditing.Add(current, made), after => after.FindIndex(item => ReferenceEquals(item, made)));
        if (flag) return;
        _say.GrabFocus();
        _say.SelectAll();
    }

    /// <summary>The card of one of the game's set-flag steps whose flag the fields offer to change.</summary>
    DialogCard? _gameFlagFor;

    /// <summary>Shows what the selected game card sets, and a button to change it, for a set-flag step.</summary>
    void ShowGameFlag(DialogCard card)
    {
        _gameFlagFor = null;
        bool can = CanChange(card) && card.Kind == CardKind.SetFlag && card.Flag.Length > 0;
        _gameFlagGroup.Visible = can;
        if (!can) return;
        _gameFlagFor = card;
        var held = _edit?.At(card.Name) ?? [];
        bool replaced = held.Any(item => item.Then == ConversationThen.Instead);
        _gameFlagNote.Text = replaced
            ? "Your change here takes the place of this step. Choose the blue card above it to edit it."
            : $"The game sets {card.Flag} {(GameSetsOn(card) ? "on" : "off")} here. A change of yours can set it the other way, "
              + "or set another flag, in its place.";
        _gameFlagChange.Disabled = replaced;
    }

    static bool GameSetsOn(DialogCard card) => card.Text.EndsWith("→ on", StringComparison.Ordinal);

    /// <summary>Puts a change of the project's in place of the game's set-flag step, set the other way, and selects it.</summary>
    void ChangeGameFlag()
    {
        if (_gameFlagFor is not { } card || _flow is null) return;
        string step = card.Name;
        var made = DialogEditing.ReplacingFlag(Held(step), card.Flag, GameSetsOn(card));
        Apply(step, current => DialogEditing.Add(current, made), after => after.FindIndex(item => ReferenceEquals(item, made)));
    }

    /// <summary>Selects a blue card and shows its fields.</summary>
    void ChooseChange(PanelContainer panel)
    {
        // The fields of the one left are kept first, since a click may not have moved the focus.
        CommitEditor();
        CommitText();
        _textGroup.Visible = false;
        _gameFlagGroup.Visible = false;
        _gameFlagFor = null;
        _textFor = null;
        if (!_changePanels.TryGetValue(panel, out var at) || !IsInstanceValid(panel)) return;
        if (_setsFor != at) _setsFor = null;
        var held = Held(at.Step);
        if (at.Index >= held.Count) return;
        if (_selected is not null && _cards.TryGetValue(_selected, out var before))
            Mark(_selected, false);
        _selected = null;
        _chosenPanel?.AddThemeStyleboxOverride("panel", ChangeStyle(selected: false, _chosenPanel is not null && _greens.Contains(_chosenPanel)));
        _chosenPanel = panel;
        _chosen = at;
        panel.AddThemeStyleboxOverride("panel", ChangeStyle(selected: true, _greens.Contains(panel)));
        _detail.Text = held[at.Index].Then == ConversationThen.Instead
            ? $"[b]Your change[/b]\nIn place of the game's step {at.Step}."
            : $"[b]Your change[/b]\nBefore the game's step {at.Step}.";
        Fill(held[at.Index]);
        _editor.Visible = true;
    }

    void Fill(ConversationChange change)
    {
        _loading = true;
        var names = PickableFlags();
        if (change.When is { } when && !names.Contains(when.Flag)) names.Add(when.Flag);
        // A flag-only change has no line, and a line shows its flags once it has one or is asked for one.
        bool flagOnly = DialogEditing.SetsOnly(change);
        _lineGroup.Visible = !flagOnly;
        _setGroup.Visible = flagOnly || change.Set.Count > 0 || (_setsFor is not null && _setsFor == _chosen);
        _alsoSet.Visible = !_setGroup.Visible;
        _flagPick.Clear();
        foreach (string name in names) _flagPick.AddItem(name);
        _when.Selected = change.When is null ? 0 : change.When.On ? 1 : 2;
        _flagPick.Visible = change.When is not null;
        _whenName.Visible = change.When is not null;
        _whenName.Text = "";
        GameFlagNames.Request(_project, _dumpPath);
        if (change.When is not null) _flagPick.Selected = names.IndexOf(change.When.Flag);
        _say.Text = change.Say;
        _lineLabel.Text = change.Balloon ? "Text balloon (a short line over the character)" : "Line";
        _then.Selected = change.Then switch { ConversationThen.End => 1, ConversationThen.Instead => 2, _ => 0 };
        _setList.Clear();
        foreach (var set in change.Set) _setList.AddItem($"{set.Flag}: {(set.On ? "on" : "off")}");
        _setPick.Clear();
        _setPick.AddItem("Pick one of your flags");
        foreach (string name in PickableFlags()) _setPick.AddItem(name);
        _setName.Text = "";
        _loading = false;
        ShowSize();
        var held = _chosen is { } at ? Held(at.Step) : [];
        _up.Disabled = _chosen is not { Index: > 0 };
        _down.Disabled = _chosen is not { } now || now.Index >= held.Count - 1;
    }

    void ShowSize()
    {
        var size = DialogEditing.Measure(_say.Text);
        string over = size.Fits ? ""
            : $"\nThe game's boxes hold {DialogEditing.BoxLines} lines of {DialogEditing.LineWidth} characters. "
              + "What does not fit may be cut off.";
        _size.Text = size.Boxes == 0 ? "No line yet."
            : $"{size.Boxes} box{(size.Boxes > 1 ? "es" : "")}, longest line {size.LongestLine} of {DialogEditing.LineWidth}"
              + over;
        _size.Modulate = size.Fits ? ForgeUi.Muted : ForgeUi.Role(ForgeRole.If);
    }

    /// <summary>Makes the flag searched for the one the change waits on: it joins the picker and is chosen in it.</summary>
    void PickWhenFlag()
    {
        string name = _whenName.Text.Trim();
        if (_loading || name.Length == 0) return;
        if (ProjectFlags.NameProblem(name) is { } why)
        {
            _status.Text = why;
            return;
        }
        int at = Enumerable.Range(0, _flagPick.ItemCount).FirstOrDefault(index => _flagPick.GetItemText(index) == name, -1);
        if (at < 0)
        {
            _flagPick.AddItem(name);
            at = _flagPick.ItemCount - 1;
        }
        _flagPick.Selected = at;
        CommitEditor();
    }

    /// <summary>Takes what the fields say into the selected change, if it differs from what is saved.</summary>
    void CommitEditor()
    {
        if (_loading || _chosen is not { } at || _flow is null) return;
        var held = Held(at.Step);
        if (at.Index >= held.Count) return;
        var old = held[at.Index];
        FlagValue? when = null;
        if (_when.Selected > 0)
        {
            if (_flagPick.ItemCount == 0)
            {
                _status.Text = "Declare a flag in the Flags tab first, to change something while it is on or off.";
                Fill(old);
                return;
            }
            when = new FlagValue(_flagPick.GetItemText(Math.Max(_flagPick.Selected, 0)), _when.Selected == 1);
        }
        var then = _then.Selected switch { 1 => ConversationThen.End, 2 => ConversationThen.Instead, _ => ConversationThen.Before };
        var made = old with { Say = _say.Text.TrimEnd(), When = when, Then = then };
        Apply(at.Step, current => DialogEditing.Replace(current, at.Index, made), _ => at.Index, fields: old);
    }

    /// <summary>Makes the change set the typed flag after its line. The export names the problem if the flag is unknown.</summary>
    void AddSet()
    {
        if (_chosen is not { } at) return;
        CommitEditor();
        string flag = _setName.Text.Trim();
        if (ProjectFlags.NameProblem(flag) is { } why)
        {
            _status.Text = why;
            return;
        }
        var value = new FlagValue(flag, _setValue.Selected == 0);
        var old = Held(at.Step) is var held && at.Index < held.Count ? held[at.Index] : null;
        if (old is null) return;
        Apply(at.Step, current => DialogEditing.Replace(current, at.Index, DialogEditing.WithSet(current[at.Index], value)),
            _ => at.Index, fields: old);
    }

    void RemoveSet()
    {
        if (_chosen is not { } at || _setList.GetSelectedItems().Length == 0) return;
        CommitEditor();
        string flag = _setList.GetItemText(_setList.GetSelectedItems()[0]);
        flag = flag[..flag.LastIndexOf(": ", StringComparison.Ordinal)];
        Apply(at.Step, current => DialogEditing.Replace(current, at.Index, DialogEditing.WithoutSet(current[at.Index], flag)),
            _ => at.Index);
    }

    void Reorder(int by)
    {
        if (_chosen is not { } at) return;
        CommitEditor();
        Apply(at.Step, held => DialogEditing.Move(held, at.Index, by), _ => at.Index + by);
    }

    void Delete()
    {
        if (_chosen is not { } at) return;
        Apply(at.Step, held => DialogEditing.Remove(held, at.Index), _ => -1);
    }

    /// <summary>
    /// Changes the changes at a step if the export can still make a patch of them, saves them, and draws them again.
    /// </summary>
    /// <param name="select">Which change to select afterwards, or -1 for none.</param>
    /// <param name="fields">What the fields held before, to put back when the change is not made.</param>
    void Apply(string step, Func<List<ConversationChange>, List<ConversationChange>> make,
        Func<List<ConversationChange>, int> select, ConversationChange? fields = null)
    {
        var flow = _flow!;
        var before = Held(step);
        List<ConversationChange> after;
        try
        {
            after = make(before);
        }
        catch (InvalidOperationException ex)
        {
            _status.Text = ex.Message;
            if (fields is not null) Fill(fields);
            return;
        }
        string was = DialogEditing.Serialize(before), now = DialogEditing.Serialize(after);
        if (was == now) return;
        var notes = DialogEditing.Check(Dump(), _project, flow, step, after, out string refusal);
        if (notes is null)
        {
            _status.Text = "Not saved. The export could not make this change" + (refusal.Length > 0 ? ": " + refusal : ".");
            _footer.NotSaved(_status.Text);
            if (fields is not null) Fill(fields);
            return;
        }
        Keep(flow.Name, () => Conversations.Put(_project, flow.Name, step, after));
        _footer.Saved();
        _done.Add(new Edited(flow.Name, step, was, now));
        _undone.Clear();
        Redraw(step, select(after));
        KeepStart();
        _status.Text = $"Saved in mod/{Conversations.Folder}/{flow.Name}{Conversations.Suffix}. Export the mod to try it."
            + (notes.Count > 0 ? "\nNotes: " + string.Join("\n", notes) : "");
    }

    /// <summary>Takes back the last change, or does again the last one taken back.</summary>
    void Step(List<Edited> from, List<Edited> to, bool undo)
    {
        if (_own is not null) { StepOwn(undo); return; }
        if (from.Count == 0 || _flow is null) return;
        var item = from[^1];
        if (FileOf(item.Flow).Changed)
        {
            ReadAgain(item.Flow);
            return;
        }
        from.RemoveAt(from.Count - 1);
        Keep(item.Flow, () => Conversations.Put(_project, item.Flow, item.Step, DialogEditing.Deserialize(undo ? item.Before : item.After)));
        to.Add(item);
        if (_flow.Name == item.Flow) Redraw(item.Step, -1);
        else EnableUndo();
        _status.Text = undo ? "Undone." : "Done again.";
    }

    void EnableUndo()
    {
        if (_own is not null) { EnableOwnUndo(); return; }
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
    }

    /// <summary>Draws the cards again where the project's changes have changed, keeping the place in the scroll.</summary>
    async void Redraw(string step, int select)
    {
        int up = _scroll.ScrollVertical, across = _scroll.ScrollHorizontal;
        ShowCards();
        EnableUndo();
        if (select >= 0)
        {
            var panel = _changePanels.FirstOrDefault(pair => pair.Value == (step, select)).Key;
            if (panel is not null) ChooseChange(panel);
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _scroll.ScrollVertical = up;
        _scroll.ScrollHorizontal = across;
    }

    /// <summary>Called as the cards are drawn: nothing of the last drawing is left selected.</summary>
    void ClearChosen()
    {
        _changePanels.Clear();
        _greens.Clear();
        _textGroup.Visible = false;
        _gameFlagGroup.Visible = false;
        _gameFlagFor = null;
        _textFor = null;
        _chosen = null;
        _chosenPanel = null;
        _editor.Visible = false;
    }
}
