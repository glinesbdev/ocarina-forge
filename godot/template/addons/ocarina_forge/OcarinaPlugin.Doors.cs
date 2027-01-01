using Godot;

namespace OcarinaForge.Generated;

/// <summary>The locks and bars of the doors a map adds, drawn in the 3D view.</summary>
public partial class OcarinaPlugin
{
    DoorView? _doors;

    void StartDoors()
    {
        AddChild(_doors = new DoorView { Name = "DoorView" });
        SceneChanged += _doors.SceneOpened;
        // (the first tells of what is done, the second of what is undone and done again)
        GetUndoRedo().HistoryChanged += _doors.Follow;
        GetUndoRedo().VersionChanged += _doors.Follow;
        _doors.Follow();
    }

    void StopDoors()
    {
        if (_doors is null) return;
        SceneChanged -= _doors.SceneOpened;
        GetUndoRedo().HistoryChanged -= _doors.Follow;
        GetUndoRedo().VersionChanged -= _doors.Follow;
        _doors.Close();
        PluginParts.Drop(_doors, rebuild: true);
        _doors = null;
    }
}
