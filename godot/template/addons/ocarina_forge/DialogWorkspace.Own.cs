using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The author's own conversations in the Dialog tab (<see cref="OwnTalks"/>): listed first on the left, drawn as the same
/// cards as the game's, and changed on the right (DialogWorkspace.OwnFields.cs). Every change is written to
/// <c>mod/talks/&lt;id&gt;.json</c> as it is made, and Undo writes the text from before it.
/// </summary>
public partial class DialogWorkspace
{
    const string StepData = "forge_talk_step";

    static readonly (TalkDo Do, string Text, string Icon)[] s_kinds =
    [
        (TalkDo.Say, "A line of text", "Label"), (TalkDo.Ask, "A question with answers", "Help"),
        (TalkDo.Once, "The first time, and after that", "VcsBranches"), (TalkDo.If, "One way or another, by a flag or a quest", "VcsBranches"),
        (TalkDo.Set, "A flag to turn on or off", "Edit"), (TalkDo.Give, "An item for Link", "Play"),
        (TalkDo.Quest, "A quest to move on", "Edit"),
        (TalkDo.Cutscene, "A cutscene, which ends it", "Play"), (TalkDo.Goto, "Go on at another step", "ArrowRight"),
        (TalkDo.End, "The end", "Stop"),
    ];

    readonly ItemList _ownList = new()
    {
        Name = "OwnList", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, AllowRmbSelect = true, CustomMinimumSize = new Vector2(0, 60),
    };
    readonly PopupMenu _ownMenu = new() { Name = "OwnMenu" }, _stepMenu = new() { Name = "StepMenu" };

    /// <summary>The own conversation shown, or null while one of the game's is.</summary>
    string? _own;
    OwnTalk? _talk;
    OwnTalkCards? _ownCards;
    /// <summary>The chosen step, or 0 for the conversation itself.</summary>
    int _ownStep;
    readonly OpenCopy _ownFile = new();
    readonly Dictionary<int, ForgeCard> _ownPanels = [];
    List<TalkProblem> _ownProblems = [];
    bool _ownDrawing;

    /// <summary>What was done to each conversation and what was undone, as the whole file before and after.</summary>
    readonly Dictionary<string, (List<OwnEdit> Done, List<OwnEdit> Undone)> _ownHistory = new(StringComparer.Ordinal);

    sealed record OwnEdit(string Before, string After, int StepBefore, int StepAfter);

    /// <summary>What the fields offer of the game's, read apart from the editor. Null until it is.</summary>
    sealed record OwnNames(string Dump, DumpFolder Folder, TalkWorld World, List<(string Name, string Note)> Maps, List<string> Characters);
    OwnNames? _names;
    bool _naming;
    TalkWorld? _world;

    // ---- the list ----

    ForgeCard BuildOwnList()
    {
        var card = new ForgeCard("Your conversations", editable: false) { Name = "OwnConversations" };
        var add = ForgeUi.Button(ForgeButtonKind.Secondary, "New conversation...", "Add", "A conversation of your own, for any character", "NewConversation");
        add.Pressed += NewTalkDialog.Ask;
        card.Body.AddChild(add);
        card.Body.AddChild(_ownList);
        card.Fill();
        _ownList.ItemSelected += at => Try(() => OpenOwn(_ownList.GetItemText((int)at)));
        _ownList.ItemClicked += (at, _, button) =>
        {
            if (button != (long)MouseButton.Right) return;
            _ownMenu.Position = DisplayServer.MouseGetPosition();
            _ownMenu.Popup();
        };
        _ownMenu.AddItem("Show in FileSystem (to rename or delete it)", 0);
        _ownMenu.AddItem("Duplicate", 1);
        _ownMenu.IdPressed += id => Try(() =>
        {
            if (_own is null) return;
            if (id == 0) ShowInFileSystem();
            else DuplicateTalk();
        });
        card.AddChild(_ownMenu);
        card.AddChild(_stepMenu);
        _stepMenu.IdPressed += id => Try(() => StepAction((int)id));
        ListOwn();
        return card;
    }

