using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library's "Add maps": lists the maps of the project's dump that the project does not hold, imports
/// the ones chosen into the open project, and opens the first. It runs the same writer the builder runs in a headless
/// Godot (<see cref="ProjectEmitter.GenerateSteps"/>), reusing the builder's plan (<see cref="MapAdding"/>) and its
/// undo (<see cref="RunJournal"/>), so Cancel puts the project back as it was. What the author saves meanwhile stays.
/// <para>
/// The import runs on the editor's own thread, one map at a time, because the writer builds Godot resources and
/// scenes. The editor is therefore busy while a map is being written, and Cancel takes effect between maps. The
/// builder alone can compile the addon and take a <c>.nup</c> apart: see docs/features/maps-open-and-add.md.
/// </para>
/// <para>
/// Its "New map" makes a map of the user's from one of the game's (<see cref="NewMaps"/>) and imports it the same way.
/// </para>
/// </summary>
[Tool]
public partial class MapAddDock : VBoxContainer
{
    public const string Wait = "Maps are being added. Try this again when they are in.";

    /// <summary>The dock's list of the project's maps, shown again and told to open one when the import ends.</summary>
    public MapOpenDock? Maps { get; set; }

    ItemList? _list;
    /// <summary>What the library's search box says.</summary>
    string _search = "";
    /// <summary>The project's own new maps, shown when it has any.</summary>
    FoldableContainer? _own;
    Button? _add;
    Button? _cancel;
    CheckBox? _replace;
    Label? _notice;
    Label? _status;
    ProgressBar? _progress;
    MapAdding.Offer? _offer;
    DumpFolder? _dump;
    BuildPlan? _plan;
    IEnumerator<ProjectEmitter.GenerateStep>? _steps;
    RunJournal? _journal;
    bool _cancelling;
    /// <summary>Waiting for the editor to scan the new files before it opens one.</summary>
    string? _opening;
    IReadOnlyList<string> _replaced = [];
    LineEdit? _newName;
    OptionButton? _newKind;
    OptionButton? _newFrom;
    Button? _make;
    Label? _newNote;

