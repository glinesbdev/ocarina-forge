using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What an effect's marker stands for, at the top of its Inspector.</summary>
[Tool]
internal partial class EffectInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Marker3D marker && marker.GetMeta(MapGroups.MarkerMeta, "").AsString() == MapEffects.Kind;

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new EffectPanel { Name = "Effect", UndoRedo = UndoRedo, Marker = (Marker3D)@object! });
}

[Tool]
internal partial class EffectPanel : FieldsPanel
{
    [Export] public Marker3D? Marker { get; set; }

    EffectSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new EffectSettings();
    protected override string About => "This effect in the game";

    // (the rows outlive a build of the project's code, and what they are of does not)
    protected override void Open()
    {
        ((EffectSettings)Settings).Marker = Marker;
        Settings.Read();
    }
}