    void ListOwn()
    {
        var ids = OwnTalks.Ids(_project);
        if (!Enumerable.Range(0, _ownList.ItemCount).Select(_ownList.GetItemText).SequenceEqual(ids))
        {
            _ownList.Clear();
            foreach (string id in ids) _ownList.AddItem(id);
        }
        for (int i = 0; i < _ownList.ItemCount; i++)
        {
            string id = _ownList.GetItemText(i), problem = "";
            try { OwnTalks.Read(_project, id); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException) { problem = ex.Message; }
            _ownList.SetItemIcon(i, problem.Length > 0 ? ForgeUi.Icon("StatusError") : null);
            _ownList.SetItemTooltip(i, problem.Length > 0 ? $"{problem}\nIt is not in the mod until it can be read." : OwnTalks.Shown(id));
        }
        MarkOwn();
    }

    void MarkOwn()
    {
        _ownList.DeselectAll();
        for (int i = 0; i < _ownList.ItemCount; i++) if (_ownList.GetItemText(i) == _own) _ownList.Select(i);
    }

    void ShowInFileSystem() => EditorInterface.Singleton.SelectFile("res://" + OwnTalks.Shown(_own!));

    void DuplicateTalk()
    {
        CommitOwn();
        string id = OwnTalks.NewId(_project, _own!);
        // (the characters go on saying the one that is copied)
        var copy = OwnTalks.Read(_project, _own!);
        copy.Characters = null;
        OwnTalks.Save(_project, id, copy);
        ListOwn();
        OpenOwn(id);
    }

    // ---- opening and leaving ----

    /// <summary>Opens a conversation of the author's own: what FileSystem and the other editors ask for.</summary>
    public void OpenTalk(string id) => Try(() => { ListOwn(); OpenOwn(id); });

    void OpenOwn(string id)
    {
        CommitOwn();
        CommitEditor();
        CommitText();
        var talk = OwnTalks.Read(_project, id);
        // (the fields still hold what the one shown before says, which is written: none of it is this one's)
        _ownTake = null;
        // The game's is put away: what belongs to it does nothing without a flow.
        _flow = null;
        _edit = null;
        _entries.Clear();
        _found.DeselectAll();
        ShowCards();
        // (the cards of the one open before are gone with it)
        _ownPanels.Clear();
        (_own, _talk, _ownStep) = (id, talk, 0);
        _ownFile.Took(OwnTalks.File(_project, id));
        _title.Text = id;
        OwnShown(true);
        MarkOwn();
        LoadNames();
        ChooseOwn(talk.Steps.FirstOrDefault()?.Id ?? 0);
        EnableUndo();
        _status.Text = Standing();
    }

    /// <summary>Goes back to the game's conversations. What is typed is kept first, unless the file is gone.</summary>
    void LeaveOwn(bool keep = true)
    {
        if (_own is null) return;
        if (keep) CommitOwn();
        (_own, _talk, _ownCards, _ownStep) = (null, null, null, 0);
        _ownFile.Close();
        _ownPanels.Clear();
        OwnShown(false);
        MarkOwn();
        _title.Text = "Choose a conversation on the left.";
        ShowCards();
        EnableUndo();
    }

    void OwnShown(bool own)
    {
        _startsAt.Visible = _entries.Visible = _result.Visible = !own;
        if (FindChild("SelectedCard", true, false) is Control selected) selected.Visible = !own;
        _ownStepCard.Visible = _ownTalkCard.Visible = own;
        if (!own) { ClearFields(_ownStepCard); ClearFields(_ownTalkCard); }
    }

