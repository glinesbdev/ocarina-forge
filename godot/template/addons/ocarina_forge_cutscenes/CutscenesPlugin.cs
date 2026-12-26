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
    public const string TabName = "Cutscenes";

    CutscenesWorkspace? _workspace;
    /// <summary>Beside the 3D tab's own tools while a cutscene's scene is open: its camera is keyed where one looks.</summary>
    HBoxContainer? _tools;

    public override void _EnterTree()
    {
        // (so a build in the editor can unload this code: OcarinaForge.Project.AssemblyUnload)
        OcarinaForge.Project.AssemblyUnload.Register();
        if (!HasMapProject()) return;
        _workspace = new CutscenesWorkspace { Visible = false, SceneUndo = GetUndoRedo() };
        EditorInterface.Singleton.GetEditorMainScreen().AddChild(_workspace);
        _tools = new HBoxContainer { Name = "CutsceneTools", Visible = false };
        foreach (var (name, text, tip, cut) in new[]
        {
            ("KeyView", "Key the camera", "The cutscene's camera is at this view at the Animation panel's playhead", false),
            ("CutView", "Cut here", "The cutscene's picture jumps to this view at the Animation panel's playhead", true),
        })
        {
            var button = new Button { Name = name, Text = text, TooltipText = tip, Flat = true, Icon = ForgeUi.Icon("Camera3D") };
            button.Pressed += () => _workspace?.KeyCamera(cut);
            _tools.AddChild(button);
        }
        AddControlToContainer(CustomControlContainer.SpatialEditorMenu, _tools);
        SceneChanged += Showing;
        SceneSaved += Saved;
        OcarinaPlugin.Exporting += CatchUp;
    }

    void Showing(Node? root)
    {
        if (_tools is not null)
        {
            _tools.Visible = CutsceneScene.Is(root) || GameCutsceneScene.Is(root);
            // (a shot of the game's is one view after another: it cuts to the next shot)
            _tools.GetNode<Button>("CutView").Visible = CutsceneScene.Is(root);
        }
        _workspace?.Showing(root);
    }

    void Saved(string path) => _workspace?.Saved(path);
    void CatchUp() => _workspace?.CatchUp();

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

    public override string _GetPluginName() => TabName;

    public override Texture2D _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("Camera3D", "EditorIcons");

    /// <summary>A script Forge makes from the mod's cutscenes, opened in FileSystem, brings up the tab they are made in.</summary>
    public override bool _Handles(GodotObject? @object) => _workspace is not null && ModFileInspector.FileOf(@object)?.Kind is ModFileKind.Cutscenes;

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
        if (_tools is { } tools)
        {
            SceneChanged -= Showing;
            SceneSaved -= Saved;
            OcarinaPlugin.Exporting -= CatchUp;
            RemoveControlFromContainer(CustomControlContainer.SpatialEditorMenu, tools);
            tools.QueueFree();
            _tools = null;
        }
        _workspace?.Flush();
        _workspace?.QueueFree();
        _workspace = null;
    }
}
