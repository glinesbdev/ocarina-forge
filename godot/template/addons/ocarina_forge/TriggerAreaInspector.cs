using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Says at the top of a trigger area's Inspector what one is for and what of the mod names it.</summary>
[Tool]
internal partial class TriggerAreaInspector : EditorInspectorPlugin
{
    public override bool _CanHandle(GodotObject? @object) => @object is Node node && TriggerAreaMaps.Is(node);

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new TriggerAreaPanel { Area = (Node)@object! });
}

[Tool]
internal partial class TriggerAreaPanel : VBoxContainer
{
    public Node? Area { get; set; }

    Label? _used;

    public override void _Ready()
    {
        if (Area is null || GetChildCount() > 0) return;
        Name = "TriggerArea";
        Say("Something of your mod starts when Link walks into this box or out of it. In Blocks, choose \"when Link enters an "
            + $"area\" or \"when Link leaves an area\" and this area's name, once the map is saved. Its size is that of the box under it.");
        _used = Say("");
        Say("Preview: not seen in the game yet.");
        Area.Renamed += Look;
        Look();
    }

    public override void _ExitTree()
    {
        if (_used is not null && IsInstanceValid(Area)) Area!.Renamed -= Look;
        _used = null;
    }

    void Look()
    {
        if (_used is null || !IsInstanceValid(Area)) return;
        var uses = TriggerAreaUses.Of(ProjectSettings.GlobalizePath("res://"), Area!.Name);
        _used.Text = uses.Count == 0 ? "Nothing of the mod names it yet." : $"Its name is in: {string.Join(", ", uses)}.";
    }

    Label Say(string text)
    {
        var line = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        AddChild(line);
        return line;
    }
}
