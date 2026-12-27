using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The author's mod in Godot's FileSystem dock. Godot asks the plugins which of them opens a file: conversations and the
/// game's texts open the Dialog tab, flags and buildings their dock, an own actor its scene. (Scripts, characters and cutscenes are asked of the
/// plugins that have those tabs.)
/// </summary>
public partial class OcarinaPlugin
{
    const string FlagsTitle = "Flags", LibraryTitle = "Game Library";

    GameLibraryDock? _library;
    FlagDock? _flags;
    ModFileInspector? _files;
    ModFileWatch? _watch;
    ModFileMoves? _moves;
    ModFileMenu? _create;
    OwnActorFiles? _actors;

    /// <summary>The main screen now and the one before it, and the frame it changed in. Godot starts with 3D and does not say so.</summary>
    string _screen = "3D", _screenBefore = "3D";
    ulong _screenFrame;

    void StartFiles(string projectDir)
    {
        // An earlier Forge hides the folder again when it opens the project.
        ModFiles.Show(projectDir);
        AddInspectorPlugin(_files = new ModFileInspector { UndoRedo = GetUndoRedo() });
        AddChild(_watch = new ModFileWatch { Name = "ModFileWatch" });
        AddChild(_moves = new ModFileMoves { Name = "ModFileMoves" });
        AddChild(_actors = new OwnActorFiles { Name = "OwnActorFiles" });
        AddContextMenuPlugin(EditorContextMenuPlugin.ContextMenuSlot.FilesystemCreate, _create = new ModFileMenu());
        MainScreenChanged += Screen;
    }

    void StopFiles()
    {
        if (_files is null) return;
        MainScreenChanged -= Screen;
        RemoveInspectorPlugin(_files);
        _files = null;
        _watch?.QueueFree();
        _moves?.QueueFree();
        _actors?.QueueFree();
        (_watch, _moves, _actors) = (null, null, null);
        if (_create is not null) RemoveContextMenuPlugin(_create);
        _create = null;
    }

    void Screen(string name) => (_screenBefore, _screen, _screenFrame) = (_screen, name, Engine.GetProcessFrames());

    public override bool _Handles(GodotObject? @object) => _dialog is not null
        && ModFileInspector.FileOf(@object)?.Kind is ModFileKind.Conversation or ModFileKind.Talk or ModFileKind.Texts or ModFileKind.Flags or ModFileKind.Prefab
            or ModFileKind.Actor or ModFileKind.Item or ModFileKind.Quest or ModFileKind.Shop;

    public override void _Edit(GodotObject? @object)
    {
        if (ModFileInspector.FileOf(@object) is not { } file) return;
        // Godot has brought up this plugin's tab for it. A file that opens in a dock or in the Inspector leaves the author where they were.
        string back = file.Kind is ModFileKind.Flags or ModFileKind.Prefab or ModFileKind.Item or ModFileKind.Quest or ModFileKind.Shop
            && _screenFrame == Engine.GetProcessFrames() ? _screenBefore : "";
        // (later: Godot is still at work bringing the tab up)
        Callable.From(() => OpenFile(file, back)).CallDeferred();
    }

    void OpenFile(ModFile file, string back)
    {
        if (_dialog is null) return;
        if (back.Length > 0) EditorInterface.Singleton.SetMainScreenEditor(back);
        switch (file.Kind)
        {
            case ModFileKind.Conversation:
                ShowPage(texts: false);
                _dialog.OpenFlow(file.Name, "");
                break;
            case ModFileKind.Talk:
                ShowPage(texts: false);
                _dialog.OpenTalk(file.Name);
                break;
            case ModFileKind.Texts:
                ShowPage(texts: true);
                break;
            case ModFileKind.Flags:
                _flags?.Refresh();
                ShowDock(FlagsTitle);
                break;
            case ModFileKind.Prefab:
                ShowDock(LibraryTitle);
                _library?.ShowRecipe(ProjectSettings.GlobalizePath("res://" + file.Path));
                break;
            case ModFileKind.Actor when Godot.FileAccess.FileExists(OwnActors.Scene(file.Name)):
                EditorInterface.Singleton.OpenSceneFromPath(OwnActors.Scene(file.Name));
                EditorInterface.Singleton.SetMainScreenEditor("3D");
                break;
            case ModFileKind.Actor:
                ModFileWatch.Tell(ModFileSummary.NoScene(file.Name));
                break;
        }
    }

    void ShowDock(string title) => _docks.FirstOrDefault(dock => dock.Title == title)?.MakeVisible();
}
