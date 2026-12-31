using Godot;

namespace OcarinaForge.Generated;

/// <summary>The light of the maps: how they are shown, and what the Inspector has of it.</summary>
public partial class OcarinaPlugin
{
    MapLightView? _light;

    void StartLight()
    {
        _mapInspectors.Add(new MapLightInspector { UndoRedo = GetUndoRedo() });
        _mapInspectors.Add(new LampInspector { UndoRedo = GetUndoRedo() });
        _mapInspectors.Add(new EffectInspector { UndoRedo = GetUndoRedo() });
        AddChild(_light = new MapLightView { Name = "MapLightView" });
        SceneChanged += _light.SceneOpened;
        GetUndoRedo().VersionChanged += _light.Follow;
        _light.SceneOpened(this);
    }

    void StopLight()
    {
        if (_light is null) return;
        SceneChanged -= _light.SceneOpened;
        GetUndoRedo().VersionChanged -= _light.Follow;
        _light.Close();
        // (at once: this may be for a build, and what is still there then is given the new code first)
        PluginParts.Drop(_light, rebuild: true);
        _light = null;
    }
}
