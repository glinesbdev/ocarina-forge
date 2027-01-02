using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The author's steps in the Forge tab, in a conversation of their own (<see cref="OwnTalks"/>) or in one of the game's
/// (<see cref="GameTalkEdit"/>): their cards, what the menu and the keys do with them, and how a change is written and undone. The
/// fields are in DialogWorkspace.OwnFields.cs. Every change is written to <c>mod/talks/&lt;id&gt;.json</c> or
/// <c>mod/flows/&lt;flow&gt;.edit.json</c> as it is made, and Undo writes what was there before it.
/// </summary>
public partial class DialogWorkspace
{
    const string StepData = "forge_talk_step";

    static readonly (TalkDo Do, string Text, string Icon)[] s_kinds =
    [
        (TalkDo.Say, "A line of text", "Label"), (TalkDo.Ask, "A question with answers", "Help"),
        (TalkDo.Once, "The first time, and after that", "VcsBranches"), (TalkDo.If, "One way or another, by a flag, a quest, the hour or what Link has", "VcsBranches"),
        (TalkDo.Set, "A flag to turn on or off, or a number", "Edit"), (TalkDo.Give, "An item for Link", "Play"),
        (TalkDo.Rupees, "Rupees to give or take", "Play"), (TalkDo.Quest, "A quest to move on", "Edit"), (TalkDo.Balloon, "A text balloon", "Notification"),
        (TalkDo.Cutscene, "A cutscene, which ends it", "Play"), (TalkDo.Goto, "Go on at another step", "ArrowRight"),
        (TalkDo.End, "The end", "Stop"),
    ];

    readonly PopupMenu _stepMenu = new() { Name = "StepMenu" };

    /// <summary>The own conversation shown, or null while one of the game's is.</summary>
    string? _own;
    /// <summary>The steps of the one shown: an own conversation, or the changes of one of the game's.</summary>
    OwnTalk? _talk;
    /// <summary>The chosen step, or 0 for none. In a conversation of the game's a number below 0 is a place the author put steps at.</summary>
    int _ownStep;
    readonly OpenCopy _ownFile = new();
    readonly Dictionary<int, ForgeCard> _ownPanels = [];
    List<TalkProblem> _ownProblems = [];
    bool _ownDrawing;

    /// <summary>What was done to each conversation and what was undone, as all of it before and after.</summary>
    readonly Dictionary<ForgeDocument, (List<OwnEdit> Done, List<OwnEdit> Undone)> _ownHistory = [];

    sealed record OwnEdit(OwnTalk Before, OwnTalk After, int StepBefore, int StepAfter, int GameBefore, int GameAfter);

    /// <summary>What the fields offer of the game's, read apart from the editor. Null until it is.</summary>
    sealed record OwnNames(string Dump, DumpFolder Folder, TalkWorld World, List<(string Name, string Note)> Maps, List<string> Characters);
    OwnNames? _names;
    bool _naming;
    TalkWorld? _world;

    void ShowInFileSystem() => EditorInterface.Singleton.SelectFile("res://" + OwnTalks.Shown(_own!));

    /// <summary>Makes a copy of the own conversation shown, and opens it.</summary>
    internal void DuplicateTalk() => Try(() =>
    {
        if (_own is null) return;
        CommitOwn();
        string id = OwnTalks.NewId(_project, _own);
        // (the characters go on saying the one that is copied)
        var copy = OwnTalks.Read(_project, _own);
        copy.Characters = null;
        OwnTalks.Save(_project, id, copy);
        OpenOwn(id);
    });

    // ---- opening and leaving ----

