using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Ocarina Forge dock's list of the project's maps. A map opened here is first read on Godot's loading threads,
/// many files at once, and then opened by the editor, which finds them read. The editor's own opening reads one file
/// after another. <see cref="MapOpening"/> decides what happens when and <see cref="ReadAhead"/> what is read; this is
/// their list, their editor, and their loader.
/// </summary>
[Tool]
public partial class MapOpenDock : VBoxContainer, IMapEditor, IFileLoader, ISerializationListener
{
    public const string Wait = "A map is being opened. Try this again when it is open.";

    IReadOnlyList<ProjectMap> _maps = [];
    MapOpening? _opening;
    ReadAhead? _read;
    OptionButton? _list;
    Control? _reading;
    ProgressBar? _progress;
    Label? _status;
    /// <summary>What was read, kept only until the editor shows the map.</summary>
    Godot.Collections.Array? _held;
    GodotObject? _loader;
    /// <summary>Makes what the 3D view needs of each mesh read, so that showing the map does not stop the editor.</summary>
    GodotObject? _triangles;
    readonly HashSet<string> _inUse = new(StringComparer.Ordinal);

    GodotObject Triangles => _triangles ??=
        GD.Load<GDScript>("res://addons/ocarina_forge/mesh_triangles.gd").New().AsGodotObject();

    public bool Busy => _opening?.Busy == true;

    // Made when first needed: a script rebuild keeps the controls and forgets these.
    MapOpening Opening => _opening ??= new MapOpening(this);

