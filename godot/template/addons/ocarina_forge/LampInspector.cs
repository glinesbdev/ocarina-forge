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

    static readonly string[] s_lightRows = ["light_", "shadow_", "omni_", "spot_", "distance_fade_"], s_kept = ["light_color", "light_energy", "omni_range", "spot_range", "spot_angle"];

    /// <summary>
    /// Leaves out Godot's rows of a light that the game has nothing for: a lamp that is made brighter with them is bright here
    /// and dark there.
    /// </summary>
    public override bool _ParseProperty(GodotObject? @object, Variant.Type type, string name, PropertyHint hintType, string hintString,
        PropertyUsageFlags usageFlags, bool wide) => (name == "editor_only" || s_lightRows.Any(name.StartsWith)) && !s_kept.Contains(name);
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
        // (Godot makes its rows after this)
        CallDeferred(MethodName.HideEmpty);
    }

    /// <summary>Hides the sections of the Inspector that have no row left.</summary>
    void HideEmpty()
    {
        Node? inspector = GetParent();
        while (inspector is not null and not EditorInspector) inspector = inspector.GetParent();
        foreach (var section in inspector?.FindChildren("*", "EditorInspectorSection", true, false) ?? [])
            if (section.FindChildren("*", nameof(EditorProperty), true, false).Count == 0) ((Control)section).Visible = false;
    }
}
