using System.Globalization;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Cutscenes tab: the mod's own cutscenes on the left, what happens in the chosen one in the middle, and a preview on
/// the right. The cutscene is a scene (<see cref="CutsceneScene"/>) whose timeline is Godot's own Animation panel, below;
/// this tab adds to it at the panel's playhead what the game has and Godot does not know: lines, performers from the map,
/// their animations by the game's names, flags, fades... As the scene is saved it is written as scripts (<see cref="Cutscenes"/>).
/// </summary>
public partial class CutscenesWorkspace : HSplitContainer, IModFileUser
{
    /// <summary>How far ahead of a taken camera the point it looks at is, in metres: about where what it films stands.</summary>
    const float LookAhead = 5;

    readonly ItemList _scenes = new() { Name = "Scenes", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly ForgeButton _new = ForgeUi.Button(ForgeButtonKind.Primary, "New cutscene", "Add", "Make a cutscene, as a scene for Godot's Animation panel", "NewCutscene");
    readonly ForgeButton _copy = ForgeUi.Button(ForgeButtonKind.Icon, "", "Duplicate", "Duplicate this cutscene and its scene", "CopyCutscene");
    readonly ForgeButton _delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Take this cutscene out of the mod (its scene file stays; undo brings it back)", "DeleteCutscene");
    readonly ForgeButton _undo = ForgeUi.Button(ForgeButtonKind.Icon, "", "UndoRedo", "Undo the last change to this list, a name, a map or a setting. (Ctrl+Z undoes what is in the timeline.)", "Undo");
    readonly ForgeButton _redo = ForgeUi.Button(ForgeButtonKind.Icon, "", "Redo", "Redo the change that was undone", "Redo");
    readonly VBoxContainer _about = new() { Name = "About", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly VBoxContainer _edit = new() { Name = "Timeline", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    readonly Label _at = new() { Name = "Playhead", TooltipText = "The Animation panel's playhead: what is added starts there" };
    readonly ForgeButton _key = ForgeUi.Button(ForgeButtonKind.Primary, "Key the camera", "Camera3D", "The cutscene's camera is where the 3D tab's view is, at the playhead. It glides there from the key before.", "KeyCamera");
    readonly ForgeButton _cut = ForgeUi.Button(ForgeButtonKind.Secondary, "Cut to this view", "Camera3D", "The picture jumps to the 3D tab's view at the playhead, and stays as it was until then", "CutCamera");
    readonly ForgeButton _line = ForgeUi.Button(ForgeButtonKind.Secondary, "Say a line", "RichTextLabel", "Someone says something at the playhead, in the game's own text box", "AddLine");
    readonly ForgeButton _save = ForgeUi.Button(ForgeButtonKind.Secondary, "Save", "Save", "Save the scene, as Ctrl+S does: the mod has the cutscene as it was last saved", "SaveScene");
    readonly LineEdit _who = new() { Name = "PerformerName", PlaceholderText = "who: Link, or an actor of the map", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly CheckBox _made = new() { Name = "Made", Text = "not the map's own", TooltipText = "The game makes this one for the cutscene, and it goes again after. It stands on the ground where the 3D tab's view looks; move it from there." };
    readonly ForgeButton _addWho = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a performer", "Add", "Puts someone in the cutscene, whom its timeline can then move and animate. Of several in the map, the one nearest to the 3D tab's view.", "AddPerformer");
    readonly ItemList _things = new() { Name = "Things", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 90), AllowReselect = true };
    readonly VBoxContainer _form = new() { Name = "Form", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly ForgeError _errors = new() { Name = "Errors" };
    readonly ForgeFooter _footer = new();
    readonly Label _status = ForgeUi.Hint("");
    readonly Label _use = ForgeUi.Hint("");
    Control? _people, _more;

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
        TooltipText = "Shows what Key the camera would take now, in place of the cutscene.",
    };

    /// <summary>A key of the timeline that this tab shows: a call of an event's method, or an animation a performer plays.</summary>
    sealed record Thing(int Track, double Time, CutsceneMethods.Method Method, List<Variant> Values, string Player = "")
    {
        /// <summary>A key on a performer's own playback track.</summary>
        public bool Plays => Player.Length > 0;
    }

    string _project = "";
    CutsceneStage? _stage;
    readonly AudioStreamPlayer _heard = new(); // (a sound of the game's, to hear what it is)
    List<Cutscene> _all = [];
    readonly OpenCopy _onDisk = new();
    /// <summary>What each scene was when it was last read: an undo of the list never brings an older timeline back.</summary>
    readonly Dictionary<string, CutTimeline> _latest = new(StringComparer.Ordinal);
    readonly List<List<Cutscene>> _done = [], _undone = [];
    List<Thing> _shown = [];
    string _shownAs = "";
    (int Track, double Time)? _picked;
    ForgeError? _sceneError;
    Label? _sceneNotes;
    /// <summary>Where the scene's own undo stood as it was last saved: anywhere else, the mod does not have what is on the timeline.</summary>
    (string Scene, ulong Version)? _kept;
    bool _behind;
    SpinBox? _frame;
    int _chosen = -1;
    double _playTime, _sinceLook;
    bool _building, _playing, _loaded, _reading;
    /// <summary>While the preview plays: the lines still to come, and the one it stands still at with the seconds left of it.</summary>
    readonly Queue<Thing> _toSay = new();
    Thing? _saying;
    double _sayFor;

    /// <summary>The editor's own undo, for what changes in the scene.</summary>
    public EditorUndoRedoManager? SceneUndo { get; set; }

    /// <summary>The mod's own cutscene that is chosen: none while one of the game's is.</summary>
    Cutscene? Chosen => _game.Length == 0 && _chosen >= 0 && _chosen < _all.Count ? _all[_chosen] : null;

    /// <summary>The chosen cutscene's scene when the editor has it open, with its animation.</summary>
    (Node3D Root, AnimationPlayer Player, Animation Animation)? Open => (_game.Length > 0 ? GameCutsceneScene.PathOf(_game) : Chosen?.Timeline?.Scene) is { } scene
        && EditorInterface.Singleton.GetEditedSceneRoot() is Node3D root && root.SceneFilePath == scene
        && CutsceneScene.PlayerOf(root) is { } player && CutsceneScene.AnimationOf(root) is { } animation ? (root, player, animation) : null;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Cutscenes";
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new ForgePanel("Cutscenes") { CustomMinimumSize = new Vector2(ForgeUi.Px(230), 0), SizeFlagsHorizontal = SizeFlags.Fill };
        foreach (var tool in new[] { _undo, _redo, _copy, _delete }) left.Tools.AddChild(tool);
        left.Content.AddChild(_scenes);
        left.Content.AddChild(_new);
        foreach (var control in BuildGames()) left.Content.AddChild(control);
        AddChild(_heard);
        AddChild(left);
        AddToGroup(ModFileWatch.Group);

        var rest = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(rest);
        var middle = new ForgePanel("What happens") { CustomMinimumSize = new Vector2(ForgeUi.Px(560), 0) };
        middle.Tools.AddChild(_save);
        // (the Animation panel below takes height, so all of this scrolls in what is left)
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Reserve,
        };
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        column.AddChild(_about);
        BuildTimeline();
        column.AddChild(_edit);
        scroll.AddChild(column);
        middle.Content.AddChild(scroll);
        middle.Content.AddChild(_status);
        middle.SetFooter(_footer);
        rest.AddChild(middle);
        rest.AddChild(BuildPreview());

        _new.Pressed += () => Try(NewScene);
        _copy.Pressed += () => Try(CopyScene);
        _delete.Pressed += () => Try(() =>
        {
            if (Chosen is not { } gone) return;
            Change([.. _all.Where((_, i) => i != _chosen)], Math.Min(_chosen, _all.Count - 2));
            if (gone.Timeline is { } timeline) _status.Text += $" Its scene {timeline.Scene} was kept: delete it in the FileSystem dock if you do not want it back.";
        });
        _undo.Pressed += () => Try(() => Step(_done, _undone));
        _redo.Pressed += () => Try(() => Step(_undone, _done));
        _scenes.ItemSelected += index => Try(() => Choose((int)index));
        _play.Pressed += () => Play(!_playing);
        _time.ValueChanged += value =>
        {
            if (_building) return;
            _live.ButtonPressed = false;
            Seek(value);
        };
        _time.DragStarted += () => Play(false);
        _live.Toggled += on =>
        {
            if (on) Play(false);
            Picture();
        };
        VisibilityChanged += () => { if (!IsVisibleInTree()) Play(false); };
    }

    void BuildTimeline()
    {
        _edit.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.RowGap));
        var tools = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var control in new Control[] { _at, _key, _cut, _line }) tools.AddChild(control);
        _edit.AddChild(tools);
        var people = _people = Row(_edit);
        people.AddChild(_who);
        people.AddChild(_made);
        people.AddChild(_addWho);
        _edit.AddChild(_things);
        _edit.AddChild(_form);
        _edit.AddChild(_errors);
        _key.Pressed += () => Try(() => KeyCamera(cut: false));
        _cut.Pressed += () => Try(() => KeyCamera(cut: true));
        _line.Pressed += () => Try(() => AddCall("say"));
        _save.Pressed += () => Try(() =>
        {
            Flush();
            if (Open is null) return;
            EditorInterface.Singleton.SaveScene(); // (Saved is called as the editor has done it)
        });
        _addWho.Pressed += () => Try(AddPerformer);
        FlagSuggest.AttachNames(_who, "PerformerList", Candidates, () => { });
        _who.TextSubmitted += _ => Try(AddPerformer);
        _things.ItemSelected += index => Try(() => Pick((int)index));
        _edit.AddChild(_more = ForgeUi.Hint("The + button of the Animation panel below adds everything else: animations, turns, fades, sounds, flags, and Godot's own tracks."));
    }

    CutsceneTrackMenu? _menu;

    /// <summary>What the Animation panel's + button offers for the cutscene whose scene is open: nothing for any other scene.</summary>
    List<CutsceneTrackMenu.Group> Offers()
    {
        if (Open is not { } open) return [];
        if (_game.Length > 0)
            return [new("Camera", "Camera", "Camera3D", [new("Key the shot's camera at this view", "Camera3D", "The game's camera of this shot is where the 3D view is, at the playhead.", () => KeyCamera(cut: false))])];
        CutsceneTrackMenu.Item Call(string name)
        {
            var method = CutsceneMethods.Of(name)!;
            return new(method.Words, method.Icon, "", () => Try(() =>
            {
                AddCall(name);
                if (method.Values.Length > 0) FillIn();
            }));
        }
        var people = new List<CutsceneTrackMenu.Item> { Call("say") };
        people.AddRange(CutsceneScene.Performers(open.Root).Select(performer => new CutsceneTrackMenu.Item($"{performer.Name} plays an animation", "Animation", "", () => Try(() =>
        {
            AddAnimation(performer);
            FillIn();
        }))));
        people.AddRange(new[] { "put_beside", "turn_to", "look_towards", "look_ahead", "show_mood", "hide_performer" }.Select(Call));
        return
        [
            new("Camera", "Camera", "Camera3D",
            [
                new("Key the camera at this view", "Camera3D", "The cutscene's camera is where the 3D view is. It glides there from the key before.", () => KeyCamera(cut: false)),
                new("Cut to this view", "Camera3D", "The picture jumps to the 3D view.", () => KeyCamera(cut: true)),
                Call("shake_camera"), Call("fade_out"), Call("fade_in"),
            ]),
            new("Live", "Where someone is in the game", "Node3D",
            [
                new("Add a node that follows or looks at someone", "Node3D", "It is added under the node selected in the Scene dock. Choose whom in the Inspector, put a camera or any node under it, and key that as usual.",
                    () => Try(AddLive)),
                new("Add a camera here and cut to it", "Camera3D", "A camera of its own at the 3D view, under the node selected in the Scene dock. The one before stays as it is.", () => Try(() => CutToCamera(null))),
                new("Cut to the selected camera", "Camera3D", "The cutscene sees from the camera selected in the Scene dock from the playhead on.", () => Try(() =>
                    CutToCamera(Selected() as Camera3D ?? throw new InvalidOperationException("Select a camera in the Scene dock first.")))),
            ]),
            new("People", "Lines and performers", "Node3D", people),
            new("Sound", "The game's sounds and music", "AudioStreamPlayer", [.. new[] { "play_sound", "start_music", "stop_music", "stop_map_music", "resume_map_music" }.Select(Call)]),
            new("Flags", "Flags and scripts", "Signals", [.. new[] { "set_flag", "set_number", "add_to_number", "reach_moment" }.Select(Call)]),
        ];
    }

    /// <summary>What was added has values to give, and this tab has the boxes for them.</summary>
    static void FillIn() => Callable.From(() => EditorInterface.Singleton.SetMainScreenEditor(CutscenesPlugin.TabName)).CallDeferred();

    /// <summary>Looks for the Animation panel's + button, to offer there what a cutscene can do.</summary>
    void OfferInPanel()
    {
        if (_menu is null) AddChild(_menu = new CutsceneTrackMenu { Name = "TrackMenu", Offers = Offers });
        _menu.Attach();
    }

    public override void _ExitTree()
    {
        _menu?.Detach();
        FreeGameTools();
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

    void Load()
    {
        _project = ProjectSettings.GlobalizePath("res://");
        _stage ??= new CutsceneStage(_project);
        // (they are read by the time someone looks for one)
        GameSoundNames.Request(ManifestStore.LoadRequest(_project).Dump);
        // (a file that cannot be read leaves nothing to edit, so that no change is written over it)
        _new.Disabled = true;
        bool refreshed = Cutscenes.Refresh(_project);
        var read = Cutscenes.Read(_project).Scenes;
        _onDisk.Took(Cutscenes.Path(_project));
        _new.Disabled = false;
        if (_loaded && SameAs(read, _all)) return;
        _done.Clear();
        _undone.Clear();
        _all = read;
        foreach (var timeline in read.Select(scene => scene.Timeline).OfType<CutTimeline>()) _latest[timeline.Scene] = timeline;
        _loaded = true;
        _chosen = Math.Clamp(_chosen, _all.Count > 0 ? 0 : -1, _all.Count - 1);
        _status.Text = refreshed ? "The scripts were made by another version of Forge, so they were written again. Export the mod to play them." : "";
    }

    /// <summary>The tab came to the front: the file is read (another program or a revert may have changed it), and scenes changed since are.</summary>
    public void Shown() => Try(() =>
    {
        OfferInPanel();
        Load();
        LoadGames();
        ReadChanged();
        Rebuild();
        Picture();
    });

    /// <summary>The cutscenes' file was changed. By something else than this tab, it is read again, once a word typed in a box is kept.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (!_loaded || path != $"res://{ModOverlay.Folder}/{Cutscenes.Folder}/{Cutscenes.FileName}" || !_onDisk.Changed) return;
        Flush();
        if (!_onDisk.Changed) return;
        Try(() =>
        {
            Load();
            Rebuild();
            Picture();
            _status.Text = "The cutscenes were changed outside this tab, so they were read again.";
        });
    }

    /// <summary>A cutscene goes on with its scene under another name. Its own name, which blocks and scripts say, stays.</summary>
    void IModFileUser.ModFileMoved(string from, string to)
    {
        if (!from.StartsWith(CutsceneScene.Folder, StringComparison.Ordinal) || !File.Exists(Cutscenes.Path(ProjectSettings.GlobalizePath("res://")))) return;
        Flush();
        Try(() =>
        {
            Load();
            if (!_all.Any(scene => scene.Timeline?.Scene == from)) return;
            List<Cutscene> Follow(List<Cutscene> scenes) => [.. scenes.Select(scene => scene.Timeline is { } timeline && timeline.Scene == from
                ? scene with { Timeline = timeline with { Scene = to } } : scene)];
            _all = Follow(_all);
            foreach (var steps in new[] { _done, _undone })
                for (int i = 0; i < steps.Count; i++) steps[i] = Follow(steps[i]);
            if (_latest.Remove(from, out var latest)) _latest[to] = latest with { Scene = to };
            if (_kept is { } kept && kept.Scene == from) _kept = (to, kept.Version);
            // (what another program changed in it is read first: it is no longer newer than the list once that is written)
            if (!ReadChanged()) Save();
            Rebuild();
            if (!to.StartsWith(CutsceneScene.Folder, StringComparison.Ordinal))
                EditorInterface.Singleton.GetEditorToaster().PushToast($"{to["res://".Length..]} is no longer in cutscenes/, so what you change in it does not reach the mod. Move it back.", EditorToaster.Severity.Warning);
        });
    }

    /// <summary>The mod is about to be exported, perhaps before this tab was ever shown.</summary>
    public void CatchUp() => Try(() =>
    {
        if (!File.Exists(Cutscenes.Path(_project))) return;
        Flush();
        Load();
        if (ReadChanged()) Rebuild();
    });

    /// <summary>Reads the scenes again that another program or another copy of the project saved: the editor says only what it saves itself.</summary>
    bool ReadChanged()
    {
        var written = File.Exists(Cutscenes.Path(_project)) ? File.GetLastWriteTimeUtc(Cutscenes.Path(_project)) : DateTime.MaxValue;
        var changed = _all.Select(scene => scene.Timeline).OfType<CutTimeline>().Select(timeline => timeline.Scene)
            .Where(scene => ProjectSettings.GlobalizePath(scene) is var file && File.Exists(file) && File.GetLastWriteTimeUtc(file) > written.AddSeconds(1)).ToList();
        foreach (string scene in changed) ReadScene(scene);
        return changed.Count > 0;
    }

    /// <summary>The editor shows another scene: a cutscene's is chosen here too, and gets its map and its performers' clips.</summary>
    public void Showing(Node? root) => Try(() =>
    {
        OfferInPanel();
        _shownAs = "";
        if (GameCutsceneScene.Is(root))
        {
            Load();
            LoadGames();
            SetGame(GameCutsceneScene.NameOf(root!.SceneFilePath));
            Surround();
            Rebuild();
            Callable.From(ShowPanel).CallDeferred();
            return;
        }
        if (!CutsceneScene.Is(root)) { if (_loaded && IsVisibleInTree()) Rebuild(); return; }
        Load();
        SetGame("");
        int at = _all.FindIndex(scene => scene.Timeline?.Scene == root!.SceneFilePath);
        if (at >= 0) _chosen = at;
        Surround();
        Rebuild();
        // (once the editor is done with changing scenes)
        Callable.From(ShowPanel).CallDeferred();
    });

    void Surround()
    {
        if (_game.Length > 0)
        {
            if (Open is not { } game || _stage is not { } around) return;
            around.MapNow = _source?.Map ?? "";
            if (around.Show(game.Root, around.MapNow) is { Length: > 0 } missing) _status.Text = missing;
            return;
        }
        if (Chosen is not { } scene || Open is not { } open || _stage is not { } stage) return;
        stage.MapNow = scene.Map.Trim();
        if (stage.Show(open.Root, scene.Map.Trim()) is { Length: > 0 } matter) _status.Text = matter;
        // (with the map there first, whose ground they stand on)
        if (!stage.Loading) Cast();
    }

    void Cast()
    {
        if (_game.Length > 0 || Open is not { } open || _stage?.Miscast(open.Root).Count is null or 0) return;
        _status.Text = "Reading a performer's model from the game's files, which takes about a minute the first time. The editor waits until it is done.";
        // (after the words are drawn, and the editor is done with changing scenes)
        GetTree().CreateTimer(0.2).Timeout += () => Try(Recast);
    }

    /// <summary>Gives performers that are shown as a post, as Link was before Forge read his model, the game's own.</summary>
    void Recast()
    {
        if (Open is not { } open || _stage is not { } stage || SceneUndo is null) return;
        var done = new List<string>();
        foreach (var was in stage.Miscast(open.Root))
        {
            if (stage.Recast(was) is not { } now) continue;
            SceneUndo.CreateAction($"Give {was.Name} the game's model", customContext: open.Root);
            SceneUndo.AddDoMethod(open.Root, Node.MethodName.RemoveChild, was);
            SceneUndo.AddDoMethod(open.Root, Node.MethodName.AddChild, now);
            SceneUndo.AddDoMethod(open.Root, Node.MethodName.MoveChild, now, was.GetIndex());
            SceneUndo.AddDoProperty(now, "owner", open.Root);
            SceneUndo.AddDoReference(now);
            SceneUndo.AddUndoMethod(open.Root, Node.MethodName.RemoveChild, now);
            SceneUndo.AddUndoMethod(open.Root, Node.MethodName.AddChild, was);
            SceneUndo.AddUndoMethod(open.Root, Node.MethodName.MoveChild, was, was.GetIndex());
            SceneUndo.AddUndoProperty(was, "owner", open.Root);
            foreach (var part in was.SceneFilePath.Length == 0 ? was.GetChildren() : []) SceneUndo.AddUndoProperty(part, "owner", open.Root);
            SceneUndo.AddUndoReference(was);
            SceneUndo.CommitAction();
            done.Add(now.Name);
        }
        _status.Text = done.Count == 0 ? "" : $"{string.Join(" and ", done)} now {(done.Count == 1 ? "has the model" : "have the models")} of the game's files, with the animations. Save the scene to keep that.";
        stage.Dress(open.Root);
        Things(force: true);
        Seek(Now);
    }

    /// <summary>Has Godot's Animation panel show the cutscene's timeline.</summary>
    void ShowPanel()
    {
        if (Open is not { } open) return;
        if (open.Player.AssignedAnimation != CutsceneScene.Animation) open.Player.AssignedAnimation = CutsceneScene.Animation;
        EditorInterface.Singleton.EditNode(open.Player);
    }

    /// <summary>The editor saved a scene: a cutscene's is read again and written for the mod.</summary>
    public void Saved(string path) => Try(() =>
    {
        if (GameCutsceneScene.NameOf(path) is { Length: > 0 } game) { SavedGame(game, path); return; }
        if (!path.StartsWith(CutsceneScene.Folder, StringComparison.Ordinal)) return;
        Load();
        ReadScene(path);
        if (Open is { } open && open.Root.SceneFilePath == path && Version(open.Root) is { } version) _kept = (path, version);
        Rebuild();
    });

    void ReadScene(string path)
    {
        int at = _all.FindIndex(scene => scene.Timeline?.Scene == path);
        var read = CutsceneScene.Read(path, this, actor => _stage!.StatesOf(actor), at < 0 ? 0 : _all[at].Timeline!.Blend, at >= 0 && _all[at].Timeline!.Around is not null);
        _latest[path] = read;
        if (at >= 0) _all = [.. _all.Select((scene, i) => i == at ? scene with { Timeline = read } : scene)];
        // A scene that is of no cutscene here, such as one deleted from the list and saved again, is one.
        else _all = [.. _all, new Cutscene(Cutscenes.FreeName(_all, path.GetFile().GetBaseName().Replace('_', ' ')), Chosen?.Map ?? "", true, true, [], read)];
        Save();
    }

    static bool SameAs(List<Cutscene> one, List<Cutscene> other) => Cutscenes.Compile(one) == Cutscenes.Compile(other)
        && System.Text.Json.JsonSerializer.Serialize(one) == System.Text.Json.JsonSerializer.Serialize(other);

    /// <summary>What is typed in a box and not yet kept is kept.</summary>
    public void Flush()
    {
        if (IsInsideTree() && GetViewport()?.GuiGetFocusOwner() is LineEdit typed && IsAncestorOf(typed)) typed.ReleaseFocus();
    }

    void Choose(int index)
    {
        if (index == _chosen && _game.Length == 0) { OpenScene(); return; }
        Play(false);
        SetGame("");
        _chosen = index;
        _shownAs = "";
        OpenScene();
        Rebuild();
        Picture();
    }

    /// <summary>Opens the chosen cutscene's scene, if it has one, and comes back to this tab.</summary>
    void OpenScene()
    {
        if (Chosen?.Timeline is not { } timeline || Open is not null) return;
        if (!Godot.FileAccess.FileExists(timeline.Scene)) throw new InvalidOperationException($"{timeline.Scene} is not there any more. The mod keeps the cutscene as it was last saved.");
        EditorInterface.Singleton.OpenSceneFromPath(timeline.Scene);
        Callable.From(() => { if (IsInsideTree()) EditorInterface.Singleton.SetMainScreenEditor(CutscenesPlugin.TabName); }).CallDeferred();
    }

    void NewScene()
    {
        // A new one is of the map that is open, if one is.
        var made = Cutscenes.New(_all, OpenMap() ?? Chosen?.Map ?? "") with { Shots = [] };
        made = made with { Timeline = CutsceneScene.Make(made, CutsceneScene.FreePath(made.Name)) };
        Add(made, _all.Count);
    }

    void CopyScene()
    {
        if (Chosen is not { } scene) return;
        var made = scene with { Name = Cutscenes.FreeName(_all, scene.Name) };
        if (scene.Timeline is { } timeline)
        {
            if (Open is not null) EditorInterface.Singleton.SaveScene();
            string path = CutsceneScene.FreePath(made.Name);
            CutsceneScene.Copy(timeline.Scene, path);
            made = made with { Timeline = _latest.GetValueOrDefault(timeline.Scene, timeline) with { Scene = path } };
        }
        Add(made, _chosen + 1);
    }

    void Add(Cutscene made, int at)
    {
        var list = _all.ToList();
        list.Insert(at, made);
        if (made.Timeline is { } timeline)
        {
            _latest[timeline.Scene] = timeline;
            EditorInterface.Singleton.GetResourceFilesystem().UpdateFile(timeline.Scene);
        }
        Play(false);
        Change(list, at);
        OpenScene();
    }

    /// <summary>One made as a list of shots, before Forge used the Animation panel, becomes a scene.</summary>
    void Convert()
    {
        if (Chosen is not { Timeline: null } scene) return;
        string path = CutsceneScene.FreePath(scene.Name);
        var timeline = CutsceneScene.Make(scene, path);
        _latest[path] = timeline;
        Change([.. _all.Select((item, i) => i == _chosen ? scene with { Shots = [], Timeline = timeline } : item)], _chosen);
        EditorInterface.Singleton.GetResourceFilesystem().UpdateFile(path);
        ReadScene(path);
        OpenScene();
        Rebuild();
    }

    /// <summary>Puts other cutscenes in place of the ones there are, with an undo step, saves and draws them.</summary>
    void Change(List<Cutscene> all, int choose, bool draw = true)
    {
        _done.Add(_all);
        _undone.Clear();
        _all = all;
        _chosen = choose;
        SetGame("");
        Save();
        if (draw) Rebuild(); else Check();
        Picture();
    }

    void Edit(Func<Cutscene, Cutscene> make, bool draw = false)
    {
        if (_building || Chosen is not { } scene) return;
        var made = make(scene);
        if (ReferenceEquals(made, scene)) return;
        Change([.. _all.Select((item, i) => i == _chosen ? made : item)], _chosen, draw);
    }

    void Step(List<List<Cutscene>> from, List<List<Cutscene>> to)
    {
        if (from.Count == 0) return;
        Play(false);
        to.Add(_all);
        _all = [.. from[^1].Select(scene => scene.Timeline is { } timeline && _latest.TryGetValue(timeline.Scene, out var latest)
            ? scene with { Timeline = latest with { Blend = timeline.Blend, Around = timeline.Around } } : scene)];
        from.RemoveAt(from.Count - 1);
        _chosen = Math.Clamp(_chosen, _all.Count > 0 ? 0 : -1, _all.Count - 1);
        Save();
        // (what its scene is read as differs around Link)
        foreach (var timeline in _all.Select(scene => scene.Timeline).OfType<CutTimeline>().ToList())
            if (_latest.TryGetValue(timeline.Scene, out var latest) && latest.Around is null != timeline.Around is null && Godot.FileAccess.FileExists(timeline.Scene)) ReadScene(timeline.Scene);
        Rebuild();
        Picture();
    }

    void Save()
    {
        var (written, message) = (false, "");
        ModFileWatch.Tell(_onDisk.Write(_project, () => (written, message) = Cutscenes.Save(_project, _all)));
        _status.Text = message;
        if (written) _footer.Saved(); else _footer.NotSaved(message);
        _behind = false;
    }

    /// <summary>The number of the last change in the open scene, which an undo takes back too.</summary>
    ulong? Version(Node3D root) => SceneUndo is { } manager && manager.GetHistoryUndoRedo(manager.GetObjectHistoryId(root)) is { } history ? history.GetVersion() : null;

    /// <summary>Says so when the timeline has changes the mod does not have yet: Godot's panel makes them too.</summary>
    void Behind()
    {
        if (Open is not { } open || Version(open.Root) is not { } version) return;
        string scene = open.Root.SceneFilePath;
        if (_kept?.Scene != scene) _kept = (scene, version);
        bool behind = _kept.Value.Version != version;
        if (behind == _behind) return;
        _behind = behind;
        if (behind) _footer.NotSaved("The timeline has changes. Press Save, or Ctrl+S: the mod has the cutscene as it was last saved.");
        else _footer.Saved();
    }

    // ---- drawing ----

    void Rebuild()
    {
        _building = true;
        _scenes.Clear();
        foreach (var scene in _all) _scenes.AddItem(scene.Name.Trim().Length > 0 ? scene.Name : "(no name)");
        if (Chosen is not null) _scenes.Select(_chosen);
        ListGames();
        KeepGameTools();
        Clear(_about);
        _sceneError = null;
        _sceneNotes = null;
        if (_game.Length > 0) _about.AddChild(BuildGame());
        else if (Chosen is { } chosen) _about.AddChild(BuildScene(chosen));
        else
            _about.AddChild(ForgeUi.Hint("A cutscene is a scene whose timeline is Godot's Animation panel: camera, performers, lines, flags, sounds. Open the map it is to "
                + "play in, then press New cutscene. A block or a script plays it in the game."));
        _building = false;
        Things(force: true);
        Check();
    }

    static void Clear(Node of)
    {
        foreach (var child in of.GetChildren())
        {
            of.RemoveChild(child);
            child.QueueFree();
        }
    }

    ForgeCard BuildScene(Cutscene scene)
    {
        var card = new ForgeCard(scene.Name, placeholder: "Name this cutscene") { Name = "Scene" };
        card.SetIcon("Camera3D", ForgeUi.Accent);
        Typed(card.NameEdit!, text =>
        {
            string was = scene.Name;
            Edit(now => { was = now.Name; return now.Name == text ? now : now with { Name = text }; });
            if (_chosen < _scenes.ItemCount && Chosen is { } named) _scenes.SetItemText(_chosen, named.Name.Trim().Length > 0 ? named.Name : "(no name)");
            // The blocks that play it say the new name.
            if (was != text && Chosen is { } renamed && Cutscenes.IsName(renamed.Name) && _all.Count(item => Cutscenes.Same(item.Name, renamed.Name)) == 1
                && Blocks.RenameCutscene(_project, was, text)) _status.Text += " The blocks that name it say the new name.";
        });
        var row = Row(card.Body);
        row.AddChild(new Label { Text = "Map" });
        var map = new LineEdit
        {
            Name = "Map", Text = scene.Map, PlaceholderText = "wherever Link is", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "The game's name of the map it is of, such as KokiriForest_Child: the map that was open as it was made. It plays in that map only.",
        };
        Typed(map, text =>
        {
            Edit(now => now.Map == text ? now : now with { Map = text });
            Surround();
        });
        row.AddChild(map);
        if (scene.Timeline is { } timeline)
        {
            row.AddChild(new Label { Text = "comes over in" });
            row.AddChild(Number("Blend", timeline.Blend, 0, Cutscenes.LongestTimeline, 0.1, "s",
                "How long the camera takes to glide from the game's own view to the cutscene's; 0 is a cut. (The preview does not know the game's view.)",
                value => Edit(now => now with { Timeline = now.Timeline! with { Blend = value } })));
            var around = new CheckBox
            {
                Name = "Around", Text = "Around Link", ButtonPressed = timeline.Around is not null,
                TooltipText = $"It plays at {CutLive.LinkPosition}, turned to {CutLive.LinkDirection}: wherever he is in the map as it begins, the camera and everyone who is put somewhere are to him as they are to the Link of this scene at 0 s. "
                    + "Without it, it plays at the places of the map where you made it.",
            };
            around.Toggled += on => Try(() =>
            {
                if (_building || Chosen?.Timeline is not { } was) return;
                Edit(now => now with { Timeline = now.Timeline! with { Around = on ? new CutAround(null, 0) : null } });
                ReadScene(was.Scene);
                Check();
            });
            row.AddChild(around);
        }
        var bars = new CheckBox { Name = "Bars", Text = "Black bars", ButtonPressed = scene.Bars, TooltipText = "Black bars above and below the picture, in a cutscene that has no event of the game's: no lines, and nobody moves" };
        bars.Toggled += on => Try(() => Edit(now => now with { Bars = on }));
        row.AddChild(bars);
        var skip = new CheckBox { Name = "Skip", Text = "Can be skipped", ButtonPressed = scene.Skip, TooltipText = "The player skips it with the + button, when it has no event of the game's. The lines of others go on with A." };
        skip.Toggled += on => Try(() => Edit(now => now with { Skip = on }));
        row.AddChild(skip);
        if (scene.Timeline is null)
        {
            card.Body.AddChild(ForgeUi.Hint($"This one is a list of {scene.Shots.Count} shots, from before Forge used Godot's Animation panel. It still plays as it is."));
            var convert = ForgeUi.Button(ForgeButtonKind.Primary, "Edit it in the Animation panel", "Animation", "Makes a scene with the same shots and lines on Godot's timeline", "Convert");
            convert.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            convert.Pressed += () => Try(Convert);
            card.Body.AddChild(convert);
        }
        else if (Open is null)
        {
            var open = ForgeUi.Button(ForgeButtonKind.Primary, "Open its timeline", "Animation", $"Opens {scene.Timeline.Scene}", "OpenScene");
            open.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            open.Pressed += () => Try(OpenScene);
            card.Body.AddChild(open);
        }
        card.Body.AddChild(_sceneError = new ForgeError());
        card.Body.AddChild(_sceneNotes = ForgeUi.Hint(""));
        return card;
    }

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

    /// <summary>Says what is wrong with the chosen cutscene as it was last saved, and what it is played with.</summary>
    void Check()
    {
        _undo.Disabled = _done.Count == 0;
        _redo.Disabled = _undone.Count == 0;
        _copy.Disabled = _delete.Disabled = Chosen is null;
        bool open = Open is not null;
        _edit.Visible = open;
        // (of the game's own only the camera goes in the mod)
        _cut.Visible = _line.Visible = _people!.Visible = _more!.Visible = _game.Length == 0;
        _save.Disabled = !open;
        _play.Disabled = !open;
        _time.Editable = open;
        _use.Text = "";
        if (Chosen is not { } scene) { _clock.Text = ""; return; }
        var problems = Cutscenes.ProblemsOf(scene, _all);
        var notes = Cutscenes.NotesOf(scene);
        _sceneError?.Say(problems.Select(item => item.Shot < 0 ? item.Text : $"Shot {item.Shot + 1}: {item.Text}").Distinct().Take(8));
        if (_sceneNotes is { } said)
        {
            said.Text = string.Join('\n', notes.Take(8).Select(note => "Note: " + note));
            said.Visible = said.Text.Length > 0;
        }
        _use.Text = problems.Count > 0 ? "It is left out of the mod until it is complete."
            : $"Play it with the block \"play a cutscene\", or in a script:\nimport {{ cutscenes }} from \"./{Cutscenes.Generated}\";\nawait cutscenes.play(\"{scene.Name.Trim()}\");";
    }

    // ---- what happens: the keys of the timeline ----

    /// <summary>Reads the keys that this tab shows. The panel or an undo changes them too, so they are looked at now and then.</summary>
    void Things(bool force = false)
    {
        var found = new List<Thing>();
        if (Open is { } open)
        {
            var animation = open.Animation;
            for (int track = 0; track < animation.GetTrackCount(); track++)
            {
                var type = animation.TrackGetType(track);
                string path = animation.TrackGetPath(track);
                if (type is not (Godot.Animation.TrackType.Method or Godot.Animation.TrackType.Animation) || type == Godot.Animation.TrackType.Method && path != CutsceneScene.Events) continue;
                for (int key = 0; key < animation.TrackGetKeyCount(track); key++)
                {
                    double time = animation.TrackGetKeyTime(track, key);
                    if (type == Godot.Animation.TrackType.Animation)
                        found.Add(new Thing(track, time, CutsceneMethods.Of("play_animation")!, [path.Split('/')[_game.Length > 0 ? 1 : 0], animation.AnimationTrackGetKeyAnimation(track, key).ToString()], path));
                    else if (CutsceneMethods.Read(animation.TrackGetKeyValue(track, key)) is { } call) found.Add(new Thing(track, time, call.Method, call.Values));
                }
            }
        }
        found = [.. found.OrderBy(thing => thing.Time).ThenBy(thing => thing.Track)];
        string now = string.Join('\n', found.Select(thing => $"{thing.Track} {thing.Time} {Words(thing)} {string.Join('|', thing.Values)}"));
        if (now == _shownAs && !force) return;
        // (someone is typing here: their own change is what is new)
        if (!force && GetViewport()?.GuiGetFocusOwner() is Control typing && _form.IsAncestorOf(typing) && found.Count == _shown.Count) { _shown = found; return; }
        _shownAs = now;
        _shown = found;
        _things.Clear();
        foreach (var thing in found) _things.AddItem($"{thing.Time.ToString("0.00", CultureInfo.InvariantCulture)} s   {Words(thing)}", ForgeUi.Icon(thing.Method.Icon));
        int at = _picked is { } picked ? found.FindIndex(thing => thing.Track == picked.Track && Math.Abs(thing.Time - picked.Time) < 0.0005) : -1;
        if (at >= 0) _things.Select(at); else _picked = null;
        BuildForm();
    }

    string Words(Thing thing)
    {
        if (thing.Plays) return $"{thing.Values[0]} plays {State(thing.Values[1].AsString())}";
        var (line, cue) = CutsceneMethods.Told(thing.Method, thing.Values, thing.Time, _ => null);
        return line is not null ? $"{(line.Speaker.Length > 0 ? line.Speaker : "Someone")}: {(line.Text.Length > 0 ? line.Text : "...")}" : cue is not null ? CutsceneCues.Describe(cue) : thing.Method.Words;
    }

    static string State(string animation) => new[] { CutsceneScene.States, GameCutsceneScene.Library }.FirstOrDefault(library => animation.StartsWith(library + "/", StringComparison.Ordinal)) is { } library
        ? animation[(library.Length + 1)..] : animation;

    Thing? Picked => _picked is { } picked ? _shown.FirstOrDefault(thing => thing.Track == picked.Track && Math.Abs(thing.Time - picked.Time) < 0.0005) : null;

    void Pick(int index)
    {
        if (index < 0 || index >= _shown.Count) return;
        _picked = (_shown[index].Track, _shown[index].Time);
        Play(false);
        Seek(_shown[index].Time);
        BuildForm();
    }

    void BuildForm()
    {
        Clear(_form);
        if (_game.Length > 0 || Picked is not { } thing || Open is not { } open) return;
        var card = new ForgeCard(thing.Method.Words, editable: false) { Name = "Thing" };
        card.SetIcon(thing.Method.Icon, ForgeUi.Accent);
        // (what the owner has seen in the game, as they saw it)
        bool seen = thing.Method.Name == "say" && !CutLive.NumbersIn(thing.Values[1].AsString()).Any()
            || thing.Method.Name == "turn_to" && !CutLive.Is(thing.Values[1].AsString()) && open.Root.GetNodeOrNull(thing.Values[0].AsString()) is { } turns && turns.GetMeta(CutsceneScene.ActorMeta, "").AsString() != CutsceneCues.Link;
        card.Badge.Set(seen ? ForgeStatus.Proven : ForgeStatus.Preview, seen ? "Proven" : "Preview", seen ? "Seen in the game" : "Not seen in the game yet.");
        var delete = ForgeUi.Button(ForgeButtonKind.Danger, "", "Remove", "Take this away", "DeleteThing");
        delete.Pressed += () => Try(() => Act("Remove from the cutscene", edit => edit.Remove(thing.Track, thing.Time)));
        card.AddAction(delete);
        var row = new HFlowContainer { Name = "Values", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.Body.AddChild(row);
        row.AddChild(new Label { Text = "At" });
        row.AddChild(Number("At", Math.Round(thing.Time, 3), 0, open.Animation.Length, 1.0 / 30, "s", "When it happens", value =>
        {
            if (Picked is not { } now || Math.Abs(now.Time - value) < 0.0005 || Open is not { } open) return;
            if (open.Animation.TrackFindKey(now.Track, value, Godot.Animation.FindMode.Approx) >= 0) throw new InvalidOperationException("Its track has another key at that time.");
            _picked = (now.Track, value);
            Act("Move in the cutscene", edit => edit.Move(now.Track, now.Time, value));
        }));
        for (int i = 0; i < thing.Method.Values.Length; i++) Field(row, i, thing);
        if (thing.Method.Name == "put_beside")
            card.Body.AddChild(ForgeUi.Hint("The preview leaves them where the scene has them: where the other one is then is known in the game only."
                + (Chosen?.Timeline?.Around is null ? " To see a whole cutscene made around Link here, tick Around Link instead, and stand everyone around him in the scene." : "")));
        _form.AddChild(card);
    }

    void Set(int index, Variant value)
    {
        if (Picked is not { } thing || thing.Values[index].Equals(value) || thing.Values[index].ToString() == value.ToString()) return;
        var values = thing.Values.ToList();
        values[index] = value;
        Act("Change the cutscene", edit => edit.Insert(thing.Track, thing.Time, thing.Plays ? value : CutsceneMethods.Key(thing.Method.Name, values)));
    }

    /// <summary>The box of one value of the chosen thing, with what it offers.</summary>
    void Field(Container row, int index, Thing thing)
    {
        var field = thing.Method.Values[index].Field;
        var value = thing.Values[index];
        LineEdit Box(string name, string hint, string tip, Func<IEnumerable<(string, string, bool)>>? offers, Func<string, Variant>? made = null, Func<string, string>? also = null)
        {
            var box = new LineEdit { Name = name, Text = State(value.AsString()), PlaceholderText = hint, TooltipText = tip, CustomMinimumSize = new Vector2(ForgeUi.Px(170), 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            void Keep() => Set(index, made is null ? box.Text.Trim() : made(box.Text.Trim()));
            if (offers is not null) FlagSuggest.AttachNames(box, name + "List", offers, () => Try(Keep), also);
            Typed(box, _ => Keep());
            row.AddChild(box);
            return box;
        }
        void Count(string name, string words, double least, double most, double step, string unit, string tip, bool whole)
        {
            row.AddChild(new Label { Text = words });
            row.AddChild(Number(name, value.AsDouble(), least, most, step, unit, tip, now => { if (whole) Set(index, (int)Math.Round(now)); else Set(index, now); }));
        }
        void Tick(string name, string words, string tip)
        {
            var box = new CheckBox { Name = name, Text = words, ButtonPressed = value.AsBool(), TooltipText = tip };
            box.Toggled += on => Try(() => Set(index, on));
            row.AddChild(box);
        }
        IEnumerable<(string, string, bool)> Live(bool places, bool directions) => new[] { CutsceneCues.Link }.Concat(People().Select(item => item.Item1)).Distinct().Where(name => name != thing.Values[0].AsString())
            .SelectMany(name => (places ? new[] { (CutLive.PositionOf(name), directions ? $"toward {name}, wherever they are then" : $"where {name} is then", false) } : [])
                .Concat(directions ? [(CutLive.DirectionOf(name), $"the way {name} faces then", false)] : []));
        IEnumerable<(string, string, bool)> People() => Open is { } open ? CutsceneScene.Performers(open.Root).Select(node => (node.Name.ToString(), node.GetMeta(CutsceneScene.ActorMeta).AsString(), false)) : [];
        switch (field)
        {
            case CutField.Speaker:
                Box("Who", "who says it", "A performer, a character of the game such as Npc_Kokiri_Saria_Child, or any name of your own. (The game's text box showed no name for one of your own when it was tried.)",
                    () => People().Concat(Candidates()).DistinctBy(item => item.Item1)).MaxLength = Cutscenes.LongestSpeaker;
                break;
            case CutField.Line:
                var says = Box("Says", "what is said", "The game's own text box says it, until the player presses A. Character voices are not used. {link:rupees}, {link:hearts} and {link:magic} show what Link has as the cutscene begins, and {link:maxRupees}, {link:maxHearts} and {link:maxMagic} the most he can.", null);
                (says.MaxLength, says.CustomMinimumSize) = (Cutscenes.LongestText, new Vector2(ForgeUi.Px(320), 0));
                break;
            case CutField.Seconds:
                Count("LineSeconds", "for", Cutscenes.ShortestShot, Cutscenes.LongestShot, 0.1, "s", "How long the preview shows it, and the most the timeline gives it. In the game it stays until the player presses A.", whole: false);
                break;
            case CutField.Meanwhile:
                Tick("Meanwhile", "the rest goes on meanwhile", "Off: the camera and the timeline stand still until the player presses A, and then go on from here. On: what is on the timeline within the line's seconds goes on while the box is open.");
                break;
            case CutField.Who when thing.Plays: row.AddChild(new Label { Text = value.AsString() }); break;
            case CutField.Who: Box("Performer", "who", "A performer of this cutscene", People); break;
            case CutField.Target:
                Box("Target", "at whom or what", "A performer, or another node of this scene for a place: add a Marker3D where it is. {link:position} is Link even when he is no performer, and {link:direction} the way he faces.", () => People().Concat(Live(places: true, directions: true)).Concat(Open is { } open
                    ? open.Root.GetChildren().OfType<Node3D>().Where(node => node.Owner is not null && node is not Camera3D && !node.HasMeta(CutsceneScene.ActorMeta)).Select(node => (node.Name.ToString(), "a place", false)) : []));
                break;
            case CutField.Animation:
                Box("Animation", "the animation", "The game's name for it. The list has those of this actor.", () => AnimationsOf(thing.Values[0].AsString()),
                    text => thing.Plays ? $"{CutsceneScene.States}/{text}" : text);
                break;
            case CutField.Mood: Count("Mood", "mood", 0, 5, 1, "", "0 to 5: which face each is differs, so try them", whole: true); break;
            case CutField.Flag:
                GameFlagNames.Request(_project, ManifestStore.LoadRequest(_project).Dump);
                Box("Flag", "the flag", "An on/off flag of the game, or of this mod", () => GameFlagNames.Bools(_project).Flags.Select(flag => (flag.Name, flag.Group, false)));
                break;
            case CutField.NumberFlag:
                Box("Flag", "the flag", "A flag that holds a whole number: one of this mod, or the game's name of one", () => ProjectFlags.Read(_project).Flags.Where(flag => flag.Number).Select(flag => (flag.Name, "this mod", false)));
                break;
            case CutField.Amount:
                Box("Amount", "a whole number", "A whole number, or one of the game's as the cutscene begins: " + string.Join(", ", CutLive.Numbers.Select(item => CutLive.Braced(item.Name))),
                    () => CutLive.Numbers.Select(item => (CutLive.Braced(item.Name), item.Words, false)),
                    text => CutLive.Is(text) ? text : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole) ? whole
                        : throw new InvalidOperationException($"\"{text}\" is no whole number, and no value in braces such as {{link:rupees}}."));
                break;
            case CutField.Place:
                Box("Place", "beside whom", "Where someone is as this happens: {link:position}, or another performer's name in place of link", () => Live(places: true, directions: false));
                break;
            case CutField.Faces:
                row.AddChild(new Label { Text = "facing" });
                Box("Faces", "what", "{link:position} to face them, {link:direction} to face the way they do", () => Live(places: true, directions: true));
                break;
            case CutField.Ahead: Count("Ahead", "ahead of them", -100, 100, 0.1, "m", "Below 0 is behind them", whole: false); break;
            case CutField.Side: Count("Side", "to their right", -100, 100, 0.1, "m", "Below 0 is to their left", whole: false); break;
            case CutField.Up: Count("Up", "up", -100, 100, 0.1, "m", "Above where they stand", whole: false); break;
            case CutField.Turned: Count("Turned", "turned by", -180, 180, 5, "°", "Degrees added to that", whole: false); break;
            case CutField.On: Tick("On", "on", "Whether the flag is turned on or off"); break;
            case CutField.White: Tick("White", "white", "To white, and not to black"); break;
            case CutField.Whole: Count("Whole", "", -1_000_000, 1_000_000, 1, "", "A whole number", whole: true); break;
            case CutField.Length: Count("Length", "length", 0, 3, 1, "", "0 is at once; 3 is the longest the game uses", whole: true); break;
            case CutField.Power: Count("Power", "power", 0.1, 3, 0.1, "", "How strong", whole: false); break;
            case CutField.Pattern: Count("Pattern", "pattern", 1, 20, 1, "", "The game uses 1, 2, 4 and 7 the most", whole: true); break;
            case CutField.Sound or CutField.Music:
                bool music = field == CutField.Music;
                GameSoundNames.Request(ManifestStore.LoadRequest(_project).Dump);
                var sound = Box(music ? "Music" : "Sound", music ? "find music by its name or a scene" : "find a sound by its name or a scene",
                    "The list has what the game's own events play, with the events that do. Type part of a name, or of a scene's, such as Kokiri."
                    + (music ? "" : " One of your own goes on an audio track: drag its file into the Animation panel."),
                    () => GameSoundNames.Of(music).Select(item => (item.Name, item.What.Length > 0 ? $"{item.What}; {item.Where}" : item.Where, false)), also: GameSoundNames.ScenesOf);
                sound.CustomMinimumSize = new Vector2(ForgeUi.Px(300), 0);
                var hear = new Button { Name = "Listen", Text = "Listen", TooltipText = "Plays the game's file here. The name often says little: hear it before you use it. Press again to stop." };
                hear.Pressed += () => Try(() =>
                {
                    if (_heard.Playing) { _heard.Stop(); return; }
                    if (sound.Text.Trim().Length == 0) throw new InvalidOperationException("Choose a sound first.");
                    _heard.Stream = GameSoundNames.Hear(sound.Text.Trim(), music, out string why) ?? throw new InvalidOperationException(why);
                    _heard.Play();
                });
                row.AddChild(hear);
                break;
            case CutField.Moment: Box("Moment", "a name for this moment", "Blocks hear it with \"a cutscene reaches a moment\", scripts with cutscenes.reached.on(...)", null); break;
        }
    }

    IEnumerable<(string, string, bool)> AnimationsOf(string who)
    {
        if (Open is not { } open || _stage is null || open.Root.GetNodeOrNull(who) is not Node3D node || !node.HasMeta(CutsceneScene.ActorMeta)) return [];
        var library = CutsceneStage.PlayerOf(node) is { } player && player.HasAnimationLibrary(CutsceneScene.States) ? player.GetAnimationLibrary(CutsceneScene.States) : null;
        return _stage.StatesOf(node.GetMeta(CutsceneScene.ActorMeta).AsString()).OrderBy(state => state.Name, StringComparer.Ordinal)
            .Select(state => (state.Name, library?.HasAnimation(state.Name) == true ? "shown here" : "not shown here", library?.HasAnimation(state.Name) != true));
    }

    // ---- changing the scene, with the editor's own undo ----

    /// <summary>Changes to the animation as one undo step. Undoing goes through them backwards.</summary>
    sealed class Edits(Animation animation)
    {
        readonly List<Action<EditorUndoRedoManager>> _do = [], _undo = [];
        int _tracks = animation.GetTrackCount();

        public void Property(GodotObject of, string name, Variant value)
        {
            var was = of.Get(name);
            _do.Add(manager => manager.AddDoProperty(of, name, value));
            _undo.Add(manager => manager.AddUndoProperty(of, name, was));
        }

        public int Track(Animation.TrackType type, NodePath path)
        {
            int track = _tracks++;
            _do.Add(manager =>
            {
                manager.AddDoMethod(animation, Godot.Animation.MethodName.AddTrack, (int)type);
                manager.AddDoMethod(animation, Godot.Animation.MethodName.TrackSetPath, track, path);
            });
            _undo.Add(manager => manager.AddUndoMethod(animation, Godot.Animation.MethodName.RemoveTrack, track));
            return track;
        }

        public void Insert(int track, double time, Variant value)
        {
            int there = track < animation.GetTrackCount() ? animation.TrackFindKey(track, time, Godot.Animation.FindMode.Approx) : -1;
            _do.Add(manager => manager.AddDoMethod(animation, Godot.Animation.MethodName.TrackInsertKey, track, time, value));
            if (there >= 0)
            {
                var was = animation.TrackGetKeyValue(track, there);
                float ease = animation.TrackGetKeyTransition(track, there);
                _undo.Add(manager => manager.AddUndoMethod(animation, Godot.Animation.MethodName.TrackInsertKey, track, time, was, ease));
            }
            else _undo.Add(manager => manager.AddUndoMethod(animation, Godot.Animation.MethodName.TrackRemoveKeyAtTime, track, time));
        }

        /// <summary>Gives a key another value, and leaves its easing.</summary>
        public void Set(int track, double time, Variant value)
        {
            int key = animation.TrackFindKey(track, time, Godot.Animation.FindMode.Approx);
            var was = animation.TrackGetKeyValue(track, key);
            _do.Add(manager => manager.AddDoMethod(animation, Godot.Animation.MethodName.TrackSetKeyValue, track, key, value));
            _undo.Add(manager => manager.AddUndoMethod(animation, Godot.Animation.MethodName.TrackSetKeyValue, track, key, was));
        }

        /// <summary>Gives a Bezier track other keys, all of them: one step for however many there are.</summary>
        public void Keys(GameCutsceneScene.TrackKeys keys)
        {
            string name = $"tracks/{keys.Track}/keys";
            var made = new Godot.Collections.Dictionary
            {
                ["times"] = keys.Keys.Select(key => (float)key.Time).ToArray(), ["points"] = keys.Keys.SelectMany(key => key.Value.AsGodotArray().Select(part => part.AsSingle())).ToArray(),
                ["handle_modes"] = new int[keys.Keys.Count],
            };
            var was = animation.Get(name);
            _do.Add(manager => { manager.AddDoProperty(animation, name, made); manager.AddDoMethod(animation, Resource.MethodName.EmitChanged); });
            // (undone from the last to the first)
            _undo.Add(manager => { manager.AddUndoProperty(animation, name, was); manager.AddUndoMethod(animation, Resource.MethodName.EmitChanged); });
        }

        public void Remove(int track, double time)
        {
            int key = animation.TrackFindKey(track, time, Godot.Animation.FindMode.Approx);
            if (key < 0) return;
            var was = animation.TrackGetKeyValue(track, key);
            _do.Add(manager => manager.AddDoMethod(animation, Godot.Animation.MethodName.TrackRemoveKeyAtTime, track, time));
            _undo.Add(manager => manager.AddUndoMethod(animation, Godot.Animation.MethodName.TrackInsertKey, track, time, was));
        }

        public void Move(int track, double from, double to)
        {
            int key = animation.TrackFindKey(track, from, Godot.Animation.FindMode.Approx);
            if (key < 0) return;
            var value = animation.TrackGetKeyValue(track, key);
            Remove(track, from);
            Insert(track, to, value);
        }

        public void Commit(EditorUndoRedoManager manager, string name, GodotObject context)
        {
            manager.CreateAction(name, customContext: context);
            foreach (var step in _do) step(manager);
            foreach (var step in Enumerable.Reverse(_undo)) step(manager);
            manager.CommitAction();
        }
    }

    void Act(string name, Action<Edits> fill)
    {
        if (Open is not { } open) throw new InvalidOperationException("Open the cutscene's timeline first.");
        if (SceneUndo is null) return;
        var edits = new Edits(open.Animation);
        fill(edits);
        edits.Commit(SceneUndo, name, open.Root);
        Things(force: true);
        Seek(Now);
        _status.Text = "Save the scene (Ctrl+S) to have the change in the mod.";
    }

    /// <summary>Adds a call of an event's method at the playhead, and chooses it for its values to be filled in.</summary>
    void AddCall(string name)
    {
        if (Open is not { } open) return;
        var method = CutsceneMethods.Of(name)!;
        double at = Now;
        // Whom it is about: who is selected in the scene, else whoever is there.
        string who = (EditorInterface.Singleton.GetSelection().GetSelectedNodes().OfType<Node3D>().FirstOrDefault(node => node.HasMeta(CutsceneScene.ActorMeta))
            ?? CutsceneScene.Performers(open.Root).FirstOrDefault(node => node.GetMeta(CutsceneScene.ActorMeta).AsString() != CutsceneCues.Link)
            ?? CutsceneScene.Performers(open.Root).FirstOrDefault())?.Name ?? "";
        var values = method.Values.Select(value => value.Field is CutField.Who or CutField.Speaker ? who : value.Default);
        Act(method.Words, edit =>
        {
            int track = CutsceneScene.MethodTrack(open.Animation, at) ?? edit.Track(Godot.Animation.TrackType.Method, CutsceneScene.Events);
            edit.Insert(track, at, CutsceneMethods.Key(name, values));
            _picked = (track, at);
        });
    }

    /// <summary>
    /// A performer plays an animation at the playhead: a key on its playback track, which Godot plays too. One whose model
    /// has no clips here is told by the Events node's method.
    /// </summary>
    void AddAnimation(Node3D performer)
    {
        if (Open is not { } open) return;
        double at = Now;
        if (CutsceneStage.PlayerOf(performer) is not { } player || !player.HasAnimationLibrary(CutsceneScene.States) || player.GetAnimationLibrary(CutsceneScene.States).GetAnimationList() is not { Count: > 0 } names)
        {
            Act("Play an animation", edit =>
            {
                int track = CutsceneScene.MethodTrack(open.Animation, at) ?? edit.Track(Godot.Animation.TrackType.Method, CutsceneScene.Events);
                edit.Insert(track, at, CutsceneMethods.Key("play_animation", [performer.Name.ToString(), ""]));
                _picked = (track, at);
            });
            return;
        }
        string first = names.Select(name => name.ToString()).OrderBy(name => name.Contains("Wait", StringComparison.Ordinal) ? 0 : 1).ThenBy(name => name.Length).First();
        NodePath path = open.Root.GetPathTo(player);
        Act("Play an animation", edit =>
        {
            int track = open.Animation.FindTrack(path, Godot.Animation.TrackType.Animation);
            if (track < 0) track = edit.Track(Godot.Animation.TrackType.Animation, path);
            edit.Insert(track, at, $"{CutsceneScene.States}/{first}");
            _picked = (track, at);
        });
    }

    /// <summary>The node of the cutscene's scene that is selected in the Scene dock.</summary>
    Node3D? Selected() => Open is { } open ? EditorInterface.Singleton.GetSelection().GetSelectedNodes().OfType<Node3D>()
        .FirstOrDefault(node => node != open.Root && node.Owner == open.Root && open.Root.IsAncestorOf(node)) : null;

    /// <summary>Adds a node, and selects it once it is there. One added under a performer goes with them.</summary>
    void Add(string name, Node over, Node3D node)
    {
        if (Open is not { } open || SceneUndo is not { } undo) { node.Free(); return; }
        undo.CreateAction(name, customContext: open.Root);
        undo.AddDoMethod(over, Node.MethodName.AddChild, node, true);
        undo.AddDoProperty(node, "owner", open.Root);
        undo.AddDoReference(node);
        undo.AddUndoMethod(over, Node.MethodName.RemoveChild, node);
        undo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        EditorInterface.Singleton.EditNode(node);
    }

    /// <summary>Adds a node that goes with or looks at someone, as they are in the game. With a performer selected, it follows them.</summary>
    void AddLive()
    {
        if (Open is not { } open) throw new InvalidOperationException("Open the cutscene's timeline first.");
        var picked = Selected();
        var who = picked is not null && picked.HasMeta(CutsceneScene.ActorMeta) ? picked : null;
        Node over = who is not null || picked is null ? open.Root : picked;
        var node = new Node3D { Name = who is null ? "Live" : $"With_{who.Name}" };
        node.SetScript(ResourceLoader.Load<Script>(CutsceneScene.LiveScript));
        if (who is not null) node.Set("follow", new NodePath($"../{who.Name}"));
        Add("Add a live node", over, node);
        _status.Text = $"{node.Name} is added. Choose whom it follows or looks at in the Inspector, then put a camera under it.";
    }

    /// <summary>Has the cutscene see from a camera from the playhead on, or from a new one at the 3D tab's view.</summary>
    void CutToCamera(Camera3D? to)
    {
        if (Open is not { } open) throw new InvalidOperationException("Open the cutscene's timeline first.");
        double at = Now;
        var animation = open.Animation;
        var from = CutsceneScene.CameraAt(open.Root, animation, 0);
        if (to is null)
        {
            if (EditorView(open.Root) is not { } view) throw new InvalidOperationException("The 3D tab has no camera to take.");
            var over = Selected() is { } picked and not Camera3D ? picked : open.Root;
            to = new Camera3D
            {
                Name = "Camera2", Fov = (float)view.Fov, Far = 4000,
                Transform = over.GlobalTransform.AffineInverse() * open.Root.GlobalTransform * CutsceneScene.Transform(view),
            };
            Add("Add a camera", over, to);
        }
        var camera = to;
        Act("Cut to a camera", edit =>
        {
            // (what sees until then says so too, for Godot's own playback to go back to it)
            if (from is not null && from != camera && at > 0) Current(from, 0, only: true);
            Current(camera, at, only: false);

            void Current(Camera3D of, double time, bool only)
            {
                var path = new NodePath(open.Root.GetPathTo(of) + ":current");
                int track = animation.FindTrack(path, Godot.Animation.TrackType.Value);
                if (only && track >= 0 && animation.TrackFindKey(track, time, Godot.Animation.FindMode.Approx) >= 0) return;
                if (track < 0) track = edit.Track(Godot.Animation.TrackType.Value, path);
                edit.Insert(track, time, true);
            }
        });
        _live.ButtonPressed = false;
    }

    readonly Dictionary<ulong, Node> _under = [];
    ulong _watched;
    double _sinceMoved;

    /// <summary>
    /// A keyed node put under another one in the Scene dock stays where it was: Godot gives its tracks their new path, but
    /// leaves their keys as they are, which are places in the old parent's space.
    /// </summary>
    void Moved()
    {
        if (Open is not { } open || SceneUndo is not { } manager) { _under.Clear(); _watched = 0; return; }
        if (_watched != open.Root.GetInstanceId()) { _under.Clear(); _watched = open.Root.GetInstanceId(); }
        var keyed = new HashSet<Node3D>();
        for (int track = 0; track < open.Animation.GetTrackCount(); track++)
            if (Space(open.Animation, track) is not null && open.Root.GetNodeOrNull(open.Animation.TrackGetPath(track).ToString().Split(':')[0]) is Node3D node && node != open.Root)
                keyed.Add(node);
        foreach (var node in keyed)
        {
            var now = node.GetParent();
            bool known = _under.TryGetValue(node.GetInstanceId(), out var was);
            _under[node.GetInstanceId()] = now;
            // (one an undo or a redo moved has its keys from there too)
            if (!known || was == now || !IsInstanceValid(was) || !was!.IsInsideTree()
                || manager.GetHistoryUndoRedo(manager.GetObjectHistoryId(open.Root)).HasRedo()) continue;
            Rekey(open, node, was, now);
        }
    }

    /// <summary>What a track's keys are of a node's place in its parent's space; null for another track.</summary>
    static string? Space(Animation animation, int track)
    {
        string path = animation.TrackGetPath(track), property = path.Contains(':') ? path[(path.IndexOf(':') + 1)..] : "";
        return animation.TrackGetType(track) switch
        {
            Godot.Animation.TrackType.Position3D => "position", Godot.Animation.TrackType.Rotation3D => "quaternion",
            Godot.Animation.TrackType.Value when property is "position" or "rotation" or "rotation_degrees" or "quaternion" or "transform" => property,
            _ => null,
        };
    }

    void Rekey((Node3D Root, AnimationPlayer Player, Animation Animation) open, Node3D node, Node from, Node to)
    {
        double now = Now;
        string path = open.Root.GetPathTo(node);
        var made = new List<(int Track, double Time, Variant Value)>();
        for (int track = 0; track < open.Animation.GetTrackCount(); track++)
        {
            if (open.Animation.TrackGetPath(track).ToString().Split(':')[0] != path || Space(open.Animation, track) is not { } kind) continue;
            for (int key = 0; key < open.Animation.TrackGetKeyCount(track); key++)
            {
                double time = open.Animation.TrackGetKeyTime(track, key);
                open.Player.Seek(time, update: true);
                var into = At(to).AffineInverse() * At(from);
                var turn = into.Basis.GetRotationQuaternion();
                var value = open.Animation.TrackGetKeyValue(track, key);
                made.Add((track, time, kind switch
                {
                    "position" => into * value.AsVector3(),
                    "quaternion" => (turn * value.AsQuaternion()).Normalized(),
                    "transform" => into * value.AsTransform3D(),
                    "rotation" => new Basis(turn * new Quaternion(Basis.FromEuler(value.AsVector3()))).GetEuler(),
                    _ => Degrees(new Basis(turn * new Quaternion(Basis.FromEuler(value.AsVector3() * Mathf.Pi / 180))).GetEuler()),
                }));
            }
        }
        if (made.Count > 0)
            Act($"Keep the keys of {node.Name} where they were", edit => { foreach (var (track, time, value) in made) edit.Set(track, time, value); });
        Seek(now);
        if (made.Count > 0) _status.Text = $"{node.Name} is under {to.Name} now, and its keys were changed to be where they were. Save the scene (Ctrl+S) to have the change in the mod.";

        static Vector3 Degrees(Vector3 angles) => angles * 180 / Mathf.Pi;
        static Transform3D At(Node node)
        {
            // (what goes with someone is put where they are once a frame, and not by the seek)
            var over = new List<Node>();
            for (Node? at = node; at is not null; at = at.GetParent()) if (CutsceneScene.IsLive(at)) over.Insert(0, at);
            foreach (var live in over) live.Call("settle");
            return node is Node3D place ? place.GlobalTransform : Transform3D.Identity;
        }
    }

    /// <summary>Keys the cutscene's camera at the playhead where the 3D tab's view is.</summary>
    public void KeyCamera(bool cut) => Try(() =>
    {
        if (_game.Length > 0) { KeyShot(whole: false); return; }
        if (Open is not { } open) throw new InvalidOperationException("Open the cutscene's timeline first.");
        double at = Now;
        var animation = open.Animation;
        if (CutsceneScene.CameraAt(open.Root, animation, at) is not { } camera || camera.GetParent() is not { } parent) throw new InvalidOperationException("The scene has no Camera3D: add one called Camera.");
        if (CutsceneScene.IsLive(camera)) throw new InvalidOperationException($"{camera.Name} itself follows or looks at someone, which decides where it is. Put a camera under a live node instead, and key that.");
        if (EditorView(open.Root) is not { } view) throw new InvalidOperationException("The 3D tab has no camera to take.");
        _live.ButtonPressed = false;
        var world = open.Root.GlobalTransform * CutsceneScene.Transform(view);
        var where = parent is Node3D over ? over.GlobalTransform.AffineInverse() * world : world;
        Act(cut ? "Cut to a view" : "Key the camera", edit =>
        {
            foreach (var (type, path, value) in CutsceneScene.CameraKeys(open.Root.GetPathTo(camera), where, (float)view.Fov))
            {
                int track = animation.FindTrack(path, type);
                bool made = track < 0;
                if (made) track = edit.Track(type, path);
                if (cut && at > CutsceneScene.CutGap && !made && animation.TrackGetKeyCount(track) > 0)
                    edit.Insert(track, at - CutsceneScene.CutGap, type switch
                    {
                        Godot.Animation.TrackType.Position3D => animation.PositionTrackInterpolate(track, at), Godot.Animation.TrackType.Rotation3D => animation.RotationTrackInterpolate(track, at),
                        _ => animation.ValueTrackInterpolate(track, at),
                    });
                edit.Insert(track, at, value);
            }
            edit.Property(camera, "transform", where);
            edit.Property(camera, "fov", (float)view.Fov);
        });
    });

    /// <summary>Who can be added: Link, the actors around the cutscene, the nearest first, and the project's other models.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> Candidates()
    {
        yield return (CutsceneCues.Link, "the player", false);
        if (Open is not { } open) yield break;
        var near = CutsceneStage.InMap(open.Root, Eye(open.Root));
        foreach (var group in near.GroupBy(item => item.Actor).OrderBy(group => group.Key.StartsWith("Npc_", StringComparison.Ordinal) ? 0 : 1).ThenBy(group => group.First().Far))
            yield return (group.Key, $"{(group.Count() > 1 ? $"{group.Count()} in the map, " : "")}{group.First().Far:0} m away", false);
    }

    static Vector3 Eye(Node3D root) => EditorInterface.Singleton.GetEditorViewport3D(0)?.GetCamera3D()?.GlobalPosition ?? root.GlobalPosition;

    void AddPerformer()
    {
        if (Open is not { } open || _stage is not { } stage || SceneUndo is null) return;
        string actor = _who.Text.Trim();
        if (actor.Length == 0) throw new InvalidOperationException("Write who: Link, or an actor such as Npc_Kokiri_006_Child.");
        if (Cutscenes.Same(actor, CutsceneCues.Link)) actor = CutsceneCues.Link;
        if (actor == CutsceneCues.Link && CutsceneScene.Performers(open.Root).Any(node => node.GetMeta(CutsceneScene.ActorMeta).AsString() == actor)) throw new InvalidOperationException("Link is in it already.");
        var taken = CutsceneScene.Performers(open.Root).Select(node => node.GetMeta(CutsceneScene.HashMeta, "").AsString()).ToHashSet();
        (Node3D, ulong)? from = null;
        if (!_made.ButtonPressed && actor != CutsceneCues.Link)
        {
            var found = CutsceneStage.InMap(open.Root, Eye(open.Root)).Where(item => item.Actor == actor && !taken.Contains(item.Hash.ToString("x16"))).ToList();
            if (found.Count == 0) throw new InvalidOperationException(stage.Loading ? "The map is still being read: try again in a moment."
                : $"The map around the cutscene has no {(taken.Count > 0 ? "other " : "")}{actor}. Tick \"{_made.Text}\" to have the game make one for the cutscene.");
            from = (found[0].Node, found[0].Hash);
        }
        else if (actor != CutsceneCues.Link && !Godot.FileAccess.FileExists(ProjectPaths.ModelScene(actor)) && stage.Dump?.Exists($"Pack/Actor/{actor}.pack.zs") != true)
            throw new InvalidOperationException($"The game has no actor {actor}.");
        if (stage.Reads(actor) && !_reading)
        {
            // The import blocks the editor: it is said first.
            _status.Text = $"Reading {actor}'s model and animations from the game's files, which takes about a minute the first time. The editor waits until it is done.";
            _reading = true;
            GetTree().CreateTimer(0.2).Timeout += () => { Try(AddPerformer); _reading = false; };
            return;
        }
        var ahead = EditorView(open.Root) is { } view ? CutsceneStage.GroundSeen(open.Root, CutsceneScene.Transform(view), LookAhead) : Vector3.Zero;
        var node = stage.Make(open.Root, actor, from, ahead);
        SceneUndo.CreateAction($"Add {node.Name} to the cutscene", customContext: open.Root);
        SceneUndo.AddDoMethod(open.Root, Node.MethodName.AddChild, node, true);
        SceneUndo.AddDoProperty(node, "owner", open.Root);
        SceneUndo.AddDoReference(node);
        SceneUndo.AddUndoMethod(open.Root, Node.MethodName.RemoveChild, node);
        SceneUndo.CommitAction();
        foreach (var part in node.SceneFilePath.Length == 0 ? node.GetChildren() : []) part.Owner = open.Root;
        stage.Dress(open.Root);
        CutsceneStage.Hide(open.Root);
        _who.Text = "";
        _made.ButtonPressed = false;
        _status.Text = $"{node.Name} is in the cutscene. Move it in the 3D tab with keys on its position, and give it animations with Add.";
    }

    // ---- the 3D tab ----

    /// <summary>The game's name of the map open in the editor, or null.</summary>
    string? OpenMap() => EditorInterface.Singleton.GetEditedSceneRoot() is Node3D root && !CutsceneScene.Is(root)
        && ActorMaps.Banc(_project, root) is { Length: > 0 } banc ? Blocks.GameMapName(banc) : null;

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

    // ---- the preview, and the Animation panel's playhead ----

    /// <summary>
    /// The box of the Animation panel that has the playhead's time: Godot has no call for it, and setting the box moves the
    /// playhead. Null when this Godot's panel is another.
    /// </summary>
    SpinBox? Frame()
    {
        if (IsInstanceValid(_frame)) return _frame;
        var panel = EditorInterface.Singleton.GetBaseControl().FindChildren("*", "AnimationPlayerEditor", true, false).FirstOrDefault();
        return _frame = panel?.FindChildren("*", "SpinBox", true, false).OfType<SpinBox>().FirstOrDefault();
    }

    /// <summary>The playhead's time.</summary>
    double Now => Open is { } open ? Math.Clamp(Math.Round(Frame()?.Value ?? _playTime, 4), 0, open.Animation.Length) : 0;

    void Seek(double time)
    {
        if (Open is not { } open) return;
        _playTime = Math.Clamp(time, 0, open.Animation.Length);
        if (open.Player.AssignedAnimation != CutsceneScene.Animation) open.Player.AssignedAnimation = CutsceneScene.Animation;
        if (Frame() is { } frame)
        {
            // (the box only tells of a change, and what is at the playhead may have changed without it)
            if (Math.Abs(frame.Value - _playTime) < 1e-6) open.Player.Seek(_playTime, update: true); else frame.Value = _playTime;
        }
        else open.Player.Seek(_playTime, update: true);
        Picture();
    }

    void Play(bool on)
    {
        if (on && Open is null) return;
        if (on) { _playTime = Now >= Open!.Value.Animation.Length - 0.02 ? 0 : Now; _live.ButtonPressed = false; ShowPanel(); }
        _playing = on;
        _saying = null;
        _toSay.Clear();
        if (on) foreach (var thing in _shown) if (StandsStill(thing) && thing.Time >= _playTime - 1e-6) _toSay.Enqueue(thing);
        _play.Text = on ? "Stop" : "Play";
        _play.SetIcon(on ? "Stop" : "Play");
    }

    static bool StandsStill(Thing thing) => thing.Method.Name == "say" && !thing.Values[3].AsBool();

    /// <summary>
    /// Plays on as the game does: it stands still at a line, here for the line's seconds, and goes on where the game would.
    /// </summary>
    void PlayOn(double delta, double length)
    {
        if (_saying is { } said)
        {
            if ((_sayFor -= delta) > 0) { Picture(); return; }
            _saying = null;
            if (!_toSay.TryPeek(out var after) || after.Time > said.Time + 1e-6)
            {
                // (as the scene was last saved: a line moved since goes on from where it is)
                double on = Chosen is { } scene ? CutsceneEvents.Lines(scene).LastOrDefault(line => Math.Abs(line.From - said.Time) < 0.002)?.On ?? said.Time : said.Time;
                Seek(on);
            }
            return;
        }
        if (_toSay.TryPeek(out var next) && next.Time <= _playTime + delta)
        {
            _saying = _toSay.Dequeue();
            _sayFor = _saying.Values[2].AsDouble();
            Seek(next.Time);
            return;
        }
        Seek(_playTime + delta);
        if (_playTime >= length) Play(false);
    }

    public override void _Process(double delta)
    {
        if (_stage?.Loading == true && _stage.Step(EditorInterface.Singleton.GetEditedSceneRoot())) { Cast(); Picture(); }
        MakeOn();
        if ((_sinceMoved += delta) > 0.1) { _sinceMoved = 0; Try(Moved); }
        if (!IsVisibleInTree()) return;
        if ((_sinceLook += delta) > 0.25) { _sinceLook = 0; Things(); Behind(); }
        if (_playing && Open is { } open)
            PlayOn(delta, open.Animation.Length);
        else Picture();
    }

    /// <summary>Draws the preview: what the cutscene's camera sees at the playhead with the line that is said, or the 3D tab's view.</summary>
    void Picture()
    {
        if (!IsInsideTree() || _project.Length == 0) return;
        var open = Open;
        double time = Now;
        bool live = _live.ButtonPressed;
        _building = true;
        _time.MaxValue = Math.Max(0.01, open?.Animation.Length ?? 0.01);
        _time.Value = time;
        _building = false;
        string stamp = time.ToString("0.00", CultureInfo.InvariantCulture);
        _at.Text = $"At {stamp} s";
        _clock.Text = open is null ? "" : $"{stamp} / {open.Value.Animation.Length.ToString("0.0", CultureInfo.InvariantCulture)} s";
        CutView? view = null;
        if (open is { } shown)
            view = live ? EditorView(shown.Root) : CutsceneScene.CameraAt(shown.Root, shown.Animation, time) is { } camera
                ? CutsceneScene.View(shown.Root.GlobalTransform.AffineInverse() * camera.GlobalTransform, camera.Fov) : null;
        SayShot(time);
        string why = _making is not null ? "It is made from the game's files. See the line below the list." : Chosen is null && _game.Length == 0 ? "No cutscene is chosen." : open is null ? "Open its timeline to see it here." : view is null ? "The scene has no camera." : "";
        _nothing.Text = why;
        _camera.Visible = why.Length == 0;
        if (open is { } there && view is { } now)
        {
            var world = there.Root.GetWorld3D();
            if (_view.World3D != world) _view.World3D = world;
            _camera.GlobalTransform = there.Root.GlobalTransform * CutsceneScene.Transform(now);
            _camera.Fov = (float)now.Fov;
            _camera.Current = true;
        }
        else if (_view.World3D is not null) _view.World3D = null;
        // (one that all stands still at has no time on the timeline: it is shown at its key)
        var line = live ? null : _saying ?? _shown.LastOrDefault(thing => thing.Method.Name == "say" && thing.Time <= time + 1e-6
            && time < thing.Time + (StandsStill(thing) ? _playing ? 0 : 1.0 / 30 : thing.Values[2].AsDouble()));
        _topBar.Visible = _bottomBar.Visible = !live && open is not null && Chosen is { Bars: true } scene && !Cutscenes.InGameBox(scene);
        _lineBox.Visible = line is not null;
        if (line is null) return;
        float share = _lineBox.GetParent<Control>().Size.Y / 1080;
        _speaker.Text = line.Values[0].AsString();
        _speaker.Visible = _speaker.Text.Length > 0;
        _said.Text = line.Values[1].AsString();
        _speaker.AddThemeFontSizeOverride("font_size", Math.Max(8, (int)(30 * share)));
        _said.AddThemeFontSizeOverride("font_size", Math.Max(9, (int)(38 * share)));
    }
}