    /// <summary>
    /// Reads what the fields offer of the game's (its items, maps, characters and flags), which takes a moment, apart from the
    /// editor. Until then only what the project itself says is checked.
    /// </summary>
    void LoadNames()
    {
        _world = _names?.World.Again(_project) ?? TalkWorld.Of(_project, null);
        string path;
        try { path = ManifestStore.LoadRequest(_project).Dump; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { return; }
        GameFlagNames.Request(_project, path);
        if (_naming || _names?.Dump == path) return;
        _naming = true;
        string project = _project;
        Task.Run(() =>
        {
            var dump = DumpFolder.Open(path);
            var maps = MapSelection.Discover(dump).Select(choice => (Name: Blocks.GameMapName(choice.Banc), Note: $"{choice.Name} · {choice.Age}"))
                .DistinctBy(map => map.Name).OrderBy(map => map.Name, StringComparer.Ordinal).ToList();
            return new OwnNames(path, dump, TalkWorld.Of(project, dump), maps, OwnTalkCharacters.Names(dump));
        }).ContinueWith(done => Callable.From(() =>
        {
            _naming = false;
            if (!IsInstanceValid(this)) return;
            if (done.IsFaulted) { _status.Text = "The game's items, maps and characters could not be read. " + done.Exception?.GetBaseException().Message; return; }
            _names = done.Result;
            if (_own is null) return;
            _world = _names.World.Again(_project);
            // (only what is said of the fields: they may be in use)
            DrawOwn();
            SayOfCharacters();
        }).CallDeferred());
    }

    /// <summary>What the status line says of the conversation as it is.</summary>
    string Standing()
    {
        int wrong = _ownProblems.Count(problem => problem.Stops);
        return wrong == 0 ? "Click a card to change it, or a + to add a step. It goes into the next export."
            : $"{(wrong == 1 ? "One thing is" : $"{wrong} things are")} still to finish, marked on the cards. Until then an export leaves this conversation out.";
    }

    // ---- the cards ----

    /// <summary>Draws the cards at the end of the frame: the card that was just clicked is still needed until then.</summary>
    void DrawOwn()
    {
        if (_own is null || _talk is null) return;
        _ownProblems = OwnTalkCheck.Problems(_talk, _world ?? TalkWorld.Of(_project, null));
        SayOwnProblems();
        if (_ownDrawing) return;
        _ownDrawing = true;
        CallDeferred(MethodName.DrawOwnCards);
    }

    async void DrawOwnCards()
    {
        _ownDrawing = false;
        if (_own is null || _talk is null) return;
        int up = _scroll.ScrollVertical, across = _scroll.ScrollHorizontal;
        bool focused = GetViewport().GuiGetFocusOwner() is { } focus && _canvas.IsAncestorOf(focus);
        foreach (var child in _canvas.GetChildren())
        {
            _canvas.RemoveChild(child);
            child.QueueFree();
        }
        _ownPanels.Clear();
        _ownCards = new OwnTalkCards(_talk);
        _canvas.AddChild(Chain(_ownCards.Cards));
        if (_ownPanels.TryGetValue(_ownStep, out var chosen))
        {
            chosen.Selected = true;
            if (focused) chosen.GrabFocus();
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this)) return;
        _scroll.ScrollVertical = up;
        _scroll.ScrollHorizontal = across;
    }

    /// <summary>The "+" before a card of an own conversation.</summary>
    void AddOwnInsert(VBoxContainer box, DialogCard card)
    {
        var slot = _ownCards!.Slots[card];
        var add = new MenuButton
        {
            Text = "+", Flat = true, TooltipText = "Add a step here, or drop one here to move it", CustomMinimumSize = new Vector2(24, 20),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        var menu = add.GetPopup();
        foreach (var (kind, text, icon) in s_kinds) menu.AddIconItem(ForgeUi.Icon(icon), text, (int)kind);
        menu.AddSeparator();
        menu.AddItem("Paste", PasteId);
        add.AboutToPopup += () => menu.SetItemDisabled(menu.GetItemIndex(PasteId), OwnTalk.StepOf(DisplayServer.ClipboardGet()) is null);
        menu.IdPressed += id => Try(() => { if (id == PasteId) Paste(slot); else AddOwnStep((TalkDo)id, slot); });
        TakesDrops(add, slot);
        box.AddChild(add);
    }

    PanelContainer OwnPanel(DialogCard card)
    {
        var panel = GameCard(card);
        panel.Name = card.Step > 0 ? $"OwnCard{card.Step}" : "OwnEnd";
        var slot = _ownCards!.Slots[card];
        TakesDrops(panel, slot, card.Step);
        if (card.Step <= 0)
        {
            panel.Badge.Visible = false;
            panel.TooltipText = card.Kind == CardKind.Join ? "What comes after this way: the step below the question." : "";
            return panel;
        }
        _ownPanels[card.Step] = panel;
        var problems = _ownProblems.Where(problem => problem.Step == card.Step).ToList();
        panel.Badge.Visible = true;
        if (problems.Count == 0) panel.Badge.Set(ForgeStatus.Documented, "Yours", "A step of your own conversation. Click it to change it on the right.", "Edit");
        else
        {
            bool stops = problems.Any(problem => problem.Stops);
            panel.Badge.Set(stops ? ForgeStatus.Error : ForgeStatus.Preview, stops ? "Not finished" : "Look", string.Join("\n", problems.Select(problem => problem.Text)));
        }
        panel.TooltipText = card.Kind == CardKind.Goto ? "Double-click to go to that step" : card.Name;
        panel.FocusMode = FocusModeEnum.Click;
        int step = card.Step;
        panel.GuiInput += input => Try(() => OwnInput(panel, step, input));
        return panel;
    }

    void OwnInput(Control panel, int step, InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } click)
        {
            if (click.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
            ChooseOwn(step);
            if (click.ButtonIndex == MouseButton.Right) ShowStepMenu();
            else if (click.DoubleClick && _talk?.Find(step) is { Do: TalkDo.Goto, To: { } to }) GoToOwn(to);
            return;
        }
        if (input is not InputEventKey { Pressed: true } key) return;
        int action = (key.Keycode, key.IsCommandOrControlPressed(), key.AltPressed) switch
        {
            (Key.Delete, _, _) => DeleteId,
            (Key.C, true, _) => CopyId, (Key.X, true, _) => CutId, (Key.V, true, _) => PasteId, (Key.D, true, _) => DuplicateId,
            (Key.Up, _, true) => UpId, (Key.Down, _, true) => DownId,
            (Key.Z, true, _) => key.ShiftPressed ? RedoId : UndoId, (Key.Y, true, _) => RedoId,
            _ => -1,
        };
        if (action < 0) return;
        if (panel.IsInsideTree()) panel.AcceptEvent();
        StepAction(action);
    }

