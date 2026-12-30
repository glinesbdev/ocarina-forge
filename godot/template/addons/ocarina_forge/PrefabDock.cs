using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library's Buildings: the saved recipes with their pictures, the dump's buildings to make more from, the parts
/// of the chosen one to tick, and placing it in the open map, by a button or by dragging it into the 3D view.
/// </summary>
[Tool]
public partial class PrefabDock : VBoxContainer, IModFileUser
{
    /// <summary>Models imported between two redraws of the editor, where an import can be cancelled.</summary>
    const int Batch = 4;
    /// <summary>Buildings listed at once with a picture each; the filter narrows the rest.</summary>
    const int Pictured = 40;
    /// <summary>Parts a prefab's picture shows when none of its meshes is ticked.</summary>
    const int Sampled = 12;

    public EditorUndoRedoManager? UndoRedo { get; set; }

    public TabContainer Tabs { get; } = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    /// <summary>The project's recipes, each item's metadata its file.</summary>
    public ItemList Recipes { get; } = new()
    {
        Name = "Saved", FixedIconSize = new Vector2I(64, 64), CustomMinimumSize = new Vector2(0, 90),
        TooltipText = "Drag a building into the 3D view to place it there.",
    };
    public OptionButton Maps { get; } = new()
    {
        ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill,
    };
    public Button FindButton { get; } = new() { Text = "List buildings" };
    /// <summary>The listed map's buildings, each item's metadata its place in the list.</summary>
    public ItemList Buildings { get; } = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, FixedIconSize = new Vector2I(64, 64),
        CustomMinimumSize = new Vector2(0, 90),
        TooltipText = "Drag a building into the 3D view to save it in the project and place it there.",
    };
    public LineEdit BuildingName { get; } = new()
    {
        PlaceholderText = "Building name", SizeFlagsHorizontal = SizeFlags.ExpandFill,
    };
    public Button CreateButton { get; } = new()
    {
        Text = "Save", Disabled = true, TooltipText = "Saves the building in the project, under Saved, to choose its parts.",
    };

    public OptionButton Variants { get; } = new()
    {
        TooltipText = "Which age's variant of the building to show and place.",
    };
    public Label Chosen { get; } = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
    /// <summary>The chosen variant's parts: a box to tick in the first column, the part in the second.</summary>
    public Tree Parts { get; } = new()
    {
        Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row,
        SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110),
    };
    /// <summary>The selected part, larger.</summary>
    public TextureRect Picture { get; } = new()
    {
        CustomMinimumSize = new Vector2(0, 112), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Visible = false,
    };
    public Button UntickButton { get; } = new() { Text = "Untick all", Disabled = true };
    public Button SaveButton { get; } = new() { Text = "Save ticks", Disabled = true };
    public Button RevertButton { get; } = new() { Text = "Revert", Disabled = true };
    public LineEdit CopyName { get; } = new()
    {
        PlaceholderText = "Name for a copy", SizeFlagsHorizontal = SizeFlags.ExpandFill,
    };
    public Button SaveAsButton { get; } = new() { Text = "Save as new", Disabled = true };
    const string Conditions = "A part the game shows only before or after a story event keeps that condition. "
        + "Without it, parts the game shows in turns are all there at once.";
    public CheckBox KeepConditions { get; } = new()
    {
        Text = "Keep story conditions", ButtonPressed = true, TooltipText = Conditions, ClipText = true,
    };
    public CheckBox IndoorAreas { get; } = new()
    {
        Text = "Include indoor areas",
        TooltipText = "Also place the invisible volumes that mark the building's rooms as indoors.",
    };
    public Button PlaceButton { get; } = new() { Text = "Add to open map", Disabled = true };
    public Button CancelButton { get; } = new() { Text = "Cancel", Visible = false };
    public ProgressBar Progress { get; } = new() { Visible = false };
    public Label Status { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    /// <summary>One line of the part tree: some parts, or a logic group.</summary>
    sealed record Row(TreeItem Item, string Text, PrefabPart[] Parts, string Actor, GroupChoice? Group);

    /// <summary>The chosen building's parts and what is done with them, shown once one is chosen.</summary>
    readonly VBoxContainer _chosen = new() { Name = "Parts", SizeFlagsVertical = SizeFlags.ExpandFill };
    string _search = "";
    readonly Thumbnails _pictures = new();
    /// <summary>Recipes with ticks that are not saved, by file.</summary>
    readonly Dictionary<string, PrefabRecipe> _edited = new(StringComparer.Ordinal);
    /// <summary>The recipes' files as each was read for what is shown, or for the ticks that are not saved.</summary>
    readonly Dictionary<string, OpenCopy> _files = new(StringComparer.Ordinal);
    readonly List<Row> _rows = [];
    List<PrefabEntry> _entries = [];
    string _file = "";
    PrefabRecipe? _recipe;
    PrefabSelection? _selection;
    DumpFolder? _dump;
    string _dumpPath = "";
    Dictionary<string, ModelBox>? _boxes;
    PlacementMap? _map;
    List<BuildingCandidate> _candidates = [];
    bool _cancel;

    /// <summary>An import is running.</summary>
    public bool Busy { get; private set; }

    public PrefabDock()
    {
        Name = "Buildings";
        AddToGroup(ModFileWatch.Group);
        var find = new VBoxContainer { Name = "Find buildings" };
        find.AddChild(Row2(Maps, FindButton));
        find.AddChild(Buildings);
        find.AddChild(Row2(BuildingName, CreateButton));
        Tabs.AddChild(Recipes);
        Tabs.AddChild(find);

        var chosen = _chosen;
        chosen.AddChild(Row2(Variants, Chosen));
        chosen.AddChild(Parts);
        chosen.AddChild(Picture);
        // The dock is narrow: what does not fit beside the others goes below them.
        var ticks = new HFlowContainer();
        foreach (var button in new[] { UntickButton, SaveButton, RevertButton }) ticks.AddChild(button);
        chosen.AddChild(ticks);
        chosen.AddChild(Row2(CopyName, SaveAsButton));
        chosen.AddChild(KeepConditions);
        chosen.AddChild(IndoorAreas);
        chosen.AddChild(Row2(PlaceButton, CancelButton));
        chosen.AddChild(Progress);

        var split = new VSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddChild(Tabs);
        split.AddChild(chosen);
        AddChild(split);
        AddChild(Status);
        AddChild(_pictures);

        Parts.SetColumnExpand(0, false);
        Parts.SetColumnCustomMinimumWidth(0, 56);
        // The parts need more of the dock than the lists above them.
        Tabs.SizeFlagsStretchRatio = 0.6f;
        chosen.SizeFlagsStretchRatio = 1.4f;
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree()) ListRecipes();
        };
        Recipes.SetDragForwarding(Callable.From<Vector2, Variant>(DragSaved), default, default);
        Buildings.SetDragForwarding(Callable.From<Vector2, Variant>(DragFound), default, default);
        Enable();
        Recipes.ItemSelected += index => Choose(Recipes.GetItemMetadata((int)index).AsString());
        Tabs.TabChanged += _ =>
        {
            // A map has many buildings to look through; a project has few recipes.
            Tabs.SizeFlagsStretchRatio = Tabs.CurrentTab == 1 ? 1.4f : 0.6f;
            if (Maps.ItemCount == 0 && Tabs.CurrentTab == 1) ListMaps();
        };
        FindButton.Pressed += () => Soon("Reading the map.", ListBuildings);
        Buildings.ItemSelected += index =>
        {
            var building = _candidates[Buildings.GetItemMetadata((int)index).AsInt32()];
            BuildingName.Text = ShortName(building.Placement.Actor.Gyaml);
            CreateButton.Disabled = false;
        };
        Buildings.ItemActivated += _ => Soon("Looking through the building.", CreatePrefab);
        CreateButton.Pressed += () => Soon("Looking through the building.", CreatePrefab);
        Variants.ItemSelected += _ => ShowVariant();
        Parts.ItemEdited += Edited;
        Parts.ItemSelected += Selected;
        UntickButton.Pressed += UntickAll;
        SaveButton.Pressed += SaveTicks;
        RevertButton.Pressed += Revert;
        SaveAsButton.Pressed += SaveAsNew;
        PlaceButton.Pressed += () => PlaceChosen(null);
        CancelButton.Pressed += () => _cancel = true;
    }

    static HBoxContainer Row2(params Control[] controls)
    {
        var row = new HBoxContainer();
        foreach (var control in controls) row.AddChild(control);
        return row;
    }

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    static string ShortName(string actor) => actor.StartsWith("Land_", StringComparison.Ordinal) ? actor[5..] : actor;

    DumpFolder Dump()
    {
        string path = ManifestStore.LoadRequest(ProjectDir).Dump;
        if (_dump is null || _dumpPath != path)
        {
            (_dump, _dumpPath, _boxes, _map) = (DumpFolder.Open(path), path, null, null);
        }
        return _dump;
    }

    Dictionary<string, ModelBox> Boxes()
    {
        var dump = Dump();
        return _boxes ??= ModelBoxes.Read(dump);
    }

    /// <summary>Does something that takes a moment, after saying so.</summary>
    void Soon(string saying, Action action)
    {
        if (Busy) return;
        Status.Text = saying;
        Callable.From(() => Try(action)).CallDeferred();
    }

    void Try(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            GD.PushError(ex.ToString());
        }
    }

    /// <summary>The section is shown.</summary>
    public void ShowPage() => ListRecipes();

    /// <summary>What the library's search box says: both lists show only the names that hold every word.</summary>
    public void Find(string search)
    {
        if (search == _search) return;
        _search = search;
        ShowRecipes();
        ShowBuildings();
    }

    bool Matches(string name) => _search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

    // The saved recipes.

    /// <summary>Lists the recipes in the project's <c>prefabs/</c> folder, with their pictures.</summary>
    public void ListRecipes()
    {
        if (ProjectDir.Length == 0) return;
        Try(() =>
        {
            bool stale = _file.Length > 0 && !_edited.ContainsKey(_file) && FileOf(_file).Changed;
            _entries = PrefabLibrary.List(ProjectDir);
            foreach (var entry in _entries.Where(entry => !_edited.ContainsKey(entry.File))) FileOf(entry.File).Took(entry.File);
            ShowRecipes();
            if (_entries.Count == 0) Status.Text = "No building is saved yet. Look for one under Find buildings.";
            // The chosen file may be gone.
            if (_file.Length > 0 && _entries.All(entry => entry.File != _file)) Clear();
            else if (stale) Choose(_file);
            else if (_again is { } again && _file.Length == 0 && _entries.Any(entry => entry.File == again)) Choose(again);
            _again = null;
        });
    }

    string? _again;

    /// <summary>The chosen building's file, kept over a Build (<see cref="GameLibraryDock.Hold"/>).</summary>
    public string Held
    {
        get => _file.Length > 0 ? _file : _again ?? "";
        set => _again = value.Length > 0 ? value : null;
    }

    OpenCopy FileOf(string file)
    {
        if (_files.TryGetValue(file, out var copy)) return copy;
        _files[file] = copy = new OpenCopy();
        copy.Took(file);
        return copy;
    }

    /// <summary>A building's file was changed by something else than this list. Ticks that are not saved stay: they are the author's typing.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (ModFiles.Of(path)?.Kind == ModFileKind.Prefab && IsVisibleInTree()) ListRecipes();
    }

    /// <summary>Shows a recipe by its file's name, for a double click on it in FileSystem.</summary>
    public void ChooseNamed(string name)
    {
        if (_entries.FirstOrDefault(entry => Path.GetFileName(entry.File) == name) is { } entry) Choose(entry.File);
        else Status.Text = $"{name} is not in the list.";
    }

    void ShowRecipes()
    {
        Recipes.Clear();
        foreach (var entry in _entries.Where(entry => Matches(entry.Name)))
        {
            int index = Recipes.AddItem(Title(entry));
            Recipes.SetItemMetadata(index, entry.File);
            Recipes.SetItemTooltip(index, entry.Problem);
            if (entry.File == _file) Recipes.Select(index);
            PicturePrefab(entry);
        }
    }

    string Title(PrefabEntry entry) => entry.Name + (entry.Recipe is null ? "  (cannot be read)"
        : _edited.ContainsKey(entry.File) ? "  (ticks not saved)" : "");

    void Retitle()
    {
        for (int index = 0; index < Recipes.ItemCount; index++)
            if (_entries.FirstOrDefault(entry => entry.File == Recipes.GetItemMetadata(index).AsString())
                is { } entry) Recipes.SetItemText(index, Title(entry));
    }

    /// <summary>A recipe is shown by its building's meshes, which say which building it is without much reading.</summary>
    void PicturePrefab(PrefabEntry entry)
    {
        if (entry.Recipe?.Variants.FirstOrDefault() is not { } variant) return;
        string key = $"prefabs/{entry.Name}";
        DateTime since = File.GetLastWriteTimeUtc(entry.File);
        void Show(Texture2D texture)
        {
            for (int index = 0; index < Recipes.ItemCount; index++)
                if (Recipes.GetItemMetadata(index).AsString() == entry.File) Recipes.SetItemIcon(index, texture);
        }
        if (_pictures.Cached(key, since) is { } held)
        {
            Show(held);
            return;
        }
        if (!Thumbnails.CanDraw) return;
        try
        {
            var shown = variant.Parts.Where(part => part.On && part.Layer == "structure").ToList();
            if (shown.Count == 0) shown = variant.Parts.Where(part => part.On).Take(Sampled).ToList();
            var only = new PrefabVariant { Origin = variant.Origin, Parts = shown };
            var parts = PrefabRecipes.Resolve(Dump(), only).Parts;
            Compose(key, parts.Select(part => (part.Actor.Gyaml, part.Local)).ToList(), Show, since);
        }
        catch (Exception ex) when (ex is ImportException or InvalidOperationException or IOException)
        {
            GD.PushWarning($"no picture for the prefab {entry.Name}: {ex.Message}");
        }
    }

    void Compose(string key, IReadOnlyList<(string Actor, double[] Local)> parts, Action<Texture2D> done,
        DateTime? since = null) => _pictures.Want(key, parts.Select(part => part.Actor).ToList(), models =>
    {
        var root = new Node3D();
        foreach (var (actor, local) in parts)
        {
            if (!models.TryGetValue(actor, out var model)) continue;
            var node = (Node3D)model.Duplicate();
            node.Transform = ProjectEmitter.ToTransform(local);
            root.AddChild(node);
        }
        return root;
    }, done, since);

    // The dump's buildings.

    /// <summary>Lists the dump's maps, with the open one chosen.</summary>
    public void ListMaps() => Try(() =>
    {
        Maps.Clear();
        string open = Engine.IsEditorHint()
            && EditorInterface.Singleton.GetEditedSceneRoot() is { } root && root.HasMeta("ocarina_banc")
                ? PrefabLibrary.MapFor(root.GetMeta("ocarina_banc").AsString(), ManifestStore.LoadRequest(ProjectDir).NewMaps) : "";
        foreach (string map in PrefabLibrary.Maps(Dump()))
        {
            string name = map.Split('/')[^1];
            Maps.AddItem(name);
            Maps.SetItemMetadata(Maps.ItemCount - 1, map);
            if (name == open) Maps.Select(Maps.ItemCount - 1);
        }
        Status.Text = "Choose a map, then List buildings.";
    });

    /// <summary>Lists the meshes of the chosen map that are large enough to be buildings.</summary>
    public void ListBuildings()
    {
        if (Maps.Selected < 0) return;
        var boxes = Boxes();
        _map = PlacementMap.Load(Dump(), Maps.GetItemMetadata(Maps.Selected).AsString());
        _candidates = BuildingFinder.Candidates(_map, boxes);
        ShowBuildings();
        Status.Text = $"{_candidates.Count} meshes are large enough to be a building. Choose one and save it.";
    }

    void ShowBuildings()
    {
        Buildings.Clear();
        CreateButton.Disabled = true;
        _pictures.Drop();
        if (_map is null) return;
        for (int at = 0; at < _candidates.Count; at++)
        {
            var building = _candidates[at];
            string actor = building.Placement.Actor.Gyaml;
            if (!Matches(actor)) continue;
            int index = Buildings.AddItem(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{ShortName(actor)}  {building.Width:0} x {building.Height:0} x {building.Depth:0} m"));
            Buildings.SetItemMetadata(index, at);
            Buildings.SetItemTooltip(index, $"{actor} {PrefabRecipes.Text(building.Placement.Actor.Hash)}");
            if (index < Pictured) PictureBuilding(_map, building, index);
        }
    }

    void PictureBuilding(PlacementMap map, BuildingCandidate building, int index)
    {
        var origin = building.Placement.Actor;
        string key = $"buildings/{map.Name.Split('/')[^1]}-{PrefabRecipes.Text(origin.Hash)}";
        int at = Buildings.GetItemMetadata(index).AsInt32();
        void Show(Texture2D texture)
        {
            // The list may show something else by now.
            if (_map != map) return;
            for (int row = 0; row < Buildings.ItemCount; row++)
                if (Buildings.GetItemMetadata(row).AsInt32() == at) Buildings.SetItemIcon(row, texture);
        }
        if (_pictures.Cached(key) is { } held)
        {
            Show(held);
            return;
        }
        var from = BindPose.Invert(BindPose.Matrix(origin.X, origin.Y, origin.Z, origin.Rx, origin.Ry, origin.Rz,
            1, 1, 1));
        Compose(key, BuildingFinder.Shells(map, building.Placement, Boxes())
            .Select(shell => (shell.Actor.Gyaml, BindPose.Multiply(from, shell.Actor.Matrix()))).ToList(), Show);
    }

    /// <summary>Saves the selected building as a recipe, and chooses it.</summary>
    public void CreatePrefab()
    {
        if (_map is null || Buildings.GetSelectedItems() is not [var index, ..]) return;
        var building = _candidates[Buildings.GetItemMetadata(index).AsInt32()];
        string name = BuildingName.Text.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the building a name.");
        var recipe = PrefabLibrary.Create(_map, building.Placement, Boxes(), name,
            PrefabLibrary.OtherAge(Dump(), _map), out var found);
        string file = PrefabRecipes.Save(ProjectDir, recipe);
        ListRecipes();
        Tabs.CurrentTab = 0;
        Choose(file);
        Status.Text = $"Saved {name}: {found.Parts.Count} placements in and beside it, "
            + $"{found.Parts.Count(part => part.On)} ticked. This is a guess from the model boxes: check the list.";
    }

    // The chosen recipe and its parts.

    /// <summary>Shows a recipe's parts.</summary>
    public void Choose(string file) => Try(() =>
    {
        var entry = _entries.FirstOrDefault(item => item.File == file);
        if (entry?.Recipe is null)
        {
            Clear();
            Status.Text = entry?.Problem ?? $"{file} is not in the list.";
            return;
        }
        _file = file;
        _recipe = _edited.GetValueOrDefault(file) ?? PrefabRecipes.Copy(entry.Recipe);
        for (int index = 0; index < Recipes.ItemCount; index++)
            if (Recipes.GetItemMetadata(index).AsString() == file) Recipes.Select(index);
        Variants.Clear();
        string age = Engine.IsEditorHint()
            ? EditorInterface.Singleton.GetEditedSceneRoot()?.GetMeta("ocarina_age", "").AsString() ?? "" : "";
        foreach (var variant in _recipe.Variants)
        {
            Variants.AddItem(variant.Age.Length > 0 ? $"Variant: {variant.Age}" : "The only variant");
            if (variant.Age == age) Variants.Select(Variants.ItemCount - 1);
        }
        ShowVariant();
    });

    void Clear()
    {
        (_file, _recipe, _selection) = ("", null, null);
        Variants.Clear();
        Parts.Clear();
        _rows.Clear();
        Chosen.Text = "";
        Picture.Visible = false;
        Offer(true);
        Enable();
    }

    void ShowVariant()
    {
        Parts.Clear();
        _rows.Clear();
        _selection = null;
        Picture.Visible = false;
        if (_recipe is null || Variants.Selected < 0)
        {
            Enable();
            return;
        }
        Try(() =>
        {
            var selection = new PrefabSelection(Dump(), _recipe.Variants[Variants.Selected]);
            _selection = selection;
            var root = Parts.CreateItem();
            var actors = selection.Parts.ToDictionary(part => part.Part, part => part);
            foreach (var layer in selection.Parts.GroupBy(part => part.Part.Layer)
                .OrderBy(layer => Order(layer.Key)))
            {
                var branch = Add(root, Capitalized(layer.Key), layer.Select(part => part.Part).ToArray(), "", null);
                branch.Collapsed = layer.Key is not ("structure" or "furnishing" or "fixtures");
                foreach (var same in layer.GroupBy(part => part.Actor.Gyaml)
                    .OrderBy(group => group.Key, StringComparer.Ordinal))
                {
                    var parts = same.OrderBy(part => part.Local[7]).ThenBy(part => part.Local[3]).ToList();
                    // Most names of a building start alike; the whole one is in the tooltip.
                    string name = ShortName(same.Key);
                    if (parts.Count == 1)
                    {
                        var only = Add(branch, $"{name}  {Notes(parts[0])}".TrimEnd(), [parts[0].Part], same.Key, null);
                        only.SetTooltipText(1, $"{same.Key}\n{Place(parts[0])}  {Notes(parts[0])}".TrimEnd());
                        continue;
                    }
                    var item = Add(branch, name, parts.Select(part => part.Part).ToArray(), same.Key, null);
                    item.SetTooltipText(1, same.Key);
                    item.Collapsed = true;
                    foreach (var part in parts)
                        Add(item, $"{Place(part)}  {Notes(part)}".TrimEnd(), [part.Part], same.Key, null)
                            .SetTooltipText(1, $"{same.Key}\n{Place(part)}  {Notes(part)}".TrimEnd());
                }
            }
            if (selection.Groups.Count > 0)
            {
                var branch = Parts.CreateItem(root);
                branch.SetText(1, "Logic groups");
                branch.SetSelectable(0, false);
                foreach (var group in selection.Groups)
                {
                    var item = Add(branch, group.Module, [], "", group);
                    item.SetEditable(0, group.Missing == 0);
                    item.SetTooltipText(1, string.Join("\n", new[]
                    {
                        group.Module,
                        group.Missing > 0
                            ? $"{group.Missing} of its members are not listed in this building, so it cannot be added. "
                                + "Save the building again under Find buildings to list them."
                            : group.Shared ? "Added whenever every member is ticked."
                            : "A rule of its own map. Ticking it ticks its members.",
                        group.Modules.Count > 0 ? "Its logic modules go with it." : null,
                        group.Root ? "It is its map's main logic. Whether it works in another map is not known." : null,
                    }.Where(line => line is not null)));
                    // What it holds, to tell groups with alike names apart: lines to read, with nothing to tick.
                    item.Collapsed = true;
                    foreach (string line in Named(group.Members).Split(", ")
                        .Concat(group.Modules.Select(module => $"logic module {module}"))
                        .Where(line => line.Length > 0))
                    {
                        var held = Parts.CreateItem(item);
                        held.SetText(1, line);
                        held.SetTooltipText(1, line);
                        held.SetSelectable(0, false);
                    }
                }
            }
            Check();
            foreach (var part in selection.Parts.Where(part => part.Actor.Draw)
                .Select(part => part.Actor.Gyaml).Distinct())
                _pictures.Actor(part, texture => Icon(part, texture));
            if (selection.Problems.Count > 0)
                Status.Text = $"The dump differs from the recipe: {string.Join("; ", selection.Problems)}.";
        });
        Enable();
    }

    static int Order(string layer) => Enum.TryParse<PrefabLayer>(layer, true, out var found)
        ? (int)found : int.MaxValue;

    static string Capitalized(string text) =>
        text.Length == 0 ? "Parts" : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Where a part stands beside the prefab's origin, to tell it from others of its actor.</summary>
    static string Place(ResolvedPart part) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"at {part.Local[3]:0.0}, {part.Local[7]:0.0}, {part.Local[11]:0.0}");

    static string Notes(ResolvedPart part)
    {
        var notes = new List<string>();
        if (part.Actor.SourceRecord?.GetValueOrDefault("Presence") is Dictionary<string, object?> presence)
            notes.Add($"{(presence.GetValueOrDefault("IsNegation") is true ? "until" : "once")} "
                + $"{presence.GetValueOrDefault("FlagName")}");
        if (part.Actor.SourceRecord?.ContainsKey("Dynamic") == true) notes.Add("settings");
        if (part.Actor.SourceRecord?.ContainsKey("Rails") == true) notes.Add("follows a rail, copied with it");
        return notes.Count == 0 ? "" : $"({string.Join(", ", notes)})";
    }

    TreeItem Add(TreeItem parent, string text, PrefabPart[] parts, string actor, GroupChoice? group)
    {
        var item = Parts.CreateItem(parent);
        item.SetCellMode(0, TreeItem.TreeCellMode.Check);
        item.SetEditable(0, true);
        item.SetText(1, text);
        item.SetTooltipText(1, text);
        item.SetMetadata(0, _rows.Count);
        _rows.Add(new Row(item, text, parts, actor, group));
        return item;
    }

    void Icon(string actor, Texture2D texture)
    {
        foreach (var row in _rows.Where(row => row.Actor == actor))
        {
            row.Item.SetIcon(1, texture);
            row.Item.SetIconMaxWidth(1, 40);
        }
        if (Parts.GetSelected() is { } selected && Of(selected)?.Actor == actor) Show(texture);
    }

    Row? Of(TreeItem item)
    {
        var held = item.GetMetadata(0);
        return held.VariantType == Variant.Type.Int && held.AsInt32() < _rows.Count ? _rows[held.AsInt32()] : null;
    }

    void Show(Texture2D? texture)
    {
        Picture.Texture = texture;
        Picture.Visible = texture is not null;
    }

    void Selected()
    {
        var row = Parts.GetSelected() is { } item ? Of(item) : null;
        if (row is null || row.Actor.Length == 0)
        {
            Show(null);
            return;
        }
        Show(_pictures.Cached(Thumbnails.ActorKey(row.Actor)));
        _pictures.Hurry(Thumbnails.ActorKey(row.Actor));
    }

    /// <summary>Sets every box and count from what is ticked.</summary>
    void Check()
    {
        if (_selection is null) return;
        foreach (var row in _rows)
        {
            if (row.Group is { } group)
            {
                row.Item.SetChecked(0, group.Group.On);
                // Why a group is not coming along is in its line.
                // First, because the end of a long name is cut off.
                row.Item.SetText(1, group.Missing > 0
                    ? $"({group.Missing} not listed)  {row.Text}"
                    : $"{group.Members.Count(part => part.On)}/{group.Members.Count}  {row.Text}");
                continue;
            }
            int on = row.Parts.Count(part => part.On);
            row.Item.SetChecked(0, on == row.Parts.Length);
            if (on > 0 && on < row.Parts.Length) row.Item.SetIndeterminate(0, true);
            if (row.Parts.Length > 1) row.Item.SetText(1, $"{row.Text}  ({on} of {row.Parts.Length})");
        }
        Chosen.Text = $"{_selection.Parts.Count(part => part.Part.On)} of {_selection.Parts.Count} parts ticked";
        Offer(_selection.Parts.Any(part => part.Part.On && part.Presence is not null));
    }

    /// <summary>The choice of keeping story conditions is only a choice when a ticked part has one.</summary>
    void Offer(bool conditions)
    {
        KeepConditions.Disabled = !conditions;
        KeepConditions.Text = conditions ? "Keep story conditions" : "Keep story conditions (none to keep)";
        KeepConditions.TooltipText = conditions ? Conditions
            : "No ticked part has a story condition of its own. What a logic group checks is not changed by this.";
    }

    void Edited()
    {
        if (_selection is null || Parts.GetEdited() is not { } item || Of(item) is not { } row) return;
        bool on = item.IsChecked(0);
        var along = row.Group is { } group ? _selection.SetGroup(group, on) : _selection.Set(row.Parts, on);
        Changed();
        Status.Text = along.Count == 0 ? ""
            : $"{(on ? "Ticked" : "Unticked")} with it: {Named(along)}.";
    }

    string Named(IReadOnlyList<PrefabPart> parts) => string.Join(", ", parts.GroupBy(part => part.Actor)
        .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}"));

    void Changed()
    {
        _edited[_file] = _recipe!;
        Check();
        Retitle();
        Enable();
    }

    /// <summary>Unticks every part, to tick only what is wanted, such as one wall.</summary>
    public void UntickAll()
    {
        if (_selection is null) return;
        _selection.Set(_selection.Parts.Select(part => part.Part), false);
        Changed();
        Status.Text = "";
    }

    /// <summary>Writes the ticks into the recipe's file.</summary>
    public void SaveTicks() => Try(() =>
    {
        if (_recipe is null) return;
        ModFileWatch.Tell(FileOf(_file).Write(ProjectDir, () => PrefabRecipes.Replace(_file, _recipe)));
        _edited.Remove(_file);
        string file = _file;
        ListRecipes();
        Choose(file);
        Status.Text = $"Saved {Path.GetFileName(file)}.";
    });

    /// <summary>Goes back to the ticks the file has.</summary>
    public void Revert()
    {
        if (!_edited.Remove(_file)) return;
        string file = _file;
        ListRecipes();
        Choose(file);
        Status.Text = "";
    }

    /// <summary>Saves the ticks as another prefab, leaving this one's file as it is.</summary>
    public void SaveAsNew() => Try(() =>
    {
        if (_recipe is null) return;
        string name = CopyName.Text.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the copy a name.");
        var copy = PrefabRecipes.Copy(_recipe);
        copy.Name = name;
        string file = PrefabRecipes.Save(ProjectDir, copy);
        _edited.Remove(_file);
        CopyName.Text = "";
        ListRecipes();
        Choose(file);
        Status.Text = $"Saved {Path.GetFileName(file)}.";
    });

    void Enable()
    {
        bool shown = _selection is not null;
        bool edited = _edited.ContainsKey(_file);
        _chosen.Visible = shown || Busy;
        Variants.Disabled = Busy;
        UntickButton.Disabled = !shown || Busy;
        SaveButton.Disabled = !edited || Busy;
        RevertButton.Disabled = !edited || Busy;
        SaveAsButton.Disabled = !shown || Busy;
        PlaceButton.Disabled = !shown || Busy;
        FindButton.Disabled = Busy;
        CancelButton.Visible = Busy;
        Progress.Visible = Busy;
    }

    // Placing.

    /// <summary>A saved building's drag, to let go of in the 3D view.</summary>
    Variant DragSaved(Vector2 from)
    {
        int index = Recipes.GetItemAtPosition(from, exact: true);
        if (index < 0 || Busy) return default;
        string file = Recipes.GetItemMetadata(index).AsString();
        return LibraryDrag.Start(Recipes, index, Path.GetFileNameWithoutExtension(file), Status, point =>
        {
            if (_file != file) Choose(file);
            if (_file == file) PlaceChosen(point);
        });
    }

    /// <summary>The drag of one of the game's buildings, which is saved in the project on the way, as Save does.</summary>
    Variant DragFound(Vector2 from)
    {
        int index = Buildings.GetItemAtPosition(from, exact: true);
        if (index < 0 || Busy || _map is not { } map) return default;
        var building = _candidates[Buildings.GetItemMetadata(index).AsInt32()].Placement;
        return LibraryDrag.Start(Buildings, index, ShortName(building.Actor.Gyaml), Status, point => Try(() =>
        {
            if (_map != map) return;
            // One saved before is placed as it is saved, with the parts ticked in it.
            string hash = PrefabRecipes.Text(building.Actor.Hash);
            if (_entries.FirstOrDefault(entry => entry.Recipe?.Variants.Any(variant => variant.Map == map.Name
                && variant.Origin.Hash == hash) == true) is { } saved)
            {
                Tabs.CurrentTab = 0;
                Choose(saved.File);
            }
            else
            {
                // Another building of the same model can have the name.
                string name = BuildingName.Text.Trim();
                for (int at = 2; name.Length > 0 && File.Exists(PrefabRecipes.PathOf(ProjectDir, BuildingName.Text)); at++)
                    BuildingName.Text = $"{name} {at}";
                CreatePrefab();
            }
            PlaceChosen(point);
        }));
    }

    /// <param name="point">Where, for a building that reaches so many metres. Null: in front of the camera.</param>
    async void PlaceChosen(Func<double, Vector3>? point)
    {
        if (Busy || _recipe is null || Variants.Selected < 0 || !Engine.IsEditorHint()) return;
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        if (map is null || !map.HasMeta("ocarina_banc"))
        {
            Status.Text = "Open a map scene under maps/, then add the building.";
            return;
        }
        Busy = true;
        _cancel = false;
        _pictures.Paused = true;
        Progress.Value = 0;
        Enable();
        try
        {
            // What is ticked now is placed, saved or not.
            var recipe = PrefabRecipes.Copy(_recipe);
            string age = recipe.Variants[Variants.Selected].Age;
            Status.Text = "Reading the building.";
            await Redraw();
            var prepared = PrefabPlacer.Prepare(ProjectDir, map, recipe, IndoorAreas.ButtonPressed, age);
            var models = prepared.Models;
            var scenes = new Dictionary<string, string>(StringComparer.Ordinal);
            Progress.MaxValue = Math.Max(1, models.Count);
            foreach (var batch in models.Chunk(Batch))
            {
                int done = (int)Progress.Value;
                Status.Text = $"Importing models {done + 1} to {done + batch.Length} of {models.Count}.";
                await Redraw();
                if (!IsInstanceValid(this)) return;
                if (_cancel)
                {
                    Status.Text = $"Cancelled. Nothing was added to the map. {scenes.Count} models were imported "
                        + "and stay in the project.";
                    return;
                }
                foreach (var (actor, scene) in ProjectEmitter.ImportActors(batch)) scenes[actor] = scene;
                Progress.Value = done + batch.Length;
            }
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
            if (UndoRedo is null || !IsInstanceValid(map) || EditorInterface.Singleton.GetEditedSceneRoot() != map)
            {
                Status.Text = "The building was not added, because another scene was opened.";
                return;
            }
            Put(map, PrefabPlacer.Assemble(prepared, scenes, KeepConditions.ButtonPressed), point);
        }
        catch (Exception ex)
        {
            Status.Text = $"The building was not added. {ex.Message}";
            GD.PushError(ex.ToString());
        }
        finally
        {
            if (IsInstanceValid(this))
            {
                Busy = false;
                _pictures.Paused = false;
                Enable();
            }
        }
    }

    /// <summary>Lets the editor draw, so that the progress shows and Cancel can be pressed.</summary>
    async Task Redraw()
    {
        for (int frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    void Put(Node map, PrefabPlacer.Built built, Func<double, Vector3>? point)
    {
        var node = built.Node;
        var parent = map.GetNodeOrNull("Actors") ?? map;
        // In front of the editor camera, far enough for the whole building to be in view.
        double away = Math.Max(10, built.Radius * 2);
        if ((point?.Invoke(away) ?? AssetLibraryDock.Ahead(away)) is { } at && parent is Node3D spatial)
            node.Position = spatial.GlobalTransform.AffineInverse() * at;
        UndoRedo!.CreateAction($"Add building {node.Name}");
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
        Status.Text = built.Report + (point is null ? "\nIt is in front of the camera: move it into place, save"
                : "\nIt is where you let it go. Save") + " the map, then export. "
            + "A build that writes this map again keeps it (and a copy in .ocarina/backups).";
    }
}
