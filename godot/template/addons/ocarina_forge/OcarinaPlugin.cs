using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Editor dock. Reimport reads <c>.ocarina/project.json</c> and runs the same writer as the CLI.</summary>
[Tool]
public partial class OcarinaPlugin : EditorPlugin
{
    Control? _dock;
    Control? _library;
    Control? _prefabs;
    Control? _flags;
    Control? _talk;
    MapOpenDock? _maps;
    MapAddDock? _add;
    DialogWorkspace? _dialog;
    /// <summary>The Dialog tab's Game texts page, shown in the Dialog page's place.</summary>
    TextsWorkspace? _texts;
    bool _onTexts;

    public override void _EnterTree()
    {
        // (so a build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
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
        var button = new Button { Text = "Reimport from dump" };
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        button.Pressed += () =>
        {
            if (_maps?.Busy == true) { status.Text = MapOpenDock.Wait; return; }
            if (_add?.Busy == true) { status.Text = MapAddDock.Wait; return; }
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.Dump = path.Text.Trim();
            ManifestStore.SaveRequest(projectDir, request);
            status.Text = "Importing. Watch the Output panel. The editor waits until it finishes.";
            int code = ProjectEmitter.Generate(full: true);
            status.Text = code == 0
                ? "Import finished. New files are in FileSystem."
                : "Import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(new Label { Text = "Ocarina Forge" });
        if (!request.ModelsOnly)
        {
            root.AddChild(_maps = new MapOpenDock { Name = "OpenMap" });
            root.AddChild(_add = new MapAddDock { Name = "AddMaps", Maps = _maps });
        }
        root.AddChild(path);
        root.AddChild(button);
        var text = new Button { Text = "Import game text", Disabled = request.ModelsOnly };
        text.Pressed += () =>
        {
            status.Text = ProjectEmitter.ImportText() == 0
                ? "Game text is in res://locale."
                : "Text import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(text);
        var events = new Button { Text = "Import event flows", Disabled = request.ModelsOnly };
        events.Pressed += () =>
        {
            status.Text = ProjectEmitter.ImportEvents() == 0
                ? "Event scripts are in res://events. Build the project to compile them."
                : "Event import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(events);
        var modId = new LineEdit
        {
            PlaceholderText = "Mod ID (owner/name)",
            Text = LongshotPackage.DefaultId(projectDir),
        };
        var export = new Button { Text = "Export Longshot Mod…", Disabled = request.ModelsOnly };
        var dialog = new EditorFileDialog
        {
            Title = "Choose Longshot's mods folder (newer builds: the profile's)",
            Access = EditorFileDialog.AccessEnum.Filesystem,
            FileMode = EditorFileDialog.FileModeEnum.OpenDir,
        };
        export.Pressed += () =>
        {
            // Exporting changes how scenes load, which must not happen while loading threads are at work.
            if (_maps?.Busy == true) { status.Text = MapOpenDock.Wait; return; }
            if (_add?.Busy == true) { status.Text = MapAddDock.Wait; return; }
            string id = modId.Text.Trim();
            if (!LongshotPackage.ValidId(id))
            {
                status.Text = "Enter a mod ID such as local/my-map-mod.";
                return;
            }
            dialog.CurrentDir = Directory.Exists(request.ModsFolder) ? request.ModsFolder
                : LongshotPackage.FindModsFolder(path.Text.Trim()) ?? projectDir;
            dialog.PopupCenteredRatio(0.65f);
        };
        dialog.DirSelected += output =>
        {
            try
            {
                EditorInterface.Singleton.SaveAllScenes();
                var result = LongshotExport.Export(projectDir, output, modId.Text.Trim());
                foreach (string warning in result.Warnings) GD.PushWarning(warning);
                bool wrote = result.Wrote;
                status.Text = wrote
                    ? $"Exported {result.Changes} map changes across {result.Banks} banks, "
                        + $"{result.TextLines} text lines in {result.Languages} languages, and {result.ModFiles} "
                        + $"files from the mod folder.\n{result.Output}\nTurn the mod on in Longshot if it is off."
                    : "No changes to export.";
                if (wrote)
                {
                    request = ManifestStore.LoadRequest(projectDir);
                    request.ModsFolder = output;
                    ManifestStore.SaveRequest(projectDir, request);
                }
                if (!wrote && Directory.Exists(result.Output))
                    status.Text += $"\nThe mod folder was left as it is: {result.Output}";
                if (result.Warnings.Count > 0) status.Text += "\nSee the Output panel for export warnings.";
            }
            catch (Exception ex)
            {
                status.Text = $"Export failed. {ex.Message}";
                GD.PushError(ex.ToString());
            }
        };
        var remove = new CheckBox
        {
            Text = "Remove deleted actors",
            TooltipText = "An actor deleted from a map is taken out of the game by the mod.",
            ButtonPressed = request.RemoveActors,
            Disabled = request.ModelsOnly,
        };
        remove.Toggled += on =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.RemoveActors = on;
            ManifestStore.SaveRequest(projectDir, request);
        };
        var collision = new CheckBox
        {
            Text = "Move baked collision",
            TooltipText = "A moved actor takes along the collision built into its map. The mod then holds a changed "
                + "copy of that map file, made from your game, so do not share it.",
            ButtonPressed = request.MoveCollision,
            Disabled = request.ModelsOnly,
        };
        collision.Toggled += on =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.MoveCollision = on;
            ManifestStore.SaveRequest(projectDir, request);
        };
        var copies = new CheckBox
        {
            Text = "Copy baked collision",
            TooltipText = "A copied or newly placed actor gets collision built into its map, like the actor it "
                + "copies or the game's own placement of it, from another map if need be. The mod then holds a changed "
                + "copy of that map file, made from your game, so do not share it.",
            ButtonPressed = request.CopyCollision,
            Disabled = request.ModelsOnly,
        };
        copies.Toggled += on =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.CopyCollision = on;
            ManifestStore.SaveRequest(projectDir, request);
        };
        var gameFiles = new CheckBox
        {
            Text = "Use game files where patches cannot",
            TooltipText = "For a change Longshot has no patch for, the mod holds a changed copy of the game's file, "
                + "made from your game, so do not share such a mod. The export names each one.",
            ButtonPressed = request.RomFsFiles,
            Disabled = request.ModelsOnly,
        };
        gameFiles.Toggled += on =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.RomFsFiles = on;
            ManifestStore.SaveRequest(projectDir, request);
        };
        var share = new CheckBox
        {
            Text = "Share new maps",
            TooltipText = "New maps hold none of the game's files they can do without: Longshot copies them from each "
                + "player's own game. Needs Longshot nightly-1427 (2026-12-10) or later. The export names what is still "
                + "a copy of a game file.",
            ButtonPressed = request.ShareNewMaps,
            Disabled = request.ModelsOnly,
        };
        share.Toggled += on =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.ShareNewMaps = on;
            ManifestStore.SaveRequest(projectDir, request);
        };
        var mapTools = new MapEditDock { UndoRedo = GetUndoRedo() };
        if (!request.ModelsOnly) root.AddChild(mapTools);
        else mapTools.QueueFree();
        root.AddChild(remove);
        root.AddChild(collision);
        root.AddChild(copies);
        root.AddChild(gameFiles);
        root.AddChild(share);
        if (!request.ModelsOnly) AddModFiles(root, status, projectDir);
        root.AddChild(new Label { Text = "Longshot mod ID" });
        root.AddChild(modId);
        root.AddChild(export);
        root.AddChild(dialog);
        var hide = new CheckBox
        {
            Text = "Hide Script, Game and Asset Store", ButtonPressed = EditorFeatures.IsWanted(),
            TooltipText = "Tabs of Godot that Longshot's game cannot take part in: GDScript and C# never run in it, "
                + "the Game view runs the project in Godot, not the game, and the Asset Store's content is not made for it. "
                + "Uses an editor feature profile, and puts yours back when the project closes.",
        };
        hide.Toggled += on => status.Text = EditorFeatures.Set(on);
        root.AddChild(hide);
        root.AddChild(status);
        _dock = DockScroll.Around(root);
        Callable.From(() => { if (EditorFeatures.Apply() is { Length: > 0 } note) status.Text = note; }).CallDeferred();
