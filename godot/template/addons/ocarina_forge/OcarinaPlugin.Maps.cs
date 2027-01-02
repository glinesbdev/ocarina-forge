using Godot;

namespace OcarinaForge.Generated;

/// <summary>What the maps have besides actors: trigger areas and exits, and what an actor's Inspector says of a map's.</summary>
public partial class OcarinaPlugin
{
    readonly List<EditorInspectorPlugin> _mapInspectors = [];
    SwitchMenu? _switchMenu;

    void StartMaps()
    {
        // The Inspector shows the last added first: what a node is, then its music.
        _mapInspectors.AddRange([new MapMusicInspector { UndoRedo = GetUndoRedo() }, new ZoneMusicInspector { UndoRedo = GetUndoRedo() },
            new PlacedSoundInspector { UndoRedo = GetUndoRedo() }]);
        _mapInspectors.AddRange([new TriggerAreaInspector(), new NewExitInspector { UndoRedo = GetUndoRedo() }, new NewGameInspector { UndoRedo = GetUndoRedo() },
            new KeptInspector { UndoRedo = GetUndoRedo() }]);
        StartLight();
        StartDoors();
        foreach (var inspector in _mapInspectors) AddInspectorPlugin(inspector);
        AddContextMenuPlugin(EditorContextMenuPlugin.ContextMenuSlot.SceneTree, _switchMenu = new SwitchMenu { UndoRedo = GetUndoRedo() });
        SceneSaved += MapSaved;
    }

    void StopMaps()
    {
        if (_mapInspectors.Count == 0) return;
        SceneSaved -= MapSaved;
        if (_switchMenu is not null) RemoveContextMenuPlugin(_switchMenu);
        _switchMenu = null;
        StopLight();
        StopDoors();
        foreach (var inspector in _mapInspectors) RemoveInspectorPlugin(inspector);
        _mapInspectors.Clear();
        MusicListener.Leave();
    }

    void MapSaved(string path)
    {
        TriggerAreaMaps.Saved(path);
        PlacedSoundMaps.Saved(path);
    }
}
