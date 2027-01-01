using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Forge's docks and the Forge tab. The dock made here reads <c>.ocarina/project.json</c>, and its Reimport runs the
/// same writer as the CLI.
/// </summary>
[Tool]
public partial class OcarinaPlugin : EditorPlugin
{
    /// <summary>The mod is about to be exported: what another of the plugins makes of the project's files has to be up to date.</summary>
    internal static event Action? Exporting;

    /// <summary>In a list of Godot's, which a rebuild of the scripts keeps.</summary>
    Godot.Collections.Array<EditorDock> _docks = [];
    ActorInspector? _inspector;
    ActorSoundInspector? _actorSounds;
    MapOpenDock? _maps;
    MapAddDock? _add;
    ProjectImport? _import;
    ForgeWorkspace? _forge;
    /// <summary>Whether the Forge tab is the one shown.</summary>
    bool _shown;

    MainTabs? _tabs;

    public override void _EnterTree() => Start(rebuilt: false);

    /// <summary>Puts up all of Forge, at the editor's start and after a build (<see cref="OnAfterDeserialize"/>).</summary>
    void Start(bool rebuilt)
    {
        // (so the next build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
        BuilderSetting.Declare();
        SceneChanged += ShowClips;
        Callable.From(() => ShowClips(EditorInterface.Singleton.GetEditedSceneRoot())).CallDeferred();
        AddChild(_import = new ProjectImport { Name = "ProjectImport" });
        var root = new VBoxContainer { Name = "OcarinaForge" };
        var path = new LineEdit { PlaceholderText = "Dump folder" };
        string projectDir = ProjectSettings.GlobalizePath("res://");
        ProjectRequest request;
        try
        {
            request = ManifestStore.LoadRequest(projectDir);
            path.Text = request.Dump;
        }
        catch (InvalidOperationException)
        {
            request = new ProjectRequest();
        }
        var button = new Button { Name = "Reimport", Text = "Reimport from dump" };
        var status = new Label { Name = "ToolStatus", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        bool reimporting = false;
        var replace = new ConfirmationDialog
        {
            Name = "ConfirmReimport", Title = "Reimport from dump", OkButtonText = "Reimport", DialogAutowrap = true,
        };
        root.AddChild(replace);
        replace.Confirmed += new NotKept(() =>
        {
            // So the copies of replaced scenes hold what the editor had not saved yet.
            EditorInterface.Singleton.SaveAllScenes();
            Reimport();
        }).Do;
        button.Pressed += new NotKept(() =>
        {
            if (reimporting) { _import?.Cancel(); return; }
            // Maps an older Forge wrote, or whose game files differ, are written again without the author's changes.
            var warnings = WrittenScenes.Warnings(projectDir, WrittenScenes.Outdated(projectDir),
                EditorInterface.Singleton.GetUnsavedScenes());
            if (warnings.Count == 0) { Reimport(); return; }
            replace.DialogText = string.Join("\n\n", warnings);
            replace.PopupCentered(new Vector2I(520, 0));
        }).Do;
        void Reimport()
        {
            if (_import is null) return;
            if (_maps?.Busy == true) { status.Text = MapOpenDock.Wait; return; }
            if (Importing()) { status.Text = MapAddDock.Wait; return; }
            string dump = path.Text.Trim();
            var again = WrittenScenes.Outdated(projectDir);
            reimporting = true;
            button.Text = "Cancel the import";
            _import.Start("Importing.", () =>
            {
                // Other docks write the same file, so it is read again before it is changed.
                var held = ManifestStore.LoadRequest(projectDir);
                held.Dump = dump;
                ManifestStore.SaveRequest(projectDir, held);
                return new BuildPlan(BuildKind.Rebuild, null, [], []);
            }, again, text => status.Text = text, (outcome, done) =>
            {
                reimporting = false;
                button.Text = "Reimport from dump";
                status.Text = done ? "Import finished. New files are in FileSystem." + outcome : outcome;
            }, full: true);
        }
        root.AddChild(new Label { Text = "Import from the dump" });
        root.AddChild(path);
        root.AddChild(button);
        var text = new Button { Text = "Import game text", Disabled = request.ModelsOnly };
        text.Pressed += new NotKept(() =>
        {
            if (Importing()) { status.Text = MapAddDock.Wait; return; }
            status.Text = ProjectEmitter.ImportText() == 0
                ? "Game text is in res://locale."
                : "Text import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }).Do;
        root.AddChild(text);
        var events = new Button { Text = "Import event flows", Disabled = request.ModelsOnly };
        events.Pressed += new NotKept(() =>
        {
            if (Importing()) { status.Text = MapAddDock.Wait; return; }
            status.Text = ProjectEmitter.ImportEvents() == 0
                ? "Event scripts are in res://events. Build the project to compile them."
                : "Event import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }).Do;
        root.AddChild(events);
        var mapTools = new MapEditDock { UndoRedo = GetUndoRedo() };
        if (!request.ModelsOnly) root.AddChild(mapTools);
        else mapTools.QueueFree();
        AddExport(root, request.ModelsOnly);
        if (!request.ModelsOnly) AddModFiles(root, status, projectDir);
        var hide = new CheckBox
        {
            Text = "Hide Script, Game and Asset Store", ButtonPressed = EditorFeatures.IsWanted(),
            TooltipText = "Tabs of Godot that Longshot's game cannot take part in: GDScript and C# never run in it, "
                + "the Game view runs the project in Godot, not the game, and the Asset Store's content is not made for it. "
                + "Uses an editor feature profile, and puts yours back when the project closes.",
        };
        hide.Toggled += new NotKept<bool>(on => status.Text = EditorFeatures.Set(on)).Do;
        root.AddChild(hide);
        root.AddChild(status);
        // (a build leaves what is hidden as it is)
        if (!rebuilt) Callable.From(() => { if (EditorFeatures.Apply() is { Length: > 0 } note) status.Text = note; }).CallDeferred();
        AddDock("OcarinaForge", "Tools", EditorDock.DockSlot.RightUl, DockScroll.Around(root));
        if (!request.ModelsOnly)
        {
            // Beside FileSystem: that is the mod, this is the game.
            _library = GameLibraryDock.Make(GetUndoRedo(), _import);
            (_maps, _add) = (_library.Maps, _library.Add);
            ShowOnce(AddDock(LibraryTitle, "MeshLibrary", EditorDock.DockSlot.LeftBr, _library));
            AddDock(FlagsTitle, "bool", EditorDock.DockSlot.RightUl, DockScroll.Around(_flags = new FlagDock { Name = "Flags" }));
            if (rebuilt)
            {
                _library.Hold(_libraryHeld);
                _flags.Hold(_flagsHeld);
            }
            // (the one added last is shown first)
            AddInspectorPlugin(_actorSounds = new ActorSoundInspector { UndoRedo = GetUndoRedo() });
            AddInspectorPlugin(_inspector = new ActorInspector { UndoRedo = GetUndoRedo() });
            // The Forge tab beside 2D, 3D and Script.
            _forge = new ForgeWorkspace { Visible = false };
            EditorInterface.Singleton.GetEditorMainScreen().AddChild(_forge);
            StartFiles(projectDir);
            StartMaps();
            StartScreens();
            StartGear();
            StartExport(projectDir);
            Callable.From(EnableCharacterTab).CallDeferred();
            Callable.From(EnableCutscenesTab).CallDeferred();
            AddChild(_tabs = new MainTabs { Name = "MainTabs" });
            // (later: the other plugins' tabs come after this one's)
            Callable.From(() => { if (IsInstanceValid(_tabs)) _tabs!.Start(); }).CallDeferred();
        }
    }

    /// <summary>
    /// Adds a dock, which Godot lists under Editor > Editor Docks. The editor keeps where a user moves it by its title, which
    /// for the docks an earlier Forge had too is the name it kept them by.
    /// </summary>
    EditorDock AddDock(string title, string icon, EditorDock.DockSlot slot, Control content)
    {
        // (after a build it is still there, where the author put it, and empty)
        if (_docks.FirstOrDefault(kept => IsInstanceValid(kept) && kept.Title == title) is { } there)
        {
            there.AddChild(content);
            return there;
        }
        var dock = new EditorDock { Name = title, Title = title, LayoutKey = title, IconName = icon, DefaultSlot = slot };
        dock.AddChild(content);
        AddDock(dock);
        _docks.Add(dock);
        return dock;
    }

    /// <summary>
    /// Brings a dock to the front the first time this project is opened with it: its tab may not fit beside the others,
    /// and nobody looks for what is not seen. From then on the editor's layout decides.
    /// </summary>
    async void ShowOnce(EditorDock dock)
    {
        const string section = "ocarina_forge";
        string key = $"shown {dock.Title}";
        if ((bool)EditorInterface.Singleton.GetEditorSettings().GetProjectMetadata(section, key, false)) return;
        // The editor puts its docks as they were once it has read the project.
        var tree = GetTree();
        do for (int frame = 0; frame < 10; frame++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        while (EditorInterface.Singleton.GetResourceFilesystem().IsScanning());
        if (!IsInstanceValid(dock) || !dock.IsInsideTree()) return;
        dock.MakeVisible();
        EditorInterface.Singleton.GetEditorSettings().SetProjectMetadata(section, key, true);
    }

    /// <summary>A model's scene, as its tab comes to the front: the Animation panel lists the game's clips.</summary>
    static void ShowClips(Node? root) => GameClips.Show(root);

    /// <summary>The Character tab is a plugin of its own, as a plugin has one main screen. A project made before it lacks the switch, which a refresh of the add-on leaves alone.</summary>
    static void EnableCharacterTab() => EnableTab("ocarina_forge_characters");

    /// <summary>So is the Cutscenes tab.</summary>
    static void EnableCutscenesTab() => EnableTab("ocarina_forge_cutscenes");

    static void EnableTab(string name)
    {
        var editor = EditorInterface.Singleton;
        if (Godot.FileAccess.FileExists($"res://addons/{name}/plugin.cfg") && !editor.IsPluginEnabled(name))
            editor.SetPluginEnabled(name, true);
    }

    /// <summary>
    /// The editor asks this as it adds the plugin, before <see cref="_EnterTree"/> runs, so the answer cannot depend on
    /// what that built. A project with no game data has no conversations to show.
    /// </summary>
    public override bool _HasMainScreen() => PluginParts.HasMaps();

    public override string _GetPluginName() => ModFiles.ForgeTab;

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("Edit", "EditorIcons");

    public override void _MakeVisible(bool visible)
    {
        _shown = visible;
        if (_forge is null) return;
        if (!visible) _forge.Write();
        _forge.Visible = visible;
        if (visible) _forge.Shown();
    }

    /// <summary>Called as the editor saves: what is typed in the Forge tab and not yet written goes to disk.</summary>
    public override void _SaveExternalData() => _forge?.Write();

    /// <summary>Asked before the editor closes: what the Forge tab could not write.</summary>
    public override string _GetUnsavedStatus(string forScene) =>
        forScene.Length == 0 && _forge?.NotWritten() is { Length: > 0 } files ? $"Forge could not write {files}. Close anyway?" : "";

    /// <summary>The layout section that keeps the maps the editor had open, for Forge to reopen.</summary>
    const string LayoutSection = "OcarinaForge", OpenMaps = "open_maps", CurrentScene = "current_scene";

    static bool Headless => DisplayServer.GetName() == "headless";

    /// <summary>
    /// A double-click or Enter on a map in the FileSystem dock opens it as Open map does, reading ahead, instead of
    /// the editor's own reading one file after another. The editor has no hook before it loads a scene (Godot 4.7.2),
    /// but a plugin sees input before the dock: the event is taken here and the dock never gets it.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (_maps is null) return;
        string? scene = @event switch
        {
            InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true } mouse =>
                FileUnder(mouse.Position),
            _ when @event.IsActionPressed("ui_accept", allowEcho: false) => FileFocused(),
            _ => null,
        };
        if (scene is null || ProjectMap.Of(scene) is null || !Godot.FileAccess.FileExists(scene)) return;
        GetViewport().SetInputAsHandled();
        _maps.OpenScene(scene);
    }

    /// <summary>The file of the FileSystem dock's tree or list under a point of the editor's window.</summary>
    static string? FileUnder(Vector2 at)
    {
        var dock = EditorInterface.Singleton.GetFileSystemDock();
        if (dock is null || !dock.IsVisibleInTree()) return null;
        foreach (var control in Lists(dock))
        {
            if (!control.IsVisibleInTree() || !control.GetGlobalRect().HasPoint(at)) continue;
            var local = control.GetGlobalTransformWithCanvas().AffineInverse() * at;
            if (control is Tree tree) return tree.GetItemAtPosition(local)?.GetMetadata(0).AsString();
            if (control is ItemList list && list.GetItemAtPosition(local, exact: true) is var index and >= 0)
                return list.GetItemMetadata(index).AsString();
        }
        return null;
    }

    /// <summary>The one file chosen in the FileSystem dock's tree or list, when it has the keyboard.</summary>
    string? FileFocused()
    {
        var dock = EditorInterface.Singleton.GetFileSystemDock();
        var focus = GetViewport().GuiGetFocusOwner();
        if (dock is null || focus is null || !dock.IsAncestorOf(focus)) return null;
        return focus switch
        {
            Tree tree => tree.GetSelected()?.GetMetadata(0).AsString(),
            ItemList list when list.GetSelectedItems() is { Length: 1 } chosen =>
                list.GetItemMetadata(chosen[0]).AsString(),
            _ => null,
        };
    }

    static IEnumerable<Control> Lists(Node node)
    {
        foreach (var child in node.GetChildren(includeInternal: true))
        {
            if (child is Tree or ItemList) yield return (Control)child;
            foreach (var inner in Lists(child)) yield return inner;
        }
    }

    /// <summary>
    /// As the editor saves its layout, which it does after writing its open scenes into it, the maps are taken out of
    /// its list and kept in Forge's own, so that the next start opens them by reading ahead and not one file at a
    /// time. A headless editor is left alone: it reads the usual way, and it has no one waiting.
    /// </summary>
    public override void _GetWindowLayout(ConfigFile configuration)
    {
        if (Headless || _maps is null) return;
        var open = configuration.GetValue("EditorNode", "open_scenes", new string[0]).AsStringArray();
        string current = configuration.GetValue("EditorNode", "current_scene", "").AsString();
        var (others, maps) = ProjectMap.SplitOpen(open);
        // Maps still waiting to be reopened at this start stay listed.
        maps = [.. maps.Concat(_maps.Waiting.Where(scene => !maps.Contains(scene)))];
        if (maps.Length == 0)
        {
            // None open: an earlier list would bring back maps since closed.
            if (configuration.HasSection(LayoutSection)) configuration.EraseSection(LayoutSection);
            return;
        }
        configuration.SetValue("EditorNode", "open_scenes", others);
        if (ProjectMap.Of(current) is not null) configuration.SetValue("EditorNode", "current_scene", others.FirstOrDefault() ?? "");
        configuration.SetValue(LayoutSection, OpenMaps, maps);
        configuration.SetValue(LayoutSection, CurrentScene, current);
    }

    /// <summary>At the editor's start, after it reopened its own scenes: the maps it had open, read ahead one by one.</summary>
    public override void _SetWindowLayout(ConfigFile configuration)
    {
        if (Headless || _maps is null || !configuration.HasSectionKey(LayoutSection, OpenMaps)) return;
        var maps = configuration.GetValue(LayoutSection, OpenMaps).AsStringArray()
            .Where(scene => ProjectMap.Of(scene) is not null && Godot.FileAccess.FileExists(scene)).ToArray();
        string current = configuration.GetValue(LayoutSection, CurrentScene, "").AsString();
        _maps.OpenInTurn(maps, current);
    }

    /// <summary>The project's own mod files: the folder of them, and copies of the game's data files to edit.</summary>
    static void AddModFiles(VBoxContainer root, Label status, string projectDir)
    {
        var folder = new Button { Text = "Open mod files folder" };
        folder.Pressed += () =>
        {
            ModOverlay.Create(projectDir);
            OS.ShellOpen(ModOverlay.Path(projectDir));
            status.Text = "What you put in the mod folder goes into the exported mod. README.md there says where.";
        };
        var file = new LineEdit
        {
            PlaceholderText = "Game file, or an actor's name",
            TooltipText = "A data file of the game by its path, such as RSDB/ActorInfo.Product.111.rstbl.byml.zs.",
        };
        var edit = new Button { Text = "Edit a game file" };
        edit.Pressed += () => status.Text = EditData(projectDir, file.Text.Trim());
        root.AddChild(folder);
        root.AddChild(file);
        root.AddChild(edit);
    }

    /// <summary>Copies a data file into the mod folder as JSON, or lists an actor's.</summary>
    internal static string EditData(string projectDir, string path)
    {
        try
        {
            if (path.Length == 0) return "Enter a game file's path, or an actor's name to see its files.";
            var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
            var inside = DataEdits.ActorFiles(dump, path);
            if (inside.Count > 0)
            {
                GD.Print($"{path} has these data files:\n{string.Join('\n', inside)}");
                return $"{path} has {inside.Count} data files, listed in the Output panel. Enter one of those paths.";
            }
            ModOverlay.Create(projectDir);
            string written = DataEdits.Create(dump, ModOverlay.Path(projectDir), path);
            return $"Edit the values under \"data\" in {written}, then export the mod.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException)
        {
            return ex.Message;
        }
    }

    /// <summary>Whether maps are being added or the project is imported again, which writes what other actions read.</summary>
    bool Importing() => _import?.Busy == true || _add?.Busy == true;

    public override void _ExitTree()
    {
        // (not put up again since a build that has just ended)
        if (!_rebuilt) Stop(rebuild: false);
        foreach (var dock in _docks)
        {
            RemoveDock(dock);
            dock.QueueFree();
        }
        _docks.Clear();
        // C# lets go of what is no longer used on a thread of its own, whenever it likes. While Godot closes, that can
        // be after what it needs is gone, which crashes. Forge's other plugins have closed by now.
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>Takes all of it down.</summary>
    /// <param name="rebuild">For a build, after which it is put up again: the docks stay, empty.</param>
    void Stop(bool rebuild)
    {
        if (rebuild) (_libraryHeld, _flagsHeld) = (_library?.Held() ?? [], _flags?.Held() ?? []);
        // (first: what is typed is written while everything is there)
        _forge?.Close();
        PluginParts.Drop(_forge, rebuild);
        _forge = null;
        SceneChanged -= ShowClips;
        StopFiles(rebuild);
        StopScreens();
        StopGear();
        StopMaps();
        StopExport(rebuild);
        if (!rebuild) EditorFeatures.Release();
        _tabs?.Stop();
        PluginParts.Drop(_tabs, rebuild);
        _tabs = null;
        _maps?.Close();
        _maps = null;
        _import?.Close();
        PluginParts.Drop(_import, rebuild);
        (_import, _add) = (null, null);
        if (_inspector is not null) RemoveInspectorPlugin(_inspector);
        _inspector = null;
        if (_actorSounds is not null) RemoveInspectorPlugin(_actorSounds);
        _actorSounds = null;
        if (rebuild)
            foreach (var dock in _docks)
                foreach (var content in dock.GetChildren()) PluginParts.Drop(content, rebuild);
        _library = null;
        _flags = null;
    }
}