    /// <summary>A step dragged from its card is moved to before the card, or the "+", it is dropped on.</summary>
    void TakesDrops(Control on, TalkSlot slot, int step = 0) => on.SetDragForwarding(
        Callable.From<Vector2, Variant>(_ =>
        {
            if (step <= 0 || _talk is null) return default;
            on.SetDragPreview(new Label { Text = OwnTalkCards.Name(_talk, step) });
            return new Godot.Collections.Dictionary { [StepData] = step };
        }),
        Callable.From<Vector2, Variant, bool>((_, data) => DraggedStep(data) is { } moved && moved != step && _talk is not null
            && OwnTalk.Read(_talk.Write(), "").MoveTo(moved, slot.After, slot.Lane)),
        Callable.From<Vector2, Variant>((_, data) => Try(() =>
        {
            if (DraggedStep(data) is { } moved) ChangeOwn(talk => { talk.MoveTo(moved, slot.After, slot.Lane); return moved; });
        })));

    static int? DraggedStep(Variant data) => data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().TryGetValue(StepData, out var step) ? step.AsInt32() : null;

    /// <summary>Selects a step and scrolls it into view.</summary>
    void GoToOwn(int step)
    {
        if (!_ownPanels.TryGetValue(step, out var panel)) { _status.Text = "The step it goes on at is gone. Choose another on the right."; return; }
        GoTo(panel, _ => ChooseOwn(step));
    }

    /// <summary>Shows a step's fields on the right. What was typed for the one before is kept first.</summary>
    void ChooseOwn(int step)
    {
        CommitOwn();
        if (_talk is null) return;
        if (_ownPanels.TryGetValue(_ownStep, out var before) && IsInstanceValid(before)) before.Selected = false;
        _ownStep = _talk.Find(step) is null ? 0 : step;
        if (_ownPanels.TryGetValue(_ownStep, out var now) && IsInstanceValid(now)) now.Selected = true;
        else DrawOwn();
        FillOwn();
    }

    // ---- changing ----

    const int CopyId = 100, CutId = 101, PasteId = 102, DuplicateId = 103, UpId = 104, DownId = 105, DeleteId = 106, UndoId = 107, RedoId = 108;

    void ShowStepMenu()
    {
        _stepMenu.Clear();
        _stepMenu.AddItem("Cut", CutId);
        _stepMenu.AddItem("Copy", CopyId);
        _stepMenu.AddItem("Paste after", PasteId);
        _stepMenu.SetItemDisabled(2, OwnTalk.StepOf(DisplayServer.ClipboardGet()) is null);
        _stepMenu.AddItem("Duplicate", DuplicateId);
        _stepMenu.AddSeparator();
        _stepMenu.AddItem("Move up", UpId);
        _stepMenu.AddItem("Move down", DownId);
        _stepMenu.AddSeparator();
        _stepMenu.AddItem("Delete", DeleteId);
        _stepMenu.Position = DisplayServer.MouseGetPosition();
        _stepMenu.Popup();
    }

