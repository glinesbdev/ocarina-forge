using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The dock's preview of the characters' days, which the Day section of the Inspector shows too: one hour for both.</summary>
public partial class MapEditDock
{
    const string PreviewDays = "Preview the characters' day", Dock = "ocarina_map_edit_dock";

    Godot.Button? _days;
    HourSlider? _hour;
    IReadOnlyList<Node> _shownDays = [];
    int _otherDay = -1;
    bool _daysChanged;

    /// <summary>The dock, which plays the previews, or null while the editor has none.</summary>
    internal static MapEditDock? Of(Node inside) => inside.GetTree()?.GetFirstNodeInGroup(Dock) as MapEditDock;

    /// <summary>The hour that is shown, in minutes.</summary>
    internal int Hour
    {
        get => _hour?.Minutes ?? 12 * 60;
        set { if (_hour is not null) _hour.Minutes = value; HourMoved(value); }
    }

    /// <summary>What the character at the hour does, or empty when no day or several are shown.</summary>
    internal string DayNow => _preview is { Days: true } ? _preview.Now : "";

    void AddDays()
    {
        AddToGroup(Dock);
        _days = Button(PreviewDays, "Shows a stand-in of every character of this map that has a day where it is at the hour below, with the ways between its places. "
            + "Select characters to see only theirs. A day is set in the Inspector, under Day. Nothing is saved.", ToggleDays);
        AddChild(_hour = new HourSlider { Name = "DayHour", Minutes = 12 * 60, TooltipText = "The hour of the day that is shown. It changes nothing in the game." });
        _hour.HourChanged += HourMoved;
    }

    void ToggleDays(Node[] selected)
    {
        bool shown = _preview is { Days: true };
        StopPreview();
        if (shown) _status.Text = "Preview stopped.";
        else ShowDays(selected, -1);
    }

    /// <summary>Whether this character's day is the one that is shown.</summary>
    internal bool Shows(Node character, int other) => _preview is { Days: true } && _otherDay == other && _shownDays.Contains(character);

    /// <summary>Shows the day of these characters, or of all of the scene that have one.</summary>
    internal void ShowDays(IReadOnlyList<Node> selected, int other)
    {
        StopPreview();
        if (EditorInterface.Singleton.GetEditedSceneRoot() is not { } scene)
        {
            _status.Text = "Open a map scene under maps/, or its Actors scene, first.";
            return;
        }
        (_shownDays, _otherDay, _daysChanged) = (selected, other, false);
        _preview = WalkPreview.StartDays(ProjectSettings.GlobalizePath("res://"), scene, selected, other, Hour);
        if (_days is not null) _days.Text = "Stop the preview";
        _status.Text = _preview.Report;
        if (UndoRedo is not null) UndoRedo.VersionChanged += DaysChanged;
    }

    internal void StopDays() => StopPreview();

    void HourMoved(int minutes)
    {
        if (_preview is { Days: true }) _preview.ShowHour(minutes);
    }

    // The scene was changed, a place moved for one: shown anew once the change is through.
    void DaysChanged() => _daysChanged = true;

    void FollowDays()
    {
        if (_preview is not { Days: true } preview) return;
        if (_daysChanged || preview.Arrived) ShowDays([.. _shownDays.Where(IsInstanceValid)], _otherDay);
    }

    void DaysStopped()
    {
        if (_days is not null) _days.Text = PreviewDays;
        if (UndoRedo is not null) UndoRedo.VersionChanged -= DaysChanged;
        _daysChanged = false;
    }
}
