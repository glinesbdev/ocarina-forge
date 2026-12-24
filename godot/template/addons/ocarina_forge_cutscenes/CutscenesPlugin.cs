using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Cutscenes tab beside 2D, 3D, Script, Dialog and Scripts. A plugin has one main screen, so this is a plugin of its own;
/// Ocarina Forge's plugin switches it on in a project that lacks it.
/// </summary>
[Tool]
public partial class CutscenesPlugin : EditorPlugin
{
    CutscenesWorkspace? _workspace;

    public override void _EnterTree()
    {
        // (so a build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
        if (!HasMapProject()) return;
        _workspace = new CutscenesWorkspace { Visible = false };
        EditorInterface.Singleton.GetEditorMainScreen().AddChild(_workspace);
    }

    /// <summary>Asked as the editor adds the plugin, before <see cref="_EnterTree"/>. A models-only project has no mod to play one.</summary>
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

    public override string _GetPluginName() => "Cutscenes";

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("Camera3D", "EditorIcons");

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
