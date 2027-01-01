using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What an author puts into a conversation of the game's (<see cref="GameTalkEdit"/>): a "+" before each step, at the head of a way and
/// at the start, and what is there already in a frame among the game's cards. The steps in a frame are those of an own conversation,
/// with the same cards, menu, keys and fields (DialogWorkspace.Own.cs).
/// </summary>
public partial class DialogWorkspace
{
    readonly Godot.Button _undo = ForgeUi.Button(ForgeButtonKind.Secondary, "Undo", "UndoRedo", "", "Undo");
    readonly Godot.Button _redo = ForgeUi.Button(ForgeButtonKind.Secondary, "Redo", "Redo", "", "Redo");

    /// <summary>The place a step put before a card of the author's goes to.</summary>
    readonly Dictionary<DialogCard, TalkSlot> _slots = [];
    /// <summary>The last cards in the frames, which say what comes after yours: a click on one chooses the place.</summary>
    readonly Dictionary<DialogCard, int> _endings = [];
    /// <summary>The chosen step of the game's, or -1.</summary>
    int _gameStep = -1;
    /// <summary>The step that waits for a click on the step of the game's it goes on at, or 0.</summary>
    int _picking;
    GameTalkExport? _export;
    /// <summary>What is wrong with own texts and values, by the game's step.</summary>
    List<(string Step, string Text)> _valueProblems = [];

    /// <summary>The changes of the game's conversation shown, or null while an own one is.</summary>
    GameTalkEdit? Game => _talk as GameTalkEdit;

    /// <summary>What makes a patch of the changes, kept for as long as the dump is the same. Here it only says what would be wrong.</summary>
    GameTalkExport Export()
    {
        var world = _world ?? TalkWorld.Of(_project, null);
        _export ??= new GameTalkExport(Dump(), _project, LongshotPackage.DefaultId(_project), _sources, Lines(), world: world);
        _export.Know(world);
        return _export;
    }

    (List<TalkProblem> Steps, List<(string Step, string Text)> Values) ProblemsOf(OwnTalk talk) =>
        talk is GameTalkEdit game ? _flow is null ? ([], []) : Export().Problems(_flow, game) : (OwnTalkCheck.Problems(talk, _world ?? TalkWorld.Of(_project, null)), []);

    void Look()
    {
        if (_talk is not null) (_ownProblems, _valueProblems) = ProblemsOf(_talk);
    }

    // ---- among the cards ----

    void DrawGame(string entry)
    {
        var edit = Game!.Edit();
        var lines = Lines();
        bool result = _result.ButtonPressed;
        // With the project's changes in it, the flow has steps of theirs, after the game's.
        var after = result ? DialogEditing.Exported(Dump(), _project, _flow!, edit) : null;
        var cards = result
            ? DialogCards.Build(after?.Flow ?? _flow!, entry, key => after?.Lines.GetValueOrDefault(key) ?? lines.Plain(key), new ConversationEdit(_flow!.Name, [], edit.Texts))
            : DialogCards.Build(_flow!, entry, lines.Plain, edit);
        _shownSteps = DialogCards.Count(cards);
        // (what is at a place that is not there any more can be read, moved and taken out)
        if (!result)
            foreach (var gone in Game.Steps.Select(part => part.Part!.At).Distinct().Where(at => GameTalkCheck.Place(_flow!, at) is not null))
                _canvas.AddChild(Frame(gone));
        _canvas.AddChild(Chain(cards, result ? null : new TalkSpot(TalkAt.Entry, entry)));
    }

    /// <summary>What is put in before a card of the game's, and the "+" where nothing is.</summary>
    void AddPlace(Container box, DialogCard card)
    {
        if (_flow is null || _result.ButtonPressed || card.Step < 0 || card.Kind is CardKind.Goto or CardKind.End) return;
        AddPlace(box, new TalkSpot(TalkAt.Step, card.Name), () => GameTalkPlaces.Before(_flow, card.Step));
    }

