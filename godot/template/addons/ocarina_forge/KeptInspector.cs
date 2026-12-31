using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// A tick for a chest, an item or a gold Skulltula that a map adds: the mod keeps it opened, taken or beaten
/// (<see cref="KeptPlacements"/>) unless it is to come back.
/// </summary>
[Tool]
internal partial class KeptInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object)
    {
        if (@object is not Node node || !ActorSettings.IsPlaced(node) || !KeptPlacements.Is(Actor(node))) return false;
        // The game's own have a switch of their own.
        return new PlacedActor(node, ActorInspectorData.Maps(out _), new PlacedInScene(EditorInterface.Singleton.GetEditedSceneRoot())).New;
    }

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new KeptTick { UndoRedo = UndoRedo, Actor = (Node)@object! });

    /// <summary>The game's actor a node is of, or that an actor of the author's own is made from.</summary>
    static string Actor(Node node)
    {
        // (an item of the author's own lies there as a pickup of the game's)
        if (OwnItemGround.IdOf(node.SceneFilePath) is not null) return GroundPickups.Template;
        if (OwnActors.IdOf(node.SceneFilePath) is not { } own) return node.SceneFilePath.GetFile().GetBaseName();
        try { return OwnActors.Read(ProjectSettings.GlobalizePath("res://"), own).From; }
        catch (InvalidDataException) { return ""; }
    }
}

[Tool]
internal partial class KeptTick : CheckBox, ISerializationListener
{
    public EditorUndoRedoManager? UndoRedo { get; set; }
    public Node? Actor { get; set; }

    bool _listening;

    bool Held => Actor!.GetMeta(KeptPlacements.ComesBackMeta, false).AsBool();

    public override void _EnterTree()
    {
        if (UndoRedo is null || Actor is null || _listening) return;
        _listening = true;
        Name = "ComesBack";
        Text = "Comes back after a load";
        TooltipText = "Off: the mod has the game remember that Link opened, took or beat it. Longshot then keeps the saves made with "
            + "the mod in a folder of their own. On: it is there again each time a save is loaded.";
        SetPressedNoSignal(Held);
        UndoRedo.VersionChanged += Look;
        Toggled += Set;
    }

    public override void _ExitTree() => OnBeforeSerialize();

    public void OnBeforeSerialize()
    {
        if (!_listening) return;
        _listening = false;
        UndoRedo!.VersionChanged -= Look;
        Toggled -= Set;
    }

    public void OnAfterDeserialize() { }

    void Look()
    {
        if (IsInstanceValid(Actor)) SetPressedNoSignal(Held);
    }

    void Set(bool on)
    {
        if (!IsInstanceValid(Actor) || on == Held) return;
        UndoRedo!.CreateAction(on ? $"Let {Actor!.Name} come back" : $"Keep {Actor!.Name} taken", Godot.UndoRedo.MergeMode.Disable, Actor);
        // (no metadata at all is what a new one has)
        Write(on, undo: false);
        Write(!on, undo: true);
        UndoRedo.CommitAction();

        void Write(bool value, bool undo)
        {
            if (undo && value) UndoRedo.AddUndoMethod(Actor, GodotObject.MethodName.SetMeta, KeptPlacements.ComesBackMeta, true);
            else if (undo) UndoRedo.AddUndoMethod(Actor, GodotObject.MethodName.RemoveMeta, KeptPlacements.ComesBackMeta);
            else if (value) UndoRedo.AddDoMethod(Actor, GodotObject.MethodName.SetMeta, KeptPlacements.ComesBackMeta, true);
            else UndoRedo.AddDoMethod(Actor, GodotObject.MethodName.RemoveMeta, KeptPlacements.ComesBackMeta);
        }
    }
}
