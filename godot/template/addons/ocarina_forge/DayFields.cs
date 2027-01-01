using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>An hour of the day with its minutes, in minutes since midnight.</summary>
[Tool]
internal partial class ClockProperty : EditorProperty
{
    readonly EditorSpinSlider _hours = Part(23, "h"), _minutes = Part(59, "min");
    bool _shown;

    static EditorSpinSlider Part(int most, string unit) => new()
        { MinValue = 0, MaxValue = most, Step = 1, Suffix = unit, SizeFlagsHorizontal = SizeFlags.ExpandFill, ControlState = EditorSpinSlider.ControlStateEnum.Hide, DeferredDragMode = true };

    public override void _EnterTree()
    {
        if (_hours.GetParent() is not null) return;
        var row = new HBoxContainer();
        foreach (var part in new[] { _hours, _minutes })
        {
            row.AddChild(part);
            AddFocusable(part);
            part.ValueChanged += Changed;
        }
        AddChild(row);
    }

    void Changed(double value)
    {
        if (!_shown) EmitChanged(GetEditedProperty(), (int)_hours.Value * 60 + (int)_minutes.Value);
    }

    public override void _UpdateProperty()
    {
        int now = GetEditedObject().Get(GetEditedProperty()).AsInt32();
        _shown = true;
        (_hours.Value, _minutes.Value) = (now / 60, now % 60);
        _shown = false;
    }

    public override void _SetReadOnly(bool readOnly) => _hours.ReadOnly = _minutes.ReadOnly = readOnly;
}

/// <summary>A slider over the hours of a day, with the hour it is at beside it.</summary>
[Tool]
internal partial class HourSlider : HBoxContainer
{
    [Signal] public delegate void HourChangedEventHandler(int minutes);

    /// <summary>A quarter of an hour is as fine as a day needs to be looked at.</summary>
    const int Step = 15;

    readonly HSlider _slider = new() { Name = "Hour", MinValue = 0, MaxValue = 24 * 60 - Step, Step = Step, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    readonly Label _clock = new() { CustomMinimumSize = new Vector2(44, 0), HorizontalAlignment = HorizontalAlignment.Right };

    public int Minutes
    {
        get => (int)_slider.Value;
        set { _slider.SetValueNoSignal(value); Say(); }
    }

    public Control Focus => _slider;

    public override void _EnterTree()
    {
        if (_slider.GetParent() is not null) return;
        AddChild(_slider);
        AddChild(_clock);
        _slider.ValueChanged += Moved;
        Say();
    }

    void Moved(double value)
    {
        Say();
        EmitSignal(SignalName.HourChanged, Minutes);
    }

    void Say() => _clock.Text = CharacterDay.Clock(Minutes);
}

/// <summary>The hour a preview is at, in the Inspector. It moves what is shown as it is dragged, and changes nothing of the scene.</summary>
[Tool]
internal partial class HourProperty : EditorProperty
{
    readonly HourSlider _slider = new();

    public override void _EnterTree()
    {
        if (_slider.GetParent() is not null) return;
        AddChild(_slider);
        AddFocusable(_slider.Focus);
        _slider.HourChanged += Moved;
    }

    void Moved(int minutes) => EmitChanged(GetEditedProperty(), minutes, "", true);

    public override void _UpdateProperty() => _slider.Minutes = GetEditedObject().Get(GetEditedProperty()).AsInt32();
}
