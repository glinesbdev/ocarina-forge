using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Editor dock that searches the dump's actors, imports the chosen one, and places it in the open map. It also places
/// the project's prefab recipes.
/// </summary>
[Tool]
public partial class AssetLibraryDock : VBoxContainer
{
    /// <summary>Rows shown at once; the search narrows the rest.</summary>
    const int Shown = 400;

    public EditorUndoRedoManager? UndoRedo { get; set; }
    public LineEdit Search { get; } = new() { PlaceholderText = "Search actors, such as npc", ClearButtonEnabled = true };
    public ItemList Results { get; } = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 180) };
    public Button ImportButton { get; } = new() { Text = "Import", Disabled = true };
    public Button PlaceButton { get; } = new() { Text = "Add to open map", Disabled = true };
    public Label Count { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    public Label Status { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    /// <summary>Shown while the selected actor is one that no map places.</summary>
    public Label Warning { get; } = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false, Modulate = new Color(1f, 0.82f, 0.35f),
    };

    /// <summary>The project's prefab recipes, each item's metadata its file.</summary>
    public OptionButton Prefabs { get; } = new() { ClipText = true };
    /// <summary>Which age's variant to place.</summary>
    public OptionButton Age { get; } = new()
    {
        TooltipText = "Which age's variant of the building to place. A map both ages share has no age of its own, "
            + "and gets the recipe's first variant unless one is chosen.",
    };
    public CheckBox KeepConditions { get; } = new()
    {
        Text = "Keep story conditions", ButtonPressed = true,
        TooltipText = "A part the game shows only before or after a story event keeps that condition. Without it, "
            + "parts the game shows in turns are all there at once.",
    };
    public CheckBox IndoorAreas { get; } = new()
    {
        Text = "Include indoor areas",
        TooltipText = "Also place the invisible volumes that mark the building's rooms as indoors.",
    };
    public Button PrefabButton { get; } = new() { Text = "Add prefab to open map", Disabled = true };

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
        AddChild(new HSeparator());
        AddChild(new Label { Text = "Prefabs" });
        AddChild(Prefabs);
        foreach (string item in new[] { "Variant: the map's age", "Variant: child", "Variant: adult" })
            Age.AddItem(item);
        AddChild(Age);
        AddChild(KeepConditions);
        AddChild(IndoorAreas);
        AddChild(PrefabButton);
        AddChild(Status);
        Count.Text = "Click the search box to list the dump's actors.";
        Search.FocusEntered += () => ListActors(Search.Text);
        Search.TextChanged += ListActors;
        Results.ItemSelected += _ => RefreshButtons();
        Results.ItemActivated += _ => ImportSelected();
        ImportButton.Pressed += ImportSelected;
        PlaceButton.Pressed += PlaceSelected;
        PrefabButton.Pressed += PlacePrefab;
        // A recipe may be saved while the editor is open.
        VisibilityChanged += ListPrefabs;
        Prefabs.GetPopup().AboutToPopup += ListPrefabs;
        TreeEntered += ListPrefabs;
    }

    /// <summary>Lists the recipes in the project's <c>prefabs/</c> folder.</summary>
    public void ListPrefabs()
    {
        string chosen = Prefabs.Selected >= 0 ? Prefabs.GetItemMetadata(Prefabs.Selected).AsString() : "";
        var files = PrefabPlacer.Recipes(ProjectDir);
        if (!files.SequenceEqual(Enumerable.Range(0, Prefabs.ItemCount)
                .Select(index => Prefabs.GetItemMetadata(index).AsString())))
        {
            Prefabs.Clear();
            foreach (string file in files)
            {
                Prefabs.AddItem(Path.GetFileNameWithoutExtension(file));
                Prefabs.SetItemMetadata(Prefabs.ItemCount - 1, file);
                if (file == chosen) Prefabs.Select(Prefabs.ItemCount - 1);
            }
        }
        PrefabButton.Disabled = Prefabs.ItemCount == 0;
        Prefabs.TooltipText = Prefabs.ItemCount == 0
            ? "No recipe in prefabs/. Save one with the prefab command of the Forge CLI." : "";
    }

    void PlacePrefab()
    {
        if (Prefabs.Selected < 0 || !Engine.IsEditorHint()) return;
        string file = Prefabs.GetItemMetadata(Prefabs.Selected).AsString();
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        if (map is null || !map.HasMeta("ocarina_banc"))
        {
            Status.Text = "Open a map scene under maps/, then add the prefab.";
            return;
        }
        // The import blocks the editor; show that it started.
        Status.Text = "Importing the prefab's models. The editor waits until it finishes.";
        Callable.From(() => AddPrefab(map, file)).CallDeferred();
    }

    void AddPrefab(Node map, string file)
    {
        PrefabPlacer.Built built;
        try
        {
            built = PrefabPlacer.Build(ProjectDir, map, file, KeepConditions.ButtonPressed,
                IndoorAreas.ButtonPressed, Age.Selected == 1 ? "child" : Age.Selected == 2 ? "adult" : "");
        }
        catch (Exception ex)
        {
            Status.Text = $"The prefab was not added. {ex.Message}";
            GD.PushError(ex.ToString());
            return;
        }
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        var node = built.Node;
        if (UndoRedo is null || EditorInterface.Singleton.GetEditedSceneRoot() != map)
        {
            node.Free();
            Status.Text = "The prefab was not added, because another scene was opened.";
            return;
        }
        var parent = map.GetNodeOrNull("Actors") ?? map;
        // Far enough in front of the editor camera for the whole building to be in view.
        var camera = EditorInterface.Singleton.GetEditorViewport3D(0).GetCamera3D();
        if (camera is not null && parent is Node3D spatial)
            node.Position = spatial.GlobalTransform.AffineInverse()
                * (camera.GlobalPosition - camera.GlobalBasis.Z * (float)Math.Max(10, built.Radius * 2));
        UndoRedo.CreateAction($"Add prefab {node.Name}");
        UndoRedo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
        foreach (var owned in PrefabPlacer.Owned(node))
            UndoRedo.AddDoProperty(owned, Node.PropertyName.Owner, map);
        UndoRedo.AddDoReference(node);
        UndoRedo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
        UndoRedo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        GD.Print(built.Report);
        Status.Text = $"{built.Report}\nIt is in front of the camera: move it into place, save the map, then export. "
            + "A build that writes this map again leaves it out (a copy stays in .ocarina/backups).";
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
        foreach (string actor in matches.Take(Shown))
        {
            int index = Results.AddItem(Row(actor));
            Results.SetItemMetadata(index, actor);
            if (Unplaced(actor)) Results.SetItemTooltip(index, Caution(actor));
            if (actor == chosen) Results.Select(index);
        }
        Count.Text = matches.Count > Shown
            ? $"{matches.Count} actors. The first {Shown} are listed."
            : $"{matches.Count} actor{(matches.Count == 1 ? "" : "s")}.";
        RefreshButtons();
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
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        if (map is null || !map.HasMeta("ocarina_banc"))
        {
            Status.Text = "Open a map scene under maps/, then add the actor.";
            return;
        }
        // Importing again is quick and leaves a current model as it is.
        if (ImportChosen() is not { } scene) return;
        var packed = ResourceLoader.Load<PackedScene>(scene);
        var node = packed?.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
        if (node is null || UndoRedo is null)
        {
            node?.Free();
            Status.Text = $"{scene} could not be opened.";
            return;
        }
        var parent = map.GetNodeOrNull("Actors") ?? map;
        // Named as a map names its actors, by the hash the exported placement will have.
        ulong hash = NewHash();
        node.Name = $"{ProjectPaths.Safe(actor)}_{hash:x}";
        node.SetMeta(LongshotExport.NewHashMeta, $"{hash:x16}");
        // In front of the editor camera, so it is on screen.
        var camera = EditorInterface.Singleton.GetEditorViewport3D(0).GetCamera3D();
        if (camera is not null && parent is Node3D spatial)
            node.Position = spatial.GlobalTransform.AffineInverse() * (camera.GlobalPosition - camera.GlobalBasis.Z * 6);
        UndoRedo.CreateAction($"Add {actor}");
        UndoRedo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
        UndoRedo.AddDoProperty(node, Node.PropertyName.Owner, map);
        UndoRedo.AddDoReference(node);
        UndoRedo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
        UndoRedo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(node);
        Status.Text = $"Added {actor} in front of the camera. Save the map, then export the mod.";
    }

    /// <summary>A random placement hash in the range Forge uses for new placements: bit 62 set, bit 63 clear.</summary>
    static ulong NewHash() =>
        (BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)) & ((1UL << 62) - 1)) | (1UL << 62);
}
