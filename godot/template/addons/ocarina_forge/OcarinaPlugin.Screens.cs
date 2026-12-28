using Godot;

namespace OcarinaForge.Generated;

/// <summary>The mod's own screens: scenes of Control nodes in <c>ui/</c>, whose nodes have a section in the Inspector and which are kept as they are saved.</summary>
public partial class OcarinaPlugin
{
    ScreenInspector? _screens;

    void StartScreens()
    {
        AddInspectorPlugin(_screens = new ScreenInspector { UndoRedo = GetUndoRedo() });
        SceneSaved += ScreenSaved;
    }

    void StopScreens()
    {
        if (_screens is null) return;
        SceneSaved -= ScreenSaved;
        RemoveInspectorPlugin(_screens);
        _screens = null;
    }

    void ScreenSaved(string path) => ScreenReader.Saved(path);
}