#pragma warning disable CS0618 // Godot 4.7 prefers EditorDock. This dock still opens on the right.
        AddControlToDock(DockSlot.RightUl, _dock);
        if (!request.ModelsOnly)
        {
            _library = DockScroll.Around(new AssetLibraryDock { UndoRedo = GetUndoRedo() });
            AddControlToDock(DockSlot.RightUl, _library);
            _prefabs = DockScroll.Around(new PrefabDock { UndoRedo = GetUndoRedo() });
            AddControlToDock(DockSlot.RightUl, _prefabs);
            _flags = DockScroll.Around(new FlagDock { Name = "Flags", UndoRedo = GetUndoRedo() });
            AddControlToDock(DockSlot.RightUl, _flags);
            _talk = new ConversationDock { Name = "Talk" };
            AddControlToDock(DockSlot.RightUl, _talk);
            // The Dialog tab beside 2D, 3D and Script.
            _dialog = new DialogWorkspace { Visible = false };
            EditorInterface.Singleton.GetEditorMainScreen().AddChild(_dialog);
            // Its Game texts page is a second control of the same tab: another tab button would not fit a small window.
            _texts = new TextsWorkspace { Name = "TextsWorkspace", Visible = false };
            EditorInterface.Singleton.GetEditorMainScreen().AddChild(_texts);
            _dialog.ToTexts += () => ShowPage(texts: true);
            _texts.Back += () => ShowPage(texts: false);
            // The Scripts tab is a plugin of its own. A project made before it has the files after a refresh but not the
            // switch, which project.godot keeps and a refresh does not replace.
            Callable.From(EnableScriptsTab).CallDeferred();
            Callable.From(EnableCharacterTab).CallDeferred();
        }
