using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Godot's Build puts the add-on's code in again while the editor runs. The controls stay, and most of what they held does
/// not: buttons that do nothing. So all of Forge is taken down just before, with what is typed written first, and put up as
/// at the start just after. What stays is what others hold on to: the docks, which keep their places, and the two parts that
/// the editor's undo steps are kept for.
/// </summary>
public partial class OcarinaPlugin : ISerializationListener
{
    // (Godot carries these over: simple values and its own objects)
    bool _rebuilt, _stopped;
    string _dockShown = "";
    string[] _libraryHeld = [], _flagsHeld = [];
    GodotObject? _inspected;

    public void OnBeforeSerialize()
    {
        if (!IsInsideTree() || _rebuilt) return;
        _rebuilt = true;
        // What an import is at is told here: the dock that says it goes.
        ModFileWatch.Tell(_import?.StopForBuild());
        _stopped = _import?.Scans == true;
        // The rows of the Inspector are Forge's too. A click elsewhere keeps what is typed in them.
        if (EditorInterface.Singleton.GetInspector() is { } inspector)
        {
            ModFileWatch.Leave(inspector);
            _inspected = inspector.GetEditedObject();
            if (_inspected is not null) EditorInterface.Singleton.InspectObject(null, "", inspectorOnly: true);
        }
        Stop(rebuild: true);
    }

    public void OnAfterDeserialize()
    {
        if (_rebuilt) Callable.From(StartAgain).CallDeferred();
    }

    void StartAgain()
    {
        _rebuilt = false;
        if (!IsInsideTree()) return;
        // What was taken down is let go of now. C# does it whenever it likes, and Godot crashes if that is just as the next build
        // is loaded.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Start(rebuilt: true);
        if (_stopped) EditorInterface.Singleton.GetResourceFilesystem().Scan();
        if (_shown) _MakeVisible(true);
        // (after the Cutscenes tab, which brings up the timeline of an open cutscene)
        GetTree().CreateTimer(0.1).Timeout += InspectAgain;
    }

    void InspectAgain()
    {
        if (IsInstanceValid(_inspected)) EditorInterface.Singleton.InspectObject(_inspected, "", inspectorOnly: true);
        _inspected = null;
    }
}

/// <summary>
/// What a control does, held apart from it. Before a rebuild Godot writes down what each control does, to have it again, with
/// a copy of the control and of all that a lambda uses, and puts two errors in Output for each that it cannot copy. This it
/// leaves out, which is right for a control that is made anew. (Not for a signal of Godot's own controls: Forge could not stop
/// listening to it.)
/// </summary>
sealed class NotKept<T>(Action<T> work)
{
    public void Do(T value) => work(value);
}

/// <inheritdoc cref="NotKept{T}"/>
sealed class NotKept(Action work)
{
    public void Do() => work();
}

/// <summary>What the three plugins of Forge have in common.</summary>
static class PluginParts
{
    /// <summary>Takes a control or a node away. At a rebuild at once: what is still there then is given the new code first.</summary>
    public static void Drop(Node? node, bool rebuild)
    {
        if (node is null || !GodotObject.IsInstanceValid(node)) return;
        if (!rebuild) { node.QueueFree(); return; }
        node.GetParent()?.RemoveChild(node);
        node.Free();
    }

    /// <summary>Whether the project has maps. One with only models has no mod, so no tabs for it.</summary>
    public static bool HasMaps()
    {
        try
        {
            return !ManifestStore.LoadRequest(ProjectSettings.GlobalizePath("res://")).ModelsOnly;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
