using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library's "Add maps": lists the maps of the project's dump that the project does not hold, imports
/// the ones chosen into the open project, and opens the first. It runs the same writer the builder runs in a headless
/// Godot (<see cref="ProjectEmitter.Generate"/>), reusing the builder's plan (<see cref="MapAdding"/>) and its
/// undo (<see cref="RunJournal"/>), so Cancel puts the project back as it was. What the author saves meanwhile stays.
/// <para>
/// A Godot of its own does the import (<see cref="ProjectImport"/>), so the editor stays in use and Cancel takes effect
/// at once. The builder alone can compile the addon and take a <c>.nup</c> apart: see
/// docs/features/maps-open-and-add.md.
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

    /// <summary>What imports the maps, which Reimport from dump uses too.</summary>
    public ProjectImport? Import { get; set; }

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
    /// <summary>The scene on screen when the import began.</summary>
    string _shown = "";
    /// <summary>Waiting for the editor to scan the new files before it opens one.</summary>
    // (Empty too when there is none: that is how it comes back after the scripts are built.)
    string? _opening;
    /// <summary>What to say once it is open.</summary>
    string _added = "";
    /// <summary>Frames to wait before it opens.</summary>
    int _said;
    LineEdit? _newName;
    OptionButton? _newKind;
    OptionButton? _newFrom;
    Button? _make;
    Label? _newNote;

    public bool Busy => Import?.Busy == true || _opening is { Length: > 0 };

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
            TooltipText = "Imports the chosen maps into this project. A large map takes some minutes; you can go on "
                + "working meanwhile.",
        };
        _add.Pressed += Start;
        page.AddChild(_add);
        AddNewMap();
        AddOwnMaps();
        _cancel = new Button
        {
            Name = "Cancel", Text = "Cancel", Visible = false,
            TooltipText = "Stops and puts the project back as it was. What you saved meanwhile stays.",
        };
        _cancel.Pressed += () => Import?.Cancel();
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
            TooltipText = "Adds the new map to this project and imports it. Turn on Share New Maps in Project > Export before you "
                + "share a mod with it.",
        };
        _make.Pressed += MakeNewMap;
        page.AddChild(_make);
        _newNote = new Label
        {
            Name = "NewNote", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0),
            Text = "Turn on Share New Maps in Project > Export before you share a mod with a new map. Without it, the mod holds copies of the game's files.",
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
    Label? _ownDungeonNote;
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
        _ownDungeonNote = new Label { Name = "OwnDungeonNote", Text = NewMaps.OwnDungeonNote, AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
        page.AddChild(_ownDungeonNote);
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
        _ownDungeonNote!.Visible = false;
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
            // (its own first, as the one that is no other map's)
            foreach (string dungeon in info.Dungeons.OrderBy(item => item != NewMaps.OwnDungeon))
            {
                _dungeon.AddItem(NewMaps.DungeonWord(dungeon));
                _dungeon.SetItemMetadata(_dungeon.ItemCount - 1, dungeon);
            }
            _dungeon.Select(0);
            for (int i = 1; i < _dungeon.ItemCount; i++)
                if (_dungeon.GetItemMetadata(i).AsString() == entry.Dungeon) _dungeon.Select(i);
            _dungeon.Disabled = Busy;
            _ownDungeonNote!.Visible = entry.Dungeon == NewMaps.OwnDungeon;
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
                : entry.Dungeon == NewMaps.OwnDungeon ? $"{name} has a dungeon of its own: its keys and dungeon items count for it alone. Export again to put it in the mod."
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
        string from = _newFrom.GetItemMetadata(_newFrom.Selected).AsString(), label = _newName.Text;
        bool blank = _newKind.Selected == 1;
        string project = ProjectDir;
        Run($"Making {label.Trim()} from {from}.", [], () =>
        {
            var (_, bank) = NewMaps.Add(project, label, from, blank);
            return MapAdding.Apply(project, NewMaps.Open(ManifestStore.LoadRequest(project)), [bank], replaceExisting: false);
        });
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
        if (Busy) { Say(Wait); return; }
        if (Maps?.Busy == true) { Say(MapOpenDock.Wait); return; }
        Plan();
        if (_plan is not { Kind: BuildKind.AddMaps } plan || _dump is null || _add is null) return;
        var banks = Selected();
        string project = ProjectDir;
        var dump = _dump;
        bool replace = _replace?.ButtonPressed == true;
        // Replaced scenes are written over what the editor may hold.
        if (plan.Replaced.Count > 0) EditorInterface.Singleton.SaveAllScenes();
        string about = $"Adding {plan.Added.Count} map version{(plan.Added.Count == 1 ? "" : "s")}.";
        Run(about, plan.Replaced.Select(MapPaths.ForBanc), () => MapAdding.Apply(project, dump, banks, replace));
    }

    /// <summary>Changes the project's request and has the maps in it imported.</summary>
    void Run(string about, IEnumerable<MapPaths> again, Func<BuildPlan> change)
    {
        if (Import is null) return;
        _shown = Shown();
        BuildPlan? plan = null;
        Import.Start(about, () => plan = change(), again, Follow, (outcome, done) =>
        {
            Running(false);
            // The maps are held now, so they leave the list; or they are offered again.
            Load();
            if (done && plan is not null) Finish(plan, outcome);
            else Say(outcome);
        });
        Running(true);
    }

    static string Shown() => EditorInterface.Singleton.GetEditedSceneRoot()?.SceneFilePath ?? "";

    /// <summary>Shows where the import is, which tells it for every frame.</summary>
    void Follow(string message)
    {
        if (Import is null || _cancel is null || _progress is null) return;
        _cancel.Disabled = !Import.CanCancel;
        _progress.Indeterminate = Import.Progress is null;
        if (Import.Progress is { } part) _progress.Value = 100.0 * part;
        if (_status?.Text != message) Say(message);
    }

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

    public override void _Process(double delta)
    {
        // The text that says so is drawn first, as the editor stops while a map opens.
        if (_opening is { Length: > 0 } && _said-- <= 0 && !EditorInterface.Singleton.GetResourceFilesystem().IsScanning())
        {
            string scene = _opening;
            _opening = null;
            SetProcess(false);
            Maps?.Reload();
            Maps?.OpenScene(scene);
            Plan();
            Say(_added);
        }
    }

    void Finish(BuildPlan plan, string note)
    {
        // Whoever went on working is not taken to another map.
        bool worked = Shown() != _shown || EditorInterface.Singleton.GetUnsavedScenes().Length > 0;
        if (plan.Added.Count > 0 && !worked)
        {
            _opening = MapPaths.ForBanc(plan.Added[0]).Scene;
            _said = 2;
            SetProcess(true);
        }
        else
        {
            Maps?.Reload();
        }
        Plan();
        string added = $"Added {plan.Added.Count} map version{(plan.Added.Count == 1 ? "" : "s")}.";
        _added = added + note;
        Say($"{added} {(_opening is not null ? "Opening the first one, which stops the editor for a moment." : "Open them from the list above.")}{note}");
    }

    void Say(string text)
    {
        if (_status is null) return;
        _status.Text = text;
        _status.Visible = text.Length > 0;
    }
}