    void StepAction(int action)
    {
        if (action is UndoId or RedoId) { StepOwn(action == UndoId); return; }
        CommitOwn();
        if (_talk?.Find(_ownStep) is not { } step) return;
        int id = step.Id;
        switch (action)
        {
            case CopyId: DisplayServer.ClipboardSet(OwnTalk.Write(step)); break;
            case CutId: DisplayServer.ClipboardSet(OwnTalk.Write(step)); Delete(); break;
            case PasteId: Paste(new TalkSlot(id)); break;
            case DuplicateId:
                ChangeOwn(talk => { var copy = OwnTalk.StepOf(OwnTalk.Write(talk.Find(id)!))!; talk.Insert(copy, id); return copy.Id; });
                break;
            case UpId or DownId:
                if (_talk.Where(id) is { } at && (action == UpId ? at.At == 0 : at.At == at.Steps.Count - 1))
                    _status.Text = $"It is the {(action == UpId ? "first" : "last")} step here already. Drag its card to move it elsewhere.";
                else ChangeOwn(talk => { talk.Move(id, action == UpId ? -1 : 1); return id; });
                break;
            case DeleteId: Delete(); break;
        }

        void Delete()
        {
            // The one before it is chosen then, so that more can be deleted or added from there.
            var (steps, at) = _talk!.Where(id)!.Value;
            int next = at > 0 ? steps[at - 1].Id : steps.Count > 1 ? steps[1].Id : 0;
            var waiting = _talk.All().Count(other => other.To == id && other.Id != id);
            ChangeOwn(talk => { talk.Remove(id); return next; });
            if (waiting > 0) _status.Text = "Deleted. Another step went on at it, and is marked now: choose where it goes on.";
        }
    }

    void Paste(TalkSlot slot)
    {
        if (OwnTalk.StepOf(DisplayServer.ClipboardGet()) is not { } step) { _status.Text = "No step was copied. Copy one with Ctrl+C on its card."; return; }
        ChangeOwn(talk => { talk.Insert(step, slot.After, slot.Lane); return step.Id; });
    }

    void AddOwnStep(TalkDo kind, TalkSlot slot)
    {
        ChangeOwn(talk => { var step = talk.Make(kind); talk.Insert(step, slot.After, slot.Lane); return step.Id; });
        _ownFirst?.GrabFocus();
        if (_ownFirst is TextEdit text) text.SelectAll();
    }

    /// <summary>Makes a change of the conversation, writes it and shows it.</summary>
    /// <param name="change">Gives the step to choose after it.</param>
    void ChangeOwn(Func<OwnTalk, int> change)
    {
        CommitOwn();
        if (_talk is null) return;
        var made = OwnTalk.Read(_talk.Write(), "");
        int step = change(made);
        if (KeepOwn(made, step)) FillOwn();
    }

    /// <summary>Takes what is typed into the conversation.</summary>
    void CommitOwn()
    {
        if (_loading || _own is null || _talk is null || _ownTake is null) return;
        var made = OwnTalk.Read(_talk.Write(), "");
        _ownTake(made);
        KeepOwn(made, _ownStep);
    }

    bool KeepOwn(OwnTalk made, int step)
    {
        string before = _talk!.Write(), after = made.Write(), id = _own!;
        if (before == after) return false;
        // (with another text on disk than was read, the undo ends here: its steps were of that one)
        string? said = _ownFile.Write(_project, () => OwnTalks.Save(_project, id, after));
        if (said is not null) _ownHistory.Remove(id);
        ModFileWatch.Tell(said);
        var (done, undone) = HistoryOf(id);
        done.Add(new OwnEdit(before, after, _ownStep, step));
        undone.Clear();
        (_talk, _ownStep) = (made, step);
        _footer.Saved();
        EnableUndo();
        DrawOwn();
        _status.Text = Standing();
        return true;
    }

    (List<OwnEdit> Done, List<OwnEdit> Undone) HistoryOf(string id)
    {
        if (!_ownHistory.TryGetValue(id, out var history)) _ownHistory[id] = history = ([], []);
        return history;
    }