    void AddPlace(Container box, TalkSpot spot, Func<TalkPlace?> place)
    {
        if (Game is null || _result.ButtonPressed) return;
        if (Game.At(spot).Any()) box.AddChild(Frame(spot));
        else if (place() is { } there) box.AddChild(Insert(there.Tip, talk => new TalkSlot(((GameTalkEdit)talk).Put(spot).Id, 0), there.Why));
    }

    /// <summary>A "+". Its menu is filled as it opens, since a long conversation has hundreds of them.</summary>
    /// <param name="slot">Where a new step goes. It may make the place for it.</param>
    /// <param name="why">Why nothing can be put there.</param>
    MenuButton Insert(string tip, Func<OwnTalk, TalkSlot> slot, string? why = null)
    {
        var add = new MenuButton
        {
            Name = "Insert", Flat = true, Icon = ForgeUi.Icon("Add"), TooltipText = why ?? tip, Disabled = why is not null,
            CustomMinimumSize = new Vector2(ForgeUi.Px(30), ForgeUi.Px(22)), SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        add.AddThemeColorOverride("icon_normal_color", ForgeUi.Muted);
        add.AddThemeColorOverride("icon_hover_color", ForgeUi.Accent);
        add.AddThemeColorOverride("icon_pressed_color", ForgeUi.Accent);
        if (why is not null) return add;
        var menu = add.GetPopup();
        bool game = Game is not null;
        add.AboutToPopup += new NotKept(() =>
        {
            if (menu.ItemCount == 0)
            {
                foreach (var (kind, text, icon) in s_kinds)
                    if (kind != (game ? TalkDo.Cutscene : TalkDo.Balloon)) menu.AddIconItem(ForgeUi.Icon(icon), text, (int)kind);
                menu.AddSeparator();
                menu.AddItem("Paste", PasteId);
            }
            menu.SetItemDisabled(menu.GetItemIndex(PasteId), OwnTalk.StepOf(DisplayServer.ClipboardGet()) is null);
        }).Do;
        menu.IdPressed += new NotKept<long>(id => Try(() => { if (id == PasteId) Paste(slot); else AddOwnStep((TalkDo)id, slot); })).Do;
        TakesDrops(add, slot);
        return add;
    }

    /// <summary>All that is put in at a place, in the order it is tried.</summary>
    Control Frame(TalkSpot spot)
    {
        var parts = Game!.At(spot).ToList();
        var frame = YoursFrame();
        var inside = new VBoxContainer();
        inside.AddThemeConstantOverride("separation", ForgeUi.Px(4));
        inside.AddChild(new Label { Text = parts.Count > 1 ? "Yours, the first that fits" : "Yours", Modulate = ForgeUi.Accent.Lerp(Colors.White, 0.4f) });
        foreach (var part in parts)
        {
            inside.AddChild(PartCard(part));
            var own = new OwnTalkCards(_talk!, part, s_after.First(after => after.Then == part.Part!.After).Card, SpeaksThere(part.Id) ? null : "Navi");
            if (own.Cards[^1].Step <= 0) _endings[own.Cards[^1]] = part.Id;
            inside.AddChild(Chain(Yours(own)));
        }
        frame.AddChild(inside);
        return frame;
    }

    static readonly (ConversationThen Then, string Card, string Text)[] s_after =
    [
        (ConversationThen.Before, "The game goes on", "The game goes on"),
        (ConversationThen.Instead, "In place of this step of the game's", "In place of this step of the game's"),
        (ConversationThen.End, "The conversation ends", "The conversation ends"),
    ];

    /// <summary>The head of what is put in: when it happens. A click chooses it, and the right side has when and what comes after.</summary>
    ForgeCard PartCard(TalkStep part)
    {
        var card = new ForgeCard(part.Part!.When is not { } when ? "Always" : $"While {(when.Flag.Length > 0 ? when.Flag : "(no flag yet)")} is {(when.On ? "on" : "off")}", editable: false)
        {
            Name = $"Part{-part.Id}", CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth), 0), MouseFilter = MouseFilterEnum.Stop, Hoverable = true,
            TooltipText = "When this happens, and what comes after it. Click to change it on the right.",
        };
        card.SetIcon("Time", ForgeUi.Muted);
        var name = card.NameLabel!;
        name.RemoveThemeFontSizeOverride("font_size");
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.CustomMinimumSize = new Vector2(ForgeUi.Px(60), 0);
        card.Body.GetParent<Control>().Visible = false;
        card.Badge.Visible = false;
        Takes(card, part.Id);
        return card;
    }

    // ---- the fields of a place ----

    void FillPart(TalkStep part, Action<Action<TalkStep>> take)
    {
        var body = _ownStepCard.Body;
        int id = part.Id;
        _ownStepCard.NameLabel!.Text = "When, and what comes after";
        Heading(body, "When");
        var when = new OptionButton { Name = "PartWhen" };
        foreach (string text in new[] { "Always", "While a flag is on", "While a flag is off" }) when.AddItem(text);
        when.Selected = part.Part!.When is null ? 0 : part.Part.When.On ? 1 : 2;
        when.ItemSelected += at => Try(() => ChangeOwn(talk =>
        {
            var there = talk.Find(id)!.Part!;
            there.When = at == 0 ? null : new FlagValue(there.When?.Flag ?? "", at == 1);
            return id;
        }));
        body.AddChild(when);
        if (part.Part.When is { } waits)
        {
            var flag = Field(body, "PartFlag", waits.Flag, "Search your flags and the game's", "");
            FlagSuggest.Attach(flag, () => GameFlagNames.Bools(_project), () => Try(CommitOwn));
            _ownFirst = flag;
            take(there => { if (there.Part!.When is { } held) there.Part.When = held with { Flag = flag.Text.Trim() }; });
        }
        Heading(body, "After yours");
        var after = new OptionButton { Name = "PartAfter", FitToLongestItem = false, ClipText = true };
        foreach (var one in s_after) after.AddItem(one.Text);
        after.Selected = Array.FindIndex(s_after, one => one.Then == part.Part.After);
        after.ItemSelected += _ => Try(CommitOwn);
        body.AddChild(after);
        take(there => there.Part!.After = s_after[after.Selected].Then);
        var another = ForgeUi.Button(ForgeButtonKind.Secondary, "Something else while a flag is on or off", "Add", "More than one can be here: the first whose flag fits happens", "AnotherPart");
        another.ClipText = true;
        another.Pressed += () => Try(() => ChangeOwn(talk =>
        {
            var game = (GameTalkEdit)talk;
            var made = game.Put(talk.Find(id)!.Part!.At, new FlagValue("", true));
            talk.Insert(talk.Make(TalkDo.Say), made.Id, 0);
            return made.Id;
        }));
        body.AddChild(another);
    }

    // ---- going on at a step of the game's ----

    List<(string Name, string Note, bool Dim)> _gameSteps = [];
    GameFlow? _gameStepsOf;

    /// <summary>The steps one of the author's can go on at, each with what is said or done there.</summary>
    List<(string Name, string Note, bool Dim)> GameSteps()
    {
        if (_flow is null || _gameStepsOf == _flow) return _gameSteps;
        var chart = _flow.Chart;
        _gameStepsOf = _flow;
        return _gameSteps = [.. Enumerable.Range(0, chart.Events.Count).Where(at => chart.Events[at] is not JoinEvent).Select(at => (chart.Events[at].Name, GameWords(at), false))];
    }

    /// <summary>What a step of the game's says or does, in one row.</summary>
    string GameWords(int at)
    {
        var step = _flow!.Chart.Events[at];
        string text = GameFlow.MessageKey(step) is { } key && Lines().Plain(key) is { } said ? said.Replace('\n', ' ')
            : $"{DialogCards.Pretty(step switch { ActionEvent one => one.Action, SwitchEvent one => one.Query, SubFlowEvent one => one.Entry, SubFlowSwitchEvent one => one.Entry, _ => "goes on" })} {GameStepValues.Short(_flow.Chart, at)}".Trim();
        return text.Length > 60 ? text[..60].TrimEnd() + "..." : text;
    }

    void FillGoesOn(TalkStep step, Action<Action<TalkStep>> take)
    {
        var body = _ownStepCard.Body;
        int id = step.Id;
        Heading(body, "A step of the game's");
        var at = Field(body, "At", step.At ?? "", "Search by its name or what is said there", "");
        FlagSuggest.AttachNames(at, "StepList", GameSteps, () => Try(CommitOwn), name => GameSteps().FirstOrDefault(known => known.Name == name).Note ?? "");
        _ownFirst = at;
        var words = Words("AtWords");
        words.Text = _flow!.Find(step.At ?? "") is >= 0 and var there ? GameWords(there) : "";
        words.Visible = words.Text.Length > 0;
        body.AddChild(words);
        take(one => { if (Filled(at.Text) is { } name) (one.At, one.To) = (name, null); else one.At = one.To is null ? "" : null; });
        var pick = ForgeUi.Button(ForgeButtonKind.Secondary, "Click it among the cards", "ToolSelect", "Then click the card of the step it goes on at. Escape leaves it as it is.", "PickStep");
        pick.Pressed += () => Try(() => { CommitOwn(); StartPicking(id); });
        body.AddChild(pick);

        // (only those put in at the same place: each place is made by itself)
        var others = OwnTalk.Every(Game!.PlaceOf(id)!.Then!).Where(other => other.Id != id).ToList();
        if (others.Count > 0)
        {
            Heading(body, "Or one of yours here");
            var to = new OptionButton { Name = "To", FitToLongestItem = false, ClipText = true };
            to.AddItem("None of them");
            foreach (var other in others) to.AddItem(OwnTalkCards.Name(_talk!, other.Id));
            to.Selected = others.FindIndex(other => other.Id == step.To) + 1;
            to.ItemSelected += chosen => Try(() => ChangeOwn(talk =>
            {
                var one = talk.Find(id)!;
                (one.To, one.At) = chosen == 0 ? ((int?)null, one.At ?? "") : (others[(int)chosen - 1].Id, null);
                return id;
            }));
            body.AddChild(to);
        }
        var go = ForgeUi.Button(ForgeButtonKind.Secondary, "Go to that step", "ArrowRight", "", "GoToStep");
        go.Pressed += () => Try(() => { CommitOwn(); if (_talk?.Find(id) is { } now) Follow(now); });
        body.AddChild(go);
    }

    /// <summary>Goes to where a step goes on.</summary>
    void Follow(TalkStep step)
    {
        if (step.To is { } to) GoToOwn(to);
        else if (step.At is { Length: > 0 } at && _flow is not null) GoTo(_flow.Find(at));
    }

    void StartPicking(int step)
    {
        _picking = step;
        SetProcessInput(true);
        _status.Text = "Click the card of the step it goes on at. Escape leaves it as it is.";
    }

    void StopPicking()
    {
        _picking = 0;
        SetProcessInput(false);
    }

    void PickGame(DialogCard card)
    {
        if (card.Step < 0 || _flow!.Chart.Events[card.Step] is JoinEvent)
        {
            _status.Text = card.Step < 0 ? "That is where the conversation ends. Put \"The end\" there in place of this step for that, or click another card."
                : "Where ways of the game's meet again is no step to go on at. Click the one after it.";
            return;
        }
        int id = _picking;
        string at = _flow.Chart.Events[card.Step].Name;
        StopPicking();
        ChangeOwn(talk => { var step = talk.Find(id)!; (step.At, step.To) = (at, null); return id; });
        _status.Text = Standing();
    }

    public override void _Input(InputEvent input)
    {
        if (_picking == 0 || input is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
        StopPicking();
        _status.Text = Standing();
        GetViewport().SetInputAsHandled();
    }
}
