using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Character tab beside 2D, 3D, Script and Forge. A plugin has one main screen, so this is a plugin of
/// its own; Ocarina Forge's plugin switches it on in a project that lacks it.
/// </summary>
[Tool]
public partial class CharacterPlugin : EditorPlugin, ISerializationListener
{
    CharacterWorkspace? _workspace;
    /// <summary>Whether its tab is the one shown, and whether it is to be put up again after a build. Godot carries these over.</summary>
    bool _shown, _rebuilt;

    public override void _EnterTree() => Start();

    void Start()
    {
        // (so the next build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
        if (!HasMapProject()) return;
        _workspace = new CharacterWorkspace { Visible = false };
        EditorInterface.Singleton.GetEditorMainScreen().AddChild(_workspace);
    }

    /// <summary>Asked as the editor adds the plugin, before <see cref="_EnterTree"/>. A models-only project has no maps or text.</summary>
    public override bool _HasMainScreen() => HasMapProject();

    static bool HasMapProject()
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

    public override string _GetPluginName() => "Character";

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("CharacterBody3D", "EditorIcons");

    /// <summary>What an actor of the game does or how it looks, opened in FileSystem.</summary>
    public override bool _Handles(GodotObject? @object) => _workspace is not null
        && ModFileInspector.FileOf(@object)?.Kind is ModFileKind.Character or ModFileKind.Look;

    public override void _Edit(GodotObject? @object)
    {
        // (later: Godot is still at work bringing the tab up)
        if (ModFileInspector.FileOf(@object) is { } file) Callable.From(() => _workspace?.OpenActor(file.Name)).CallDeferred();
    }

    public override void _MakeVisible(bool visible)
    {
        _shown = visible;
        if (_workspace is null) return;
        _workspace.Visible = visible;
        if (visible) _workspace.Shown();
    }

    public override void _ExitTree() => Stop(rebuild: false);

    void Stop(bool rebuild)
    {
        PluginParts.Drop(_workspace, rebuild);
        _workspace = null;
    }

    /// <summary>A build keeps the controls and not what they held, so the tab is taken down before and put up after (<see cref="OcarinaPlugin"/>).</summary>
    public void OnBeforeSerialize()
    {
        if (!IsInsideTree() || _rebuilt) return;
        _rebuilt = true;
        Stop(rebuild: true);
    }

    public void OnAfterDeserialize()
    {
        if (_rebuilt) Callable.From(StartAgain).CallDeferred();
    }

    void StartAgain()
    {
        _rebuilt = false;
        if (!IsInsideTree()) return;
        Start();
        if (_shown) _MakeVisible(true);
    }
}