    /// <summary>Opens a conversation of the author's own: what FileSystem and the other editors ask for.</summary>
    public void OpenTalk(string id)
    {
        try { OpenOwn(id); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { Cannot(id, $"{ex.Message}\nIt is not in the mod until it can be read."); }
    }

    void OpenOwn(string id)
    {
        RememberPlace();
        CommitOwn();
        var talk = OwnTalks.Read(_project, id);
        Forget();
        _own = id;
        _talk = Held(talk);
        _ownStep = _talk.Steps.FirstOrDefault()?.Id ?? 0;
        _ownFile.Took(OwnTalks.File(_project, id));
        _title.Text = id;
        OwnShown(true);
        LoadNames();
        Look();
        DrawNow();
        FillOwn();
        EnableUndo();
        MarkFound();
        _status.Text = Standing();
        Turned?.Invoke(Document!);
    }

    /// <summary>A conversation as it was just read, or as this tab left it when that is the same: then it can still be undone.</summary>
    OwnTalk Held(OwnTalk read)
    {
        if (!_ownHistory.TryGetValue(Document!, out var history)) return read;
        if ((history.Done.LastOrDefault()?.After ?? history.Undone.LastOrDefault()?.Before) is { } left && left.Write() == read.Write()) return left;
        _ownHistory.Remove(Document!);
        return read;
    }

    void OwnShown(bool own)
    {
        _startsAt.Visible = _entries.Visible = _result.Visible = !own;
        if (FindChild("SelectedCard", true, false) is Control selected) selected.Visible = !own;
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
            if (_talk is null) return;
            _world = _names.World.Again(_project);
            // (only what is said of the fields: they may be in use)
            if (_own is not null || _talk.Steps.Count > 0 || Game is { Values.Count: > 0 }) DrawOwn();
            if (_own is not null) SayOfCharacters();
        }).CallDeferred());
    }

    /// <summary>What the status line says of the conversation as it is.</summary>
    string Standing()
    {
        int wrong = _ownProblems.Count(problem => problem.Stops) + _valueProblems.Count;
        string unfinished = $"{(wrong == 1 ? "One thing is" : $"{wrong} things are")} still to finish, marked on the cards. ";
        if (_own is not null) return wrong == 0 ? "Click a card to change it, or a + to add a step. It goes into the next export." : unfinished + "Until then an export leaves this conversation out.";
        if (_flow is null || _entries.Selected < 0) return _flow?.CannotChange ?? "";
        return (_result.ButtonPressed ? "This is the conversation with your changes. Turn that off below to go on changing it."
            : _flow.CannotChange ?? (wrong == 0 ? "Click a + to add something of yours, or a card to change it." : unfinished + "Until then an export leaves those places out."))
            + $" {_shownSteps} steps from {_entries.GetItemText(_entries.Selected)}.";
    }

    // ---- the cards ----

    /// <summary>Draws the cards at the end of the frame: the card that was just clicked is still needed until then.</summary>
    void DrawOwn()
    {
        if (_talk is null) return;
        Look();
        SayOwnProblems();
        if (_ownDrawing) return;
        _ownDrawing = true;
        CallDeferred(MethodName.DrawOwnCards);
    }

    async void DrawOwnCards()
    {
        _ownDrawing = false;
        if (_talk is null) return;
        int up = _scroll.ScrollVertical, across = _scroll.ScrollHorizontal, went = _went;
        bool focused = GetViewport().GuiGetFocusOwner() is { } focus && _canvas.IsAncestorOf(focus);
        Try(DrawNow);
        if (focused && _ownPanels.TryGetValue(_ownStep, out var chosen)) chosen.GrabFocus();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this) || went != _went) return;
        _scroll.ScrollVertical = up;
        _scroll.ScrollHorizontal = across;
    }

    PanelContainer OwnPanel(DialogCard card, TalkSlot slot)
    {
        var panel = GameCard(card);
        panel.Name = card.Step > 0 ? $"OwnCard{card.Step}" : "OwnEnd";
        TakesDrops(panel, _ => slot, card.Step);
        if (card.Step <= 0)
        {
            panel.Badge.Visible = false;
            bool last = _endings.TryGetValue(card, out int place);
            panel.TooltipText = last ? "What comes after yours. Click to change it on the right." : card.Kind == CardKind.Join ? "What comes after this way: the step below the question." : "";
            if (last) panel.GuiInput += new NotKept<InputEvent>(input => Try(() => OwnInput(panel, place, input))).Do;
            return panel;
        }
        panel.Badge.Visible = true;
        panel.Badge.Set(ForgeStatus.Documented, "Yours", "A step of yours. Click it to change it on the right.", "Edit");
        panel.TooltipText = card.Kind == CardKind.Goto ? "Double-click to go to that step" : card.Name;
        Takes(panel, card.Step);
        return panel;
    }

    /// <summary>A card of the author's answers clicks and keys, and says what is wrong with its step or place.</summary>
    void Takes(ForgeCard panel, int step)
    {
        _ownPanels[step] = panel;
        var problems = _ownProblems.Where(problem => problem.Step == step).ToList();
        if (problems.Count > 0)
        {
            bool stops = problems.Any(problem => problem.Stops);
            panel.Badge.Visible = true;
            panel.Badge.Set(stops ? ForgeStatus.Error : ForgeStatus.Preview, stops ? "Not finished" : "Look", string.Join("\n", problems.Select(problem => problem.Text)));
        }
        panel.FocusMode = FocusModeEnum.Click;
        panel.GuiInput += new NotKept<InputEvent>(input => Try(() => OwnInput(panel, step, input))).Do;
    }

    void OwnInput(Control panel, int step, InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } click)
        {
            if (click.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
            if (_picking != 0) { _status.Text = "That step is one of yours. Click one of the game's, or choose yours in the list on the right. Escape leaves it as it is."; return; }
            ChooseOwn(step);
            if (click.ButtonIndex == MouseButton.Right) ShowStepMenu();
            else if (click.DoubleClick && _talk?.Find(step) is { Do: TalkDo.Goto } goes) Follow(goes);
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
    void TakesDrops(Control on, Func<OwnTalk, TalkSlot> slot, int step = 0) => on.SetDragForwarding(
        Callable.From<Vector2, Variant>(_ =>
        {
            if (step <= 0 || _talk is null) return default;
            on.SetDragPreview(new Label { Text = OwnTalkCards.Name(_talk, step) });
            return new Godot.Collections.Dictionary { [StepData] = step };
        }),
        Callable.From<Vector2, Variant, bool>((_, data) => DraggedStep(data) is { } moved && moved != step && _talk?.Copy() is { } tried && MoveTo(tried, moved, slot)),
        Callable.From<Vector2, Variant>((_, data) => Try(() =>
        {
            if (DraggedStep(data) is { } moved) ChangeOwn(talk => { MoveTo(talk, moved, slot); return moved; });
        })));

    static bool MoveTo(OwnTalk talk, int step, Func<OwnTalk, TalkSlot> slot)
    {
        var (after, lane) = slot(talk);
        return talk.MoveTo(step, after, lane);
    }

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
        if (_selected is not null && IsInstanceValid(_selected)) Mark(_selected, false);
        (_selected, _gameStep) = (null, -1);
        if (_ownPanels.TryGetValue(_ownStep, out var now) && IsInstanceValid(now)) now.Selected = true;
        else DrawOwn();
        SayDetail();
        FillOwn();
    }

    // ---- changing ----

    const int CopyId = 100, CutId = 101, PasteId = 102, DuplicateId = 103, UpId = 104, DownId = 105, DeleteId = 106, UndoId = 107, RedoId = 108;

    void ShowStepMenu()
    {
        _stepMenu.Clear();
        // (a place is no step: what is in it can be copied)
        bool step = _ownStep > 0;
        if (step)
        {
            _stepMenu.AddItem("Cut", CutId);
            _stepMenu.AddItem("Copy", CopyId);
        }
        _stepMenu.AddItem(step ? "Paste after" : "Paste", PasteId);
        _stepMenu.SetItemDisabled(_stepMenu.GetItemIndex(PasteId), OwnTalk.StepOf(DisplayServer.ClipboardGet()) is null);
        if (step) _stepMenu.AddItem("Duplicate", DuplicateId);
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
            case CopyId or CutId or DuplicateId when id < 0: _status.Text = "This is where your steps are, and no step. Copy the steps in it."; break;
            case CopyId: DisplayServer.ClipboardSet(OwnTalk.Write(step)); break;
            case CutId: DisplayServer.ClipboardSet(OwnTalk.Write(step)); Delete(); break;
            case PasteId: Paste(_ => id < 0 ? new TalkSlot(id, 0) : new TalkSlot(id)); break;
            case DuplicateId:
                ChangeOwn(talk => { var copy = OwnTalk.StepOf(OwnTalk.Write(talk.Find(id)!))!; talk.Insert(copy, id); return copy.Id; });
                break;
            case UpId or DownId when id < 0:
                if (!_talk.Copy().Move(id, action == UpId ? -1 : 1)) _status.Text = $"It is the {(action == UpId ? "first" : "last")} at this place already.";
                else ChangeOwn(talk => { talk.Move(id, action == UpId ? -1 : 1); return id; });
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
            int next = id < 0 ? 0 : at > 0 ? steps[at - 1].Id : steps.Count > 1 ? steps[1].Id : Game?.PlaceOf(id)?.Id ?? 0;
            var waiting = _talk.All().Count(other => other.To == id && other.Id != id);
            ChangeOwn(talk => { talk.Remove(id); return next; });
            if (waiting > 0) _status.Text = "Deleted. Another step went on at it, and is marked now: choose where it goes on.";
        }
    }

    void Paste(Func<OwnTalk, TalkSlot> slot)
    {
        if (OwnTalk.StepOf(DisplayServer.ClipboardGet()) is not { } step) { _status.Text = "No step was copied. Copy one with Ctrl+C on its card."; return; }
        ChangeOwn(talk => { var (after, lane) = slot(talk); talk.Insert(step, after, lane); return step.Id; });
    }

    void AddOwnStep(TalkDo kind, Func<OwnTalk, TalkSlot> slot)
    {
        ChangeOwn(talk => { var (after, lane) = slot(talk); var step = talk.Make(kind); talk.Insert(step, after, lane); return step.Id; });
        _ownFirst?.GrabFocus();
        if (_ownFirst is TextEdit text) text.SelectAll();
    }

    /// <summary>Makes a change of the conversation, writes it and shows it.</summary>
    /// <param name="change">Gives the step to choose after it.</param>
    void ChangeOwn(Func<OwnTalk, int> change)
    {
        CommitOwn();
        if (_talk is null) return;
        var made = _talk.Copy();
        int step = change(made);
        made.Tidy();
        if (KeepOwn(made, step)) FillOwn();
    }

    /// <summary>Takes what is typed into the conversation.</summary>
    void CommitOwn()
    {
        if (_talk is null || _ownTake is null) return;
        var made = _talk.Copy();
        TakeTyped(made);
        bool wasNumber = _talk.Find(_ownStep)?.Number is not null;
        if (!KeepOwn(made, _ownStep)) return;
        // (a flag that holds a number has other fields than one that is on or off, and the field that is left is still needed now)
        if (_talk.Find(_ownStep)?.Number is not null != wasNumber) Callable.From(() => { if (IsInstanceValid(this)) FillOwn(); }).CallDeferred();
    }

    bool KeepOwn(OwnTalk made, int step)
    {
        string before = _talk!.Write(), after = made.Write();
        if (before == after) return false;
        if (made.Find(step) is null) step = 0;
        // (with another text on disk than was read, the undo ends here: its steps were of that one)
        string? said;
        try { said = _ownFile.Write(_project, () => Save(after)); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { _footer.NotSaved(ex.Message); throw; }
        if (said is not null) _ownHistory.Remove(Document!);
        ModFileWatch.Tell(said);
        var (done, undone) = HistoryOf(Document!);
        // (a new step of the author's is chosen then, and no longer the game's card)
        int game = step == 0 ? _gameStep : -1;
        done.Add(new OwnEdit(_talk, made, _ownStep, step, _gameStep, game));
        undone.Clear();
        (_talk, _ownStep, _gameStep) = (made, step, game);
        _footer.Saved();
        EnableUndo();
        DrawOwn();
        _status.Text = Standing();
        KeepStart();
        return true;
    }

    void Save(string text)
    {
        if (_own is { } id) OwnTalks.Save(_project, id, text);
        else Conversations.Save(_project, _flow!.Name, text);
    }

    (List<OwnEdit> Done, List<OwnEdit> Undone) HistoryOf(ForgeDocument document)
    {
        if (!_ownHistory.TryGetValue(document, out var history)) _ownHistory[document] = history = ([], []);
        return history;
    }

    void StepOwn(bool undo)
    {
        CommitOwn();
        if (_talk is null) return;
        if (_ownFile.Changed) { ReadOwnAgain(); return; }
        var (done, undone) = HistoryOf(Document!);
        var (from, to) = undo ? (done, undone) : (undone, done);
        if (from.Count == 0) return;
        var edit = from[^1];
        var made = undo ? edit.Before : edit.After;
        Save(made.Write());
        _ownFile.Took();
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        _talk = made;
        (_ownStep, _gameStep) = undo ? (edit.StepBefore, edit.GameBefore) : (edit.StepAfter, edit.GameAfter);
        if (_talk.Find(_ownStep) is null) _ownStep = FirstOwn();
        DrawOwn();
        FillOwn();
        EnableUndo();
        _status.Text = undo ? "Undone." : "Done again.";
    }

    /// <summary>The step to choose where nothing else is: the first of an own conversation. None in one of the game's.</summary>
    int FirstOwn() => _own is not null ? _talk!.Steps.FirstOrDefault()?.Id ?? 0 : 0;

    /// <summary>The first step at a place, or the place itself when none is there.</summary>
    static int First(TalkStep part) => part.Then is [var first, ..] ? first.Id : part.Id;

    void EnableUndo()
    {
        var history = Document is { } document ? _ownHistory.GetValueOrDefault(document) : default;
        _undo.Disabled = history.Done is not { Count: > 0 };
        _redo.Disabled = history.Undone is not { Count: > 0 };
    }

    // ---- what happens to the files ----

    /// <summary>Follows a change on disk of the conversation shown, or of what its steps name. What is typed is kept first.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        var file = ModFiles.Of(path);
        if (_talk is null) return;
        if (file?.Kind is ModFileKind.Talk or ModFileKind.Conversation)
        {
            if (file.Kind != (_own is null ? ModFileKind.Conversation : ModFileKind.Talk) || file.Name != Document!.Name || !_ownFile.Changed) return;
            if (_own is not null && !File.Exists(OwnTalks.File(_project, _own))) { GoneOwn(); return; }
            ModFileWatch.Leave(this);
            if (_ownFile.Changed) Try(ReadOwnAgain);
            return;
        }
        if (file?.Kind is not (ModFileKind.Flags or ModFileKind.Quest or ModFileKind.Item) && !path.EndsWith("/" + Cutscenes.FileName, StringComparison.Ordinal)) return;
        _world = _world?.Again(_project);
        DrawOwn();
        // (the steps of a quest are in a list there, which what is typed elsewhere is not lost for)
        if (file?.Kind == ModFileKind.Quest && !HasKeyboard()) FillOwn();
        else SayFields();
    }

    bool HasKeyboard() => GetViewport()?.GuiGetFocusOwner() is { } field && IsAncestorOf(field);

    void ReadOwnAgain()
    {
        string shown = _own is { } id ? OwnTalks.Shown(id) : $"mod/{Conversations.Folder}/{_flow!.Name}{Conversations.Suffix}";
        _ownFile.Took();
        _ownHistory.Remove(Document!);
        EnableUndo();
        if (_own is null)
        {
            var (edit, problems) = Conversations.Read(_project, _flow!.Name);
            // (what cannot be read is not drawn as if the project changed nothing, and nothing is written over it)
            if (problems.Count > 0) { _status.Text = $"{shown} was changed outside this tab. {string.Join(" ", problems)}"; return; }
            var flow = _flow;
            _talk = new GameTalkEdit(edit, step => GameTalkExport.Plain(flow, step));
            _ownStep = 0;
        }
        else
        {
            OwnTalk talk;
            try { talk = OwnTalks.Read(_project, _own); }
            catch (InvalidOperationException ex)
            {
                // (what cannot be read is not shown as it was, and nothing is written over it)
                string name = _own;
                PutAway(keep: false);
                _title.Text = name;
                _status.Text = $"{shown} was changed outside this tab. {ex.Message}\nIt is not in the mod until it can be read.";
                return;
            }
            _talk = talk;
            if (_talk.Find(_ownStep) is null) _ownStep = FirstOwn();
        }
        _ownTake = null;
        DrawOwn();
        FillOwn();
        _status.Text = $"{shown} was changed outside this tab, so it was read again.";
    }

    void GoneOwn()
    {
        string id = _own!;
        var gone = Document!;
        _ownHistory.Remove(gone);
        PutAway(keep: false);
        _status.Text = $"{OwnTalks.Shown(id)} was deleted.";
        Gone?.Invoke(gone);
    }

    void IModFileUser.ModFileMoved(string from, string to)
    {
        if (ModFiles.Of(from) is not { Kind: ModFileKind.Talk } was) return;
        if (ModFiles.Of(to) is not { Kind: ModFileKind.Talk } now) { if (was.Name == _own) GoneOwn(); return; }
        if (_ownHistory.Remove(new(DocumentKind.Talk, was.Name), out var history)) _ownHistory[new(DocumentKind.Talk, now.Name)] = history;
        if (was.Name == _own)
        {
            _own = now.Name;
            _ownFile.Took(OwnTalks.File(_project, _own));
            _title.Text = _own;
            FillOwn();
        }
    }

    void IModFileUser.ModFileRemoved(string path)
    {
        string mine = _own is null ? "" : "res://" + OwnTalks.Shown(_own);
        if (_own is not null && (path == mine || path.EndsWith('/') && mine.StartsWith(path, StringComparison.Ordinal))) GoneOwn();
    }
}