    ReadAhead Reader => _read ??= new ReadAhead(this);

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        var row = new HBoxContainer();
        _list = new OptionButton
        {
            Name = "Maps", SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false, ClipText = true,
        };
        // A build can add or remove maps while the editor is open.
        _list.ButtonDown += Refresh;
        row.AddChild(_list);
        var open = new Button
        {
            Name = "Open", Text = "Open map",
            TooltipText = "Opens the chosen map, or switches to it. Its files are read first, many at once, while "
                + "you keep working: for a large map this is much quicker than opening it from the file list.",
        };
        open.Pressed += OpenChosen;
        row.AddChild(open);
        AddChild(row);
        var reading = new HBoxContainer { Name = "Reading", Visible = false };
        _progress = new ProgressBar
        {
            Name = "Progress", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            // The bar moves while the files are being counted, in the editor too.
            EditorPreviewIndeterminate = true,
        };
        reading.AddChild(_progress);
        var usual = new Button
        {
            Name = "Usual", Text = "Open the usual way",
            TooltipText = "Stops reading ahead and opens the map as the file list does. The editor waits until it is "
                + "open.",
        };
        usual.Pressed += () =>
        {
            Opening.OpenUsualWay();
            Tell();
        };
        reading.AddChild(usual);
        _reading = reading;
        AddChild(reading);
        _status = new Label
        {
            Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(200, 0), Visible = false,
        };
        AddChild(_status);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Busy)
        {
            NextInTurn();
            return;
        }
        Opening.Step();
        Tell();
    }

    /// <summary>Maps to open one after another, as the editor starts, and the scene to show when they are open.</summary>
    readonly Queue<string> _inTurn = new();
    string _thenShow = "";
    /// <summary>The one of them being opened now.</summary>
    string _turn = "";

    /// <summary>The maps <see cref="OpenInTurn"/> has not opened yet, the one being read included.</summary>
    public IReadOnlyCollection<string> Waiting => _turn.Length > 0 ? [_turn, .. _inTurn] : [.. _inTurn];

    /// <summary>
    /// Opens these maps one after another, reading ahead as Open map does, then shows <paramref name="then"/> (a map
    /// or another open scene), the editor's current scene when it last closed.
    /// </summary>
    public void OpenInTurn(IEnumerable<string> scenes, string then)
    {
        foreach (string scene in scenes)
            if (!_inTurn.Contains(scene)) _inTurn.Enqueue(scene);
        _thenShow = then;
    }

    void NextInTurn()
    {
        _turn = "";
        if (_inTurn.Count == 0 && _thenShow.Length == 0) return;
        if (!Engine.IsEditorHint() || EditorInterface.Singleton.GetResourceFilesystem().IsScanning()) return;
        if (_inTurn.TryDequeue(out string? scene))
        {
            OpenScene(_turn = scene);
            return;
        }
        string then = _thenShow;
        _thenShow = "";
        if (ProjectMap.Of(then) is not null) OpenScene(then);
        else if (EditorInterface.Singleton.GetOpenScenes().Contains(then)) EditorInterface.Singleton.OpenSceneFromPath(then);
    }

    /// <summary>
    /// Opens nothing more, and waits for the files being read. For when the editor closes or the addon is switched off.
    /// Moving the dock is neither, so this is not tied to leaving the tree.
    /// </summary>
    public void Close() => _opening?.Close();

    /// <summary>The scripts are about to be reloaded, which forgets what is being read.</summary>
    public void OnBeforeSerialize() => Close();

    public void OnAfterDeserialize()
    {
    }

    /// <summary>Lists the project's maps again, for after maps were added.</summary>
    public void Reload() => Refresh();

    /// <summary>
    /// Chooses this map in the list and opens it, the way Open map does. A part of a map is not in the list, and is
    /// opened the same way.
    /// </summary>
    public void OpenScene(string scene)
    {
        Refresh();
        if (_list is null) return;
        for (int index = 0; index < _list.ItemCount; index++)
        {
            if (_list.IsItemSeparator(index) || _list.GetItemMetadata(index).AsString() != scene) continue;
            _list.Select(index);
            OpenChosen();
            return;
        }
        if (ProjectMap.Of(scene) is not { } part || !Godot.FileAccess.FileExists(scene)) return;
        Opening.Request(part);
        Tell();
    }

    void Refresh()
    {
        if (_list is null) return;
        var maps = ProjectMap.List(ProjectSettings.GlobalizePath("res://"));
        if (_list.ItemCount > 0 && maps.SequenceEqual(_maps)) return;
        // Keep the choice, and begin with the map being edited.
        string chosen = Chosen()
            ?? (Engine.IsEditorHint() ? EditorInterface.Singleton.GetEditedSceneRoot()?.SceneFilePath : null) ?? "";
        _maps = maps;
        _list.Clear();
        string? age = null;
        int select = -1;
        foreach (var map in maps)
        {
            if (map.Age != age)
            {
                age = map.Age;
                _list.AddSeparator(age.Length > 0 ? char.ToUpperInvariant(age[0]) + age[1..] : "Earlier layout");
            }
            _list.AddItem(map.Name);
            int index = _list.ItemCount - 1;
            _list.SetItemMetadata(index, map.Scene);
            _list.SetItemTooltip(index, map.Scene);
            if (select < 0 || map.Scene == chosen) select = index;
        }
        _list.Select(select);
        _list.TooltipText = "The project's maps, under maps/.";
    }

    string? Chosen() => _list is { Selected: >= 0 } && _list.GetItemMetadata(_list.Selected) is var scene
        && scene.VariantType == Variant.Type.String ? scene.AsString() : null;

    void OpenChosen()
    {
        try
        {
            string? scene = Chosen();
            if (_maps.Count == 0) Refresh();
            var map = _maps.FirstOrDefault(found => found.Scene == scene);
            if (map is null || !Godot.FileAccess.FileExists(map.Scene))
            {
                Refresh();
                Say(map is null
                    ? "The project has no map under maps/. Build one first."
                    : $"{map.Title} is no longer in the project.");
                return;
            }
            Opening.Request(map);
            Tell();
        }
        catch (Exception ex)
        {
            Say(ex.Message);
            GD.PushError(ex.ToString());
        }
    }

    void Tell()
    {
        if (_opening is null || _reading is null || _progress is null) return;
        _reading.Visible = _opening.Reading;
        _progress.Indeterminate = _opening.Reading && _opening.Progress <= 0;
        _progress.Value = _opening.Progress * 100;
        Say(_opening.Message);
    }

    void Say(string text)
    {
        if (_status is null) return;
        _status.Text = text;
        _status.Visible = text.Length > 0;
    }

    // A headless Godot prints rendering errors from some threaded reads, and has no editor to keep responsive.
    bool IMapEditor.CanReadAhead => DisplayServer.GetName() != "headless";

    bool IMapEditor.IsOpen(string scene) => EditorInterface.Singleton.GetOpenScenes().Contains(scene);

    bool IMapEditor.IsShown(string scene) => EditorInterface.Singleton.GetEditedSceneRoot()?.SceneFilePath == scene;

    void IMapEditor.Open(string scene) => EditorInterface.Singleton.OpenSceneFromPath(scene);

    bool IMapEditor.StartRead(string scene)
    {
        Reader.Start(scene);
        return true;
    }

    MapRead IMapEditor.Poll(string scene, out float progress, out int files)
    {
        var state = Reader.Poll(out progress);
        files = Reader.Count;
        bool done = _triangles?.Call("step").AsBool() != false;
        return state == MapRead.Done && !done ? MapRead.Running : state;
    }

    bool IMapEditor.Hold(string scene)
    {
        bool held = Reader.Hold();
        // The editor asks the same meshes for the same triangles once it opens the scene.
        _triangles?.Call("finish");
        return held;
    }

    void IMapEditor.Release() => Reader.Release();

    // This one runs on another thread than the editor's: it only reads what each file says it needs.
    IEnumerable<string> IFileLoader.Needs(string file)
    {
        foreach (string entry in ResourceLoader.GetDependencies(file))
        {
            // "uid://...::Type::res://path", or the path alone. As in the engine, a known UID goes before the path.
            string[] parts = entry.Split("::");
            long id = parts[0].StartsWith("uid://", StringComparison.Ordinal)
                ? ResourceUid.TextToId(parts[0]) : ResourceUid.InvalidId;
            string path = id != ResourceUid.InvalidId && ResourceUid.HasId(id) ? ResourceUid.GetIdPath(id) : parts[^1];
            if (path.StartsWith("res://", StringComparison.Ordinal)) yield return path;
        }
    }

    // A file asked for with sub-threads, which would read what it needs too, is never freed: see ReadAhead.
    bool IFileLoader.Request(string file)
    {
        if (!ResourceLoader.Exists(file)) return false;
        // A mesh another open scene shows may be asked for its triangles by the editor meanwhile, and has them anyway.
        if (ResourceLoader.HasCached(file)) _inUse.Add(file);
        return ResourceLoader.LoadThreadedRequest(file) == Error.Ok;
    }

    MapRead IFileLoader.Poll(string file) => ResourceLoader.LoadThreadedGetStatus(file) switch
    {
        ResourceLoader.ThreadLoadStatus.InProgress => MapRead.Running,
        ResourceLoader.ThreadLoadStatus.Loaded => MapRead.Done,
        _ => MapRead.Failed,
    };

    bool IFileLoader.Take(string file)
    {
        // Called by name, so that no C# object is made for the resource. Such an object is shared by all C# code that
        // has the resource, so disposing it here could take it from another.
        _loader ??= Engine.GetSingleton("ResourceLoader");
        using var read = _loader.Call("load_threaded_get", file);
        if (read.VariantType == Variant.Type.Nil) return false;
        (_held ??= []).Add(read);
        if (!_inUse.Remove(file)) Triangles.Call("add", read);
        return true;
    }

    void IFileLoader.Release()
    {
        _triangles?.Call("finish");
        _inUse.Clear();
        _held?.Clear();
        _held = null;
    }
}
