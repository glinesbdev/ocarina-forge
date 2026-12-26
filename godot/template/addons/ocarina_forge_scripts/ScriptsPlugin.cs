using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Scripts tab beside 2D, 3D, Script and Dialog. A plugin has one main screen, so this is a plugin of its own;
/// Ocarina Forge's plugin switches it on in a project that lacks it.
/// </summary>
[Tool]
public partial class ScriptsPlugin : EditorPlugin
{
    ScriptsWorkspace? _workspace;

    public override void _EnterTree()
    {
        // (so a build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
        if (!HasMapProject()) return;
        _workspace = new ScriptsWorkspace { Visible = false };
        EditorInterface.Singleton.GetEditorMainScreen().AddChild(_workspace);
    }

    /// <summary>Asked as the editor adds the plugin, before <see cref="_EnterTree"/>. A models-only project has no mod to script.</summary>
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

    public override string _GetPluginName() => "Scripts";

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("Script", "EditorIcons");

    /// <summary>A script or a text file of the mod, opened in FileSystem. What Forge makes from the mod's blocks opens Blocks.</summary>
    public override bool _Handles(GodotObject? @object) => _workspace is not null
        && ModFileInspector.FileOf(@object)?.Kind is ModFileKind.Script or ModFileKind.Blocks or ModFileKind.TextFile;

    public override void _Edit(GodotObject? @object)
    {
        // (later: Godot is still at work bringing the tab up)
        if (ModFileInspector.FileOf(@object) is { } file) Callable.From(() => _workspace?.OpenModFile(file)).CallDeferred();
    }

    public override void _MakeVisible(bool visible)
    {
        if (_workspace is null) return;
        _workspace.Visible = visible;
        if (visible) _workspace.Shown();
    }

    /// <summary>Called as the editor saves: what is typed and not yet written goes to disk.</summary>
    public override void _SaveExternalData() => _workspace?.Flush();

    public override void _ExitTree()
    {
        _workspace?.Flush();
        _workspace?.QueueFree();
        _workspace = null;
    }
}