    public bool Busy => _steps is not null || _opening is not null;

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        var page = Fold("AddFold", "Add maps", "The maps of the game that this project does not hold yet.",
            Load);
        _list = new ItemList
        {
            Name = "Available", SelectMode = ItemList.SelectModeEnum.Multi, CustomMinimumSize = new Vector2(0, 110),
            Visible = false,
        };
        _list.MultiSelected += (_, _) => Plan();
        _list.EmptyClicked += (_, _) => Plan();
        page.AddChild(_list);
        _notice = new Label
        {
            Name = "Notice", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(200, 0), Visible = false,
        };
        page.AddChild(_notice);
        _replace = new CheckBox
        {
            Name = "Replace", Text = "Replace existing scenes", Visible = false,
            TooltipText = "Adding the other age of a map writes that map again, since the two ages share actor "
                + "scenes. Actors you moved, added or changed in it are not carried over; placed prefabs are. "
                + "Copies of the scenes it replaces go to .ocarina/backups.",
        };
        _replace.Toggled += _ => Plan();
        page.AddChild(_replace);
        _add = new Button
        {
            Name = "Add", Text = "Add maps", Disabled = true,
            TooltipText = "Imports the chosen maps into this project. The editor waits while each map is written.",
        };
        _add.Pressed += Start;
        page.AddChild(_add);
        AddNewMap();
        AddOwnMaps();
        _cancel = new Button
        {
            Name = "Cancel", Text = "Cancel", Visible = false,
            TooltipText = "Stops after the map being written and puts the project back as it was.",
        };
        _cancel.Pressed += Cancel;
        AddChild(_cancel);
        _progress = new ProgressBar
        {
            Name = "Progress", Visible = false, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            EditorPreviewIndeterminate = true,
        };
        AddChild(_progress);
        _status = new Label
        {
            Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(200, 0), Visible = false,
        };
        AddChild(_status);
        SetProcess(false);
    }

    /// <summary>A part that stays closed until it is wanted, and only then reads the dump.</summary>
    VBoxContainer Fold(string name, string title, string tip, Action opened)
    {
        var fold = new FoldableContainer { Name = name, Title = title, TooltipText = tip, Folded = true };
        var page = new VBoxContainer();
        fold.AddChild(page);
        fold.FoldingChanged += folded => { if (!folded) opened(); };
        AddChild(fold);
        return page;
    }

    /// <summary>The section is shown.</summary>
    public void ShowPage() => ShowDeletable();

    /// <summary>Lists only the maps to add whose name or age holds every word.</summary>
    public void Find(string search)
    {
        if (search == _search) return;
        _search = search;
        if (_offer is not null) ShowList();
    }

    /// <summary>The controls that make a new map: its name, whether it is a copy or blank, and what it is made from.</summary>
    void AddNewMap()
    {
        var page = Fold("NewFold", "New map", "Makes a map of your own from one of the game's.", ListSources);
        _newName = new LineEdit { Name = "NewName", PlaceholderText = "Its name, such as Forge Woods" };
        _newName.TextChanged += _ => NewMapReady();
        page.AddChild(_newName);
        _newKind = new OptionButton
        {
            Name = "NewKind", FitToLongestItem = false, ClipText = true,
            TooltipText = "A copy keeps every piece of the map, to change as you like. A blank map keeps only its start "
                + "points, sky, light and sound, for you to build from the game's pieces.",
        };
        _newKind.AddItem("Copy of a map");
        _newKind.AddItem("Blank map (no terrain)");
        _newKind.ItemSelected += _ => ListSources();
        page.AddChild(_newKind);
        _newFrom = new OptionButton { Name = "NewFrom", FitToLongestItem = false, ClipText = true };
        _newFrom.ItemSelected += _ => NewMapReady();
        page.AddChild(_newFrom);
        _make = new Button
        {
            Name = "Make", Text = "Make new map", Disabled = true,
            TooltipText = "Adds the new map to this project and imports it. It exports only as copies of the game's "
                + "files, so a mod with it works on your PC alone.",
        };
        _make.Pressed += MakeNewMap;
        page.AddChild(_make);
        _newNote = new Label
        {
            Name = "NewNote", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0),
            Text = "A new map exports as copies of the game's files: do not share a mod that has one.",
        };
        page.AddChild(_newNote);
        _newFrom.Pressed += () => { if (_newFrom.ItemCount == 0) ListSources(); };
    }

    /// <summary>The controls for the new maps the project has: the dungeon of each, and deleting the newest.</summary>
    void AddOwnMaps()
    {
        var page = Fold("OwnFold", "Your new maps", "The dungeon a new map belongs to, and deleting one.", ShowDeletable);
        _own = page.GetParent<FoldableContainer>();
        _own.Visible = false;
        AddDungeonChoice(page);
        _delete = new Button
        {
            Name = "DeleteNewMap", Text = "Delete new map", Disabled = true, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            TooltipText = "Deletes the newest new map from this project, after asking. Only the newest can be: "
                + "deleting another would make saves made in the maps after it load as another map.",
        };
        _delete.Pressed += AskDelete;
        page.AddChild(_delete);
        _confirmDelete = new ConfirmationDialog { Name = "ConfirmDelete", Title = "Delete new map", OkButtonText = "Delete" };
        _confirmDelete.DialogAutowrap = true;
        _confirmDelete.Confirmed += () => { if (_deleting is not null) DeleteNewMap(_deleting); };
        AddChild(_confirmDelete);
    }

    OptionButton? _dungeonMap;
    OptionButton? _dungeon;
    /// <summary>The new maps and their dungeons as last listed, so the lists are made again only when they change.</summary>
    string _dungeonsShown = "";
    /// <summary>The game's dungeons and each game map's own, read once a dump.</summary>
    (string Dump, IReadOnlyList<string> Dungeons, Dictionary<string, string?> Own)? _dungeonInfo;

    /// <summary>The controls that set the dungeon a new map belongs to (<see cref="NewMaps.SetDungeon"/>).</summary>
    void AddDungeonChoice(VBoxContainer page)
    {
        _dungeonMap = new OptionButton
        {
            Name = "DungeonMap", FitToLongestItem = false, ClipText = true,
            TooltipText = "The new map whose dungeon to set.",
        };
        _dungeonMap.ItemSelected += _ => ShowDungeonChoice();
        page.AddChild(_dungeonMap);
        _dungeon = new OptionButton
        {
            Name = "Dungeon", FitToLongestItem = false, ClipText = true,
            TooltipText = "The dungeon the map belongs to: the small keys, map, compass and boss key found in it count "
                + "toward that dungeon, and its locked doors take that dungeon's keys. The next export writes it.",
        };
        _dungeon.ItemSelected += SetDungeon;
        page.AddChild(new Label { Text = "Its dungeon" });
        page.AddChild(_dungeon);
    }

    /// <summary>Lists the project's new maps for the dungeon choice, when they or their dungeons have changed.</summary>
    void ShowDungeons(ProjectRequest? request)
    {
        if (_dungeonMap is null || _dungeon is null || _own is null) return;
        var maps = request?.NewMaps ?? [];
        _own.Visible = maps.Count > 0;
        // The dungeons are read from the dump.
        if (_own.Folded) return;
        string shown = string.Join("|", maps.Select(entry => $"{entry.Name}:{entry.Dungeon}"));
        if (shown == _dungeonsShown && _dungeonMap.ItemCount == maps.Count) return;
        _dungeonsShown = shown;
        string chosen = _dungeonMap.Selected >= 0 ? _dungeonMap.GetItemMetadata(_dungeonMap.Selected).AsString() : "";
        _dungeonMap.Clear();
        foreach (var entry in maps.OrderBy(entry => entry.Name, StringComparer.Ordinal))
        {
            _dungeonMap.AddItem($"{entry.Label} ({entry.Name})");
            _dungeonMap.SetItemMetadata(_dungeonMap.ItemCount - 1, entry.Name);
        }
        for (int i = 0; i < _dungeonMap.ItemCount; i++)
            if (_dungeonMap.GetItemMetadata(i).AsString() == chosen) _dungeonMap.Select(i);
        if (_dungeonMap.Selected < 0 && _dungeonMap.ItemCount > 0) _dungeonMap.Select(_dungeonMap.ItemCount - 1);
        ShowDungeonChoice();
    }

    /// <summary>Lists the dungeons for the chosen new map, with its own chosen.</summary>
    void ShowDungeonChoice()
    {
        if (_dungeonMap is null || _dungeon is null) return;
        _dungeon.Clear();
        _dungeon.Disabled = true;
        if (_dungeonMap.Selected < 0) return;
        string name = _dungeonMap.GetItemMetadata(_dungeonMap.Selected).AsString();
        try
        {
            var request = ManifestStore.LoadRequest(ProjectDir);
            var entry = request.NewMaps.FirstOrDefault(item => item.Name == name);
            if (entry is null || request.ModelsOnly || !Directory.Exists(request.Dump)) return;
            if (_dungeonInfo?.Dump != request.Dump)
            {
                var game = DumpFolder.Open(request.Dump);
                _dungeonInfo = (request.Dump, NewMaps.Dungeons(game), new Dictionary<string, string?>(StringComparer.Ordinal));
                foreach (var each in request.NewMaps) _dungeonInfo.Value.Own[each.From] = NewMaps.DungeonOf(game, each.From);
            }
            var info = _dungeonInfo.Value;
            if (!info.Own.TryGetValue(entry.From, out string? own))
                info.Own[entry.From] = own = NewMaps.DungeonOf(DumpFolder.Open(request.Dump), entry.From);
            _dungeon.AddItem($"As {entry.From}: {own ?? "none"}");
            _dungeon.SetItemMetadata(0, "");
            foreach (string dungeon in info.Dungeons)
            {
                _dungeon.AddItem(dungeon);
                _dungeon.SetItemMetadata(_dungeon.ItemCount - 1, dungeon);
            }
            _dungeon.Select(0);
            for (int i = 1; i < _dungeon.ItemCount; i++)
                if (_dungeon.GetItemMetadata(i).AsString() == entry.Dungeon) _dungeon.Select(i);
            _dungeon.Disabled = Busy;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or System.Text.Json.JsonException
            or IOException)
        {
            Say(ex.Message);
        }
    }

    /// <summary>Saves the chosen dungeon for the chosen new map.</summary>
    void SetDungeon(long index)
    {
        if (_dungeonMap is null || _dungeon is null || _dungeonMap.Selected < 0) return;
        string name = _dungeonMap.GetItemMetadata(_dungeonMap.Selected).AsString();
        string dungeon = _dungeon.GetItemMetadata((int)index).AsString();
        try
        {
            var entry = NewMaps.SetDungeon(ProjectDir, name, dungeon.Length > 0 ? dungeon : null);
            _dungeonsShown = "";
            Say(entry.Dungeon is null
                ? $"{name} keeps {entry.From}'s dungeon. Export again to put it in the mod."
                : $"{name} belongs to {entry.Dungeon}: its keys and dungeon items count there. Export again to put it in "
                    + "the mod.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or System.Text.Json.JsonException
            or IOException)
        {
            Say(ex.Message);
        }
        ShowDeletable();
    }

    Button? _delete;
    ConfirmationDialog? _confirmDelete;
    /// <summary>The new map the open confirmation is for.</summary>
    string? _deleting;

    /// <summary>Names the new map that can be deleted on the button, or turns the button off when there is none.</summary>
    void ShowDeletable()
    {
        if (_delete is null) return;
        NewMapEntry? last = null;
        ProjectRequest? request = null;
        try
        {
            request = ManifestStore.LoadRequest(ProjectDir);
            last = NewMaps.Deletable(request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or IOException) { }
        ShowDungeons(request);
        _delete.Text = last is null ? "Delete new map" : $"Delete {last.Label} ({last.Name})";
        _delete.Disabled = Busy || last is null;
        _delete.SetMeta("map", last?.Name ?? "");
    }

    /// <summary>Says what deleting the newest new map removes, and asks.</summary>
    void AskDelete()
    {
        if (Busy || _delete is null || _confirmDelete is null) return;
        string name = _delete.GetMeta("map", "").AsString();
        if (name.Length == 0) return;
        try
        {
            var plan = NewMaps.PlanDelete(ProjectDir, name);
            string text = $"Delete {plan.Entry.Label} ({name}) from this project?\n\n"
                + $"Its {plan.Files.Count} scenes and event scripts are removed, with your edits in them; copies go "
                + $"to {Backups.Folder}. The next export leaves it out of the mod and takes out the files an earlier "
                + "export wrote for it. Its number is not used again.\n\n"
                + "A save made inside it loads into the next new map you make.";
            if (plan.Mentions.Count > 0)
                text += $"\n\nStill naming it (an exit leading there would lead nowhere; point it elsewhere): "
                    + string.Join(", ", plan.Mentions.Take(8)) + (plan.Mentions.Count > 8 ? $", and {plan.Mentions.Count - 8} more" : "") + ".";
            _deleting = name;
            _confirmDelete.DialogText = text;
            _confirmDelete.PopupCentered(new Vector2I(560, 0));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or IOException)
        {
            Say(ex.Message);
        }
    }

    /// <summary>Deletes the newest new map: its open scenes are closed first, unsaved changes in them lost.</summary>
    public void DeleteNewMap(string name)
    {
        _deleting = null;
        if (Busy) { Say(Wait); return; }
        if (Maps?.Busy == true) { Say(MapOpenDock.Wait); return; }
        try
        {
            var plan = NewMaps.PlanDelete(ProjectDir, name);
            var editor = EditorInterface.Singleton;
            var open = editor.GetOpenScenes();
            foreach (string scene in plan.Files.Where(path => open.Contains(path)))
            {
                editor.OpenSceneFromPath(scene);
                editor.CloseScene();
            }
            var (done, backup) = NewMaps.Delete(ProjectDir, name);
            editor.GetResourceFilesystem().Scan();
            Maps?.Reload();
            Say($"Deleted {done.Entry.Name}: {done.Files.Count} files, copies in "
                + $"{Path.GetRelativePath(ProjectDir, backup).Replace('\\', '/')}. Export again to take it out of the mod."
                + (done.Mentions.Count > 0 ? $" Still naming it: {string.Join(", ", done.Mentions)}." : ""));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or IOException
            or UnauthorizedAccessException)
        {
            Say(ex.Message);
        }
        ShowDeletable();
    }

    /// <summary>The maps a new map of the chosen kind can be made from.</summary>
    void ListSources()
    {
        if (_newFrom is null || _newKind is null) return;
        string chosen = _newFrom.Selected >= 0 ? _newFrom.GetItemMetadata(_newFrom.Selected).AsString() : "";
        _newFrom.Clear();
        try
        {
            var request = ManifestStore.LoadRequest(ProjectDir);
            if (request.ModelsOnly || !Directory.Exists(request.Dump)) { NewMapReady(); return; }
            var game = DumpFolder.Open(request.Dump);
            if (_newKind.Selected == 1)
            {
                foreach (var shell in NewMaps.ShellsIn(game))
                {
                    _newFrom.AddItem(shell.Look);
                    _newFrom.SetItemMetadata(_newFrom.ItemCount - 1, shell.From);
                }
            }
            else
            {
                var names = GameMapTable.Names(game).ToHashSet(StringComparer.Ordinal);
                foreach (var map in MapSelection.Discover(game))
                {
                    string from = Path.GetFileName(map.Banc).Split('.')[0];
                    foreach (string suffix in new[] { "_Static", "_Dynamic" })
                        if (from.EndsWith(suffix, StringComparison.Ordinal)) from = from[..^suffix.Length];
                    if (!names.Contains(from) || !NewMaps.Copyable(from)) continue;
                    _newFrom.AddItem($"{map.Name} ({(map.Age.Length > 0 ? map.Age : "shared")})");
                    _newFrom.SetItemMetadata(_newFrom.ItemCount - 1, from);
                }
            }
            for (int i = 0; i < _newFrom.ItemCount; i++)
                if (_newFrom.GetItemMetadata(i).AsString() == chosen) _newFrom.Select(i);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or System.Text.Json.JsonException
            or IOException)
        {
            Say(ex.Message);
        }
        NewMapReady();
    }

    void NewMapReady()
    {
        if (_make is null || _newName is null || _newFrom is null) return;
        _make.Disabled = Busy || _newName.Text.Trim().Length == 0 || _newFrom.Selected < 0;
        ShowDeletable();
    }

    /// <summary>Adds the new map to the project and imports it, as Add maps imports one of the game's.</summary>
    void MakeNewMap()
    {
        if (Busy || _newName is null || _newKind is null || _newFrom is null || _newFrom.Selected < 0) return;
        if (Maps?.Busy == true) { Say(MapOpenDock.Wait); return; }
        string from = _newFrom.GetItemMetadata(_newFrom.Selected).AsString();
        try
        {
            _journal = RunJournal.Start(ProjectDir, inEditor: true);
            using var step = RunJournal.Step(ProjectDir);
            var (entry, bank) = NewMaps.Add(ProjectDir, _newName.Text, from, _newKind.Selected == 1);
            var dump = NewMaps.Open(ManifestStore.LoadRequest(ProjectDir));
            var applied = MapAdding.Apply(ProjectDir, dump, [bank], replaceExisting: false);
            _replaced = [];
            _added = applied.Added.Select(item => MapPaths.ForBanc(item).Scene).ToArray();
            _steps = ProjectEmitter.GenerateSteps().GetEnumerator();
            _cancelling = false;
            Running(true);
            Say($"Making {entry.Name} from {from}. The editor waits while it is written.");
            SetProcess(true);
        }
        catch (Exception ex)
        {
            _steps = null;
            _journal?.Rollback();
            _journal = null;
            Say(ex.Message);
        }
        NewMapReady();
    }

    /// <summary>
    /// Stops what is running and puts the project back, for when the editor closes or the addon is switched off.
    /// </summary>
    public void Close()
    {
        if (_steps is null) return;
        _cancelling = true;
        Undo("Stopped.");
    }

    /// <summary>Reads the dump and lists the maps the project lacks.</summary>
    public void Load()
    {
        if (Busy) { Say(Wait); return; }
        try
        {
            _offer = MapAdding.Read(ProjectDir, out var dump);
            _dump = dump;
            ShowList();
            Say(_offer.Available.Count == 0
                ? "The project holds every map in its dump."
                : $"{_offer.Available.Count} maps are not in the project yet.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or System.Text.Json.JsonException)
        {
            _offer = null;
            ShowList();
            Say(ex.Message);
        }
    }

    void ShowList()
    {
        if (_list is null) return;
        var chosen = Chosen();
        _list.Clear();
        var words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var map in _offer?.Available ?? [])
        {
            string title = $"{map.Name} ({(map.Age.Length > 0 ? map.Age : "shared")})";
            if (!words.All(word => title.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            int index = _list.AddItem(title);
            _list.SetItemMetadata(index, map.Banc);
            _list.SetItemTooltip(index, map.Banc);
            if (chosen.Contains(map.Banc)) _list.Select(index, single: false);
        }
        _list.Visible = _offer is not null;
        Plan();
    }

    /// <summary>The banks selected in the list, kept when the filter hides them.</summary>
    HashSet<string> Chosen()
    {
        var banks = new HashSet<string>(StringComparer.Ordinal);
        if (_list is null) return banks;
        foreach (int index in _list.GetSelectedItems()) banks.Add(_list.GetItemMetadata(index).AsString());
        return banks;
    }

    string[] Selected() => [.. Chosen()];

    /// <summary>Tells what adding the selection would do, and lets the button work when it would be allowed.</summary>
    void Plan()
    {
        if (_add is null || _notice is null || _replace is null) return;
        _plan = null;
        string text = "";
        var banks = Selected();
        if (_dump is not null && banks.Length > 0 && !Busy)
        {
            try
            {
                _plan = MapAdding.Plan(ProjectDir, _dump, banks);
                text = _plan.Kind switch
                {
                    BuildKind.Blocked => _plan.Problem,
                    BuildKind.AddMaps => _plan.Replaced.Count > 0 ? Replacing(_plan) : "",
                    _ => "",
                };
            }
            catch (Exception ex) when (ex is InvalidOperationException or ImportException or System.Text.Json.JsonException)
            {
                text = ex.Message;
            }
        }
        _notice.Text = text;
        _notice.Visible = text.Length > 0;
        bool replaces = _plan is { Replaced.Count: > 0 };
        _replace.Visible = replaces;
        if (!replaces) _replace.ButtonPressed = false;
        _add.Disabled = Busy || _plan is not { Kind: BuildKind.AddMaps } || (replaces && !_replace.ButtonPressed);
    }

    /// <summary>Says which maps are written again, those with the author's changes first.</summary>
    string Replacing(BuildPlan plan)
    {
        // Open maps are saved before the import, so what is unsaved in them counts.
        string warning = WrittenScenes.Warning(ProjectDir, plan.Replaced.Select(MapPaths.ForBanc),
            unsaved: EditorInterface.Singleton.GetUnsavedScenes());
        string again = $"{string.Join(", ", plan.Replaced.Select(ProjectUpdate.Describe))} will be written again "
            + (plan.Outdated ? "because an older Forge made this project." : "to share actors with the other age.");
        return warning.Length > 0 ? $"{warning}\n\n{again}"
            : $"{again} Placed prefabs are kept. Copies are kept in {Backups.Folder}.";
    }

    void Start()
    {
        if (Busy) return;
        if (Maps?.Busy == true) { Say(MapOpenDock.Wait); return; }
        Plan();
        if (_plan is not { Kind: BuildKind.AddMaps } plan || _dump is null || _add is null) return;
        var banks = Selected();
        try
        {
            // Replaced scenes are written over what the editor may hold.
            if (plan.Replaced.Count > 0) EditorInterface.Singleton.SaveAllScenes();
            _journal = RunJournal.Start(ProjectDir, inEditor: true);
            using var step = RunJournal.Step(ProjectDir);
            var applied = MapAdding.Apply(ProjectDir, _dump, banks, _replace?.ButtonPressed == true);
            _replaced = applied.Replaced.Select(bank => MapPaths.ForBanc(bank).Scene).ToArray();
            _added = applied.Added.Select(bank => MapPaths.ForBanc(bank).Scene).ToArray();
            _steps = ProjectEmitter.GenerateSteps().GetEnumerator();
        }
        catch (Exception ex)
        {
            _steps = null;
            _journal?.Rollback();
            _journal = null;
            Say(ex.Message);
            Plan();
            return;
        }
        _cancelling = false;
        Running(true);
        Say($"Adding {_added.Count} map version{(_added.Count == 1 ? "" : "s")}. The editor waits while each map is written.");
        SetProcess(true);
    }

    IReadOnlyList<string> _added = [];

    void Running(bool running)
    {
        if (_cancel is null || _progress is null || _list is null) return;
        _cancel.Visible = running;
        _cancel.Disabled = false;
        _progress.Visible = running;
        _progress.Indeterminate = running;
        if (_add is not null) _add.Disabled = true;
        NewMapReady();
    }

    void Cancel()
    {
        if (_steps is null || _cancelling) return;
        _cancelling = true;
        if (_cancel is not null) _cancel.Disabled = true;
        Say("Cancelling. The map being written finishes first, then what was written is removed.");
    }

    public override void _Process(double delta)
    {
        if (_steps is not null)
        {
            if (_cancelling) { Undo("Cancelled."); return; }
            try
            {
                bool more;
                // What the author saves between two steps is not the build's to undo.
                using (RunJournal.Step(ProjectDir)) more = _steps.MoveNext();
                if (more)
                {
                    var step = _steps.Current;
                    if (_progress is not null)
                    {
                        _progress.Indeterminate = step.Total <= 0;
                        _progress.Value = step.Total <= 0 ? 0 : 100.0 * step.Done / step.Total;
                    }
                    if (!_cancelling) Say($"{step.Message} ({Math.Min(step.Done + 1, step.Total)} of {step.Total})");
                }
                else Finish();
            }
            catch (Exception ex)
            {
                GD.PushError(ex.ToString());
                Undo($"Adding maps failed, so the project was put back as it was. {ex.Message}");
            }
            return;
        }
        if (_opening is not null && !EditorInterface.Singleton.GetResourceFilesystem().IsScanning())
        {
            string scene = _opening;
            _opening = null;
            SetProcess(false);
            Maps?.Reload();
            Maps?.OpenScene(scene);
            Plan();
        }
    }

    void Finish()
    {
        _steps?.Dispose();
        _steps = null;
        _journal?.Commit();
        _journal = null;
        var editor = EditorInterface.Singleton;
        // A scan under way writes the same file when it ends.
        if (!editor.GetResourceFilesystem().IsScanning()) EditorScanCache.Note(ProjectDir, text => GD.Print(text));
        editor.GetResourceFilesystem().Scan();
        // A scene written again that is open would otherwise go on showing the old one.
        var open = editor.GetOpenScenes();
        foreach (string scene in _replaced)
            if (open.Contains(scene)) editor.ReloadSceneFromPath(scene);
        string first = _added.FirstOrDefault() ?? "";
        Running(false);
        // The maps are held now, so they leave the list.
        Load();
        _opening = first.Length > 0 ? first : null;
        if (_opening is null) SetProcess(false);
        Say($"Added {_added.Count} map version{(_added.Count == 1 ? "" : "s")}. "
            + (first.Length > 0 ? "Opening the first one." : ""));
    }

    /// <summary>Puts the project back as it was, and says why.</summary>
    void Undo(string why)
    {
        _steps?.Dispose();
        _steps = null;
        var left = _journal is null ? [] : MapAdding.Undo(ProjectDir, _journal);
        _journal = null;
        _cancelling = false;
        Running(false);
        SetProcess(false);
        if (IsInsideTree()) EditorInterface.Singleton.GetResourceFilesystem().Scan();
        Load();
        Say(left.Count > 0
            ? $"{why} {left.Count} files could not be put back; copies are under {Backups.Folder}. See the Output panel."
            : $"{why} The project is as it was, with what you saved meanwhile.");
        foreach (string item in left) GD.PushWarning($"Could not undo {item}");
    }

    void Say(string text)
    {
        if (_status is null) return;
        _status.Text = text;
        _status.Visible = text.Length > 0;
    }
}
