using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Editor dock that searches the dump's actors, imports the chosen one, and places it in the open map.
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
    public LineEdit Search { get; } = new() { PlaceholderText = "Search actors, such as npc", ClearButtonEnabled = true };
    public ItemList Results { get; } = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 180),
        FixedIconSize = new Vector2I(48, 48),
    };
    public Button ImportButton { get; } = new() { Text = "Import", Disabled = true };
    public Button PlaceButton { get; } = new() { Text = "Add to open map", Disabled = true };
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
        Name = "Forge Assets";
        AddChild(Search);
        AddChild(Count);
        AddChild(Results);
        var buttons = new HBoxContainer();
        buttons.AddChild(ImportButton);
        buttons.AddChild(PlaceButton);
        AddChild(buttons);
        AddChild(Warning);
        AddChild(Status);
        AddChild(Props);
        AddChild(_pictures);
        Count.Text = "Click the search box to list the dump's actors.";
        Search.FocusEntered += () => ListActors(Search.Text);
        Search.TextChanged += ListActors;
        Results.ItemSelected += index =>
        {
            RefreshButtons();
            Picture((int)index);
            _pictures.Hurry(Thumbnails.ActorKey(Results.GetItemMetadata((int)index).AsString()));
        };
        Results.ItemActivated += _ => ImportSelected();
        ImportButton.Pressed += ImportSelected;
        PlaceButton.Pressed += PlaceSelected;
    }

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    string? Selected => Results.GetSelectedItems() is [var index, ..]
        ? Results.GetItemMetadata(index).AsString() : null;

    static bool Imported(string actor) => Godot.FileAccess.FileExists(ProjectPaths.ModelScene(actor));

    bool Unplaced(string actor) => !_placed.ContainsKey(actor);

    string Row(string actor) => actor + (Imported(actor) ? "  (in project)" : "")
        + (Unplaced(actor) ? "  (no map places it)" : "");

    static string Caution(string actor) =>
        $"No map in this dump places {actor}. It may not work in the game, or may stand in its default pose.";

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
        string? chosen = Selected;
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
        Warning.Visible = actor is not null && Unplaced(actor);
        Warning.Text = Warning.Visible ? Caution(actor!) : "";
    }

    /// <summary>Imports the selected actor. Returns its model scene, or null when it could not be imported.</summary>
    public string? ImportChosen()
    {
        if (Selected is not { } actor) return null;
        try
        {
            string scene = ProjectEmitter.ImportActor(actor);
            Status.Text = $"{actor} is in {scene}.";
            int index = Results.GetSelectedItems()[0];
            Results.SetItemText(index, Row(actor));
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

    void PlaceSelected()
    {
        if (Selected is not { } actor || !Engine.IsEditorHint()) return;
        if (OpenMap() is null)
        {
            Status.Text = "Open a map scene under maps/, then add the actor.";
            return;
        }
        // Importing again is quick and leaves a current model as it is.
        if (ImportChosen() is not { } scene) return;
        Status.Text = Place(scene, actor, UndoRedo);
    }

    /// <summary>The map scene open in the editor, or null.</summary>
    internal static Node? OpenMap() =>
        EditorInterface.Singleton.GetEditedSceneRoot() is { } map && map.HasMeta("ocarina_banc") ? map : null;

    /// <summary>Adds a scene to the open map in front of the camera, as one step to undo. Returns what to tell the user.</summary>
    internal static string Place(string scene, string name, EditorUndoRedoManager? undo)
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
        // In front of the editor camera, so it is on screen.
        var camera = EditorInterface.Singleton.GetEditorViewport3D(0).GetCamera3D();
        if (camera is not null && parent is Node3D spatial)
            node.Position = spatial.GlobalTransform.AffineInverse() * (camera.GlobalPosition - camera.GlobalBasis.Z * 6);
        undo.CreateAction($"Add {name}");
        undo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
        undo.AddDoProperty(node, Node.PropertyName.Owner, map);
        undo.AddDoReference(node);
        undo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
        undo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        return $"Added {name} in front of the camera. Save the map, then export the mod.";
    }

    /// <summary>A random placement hash in the range Forge uses for new placements: bit 62 set, bit 63 clear.</summary>
    static ulong NewHash() =>
        (BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)) & ((1UL << 62) - 1)) | (1UL << 62);
}
