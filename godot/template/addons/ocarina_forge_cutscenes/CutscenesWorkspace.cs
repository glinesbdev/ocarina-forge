using System.Globalization;
using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Cutscenes tab: the mod's own cutscenes on the left, the shots and spoken lines of the chosen one in the middle, and a
/// preview on the right that shows them in the map open in the 3D tab. A shot's views are taken from the 3D tab's camera.
/// What is made here is written as scripts (<see cref="Cutscenes"/>) as it is changed.
/// </summary>
public partial class CutscenesWorkspace : HSplitContainer
{
    /// <summary>How far ahead of a taken camera the point it looks at is, in metres: about where what it films stands.</summary>
    const float LookAhead = 5;

    readonly ItemList _scenes = new() { Name = "Scenes", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly ForgeButton _new = ForgeUi.Button(ForgeButtonKind.Primary, "New cutscene", "Add", "Make a cutscene", "NewCutscene");
    readonly ForgeButton _copy = ForgeUi.Button(ForgeButtonKind.Icon, "", "Duplicate", "Duplicate this cutscene", "CopyCutscene");
    readonly ForgeButton _delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Delete this cutscene (undo brings it back)", "DeleteCutscene");
    readonly ForgeButton _undo = ForgeUi.Button(ForgeButtonKind.Icon, "", "UndoRedo", "Undo the last change", "Undo");
    readonly ForgeButton _redo = ForgeUi.Button(ForgeButtonKind.Icon, "", "Redo", "Redo the change that was undone", "Redo");
    readonly ForgeButton _addShot = ForgeUi.Button(ForgeButtonKind.Primary, "Add a shot", "Add", "Add a shot after the last one", "AddShot");
    readonly VBoxContainer _shots = new() { Name = "Shots", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly ForgeFooter _footer = new();
    readonly Label _status = ForgeUi.Hint("");
    readonly Label _use = ForgeUi.Hint("");

    readonly SubViewport _view = new()
    {
        Name = "PreviewView", RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible, HandleInputLocally = false, GuiDisableInput = true,
    };
    // (the editor draws its grid and handles on the layers over 20)
    readonly Camera3D _camera = new() { Name = "PreviewCamera", Far = 8000, CullMask = 0xFFFFF };
    readonly ColorRect _topBar = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
    readonly ColorRect _bottomBar = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
    readonly PanelContainer _lineBox = new() { Name = "LineBox", MouseFilter = MouseFilterEnum.Ignore };
    readonly Label _speaker = new() { Name = "Speaker" };
    readonly Label _said = new() { Name = "Said", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label _nothing = new()
    {
        Name = "Nothing", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
    };
    readonly ForgeButton _play = ForgeUi.Button(ForgeButtonKind.Secondary, "Play", "Play", "Play it here, in the map open in the 3D tab", "PlayPreview");
    readonly HSlider _time = new() { Name = "Time", MinValue = 0, Step = 0.01, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    readonly Label _clock = new() { Name = "Clock" };
    readonly CheckButton _live = new()
    {
        Name = "Live", Text = "Show the 3D tab's view",
        TooltipText = "Shows what Use this view would take now, in place of the cutscene.",
    };

    sealed record ShotCard(ForgeCard Card, ForgeError Error);

    string _project = "";
    List<Cutscene> _all = [];
    readonly List<List<Cutscene>> _done = [], _undone = [];
    readonly List<ShotCard> _cards = [];
    ForgeError? _sceneError;
    int _chosen = -1;
    bool _building, _playing, _loaded;

    Cutscene? Chosen => _chosen >= 0 && _chosen < _all.Count ? _all[_chosen] : null;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Cutscenes";
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new ForgePanel("Cutscenes") { CustomMinimumSize = new Vector2(ForgeUi.Px(230), 0), SizeFlagsHorizontal = SizeFlags.Fill };
        left.Tools.AddChild(_copy);
        left.Tools.AddChild(_delete);
        left.Content.AddChild(_scenes);
        left.Content.AddChild(_new);
        AddChild(left);

        var rest = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(rest);
        var middle = new ForgePanel("Shots") { CustomMinimumSize = new Vector2(ForgeUi.Px(600), 0) };
        middle.Tools.AddChild(_undo);
        middle.Tools.AddChild(_redo);
        middle.Tools.AddChild(ForgeUi.Divider());
        middle.Tools.AddChild(_addShot);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Reserve,
        };
        _shots.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        scroll.AddChild(_shots);
        middle.Content.AddChild(scroll);
        middle.Content.AddChild(_status);
        middle.SetFooter(_footer);
        rest.AddChild(middle);
        rest.AddChild(BuildPreview());

        _new.Pressed += () => Try(() =>
        {
            // A new one is of the map that is open, if one is.
            var made = Cutscenes.New(_all, OpenMap()?.Map ?? "");
            Change([.. _all, made], _all.Count);
        });
        _copy.Pressed += () => Try(() =>
        {
            if (Chosen is not { } scene) return;
            var list = _all.ToList();
            list.Insert(_chosen + 1, scene with { Name = Cutscenes.FreeName(_all, scene.Name) });
            Change(list, _chosen + 1);
        });
        _delete.Pressed += () => Try(() =>
        {
            if (Chosen is not null) Change([.. _all.Where((_, i) => i != _chosen)], Math.Min(_chosen, _all.Count - 2));
        });
        _addShot.Pressed += () => Try(() => Edit(scene => scene with { Shots = [.. scene.Shots, new CutShot(3)] }));
        _undo.Pressed += () => Try(() => Step(_done, _undone));
        _redo.Pressed += () => Try(() => Step(_undone, _done));
        _scenes.ItemSelected += index => Try(() => Choose((int)index));
        _play.Pressed += () => Play(!_playing);
        _time.ValueChanged += _ =>
        {
            if (!_building) _live.ButtonPressed = false;
            Picture();
        };
        _time.DragStarted += () => Play(false);
        _live.Toggled += on =>
        {
            if (on) Play(false);
            Picture();
        };
        VisibilityChanged += () => { if (!IsVisibleInTree()) Play(false); };
    }

    Control BuildPreview()
    {
        var panel = new ForgePanel("Preview") { CustomMinimumSize = new Vector2(ForgeUi.Px(320), 0) };
        var frame = new AspectRatioContainer
        {
            Ratio = 16f / 9, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AlignmentVertical = AspectRatioContainer.AlignmentMode.Begin,
        };
        var stack = new Control { Name = "Picture", ClipContents = true };
        var holder = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
        holder.SetAnchorsPreset(LayoutPreset.FullRect);
        _view.AddChild(_camera);
        holder.AddChild(_view);
        stack.AddChild(holder);
        // The same shares of the picture as the player's own (130 and 160 of 1080): cutscenes-player.generated.tsx.
        Place(_topBar, 0, 0, 1, 130f / 1080);
        Place(_bottomBar, 0, 950f / 1080, 1, 1);
        stack.AddChild(_topBar);
        stack.AddChild(_bottomBar);
        _lineBox.AddThemeStyleboxOverride("panel", ForgeUi.Box(new Color(0, 0, 0, 0.72f), new Color(0, 0, 0, 0)));
        var words = new VBoxContainer();
        _speaker.AddThemeColorOverride("font_color", new Color("ffd98a"));
        _said.AddThemeColorOverride("font_color", Colors.White);
        words.AddChild(_speaker);
        words.AddChild(_said);
        _lineBox.AddChild(words);
        Place(_lineBox, 0.18f, 920f / 1080, 0.82f, 920f / 1080);
        _lineBox.GrowVertical = GrowDirection.Begin;
        stack.AddChild(_lineBox);
        _nothing.SetAnchorsPreset(LayoutPreset.FullRect);
        stack.AddChild(_nothing);
        frame.AddChild(stack);
        panel.Content.AddChild(frame);
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        bar.AddChild(_play);
        bar.AddChild(_time);
        bar.AddChild(_clock);
        panel.Content.AddChild(bar);
        panel.Content.AddChild(_live);
        panel.Content.AddChild(_use);
        return panel;

        static void Place(Control control, float left, float top, float right, float bottom) =>
            (control.AnchorLeft, control.AnchorTop, control.AnchorRight, control.AnchorBottom) = (left, top, right, bottom);
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _status.Text = ex.Message;
            if (ex is not InvalidOperationException) _footer.NotSaved(ex.Message);
        }
    }

    // ---- showing and keeping ----

    /// <summary>The tab came to the front: the file is read (another program or a revert may have changed it).</summary>
    public void Shown() => Try(() =>
    {
        _project = ProjectSettings.GlobalizePath("res://");
        // (a file that cannot be read leaves nothing to edit, so that no change is written over it)
        _new.Disabled = true;
        bool refreshed = Cutscenes.Refresh(_project);
        var read = Cutscenes.Read(_project).Scenes;
        _new.Disabled = false;
        if (!_loaded || !SameAs(read, _all))
        {
            _done.Clear();
            _undone.Clear();
            _all = read;
            _loaded = true;
            _chosen = Math.Clamp(_chosen, _all.Count > 0 ? 0 : -1, _all.Count - 1);
            Rebuild();
            _status.Text = refreshed ? "The scripts were made by another version of Forge, so they were written again. Export the mod to play them." : "";
        }
        Picture();
    });

    static bool SameAs(List<Cutscene> one, List<Cutscene> other) => Cutscenes.Compile(one) == Cutscenes.Compile(other)
        && System.Text.Json.JsonSerializer.Serialize(one) == System.Text.Json.JsonSerializer.Serialize(other);

    /// <summary>What is typed in a box and not yet kept is kept.</summary>
    public void Flush()
    {
        if (IsInsideTree() && GetViewport()?.GuiGetFocusOwner() is LineEdit typed && IsAncestorOf(typed)) typed.ReleaseFocus();
    }

    void Choose(int index)
    {
        if (index == _chosen) return;
        Play(false);
        _chosen = index;
        SetTime(0);
        Rebuild();
        Picture();
    }

    /// <summary>Puts other cutscenes in place of the ones there are, with an undo step, saves and draws them.</summary>
    void Change(List<Cutscene> all, int choose, bool draw = true)
    {
        _done.Add(_all);
        _undone.Clear();
        _all = all;
        _chosen = choose;
        Save();
        if (draw) Rebuild(); else Check();
        Picture();
    }

    void Edit(Func<Cutscene, Cutscene> make, bool draw = true)
    {
        if (_building || Chosen is not { } scene) return;
        var made = make(scene);
        if (ReferenceEquals(made, scene)) return;
        Change([.. _all.Select((item, i) => i == _chosen ? made : item)], _chosen, draw);
    }

    void EditShot(int at, Func<CutShot, CutShot> make, bool draw = true) =>
        Edit(scene => scene with { Shots = [.. scene.Shots.Select((shot, i) => i == at ? make(shot) : shot)] }, draw);

    void EditLine(int at, int line, Func<CutLine, CutLine> make) =>
        EditShot(at, shot => shot with { Lines = [.. shot.AllLines.Select((item, i) => i == line ? make(item) : item)] }, draw: false);

    void Step(List<List<Cutscene>> from, List<List<Cutscene>> to)
    {
        if (from.Count == 0) return;
        Play(false);
        to.Add(_all);
        _all = from[^1];
        from.RemoveAt(from.Count - 1);
        _chosen = Math.Clamp(_chosen, _all.Count > 0 ? 0 : -1, _all.Count - 1);
        Save();
        Rebuild();
        Picture();
    }

    void Save()
    {
        var (written, message) = Cutscenes.Save(_project, _all);
        _status.Text = message;
        if (written) _footer.Saved(); else _footer.NotSaved(message);
    }

    // ---- drawing ----

    void Rebuild()
    {
        _building = true;
        _scenes.Clear();
        foreach (var scene in _all) _scenes.AddItem(scene.Name.Trim().Length > 0 ? scene.Name : "(no name)");
        if (_chosen >= 0 && _chosen < _all.Count) _scenes.Select(_chosen);
        foreach (var child in _shots.GetChildren())
        {
            _shots.RemoveChild(child);
            child.QueueFree();
        }
        _cards.Clear();
        _sceneError = null;
        if (Chosen is { } chosen)
        {
            _shots.AddChild(BuildScene(chosen));
            for (int i = 0; i < chosen.Shots.Count; i++) _shots.AddChild(BuildShot(chosen, i));
        }
        else
            _shots.AddChild(ForgeUi.Hint("A cutscene is a few camera shots, with lines a character says. Make one with New cutscene, then open a map in the "
                + "3D tab, look at what a shot should show, and take that view here. A block or a script plays it in the game."));
        _building = false;
        Check();
    }

    ForgeCard BuildScene(Cutscene scene)
    {
        var card = new ForgeCard(scene.Name, placeholder: "Name this cutscene") { Name = "Scene" };
        card.SetIcon("Camera3D", ForgeUi.Accent);
        Typed(card.NameEdit!, text =>
        {
            string was = scene.Name;
            Edit(now => { was = now.Name; return now.Name == text ? now : now with { Name = text }; }, draw: false);
            if (_chosen < _scenes.ItemCount && Chosen is { } named) _scenes.SetItemText(_chosen, named.Name.Trim().Length > 0 ? named.Name : "(no name)");
            // The blocks that play it say the new name.
            if (was != text && Chosen is { } renamed && Cutscenes.ProblemsOf(renamed, _all).All(item => item.Shot >= 0)
                && Blocks.RenameCutscene(_project, was, text)) _status.Text += " The blocks that name it say the new name.";
        });
        var row = Row(card.Body);
        row.AddChild(new Label { Text = "Map" });
        var map = new LineEdit
        {
            Name = "Map", Text = scene.Map, PlaceholderText = "wherever Link is", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "The game's name of the map its views are of, set as the first view is taken. It plays in that map only.",
        };
        Typed(map, text => Edit(now => now.Map == text ? now : now with { Map = text }, draw: false));
        row.AddChild(map);
        var bars = new CheckBox { Name = "Bars", Text = "Black bars", ButtonPressed = scene.Bars, TooltipText = "Black bars above and below the picture, in a cutscene without lines" };
        bars.Toggled += on => Try(() => Edit(now => now with { Bars = on }, draw: false));
        row.AddChild(bars);
        var skip = new CheckBox { Name = "Skip", Text = "Can be skipped", ButtonPressed = scene.Skip, TooltipText = "The player skips a cutscene without lines with the + button. The lines of others go on with A." };
        skip.Toggled += on => Try(() => Edit(now => now with { Skip = on }, draw: false));
        row.AddChild(skip);
        card.Body.AddChild(_sceneError = new ForgeError());
        return card;
    }

    ForgeCard BuildShot(Cutscene scene, int at)
    {
        var shot = scene.Shots[at];
        var card = new ForgeCard($"Shot {at + 1}", editable: false) { Name = $"Shot{at + 1}" };
        var up = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveUp", "Move this shot up", "Up");
        up.Disabled = at == 0;
        up.Pressed += () => Try(() => Swap(at - 1));
        var down = ForgeUi.Button(ForgeButtonKind.Icon, "", "MoveDown", "Move this shot down", "Down");
        down.Disabled = at == scene.Shots.Count - 1;
        down.Pressed += () => Try(() => Swap(at));
        var copy = ForgeUi.Button(ForgeButtonKind.Icon, "", "Duplicate", "Duplicate this shot", "CopyShot");
        copy.Pressed += () => Try(() => Edit(now => now with { Shots = [.. now.Shots.Take(at + 1), .. now.Shots.Skip(at)] }));
        var delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Delete this shot", "DeleteShot");
        delete.Pressed += () => Try(() => Edit(now => now with { Shots = [.. now.Shots.Where((_, i) => i != at)] }));
        foreach (var button in new[] { up, down, copy, delete }) card.AddAction(button);

        var row = Row(card.Body);
        row.AddChild(new Label { Text = "Lasts" });
        row.AddChild(Number("Seconds", shot.Seconds, Cutscenes.ShortestShot, Cutscenes.LongestShot, 0.1, "s", "How long the shot lasts",
            value => EditShot(at, now => now with { Seconds = value }, draw: false)));
        row.AddChild(new Label { Text = at == 0 ? "and comes over from the game's view in" : "and comes over from the shot before in" });
        row.AddChild(Number("Blend", shot.Blend, 0, Cutscenes.LongestShot, 0.1, "s",
            "0 is a cut. More: the camera glides there from the view before." + (at == 0 ? " (The preview shows a cut: it does not know the game's view.)" : ""),
            value => EditShot(at, now => now with { Blend = value }, draw: false)));
        ViewRow(card, at, shot.From, end: false);
        if (shot.From is not null) ViewRow(card, at, shot.To, end: true);
        if (shot.To is not null)
        {
            var moves = Row(card.Body);
            moves.AddChild(new Label { Text = "The camera" });
            var ease = new OptionButton { Name = "Ease" };
            foreach (var (_, words) in Cutscenes.Eases) ease.AddItem(words);
            ease.Selected = Math.Max(0, Array.FindIndex(Cutscenes.Eases, item => item.Id == shot.Ease));
            ease.ItemSelected += chosen => Try(() => EditShot(at, now => now with { Ease = Cutscenes.Eases[(int)chosen].Id }, draw: false));
            moves.AddChild(ease);
        }
        for (int k = 0; k < shot.AllLines.Count; k++) LineRows(card, at, k, shot.AllLines[k]);
        var addLine = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a line", "Add", "Something a character says during this shot", "AddLine");
        addLine.Disabled = shot.AllLines.Count >= Cutscenes.MostLines;
        addLine.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        addLine.Pressed += () => Try(() => EditShot(at, now => now with { Lines = [.. now.AllLines, Cutscenes.NewLine(now)] }));
        card.Body.AddChild(addLine);
        var error = new ForgeError();
        card.Body.AddChild(error);
        _cards.Add(new ShotCard(card, error));
        return card;

        void Swap(int first) => Edit(now =>
        {
            var shots = now.Shots.ToList();
            (shots[first], shots[first + 1]) = (shots[first + 1], shots[first]);
            return now with { Shots = shots };
        });
    }

    /// <summary>A shot's first or last view: taken from the 3D tab, shown in the preview, its angle and lean.</summary>
    void ViewRow(ForgeCard card, int at, CutView? view, bool end)
    {
        string name = end ? "End" : "Start";
        var row = Row(card.Body);
        row.Name = name;
        row.AddChild(new Label { Text = end ? "Ends" : "Starts", CustomMinimumSize = new Vector2(ForgeUi.Px(52), 0) });
        var use = ForgeUi.Button(end || view is not null ? ForgeButtonKind.Secondary : ForgeButtonKind.Primary, end && view is null ? "Move to this view" : "Use this view", "Camera3D",
            end ? "The camera moves to where the 3D tab's camera is now" : "The shot starts where the 3D tab's camera is now", "Use" + name);
        use.Pressed += () => Try(() => Take(at, end));
        row.AddChild(use);
        if (view is null)
        {
            row.AddChild(ForgeUi.Hint(end ? "The camera stands still." : "Look at it in the 3D tab first.", wrap: false));
            return;
        }
        var show = ForgeUi.Button(ForgeButtonKind.Icon, "", "GuiVisibilityVisible", "Show it in the preview", "Show" + name);
        show.Pressed += () => Try(() =>
        {
            if (Chosen is not { } scene) return;
            Play(false);
            _live.ButtonPressed = false;
            var shot = scene.Shots[at];
            // (after the blend, so that the view itself is seen; the end of a shot is just before the next begins)
            SetTime(Cutscenes.Begins(scene, at) + (end ? Math.Max(0, shot.Seconds - 0.001) : shot.To is null ? shot.Blend : 0));
            Picture();
        });
        row.AddChild(show);
        CutShot With(CutShot shot, Func<CutView, CutView> make) => end ? shot with { To = make(shot.To!) } : shot with { From = make(shot.From!) };
        row.AddChild(Number("Fov", view.Fov, Cutscenes.LeastFov, Cutscenes.MostFov, 1, "°", "How wide it sees, top to bottom: less is closer",
            value => EditShot(at, shot => With(shot, now => now with { Fov = value }), draw: false)));
        row.AddChild(new Label { Text = "leans" });
        row.AddChild(Number("Roll", view.Roll, -180, 180, 1, "°", "How far the camera leans to its right (less than 0: to its left)",
            value => EditShot(at, shot => With(shot, now => now with { Roll = value }), draw: false)));
        var where = ForgeUi.Hint($"{Text(view.At.X)}, {Text(view.At.Y)}, {Text(view.At.Z)}", wrap: false);
        where.TooltipText = "Where the camera is, in the game's metres";
        where.MouseFilter = MouseFilterEnum.Stop;
        where.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        where.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        row.AddChild(where);
        if (!end) return;
        var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this away: the camera stands still", "RemoveEnd");
        remove.Pressed += () => Try(() => EditShot(at, shot => shot with { To = null }));
        row.AddChild(remove);

        static string Text(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
    }

    void LineRows(ForgeCard card, int at, int k, CutLine line)
    {
        var said = Row(card.Body);
        said.Name = $"Line{k + 1}";
        var who = new LineEdit
        {
            Name = "Who", Text = line.Speaker, PlaceholderText = "who says it", CustomMinimumSize = new Vector2(ForgeUi.Px(120), 0),
            MaxLength = Cutscenes.LongestSpeaker, TooltipText = "Who says it: a character of the game, such as Npc_Kokiri_Saria_Child, or any name of your own. The game's text box showed no name for one of your own when it was tried; the preview and the mod's own box show it.",
        };
        Typed(who, text => { if (LineNow(at, k)?.Speaker != text) EditLine(at, k, now => now with { Speaker = text }); });
        said.AddChild(who);
        var says = new LineEdit
        {
            Name = "Says", Text = line.Text, PlaceholderText = "what is said", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = Cutscenes.LongestText,
            TooltipText = "The game's own text box says it, until the player presses A. Character voices are not used.",
        };
        Typed(says, text => { if (LineNow(at, k)?.Text != text) EditLine(at, k, now => now with { Text = text }); });
        said.AddChild(says);
        var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this line away", "RemoveLine");
        remove.Pressed += () => Try(() => EditShot(at, shot => shot with { Lines = [.. shot.AllLines.Where((_, i) => i != k)] }));
        said.AddChild(remove);
        var when = Row(card.Body);
        when.AddChild(new Label { Text = "after" });
        when.AddChild(Number("LineStart", line.Start, 0, Cutscenes.LongestShot, 0.1, "s", "How long after the shot begins",
            value => EditLine(at, k, now => now with { Start = value })));
        when.AddChild(new Label { Text = "for" });
        when.AddChild(Number("LineSeconds", line.Seconds, Cutscenes.ShortestShot, Cutscenes.LongestShot, 0.1, "s", "How long it stays, into the next shot if it is longer",
            value => EditLine(at, k, now => now with { Seconds = value })));
    }

    CutLine? LineNow(int at, int k) => Chosen?.Shots.ElementAtOrDefault(at)?.AllLines.ElementAtOrDefault(k);

    static HBoxContainer Row(Container body)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(row);
        return row;
    }

    SpinBox Number(string name, double value, double least, double most, double step, string unit, string tip, Action<double> changed)
    {
        // (the value first has to fit the box, or it is changed as the box is made; a finer one than its step is kept)
        var box = new SpinBox { Name = name, MinValue = least, MaxValue = most, Step = 0.001, CustomArrowStep = step, Value = value, Suffix = unit, TooltipText = tip, SelectAllOnFocus = true };
        box.ValueChanged += now => Try(() => { if (!_building) changed(Math.Round(now, 3)); });
        return box;
    }

    /// <summary>A text is kept as its box is left or Enter is pressed.</summary>
    void Typed(LineEdit box, Action<string> keep)
    {
        void Keep() { if (!_building) Try(() => keep(box.Text.Trim())); }
        box.TextSubmitted += _ => Keep();
        box.FocusExited += Keep;
    }

    /// <summary>Says what is wrong on each card, and what the chosen cutscene is played with.</summary>
    void Check()
    {
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        _copy.Disabled = _delete.Disabled = Chosen is null;
        _addShot.Disabled = Chosen is null || Chosen.Shots.Count >= Cutscenes.MostShots;
        _play.Disabled = _time.Editable = false;
        _use.Text = "";
        if (Chosen is not { } scene) { _play.Disabled = true; _clock.Text = ""; return; }
        var problems = Cutscenes.ProblemsOf(scene, _all);
        var notes = Cutscenes.NotesOf(scene);
        _sceneError?.Say(problems.Where(item => item.Shot < 0).Select(item => item.Text).Concat(notes.Select(note => "Note: " + note)));
        _sceneError?.AddThemeColorOverride("font_color", problems.Any(item => item.Shot < 0) ? ForgeUi.ErrorColor : new Color(1f, 0.85f, 0.45f));
        for (int i = 0; i < _cards.Count; i++)
        {
            var wrong = problems.Where(item => item.Shot == i).Select(item => item.Text).Distinct().ToList();
            _cards[i].Error.Say(wrong);
            _cards[i].Card.Badge.Set(wrong.Count > 0 ? ForgeStatus.Error : ForgeStatus.Preview, wrong.Count > 0 ? "Not complete" : "Preview",
                wrong.Count > 0 ? string.Join("\n", wrong) : "Not seen in the game yet: tried in Longshot's fake game.");
        }
        _building = true;
        _time.MaxValue = Math.Max(0.01, scene.Seconds);
        _building = false;
        _time.Editable = true;
        _use.Text = problems.Count > 0 ? "It is left out of the mod until it is complete."
            : $"Play it with the block \"play a cutscene\", or in a script:\nimport {{ cutscenes }} from \"./{Cutscenes.Generated}\";\nawait cutscenes.play(\"{scene.Name.Trim()}\");";
    }

    // ---- the 3D tab ----

    /// <summary>The map open in the editor: its scene and the game's name of it.</summary>
    (Node3D Root, string Map)? OpenMap() =>
        EditorInterface.Singleton.GetEditedSceneRoot() is Node3D root && ActorMaps.Banc(_project, root) is { Length: > 0 } banc
            ? (root, Blocks.GameMapName(banc)) : null;

    static CutView? EditorView(Node3D root)
    {
        if (EditorInterface.Singleton.GetEditorViewport3D(0)?.GetCamera3D() is not { } camera) return null;
        var into = root.GlobalTransform.AffineInverse();
        var at = into * camera.GlobalPosition;
        var look = into * (camera.GlobalPosition - camera.GlobalBasis.Z * LookAhead);
        double fov = camera.Projection == Camera3D.ProjectionType.Perspective ? camera.Fov : 50;
        return new CutView(Point(at), Point(look), Math.Round(Math.Clamp(fov, Cutscenes.LeastFov, Cutscenes.MostFov), 1));

        static CutPoint Point(Vector3 value) => new(Math.Round(value.X, 3), Math.Round(value.Y, 3), Math.Round(value.Z, 3));
    }

    /// <summary>Takes the 3D tab's camera as a shot's first or last view.</summary>
    void Take(int at, bool end)
    {
        if (Chosen is not { } scene) return;
        if (OpenMap() is not { } open) throw new InvalidOperationException("Open a map first: its views are taken from the 3D tab.");
        if (scene.Map.Length > 0 && scene.Map != open.Map)
            throw new InvalidOperationException($"This cutscene is of {scene.Map}, and {open.Map} is open. Open {scene.Map}, or change the map on the cutscene's card.");
        if (EditorView(open.Root) is not { } view) throw new InvalidOperationException("The 3D tab has no camera to take.");
        _live.ButtonPressed = false;
        // (a view taken again keeps how it leans)
        double roll = (end ? scene.Shots[at].To : scene.Shots[at].From)?.Roll ?? 0;
        view = view with { Roll = roll };
        Play(false);
        Edit(now => now with
        {
            Map = open.Map, Shots = [.. now.Shots.Select((shot, i) => i != at ? shot : end ? shot with { To = view } : shot with { From = view })],
        });
        SetTime(Cutscenes.Begins(Chosen!, at) + (end ? Math.Max(0, scene.Shots[at].Seconds - 0.001) : 0));
        Picture();
    }

    // ---- the preview ----

    void SetTime(double value)
    {
        _building = true;
        _time.Value = value;
        _building = false;
    }

    void Play(bool on)
    {
        if (on && Chosen is null) return;
        if (on && _time.Value >= _time.MaxValue - 0.02) SetTime(0);
        if (on) _live.ButtonPressed = false;
        _playing = on;
        _play.Text = on ? "Stop" : "Play";
        _play.SetIcon(on ? "Stop" : "Play");
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (_playing)
        {
            SetTime(_time.Value + delta);
            if (_time.Value >= _time.MaxValue) Play(false);
            Picture();
        }
        else if (_live.ButtonPressed) Picture();
    }

    /// <summary>Draws the preview: the view and the line of the time shown, or the 3D tab's view.</summary>
    void Picture()
    {
        if (!IsInsideTree() || _project.Length == 0) return;
        var scene = Chosen;
        var open = OpenMap();
        double time = _time.Value;
        _clock.Text = scene is null ? "" : $"{time.ToString("0.0", CultureInfo.InvariantCulture)} / {scene.Seconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
        bool live = _live.ButtonPressed;
        var view = live ? open is { } shown ? EditorView(shown.Root) : null : scene is null ? null : Cutscenes.ViewAt(scene, time);
        string why = open is null ? "Open a map to see it here."
            : !live && scene is { Map.Length: > 0 } && scene.Map != open.Value.Map ? $"This cutscene is of {scene.Map}. Open that map to see it here."
            : scene is null && !live ? "No cutscene is chosen."
            : view is null ? "This shot has no view yet." : "";
        _nothing.Text = why;
        _camera.Visible = why.Length == 0;
        if (why.Length == 0 && open is { } map && view is { } now)
        {
            var world = map.Root.GetWorld3D();
            if (_view.World3D != world) _view.World3D = world;
            var at = map.Root.GlobalTransform * Vector(now.At);
            var look = map.Root.GlobalTransform * Vector(now.Look);
            var ahead = look - at;
            if (ahead.LengthSquared() > 1e-6f)
            {
                var top = Math.Abs(ahead.Normalized().Y) > 0.999f ? Vector3.Forward : Vector3.Up;
                _camera.GlobalTransform = new Transform3D(Basis.LookingAt(ahead, top) * new Basis(Vector3.Back, -Mathf.DegToRad((float)now.Roll)), at);
            }
            _camera.Fov = (float)now.Fov;
            _camera.Current = true;
        }
        else if (_view.World3D is not null) _view.World3D = null;
        var line = live || scene is null ? null : Cutscenes.LineAt(scene, time);
        _topBar.Visible = _bottomBar.Visible = !live && scene?.Bars == true;
        _lineBox.Visible = line is not null;
        if (line is null) return;
        float share = _lineBox.GetParent<Control>().Size.Y / 1080;
        _speaker.Text = line.Speaker;
        _speaker.Visible = line.Speaker.Length > 0;
        _said.Text = line.Text;
        _speaker.AddThemeFontSizeOverride("font_size", Math.Max(8, (int)(30 * share)));
        _said.AddThemeFontSizeOverride("font_size", Math.Max(9, (int)(38 * share)));

        static Vector3 Vector(CutPoint point) => new((float)point.X, (float)point.Y, (float)point.Z);
    }
}
