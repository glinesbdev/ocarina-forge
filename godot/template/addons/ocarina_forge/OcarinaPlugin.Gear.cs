using Godot;

namespace OcarinaForge.Generated;

/// <summary>The scenes with the shapes of the author's own swords and shields (<see cref="GearShapes"/>): shown with the game's see-through beside, and read as they are saved.</summary>
public partial class OcarinaPlugin
{
    void StartGear()
    {
        SceneSaved += ShapeSaved;
        SceneChanged += GearShapes.Opened;
        Callable.From(() => GearShapes.Opened(EditorInterface.Singleton.GetEditedSceneRoot())).CallDeferred();
    }

    void StopGear()
    {
        SceneSaved -= ShapeSaved;
        SceneChanged -= GearShapes.Opened;
    }

    void ShapeSaved(string path) => GearShapes.Saved(path);
}