#pragma warning restore CS0618
    }

    static void EnableScriptsTab() => EnableTab("ocarina_forge_scripts");

    /// <summary>The Character tab is a plugin of its own too, and a project made before it lacks the switch.</summary>
    static void EnableCharacterTab() => EnableTab("ocarina_forge_characters");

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
    public override bool _HasMainScreen()
    {
        try
        {
            return !ManifestStore.LoadRequest(ProjectSettings.GlobalizePath("res://")).ModelsOnly;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public override string _GetPluginName() => "Dialog";

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("RichTextLabel", "EditorIcons");

    public override void _MakeVisible(bool visible)
    {
        if (_dialog is null) return;
        if (!visible)
        {
            _texts?.Flush();
            _dialog.Visible = false;
            if (_texts is not null) _texts.Visible = false;
            return;
        }
        ShowPage(_onTexts);
    }

    /// <summary>Shows the Dialog tab's conversations or its Game texts page.</summary>
    void ShowPage(bool texts)
    {
        if (_dialog is null) return;
        _onTexts = texts && _texts is not null;
        if (!_onTexts) _texts?.Flush();
        _dialog.Visible = !_onTexts;
        if (_texts is not null) _texts.Visible = _onTexts;
        if (_onTexts) _texts!.Shown();
        else _dialog.Shown();
    }

    /// <summary>Called as the editor saves: what is typed on the Game texts page and not yet written goes to disk.</summary>
    public override void _SaveExternalData() => _texts?.Flush();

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

    public override void _ExitTree()
    {
        EditorFeatures.Release();
        _maps?.Close();
        _maps = null;
        _add?.Close();
        _add = null;
#pragma warning disable CS0618
        if (_dock is not null) RemoveControlFromDocks(_dock);
        if (_library is not null) RemoveControlFromDocks(_library);
        if (_prefabs is not null) RemoveControlFromDocks(_prefabs);
        if (_flags is not null) RemoveControlFromDocks(_flags);
        if (_talk is not null) RemoveControlFromDocks(_talk);
#pragma warning restore CS0618
        _dock?.QueueFree();
        _dock = null;
        _library?.QueueFree();
        _library = null;
        _prefabs?.QueueFree();
        _prefabs = null;
        _flags?.QueueFree();
        _flags = null;
        _talk?.QueueFree();
        _talk = null;
        _texts?.Flush();
        _texts?.QueueFree();
        _texts = null;
        _dialog?.QueueFree();
        _dialog = null;
    }
}
