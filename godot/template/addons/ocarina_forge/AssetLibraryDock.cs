using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library's Actors: lists the dump's actors, imports the chosen one, and places it in the open map, by a button
/// or by dragging it into the 3D view.
/// </summary>
[Tool]
public partial class AssetLibraryDock : VBoxContainer
{
    /// <summary>Rows shown at once; the search narrows the rest.</summary>
    const int Shown = 400;
    /// <summary>A search this narrow has every row's picture made, not only the selected one's.</summary>
    const int Pictured = 24;

    readonly Thumbnails _pictures = new();

    public EditorUndoRedoManager? UndoRedo { get; set; }
    public ItemList Results { get; } = new()
    {
        Name = "Results", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110),
        FixedIconSize = new Vector2I(48, 48),
    };
    public Button ImportButton { get; } = new() { Text = "Import", Disabled = true };
    public Button PlaceButton { get; } = new() { Text = "Add to open map", Disabled = true };
    /// <summary>Makes an actor of the author's own from the selected one (<see cref="OwnActorDialog"/>).</summary>
    public Button OwnButton { get; } = new()
    {
        Text = "Make my own from this…", Disabled = true,
        TooltipText = "An actor of your own that begins as a copy of this one, with a name, health, drops and look of its own.",
    };
    readonly PopupMenu _menu = new() { Name = "ActorMenu" };
    const int MenuImport = 0, MenuPlace = 1, MenuOwn = 2;
    public Label Count { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    public Label Status { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    /// <summary>Shown while the selected actor is one that no map places.</summary>
    public Label Warning { get; } = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false, Modulate = new Color(1f, 0.82f, 0.35f),
    };

    /// <summary>The author's own objects, below the game's.</summary>
    public OwnPropsPanel Props { get; } = new();

    List<string>? _actors;
    Dictionary<string, string> _placed = [];
    string _listedDump = "";

    public AssetLibraryDock()
    {
        Name = "Actors";
        AddChild(Count);
        AddChild(Results);
        var buttons = new HFlowContainer();
        buttons.AddChild(ImportButton);
        buttons.AddChild(PlaceButton);
        buttons.AddChild(OwnButton);
        AddChild(buttons);
        AddChild(Warning);
        AddChild(Status);
        AddChild(Props);
        AddChild(_pictures);
        Results.TooltipText = "Drag an actor into the 3D view to place it there.";
        Results.SetDragForwarding(Callable.From<Vector2, Variant>(Drag), default, default);
        Results.ItemSelected += index =>
        {
            RefreshButtons();
            Picture((int)index);
            _pictures.Hurry(Thumbnails.ActorKey(Results.GetItemMetadata((int)index).AsString()));
        };
        Results.ItemActivated += _ => ImportSelected();
        ImportButton.Pressed += ImportSelected;
        PlaceButton.Pressed += PlaceSelected;
        OwnButton.Pressed += MakeOwn;
        _menu.AddItem(ImportButton.Text, MenuImport);
        _menu.AddItem(PlaceButton.Text, MenuPlace);
        _menu.AddItem(OwnButton.Text, MenuOwn);
        AddChild(_menu);
        Results.AllowRmbSelect = true;
        Results.ItemClicked += ShowMenu;
        _menu.IdPressed += id =>
        {
            if (id == MenuImport) ImportSelected();
            else if (id == MenuPlace) PlaceSelected();
            else MakeOwn();
        };
    }

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    string? Selected => Results.GetSelectedItems() is [var index, ..]
        ? Results.GetItemMetadata(index).AsString() : null;

    string? _again;

    /// <summary>The chosen actor, kept over a Build (<see cref="GameLibraryDock.Hold"/>).</summary>
    public string Held
    {
        get => Selected ?? _again ?? "";
        set => _again = value.Length > 0 ? value : null;
    }

    static bool Imported(string actor) => Godot.FileAccess.FileExists(ProjectPaths.ModelScene(actor));

    bool Unplaced(string actor) => !_placed.ContainsKey(actor);

    string Row(string actor) => actor + (Imported(actor) ? "  (in project)" : "")
        + (Unplaced(actor) ? "  (no map places it)" : "");

    static string Caution(string actor) =>
        $"No map in this dump places {actor}. It may not work in the game, or may stand in its default pose.";

    string _search = "";
    bool _reading;

    /// <summary>The section is shown: the dump's actors are read the first time.</summary>
    public async void ShowPage()
    {
        if (_actors is not null || _reading) return;
        _reading = true;
        Count.Text = "Reading the game's actors. The editor waits until it finishes.";
        // Two frames, so that the editor shows it.
        for (int frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this)) return;
        _reading = false;
        ListActors(_search);
    }

    /// <summary>What the library's search box says. Before the actors are read it is only kept.</summary>
    public void Find(string search)
    {
        _search = search;
        if (_actors is not null) ListActors(search);
    }

    /// <summary>Lists the actors whose name holds every word of the search.</summary>
    public void ListActors(string search)
    {
        try
        {
            var request = ManifestStore.LoadRequest(ProjectDir);
            if (_actors is null || _listedDump != request.Dump)
            {
                var notes = new List<string>();
                var dump = DumpFolder.Open(request.Dump);
                _placed = ActorLibrary.Placed(dump, notes);
                _actors = ActorLibrary.Discover(dump, notes);
                _listedDump = request.Dump;
                foreach (string note in notes) GD.Print($"library {note}");
            }
        }
        catch (Exception ex)
        {
            Count.Text = $"The actors cannot be listed. {ex.Message}";
            return;
        }
        string? chosen = Selected ?? _again;
        _again = null;
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _actors.Where(actor => words.All(word => actor.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        Results.Clear();
        _pictures.Drop();
        foreach (string actor in matches.Take(Shown))
        {
            int index = Results.AddItem(Row(actor));
            Results.SetItemMetadata(index, actor);
            if (Unplaced(actor)) Results.SetItemTooltip(index, Caution(actor));
            if (actor == chosen) Results.Select(index);
            // Pictures already made cost nothing to show.
            if (matches.Count <= Pictured || actor == chosen
                || Godot.FileAccess.FileExists(Thumbnails.FileOf(ProjectDir, Thumbnails.ActorKey(actor))))
                Picture(index);
        }
        Count.Text = matches.Count > Shown
            ? $"{matches.Count} actors. The first {Shown} are listed."
            : $"{matches.Count} actor{(matches.Count == 1 ? "" : "s")}.";
        RefreshButtons();
    }

    /// <summary>Shows a row's picture, once it is made.</summary>
    void Picture(int index)
    {
        string actor = Results.GetItemMetadata(index).AsString();
        _pictures.Actor(actor, texture =>
        {
            // The list may show something else by now.
            for (int row = 0; row < Results.ItemCount; row++)
                if (Results.GetItemMetadata(row).AsString() == actor) Results.SetItemIcon(row, texture);
        });
    }

    void RefreshButtons()
    {
        string? actor = Selected;
        ImportButton.Disabled = actor is null;
        PlaceButton.Disabled = actor is null;
        OwnButton.Disabled = actor is null;
        Warning.Visible = actor is not null && Unplaced(actor);
        Warning.Text = Warning.Visible ? Caution(actor!) : "";
    }

    /// <summary>Imports the selected actor. Returns its model scene, or null when it could not be imported.</summary>
    public string? ImportChosen() => Selected is { } actor ? Import(actor) : null;

    string? Import(string actor)
    {
        try
        {
            string scene = ProjectEmitter.ImportActor(actor);
            Status.Text = $"{actor} is in {scene}.";
            for (int row = 0; row < Results.ItemCount; row++)
                if (Results.GetItemMetadata(row).AsString() == actor) Results.SetItemText(row, Row(actor));
            RefreshButtons();
            if (Engine.IsEditorHint()) EditorInterface.Singleton.GetResourceFilesystem().Scan();
            return scene;
        }
        catch (Exception ex)
        {
            Status.Text = $"Import failed. {ex.Message}";
            GD.PushError(ex.ToString());
            return null;
        }
    }

    void ImportSelected()
    {
        // The import blocks the editor; show that it started.
        Status.Text = "Importing. The editor waits until it finishes.";
        Callable.From(() => { ImportChosen(); }).CallDeferred();
    }

    void ShowMenu(long index, Vector2 at, long button)
    {
        if (button != (long)MouseButton.Right) return;
        // (a right click selects without saying so)
        RefreshButtons();
        _menu.Position = (Vector2I)(Results.GetScreenPosition() + at);
        _menu.Popup();
    }

    void MakeOwn()
    {
        if (Selected is not { } actor) return;
        if (actor.StartsWith("Item_", StringComparison.Ordinal)) { NewItemDialog.Ask(actor); return; }
        try { OwnActorDialog.Open(actor, DumpFolder.Open(ManifestStore.LoadRequest(ProjectDir).Dump), UndoRedo); }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException) { Status.Text = ex.Message; }
    }

    void PlaceSelected()
    {
        if (Selected is not { } actor || !Engine.IsEditorHint()) return;
        if (OpenMap() is null)
        {
            Status.Text = "Open a map scene under maps/, then add the actor.";
            return;
        }
        Add(actor, null);
    }

    /// <summary>Places an actor in the open map, imported first.</summary>
    void Add(string actor, Vector3? at)
    {
        // Importing again is quick and leaves a current model as it is.
        if (Import(actor) is { } scene) Status.Text = Place(scene, actor, UndoRedo, at);
    }

    /// <summary>The list's drag: the actor under the mouse, to let go of in the 3D view.</summary>
    Variant Drag(Vector2 from)
    {
        int index = Results.GetItemAtPosition(from, exact: true);
        if (index < 0) return default;
        string actor = Results.GetItemMetadata(index).AsString();
        return LibraryDrag.Start(Results, index, actor, Status, point => Add(actor, point(InFront)));
    }

    /// <summary>How far in front of the camera an actor goes when nothing says where, in metres.</summary>
    const float InFront = 6;

    /// <summary>The map scene open in the editor, or null.</summary>
    internal static Node? OpenMap() =>
        EditorInterface.Singleton.GetEditedSceneRoot() is { } map && map.HasMeta("ocarina_banc") ? map : null;

    /// <summary>Adds a scene to the open map, as one step to undo. Returns what to tell the user.</summary>
    /// <param name="at">Where, in the map. Null: in front of the camera, so it is on screen.</param>
    internal static string Place(string scene, string name, EditorUndoRedoManager? undo, Vector3? at = null)
    {
        if (OpenMap() is not { } map) return "Open a map scene under maps/ first.";
        var packed = ResourceLoader.Load<PackedScene>(scene);
        var node = packed?.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
        if (node is null || undo is null)
        {
            node?.Free();
            return $"{scene} could not be opened.";
        }
        var parent = map.GetNodeOrNull("Actors") ?? map;
        // Named as a map names its actors, by the hash the exported placement will have.
        ulong hash = NewHash();
        node.Name = $"{ProjectPaths.Safe(name)}_{hash:x}";
        node.SetMeta(LongshotExport.NewHashMeta, $"{hash:x16}");
        if ((at ?? Ahead(InFront)) is { } point && parent is Node3D spatial)
            node.Position = spatial.GlobalTransform.AffineInverse() * point;
        undo.CreateAction($"Add {name}");
        undo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
        undo.AddDoProperty(node, Node.PropertyName.Owner, map);
        undo.AddDoReference(node);
        undo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
        undo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        return $"Added {name} {(at is null ? "in front of the camera" : "where you let it go")}. Save the map, then export the mod.";
    }

    /// <summary>The point so many metres in front of the editor's camera, or null without one.</summary>
    internal static Vector3? Ahead(double metres) =>
        EditorInterface.Singleton.GetEditorViewport3D(0).GetCamera3D() is { } camera
            ? camera.GlobalPosition - camera.GlobalBasis.Z * (float)metres : null;

    /// <summary>A random placement hash in the range Forge uses for new placements: bit 62 set, bit 63 clear.</summary>
    internal static ulong NewHash() =>
        (BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)) & ((1UL << 62) - 1)) | (1UL << 62);
}
