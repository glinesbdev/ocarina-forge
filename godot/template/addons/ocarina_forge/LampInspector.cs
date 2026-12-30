using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The game's side of a lamp, at the top of the Inspector of a light of an open map.</summary>
[Tool]
internal partial class LampInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is OmniLight3D or SpotLight3D && MapLightView.Map(EditorInterface.Singleton.GetEditedSceneRoot()) is { } map
        && map.IsAncestorOf((Node)@object);

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new LampPanel { Name = "Lamp", UndoRedo = UndoRedo, Lamp = (Light3D)@object! });
}

[Tool]
internal partial class LampPanel : FieldsPanel
{
    [Export] public Light3D? Lamp { get; set; }

    LampSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new LampSettings();
    protected override string About => "This lamp in the game";

    // (the rows outlive a build of the project's code, and what they are of does not)
    protected override void Open()
    {
        ((LampSettings)Settings).Lamp = Lamp;
        Settings.Read();
    }
}