    void StepOwn(bool undo)
    {
        CommitOwn();
        if (_own is not { } id || _talk is null) return;
        if (_ownFile.Changed) { ReadOwnAgain(); return; }
        var (done, undone) = HistoryOf(id);
        var (from, to) = undo ? (done, undone) : (undone, done);
        if (from.Count == 0) return;
        var edit = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        string text = undo ? edit.Before : edit.After;
        OwnTalks.Save(_project, id, text);
        _ownFile.Took();
        _talk = OwnTalk.Read(text, OwnTalks.Shown(id));
        _ownStep = undo ? edit.StepBefore : edit.StepAfter;
        if (_talk.Find(_ownStep) is null) _ownStep = _talk.Steps.FirstOrDefault()?.Id ?? 0;
        DrawOwn();
        FillOwn();
        EnableUndo();
        _status.Text = undo ? "Undone." : "Done again.";
    }

    void EnableOwnUndo()
    {
        var (done, undone) = HistoryOf(_own!);
        _undo.Disabled = done.Count == 0;
        _redo.Disabled = undone.Count == 0;
    }

    // ---- what happens to the files ----

    /// <summary>Follows a change on disk of an own conversation, or of what its steps name.</summary>
    /// <returns>Whether the file was of concern only here.</returns>
    bool OwnFileChanged(string path)
    {
        var file = ModFiles.Of(path);
        if (file?.Kind == ModFileKind.Talk)
        {
            ListOwn();
            if (file.Name != _own || !_ownFile.Changed) return true;
            if (!File.Exists(OwnTalks.File(_project, _own))) { GoneOwn(); return true; }
            ModFileWatch.Leave(this);
            if (_ownFile.Changed) Try(ReadOwnAgain);
            return true;
        }
        if (_own is not null && (file?.Kind is ModFileKind.Flags or ModFileKind.Quest or ModFileKind.Item || path.EndsWith("/" + Cutscenes.FileName, StringComparison.Ordinal)))
        {
            _world = _world?.Again(_project);
            DrawOwn();
            // (the steps of a quest are in a list there, which what is typed elsewhere is not lost for)
            if (file?.Kind == ModFileKind.Quest && !HasKeyboard()) FillOwn();
            else SayFields();
        }
        return false;
    }

    bool HasKeyboard() => GetViewport()?.GuiGetFocusOwner() is { } field && IsAncestorOf(field);

    void ReadOwnAgain()
    {
        string id = _own!;
        _ownFile.Took();
        _ownHistory.Remove(id);
        _ownTake = null;
        OwnTalk talk;
        try { talk = OwnTalks.Read(_project, id); }
        catch (InvalidOperationException ex)
        {
            // (what cannot be read is not shown as it was, and nothing is written over it)
            LeaveOwn(keep: false);
            _status.Text = $"{OwnTalks.Shown(id)} was changed outside this tab. {ex.Message}";
            return;
        }
        _talk = talk;
        if (_talk.Find(_ownStep) is null) _ownStep = _talk.Steps.FirstOrDefault()?.Id ?? 0;
        DrawOwn();
        FillOwn();
        EnableUndo();
        _status.Text = $"{OwnTalks.Shown(id)} was changed outside this tab, so it was read again.";
    }

    void GoneOwn()
    {
        string id = _own!;
        _ownHistory.Remove(id);
        LeaveOwn(keep: false);
        _status.Text = $"{OwnTalks.Shown(id)} was deleted.";
    }

    void IModFileUser.ModFileMoved(string from, string to)
    {
        if (ModFiles.Of(from) is not { Kind: ModFileKind.Talk } was)
        {
            if (ModFiles.Of(to)?.Kind == ModFileKind.Talk) ListOwn();
            return;
        }
        if (ModFiles.Of(to) is not { Kind: ModFileKind.Talk } now) { if (was.Name == _own) GoneOwn(); ListOwn(); return; }
        if (_ownHistory.Remove(was.Name, out var history)) _ownHistory[now.Name] = history;
        if (was.Name == _own)
        {
            _own = now.Name;
            _ownFile.Took(OwnTalks.File(_project, _own));
            _title.Text = _own;
            FillOwn();
        }
        ListOwn();
    }

    void IModFileUser.ModFileRemoved(string path)
    {
        string mine = _own is null ? "" : "res://" + OwnTalks.Shown(_own);
        if (_own is not null && (path == mine || path.EndsWith('/') && mine.StartsWith(path, StringComparison.Ordinal))) GoneOwn();
        ListOwn();
    }
}
