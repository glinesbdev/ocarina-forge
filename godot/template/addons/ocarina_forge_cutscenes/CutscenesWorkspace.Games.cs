using System.Globalization;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The game's own cutscenes in the Cutscenes tab: the list of them, and what is said and done about the one that is open.
/// It is a scene too (<see cref="GameCutsceneScene"/>), on the same Animation panel and in the same preview.
/// </summary>
public partial class CutscenesWorkspace
{
    readonly LineEdit _find = new() { Name = "FindGame", PlaceholderText = "find by map, name or who is in it", ClearButtonEnabled = true };
    readonly ItemList _games = new() { Name = "Games", SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.6f, AllowReselect = true };
    readonly Label _shot = new() { Name = "Shot", SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly ForgeButton _hold = ForgeUi.Button(ForgeButtonKind.Secondary, "Hold this view for the whole shot", "Pin", "The shot's camera stands where the 3D tab's view is from its first frame to its last. Then key it anew from there.", "HoldView");
    readonly ForgeButton _putBack = ForgeUi.Button(ForgeButtonKind.Secondary, "Put back the game's shot", "UndoRedo", "The shot at the playhead has the game's own keys again", "PutBack");
    readonly ForgeButton _putAllBack = ForgeUi.Button(ForgeButtonKind.Secondary, "Put back all shots", "UndoRedo", "Every shot of this cutscene has the game's own keys again", "PutAllBack");

    List<GameCutsceneInfo> _allGames = [];
    List<string> _listed = [];
    /// <summary>The game's cutscene that is chosen, by its name, or empty when one of the mod's own is.</summary>
    string _game = "";
    GameCutscene? _source;
    /// <summary>What the mod has of its cameras, as the scene was last saved.</summary>
    Dictionary<(string Shot, CameraChannel Channel), GameChannelChange> _changes = [];
    List<string> _gameNotes = [];
    /// <summary>The scene of one being made, a step at a time, and the frames to wait before the next: the words for it are drawn first.</summary>
    IEnumerator<string>? _making;
    int _wait;

    GameCutsceneInfo? Game => _allGames.FirstOrDefault(item => item.Name == _game);

    IEnumerable<Control> BuildGames()
    {
        _find.TextChanged += _ => ListGames();
        _games.ItemSelected += index => Try(() => { if (index >= 0 && index < _listed.Count) ChooseGame(_listed[(int)index]); });
        _hold.Pressed += () => Try(() => KeyShot(whole: true));
        _putBack.Pressed += () => Try(() => PutBack(all: false));
        _putAllBack.Pressed += () => Try(() => PutBack(all: true));
        return [new Label { Text = "The game's cutscenes", ThemeTypeVariation = "HeaderSmall" }, _find, _games];
    }

    void LoadGames()
    {
        if (_allGames.Count > 0 || _stage?.Dump is not { } dump) return;
        _allGames = GameCutscenes.List(dump);
        ListGames();
    }

    void ListGames()
    {
        string[] words = _find.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var changed = GameCutscenes.Changed(_project).ToHashSet(StringComparer.Ordinal);
        _games.Clear();
        _listed = [];
        foreach (var item in _allGames)
        {
            string where = Where(item);
            if (!words.All(word => $"{where} {item.Map} {item.Name} {string.Join(' ', item.Cast)}".Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            int at = _games.AddItem($"{item.Name}   {where}", changed.Contains(item.Name) ? ForgeUi.Icon("Edit") : null);
            _games.SetItemTooltip(at, $"{item.Name}, {Length(item.Seconds)}, {item.Shots} shots{(changed.Contains(item.Name) ? ". Your mod changes its camera." : "")}");
            _listed.Add(item.Name);
            if (item.Name == _game) _games.Select(at);
        }
    }

    static string Where(GameCutsceneInfo item) => item.Map.Length == 0 ? "(no map)" : MapPaths.ForBanc(item.Map) is var paths && paths.Age == "shared" ? paths.Name : $"{paths.Name} ({paths.Age})";
    static string Length(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    void ChooseGame(string name)
    {
        // (the list goes back to the one that is being made)
        if (_making is not null) { ListGames(); return; }
        if (name == _game && Open is not null) return;
        Play(false);
        if (_stage?.Dump is not { } dump) throw new InvalidOperationException("The project has no game files to read it from.");
        SetGame(name);
        if (GameCutsceneScene.Current(dump, _project, name)) OpenGame();
        else
        {
            if (Open is { } open && Version(open.Root) is { } now && _kept is { } kept && kept.Scene == open.Root.SceneFilePath && kept.Version != now)
                throw new InvalidOperationException("Its scene is open with changes that are not saved. Save or close it first.");
            (_making, _wait) = (GameCutsceneScene.Make(dump, _project, name), 0);
        }
        Rebuild();
        Picture();
    }

    void SetGame(string name)
    {
        if (_game == name) return;
        (_game, _source, _changes, _gameNotes, _shownAs) = (name, null, [], [], "");
        if (name.Length == 0 || _stage?.Dump is not { } dump) return;
        try
        {
            _source = GameCutscenes.Read(dump, name);
            _changes = GameCutscenes.ReadChanges(_project, name);
            GameFile(name).Took();
        }
        catch (Exception ex) when (ex is ImportException or InvalidDataException) { _status.Text = ex.Message; }
    }

    /// <summary>One more step of making a scene, once the words for it are on the screen: each step holds up the editor.</summary>
    void MakeOn()
    {
        if (_making is not { } making || _wait-- > 0) return;
        try
        {
            if (making.MoveNext())
            {
                (_status.Text, _wait) = (making.Current, 2);
                return;
            }
            _making = null;
            _status.Text = "";
            OpenGame(made: true);
        }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _making = null;
            _status.Text = $"{_game} cannot be shown: {ex.Message}";
        }
        Rebuild();
    }

    /// <param name="made">It was just made: one the editor has open is read again.</param>
    void OpenGame(bool made = false)
    {
        string scene = GameCutsceneScene.PathOf(_game);
        bool held = made && EditorInterface.Singleton.GetOpenScenes().Contains(scene);
        EditorInterface.Singleton.OpenSceneFromPath(scene);
        if (held) EditorInterface.Singleton.ReloadSceneFromPath(scene);
        Callable.From(() => { if (IsInsideTree()) EditorInterface.Singleton.SetMainScreenEditor(CutscenesPlugin.TabName); }).CallDeferred();
    }

    /// <summary>The files of the game's cutscenes shown here, as each was last read or written.</summary>
    readonly Dictionary<string, OpenCopy> _gameFiles = new(StringComparer.Ordinal);

    OpenCopy GameFile(string name)
    {
        if (_gameFiles.TryGetValue(name, out var file)) return file;
        _gameFiles[name] = file = new OpenCopy();
        file.Took(GameCutscenes.File(_project, name));
        return file;
    }

    /// <summary>The editor saved the scene of one: what it changes of the game's cameras is kept with the mod.</summary>
    void SavedGame(string name, string path)
    {
        if (_stage is null) Load();
        if (_stage?.Dump is not { } dump) throw new InvalidOperationException("The project has no game files to compare the cutscene with, so its changes are not kept.");
        try
        {
            // (the scene is what the author made: another text that came into the file meanwhile is kept beside it)
            string? said = GameFile(name).BeforeWriting(_project);
            GameCutsceneScene.Changes read;
            if (EditorInterface.Singleton.GetEditedSceneRoot() is Node3D root && root.SceneFilePath == path && CutsceneScene.PlayerOf(root) is { } player)
            {
                double at = Now;
                if (player.AssignedAnimation != CutsceneScene.Animation) player.AssignedAnimation = CutsceneScene.Animation;
                read = GameCutsceneScene.Keep(dump, _project, name, root, time => player.Seek(time, update: true)).Read;
                player.Seek(at, update: true);
                if (Version(root) is { } version) _kept = (path, version);
            }
            else
            {
                // (with stand-ins for the models: its cameras are what counts)
                using var packed = ModelStubLoader.Load(path) ?? throw new InvalidOperationException($"{path} could not be read.");
                var alone = packed.Instantiate();
                try { read = GameCutsceneScene.Keep(dump, _project, name, alone, null).Read; }
                finally { alone.Free(); }
            }
            GameFile(name).Took();
            ModFileWatch.Tell(said);
            if (name == _game) (_changes, _gameNotes) = (read.Found, read.Notes);
            _footer.Saved();
            _behind = false;
            int shots = read.Found.Keys.Select(key => key.Shot).Distinct().Count();
            _status.Text = shots == 0 ? $"{name} is as the game has it." : $"The mod changes the camera of {shots} {(shots == 1 ? "shot" : "shots")} of {name}. Export the mod to have it in the game.";
        }
        catch (Exception ex) when (ex is ImportException or InvalidDataException) { throw new InvalidOperationException(ex.Message, ex); }
        ListGames();
        if (name == _game) Rebuild();
    }

    ForgeCard BuildGame()
    {
        var card = new ForgeCard(_game, editable: false) { Name = "Game" };
        card.SetIcon("Camera3D", ForgeUi.Accent);
        card.Badge.Set(ForgeStatus.Preview, "Preview", "Seen in the game: a view held for a whole shot. A shot that moves by changed keys was not yet.");
        if (Game is { } info)
            card.Body.AddChild(ForgeUi.Hint($"One of the game's: {Where(info)}, {Length(info.Seconds)}, {info.Shots} shots. Each shot is a camera with the game's own keys, as Bezier tracks. "
                + "Change those and save: the mod gets only what you changed of the cameras. The words are changed in the Forge tab, under Game texts."));
        if (_making is not null) return card;
        if (Open is null)
        {
            var open = ForgeUi.Button(ForgeButtonKind.Primary, "Open its timeline", "Animation", $"Opens {GameCutsceneScene.PathOf(_game)}, or makes it from the game's files", "OpenGame");
            open.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            open.Pressed += () => Try(() => ChooseGame(_game));
            card.Body.AddChild(open);
            return card;
        }
        card.Body.AddChild(_shot);
        var tools = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var button in new[] { _hold, _putBack, _putAllBack }) tools.AddChild(button);
        card.Body.AddChild(tools);
        var notes = _gameNotes.Concat(GameCutsceneScene.NotesOf(Open.Value.Root)).ToList();
        if (notes.Count > 0) card.Body.AddChild(ForgeUi.Hint(string.Join('\n', notes.Take(10).Select(note => "Note: " + note)) + (notes.Count > 10 ? $"\nAnd {notes.Count - 10} more." : "")));
        return card;
    }

    /// <summary>These are kept while cards come and go.</summary>
    void KeepGameTools()
    {
        foreach (var control in new Control[] { _shot, _hold, _putBack, _putAllBack }) control.GetParent()?.RemoveChild(control);
    }

    void FreeGameTools()
    {
        foreach (var control in new Control[] { _shot, _hold, _putBack, _putAllBack }) if (IsInstanceValid(control) && control.GetParent() is null) control.Free();
    }

    /// <summary>Says which shot is at the playhead.</summary>
    void SayShot(double time)
    {
        if (_game.Length == 0 || Open is not { } open || _shot.GetParent() is null) return;
        var shots = GameCutsceneScene.Shots(open.Root);
        var now = GameCutsceneScene.ShotAt(open.Root, open.Animation, time);
        int at = now is null ? -1 : shots.FindIndex(shot => shot.Node == now.Node);
        bool changed = now is not null && _changes.Keys.Any(key => key.Shot == now.Name);
        string From(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);
        string said = now is null ? "The game's camera of no shot sees this." : $"Shot {now.Name}, {at + 1} of {shots.Count}, from {From(now.Start / GameCutscenes.Fps)} to "
            + $"{From(at + 1 < shots.Count ? shots[at + 1].Start / GameCutscenes.Fps : open.Animation.Length)} s{(now.Aims ? ". It looks at a point: " + now.Node.Name + "_Aim" : "")}{(changed ? ". Your mod changes it." : ".")}";
        if (_shot.Text != said) _shot.Text = said;
        _hold.Disabled = _putBack.Disabled = now is null;
    }

    (GameCutsceneScene.ShotNode Node, CameraShot Game) ShotNow((Node3D Root, AnimationPlayer Player, Animation Animation) open)
    {
        if (GameCutsceneScene.ShotAt(open.Root, open.Animation, Now) is not { } shot || _source?.Shots.FirstOrDefault(item => item.Name == shot.Name) is not { } game)
            throw new InvalidOperationException("No shot of the game's is at the playhead.");
        return shot.Again ? throw new InvalidOperationException($"The game shows {shot.Name} a second time here, with one set of keys. Change it where it is first.") : (shot, game);
    }

    /// <summary>Keys the shot at the playhead where the 3D tab's view is, in all of its curves.</summary>
    void KeyShot(bool whole)
    {
        if (Open is not { } open) throw new InvalidOperationException("Open the cutscene's timeline first.");
        if (EditorView(open.Root) is not { } view) throw new InvalidOperationException("The 3D tab has no camera to take.");
        var (shot, game) = ShotNow(open);
        _live.ButtonPressed = false;
        var tracks = GameCutsceneScene.KeyAt(open.Root, open.Animation, shot, game, CutsceneScene.Transform(view), view.Fov, Now, whole);
        Act(whole ? "Hold a view for the shot" : "Key the camera", edit => { foreach (var track in tracks) edit.Keys(track); });
    }

    void PutBack(bool all)
    {
        if (Open is not { } open || _source is not { } source) return;
        var shots = all ? GameCutsceneScene.Shots(open.Root) : [ShotNow(open).Node];
        var tracks = shots.SelectMany(shot => source.Shots.FirstOrDefault(item => item.Name == shot.Name) is { } game ? GameCutsceneScene.Original(open.Root, open.Animation, shot, game) : []).ToList();
        Act(all ? "Put back all shots" : "Put back the game's shot", edit => { foreach (var track in tracks) edit.Keys(track); });
    }
}
