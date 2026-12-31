using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The light of a map, at the top of the Inspector of its scene's first node.</summary>
[Tool]
internal partial class MapLightInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Node3D node && MapLightView.Map(node) is not null && node == EditorInterface.Singleton.GetEditedSceneRoot();

    public override void _ParseBegin(GodotObject? @object)
    {
        AddCustomControl(new MapLookPanel { Name = "MapLook", UndoRedo = UndoRedo, Map = (Node3D)@object! });
        AddCustomControl(new MapLightPanel { Name = "MapLight", Map = (Node3D)@object! });
    }
}

/// <summary>How the editor looks at a map: in the game's light or its own, and at which hour.</summary>
[Tool]
internal partial class MapLightPanel : FoldableContainer
{
    [Export] public Node3D? Map { get; set; }

    [Export] CheckButton? _game;
    [Export] CheckBox? _mist, _cloudy;
    [Export] HSlider? _hour;
    [Export] Label? _clock, _note;
    [Export] Control? _hours;
    bool _filling;

    /// <summary>The group of these, which the row above has fill anew when another light is chosen.</summary>
    internal const string Itself = "forge_map_light_panel";

    static MapLightView? View => MapLightView.Current;

    public override void _Ready()
    {
        if (GetChildCount() > 0 || Map is null) return;
        AddToGroup(Itself);
        Title = "Light in this view";
        var rows = new VBoxContainer();
        AddChild(rows);
        _game = new CheckButton { Name = "Game", Text = "The game's light", TooltipText = "Off: the editor's plain light, to build in a dark place." };
        _game.Toggled += GameToggled;
        rows.AddChild(_game);

        _hours = new VBoxContainer { Name = "Hours" };
        rows.AddChild(_hours);
        var line = new HBoxContainer();
        _hours.AddChild(line);
        _hour = new HSlider
        {
            Name = "Hour", MinValue = 0, MaxValue = 24, Step = 0.25, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TooltipText = "The hour of the day in the game.",
        };
        _hour.ValueChanged += HourChanged;
        _hour.DragEnded += HourKept;
        line.AddChild(_hour);
        line.AddChild(_clock = new Label { Name = "Clock", CustomMinimumSize = new Vector2(150, 0), ClipText = true });
        _cloudy = new CheckBox { Name = "Cloudy", Text = "Cloudy sky", TooltipText = "This place has another light under a cloudy sky." };
        _cloudy.Toggled += CloudyToggled;
        _hours.AddChild(_cloudy);
        _mist = new CheckBox { Name = "Mist", Text = "Mist", TooltipText = "The game's mist hides much of a map that is seen from above." };
        _mist.Toggled += MistToggled;
        rows.AddChild(_mist);
        rows.AddChild(_note = new Label { Name = "Note", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        Fill();
    }

    /// <summary>Shows what is chosen now.</summary>
    internal void Fill()
    {
        if (View is not { } view || _game is null || !IsInstanceValid(Map)) return;
        _filling = true;
        var world = view.World(Map!);
        var light = world is null ? null : view.Light(Map!);
        var table = world?.Day(view.Cloudy);
        _game.ButtonPressed = view.Game && light is not null;
        _game.Disabled = light is null;
        _hours!.Visible = view.Game && table is not null && (table.Times.Count > 1 || world!.HasCloudy || world.SunMoves);
        _hour!.Value = view.Hour;
        _cloudy!.Visible = world?.HasCloudy == true;
        _cloudy.ButtonPressed = view.Cloudy;
        _mist!.Visible = view.Game && light is not null;
        _mist.ButtonPressed = view.Mist;
        if (table is not null)
        {
            string time = LightWords.Time(table.At(view.Hour).To, table);
            _clock!.Text = $"{LightWords.Clock(view.Hour)}  {time}";
        }
        _note!.Text = light is null ? view.Why.Length > 0 ? $"The game's light cannot be read: {view.Why}" : "The game's files do not say how this map is lit."
            : !view.Game ? "The editor's plain light. The mod does not have it."
            : light.FromModels ? "In the game this place is lit by light that is baked into it, which is not shown here. So it has the editor's plain light, with the game's mist."
            : "Close to the game's light, and not the same: light that is baked into the map is not shown. It is only how you look at the map: the mod does not have it.";
        _filling = false;
    }

    void GameToggled(bool on) => Look(view => view.Look(game: on));
    void MistToggled(bool on) => Look(view => view.Look(mist: on));
    void CloudyToggled(bool on) => Look(view => view.Look(cloudy: on));
    void HourChanged(double hour) => Look(view => view.Look(hour: hour, keep: false));

    void HourKept(bool changed)
    {
        if (changed) View?.Look();
    }

    void Look(Action<MapLightView> change)
    {
        if (_filling || View is not { } view) return;
        change(view);
        Fill();
    }
}

/// <summary>Which light the map has in the game.</summary>
[Tool]
internal partial class MapLookPanel : FieldsPanel
{
    [Export] public Node3D? Map { get; set; }

    MapLookSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new MapLookSettings();
    protected override string About => "The light of this map";

    // (the rows outlive a build of the project's code, and what they are of does not)
    protected override void Open()
    {
        ((MapLookSettings)Settings).Map = Map;
        Settings.Read();
    }

    protected override void Shown()
    {
        MapLightView.Current?.Follow();
        foreach (var view in GetTree().GetNodesInGroup(MapLightPanel.Itself).OfType<MapLightPanel>()) view.Fill();
    }
}
